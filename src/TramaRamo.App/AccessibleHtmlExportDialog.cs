using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class AccessibleHtmlExportDialog : Window
{
    private sealed record SlideChoice(StorySlide Slide)
    {
        public string Display => Slide.SceneName + " | " + Slide.Name;
        public override string ToString() => Display;
    }

    private sealed record DescriptionRequest(StoryHtmlDescriptionKey Key, StoryAccessibilityInventory Item)
    {
        public string Display => (string.IsNullOrWhiteSpace(Item.ObjectName) ? Item.ObjectKind : Item.ObjectName)
            + " | " + (Item.HasMappedImage ? "image" : "nontext object");
        public override string ToString() => Display;
    }

    private readonly StoryProject _project;
    private readonly Func<string?> _pickParentDirectory;
    private readonly Dictionary<StoryHtmlDescriptionKey, string> _descriptions = new();
    private readonly List<TextBox> _descriptionEditors = [];
    private bool _completed;

    public ListBox SlideList { get; } = new() { SelectionMode = SelectionMode.Multiple, DisplayMemberPath = "Display", MinHeight = 150 };
    public StackPanel DescriptionPanel { get; } = new();
    public TextBox CourseTitleBox { get; } = new() { MaxLength = 255 };
    public TextBox BaseNameBox { get; } = new() { MaxLength = 80 };
    public CheckBox CreatePlayerCheck { get; } = new() { Content = "Also create progressive keyboard-navigation player", IsChecked = true };
    public CheckBox CreatePlayerArchiveCheck { get; } = new() { Content = "Also create deterministic portable player ZIP", IsChecked = false };
    public CheckBox CreateScormCheck { get; } = new() { Content = "Also create resume-aware SCORM 1.2 runtime and ZIP", IsChecked = false };
    public TextBlock ScopeHelp { get; } = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkSlateGray };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Firebrick };
    public Button ExportButton { get; } = new() { Content = "Choose parent folder and export", Padding = new Thickness(14, 8, 14, 8), IsDefault = true };
    public string? CompletedStaticDirectory { get; private set; }
    public string? CompletedPlayerDirectory { get; private set; }
    public string? CompletedPlayerArchive { get; private set; }
    public string? CompletedScormRuntimeDirectory { get; private set; }
    public string? CompletedScormArchive { get; private set; }

    public AccessibleHtmlExportDialog(StoryProject project, Func<string?>? pickParentDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(project); _project = project;
        _pickParentDirectory = pickParentDirectory ?? PickParentDirectory;
        Title = "TramaRamo | Accessible HTML export"; Width = 780; Height = 760; MinWidth = 620; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        var choices = project.Scenes.Where(scene => !scene.IsQuestionBank)
            .SelectMany(scene => scene.Slides).GroupBy(slide => slide.PartName, StringComparer.Ordinal)
            .Where(group => group.Count() == 1).Select(group => new SlideChoice(group.Single())).Take(256).ToArray();
        SlideList.ItemsSource = choices;
        BaseNameBox.Text = SafeBaseName(project.Title);
        var storedTitle = project.CanEditProjectMetadata() ? project.GetProjectMetadata().Title : null;
        CourseTitleBox.Text = string.IsNullOrWhiteSpace(storedTitle) ? project.Title : storedTitle;
        AutomationProperties.SetName(CourseTitleBox, "Accessible HTML course title");
        AutomationProperties.SetHelpText(CourseTitleBox, "Starts with the stored course title when available, otherwise the project filename. Editing this export title does not change the project title or filename.");
        AutomationProperties.SetName(SlideList, "Regular slides to include in accessible HTML export");
        AutomationProperties.SetHelpText(SlideList, "Choose one to 256 regular-scene slides. Question banks and ambiguous ownership are excluded.");
        AutomationProperties.SetName(BaseNameBox, "New accessible HTML folder base name");
        AutomationProperties.SetHelpText(BaseNameBox, "Creates new base-name-static and, when selected, base-name-player folders. Existing folders are never replaced.");
        AutomationProperties.SetName(CreatePlayerCheck, "Create progressive keyboard-navigation player folder");
        AutomationProperties.SetHelpText(CreatePlayerCheck, "Creates a second verified local folder with the exact TramaRamo progressive-navigation runtime. It does not launch or publish the folder.");
        AutomationProperties.SetName(CreatePlayerArchiveCheck, "Create deterministic portable accessible-player ZIP");
        AutomationProperties.SetHelpText(CreatePlayerArchiveCheck, "Packages the independently verified player folder into a fresh deterministic local ZIP and preflights it through owned temporary extraction. It does not launch, upload or publish.");
        AutomationProperties.SetName(CreateScormCheck, "Create resume-aware SCORM 1.2 runtime folder and ZIP");
        AutomationProperties.SetHelpText(CreateScormCheck, "Creates a verified local resume-aware SCO runtime and deterministic preflighted ZIP. It does not launch an LMS, upload, publish or claim schema conformance.");
        AutomationProperties.SetName(DescriptionPanel, "Required accessible object descriptions");
        AutomationProperties.SetHelpText(ValidationText, "Accessible HTML export status"); // not Name: a live region is announced by its name, which must stay its text
        AutomationProperties.SetLiveSetting(ValidationText, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(ExportButton, "Choose parent folder and create verified accessible HTML output");
        AutomationProperties.SetHelpText(ExportButton, "Writes only new local folders after validation. Existing output is not replaced and no browser, network, upload or publication action occurs.");

        var root = new Grid { Margin = new Thickness(22) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new StackPanel();
        heading.Children.Add(new TextBlock { Text = "Accessible HTML export", FontSize = 22, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(new TextBlock { Text = "Create verified local output from an explicit regular-slide scope. TramaRamo never overwrites a folder, launches a browser, uploads files or publishes a course from this workflow.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 9) });
        heading.Children.Add(ScopeHelp); Grid.SetRow(heading, 0); root.Children.Add(heading);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 12, 0, 0) };
        var body = new StackPanel();
        body.Children.Add(new Label { Content = "Export course _title", Target = CourseTitleBox, Padding = new Thickness(0, 0, 0, 4) });
        body.Children.Add(CourseTitleBox);
        CourseTitleBox.Margin = new Thickness(0, 0, 0, 12);
        body.Children.Add(new TextBlock { Text = "REGULAR SLIDES", FontWeight = FontWeights.SemiBold, FontSize = 11 });
        body.Children.Add(SlideList);
        var scopeButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 12) };
        var selectAll = new Button { Content = "Select all", Padding = new Thickness(9, 5, 9, 5) };
        var clear = new Button { Content = "Clear", Padding = new Thickness(9, 5, 9, 5) };
        selectAll.Click += (_, _) => SlideList.SelectAll(); clear.Click += (_, _) => SlideList.UnselectAll();
        scopeButtons.Children.Add(selectAll); scopeButtons.Children.Add(clear); body.Children.Add(scopeButtons);
        body.Children.Add(new TextBlock { Text = "REQUIRED DESCRIPTIONS", FontWeight = FontWeights.SemiBold, FontSize = 11 });
        body.Children.Add(new TextBlock { Text = "Images and included nontext objects require an explicit 1–500 character description. Object names are never used as alt text.", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkSlateGray, Margin = new Thickness(0, 4, 0, 7) });
        body.Children.Add(DescriptionPanel);
        body.Children.Add(new TextBlock { Text = "NEW FOLDER BASE NAME", FontWeight = FontWeights.SemiBold, FontSize = 11, Margin = new Thickness(0, 13, 0, 4) });
        body.Children.Add(BaseNameBox); CreatePlayerCheck.Margin = new Thickness(0, 9, 0, 0); body.Children.Add(CreatePlayerCheck);
        CreatePlayerArchiveCheck.Margin = new Thickness(20, 4, 0, 0); body.Children.Add(CreatePlayerArchiveCheck);
        CreateScormCheck.Margin = new Thickness(0, 6, 0, 0); body.Children.Add(CreateScormCheck);
        scroll.Content = body; Grid.SetRow(scroll, 1); root.Children.Add(scroll);

        var footer = new StackPanel(); footer.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(new Button { Content = "Close", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        buttons.Children.Add(ExportButton); footer.Children.Add(buttons); Grid.SetRow(footer, 2); root.Children.Add(footer); Content = root;

        SlideList.SelectionChanged += (_, _) => RefreshRequirements();
        BaseNameBox.TextChanged += (_, _) => RefreshValidity();
        CreatePlayerCheck.Checked += (_, _) => RefreshValidity(); CreatePlayerCheck.Unchecked += (_, _) => RefreshValidity();
        CreatePlayerArchiveCheck.Checked += (_, _) => { CreatePlayerCheck.IsChecked = true; RefreshValidity(); };
        CreatePlayerArchiveCheck.Unchecked += (_, _) => RefreshValidity();
        CreateScormCheck.Checked += (_, _) => RefreshValidity(); CreateScormCheck.Unchecked += (_, _) => RefreshValidity();
        ExportButton.Click += (_, _) => TryExport();
        CourseTitleBox.TextChanged += (_, _) => RefreshValidity();
        RefreshRequirements();
    }

    private void RefreshRequirements()
    {
        DescriptionPanel.Children.Clear(); _descriptionEditors.Clear();
        var selected = SelectedParts();
        var inventory = _project.GetAccessibilityInventory().Where(item => selected.Contains(item.SlidePartName)
            && item.LayerId.Length == 0 && item.Inclusion != StoryAccessibilityInclusion.Excluded).ToArray();
        var unresolved = inventory.Where(item => item.Inclusion == StoryAccessibilityInclusion.Unspecified).ToArray();
        var requests = inventory.Where(item => item.HasMappedImage || !item.HasMappedText)
            .Select(item => new DescriptionRequest(new(item.SlidePartName, "", item.ObjectId), item)).ToArray();
        foreach (var request in requests)
        {
            DescriptionPanel.Children.Add(new TextBlock { Text = request.Item.SlideName + " | " + request.Display, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 3) });
            var editor = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxLength = 500, MinHeight = 54, Text = _descriptions.GetValueOrDefault(request.Key, ""), Tag = request };
            AutomationProperties.SetName(editor, "Accessible description for " + request.Item.SlideName + " | " + request.Display);
            AutomationProperties.SetHelpText(editor, "Required explicit description. The source object name is shown only for identification and is not copied as alt text.");
            editor.TextChanged += (_, _) => { _descriptions[request.Key] = editor.Text; RefreshValidity(); };
            _descriptionEditors.Add(editor); DescriptionPanel.Children.Add(editor);
        }
        if (requests.Length == 0) DescriptionPanel.Children.Add(new TextBlock { Text = selected.Count == 0 ? "Select slides to discover required descriptions." : "No included image or nontext description is required for this scope.", Foreground = Brushes.DarkSlateGray, TextWrapping = TextWrapping.Wrap });
        ScopeHelp.Text = selected.Count == 0 ? "No slides selected."
            : unresolved.Length > 0 ? $"{Counted.Of(selected.Count, "slide", "slides")} selected. {Counted.Of(unresolved.Length, "direct object still has", "direct objects still have")} unspecified inclusion; close this dialog and resolve each in Properties before export."
            : $"{Counted.Of(selected.Count, "slide", "slides")} selected | {Counted.Of(requests.Length, "explicit description", "explicit descriptions")} required.";
        ScopeHelp.Foreground = unresolved.Length > 0 ? Brushes.Firebrick : Brushes.DarkSlateGray;
        RefreshValidity();
    }

    private HashSet<string> SelectedParts() => SlideList.SelectedItems.Cast<SlideChoice>()
        .Select(choice => choice.Slide.PartName).ToHashSet(StringComparer.Ordinal);

    private void RefreshValidity()
    {
        if (_completed) { ExportButton.IsEnabled = false; return; }
        var selected = SelectedParts();
        var unresolved = _project.GetAccessibilityInventory().Any(item => selected.Contains(item.SlidePartName)
            && item.LayerId.Length == 0 && item.Inclusion == StoryAccessibilityInclusion.Unspecified);
        var validTitle = true;
        try { new StoryNewProjectOptions { Title = CourseTitleBox.Text }.Validate(); }
        catch (Exception error) when (error is ArgumentException or System.Xml.XmlException) { validTitle = false; }
        ExportButton.IsEnabled = validTitle && selected.Count is >= 1 and <= 256 && !unresolved && ValidBaseName(BaseNameBox.Text)
            && _descriptionEditors.All(editor => !string.IsNullOrWhiteSpace(editor.Text) && editor.Text.Length <= 500);
    }

    public bool TryExport()
    {
        if (!ExportButton.IsEnabled) { ValidationText.Text = "Enter a valid course title and folder name, choose slides, resolve unspecified inclusion, and complete every required description."; return false; }
        string? parent;
        try { parent = _pickParentDirectory(); }
        catch (Exception error) { ValidationText.Text = "Could not choose the export parent: " + error.Message; return false; }
        if (string.IsNullOrWhiteSpace(parent)) { ValidationText.Foreground = Brushes.DarkSlateGray; ValidationText.Text = "Export canceled. Nothing was written."; return false; }
        string? writtenStaticDirectory = null; string? writtenPlayerDirectory = null; string? writtenPlayerArchive = null; string? writtenScormRuntime = null; string? writtenScormArchive = null;
        try
        {
            parent = Path.GetFullPath(parent); if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("Choose an existing local parent folder.");
            var baseName = BaseNameBox.Text.Trim(); var staticDirectory = Path.Combine(parent, baseName + "-static");
            var playerDirectory = Path.Combine(parent, baseName + "-player");
            var playerArchive = Path.Combine(parent, baseName + "-player.zip");
            var scormRuntimeDirectory = Path.Combine(parent, baseName + "-scorm-runtime");
            var scormArchive = Path.Combine(parent, baseName + "-scorm12.zip");
            if (Directory.Exists(staticDirectory) || File.Exists(staticDirectory)
                || CreatePlayerCheck.IsChecked == true && (Directory.Exists(playerDirectory) || File.Exists(playerDirectory))
                || CreatePlayerArchiveCheck.IsChecked == true && (Directory.Exists(playerArchive) || File.Exists(playerArchive))
                || CreateScormCheck.IsChecked == true && (Directory.Exists(scormRuntimeDirectory) || File.Exists(scormRuntimeDirectory)
                    || Directory.Exists(scormArchive) || File.Exists(scormArchive)))
                throw new IOException("One of the requested output names already exists. Choose another base name or parent folder.");
            var scope = SlideList.SelectedItems.Cast<SlideChoice>().Select(choice => choice.Slide).ToArray();
            var required = _descriptionEditors.Select(editor => (Request: (DescriptionRequest)editor.Tag, Text: editor.Text.Trim()))
                .ToDictionary(item => item.Request.Key, item => item.Text);
            var plan = _project.CreateAccessibleHtmlExportPlan(scope, required, CourseTitleBox.Text);
            if (plan.HasUnresolvedInclusion) throw new InvalidOperationException("Resolve every object inclusion decision before export.");
            var written = _project.WriteAccessibleHtmlExport(plan, staticDirectory);
            writtenStaticDirectory = written.Destination;
            var verified = StoryHtmlExportVerifier.Verify(written.Destination);
            if (verified.SlideCount != plan.Slides.Count) throw new InvalidDataException("The verified static output lost the planned slide count.");
            CompletedStaticDirectory = written.Destination;
            if (CreatePlayerCheck.IsChecked == true)
            {
                var playerPlan = StoryHtmlPlayerPackaging.CreatePlan(written.Destination, StoryHtmlPlayerRuntime.GetScript());
                var player = StoryHtmlPlayerPackagingWriter.WriteFresh(playerPlan, playerDirectory);
                writtenPlayerDirectory = player.DestinationDirectory;
                var playerVerified = StoryHtmlPlayerVerifier.Verify(player.DestinationDirectory);
                if (playerVerified.SlideCount != plan.Slides.Count) throw new InvalidDataException("The verified player output lost the planned slide count.");
                CompletedPlayerDirectory = player.DestinationDirectory;
                if (CreatePlayerArchiveCheck.IsChecked == true)
                {
                    var portable = StoryHtmlPlayerArchive.WriteFresh(player.DestinationDirectory, playerArchive);
                    writtenPlayerArchive = portable.ArchivePath;
                    var portableVerification = StoryHtmlPlayerArchive.Verify(portable.ArchivePath);
                    if (portableVerification.Sha256 != portable.Sha256 || portableVerification.Player.SlideCount != plan.Slides.Count)
                        throw new InvalidDataException("The independently preflighted player ZIP lost its exact bytes or slide count.");
                    CompletedPlayerArchive = portable.ArchivePath;
                }
            }
            if (CreateScormCheck.IsChecked == true)
            {
                var identifier = ScormIdentifier(baseName);
                var packagePlan = StoryScorm12Packaging.CreatePlan(written.Destination, identifier, plan.Title);
                var scoPlan = StoryScorm12Packaging.CreateScoExportPlan(packagePlan, StoryScorm12Packaging.GetRuntimeScript());
                var integration = StoryScorm12Packaging.CreateResumeIntegrationPlan(scoPlan, StoryScorm12Packaging.GetLocationScript());
                var bootstrap = StoryScorm12Packaging.RenderResumeBootstrap(integration);
                var outputPlan = StoryScorm12Packaging.CreateResumeOutputPlan(integration, bootstrap);
                var metadata = StoryScorm12Packaging.RenderResumeRuntimeMetadata(outputPlan);
                var runtime = StoryScorm12Packaging.WriteResumeOutput(outputPlan, metadata, scormRuntimeDirectory);
                writtenScormRuntime = runtime.DestinationDirectory;
                var runtimeVerification = StoryScorm12Packaging.VerifyResumeOutput(runtime.DestinationDirectory);
                var resumePackage = StoryScorm12Packaging.CreateResumePackagePlan(runtimeVerification.Directory);
                var archive = StoryScorm12Packaging.WriteResumeArchive(resumePackage, scormArchive);
                writtenScormArchive = archive.DestinationPath;
                var archiveVerification = StoryScorm12Packaging.VerifyResumeArchive(archive.DestinationPath);
                if (archiveVerification.ArchiveSha256 != archive.Sha256 || archiveVerification.Runtime.CourseIdentifier != identifier)
                    throw new InvalidDataException("The independently preflighted SCORM archive lost its exact identity or bytes.");
                CompletedScormRuntimeDirectory = runtime.DestinationDirectory; CompletedScormArchive = archive.DestinationPath;
            }
            _completed = true; ExportButton.IsEnabled = false; ValidationText.Foreground = Brushes.DarkGreen;
            var completed = new[] { CompletedStaticDirectory, CompletedPlayerDirectory, CompletedPlayerArchive, CompletedScormRuntimeDirectory, CompletedScormArchive }.Where(path => path != null).Select(path => path!);
            ValidationText.Text = "Created and independently verified the requested local output. Nothing was launched, uploaded or published: " + string.Join(" | ", completed);
            return true;
        }
        catch (Exception error)
        {
            if (CompletedStaticDirectory != null) { _completed = true; ExportButton.IsEnabled = false; }
            ValidationText.Foreground = Brushes.Firebrick;
            ValidationText.Text = writtenScormArchive != null
                ? "The SCORM archive was written but did not pass independent preflight. Nothing was launched, uploaded or published: " + writtenScormArchive + " | " + error.Message
                : writtenScormRuntime != null
                    ? "The SCORM runtime folder was written but the complete archive workflow did not finish. Nothing was launched, uploaded or published: " + writtenScormRuntime + " | " + error.Message
                : writtenPlayerArchive != null
                    ? "The portable player ZIP was written but did not pass independent preflight. Nothing was launched, uploaded or published: " + writtenPlayerArchive + " | " + error.Message
                : writtenPlayerDirectory != null
                ? "The static folder was verified, but the player folder was written without passing independent verification. Neither was launched or published: " + writtenPlayerDirectory + " | " + error.Message
                : CompletedStaticDirectory != null
                    ? "The static folder was created and verified, but the optional player folder was not completed: " + error.Message + " | Static output: " + CompletedStaticDirectory
                    : writtenStaticDirectory != null
                        ? "The static folder was written but did not pass independent verification. It was not launched or published: " + writtenStaticDirectory + " | " + error.Message
                        : "Could not create accessible HTML output: " + error.Message;
            return false;
        }
    }

    private static string? PickParentDirectory()
    {
        using var picker = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Choose an existing parent for new TramaRamo accessible HTML folders",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        return picker.ShowDialog() == System.Windows.Forms.DialogResult.OK ? picker.SelectedPath : null;
    }

    private static bool ValidBaseName(string value)
    {
        value = value.Trim();
        return value.Length is >= 1 and <= 80 && value is not "." and not ".."
            && value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    }

    private static string SafeBaseName(string value)
    {
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var result = new string(value.Trim().Select(character => invalid.Contains(character) ? '-' : character).ToArray()).Trim(' ', '.');
        if (result.Length > 60) result = result[..60].TrimEnd(' ', '.');
        return string.IsNullOrWhiteSpace(result) ? "TramaRamo-course" : result;
    }

    private static string ScormIdentifier(string value)
    {
        var converted = new string(value.Select(character => character <= 127
            && (char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-') ? character : '_').ToArray());
        if (converted.Length > 100) converted = converted[..100];
        if (converted.Length == 0 || !(char.IsAsciiLetter(converted[0]) || converted[0] == '_')) converted = "StoryCanvas_" + converted;
        return converted;
    }
}
