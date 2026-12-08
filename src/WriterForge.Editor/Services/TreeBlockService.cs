using System.IO;
using System.Windows.Controls;
using System.Windows.Documents;
using WriterForge.Editor.Controls;
using WriterForge.Editor.Documents;
using WriterForge.Editor.Services;

namespace WriterForge.Editor.Services
{
    /// <summary>
    /// Persists DirectoryTreeControl blocks — same anchoring strategy as
    /// CodeBlockService (RTF drops the BlockUIContainer; re-insert before the
    /// recorded next-paragraph index on load).
    /// </summary>
    internal static class TreeBlockService
    {
        public static List<DirectoryTreeRecord> Collect(FlowDocument document)
        {
            var records = new List<DirectoryTreeRecord>();
            var seen = 0;

            void Walk(IEnumerable<Block> blocks)
            {
                foreach (var b in blocks)
                {
                    switch (b)
                    {
                        case Paragraph:
                            seen++;
                            break;
                        case Section section:
                            Walk(section.Blocks);
                            break;
                        case List list:
                            foreach (var item in list.ListItems) Walk(item.Blocks);
                            break;
                        case BlockUIContainer buc when buc.Child is DirectoryTreeControl tree:
                            records.Add(new DirectoryTreeRecord
                            {
                                BeforeParagraph = seen,
                                NodesJson = DirectoryTree.ToJson(tree.Root),
                                Caption = tree.Caption,
                                Style = tree.ConnectorStyle,
                                KeepTogether = tree.KeepTogether,
                                SourcePath = tree.SourcePath,
                                AltText = EditorTags.GetObjectAltText(buc),
                                Decorative = EditorTags.GetObjectDecorative(buc),
                                Id = EditorTags.EnsureObjectId(buc),
                            });
                            break;
                    }
                }
            }
            Walk(document.Blocks);
            return records;
        }

        public static void Apply(FlowDocument document, IReadOnlyList<DirectoryTreeRecord> records)
        {
            var paragraphs = BlockTree.AllParagraphs(document).ToList();
            var valid = records
                .Where(r => r.BeforeParagraph >= 0 && r.BeforeParagraph <= paragraphs.Count)
                .OrderBy(r => r.BeforeParagraph)
                .ToList();
            foreach (var rec in valid)
            {
                TreeNode root;
                // Living tree: the folder still exists → re-scan it fresh.
                if (rec.SourcePath.Length > 0 && Directory.Exists(rec.SourcePath))
                    root = DirectoryTree.ImportFolder(rec.SourcePath, rec.SourceDepth);
                else
                {
                    try { root = DirectoryTree.FromJson(rec.NodesJson); }
                    catch { root = new TreeNode { Name = "root", IsFolder = true }; }
                }
                var tree = new DirectoryTreeControl
                {
                    Root = root, Caption = rec.Caption, ConnectorStyle = rec.Style,
                    KeepTogether = rec.KeepTogether, SourcePath = rec.SourcePath,
                    SourceDepth = rec.SourceDepth,
                };
                var container = new BlockUIContainer(tree);
                if (rec.AltText is not null) EditorTags.SetObjectAltText(container, rec.AltText);
                EditorTags.SetObjectDecorative(container, rec.Decorative);
                if (rec.Id is not null) EditorTags.SetObjectId(container, rec.Id);
                if (rec.BeforeParagraph < paragraphs.Count)
                {
                    var target = paragraphs[rec.BeforeParagraph];
                    if (target.Parent is Section sec) sec.Blocks.InsertBefore(target, container);
                    else if (target.Parent is ListItem item) item.Blocks.InsertBefore(target, container);
                    else document.Blocks.InsertBefore(target, container);
                }
                else document.Blocks.Add(container);
            }
        }
    }
}
