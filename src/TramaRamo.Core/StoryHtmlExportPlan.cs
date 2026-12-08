using System.Globalization;
using System.Xml;

namespace TramaRamo.Core;

public sealed record StoryHtmlDescriptionKey(string SlidePartName, string LayerId, string ObjectId);

public enum StoryHtmlObjectRole
{
    Text,
    Image,
    DescribedObject
}

public sealed record StoryHtmlExportObject(
    string ObjectId,
    string ObjectName,
    string ObjectKind,
    int SourceOrder,
    StoryHtmlObjectRole Role,
    bool RequiresInclusionDecision,
    string AccessibleText,
    string? ImagePartName,
    double X,
    double Y,
    double Width,
    double Height,
    string? FillColor,
    string? StrokeColor,
    double StrokeWidth,
    double Rotation,
    double Opacity)
{
    /// <summary>
    /// Authored paragraphs of a text object, present only when their joined
    /// run text equals <see cref="AccessibleText"/> exactly; otherwise empty
    /// and the writer falls back to the plain text.
    /// </summary>
    public IReadOnlyList<StoryHtmlExportParagraph> Paragraphs { get; init; } = [];
}

/// <summary>One authored run. FontSize is the size Storyline's Font Size box shows (points).</summary>
public sealed record StoryHtmlExportTextRun(string Text, double FontSize, string FontFamily,
    bool Bold, bool Italic, bool Underline, bool Strikeout, string Color)
{
    /// <summary>Normal, Superscript or Subscript, as Storyline stores it.</summary>
    public string Elevation { get; init; } = "Normal";
}

public enum StoryHtmlListKind { None, Bullet, Number }

public sealed record StoryHtmlExportParagraph(IReadOnlyList<StoryHtmlExportTextRun> Runs, string Alignment)
{
    public StoryHtmlListKind ListKind { get; init; }
    /// <summary>The bullet character the editor shows; empty for numbered or plain paragraphs.</summary>
    public string BulletChar { get; init; } = "";
    public int ListNumber { get; init; }
    /// <summary>Paragraph spacing in points, as stored.</summary>
    public double SpaceBefore { get; init; }
    public double SpaceAfter { get; init; }
}

public sealed record StoryHtmlExportSlide(
    string SlidePartName,
    string SlideId,
    string SlideName,
    string SceneName,
    int Order,
    IReadOnlyList<StoryHtmlExportObject> Objects);

public sealed record StoryHtmlExportPlan(
    string Title,
    double CanvasWidth,
    double CanvasHeight,
    IReadOnlyList<StoryHtmlExportSlide> Slides,
    bool HasUnresolvedInclusion);

public sealed partial class StoryProject
{
    /// <summary>
    /// Builds a detached plan only. It does not render HTML, copy resources,
    /// execute course behavior, write files or publish content.
    /// </summary>
    public StoryHtmlExportPlan CreateAccessibleHtmlExportPlan(
        IReadOnlyList<StorySlide> scope,
        IReadOnlyDictionary<StoryHtmlDescriptionKey, string> descriptions)
        => CreateAccessibleHtmlExportPlan(scope, descriptions, null);

    /// <summary>Builds an attested detached export plan with a separate title; project metadata is unchanged.</summary>
    public StoryHtmlExportPlan CreateAccessibleHtmlExportPlan(
        IReadOnlyList<StorySlide> scope,
        IReadOnlyDictionary<StoryHtmlDescriptionKey, string> descriptions,
        string? courseTitle)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(descriptions);
        var exportTitle = Title;
        if (courseTitle != null)
        {
            if (courseTitle.Length > 1024) throw new ArgumentException("Raw export title is limited to 1,024 characters before trimming.", nameof(courseTitle));
            new StoryNewProjectOptions { Title = courseTitle }.Validate();
            exportTitle = courseTitle.Trim();
        }
        if (scope.Count is < 1 or > 256) throw new ArgumentException("Choose from 1 to 256 regular-scene slides.", nameof(scope));
        if (descriptions.Count > 4096) throw new ArgumentException("The description set exceeds the 4,096-object limit.", nameof(descriptions));
        foreach (var description in descriptions)
        {
            if (string.IsNullOrWhiteSpace(description.Key.SlidePartName) || description.Key.LayerId.Length > 0
                || !Guid.TryParseExact(description.Key.ObjectId, "D", out var objectGuid) || objectGuid == Guid.Empty
                || string.IsNullOrWhiteSpace(description.Value) || description.Value.Length > 500)
                throw new ArgumentException("Descriptions require a direct base object and 1 to 500 nonblank characters.", nameof(descriptions));
            XmlConvert.VerifyXmlChars(description.Value);
        }

        var eligible = Scenes.Where(scene => scene.ProjectIdentity == _identity && !scene.IsQuestionBank)
            .SelectMany(scene => scene.Slides.Select(slide => (Scene: scene, Slide: slide)))
            .GroupBy(item => item.Slide.PartName, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
        var selected = new List<StorySlide>(); var selectedParts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var requested in scope)
        {
            if (requested.ProjectIdentity != _identity || !selectedParts.Add(requested.PartName)
                || !eligible.TryGetValue(requested.PartName, out var current)
                || current.Slide.Id != requested.Id)
                throw new InvalidOperationException("HTML export scope must contain unique current regular-scene slides from this project.");
            selected.Add(current.Slide);
        }

        var accessibility = GetAccessibilityInventory();
        var usedDescriptions = new HashSet<StoryHtmlDescriptionKey>();
        var plannedSlides = new List<StoryHtmlExportSlide>(); var unresolved = false;
        for (var slideOrder = 0; slideOrder < selected.Count; slideOrder++)
        {
            var slide = selected[slideOrder];
            var audit = accessibility.Where(item => item.SlidePartName == slide.PartName && item.LayerId.Length == 0).ToArray();
            var models = slide.Objects.Where(item => !item.IsInherited).ToArray();
            if (models.Length > 512 || audit.Length != models.Length
                || models.GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase).Any(group => group.Key.Length == 0 || group.Count() != 1))
                throw new NotSupportedException("This slide contains grouped, malformed or otherwise unmapped base objects and cannot enter the closed HTML plan.");
            var modelById = models.ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
            var plannedObjects = new List<StoryHtmlExportObject>();
            foreach (var item in audit.OrderBy(item => item.SourceOrder))
            {
                if (item.Inclusion == StoryAccessibilityInclusion.Excluded) continue;
                if (!modelById.TryGetValue(item.ObjectId, out var model) || model.StateNames.Count > 0
                    || model.StateVisuals.Count > 0 || model.StatePreviews.Count > 0 || model.IsVisualContainer
                    || new[] { model.X, model.Y, model.Width, model.Height, model.StrokeWidth, model.Rotation, model.Opacity }.Any(value => !double.IsFinite(value))
                    || model.Width <= 0 || model.Height <= 0 || model.Opacity is < 0 or > 1)
                    throw new NotSupportedException("This slide contains stateful, interactive or invalid mapped objects outside the closed HTML plan.");

                var key = new StoryHtmlDescriptionKey(slide.PartName, "", item.ObjectId);
                var needsDescription = item.HasMappedImage || !item.HasMappedText;
                var description = descriptions.GetValueOrDefault(key);
                if (needsDescription && description == null)
                    throw new InvalidOperationException("Every included image or nontext object requires an explicit description before planning HTML output.");
                if (!needsDescription && description != null)
                    throw new ArgumentException("Text-only objects use their mapped text and do not accept a substitute description.", nameof(descriptions));
                if (description != null) usedDescriptions.Add(key);
                var role = item.HasMappedImage ? StoryHtmlObjectRole.Image
                    : item.HasMappedText ? StoryHtmlObjectRole.Text : StoryHtmlObjectRole.DescribedObject;
                var accessibleText = role == StoryHtmlObjectRole.Text ? item.MappedText : description!;
                var needsDecision = item.Inclusion == StoryAccessibilityInclusion.Unspecified;
                unresolved |= needsDecision;
                plannedObjects.Add(new StoryHtmlExportObject(item.ObjectId, item.ObjectName, item.ObjectKind,
                    item.SourceOrder, role, needsDecision, accessibleText, item.MappedImagePartName,
                    model.X, model.Y, model.Width, model.Height, model.FillColor, model.StrokeColor,
                    model.StrokeWidth, model.Rotation, model.Opacity)
                {
                    Paragraphs = role == StoryHtmlObjectRole.Text ? ExportParagraphs(model, accessibleText) : []
                });
            }
            plannedSlides.Add(new StoryHtmlExportSlide(slide.PartName, slide.Id, slide.Name, slide.SceneName,
                slideOrder, plannedObjects.AsReadOnly()));
        }
        if (usedDescriptions.Count != descriptions.Count)
            throw new ArgumentException("The description set contains an excluded, unknown, layer-owned or text-only object.", nameof(descriptions));
        var plan = new StoryHtmlExportPlan(exportTitle, CanvasWidth, CanvasHeight, plannedSlides.AsReadOnly(), unresolved);
        _htmlExportPlans.Add(plan, new HtmlExportAttestation(CaptureSnapshot()));
        return plan;
    }

    // Runs are exported only when they reproduce the mapped text exactly, so
    // formatting can never add, drop or reorder authored words.
    private static IReadOnlyList<StoryHtmlExportParagraph> ExportParagraphs(StoryObject model, string text)
    {
        if (model.Paragraphs.Count is 0 or > 4096
            || string.Join("\n", model.Paragraphs.Select(paragraph => string.Concat(paragraph.Runs.Select(run => run.Text)))) != text)
            return [];
        static double Spacing(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1000) : 0;
        return model.Paragraphs.Select(paragraph =>
        {
            // The renderer writes "N. " for numbered paragraphs and "<char> " for bullets.
            var bullet = paragraph.BulletText.TrimEnd();
            var number = 0;
            var numbered = bullet.EndsWith('.') && int.TryParse(bullet[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out number) && number is > 0 and < 100000;
            return new StoryHtmlExportParagraph(
                paragraph.Runs.Where(run => run.Text.Length > 0).Select(run => new StoryHtmlExportTextRun(run.Text,
                    double.IsFinite(run.FontSize) ? Math.Clamp(run.FontSize, 1, 500) : 20, run.FontFamily,
                    run.Bold, run.Italic, run.Underline, run.Strikeout, run.Color) { Elevation = run.Elevation }).ToArray(),
                paragraph.Alignment)
            {
                ListKind = bullet.Length == 0 ? StoryHtmlListKind.None : numbered ? StoryHtmlListKind.Number : StoryHtmlListKind.Bullet,
                BulletChar = numbered ? "" : bullet,
                ListNumber = numbered ? number : 0,
                SpaceBefore = Spacing(paragraph.SpaceBefore),
                SpaceAfter = Spacing(paragraph.SpaceAfter)
            };
        }).ToArray();
    }
}
