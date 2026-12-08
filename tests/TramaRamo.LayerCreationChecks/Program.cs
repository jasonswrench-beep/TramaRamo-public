using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using TramaRamo.App;
using TramaRamo.Core;

internal static class LayerUIChecks
{
    private static readonly List<object> Cases = []; private static int _failed;
    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]); var output = Path.Combine(root, "check-results/layer-ui"); Directory.CreateDirectory(output);
        var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvasLayerUI", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"; XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var resources = XDocument.Load(Path.Combine(root, "src/TramaRamo.App/App.xaml")); app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), resources.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
        var project = StoryProject.CreateNew(Path.Combine(temporary, "source.story"), new()); var original = Hash(project.FilePath); var window = new MainWindow { Width = 1440, Height = 900 };
        Set(window, "_readObjectClipboard", new Func<string?>(() => null));
        void Target() { Call(window, "ApplyProject", project); Call(window, "SetWorkspaceMode", false); Layout(window); }
        void Restore() { while (project.CanUndo) project.Undo(); Target(); }
        void Click(string name) => Control<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Options(string name = "Details") => Set(window, "_showNewLayerDialog", new Func<NewLayerDialog, bool?>(d => { d.NameInput.Text = name; d.DurationInput.Text = "8.5"; d.HideBaseInput.IsChecked = true; return d.TryAccept(); }));
        Target();
        Check("Layer dialog retains invalid names/duration and exposes accessible layout controls", () =>
        {
            var d = new NewLayerDialog(project.GetBlankLayerLayouts()); d.NameInput.Text = " "; Require(!d.TryAccept() && d.NameInput.Text == " " && d.Options == null, "Invalid layer name was consumed");
            d.NameInput.Text = "Details"; d.DurationInput.Text = "0"; Require(!d.TryAccept(), "Zero duration accepted"); d.DurationInput.Text = "8.5"; Require(d.TryAccept() && d.Options!.DurationMilliseconds == 8500, "Layer duration not accepted");
            Require(AutomationProperties.GetName(d.NameInput) == "Layer name" && AutomationProperties.GetName(d.LayoutInput) == "Blank feedback layout", "Layer controls lack accessible names"); Capture(d, 520, 600, Path.Combine(output, "new-layer-dialog.png")); d.Close();
            var unavailable = new NewLayerDialog([]); Require(!unavailable.TryAccept() && unavailable.ValidationText.Text.Contains("feedback layout"), "Missing layout did not explain rejection"); unavailable.Close();
        });
        Check("Real New layer button selects the independent layer and its own timeline", () =>
        {
            Options(); Click("NewLayerButton"); Layout(window); var layer = project.Slides.Single().Layers.Single();
            Require(Field<string>(window, "_layerId") == layer.Id && Control<ListBox>(window, "LayerList").Items.Count == 2 && layer.HideBaseObjects && Control<TextBlock>(window, "TimelineInfo").Text.Contains("8.5 s"), "New layer selection, visibility or timeline not refreshed");
            Require(Control<Button>(window, "NewTextButton").IsEnabled && project.CanUndo, "New layer cannot immediately accept content");
            Click("UndoButton"); Require(project.Slides.Single().Layers.Count == 0 && !project.CanUndo, "New layer was not one Undo"); Click("RedoButton"); Require(project.Slides.Single().Layers.Single().Id == layer.Id, "Redo regenerated layer identity"); Restore();
        });
        Check("Cancelled layer options preserve an unapplied slide-name draft", () =>
        {
            Control<TextBox>(window, "SlideNameBox").Text = "Keep this draft"; Set(window, "_showNewLayerDialog", new Func<NewLayerDialog, bool?>(_ => false)); Click("NewLayerButton");
            Require(project.Slides.Single().Layers.Count == 0 && Field<bool>(window, "_nameDirty") && Control<TextBox>(window, "SlideNameBox").Text == "Keep this draft", "Cancel consumed drafts or created a layer"); Set(window, "_nameDirty", false); Target();
        });
        Check("Draft cancellation after accepted layer options leaves source and selection unchanged", () =>
        {
            Options(); Control<TextBox>(window, "SlideNameBox").Text = "Pending name"; Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.Cancel)); Click("NewLayerButton");
            Require(!project.CanUndo && Field<bool>(window, "_nameDirty") && Field<string>(window, "_layerId") == "", "Cancelled draft resolution partly created/selected a layer"); Set(window, "_nameDirty", false); Target();
        });
        Check("Duplicate layer names report an error without another source/history mutation", () =>
        {
            Options(); Click("NewLayerButton"); var before = project.GetPackagePartBytes(project.Slides.Single().PartName); Click("NewLayerButton");
            Require(project.Slides.Single().Layers.Count == 1 && before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)) && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible, "Duplicate name partly mutated the layer source"); Restore();
        });
        Check("New layer receives routed authored text and persists through independent Save Copy and Undo", () =>
        {
            Options("Learning activity"); Click("NewLayerButton"); Control<TabControl>(window, "InspectorTabs").SelectedItem = Control<TabItem>(window, "ObjectInspectorTab");
            Set(window, "_showCreationDialog", new Func<ObjectCreationDialog, bool?>(d => { d.ContentInput.Text = "Build content on this independent layer."; return d.TryCreate(); })); Click("NewTextButton"); Layout(window);
            var layer = project.Slides.Single().Layers.Single(); Require(layer.Objects.Single().Text.Contains("independent layer") && project.Slides.Single().Objects.Count == 0, "Routed text was added to the base slide");
            var saved = Path.Combine(temporary, "edited.story"); project.SaveCopy(saved); Require(StoryProject.Open(saved).Slides.Single().Layers.Single().Objects.Single().Text == layer.Objects.Single().Text, "Layer content not persisted");
            Capture(window, 1440, 900, Path.Combine(output, "new-layer-editor.png")); Click("UndoButton"); Click("UndoButton"); Require(project.Slides.Single().Layers.Count == 0 && !project.CanUndo && Hash(project.FilePath) == original, "Undo did not remove content and layer independently"); Restore();
        });
        Check("Layer command honors busy, pointer and course-map guards before opening options", () =>
        {
            var shows = 0; Set(window, "_showNewLayerDialog", new Func<NewLayerDialog, bool?>(_ => { shows++; return false; }));
            foreach (var flag in new[] { "_busy", "_dragInProgress", "_marqueeActive" }) { Set(window, flag, true); Click("NewLayerButton"); Set(window, flag, false); }
            Call(window, "SetWorkspaceMode", true); Click("NewLayerButton"); Call(window, "SetWorkspaceMode", false); Require(shows == 0 && !project.CanUndo, "Blocked layer command opened a dialog or changed history"); Call(window, "UpdateChrome");
        });
        Check("New layer action and layer list remain visible at the minimum editor size", () =>
        {
            Control<TabControl>(window, "InspectorTabs").SelectedItem = Control<TabItem>(window, "SlideInspectorTab"); Capture(window, 1080, 700, Path.Combine(output, "layer-minimum.png"));
            var button = Control<Button>(window, "NewLayerButton"); var right = button.TransformToAncestor((Visual)window.Content).Transform(new Point(button.ActualWidth, 0)).X;
            Require(button.ActualWidth > 50 && button.ActualHeight > 15 && right <= 1080 && Control<ListBox>(window, "LayerList").ActualHeight > 40, "Layer creation/list clipped at minimum size");
        });

        Check("Existing-layer dialog shows current values, validates names and has an accessible name field", () =>
        {
            var d = new LayerPropertiesDialog(new() { Name = "Existing", HideBaseObjects = true, PauseBaseTimeline = true });
            Require(d.NameInput.Text == "Existing" && d.HideBaseInput.IsChecked == true && d.PauseInput.IsChecked == true && !d.DurationInput.IsEnabled && d.SourceEvidenceText.Text.Contains("unavailable",StringComparison.OrdinalIgnoreCase)&&d.TransitionEvidenceText.Text.Contains("unavailable",StringComparison.OrdinalIgnoreCase), "Current properties, duration boundary or closed evidence boundary missing");
            d.NameInput.Text = " "; Require(!d.TryAccept() && d.Properties == null && d.NameInput.Text == " ", "Invalid name was consumed");
            d.NameInput.Text = "Updated"; Require(d.TryAccept() && d.Properties!.HideBaseObjects && AutomationProperties.GetName(d.NameInput) == "Layer name", "Valid properties/name not accepted");
            var durationDialog=new LayerPropertiesDialog(new(){Name="Timed"},null,5000);Require(durationDialog.DurationInput.Text=="5"&&durationDialog.DurationInput.IsEnabled&&AutomationProperties.GetName(durationDialog.DurationInput)=="Layer timeline duration in seconds","Mapped duration field was unavailable or inaccessible");durationDialog.DurationInput.Text="1.2345";Require(!durationDialog.TryAccept()&&durationDialog.DurationMilliseconds==null,"Sub-millisecond duration was accepted");durationDialog.Close();
            Capture(d, 510, 485, Path.Combine(output, "layer-properties-dialog.png")); d.Close();
        });
        Check("Actual properties button renames and changes visibility in one Undo while keeping the layer selected", () =>
        {
            Options(); Click("NewLayerButton"); var id = project.Slides.Single().Layers.Single().Id; var before = project.GetLayerProperties(project.Slides.Single(), id);var beforeDuration=project.GetLayerTimelineDuration(project.Slides.Single(),id);
            Set(window, "_showLayerPropertiesDialog", new Func<LayerPropertiesDialog, bool?>(d => { Require(d.SourceEvidenceText.Text.Contains("resetMode=auto",StringComparison.Ordinal)&&d.SourceEvidenceText.Text.Contains("seek=auto",StringComparison.Ordinal)&&d.SourceEvidenceText.Text.Contains("uninterpreted",StringComparison.OrdinalIgnoreCase)&&AutomationProperties.GetName(d.SourceEvidenceText)=="Stored layer revisit and seeking source evidence"&&AutomationProperties.GetHelpText(d.SourceEvidenceText).Contains("does not interpret",StringComparison.OrdinalIgnoreCase),"Layer Properties lost accessible explicitly uninterpreted source evidence");Require(d.TransitionEvidenceText.Text.Contains("0 attributes, 0 children",StringComparison.Ordinal)&&d.TransitionEvidenceText.Text.Contains("uninterpreted",StringComparison.OrdinalIgnoreCase)&&AutomationProperties.GetName(d.TransitionEvidenceText)=="Stored layer transition source evidence"&&AutomationProperties.GetHelpText(d.TransitionEvidenceText).Contains("does not interpret",StringComparison.OrdinalIgnoreCase),"Layer Properties lost accessible uninterpreted transition evidence");Require(d.DurationInput.IsEnabled&&d.DurationInput.Text=="8.5","Layer Properties lost the exact current duration");d.DurationInput.Text="6.5";d.NameInput.Text = "Edited details"; d.HideBaseInput.IsChecked = false; d.HideOthersInput.IsChecked = false; d.PauseInput.IsChecked = true; return d.TryAccept(); }));
            Require(Control<Button>(window, "LayerPropertiesButton").IsEnabled, "Properties button disabled for new mapped layer"); Click("LayerPropertiesButton");
            var changed = project.GetLayerProperties(project.Slides.Single(), id); Require(changed.Name == "Edited details" && !changed.HideBaseObjects && !changed.HideOtherLayers && changed.PauseBaseTimeline && project.GetLayerTimelineDuration(project.Slides.Single(),id)==6500&&Field<string>(window, "_layerId") == id, "Routed properties lost selected layer/settings/duration");
            Click("UndoButton"); Require(project.GetLayerProperties(project.Slides.Single(), id) == before&&project.GetLayerTimelineDuration(project.Slides.Single(),id)==beforeDuration, "Properties and duration were not one Undo"); Click("RedoButton"); Require(project.GetLayerProperties(project.Slides.Single(), id) == changed&&project.GetLayerTimelineDuration(project.Slides.Single(),id)==6500, "Property Redo lost settings/duration"); Restore();
        });
        Check("Cancelled properties dialog preserves an unapplied slide-name draft", () =>
        {
            Options(); Click("NewLayerButton"); Control<TextBox>(window, "SlideNameBox").Text = "Keep this property draft";
            Set(window, "_showLayerPropertiesDialog", new Func<LayerPropertiesDialog, bool?>(_ => false)); var before = project.GetPackagePartBytes(project.Slides.Single().PartName); Click("LayerPropertiesButton");
            Require(Field<bool>(window, "_nameDirty") && Control<TextBox>(window, "SlideNameBox").Text == "Keep this property draft" && before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)), "Cancelled properties consumed drafts/source"); Set(window, "_nameDirty", false); Restore();
        });
        Check("Draft cancellation prevents accepted layer properties from mutating source", () =>
        {
            Options(); Click("NewLayerButton"); var before = project.GetPackagePartBytes(project.Slides.Single().PartName);
            Control<TextBox>(window, "SlideNameBox").Text = "Pending draft"; Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.Cancel));
            Set(window, "_showLayerPropertiesDialog", new Func<LayerPropertiesDialog, bool?>(d => { d.NameInput.Text = "Do not apply"; return d.TryAccept(); })); Click("LayerPropertiesButton");
            Require(before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)) && Field<bool>(window, "_nameDirty"), "Cancelled draft partly changed layer properties"); Set(window, "_nameDirty", false); Restore();
        });
        Check("Base slide, busy/pointer and map guards prevent layer-properties dialogs", () =>
        {
            var shows = 0; Set(window, "_showLayerPropertiesDialog", new Func<LayerPropertiesDialog, bool?>(_ => { shows++; return false; }));
            Require(!Control<Button>(window, "LayerPropertiesButton").IsEnabled, "Base slide exposes properties editor"); Call(window, "LayerProperties_Click", window, new RoutedEventArgs());
            Options(); Click("NewLayerButton");
            foreach (var flag in new[] { "_busy", "_dragInProgress", "_marqueeActive" }) { Set(window, flag, true); Call(window, "LayerProperties_Click", window, new RoutedEventArgs()); Set(window, flag, false); }
            Call(window, "SetWorkspaceMode", true); Call(window, "LayerProperties_Click", window, new RoutedEventArgs()); Call(window, "SetWorkspaceMode", false);
            Require(shows == 0, "Blocked property command opened dialog"); Restore();
        });
        Check("Properties persist with authored content and remain visible at minimum editor size", () =>
        {
            Options(); Click("NewLayerButton"); var id = project.Slides.Single().Layers.Single().Id;
            project.CreateObject(project.Slides.Single(), new() { Text = "Keep authored layer content" }, id); Call(window, "RefreshProject", project.Slides.Single().PartName, "", id, -1);
            Set(window, "_showLayerPropertiesDialog", new Func<LayerPropertiesDialog, bool?>(d => { d.NameInput.Text = "Saved layer"; d.HideEndInput.IsChecked = true; return d.TryAccept(); })); Click("LayerPropertiesButton");
            var file = Path.Combine(temporary, "layer-properties.story"); project.SaveCopy(file); var reopened = StoryProject.Open(file); Require(reopened.GetLayerProperties(reopened.Slides.Single(), id).HideWhenFinished && reopened.Slides.Single().Layers.Single().Objects.Single().Text == "Keep authored layer content", "Property action lost saved content/settings");
            Control<TabControl>(window, "InspectorTabs").SelectedItem = Control<TabItem>(window, "SlideInspectorTab"); Capture(window, 1080, 700, Path.Combine(output, "layer-properties-minimum.png"));
            var button = Control<Button>(window, "LayerPropertiesButton"); var bounds = button.TransformToAncestor((Visual)window.Content).Transform(new Point(button.ActualWidth, button.ActualHeight));
            Require(button.ActualWidth > 80 && button.ActualHeight > 15 && bounds.X <= 1080 && bounds.Y <= 700 && Control<ListBox>(window, "LayerList").ActualHeight > 30, "Properties/list clipped at minimum size"); Restore();
        });


        Check("Real Up and Down actions retain layer selection through save and Undo/Redo", () =>
        {
            var a = project.CreateLayer(project.Slides.Single(), new() { Name = "First" }); var b = project.CreateLayer(project.Slides.Single(), new() { Name = "Second" }); var c = project.CreateLayer(project.Slides.Single(), new() { Name = "Third" });
            Target(); Call(window, "RefreshProject", project.Slides.Single().PartName, "", a.Id, -1);
            Require(!Control<Button>(window, "LayerDownButton").IsEnabled && Control<Button>(window, "LayerUpButton").IsEnabled, "First layer boundaries incorrect"); Click("LayerUpButton");
            Require(project.Slides.Single().Layers.Select(l => l.Id).SequenceEqual(new[] { b.Id, a.Id, c.Id }) && Field<string>(window, "_layerId") == a.Id, "Down lost source order/selection");
            var file = Path.Combine(temporary, "layer-order.story"); project.SaveCopy(file); Require(StoryProject.Open(file).Slides.Single().Layers[1].Id == a.Id, "Routed order not saved");
            Click("UndoButton"); Require(project.Slides.Single().Layers[0].Id == a.Id, "Order Undo failed"); Click("RedoButton"); Require(project.Slides.Single().Layers[1].Id == a.Id, "Order Redo failed"); Click("LayerDownButton"); Require(project.Slides.Single().Layers[0].Id == a.Id, "Up failed"); Restore();
        });
        Check("Ordering cancels when unapplied drafts are retained", () =>
        {
            var a = project.CreateLayer(project.Slides.Single(), new() { Name = "First" }); project.CreateLayer(project.Slides.Single(), new() { Name = "Second" }); Target(); Call(window, "RefreshProject", project.Slides.Single().PartName, "", a.Id, -1);
            var before = project.GetPackagePartBytes(project.Slides.Single().PartName); Control<TextBox>(window, "SlideNameBox").Text = "Keep ordering draft";
            Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.Cancel)); Click("LayerUpButton");
            Require(before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)) && Field<bool>(window, "_nameDirty") && Field<string>(window, "_layerId") == a.Id, "Draft cancellation partly reordered/selected layers"); Set(window, "_nameDirty", false); Restore();
        });
        Check("Base, boundary, busy/pointer and story-map ordering actions leave history untouched", () =>
        {
            var before = project.GetPackagePartBytes(project.Slides.Single().PartName); Click("LayerDownButton"); Click("LayerUpButton"); Require(!project.CanUndo && before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)), "Base layer reordered");
            var a = project.CreateLayer(project.Slides.Single(), new() { Name = "First" }); project.CreateLayer(project.Slides.Single(), new() { Name = "Second" }); Target(); Call(window, "RefreshProject", project.Slides.Single().PartName, "", a.Id, -1);
            before = project.GetPackagePartBytes(project.Slides.Single().PartName); Click("LayerDownButton");
            foreach (var flag in new[] { "_busy", "_dragInProgress", "_marqueeActive" }) { Set(window, flag, true); Click("LayerUpButton"); Set(window, flag, false); }
            Call(window, "SetWorkspaceMode", true); Click("LayerUpButton"); Call(window, "SetWorkspaceMode", false); Require(before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)), "Blocked order mutated source"); Restore();
        });
        Check("Layer ordering and properties controls fit the minimum editor and list remains usable", () =>
        {
            var a = project.CreateLayer(project.Slides.Single(), new() { Name = "First" }); var b = project.CreateLayer(project.Slides.Single(), new() { Name = "Second" }); Target(); Call(window, "RefreshProject", project.Slides.Single().PartName, "", b.Id, -1);
            Require(Control<Button>(window, "LayerDownButton").IsEnabled && !Control<Button>(window, "LayerUpButton").IsEnabled, "Last-layer boundaries incorrect");
            Control<TabControl>(window, "InspectorTabs").SelectedItem = Control<TabItem>(window, "SlideInspectorTab"); Capture(window, 1080, 700, Path.Combine(output, "layer-order-minimum.png"));
            foreach (var name in new[] { "LayerDownButton", "LayerUpButton", "LayerPropertiesButton" }) { var button = Control<Button>(window, name); var bounds = button.TransformToAncestor((Visual)window.Content).Transform(new Point(button.ActualWidth, button.ActualHeight)); Require(button.ActualWidth > 20 && bounds.X <= 1080 && bounds.Y <= 700, "Layer footer clipped: " + name); }
            Require(Control<ListBox>(window, "LayerList").ActualHeight > 30 && AutomationProperties.GetName(Control<Button>(window, "LayerDownButton")) == "Move selected layer down", "Layer list/accessibility unusable"); Restore();
        });


        Check("Actual Delete empty action returns to base, saves and restores the same layer with Undo/Redo", () =>
        {
            Options(); Click("NewLayerButton"); var layer = project.Slides.Single().Layers.Single(); Require(Control<Button>(window, "DeleteEmptyLayerButton").IsEnabled, "Empty layer deletion disabled"); Click("DeleteEmptyLayerButton");
            Require(project.Slides.Single().Layers.Count == 0 && Field<string>(window, "_layerId") == "", "Delete did not select base/remove layer"); var saved = Path.Combine(temporary, "deleted-layer.story"); project.SaveCopy(saved); Require(StoryProject.Open(saved).Slides.Single().Layers.Count == 0, "Deletion did not persist");
            Click("UndoButton"); Require(project.Slides.Single().Layers.Single().Id == layer.Id && project.Slides.Single().Layers.Single().MinimumTimelineMilliseconds == 8500, "Undo recreated a different layer"); Click("RedoButton"); Require(project.Slides.Single().Layers.Count == 0, "Delete Redo failed"); Restore();
        });
        Check("Delete empty disables for base/content and honors busy, pointer and map guards", () =>
        {
            Require(!Control<Button>(window, "DeleteEmptyLayerButton").IsEnabled, "Base layer deletion enabled"); Options(); Click("NewLayerButton"); var id = project.Slides.Single().Layers.Single().Id; var before = project.GetPackagePartBytes(project.Slides.Single().PartName);
            foreach (var flag in new[] { "_busy", "_dragInProgress", "_marqueeActive" }) { Set(window, flag, true); Click("DeleteEmptyLayerButton"); Set(window, flag, false); }
            Call(window, "SetWorkspaceMode", true); Click("DeleteEmptyLayerButton"); Call(window, "SetWorkspaceMode", false); Require(before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)), "Blocked delete changed source");
            project.CreateObject(project.Slides.Single(), new() { Text = "Keep content" }, id); Call(window, "RefreshProject", project.Slides.Single().PartName, "", id, -1); Require(!Control<Button>(window, "DeleteEmptyLayerButton").IsEnabled, "Layer with content enabled empty deletion"); Restore();
        });
        Check("Draft cancellation prevents empty-layer deletion and retains the selected source/draft", () =>
        {
            Options(); Click("NewLayerButton"); var id = project.Slides.Single().Layers.Single().Id; var before = project.GetPackagePartBytes(project.Slides.Single().PartName); Control<TextBox>(window, "SlideNameBox").Text = "Keep deletion draft";
            Set(window, "_askDraftResolution", new Func<string, MessageBoxResult>(_ => MessageBoxResult.Cancel)); Click("DeleteEmptyLayerButton"); Require(before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)) && Field<bool>(window, "_nameDirty") && Field<string>(window, "_layerId") == id, "Cancelled delete changed source/draft/selection"); Set(window, "_nameDirty", false); Restore();
        });
        Check("Referenced-layer deletion reports a preserving error and its footer fits the minimum editor", () =>
        {
            Options(); Click("NewLayerButton"); var id = project.Slides.Single().Layers.Single().Id; var story = XDocument.Parse(Encoding.UTF8.GetString(project.GetPackagePartBytes("story/story.xml")).TrimStart('\uFEFF')); story.Root!.Add(new XElement("future", new XAttribute("layerTarget", id)));
            project.ApplyPackageChanges(new Dictionary<string, byte[]> { ["story/story.xml"] = Encoding.UTF8.GetBytes(story.ToString(SaveOptions.DisableFormatting)) }, new Dictionary<string, byte[]>(), []); Call(window, "RefreshProject", project.Slides.Single().PartName, "", id, -1);
            var before = project.GetPackagePartBytes(project.Slides.Single().PartName); Click("DeleteEmptyLayerButton"); Require(before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)) && project.Slides.Single().Layers.Single().Id == id && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible, "Referenced delete lost layer or failed silently");
            Control<TabControl>(window, "InspectorTabs").SelectedItem = Control<TabItem>(window, "SlideInspectorTab"); Capture(window, 1080, 700, Path.Combine(output, "empty-layer-delete-minimum.png"));
            foreach (var name in new[] { "DeleteEmptyLayerButton", "LayerUpButton", "LayerDownButton", "LayerPropertiesButton" }) { var button = Control<Button>(window, name); var left = button.TransformToAncestor((Visual)window.Content).Transform(new Point(0,0)); var right = button.TransformToAncestor((Visual)window.Content).Transform(new Point(button.ActualWidth,button.ActualHeight)); Require(left.X >= 770 && right.X <=1080 && right.Y <=700 && button.ActualWidth >20, "Layer action footer clipped: " + name); } Restore();
        });


        Check("Actual Duplicate layer action copies authored objects/settings, selects copy and shares one Undo", () =>
        {
            Options(); Click("NewLayerButton"); var original = project.Slides.Single().Layers.Single(); project.CreateObject(project.Slides.Single(), new() { Text = "Duplicated lesson content", X = 80, Y = 60 }, original.Id); Call(window,"RefreshProject",project.Slides.Single().PartName,"",original.Id,-1);
            Require(Control<Button>(window,"DuplicateLayerButton").IsEnabled,"Independent layer duplicate disabled"); Click("DuplicateLayerButton"); var copy = project.Slides.Single().Layers.Single(l => l.Id != original.Id);
            Require(copy.Name == "Details copy" && copy.Objects.Single().Text == "Duplicated lesson content" && copy.Objects.Single().Id != project.Slides.Single().Layers.Single(l=>l.Id==original.Id).Objects.Single().Id && Field<string>(window,"_layerId")==copy.Id,"Routed clone lost content/identity/selection");
            var file=Path.Combine(temporary,"duplicated-layer.story");project.SaveCopy(file);Require(StoryProject.Open(file).Slides.Single().Layers.Count==2,"Layer duplicate not saved");Click("UndoButton");Require(project.Slides.Single().Layers.Count==1 && project.Slides.Single().Layers.Single().Id==original.Id,"Duplicate not one Undo");Click("RedoButton");Require(project.Slides.Single().Layers.Any(l=>l.Id==copy.Id),"Duplicate Redo regenerated identity");Restore();
        });
        Check("Duplicate layer cancellation keeps drafts and selected source without inserting anything", () =>
        {
            Options();Click("NewLayerButton");var id=project.Slides.Single().Layers.Single().Id;var before=project.GetPackagePartBytes(project.Slides.Single().PartName);Control<TextBox>(window,"SlideNameBox").Text="Keep clone draft";
            Set(window,"_askDraftResolution",new Func<string,MessageBoxResult>(_=>MessageBoxResult.Cancel));Click("DuplicateLayerButton");Require(before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)) && Field<bool>(window,"_nameDirty") && Field<string>(window,"_layerId")==id,"Cancelled clone changed source/draft/selection");Set(window,"_nameDirty",false);Restore();
        });
        Check("Base, unsupported backgrounds and busy/pointer/map guards do not duplicate layers", () =>
        {
            Require(!Control<Button>(window,"DuplicateLayerButton").IsEnabled,"Base duplicate enabled");Options();Click("NewLayerButton");var id=project.Slides.Single().Layers.Single().Id;var before=project.GetPackagePartBytes(project.Slides.Single().PartName);
            foreach(var flag in new[]{"_busy","_dragInProgress","_marqueeActive"}){Set(window,flag,true);Click("DuplicateLayerButton");Set(window,flag,false);}Call(window,"SetWorkspaceMode",true);Click("DuplicateLayerButton");Call(window,"SetWorkspaceMode",false);Require(before.SequenceEqual(project.GetPackagePartBytes(project.Slides.Single().PartName)),"Blocked duplicate changed source");
            var part=project.Slides.Single().PartName;var xml=XDocument.Parse(Encoding.UTF8.GetString(project.GetPackagePartBytes(part)).TrimStart('\uFEFF'));xml.Descendants().Single(e=>e.Name.LocalName=="sldLayer").Element("bg")!.Element("lineStyle")!.SetAttributeValue("w","17");project.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,Encoding.UTF8.GetBytes(xml.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",part,"",id,-1);Require(!Control<Button>(window,"DuplicateLayerButton").IsEnabled,"Unmapped background duplicate enabled");Restore();
        });
        Check("Duplicate/New layer header and footer remain accessible and fit minimum editor size", () =>
        {
            Options();Click("NewLayerButton");var id=project.Slides.Single().Layers.Single().Id;project.CreateObject(project.Slides.Single(),new(){Text="Layer copy at minimum layout"},id);Call(window,"RefreshProject",project.Slides.Single().PartName,"",id,-1);Click("DuplicateLayerButton");
            Control<TabControl>(window,"InspectorTabs").SelectedItem=Control<TabItem>(window,"SlideInspectorTab");Capture(window,1080,700,Path.Combine(output,"layer-duplicate-minimum.png"));
            foreach(var name in new[]{"DuplicateLayerButton","NewLayerButton","DeleteEmptyLayerButton","LayerUpButton","LayerDownButton","LayerPropertiesButton"}){var button=Control<Button>(window,name);var left=button.TransformToAncestor((Visual)window.Content).Transform(new Point(0,0));var right=button.TransformToAncestor((Visual)window.Content).Transform(new Point(button.ActualWidth,button.ActualHeight));Require(left.X>=770 && right.X<=1080 && right.Y<=700 && button.ActualWidth>20,"Layer control clipped: "+name);}
            Require(AutomationProperties.GetName(Control<Button>(window,"DuplicateLayerButton"))=="Duplicate selected independent layer","Duplicate accessible name missing");Restore();
        });

        Require(Hash(project.FilePath) == original, "Original project changed");
        var report = new { timestamp_utc = DateTimeOffset.UtcNow, app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = Cases.Count - _failed, failed = _failed, cases = Cases,
            scope = "Real WPF dialog/routed layer creation, drafts, selected scope, independent timeline, object creation, save/history, guards, accessible labels and minimum layout. Live OS and native acceptance are separate." };
        CorpusPaths.WriteAllText(Path.Combine(root, "docs/layer-creation-ui-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        Set(window, "_allowClose", true); window.Close(); app.Shutdown(); if (_failed == 0) Directory.Delete(temporary, true); Console.WriteLine(JsonSerializer.Serialize(report)); return _failed == 0 ? 0 : 1;
    }
    private static void Set(MainWindow w, string n, object v) => typeof(MainWindow).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(w, v);
    private static T Field<T>(MainWindow w, string n) => (T)typeof(MainWindow).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(w)!;
    private static object? Call(MainWindow w, string n, params object?[] v) => typeof(MainWindow).GetMethod(n, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(w, v);
    private static T Control<T>(MainWindow w, string n) where T : class => (T)w.FindName(n);
    private static string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    private static void Check(string n, Action a) { try { a(); Cases.Add(new { name = n, passed = true }); } catch (Exception e) { _failed++; Cases.Add(new { name = n, passed = false, detail = e.ToString() }); } }
    private static void Layout(Window w) { var c = (FrameworkElement)w.Content; c.Measure(new Size(w.Width, w.Height)); c.Arrange(new Rect(0, 0, w.Width, w.Height)); c.UpdateLayout(); var f = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => f.Continue = false)); Dispatcher.PushFrame(f); c.UpdateLayout(); }
    private static void Capture(Window w, int width, int height, string path)
    {
        w.Width = width; w.Height = height; Layout(w); var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); var bg = new DrawingVisual(); using (var dc = bg.RenderOpen()) dc.DrawRectangle(w.Background, null, new Rect(0, 0, width, height)); bitmap.Render(bg); bitmap.Render((Visual)w.Content); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using var file = File.Create(path); png.Save(file);
    }
}
