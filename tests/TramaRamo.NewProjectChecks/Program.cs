using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using TramaRamo.App;
using TramaRamo.Core;

internal static class NewProjectUIChecks
{
    private static readonly List<object> Cases = []; private static int _failed;
    private static MainWindow? _observedWindow;
    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args[0]); var output = Path.Combine(root, "check-results/new-project-ui"); Directory.CreateDirectory(output);
        var temporary = Path.Combine(Path.GetTempPath(), "StoryCanvasNewProjectUI", Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temporary);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"; XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var xml = XDocument.Load(Path.Combine(root, "src/TramaRamo.App/App.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), xml.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());
        var window = new MainWindow { Width = 1440, Height = 900 }; _observedWindow = window; new System.Windows.Interop.WindowInteropHelper(window).EnsureHandle(); Set(window, "_readObjectClipboard", new Func<string?>(() => null));
        var serial = 0; string Next() => Path.Combine(temporary, "new-" + (++serial) + ".story");
        void Options(string title = "Independent course") => Set(window, "_showNewProjectDialog", new Func<NewProjectDialog, bool?>(d => { d.TitleInput.Text = title; d.SceneInput.Text = "Introduction"; d.SlideInput.Text = "Welcome"; return d.TryAccept(); }));
        void Destination(string? path) => Set(window, "_pickNewProjectPath", new Func<string, string?>(_ => path));
        void Click(string name) => Control<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Create() { var task = (Task)Call(window, "NewProjectAsync")!; Wait(() => task.IsCompleted); task.GetAwaiter().GetResult(); Layout(window); }
        Check("New dialog validates names and integer dimensions without consuming invalid input", () =>
        {
            var d = new NewProjectDialog(); d.TitleInput.Text = " "; Require(!d.TryAccept() && d.Options == null && d.TitleInput.Text == " ", "Invalid title accepted or changed");
            d.TitleInput.Text = "My course"; d.WidthInput.Text = "12.5"; Require(!d.TryAccept() && d.ValidationText.Text.Length > 0, "Fractional dimensions accepted");
            d.SizeInput.SelectedIndex = 1; Require(d.WidthInput.Text == "720" && d.HeightInput.Text == "540", "Standard size preset failed");
            d.SizeInput.SelectedIndex = 2; d.WidthInput.Text = "800"; d.HeightInput.Text = "1200"; Require(d.TryAccept() && d.Options!.Width == 800 && d.Options.Height == 1200, "Custom portrait size lost");
            Require(AutomationProperties.GetName(d.TitleInput) == "Course title" && AutomationProperties.GetName(d.WidthInput) == "Width (pixels)", "New fields lack accessible names");
            Capture(d, 530, 650, Path.Combine(output, "new-project-dialog.png")); Require(d.CreateButton.ActualHeight > 20, "Create command not arranged"); d.Close();
        });
        Check("Welcome command creates and selects an editable independent course", () =>
        {
            Options(); var path = Next(); Destination(path); Click("WelcomeNewProjectButton"); Wait(() => !Field<bool>(window, "_busy")); Layout(window);
            var p = Field<StoryProject>(window, "_project"); Require(p.FilePath == path && p.Slides.Count == 1 && !p.IsDirty && !Field<bool>(window, "_storyView"), "Created course not selected in slide view");
            Require(Control<Button>(window, "NewTextButton").IsEnabled && Control<Button>(window, "NewSlideButton").IsEnabled && Control<Button>(window, "NewSceneButton").IsEnabled && Control<Border>(window, "Welcome").Visibility == Visibility.Collapsed, "New course cannot be authored immediately");
            Require(StoryProject.Open(path).Scenes.Single(s => !s.IsQuestionBank).Name == "Introduction", "Options not written to independent file");
            Capture(window, 1440, 900, Path.Combine(output, "new-course-editor.png"));
        });
        Check("Course metadata dialog validates and exposes named keyboard-accessible title and author controls", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var dialog = new ProjectMetadataDialog(p.GetProjectMetadata());
            Require(dialog.TitleInput.Text == "Independent course" && dialog.AuthorInput.Text == ""
                && AutomationProperties.GetName(dialog.TitleInput) == "Stored course title"
                && AutomationProperties.GetName(dialog.AuthorInput) == "Stored course author (optional)"
                && AutomationProperties.GetName(dialog.ApplyButton) == "Apply stored course title and author"
                && AutomationProperties.GetHelpText(dialog.ValidationText) == "Course metadata validation" && AutomationProperties.GetName(dialog.ValidationText).Length == 0 && dialog.ValidationText is LiveTextBlock
                && AutomationProperties.GetLiveSetting(dialog.ValidationText) == AutomationLiveSetting.Polite,
                "Metadata values or accessible field/apply/validation names were lost");
            dialog.TitleInput.Text = " "; Require(!dialog.TryAccept() && dialog.Metadata == null && dialog.ValidationText.Text.Length > 0, "Blank title accepted");
            dialog.TitleInput.Text = "  Revised & <course>  "; dialog.AuthorInput.Text = " Renée ";
            Require(dialog.TryAccept() && dialog.Metadata!.Title == "Revised & <course>" && dialog.Metadata.Author == "Renée", "Metadata validation failed to trim valid values");
            dialog.AuthorInput.Text = "bad\u0001author"; Require(!dialog.TryAccept() && dialog.Metadata == null, "Invalid author retained a prior accepted result");
            dialog.AuthorInput.Text = ""; Capture(dialog, 540, 430, Path.Combine(output, "course-metadata-dialog.png"));
            Require(dialog.ApplyButton.ActualHeight > 20, "Apply metadata button was not arranged"); dialog.Close();
        });
        Check("Course metadata command updates both owned parts in one routed edit and restores exact bytes with Undo", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var metadata = p.GetProjectMetadata(); var native = p.GetPackagePartBytes("story/story.xml");
            var stored = p.GetPackagePartBytes(metadata.MetadataPartName); var sourceHash = Hash(p.FilePath); var part = p.Slides.Single().PartName;
            var button = Control<Button>(window, "ProjectMetadataButton");
            Require(button.IsEnabled && AutomationProperties.GetName(button) == "Edit stored course title and author", "Metadata command unavailable or unnamed");
            Set(window, "_showProjectMetadataDialog", new Func<ProjectMetadataDialog, bool?>(dialog =>
            { dialog.TitleInput.Text = "Routed title & details"; dialog.AuthorInput.Text = "Author"; return dialog.TryAccept(); }));
            Click("ProjectMetadataButton"); Layout(window);
            Require(p.GetProjectMetadata().Title == "Routed title & details" && p.GetProjectMetadata().Author == "Author"
                && p.CanUndo && p.IsDirty && Field<StorySlide>(window, "_slide").PartName == part
                && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Collapsed && Hash(p.FilePath) == sourceHash,
                "Routed metadata edit lost data, selection, history or source preservation");
            Click("UndoButton"); Layout(window);
            Require(p.GetProjectMetadata() == metadata && !p.CanUndo && p.CanRedo && native.SequenceEqual(p.GetPackagePartBytes("story/story.xml"))
                && stored.SequenceEqual(p.GetPackagePartBytes(metadata.MetadataPartName)), "One routed Undo did not restore both exact original parts");
            Set(window, "_showProjectMetadataDialog", new Func<ProjectMetadataDialog, bool?>(dialog => dialog.TryAccept()));
            Click("ProjectMetadataButton"); Layout(window); Require(!p.CanUndo && p.CanRedo, "No-op metadata dialog consumed history");
        });
        Check("Cancelled course metadata dialog preserves a pending editor draft and Redo", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var before = p.GetProjectMetadata(); var bytes = p.GetPackagePartBytes("story/story.xml");
            var canRedo = p.CanRedo; Set(window, "_editorDirty", true);
            Set(window, "_showProjectMetadataDialog", new Func<ProjectMetadataDialog, bool?>(dialog =>
            { dialog.TitleInput.Text = "Cancelled title"; return false; }));
            Click("ProjectMetadataButton"); Layout(window);
            Require(Field<bool>(window, "_editorDirty") && p.GetProjectMetadata() == before && p.CanRedo == canRedo
                && bytes.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "Cancel resolved an unrelated draft or changed metadata/history");
            Set(window, "_editorDirty", false); Call(window, "UpdateChrome");
        });
        Check("Course metadata rejects stale dialog results without overwriting newer values", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var before = p.GetProjectMetadata();
            Set(window, "_showProjectMetadataDialog", new Func<ProjectMetadataDialog, bool?>(dialog =>
            {
                dialog.TitleInput.Text = "Stale title"; dialog.AuthorInput.Text = "Stale author";
                p.UpdateProjectMetadata("Newer title", "Newer author"); return dialog.TryAccept();
            }));
            Click("ProjectMetadataButton"); Layout(window);
            Require(p.GetProjectMetadata().Title == "Newer title" && p.GetProjectMetadata().Author == "Newer author"
                && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible,
                "A stale accepted dialog overwrote newer metadata or silently succeeded");
            p.Undo(); Call(window, "RefreshProject", p.Slides.Single().PartName, null, "", null);
            Control<Border>(window, "ErrorBanner").Visibility = Visibility.Collapsed;
            Require(p.GetProjectMetadata() == before && !p.CanUndo, "Stale-dialog fixture did not restore prior metadata/history");
        });
        Check("Unsupported metadata disables its edit command and export falls back without changing the package", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var metadata = p.GetProjectMetadata(); var original = p.GetPackagePartBytes(metadata.MetadataPartName);
            var document = XDocument.Parse(Encoding.UTF8.GetString(original).TrimStart('\uFEFF'), LoadOptions.PreserveWhitespace);
            document.Root!.Add(new XElement(document.Root.Elements().Single(element => element.Name.LocalName == "creator")));
            p.ApplyPackageChanges(new Dictionary<string, byte[]> { [metadata.MetadataPartName] = new UTF8Encoding(false, true).GetBytes(document.ToString(SaveOptions.DisableFormatting)) }, new Dictionary<string, byte[]>(), []);
            Call(window, "UpdateChrome"); var pending = p.PendingChanges; var unsupported = p.GetPackagePartBytes(metadata.MetadataPartName);
            Require(!Control<Button>(window, "ProjectMetadataButton").IsEnabled, "Ambiguous metadata still enabled its edit command");
            var export = new AccessibleHtmlExportDialog(p, () => null);
            Require(export.CourseTitleBox.Text == p.Title && p.PendingChanges == pending && unsupported.SequenceEqual(p.GetPackagePartBytes(metadata.MetadataPartName)),
                "Export fallback invented metadata, changed source/history or lost filename default");
            export.Close(); p.Undo(); Call(window, "UpdateChrome");
            Require(Control<Button>(window, "ProjectMetadataButton").IsEnabled && original.SequenceEqual(p.GetPackagePartBytes(metadata.MetadataPartName)), "Undo did not restore exact metadata/capability");
        });
        Check("Accessible HTML title defaults to stored metadata and validates before asking for an output folder", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var metadata = p.GetProjectMetadata(); var before = p.GetPackagePartBytes(metadata.MetadataPartName);
            var pending = p.PendingChanges; var canUndo = p.CanUndo; var canRedo = p.CanRedo; var picks = 0;
            var dialog = new AccessibleHtmlExportDialog(p, () => { picks++; return null; }); dialog.SlideList.SelectAll();
            Require(dialog.CourseTitleBox.Text == metadata.Title && AutomationProperties.GetName(dialog.CourseTitleBox) == "Accessible HTML course title"
                && AutomationProperties.GetHelpText(dialog.CourseTitleBox).Contains("does not change", StringComparison.Ordinal), "Export title did not use stored metadata or name its independent scope");
            dialog.CourseTitleBox.Text = " "; Require(!dialog.ExportButton.IsEnabled && !dialog.TryExport() && picks == 0, "Invalid title prompted for a folder or exported");
            dialog.CourseTitleBox.Text = "A separate export title";
            Require(dialog.ExportButton.IsEnabled && !dialog.TryExport() && picks == 1 && dialog.ValidationText.Text.Contains("canceled", StringComparison.OrdinalIgnoreCase), "Valid title did not enable explicit export/cancellation");
            Require(p.GetProjectMetadata() == metadata && p.PendingChanges == pending && p.CanUndo == canUndo && p.CanRedo == canRedo
                && before.SequenceEqual(p.GetPackagePartBytes(metadata.MetadataPartName)), "Export title changed stored metadata or package history"); dialog.Close();
        });
        Check("New blank slide accepts its first plain notes through the accessible editor", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var before=p.GetPackagePartBytes(part);
            var edit=Control<Button>(window,"EditNotesButton");Require(slide.Notes.Length==0&&edit.IsEnabled&&Control<TextBox>(window,"NotesBox").IsReadOnly,"Blank slide's existing empty note was not editable through the explicit route");
            Set(window,"_showSlideNotesDialog",new Func<SlideNotesDialog,bool?>(dialog=>{Require(dialog.NotesInput.Text.Length==0&&AutomationProperties.GetName(dialog.ApplyButton)=="Apply plain slide notes"&&AutomationProperties.GetHelpText(dialog.ValidationText)=="Slide notes validation"&&AutomationProperties.GetName(dialog.ValidationText).Length==0&&dialog.ValidationText is LiveTextBlock&&AutomationProperties.GetLiveSetting(dialog.ValidationText)==AutomationLiveSetting.Polite,"First notes dialog did not load the empty source or accessible apply/validation controls");dialog.NotesInput.Text="First development notes & details";return dialog.TryAccept();}));
            Click("EditNotesButton");Layout(window);Require(p.Slides.Single().Notes=="First development notes & details"&&Control<TextBox>(window,"NotesBox").Text==p.Slides.Single().Notes&&p.CanUndo,"First notes did not refresh exact model/view/history");
            Click("UndoButton");Layout(window);Require(before.SequenceEqual(p.GetPackagePartBytes(part))&&!p.CanUndo&&edit.IsEnabled,"First notes Undo did not restore the empty source and capability");
        });
        Check("Mapped plain slide notes edit once through an accessible explicit dialog", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseBytes=p.GetPackagePartBytes(part);
            var doc=XDocument.Parse(Encoding.UTF8.GetString(baseBytes).TrimStart('\uFEFF'),LoadOptions.PreserveWhitespace);var rootElement=doc.Root!;rootElement.Elements().Where(element=>element.Name.LocalName is "note" or "notes").Remove();rootElement.AddFirst(new XElement(rootElement.Name.Namespace+"note","Original notes"));
            p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(doc.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",part,null,"",null);Layout(window);
            var injected=p.GetPackagePartBytes(part);var edit=Control<Button>(window,"EditNotesButton");var notes=Control<TextBox>(window,"NotesBox");
            Require(edit.IsEnabled&&notes.IsReadOnly&&notes.Text=="Original notes"&&AutomationProperties.GetName(edit)=="Edit slide notes"&&AutomationProperties.GetName(notes)=="Stored slide notes","Mapped notes controls are unavailable, editable inline or unnamed");
            Set(window,"_showSlideNotesDialog",new Func<SlideNotesDialog,bool?>(dialog=>{Require(AutomationProperties.GetName(dialog.NotesInput).Contains("Welcome",StringComparison.Ordinal)&&dialog.NotesInput.Text=="Original notes","Notes dialog lost its slide identity or existing text");dialog.NotesInput.Text="Revised & accessible notes\r\nSecond line";return dialog.TryAccept();}));
            Click("EditNotesButton");Layout(window);Require(p.Slides.Single().Notes=="Revised & accessible notes\r\nSecond line"&&notes.Text==p.Slides.Single().Notes&&p.CanUndo,"Routed notes edit did not refresh or create one Undo step");
            Click("UndoButton");Layout(window);Require(injected.SequenceEqual(p.GetPackagePartBytes(part))&&notes.Text=="Original notes","Notes Undo did not restore the exact injected source");
            var invalid=new SlideNotesDialog("Welcome","Original notes");invalid.NotesInput.Text="bad\u0001notes";Require(!invalid.TryAccept()&&invalid.SlideNotes==null&&invalid.ValidationText.Text.Length>0,"Invalid XML notes were accepted or consumed");
            Click("UndoButton");Layout(window);Require(baseBytes.SequenceEqual(p.GetPackagePartBytes(part))&&edit.IsEnabled&&notes.Text.Length==0,"Notes fixture cleanup did not restore the generated slide/read-only boundary");
        });
        Check("Structurally empty slide applies only a selected same-master layout", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var before=p.GetPackagePartBytes(part);var choices=p.GetApplicableLayoutsForEmptySlide(slide);var button=Control<Button>(window,"ApplyLayoutButton");
            Require(choices.Count>=1&&button.IsEnabled&&AutomationProperties.GetName(button)=="Apply another layout to empty slide"&&Control<TextBlock>(window,"ApplyLayoutHelp").Text.Contains("same-master",StringComparison.OrdinalIgnoreCase),"Empty-slide Apply Layout route is unavailable, unnamed or missing its ownership boundary");
            StoryApplicableSlideLayout? selected=null;Set(window,"_showApplySlideLayoutDialog",new Func<ApplySlideLayoutDialog,bool?>(dialog=>{Require(AutomationProperties.GetName(dialog.LayoutInput)=="Same-master layout for empty slide"&&dialog.LayoutInput.Items.Count==choices.Count&&dialog.OwnershipText.Text.Contains("Master:",StringComparison.Ordinal),"Apply Layout dialog lost accessible choices or ownership evidence");dialog.LayoutInput.SelectedIndex=Math.Min(1,dialog.LayoutInput.Items.Count-1);Require(dialog.TryAccept()&&dialog.SelectedLayout!=null,"Apply Layout dialog rejected its proven selection");selected=dialog.SelectedLayout;return true;}));
            Click("ApplyLayoutButton");Layout(window);Require(selected!=null&&p.Slides.Single().Objects.Count==0&&p.Slides.Single().Layers.Count==0&&p.CanUndo,"Routed Apply Layout created content/layers or no Undo step");
            var after=p.GetPackagePartBytes(part);var changed=XDocument.Parse(Encoding.UTF8.GetString(after).TrimStart('\uFEFF'));Require((string?)changed.Root!.Attribute("layoutG")==selected!.LayoutId&&!before.SequenceEqual(after),"Routed Apply Layout did not change only the selected explicit identity");
            Click("UndoButton");Layout(window);Require(before.SequenceEqual(p.GetPackagePartBytes(part))&&p.GetApplicableLayoutsForEmptySlide(p.Slides.Single()).Any(choice=>choice.LayoutId==selected!.LayoutId),"Apply Layout Undo did not restore exact source or same-master choices");
            var empty=new ApplySlideLayoutDialog("Welcome",[]);Require(!empty.ApplyButton.IsEnabled&&!empty.TryAccept()&&empty.SelectedLayout==null&&empty.ValidationText.Text.Length>0,"Empty Apply Layout dialog exposed a dummy action");
        });
        Check("Mapped slide menu visibility toggles independently through an accessible control", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var before=p.GetPackagePartBytes(part);var check=Control<CheckBox>(window,"HideFromMenuCheck");
            Require(check.IsEnabled&&check.IsChecked==false&&AutomationProperties.GetName(check)=="Hide slide from stored player menu"&&AutomationProperties.GetHelpText(check).Contains("slide counts",StringComparison.OrdinalIgnoreCase),"Mapped menu-visibility control is unavailable, stale or inaccessible");
            check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Layout(window);var after=p.GetPackagePartBytes(part);var doc=XDocument.Parse(Encoding.UTF8.GetString(after).TrimStart('\uFEFF'));
            Require(p.Slides.Single().IsHiddenFromMenu&&check.IsChecked==true&&(string?)doc.Root!.Attribute("hideToc")=="true"&&!before.SequenceEqual(after)&&p.CanUndo,"Routed menu-visibility toggle did not refresh the exact stored flag or history");
            Click("UndoButton");Layout(window);Require(before.SequenceEqual(p.GetPackagePartBytes(part))&&!p.Slides.Single().IsHiddenFromMenu&&check.IsChecked==false,"Menu-visibility Undo did not restore exact source and control state");
        });
        Check("Mapped slide-count inclusion toggles independently through an accessible control", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var before=p.GetPackagePartBytes(part);var check=Control<CheckBox>(window,"IncludeInSlideCountCheck");
            Require(check.IsEnabled&&check.IsChecked==true&&AutomationProperties.GetName(check)=="Include slide in stored slide count"&&AutomationProperties.GetHelpText(check).Contains("renumber",StringComparison.OrdinalIgnoreCase),"Mapped slide-count control is unavailable, stale or inaccessible");
            check.IsChecked=false;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Layout(window);var after=p.GetPackagePartBytes(part);var doc=XDocument.Parse(Encoding.UTF8.GetString(after).TrimStart('\uFEFF'));
            Require(!p.Slides.Single().IsIncludedInSlideCount&&check.IsChecked==false&&(string?)doc.Root!.Attribute("includeInSlideCounts")=="false"&&!before.SequenceEqual(after)&&p.CanUndo,"Routed slide-count toggle did not refresh the exact stored flag or history");
            Click("UndoButton");Layout(window);Require(before.SequenceEqual(p.GetPackagePartBytes(part))&&p.Slides.Single().IsIncludedInSlideCount&&check.IsChecked==true,"Slide-count Undo did not restore exact source and control state");
        });
        Check("Mapped review inclusion toggles independently through an accessible control", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var before=p.GetPackagePartBytes(part);var check=Control<CheckBox>(window,"IncludeInReviewCheck");
            Require(check.IsEnabled&&check.IsChecked==true&&AutomationProperties.GetName(check)=="Include slide in stored review"&&AutomationProperties.GetHelpText(check).Contains("slide count",StringComparison.OrdinalIgnoreCase),"Mapped review control is unavailable, stale or inaccessible");
            check.IsChecked=false;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Layout(window);var after=p.GetPackagePartBytes(part);var doc=XDocument.Parse(Encoding.UTF8.GetString(after).TrimStart('\uFEFF'));
            Require(!p.Slides.Single().IsIncludedInReview&&check.IsChecked==false&&(string?)doc.Root!.Attribute("showInReview")=="false"&&!before.SequenceEqual(after)&&p.CanUndo,"Routed review toggle did not refresh the exact stored flag or history");
            Click("UndoButton");Layout(window);Require(before.SequenceEqual(p.GetPackagePartBytes(part))&&p.Slides.Single().IsIncludedInReview&&check.IsChecked==true,"Review-inclusion Undo did not restore exact source and control state");
        });
        Check("Mapped next-transition use toggles independently through an accessible control", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var before=p.GetPackagePartBytes(part);var check=Control<CheckBox>(window,"UseNextTransitionCheck");
            Require(check.IsEnabled&&check.IsChecked==true&&AutomationProperties.GetName(check)=="Use stored next-slide transition"&&AutomationProperties.GetHelpText(check).Contains("duration",StringComparison.OrdinalIgnoreCase),"Mapped next-transition control is unavailable, stale or inaccessible");
            check.IsChecked=false;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Layout(window);var after=p.GetPackagePartBytes(part);var doc=XDocument.Parse(Encoding.UTF8.GetString(after).TrimStart('\uFEFF'));
            Require(!p.Slides.Single().UsesNextSlideTransition&&check.IsChecked==false&&(string?)doc.Root!.Attribute("useNextTrans")=="false"&&!before.SequenceEqual(after)&&p.CanUndo,"Routed next-transition toggle did not refresh the exact stored flag or history");
            Click("UndoButton");Layout(window);Require(before.SequenceEqual(p.GetPackagePartBytes(part))&&p.Slides.Single().UsesNextSlideTransition&&check.IsChecked==true,"Next-transition Undo did not restore exact source and control state");
        });
        Check("Stored transition element and duration token are exposed only as accessible uninterpreted evidence", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var before=p.GetPackagePartBytes(slide.PartName);var evidence=Control<TextBlock>(window,"TransitionEvidenceText");
            Require(evidence.Text.Contains("0 attributes, 0 children",StringComparison.Ordinal)&&evidence.Text.Contains("1000",StringComparison.Ordinal)&&evidence.Text.Contains("uninterpreted",StringComparison.OrdinalIgnoreCase)&&AutomationProperties.GetName(evidence)=="Stored slide transition source evidence"&&AutomationProperties.GetHelpText(evidence).Contains("does not interpret",StringComparison.OrdinalIgnoreCase),"Transition evidence was absent, semantic or inaccessible");
            Require(p.GetSlideTransitionEvidence(slide) is { TransitionAttributeCount:0, TransitionChildCount:0, ZoomDurationSourceToken:"1000" }&&before.SequenceEqual(p.GetPackagePartBytes(slide.PartName))&&!p.CanUndo,"Reading transition evidence changed source/history");
        });
        Check("Mapped slide advance mode toggles independently through an accessible control", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var before=p.GetPackagePartBytes(part);var check=Control<CheckBox>(window,"AdvanceAutomaticallyCheck");
            Require(check.IsEnabled&&check.IsChecked==false&&AutomationProperties.GetName(check)=="Advance slide automatically using stored mode"&&AutomationProperties.GetHelpText(check).Contains("timing triggers",StringComparison.OrdinalIgnoreCase),"Mapped advance-mode control is unavailable, stale or inaccessible");
            check.IsChecked=true;check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));Layout(window);var after=p.GetPackagePartBytes(part);var doc=XDocument.Parse(Encoding.UTF8.GetString(after).TrimStart('\uFEFF'));
            Require(p.Slides.Single().AdvancesAutomatically&&check.IsChecked==true&&(string?)doc.Root!.Attribute("advMode")=="auto"&&!before.SequenceEqual(after)&&p.CanUndo,"Routed advance-mode toggle did not refresh the exact stored value or history");
            Click("UndoButton");Layout(window);Require(before.SequenceEqual(p.GetPackagePartBytes(part))&&!p.Slides.Single().AdvancesAutomatically&&check.IsChecked==false,"Advance-mode Undo did not restore exact source and control state");
        });
        Check("Mapped slide revisit token is exposed only as accessible uninterpreted evidence", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var before=p.GetPackagePartBytes(slide.PartName);var evidence=Control<TextBlock>(window,"RevisitModeEvidenceText");
            Require(evidence.Text.Contains("Stored revisit token: auto",StringComparison.Ordinal)&&evidence.Text.Contains("uninterpreted",StringComparison.OrdinalIgnoreCase)&&AutomationProperties.GetName(evidence)=="Stored slide revisit source evidence"&&AutomationProperties.GetHelpText(evidence).Contains("does not interpret",StringComparison.OrdinalIgnoreCase),"Revisit evidence was absent, semantic or inaccessible");
            Require(before.SequenceEqual(p.GetPackagePartBytes(slide.PartName))&&!p.CanUndo,"Reading revisit evidence changed source/history");
        });
        Check("Manual recovery command scans only on activation and creates a separate verified copy", () =>
        {
            var active=Field<StoryProject>(window,"_project");var activePart=active.Slides.Single().PartName;var activeBytes=active.GetPackagePartBytes(activePart);var activeHash=Hash(active.FilePath);var activePending=active.PendingChanges;var source=StoryProject.Open(active.FilePath);var sourcePart=source.Slides.Single().PartName;var text=Encoding.UTF8.GetString(source.GetPackagePartBytes(sourcePart));Require(text.Contains("</sld>",StringComparison.Ordinal),"Recovery UI fixture could not locate the generated slide root");source.ApplyPackageChanges(new Dictionary<string,byte[]>{{sourcePart,new UTF8Encoding(false,true).GetBytes(text.Replace("</sld>","<!-- manual recovery fixture --></sld>",StringComparison.Ordinal))}},new Dictionary<string,byte[]>(),Array.Empty<string>());
            var recoveryRoot=Path.Combine(temporary,"manual-recovery","StoryCanvas","Recovery");Directory.CreateDirectory(recoveryRoot);var snapshot=source.CreateRecoverySnapshotPlan(recoveryRoot,Guid.Parse("66666666-7777-4888-8999-aaaaaaaaaaaa"),new DateTimeOffset(2026,11,24,2,0,0,TimeSpan.Zero));var written=source.WriteRecoverySnapshot(snapshot);var recoveryHash=Hash(snapshot.RecoveryStoryPath);var metadataHash=Hash(snapshot.MetadataPath);var destination=Next();var messages=0;
            Set(window,"_getRecoveryRoot",new Func<string>(()=>recoveryRoot));Set(window,"_showRecoverySelectionDialog",new Func<RecoverySelectionDialog,bool?>(dialog=>{Require(dialog.CandidateList.Items.Count==1&&dialog.CandidateList.SelectedIndex==-1&&!dialog.ChooseButton.IsEnabled&&AutomationProperties.GetName(dialog.CandidateList)=="Recoverable project copies"&&AutomationProperties.GetName(dialog.EvidenceText)=="Selected recovery evidence","Recovery dialog did not require an accessible explicit selection");dialog.CandidateList.SelectedIndex=0;Layout(dialog);Require(dialog.ChooseButton.IsEnabled&&dialog.WarningText.Text.Contains("original source still matches",StringComparison.OrdinalIgnoreCase)&&dialog.EvidenceText.Text.Contains(written.StorySha256,StringComparison.Ordinal)&&dialog.EvidenceText.Text.Contains(snapshot.SourceSha256,StringComparison.Ordinal),"Recovery dialog lost source-state warning or exact package/source evidence");return dialog.TryAccept();}));Set(window,"_pickRecoveryDestination",new Func<StoryRecoverySelectionItem,string?>(item=>{Require(item.RecoveryId==snapshot.RecoveryId&&item.PackageSha256==written.StorySha256,"Recovery route changed the selected evidence");return destination;}));Set(window,"_showRecoveryMessage",new Action<string,string,MessageBoxImage>((title,message,image)=>{Require(title=="Recovery copy created"&&message.Contains(destination,StringComparison.Ordinal)&&message.Contains("not opened automatically",StringComparison.OrdinalIgnoreCase)&&image==MessageBoxImage.Information,"Recovery completion notice overstated or lost the separate-copy destination");messages++;}));
            Require(!File.Exists(destination),"Recovery UI fixture destination already exists");Click("RecoveryButton");Wait(()=>!Field<bool>(window,"_busy")&&File.Exists(destination));Layout(window);Require(messages==1&&ReferenceEquals(active,Field<StoryProject>(window,"_project"))&&active.PendingChanges==activePending&&activeBytes.SequenceEqual(active.GetPackagePartBytes(activePart))&&Hash(active.FilePath)==activeHash,"Recovery route replaced or changed the current editor project");Require(Hash(destination)==written.StorySha256&&Hash(snapshot.RecoveryStoryPath)==recoveryHash&&Hash(snapshot.MetadataPath)==metadataHash&&StoryProject.Open(destination).GetPackagePartBytes(sourcePart).SequenceEqual(source.GetPackagePartBytes(sourcePart)),"Recovery route lost exact output or changed recovery evidence");
        });
        Check("Old-recovery review explicitly moves one proven redundant copy without deletion", () =>
        {
            var active=Field<StoryProject>(window,"_project");var activePart=active.Slides.Single().PartName;var activeBytes=active.GetPackagePartBytes(activePart);var activeHash=Hash(active.FilePath);var activePending=active.PendingChanges;var source=StoryProject.Open(active.FilePath);var sourcePart=source.Slides.Single().PartName;var sourceText=Encoding.UTF8.GetString(source.GetPackagePartBytes(sourcePart));source.ApplyPackageChanges(new Dictionary<string,byte[]>{{sourcePart,new UTF8Encoding(false,true).GetBytes(sourceText.Replace("</sld>","<!-- cleanup fixture --></sld>",StringComparison.Ordinal))}},new Dictionary<string,byte[]>(),Array.Empty<string>());var baseRoot=Path.Combine(temporary,"recovery-cleanup-ui","StoryCanvas");var recoveryRoot=Path.Combine(baseRoot,"Recovery");var trashRoot=Path.Combine(baseRoot,"RecoveryTrash");Directory.CreateDirectory(recoveryRoot);var captured=new[]{new DateTimeOffset(2026,6,1,1,0,0,TimeSpan.Zero),new DateTimeOffset(2026,7,1,1,0,0,TimeSpan.Zero),new DateTimeOffset(2026,8,1,1,0,0,TimeSpan.Zero),new DateTimeOffset(2026,9,1,1,0,0,TimeSpan.Zero)};var plans=captured.Select((utc,index)=>source.CreateRecoverySnapshotPlan(recoveryRoot,new Guid(1500+index,0,0,0x80,0,0,0,0,0,0,1),utc)).ToArray();var writes=plans.Select(source.WriteRecoverySnapshot).ToArray();var oldest=StoryRecoveryCatalog.Scan(recoveryRoot).Candidates.Single(candidate=>candidate.RecoveryId==plans[0].RecoveryId);var recoveryHash=Hash(oldest.RecoveryStoryPath);var metadataHash=Hash(oldest.MetadataPath);var messages=0;
            Set(window,"_getRecoveryRoot",new Func<string>(()=>recoveryRoot));Set(window,"_getRecoveryTrashRoot",new Func<string>(()=>trashRoot));Set(window,"_recoveryCleanupClock",new Func<DateTimeOffset>(()=>new DateTimeOffset(2026,11,24,12,0,0,TimeSpan.Zero)));Set(window,"_showRecoverySelectionDialog",new Func<RecoverySelectionDialog,bool?>(dialog=>{Layout(dialog);Require(AutomationProperties.GetName(dialog.ReviewOldCopiesButton)=="Review redundant older recovery copies"&&AutomationProperties.GetHelpText(dialog.ReviewOldCopiesButton).Contains("Nothing is permanently deleted",StringComparison.Ordinal),"Recovery dialog lacks the accessible explicit old-copy review handoff");return dialog.TryReviewOldCopies();}));Set(window,"_showRecoveryCleanupDialog",new Func<RecoveryCleanupDialog,bool?>(dialog=>{Layout(dialog);Require(dialog.CandidateList.Items.Count==1&&dialog.CandidateList.SelectedIndex==-1&&!dialog.QuarantineButton.IsEnabled&&AutomationProperties.GetName(dialog.CandidateList)=="Redundant older recovery copies eligible for quarantine"&&AutomationProperties.GetName(dialog.EvidenceText)=="Selected recovery quarantine evidence"&&AutomationProperties.GetHelpText(dialog.QuarantineButton).Contains("does not permanently delete",StringComparison.OrdinalIgnoreCase)&&AutomationProperties.GetName(dialog.ReviewTrashButton)=="Review recovery copies already in RecoveryTrash","Recovery cleanup dialog preselected evidence, exposed the wrong set or lacked its accessible no-delete/review boundary");dialog.CandidateList.SelectedIndex=0;Layout(dialog);Require(dialog.QuarantineButton.IsEnabled&&dialog.PolicyText.Text.Contains("3 newest",StringComparison.Ordinal)&&dialog.PolicyText.Text.Contains("30 days",StringComparison.Ordinal)&&dialog.WarningText.Text.Contains("does not delete",StringComparison.OrdinalIgnoreCase)&&dialog.EvidenceText.Text.Contains(oldest.PackageSha256,StringComparison.Ordinal)&&dialog.EvidenceText.Text.Contains(oldest.SourceSha256,StringComparison.Ordinal),"Recovery cleanup dialog lost its exact policy, warning or selected evidence");return dialog.TryAccept();}));Set(window,"_showRecoveryMessage",new Action<string,string,MessageBoxImage>((title,message,image)=>{Require(title=="Recovery copy moved"&&message.Contains(Path.Combine(trashRoot,oldest.RecoveryId.ToString("D")),StringComparison.Ordinal)&&message.Contains(recoveryHash,StringComparison.Ordinal)&&message.Contains("not permanently deleted",StringComparison.OrdinalIgnoreCase)&&image==MessageBoxImage.Information,"Recovery cleanup completion notice lost exact recoverable evidence or overstated deletion");messages++;}));var button=Control<Button>(window,"RecoveryButton");Require(button.IsEnabled&&AutomationProperties.GetName(button)=="Review recoverable project copies","Recovery command is unavailable or inaccessible");Click("RecoveryButton");Wait(()=>!Field<bool>(window,"_busy")&&messages==1);Layout(window);var moved=Path.Combine(trashRoot,oldest.RecoveryId.ToString("D"));Require(!Directory.Exists(oldest.RecoveryDirectory)&&Directory.Exists(moved)&&Hash(Path.Combine(moved,"recovery.story"))==recoveryHash&&Hash(Path.Combine(moved,"recovery.json"))==metadataHash&&StoryRecoveryCatalog.Scan(recoveryRoot).Candidates.Count==3,"Recovery cleanup did not move exactly one selected copy with unchanged evidence");Require(ReferenceEquals(active,Field<StoryProject>(window,"_project"))&&active.PendingChanges==activePending&&activeBytes.SequenceEqual(active.GetPackagePartBytes(activePart))&&Hash(active.FilePath)==activeHash&&Directory.EnumerateDirectories(trashRoot).Count()==1,"Recovery cleanup changed the active/source project or moved more than one recovery");
            Set(window,"_showRecoveryCleanupDialog",new Func<RecoveryCleanupDialog,bool?>(dialog=>{Layout(dialog);Require(dialog.CandidateList.Items.Count==0&&!dialog.QuarantineButton.IsEnabled&&AutomationProperties.GetHelpText(dialog.ReviewTrashButton).Contains("does not restore or delete",StringComparison.OrdinalIgnoreCase),"Recovery cleanup did not expose only the explicit RecoveryTrash review route after conservative candidates were exhausted");return dialog.TryReviewTrash();}));Set(window,"_showRecoveryTrashDialog",new Func<RecoveryTrashDialog,bool?>(dialog=>{Layout(dialog);Require(dialog.CandidateList.Items.Count==1&&dialog.CandidateList.SelectedIndex==-1&&!dialog.RestoreButton.IsEnabled&&AutomationProperties.GetName(dialog.CandidateList)=="Recovery copies in recoverable quarantine storage"&&AutomationProperties.GetName(dialog.EvidenceText)=="Selected RecoveryTrash evidence"&&AutomationProperties.GetHelpText(dialog.RestoreButton).Contains("does not open, overwrite or delete",StringComparison.OrdinalIgnoreCase),"RecoveryTrash dialog preselected/restored evidence or lacked its accessible boundary");dialog.CandidateList.SelectedIndex=0;Layout(dialog);Require(dialog.RestoreButton.IsEnabled&&dialog.WarningText.Text.Contains("will not be opened",StringComparison.OrdinalIgnoreCase)&&dialog.EvidenceText.Text.Contains(recoveryHash,StringComparison.Ordinal)&&dialog.EvidenceText.Text.Contains(oldest.SourceSha256,StringComparison.Ordinal),"RecoveryTrash dialog lost its exact selected evidence or safety warning");return dialog.TryAccept();}));Set(window,"_showRecoveryMessage",new Action<string,string,MessageBoxImage>((title,message,image)=>{Require(title=="Recovery copy restored"&&message.Contains(oldest.RecoveryDirectory,StringComparison.Ordinal)&&message.Contains(recoveryHash,StringComparison.Ordinal)&&message.Contains("No project was opened, overwritten or permanently deleted",StringComparison.Ordinal)&&image==MessageBoxImage.Information,"RecoveryTrash restore notice lost exact destination/evidence or safety boundary");messages++;}));Click("RecoveryButton");Wait(()=>!Field<bool>(window,"_busy")&&messages==2);Layout(window);Require(!Directory.Exists(moved)&&Directory.Exists(oldest.RecoveryDirectory)&&Hash(Path.Combine(oldest.RecoveryDirectory,"recovery.story"))==recoveryHash&&Hash(Path.Combine(oldest.RecoveryDirectory,"recovery.json"))==metadataHash&&StoryRecoveryCatalog.Scan(recoveryRoot).Candidates.Count==4&&StoryRecoveryCatalog.ScanRecoveryTrash(trashRoot).Entries.Count==0,"RecoveryTrash route did not restore exactly one selected copy with unchanged evidence");Require(ReferenceEquals(active,Field<StoryProject>(window,"_project"))&&active.PendingChanges==activePending&&activeBytes.SequenceEqual(active.GetPackagePartBytes(activePart))&&Hash(active.FilePath)==activeHash,"RecoveryTrash restore changed the active/source project or history");
        });
        Check("Prior-session review is explicit, accessible and routes only after the user chooses recovery review", () =>
        {
            var active=Field<StoryProject>(window,"_project");var activeHash=Hash(active.FilePath);var activePart=active.Slides.Single().PartName;var activeBytes=active.GetPackagePartBytes(activePart);var source=StoryProject.Open(active.FilePath);var sessionRoot=Path.Combine(temporary,"prior-session-ui","StoryCanvas","Session");Directory.CreateDirectory(sessionRoot);var markerPlan=source.CreateCrashSessionMarkerPlan(sessionRoot,Guid.Parse("aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee"),new DateTimeOffset(2026,11,24,5,0,0,TimeSpan.Zero));source.WriteCrashSessionMarker(markerPlan);var markerHash=Hash(markerPlan.MarkerPath);var reviewCalls=0;
            Set(window,"_getSessionRoot",new Func<string>(()=>sessionRoot));Set(window,"_showPriorSessionReviewDialog",new Func<PriorSessionReviewDialog,bool?>(dialog=>{Layout(dialog);Require(dialog.Title=="Prior session review"&&AutomationProperties.GetName(dialog.SummaryText)=="Prior-session marker explanation"&&AutomationProperties.GetHelpText(dialog.StateText)=="Recorded source state"&&AutomationProperties.GetName(dialog.StateText).Length==0&&AutomationProperties.GetName(dialog.EvidenceText)=="Prior-session marker and source evidence"&&AutomationProperties.GetName(dialog.ReviewButton)=="Review recoverable project copies","Prior-session review controls are not accessible");Require(!dialog.SummaryText.Text.Contains("crash",StringComparison.OrdinalIgnoreCase)&&dialog.StateText.Text.Contains("Matching",StringComparison.Ordinal)&&dialog.EvidenceText.Text.Contains(markerPlan.MarkerSha256,StringComparison.Ordinal)&&dialog.EvidenceText.Text.Contains(markerPlan.SourceSha256,StringComparison.Ordinal),"Prior-session dialog inferred a crash or lost exact marker/source evidence");return dialog.TryReview();}));Set(window,"_reviewRecoveries",new Action(()=>reviewCalls++));Click("PriorSessionButton");Wait(()=>!Field<bool>(window,"_busy"));Layout(window);Require(reviewCalls==1&&File.Exists(markerPlan.MarkerPath)&&Hash(markerPlan.MarkerPath)==markerHash&&ReferenceEquals(active,Field<StoryProject>(window,"_project"))&&Hash(active.FilePath)==activeHash&&activeBytes.SequenceEqual(active.GetPackagePartBytes(activePart)),"Prior-session review removed evidence, changed the active project or routed without explicit review");
        });
        Check("Diagnostics route explicitly copies or saves only exact rendered evidence", () =>
        {
            var active=Field<StoryProject>(window,"_project");var activeHash=Hash(active.FilePath);var activePart=active.Slides.Single().PartName;var activeBytes=active.GetPackagePartBytes(activePart);var pending=active.PendingChanges;var evidenceRoot=Path.Combine(temporary,"diagnostics-ui");var recoveryRoot=Path.Combine(evidenceRoot,"StoryCanvas","Recovery");var sessionRoot=Path.Combine(evidenceRoot,"StoryCanvas","Session");Directory.CreateDirectory(recoveryRoot);Directory.CreateDirectory(sessionRoot);var generated=new DateTimeOffset(2026,11,24,7,0,0,TimeSpan.Zero);var providerCalls=0;var dialogCalls=0;var writeCalls=0;var saved=Path.Combine(temporary,"saved-diagnostics-"+(++serial)+".txt");string? copied=null;StoryDiagnosticsTextDocument? routed=null;
            Set(window,"_getRecoveryRoot",new Func<string>(()=>recoveryRoot));Set(window,"_getSessionRoot",new Func<string>(()=>sessionRoot));Set(window,"_diagnosticsClock",new Func<DateTimeOffset>(()=>generated));Set(window,"_createDiagnosticsReport",new Func<StoryProject,DateTimeOffset,StoryDiagnosticsReport>((project,utc)=>{providerCalls++;var catalog=StoryRecoveryCatalog.Scan(recoveryRoot);var retention=StoryRecoveryCatalog.CreateRetentionPlan(catalog,3,TimeSpan.FromDays(7),utc);return project.CreateDiagnosticsReport(catalog,retention,null,utc);}));Set(window,"_createDiagnosticsDialog",new Func<StoryDiagnosticsTextDocument,DiagnosticsDialog>(document=>{routed=document;return new DiagnosticsDialog(document,text=>copied=text,_=>saved,(exact,path)=>{writeCalls++;return StoryDiagnosticsTextWriter.WriteFresh(exact,path);});}));Set(window,"_showDiagnosticsDialog",new Func<DiagnosticsDialog,bool?>(dialog=>{dialogCalls++;Layout(dialog);Require(dialog.Title=="TramaRamo diagnostics"&&AutomationProperties.GetName(dialog.SummaryText)=="Diagnostics rendering evidence"&&AutomationProperties.GetName(dialog.ReportText)=="Read-only TramaRamo diagnostics report"&&AutomationProperties.GetName(dialog.CopyButton)=="Copy exact diagnostics text"&&AutomationProperties.GetName(dialog.SaveButton)=="Save exact diagnostics report to a new text file"&&AutomationProperties.GetHelpText(dialog.SaveButton).Contains("never replaced",StringComparison.OrdinalIgnoreCase)&&dialog.ReportText.IsReadOnly,"Diagnostics viewer controls are not accessible or read-only");Require(dialog.ReportText.Text.Contains(active.FilePath,StringComparison.Ordinal)&&dialog.ReportText.Text.Contains("Candidates: 0",StringComparison.Ordinal)&&dialog.ReportText.Text.Contains("None recorded.",StringComparison.Ordinal)&&dialog.ReportText.Text.Contains("did not repair, delete, restore, open, save, or publish",StringComparison.Ordinal),"Diagnostics viewer lost current project, empty recovery/session evidence or scope boundary");Require(!File.Exists(saved)&&writeCalls==0,"Diagnostics report was written before explicit Save");Require(dialog.TryCopy()&&dialog.ValidationText.Text.StartsWith("Copied",StringComparison.Ordinal),"Explicit diagnostics copy did not report success");Require(dialog.TrySave()&&dialog.ValidationText.Text.Contains(saved,StringComparison.Ordinal)&&File.Exists(saved),"Explicit diagnostics Save did not report or create the fresh destination");return false;}));
            var button=Control<Button>(window,"DiagnosticsButton");Require(providerCalls==0&&button.IsEnabled&&AutomationProperties.GetName(button)=="Create read-only diagnostics report","Diagnostics evidence was collected before activation or the command is unavailable/unnamed");Click("DiagnosticsButton");Wait(()=>!Field<bool>(window,"_busy")&&dialogCalls==1);Layout(window);Require(providerCalls==1&&writeCalls==1&&routed!=null&&copied==routed.Text&&routed.ReportEvidenceSha256.Length==64&&routed.Utf8Sha256==Convert.ToHexString(SHA256.HashData(new UTF8Encoding(false,true).GetBytes(routed.Text)))&&File.ReadAllText(saved,new UTF8Encoding(false,true))==routed.Text&&Hash(saved)==routed.Utf8Sha256,"Diagnostics route did not render, copy and save one exact deterministic document");Require(ReferenceEquals(active,Field<StoryProject>(window,"_project"))&&active.PendingChanges==pending&&activeBytes.SequenceEqual(active.GetPackagePartBytes(activePart))&&Hash(active.FilePath)==activeHash&&!Directory.EnumerateFileSystemEntries(recoveryRoot).Any()&&!Directory.EnumerateFileSystemEntries(sessionRoot).Any(),"Diagnostics route changed project/source/history or wrote recovery/session evidence");
        });
        Check("Legacy working-copy route preserves exact opaque bytes without conversion or opening", () =>
        {
            var active=Field<StoryProject>(window,"_project");var activePart=active.Slides.Single().PartName;var activeBytes=active.GetPackagePartBytes(activePart);var activeHash=Hash(active.FilePath);var source=Path.Combine(temporary,"legacy-route-source.story");var destination=Path.Combine(temporary,"legacy-route-copy.story");var opaque=Enumerable.Range(0,2048).Select(index=>(byte)(index%251)).ToArray();File.WriteAllBytes(source,opaque);var sourceHash=Hash(source);var header=new StoryLegacyOleHeader(62,3,512,64,0,1,0,0,4096,0xFFFFFFFE,0,0xFFFFFFFE,0);var inventory=new StoryLegacyOleInventory(source,opaque.LongLength,sourceHash,header,Array.Empty<StoryLegacyOleDirectoryEntry>(),Array.Empty<StoryLegacyOleAllocation>(),Array.Empty<StoryLegacyOleStreamFingerprint>(),0,0,0,0,0,0,0,0);var inspectCalls=0;var writeCalls=0;var messageCalls=0;
            Set(window,"_pickLegacySource",new Func<string?>(()=>source));Set(window,"_inspectLegacySource",new Func<string,StoryLegacyOleInventory>(path=>{inspectCalls++;Require(path==source&&!File.Exists(destination),"Legacy route changed source selection or wrote before inspection");return inventory;}));Set(window,"_pickLegacyDestination",new Func<StoryLegacyOleInventory,string?>(item=>{Require(ReferenceEquals(item,inventory)&&!File.Exists(destination),"Legacy route lost inspected evidence or wrote before destination choice");return destination;}));Set(window,"_writeLegacyWorkingCopy",new Func<StoryLegacyOleInventory,string,StoryLegacyOleWorkingCopyResult>((item,path)=>{writeCalls++;Require(ReferenceEquals(item,inventory)&&path==destination&&!File.Exists(path),"Legacy route changed inventory/destination or requested overwrite");File.WriteAllBytes(path,File.ReadAllBytes(item.SourcePath));return new StoryLegacyOleWorkingCopyResult(item.SourcePath,path,item.SourceSize,item.SourceSha256);}));Set(window,"_showLegacyCopyMessage",new Action<string,string,MessageBoxImage>((title,message,image)=>{Require(title=="Legacy working copy created"&&message.Contains(destination,StringComparison.Ordinal)&&message.Contains(sourceHash,StringComparison.Ordinal)&&message.Contains("not converted or opened automatically",StringComparison.OrdinalIgnoreCase)&&image==MessageBoxImage.Information,"Legacy completion notice lost exact evidence or overstated conversion/open behavior");messageCalls++;}));var button=Control<Button>(window,"LegacyCopyButton");Require(button.IsEnabled&&AutomationProperties.GetName(button)=="Create a preserved legacy project working copy"&&AutomationProperties.GetHelpText(button).Contains("byte-identical",StringComparison.OrdinalIgnoreCase),"Legacy working-copy command is unavailable or lacks its accessible boundary");Click("LegacyCopyButton");Wait(()=>!Field<bool>(window,"_busy")&&messageCalls==1);Layout(window);Require(inspectCalls==1&&writeCalls==1&&File.ReadAllBytes(destination).SequenceEqual(opaque)&&Hash(destination)==sourceHash&&Hash(source)==sourceHash&&ReferenceEquals(active,Field<StoryProject>(window,"_project"))&&activeBytes.SequenceEqual(active.GetPackagePartBytes(activePart))&&Hash(active.FilePath)==activeHash,"Legacy route changed opaque/source/project bytes, failed exact output, or opened another project");
        });
        Check("Opt-in recovery coordinator stays disabled by default and serializes exact scheduled snapshots", () =>
        {
            var active=Field<StoryProject>(window,"_project");var project=StoryProject.Open(active.FilePath);var part=project.Slides.Single().PartName;var text=Encoding.UTF8.GetString(project.GetPackagePartBytes(part));project.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(text.Replace("</sld>","<!-- coordinator recovery fixture --></sld>",StringComparison.Ordinal))}},new Dictionary<string,byte[]>(),Array.Empty<string>());var dirty=project.GetPackagePartBytes(part);var pending=project.PendingChanges;var rootPath=Path.Combine(temporary,"coordinator","StoryCanvas","Recovery");Directory.CreateDirectory(rootPath);var clock=new DateTimeOffset(2026,11,24,3,0,0,TimeSpan.Zero);var serialId=0;var coordinator=new StoryRecoveryCoordinator(()=>project,rootPath,TimeSpan.FromMinutes(5),TimeSpan.FromSeconds(30),()=>clock,()=>new Guid(800+serialId++,0,0,0x80,0,0,0,0,0,0,1));
            StoryRecoveryCoordinatorStatus Tick(StoryRecoveryCoordinator owner){var task=owner.TickAsync();Wait(()=>task.IsCompleted);return task.GetAwaiter().GetResult();}var disabled=Tick(coordinator);Require(disabled.Outcome==StoryRecoveryCoordinatorOutcome.Disabled&&!coordinator.IsEnabled&&!Directory.EnumerateFileSystemEntries(rootPath).Any(),"Disabled coordinator scheduled or wrote recovery data");coordinator.Enable();var first=Tick(coordinator);Require(first is { Outcome:StoryRecoveryCoordinatorOutcome.Succeeded, Decision:{ Reason:StoryRecoveryScheduleReason.Ready }, WriteResult:not null }&&Directory.Exists(first.WriteResult.RecoveryDirectory)&&!coordinator.IsWriteInFlight,"Enabled coordinator did not publish one exact scheduled recovery");var count=Directory.EnumerateDirectories(rootPath).Count();var deferred=Tick(coordinator);Require(deferred is { Outcome:StoryRecoveryCoordinatorOutcome.Deferred, Decision:{ Reason:StoryRecoveryScheduleReason.IntervalPending } }&&Directory.EnumerateDirectories(rootPath).Count()==count,"Coordinator ignored the interval or wrote a duplicate snapshot");clock=clock.AddMinutes(6);var second=Tick(coordinator);Require(second.Outcome==StoryRecoveryCoordinatorOutcome.Succeeded&&Directory.EnumerateDirectories(rootPath).Count()==count+1,"Coordinator did not write the next eligible snapshot");coordinator.Disable();Require(Tick(coordinator).Outcome==StoryRecoveryCoordinatorOutcome.Disabled,"Coordinator did not honor explicit disable");
            var badRoot=Path.Combine(temporary,"missing-parent","StoryCanvas","Recovery");var failing=new StoryRecoveryCoordinator(()=>project,badRoot,TimeSpan.FromMinutes(5),TimeSpan.FromSeconds(30),()=>clock,()=>Guid.Parse("99999999-aaaa-4bbb-8ccc-dddddddddddd"));failing.Enable();var failed=Tick(failing);Require(failed.Outcome==StoryRecoveryCoordinatorOutcome.Failed&&failed.LastFailedAttemptUtc==clock&&!string.IsNullOrWhiteSpace(failed.ErrorMessage),"Coordinator did not record a failed plan/write attempt");var backedOff=Tick(failing);Require(backedOff is { Outcome:StoryRecoveryCoordinatorOutcome.Deferred, Decision:{ Reason:StoryRecoveryScheduleReason.RetryPending } },"Coordinator did not apply retry backoff after failure");Require(dirty.SequenceEqual(project.GetPackagePartBytes(part))&&project.PendingChanges==pending&&project.IsDirty&&project.CanUndo,"Coordinator changed the open dirty project or its history");
        });
        Check("Session recovery opt-in starts one serialized live timer without touching the source", () =>
        {
            var active=Field<StoryProject>(window,"_project");var part=active.Slides.Single().PartName;var original=active.GetPackagePartBytes(part);var sourceHash=Hash(active.FilePath);var xml=Encoding.UTF8.GetString(original);active.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(xml.Replace("</sld>","<!-- session recovery timer fixture --></sld>",StringComparison.Ordinal))}},new Dictionary<string,byte[]>(),Array.Empty<string>());var dirty=active.GetPackagePartBytes(part);var pending=active.PendingChanges;var baseRoot=Path.Combine(temporary,"session-recovery-timer");Directory.CreateDirectory(baseRoot);var recoveryRoot=Path.Combine(baseRoot,"StoryCanvas","Recovery");var clock=new DateTimeOffset(2026,11,24,8,0,0,TimeSpan.Zero);var serialId=0;
            Set(window,"_getRecoveryRoot",new Func<string>(()=>recoveryRoot));Set(window,"_createRecoveryCoordinator",new Func<StoryRecoveryCoordinator>(()=>new StoryRecoveryCoordinator(()=>Field<StoryProject>(window,"_project"),recoveryRoot,TimeSpan.FromMinutes(5),TimeSpan.FromSeconds(30),()=>clock,()=>new Guid(1200+serialId++,0,0,0x80,0,0,0,0,0,0,1))));var check=Control<CheckBox>(window,"RecoverySnapshotsCheck");var remember=Control<CheckBox>(window,"RememberRecoveryChoiceCheck");Require(check.IsChecked!=true&&remember.IsChecked!=true&&AutomationProperties.GetName(check)=="Enable automatic recovery snapshots"&&AutomationProperties.GetHelpText(check).Contains("Off by default",StringComparison.Ordinal)&&AutomationProperties.GetName(remember)=="Remember automatic recovery snapshot choice"&&AutomationProperties.GetHelpText(remember).Contains("never stores or opens course content",StringComparison.OrdinalIgnoreCase)&&!Directory.Exists(recoveryRoot),"Recovery timer/remember controls were enabled, inaccessible or wrote before explicit opt-in");
            check.IsChecked=true;Wait(()=>Directory.Exists(recoveryRoot)&&Directory.EnumerateDirectories(recoveryRoot).Count()==1&&!Field<StoryRecoveryCoordinator>(window,"_recoveryCoordinator").IsWriteInFlight);Layout(window);var timer=Field<DispatcherTimer>(window,"_recoverySnapshotTimer");Require(timer.IsEnabled&&Field<StoryRecoveryCoordinator>(window,"_recoveryCoordinator").IsEnabled&&Control<TextBlock>(window,"StatusText").Text.Contains("Recovery snapshot created",StringComparison.Ordinal)&&dirty.SequenceEqual(active.GetPackagePartBytes(part))&&active.PendingChanges==pending&&Hash(active.FilePath)==sourceHash,"Session opt-in did not run one live verified recovery or changed the source/project history");
            check.IsChecked=false;Layout(window);Require(!timer.IsEnabled&&!Field<StoryRecoveryCoordinator>(window,"_recoveryCoordinator").IsEnabled&&Directory.EnumerateDirectories(recoveryRoot).Count()==1&&Control<TextBlock>(window,"StatusText").Text.Contains("off for this session",StringComparison.OrdinalIgnoreCase),"Session opt-out did not stop the timer/coordinator or wrote another snapshot");active.Undo();Require(original.SequenceEqual(active.GetPackagePartBytes(part))&&Hash(active.FilePath)==sourceHash,"Session recovery timer fixture did not restore exact project/source state");
        });
        Check("Remembered recovery choice loads explicitly and can be cleared without changing the course", () =>
        {
            var active=Field<StoryProject>(window,"_project");var part=active.Slides.Single().PartName;var before=active.GetPackagePartBytes(part);var sourceHash=Hash(active.FilePath);var pending=active.PendingChanges;var baseRoot=Path.Combine(temporary,"remembered-recovery");Directory.CreateDirectory(baseRoot);var preferenceDirectory=Path.Combine(baseRoot,"StoryCanvas");StoryRecoveryPreferenceStore.Write(preferenceDirectory,true,true);var recoveryRoot=Path.Combine(preferenceDirectory,"Recovery");Set(window,"_getRecoveryPreferenceDirectory",new Func<string>(()=>preferenceDirectory));Set(window,"_getRecoveryRoot",new Func<string>(()=>recoveryRoot));Set(window,"_recoveryCoordinator",null!);Set(window,"_createRecoveryCoordinator",new Func<StoryRecoveryCoordinator>(()=>new StoryRecoveryCoordinator(()=>Field<StoryProject>(window,"_project"),recoveryRoot,TimeSpan.FromMinutes(5),TimeSpan.FromSeconds(30))));Set(window,"_recoveryPreferenceLoaded",false);Call(window,"LoadRecoverySnapshotPreference");Wait(()=>Control<CheckBox>(window,"RecoverySnapshotsCheck").IsChecked==true&&Field<DispatcherTimer>(window,"_recoverySnapshotTimer").IsEnabled);Layout(window);var check=Control<CheckBox>(window,"RecoverySnapshotsCheck");var remember=Control<CheckBox>(window,"RememberRecoveryChoiceCheck");Require(remember.IsChecked==true&&check.IsChecked==true&&StoryRecoveryPreferenceStore.Read(preferenceDirectory) is { IsValid:true, RememberChoice:true, AutomaticSnapshots:true },"Remembered recovery choice did not load and enable the existing safe coordinator route");remember.IsChecked=false;Layout(window);var cleared=StoryRecoveryPreferenceStore.Read(preferenceDirectory);Require(cleared is { IsValid:true, RememberChoice:false, AutomaticSnapshots:false }&&check.IsChecked==true,"Clearing remember-choice unexpectedly stopped this session or failed to persist the fail-closed next-start state");check.IsChecked=false;Layout(window);Require(!Field<DispatcherTimer>(window,"_recoverySnapshotTimer").IsEnabled&&before.SequenceEqual(active.GetPackagePartBytes(part))&&active.PendingChanges==pending&&Hash(active.FilePath)==sourceHash,"Remembered recovery route changed course/source/history or left its timer running");
        });
        Check("Mapped project variable creates through an accessible routed dialog", () =>
        {
            var p=Field<StoryProject>(window,"_project");var part="story/story.xml";var baseBytes=p.GetPackagePartBytes(part);Control<TabControl>(window,"InspectorTabs").SelectedItem=Control<TabItem>(window,"DataInspectorTab");Call(window,"RefreshVariables",(object?)null);Layout(window);var create=Control<Button>(window,"NewVariableButton");Require(create.IsEnabled&&AutomationProperties.GetName(create)=="Create project variable","New variable control unavailable or unnamed");Set(window,"_showVariableCreationDialog",new Func<VariableCreationDialog,bool?>(dialog=>{Require(AutomationProperties.GetName(dialog.NameInput)=="New variable name"&&AutomationProperties.GetName(dialog.TypeInput)=="New variable type"&&AutomationProperties.GetName(dialog.DefaultInput)=="New variable default value","Variable creation fields were not accessible");dialog.NameInput.Text="CoursePoints7B2D9F";dialog.TypeInput.SelectedIndex=1;dialog.DefaultInput.Text="4.50";return dialog.TryAccept();}));Click("NewVariableButton");Layout(window);var combo=Control<ComboBox>(window,"EditableVariableCombo");var created=p.Variables.Single(variable=>variable.Name=="CoursePoints7B2D9F");Require(created.DataType=="num"&&created.Value=="4.5"&&created.Kind=="user"&&combo.SelectedItem is StoryVariable selected&&selected.Name=="CoursePoints7B2D9F"&&p.CanUndo,"Routed variable creation lost type/default/selection/history");var node=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="CoursePoints7B2D9F");Require(Guid.TryParseExact((string?)node.Attribute("g"),"D",out var id)&&id!=Guid.Empty&&Guid.TryParseExact((string?)node.Attribute("verG"),"D",out var version)&&version!=Guid.Empty&&id!=version&&(string?)node.Attribute("isRandom")=="false"&&(string?)node.Attribute("defaultEmptyIfZero")=="false","Routed variable creation emitted incomplete ownership fields");var createdBytes=p.GetPackagePartBytes(part);var delete=Control<Button>(window,"DeleteVariableButton");Require(delete.IsEnabled&&AutomationProperties.GetName(delete)=="Delete selected mapped variable"&&AutomationProperties.GetHelpText(delete).Contains("unused",StringComparison.OrdinalIgnoreCase),"Unused-variable Delete control unavailable or unnamed");Click("DeleteVariableButton");Layout(window);Require(p.Variables.All(variable=>variable.Name!="CoursePoints7B2D9F")&&p.CanUndo,"Routed variable deletion did not remove the selected complete record");Click("UndoButton");Layout(window);Require(createdBytes.SequenceEqual(p.GetPackagePartBytes(part))&&p.Variables.Any(variable=>variable.Name=="CoursePoints7B2D9F"),"Variable deletion Undo did not restore exact created source");Click("UndoButton");Layout(window);Require(baseBytes.SequenceEqual(p.GetPackagePartBytes(part))&&p.Variables.All(variable=>variable.Name!="CoursePoints7B2D9F"),"Variable creation Undo did not restore exact project source");
        });
        Check("Mapped user variable default edits through the Data tab and keeps type and identity", () =>
        {
            var p=Field<StoryProject>(window,"_project");var part="story/story.xml";var baseBytes=p.GetPackagePartBytes(part);var story=XDocument.Parse(Encoding.UTF8.GetString(baseBytes).TrimStart('\uFEFF'),LoadOptions.PreserveWhitespace);var list=story.Root!.Elements().Single(e=>e.Name.LocalName=="varLst");var ns=list.Name.Namespace;list.Add(new XElement(ns+"var",new XAttribute("g","77777777-7777-4777-8777-777777777771"),new XAttribute("verG","77777777-7777-4777-8777-777777777772"),new XAttribute("name","Greeting"),new XAttribute("dataType","string"),new XAttribute("val","Hello"),new XAttribute("type","user"),new XAttribute("isRandom","false"),new XAttribute("defaultEmptyIfZero","false")));p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(story.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",null,null,null,null);var injected=p.GetPackagePartBytes(part);
            Control<TabControl>(window,"InspectorTabs").SelectedItem=Control<TabItem>(window,"DataInspectorTab");Layout(window);var combo=Control<ComboBox>(window,"EditableVariableCombo");var edit=Control<Button>(window,"EditVariableDefaultButton");var rename=Control<Button>(window,"RenameUnusedVariableButton");Require(combo.Items.Cast<StoryVariable>().Select(v=>v.Name).SequenceEqual(new[]{"Greeting"}) && edit.IsEnabled && rename.IsEnabled && AutomationProperties.GetName(combo)=="Editable project variable" && AutomationProperties.GetName(edit)=="Edit selected variable default" && AutomationProperties.GetName(rename)=="Rename selected mapped variable"&&AutomationProperties.GetHelpText(rename).Contains("unused",StringComparison.OrdinalIgnoreCase),"Mapped variable controls unavailable or unnamed");Set(window,"_showVariableDefaultDialog",new Func<VariableDefaultDialog,bool?>(d=>{Require(AutomationProperties.GetName(d.ValueInput)=="Default value for Greeting" && d.ValueInput.Text=="Hello","Variable dialog did not load the exact stored default");d.ValueInput.Text="Welcome & begin";return d.TryAccept();}));Click("EditVariableDefaultButton");Layout(window);var current=p.Variables.Single(v=>v.Name=="Greeting");Require(current.Value=="Welcome & begin" && current.DataType=="string" && p.CanUndo && combo.SelectedItem is StoryVariable selected && selected.Name=="Greeting","Routed variable edit changed type, lost selection or failed to commit");Click("UndoButton");Layout(window);Require(injected.SequenceEqual(p.GetPackagePartBytes(part)) && p.Variables.Single(v=>v.Name=="Greeting").Value=="Hello","Variable default Undo did not restore exact source");Set(window,"_showVariableRenameDialog",new Func<VariableRenameDialog,bool?>(d=>{Require(AutomationProperties.GetName(d.NameInput)=="New mapped variable name" && d.NameInput.Text=="Greeting","Variable rename dialog did not load the selected name");d.NameInput.Text="WelcomeText";return d.TryAccept();}));Click("RenameUnusedVariableButton");Layout(window);current=p.Variables.Single(v=>v.Name=="WelcomeText");Require(current.Value=="Hello" && current.DataType=="string" && combo.SelectedItem is StoryVariable renamed && renamed.Name=="WelcomeText","Routed variable rename changed the default/type or lost selection");Click("UndoButton");Layout(window);Require(injected.SequenceEqual(p.GetPackagePartBytes(part)) && p.Variables.Any(v=>v.Name=="Greeting"),"Variable rename Undo did not restore exact source");Click("UndoButton");Layout(window);Require(baseBytes.SequenceEqual(p.GetPackagePartBytes(part)) && p.Variables.All(v=>v.Name!="Greeting"),"Variable fixture cleanup did not restore the generated project");
        });
        Check("Condition-referenced Number variable renames through the accessible Data tab without rewriting its GUID reference", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var slidePart=slide.PartName;var storyPart="story/story.xml";var baseSlide=p.GetPackagePartBytes(slidePart);var baseStory=p.GetPackagePartBytes(storyPart);p.CreateVariable(new StoryNewVariableOptions{Name="ConditionRenameScore",Type=StoryVariableType.Number,DefaultValue="4"});var story=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(storyPart)).TrimStart('\uFEFF'));var variableId=(string)story.Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="ConditionRenameScore").Attribute("g")!;var trigger=p.CreateRelativeSlideTrigger(p.Slides.Single(),StoryRelativeTriggerTarget.Next);var condition=p.AddNumberEqualsCondition(p.Slides.Single(),trigger.Id,variableId,8);var setupStory=p.GetPackagePartBytes(storyPart);var setupSlide=p.GetPackagePartBytes(slidePart);Call(window,"RefreshProject",slidePart,null,"",null);Control<TabControl>(window,"InspectorTabs").SelectedItem=Control<TabItem>(window,"DataInspectorTab");Layout(window);var combo=Control<ComboBox>(window,"EditableVariableCombo");combo.SelectedItem=combo.Items.Cast<StoryVariable>().Single(item=>item.Name=="ConditionRenameScore");Layout(window);var rename=Control<Button>(window,"RenameUnusedVariableButton");var delete=Control<Button>(window,"DeleteVariableButton");Require(rename.IsEnabled&&(string)rename.Content=="Rename condition variable..."&&AutomationProperties.GetName(rename)=="Rename selected mapped variable"&&AutomationProperties.GetHelpText(rename).Contains("GUID reference",StringComparison.OrdinalIgnoreCase)&&delete.IsEnabled&&(string)delete.Content=="Delete variable and conditions"&&AutomationProperties.GetName(delete)=="Delete selected mapped variable"&&AutomationProperties.GetHelpText(delete).Contains("every exact mapped Number condition",StringComparison.OrdinalIgnoreCase),"Condition-reference variable routes were unavailable, stale or inaccessible");Set(window,"_showVariableRenameDialog",new Func<VariableRenameDialog,bool?>(dialog=>{Require(dialog.NameInput.Text=="ConditionRenameScore"&&AutomationProperties.GetName(dialog.NameInput)=="New mapped variable name","Condition-reference rename dialog lost the current name or accessibility");dialog.NameInput.Text="RenamedConditionScore";return dialog.TryAccept();}));Click("RenameUnusedVariableButton");Layout(window);Require(p.Variables.Any(item=>item.Name=="RenamedConditionScore")&&setupSlide.SequenceEqual(p.GetPackagePartBytes(slidePart))&&p.GetEditableNumberEqualsConditions(p.Slides.Single()).Single() is { ConditionId:var conditionId, VariableId:var retainedVariableId, VariableName:"RenamedConditionScore", Literal:8 }&&conditionId==condition.Id&&retainedVariableId==variableId&&combo.SelectedItem is StoryVariable renamed&&renamed.Name=="RenamedConditionScore","Routed condition-reference rename rewrote GUID source or left the Data/condition inspection stale");Click("UndoButton");Layout(window);Require(setupStory.SequenceEqual(p.GetPackagePartBytes(storyPart))&&setupSlide.SequenceEqual(p.GetPackagePartBytes(slidePart))&&p.Variables.Any(item=>item.Name=="ConditionRenameScore"),"Condition-reference rename Undo did not restore exact setup source");Click("DeleteVariableButton");Layout(window);Require(p.Variables.All(item=>item.Name!="ConditionRenameScore")&&p.GetEditableNumberEqualsConditions(p.Slides.Single()).Count==0&&p.GetReorderableSlideTriggers(p.Slides.Single()).Single().Id==trigger.Id,"Routed condition-reference delete did not remove the variable/condition set or preserve the trigger");Click("UndoButton");Layout(window);Require(setupStory.SequenceEqual(p.GetPackagePartBytes(storyPart))&&setupSlide.SequenceEqual(p.GetPackagePartBytes(slidePart))&&p.GetEditableNumberEqualsConditions(p.Slides.Single()).Single().ConditionId==condition.Id,"Condition-reference delete Undo did not restore all exact setup source");Click("UndoButton");Click("UndoButton");Click("UndoButton");Layout(window);Require(baseStory.SequenceEqual(p.GetPackagePartBytes(storyPart))&&baseSlide.SequenceEqual(p.GetPackagePartBytes(slidePart))&&!p.Variables.Any(item=>item.Name is "ConditionRenameScore" or "RenamedConditionScore"),"Condition-reference rename/delete fixture cleanup did not restore exact generated project source");
        });
        Check("Relative timeline-end slide triggers create through accessible routed controls", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseBytes=p.GetPackagePartBytes(part);Call(window,"RefreshProject",part,null,"",null);Layout(window);var next=Control<Button>(window,"AddNextTriggerButton");var previous=Control<Button>(window,"AddPreviousTriggerButton");Require(next.IsEnabled&&previous.IsEnabled&&AutomationProperties.GetName(next)=="Add a Next-slide action when this slide timeline ends"&&AutomationProperties.GetName(previous)=="Add a Previous-slide action when this slide timeline ends","Relative trigger factory controls unavailable or unnamed");Click("AddNextTriggerButton");Layout(window);var combo=Control<ComboBox>(window,"TriggerOrderCombo");Require(combo.Items.Count==1&&combo.SelectedItem is StoryTriggerOrderItem first&&first.Display=="Next slide when timeline ends"&&first.Event=="OnEnd"&&first.IsEnabled,"Routed Next creation did not select the exact new action");var doc=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF'));var data=doc.Descendants().Single(e=>e.Name.LocalName=="trig").Elements().Single(e=>e.Name.LocalName=="data");Require((string?)data.Attribute("action")=="jumpToSlide"&&(string?)data.Attribute("actSubType")=="next"&&(string?)data.Attribute("event")=="OnEnd"&&(string?)data.Attribute("enabled")=="true"&&data.Elements().Select(e=>e.Name.LocalName).SequenceEqual(new[]{"keyPress","slide","scene","shape","clickLst","sldLayer","video","audio","other","interaction","frame"}),"Routed Next factory emitted a different source contract");Click("AddPreviousTriggerButton");Layout(window);Require(combo.Items.Cast<StoryTriggerOrderItem>().Select(item=>item.Display).SequenceEqual(new[]{"Next slide when timeline ends","Previous slide when timeline ends"})&&combo.SelectedItem is StoryTriggerOrderItem second&&second.Display.StartsWith("Previous",StringComparison.Ordinal),"Routed Previous creation did not append/select the new action");Click("UndoButton");Layout(window);Require(combo.Items.Count==1,"First routed factory Undo removed the wrong action");Click("UndoButton");Layout(window);Require(baseBytes.SequenceEqual(p.GetPackagePartBytes(part))&&combo.Items.Count==0&&next.IsEnabled&&previous.IsEnabled,"Routed factory Undo did not restore the exact empty trigger list");
        });
        Check("Selected direct trigger adds one accessible stored Number equality condition", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var storyPart="story/story.xml";var baseSlide=p.GetPackagePartBytes(part);var baseStory=p.GetPackagePartBytes(storyPart);p.CreateVariable(new StoryNewVariableOptions{Name="ConditionScore",Type=StoryVariableType.Number,DefaultValue="2"});p.CreateVariable(new StoryNewVariableOptions{Name="AlternateConditionScore",Type=StoryVariableType.Number,DefaultValue="9"});var story=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(storyPart)).TrimStart('\uFEFF'));var variableId=(string)story.Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="ConditionScore").Attribute("g")!;var alternateVariableId=(string)story.Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="AlternateConditionScore").Attribute("g")!;var trigger=p.CreateRelativeSlideTrigger(p.Slides.Single(),StoryRelativeTriggerTarget.Next);Call(window,"RefreshProject",part,null,"",null);Layout(window);var add=Control<Button>(window,"AddNumberConditionButton");var combo=Control<ComboBox>(window,"TriggerOrderCombo");Require(add.IsEnabled&&combo.SelectedItem is StoryTriggerOrderItem selected&&selected.Id==trigger.Id&&AutomationProperties.GetName(add)=="Add Number condition to selected slide trigger"&&AutomationProperties.GetHelpText(add).Contains("opted-in",StringComparison.OrdinalIgnoreCase),"Number condition command was unavailable, stale or inaccessible");
            Set(window,"_showNumberConditionDialog",new Func<NumberConditionDialog,bool?>(dialog=>{var options=dialog.VariableInput.Items.Cast<StoryNumberConditionVariable>().ToArray();var option=options.Single(item=>item.Id==variableId);Require(options.Length==2&&option.Name=="ConditionScore"&&option.DefaultValue==2&&AutomationProperties.GetName(dialog.VariableInput)=="Number variable for condition"&&AutomationProperties.GetName(dialog.LiteralInput)=="Finite literal value for Number condition"&&AutomationProperties.GetHelpText(dialog.LiteralInput).Contains("period",StringComparison.OrdinalIgnoreCase),"Number condition dialog lost eligible ownership or accessibility");dialog.VariableInput.SelectedItem=option;dialog.LiteralInput.Text="5.25";return dialog.TryAccept();}));Click("AddNumberConditionButton");Layout(window);var condition=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Single(e=>e.Name.LocalName=="trigCond");Guid conditionId=Guid.Empty,versionId=Guid.Empty;Require((string?)condition.Attribute("varG")==variableId&&(string?)condition.Attribute("floatVal1")=="5.25"&&(string?)condition.Attribute("op")=="eq"&&(string?)condition.Attribute("andOr")=="and"&&Guid.TryParseExact((string?)condition.Attribute("g"),"D",out conditionId)&&conditionId!=Guid.Empty&&Guid.TryParseExact((string?)condition.Attribute("verG"),"D",out versionId)&&versionId!=Guid.Empty&&conditionId!=versionId&&combo.Items.Count==1&&add.IsEnabled&&p.NavigationLinks.Single(link=>link.TriggerId==trigger.Id).ConditionSummary=="ConditionScore == 5.25","Routed Number condition lost exact source, read-only boundary or non-executing summary");var conditionCombo=Control<ComboBox>(window,"NumberConditionCombo");var edit=Control<Button>(window,"EditNumberConditionButton");var retarget=Control<Button>(window,"RetargetNumberConditionButton");var delete=Control<Button>(window,"DeleteNumberConditionButton");Require(conditionCombo.Visibility==Visibility.Visible&&conditionCombo.SelectedItem is StoryNumberEqualsConditionItem mapped&&mapped.ConditionId==(string?)condition.Attribute("g")&&mapped.Display.Contains("ConditionScore == 5.25",StringComparison.Ordinal)&&edit.IsEnabled&&retarget.IsEnabled&&delete.IsEnabled&&AutomationProperties.GetName(conditionCombo)=="Mapped Number conditions"&&AutomationProperties.GetName(edit)=="Edit selected Number condition comparison and literal"&&AutomationProperties.GetName(retarget)=="Change selected Number condition variable"&&AutomationProperties.GetHelpText(retarget).Contains("identities",StringComparison.OrdinalIgnoreCase)&&AutomationProperties.GetName(delete)=="Delete selected unreferenced Number condition","Conditional trigger inventory/edit/retarget/delete controls were unavailable, stale or inaccessible");Set(window,"_showNumberConditionVariableDialog",new Func<NumberConditionVariableDialog,bool?>(dialog=>{var options=dialog.VariableInput.Items.Cast<StoryNumberConditionVariable>().ToArray();Require(options.Length==2&&dialog.VariableInput.SelectedItem is StoryNumberConditionVariable current&&current.Id==variableId&&AutomationProperties.GetName(dialog.VariableInput)=="Number variable for selected Number condition"&&AutomationProperties.GetHelpText(dialog.VariableInput).Contains("literal",StringComparison.OrdinalIgnoreCase),"Condition variable dialog lost current choice or accessibility");dialog.VariableInput.SelectedItem=options.Single(item=>item.Id==alternateVariableId);return dialog.TryAccept();}));Click("RetargetNumberConditionButton");Layout(window);condition=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Single(e=>e.Name.LocalName=="trigCond");Require((string?)condition.Attribute("varG")==alternateVariableId&&(string?)condition.Attribute("g")==conditionId.ToString()&&(string?)condition.Attribute("verG")==versionId.ToString()&&(string?)condition.Attribute("op")=="eq"&&(string?)condition.Attribute("floatVal1")=="5.25"&&conditionCombo.SelectedItem is StoryNumberEqualsConditionItem retargeted&&retargeted.VariableName=="AlternateConditionScore"&&p.NavigationLinks.Single(link=>link.TriggerId==trigger.Id).ConditionSummary=="AlternateConditionScore == 5.25","Routed condition retarget changed identities/operator/literal or left the editor stale");Set(window,"_showNumberConditionLiteralDialog",new Func<NumberConditionLiteralDialog,bool?>(dialog=>{Require(dialog.LiteralInput.Text=="5.25"&&AutomationProperties.GetName(dialog.LiteralInput)=="Finite comparison literal for AlternateConditionScore"&&AutomationProperties.GetHelpText(dialog.LiteralInput).Contains("variable",StringComparison.OrdinalIgnoreCase),"Condition literal dialog lost current value or accessibility");dialog.LiteralInput.Text="6.5";return dialog.TryAccept();}));Click("EditNumberConditionButton");Layout(window);condition=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Single(e=>e.Name.LocalName=="trigCond");Require((string?)condition.Attribute("floatVal1")=="6.5"&&conditionCombo.SelectedItem is StoryNumberEqualsConditionItem edited&&edited.Literal==6.5&&edited.VariableId==alternateVariableId&&p.NavigationLinks.Single(link=>link.TriggerId==trigger.Id).ConditionSummary=="AlternateConditionScore == 6.5","Routed condition literal edit changed another field or left the editor stale");Click("DeleteNumberConditionButton");Layout(window);Require(conditionCombo.Visibility==Visibility.Collapsed&&combo.Items.Count==1&&combo.SelectedItem is StoryTriggerOrderItem restored&&restored.Id==trigger.Id&&!XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Any(e=>e.Name.LocalName=="trigCond"),"Routed condition delete did not restore the unconditional trigger boundary");Click("UndoButton");Layout(window);Require(conditionCombo.Visibility==Visibility.Visible&&conditionCombo.SelectedItem is StoryNumberEqualsConditionItem restoredCondition&&restoredCondition.Literal==6.5&&restoredCondition.VariableId==alternateVariableId&&combo.Items.Count==1,"Condition delete Undo did not restore the edited condition boundary");Click("UndoButton");Layout(window);Require(conditionCombo.SelectedItem is StoryNumberEqualsConditionItem originalLiteral&&originalLiteral.Literal==5.25&&originalLiteral.VariableId==alternateVariableId,"Condition literal Undo did not restore the retargeted condition");Click("UndoButton");Layout(window);Require(conditionCombo.SelectedItem is StoryNumberEqualsConditionItem originalVariable&&originalVariable.Literal==5.25&&originalVariable.VariableId==variableId,"Condition retarget Undo did not restore the original variable");Click("UndoButton");Layout(window);Require(conditionCombo.Visibility==Visibility.Collapsed&&combo.Items.Count==1&&add.IsEnabled&&!XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Any(e=>e.Name.LocalName=="trigCond"),"Number condition Undo did not restore the unconditional editor boundary");Click("UndoButton");Click("UndoButton");Click("UndoButton");Layout(window);Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part))&&baseStory.SequenceEqual(p.GetPackagePartBytes(storyPart))&&!p.Variables.Any(variable=>variable.Name is "ConditionScore" or "AlternateConditionScore"),"Number condition fixture cleanup did not restore exact slide/project source");
        });
        Check("Number condition dialogs add and edit every comparison operator through accessible controls with one Undo each", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var part = slide.PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions { Name = "CompareScore", Type = StoryVariableType.Number, DefaultValue = "3" });
            var trigger = p.CreateRelativeSlideTrigger(p.Slides.Single(), StoryRelativeTriggerTarget.Next); Call(window, "RefreshProject", part, null, "", null); Layout(window);
            XElement Condition() => XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('﻿')).Descendants().Single(e => e.Name.LocalName == "trigCond");
            var addSeam = Field<Func<NumberConditionDialog, bool?>>(window, "_showNumberConditionDialog"); var editSeam = Field<Func<NumberConditionLiteralDialog, bool?>>(window, "_showNumberConditionLiteralDialog");
            try
            {
                Set(window, "_showNumberConditionDialog", new Func<NumberConditionDialog, bool?>(dialog =>
                {
                    var choices = dialog.OperatorInput.Items.Cast<NumberComparisonChoice>().ToArray();
                    Require(choices.Select(choice => choice.Comparison).SequenceEqual(StoryNumberComparisons.All) && choices.Select(choice => choice.Label).SequenceEqual(new[] {
                            "is equal to (==)", "is not equal to (!=)", "is less than (<)", "is less than or equal to (<=)", "is greater than (>)", "is greater than or equal to (>=)" })
                        && ((NumberComparisonChoice)dialog.OperatorInput.SelectedItem).Comparison == StoryNumberComparison.Equal
                        && AutomationProperties.GetName(dialog.OperatorInput) == "Comparison for Number condition" && AutomationProperties.GetHelpText(dialog.OperatorInput).Contains("not equal", StringComparison.Ordinal)
                        && AutomationProperties.GetName(dialog.VariableInput) == "Number variable for condition" && dialog.Title == "Add Number condition",
                        "The Add Number condition dialog lost its six named comparisons, Equal default or accessible names");
                    dialog.OperatorInput.SelectedItem = choices.Single(choice => choice.Comparison == StoryNumberComparison.Less); dialog.LiteralInput.Text = "4";
                    return dialog.TryAccept();
                }));
                Click("AddNumberConditionButton"); Layout(window);
                var condition = Condition(); var combo = Control<ComboBox>(window, "NumberConditionCombo"); var added = combo.SelectedItem as StoryNumberEqualsConditionItem;
                Require((string?)condition.Attribute("op") == "lt" && (string?)condition.Attribute("floatVal1") == "4" && added is { Operator: StoryNumberComparison.Less }
                    && added!.Display.EndsWith("CompareScore < 4", StringComparison.Ordinal) && p.NavigationLinks.Single(link => link.TriggerId == trigger.Id).ConditionSummary == "CompareScore < 4"
                    && Control<TextBlock>(window, "StatusText").Text.Contains("CompareScore is less than 4", StringComparison.Ordinal),
                    "Adding a less-than condition did not store lt, show it in the list and flow map, and announce it in words");
                var afterAdd = p.GetPackagePartBytes(part);
                Set(window, "_showNumberConditionLiteralDialog", new Func<NumberConditionLiteralDialog, bool?>(dialog =>
                {
                    Require(((NumberComparisonChoice)dialog.OperatorInput.SelectedItem).Comparison == StoryNumberComparison.Less && dialog.LiteralInput.Text == "4"
                        && AutomationProperties.GetName(dialog.OperatorInput) == "Comparison for CompareScore" && AutomationProperties.GetName(dialog.LiteralInput) == "Finite comparison literal for CompareScore"
                        && dialog.Title == "Edit Number condition", "The Edit Number condition dialog did not open on the stored comparison and literal with named controls");
                    dialog.OperatorInput.SelectedItem = dialog.OperatorInput.Items.Cast<NumberComparisonChoice>().Single(choice => choice.Comparison == StoryNumberComparison.GreaterOrEqual); dialog.LiteralInput.Text = "2.5";
                    return dialog.TryAccept();
                }));
                var edit = Control<Button>(window, "EditNumberConditionButton");
                Require(edit.IsEnabled && AutomationProperties.GetName(edit) == "Edit selected Number condition comparison and literal", "The edit command is unavailable or still names only the literal");
                Click("EditNumberConditionButton"); Layout(window); condition = Condition();
                Require((string?)condition.Attribute("op") == "gte" && (string?)condition.Attribute("floatVal1") == "2.5" && (string?)condition.Attribute("g") == added!.ConditionId && (string?)condition.Attribute("varG") == added.VariableId
                    && p.NavigationLinks.Single(link => link.TriggerId == trigger.Id).ConditionSummary == "CompareScore >= 2.5", "Editing the comparison and literal changed the identities or variable, or did not store gte 2.5");
                p.Undo(); Require(afterAdd.SequenceEqual(p.GetPackagePartBytes(part)), "Editing the comparison and literal was not one exact Undo");
            }
            finally
            {
                Set(window, "_showNumberConditionDialog", addSeam); Set(window, "_showNumberConditionLiteralDialog", editSeam);
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "Comparison fixture cleanup did not restore the exact project source");
        });
        Check("True/False conditions add, edit and join a group through accessible controls, each change one Undo (round 75)", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var part = slide.PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions { Name = "Done", Type = StoryVariableType.TrueFalse, DefaultValue = "false" });
            p.CreateVariable(new StoryNewVariableOptions { Name = "DoneScore", Type = StoryVariableType.Number, DefaultValue = "1" });
            var trigger = p.CreateRelativeSlideTrigger(p.Slides.Single(), StoryRelativeTriggerTarget.Next); Call(window, "RefreshProject", part, null, "", null); Layout(window);
            XElement[] Conditions() => XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Where(e => e.Name.LocalName == "trigCond").ToArray();
            string Summary() => p.NavigationLinks.Single(link => link.TriggerId == trigger.Id).ConditionSummary;
            var seam = Field<Func<TrueFalseConditionDialog, bool?>>(window, "_showTrueFalseConditionDialog");
            try
            {
                var add = Control<Button>(window, "AddTrueFalseConditionButton");
                Require(add.IsEnabled && AutomationProperties.GetName(add) == "Add True/False condition to selected slide trigger", "The Add True/False condition command is unavailable or unnamed");
                Set(window, "_showTrueFalseConditionDialog", new Func<TrueFalseConditionDialog, bool?>(dialog =>
                {
                    var names = dialog.VariableInput.Items.Cast<StoryTrueFalseConditionVariable>().Select(variable => variable.Name).ToArray();
                    Require(names.Contains("Done") && !names.Contains("DoneScore") && dialog.Title == "Add True/False condition" && dialog.JoinInput.Parent == null
                        && dialog.ValueInput.Items.Cast<TrueFalseValueChoice>().Select(choice => choice.Label).SequenceEqual(new[] { "True", "False" })
                        && AutomationProperties.GetName(dialog.VariableInput) == "True/False variable for condition" && AutomationProperties.GetName(dialog.ValueInput) == "Value the True/False variable must have",
                        "The Add True/False condition dialog offered the wrong variables or values, showed a join, or lost its names");
                    dialog.VariableInput.SelectedItem = dialog.VariableInput.Items.Cast<StoryTrueFalseConditionVariable>().Single(variable => variable.Name == "Done"); dialog.ValueInput.SelectedIndex = 0;
                    return dialog.TryAccept();
                }));
                Click("AddTrueFalseConditionButton"); Layout(window);
                var combo = Control<ComboBox>(window, "NumberConditionCombo"); var added = combo.SelectedItem as StoryNumberEqualsConditionItem;
                Require(Conditions() is [var stored] && (string?)stored.Attribute("boolVal") == "True" && (string?)stored.Attribute("op") == "eq" && added is { IsTrueFalse: true, TrueFalseValue: true }
                    && added.Display.EndsWith("Done = True", StringComparison.Ordinal) && Summary() == "Done == true" && Control<TextBlock>(window, "StatusText").Text.Contains("Done = True", StringComparison.Ordinal),
                    "Adding a True/False condition did not store it, list it, summarize it and announce it");
                var afterAdd = p.GetPackagePartBytes(part); var edit = Control<Button>(window, "EditNumberConditionButton");
                Require(edit.IsEnabled && AutomationProperties.GetName(edit) == "Edit selected True/False condition variable and value" && !Control<Button>(window, "RetargetNumberConditionButton").IsEnabled,
                    "The edit command did not name the True/False condition, or the Number variable change stayed available");
                Set(window, "_showTrueFalseConditionDialog", new Func<TrueFalseConditionDialog, bool?>(dialog =>
                {
                    Require(dialog.Title == "Edit True/False condition" && ((TrueFalseValueChoice)dialog.ValueInput.SelectedItem).Value && ((StoryTrueFalseConditionVariable)dialog.VariableInput.SelectedItem).Name == "Done",
                        "The Edit True/False condition dialog did not open on the stored variable and value");
                    dialog.ValueInput.SelectedIndex = 1; return dialog.TryAccept();
                }));
                Click("EditNumberConditionButton"); Layout(window);
                Require(Conditions() is [var changed] && (string?)changed.Attribute("boolVal") == "False" && (string?)changed.Attribute("g") == added!.ConditionId && Summary() == "Done == false",
                    "Editing the True/False value changed its identity or did not store False");
                var afterEdit = p.GetPackagePartBytes(part); var group = Control<Button>(window, "GroupTrueFalseConditionButton");
                Require(group.IsEnabled && AutomationProperties.GetName(group) == "Add a True/False condition to the selected condition's trigger", "The Add True/False to group command is unavailable or unnamed");
                Set(window, "_showTrueFalseConditionDialog", new Func<TrueFalseConditionDialog, bool?>(dialog =>
                {
                    Require(dialog.JoinInput.Items.Cast<string>().SequenceEqual(new[] { "AND", "OR" }) && dialog.JoinInput.Parent != null
                        && AutomationProperties.GetName(dialog.JoinInput) == "How the new condition joins the trigger's other conditions", "The group dialog did not offer AND and OR by name");
                    dialog.JoinInput.SelectedItem = "OR"; dialog.ValueInput.SelectedIndex = 0; return dialog.TryAccept();
                }));
                Click("GroupTrueFalseConditionButton"); Layout(window);
                Require(Conditions().Select(condition => (string?)condition.Attribute("andOr")).SequenceEqual(new[] { "and", "or" }) && Summary() == "Done == false OR Done == true",
                    "The grouped True/False condition was not joined with OR");
                p.Undo(); Require(afterEdit.SequenceEqual(p.GetPackagePartBytes(part)), "Adding to the group was not one exact Undo");
                p.Undo(); Require(afterAdd.SequenceEqual(p.GetPackagePartBytes(part)), "Editing the True/False condition was not one exact Undo");
            }
            finally
            {
                Set(window, "_showTrueFalseConditionDialog", seam);
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "True/False condition fixture cleanup did not restore the exact project source");
        });
        Check("With a layer selected, the trigger panel adds, lists and deletes that layer's timeline-end jumps and conditions through accessible controls, apart from the base slide's, each change one Undo (round 79)", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var part = slide.PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            try
            {
                p.CreateVariable(new StoryNewVariableOptions { Name = "Roll", Type = StoryVariableType.Number, DefaultValue = "1" });
                var layer = p.CreateLayer(p.Slides.Single(), new StoryNewLayerOptions { Name = "Dispatch" });
                Call(window, "RefreshProject", part, null, layer.Id, null); Layout(window);
                var next = Control<Button>(window, "AddNextTriggerButton"); var combo = Control<ComboBox>(window, "TriggerOrderCombo");
                Require(next.IsEnabled && AutomationProperties.GetName(next) == "Add a Next-slide action when this layer's timeline ends"
                    && AutomationProperties.GetName(Control<Button>(window, "AddPreviousTriggerButton")) == "Add a Previous-slide action when this layer's timeline ends"
                    && combo.Items.Count == 0 && Control<TextBlock>(window, "TriggerOrderHelp").Text == "Add a Next, Previous or destination jump that runs when this layer's timeline ends.",
                    "The trigger panel did not switch to the selected layer");
                var before = p.GetPackagePartBytes(part);
                Click("AddNextTriggerButton"); Layout(window);
                var listed = p.GetReorderableSlideTriggers(p.Slides.Single(), layer.Id);
                Require(listed is [{ Display: "Next slide when layer timeline ends" }] && p.GetReorderableSlideTriggers(p.Slides.Single()).Count == 0
                    && combo.SelectedItem is StoryTriggerOrderItem { Id: var shown } && shown == listed[0].Id
                    && Control<TextBlock>(window, "TriggerOrderHelp").Text == "This layer's actions run top to bottom when its timeline ends.",
                    "Add Next did not write the layer's own trigger or list it");
                Require(Field<string>(window, "_layerId") == layer.Id, "Adding the trigger left the selected layer");
                p.Undo(); Require(before.SequenceEqual(p.GetPackagePartBytes(part)), "Adding the layer trigger was not one Undo step"); p.Redo();
                var roll = p.GetNumberEqualsConditionVariables(p.Slides.Single(), listed[0].Id).Single(v => v.Name == "Roll").Id;
                p.AddNumberEqualsCondition(p.Slides.Single(), listed[0].Id, roll, 2);
                Call(window, "RefreshProject", part, null, layer.Id, null); Layout(window);
                var conditions = Control<ComboBox>(window, "NumberConditionCombo");
                Require(conditions.Items.Count == 1 && conditions.SelectedItem is StoryNumberEqualsConditionItem { IsOnLayer: true, Display: "Next slide when layer timeline ends: Roll == 2" }
                    && Control<Button>(window, "EditNumberConditionButton").IsEnabled && Control<Button>(window, "DeleteTriggerButton").IsEnabled
                    && Control<Button>(window, "AddNumberConditionButton").IsEnabled, "The layer condition was not listed or editable on the layer");
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
                Require(combo.Items.Count == 0 && conditions.Items.Count == 0 && AutomationProperties.GetName(next) == "Add a Next-slide action when this slide timeline ends",
                    "The base slide's panel showed the layer's trigger or condition");
                Call(window, "RefreshProject", part, null, layer.Id, null); Layout(window);
                var withCondition = p.GetPackagePartBytes(part);
                Click("DeleteTriggerButton"); Layout(window);
                Require(p.GetReorderableSlideTriggers(p.Slides.Single(), layer.Id).Count == 0 && combo.Items.Count == 0 && conditions.Items.Count == 0, "Deleting the conditional layer trigger failed");
                p.Undo(); Require(withCondition.SequenceEqual(p.GetPackagePartBytes(part)), "Deleting the layer trigger was not one Undo step");
            }
            finally
            {
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "Layer trigger fixture cleanup did not restore the exact project source");
        });
        Check("Variable comparisons add, edit and join a group through accessible controls, the lists following the variable type, each change one Undo (round 78)", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var part = slide.PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions { Name = "Score", Type = StoryVariableType.Number, DefaultValue = "3" });
            p.CreateVariable(new StoryNewVariableOptions { Name = "Target", Type = StoryVariableType.Number, DefaultValue = "5" });
            p.CreateVariable(new StoryNewVariableOptions { Name = "Answer", Type = StoryVariableType.Text, DefaultValue = "Yes" });
            p.CreateVariable(new StoryNewVariableOptions { Name = "Expected", Type = StoryVariableType.Text, DefaultValue = "yes" });
            p.CreateVariable(new StoryNewVariableOptions { Name = "Lonely", Type = StoryVariableType.TrueFalse, DefaultValue = "true" });
            var trigger = p.CreateRelativeSlideTrigger(p.Slides.Single(), StoryRelativeTriggerTarget.Next); Call(window, "RefreshProject", part, null, "", null); Layout(window);
            XElement[] Conditions() => XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('﻿')).Descendants().Where(e => e.Name.LocalName == "trigCond").ToArray();
            string Summary() => p.NavigationLinks.Single(link => link.TriggerId == trigger.Id).ConditionSummary;
            string[] Labels(ComboBox box) => box.Items.Cast<object>().Select(item => item.ToString()!).ToArray();
            ComparisonVariableChoice Pick(ComboBox box, string name) => box.Items.Cast<ComparisonVariableChoice>().Single(choice => choice.Variable.Name == name);
            var seam = Field<Func<VariableComparisonDialog, bool?>>(window, "_showVariableComparisonDialog");
            try
            {
                var add = Control<Button>(window, "AddVariableComparisonButton");
                Require(add.IsEnabled && AutomationProperties.GetName(add) == "Add variable comparison to selected slide trigger", "The Add variable comparison command is unavailable or unnamed");
                string? answer = null, expected = null;
                Set(window, "_showVariableComparisonDialog", new Func<VariableComparisonDialog, bool?>(dialog =>
                {
                    Require(new[] { "Score (Number)", "Target (Number)", "Answer (Text)", "Expected (Text)" }.All(Labels(dialog.VariableInput).Contains) && !Labels(dialog.VariableInput).Contains("Lonely (True/False)") && dialog.Title == "Add variable comparison"
                        && dialog.JoinInput.Parent == null && AutomationProperties.GetName(dialog.VariableInput) == "Variable for comparison"
                        && AutomationProperties.GetName(dialog.ComparisonInput) == "How the two variables are compared" && AutomationProperties.GetName(dialog.OtherVariableInput) == "Variable to compare with",
                        "The Add variable comparison dialog offered a variable without a partner, showed a join, or lost its names");
                    dialog.VariableInput.SelectedItem = Pick(dialog.VariableInput, "Score");
                    Require(dialog.ComparisonInput.Items.Cast<StoryComparisonOperator>().Select(o => o.Token).SequenceEqual(new[] { "eq", "noteq", "lt", "lte", "gt", "gte" })
                        && Labels(dialog.OtherVariableInput).Contains("Target (Number)") && Labels(dialog.OtherVariableInput).All(label => label.EndsWith("(Number)") && label != "Score (Number)"), "The Number variable did not offer the Number comparisons and partner");
                    dialog.VariableInput.SelectedItem = Pick(dialog.VariableInput, "Answer");
                    Require(Labels(dialog.ComparisonInput).SequenceEqual(new[] { "= (is equal to)", "= (is equal to - ignore case)", "≠ (is not equal to)", "≠ (is not equal to - ignore case)" })
                        && Labels(dialog.OtherVariableInput).Contains("Expected (Text)") && Labels(dialog.OtherVariableInput).All(label => label.EndsWith("(Text)") && label != "Answer (Text)"), "Choosing a Text variable did not switch the comparisons and partners");
                    answer = Pick(dialog.VariableInput, "Answer").Variable.Id; expected = Pick(dialog.VariableInput, "Expected").Variable.Id;
                    dialog.ComparisonInput.SelectedIndex = 3; dialog.OtherVariableInput.SelectedItem = Pick(dialog.OtherVariableInput, "Expected"); return dialog.TryAccept();
                }));
                Click("AddVariableComparisonButton"); Layout(window);
                var combo = Control<ComboBox>(window, "NumberConditionCombo"); var added = combo.SelectedItem as StoryNumberEqualsConditionItem;
                Require(Conditions() is [var stored] && (string?)stored.Attribute("op") == "noteqIgnore" && (string?)stored.Attribute("dataType") == "var" && (string?)stored.Attribute("varG2") == expected
                    && (string?)stored.Attribute("varG") == answer && added is { IsVariableComparison: true, OtherVariableName: "Expected" }
                    && added.Display.EndsWith("Answer ≠ Expected (ignore case)", StringComparison.Ordinal) && Summary() == "Answer != Expected (ignore case)"
                    && Control<TextBlock>(window, "StatusText").Text.Contains("Answer ≠ Expected (ignore case)", StringComparison.Ordinal),
                    "Adding a variable comparison did not store it, list it, summarize it and announce it");
                var afterAdd = p.GetPackagePartBytes(part); var edit = Control<Button>(window, "EditNumberConditionButton");
                Require(edit.IsEnabled && AutomationProperties.GetName(edit) == "Edit selected variable comparison: its variables and comparison" && !Control<Button>(window, "RetargetNumberConditionButton").IsEnabled,
                    "The edit command did not name the variable comparison, or the Number variable change stayed available");
                Set(window, "_showVariableComparisonDialog", new Func<VariableComparisonDialog, bool?>(dialog =>
                {
                    Require(dialog.Title == "Edit variable comparison" && new[] { "Answer (Text)", "Expected (Text)" }.All(Labels(dialog.VariableInput).Contains) && Labels(dialog.VariableInput).All(label => label.EndsWith("(Text)"))
                        && ((ComparisonVariableChoice)dialog.VariableInput.SelectedItem).Variable.Name == "Answer" && ((StoryComparisonOperator)dialog.ComparisonInput.SelectedItem).Token == "noteqIgnore"
                        && ((ComparisonVariableChoice)dialog.OtherVariableInput.SelectedItem).Variable.Name == "Expected",
                        "The Edit variable comparison dialog did not open on the stored variables and comparison, or offered another type");
                    dialog.VariableInput.SelectedItem = Pick(dialog.VariableInput, "Expected");
                    Require(Labels(dialog.OtherVariableInput).Contains("Answer (Text)") && ((StoryComparisonOperator)dialog.ComparisonInput.SelectedItem).Token == "noteqIgnore",
                        "Changing the variable did not keep the comparison or offer its partner");
                    dialog.ComparisonInput.SelectedIndex = 0; dialog.OtherVariableInput.SelectedItem = Pick(dialog.OtherVariableInput, "Answer"); return dialog.TryAccept();
                }));
                Click("EditNumberConditionButton"); Layout(window);
                Require(Conditions() is [var changed] && (string?)changed.Attribute("op") == "eq" && (string?)changed.Attribute("varG") == expected && (string?)changed.Attribute("varG2") == answer
                    && (string?)changed.Attribute("g") == added!.ConditionId && Summary() == "Expected == Answer", "Editing the comparison changed its identity or did not store Expected = Answer");
                var afterEdit = p.GetPackagePartBytes(part); var group = Control<Button>(window, "GroupVariableComparisonButton");
                Require(group.IsEnabled && AutomationProperties.GetName(group) == "Add a variable comparison to the selected condition's trigger", "The Add comparison to group command is unavailable or unnamed");
                Set(window, "_showVariableComparisonDialog", new Func<VariableComparisonDialog, bool?>(dialog =>
                {
                    Require(dialog.JoinInput.Items.Cast<string>().SequenceEqual(new[] { "AND", "OR" }) && dialog.JoinInput.Parent != null, "The group dialog did not offer AND and OR");
                    dialog.JoinInput.SelectedItem = "OR"; dialog.VariableInput.SelectedItem = Pick(dialog.VariableInput, "Score"); dialog.ComparisonInput.SelectedIndex = 5; dialog.OtherVariableInput.SelectedItem = Pick(dialog.OtherVariableInput, "Target"); return dialog.TryAccept();
                }));
                Click("GroupVariableComparisonButton"); Layout(window);
                Require(Conditions().Select(condition => (string?)condition.Attribute("andOr")).SequenceEqual(new[] { "and", "or" }) && Summary() == "Expected == Answer OR Score >= Target",
                    "The grouped comparison was not joined with OR");
                p.Undo(); Require(afterEdit.SequenceEqual(p.GetPackagePartBytes(part)), "Adding to the group was not one exact Undo");
                p.Undo(); Require(afterAdd.SequenceEqual(p.GetPackagePartBytes(part)), "Editing the comparison was not one exact Undo");
            }
            finally
            {
                Set(window, "_showVariableComparisonDialog", seam);
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "Variable comparison fixture cleanup did not restore the exact project source");
        });
        Check("Text conditions add, edit and join a group through accessible controls, each change one Undo (round 77)", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var part = slide.PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions { Name = "Answer", Type = StoryVariableType.Text, DefaultValue = "write here" });
            p.CreateVariable(new StoryNewVariableOptions { Name = "AnswerScore", Type = StoryVariableType.Number, DefaultValue = "1" });
            var trigger = p.CreateRelativeSlideTrigger(p.Slides.Single(), StoryRelativeTriggerTarget.Next); Call(window, "RefreshProject", part, null, "", null); Layout(window);
            XElement[] Conditions() => XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Where(e => e.Name.LocalName == "trigCond").ToArray();
            string Summary() => p.NavigationLinks.Single(link => link.TriggerId == trigger.Id).ConditionSummary;
            var seam = Field<Func<TextConditionDialog, bool?>>(window, "_showTextConditionDialog");
            try
            {
                var add = Control<Button>(window, "AddTextConditionButton");
                Require(add.IsEnabled && AutomationProperties.GetName(add) == "Add Text condition to selected slide trigger", "The Add Text condition command is unavailable or unnamed");
                Set(window, "_showTextConditionDialog", new Func<TextConditionDialog, bool?>(dialog =>
                {
                    var names = dialog.VariableInput.Items.Cast<StoryTextConditionVariable>().Select(variable => variable.Name).ToArray();
                    Require(names.Contains("Answer") && !names.Contains("AnswerScore") && dialog.Title == "Add Text condition" && dialog.JoinInput.Parent == null
                        && dialog.ComparisonInput.Items.Cast<TextComparisonChoice>().Select(choice => choice.Label).SequenceEqual(new[] { "= (is equal to)", "= (is equal to - ignore case)", "≠ (is not equal to)", "≠ (is not equal to - ignore case)" })
                        && AutomationProperties.GetName(dialog.VariableInput) == "Text variable for condition" && AutomationProperties.GetName(dialog.ComparisonInput) == "How the variable is compared with the text"
                        && AutomationProperties.GetName(dialog.ConditionTextInput) == "Text to compare with",
                        "The Add Text condition dialog offered the wrong variables or comparisons, showed a join, or lost its names");
                    dialog.VariableInput.SelectedItem = dialog.VariableInput.Items.Cast<StoryTextConditionVariable>().Single(variable => variable.Name == "Answer");
                    // A tab is refused with a message; the dialog stays open until the text is one clean line.
                    dialog.ComparisonInput.SelectedIndex = 1; dialog.ConditionTextInput.Text = "a\tb";
                    Require(!dialog.TryAccept() && dialog.ValidationText.Text.Contains("control characters", StringComparison.Ordinal), "The Text dialog accepted a tab");
                    dialog.ConditionTextInput.Text = "Write Here"; return dialog.TryAccept();
                }));
                Click("AddTextConditionButton"); Layout(window);
                var combo = Control<ComboBox>(window, "NumberConditionCombo"); var added = combo.SelectedItem as StoryNumberEqualsConditionItem;
                Require(Conditions() is [var stored] && (string?)stored.Attribute("op") == "eqIgnore" && (string?)stored.Attribute("strVal1") == "Write Here" && (string?)stored.Attribute("boolVal") == ""
                    && added is { IsText: true, TextOperator: StoryTextComparison.EqualIgnoreCase, TextValue: "Write Here" }
                    && added.Display.EndsWith("Answer = \"Write Here\" (ignore case)", StringComparison.Ordinal) && Summary() == "Answer == \"Write Here\" (ignore case)"
                    && Control<TextBlock>(window, "StatusText").Text.Contains("Answer = \"Write Here\" (ignore case)", StringComparison.Ordinal),
                    "Adding a Text condition did not store it, list it, summarize it and announce it");
                var afterAdd = p.GetPackagePartBytes(part); var edit = Control<Button>(window, "EditNumberConditionButton");
                Require(edit.IsEnabled && AutomationProperties.GetName(edit) == "Edit selected Text condition variable, comparison and text" && !Control<Button>(window, "RetargetNumberConditionButton").IsEnabled,
                    "The edit command did not name the Text condition, or the Number variable change stayed available");
                Set(window, "_showTextConditionDialog", new Func<TextConditionDialog, bool?>(dialog =>
                {
                    Require(dialog.Title == "Edit Text condition" && ((TextComparisonChoice)dialog.ComparisonInput.SelectedItem).Comparison == StoryTextComparison.EqualIgnoreCase
                        && dialog.ConditionTextInput.Text == "Write Here" && ((StoryTextConditionVariable)dialog.VariableInput.SelectedItem).Name == "Answer",
                        "The Edit Text condition dialog did not open on the stored variable, comparison and text");
                    dialog.ComparisonInput.SelectedIndex = 2; dialog.ConditionTextInput.Text = ""; return dialog.TryAccept();
                }));
                Click("EditNumberConditionButton"); Layout(window);
                Require(Conditions() is [var changed] && (string?)changed.Attribute("op") == "noteq" && (string?)changed.Attribute("strVal1") == "" && (string?)changed.Attribute("g") == added!.ConditionId
                    && Summary() == "Answer != \"\"", "Editing the Text condition changed its identity or did not store noteq with blank text");
                var afterEdit = p.GetPackagePartBytes(part); var group = Control<Button>(window, "GroupTextConditionButton");
                Require(group.IsEnabled && AutomationProperties.GetName(group) == "Add a Text condition to the selected condition's trigger", "The Add Text to group command is unavailable or unnamed");
                Set(window, "_showTextConditionDialog", new Func<TextConditionDialog, bool?>(dialog =>
                {
                    Require(dialog.JoinInput.Items.Cast<string>().SequenceEqual(new[] { "AND", "OR" }) && dialog.JoinInput.Parent != null, "The group dialog did not offer AND and OR");
                    dialog.JoinInput.SelectedItem = "OR"; dialog.ComparisonInput.SelectedIndex = 0; dialog.ConditionTextInput.Text = "write here"; return dialog.TryAccept();
                }));
                Click("GroupTextConditionButton"); Layout(window);
                Require(Conditions().Select(condition => (string?)condition.Attribute("andOr")).SequenceEqual(new[] { "and", "or" }) && Summary() == "Answer != \"\" OR Answer == \"write here\"",
                    "The grouped Text condition was not joined with OR");
                p.Undo(); Require(afterEdit.SequenceEqual(p.GetPackagePartBytes(part)), "Adding to the group was not one exact Undo");
                p.Undo(); Require(afterAdd.SequenceEqual(p.GetPackagePartBytes(part)), "Editing the Text condition was not one exact Undo");
            }
            finally
            {
                Set(window, "_showTextConditionDialog", seam);
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "Text condition fixture cleanup did not restore the exact project source");
        });
        Check("A condition's trigger takes a second Number condition joined with AND through the accessible Add AND condition button (round 71)", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var part = slide.PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions { Name = "GateScore", Type = StoryVariableType.Number, DefaultValue = "3" });
            p.CreateVariable(new StoryNewVariableOptions { Name = "GateLives", Type = StoryVariableType.Number, DefaultValue = "2" });
            var trigger = p.CreateRelativeSlideTrigger(p.Slides.Single(), StoryRelativeTriggerTarget.Next); Call(window, "RefreshProject", part, null, "", null); Layout(window);
            XElement[] Conditions() => XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('﻿')).Descendants().Where(e => e.Name.LocalName == "trigCond").ToArray();
            var addSeam = Field<Func<NumberConditionDialog, bool?>>(window, "_showNumberConditionDialog");
            try
            {
                var andButton = Control<Button>(window, "AndNumberConditionButton");
                Require(andButton.Visibility != Visibility.Visible && !andButton.IsEnabled, "Add AND condition showed before the slide had a condition");
                Set(window, "_showNumberConditionDialog", new Func<NumberConditionDialog, bool?>(dialog =>
                {
                    dialog.VariableInput.SelectedItem = dialog.VariableInput.Items.Cast<StoryNumberConditionVariable>().Single(item => item.Name == "GateScore"); dialog.LiteralInput.Text = "3";
                    return dialog.TryAccept();
                }));
                Click("AddNumberConditionButton"); Layout(window); var afterFirst = p.GetPackagePartBytes(part);
                Require(Conditions().Length == 1 && andButton.Visibility == Visibility.Visible && andButton.IsEnabled && AutomationProperties.GetName(andButton) == "Add another Number condition to the selected condition's trigger"
                    && AutomationProperties.GetHelpText(andButton).Contains("AND", StringComparison.Ordinal), "Add AND condition is not offered, enabled andButton named once a condition exists");
                Set(window, "_showNumberConditionDialog", new Func<NumberConditionDialog, bool?>(dialog =>
                {
                    dialog.VariableInput.SelectedItem = dialog.VariableInput.Items.Cast<StoryNumberConditionVariable>().Single(item => item.Name == "GateLives");
                    dialog.OperatorInput.SelectedItem = dialog.OperatorInput.Items.Cast<NumberComparisonChoice>().Single(choice => choice.Comparison == StoryNumberComparison.GreaterOrEqual); dialog.LiteralInput.Text = "1";
                    return dialog.TryAccept();
                }));
                Click("AndNumberConditionButton"); Layout(window);
                var conditions = Conditions(); var combo = Control<ComboBox>(window, "NumberConditionCombo"); var selected = combo.SelectedItem as StoryNumberEqualsConditionItem;
                Require(conditions.Length == 2 && conditions[0].Parent == conditions[1].Parent && conditions.All(c => (string?)c.Attribute("andOr") == "and") && (string?)conditions[1].Attribute("op") == "gte"
                    && combo.Items.Count == 2 && selected is { VariableName: "GateLives", Operator: StoryNumberComparison.GreaterOrEqual } && selected.ConditionId == (string?)conditions[1].Attribute("g")
                    && p.NavigationLinks.Single(link => link.TriggerId == trigger.Id).ConditionSummary == "GateScore == 3 AND GateLives >= 1"
                    && Control<TextBlock>(window, "StatusText").Text.Contains("Added AND condition GateLives is greater than or equal to 1", StringComparison.Ordinal),
                    "Add AND condition did not store a second native condition, select it, summarize the group and announce it");
                p.Undo(); Require(afterFirst.SequenceEqual(p.GetPackagePartBytes(part)), "Add AND condition was not one exact Undo");
            }
            finally
            {
                Set(window, "_showNumberConditionDialog", addSeam);
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "AND condition fixture cleanup did not restore the exact project source");
        });
        Check("A condition's trigger takes OR conditions and an Else jump through accessible buttons (round 72)", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var part = slide.PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions { Name = "OrScore", Type = StoryVariableType.Number, DefaultValue = "3" });
            p.CreateVariable(new StoryNewVariableOptions { Name = "OrLives", Type = StoryVariableType.Number, DefaultValue = "2" });
            var scene = p.Scenes.Single(item => !item.IsQuestionBank); p.CreateBlankSlide(scene, new StoryBlankSlideOptions { Name = "Else target", LayoutId = p.GetBlankSlideLayouts().First().Id });
            StorySlide Source() => p.Slides.Single(item => item.PartName == part);
            var trigger = p.CreateRelativeSlideTrigger(Source(), StoryRelativeTriggerTarget.Next); Call(window, "RefreshProject", part, null, "", null); Layout(window);
            XElement Root() => XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Root!;
            var addSeam = Field<Func<NumberConditionDialog, bool?>>(window, "_showNumberConditionDialog"); var elseSeam = Field<Func<TriggerElseDialog, bool?>>(window, "_showTriggerElseDialog");
            try
            {
                var orButton = Control<Button>(window, "OrNumberConditionButton"); var andButton = Control<Button>(window, "AndNumberConditionButton");
                var elseButton = Control<Button>(window, "TriggerElseButton"); var deleteElse = Control<Button>(window, "DeleteTriggerElseButton");
                Require(orButton.Visibility != Visibility.Visible && !orButton.IsEnabled && elseButton.Visibility != Visibility.Visible, "OR or Else showed before the slide had a condition");
                Set(window, "_showNumberConditionDialog", new Func<NumberConditionDialog, bool?>(dialog =>
                {
                    dialog.VariableInput.SelectedItem = dialog.VariableInput.Items.Cast<StoryNumberConditionVariable>().Single(item => item.Name == "OrScore"); dialog.LiteralInput.Text = "4";
                    return dialog.TryAccept();
                }));
                Click("AddNumberConditionButton"); Layout(window);
                Require(orButton.Visibility == Visibility.Visible && orButton.IsEnabled && andButton.IsEnabled && elseButton.IsEnabled && !deleteElse.IsEnabled && (string)elseButton.Content == "Add Else jump..."
                    && AutomationProperties.GetName(orButton) == "Add another Number condition to the selected condition's trigger, joined with OR"
                    && AutomationProperties.GetName(elseButton) == "Add or change the Else jump of the selected condition's trigger", "OR and Else were not offered, enabled and named once a condition exists");
                Set(window, "_showNumberConditionDialog", new Func<NumberConditionDialog, bool?>(dialog =>
                {
                    dialog.VariableInput.SelectedItem = dialog.VariableInput.Items.Cast<StoryNumberConditionVariable>().Single(item => item.Name == "OrLives"); dialog.LiteralInput.Text = "2";
                    return dialog.TryAccept();
                }));
                Click("OrNumberConditionButton"); Layout(window);
                var conditions = Root().Descendants().Where(e => e.Name.LocalName == "trigCond").ToArray();
                Require(conditions.Length == 2 && (string?)conditions[0].Attribute("andOr") == "and" && (string?)conditions[1].Attribute("andOr") == "or" && !andButton.IsEnabled && orButton.IsEnabled
                    && p.NavigationLinks.Single(link => link.TriggerId == trigger.Id).ConditionSummary == "OrScore == 4 OR OrLives == 2"
                    && Control<TextBlock>(window, "StatusText").Text.Contains("Added OR condition OrLives", StringComparison.Ordinal), "Add OR condition did not store Storyline's OR form, close AND, summarize and announce it");
                var withOr = p.GetPackagePartBytes(part);
                Set(window, "_showTriggerElseDialog", new Func<TriggerElseDialog, bool?>(dialog =>
                {
                    Require(dialog.Title == "Add Else jump" && AutomationProperties.GetName(dialog.DestinationInput) == "Slide to jump to when the conditions are false"
                        && dialog.DestinationInput.Items.Cast<StoryObjectJumpChoice>().Any(choice => choice.Kind == StoryPreviewClickJumpKind.Next), "The Else dialog lost its title, name or the next slide");
                    dialog.DestinationInput.SelectedItem = dialog.DestinationInput.Items.Cast<StoryObjectJumpChoice>().Single(choice => choice.Kind == StoryPreviewClickJumpKind.Next); return dialog.TryAccept();
                }));
                Click("TriggerElseButton"); Layout(window);
                Require(Root().Descendants().Count(e => e.Name.LocalName == "elseTrigger") == 1 && p.GetTriggerElse(Source(), trigger.Id) is { Jump.Kind: StoryPreviewClickJumpKind.Next }
                    && (string)elseButton.Content == "Change Else jump..." && deleteElse.IsEnabled && Control<TextBlock>(window, "StatusText").Text.Contains("Added an Else branch", StringComparison.Ordinal),
                    "Add Else jump did not store the branch, relabel the button, enable Delete Else and announce it");
                Click("DeleteTriggerElseButton"); Layout(window);
                Require(Root().Descendants().All(e => e.Name.LocalName != "elseTrigger") && (string)elseButton.Content == "Add Else jump..." && !deleteElse.IsEnabled
                    && Control<TextBlock>(window, "StatusText").Text.Contains("Deleted the Else branch", StringComparison.Ordinal), "Delete Else did not remove the branch or reset the buttons");
                p.Undo(); p.Undo(); Require(withOr.SequenceEqual(p.GetPackagePartBytes(part)), "Else add and delete were not exact Undo steps");
            }
            finally
            {
                Set(window, "_showNumberConditionDialog", addSeam); Set(window, "_showTriggerElseDialog", elseSeam);
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(p.Slides.Count == 1 && baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "OR and Else fixture cleanup did not restore the exact project source");
        });
        Check("Editor lists, the slide tree, panes, splitters, zoom buttons and the stage have readable screen-reader names; recovery checks tab in visual order (round 73)", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var part = p.Slides.Single().PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            try
            {
                p.CreateVariable(new StoryNewVariableOptions { Name = "ReadableScore", Type = StoryVariableType.Number, DefaultValue = "1" });
                p.CreateLayer(p.Slides.Single(), new() { Name = "Readable layer" });
                var box = p.CreateObject(p.Slides.Single(), new StoryObjectCreationOptions { Name = "Readable box", Text = "Hello there" });
                p.CreateRelativeSlideTrigger(p.Slides.Single(), StoryRelativeTriggerTarget.Next);
                Call(window, "RefreshProject", part, box.Id, "", null); Layout(window);
                static bool Readable(object? item) { var s = item?.ToString() ?? ""; return s.Trim().Length > 0 && !s.Contains(" { ", StringComparison.Ordinal) && !s.StartsWith("System.", StringComparison.Ordinal) && !s.StartsWith("TramaRamo.", StringComparison.Ordinal); }
                var filled = new[] { "SceneCombo", "LayerList", "LayerCombo", "TriggerOrderCombo", "EditableVariableCombo", "ObjectList", "RunCombo", "ObjectAccessibilityCombo" };
                foreach (var name in filled.Concat(new[] { "NumberConditionCombo", "MediaList", "MediaUsesList" }))
                {
                    var list = Control<ItemsControl>(window, name); var items = list.Items.Cast<object>().ToArray();
                    Require((items.Length > 0 || !filled.Contains(name)) && items.All(Readable), name + " items would be announced as type names: " + string.Join(" | ", items.Select(i => i?.ToString())));
                }
                Require(Control<ItemsControl>(window, "LayerList").Items.Cast<object>().Any(i => i.ToString() == "Readable layer") && Control<ItemsControl>(window, "ObjectList").Items.Cast<object>().Any(i => i.ToString()!.StartsWith("Readable box, ", StringComparison.Ordinal)), "Layer and object items are not announced by name");
                var condition = new StoryNumberEqualsConditionItem("t", "Go", "c", "v", "var", "Score", 5); var order = new StoryTriggerOrderItem("g", "Jump to next slide", "OnClick", "jumpToSlide", 0, true);
                Require(condition.ToString() == condition.Display && order.ToString() == order.Display && new StoryVariable("Score", "number", "0", "user").ToString() == "Score", "Core list items are not announced by their display text");
                var slideItems = Control<TreeView>(window, "SlideTree").Items.Cast<TreeViewItem>().SelectMany(group => group.Items.Cast<TreeViewItem>()).ToArray();
                Require(slideItems.Length == 1 && slideItems.All(item => System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(item)?.GetName() is string n && n.StartsWith("01 ", StringComparison.Ordinal) && !n.Contains("TreeViewItem", StringComparison.Ordinal)), "Slide tree items are announced as TreeViewItem type names");
                foreach (var (control, expected) in new[] { ("SceneCombo", "Scene"), ("SlideTree", "Slides"), ("LayerList", "Slide layers"), ("BottomTabs", "Timeline, states and notes"), ("InspectorTabs", "Inspector"), ("NavigationSplitter", "Resize the slide list"), ("ZoomOutButton", "Zoom out of the slide"), ("ZoomInButton", "Zoom in on the slide"), ("FitButton", "Fit the slide in view"), ("ActualSizeButton", "Show the slide at 100%"), ("Stage", "Slide stage") })
                    Require(AutomationProperties.GetName(Control<DependencyObject>(window, control)) == expected, control + " has no screen-reader name");
                var stage = Control<Canvas>(window, "Stage"); var frame = stage.Children.OfType<Border>().SingleOrDefault(b => b.Tag is StoryObject o && o.Id == box.Id);
                Require(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(stage)?.GetName() == "Slide stage" && frame?.Tag is StoryObject shown
                    && System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(frame)?.GetName() == "Readable box, " + shown.Kind, "The stage or its object frame is not announced by name");
                Require(AutomationProperties.GetHelpText(Control<Button>(window, "SaveButton")).Contains("Ctrl+S", StringComparison.Ordinal), "Save copy does not state what it writes or its shortcut");
                var tip = typeof(MainWindow).GetMethod("FlowCardToolTip", BindingFlags.Static | BindingFlags.NonPublic)!;
                Require((string)tip.Invoke(null, ["1.1 Welcome", false, false])! == "1.1 Welcome\nNo stored preview. Select to inspect; double-click to edit."
                    && (string)tip.Invoke(null, ["1.1 Welcome", true, true])! == "1.1 Welcome\nSaved preview captured before edits. Select to inspect; double-click to edit.", "Story View cards claim a saved preview that does not exist");
                XNamespace wpf = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"; var xaml = XDocument.Load(Path.Combine(root, "src/TramaRamo.App/MainWindow.xaml"));
                Require(xaml.Descendants(wpf + "GridSplitter").All(e => ((string?)e.Attribute("AutomationProperties.Name") ?? "").Length > 0), "A splitter has no screen-reader name");
                Require(xaml.Descendants(wpf + "Button").Where(e => (string?)e.Attribute("Content") is "-" or "+" or "−" or "100%" or "Fit" or "Fit width").All(e => ((string?)e.Attribute("AutomationProperties.Name") ?? "").Length > 0), "A zoom button is announced only as a symbol");
                var snapshots = Control<CheckBox>(window, "RecoverySnapshotsCheck"); var remember = Control<CheckBox>(window, "RememberRecoveryChoiceCheck");
                Require(KeyboardNavigation.GetTabNavigation((DependencyObject)snapshots.Parent) == KeyboardNavigationMode.Local && snapshots.TabIndex < remember.TabIndex, "Recovery checks do not tab in visual order");
            }
            finally
            {
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "Readable-names fixture cleanup did not restore the exact project source");
        });
        Check("Dialogs name every focusable control, and their list items read as display text rather than type names (round 74)", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var part = slide.PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            var found = new List<string>();
            void Audit(Window dialog) => AuditDialog(dialog, true, found);
            try
            {
                var emptyLayouts = p.GetApplicableLayoutsForEmptySlide(slide);
                p.CreateVariable(new StoryNewVariableOptions { Name = "AuditScore", Type = StoryVariableType.Number, DefaultValue = "1" });
                p.CreateLayer(slide, new() { Name = "Audit layer" });
                var box = p.CreateObject(slide, new StoryObjectCreationOptions { Name = "Audit box", Text = "Hello there" });
                var jumps = p.GetObjectJumpChoices(box); var variables = new[] { new StoryNumberConditionVariable("v1", "AuditScore", 1) };
                var condition = new StoryNumberEqualsConditionItem("t", "Go", "c", "v", "var", "AuditScore", 5); var scene = p.Scenes.First();
                var dialogs = new List<Func<Window>>
                {
                    () => new NewProjectDialog(), () => new VariableCreationDialog(), () => new VariableRenameDialog("AuditScore"), () => new VariableDefaultDialog(new StoryVariable("AuditScore", "number", "1", "user")),
                    () => new TriggerRenameDialog("Jump to next slide"), () => new StateRenameDialog("Visited"), () => new StateDuplicateDialog("Visited"), () => new StateFillDialog("Visited", "#336699"),
                    () => new StateTextDialog("Visited", "Hello"), () => new StateTextStyleDialog("Visited", new StoryStateText("Hello", Array.Empty<StoryTextRun>(), true, true)), () => new SlideNotesDialog("01 Welcome", "Notes"),
                    () => new NumberConditionDialog(variables), () => new NumberConditionLiteralDialog(condition), () => new NumberConditionVariableDialog(variables, condition),
                    () => new ObjectNumberActionDialog("Audit box", new[] { "AuditScore" }), () => new ObjectTextActionDialog("Audit box", new[] { "AuditText" }), () => new ObjectBooleanActionDialog("Audit box", new[] { "AuditFlag" }),
                    () => new ObjectJumpActionDialog("Audit box", jumps), () => new ObjectLayerActionDialog("Audit box", p.GetObjectLayerChoices(box)), () => new ObjectHideLayerActionDialog("Audit box", new[] { new StoryObjectHideLayerChoice("l", "Audit layer", false) }),
                    () => new ObjectStateActionDialog("Audit box", new[] { new StoryObjectStateChoice(box.Id, "Audit box", "s", "Visited") }), () => new TriggerElseDialog("Jump to next slide", jumps), () => new SpecificSlideTriggerDialog(p.Slides.ToArray(), slide),
                    () => new NewLayerDialog(p.GetBlankLayerLayouts()), () => new SlideCreationDialog(p, false, scene.Id, part), () => new ApplySlideLayoutDialog("01 Welcome", emptyLayouts),
                    () => new ProjectMetadataDialog(p.GetProjectMetadata()), () => new LayerPropertiesDialog(new() { Name = "Audit layer" }, null, 5000), () => new CourseOrganizationDialog(p, scene.Id, part, () => { }),
                    () => new AccessibleHtmlExportDialog(p), () => new ObjectCreationDialog(StoryNewObjectType.TextBox, _ => { }), () => new CaptionTracksDialog(p.GetCaptionCueTrackInventory()),
                    () => { var text = "TramaRamo diagnostics\n"; var bytes = Encoding.UTF8.GetBytes(text); return new DiagnosticsDialog(new StoryDiagnosticsTextDocument(text, bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes)), new string('A', 64))); }, () => new PreviewSessionWindow(p, slide),
                    () => new CropPictureDialog(640, 480), () => new GroupPositionDialog(AuditGroup(), (_, _) => { }), () => new GroupBoundsDialog(AuditGroup(), (_, _, _, _) => { }),
                };
                foreach (var make in dialogs) { Window made; try { made = make(); } catch (Exception ex) { found.Add("a dialog could not be built: " + ex.Message); continue; } Audit(made); }
                // Lists whose fixtures are hard to build here: any record that offers display text must read as that text.
                foreach (var type in new[] { typeof(MainWindow).Assembly, typeof(StoryProject).Assembly }.SelectMany(a => a.GetTypes()).Where(t => t.GetMethod("<Clone>$") != null))
                {
                    var display = new[] { "Display", "DisplayName", "Label" }.Select(n => type.GetProperty(n, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)).FirstOrDefault(pr => pr?.PropertyType == typeof(string));
                    var toString = type.GetMethod("ToString", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, Type.EmptyTypes);
                    if (display != null && toString?.GetCustomAttribute<System.Runtime.CompilerServices.CompilerGeneratedAttribute>() != null) found.Add($"{type.Name}: has {display.Name} but reads as a record dump");
                }
                foreach (var type in new[] { typeof(StoryCaptionCueTrackInventory), typeof(StoryApplicableSlideLayout), typeof(StoryBlankSlideLayout), typeof(StoryNumberConditionVariable) })
                    if (type.GetMethod("ToString", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly, Type.EmptyTypes)?.GetCustomAttribute<System.Runtime.CompilerServices.CompilerGeneratedAttribute>() != null) found.Add(type.Name + ": dialog list item reads as a record dump");
                Require(found.Count == 0, "Dialog screen-reader defects:\n  " + string.Join("\n  ", found));
            }
            finally
            {
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "Dialog audit fixture cleanup did not restore the exact project source");
        });
        Check("People see the TramaRamo name in the window, header, assembly and release files, while stored StoryCanvas identifiers stay unchanged", () =>
        {
            var app = typeof(MainWindow).Assembly;
            Require(app.GetName().Name == "TramaRamo" && app.GetCustomAttribute<AssemblyProductAttribute>()?.Product == "TramaRamo"
                && Path.GetFileName(app.Location) == "TramaRamo.dll" && StoryProductNames.Executable == "TramaRamo.exe" && StoryProductNames.CoreLibrary == "TramaRamo.Core.dll",
                "The app assembly, product attribute or release file names are not TramaRamo");
            Call(window, "UpdateChrome"); Layout(window);
            Require(window.Title.StartsWith("TramaRamo", StringComparison.Ordinal) && !window.Title.Contains("StoryCanvas", StringComparison.Ordinal), "The main window title is not TramaRamo: " + window.Title);
            IEnumerable<object> Logical(object node) { yield return node; if (node is DependencyObject d) foreach (var child in LogicalTreeHelper.GetChildren(d)) foreach (var item in Logical(child)) yield return item; }
            var blocks = Logical(window).OfType<TextBlock>().ToArray();
            Require(blocks.Any(block => block.Text == "TramaRamo") && blocks.All(block => block.Text != "StoryCanvas"), "The window header does not show TramaRamo");
            // Stored identifiers keep their StoryCanvas spelling so existing recovery data, settings and clipboard content stay valid.
            Require((string)typeof(MainWindow).GetField("ObjectClipboardFormat", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)! == "StoryCanvas.Objects.v1",
                "The clipboard format identifier changed");
            var recoverySource = File.ReadAllText(Path.Combine(root, "src/TramaRamo.App/MainWindow.Recovery.cs"));
            Require(recoverySource.Contains("\"StoryCanvas\", \"Recovery\"", StringComparison.Ordinal) && recoverySource.Contains("\"StoryCanvas\", \"Session\"", StringComparison.Ordinal), "The app-data recovery or session folder name changed");
            // Sweep: no string or XAML text that people read may still say StoryCanvas, except text naming a stored identifier or folder.
            var word = new System.Text.RegularExpressions.Regex(@"StoryCanvas(?![A-Za-z0-9_/\\-])(?!\.[A-Za-z])");
            var keep = new System.Text.RegularExpressions.Regex(@"application data|application-data|app-owned|StoryCanvas/|Programs/|LocalAppDataFolder|MSI file component|permanent StoryCanvas family|installer family");
            var csString = new System.Text.RegularExpressions.Regex(@"\$?@?""(?:[^""\\\n]|\\.)*""");
            var xamlText = new System.Text.RegularExpressions.Regex(@"(?:Text|Content|ToolTip|Title|AutomationProperties\.Name|AutomationProperties\.HelpText)=""[^""]*""");
            var found = new List<string>();
            foreach (var folder in new[] { "src/TramaRamo.App", "src/TramaRamo.Core" })
                foreach (var file in Directory.EnumerateFiles(Path.Combine(root, folder), "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal)))
                {
                    if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) || file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)) continue;
                    var text = File.ReadAllText(file);
                    foreach (System.Text.RegularExpressions.Match literal in (file.EndsWith(".xaml", StringComparison.Ordinal) ? xamlText : csString).Matches(text))
                        if (literal.Value != "\"StoryCanvas\"" && !keep.IsMatch(literal.Value) && word.IsMatch(literal.Value)) found.Add(Path.GetFileName(file) + ": " + literal.Value[..Math.Min(90, literal.Value.Length)]);
                }
            Require(found.Count == 0, "Visible text still says StoryCanvas: " + string.Join(" | ", found.Take(5)));
        });
        Check("Specific timeline-end jump uses an accessible destination dialog", () =>
        {
            var p=Field<StoryProject>(window,"_project");var source=p.Slides.Single();var part=source.PartName;var baseBytes=p.GetPackagePartBytes(part);var scene=p.Scenes.Single(item=>!item.IsQuestionBank);var layout=p.GetBlankSlideLayouts().First();var destination=p.CreateBlankSlide(scene,new StoryBlankSlideOptions{Name="Destination",LayoutId=layout.Id});Call(window,"RefreshProject",part,null,"",null);Layout(window);var add=Control<Button>(window,"AddSpecificTriggerButton");Require(add.IsEnabled&&AutomationProperties.GetName(add)=="Add a timeline-end jump to a specific project slide","Specific jump control unavailable or unnamed");Set(window,"_showSpecificSlideTriggerDialog",new Func<SpecificSlideTriggerDialog,bool?>(dialog=>{Require(AutomationProperties.GetName(dialog.DestinationInput)=="Destination slide for timeline-end jump"&&dialog.DestinationInput.Items.Cast<StorySlide>().Any(item=>item.Id==destination.Id),"Specific jump dialog lost the owned destination");dialog.DestinationInput.SelectedItem=dialog.DestinationInput.Items.Cast<StorySlide>().Single(item=>item.Id==destination.Id);return dialog.TryAccept();}));Click("AddSpecificTriggerButton");Layout(window);var combo=Control<ComboBox>(window,"TriggerOrderCombo");Require(combo.Items.Count==1&&combo.SelectedItem is StoryTriggerOrderItem created&&created.Display=="Jump to Destination when timeline ends","Specific jump did not select the created action");var data=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Single(e=>e.Name.LocalName=="trig").Elements().Single(e=>e.Name.LocalName=="data");Require((string?)data.Attribute("actSubType")=="spec"&&(string?)data.Attribute("event")=="OnEnd"&&(string?)data.Elements().Single(e=>e.Name.LocalName=="slide").Attribute("jumpG")==destination.Id&&!data.Elements().Single(e=>e.Name.LocalName=="scene").HasAttributes,"Routed specific jump emitted the wrong target representation");Click("UndoButton");Layout(window);Require(baseBytes.SequenceEqual(p.GetPackagePartBytes(part))&&combo.Items.Count==0,"Specific jump Undo did not restore exact source");Click("UndoButton");Layout(window);Require(p.Slides.Count==1&&p.Slides.Single().PartName==part,"Specific jump fixture did not remove its disposable destination slide");
        });
        Check("Direct unconditional slide triggers reorder through accessible routed controls", () =>
        {
            const string firstId="77777777-7777-4777-8777-777777777771",secondId="88888888-8888-4888-8888-888888888881";var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseBytes=p.GetPackagePartBytes(part);var doc=XDocument.Parse(Encoding.UTF8.GetString(baseBytes).TrimStart('\uFEFF'),LoadOptions.PreserveWhitespace);var root=doc.Root!;var ns=root.Name.Namespace;var list=root.Elements().Single(e=>e.Name.LocalName=="trigLst");Require(!list.Elements().Any(),"Generated blank slide unexpectedly contains direct triggers");XElement Trigger(string id,string name,string subtype)=>new(ns+"trig",new XAttribute("g",id),new XAttribute("name",name),new XAttribute("type","user"),new XElement(ns+"data",new XAttribute("action","jumpToSlide"),new XAttribute("actSubType",subtype),new XAttribute("event","OnTimelineStart"),new XAttribute("enabled","true"),new XElement(ns+"slide"),new XElement(ns+"scene")),new XElement(ns+"condLst"));list.Add(Trigger(firstId,"First route","next"),Trigger(secondId,"Second route","prev"));p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(doc.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",part,null,"",null);var injected=p.GetPackagePartBytes(part);var combo=Control<ComboBox>(window,"TriggerOrderCombo");var earlier=Control<Button>(window,"TriggerEarlierButton");var later=Control<Button>(window,"TriggerLaterButton");var enabled=Control<Button>(window,"TriggerEnabledButton");Require(combo.Items.Cast<StoryTriggerOrderItem>().Select(item=>item.Id).SequenceEqual(new[]{firstId,secondId})&&!earlier.IsEnabled&&later.IsEnabled&&enabled.IsEnabled&&(string)enabled.Content=="Disable"&&AutomationProperties.GetName(combo)=="Direct slide trigger order"&&AutomationProperties.GetName(earlier)=="Move selected slide trigger earlier"&&AutomationProperties.GetName(enabled)=="Toggle selected slide trigger enabled state","Trigger controls unavailable, unnamed or out of source order");combo.SelectedIndex=1;Layout(window);Require(earlier.IsEnabled&&!later.IsEnabled,"Trigger-order boundary buttons did not follow selection");Click("TriggerEarlierButton");Layout(window);var names=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Root!.Elements().Single(e=>e.Name.LocalName=="trigLst").Elements().Select(e=>e.Attribute("name")?.Value).ToArray();Require(names.SequenceEqual(new[]{"Second route","First route"})&&combo.SelectedItem is StoryTriggerOrderItem selected&&selected.Id==secondId&&p.CanUndo,"Routed trigger order changed the wrong block or lost selection/history");Click("UndoButton");Layout(window);Require(injected.SequenceEqual(p.GetPackagePartBytes(part)),"Trigger-order Undo did not restore exact injected source");combo.SelectedItem=combo.Items.Cast<StoryTriggerOrderItem>().Single(item=>item.Id==firstId);Layout(window);Click("TriggerEnabledButton");Layout(window);var data=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Single(e=>e.Name.LocalName=="trig"&&(string?)e.Attribute("g")==firstId).Elements().Single(e=>e.Name.LocalName=="data");Require((string?)data.Attribute("enabled")=="false"&&combo.SelectedItem is StoryTriggerOrderItem disabled&&disabled.Id==firstId&&!disabled.IsEnabled&&(string)enabled.Content=="Enable","Routed trigger toggle changed the wrong field or lost selection");Click("UndoButton");Layout(window);Require(injected.SequenceEqual(p.GetPackagePartBytes(part)),"Trigger enabled Undo did not restore exact injected source");Click("UndoButton");Layout(window);Require(baseBytes.SequenceEqual(p.GetPackagePartBytes(part)),"Trigger fixture cleanup did not restore the generated slide");
        });
        Check("Selected direct trigger renames through an accessible guarded dialog", () =>
        {
            const string firstId="77777777-7777-4777-8777-777777777771",secondId="88888888-8888-4888-8888-888888888881";var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseBytes=p.GetPackagePartBytes(part);var doc=XDocument.Parse(Encoding.UTF8.GetString(baseBytes).TrimStart('\uFEFF'),LoadOptions.PreserveWhitespace);var root=doc.Root!;var ns=root.Name.Namespace;var list=root.Elements().Single(e=>e.Name.LocalName=="trigLst");XElement Trigger(string id,string name,string subtype)=>new(ns+"trig",new XAttribute("g",id),new XAttribute("name",name),new XAttribute("type","user"),new XElement(ns+"data",new XAttribute("action","jumpToSlide"),new XAttribute("actSubType",subtype),new XAttribute("event","OnEnd"),new XAttribute("enabled","true"),new XElement(ns+"slide"),new XElement(ns+"scene")),new XElement(ns+"condLst"));list.Add(Trigger(firstId,"First route","next"),Trigger(secondId,"Second route","prev"));p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(doc.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",part,null,"",null);Layout(window);var injected=p.GetPackagePartBytes(part);var combo=Control<ComboBox>(window,"TriggerOrderCombo");var rename=Control<Button>(window,"RenameTriggerButton");Require(rename.IsEnabled&&AutomationProperties.GetName(rename)=="Rename selected unreferenced slide trigger","Guarded trigger Rename control unavailable or unnamed");Set(window,"_showTriggerRenameDialog",new Func<TriggerRenameDialog,bool?>(dialog=>{Require(AutomationProperties.GetName(dialog.NameInput)=="New trigger display name"&&dialog.NameInput.Text=="First route","Trigger Rename dialog did not load the exact selected name");dialog.NameInput.Text="Primary route";return dialog.TryAccept();}));Click("RenameTriggerButton");Layout(window);var renamed=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Single(e=>e.Name.LocalName=="trig"&&(string?)e.Attribute("g")==firstId);Require((string?)renamed.Attribute("name")=="Primary route"&&combo.SelectedItem is StoryTriggerOrderItem selected&&selected.Id==firstId&&selected.Display=="Primary route","Routed trigger Rename changed the wrong field or lost selection");Click("UndoButton");Layout(window);Require(injected.SequenceEqual(p.GetPackagePartBytes(part)),"Trigger Rename Undo did not restore exact injected source");Click("UndoButton");Layout(window);Require(baseBytes.SequenceEqual(p.GetPackagePartBytes(part)),"Trigger Rename fixture cleanup did not restore the generated slide");
        });
        Check("Selected unreferenced direct trigger deletes through the routed guarded action", () =>
        {
            const string firstId="77777777-7777-4777-8777-777777777771",secondId="88888888-8888-4888-8888-888888888881";var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseBytes=p.GetPackagePartBytes(part);var doc=XDocument.Parse(Encoding.UTF8.GetString(baseBytes).TrimStart('\uFEFF'),LoadOptions.PreserveWhitespace);var root=doc.Root!;var ns=root.Name.Namespace;var list=root.Elements().Single(e=>e.Name.LocalName=="trigLst");XElement Trigger(string id,string name,string subtype)=>new(ns+"trig",new XAttribute("g",id),new XAttribute("name",name),new XAttribute("type","user"),new XElement(ns+"data",new XAttribute("action","jumpToSlide"),new XAttribute("actSubType",subtype),new XAttribute("event","OnTimelineStart"),new XAttribute("enabled","true"),new XElement(ns+"slide"),new XElement(ns+"scene")),new XElement(ns+"condLst"));list.Add(Trigger(firstId,"First route","next"),Trigger(secondId,"Second route","prev"));p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(doc.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",part,null,"",null);var injected=p.GetPackagePartBytes(part);var combo=Control<ComboBox>(window,"TriggerOrderCombo");var delete=Control<Button>(window,"DeleteTriggerButton");Require(combo.Items.Count==2&&delete.IsEnabled&&AutomationProperties.GetName(delete)=="Delete selected unreferenced slide trigger","Guarded trigger Delete control unavailable or unnamed");Click("DeleteTriggerButton");Layout(window);var remaining=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('\uFEFF')).Descendants().Where(e=>e.Name.LocalName=="trig").Select(e=>(string?)e.Attribute("g")).ToArray();Require(remaining.SequenceEqual(new[]{secondId})&&p.Slides.Single().Triggers.Single().Name=="Second route"&&p.CanUndo,"Routed trigger Delete changed the wrong block or failed history");Click("UndoButton");Layout(window);Require(injected.SequenceEqual(p.GetPackagePartBytes(part)),"Trigger Delete Undo did not restore exact injected source");Click("UndoButton");Layout(window);Require(baseBytes.SequenceEqual(p.GetPackagePartBytes(part)),"Trigger Delete fixture cleanup did not restore the generated slide");
        });
        Check("Independent preview runs stored Number equality navigation only after explicit opt-in", () =>
        {
            var p=Field<StoryProject>(window,"_project");var source=p.Slides.Single();var sourcePart=source.PartName;var storyPart="story/story.xml";var baseSource=p.GetPackagePartBytes(sourcePart);var baseStory=p.GetPackagePartBytes(storyPart);p.CreateVariable(new StoryNewVariableOptions{Name="PreviewConditionScore",Type=StoryVariableType.Number,DefaultValue="2"});var story=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(storyPart)).TrimStart('\uFEFF'));var variableId=(string)story.Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="PreviewConditionScore").Attribute("g")!;var scene=p.Scenes.Single(item=>!item.IsQuestionBank);var destination=p.CreateBlankSlide(scene,new StoryBlankSlideOptions{Name="Conditional destination",LayoutId=p.GetBlankSlideLayouts().First().Id});var trigger=p.CreateRelativeSlideTrigger(p.Slides.Single(slide=>slide.PartName==sourcePart),StoryRelativeTriggerTarget.Next);p.AddNumberEqualsCondition(p.Slides.Single(slide=>slide.PartName==sourcePart),trigger.Id,variableId,2);Call(window,"RefreshProject",sourcePart,null,"",null);var sourceBytes=p.GetPackagePartBytes(sourcePart);var destinationBytes=p.GetPackagePartBytes(destination.PartName);var storyBytes=p.GetPackagePartBytes(storyPart);var pending=p.PendingChanges;
            var preview=new PreviewSessionWindow(p,p.Slides.Single(slide=>slide.PartName==sourcePart)){Owner=window};preview.Show();Layout(preview);Private<DispatcherTimer>(preview,"_timer").Stop();var toggle=Private<CheckBox>(preview,"_numberConditions");var relative=Private<CheckBox>(preview,"_relativeTriggers");var automatic=Private<CheckBox>(preview,"_automaticAdvance");var play=Private<Button>(preview,"_play");var status=Private<TextBlock>(preview,"_status");var log=Private<ListBox>(preview,"_actionLog");var session=Private<StoryPreviewSession>(preview,"_session");Require(toggle.IsEnabled&&toggle.IsChecked!=true&&AutomationProperties.GetName(toggle)=="Run mapped Number comparison timeline-end conditions"&&AutomationProperties.GetHelpText(toggle).Contains("transient preview values",StringComparison.OrdinalIgnoreCase)&&session.StoredNumberConditionActionCount==1&&session.NumberValues["PreviewConditionScore"]==2,"Stored Number-condition opt-in is unavailable, selected by default, stale or inaccessible");toggle.IsChecked=true;Require(relative.IsChecked!=true&&automatic.IsChecked!=true,"Number-condition opt-in did not remain mutually exclusive with other navigation modes");play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Invoke(preview,"AdvancePreview",session.Snapshot.DurationMilliseconds+1);Layout(preview);Require(session.Snapshot.SlidePartName==destination.PartName&&session.Snapshot is { ElapsedMilliseconds:0, IsPlaying:false, CanGoBack:true }&&status.Text.Contains("applied 1 mapped Number comparison",StringComparison.OrdinalIgnoreCase)&&log.Items.Cast<string>().Any(item=>item.StartsWith("Conditional navigation:",StringComparison.Ordinal))&&session.NumberValues["PreviewConditionScore"]==2,"Opted-in Number condition did not navigate/log exactly once from unchanged transient state");Require(p.PendingChanges==pending&&sourceBytes.SequenceEqual(p.GetPackagePartBytes(sourcePart))&&destinationBytes.SequenceEqual(p.GetPackagePartBytes(destination.PartName))&&storyBytes.SequenceEqual(p.GetPackagePartBytes(storyPart)),"Conditional preview navigation changed package bytes, defaults or history");preview.Close();p.Undo();p.Undo();p.Undo();p.Undo();Call(window,"RefreshProject",sourcePart,null,"",null);Layout(window);Require(p.Slides.Count==1&&baseSource.SequenceEqual(p.GetPackagePartBytes(sourcePart))&&baseStory.SequenceEqual(p.GetPackagePartBytes(storyPart))&&!p.Variables.Any(variable=>variable.Name=="PreviewConditionScore"),"Conditional preview fixture cleanup did not restore exact project source");
        });
        Check("Independent preview runs stored automatic advance only after explicit opt-in", () =>
        {
            var p=Field<StoryProject>(window,"_project");var sourcePart=p.Slides.Single().PartName;var baseBytes=p.GetPackagePartBytes(sourcePart);var scene=p.Scenes.Single(item=>!item.IsQuestionBank);var layout=p.GetBlankSlideLayouts().First();var destination=p.CreateBlankSlide(scene,new StoryBlankSlideOptions{Name="Automatic destination",LayoutId=layout.Id});var current=p.Slides.Single(slide=>slide.PartName==sourcePart);p.SetSlideAdvancesAutomatically(current,true);var autoBytes=p.GetPackagePartBytes(sourcePart);var destinationBytes=p.GetPackagePartBytes(destination.PartName);var pending=p.PendingChanges;
            var preview=new PreviewSessionWindow(p,p.Slides.Single(slide=>slide.PartName==sourcePart)){Owner=window};preview.Show();Layout(preview);Private<DispatcherTimer>(preview,"_timer").Stop();var toggle=Private<CheckBox>(preview,"_automaticAdvance");var relative=Private<CheckBox>(preview,"_relativeTriggers");var play=Private<Button>(preview,"_play");var status=Private<TextBlock>(preview,"_status");var log=Private<ListBox>(preview,"_actionLog");var session=Private<StoryPreviewSession>(preview,"_session");
            Require(toggle.IsEnabled&&toggle.IsChecked!=true&&AutomationProperties.GetName(toggle)=="Run stored automatic slide advance"&&AutomationProperties.GetHelpText(toggle).Contains("same regular scene",StringComparison.OrdinalIgnoreCase)&&session.StoredAutomaticAdvanceSlideCount==1,"Stored automatic-advance opt-in is unavailable, selected by default or inaccessible");toggle.IsChecked=true;Require(relative.IsChecked!=true,"Automatic-advance opt-in did not remain independent from relative trigger execution");play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Invoke(preview,"AdvancePreview",session.Snapshot.DurationMilliseconds+1);Layout(preview);
            Require(session.Snapshot.SlidePartName==destination.PartName&&session.Snapshot is { ElapsedMilliseconds:0, IsPlaying:false, CanGoBack:true }&&status.Text.Contains("applied the stored automatic",StringComparison.OrdinalIgnoreCase)&&log.Items.Cast<string>().Any(item=>item.StartsWith("Automatic navigation:",StringComparison.Ordinal)),"Opted-in stored automatic mode did not navigate/log exactly once to the same-scene destination");Require(p.PendingChanges==pending&&autoBytes.SequenceEqual(p.GetPackagePartBytes(sourcePart))&&destinationBytes.SequenceEqual(p.GetPackagePartBytes(destination.PartName)),"Automatic preview advance changed package bytes or history");
            preview.Close();p.Undo();p.Undo();Call(window,"RefreshProject",sourcePart,null,"",null);Layout(window);Require(p.Slides.Count==1&&baseBytes.SequenceEqual(p.GetPackagePartBytes(sourcePart)),"Automatic-advance fixture cleanup did not restore the exact original slide");
        });
        Check("Preview log names each stored Number operation with its values and bounds long batches", () =>
        {
            var describe = typeof(PreviewSessionWindow).GetMethod("DescribeNumberChanges", BindingFlags.NonPublic | BindingFlags.Static)!;
            StoryPreviewObjectNumberChange Change(StoryNumberOperation operation, double before, double literal, double after) =>
                new(1, 1, StoryPreviewObjectActivationSource.MousePrimary, "story/slides/slide1.xml", "id", "Lives", before, literal, after, "", 0, operation);
            var text = (string)describe.Invoke(null, [new[] { Change(StoryNumberOperation.Subtract, 3, 1, 2), Change(StoryNumberOperation.Assign, 2, 0.25, 0.25), Change(StoryNumberOperation.Add, 0.25, -1.5, -1.25), Change(StoryNumberOperation.Add, -1.25, 1, -0.25) }])!;
            Require(text == "Subtract 1: Lives from 3 to 2; Set 0.25: Lives from 2 to 0.25; Add -1.5: Lives from 0.25 to -1.25; and 1 more", "Preview log text did not name operations and values or bound the batch: " + text);
            Require((string)describe.Invoke(null, [Array.Empty<StoryPreviewObjectNumberChange>()])! == "0 Number actions", "An empty Number batch was not described");
        });
        Check("Independent preview runs stored slide-start Number and True/False actions only after explicit opt-in and logs each visit", () =>
        {
            const string triggerId="88888888-8888-4888-8888-888888888881",versionId="88888888-8888-4888-8888-888888888882";var p=Field<StoryProject>(window,"_project");var sourcePart=p.Slides.Single().PartName;var baseSlide=p.GetPackagePartBytes(sourcePart);var baseStory=p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions{Name="PreviewStartScore",Type=StoryVariableType.Number,DefaultValue="3"});p.CreateVariable(new StoryNewVariableOptions{Name="PreviewStartDone",Type=StoryVariableType.TrueFalse,DefaultValue="false"});var story=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes("story/story.xml")).TrimStart('﻿'));var variableId=(string)story.Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="PreviewStartScore").Attribute("g")!;var booleanId=(string)story.Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="PreviewStartDone").Attribute("g")!;
            var doc=XDocument.Parse(Encoding.UTF8.GetString(baseSlide).TrimStart('﻿'),LoadOptions.PreserveWhitespace);var root=doc.Root!;var ns=root.Name.Namespace;
            var list=root.Elements().SingleOrDefault(e=>e.Name.LocalName=="trigLst");if(list==null){list=new XElement(ns+"trigLst");root.Elements().Single(e=>e.Name.LocalName=="shapeLst").AddAfterSelf(list);}
            XElement Inert(string name)=>name switch{"keyPress"=>new XElement(ns+name,new XAttribute("keys","None"),new XAttribute("case","false")),"slide"=>new XElement(ns+name,new XAttribute("showNav","false")),"shape"=>new XElement(ns+name,new XAttribute("setStateName",""),new XAttribute("stateInclude","all"),new XAttribute("statesNot","are"),new XAttribute("stateName",""),new XElement(ns+"stateLst"),new XElement(ns+"dropLst"),new XElement(ns+"hoverLst")),"frame"=>new XElement(ns+name,new XAttribute("restore","true")),_=>new XElement(ns+name)};
            var data=new XElement(ns+"data",new XAttribute("enabled","true"),new XAttribute("event","OnStart"),new XAttribute("action","adjustVar"),new XAttribute("actSubType","next"));
            foreach(var name in new[]{"keyPress","slide","scene","shape","clickLst","sldLayer","video","audio","other","interaction","frame"})
                data.Add(name=="other"?new XElement(ns+"other",new XAttribute("open",""),new XAttribute("email",""),new XAttribute("js",""),new XAttribute("varG",variableId),new XAttribute("op","minus"),new XAttribute("varVal1",""),new XAttribute("useVar","false"),new XAttribute("dblVal","1"),new XAttribute("boolVal","False"),new XAttribute("time","PT0S"),new XAttribute("cuePoint","0")):Inert(name));
            list.Add(new XElement(ns+"trig",new XAttribute("g",triggerId),new XAttribute("verG",versionId),new XAttribute("name",""),new XAttribute("type","user"),new XAttribute("edit","all"),new XAttribute("group","none"),data,new XElement(ns+"condLst")));
            var booleanTrigger=new XElement(list.Elements().Last());booleanTrigger.SetAttributeValue("g","88888888-8888-4888-8888-888888888883");booleanTrigger.SetAttributeValue("verG","88888888-8888-4888-8888-888888888884");var booleanOther=booleanTrigger.Descendants().Single(e=>e.Name.LocalName=="other");booleanOther.SetAttributeValue("varG",booleanId);booleanOther.SetAttributeValue("op","ass");booleanOther.SetAttributeValue("dblVal","0");booleanOther.SetAttributeValue("boolVal","True");list.Add(booleanTrigger);
            p.ApplyPackageChanges(new Dictionary<string,byte[]>{{sourcePart,new UTF8Encoding(false,true).GetBytes(doc.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);
            var scene=p.Scenes.Single(item=>!item.IsQuestionBank);var layout=p.GetBlankSlideLayouts().First();var other=p.CreateBlankSlide(scene,new StoryBlankSlideOptions{Name="Start destination",LayoutId=layout.Id});Call(window,"RefreshProject",sourcePart,null,"",null);Layout(window);
            var injectedSlide=p.GetPackagePartBytes(sourcePart);var injectedStory=p.GetPackagePartBytes("story/story.xml");var pending=p.PendingChanges;
            var source=p.Slides.Single(slide=>slide.PartName==sourcePart);var destination=p.Slides.Single(slide=>slide.PartName==other.PartName);
            var preview=new PreviewSessionWindow(p,source){Owner=window};preview.Show();Layout(preview);Private<DispatcherTimer>(preview,"_timer").Stop();
            var toggle=Private<CheckBox>(preview,"_slideStartNumbers");var relative=Private<CheckBox>(preview,"_relativeTriggers");var status=Private<TextBlock>(preview,"_status");var log=Private<ListBox>(preview,"_actionLog");var values=Private<ListBox>(preview,"_numberValues");var destinations=Private<ComboBox>(preview,"_destinations");var back=Private<Button>(preview,"_back");var session=Private<StoryPreviewSession>(preview,"_session");
            Require(toggle.IsEnabled&&toggle.IsChecked!=true&&toggle.TabIndex==4&&AutomationProperties.GetName(toggle)=="Run stored slide-start Number and True/False actions"&&AutomationProperties.GetHelpText(toggle).Contains("timeline starts",StringComparison.OrdinalIgnoreCase)&&session.StoredSlideStartNumberActionCount==1&&session.StoredSlideStartBooleanActionCount==1&&session.NumberValues["PreviewStartScore"]==3&&!session.BooleanValues["PreviewStartDone"]&&Private<ListBox>(preview,"_booleanValues").Items.Cast<string>().Contains("PreviewStartDone = False")&&AutomationProperties.GetName(Private<ListBox>(preview,"_booleanValues"))=="Transient True/False variable values","Stored slide-start opt-in is unavailable, selected by default, out of Tab order or inaccessible");
            destinations.SelectedItem=destination;Layout(preview);destinations.SelectedItem=p.Slides.Single(slide=>slide.PartName==sourcePart);Layout(preview);
            Require(session.NumberValues["PreviewStartScore"]==3&&!log.Items.Cast<string>().Any(item=>item.StartsWith("Slide start:",StringComparison.Ordinal)),"Slide-start actions ran before the explicit opt-in");
            toggle.IsChecked=true;Layout(preview);
            Require(relative.IsChecked!=true&&session.RunStoredSlideStartActions&&session.NumberValues["PreviewStartScore"]==3&&status.Text.Contains("future slide visits (2 available)",StringComparison.Ordinal),"Slide-start opt-in re-ran the current visit, changed another mode or did not report itself");
            relative.IsChecked=true;Require(toggle.IsChecked==true,"Another opt-in switched off the independent slide-start opt-in");relative.IsChecked=false;
            destinations.SelectedItem=destination;Layout(preview);back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(preview);
            Require(session.Snapshot.SlidePartName==sourcePart&&session.NumberValues["PreviewStartScore"]==2&&values.Items.Cast<string>().Contains("PreviewStartScore = 2")
                &&log.Items.Cast<string>().Count(item=>item=="Slide start: "+source.Name+" (Subtract 1: PreviewStartScore from 3 to 2; Set True: PreviewStartDone from False to True)")==1&&session.BooleanValues["PreviewStartDone"]&&Private<ListBox>(preview,"_booleanValues").Items.Cast<string>().Contains("PreviewStartDone = True")
                &&status.Text.Contains("applied 2 stored variable actions",StringComparison.Ordinal),"Back to the slide did not run, show and log its stored slide-start action exactly once");
            toggle.IsChecked=false;destinations.SelectedItem=destination;Layout(preview);back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Layout(preview);
            Require(session.NumberValues["PreviewStartScore"]==2&&log.Items.Cast<string>().Count(item=>item.StartsWith("Slide start:",StringComparison.Ordinal))==1,"Switching the opt-in off did not stop slide-start actions");
            Require(p.PendingChanges==pending&&injectedSlide.SequenceEqual(p.GetPackagePartBytes(sourcePart))&&injectedStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml"))&&p.Variables.Single(v=>v.Name=="PreviewStartScore").Value=="3"&&p.Variables.Single(v=>v.Name=="PreviewStartDone").Value=="false","Slide-start preview changed stored defaults, package bytes or history");
            preview.Close();p.Undo();p.Undo();p.Undo();p.Undo();Call(window,"RefreshProject",sourcePart,null,"",null);Layout(window);
            Require(p.Slides.Count==1&&baseSlide.SequenceEqual(p.GetPackagePartBytes(sourcePart))&&baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml"))&&p.Variables.All(v=>v.Name!="PreviewStartScore"&&v.Name!="PreviewStartDone"),"Slide-start fixture cleanup did not restore exact project source");
        });
        Check("Independent preview routes only explicit accessible mapped object Number actions", () =>
        {
            const string objectId="66666666-6666-4666-8666-666666666661",triggerId="77777777-7777-4777-8777-777777777771";var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseSlide=p.GetPackagePartBytes(part);var baseStory=p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions{Name="PreviewClickScore",Type=StoryVariableType.Number,DefaultValue="3"});var story=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes("story/story.xml")).TrimStart('\uFEFF'));var variableId=(string)story.Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="PreviewClickScore").Attribute("g")!;
            var doc=XDocument.Parse(Encoding.UTF8.GetString(baseSlide).TrimStart('\uFEFF'),LoadOptions.PreserveWhitespace);var root=doc.Root!;var ns=root.Name.Namespace;var shapes=root.Elements().Single(e=>e.Name.LocalName=="shapeLst");
            shapes.Add(new XElement(ns+"roundRect",new XAttribute("g",objectId),new XAttribute("name","Accessible score button"),new XAttribute("zOrder","1"),new XElement(ns+"loc",new XAttribute("l","100"),new XAttribute("t","100"),new XAttribute("r","300"),new XAttribute("b","150")),new XElement(ns+"trigLst",new XElement(ns+"trig",new XAttribute("g",triggerId),new XAttribute("name","Add preview score"),new XAttribute("type","user"),new XElement(ns+"data",new XAttribute("enabled","true"),new XAttribute("event","OnClick"),new XAttribute("action","adjustVar"),new XAttribute("actSubType","next"),new XAttribute("NavigationIntent","Unspecified"),new XAttribute("NavigationState","None"),new XElement(ns+"slide"),new XElement(ns+"scene"),new XElement(ns+"other",new XAttribute("open",""),new XAttribute("email",""),new XAttribute("js",""),new XAttribute("varG",variableId),new XAttribute("op","add"),new XAttribute("varVal1",""),new XAttribute("useVar","false"),new XAttribute("dblVal","1"),new XAttribute("boolVal","True"),new XAttribute("positiveCompletion","true"),new XAttribute("time","PT0S"),new XAttribute("cuePoint","-2147483648"),new XAttribute("useRandom","false"),new XAttribute("randomMin","0"),new XAttribute("randomMax","0"))),new XElement(ns+"condLst")))));
            p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(doc.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",part,null,"",null);var injectedStory=p.GetPackagePartBytes("story/story.xml");var injectedSlide=p.GetPackagePartBytes(part);var pending=p.PendingChanges;
            var preview=new PreviewSessionWindow(p,p.Slides.Single()){Owner=window};preview.Show();Layout(preview);Private<DispatcherTimer>(preview,"_timer").Stop();var actions=Private<StackPanel>(preview,"_objectActions");var action=actions.Children.OfType<Button>().Single();var session=Private<StoryPreviewSession>(preview,"_session");var status=Private<TextBlock>(preview,"_status");var log=Private<ListBox>(preview,"_actionLog");
            Require(action.IsEnabled&&action.IsTabStop&&action.TabIndex==10&&AutomationProperties.GetName(action)=="Activate Accessible score button"&&AutomationProperties.GetHelpText(action).Contains("keyboard Enter",StringComparison.OrdinalIgnoreCase)&&session.NumberValues["PreviewClickScore"]==3,"Mapped object action was unavailable, inaccessible, out of the keyboard sequence or initialized from the wrong Number value");
            Invoke(preview,"ActivateObjectAction",action,(StoryObject)action.Tag,StoryPreviewObjectActivationSource.MousePrimary);Layout(preview);Require(session.NumberValues["PreviewClickScore"]==4&&status.Text.Contains("Applied 1",StringComparison.Ordinal)&&log.Items.Cast<string>().Any(item=>item.StartsWith("Mouse activation:",StringComparison.Ordinal)&&item.Contains("Add 1: PreviewClickScore from 3 to 4",StringComparison.Ordinal)),"Explicit mouse object action did not dispatch/log one transient Number addition");
            action.Focus();var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(action),0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent};action.RaiseEvent(key);Layout(preview);Require(key.Handled&&session.NumberValues["PreviewClickScore"]==5&&log.Items.Cast<string>().Any(item=>item.StartsWith("Keyboard Enter activation:",StringComparison.Ordinal)),"Keyboard Enter did not route through the same guarded action with separate provenance");
            Require(session.Snapshot.PendingEvents==1&&p.PendingChanges==pending&&injectedStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml"))&&injectedSlide.SequenceEqual(p.GetPackagePartBytes(part))&&p.Variables.Single(v=>v.Name=="PreviewClickScore").Value=="3","Preview object actions drained lifecycle events or changed stored defaults/package/history");
            Check("Preview window Tab order follows the visual order, including mapped object actions and transport buttons, and every control fits at the minimum size", () =>
            {
                var sequence = TabSequence(preview);
                var body = (FrameworkElement)((ScrollViewer)preview.Content).Content;
                var seek = Private<Slider>(preview, "_seek"); var values = Private<ListBox>(preview, "_numberValues"); var destinations = Private<ComboBox>(preview, "_destinations"); var play = Private<Button>(preview, "_play");
                int At(DependencyObject target) => sequence.FindIndex(item => ReferenceEquals(item, target) || (item is FrameworkElement element && IsInside(element, target)));
                var describe = string.Join(" > ", sequence.Select(item => item.GetType().Name + (item is FrameworkElement { Name.Length: > 0 } named ? "#" + named.Name : "")));
                Require(At(seek) == 0 && At(values) > At(seek) && At(action) > At(values) && At(log) > At(action) && At(destinations) > At(log) && At(play) > At(destinations),
                    "Preview Tab order does not follow the window top to bottom: " + describe);
                var previous = new Point(double.NegativeInfinity, double.NegativeInfinity);
                foreach (var item in sequence.OfType<FrameworkElement>().Where(item => IsInside(body, item)))
                {
                    var point = item.TranslatePoint(new Point(0, 0), body);
                    Require(point.Y > previous.Y + 2 || (Math.Abs(point.Y - previous.Y) <= 2 && point.X > previous.X), $"Tab moves backward to {item.GetType().Name} at {point}: " + describe);
                    previous = point;
                }
                preview.Width = preview.MinWidth; preview.Height = preview.MinHeight; Layout(preview);
                var viewer = (ScrollViewer)preview.Content; var back = Private<Button>(preview, "_back");
                foreach (var item in Descendants(body).OfType<FrameworkElement>().Where(item => item.IsVisible && item.ActualWidth > 0 && item is System.Windows.Controls.Control or TextBlock))
                {
                    var right = item.TranslatePoint(new Point(item.ActualWidth, 0), body).X;
                    Require(right <= body.ActualWidth + 0.5 && body.ActualWidth <= viewer.ViewportWidth + 0.5, $"{item.GetType().Name} is clipped at the minimum preview size (right edge {right:0.#}, body {body.ActualWidth:0.#}, viewport {viewer.ViewportWidth:0.#})");
                }
                viewer.ScrollToBottom(); Layout(preview);
                var bottom = back.TranslatePoint(new Point(0, back.ActualHeight), viewer).Y;
                Require(viewer.ScrollableHeight > 0 && bottom <= viewer.ViewportHeight + 0.5, $"The transport buttons cannot be scrolled into view at the minimum preview size (bottom {bottom:0.#}, viewport {viewer.ViewportHeight:0.#})");
            });
            preview.Close();p.Undo();p.Undo();Call(window,"RefreshProject",part,null,"",null);Layout(window);Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part))&&baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml"))&&p.Variables.All(v=>v.Name!="PreviewClickScore"),"Preview object-action fixture cleanup did not restore exact project source");
        });
        Check("Independent preview runs stored click actions on an object with states, then its Jump to slide, and says which of its actions it does not run", () =>
        {
            const string objectId="66666666-6666-4666-8666-666666666662";var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseSlide=p.GetPackagePartBytes(part);var baseStory=p.GetPackagePartBytes("story/story.xml");
            var gameboard=p.CreateBlankSlide(p.Scenes.Single(item=>!item.IsQuestionBank),new StoryBlankSlideOptions{Name="Gameboard",LayoutId=p.GetBlankSlideLayouts().First().Id});
            p.CreateVariable(new StoryNewVariableOptions{Name="PreviewStateScore",Type=StoryVariableType.Number,DefaultValue="3"});var story=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes("story/story.xml")).TrimStart('﻿'));var variableId=(string)story.Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="PreviewStateScore").Attribute("g")!;
            var doc=XDocument.Parse(Encoding.UTF8.GetString(baseSlide).TrimStart('﻿'),LoadOptions.PreserveWhitespace);var root=doc.Root!;var ns=root.Name.Namespace;var shapes=root.Elements().Single(e=>e.Name.LocalName=="shapeLst");
            string Reduced(string id,string action,string operand)=>$"<trig g='{id}' name='' type='user'><data enabled='true' event='OnClick' action='{action}' actSubType='next'><slide/><scene/>{operand}</data><condLst/></trig>";
            var add=$"<other open='' email='' js='' varG='{variableId}' op='add' varVal1='' useVar='false' dblVal='1' boolVal='True' positiveCompletion='true' time='PT0S' cuePoint='-2147483648' useRandom='false' randomMin='0' randomMax='0'/>";
            var owner=XElement.Parse($"<roundRect xmlns='{ns.NamespaceName}' g='{objectId}' name='Replay button' zOrder='1' initState='Normal'><loc l='100' t='100' r='300' b='150'/><trigLst>"
                +Reduced("77777777-7777-4777-8777-777777777781","ResetQuizSL","")
                +Reduced("77777777-7777-4777-8777-777777777782","adjustVar",add).Replace("<data ","<data NavigationIntent='Unspecified' NavigationState='None' ")
                +Reduced("77777777-7777-4777-8777-777777777783","jumpToSlide","")
                +"</trigLst><stateLst><state name='Normal'/><state name='Hover'/><state name='Visited'/></stateLst></roundRect>");
            shapes.Add(owner);
            p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(doc.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",part,null,"",null);var injectedSlide=p.GetPackagePartBytes(part);var pending=p.PendingChanges;
            Require(p.GetPreviewObjectClickOwners() is [{ ObjectName:"Replay button", StateCount:3, ActionCount:1, NotRunActions:["ResetQuizSL"], Jump:{ Kind:StoryPreviewClickJumpKind.Next, DestinationSlideName:"Gameboard" } }],"The stateful replay button fixture is not one preview click owner with a Next jump");
            var preview=new PreviewSessionWindow(p,p.Slides.Single(item=>item.PartName==part)){Owner=window};preview.Show();Layout(preview);Private<DispatcherTimer>(preview,"_timer").Stop();
            var action=Private<StackPanel>(preview,"_objectActions").Children.OfType<Button>().Single();var session=Private<StoryPreviewSession>(preview,"_session");var status=Private<TextBlock>(preview,"_status");var log=Private<ListBox>(preview,"_actionLog");
            var help=AutomationProperties.GetHelpText(action);
            Require(action.IsEnabled&&AutomationProperties.GetName(action)=="Activate Replay button"&&help.Contains("state changes",StringComparison.Ordinal)&&help.EndsWith("Then it jumps to Gameboard. Not run in the preview: Reset results.",StringComparison.Ordinal),"The stateful object button is missing or does not say what the preview leaves out: "+help);
            Invoke(preview,"ActivateObjectAction",action,(StoryObject)action.Tag,StoryPreviewObjectActivationSource.MousePrimary);Layout(preview);
            Require(session.NumberValues["PreviewStateScore"]==4&&status.Text.Contains("Applied 1 stored variable action",StringComparison.Ordinal)&&status.Text.EndsWith("Not run in the preview: Reset results. Jumped to Gameboard.",StringComparison.Ordinal)
                &&log.Items.Cast<string>().Count(item=>item=="Mouse activation: Replay button (Add 1: PreviewStateScore from 3 to 4) [states: Replay button Normal to Visited] then Next slide: Gameboard [not run: Reset results]")==1
                &&session.Snapshot.SlidePartName==gameboard.PartName&&Private<StackPanel>(preview,"_objectActions").Children.OfType<Button>().Count()==0,"The stateful click did not apply once, then jump to Gameboard, or report the actions it did not run: "+status.Text);
            Require(p.PendingChanges==pending&&injectedSlide.SequenceEqual(p.GetPackagePartBytes(part))&&p.Variables.Single(v=>v.Name=="PreviewStateScore").Value=="3","The stateful click preview changed the package, history or stored default");
            preview.Close();p.Undo();p.Undo();p.Undo();Call(window,"RefreshProject",part,null,"",null);Layout(window);
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part))&&baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml"))&&p.Variables.All(v=>v.Name!="PreviewStateScore")&&p.Slides.Count==1,"Stateful object-action fixture cleanup did not restore exact project source");
        });
        Check("Independent preview gives each bound Text Entry box a typing field that sets its Text variable when focus leaves, and a click copies it", () =>
        {
            const string objectId="66666666-6666-4666-8666-666666666663";var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseSlide=p.GetPackagePartBytes(part);var baseStory=p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions{Name="PreviewLearnerName",Type=StoryVariableType.Text,DefaultValue="Guest"});p.CreateVariable(new StoryNewVariableOptions{Name="PreviewGreeting",Type=StoryVariableType.Text,DefaultValue=""});var story=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes("story/story.xml")).TrimStart('﻿'));var variableId=(string)story.Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="PreviewLearnerName").Attribute("g")!;var greetingId=(string)story.Descendants().Single(e=>e.Name.LocalName=="var"&&(string?)e.Attribute("name")=="PreviewGreeting").Attribute("g")!;
            var doc=XDocument.Parse(Encoding.UTF8.GetString(baseSlide).TrimStart('﻿'),LoadOptions.PreserveWhitespace);var root=doc.Root!;var ns=root.Name.Namespace;var shapes=root.Elements().Single(e=>e.Name.LocalName=="shapeLst");
            shapes.Add(XElement.Parse($"<textEntry xmlns='{ns.NamespaceName}' g='{objectId}' name='Name entry' zOrder='1' initState='' multi='false' numeric='false' maxLength='12'><loc l='100' t='100' r='300' b='140'/><text>x</text><plain>x</plain><trigLst>"
                +$"<textEntryTrig g='77777777-7777-4777-8777-777777777791' verG='77777777-7777-4777-8777-777777777792' name='{objectId}' type='internalEdit' edit='variablename, keypresskeys' group='none' copiedG='{objectId}'>"
                +"<data enabled='true' event='OnLostFocus' action='adjustVar' actSubType='next' NavigationIntent='Unspecified' NavigationState='None'><keyPress keys='None' case='false'/><slide showNav='false'/><scene/><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst/><dropLst/><intersectLst/><stopIntersectLst/><hoverLst/></shape><clickLst/><sldLayer/><video/><audio/>"
                +$"<other open='' email='' js='' varG='{variableId}' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='' time='PT0S' cuePoint='0'/><interaction/><frame restore='true'/></data><condLst/></textEntryTrig></trigLst></textEntry>"));
            shapes.Add(XElement.Parse($"<roundRect xmlns='{ns.NamespaceName}' g='66666666-6666-4666-8666-666666666664' name='Greet button' zOrder='2'><loc l='100' t='200' r='300' b='240'/><trigLst>"
                +"<trig g='77777777-7777-4777-8777-777777777793' verG='77777777-7777-4777-8777-777777777794' name='' type='user' edit='all' group='none' copiedG='66666666-6666-4666-8666-666666666664'>"
                +"<data enabled='true' event='OnClick' action='adjustVar' actSubType='next'><keyPress keys='None' case='false'/><slide showNav='false'/><scene/><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst/><dropLst/><hoverLst/></shape><clickLst/><sldLayer/><video/><audio/>"
                +$"<other open='' email='' js='' varG='{greetingId}' var1G='{variableId}' op='ass' varVal1='' useVar='true' dblVal='0' boolVal='False' time='PT0S' cuePoint='0'><browserOptions action='new' ctrls='def' wndSz='def'><custWndSz w='800' h='600'/></browserOptions></other><interaction/><frame restore='true'/></data><condLst/></trig></trigLst></roundRect>"));
            p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(doc.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",part,null,"",null);var injectedSlide=p.GetPackagePartBytes(part);var pending=p.PendingChanges;
            Require(p.GetPreviewTextEntryBindings() is [{ ObjectName:"Name entry", VariableName:"PreviewLearnerName", MaxLength:12 }],"The injected Text Entry box is not one preview binding");
            var preview=new PreviewSessionWindow(p,p.Slides.Single()){Owner=window};preview.Show();Layout(preview);Private<DispatcherTimer>(preview,"_timer").Stop();
            var session=Private<StoryPreviewSession>(preview,"_session");var status=Private<TextBlock>(preview,"_status");var log=Private<ListBox>(preview,"_actionLog");var values=Private<ListBox>(preview,"_textValues");
            var box=Private<StackPanel>(preview,"_textEntries").Children.OfType<TextBox>().Single();
            Require(box.IsEnabled&&box.Text=="Guest"&&box.MaxLength==12&&box.TabIndex==100&&AutomationProperties.GetName(box)=="Type into Name entry (sets PreviewLearnerName)"&&AutomationProperties.GetHelpText(box).Contains("When focus leaves this field",StringComparison.Ordinal)
                &&AutomationProperties.GetName(values)=="Transient Text variable values"&&values.Items.Cast<string>().Contains("PreviewLearnerName = \"Guest\""),"The Text Entry field or the Text values list is missing, mislabelled or not initialised from the default");
            box.Text="Ada";Require(session.TextValues["PreviewLearnerName"]=="Guest","Typing alone set the variable before focus left the field");
            Invoke(preview,"CommitTextEntry",box);Layout(preview);
            Require(session.TextValues["PreviewLearnerName"]=="Ada"&&status.Text=="Set PreviewLearnerName to \"Ada\" in transient preview state."
                &&log.Items.Cast<string>().Count(item=>item=="Text entry: Name entry set PreviewLearnerName from \"Guest\" to \"Ada\"")==1&&Private<ListBox>(preview,"_textValues").Items.Cast<string>().Contains("PreviewLearnerName = \"Ada\""),
                "Leaving the Text Entry field did not set the transient value once, log it and show it: "+status.Text);
            Invoke(preview,"CommitTextEntry",box);Require(log.Items.Cast<string>().Count(item=>item.StartsWith("Text entry:",StringComparison.Ordinal))==1,"Leaving the field again without a change logged another entry");
            box.Focus();var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(box),0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent};box.Text="Bo";box.RaiseEvent(key);Layout(preview);
            Require(key.Handled&&session.TextValues["PreviewLearnerName"]=="Bo","Enter in the Text Entry field did not commit it");
            var greet=Private<StackPanel>(preview,"_objectActions").Children.OfType<Button>().Single();Require(AutomationProperties.GetName(greet)=="Activate Greet button"&&session.StoredObjectTextCopyCount==1,"The Text copy button is missing");
            Invoke(preview,"ActivateObjectAction",greet,(StoryObject)greet.Tag,StoryPreviewObjectActivationSource.MousePrimary);Layout(preview);
            Require(session.TextValues["PreviewGreeting"]=="Bo"&&status.Text.StartsWith("Applied 1 stored variable action",StringComparison.Ordinal)
                &&log.Items.Cast<string>().Count(item=>item=="Mouse activation: Greet button (Copy PreviewLearnerName: PreviewGreeting from \"\" to \"Bo\")")==1
                &&Private<ListBox>(preview,"_textValues").Items.Cast<string>().Contains("PreviewGreeting = \"Bo\""),"The click did not copy the typed name once, log it and show it: "+status.Text);
            Require(p.PendingChanges==pending&&injectedSlide.SequenceEqual(p.GetPackagePartBytes(part))&&p.Variables.Single(v=>v.Name=="PreviewLearnerName").Value=="Guest"&&p.Variables.Single(v=>v.Name=="PreviewGreeting").Value=="","The Text Entry preview changed the package, history or stored default");
            preview.Close();p.Undo();p.Undo();p.Undo();Call(window,"RefreshProject",part,null,"",null);Layout(window);
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part))&&baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml"))&&p.Variables.All(v=>v.Name is not ("PreviewLearnerName" or "PreviewGreeting")),"Text Entry fixture cleanup did not restore exact project source");
        });
        Check("Independent preview shows a layer from a stored click (on a button with a stale parent reference), lists it, enables its buttons, blocks the base while it blocks, and hides it again", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseSlide=p.GetPackagePartBytes(part);
            var layer=p.CreateLayer(slide,new StoryNewLayerOptions{Name="Details",PreventBackgroundInteraction=true,HideOtherLayers=true});
            var doc=XDocument.Parse(Encoding.UTF8.GetString(p.GetPackagePartBytes(part)).TrimStart('﻿'),LoadOptions.PreserveWhitespace);var root=doc.Root!;var ns=root.Name.Namespace;
            string Action(string id,string action,string subtype,string target)=>$"<trig g='{id}' verG='{id.Replace("-8888-","-9999-")}' name='' type='user' edit='all' group='none' copiedG='{id}'><data enabled='true' event='OnClick' action='{action}' actSubType='{subtype}'><keyPress keys='None' case='false'/><slide showNav='false'/><scene/><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst/><dropLst/><hoverLst/></shape><clickLst/><sldLayer{target}/><video/><audio/><other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0'/><interaction/><frame restore='true'/></data><condLst/></trig>";
            root.Elements().Single(e=>e.Name.LocalName=="shapeLst").Add(XElement.Parse($"<roundRect xmlns='{ns.NamespaceName}' g='66666666-6666-4666-8666-666666666671' name='Show details' zOrder='1' parentG='dede0000-dede-4ded-8ded-dededede0009'><loc l='100' t='100' r='300' b='140'/><trigLst>{Action("77777777-7777-4777-8888-777777777701","showSubSlide","next",$" showG='{layer.Id}'")}</trigLst></roundRect>"));
            var layerElement=root.Descendants().Single(e=>e.Name.LocalName=="sldLayer"&&(string?)e.Attribute("g")==layer.Id);
            layerElement.Elements().Single(e=>e.Name.LocalName=="shapeLst").Add(XElement.Parse($"<roundRect xmlns='{ns.NamespaceName}' g='66666666-6666-4666-8666-666666666672' name='Close' zOrder='0'><loc l='100' t='200' r='300' b='240'/><trigLst>{Action("77777777-7777-4777-8888-777777777702","hideSubSlide","me","")}</trigLst></roundRect>"));
            p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(doc.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",part,null,"",null);var injected=p.GetPackagePartBytes(part);var pending=p.PendingChanges;
            Require(p.GetPreviewLayers() is [{ LayerName:"Details", BlocksBase:true, HidesOtherLayers:true }]&&p.GetPreviewObjectClickOwners().Count==2,"The created layer or its two click owners were not discovered: "+p.GetPreviewObjectClickOwners().Count);
            var preview=new PreviewSessionWindow(p,p.Slides.Single()){Owner=window};preview.Show();Layout(preview);Private<DispatcherTimer>(preview,"_timer").Stop();
            var buttons=Private<StackPanel>(preview,"_objectActions").Children.OfType<Button>().ToArray();var status=Private<TextBlock>(preview,"_status");var log=Private<ListBox>(preview,"_actionLog");var layers=Private<ListBox>(preview,"_visibleLayers");
            var show=buttons.Single(button=>(string)button.Content=="Show details");var close=buttons.Single(button=>(string)button.Content=="Close (layer Details)");
            Require(show.IsEnabled&&!close.IsEnabled&&AutomationProperties.GetHelpText(show).EndsWith("It shows layer Details.",StringComparison.Ordinal)&&AutomationProperties.GetName(layers)=="Visible slide layers"
                &&layers.Items.Cast<string>().SequenceEqual(new[]{"No visible layer"}),"Before the click the layer button was enabled, the Show help text was missing or the layer list was wrong");
            Invoke(preview,"ActivateObjectAction",show,(StoryObject)show.Tag,StoryPreviewObjectActivationSource.MousePrimary);Layout(preview);
            Require(!show.IsEnabled&&close.IsEnabled&&layers.Items.Cast<string>().SequenceEqual(new[]{"Details (blocks the base slide)"})&&status.Text.EndsWith("Showed layer Details.",StringComparison.Ordinal)
                &&log.Items.Cast<string>().Count(item=>item=="Mouse activation: Show details then showed layer Details")==1,"Showing the layer did not list it, enable its button, block the base and log once: "+status.Text);
            Invoke(preview,"ActivateObjectAction",close,(StoryObject)close.Tag,StoryPreviewObjectActivationSource.KeyboardEnter);Layout(preview);
            Require(show.IsEnabled&&!close.IsEnabled&&layers.Items.Cast<string>().SequenceEqual(new[]{"No visible layer"})&&log.Items.Cast<string>().Count(item=>item=="Keyboard Enter activation: Close then hid layer Details")==1,
                "The layer's Close button did not hide the layer and restore the base");
            Require(p.PendingChanges==pending&&injected.SequenceEqual(p.GetPackagePartBytes(part)),"The layer preview changed the package or history");
            preview.Close();p.Undo();p.Undo();Call(window,"RefreshProject",part,null,"",null);Layout(window);
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part))&&p.Slides.Single().Layers.Count==0,"Layer fixture cleanup did not restore exact project source");
        });
        Check("Independent preview shows a quiz feedback layer when a result is chosen or an answer is graded, then its Continue button hides it", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseSlide=p.GetPackagePartBytes(part);
            var doc=XDocument.Parse(Encoding.UTF8.GetString(baseSlide).TrimStart('﻿'),LoadOptions.PreserveWhitespace);var root=doc.Root!;var ns=root.Name.Namespace;
            const string layerId="abab0000-abab-4bab-8bab-abababab0341";
            var hide="<trig g='77777777-7777-4777-8888-777777777741' verG='77777777-7777-4777-9999-777777777741' name='' type='user' edit='all' group='none' copiedG='77777777-7777-4777-8888-777777777741'><data enabled='true' event='OnClick' action='hideSubSlide' actSubType='me'><keyPress keys='None' case='false'/><slide showNav='false'/><scene/><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst/><dropLst/><hoverLst/></shape><clickLst/><sldLayer/><video/><audio/><other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0'/><interaction/><frame restore='true'/></data><condLst/></trig>";
            var layer=XElement.Parse($"<feedBackLayer xmlns='{ns.NamespaceName}' g='{layerId}' name='' defaultName='Correct' modal='true' pause='true' stop='true'><shapeLst><feedBackBtn g='66666666-6666-4666-8666-666666666681' name='Continue' zOrder='0'><loc l='100' t='200' r='300' b='240'/><trigLst>{hide}</trigLst></feedBackBtn></shapeLst></feedBackLayer>");
            var list=root.Elements().SingleOrDefault(e=>e.Name.LocalName=="sldLayerLst");
            if(list==null){list=new XElement(ns+"sldLayerLst");root.Elements().Single(e=>e.Name.LocalName=="shapeLst").AddAfterSelf(list);}
            list.Add(layer);
            // A two-choice question whose correct answer shows this Correct layer (round 33).
            const string question="66666666-6666-4666-8666-666666666690";
            var shapes=root.Elements().Single(e=>e.Name.LocalName=="shapeLst");
            shapes.Add(XElement.Parse($"<multiChoiceIntr xmlns='{ns.NamespaceName}' g='{question}' name='Capital question' zOrder='5'><loc l='400' t='300' r='800' b='500'/><childLst><g>66666666-6666-4666-8666-666666666691</g><g>66666666-6666-4666-8666-666666666692</g></childLst><intrProps feedbk='intr' corPts='10' incPts='0' corFbG='{layerId}' incFbG='00000000-0000-0000-0000-000000000000' attempts='one'/></multiChoiceIntr>"));
            foreach(var (id,label,correct) in new[]{("66666666-6666-4666-8666-666666666691","Paris","true"),("66666666-6666-4666-8666-666666666692","Lyon","false")})
                shapes.Add(XElement.Parse($"<radio xmlns='{ns.NamespaceName}' g='{id}' name='Radio Button' zOrder='6' parentG='{question}'><loc l='410' t='310' r='600' b='340'/><text>{label}</text><plain>{label}</plain><scoreData correct='{correct}' pts='0' feedBkG='00000000-0000-0000-0000-000000000000' showFeedBk='false'/></radio>"));
            p.ApplyPackageChanges(new Dictionary<string,byte[]>{{part,new UTF8Encoding(false,true).GetBytes(doc.ToString(SaveOptions.DisableFormatting))}},new Dictionary<string,byte[]>(),[]);Call(window,"RefreshProject",part,null,"",null);var injected=p.GetPackagePartBytes(part);var pending=p.PendingChanges;
            Require(p.GetPreviewLayers() is [{ LayerName:"Correct", IsQuizFeedback:true }],"The injected feedback layer was not discovered");
            var preview=new PreviewSessionWindow(p,p.Slides.Single()){Owner=window};preview.Show();Layout(preview);Private<DispatcherTimer>(preview,"_timer").Stop();
            var quizButtons=Private<StackPanel>(preview,"_quizFeedback").Children.OfType<Button>().ToArray();var quiz=quizButtons.Single(button=>(string)button.Content=="Show feedback: Correct");
            var paris=quizButtons.Single(button=>(string)button.Content=="Answer: Paris");var lyon=quizButtons.Single(button=>(string)button.Content=="Answer: Lyon");var cont=Private<StackPanel>(preview,"_objectActions").Children.OfType<Button>().Single();
            var status=Private<TextBlock>(preview,"_status");var log=Private<ListBox>(preview,"_actionLog");var layers=Private<ListBox>(preview,"_visibleLayers");
            Require((string)quiz.Content=="Show feedback: Correct"&&quiz.IsEnabled&&AutomationProperties.GetHelpText(quiz).Contains("does not grade answers",StringComparison.Ordinal)
                &&(string)cont.Content=="Continue (layer Correct)"&&!cont.IsEnabled,"Before a result was chosen the feedback button was missing or mislabelled, or Continue was enabled");
            Invoke(preview,"ShowQuizFeedback",quiz);Layout(preview);
            Require(!quiz.IsEnabled&&cont.IsEnabled&&layers.Items.Cast<string>().SequenceEqual(new[]{"Correct (blocks the base slide)"})&&status.Text.Contains("nothing was graded",StringComparison.Ordinal)
                &&log.Items.Cast<string>().Count(item=>item=="Quiz feedback: showed layer Correct")==1,"Choosing Correct did not show the feedback layer, enable Continue and log once: "+status.Text);
            Invoke(preview,"ActivateObjectAction",cont,(StoryObject)cont.Tag,StoryPreviewObjectActivationSource.MousePrimary);Layout(preview);
            Require(quiz.IsEnabled&&!cont.IsEnabled&&layers.Items.Cast<string>().SequenceEqual(new[]{"No visible layer"})&&log.Items.Cast<string>().Count(item=>item=="Mouse activation: Continue then hid layer Correct")==1,
                "Continue did not hide the feedback layer");
            Invoke(preview,"SubmitAnswer",lyon);Layout(preview);
            Require(paris.IsEnabled&&layers.Items.Cast<string>().SequenceEqual(new[]{"No visible layer"})&&log.Items.Cast<string>().Count(item=>item=="Answer: Lyon graded incorrect")==1,"A wrong answer without an Incorrect layer showed a layer or was not logged");
            Invoke(preview,"SubmitAnswer",paris);Layout(preview);
            Require(!paris.IsEnabled&&cont.IsEnabled&&status.Text=="Graded Paris as correct; showed feedback Correct."&&log.Items.Cast<string>().Count(item=>item=="Answer: Paris graded correct then showed layer Correct")==1,
                "The right answer did not show the Correct layer: "+status.Text);
            Require(p.PendingChanges==pending&&injected.SequenceEqual(p.GetPackagePartBytes(part)),"The quiz feedback preview changed the package or history");
            preview.Close();p.Undo();Call(window,"RefreshProject",part,null,"",null);Layout(window);
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)),"Quiz feedback fixture cleanup did not restore exact project source");
        });
        Check("The preview's by-hand panel sets a tracked variable and shows or hides a layer of the current slide through named controls, logs each change and leaves the project unchanged (round 84)", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var part = slide.PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            PreviewSessionWindow? preview = null;
            try
            {
                p.CreateVariable(new StoryNewVariableOptions { Name = "HandRoll", Type = StoryVariableType.Number, DefaultValue = "0" });
                var layer = p.CreateLayer(p.Slides.Single(), new StoryNewLayerOptions { Name = "Die face" });
                p.CreateSlideStartNumberAction(p.Slides.Single(), "HandRoll", StoryNumberOperation.Add, 1, layer.Id);
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
                var bytes = p.GetPackagePartBytes(part); var story = p.GetPackagePartBytes("story/story.xml"); var pending = p.PendingChanges;
                preview = new PreviewSessionWindow(p, p.Slides.Single()) { Owner = window }; preview.Show(); Layout(preview); Private<DispatcherTimer>(preview, "_timer").Stop();
                var variable = Private<ComboBox>(preview, "_manualVariable"); var value = Private<TextBox>(preview, "_manualValue"); var set = Private<Button>(preview, "_manualSet");
                var layers = Private<ComboBox>(preview, "_manualLayer"); var show = Private<Button>(preview, "_manualShow"); var hide = Private<Button>(preview, "_manualHide");
                var status = Private<TextBlock>(preview, "_status"); var log = Private<ListBox>(preview, "_actionLog"); var visible = Private<ListBox>(preview, "_visibleLayers"); var numbers = Private<ListBox>(preview, "_numberValues");
                Require(AutomationProperties.GetName(variable) == "Variable to set by hand" && AutomationProperties.GetName(value) == "Value to set by hand" && AutomationProperties.GetName(set) == "Set the variable by hand"
                    && AutomationProperties.GetName(layers) == "Layer to show or hide by hand" && AutomationProperties.GetName(show) == "Show the layer by hand" && AutomationProperties.GetName(hide) == "Hide the layer by hand"
                    && AutomationProperties.GetHelpText(show).Contains("end actions then run", StringComparison.Ordinal),
                    "A by-hand control lost its accessible name or help");
                Require(variable.Items.Cast<ComboBoxItem>().Any(item => (string)item.Content == "HandRoll (Number)") && layers.Items.Cast<ComboBoxItem>().Select(item => (string)item.Content).SequenceEqual(new[] { "Die face" })
                    && set.IsEnabled && show.IsEnabled && !hide.IsEnabled, "The by-hand lists did not offer the variable and the slide's layer, or Hide was enabled with no layer visible");
                variable.SelectedItem = variable.Items.Cast<ComboBoxItem>().Single(item => (string)item.Content == "HandRoll (Number)"); value.Text = "four"; Invoke(preview, "SetVariableByHand"); Layout(preview);
                Require(status.Text == "Not set: HandRoll is a Number variable; type a number such as 4 or -2.5." && numbers.Items.Cast<string>().Contains("HandRoll = 0"), "A bad Number was taken or not explained: " + status.Text);
                value.Text = "4"; Invoke(preview, "SetVariableByHand"); Layout(preview);
                Require(numbers.Items.Cast<string>().Contains("HandRoll = 4") && log.Items.Cast<string>().Count(item => item == "By hand: set HandRoll from 0 to 4") == 1, "Set value did not set and log the Number");
                Invoke(preview, "ShowLayerByHand"); Layout(preview);
                Require(visible.Items.Cast<string>().SequenceEqual(new[] { "Die face" }) && hide.IsEnabled && numbers.Items.Cast<string>().Contains("HandRoll = 5")
                    && log.Items.Cast<string>().Count(item => item == "By hand: showed layer Die face [Add 1: HandRoll from 4 to 5]") == 1, "Show layer did not show the layer, run its start action and log it once: " + string.Join(" | ", visible.Items.Cast<string>().Concat(numbers.Items.Cast<string>()).Concat(log.Items.Cast<string>())));
                Invoke(preview, "HideLayerByHand"); Layout(preview);
                Require(visible.Items.Cast<string>().SequenceEqual(new[] { "No visible layer" }) && !hide.IsEnabled && log.Items.Cast<string>().Count(item => item == "By hand: hid layer Die face") == 1, "Hide layer did not hide and log the layer");
                Require(p.PendingChanges == pending && bytes.SequenceEqual(p.GetPackagePartBytes(part)) && story.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "The by-hand controls changed the project");
            }
            finally
            {
                preview?.Close();
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "By-hand preview fixture cleanup did not restore the exact project source");
        });
        Check("The preview window offers Play again when paused past the base end while a layer still plays, and not once the layer has ended (round 90)", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var part = slide.PartName; var baseSlide = p.GetPackagePartBytes(part); var baseStory = p.GetPackagePartBytes("story/story.xml");
            PreviewSessionWindow? preview = null;
            try
            {
                p.CreateLayer(p.Slides.Single(), new StoryNewLayerOptions { Name = "Long", DurationMilliseconds = 3000 });
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
                preview = new PreviewSessionWindow(p, p.Slides.Single()) { Owner = window }; preview.Show(); Layout(preview); Private<DispatcherTimer>(preview, "_timer").Stop();
                var session = Private<StoryPreviewSession>(preview, "_session"); var play = Private<Button>(preview, "_play"); var pause = Private<Button>(preview, "_pause");
                var layers = Private<ComboBox>(preview, "_manualLayer"); var time = Private<TextBlock>(preview, "_time"); var end = session.Snapshot.DurationMilliseconds;
                session.Seek(end - 1000); layers.SelectedItem = layers.Items.Cast<ComboBoxItem>().Single(item => (string)item.Content == "Long");
                Invoke(preview, "ShowLayerByHand"); play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Invoke(preview, "AdvancePreview", 1500.0);
                pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(preview);
                Require(play.IsEnabled && !pause.IsEnabled && session.Snapshot.ElapsedMilliseconds == end + 500 && time.Text.Contains("(a layer is still playing)", StringComparison.Ordinal),
                    "Play was not offered while paused past the base end with the layer still playing: " + time.Text);
                play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(preview);
                Require(!play.IsEnabled && pause.IsEnabled, "Play stayed offered after it was pressed");
                Invoke(preview, "AdvancePreview", 5000.0); Layout(preview);
                Require(!play.IsEnabled && session.Snapshot.ElapsedMilliseconds == end + 2000, "Play was offered after the layer's timeline ended");
            }
            finally
            {
                preview?.Close();
                while (p.CanUndo && !(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")))) p.Undo();
                Call(window, "RefreshProject", part, null, "", null); Layout(window);
            }
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part)) && baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")), "Resume preview fixture cleanup did not restore the exact project source");
        });
        Check("The preview window words a click jump's conditions on variables and object states, joined by AND or OR, and a jump without conditions is not conditional (round 85)", () =>
        {
            var jump = new StoryPreviewObjectClickJump("part", "owner", StoryPreviewClickJumpKind.Slide, "destination", "Question A2", "trigger", 0,
                [new StoryPreviewNumberConditionTerm("Score", StoryNumberComparison.GreaterOrEqual, 9), new StoryPreviewNumberConditionTerm("Done", StoryNumberComparison.Equal, 0, true)],
                [new StoryPreviewStateConditionTerm("cell", "Cell A", "Hit")], AnyOf: true);
            static string Phrase(StoryPreviewObjectClickJump item) => (string)typeof(PreviewSessionWindow)
                .GetMethod("ConditionPhrase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [item])!;
            var phrase = Phrase(jump);
            Require(phrase == "Score is greater than or equal to 9 or Done is True or Cell A is Hit" && jump.IsConditional, "The OR conditions were worded as: " + phrase);
            var cells = jump with { Conditions = null, AnyOf = false, StateConditions = [new("a", "Cell A", "Normal"), new("b", "Cell B", "Miss")] };
            Require(Phrase(cells) == "Cell A is Normal and Cell B is Miss" && !(jump with { Conditions = null, StateConditions = null }).IsConditional,
                "The AND state conditions were worded as: " + Phrase(cells));
        });
        Check("The preview log words a slide's start jump: taken, stayed with its conditions, stopped in a loop, and silent when unconditional and not taken (round 88)", () =>
        {
            var jump = new StoryPreviewSlideStartJump("part", StoryPreviewClickJumpKind.Next, "destination", "Congratulations!", "trigger", 3,
                [new StoryPreviewNumberConditionTerm("PiecePosition", StoryNumberComparison.GreaterOrEqual, 44)], null, false);
            var result = new StoryPreviewSlideStartResult(1, "part", "Board", [], null, [], StartJump: jump);
            static string Phrase(StoryPreviewSlideStartResult item) => (string)typeof(PreviewSessionWindow)
                .GetMethod("StartJumpPhrase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [item])!;
            Require(Phrase(result with { StartJumpTaken = true }) == " then Next slide: Congratulations!", "A taken start jump was worded as: " + Phrase(result with { StartJumpTaken = true }));
            Require(Phrase(result) == " (stayed: Next slide: Congratulations! runs only when PiecePosition is greater than or equal to 44)", "A start jump that stayed was worded as: " + Phrase(result));
            var loop = result with { StartJump = jump with { Kind = StoryPreviewClickJumpKind.Slide, Conditions = null }, StartJumpNote = "stopped after 16 slide-start jumps in a row" };
            Require(Phrase(loop) == " (Jump to Congratulations! stopped after 16 slide-start jumps in a row)", "A stopped start jump was worded as: " + Phrase(loop));
            Require(Phrase(loop with { StartJumpNote = null }) == "" && Phrase(result with { StartJump = null }) == "", "An unconditional start jump that was not taken, or no start jump, added words");
        });
        Check("The preview log words what the player Next and Previous buttons did: the slide's jump, or why it stayed (rounds 92 and 93)", () =>
        {
            static string Phrase(StoryPreviewPlayerButtonResult item) => (string)typeof(PreviewSessionWindow)
                .GetMethod("PlayerButtonPhrase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [item])!;
            var jump = new StoryPreviewPlayerButtonJump(StoryPreviewPlayerButton.Next, "part", StoryPreviewClickJumpKind.Next, "destination", "Shyness", "trigger", 0);
            var taken = new StoryPreviewPlayerButtonResult("part", "Slide 6", jump, true);
            Require(Phrase(taken) == "Next button on Slide 6: Next slide: Shyness", "A taken Next was worded as: " + Phrase(taken));
            var stayed = new StoryPreviewPlayerButtonResult("part", "Slide 6", jump with { Conditions = [new StoryPreviewNumberConditionTerm("Score", StoryNumberComparison.GreaterOrEqual, 5)] }, false);
            Require(Phrase(stayed) == "Next button on Slide 6: stayed (Next slide: Shyness runs only when Score is greater than or equal to 5)", "A Next that stayed was worded as: " + Phrase(stayed));
            // Round 93: the Previous button.
            var back = new StoryPreviewPlayerButtonResult("part", "Slide 6", jump with { Button = StoryPreviewPlayerButton.Previous, Kind = StoryPreviewClickJumpKind.Previous, DestinationSlideName = "Slide 5" }, true);
            Require(Phrase(back) == "Previous button on Slide 6: Previous slide: Slide 5", "A taken Previous was worded as: " + Phrase(back));
        });
        Check("The preview words a graded answer that went on to the next slide for want of a feedback layer, and keeps the other wordings (round 98)", () =>
        {
            static (string Status, string Log) Text(StoryPreviewGrade grade) => ((string, string))typeof(PreviewSessionWindow)
                .GetMethod("GradeText", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [grade])!;
            var advanced = Text(new StoryPreviewGrade("q", "c", "6", true, null, ["Add 1: NumberCorrect from 0 to 1"], AdvancedToSlideName: "6 x 1 = ?"));
            Require(advanced == ("Graded 6 as correct; with no feedback layer for this result, went on to 6 x 1 = ?.", "Answer: 6 graded correct [Add 1: NumberCorrect from 0 to 1] then went on to 6 x 1 = ?"),
                "An answer that went on was worded as: " + advanced);
            var plain = Text(new StoryPreviewGrade("q", "c", "Lyon", false, null));
            Require(plain == ("Graded Lyon as incorrect (the question has no feedback layer for this result).", "Answer: Lyon graded incorrect"), "An answer that stayed was worded as: " + plain);
        });
        Check("Diagnostics, Prior session and Recovery work before their app-data folders exist (round 99)", () =>
        {
            var missing = Path.Combine(temporary, "round99-fresh", "StoryCanvas"); var sessionRoot = Path.Combine(missing, "Session"); var recoveryRoot = Path.Combine(missing, "Recovery");
            Require(!Directory.Exists(missing), "The fresh app-data folder already exists");
            var messages = new List<(string Title, string Message)>(); var dialogCalls = 0;
            Set(window, "_getSessionRoot", new Func<string>(() => sessionRoot)); Set(window, "_getRecoveryRoot", new Func<string>(() => recoveryRoot));
            Set(window, "_showRecoveryMessage", new Action<string, string, MessageBoxImage>((title, message, image) => messages.Add((title, message))));
            Click("PriorSessionButton"); Wait(() => !Field<bool>(window, "_busy") && messages.Count == 1);
            Click("RecoveryButton"); Wait(() => !Field<bool>(window, "_busy") && messages.Count == 2);
            Require(messages[0] == ("Prior session review", "No prior-session marker is available for review."), "Prior session without a Session folder said: " + messages[0]);
            Require(messages[1].Title == "Recoverable copies" && messages[1].Message.Contains("No recoverable copies are available yet", StringComparison.Ordinal) && messages[1].Message.Contains("Recovery snapshots", StringComparison.Ordinal), "Recovery without a Recovery folder said: " + messages[1]);
            typeof(MainWindow).GetField("_createDiagnosticsReport", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, null);
            Set(window, "_showDiagnosticsDialog", new Func<DiagnosticsDialog, bool?>(dialog => { dialogCalls++; Require(dialog.ReportText.Text.Contains("Candidates: 0", StringComparison.Ordinal) && dialog.ReportText.Text.Contains("None recorded.", StringComparison.Ordinal), "Diagnostics without app-data folders lost its empty recovery/session evidence"); return false; }));
            Click("DiagnosticsButton"); Wait(() => !Field<bool>(window, "_busy") && dialogCalls == 1);
            Require(!Directory.Exists(missing), "Reviewing created app-data folders");
        });
        Check("An owned dialog opens with focus on its first control unless it chose one itself (round 99)", () =>
        {
            static Window Dialog(Window owner, out TextBox first, out TextBox second)
            {
                first = new TextBox(); second = new TextBox();
                var panel = new StackPanel(); panel.Children.Add(new TextBlock { Text = "Label" }); panel.Children.Add(first); panel.Children.Add(second);
                return new Window { Owner = owner, Width = 300, Height = 200, Content = panel, ShowActivated = false };
            }
            var plain = Dialog(window, out var plainFirst, out _); plain.Show(); Layout(plain);
            Require(ReferenceEquals(FocusManager.GetFocusedElement(plain), plainFirst), "A dialog left focus on " + (FocusManager.GetFocusedElement(plain)?.GetType().Name ?? "the window"));
            plain.Close();
            var chosen = Dialog(window, out _, out var chosenSecond); chosen.Loaded += (_, _) => chosenSecond.Focus(); chosen.Show(); Layout(chosen);
            Require(ReferenceEquals(FocusManager.GetFocusedElement(chosen), chosenSecond), "A dialog's own first-focus choice was overridden by " + (FocusManager.GetFocusedElement(chosen)?.GetType().Name ?? "nothing"));
            chosen.Close();
        });
        Check("The preview log words an Else branch that ran, on a player button and on a slide's start jump (round 97)", () =>
        {
            static string Button(StoryPreviewPlayerButtonResult item) => (string)typeof(PreviewSessionWindow)
                .GetMethod("PlayerButtonPhrase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [item])!;
            static string Start(StoryPreviewSlideStartResult item) => (string)typeof(PreviewSessionWindow)
                .GetMethod("StartJumpPhrase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [item])!;
            var otherwise = new StoryPreviewElseJump("else", StoryPreviewClickJumpKind.Slide, "summary", "Summary");
            var condition = new[] { new StoryPreviewNumberConditionTerm("Score", StoryNumberComparison.GreaterOrEqual, 5) };
            var jump = new StoryPreviewPlayerButtonJump(StoryPreviewPlayerButton.Next, "part", StoryPreviewClickJumpKind.Next, "destination", "Shyness", "trigger", 0, condition, Else: otherwise);
            var pressed = Button(new StoryPreviewPlayerButtonResult("part", "Slide 6", jump, false, true));
            Require(pressed == "Next button on Slide 6: Else, Jump to Summary (Next slide: Shyness runs only when Score is greater than or equal to 5)", "A Next whose Else ran was worded as: " + pressed);
            var start = new StoryPreviewSlideStartJump("part", StoryPreviewClickJumpKind.Next, "destination", "Congratulations!", "trigger", 3, condition, null, false, otherwise);
            var started = Start(new StoryPreviewSlideStartResult(1, "part", "Board", [], null, [], StartJump: start, ElseTaken: true));
            Require(started == " then, as Score is greater than or equal to 5 did not hold, Else Jump to Summary", "A start jump whose Else ran was worded as: " + started);
        });
        Check("The preview log words the layers a slide's start Show layer actions showed, with the layers they hid, and nothing when none showed (round 91)", () =>
        {
            static string Phrase(StoryPreviewSlideStartResult item) => (string)typeof(PreviewSessionWindow)
                .GetMethod("StartLayersPhrase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [item])!;
            var result = new StoryPreviewSlideStartResult(1, "part", "6 x 1 = ?", [], null, [], LayerChanges: [new StoryPreviewLayerChange(1, "one", "one right", true, [], []),
                new StoryPreviewLayerChange(2, "two", "two right", true, ["one right", "zero right"], [])]);
            Require(Phrase(result) == " then showed layer one right then showed layer two right (hid one right, zero right)", "Two start shows were worded as: " + Phrase(result));
            Require(Phrase(result with { LayerChanges = [] }) == "" && Phrase(result with { LayerChanges = null }) == "", "No start show added words");
        });
        Check("The preview log words what a slide's \"when variable changes\" Change state actions did, at most three state changes shown (round 89)", () =>
        {
            static string Phrase(StoryPreviewVariableChangeResult item) => (string)typeof(PreviewSessionWindow)
                .GetMethod("VariableChangePhrase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [item])!;
            var one = new StoryPreviewVariableChangeResult("part", "Board", ["PiecePosition"], [new StoryPreviewStateChange("piece", "Picture", "3", "5", false)]);
            Require(Phrase(one) == "When PiecePosition changed: Picture 3 to 5", "One change was worded as: " + Phrase(one));
            var many = one with { VariableNames = ["Score", "Completed"], StateChanges = Enumerable.Range(1, 5).Select(n => new StoryPreviewStateChange("c" + n, "Cell " + n, "Normal", "Hit", false)).ToArray() };
            Require(Phrase(many) == "When Score, Completed changed: Cell 1 Normal to Hit; Cell 2 Normal to Hit; Cell 3 Normal to Hit; and 2 more",
                "Five changes were worded as: " + Phrase(many));
        });
        Check("Add click action adds an accessible Number Adjust variable click trigger to the selected object, which the preview runs, with one Undo", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var baseSlide=p.GetPackagePartBytes(part);var baseStory=p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions{Name="ClickScore",Type=StoryVariableType.Number,DefaultValue="3"});p.CreateVariable(new StoryNewVariableOptions{Name="ClickDone",Type=StoryVariableType.TrueFalse,DefaultValue="false"});
            p.CreateVariable(new StoryNewVariableOptions{Name="ClickName",Type=StoryVariableType.Text,DefaultValue=""});p.CreateVariable(new StoryNewVariableOptions{Name="ClickTyped",Type=StoryVariableType.Text,DefaultValue="typed"});
            var created=p.CreateObject(p.Slides.Single(),new StoryObjectCreationOptions{Type=StoryNewObjectType.Rectangle,Name="Score tile",Text="Score",X=60,Y=60,Width=160,Height=60});
            Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            var button=Control<Button>(window,"AddClickActionButton");
            Require(button.IsEnabled&&AutomationProperties.GetName(button)=="Add a Number click action to the selected object","Add click action was not enabled for the selected rectangle or lost its name");
            Set(window,"_showObjectNumberActionDialog",new Func<ObjectNumberActionDialog,bool?>(dialog=>{
                Require(dialog.VariableInput.Items.Cast<string>().Contains("ClickScore")&&AutomationProperties.GetName(dialog.VariableInput)=="Number variable to adjust"
                    &&AutomationProperties.GetName(dialog.LiteralInput)=="Value for the click action"&&dialog.OperationInput.Items.Count==3,"The click action dialog lost its variables, operations or accessible names");
                dialog.VariableInput.SelectedItem="ClickScore";dialog.LiteralInput.Text="nope";Require(!dialog.TryAccept()&&dialog.ValidationText.Text.Contains("finite",StringComparison.Ordinal),"A non-number value was accepted");
                dialog.OperationInput.SelectedItem=NumberOperationChoice.All.Single(item=>item.Operation==StoryNumberOperation.Assign);dialog.LiteralInput.Text="4";return dialog.TryAccept();}));
            Click("AddClickActionButton");Layout(window);
            Require(p.GetPreviewObjectNumberAddCandidates() is [{ ObjectName:"Score tile", Operation:StoryNumberOperation.Assign, Literal:4, VariableName:"ClickScore" }]&&p.CanUndo
                &&Control<TextBlock>(window,"StatusText").Text.Contains("Added click action on Score tile: Set 4 as ClickScore",StringComparison.Ordinal),"The click action was not written as the preview's candidate or the status was wrong");
            var actionsCombo=Control<ComboBox>(window,"ClickActionCombo");
            Require(actionsCombo.Items.Cast<StoryObjectNumberActionItem>().Select(item=>item.Display).SequenceEqual(new[]{"Set ClickScore to 4"})&&Control<Button>(window,"DeleteClickActionButton").IsEnabled,"The click action was not listed for deletion");
            Click("DeleteClickActionButton");Layout(window);
            Require(p.GetPreviewObjectNumberAddCandidates().Count==0&&actionsCombo.Items.Count==0&&!Control<Button>(window,"DeleteClickActionButton").IsEnabled,"Delete click action did not remove it from the slide and the list");
            p.Undo();Require(p.GetPreviewObjectNumberAddCandidates().Count==1,"Undo did not restore the deleted click action");
            Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            Set(window,"_showObjectNumberActionDialog",new Func<ObjectNumberActionDialog,bool?>(dialog=>{
                Require(dialog.Title=="Edit click action"&&(string?)dialog.VariableInput.SelectedItem=="ClickScore"&&dialog.LiteralInput.Text=="4"&&((NumberOperationChoice)dialog.OperationInput.SelectedItem).Operation==StoryNumberOperation.Assign,"The edit dialog was not prefilled with the selected action");
                dialog.OperationInput.SelectedItem=NumberOperationChoice.All.Single(item=>item.Operation==StoryNumberOperation.Add);dialog.LiteralInput.Text="3";return dialog.TryAccept();}));
            Click("EditClickActionButton");Layout(window);
            Require(p.GetPreviewObjectNumberAddCandidates() is [{ Operation:StoryNumberOperation.Add, Literal:3 }]&&Control<ComboBox>(window,"ClickActionCombo").Items.Cast<StoryObjectNumberActionItem>().Single().Display=="Add 3 to ClickScore"
                &&Control<TextBlock>(window,"StatusText").Text.Contains("Set ClickScore to 4 is now Add 3 to ClickScore",StringComparison.Ordinal),"Edit click action did not change the action in place");
            p.Undo();Require(p.GetPreviewObjectNumberAddCandidates() is [{ Operation:StoryNumberOperation.Assign, Literal:4 }],"Undo did not restore the edited click action");
            Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            Require(Control<Button>(window,"AddBooleanClickActionButton").IsEnabled,"Add True/False click action was not enabled");
            Set(window,"_showObjectBooleanActionDialog",new Func<ObjectBooleanActionDialog,bool?>(dialog=>{
                Require(dialog.VariableInput.Items.Cast<string>().SequenceEqual(new[]{"ClickDone"})&&AutomationProperties.GetName(dialog.VariableInput)=="True/False variable to set"&&AutomationProperties.GetName(dialog.ValueInput)=="Value to set","The True/False dialog lost its variables or names");
                dialog.ValueInput.SelectedItem="False";return dialog.TryAccept();}));
            Click("AddBooleanClickActionButton");Layout(window);
            var listed=Control<ComboBox>(window,"ClickActionCombo").Items.Cast<StoryObjectNumberActionItem>().ToArray();
            Require(p.GetPreviewObjectBooleanCandidates() is [{ VariableName:"ClickDone", Value:false }]&&listed.Select(item=>item.Display).SequenceEqual(new[]{"Set ClickScore to 4","Set ClickDone to False"})
                &&Control<TextBlock>(window,"StatusText").Text.Contains("Set ClickDone to False",StringComparison.Ordinal),"The True/False click action was not added, listed and reported");
            Control<ComboBox>(window,"ClickActionCombo").SelectedItem=listed[1];Layout(window);Require(Control<Button>(window,"EditClickActionButton").IsEnabled,"Edit was not enabled for a True/False action");
            Set(window,"_showObjectBooleanActionDialog",new Func<ObjectBooleanActionDialog,bool?>(dialog=>{
                Require(dialog.Title=="Edit True/False click action"&&(string?)dialog.VariableInput.SelectedItem=="ClickDone"&&(string?)dialog.ValueInput.SelectedItem=="False","The True/False edit dialog was not prefilled");
                dialog.ValueInput.SelectedItem="True";return dialog.TryAccept();}));
            Click("EditClickActionButton");Layout(window);
            Require(p.GetPreviewObjectBooleanCandidates() is [{ VariableName:"ClickDone", Value:true }]&&Control<TextBlock>(window,"StatusText").Text.Contains("Set ClickDone to False is now Set ClickDone to True",StringComparison.Ordinal),
                "Edit did not change the True/False action in place");
            p.Undo();Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);Control<ComboBox>(window,"ClickActionCombo").SelectedIndex=1;Layout(window);
            Require(p.GetPreviewObjectBooleanCandidates() is [{ Value:false }]&&((StoryObjectNumberActionItem)Control<ComboBox>(window,"ClickActionCombo").SelectedItem).Display=="Set ClickDone to False","Undo did not restore the True/False action");
            Require(Control<Button>(window,"MoveClickActionEarlierButton").IsEnabled&&!Control<Button>(window,"MoveClickActionLaterButton").IsEnabled
                &&AutomationProperties.GetName(Control<Button>(window,"MoveClickActionEarlierButton"))=="Move the selected click action one place earlier","Run earlier/later were not enabled for the last action or lost their names");
            Click("MoveClickActionEarlierButton");Layout(window);
            Require(Control<ComboBox>(window,"ClickActionCombo").Items.Cast<StoryObjectNumberActionItem>().Select(item=>item.Display).SequenceEqual(new[]{"Set ClickDone to False","Set ClickScore to 4"})
                &&((StoryObjectNumberActionItem)Control<ComboBox>(window,"ClickActionCombo").SelectedItem).Display=="Set ClickDone to False"
                &&!Control<Button>(window,"MoveClickActionEarlierButton").IsEnabled&&Control<Button>(window,"MoveClickActionLaterButton").IsEnabled
                &&Control<TextBlock>(window,"StatusText").Text.Contains("Set ClickDone to False now runs first",StringComparison.Ordinal),"Run earlier did not reorder the click actions and keep the selection");
            p.Undo();Require(p.GetObjectNumberActions(p.Slides.Single().Objects.Single(item=>item.Name=="Score tile")).Select(item=>item.Display).SequenceEqual(new[]{"Set ClickScore to 4","Set ClickDone to False"}),"Undo did not restore the click action order");
            p.Undo();Require(p.GetPreviewObjectBooleanCandidates().Count==0,"Undo did not remove the True/False click action");
            p.Undo();Require(p.GetPreviewObjectNumberAddCandidates().Count==0,"One Undo did not remove the click action");
            Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            Require(Control<Button>(window,"AddTextClickActionButton").IsEnabled&&AutomationProperties.GetName(Control<Button>(window,"AddTextClickActionButton"))=="Add a Text copy click action to the selected object","Add Text click action was not enabled or lost its name");
            Set(window,"_showObjectTextActionDialog",new Func<ObjectTextActionDialog,bool?>(dialog=>{
                Require(dialog.VariableInput.Items.Cast<string>().Contains("ClickName")&&dialog.SourceInput.Items.Cast<string>().Contains("ClickTyped")
                    &&AutomationProperties.GetName(dialog.VariableInput)=="Text variable to set"&&AutomationProperties.GetName(dialog.SourceInput)=="Text variable to copy from","The Text dialog lost its variables or names");
                dialog.VariableInput.SelectedItem="ClickName";dialog.SourceInput.SelectedItem="ClickName";
                Require(!dialog.TryAccept()&&dialog.ValidationText.Text.Contains("different",StringComparison.Ordinal),"Copying a Text variable into itself was accepted");
                dialog.SourceInput.SelectedItem="ClickTyped";return dialog.TryAccept();}));
            Click("AddTextClickActionButton");Layout(window);
            Require(p.GetPreviewObjectTextCopyCandidates() is [{ ObjectName:"Score tile", TargetVariableName:"ClickName", SourceVariableName:"ClickTyped" }]
                &&Control<ComboBox>(window,"ClickActionCombo").Items.Cast<StoryObjectNumberActionItem>().Single().Display=="Set ClickName to the value of ClickTyped"
                &&Control<Button>(window,"EditClickActionButton").IsEnabled&&Control<Button>(window,"DeleteClickActionButton").IsEnabled
                &&Control<TextBlock>(window,"StatusText").Text.Contains("Set ClickName to the value of ClickTyped",StringComparison.Ordinal),"The Text copy click action was not added, listed and reported");
            Set(window,"_showObjectTextActionDialog",new Func<ObjectTextActionDialog,bool?>(dialog=>{
                Require(dialog.Title=="Edit Text click action"&&(string?)dialog.VariableInput.SelectedItem=="ClickName"&&(string?)dialog.SourceInput.SelectedItem=="ClickTyped","The Text edit dialog was not prefilled");
                dialog.VariableInput.SelectedItem="ClickTyped";dialog.SourceInput.SelectedItem="ClickName";return dialog.TryAccept();}));
            Click("EditClickActionButton");Layout(window);
            Require(p.GetPreviewObjectTextCopyCandidates() is [{ TargetVariableName:"ClickTyped", SourceVariableName:"ClickName" }],"Edit did not change the Text copy in place");
            p.Undo();
            p.Undo();Require(p.GetPreviewObjectTextCopyCandidates().Count==0,"Undo did not remove the Text copy click action");
            Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            Require(!Control<Button>(window,"AddJumpClickActionButton").IsEnabled,"Add Jump to slide click action was enabled on a one-slide course");
            var finish=p.CreateBlankSlide(p.Scenes.Single(item=>!item.IsQuestionBank),new StoryBlankSlideOptions{Name="Finish",LayoutId=p.GetBlankSlideLayouts().First().Id});
            Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            Require(Control<Button>(window,"AddJumpClickActionButton").IsEnabled&&AutomationProperties.GetName(Control<Button>(window,"AddJumpClickActionButton"))=="Add a Jump to slide click action to the selected object","Add Jump to slide click action was not enabled with a second slide or lost its name");
            Set(window,"_showObjectJumpActionDialog",new Func<ObjectJumpActionDialog,bool?>(dialog=>{
                var options=dialog.DestinationInput.Items.Cast<StoryObjectJumpChoice>().ToArray();
                Require(AutomationProperties.GetName(dialog.DestinationInput)=="Slide to jump to"&&options.Any(item=>item.Display=="Jump to slide Finish"),"The jump dialog lost its destinations or name: "+string.Join(" | ",options.Select(item=>item.Display)));
                dialog.DestinationInput.SelectedItem=options.Single(item=>item.Kind==StoryPreviewClickJumpKind.Slide&&item.DestinationSlidePartName==finish.PartName);return dialog.TryAccept();}));
            Click("AddJumpClickActionButton");Layout(window);
            Require(p.GetPreviewObjectClickOwners() is [{ ObjectName:"Score tile", Jump:{ Kind:StoryPreviewClickJumpKind.Slide, DestinationSlideName:"Finish" } }]
                &&Control<ComboBox>(window,"ClickActionCombo").Items.Cast<StoryObjectNumberActionItem>().Single().Display=="Jump to slide Finish"&&Control<Button>(window,"EditClickActionButton").IsEnabled
                &&!Control<Button>(window,"AddJumpClickActionButton").IsEnabled&&Control<TextBlock>(window,"StatusText").Text.Contains("Jump to slide Finish",StringComparison.Ordinal),"The jump click action was not added, listed and reported, or a second jump stayed available");
            Set(window,"_showObjectJumpActionDialog",new Func<ObjectJumpActionDialog,bool?>(dialog=>{
                Require(dialog.Title=="Edit Jump to slide click action"&&((StoryObjectJumpChoice)dialog.DestinationInput.SelectedItem).Display=="Jump to slide Finish","The jump edit dialog was not prefilled");
                dialog.DestinationInput.SelectedItem=dialog.DestinationInput.Items.Cast<StoryObjectJumpChoice>().Single(item=>item.Kind==StoryPreviewClickJumpKind.Next);return dialog.TryAccept();}));
            Click("EditClickActionButton");Layout(window);
            Require(Control<ComboBox>(window,"ClickActionCombo").Items.Cast<StoryObjectNumberActionItem>().Single().Display=="Jump to next slide (Finish)"
                &&Control<TextBlock>(window,"StatusText").Text.Contains("Jump to slide Finish is now Jump to next slide (Finish)",StringComparison.Ordinal),"Edit did not change the jump in place");
            p.Undo();
            p.Undo();p.Undo();Require(p.Slides.Count==1&&p.GetPreviewObjectClickOwners().Count==0,"Undo did not remove the jump and its destination slide");
            Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            Require(!Control<Button>(window,"AddLayerClickActionButton").IsEnabled,"Add Show layer click action was enabled on a slide without layers");
            p.CreateLayer(p.Slides.Single(),new StoryNewLayerOptions{Name="Hints"});
            Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            Require(Control<Button>(window,"AddLayerClickActionButton").IsEnabled&&AutomationProperties.GetName(Control<Button>(window,"AddLayerClickActionButton"))=="Add a Show layer click action to the selected object","Add Show layer click action was not enabled with a layer or lost its name");
            Set(window,"_showObjectLayerActionDialog",new Func<ObjectLayerActionDialog,bool?>(dialog=>{
                Require(AutomationProperties.GetName(dialog.LayerInput)=="Layer to show"&&dialog.LayerInput.Items.Cast<StoryObjectLayerChoice>().Select(item=>item.Display).SequenceEqual(new[]{"Show layer Hints"}),"The layer dialog lost its layers or name");
                return dialog.TryAccept();}));
            Click("AddLayerClickActionButton");Layout(window);
            Require(p.GetPreviewObjectClickOwners() is [{ ObjectName:"Score tile", LayerActions:[{ LayerName:"Hints" }] }]
                &&Control<ComboBox>(window,"ClickActionCombo").Items.Cast<StoryObjectNumberActionItem>().Single().Display=="Show layer Hints"&&Control<Button>(window,"EditClickActionButton").IsEnabled
                &&!Control<Button>(window,"AddLayerClickActionButton").IsEnabled&&Control<TextBlock>(window,"StatusText").Text.Contains("Show layer Hints",StringComparison.Ordinal),"The Show layer click action was not added, listed and reported, or the same layer stayed available");
            p.Undo();p.Undo();Require(p.Slides.Single().Layers.Count==0&&p.GetPreviewObjectClickOwners().Count==0,"Undo did not remove the Show layer action and its layer");
            var hints=p.CreateLayer(p.Slides.Single(),new StoryNewLayerOptions{Name="Hints"});
            var closer=p.CreateObject(p.Slides.Single(),new StoryObjectCreationOptions{Type=StoryNewObjectType.Rectangle,Name="Close hints",Text="Close",X=60,Y=160,Width=160,Height=60},hints.Id);
            Call(window,"RefreshProject",part,closer.Id,hints.Id,null);Layout(window);
            var hideButton=Control<Button>(window,"AddHideLayerClickActionButton");
            Require(hideButton.IsEnabled&&!Control<Button>(window,"AddLayerClickActionButton").IsEnabled&&AutomationProperties.GetName(hideButton)=="Add a click action that hides a layer of the selected object's slide"
                &&(string)hideButton.Content=="Add Hide layer click action...",
                "Add Hide layer click action was not enabled for a layer object, Show layer was offered its own layer, or the button lost its name");
            var hideSeam=Field<Func<ObjectHideLayerActionDialog,bool?>>(window,"_showObjectHideLayerActionDialog");
            Set(window,"_showObjectHideLayerActionDialog",new Func<ObjectHideLayerActionDialog,bool?>(dialog=>{
                Require(AutomationProperties.GetName(dialog.LayerInput)=="Layer to hide"&&dialog.LayerInput.Items.Cast<StoryObjectHideLayerChoice>().Select(item=>item.Display).SequenceEqual(new[]{"Hide this layer (Hints)"}),"The Hide layer dialog lost its layers or name (round 72)");
                return dialog.TryAccept();}));
            try { Click("AddHideLayerClickActionButton");Layout(window); } finally { Set(window,"_showObjectHideLayerActionDialog",hideSeam); }
            Require(p.GetPreviewObjectClickOwners() is [{ ObjectName:"Close hints", LayerActions:[{ Kind:StoryPreviewLayerActionKind.Hide, LayerName:"Hints" }] }]
                &&Control<ComboBox>(window,"ClickActionCombo").Items.Cast<StoryObjectNumberActionItem>().Single().Display=="Hide layer Hints"&&!hideButton.IsEnabled&&Control<Button>(window,"EditClickActionButton").IsEnabled
                &&Control<TextBlock>(window,"StatusText").Text.Contains("Hide layer Hints",StringComparison.Ordinal),"The Hide layer click action was not added on the layer object, listed and reported");
            p.Undo();p.Undo();p.Undo();Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            Require(p.Slides.Single().Layers.Count==0&&p.GetPreviewObjectClickOwners().Count==0,"Undo did not remove the Hide layer action, its object and its layer");
            Require(!Control<Button>(window,"AddStateClickActionButton").IsEnabled&&AutomationProperties.GetName(Control<Button>(window,"AddStateClickActionButton"))=="Add a Change state click action to the selected object",
                "Add Change state click action was enabled on a course with no stored states, or lost its name");
            Require(Control<Button>(window,"AddStartActionButton").IsEnabled&&Control<Button>(window,"AddBooleanStartActionButton").IsEnabled&&!Control<Button>(window,"DeleteStartActionButton").IsEnabled
                &&AutomationProperties.GetName(Control<ComboBox>(window,"StartActionCombo"))=="Start actions of the selected slide"
                &&AutomationProperties.GetName(Control<Button>(window,"AddStartActionButton"))=="Add a Number action that runs when the slide's timeline starts","The start action controls were not available or lost their names");
            Set(window,"_showObjectNumberActionDialog",new Func<ObjectNumberActionDialog,bool?>(dialog=>{
                Require(dialog.Title=="Add start action"&&AutomationProperties.GetName(dialog.LiteralInput)=="Value for the start action","The Number dialog did not use start action wording");
                dialog.VariableInput.SelectedItem="ClickScore";dialog.OperationInput.SelectedItem=NumberOperationChoice.All.Single(item=>item.Operation==StoryNumberOperation.Assign);dialog.LiteralInput.Text="9";return dialog.TryAccept();}));
            Click("AddStartActionButton");Layout(window);
            Set(window,"_showObjectBooleanActionDialog",new Func<ObjectBooleanActionDialog,bool?>(dialog=>{
                Require(dialog.Title=="Add True/False start action","The True/False dialog did not use start action wording");
                dialog.VariableInput.SelectedItem="ClickDone";dialog.ValueInput.SelectedItem="True";return dialog.TryAccept();}));
            Click("AddBooleanStartActionButton");Layout(window);
            var starts=Control<ComboBox>(window,"StartActionCombo");
            Require(starts.Items.Cast<StoryObjectNumberActionItem>().Select(item=>item.Display).SequenceEqual(new[]{"Set ClickScore to 9","Set ClickDone to True"})
                &&p.GetPreviewSlideStartNumberCandidates() is [{ VariableName:"ClickScore", Literal:9 }]&&p.GetPreviewSlideStartBooleanCandidates() is [{ VariableName:"ClickDone", Value:true }]
                &&Control<TextBlock>(window,"StatusText").Text.Contains("Added start action on",StringComparison.Ordinal)&&Control<Button>(window,"DeleteStartActionButton").IsEnabled,
                "The start actions were not added, listed in order, found by the preview and reported");
            starts.SelectedIndex=1;Layout(window);
            Require(Control<Button>(window,"MoveStartActionEarlierButton").IsEnabled&&!Control<Button>(window,"MoveStartActionLaterButton").IsEnabled&&Control<Button>(window,"EditStartActionButton").IsEnabled,"Run earlier/later or Edit were wrong for the last start action");
            Click("MoveStartActionEarlierButton");Layout(window);
            Require(starts.Items.Cast<StoryObjectNumberActionItem>().Select(item=>item.Display).SequenceEqual(new[]{"Set ClickDone to True","Set ClickScore to 9"})&&starts.SelectedIndex==0
                &&Control<TextBlock>(window,"StatusText").Text.Contains("Set ClickDone to True now runs first",StringComparison.Ordinal),"Run start action earlier did not reorder and keep the selection");
            p.Undo();Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);starts.SelectedIndex=0;Layout(window);
            Set(window,"_showObjectNumberActionDialog",new Func<ObjectNumberActionDialog,bool?>(dialog=>{
                Require(dialog.Title=="Edit start action"&&dialog.LiteralInput.Text=="9","The start action edit dialog was not prefilled");
                dialog.LiteralInput.Text="4";return dialog.TryAccept();}));
            Click("EditStartActionButton");Layout(window);
            Require(p.GetPreviewSlideStartNumberCandidates() is [{ VariableName:"ClickScore", Literal:4 }]&&Control<TextBlock>(window,"StatusText").Text.Contains("Set ClickScore to 9 is now Set ClickScore to 4",StringComparison.Ordinal),
                "Edit start action did not change it in place");
            p.Undo();Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            starts.SelectedIndex=0;Layout(window);Click("DeleteStartActionButton");Layout(window);
            Require(starts.Items.Cast<StoryObjectNumberActionItem>().Single().Display=="Set ClickDone to True"&&p.GetPreviewSlideStartNumberCandidates().Count==0
                &&Control<TextBlock>(window,"StatusText").Text.Contains("Deleted start action on",StringComparison.Ordinal),"Delete start action did not remove the selected action");
            Require(Control<Button>(window,"AddTextStartActionButton").IsEnabled,"Add Text start action was not enabled with two Text variables");
            Set(window,"_showObjectTextActionDialog",new Func<ObjectTextActionDialog,bool?>(dialog=>{
                Require(dialog.Title=="Add Text start action","The Text dialog did not use start action wording");
                dialog.VariableInput.SelectedItem="ClickName";dialog.SourceInput.SelectedItem="ClickTyped";return dialog.TryAccept();}));
            Click("AddTextStartActionButton");Layout(window);
            Require(p.GetPreviewSlideStartTextCopyCandidates() is [{ TargetVariableName:"ClickName", SourceVariableName:"ClickTyped" }]
                &&Control<ComboBox>(window,"StartActionCombo").Items.Cast<StoryObjectNumberActionItem>().Last().Display=="Set ClickName to the value of ClickTyped","The Text start action was not added and listed");
            p.Undo();
            var notes=p.CreateLayer(p.Slides.Single(),new StoryNewLayerOptions{Name="Notes"});
            Call(window,"RefreshProject",part,null,notes.Id,null);Layout(window);
            Require(Control<Button>(window,"AddStartActionButton").IsEnabled,"Add start action was not enabled while editing a layer");
            Set(window,"_showObjectNumberActionDialog",new Func<ObjectNumberActionDialog,bool?>(dialog=>{
                dialog.VariableInput.SelectedItem="ClickScore";dialog.OperationInput.SelectedItem=NumberOperationChoice.All.Single(item=>item.Operation==StoryNumberOperation.Assign);dialog.LiteralInput.Text="2";return dialog.TryAccept();}));
            Click("AddStartActionButton");Layout(window);
            Require(p.GetSlideStartActions(p.Slides.Single(),notes.Id) is [{ Display:"Set ClickScore to 2" }]&&p.GetSlideStartActions(p.Slides.Single()).Count==1
                &&p.GetPreviewLayers() is [{ LayerName:"Notes", StartActions:[{ VariableName:"ClickScore" }] }]
                &&Control<ComboBox>(window,"StartActionCombo").Items.Cast<StoryObjectNumberActionItem>().Single().Display=="Set ClickScore to 2","The layer start action was not added to the edited layer and listed");
            p.Undo();p.Undo();Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            Require(p.Slides.Single().Layers.Count==0,"Undo did not remove the layer start action and its layer");
            p.Undo();p.Undo();p.Undo();Call(window,"RefreshProject",part,created.Id,"",null);Layout(window);
            Require(p.GetSlideStartActions(p.Slides.Single()).Count==0&&Control<ComboBox>(window,"StartActionCombo").Items.Count==0,"Undo did not remove the start actions");
            p.Undo();p.Undo();p.Undo();p.Undo();p.Undo();Call(window,"RefreshProject",part,null,"",null);Layout(window);
            Require(baseSlide.SequenceEqual(p.GetPackagePartBytes(part))&&baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")),"Click action fixture cleanup did not restore exact project source");
        });
        Check("Course pictures are previewed only by the built-in decoder their signature names under a picture name of the same family, never above 16 megapixels, and metafiles only by name", () =>
        {
            var method=typeof(MainWindow).GetMethod("Bitmap",BindingFlags.NonPublic|BindingFlags.Static)!;
            BitmapSource? Preview(byte[] bytes,string? name)=>(BitmapSource?)method.Invoke(null,new object?[]{bytes,name});
            var pixels=BitmapSource.Create(3,2,96,96,PixelFormats.Bgra32,null,new byte[3*2*4],12);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(pixels));byte[] png;using(var stream=new MemoryStream()){encoder.Save(stream);png=stream.ToArray();}
            Require(Preview(png,"story/media/a.png") is { PixelWidth:3, PixelHeight:2 }&&Preview(png,null) is not null&&Preview(png,"story/media/a.jpg") is { PixelWidth:3 }&&Preview(png,"story/media/a.emf") is null&&Preview(png,"story/media/a.tif") is null,
                "A PNG was not previewed under a raster name (Storyline stores PNGs as .jpg), or was previewed under a metafile or unknown name");
            // The same PNG with its header claiming 20,000 x 20,000 pixels (CRC fixed), so only the size refuses it.
            var huge=(byte[])png.Clone();
            void BigEndian(int offset,uint value){huge[offset]=(byte)(value>>24);huge[offset+1]=(byte)(value>>16);huge[offset+2]=(byte)(value>>8);huge[offset+3]=(byte)value;}
            BigEndian(16,20000);BigEndian(20,20000);
            uint crc=0xFFFFFFFF;for(var i=12;i<29;i++){crc^=huge[i];for(var k=0;k<8;k++)crc=(crc&1)!=0?0xEDB88320^(crc>>1):crc>>1;}BigEndian(29,crc^0xFFFFFFFF);
            var emf=new byte[64];emf[0]=1;emf[40]=0x20;emf[41]=0x45;emf[42]=0x4D;emf[43]=0x46;
            var watch=System.Diagnostics.Stopwatch.StartNew();
            Require(Preview(huge,"story/media/huge.png") is null&&watch.ElapsedMilliseconds<5000,"A PNG claiming 20,000 x 20,000 pixels was decoded");
            Require(Preview(emf,"story/media/fake.png") is null&&Preview(emf,null) is null,"An EMF named .png, or with no name, reached the metafile decoder");
            Require(Preview(Encoding.ASCII.GetBytes("not a picture at all"),"story/media/x.png") is null&&Preview([],"story/media/x.png") is null,"Unknown bytes were decoded");
        });
        Check("Asset-library pictures (\"asset:\" references, no file extension) preview by their resolved media file name in a real course", () =>
        {
            // Round 69: since round 60 the name rule refused every asset: reference, so those pictures showed "Image unavailable".
            var read=typeof(MainWindow).GetMethod("ReadProjectImage",BindingFlags.NonPublic|BindingFlags.Static)!;
            using var baseline=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"docs/corpus-v05-check-results.json"),Encoding.UTF8));
            foreach(var file in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c=>c.GetProperty("Status").GetString()=="passed").Select(c=>CorpusPaths.Resolve(c.GetProperty("File").GetString()!)))
            {
                var before=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));var course=StoryProject.Open(file);
                var assets=course.Slides.SelectMany(s=>s.Objects.Concat(s.Layers.SelectMany(l=>l.Objects))).Select(o=>o.ImagePartName).Where(n=>n!=null&&n.StartsWith("asset:",StringComparison.Ordinal)&&course.GetMediaBytes(n)!=null).Cast<string>().Distinct().Take(8).ToArray();
                if(assets.Length==0)continue;
                var refused=assets.Where(n=>read.Invoke(null,new object?[]{course,n}) is not BitmapSource).ToArray();
                Require(refused.Length==0,"Asset-library pictures were not previewed: "+string.Join(", ",refused.Select(n=>n+" -> "+course.MediaPartName(n))));
                Require(assets.All(n=>course.MediaPartName(n)!.StartsWith("story/media/",StringComparison.Ordinal))&&course.MediaPartName("asset:00000000-0000-0000-0000-000000000000") is null,"Asset references did not resolve to their media parts");
                Require(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))==before,"Previewing asset pictures changed the course file");
                return;
            }
            throw new InvalidDataException("No corpus course with resolvable asset-library pictures was found");
        });
        Check("Preview Number values are named read-only rows in Tab order, stay invariant under a comma-decimal culture, and the window opens focused on the timeline", () =>
        {
            var p = Field<StoryProject>(window, "_project"); var slide = p.Slides.Single(); var baseStory = p.GetPackagePartBytes("story/story.xml");
            p.CreateVariable(new StoryNewVariableOptions { Name = "PreviewRate", Type = StoryVariableType.Number, DefaultValue = "2.5" });
            p.CreateVariable(new StoryNewVariableOptions { Name = "PreviewOffset", Type = StoryVariableType.Number, DefaultValue = "-1250.75" });
            var culture = System.Globalization.CultureInfo.CurrentCulture; PreviewSessionWindow? preview = null;
            try
            {
                // A German culture formats 2.5 as "2,5"; the preview must show and parse invariant values regardless.
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                preview = new PreviewSessionWindow(p, p.Slides.Single()) { Owner = window }; preview.Show(); Layout(preview); Private<DispatcherTimer>(preview, "_timer").Stop();
                var values = Private<ListBox>(preview, "_numberValues"); var items = values.Items.Cast<string>().ToArray();
                Require(items.Contains("PreviewOffset = -1250.75") && items.Contains("PreviewRate = 2.5") && items.All(item => !item.Contains(',')),
                    "Transient Number values are not shown in invariant form: " + string.Join(" | ", items));
                Require(AutomationProperties.GetName(values) == "Transient Number variable values" && AutomationProperties.GetHelpText(values).Contains("Read-only", StringComparison.Ordinal)
                    && values.IsTabStop && values.Focusable && !Descendants(values).OfType<TextBox>().Any(), "The Number values list lost its name, read-only help, Tab stop, or became editable");
                Require(values.ItemContainerGenerator.ContainerFromIndex(0) is ListBoxItem { Focusable: true, IsTabStop: false }, "Number value rows must stay focusable for the arrow keys but must not be extra Tab stops");
                Require(TabSequence(preview).Any(item => ReferenceEquals(item, values) || (item is FrameworkElement element && IsInside(values, element))), "The Number values list is not in the preview Tab order");
                Require(ReferenceEquals(FocusManager.GetFocusedElement(preview), Private<Slider>(preview, "_seek")), "The preview window did not open with focus on the timeline");
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = culture; preview?.Close();
                p.Undo(); p.Undo(); Call(window, "RefreshProject", slide.PartName, null, "", null); Layout(window);
            }
            Require(baseStory.SequenceEqual(p.GetPackagePartBytes("story/story.xml")) && p.Variables.All(v => v.Name is not ("PreviewRate" or "PreviewOffset")), "Number values fixture cleanup did not restore the exact story");
        });
        Check("Accessible HTML export route writes and independently verifies only fresh explicit local folders", () =>
        {
            var p=Field<StoryProject>(window,"_project");var slide=p.Slides.Single();var part=slide.PartName;var before=p.GetPackagePartBytes(part);
            p.CreateObject(slide,new StoryObjectCreationOptions{Type=StoryNewObjectType.TextBox,Name="Export heading",Text="Accessible export heading",X=40,Y=40,Width=360,Height=70});Call(window,"RefreshProject",part,null,"",null);Layout(window);
            var authored=p.GetPackagePartBytes(part);var pending=p.PendingChanges;var sourceHash=Hash(p.FilePath);var parent=Path.Combine(temporary,"html-export-parent");Directory.CreateDirectory(parent);
            var dialog=new AccessibleHtmlExportDialog(p,()=>parent){Owner=window};dialog.BaseNameBox.Text="explicit-accessible-course";dialog.CourseTitleBox.Text="Explicit export & course title";dialog.CreatePlayerArchiveCheck.IsChecked=true;dialog.CreateScormCheck.IsChecked=true;dialog.SlideList.SelectAll();Layout(dialog);
            Require(dialog.ExportButton.IsEnabled&&AutomationProperties.GetName(dialog.SlideList)=="Regular slides to include in accessible HTML export"&&AutomationProperties.GetName(dialog.ExportButton).Contains("verified accessible HTML",StringComparison.OrdinalIgnoreCase)&&AutomationProperties.GetHelpText(dialog.ExportButton).Contains("no browser",StringComparison.OrdinalIgnoreCase)&&dialog.ScopeHelp.Text.Contains("1 slide selected",StringComparison.Ordinal),"Accessible HTML dialog lost explicit scope, fresh-output or no-publish accessibility boundary");
            Require(dialog.TryExport()&&dialog.CompletedStaticDirectory!=null&&dialog.CompletedPlayerDirectory!=null&&dialog.CompletedPlayerArchive!=null&&dialog.CompletedScormRuntimeDirectory!=null&&dialog.CompletedScormArchive!=null&&Directory.Exists(dialog.CompletedStaticDirectory)&&Directory.Exists(dialog.CompletedPlayerDirectory)&&File.Exists(dialog.CompletedPlayerArchive)&&Directory.Exists(dialog.CompletedScormRuntimeDirectory)&&File.Exists(dialog.CompletedScormArchive),"Explicit HTML workflow did not create all requested fresh verified HTML/player-ZIP/SCORM outputs. Dialog status: "+dialog.ValidationText.Text);
            var staticVerification=StoryHtmlExportVerifier.Verify(dialog.CompletedStaticDirectory!);var playerVerification=StoryHtmlPlayerVerifier.Verify(dialog.CompletedPlayerDirectory!);
            Require(staticVerification.Title=="Explicit export & course title"&&playerVerification.Title==staticVerification.Title,"Explicit export title did not survive static/player generation and independent verification");
            var portableVerification=StoryHtmlPlayerArchive.Verify(dialog.CompletedPlayerArchive!);var scormVerification=StoryScorm12Packaging.VerifyResumeArchive(dialog.CompletedScormArchive!);Require(staticVerification.SlideCount==1&&playerVerification.SlideCount==1&&portableVerification.Player.SlideCount==1&&scormVerification.Runtime.ResumePolicy=="static-slide-location-v1"&&scormVerification.Runtime.Runtime.PersistsResumeState&&dialog.ValidationText.Text.Contains("Nothing was launched, uploaded or published",StringComparison.Ordinal)&&authored.SequenceEqual(p.GetPackagePartBytes(part))&&p.PendingChanges==pending&&Hash(p.FilePath)==sourceHash,"Routed HTML/player-ZIP/SCORM export lost scope/resume policy, changed project/source/history or overstated publication");
            File.Delete(dialog.CompletedScormArchive!);Directory.Delete(dialog.CompletedScormRuntimeDirectory!,true);File.Delete(dialog.CompletedPlayerArchive!);Directory.Delete(dialog.CompletedPlayerDirectory!,true);Directory.Delete(dialog.CompletedStaticDirectory!,true);dialog.Close();p.Undo();Call(window,"RefreshProject",part,null,"",null);Layout(window);
            Require(before.SequenceEqual(p.GetPackagePartBytes(part))&&AutomationProperties.GetName(Control<Button>(window,"HtmlExportButton"))=="Export accessible HTML to new local folders","HTML export fixture cleanup failed or toolbar command lacks its accessible identity");
        });
        Check("Independent preview opt-in dispatches only the closed relative subset and surfaces rejection", () =>
        {
            var p=Field<StoryProject>(window,"_project");var source=p.Slides.Single();var sourcePart=source.PartName;var baseBytes=p.GetPackagePartBytes(sourcePart);p.CreateVariable(new StoryNewVariableOptions{Name="PreviewScore",Type=StoryVariableType.Number,DefaultValue="3"});var scene=p.Scenes.Single(item=>!item.IsQuestionBank);var layout=p.GetBlankSlideLayouts().First();
            var middle=p.CreateBlankSlide(scene,new StoryBlankSlideOptions{Name="Preview middle",LayoutId=layout.Id});var last=p.CreateBlankSlide(scene,new StoryBlankSlideOptions{Name="Preview last",LayoutId=layout.Id});p.CreateRelativeSlideTrigger(source,StoryRelativeTriggerTarget.Next);p.CreateRelativeSlideTrigger(middle,StoryRelativeTriggerTarget.Next);p.CreateRelativeSlideTrigger(middle,StoryRelativeTriggerTarget.Previous);Call(window,"RefreshProject",sourcePart,null,"",null);Layout(window);
            var storyBytes=p.GetPackagePartBytes("story/story.xml");var partBytes=p.Slides.ToDictionary(slide=>slide.PartName,slide=>p.GetPackagePartBytes(slide.PartName));var pending=p.PendingChanges;var button=Control<Button>(window,"PreviewSessionButton");Require(button.IsEnabled&&AutomationProperties.GetName(button)=="Open independent read-only preview","Preview control unavailable or unnamed");Click("PreviewSessionButton");Layout(window);
            var preview=Application.Current.Windows.OfType<PreviewSessionWindow>().Single();Private<DispatcherTimer>(preview,"_timer").Stop();var seek=Private<Slider>(preview,"_seek");var toggle=Private<CheckBox>(preview,"_relativeTriggers");var numberConditions=Private<CheckBox>(preview,"_numberConditions");var automatic=Private<CheckBox>(preview,"_automaticAdvance");var status=Private<TextBlock>(preview,"_status");var play=Private<Button>(preview,"_play");var pause=Private<Button>(preview,"_pause");var back=Private<Button>(preview,"_back");var destinations=Private<ComboBox>(preview,"_destinations");var session=Private<StoryPreviewSession>(preview,"_session");var numberValues=Private<ListBox>(preview,"_numberValues");var mediaTimeline=Private<ListBox>(preview,"_mediaTimeline");var actionLog=Private<ListBox>(preview,"_actionLog");
            Require(preview.Title=="TramaRamo independent preview"&&toggle.IsEnabled&&toggle.IsChecked!=true&&AutomationProperties.GetName(toggle)=="Run mapped relative timeline-end triggers"&&destinations.IsEnabled&&AutomationProperties.GetName(numberValues)=="Transient Number variable values"&&numberValues.Items.Cast<string>().SequenceEqual(new[]{"PreviewScore = 3"})&&AutomationProperties.GetName(mediaTimeline)=="Mapped media timeline states"&&AutomationProperties.GetHelpText(mediaTimeline).Contains("No media is decoded or played",StringComparison.OrdinalIgnoreCase)&&mediaTimeline.Items.Cast<string>().SequenceEqual(new[]{"No mapped audio/video interval on this slide"})&&AutomationProperties.GetName(actionLog)=="Preview lifecycle and action log"&&actionLog.Items.Cast<string>().SequenceEqual(new[]{"No preview events yet"}),"Preview opt-in/manual navigation or accessible transient state views were unavailable");Require(new Control[]{seek,toggle,numberConditions,automatic,numberValues,mediaTimeline,actionLog,destinations,play,pause,back}.Select(control=>control.TabIndex).SequenceEqual(new[]{0,1,2,3,5,7,200,210,211,212,213})&&new Control[]{seek,toggle,numberConditions,automatic,numberValues,mediaTimeline,actionLog,destinations,play,pause,back}.All(control=>!string.IsNullOrWhiteSpace(AutomationProperties.GetName(control)))&&AutomationProperties.GetHelpText(seek).Contains("detached preview playhead",StringComparison.OrdinalIgnoreCase),"Preview keyboard sequence or accessible control naming was incomplete");toggle.IsChecked=true;play.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Invoke(preview,"AdvancePreview",session.Snapshot.DurationMilliseconds+1);Layout(preview);
            Require(session.Snapshot.SlidePartName==middle.PartName&&session.Snapshot is { ElapsedMilliseconds:0, IsPlaying:false, CanGoBack:true }&&status.Text.Contains("applied 1 mapped relative action",StringComparison.OrdinalIgnoreCase)&&actionLog.Items.Cast<string>().Any(item=>item.StartsWith("TimelineEnd:",StringComparison.Ordinal))&&actionLog.Items.Cast<string>().Any(item=>item.StartsWith("Relative navigation:",StringComparison.Ordinal))&&preview.IsVisible,"TimelineEnd opt-in did not dispatch/log exactly one mapped Next action");
            preview.Close();var conflict=new PreviewSessionWindow(p,p.Slides.Single(slide=>slide.PartName==middle.PartName)){Owner=window};conflict.Show();Layout(conflict);Private<DispatcherTimer>(conflict,"_timer").Stop();var conflictToggle=Private<CheckBox>(conflict,"_relativeTriggers");var conflictStatus=Private<TextBlock>(conflict,"_status");var conflictPlay=Private<Button>(conflict,"_play");var conflictSession=Private<StoryPreviewSession>(conflict,"_session");conflictToggle.IsChecked=true;conflictPlay.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Invoke(conflict,"AdvancePreview",conflictSession.Snapshot.DurationMilliseconds+1);Layout(conflict);
            Require(conflict.IsVisible&&conflictSession.Snapshot.SlidePartName==middle.PartName&&conflictSession.Snapshot.PendingEvents>0&&conflictStatus.Text.StartsWith("Preview action blocked:",StringComparison.Ordinal)&&Private<ListBox>(conflict,"_actionLog").Items.Cast<string>().Any(item=>item.StartsWith("Blocked relative action:",StringComparison.Ordinal))&&Private<ComboBox>(conflict,"_destinations").IsEnabled,"Competing destinations closed preview, consumed the event, lost the log or disabled manual navigation");
            Require(p.PendingChanges==pending&&storyBytes.SequenceEqual(p.GetPackagePartBytes("story/story.xml"))&&p.Slides.All(slide=>partBytes[slide.PartName].SequenceEqual(p.GetPackagePartBytes(slide.PartName))),"Preview execution changed project bytes or package history");conflict.Close();for(var i=0;i<6;i++)p.Undo();Call(window,"RefreshProject",sourcePart,null,"",null);Layout(window);Require(p.Slides.Count==1&&baseBytes.SequenceEqual(p.GetPackagePartBytes(sourcePart))&&p.Variables.All(variable=>variable.Name!="PreviewScore"),"Preview fixture cleanup did not restore the generated project");
        });
        Check("Cancelled options preserve unapplied drafts and never open a path picker", () =>
        {
            var before = Field<StoryProject>(window, "_project"); var picks = 0; Set(window, "_editorDirty", true);
            Set(window, "_showNewProjectDialog", new Func<NewProjectDialog, bool?>(_ => false)); Set(window, "_pickNewProjectPath", new Func<string, string?>(_ => { picks++; return Next(); })); Create();
            Require(ReferenceEquals(before, Field<StoryProject>(window, "_project")) && Field<bool>(window, "_editorDirty") && picks == 0, "Cancelled options discarded workspace/drafts"); Set(window, "_editorDirty", false);
        });
        Check("Cancelled filename preserves drafts before any leave confirmation", () =>
        {
            Options(); Destination(null); var asks = 0; Set(window, "_editorDirty", true); Set(window, "_askLeaveConfirmation", new Func<MessageBoxResult>(() => { asks++; return MessageBoxResult.No; })); Create();
            Require(asks == 0 && Field<bool>(window, "_editorDirty"), "Cancelled path consumed drafts or prompted to leave"); Set(window, "_editorDirty", false);
        });
        Check("Existing destination rejects without replacing its bytes or active project", () =>
        {
            Options(); var before = Field<StoryProject>(window, "_project"); var path = Next(); File.WriteAllText(path, "Preserve this existing file", Encoding.UTF8); var hash = Hash(path); Destination(path); Create();
            Require(Hash(path) == hash && ReferenceEquals(before, Field<StoryProject>(window, "_project")) && Control<Border>(window, "ErrorBanner").Visibility == Visibility.Visible && !Field<bool>(window, "_busy"), "Creation failure replaced a file/workspace or kept busy state");
        });
        Check("Unsaved cancellation keeps the current course and pending slide-name draft", () =>
        {
            Options(); var before = Field<StoryProject>(window, "_project"); var path = Next(); Destination(path); Control<TextBox>(window, "SlideNameBox").Text = "Keep this draft";
            var asks = 0; Set(window, "_askLeaveConfirmation", new Func<MessageBoxResult>(() => { asks++; return MessageBoxResult.Cancel; })); Create();
            Require(asks == 1 && !File.Exists(path) && ReferenceEquals(before, Field<StoryProject>(window, "_project")) && Control<TextBox>(window, "SlideNameBox").Text == "Keep this draft" && Field<bool>(window, "_nameDirty"), "Cancelled leave created a course or consumed the draft");
        });
        Check("Accepted leave only resets tabs and drafts after successful creation", () =>
        {
            var before = Field<StoryProject>(window, "_project"); var priorHash = Hash(before.FilePath); var path = Next(); Destination(path); Set(window, "_askLeaveConfirmation", new Func<MessageBoxResult>(() => MessageBoxResult.No)); Create();
            var current = Field<StoryProject>(window, "_project"); Require(!ReferenceEquals(before, current) && current.FilePath == path && !Field<bool>(window, "_nameDirty") && Hash(before.FilePath) == priorHash && Control<StackPanel>(window, "OpenSlideTabs").Children.Count == 1, "Successful new course retained stale workspace or modified previous source");
        });
        Check("New command honors busy and pointer guards before showing dialogs", () =>
        {
            var shows = 0; Set(window, "_showNewProjectDialog", new Func<NewProjectDialog, bool?>(_ => { shows++; return false; }));
            foreach (var flag in new[] { "_busy", "_dragInProgress", "_marqueeActive" }) { Set(window, flag, true); Create(); Set(window, flag, false); }
            Require(shows == 0, "Blocked command opened a dialog"); Call(window, "UpdateChrome");
        });
        Check("Project and scene commands fit the minimum-width editor", () =>
        {
            Capture(window, 1080, 700, Path.Combine(output, "new-course-minimum.png"));
            foreach (var name in new[] { "NewProjectButton", "RecoveryButton", "PriorSessionButton", "NewSlideButton", "NewSceneButton", "OrganizeCourseButton", "PreviewSessionButton", "HtmlExportButton", "ReportButton" })
            {
                var button = Control<Button>(window, name); var right = button.TransformToAncestor((Visual)window.Content).Transform(new Point(button.ActualWidth, 0)).X;
                Require(right <= 1080 && button.ActualHeight > 20, name + " is clipped at minimum width");
            }
        });
        Check("A member of a real course group takes a click action from the editor, and the preview lists and runs it (round 70)", () =>
        {
            using var baseline=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,"docs/corpus-v05-check-results.json"),Encoding.UTF8));
            var source=baseline.RootElement.GetProperty("cases").EnumerateArray().Select(c=>CorpusPaths.Resolve(c.GetProperty("File").GetString()!)).First(f=>Path.GetFileName(f).Equals("call-center-source.story",StringComparison.OrdinalIgnoreCase));
            var original=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)));var course=StoryProject.Open(source);
            var (slide,member)=course.Slides.SelectMany(s=>s.Groups.Where(g=>g.CanMove).SelectMany(g=>g.MemberIds).Select(id=>(Slide:s,Member:s.Objects.Single(o=>o.Id==id))))
                .First(x=>x.Member.Kind=="textBox"&&x.Member.StartMs<=0&&course.GetObjectJumpChoices(x.Member).Count>0);
            Require(!member.CanEditBounds&&course.FindContainingGroup(member) is { CanMove:true },"The chosen object is not a member of a supported group");
            Call(window,"ApplyProject",course);Call(window,"SetWorkspaceMode",false);Call(window,"SetSlide",slide,"",member.Id,-1);Layout(window);
            Require(Field<StoryObject>(window,"_object").Id==member.Id&&Control<Button>(window,"AddJumpClickActionButton").IsEnabled,"The selected group member did not offer a Jump to slide click action");
            StoryObjectJumpChoice? chosen=null;
            Set(window,"_showObjectJumpActionDialog",new Func<ObjectJumpActionDialog,bool?>(dialog=>{chosen=dialog.DestinationInput.Items.Cast<StoryObjectJumpChoice>().First();dialog.DestinationInput.SelectedItem=chosen;return dialog.TryAccept();}));
            Click("AddJumpClickActionButton");Layout(window);
            var owner=course.GetPreviewObjectClickOwners().SingleOrDefault(o=>o.SlidePartName==slide.PartName&&o.ObjectId.Equals(member.Id,StringComparison.OrdinalIgnoreCase));
            Require(chosen!=null&&owner?.Jump?.DestinationSlideName==chosen.DestinationSlideName&&Control<ComboBox>(window,"ClickActionCombo").Items.Cast<StoryObjectNumberActionItem>().Single().Display==chosen.Display,
                "The group member's jump was not added, listed in the editor or taken up by the preview");
            var preview=new PreviewSessionWindow(course,course.Slides.Single(s=>s.PartName==slide.PartName)){Owner=window};preview.Show();Layout(preview);Private<DispatcherTimer>(preview,"_timer").Stop();
            try
            {
                var buttons=Private<StackPanel>(preview,"_objectActions").Children.OfType<Button>().Where(b=>b.Tag is StoryObject o&&o.Id==member.Id).ToArray();var session=Private<StoryPreviewSession>(preview,"_session");
                Require(buttons.Length==1&&buttons[0].IsEnabled&&AutomationProperties.GetName(buttons[0])=="Activate "+member.Name,"The preview window did not list the group member as an enabled, named action");
                Invoke(preview,"ActivateObjectAction",buttons[0],(StoryObject)buttons[0].Tag,StoryPreviewObjectActivationSource.MousePrimary);Layout(preview);
                Require(session.Snapshot.SlidePartName==chosen!.DestinationSlidePartName,"The preview did not run the group member's jump");
            }
            finally { preview.Close(); }
            Call(window,"Undo_Click",window,new RoutedEventArgs());Layout(window);
            Require(course.PendingChanges==0&&course.GetPreviewObjectClickOwners().All(o=>!o.ObjectId.Equals(member.Id,StringComparison.OrdinalIgnoreCase))&&Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)))==original,
                "Undo did not remove the member's jump, or the course file changed");
        });
        Check("Every dialog is swept for screen-reader names, duplicate names, Esc and zero-size controls, including those the checks open through their seams (round 86)", () =>
        {
            var dialogs = typeof(MainWindow).Assembly.GetTypes().Where(t => typeof(Window).IsAssignableFrom(t) && t != typeof(MainWindow) && !t.IsAbstract).Select(t => t.Name).OrderBy(n => n).ToArray();
            var missed = dialogs.Where(n => !AuditedDialogs.Contains(n)).ToArray();
            Require(missed.Length == 0, "Dialogs never swept: " + string.Join(", ", missed));
            Require(SeamFindings.Count == 0, "Dialog screen-reader defects found through seams:\n  " + string.Join("\n  ", SeamFindings.Distinct()));
            var course = Field<StoryProject>(window, "_project"); var preview = new PreviewSessionWindow(course, course.Slides[0]) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -30000, Top = -30000 };
            var closed = false; preview.Closed += (_, _) => closed = true; preview.Show(); Layout(preview);
            var close = Descendants(preview).OfType<Button>().SingleOrDefault(b => b.IsCancel);
            Require(close != null && AutomationProperties.GetName(close) == "Close preview" && AutomationProperties.GetHelpText(close).Contains("Esc", StringComparison.Ordinal), "The preview window has no named Close button that answers Esc");
            close!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Require(closed, "The preview Close button did not close the preview"); if (!closed) preview.Close();
        });
        var report = new { timestamp_utc = DateTimeOffset.UtcNow, app_sha256 = Hash(typeof(MainWindow).Assembly.Location), core_sha256 = Hash(typeof(StoryProject).Assembly.Location), passed = Cases.Count - _failed, failed = _failed, cases = Cases,
            scope = "Actual WPF new-course dialog/routed command, independent files, mapped existing variable authoring, guarded direct slide-trigger ordering, explicit opt-in relative TimelineEnd preview dispatch/rejection, cancellation, draft/leave/error guards, tabs and minimum layout. Native round trip and rendering fidelity are separately reported." };
        CorpusPaths.WriteAllText(Path.Combine(root, "docs/new-project-ui-check-results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        Set(window, "_allowClose", true); window.Close(); app.Shutdown(); if (_failed == 0) Directory.Delete(temporary, true); Console.WriteLine(JsonSerializer.Serialize(report)); return _failed == 0 ? 0 : 1;
    }
    private static void Set(MainWindow w, string n, object v) => typeof(MainWindow).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(w, AuditSeam(v));
    // Round 86: every dialog a check opens through a Func<TDialog, bool?> seam is swept once before the check sees it.
    private static readonly HashSet<string> AuditedDialogs = new(StringComparer.Ordinal);
    private static readonly List<string> SeamFindings = new();
    private static object AuditSeam(object v)
    {
        if (v is not Delegate d || d.Method.DeclaringType?.Assembly == typeof(MainWindow).Assembly) return v;
        var t = d.GetType();
        if (!t.IsGenericType || t.GetGenericTypeDefinition() != typeof(Func<,>) || t.GetGenericArguments()[1] != typeof(bool?) || !typeof(Window).IsAssignableFrom(t.GetGenericArguments()[0])) return v;
        return typeof(NewProjectUIChecks).GetMethod(nameof(WrapSeam), BindingFlags.Static | BindingFlags.NonPublic)!.MakeGenericMethod(t.GetGenericArguments()[0]).Invoke(null, [v])!;
    }
    private static Func<T, bool?> WrapSeam<T>(Func<T, bool?> inner) where T : Window => dialog => { if (!dialog.IsVisible) AuditDialog(dialog, false, SeamFindings); return inner(dialog); };
    private static StoryGroup AuditGroup()
    {
        var group = new StoryGroup();
        foreach (var (name, value) in new (string, object)[] { ("Name", "Audit group"), ("X", 10.0), ("Y", 20.0), ("Width", 200.0), ("Height", 100.0), ("CanMove", true) }) typeof(StoryGroup).GetProperty(name)!.SetValue(group, value);
        return group;
    }
    private static bool ReadableName(string? s) => s != null && s.Trim().Length >= 2 && !s.Contains(" { ", StringComparison.Ordinal) && !s.StartsWith("System.", StringComparison.Ordinal) && !s.StartsWith("TramaRamo.", StringComparison.Ordinal);
    private static void AuditDialog(Window dialog, bool close, List<string> found)
    {
        var label = dialog.GetType().Name; AuditedDialogs.Add(label); var wasVisible = dialog.IsVisible;
        IEnumerable<DependencyObject> Tree() => new DependencyObject[] { dialog }.Concat(Descendants(dialog));
        try
        {
            if (!wasVisible) { dialog.ShowActivated = false; dialog.ShowInTaskbar = false; dialog.WindowStartupLocation = WindowStartupLocation.Manual; dialog.Left = -30000; dialog.Top = -30000; dialog.Show(); }
            dialog.UpdateLayout(); var f = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => f.Continue = false)); Dispatcher.PushFrame(f);
            if (string.IsNullOrWhiteSpace(dialog.Title)) found.Add(label + ": no title");
            var controls = Tree().OfType<Control>().Where(c => c.Focusable && c.IsTabStop && c.IsVisible && c is not ListBoxItem and not ComboBoxItem and not TreeViewItem and not ScrollViewer and not Window)
                .Select(c => (Control: c, Name: System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(c)?.GetName())).ToArray();
            foreach (var (c, name) in controls)
            {
                if (!ReadableName(name)) found.Add($"{label}: {c.GetType().Name} [{(c as ContentControl)?.Content ?? (c as TextBox)?.Text}] reads \"{name}\"");
                else if (c.ActualWidth < 1 || c.ActualHeight < 1) found.Add($"{label}: {c.GetType().Name} \"{name}\" takes focus but has no size");
            }
            foreach (var same in controls.Where(x => ReadableName(x.Name)).GroupBy(x => x.Name!.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
                found.Add($"{label}: {same.Count()} controls read \"{same.Key}\" ({string.Join(", ", same.Select(x => x.Control.GetType().Name))})");
            if (!Tree().OfType<Button>().Any(b => b.IsCancel && b.IsVisible)) found.Add(label + ": no visible Cancel or Close button answers Esc");
            List<DependencyObject>? tabbed = null;
            try { tabbed = TabSequence(dialog); } catch (Exception) when (!close) { } // WPF's internal Tab walk can fail on a seam dialog mid-check; round 74 builds every one directly too
            if (tabbed != null)
                // The internal walk, run on a window that was never activated, skips the text part of an editable ComboBox (round 86 note); live Tab reaches it.
                foreach (var (c, name) in controls.Where(x => x.Control.IsEnabled && !tabbed.Contains(x.Control) && !(x.Control.TemplatedParent is DependencyObject owner && tabbed.Contains(owner)) && x.Control.TemplatedParent is not ComboBox { IsEditable: true })) found.Add($"{label}: {c.GetType().Name} \"{name}\" cannot be reached with Tab");
            foreach (var list in Tree().OfType<ItemsControl>().Where(l => l.IsVisible && l is not TreeViewItem and not MenuItem))
                foreach (var item in list.Items.Cast<object>().Where(i => i is not UIElement))
                {
                    var text = item.ToString(); var path = list.DisplayMemberPath; var shown = string.IsNullOrEmpty(path) || item is string ? text : item.GetType().GetProperty(path)?.GetValue(item)?.ToString();
                    if (!ReadableName(text) || shown == null || !text!.Contains(shown, StringComparison.Ordinal)) { found.Add($"{label}: {list.GetType().Name} {AutomationProperties.GetName(list)} item shows \"{shown}\" but reads \"{text}\""); break; }
                }
        }
        catch (Exception ex) { found.Add(label + ": could not be audited: " + (ex.InnerException ?? ex).GetType().Name + " " + (ex.InnerException ?? ex).Message + " " + (ex.InnerException ?? ex).StackTrace?.Split('\n').FirstOrDefault()?.Trim()); }
        finally { if (close) dialog.Close(); else if (!wasVisible) dialog.Hide(); }
    }
    private static T Field<T>(MainWindow w, string n) => (T)typeof(MainWindow).GetField(n, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(w)!;
    private static List<DependencyObject> TabSequence(Window w)
    {
        // WPF's own Tab algorithm (internal), so the order is checked without needing keyboard focus in an active window.
        var navigation = typeof(KeyboardNavigation);
        var current = navigation.GetProperty("Current", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        var next = navigation.GetMethod("GetNextTab", BindingFlags.NonPublic | BindingFlags.Instance, null, [typeof(DependencyObject), typeof(DependencyObject), typeof(bool)], null)!;
        var list = new List<DependencyObject>(); DependencyObject? e = null;
        for (var i = 0; i < 200; i++) { e = (DependencyObject?)next.Invoke(current, [e, w, false]); if (e == null || list.Contains(e)) break; list.Add(e); }
        return list;
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var item in Descendants(child)) yield return item; }
    }
    private static bool IsInside(DependencyObject ancestor, DependencyObject item) { for (DependencyObject? d = item; d != null; d = VisualTreeHelper.GetParent(d)) if (ReferenceEquals(d, ancestor)) return true; return false; }
    private static T Private<T>(object owner, string name) => (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;
    private static object? Invoke(object owner, string name, params object?[] values) => owner.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(owner, values);
    private static object? Call(MainWindow w, string n, params object?[] v) => typeof(MainWindow).GetMethod(n, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(w, v);
    private static T Control<T>(MainWindow w, string n) where T : class => (T)w.FindName(n);
    private static string Hash(string p) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p)));
    private static void Require(bool b, string m) { if (!b) throw new InvalidDataException(m); }
    private static void Check(string n, Action a)
    {
        try { a(); Cases.Add(new { name = n, passed = true }); }
        catch (Exception e)
        {
            _failed++; object? context = null;
            try
            {
                if (_observedWindow is { } window)
                {
                    var project = Field<StoryProject>(window,"_project");
                    var error = Control<TextBlock>(window,"ErrorText").Text;
                    context = new { slides = project?.Slides.Count, pending_changes = project?.PendingChanges,
                        can_undo = project?.CanUndo, can_redo = project?.CanRedo,
                        variable_names = project?.Variables.Select(variable=>variable.Name).Take(256).ToArray(),
                        selected_layer = Field<string>(window,"_layerId"),
                        error_banner_visible = Control<Border>(window,"ErrorBanner").Visibility.ToString(),
                        error_title = Control<TextBlock>(window,"ErrorTitle").Text,
                        error_text = error.Length > 4000 ? error[..4000] : error };
                }
            }
            catch (Exception diagnosticError) { context = new { diagnostic_error = diagnosticError.Message }; }
            Cases.Add(new { name = n, passed = false, detail = e.ToString(), context });
        }
    }
    private static void Wait(Func<bool> done)
    {
        var frame = new DispatcherFrame(); var clock = System.Diagnostics.Stopwatch.StartNew(); var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => { if (done() || clock.Elapsed > TimeSpan.FromSeconds(30)) frame.Continue = false; }; timer.Start(); try { Dispatcher.PushFrame(frame); } finally { timer.Stop(); } Require(done(), "Asynchronous new project did not complete");
    }
    private static void Layout(Window w) { var c = (FrameworkElement)w.Content; c.Measure(new Size(w.Width, w.Height)); c.Arrange(new Rect(0, 0, w.Width, w.Height)); c.UpdateLayout(); var f = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => f.Continue = false)); Dispatcher.PushFrame(f); c.UpdateLayout(); }
    private static void Capture(Window w, int width, int height, string path)
    {
        w.Width = width; w.Height = height; Layout(w); var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render((Visual)w.Content); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap)); using var stream = File.Create(path); png.Save(stream);
    }
}
