using System.Windows.Documents;

namespace WriterForge.Editor.Services
{
    /// <summary>Word count for one scene (a level-2 heading and its text).</summary>
    public sealed record SceneStats(string Title, int Words);

    /// <summary>
    /// Word count for one chapter: a level-1 heading plus all paragraphs
    /// until the next level-1 heading. Text before the first level-1 heading
    /// is reported as a "Front matter" chapter (<see cref="IsFrontMatter"/>).
    /// </summary>
    public sealed record ChapterStats(
        string Title,
        int Words,
        IReadOnlyList<SceneStats> Scenes,
        bool IsFrontMatter = false);

    /// <summary>
    /// Chapter/scene breakdown of a document, computed live from its heading
    /// styles. Segmentation rules:
    /// <list type="bullet">
    /// <item>Level-1 heading → new chapter boundary.</item>
    /// <item>Level-2 heading → new scene inside the current chapter.</item>
    /// <item>Level ≥3 heading → subsection; its words count toward the
    /// enclosing scene (or chapter when no scene is open).</item>
    /// <item>Body paragraphs → count toward the current scene/chapter.</item>
    /// <item>Heading titles' own words are counted in their segment.</item>
    /// <item>Footnote/endnote paragraphs are excluded (as in the Outline view).</item>
    /// <item>Table cell text is not visited (BlockTree does not descend into
    /// tables), matching the Outline view's coverage.</item>
    /// </list>
    /// </summary>
    public sealed record DocumentStructure(
        IReadOnlyList<ChapterStats> Chapters,
        int TotalWords,
        bool HasHeadings);

    public static class DocumentStructureService
    {
        private sealed class ChapterBuilder
        {
            public required string Title;
            public int Words;
            public bool IsFrontMatter;
            public readonly List<SceneStats> Scenes = new();
            public string? CurrentSceneTitle;
            public int CurrentSceneWords;
        }

        /// <summary>Segment the document by heading levels and count words per segment.</summary>
        public static DocumentStructure Analyze(FlowDocument document)
        {
            var chapters = new List<ChapterBuilder>();
            var total = 0;
            var hasHeadings = false;

            ChapterBuilder? chapter = null;
            void CloseScene()
            {
                if (chapter?.CurrentSceneTitle is { } title)
                    chapter.Scenes.Add(new SceneStats(title, chapter.CurrentSceneWords));
                if (chapter is not null)
                {
                    chapter.CurrentSceneTitle = null;
                    chapter.CurrentSceneWords = 0;
                }
            }
            void EnsureChapter(string title, bool frontMatter)
            {
                if (chapter is not null) return;
                chapter = new ChapterBuilder { Title = title, IsFrontMatter = frontMatter };
                chapters.Add(chapter);
            }
            void AddWords(int words)
            {
                total += words;
                if (chapter is not null) chapter.Words += words;
                if (chapter?.CurrentSceneTitle is not null) chapter.CurrentSceneWords += words;
            }

            foreach (var para in BlockTree.AllParagraphs(document))
            {
                var key = EditorTags.GetStyleKey(para);
                if (StyleKeys.IsNoteStyle(key)) continue;

                var level = StyleKeys.HeadingLevel(key);
                if (level is > 0 and <= 3) hasHeadings = true;

                var text = string.Concat(
                    DocumentTextMap.EnumerateRuns(para.Inlines).Select(r => r.Text));
                var words = DocumentStatsService.CountWords(text);
                var title = text.Trim();
                if (title.Length > 90) title = title[..90] + "…";
                if (title.Length == 0) title = "(untitled)";

                switch (level)
                {
                    case 1:
                        CloseScene();
                        chapter = new ChapterBuilder { Title = title };
                        chapters.Add(chapter);
                        // The heading's own words count toward its chapter.
                        AddWords(words);
                        break;
                    case 2:
                        // A scene needs a chapter; orphan level-2 headings fall
                        // under "Front matter".
                        EnsureChapter("Front matter", frontMatter: true);
                        CloseScene();
                        chapter!.CurrentSceneTitle = title;
                        chapter.CurrentSceneWords = 0;
                        AddWords(words);
                        break;
                    default:
                        // Body text and level ≥3 subsections count toward the
                        // current segment; before the first chapter they form
                        // the front matter (only emitted if it has content).
                        EnsureChapter("Front matter", frontMatter: true);
                        AddWords(words);
                        break;
                }
            }

            CloseScene();

            // Drop an empty front-matter chapter (document starts with H1).
            var result = chapters
                .Where(c => !c.IsFrontMatter || c.Words > 0 || c.Scenes.Count > 0)
                .Select(c => new ChapterStats(
                    c.Title, c.Words, c.Scenes,
                    IsFrontMatter: c.IsFrontMatter))
                .ToList();

            return new DocumentStructure(result, total, hasHeadings);
        }
    }
}
