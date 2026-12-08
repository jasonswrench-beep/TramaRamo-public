namespace TramaRamo.Core;

public sealed record StoryTextMatch(string SlidePartName, string SlideName, string LayerId, string ObjectId, string ObjectName,
    int Start, int Length, string Excerpt, bool CanReplace);
public sealed record StoryTextReplacementResult(int Replaced, int ObjectsChanged, int ReadOnlyMatches);

public sealed partial class StoryProject
{
    public IReadOnlyList<StoryTextMatch> FindText(string query, bool matchCase = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        query = RichTextEditing.Normalize(query);
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var matches = new List<StoryTextMatch>();
        foreach (var slide in Slides)
            foreach (var item in slide.Objects.Concat(slide.Layers.SelectMany(l => l.Objects)))
            {
                var text = RichTextEditing.Normalize(item.Text);
                for (var offset = 0; offset <= text.Length - query.Length;)
                {
                    var start = text.IndexOf(query, offset, comparison);
                    if (start < 0) break;
                    var excerptStart = Math.Max(0, start - 30);
                    var excerptEnd = Math.Min(text.Length, start + query.Length + 60);
                    matches.Add(new(slide.PartName, slide.Name, item.LayerId, item.Id, item.Name, start, query.Length,
                        text[excerptStart..excerptEnd].Replace('\n', ' '), item.IsEditableText && item.CanEditFullText && !item.IsInherited));
                    offset = start + query.Length;
                }
            }
        return matches;
    }

    public StoryTextReplacementResult ReplaceText(string query, string replacement, bool matchCase = false)
    {
        ValidateText(replacement);
        var matches = FindText(query, matchCase);
        var groups = matches.Where(m => m.CanReplace).GroupBy(m => (m.SlidePartName, m.LayerId, m.ObjectId)).ToArray();
        RunTransaction(() =>
        {
            foreach (var group in groups)
                foreach (var match in group.OrderByDescending(m => m.Start))
                {
                    var slide = Slides.Single(s => s.PartName == match.SlidePartName);
                    var item = (match.LayerId.Length == 0 ? slide.Objects : slide.Layers.Single(l => l.Id == match.LayerId).Objects).Single(o => o.Id == match.ObjectId);
                    var before = RichTextEditing.Normalize(item.Text);
                    UpdateText(item, before.Remove(match.Start, match.Length).Insert(match.Start, RichTextEditing.Normalize(replacement)));
                }
        });
        return new(matches.Count(m => m.CanReplace), groups.Length, matches.Count(m => !m.CanReplace));
    }
}
