using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using TramaRamo.App;
using TramaRamo.Core;

internal static class ArrangementChecks
{
    private static readonly List<object> Cases = []; private static int _failures;
    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
        var output = Path.Combine(root, "check-results", "arrangement-ui-v012"); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"; XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var xml = XDocument.Load(Path.Combine(root, "src", "TramaRamo.App", "App.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), xml.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
        var fixture = Path.Combine(root, "check-results", "arrangement-v012", "fixture.story"); var before = Hash(fixture);
        var project = StoryProject.Open(fixture); var window = new MainWindow { Width = 1440, Height = 1000 };
        string? clipboardJson=null;string clipboardText="";
        Action<string,string> writeClipboard=(json,text)=>{clipboardJson=json;clipboardText=text;};
        typeof(MainWindow).GetField("_readObjectClipboard",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,new Func<string?>(()=>clipboardJson));
        typeof(MainWindow).GetField("_writeObjectClipboard",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,writeClipboard);
        Call(window, "ApplyProject", project); Call(window, "SetWorkspaceMode", false); Control<TabControl>(window, "InspectorTabs").SelectedIndex = 1; Layout(window);
        StoryObject Item(string id) => project.Slides[0].Objects.Single(o => o.Id == id);
        void Select(params string[] ids) { Call(window, "SetObjectSelection", ids, ids.LastOrDefault()); Layout(window); }
        string[] Selected() => Field<List<string>>(window, "_selectedObjectIds").ToArray();
        void Restore() { while (project.CanUndo) project.Undo(); Call(window, "RefreshProject", null, null, null, null); Layout(window); }
        Check("Stage Ctrl/Shift selection toggles items and safely disables individual editing", () =>
        {
            Call(window, "SelectStageObject", "A", ModifierKeys.None, false);
            Call(window, "SelectStageObject", "B", ModifierKeys.Control, false);
            Call(window, "SelectStageObject", "C", ModifierKeys.Shift, false); Layout(window);
            Require(Selected().SequenceEqual(new[] { "A", "B", "C" }) && Field<StoryObject>(window, "_object").Id == "C", "Additive stage selection or primary object wrong");
            Require(Control<StackPanel>(window, "TextPropertiesPanel").Visibility == Visibility.Collapsed && !Control<TextBox>(window, "TextEditor").IsEnabled, "Multi-selection exposes accidental single-object text editing");
            Require(Control<Expander>(window, "ArrangementExpander").IsExpanded && Control<UniformGrid>(window, "DistributionPanel").IsEnabled, "Group arrangement controls unavailable");
            Call(window, "SelectStageObject", "B", ModifierKeys.Control, false); Require(Selected().SequenceEqual(new[] { "A", "C" }), "Ctrl toggle did not remove selected object");
            Call(window, "SelectStageObject", "A", ModifierKeys.None, true);
            Require(Selected().Last() == "A" && Field<StoryObject>(window, "_object").Id == "A", "Clicking a selected member did not update the size reference consistently");
        });
        Check("Native extended object-list events retain selection and latest queued state", () =>
        {
            Select("A"); var list = Control<ListBox>(window, "ObjectList");
            Require(list.SelectionMode == SelectionMode.Extended, "Object list is not extended-selection");
            object Choice(string id) => list.Items.Cast<object>().Single(c => ((StoryObject)c.GetType().GetProperty("Item")!.GetValue(c)!).Id == id);
            list.SelectedItems.Clear(); list.SelectedItems.Add(Choice("A")); Layout(window);
            Require(Selected().SequenceEqual(new[] { "A" }), "Older empty-selection callback overrode latest native selection");
            list.SelectedItems.Add(Choice("B")); list.SelectedItems.Add(Choice("C")); Layout(window);
            Require(Selected().SequenceEqual(new[] { "A", "B", "C" }) && list.SelectedItems.Count == 3, "Extended-selection callbacks lost items");
        });
        Check("Timeline Shift range selection uses a stable anchor and highlights every selected track", () =>
        {
            Call(window, "SelectTimelineObject", "A", ModifierKeys.None);
            Call(window, "SelectTimelineObject", "C", ModifierKeys.Shift); Layout(window);
            Require(Selected().SequenceEqual(new[] { "A", "B", "C" }), "Timeline range skipped intermediate objects");
            Call(window, "SelectTimelineObject", "B", ModifierKeys.Shift); Layout(window);
            Require(Selected().SequenceEqual(new[] { "A", "B" }), "Shift range did not retain its original anchor");
            Require(Control<StackPanel>(window, "TextPropertiesPanel").Visibility == Visibility.Collapsed, "Range selection exposed individual text editor");
        });
        Check("Selection alignment commits one action and retains selected identities through undo/redo", () =>
        {
            Select("A", "B", "C"); Control<CheckBox>(window, "AlignToSlideCheck").IsChecked = false;
            Call(window, "AlignObject_Click", new Button { Tag = "Right" }, new RoutedEventArgs()); Layout(window);
            Require(new[] { "A", "B", "C" }.All(id => Math.Abs(Item(id).X + Item(id).Width - 200) < .00001), "Selection right alignment differs from selection bounds");
            Require(Selected().SequenceEqual(new[] { "A", "B", "C" }) && Control<ListBox>(window, "ObjectList").SelectedItems.Count == 3, "Applying arrangement lost selection");
            project.Undo(); Call(window, "RefreshProject", null, null, null, null); Layout(window);
            Require(Item("A").X == 10 && Item("B").X == 70 && !project.CanUndo && Selected().Length == 3, "Undo was not atomic or lost selection");
            project.Redo(); Call(window, "RefreshProject", null, null, null, null); Require(Item("A").X == 180 && Selected().Length == 3, "Redo failed"); Restore();
        });
        Check("Slide reference, distribution and last-selected size matching are wired to real commands", () =>
        {
            Select("A", "B", "C"); Control<CheckBox>(window, "AlignToSlideCheck").IsChecked = true;
            Call(window, "AlignObject_Click", new Button { Tag = "Bottom" }, new RoutedEventArgs()); Require(Item("A").Y == 530 && Item("C").Y == 500, "Slide alignment ignored reference option"); Restore();
            Select("A", "B", "C"); Call(window, "DistributeObjects_Click", new Button { Tag = "Horizontal" }, new RoutedEventArgs());
            Require(Math.Abs((Item("B").X - 30) - (190 - Item("B").X - 30)) < .00001, "Horizontal gaps not equal"); Restore();
            Select("A", "C", "B"); Call(window, "MatchObjectSize_Click", new Button { Tag = "Both" }, new RoutedEventArgs());
            Require(Item("A").Width == 30 && Item("C").Height == 20, "Last-selected size matching ignored selection order"); Restore();
        });
        Check("Stacking commands update stage and list order and preserve the selected block", () =>
        {
            Select("C", "A"); Call(window, "OrderObjects_Click", new Button { Tag = "Front" }, new RoutedEventArgs()); Layout(window);
            var frames = Control<Canvas>(window, "Stage").Children.OfType<Border>().Where(b => b.Tag is StoryObject).Select(b => ((StoryObject)b.Tag).Id).ToArray();
            Require(frames.TakeLast(2).SequenceEqual(new[] { "A", "C" }), "Stage does not reflect source stacking order");
            var list = Control<ListBox>(window, "ObjectList").Items.Cast<object>().Select(c => ((StoryObject)c.GetType().GetProperty("Item")!.GetValue(c)!).Id).ToArray();
            Require(list.TakeLast(2).SequenceEqual(new[] { "A", "C" }) && Selected().SequenceEqual(new[] { "C", "A" }), "List order or selection identities changed");
            var destination = Path.Combine(output, "ordered.story"); project.SaveCopy(destination, true);
            Require(StoryProject.Open(destination).Slides[0].Objects.TakeLast(2).Select(o => o.Id).SequenceEqual(new[] { "A", "C" }), "Desktop stacking failed save/reopen"); Restore();
        });
        Check("Multiple outlines are shown and resize handles stay limited to one object", () =>
        {
            Select("A", "B", "C");
            foreach (var id in Selected())
            {
                var frame = Control<Canvas>(window, "Stage").Children.OfType<Border>().Single(b => b.Tag is StoryObject o && o.Id == id);
                Require(((Grid)frame.Child).Children.OfType<Border>().Any(b => b.Visibility == Visibility.Visible), "Missing selected outline");
                Require(((Grid)frame.Child).Children.OfType<Thumb>().All(t => t.Visibility == Visibility.Collapsed), "Multi-selection exposed individual resize handle");
            }
            Select("A"); var single = Control<Canvas>(window, "Stage").Children.OfType<Border>().Single(b => b.Tag is StoryObject o && o.Id == "A");
            Require(((Grid)single.Child).Children.OfType<Thumb>().Single().Visibility == Visibility.Visible, "Single selection did not restore resize handle");
        });
        Check("Read-only members disable arrangement and layer changes cannot retain foreign selection", () =>
        {
            Select("A", "child"); Require(!Control<UniformGrid>(window, "PlacementPanel").IsEnabled && !Control<UniformGrid>(window, "OrderPanel").IsEnabled, "Mixed read-only selection exposed arrangement");
            Call(window, "SetSlide", project.Slides[0], "layer", "layer-object", 0); Layout(window);
            Require(Selected().SequenceEqual(new[] { "layer-object" }) && Field<string>(window, "_selectionLayer") == "layer", "Layer navigation retained base selection");
            Call(window, "SetSlide", project.Slides[0], "", "A", 0); Layout(window);
        });
        Check("Marquee geometry selects fully contained objects and selection controls do not mutate source", () =>
        {
            var inside = (string[])Call(window, "ObjectsInsideSelection", new Rect(0, 0, 35, 35))!;
            Require(inside.SequenceEqual(new[] { "A" }), "Marquee did not use complete containment");
            inside = (string[])Call(window, "ObjectsInsideSelection", new Rect(15, 20, 10, 10))!;
            Require(!inside.Contains("A"), "Partial overlap selected an object");
            Call(window, "SelectAllObjects_Click", window, new RoutedEventArgs()); Require(Selected().Length > 3, "Select all failed");
            Call(window, "ClearObjectSelection_Click", window, new RoutedEventArgs()); Require(Selected().Length == 0 && Field<StoryObject?>(window, "_object") == null, "Clear selection failed");
            Require(before == Hash(fixture) && project.PendingChanges == 0, "Selection or tests modified source content");
        });
        Select("A", "B", "C"); Layout(window); Capture(window, Path.Combine(output, "multi-object-arrangement.png"));
        Check("Copy and repeated Paste buttons preserve source and select independent new objects", () =>
        {
            Restore();Select("A","B");var count=project.Slides[0].Objects.Count;
            Control<Button>(window,"CopyObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(window);
            Require(clipboardJson!=null && clipboardText.Contains("A") && !project.CanUndo && Control<Button>(window,"PasteObjectsButton").IsEnabled,"Copy changed history or did not prepare paste");
            Control<Button>(window,"PasteObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(window);var first=Selected();
            Require(first.Length==2 && first.Select(Item).Select(o=>o.X).SequenceEqual(new[]{30d,90d}) && project.Slides[0].Objects.Count==count+2,"First object paste differs");
            Control<Button>(window,"PasteObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(window);
            Require(Selected().All(id=>!first.Contains(id)) && Selected().Select(Item).Select(o=>o.X).SequenceEqual(new[]{50d,110d}),"Repeated paste reused IDs or failed to offset");
            Capture(window,Path.Combine(output,"clipboard-paste-selection.png"));Restore();
        });
        Check("Cut rolls back on clipboard write failure and successful cut/paste each undo once", () =>
        {
            Select("A");var count=project.Slides[0].Objects.Count;var old=clipboardJson;var redo=project.CanRedo;
            typeof(MainWindow).GetField("_writeObjectClipboard",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,new Action<string,string>((_,_)=>throw new IOException("Clipboard is locked")));
            Control<Button>(window,"CutObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(window);
            Require(project.Slides[0].Objects.Count==count && project.PendingChanges==0 && project.CanRedo==redo && Selected().SequenceEqual(new[]{"A"}) && clipboardJson==old,"Clipboard failure lost source, selection or Redo");
            Require(Control<FrameworkElement>(window,"ErrorBanner").Visibility==Visibility.Visible,"Failed cut did not expose its retry error");Call(window,"DismissError_Click",window,new RoutedEventArgs());
            typeof(MainWindow).GetField("_writeObjectClipboard",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,writeClipboard);
            Control<Button>(window,"CutObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(window);Require(!project.Slides[0].Objects.Any(o=>o.Id=="A") && Selected().Length==0,"Successful cut retained its source selection");
            Control<Button>(window,"PasteObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(window);var moved=Selected().Single();Require(Item(moved).Name=="A" && Item(moved).X==10,"Cut paste changed name or position");
            Call(window,"Undo_Click",window,new RoutedEventArgs());Layout(window);Require(project.Slides[0].Objects.Count==count-1,"Paste Undo also restored Cut");Call(window,"Undo_Click",window,new RoutedEventArgs());Layout(window);Require(Item("A").X==10 && !project.CanUndo,"Cut Undo required extra steps");Restore();
        });
        Check("Object clipboard pastes into an empty selected slide and the real text editor can edit it", () =>
        {
            Select("A");Control<Button>(window,"CopyObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            const string rootPart="story/story.xml",relsPart="story/_rels/story.xml.rels",newPart="story/slides/clipboard-check.xml";
            var xml=XDocument.Parse(System.Text.Encoding.UTF8.GetString(project.GetPackagePartBytes(rootPart)));var list=xml.Descendants().First(e=>e.Name.LocalName=="sldIdLst");list.Add(new XElement(list.Elements().First().Name,"clipboard-new"));
            var rels=XDocument.Parse(System.Text.Encoding.UTF8.GetString(project.GetPackagePartBytes(relsPart)));rels.Root!.Add(new XElement(rels.Root.Name.Namespace+"Relationship",new XAttribute("Id","clipboard-new"),new XAttribute("Target","slides/clipboard-check.xml"),new XAttribute("Type","urn:test:slide")));
            project.ApplyPackageChanges(new Dictionary<string,byte[]>{{rootPart,System.Text.Encoding.UTF8.GetBytes(xml.ToString())},{relsPart,System.Text.Encoding.UTF8.GetBytes(rels.ToString())}},new Dictionary<string,byte[]>{{newPart,System.Text.Encoding.UTF8.GetBytes("<sld xmlns='urn:clipboard:target' g='clipboard-slide' name='Clipboard destination'><shapeLst/></sld>")}},Array.Empty<string>());
            Call(window,"RefreshProject",newPart,null,"",null);Layout(window);Require(Control<Button>(window,"PasteObjectsButton").IsEnabled,"Empty target did not enable paste");
            Require(Control<TextBlock>(window,"ProjectCounts").Text.Contains("2 slides") && Control<TextBlock>(window,"SourceVersion").Text.Contains(project.EntryCount+" package parts"),"Structural sidebar counts did not refresh");
            Control<Button>(window,"PasteObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(window);var pasted=Field<StoryObject>(window,"_object");Require(pasted.PartName==newPart && pasted.Text=="A","Paste did not target selected slide");
            Control<TextBox>(window,"TextEditor").Text="Pasted across slides";Control<Button>(window,"ApplyTextButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(window);
            Require(project.Slides.Single(s=>s.PartName==newPart).Objects.Single().Text=="Pasted across slides" && Item("A").Text=="A","Pasted object's editor affected source");Capture(window,Path.Combine(output,"clipboard-cross-slide-editor.png"));Restore();
            Require(Control<TextBlock>(window,"ProjectCounts").Text.Contains("1 slide") && Control<TextBlock>(window,"SourceVersion").Text.Contains(project.EntryCount+" package parts"),"Structural Undo left stale sidebar counts");
        });
        Check("Referenced Cut leaves both source and the prior clipboard intact", () =>
        {
            Select("A");var old=clipboardJson;var part=project.Slides[0].PartName;var xml=XDocument.Parse(System.Text.Encoding.UTF8.GetString(project.GetPackagePartBytes(part)));xml.Root!.Add(new XElement("sourceReference",new XAttribute("target","A")));
            project.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,System.Text.Encoding.UTF8.GetBytes(xml.ToString())}},new Dictionary<string,byte[]>(),Array.Empty<string>());Call(window,"RefreshProject",part,"A","",-1);Layout(window);var changes=project.PendingChanges;
            Control<Button>(window,"CutObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(window);
            Require(clipboardJson==old && project.PendingChanges==changes && Item("A").Text=="A" && Selected().SequenceEqual(new[]{"A"}),"Referenced Cut changed source or clipboard");Call(window,"DismissError_Click",window,new RoutedEventArgs());Restore();
        });
        Check("Clipboard keys leave text focus alone and reject stale or malformed external data", () =>
        {
            Select("A");var count=project.Slides[0].Objects.Count;
            foreach(var key in new[]{Key.C,Key.X,Key.V})Require(!(bool)Call(window,"HandleObjectStructureKey",key,ModifierKeys.Control,false)!,"Text shortcut was intercepted: "+key);
            Require((bool)Call(window,"HandleObjectStructureKey",Key.C,ModifierKeys.Control,true)! && clipboardJson!=null,"Object Ctrl+C failed");var valid=clipboardJson;
            clipboardJson=null;Call(window,"PasteObjects_Click",window,new RoutedEventArgs());Layout(window);Require(project.Slides[0].Objects.Count==count && !Control<Button>(window,"PasteObjectsButton").IsEnabled,"Old object clipboard pasted after external replacement");
            clipboardJson="{malformed}";Call(window,"RefreshObjectClipboard");Require(!Control<Button>(window,"PasteObjectsButton").IsEnabled && !project.CanUndo,"Malformed clipboard changed source");
            clipboardJson=valid;Call(window,"RefreshObjectClipboard");Require(Control<Button>(window,"PasteObjectsButton").IsEnabled,"Valid clipboard did not recover after malformed data");Restore();
        });
        Check("Duplicate and Delete buttons use real source actions with selected new identities", () =>
        {
            Restore(); Select("A","B"); var originalCount=project.Slides[0].Objects.Count;
            Require(Control<Button>(window,"DuplicateObjectsButton").IsEnabled && Control<Button>(window,"DeleteObjectsButton").IsEnabled,"Simple-object actions are disabled");
            Control<Button>(window,"DuplicateObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window);
            var ids=Selected();Require(ids.Length==2 && ids.All(id=>id!="A" && id!="B") && project.Slides[0].Objects.Count==originalCount+2,"Duplicate did not select both new objects");
            Require(ids.Select(Item).Select(o=>o.X).SequenceEqual(new[]{30d,90d}),"Duplicate did not apply its visible offset");
            Capture(window,Path.Combine(output,"duplicate-selection.png"));
            Control<Button>(window,"DeleteObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window);
            Require(project.Slides[0].Objects.Count==originalCount && Selected().Length==0 && project.PendingChanges==0,"Delete left clones, stale selection or source changes");
            Call(window,"Undo_Click",window,new RoutedEventArgs());Layout(window);Require(ids.All(id=>project.Slides[0].Objects.Any(o=>o.Id==id)),"Editor Undo did not restore deleted clones");
            Call(window,"Undo_Click",window,new RoutedEventArgs());Layout(window);Require(project.Slides[0].Objects.Count==originalCount && !project.CanUndo,"Duplicate was not one Undo action");Restore();
        });
        Check("Referenced deletion retains the editor selection, Redo branch and an actionable error", () =>
        {
            Select("A");var part=project.Slides[0].PartName;
            var xml=XDocument.Parse(System.Text.Encoding.UTF8.GetString(project.GetPackagePartBytes(part)));xml.Root!.Add(new XElement("sourceReference",new XAttribute("target","A")));
            project.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,System.Text.Encoding.UTF8.GetBytes(xml.ToString())}},new Dictionary<string,byte[]>(),Array.Empty<string>());
            project.UpdateText(Item("B"),"Transient redo");project.Undo();Call(window,"RefreshProject",part,"A","",-1);Layout(window);var count=project.Slides[0].Objects.Count;var changes=project.PendingChanges;
            Control<Button>(window,"DeleteObjectsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(window);
            Require(project.Slides[0].Objects.Count==count && project.PendingChanges==changes && project.CanRedo && Selected().SequenceEqual(new[]{"A"}),"Rejected deletion lost objects/selection/history");
            Require(Control<FrameworkElement>(window,"ErrorBanner").Visibility==Visibility.Visible && Control<TextBlock>(window,"ErrorText").Text.Contains("referenced"),"Reference failure did not explain the blocked action");
            Capture(window,Path.Combine(output,"referenced-delete-retained.png"));Call(window,"DismissError_Click",window,new RoutedEventArgs());Restore();
        });
        Check("Object structural shortcuts respect editing focus, modifiers and busy state", () =>
        {
            Select("A");var count=project.Slides[0].Objects.Count;
            Require(!(bool)Call(window,"HandleObjectStructureKey",Key.D,ModifierKeys.Control,false)! && project.Slides[0].Objects.Count==count,"Text-editor Ctrl+D was intercepted");
            Require(!(bool)Call(window,"HandleObjectStructureKey",Key.Delete,ModifierKeys.None,false)!,"Text-editor Delete was intercepted");
            Require(!(bool)Call(window,"HandleObjectStructureKey",Key.D,ModifierKeys.Control|ModifierKeys.Alt,true)!,"Alt-modified shortcut was intercepted");
            Require((bool)Call(window,"HandleObjectStructureKey",Key.D,ModifierKeys.Control,true)! && project.Slides[0].Objects.Count==count+1 && Selected().Length==1,"Stage Ctrl+D did not duplicate");
            Require((bool)Call(window,"HandleObjectStructureKey",Key.Delete,ModifierKeys.None,true)! && project.Slides[0].Objects.Count==count,"Stage Delete did not remove the new clone");
            Require(!(bool)Call(window,"HandleObjectStructureKey",Key.Delete,ModifierKeys.None,true)!,"Empty stage selection intercepted Delete");Restore();Select("A");
            foreach(var flag in new[]{"_busy","_dragInProgress","_marqueeActive"})
            {
                typeof(MainWindow).GetField(flag,BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,true);Call(window,"UpdateChrome");
                Require(!Control<Button>(window,"DuplicateObjectsButton").IsEnabled && !Control<Button>(window,"DeleteObjectsButton").IsEnabled && !(bool)Call(window,"HandleObjectStructureKey",Key.D,ModifierKeys.Control,true)! && project.Slides[0].Objects.Count==count,"Active input state accepted a structural action: "+flag);
                typeof(MainWindow).GetField(flag,BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,false);Call(window,"UpdateChrome");
            }
        });
        Check("Unsupported interaction ownership disables structural object controls", () =>
        {
            var readOnly=project.Slides[0].Objects.First(o=>!project.CanDuplicateObjects(new[]{o}));Select(readOnly.Id);
            Require(!Control<Button>(window,"DuplicateObjectsButton").IsEnabled && !Control<Button>(window,"DeleteObjectsButton").IsEnabled && !Control<Button>(window,"CopyObjectsButton").IsEnabled && !Control<Button>(window,"CutObjectsButton").IsEnabled,"Unsupported source exposed a structural control");Restore();
        });
        Check("Structural insertion refreshes stage, selection and the existing Undo/Redo controls", () =>
        {
            Restore(); Select("A", "B"); var part=project.Slides[0].PartName;
            var xml=XDocument.Parse(System.Text.Encoding.UTF8.GetString(project.GetPackagePartBytes(part)));
            xml.Root!.Element("shapeLst")!.AddFirst(XElement.Parse("<textBox g='NEW' name='Inserted object' zOrder='9'><loc l='320' t='120' r='500' b='170'/><text>Inserted editor object</text><plain>Inserted editor object</plain></textBox>"));
            project.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,System.Text.Encoding.UTF8.GetBytes(xml.ToString())}},new Dictionary<string,byte[]>(),Array.Empty<string>());
            Call(window,"RefreshProject",null,null,null,null); Layout(window);
            Require(Selected().SequenceEqual(new[]{"A","B"}) && Control<Canvas>(window,"Stage").Children.OfType<Border>().Any(b=>b.Tag is StoryObject o && o.Id=="NEW"),"Insertion lost selection or stage object");
            Call(window,"Undo_Click",window,new RoutedEventArgs()); Layout(window); Require(!project.Slides[0].Objects.Any(o=>o.Id=="NEW") && Selected().Length==2,"Editor Undo did not restore structure/selection");
            Call(window,"Redo_Click",window,new RoutedEventArgs()); Layout(window); Select("NEW");
            Require(Control<TextBox>(window,"TextEditor").Text=="Inserted editor object","New object's actual editor was unavailable");
            Control<TextBox>(window,"TextEditor").Text="Edited inserted object"; Control<Button>(window,"ApplyTextButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(Item("NEW").Text=="Edited inserted object","Inserted object's editor Apply failed");
            Capture(window,Path.Combine(output,"structural-object-editor.png")); Restore();
        });
        Check("Removing a selected object clears stale editor ownership and Undo restores it", () =>
        {
            Select("A"); var part=project.Slides[0].PartName;
            var xml=XDocument.Parse(System.Text.Encoding.UTF8.GetString(project.GetPackagePartBytes(part)));
            xml.Root!.Element("shapeLst")!.Elements().Single(e=>(string?)e.Attribute("g")=="A").Remove();
            project.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,System.Text.Encoding.UTF8.GetBytes(xml.ToString())}},new Dictionary<string,byte[]>(),Array.Empty<string>());
            Call(window,"RefreshProject",null,null,null,null); Layout(window);
            Require(!Selected().Contains("A") && Field<StoryObject?>(window,"_object")?.Id!="A","Removed object's stale editor remained selected");
            Call(window,"Undo_Click",window,new RoutedEventArgs()); Layout(window); Select("A");
            Require(Field<StoryObject>(window,"_object").Id=="A" && !project.CanUndo,"Structural Undo failed to restore object ownership"); Restore();
        });
        Check("Added slide selection falls back safely when the editor undoes its package transaction", () =>
        {
            var originalPart=project.Slides[0].PartName;
            const string rootPart="story/story.xml",relsPart="story/_rels/story.xml.rels",newPart="story/slides/structural-check.xml";
            var xml=XDocument.Parse(System.Text.Encoding.UTF8.GetString(project.GetPackagePartBytes(rootPart)));
            var list=xml.Descendants().First(e=>e.Name.LocalName=="sldIdLst"); list.Add(new XElement(list.Elements().First().Name,"structural-new"));
            var rels=XDocument.Parse(System.Text.Encoding.UTF8.GetString(project.GetPackagePartBytes(relsPart)));
            var ns=rels.Root!.Name.Namespace; rels.Root.Add(new XElement(ns+"Relationship",new XAttribute("Id","structural-new"),new XAttribute("Target","slides/structural-check.xml"),new XAttribute("Type","urn:test:slide")));
            project.ApplyPackageChanges(new Dictionary<string,byte[]>{{rootPart,System.Text.Encoding.UTF8.GetBytes(xml.ToString())},{relsPart,System.Text.Encoding.UTF8.GetBytes(rels.ToString())}},new Dictionary<string,byte[]>{{newPart,System.Text.Encoding.UTF8.GetBytes("<sld g='structural-slide' name='Structural slide'><shapeLst/></sld>")}},Array.Empty<string>());
            Call(window,"RefreshProject",newPart,null,"",null); Layout(window); Require(Field<StorySlide>(window,"_slide").PartName==newPart,"Added slide selection unavailable");
            Call(window,"Undo_Click",window,new RoutedEventArgs()); Layout(window);
            Require(Field<StorySlide>(window,"_slide").PartName==originalPart && !project.Slides.Any(s=>s.PartName==newPart),"Removed slide left stale selection");
            Call(window,"Redo_Click",window,new RoutedEventArgs()); Layout(window); Require(project.Slides.Any(s=>s.PartName==newPart),"Added slide Redo failed"); Restore();
        });
        var groupFixture = Path.Combine(root, "check-results", "groups-v012", "fixture.story"); var groupProject = StoryProject.Open(groupFixture);
        Check("Existing groups expose whole-group selection including hidden nested members", () =>
        {
            Call(window, "ApplyProject", groupProject); Call(window, "SetWorkspaceMode", false);
            Call(window, "SetSlide", groupProject.Slides[0], "", "B", -1); Control<TabControl>(window, "InspectorTabs").SelectedIndex = 1; Layout(window);
            Require(Control<Border>(window, "GroupSelectionPanel").Visibility == Visibility.Visible && Control<Button>(window, "SelectGroupButton").IsEnabled, "Group selection command missing");
            Require(!Control<Button>(window, "ResizeGroupButton").IsEnabled, "Stateful group exposed the state-free resize command");
            Require(!Control<TextBox>(window, "XBox").IsEnabled && !groupProject.CanMoveObjects([groupProject.Slides[0].Objects.Single(o=>o.Id=="B")]), "Single group member became independently movable");
            Control<Button>(window, "SelectGroupButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window);
            Require(Selected().ToHashSet().SetEquals(new[] { "A", "B", "C" }) && Field<StoryObject>(window, "_object").Id == "B", "Whole-group selection lost hidden membership or primary identity");
            Require(groupProject.CanMoveObjects(FieldObjects()) && Control<StackPanel>(window, "IndividualGeometryPanel").Visibility == Visibility.Collapsed, "Complete group movement unavailable or per-child editor visible");
            Require(!Control<UniformGrid>(window, "MatchSizePanel").IsEnabled && !Control<UniformGrid>(window, "PlacementPanel").IsEnabled, "Group exposed unsupported resizing or per-member alignment");
            Require(Control<TextBlock>(window, "GroupMovementHelp").Text.StartsWith("Complete group selected"), "Group selection guidance stale");
        });
        StoryObject[] FieldObjects() => groupProject.Slides[0].Objects.Where(o=>Selected().Contains(o.Id)).ToArray();
        Check("Group movement refreshes actual stage frames and retains selection through Undo/Redo", () =>
        {
            Call(window, "ArrangeSelection", new Action(()=>groupProject.MoveObjects(FieldObjects(),12,8))); Layout(window);
            Require(groupProject.Slides[0].Groups.Single().X == 112 && groupProject.Slides[0].Objects.Single(o=>o.Id=="B").X == 312, "Group command did not move source and child together");
            var frame = Control<Canvas>(window, "Stage").Children.OfType<Border>().Single(b=>b.Tag is StoryObject o && o.Id=="B");
            Require(Canvas.GetLeft(frame)==312 && frame.Cursor==Cursors.SizeAll && Selected().Length==3, "Moved group frame/selection did not refresh");
            Call(window, "Undo_Click", window, new RoutedEventArgs()); Layout(window);
            Require(groupProject.Slides[0].Groups.Single().X==100 && Selected().Length==3, "Group Undo lost coordinates or selection");
            Call(window, "Redo_Click", window, new RoutedEventArgs()); Layout(window);
            Require(groupProject.Slides[0].Groups.Single().X==112 && Selected().Length==3, "Group Redo lost coordinates or selection");
            Capture(window, Path.Combine(output,"existing-group-selected.png"));
            Call(window, "Undo_Click", window, new RoutedEventArgs());
        });
        Check("Layer changes discard prior group selection and unrelated objects hide group controls", () =>
        {
            Call(window,"SetSlide",groupProject.Slides[0],"layer","L",-1); Layout(window);
            Control<Button>(window,"SelectGroupButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window);
            Require(Selected().SequenceEqual(new[]{"L"}) && groupProject.CanMoveObjects(groupProject.Slides[0].Layers[0].Objects), "Layer group retained foreign members");
            Call(window,"SetBusy",true,"Checking","",false); Require(!Control<Button>(window,"SelectGroupButton").IsEnabled,"Busy editor allowed group changes");
            Call(window,"SetBusy",false,"","",false);
            Call(window,"SetSlide",groupProject.Slides[0],"","U",-1); Layout(window);
            Require(Control<Border>(window,"GroupSelectionPanel").Visibility==Visibility.Collapsed && Selected().SequenceEqual(new[]{"U"}),"Unrelated object retained stale group controls");
        });
        Check("Group position dialog retains invalid values and atomically applies valid X/Y", () =>
        {
            var p=StoryProject.Open(groupFixture); var callbackCount=0;
            var dialog=new GroupPositionDialog(p.Slides[0].Groups.Single(),(x,y)=>{p.UpdateGroupPosition(p.Slides[0].Groups.Single(),x,y); callbackCount++;});
            Exception? failure=null;
            dialog.Loaded += (_,_) =>
            {
                try
                {
                    dialog.XInput.Text="NaN"; dialog.YInput.Text="140"; dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Require(callbackCount==0 && !p.IsDirty && dialog.ValidationText.Visibility==Visibility.Visible && dialog.XInput.Text=="NaN","Invalid group position lost input or changed source");
                    dialog.XInput.Text="99999"; dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Require(callbackCount==0 && !p.IsDirty && dialog.XInput.Text=="99999","Rejected out-of-range group position partly applied");
                    dialog.UpdateLayout(); var content=(FrameworkElement)dialog.Content;
                    var errorBottom=dialog.ValidationText.TranslatePoint(new Point(0,dialog.ValidationText.ActualHeight),content).Y;
                    Require(dialog.ValidationText.ActualHeight>0 && errorBottom<=content.ActualHeight,"Group validation message is clipped or missing");
                    Require(dialog.CancelButton.TranslatePoint(new Point(0,dialog.CancelButton.ActualHeight),content).Y<=content.ActualHeight,"Group dialog action buttons are clipped");
                    var dialogImage=new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth),(int)Math.Ceiling(content.ActualHeight),96,96,PixelFormats.Pbgra32);
                    var composed=new DrawingVisual(); using(var drawing=composed.RenderOpen()) { var bounds=new Rect(0,0,content.ActualWidth,content.ActualHeight); drawing.DrawRectangle(dialog.Background,null,bounds); drawing.DrawRectangle(new VisualBrush(content),null,bounds); } dialogImage.Render(composed);
                    var dialogPng=new PngBitmapEncoder(); dialogPng.Frames.Add(BitmapFrame.Create(dialogImage)); using(var capture=File.Create(Path.Combine(output,"group-position-validation.png"))) dialogPng.Save(capture);
                    dialog.XInput.Text="150.5"; dialog.YInput.Text="140"; dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                catch(Exception error) { failure=error; dialog.Close(); }
            };
            var accepted=dialog.ShowDialog(); if(failure!=null) throw failure;
            Require(accepted==true && callbackCount==1 && p.Slides[0].Groups.Single().X==150.5 && p.Slides[0].Objects.Single(o=>o.Id=="B").X==350.5,"Numeric group move did not commit completely");
            p.Undo(); Require(p.PendingChanges==0 && !p.CanUndo,"Numeric group move required more than one Undo");
        });
        Check("Canceling numeric group positioning leaves project and undo history untouched", () =>
        {
            var p=StoryProject.Open(groupFixture); var called=false;
            var dialog=new GroupPositionDialog(p.Slides[0].Groups.Single(),(_,_)=>called=true);
            dialog.Loaded += (_,_) => { dialog.XInput.Text="200"; dialog.CancelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            Require(dialog.ShowDialog()==false && !called && !p.IsDirty && !p.CanUndo,"Cancel applied a group edit");
        });
        Check("State-free group bounds dialog validates accessible fields and applies one coordinated edit", () =>
        {
            var stateFreeFixture = Path.Combine(output, "state-free-resize-ui.story"); File.Copy(groupFixture, stateFreeFixture, true);
            using (var archive = ZipFile.Open(stateFreeFixture, ZipArchiveMode.Update))
            {
                var entry = archive.GetEntry("story/slides/slide.xml")!; XDocument source;
                using (var stream = entry.Open()) source = XDocument.Load(stream);
                source.Descendants().Where(element => element.Name.LocalName == "stateLst").Remove(); entry.Delete();
                var replacement = archive.CreateEntry("story/slides/slide.xml");
                using var writer = new StreamWriter(replacement.Open(), new System.Text.UTF8Encoding(false)); writer.Write(source.ToString());
            }
            var p = StoryProject.Open(stateFreeFixture); var group = p.Slides[0].Groups.Single(); var callbackCount = 0;
            Require(p.CanResizeGroup(group), "State-free fixture is not resize-capable");
            Call(window, "ApplyProject", p); Call(window, "SetWorkspaceMode", false); Call(window, "SetSlide", p.Slides[0], "", "A", -1); Layout(window);
            Require(Control<Button>(window, "ResizeGroupButton").IsEnabled, "Editor did not expose the guarded resize route");
            var dialog = new GroupBoundsDialog(group, (x, y, width, height) => { p.UpdateGroupBounds(p.Slides[0].Groups.Single(), x, y, width, height); callbackCount++; });
            Require(System.Windows.Automation.AutomationProperties.GetName(dialog.XInput) == "Group X position in pixels"
                && System.Windows.Automation.AutomationProperties.GetName(dialog.YInput) == "Group Y position in pixels"
                && System.Windows.Automation.AutomationProperties.GetName(dialog.WidthInput) == "Group width in pixels"
                && System.Windows.Automation.AutomationProperties.GetName(dialog.HeightInput) == "Group height in pixels", "Group bounds fields lack accessible names");
            Exception? failure = null;
            dialog.Loaded += (_, _) =>
            {
                try
                {
                    dialog.WidthInput.Text = "0"; dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Require(callbackCount == 0 && !p.IsDirty && dialog.ValidationText.Visibility == Visibility.Visible && dialog.WidthInput.Text == "0", "Invalid size lost input or changed source");
                    dialog.XInput.Text = "50"; dialog.YInput.Text = "50"; dialog.WidthInput.Text = "800"; dialog.HeightInput.Text = "400";
                    dialog.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                catch (Exception error) { failure = error; dialog.Close(); }
            };
            var accepted = dialog.ShowDialog(); if (failure != null) throw failure;
            Require(accepted == true && callbackCount == 1 && p.Slides[0].Groups.Single().Width == 800 && p.Slides[0].Objects.Single(o => o.Id == "A").FlipX, "Group bounds dialog did not commit the guarded resize");
            p.Undo(); Require(!p.IsDirty && !p.CanUndo, "Group bounds dialog action required more than one Undo");
            File.Delete(stateFreeFixture);
        });
        Check("Real Call Center source groups select and move with original project bytes preserved", () =>
        {
            var source=CorpusFixture(root, "call-center-source.story"); var original=Hash(source); var course=StoryProject.Open(source);
            var scope=course.Slides.SelectMany(s=>new[]{(Slide:s,Layer:"",Groups:s.Groups,Objects:s.Objects)}.Concat(s.Layers.Select(l=>(Slide:s,Layer:l.Id,Groups:l.Groups,Objects:l.Objects)))).First(s=>s.Groups.Any(g=>g.CanMove));
            var slide=scope.Slide; var group=scope.Groups.First(g=>g.CanMove);
            Call(window,"ApplyProject",course); Call(window,"SetWorkspaceMode",false); Call(window,"SetSlide",slide,scope.Layer,group.MemberIds[0],-1); Control<TabControl>(window,"InspectorTabs").SelectedIndex=1; Layout(window);
            Control<Button>(window,"SelectGroupButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(window);
            Require(Selected().ToHashSet().SetEquals(group.MemberIds),"Real group selection differs from declared ownership");
            Call(window,"ArrangeSelection",new Action(()=>course.MoveObjects(scope.Objects.Where(o=>Selected().Contains(o.Id)),5,2))); Layout(window);
            var currentSlide=course.Slides.Single(s=>s.PartName==slide.PartName); var currentGroups=scope.Layer.Length==0 ? currentSlide.Groups : currentSlide.Layers.Single(l=>l.Id==scope.Layer).Groups;
            Require(currentGroups.Single(g=>g.Id==group.Id).X==group.X+5,"Real group position did not update");
            if(Call(window,"PrepareSlideImagesAsync") is Task pending) { var clock=System.Diagnostics.Stopwatch.StartNew(); while(!pending.IsCompleted && clock.Elapsed.TotalSeconds<25) Layout(window); Require(pending.IsCompletedSuccessfully,"Real group images did not load"); }
            Layout(window); Capture(window,Path.Combine(output,"call-center-group-movement.png"));
            Call(window,"Undo_Click",window,new RoutedEventArgs()); Require(course.PendingChanges==0 && Hash(source)==original,"Real group move modified original or failed to undo");
        });
        Check("Native-course picture clipboard adds target media ownership and renders after slide transfer",()=>
        {
            using var baseline=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"docs/corpus-v05-check-results.json"),System.Text.Encoding.UTF8));
            using var resourceReport=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"docs/clipboard-images-v012-check-results.json"),System.Text.Encoding.UTF8));
            var mapped=resourceReport.RootElement.GetProperty("corpus").EnumerateArray().Where(c=>c.GetProperty("transferred").GetBoolean()).Select(c=>c.GetProperty("file").GetString()).ToHashSet();
            var source=CorpusPaths.Resolve(baseline.RootElement.GetProperty("cases").EnumerateArray().First(c=>c.GetProperty("Status").GetString()=="passed" && mapped.Contains(Path.GetFileName(c.GetProperty("File").GetString()))).GetProperty("File").GetString()!);
            var original=Hash(source);var course=StoryProject.Open(source);StoryObject? imageObject=null;StorySlide? imageTarget=null;StorySlide? imageSource=null;
            foreach(var slide in course.Slides)
            {
                foreach(var candidate in slide.Objects.Concat(slide.Layers.SelectMany(l=>l.Objects)).Where(o=>o.Kind is "pic" or "picture" or "image" && course.CanDuplicateObjects([o])))
                {
                    var data=course.CopyObjects([candidate]);var target=course.Slides.FirstOrDefault(s=>s.PartName!=slide.PartName && course.CanPasteObjects(data,s));
                    if(target!=null){imageObject=candidate;imageTarget=target;imageSource=slide;break;}
                }
                if(imageObject!=null)break;
            }
            Require(imageObject!=null && imageTarget!=null,"No mapped native-course picture transfer found");
            clipboardJson=null;typeof(MainWindow).GetField("_readObjectClipboard",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,new Func<string?>(()=>clipboardJson));
            typeof(MainWindow).GetField("_writeObjectClipboard",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,writeClipboard);
            Call(window,"ApplyProject",course);Call(window,"SetWorkspaceMode",false);Call(window,"SetSlide",imageSource,imageObject!.LayerId,imageObject.Id,-1);Call(window,"SetObjectSelection",new[]{imageObject.Id},imageObject.Id);
            Call(window,"CopyObjects_Click",window,new RoutedEventArgs());Require(clipboardJson!=null,"Picture copy did not create a resource snapshot");
            Call(window,"SetSlide",imageTarget,"",null,-1);var before=imageTarget!.Objects.Count;Call(window,"PasteObjects_Click",window,new RoutedEventArgs());
            var targetSlide=course.Slides.Single(s=>s.PartName==imageTarget.PartName);Require(targetSlide.Objects.Count==before+1,"Routed picture paste did not create target object");
            var added=Field<StoryObject>(window,"_object");Require(added.ImagePartName!=null && course.GetMediaBytes(added.ImagePartName)!=null,"Pasted picture lost media ownership");
            if(Call(window,"PrepareSlideImagesAsync") is Task pending){var clock=System.Diagnostics.Stopwatch.StartNew();while(!pending.IsCompleted && clock.Elapsed.TotalSeconds<25)Layout(window);Require(pending.IsCompletedSuccessfully,"Transferred image decoding did not finish");}
            Layout(window);Require(Field<Dictionary<string,BitmapSource?>>(window,"_images").TryGetValue(added.ImagePartName!,out var bitmap) && bitmap!=null,"Transferred picture has no rendered image");
            Capture(window,Path.Combine(output,"cross-slide-picture-transfer.png"));Call(window,"Undo_Click",window,new RoutedEventArgs());Require(course.PendingChanges==0 && Hash(source)==original,"Image paste Undo failed or source changed");
        });
        var report = new { timestamp_utc = DateTimeOffset.UtcNow, app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = Cases.Count - _failures, failed = _failures, cases = Cases,
            approach = "Actual WPF selection controls, modifiers, queued selection handlers, arrangement actions, stage/list ordering, source-backed package reopen and arranged client capture. OS pointer/keyboard injection and native Storyline are separate checks." };
        CorpusPaths.WriteAllText(Path.Combine(root, "docs", "arrangement-ui-v012-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(report)); typeof(MainWindow).GetField("_allowClose", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, true); window.Close(); app.Shutdown(); return _failures == 0 ? 0 : 1;
    }
    private static void Check(string name, Action action) { try { action(); Cases.Add(new { name, passed = true }); } catch (Exception e) { _failures++; Cases.Add(new { name, passed = false, detail = e.ToString() }); } }
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    private static T Control<T>(MainWindow window, string name) where T : class => (T)window.FindName(name);
    private static T Field<T>(MainWindow window, string name) => (T)typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
    private static object? Call(MainWindow window, string name, params object?[] values) => typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, values);
    private static void Layout(MainWindow window) { var content = (FrameworkElement)window.Content; content.Measure(new Size(window.Width, window.Height)); content.Arrange(new Rect(0, 0, window.Width, window.Height)); content.UpdateLayout(); var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); content.UpdateLayout(); }
    private static void Capture(MainWindow window, string path)
    {
        Layout(window);
        Require(Control<Canvas>(window,"Stage").Children.OfType<Border>().Where(b=>b.Tag is StoryObject).All(b=>b.ActualWidth>0 && b.ActualHeight>0),"Capture contains unarranged stage objects");
        var image = new RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, PixelFormats.Pbgra32); image.Render((Visual)window.Content); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); png.Save(file);
    }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    private static string CorpusFixture(string root, string filename)
    {
        using var report = JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(root, "docs/corpus-v05-check-results.json"), System.Text.Encoding.UTF8));
        return report.RootElement.GetProperty("cases").EnumerateArray().Select(c => CorpusPaths.Resolve(c.GetProperty("File").GetString()!)).Single(p => System.IO.Path.GetFileName(p).Equals(filename, StringComparison.OrdinalIgnoreCase));
    }
}
