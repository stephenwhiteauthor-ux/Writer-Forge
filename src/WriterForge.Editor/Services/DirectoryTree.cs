using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WriterForge.Editor.Services
{
    /// <summary>One node in a directory/architecture tree.</summary>
    public sealed class TreeNode
    {
        public string Name { get; set; } = "";
        public bool IsFolder { get; set; }
        /// <summary>Optional aligned comment column text.</summary>
        public string Comment { get; set; } = "";
        /// <summary>0 none, 1 focus, 2 added, 3 removed.</summary>
        public int Highlight { get; set; }
        public bool IsCollapsed { get; set; }
        public List<TreeNode> Children { get; set; } = new();

        public TreeNode? Parent { get; set; }

        /// <summary>All descendants in document order (excluding self).</summary>
        public IEnumerable<TreeNode> SelfAndDescendants()
        {
            yield return this;
            foreach (var c in Children)
                foreach (var d in c.SelfAndDescendants()) yield return d;
        }
    }

    /// <summary>Tree model operations: flatten, ASCII parse, folder import, node edits.</summary>
    public static class DirectoryTree
    {
        // ---------------- flatten for box-drawing render ----------------

        /// <summary>A visible row: node + computed connector prefix.</summary>
        /// <param name="Guides">Per-level flags: Guides[k] = a vertical connector
        /// continues through this row at level k (ancestor at that level is not last).</param>
        public sealed record Row(TreeNode Node, string Prefix, bool IsLast, int Depth, bool[]? Guides = null);

        /// <summary>Visible rows respecting IsCollapsed. Prefix uses ├── └── │.</summary>
        public static List<Row> Flatten(TreeNode root, bool showRoot = true)
        {
            var rows = new List<Row>();
            if (showRoot)
            {
                rows.Add(new Row(root, "", true, 0, Array.Empty<bool>()));
                if (!root.IsCollapsed) EmitChildren(root, "", rows, Array.Empty<bool>());
            }
            else
            {
                EmitChildren(root, "", rows, Array.Empty<bool>());
            }
            return rows;
        }

        private static void EmitChildren(TreeNode parent, string indent, List<Row> rows, bool[] guides)
        {
            for (var i = 0; i < parent.Children.Count; i++)
            {
                var child = parent.Children[i];
                var isLast = i == parent.Children.Count - 1;
                var connector = isLast ? "└── " : "├── ";
                rows.Add(new Row(child, indent + connector, isLast, DepthOf(child), guides));
                if (child.IsFolder && !child.IsCollapsed)
                {
                    var childIndent = indent + (isLast ? "    " : "│   ");
                    var childGuides = new bool[guides.Length + 1];
                    Array.Copy(guides, childGuides, guides.Length);
                    childGuides[guides.Length] = !isLast;
                    EmitChildren(child, childIndent, rows, childGuides);
                }
            }
        }

        private static int DepthOf(TreeNode n)
        {
            var d = 0;
            for (var p = n.Parent; p is not null; p = p.Parent) d++;
            return d;
        }

        // ---------------- node operations ----------------

        /// <summary>Indent: make node the last child of the previous sibling (must be a folder).</summary>
        public static bool IndentNode(TreeNode node)
        {
            var parent = node.Parent;
            if (parent is null) return false;
            var idx = parent.Children.IndexOf(node);
            if (idx <= 0) return false;
            var prev = parent.Children[idx - 1];
            if (!prev.IsFolder) return false;
            parent.Children.RemoveAt(idx);
            prev.Children.Add(node);
            node.Parent = prev;
            return true;
        }

        /// <summary>Outdent: move node up to grandparent, after its parent.</summary>
        public static bool OutdentNode(TreeNode node)
        {
            var parent = node.Parent;
            var grand = parent?.Parent;
            if (parent is null || grand is null) return false;
            var pIdx = grand.Children.IndexOf(parent);
            var nIdx = parent.Children.IndexOf(node);
            parent.Children.RemoveAt(nIdx);
            grand.Children.Insert(pIdx + 1, node);
            node.Parent = grand;
            return true;
        }

        public static TreeNode AddChild(TreeNode parent, string name, bool isFolder)
        {
            var n = new TreeNode { Name = name, IsFolder = isFolder, Parent = parent };
            parent.Children.Add(n);
            return n;
        }

        public static bool DeleteNode(TreeNode node)
        {
            var parent = node.Parent;
            if (parent is null) return false;
            return parent.Children.Remove(node);
        }

        /// <summary>Move node up/down among siblings.</summary>
        public static bool MoveNode(TreeNode node, int delta)
        {
            var parent = node.Parent;
            if (parent is null) return false;
            var i = parent.Children.IndexOf(node);
            var j = i + delta;
            if (j < 0 || j >= parent.Children.Count) return false;
            parent.Children.RemoveAt(i);
            parent.Children.Insert(j, node);
            return true;
        }

        /// <summary>Sort children: folders first, then files, alphabetical (case-insensitive).</summary>
        public static void SortChildren(TreeNode node)
        {
            node.Children = node.Children
                .OrderBy(c => c.IsFolder ? 0 : 1)
                .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            foreach (var c in node.Children)
            {
                c.Parent = node;
                SortChildren(c);
            }
        }

        // ---------------- serialization ----------------

        public static string ToJson(TreeNode root)
            => JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = false });

        public static TreeNode FromJson(string json)
        {
            var node = JsonSerializer.Deserialize<TreeNode>(json)
                ?? new TreeNode { Name = "root", IsFolder = true };
            FixParents(node, null);
            return node;
        }

        private static void FixParents(TreeNode n, TreeNode? parent)
        {
            n.Parent = parent;
            foreach (var c in n.Children) FixParents(c, n);
        }

        // ---------------- ASCII / box-drawing tree parse ----------------

        /// <summary>
        /// Parse pasted `tree` output (├── └── │ or +--- \--- |) into nodes.
        /// First non-empty line becomes the root; deeper lines nest by connector depth.
        /// </summary>
        public static TreeNode ParseTreeText(string text)
        {
            var lines = text.Replace("\r\n", "\n").Split('\n')
                .Select(l => l.TrimEnd())
                .Where(l => l.Trim().Length > 0)
                .ToList();
            if (lines.Count == 0) return new TreeNode { Name = "root", IsFolder = true };

            // detect style: measure indent unit from the second line
            var root = new TreeNode { Name = CleanName(lines[0]), IsFolder = true };
            var stack = new Stack<(TreeNode Node, int Depth)>();
            stack.Push((root, -1));

            for (var i = 1; i < lines.Count; i++)
            {
                var line = lines[i];
                var (depth, name, isLast) = ParseLine(line);
                if (name.Length == 0) continue;
                var isFolder = name.EndsWith('/') || !HasExtension(name);
                var node = new TreeNode { Name = name.TrimEnd('/'), IsFolder = isFolder };

                while (stack.Count > 1 && stack.Peek().Depth >= depth) stack.Pop();
                var parent = stack.Peek().Node;
                node.Parent = parent;
                parent.Children.Add(node);
                if (isFolder && !isLast) stack.Push((node, depth));
                else if (isFolder) stack.Push((node, depth)); // last-child folders can still have children in malformed input
            }
            return root;
        }

        /// <summary>Parse one connector line → (depth level, display name, isLastChild).</summary>
        private static (int Depth, string Name, bool IsLast) ParseLine(string line)
        {
            // strip box chars / ascii art prefix; each "│   " or "    " = one level
            var i = 0;
            var depth = 0;
            while (i < line.Length)
            {
                var rest = line[i..];
                if (rest.StartsWith("│   ") || rest.StartsWith("|   ")) { depth++; i += 4; continue; }
                if (rest.StartsWith("    ")) { i += 4; continue; }
                if (rest.StartsWith("├── ") || rest.StartsWith("+-- ") || rest.StartsWith("+---")) { i += 4; break; }
                if (rest.StartsWith("└── ") || rest.StartsWith("\\-- ") || rest.StartsWith("\\---")) { i += 4; return (depth, CleanName(line[i..]), true); }
                if (rest.StartsWith("|-- ") || rest.StartsWith("|---")) { i += 4; break; }
                if (rest.StartsWith("`-- ") || rest.StartsWith("`---")) { i += 4; return (depth, CleanName(line[i..]), true); }
                if (rest.StartsWith("├─") || rest.StartsWith("└─")) { i += 2; break; }
                break;
            }
            return (depth, CleanName(line[i..]), false);
        }

        private static string CleanName(string s)
        {
            s = s.Trim();
            // strip trailing "# comment" markers some tree tools emit? keep simple: no
            return s;
        }

        private static bool HasExtension(string name)
        {
            var dot = name.LastIndexOf('.');
            return dot > 0 && dot < name.Length - 1 && !name.Contains('/');
        }

        // ---------------- folder import ----------------

        private static readonly HashSet<string> DefaultIgnore = new(StringComparer.OrdinalIgnoreCase)
        {
            "bin", "obj", "node_modules", ".git", ".vs", "__pycache__", ".idea", "packages",
        };

        /// <summary>Build a TreeNode from a real directory (bounded depth, ignore presets).</summary>
        public static TreeNode ImportFolder(string path, int maxDepth = 4, ISet<string>? ignore = null)
        {
            ignore ??= DefaultIgnore;
            var root = new TreeNode { Name = new DirectoryInfo(path).Name, IsFolder = true };
            FillFolder(root, path, 0, maxDepth, ignore);
            return root;
        }

        private static void FillFolder(TreeNode node, string path, int depth, int maxDepth, ISet<string> ignore)
        {
            if (depth >= maxDepth) return;
            IEnumerable<string> dirs, files;
            try
            {
                dirs = Directory.EnumerateDirectories(path)
                    .Where(d => !ignore.Contains(Path.GetFileName(d)))
                    .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase);
                files = Directory.EnumerateFiles(path)
                    .Where(f => !ignore.Contains(Path.GetFileName(f)))
                    .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);
            }
            catch { return; }

            foreach (var d in dirs)
            {
                var child = AddChild(node, Path.GetFileName(d), true);
                FillFolder(child, d, depth + 1, maxDepth, ignore);
            }
            foreach (var f in files)
                AddChild(node, Path.GetFileName(f), false);
        }
    }
}
