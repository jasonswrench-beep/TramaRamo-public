namespace TramaRamo.Core;

public sealed class StoryScene
{
    internal Guid ProjectIdentity { get; set; }
    public string Id { get; internal set; } = "";
    public string Name { get; internal set; } = "";
    public IReadOnlyList<StorySlide> Slides { get; internal set; } = [];
    public bool IsQuestionBank { get; internal set; }
    public override string ToString() => Name;
}

public sealed class StorySlide
{
    public string Id { get; internal set; } = "";
    public string PartName { get; internal set; } = "";
    public string Name { get; internal set; } = "";
    public string SceneName { get; internal set; } = "";
    public int Index { get; internal set; }
    public string Notes { get; internal set; } = "";
    public bool IsHiddenFromMenu { get; internal set; }
    public bool IsIncludedInSlideCount { get; internal set; }
    public bool IsIncludedInReview { get; internal set; }
    public bool UsesNextSlideTransition { get; internal set; }
    public bool AdvancesAutomatically { get; internal set; }
    public IReadOnlyList<StoryObject> Objects { get; internal set; } = [];
    public IReadOnlyList<StoryGroup> Groups { get; internal set; } = [];
    public IReadOnlyList<StoryLayer> Layers { get; internal set; } = [];
    public IReadOnlyList<StoryTrigger> Triggers { get; internal set; } = [];
    public bool IsChanged { get; internal set; }
    public string BackgroundColor { get; internal set; } = "#FFFFFF";
    public string? BackgroundImagePartName { get; internal set; }
    public IReadOnlyList<StoryObject> InheritedObjects { get; internal set; } = [];
    internal int ElementIndex { get; set; }
    internal Guid ProjectIdentity { get; set; }
    public override string ToString() => $"{Index}. {Name}";
}

public sealed class StoryLayer
{
    public string Id { get; internal set; } = "";
    public string Name { get; internal set; } = "";
    public IReadOnlyList<StoryObject> Objects { get; internal set; } = [];
    public IReadOnlyList<StoryGroup> Groups { get; internal set; } = [];
    public IReadOnlyList<StoryTrigger> Triggers { get; internal set; } = [];
    public IReadOnlyList<StoryObject> InheritedObjects { get; internal set; } = [];
    public string? BackgroundColor { get; internal set; }
    public bool HideBaseObjects { get; internal set; }
    public double MinimumTimelineMilliseconds { get; internal set; } = 5000;
    public override string ToString() => Name;
}

public sealed class StoryObject
{
    public string Id { get; internal set; } = "";
    public string Name { get; internal set; } = "";
    public string Kind { get; internal set; } = "";
    public string PartName { get; internal set; } = "";
    public string LayerId { get; internal set; } = "";
    public double X { get; internal set; }
    public double Y { get; internal set; }
    public double Width { get; internal set; }
    public double Height { get; internal set; }
    public string Text { get; internal set; } = "";
    public IReadOnlyList<StoryTextRun> TextRuns { get; internal set; } = [];
    public string? ImagePartName { get; internal set; }
    public double StartMs { get; internal set; }
    public double DurationMs { get; internal set; }
    public IReadOnlyList<string> StateNames { get; internal set; } = [];
    public bool IsEditableText { get; internal set; }
    public bool CanEditFullText { get; internal set; }
    public bool CanFormatText { get; internal set; }
    public string TextSource { get; internal set; } = "Object text";
    public bool CanEditBounds { get; internal set; } = true;
    public bool CanReorder { get; internal set; }
    public double ZOrder { get; internal set; }
    public bool CanResizeBounds => CanEditBounds && StateNames.Count == 0 && StateVisuals.Count == 0 && !IsVisualContainer;
    public bool IsInherited { get; internal set; }
    public bool IsVisible { get; internal set; } = true;
    public string InitialState { get; internal set; } = "Normal";
    // Editor Normal artwork visibility is separate from initial playback visibility.
    public bool IsVisibleInEditor { get; internal set; } = true;
    public bool FlipX { get; internal set; }
    public bool FlipY { get; internal set; }
    public string Geometry { get; internal set; } = "rect";
    public string? FillColor { get; internal set; }
    public string? StrokeColor { get; internal set; }
    public double StrokeWidth { get; internal set; }
    public double Rotation { get; internal set; }
    public double Opacity { get; internal set; } = 1;
    public double MarginLeft { get; internal set; }
    public double MarginTop { get; internal set; }
    public double MarginRight { get; internal set; }
    public double MarginBottom { get; internal set; }
    public string VerticalAlignment { get; internal set; } = "top";
    // Source values are none, resize, shrink; def inherits the placeholder.
    public string TextFitMode { get; internal set; } = "none";
    public bool WordWrap { get; internal set; } = true;
    public IReadOnlyList<StoryParagraph> Paragraphs { get; internal set; } = [];
    public IReadOnlyList<StoryGradientStop> GradientStops { get; internal set; } = [];
    // Read-only, local-coordinate visuals of the explicitly selected initial
    // state. Editing still addresses the owning object, never these children.
    public IReadOnlyList<StoryObject> StateVisuals { get; internal set; } = [];
    // Read-only authored previews keyed by exact source state name. These are
    // projections only; selecting one never mutates initState or package data.
    public IReadOnlyDictionary<string, IReadOnlyList<StoryObject>> StatePreviews { get; internal set; } = new Dictionary<string, IReadOnlyList<StoryObject>>();
    // Closed, source-backed text views for state roots whose whole label can
    // be edited without reconstructing or flattening their rich document.
    public IReadOnlyDictionary<string, StoryStateText> StateTexts { get; internal set; } = new Dictionary<string, StoryStateText>();
    // Exact authored appearance fields for each mapped state root. Capability
    // flags stay false when changing a value would require resolving or
    // reconstructing a theme, gradient, image or transparency expression.
    public IReadOnlyDictionary<string, StoryStateAppearance> StateAppearances { get; internal set; } = new Dictionary<string, StoryStateAppearance>();
    public bool IsVisualContainer { get; internal set; }
    public StoryChoiceGlyph? ChoiceGlyph { get; internal set; }
    public double GradientAngle { get; internal set; }
    internal int ElementIndex { get; set; }
    internal int TextOwnerElementIndex { get; set; } = -1;
    internal Guid ProjectIdentity { get; set; }
    public override string ToString() => Name;
}

public sealed record StoryStateText(string Text, IReadOnlyList<StoryTextRun> TextRuns, bool CanEditFullText, bool CanFormatText);
public sealed record StoryStateAppearance(string? FillColor, bool CanEditSolidFill);

public sealed class StoryTextRun
{
    public int Index { get; internal set; }
    public string Text { get; internal set; } = "";
    public string FontFamily { get; internal set; } = "Arial";
    public double FontSize { get; internal set; } = 20;
    public bool Bold { get; internal set; }
    public bool Italic { get; internal set; }
    public bool Underline { get; internal set; }
    public bool Strikeout { get; internal set; }
    public string Elevation { get; internal set; } = "Normal";
    public string Color { get; internal set; } = "#000000";
    public int ParagraphIndex { get; internal set; }
    public override string ToString() => $"{Index + 1}. {(Text.Length > 50 ? Text[..50] + "…" : Text)}";
}

public sealed class StoryParagraph
{
    public IReadOnlyList<StoryTextRun> Runs { get; internal set; } = [];
    public string Alignment { get; internal set; } = "Left";
    public double SpaceBefore { get; internal set; }
    public double SpaceAfter { get; internal set; }
    public string BulletText { get; internal set; } = "";
}

public sealed record StoryGradientStop(double Offset, string Color);
public sealed record StoryChoiceGlyph(string Kind, bool IsSelected, double Size, string FillColor, string StrokeColor, string MarkColor, double StrokeWidth);

public sealed record StoryTrigger(string Name, string Event, string Action, string Summary);
public enum StoryTriggerOrder { Earlier, Later }
public enum StoryRelativeTriggerTarget { Next, Previous }
public sealed record StoryTriggerOrderItem(string Id, string Display, string Event, string Action, int Index, bool IsEnabled)
{
    public override string ToString() => Display;
}
public enum StoryVariableType { Text, Number, TrueFalse }
public sealed record StoryNewVariableOptions
{
    public string Name { get; init; } = "NewVariable";
    public StoryVariableType Type { get; init; } = StoryVariableType.Text;
    public string DefaultValue { get; init; } = "";
}
public sealed record StoryVariable(string Name, string DataType, string Value, string Kind)
{
    public override string ToString() => Name;
}
public sealed record StoryMedia(string PartName, string Name, long Size);
