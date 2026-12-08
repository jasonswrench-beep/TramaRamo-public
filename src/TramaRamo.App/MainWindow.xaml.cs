using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml;
using Microsoft.Win32;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow : Window
{
    private StoryProject? _project;
    private StorySlide? _slide;
    private StoryObject? _object;
    private string _layerId = "";
    private int _runIndex = -1;
    private bool _loading;
    private bool _editorDirty, _boundsDirty, _nameDirty;
    private bool _busy, _allowClose, _confirmingClose;
    private bool _treeFilterActive;
    private long _operationSerial;
    private long _navigationSerial;
    private CancellationTokenSource? _openCancellation;
    private string? _lastCopyPath;
    private readonly Dictionary<string, BitmapSource?> _images = new(StringComparer.Ordinal);
    private readonly Dictionary<string, TreeViewItem> _slideItems = new(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> _expandedScenes = new(StringComparer.Ordinal);
    private readonly DispatcherTimer _searchDebounce = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private static readonly Brush Teal = new SolidColorBrush(Color.FromRgb(47, 59, 51));
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(31, 42, 34));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(100, 116, 136));
    private bool HasDrafts => _editorDirty || _boundsDirty || _nameDirty;
    private bool HasUnsavedChanges => HasDrafts || _project?.IsDirty == true;

    private sealed record LayerChoice(string Id, string Name)
    {
        public override string ToString() => Name;
    }
    private sealed record ObjectChoice(StoryObject Item)
    {
        public string Title => string.IsNullOrWhiteSpace(Item.Name) ? Item.Kind : Item.Name;
        public string Display => $"{Title} | {Item.Kind}\n{Shorten(Item.Text, 150)}";
        public override string ToString() => $"{Title}, {Item.Kind}";
    }
    private sealed record RunChoice(StoryTextRun? Run)
    {
        public int Index => Run?.Index ?? -1;
        public string Display => Run is null ? "Whole object (keep formatting)" : $"{Run.Index + 1}. {Shorten(Run.Text.Replace('\r', ' ').Replace('\n', ' '), 44)}";
        public override string ToString() => Display;
    }
    private sealed record MediaChoice(StoryMedia Item)
    {
        public string Display => $"{Item.Name}\n{FormatBytes(Item.Size)}";
        public override string ToString() => $"{Item.Name}, {FormatBytes(Item.Size)}";
    }
    private sealed record DraftSnapshot(string? SlidePart, string? ObjectId, string LayerId, int RunIndex,
        string Text, string X, string Y, string Width, string Height, string SlideName,
        bool TextDirty, bool BoundsDirty, bool NameDirty);

    public MainWindow()
    {
        DialogFocus.Register();
        InitializeComponent();
        InitializeMediaPictureCreationControl();
        _reviewRecoveries = () => Recover_Click(this, new RoutedEventArgs());
        InitializeRecoverySnapshotTimer();
        Activated += (_,_) => RefreshObjectClipboard();
        _searchDebounce.Tick += (_, _) => { _searchDebounce.Stop(); if (!_busy) RebuildSlideTree(); };
        SetWorkspaceMode(true);
        SetObject(null);
        UpdateChrome();
    }

    public async void OpenProject(string path) => await OpenProjectAsync(path);

    public async Task OpenProjectAsync(string path)
    {
        if (_busy || !await ConfirmLeaveAsync()) return;
        var cancellation = new CancellationTokenSource();
        _openCancellation = cancellation;
        var serial = ++_operationSerial;
        SetBusy(true, "Opening your project", $"Reading the package and building scenes and slides.\n{Path.GetFileName(path)}", true);
        ErrorBanner.Visibility = Visibility.Collapsed;
        try
        {
            // Core parsing runs away from the UI thread. Cancellation discards
            // the result; the read-only parser finishes disposing its streams.
            var project = await Task.Run(() => StoryProject.Open(path));
            if (cancellation.IsCancellationRequested || serial != _operationSerial) return;
            ApplyProject(project);
            SetStatus($"Opened {Counted.Of(project.Slides.Count, "slide", "slides")}. {Counted.Of(project.Warnings.Count, "compatibility notice", "compatibility notices")}; use Project report for details.");
        }
        catch (Exception error)
        {
            if (!cancellation.IsCancellationRequested && serial == _operationSerial)
                ShowError("Could not open this project", error, path);
        }
        finally
        {
            cancellation.Dispose();
            if (serial == _operationSerial) { _openCancellation = null; SetBusy(false); }
        }
    }

    private void ApplyProject(StoryProject project)
    {
        _loading = true;
        try
        {
            _project = project; _slide = null; _object = null;
            _statePreviewPart = _statePreviewObjectId = _statePreviewName = null; _statePreviewLayer = "";
            ResetOpenSlideTabs();
            // The same clipboard can span projects, but paste offsets belong
            // to the current destination session, even for identical part names.
            _clipboardPasteCount = 0; _clipboardPasteScope = "";
            _layerId = ""; _runIndex = -1;
            _editorDirty = _boundsDirty = _nameDirty = false;
            _lastCopyPath = null;
            _images.Clear(); _cachedImageBytes = 0; _expandedScenes.Clear();
            SearchBox.Text = "";
            ReferenceCheck.IsChecked = false;
            Welcome.Visibility = Visibility.Collapsed;
            ProjectTitle.Text = project.Title; ProjectSubtitle.Text = project.FilePath;
            RefreshProjectMedia();
            RefreshVariables();
            _fitView = true;
            RefreshProject();
            SetWorkspaceMode(true);
        }
        finally { _loading = false; _resettingSlideTabs = false; RefreshOpenSlideTabs(); }
    }

    private async void Open_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var picker = new OpenFileDialog { Title = "Open a Storyline project", Filter = "Storyline project (*.story)|*.story|All files (*.*)|*.*", CheckFileExists = true };
        if (picker.ShowDialog(this) == true) await OpenProjectAsync(picker.FileName);
    }

    private void SetBusy(bool busy, string title = "", string detail = "", bool canCancel = false)
    {
        _busy = busy;
        BusyTitle.Text = title; BusyDetail.Text = detail;
        CancelBusyButton.Content = _imageImportCancellation is not null ? "Cancel image import" : "Cancel opening";
        System.Windows.Automation.AutomationProperties.SetName(CancelBusyButton,
            _imageImportCancellation is not null ? "Cancel current image import" : "Cancel opening project");
        CancelBusyButton.Visibility = canCancel ? Visibility.Visible : Visibility.Collapsed;
        BusyOverlay.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        WorkspaceRoot.IsEnabled = !busy;
        UpdateChrome();
        RefreshOpenSlideTabs();
        if (busy && canCancel && IsVisible) CancelBusyButton.Focus();
    }

    private void CancelBusy_Click(object sender, RoutedEventArgs e)
    {
        if (_imageImportCancellation is not null)
        {
            _imageImportCancellation.Cancel(); _imageImportCancellation = null;
            ++_operationSerial; SetBusy(false);
            SetStatus("Image import cancelled. No image was added.");
            if (IsVisible) ImportPngFileButton.Focus(); return;
        }
        if (_openCancellation is null) return;
        _openCancellation.Cancel(); _openCancellation = null;
        ++_operationSerial;
        SetBusy(false);
        SetStatus("Opening cancelled. Your current workspace is still available.");
    }

    private void RefreshProject(string? slidePart = null, string? objectId = null, string? layerId = null, int? run = null)
    {
        if (_project is null) return;
        slidePart ??= _slide?.PartName; objectId ??= _object?.Id; layerId ??= _layerId;
        var retainedSelection = _selectionSlidePart == slidePart && _selectionLayer == layerId && _selectedObjectIds.Contains(objectId ?? "") ? _selectedObjectIds.ToArray() : [];
        var previousLoading = _loading;
        _loading = true;
        try
        {
            RefreshProjectCounts();
            RefreshProjectMedia();
            RefreshVariables();
            RebuildSlideTree(slidePart);
            var selected = _project.Slides.FirstOrDefault(x => x.PartName == slidePart) ?? _project.Slides.FirstOrDefault();
            if (selected is not null)
            {
                SetSlide(selected, layerId, objectId, run ?? _runIndex);
                if (retainedSelection.Length > 1) SetObjectSelection(retainedSelection, objectId);
            }
            else
            {
                _slide = null; SetObject(null); Stage.Children.Clear(); _stageItems.Clear();
                SlideHeading.Text = "No slides in this project"; ObjectList.ItemsSource = null;
                LayerCombo.ItemsSource = null; LayerCombo.IsEnabled = false;
                SlideNameBox.Text = ""; SlideNameBox.IsEnabled = false;
                NotesBox.Text = ""; NotesStatus.Text = "Select a slide to inspect its stored notes."; HideFromMenuCheck.IsChecked = false; IncludeInSlideCountCheck.IsChecked = false; IncludeInReviewCheck.IsChecked = false; UseNextTransitionCheck.IsChecked = false; TransitionEvidenceText.Text = "Stored transition source unavailable."; AdvanceAutomaticallyCheck.IsChecked = false; RevisitModeEvidenceText.Text = "Stored revisit token unavailable."; TriggerPanel.Children.Clear();
                RefreshTriggerOrdering();
                TimelineGrid.Children.Clear(); TimelineInfo.Text = "No slides";
                ReferenceCheck.IsChecked = false; ReferenceCheck.IsEnabled = false;
            }
        }
        finally { _loading = previousLoading; }
        UpdateChrome();
    }

    private void RefreshProjectCounts()
    {
        if (_project == null) return;
        SourceVersion.Text = $"Source version {_project.AppVersion}\n{_project.EntryCount:N0} package parts";
        var scenes = _project.Scenes.Count(x=>!x.IsQuestionBank); var slides = _project.Slides.Count;
        ProjectCounts.Text = $"{scenes:N0} {(scenes==1?"scene":"scenes")} | {slides:N0} {(slides==1?"slide":"slides")}";
        var banks = _project.Scenes.Count(x=>x.IsQuestionBank);
        if (banks>0) ProjectCounts.Text += $"\n{banks:N0} question {(banks==1?"bank":"banks")}";
    }

    private void RebuildSlideTree(string? selectedPart = null)
    {
        if (_project is null) return;
        selectedPart ??= _slide?.PartName;
        var previousLoading = _loading; _loading = true;
        try
        {
            if (!_treeFilterActive)
                foreach (TreeViewItem old in SlideTree.Items)
                    if (old.Tag is string id) _expandedScenes[id] = old.IsExpanded;
            SlideTree.Items.Clear(); _slideItems.Clear();
            var query = SearchBox.Text.Trim();
            _treeFilterActive = query.Length > 0;
            var matches = 0;
            foreach (var scene in _project.Scenes)
            {
                var sceneMatch = query.Length == 0 || Contains(scene.Name, query);
                var slides = scene.Slides.Where(slide => sceneMatch || Contains(slide.Name, query) || Contains(slide.Index.ToString(), query)
                    || slide.Objects.Concat(slide.Layers.SelectMany(layer => layer.Objects)).Any(item => Contains(item.Text, query))).ToArray();
                if (slides.Length == 0) continue;
                var group = new TreeViewItem { Header = $"{(string.IsNullOrWhiteSpace(scene.Name) ? "Untitled scene" : scene.Name)} ({slides.Length})", Tag = scene.Id,
                    IsExpanded = query.Length > 0 || !_expandedScenes.TryGetValue(scene.Id, out var expanded) || expanded, FontWeight = FontWeights.SemiBold };
                foreach (var slide in slides)
                {
                    var title = $"{slide.Index:00}  {DisplaySlideName(slide)}{(slide.IsChanged ? "  *" : "")}";
                    var item = new TreeViewItem { Header = new TextBlock { Text = title, TextTrimming = TextTrimming.CharacterEllipsis }, Tag = slide,
                        FontWeight = FontWeights.Normal, ToolTip = $"{DisplaySlideName(slide)}\n{slide.PartName}" };
                    System.Windows.Automation.AutomationProperties.SetName(item, $"{slide.Index:00} {DisplaySlideName(slide)}{(slide.IsChanged ? ", changed" : "")}");
                    group.Items.Add(item); _slideItems[slide.PartName] = item;
                    if (slide.PartName == selectedPart) item.IsSelected = true;
                    matches++;
                }
                SlideTree.Items.Add(group);
            }
            SearchEmpty.Visibility = matches == 0 ? Visibility.Visible : Visibility.Collapsed;
            ClearSearchButton.Visibility = query.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            SearchSummary.Text = query.Length > 0 ? $"{matches:N0} of {Counted.Of(_project.Slides.Count, "slide", "slides")} {(matches == 1 ? "matches" : "match")}" : "Search scenes, slides, or slide text";
            RefreshWorkspaceNavigation(selectedPart);
        }
        finally { _loading = previousLoading; }
    }

    private void Search_Changed(object sender, TextChangedEventArgs e)
    {
        if (_loading || _project is null) return;
        _searchDebounce.Stop(); _searchDebounce.Start();
    }
    private void ClearSearch_Click(object sender, RoutedEventArgs e) { SearchBox.Text = ""; SearchBox.Focus(); }

    private void SetSlide(StorySlide slide, string? layerId = null, string? objectId = null, int preferredRun = 0)
    {
        ++_navigationSerial;
        var wasLoading = _loading; _loading = true;
        try
        {
            RememberSlideTabView();
            _slide = slide; _nameDirty = false;
            _layerId = layerId is not null && slide.Layers.Any(x => x.Id == layerId) ? layerId : "";
            SlideHeading.Text = $"{slide.Index:00} / {DisplaySlideName(slide)}";
            SlideNameBox.Text = slide.Name; SlideNameBox.IsEnabled = true;
            var layers = new[] { new LayerChoice("", "Base slide") }.Concat(slide.Layers.Select(x => new LayerChoice(x.Id, x.Name))).ToArray();
            LayerCombo.ItemsSource = layers; LayerCombo.SelectedItem = layers.First(x => x.Id == _layerId); LayerCombo.IsEnabled = true;
            ObjectList.ItemsSource = CurrentObjects().Select(x => new ObjectChoice(x)).ToArray();
            var item = CurrentObjects().FirstOrDefault(x => x.Id == objectId) ?? CurrentObjects().FirstOrDefault();
            if (item is not null) ObjectList.SelectedItem = ObjectList.Items.Cast<ObjectChoice>().First(x => ReferenceEquals(x.Item, item));
            SetObject(item, preferredRun);
            NotesBox.Text = slide.Notes;
            NotesStatus.Text = _project?.CanEditSlideNotes(slide) == true
                ? "This slide has one mapped plain notes element. Edit applies once and Undo restores the prior notes."
                : "Stored notes are read-only because this slide does not have one mapped direct plain notes element.";
            HideFromMenuCheck.IsChecked = slide.IsHiddenFromMenu;
            IncludeInSlideCountCheck.IsChecked = slide.IsIncludedInSlideCount;
            IncludeInReviewCheck.IsChecked = slide.IsIncludedInReview;
            UseNextTransitionCheck.IsChecked = slide.UsesNextSlideTransition;
            RefreshSlideTransitionEvidence();
            AdvanceAutomaticallyCheck.IsChecked = slide.AdvancesAutomatically;
            RefreshSlideRevisitEvidence();
            TriggerPanel.Children.Clear();
            var triggers = _layerId.Length == 0 ? slide.Triggers : slide.Layers.First(x => x.Id == _layerId).Triggers;
            foreach (var trigger in triggers) TriggerPanel.Children.Add(InfoCard(string.IsNullOrWhiteSpace(trigger.Name) ? trigger.Action : trigger.Name, $"{trigger.Event} -> {trigger.Action}\n{trigger.Summary}"));
            if (triggers.Count == 0) TriggerPanel.Children.Add(Hint("No triggers on this layer."));
            RefreshTriggerOrdering();
            RenderStage(); RenderTimeline();
            ReferenceCheck.IsEnabled = _project?.GetSlideThumbnail(slide) is not null;
            RenderReference();
            _ = PrepareSlideImagesAsync();
            SyncWorkspaceSelection();
            if (_fitView) Dispatcher.BeginInvoke(new Action(FitStage), DispatcherPriority.Loaded);
        }
        finally { _loading = wasLoading; }
        UpdateChrome();
    }

    private IReadOnlyList<StoryObject> CurrentObjects() => _slide is null ? [] : ObjectsOnLayer(_slide, _layerId);
    private static IReadOnlyList<StoryObject> ObjectsOnLayer(StorySlide slide, string layer) => layer.Length == 0 ? slide.Objects : slide.Layers.FirstOrDefault(x => x.Id == layer)?.Objects ?? [];
    private StoryObject? FindObject(string? part, string? id, string layer) => _project?.Slides.FirstOrDefault(x => x.PartName == part) is StorySlide slide ? ObjectsOnLayer(slide, layer).FirstOrDefault(x => x.Id == id) : null;

    private void SetObject(StoryObject? item, int preferredRun = 0)
    {
        if (item == null || _statePreviewPart != item.PartName || _statePreviewLayer != item.LayerId || _statePreviewObjectId != item.Id)
        {
            _statePreviewPart = _statePreviewObjectId = _statePreviewName = null; _statePreviewLayer = "";
        }
        ++_navigationSerial;
        var wasLoading = _loading; _loading = true;
        try
        {
            _object = item; _editorDirty = _boundsDirty = false; _runIndex = -1;
            if (!_applyingObjectSelection) SetSingleSelectionIds(item);
            ObjectTitle.Text = item is null ? "Select an object" : string.IsNullOrWhiteSpace(item.Name) ? item.Kind : item.Name;
            ObjectKind.Text = item is null ? "Object properties and text" : $"{item.Kind} | {Shorten(item.Id, 24)}{(!item.IsVisible ? " | initially hidden" : "")}";
            XBox.Text = item is null ? "" : Number(item.X); YBox.Text = item is null ? "" : Number(item.Y);
            WidthBox.Text = item is null ? "" : Number(item.Width); HeightBox.Text = item is null ? "" : Number(item.Height);
            XBox.IsEnabled = YBox.IsEnabled = item?.CanEditBounds == true;
            WidthBox.IsEnabled = HeightBox.IsEnabled = item?.CanResizeBounds == true;
            BoundsHelp.Text = item is null ? "Select an object to inspect its position." : item.CanEditBounds ? item.CanResizeBounds ? "Drag to move, use the corner handle to resize, or align to the slide below. Arrow keys move 1 px; Shift+arrow moves 10 px." : "Move this object with X/Y or drag. Resizing its state artwork is not available yet." : "Position is read-only for inherited or grouped content in this build.";
            StateNames.Text = item is null || item.StateNames.Count == 0 ? "No named states" : string.Join(" | ", item.StateNames);
            ObjectTextPreview.Text = item?.Text ?? "";
            var choices = item?.TextRuns.Select(x => new RunChoice(x)).ToList() ?? [];
            if (item?.CanEditFullText == true) choices.Insert(0, new RunChoice(null));
            RunCombo.ItemsSource = choices; RunCombo.IsEnabled = item?.TextRuns.Count > 0;
            if (item?.TextRuns.Count > 0)
            {
                var run = item.TextRuns.FirstOrDefault(x => x.Index == preferredRun) ?? item.TextRuns[0];
                var selectedIndex = preferredRun < 0 && item.CanEditFullText ? -1 : run.Index;
                RunCombo.SelectedItem = choices.First(x => x.Index == selectedIndex);
                if (selectedIndex < 0) SetWholeTextEditor(); else SetEditorRun(run);
            }
            else { TextEditor.Text = ""; RunStyle.Text = "No text runs on this object"; TextEditor.IsEnabled = false; }
            EditHelp.Text = item?.IsEditableText == true ? $"{item.TextSource}. Edit the whole object or choose one formatted run. New text uses formatting at the insertion point. Matching state labels follow Normal; distinct state labels keep their text." : "This object's text is read-only in this build. Existing content is preserved when saving.";
        }
        finally { _loading = wasLoading; }
        UpdateStageSelection(); UpdateChrome();
        RenderStateCards();
        RefreshSelectionInspector();
    }

    private void SetEditorRun(StoryTextRun run)
    {
        var previous = _loading; _loading = true;
        _runIndex = run.Index; TextEditor.Text = run.Text; TextEditor.IsEnabled = _object?.IsEditableText == true;
        RunStyle.Text = $"Run {run.Index + 1} of {_object?.TextRuns.Count} | {run.FontFamily} | {Number(run.FontSize)} pt{(run.Bold ? " | bold" : "")}{(run.Italic ? " | italic" : "")}";
        _editorDirty = false; _loading = previous; UpdateChrome();
    }

    private void SetWholeTextEditor()
    {
        var previous = _loading; _loading = true;
        _runIndex = -1; TextEditor.Text = _object?.Text ?? "";
        TextEditor.IsEnabled = _object?.IsEditableText == true && _object.CanEditFullText;
        RunStyle.Text = $"{_object?.TextSource} | whole object | retain surrounding formatting";
        _editorDirty = false; _loading = previous; UpdateChrome();
    }

    private DraftSnapshot CaptureDrafts() => new(_slide?.PartName, _object?.Id, _layerId, _runIndex,
        TextEditor.Text, XBox.Text, YBox.Text, WidthBox.Text, HeightBox.Text, SlideNameBox.Text, _editorDirty, _boundsDirty, _nameDirty);

    private bool ApplyDrafts(bool text = true, bool bounds = true, bool name = true)
    {
        if (_project is null || !HasDrafts) return true;
        var draft = CaptureDrafts();
        var applyText = text && draft.TextDirty; var applyBounds = bounds && draft.BoundsDirty; var applyName = name && draft.NameDirty;
        if (!applyText && !applyBounds && !applyName) return true;
        var editsApplied = 0;
        try
        {
            double x = 0, y = 0, width = 0, height = 0;
            if (applyBounds)
            {
                x = ParseNumber(draft.X); y = ParseNumber(draft.Y); width = ParseNumber(draft.Width); height = ParseNumber(draft.Height);
                if (width <= 0 || height <= 0 || new[] { x, y, width, height }.Any(v => Math.Abs(v) > 100000)) throw new ArgumentException("Position values must be between -100000 and 100000. Width and height must be greater than zero.");
                if (_object?.CanEditBounds != true) throw new NotSupportedException("This object's position is read-only.");
            }
            if (applyName && (string.IsNullOrWhiteSpace(draft.SlideName) || draft.SlideName.Length > 250)) throw new ArgumentException("Enter a slide name from 1 to 250 characters.");
            if (applyText) XmlConvert.VerifyXmlChars(draft.Text);
            if (applyName) XmlConvert.VerifyXmlChars(draft.SlideName);
            _project.RunTransaction(() =>
            {
                // Reacquire models after each mutation: Core may rebuild them.
                if (applyBounds) { _project.UpdateBounds(FindObject(draft.SlidePart, draft.ObjectId, draft.LayerId)!, x, y, width, height); editsApplied++; }
                if (applyText)
                {
                    var target = FindObject(draft.SlidePart, draft.ObjectId, draft.LayerId)!;
                    if (draft.RunIndex < 0) _project.UpdateText(target, draft.Text);
                    else _project.UpdateTextRun(target, draft.RunIndex, draft.Text);
                    editsApplied++;
                }
                if (applyName) { _project.RenameSlide(_project.Slides.First(x => x.PartName == draft.SlidePart), draft.SlideName); editsApplied++; }
            });
            ReferenceCheck.IsChecked = false;
            RefreshProject(draft.SlidePart, draft.ObjectId, draft.LayerId, draft.RunIndex);
            RestoreDrafts(draft, !applyText, !applyBounds, !applyName);
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Applied {editsApplied} {(editsApplied == 1 ? "edit" : "edits")}. Save a copy to write your changes.");
            return true;
        }
        catch (Exception error)
        {
            RefreshProject(draft.SlidePart, draft.ObjectId, draft.LayerId, draft.RunIndex);
            RestoreDrafts(draft, true, true, true);
            ShowError("Could not apply these edits", error, "The entire action was rolled back. Your drafts are still in the editor for correction.");
            return false;
        }
    }

    private void RestoreDrafts(DraftSnapshot draft, bool text, bool bounds, bool name)
    {
        var previous = _loading; _loading = true;
        if (text && draft.TextDirty && _object?.Id == draft.ObjectId && _runIndex == draft.RunIndex) TextEditor.Text = draft.Text;
        if (bounds && draft.BoundsDirty && _object?.Id == draft.ObjectId) { XBox.Text = draft.X; YBox.Text = draft.Y; WidthBox.Text = draft.Width; HeightBox.Text = draft.Height; }
        if (name && draft.NameDirty && _slide?.PartName == draft.SlidePart) SlideNameBox.Text = draft.SlideName;
        _loading = previous; RecomputeDraftFlags();
    }

    private void RecomputeDraftFlags()
    {
        _editorDirty = _object?.IsEditableText == true && (_runIndex < 0
            ? _object.CanEditFullText && NormalizeText(TextEditor.Text) != NormalizeText(_object.Text)
            : _object.TextRuns.FirstOrDefault(x => x.Index == _runIndex) is StoryTextRun run && TextEditor.Text != run.Text);
        _boundsDirty = _object?.CanEditBounds == true && (FieldChanged(XBox.Text, _object.X) || FieldChanged(YBox.Text, _object.Y) || FieldChanged(WidthBox.Text, _object.Width) || FieldChanged(HeightBox.Text, _object.Height));
        _nameDirty = _slide is not null && SlideNameBox.Text != _slide.Name;
        if (_selectedObjectIds.Count > 1) _editorDirty = _boundsDirty = false;
        UpdateChrome();
    }

    private Func<string, MessageBoxResult>? _askDraftResolution = null;

    private bool ResolveDrafts()
    {
        if (!HasDrafts) return true;
        var prompt = $"Apply your unapplied {DraftDescription()} before changing selection?\n\nYes applies the edits. No discards these drafts. Cancel keeps your current selection.";
        var choice = _askDraftResolution?.Invoke(prompt) ?? MessageBox.Show(this, prompt, "Unapplied edits", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (choice == MessageBoxResult.Yes) return ApplyDrafts();
        if (choice == MessageBoxResult.No) { DiscardDrafts(); return true; }
        return false;
    }

    private void DiscardDrafts() { RefreshProject(); ErrorBanner.Visibility = Visibility.Collapsed; SetStatus("Unapplied drafts discarded. Applied project changes are still available."); }
    private void ApplyAll_Click(object sender, RoutedEventArgs e) => ApplyDrafts();
    private void DiscardDrafts_Click(object sender, RoutedEventArgs e) => DiscardDrafts();
    private void ApplyText_Click(object sender, RoutedEventArgs e) => ApplyDrafts(true, false, false);
    private void ApplyBounds_Click(object sender, RoutedEventArgs e) => ApplyDrafts(false, true, false);
    private void Rename_Click(object sender, RoutedEventArgs e) => ApplyDrafts(false, false, true);
    private void Editor_Changed(object sender, TextChangedEventArgs e) { if (!_loading && _project is not null) RecomputeDraftFlags(); }
    private void DraftField_Changed(object sender, TextChangedEventArgs e) { if (!_loading && _project is not null) RecomputeDraftFlags(); }

    private void RestoreSelectionVisuals()
    {
        var previous = _loading; _loading = true;
        if (_slide is not null && _slideItems.TryGetValue(_slide.PartName, out var treeItem)) treeItem.IsSelected = true;
        LayerCombo.SelectedItem = LayerCombo.Items.Cast<LayerChoice>().FirstOrDefault(x => x.Id == _layerId);
        SyncObjectListSelection();
        RunCombo.SelectedItem = RunCombo.Items.Cast<RunChoice>().FirstOrDefault(x => x.Index == _runIndex);
        _loading = previous;
        SyncWorkspaceSelection();
    }

    private void SlideTree_Changed(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_loading || _busy || e.NewValue is not TreeViewItem { Tag: StorySlide target }) return;
        if (target.PartName == _slide?.PartName) return;
        var part = target.PartName;
        QueueNavigation(() =>
        {
            if (!ResolveDrafts()) { RestoreSelectionVisuals(); return; }
            var slide = _project?.Slides.FirstOrDefault(x => x.PartName == part);
            if (slide is null) return;
            // The tree already has the user's selection. Do not destroy its
            // selected container from inside a mouse or accessibility request.
            SetSlide(slide, "", "", 0); SetWorkspaceMode(false); RestoreSelectionVisuals();
        });
    }
    private void Layer_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _slide is null || LayerCombo.SelectedItem is not LayerChoice choice) return;
        if (choice.Id == _layerId) return;
        var part = _slide.PartName; var layer = choice.Id;
        QueueNavigation(() =>
        {
            if (!ResolveDrafts()) { RestoreSelectionVisuals(); return; }
            var slide = _project?.Slides.FirstOrDefault(x => x.PartName == part);
            if (slide is not null) { SetSlide(slide, layer); RestoreSelectionVisuals(); }
        });
    }
    private void Object_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var selected = ObjectList.SelectedItems.Cast<ObjectChoice>().Select(c => c.Item.Id).ToArray();
        var ids = _selectedObjectIds.Where(selected.Contains).Concat(selected.Where(id => !_selectedObjectIds.Contains(id))).ToArray();
        var primary = e.AddedItems.Cast<ObjectChoice>().LastOrDefault()?.Item.Id ?? (_object != null && ids.Contains(_object.Id) ? _object.Id : ids.LastOrDefault());
        if (_selectedObjectIds.SequenceEqual(ids) && primary == _object?.Id) { ++_navigationSerial; return; }
        var part = _slide?.PartName; var layer = _layerId;
        QueueNavigation(() =>
        {
            if (!ResolveDrafts()) { RestoreSelectionVisuals(); return; }
            var slide = _project?.Slides.FirstOrDefault(x => x.PartName == part);
            if (slide is null) return;
            if (_slide?.PartName != part || _layerId != layer) return;
            SetObjectSelection(ids, primary);
            RestoreSelectionVisuals();
        });
    }
    private void Run_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || RunCombo.SelectedItem is not RunChoice choice) return;
        if (choice.Index == _runIndex) return;
        var index = choice.Index; var part = _slide?.PartName; var id = _object?.Id; var layer = _layerId;
        QueueNavigation(() =>
        {
            if (!ResolveDrafts()) { RestoreSelectionVisuals(); return; }
            var slide = _project?.Slides.FirstOrDefault(x => x.PartName == part);
            if (slide is null) return;
            if (_slide?.PartName != part || _object?.Id != id || _layerId != layer) SetSlide(slide, layer, id, index);
            else if (index < 0) SetWholeTextEditor();
            else if (_object?.TextRuns.FirstOrDefault(x => x.Index == index) is StoryTextRun run) SetEditorRun(run);
            RestoreSelectionVisuals();
        });
    }

    private void QueueNavigation(Action action)
    {
        var serial = ++_navigationSerial;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (serial != _navigationSerial || _busy || _allowClose) return;
            try { action(); }
            catch (Exception error) { RestoreSelectionVisuals(); ShowError("Could not display this selection", error); }
        }, DispatcherPriority.Background);
    }

    private async void Save_Click(object sender, RoutedEventArgs e) => await SaveCopyAsync();
    private async Task<bool> SaveCopyAsync()
    {
        if (_busy || _project is null || !ApplyDrafts()) return false;
        var project = _project;
        var picker = new SaveFileDialog { Title = "Save a separate Storyline project copy", Filter = "Storyline project (*.story)|*.story", DefaultExt = ".story", AddExtension = true, OverwritePrompt = true,
            FileName = _lastCopyPath is not null ? Path.GetFileName(_lastCopyPath) : Path.GetFileNameWithoutExtension(project.FilePath) + " - TramaRamo.story",
            InitialDirectory = Path.GetDirectoryName(_lastCopyPath ?? project.FilePath) };
        picker.FileOk += (_, args) =>
        {
            if (!Path.GetFullPath(picker.FileName).Equals(project.FilePath, StringComparison.OrdinalIgnoreCase)) return;
            args.Cancel = true;
            MessageBox.Show(this, "Choose a different filename. Save Copy protects the opened source project.", "Choose a separate copy", MessageBoxButton.OK, MessageBoxImage.Information);
        };
        if (picker.ShowDialog(this) != true) return false;
        return await SaveProjectCopyAsync(picker.FileName, File.Exists(picker.FileName));
    }

    private async Task<bool> SaveProjectCopyAsync(string destination, bool overwrite)
    {
        if (_busy || _project is null || !ApplyDrafts()) return false;
        var project = _project;
        SetBusy(true, "Saving your project copy", "Writing the package while preserving its existing content. Your source project stays open.");
        try
        {
            await Task.Run(() => project.SaveCopy(destination, overwrite));
            _lastCopyPath = destination;
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Saved copy: {destination}. Reopen in Storyline to verify compatibility.");
            return true;
        }
        catch (Exception error) { ShowError("Could not save the project copy", error, "Your edits remain in this workspace. Choose another destination or resolve the file error and try again."); return false; }
        finally { SetBusy(false); }
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project is null) return;
        if (HasDrafts)
        {
            if (MessageBox.Show(this, "Discard the unapplied drafts in the editor? Applied project edits will remain available.", "Discard drafts", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) DiscardDrafts();
            return;
        }
        if (_project.CanUndo) { _project.Undo(); RefreshProject(); SetStatus("Last applied edit undone."); }
    }
    private void Redo_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || HasDrafts || _project?.CanRedo != true) return;
        _project.Redo(); RefreshProject(); SetStatus("Edit restored.");
    }

    private void UpdateChrome()
    {
        if (SaveButton is null || DraftBanner is null) return;
        RefreshGroupControls();
        RefreshObjectStructureControls();
        OpenButton.IsEnabled = NewProjectButton.IsEnabled = LegacyCopyButton.IsEnabled = RecoveryButton.IsEnabled = PriorSessionButton.IsEnabled = !_busy;
        RecoverySnapshotsCheck.IsEnabled = !_busy;
        DiagnosticsButton.IsEnabled = !_busy && _project is not null; SaveButton.IsEnabled = !_busy && _project is not null;
        FindReplaceButton.IsEnabled = !_busy && _project is not null;
        OrganizeCourseButton.IsEnabled = !_busy && _project is not null;
        NewSlideButton.IsEnabled = NewSceneButton.IsEnabled = !_busy && _project is not null;
        NewLayerButton.IsEnabled = !_busy && _project != null && _slide != null;
        DuplicateLayerButton.IsEnabled = !_busy && !_storyView && _project?.CanDuplicateLayer(_slide, _layerId) == true;
        LayerPropertiesButton.IsEnabled = !_busy && !_storyView && _project?.CanEditLayerProperties(_slide, _layerId) == true;
        DeleteEmptyLayerButton.IsEnabled = !_busy && !_storyView && _project?.CanDeleteEmptyLayer(_slide, _layerId) == true;
        var layerIndex = _slide?.Layers.ToList().FindIndex(l => l.Id == _layerId) ?? -1;
        var canOrderLayer = !_busy && !_storyView && _project?.CanReorderLayer(_slide, _layerId) == true;
        LayerUpButton.IsEnabled = canOrderLayer && layerIndex >= 0 && layerIndex < _slide!.Layers.Count - 1;
        LayerDownButton.IsEnabled = canOrderLayer && layerIndex > 0;
        TriggerOrderCombo.IsEnabled = !_busy && !_storyView && TriggerOrderCombo.Items.Count > 0;
        var triggerOrderChoice = TriggerOrderCombo.SelectedItem as StoryTriggerOrderItem;
        TriggerEarlierButton.IsEnabled = TriggerOrderCombo.IsEnabled && triggerOrderChoice != null
            && _project?.CanReorderSlideTrigger(_slide, triggerOrderChoice.Id, StoryTriggerOrder.Earlier) == true;
        TriggerLaterButton.IsEnabled = TriggerOrderCombo.IsEnabled && triggerOrderChoice != null
            && _project?.CanReorderSlideTrigger(_slide, triggerOrderChoice.Id, StoryTriggerOrder.Later) == true;
        TriggerEnabledButton.Content = triggerOrderChoice?.IsEnabled == true ? "Disable" : "Enable";
        TriggerEnabledButton.IsEnabled = TriggerOrderCombo.IsEnabled && triggerOrderChoice != null
            && _project?.CanSetSlideTriggerEnabled(_slide, triggerOrderChoice.Id, !triggerOrderChoice.IsEnabled) == true;
        DeleteTriggerButton.IsEnabled = TriggerOrderCombo.IsEnabled && triggerOrderChoice != null
            && _project?.CanDeleteSlideTrigger(_slide, triggerOrderChoice.Id) == true;
        RenameTriggerButton.IsEnabled = TriggerOrderCombo.IsEnabled && triggerOrderChoice != null
            && _project?.CanRenameSlideTrigger(_slide, triggerOrderChoice.Id) == true;
        var canCreateRelativeTrigger = !_busy && !_storyView && _project?.CanCreateRelativeSlideTrigger(_slide, _layerId) == true;
        AddNextTriggerButton.IsEnabled = AddPreviousTriggerButton.IsEnabled = canCreateRelativeTrigger;
        AddSpecificTriggerButton.IsEnabled = canCreateRelativeTrigger && (_project?.GetSpecificSlideTriggerTargets(_slide, _layerId).Count ?? 0) > 0;
        AddNumberConditionButton.IsEnabled = TriggerOrderCombo.IsEnabled && triggerOrderChoice != null
            && (_project?.GetNumberEqualsConditionVariables(_slide, triggerOrderChoice.Id).Count ?? 0) > 0;
        RefreshClickActionButton();
        var numberConditionChoice = NumberConditionCombo.SelectedItem as StoryNumberEqualsConditionItem;
        NumberConditionCombo.IsEnabled = !_busy && !_storyView && NumberConditionCombo.Items.Count > 0;
        EditNumberConditionButton.IsEnabled = NumberConditionCombo.IsEnabled && numberConditionChoice != null
            && _project?.CanEditNumberEqualsCondition(_slide, numberConditionChoice.ConditionId) == true;
        DeleteNumberConditionButton.IsEnabled = NumberConditionCombo.IsEnabled && numberConditionChoice != null
            && _project?.CanDeleteNumberEqualsCondition(_slide, numberConditionChoice.ConditionId) == true;
        RefreshConditionGroupButtons(numberConditionChoice, NumberConditionCombo.IsEnabled);
        HtmlExportButton.IsEnabled = ReportButton.IsEnabled = !_busy && _project is not null; SearchBox.IsEnabled = !_busy && _project is not null;
        ProjectMetadataButton.IsEnabled = !_busy && !_dragInProgress && !_marqueeActive && _project?.CanEditProjectMetadata() == true;
        PreviewSessionButton.IsEnabled = !_busy && _project is not null && _slide is not null;
        EditNotesButton.IsEnabled = !_busy && !_storyView && _project?.CanEditSlideNotes(_slide) == true;
        RefreshApplyLayoutControl();
        RefreshSlideMenuVisibilityControl();
        RefreshSlideCountControl();
        RefreshSlideReviewControl();
        RefreshSlideNextTransitionControl();
        RefreshSlideTransitionEvidence();
        RefreshSlideAdvanceModeControl();
        RefreshSlideRevisitEvidence();
        UndoButton.IsEnabled = !_busy && (HasDrafts || _project?.CanUndo == true);
        RedoButton.IsEnabled = !_busy && !HasDrafts && _project?.CanRedo == true;
        ApplyBoundsButton.IsEnabled = !_busy && _boundsDirty && _object?.CanEditBounds == true;
        ApplyTextButton.IsEnabled = !_busy && _editorDirty && _object?.IsEditableText == true;
        var selection = SelectedObjects(); var single = selection.Length == 1;
        var initialChoices = _project?.GetInitialStateChoices(selection) ?? [];
        var previousInitialLoading = _loading; _loading = true;
        try
        {
            InitialStateCombo.ItemsSource = initialChoices;
            var currentInitial = selection.Select(o => o.InitialState).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            InitialStateCombo.SelectedItem = currentInitial.Length == 1 ? initialChoices.FirstOrDefault(choice => choice.Equals(currentInitial[0], StringComparison.OrdinalIgnoreCase)) : null;
        }
        finally { _loading = previousInitialLoading; }
        InitialStateCombo.IsEnabled = ApplyInitialStateButton.IsEnabled = !_busy && !_storyView && !_dragInProgress && !_marqueeActive && initialChoices.Count > 0;
        InitialStateHelp.Text = selection.Length == 0 ? "Choose independent objects without authored states." :
            initialChoices.Count == 0 ? "This object's state graph is read-only because its ownership is not fully mapped." :
            string.Join(" | ", selection.Select(o => o.InitialState).Distinct()) + ". Choose Normal, Hidden, or an existing owned state. State artwork is preserved unchanged.";
        IReadOnlyList<string> previewChoices = single ? [InitialStatePreview, .. selection[0].StateNames.Where(name => selection[0].StatePreviews.ContainsKey(name))] : [];
        if (_statePreviewName != null && !previewChoices.Contains(_statePreviewName, StringComparer.OrdinalIgnoreCase))
        {
            _statePreviewPart = _statePreviewObjectId = _statePreviewName = null; _statePreviewLayer = "";
        }
        var previousPreviewLoading = _loading; _loading = true;
        try
        {
            StatePreviewCombo.ItemsSource = previewChoices;
            StatePreviewCombo.SelectedItem = _statePreviewPart == selection.FirstOrDefault()?.PartName && _statePreviewLayer == selection.FirstOrDefault()?.LayerId
                && _statePreviewObjectId == selection.FirstOrDefault()?.Id && _statePreviewName != null && previewChoices.Contains(_statePreviewName)
                ? _statePreviewName : previewChoices.FirstOrDefault();
        }
        finally { _loading = previousPreviewLoading; }
        StatePreviewCombo.IsEnabled = !_busy && !_storyView && previewChoices.Count > 1;
        EditStateTextButton.IsEnabled = !_busy && !_storyView && !_dragInProgress && !_marqueeActive && single && _statePreviewName != null
            && selection[0].StateTexts.ContainsKey(_statePreviewName) && _project?.CanEditObjectStateText(selection[0], _statePreviewName) == true;
        FormatStateTextButton.IsEnabled = EditStateTextButton.IsEnabled && selection[0].StateTexts[_statePreviewName!].CanFormatText;
        EditStateFillButton.IsEnabled = !_busy && !_storyView && !_dragInProgress && !_marqueeActive && single && _statePreviewName != null
            && selection[0].StateAppearances.TryGetValue(_statePreviewName, out var stateAppearance) && stateAppearance.CanEditSolidFill
            && _project?.CanEditObjectStateFill(selection[0], _statePreviewName) == true;
        var editableStateFields = new[] { EditStateTextButton.IsEnabled ? "label content" : null, FormatStateTextButton.IsEnabled ? "text formatting" : null, EditStateFillButton.IsEnabled ? "solid fill color" : null }.Where(value => value != null).ToArray();
        StatePreviewHelp.Text = _statePreviewName == null ? "Showing the stored initial appearance. Preview selection does not edit the project." :
            editableStateFields.Length > 0 ? $"Previewing {_statePreviewName} from stored source. Its {string.Join(", ", editableStateFields)} can be edited without changing the initial state or sibling states." :
            $"Previewing {_statePreviewName} from stored source. Its content remains read-only under the current ownership contract.";
        var previousOrderChoice = StateOrderCombo.SelectedItem as string;
        IReadOnlyList<string> orderChoices = single && _project != null ? selection[0].StateNames.Where(name =>
            _project.CanDuplicateObjectState(selection[0], name)
            || _project.CanReorderObjectState(selection[0], name, StoryStateOrder.Earlier)
            || _project.CanReorderObjectState(selection[0], name, StoryStateOrder.Later)
            || _project.CanDeleteObjectState(selection[0], name)
            || _project.CanRenameObjectState(selection[0], name)).ToArray() : [];
        var previousOrderLoading = _loading; _loading = true;
        try
        {
            StateOrderCombo.ItemsSource = orderChoices;
            StateOrderCombo.SelectedItem = orderChoices.FirstOrDefault(choice => choice.Equals(previousOrderChoice, StringComparison.OrdinalIgnoreCase)) ?? orderChoices.FirstOrDefault();
        }
        finally { _loading = previousOrderLoading; }
        StateOrderCombo.IsEnabled = !_busy && !_storyView && orderChoices.Count > 0;
        var orderChoice = StateOrderCombo.SelectedItem as string;
        StateEarlierButton.IsEnabled = !_busy && !_storyView && orderChoice != null && _project?.CanReorderObjectState(selection[0], orderChoice, StoryStateOrder.Earlier) == true;
        StateLaterButton.IsEnabled = !_busy && !_storyView && orderChoice != null && _project?.CanReorderObjectState(selection[0], orderChoice, StoryStateOrder.Later) == true;
        DuplicateStateButton.IsEnabled = !_busy && !_storyView && orderChoice != null && _project?.CanDuplicateObjectState(selection[0], orderChoice) == true;
        DeleteStateButton.IsEnabled = !_busy && !_storyView && orderChoice != null && _project?.CanDeleteObjectState(selection[0], orderChoice) == true;
        RenameStateButton.IsEnabled = !_busy && !_storyView && orderChoice != null && _project?.CanRenameObjectState(selection[0], orderChoice) == true;
        StateOrderHelp.Text = orderChoices.Count == 0 ? "State actions are read-only for this object." : "Duplicates a complete mapped state with fresh local identities. Move, Rename and Delete remain guarded by their source contracts.";
        FormatTextButton.IsEnabled = !_busy && single && _object?.IsEditableText == true && _object.CanFormatText;
        PlacementPanel.IsEnabled = !_busy && selection.Length > 0 && selection.All(o => o.CanEditBounds && Math.Abs(o.Rotation) < .00000001);
        DistributionPanel.IsEnabled = PlacementPanel.IsEnabled && selection.Length >= 3;
        MatchSizePanel.IsEnabled = !_busy && selection.Length >= 2 && selection.All(o => o.CanResizeBounds);
        OrderPanel.IsEnabled = !_busy && selection.Length > 0 && selection.All(o => o.CanReorder && !o.IsVisualContainer && !o.IsInherited);
        RenameButton.IsEnabled = !_busy && _nameDirty;
        EditableVariableCombo.IsEnabled = !_busy && _project != null && EditableVariableCombo.Items.Count > 0;
        EditVariableDefaultButton.IsEnabled = EditableVariableCombo.IsEnabled && EditableVariableCombo.SelectedItem is StoryVariable variable
            && _project?.CanEditVariableDefault(variable.Name) == true;
        RefreshVariableRenameCapability();
        NewVariableButton.IsEnabled = !_busy && _project?.CanCreateVariable() == true;
        RefreshVariableDeleteCapability();
        ZoomInButton.IsEnabled = ZoomOutButton.IsEnabled = FitButton.IsEnabled = ActualSizeButton.IsEnabled = !_busy && _slide is not null;
        DraftBanner.Visibility = HasDrafts ? Visibility.Visible : Visibility.Collapsed;
        DraftSummary.Text = "Unapplied " + DraftDescription();
        ChangeBadge.Text = _project is null ? "No project open" : HasDrafts ? "Unapplied editor drafts" : _project.IsDirty ? "Unsaved project changes" : _lastCopyPath is not null ? "Saved to a separate copy" : "Source project loaded";
        ChangeBadge.Foreground = HasUnsavedChanges ? Teal : Muted;
        Title = $"TramaRamo{(_project is not null ? " - " + _project.Title : "")}{(HasUnsavedChanges ? " *" : "")}";
        if (SlideViewTab is not null) SlideViewTab.IsEnabled = !_busy && _slide is not null;
    }

    private string DraftDescription() => string.Join(", ", new[] { _editorDirty ? "text" : null, _boundsDirty ? "position / size" : null, _nameDirty ? "slide name" : null }.Where(x => x is not null));
    private async Task<bool> ConfirmLeaveAsync()
    {
        if (!HasUnsavedChanges) return true;
        var choice = _askLeaveConfirmation?.Invoke() ?? MessageBox.Show(this, "Save your changes as a separate .story copy before continuing?\n\nYes applies all editor drafts and saves a copy. No continues without saving. Cancel keeps this workspace open.", "Unsaved changes", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return choice == MessageBoxResult.No || choice == MessageBoxResult.Yes && await SaveCopyAsync();
    }
    private async void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) { StopRecoverySnapshotsForClose(); return; }
        e.Cancel = true;
        if (_confirmingClose) return;
        if (_busy && (_openCancellation is not null || _imageImportCancellation is not null)) CancelBusy_Click(this, new RoutedEventArgs());
        else if (_busy) { SetStatus("The project copy is still being saved. Please close the window after saving finishes."); return; }
        _confirmingClose = true;
        try { if (await ConfirmLeaveAsync()) { StopRecoverySnapshotsForClose(); _allowClose = true; _ = Dispatcher.BeginInvoke(new Action(Close)); } }
        finally { _confirmingClose = false; }
    }

    private async void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (_busy)
        {
            if (e.Key == Key.Escape && (_openCancellation is not null || _imageImportCancellation is not null))
            { e.Handled = true; CancelBusy_Click(this, new RoutedEventArgs()); }
            return;
        }
        if (HandleObjectStructureKey(e.Key, Keyboard.Modifiers, ObjectKeyboardFocus())) { e.Handled = true; return; }
        if (e.Key == Key.Escape && Stage.IsKeyboardFocusWithin) { e.Handled = true; ClearObjectSelection_Click(this, new RoutedEventArgs()); return; }
        if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0 && NudgeObject(e.Key, (Keyboard.Modifiers & ModifierKeys.Shift) != 0)) { e.Handled = true; return; }
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        if (e.Key == Key.A && !_storyView && ObjectKeyboardFocus()) { e.Handled = true; SelectAllObjects_Click(this, new RoutedEventArgs()); return; }
        if (ObjectKeyboardFocus() && e.Key is Key.Oem4 or Key.Oem6)
        {
            var front = e.Key == Key.Oem6; var extreme = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            e.Handled = true; ChangeSelectionOrder(front ? extreme ? StoryObjectOrder.Front : StoryObjectOrder.Forward : extreme ? StoryObjectOrder.Back : StoryObjectOrder.Backward); return;
        }
        if (e.Key == Key.O) { e.Handled = true; Open_Click(this, new RoutedEventArgs()); }
        else if (e.Key == Key.N) { e.Handled = true; await NewProjectAsync(); }
        else if (e.Key == Key.S) { e.Handled = true; await SaveCopyAsync(); }
        else if (e.Key == Key.H) { e.Handled = true; FindReplace_Click(this, new RoutedEventArgs()); }
        else if (e.Key == Key.F) { e.Handled = true; SearchBox.Focus(); SearchBox.SelectAll(); }
        else if (e.Key is Key.D0 or Key.NumPad0) { e.Handled = true; if (_storyView) FitStoryMap(); else FitStage(); }
        else if (e.Key is Key.OemPlus or Key.Add) { e.Handled = true; if (_storyView) SetMapZoom(_mapZoom * 1.2); else ChangeZoom(1.2); }
        else if (e.Key is Key.OemMinus or Key.Subtract) { e.Handled = true; if (_storyView) SetMapZoom(_mapZoom / 1.2); else ChangeZoom(1 / 1.2); }
        else if (Keyboard.FocusedElement is not TextBox)
        {
            if (e.Key == Key.Z) { e.Handled = true; Undo_Click(this, new RoutedEventArgs()); }
            else if (e.Key == Key.Y) { e.Handled = true; Redo_Click(this, new RoutedEventArgs()); }
        }
    }
    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (!_busy && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.FirstOrDefault(x => x.EndsWith(".story", StringComparison.OrdinalIgnoreCase)) is string path)
            await OpenProjectAsync(path);
    }

    private void Report_Click(object sender, RoutedEventArgs e)
    {
        if (_project is null) return;
        var text = new StringBuilder().AppendLine(_project.Title).AppendLine().AppendLine($"Source version: {_project.AppVersion}")
            .AppendLine($"Scenes: {_project.Scenes.Count} | slides: {_project.Slides.Count} | media: {_project.Media.Count}").AppendLine()
            .AppendLine("This build supports project browsing, whole-object and formatted-run text edits, Normal-state button and quiz labels, font formatting, find/replace, slide names, simple-object resizing, alignment, keyboard movement, and separate .story copies. Multi-field Apply and replacement actions undo together. The stage is an approximate layout with inherited content, images, shapes, and text styles. Stored thumbnails are original references and do not update after editing. Interaction playback, trigger editing, independent publishing, and exact native rendering are not implemented. Reopen edited files in Storyline to verify them before production use.")
            .AppendLine().AppendLine("PROJECT NOTICES");
        if (_project.Warnings.Count == 0) text.AppendLine("No additional project notices.");
        foreach (var warning in _project.Warnings) text.AppendLine("* " + warning);
        new Window { Owner = this, Title = "TramaRamo | Project report", Width = 740, Height = 580, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new TextBox { Text = text.ToString(), IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(16), FontFamily = new FontFamily("Segoe UI"), Padding = new Thickness(12) } }.ShowDialog();
    }
    private void DismissError_Click(object sender, RoutedEventArgs e) => ErrorBanner.Visibility = Visibility.Collapsed;
    // The status bar is a polite live region: each change is announced unless the update is routine background work.
    private void SetStatus(string text, bool announce = true) { if (announce) StatusText.Text = text; else StatusText.SetTextQuietly(text); StatusText.ToolTip = text; }
    private void ShowError(string title, Exception error, string? detail = null)
    {
        ErrorTitle.Text = title; ErrorText.Text = error.Message + (string.IsNullOrWhiteSpace(detail) ? "" : "\n" + detail);
        ErrorBanner.Visibility = Visibility.Visible; SetStatus(title + ": " + error.Message);
    }
    private static bool Contains(string text, string query) => text.Contains(query, StringComparison.OrdinalIgnoreCase);
    private static bool FieldChanged(string text, double original) => text.Trim() != Number(original)
        && (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) || !double.IsFinite(value) || Math.Abs(value - original) > 0.00000001);
    private static string DisplaySlideName(StorySlide slide) => string.IsNullOrWhiteSpace(slide.Name) ? "Untitled slide" : slide.Name;
    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static double ParseNumber(string value) => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && double.IsFinite(parsed) ? parsed : throw new ArgumentException("Enter a valid number using a period for decimals.");
    private static string Shorten(string text, int maximum) => text.Length <= maximum ? text : text[..(maximum - 3)] + "...";
    private static string FormatBytes(long bytes) => bytes >= 1024 * 1024 ? $"{bytes / 1048576.0:0.#} MB" : bytes >= 1024 ? $"{bytes / 1024.0:0.#} KB" : $"{bytes} B";
    private static TextBlock Hint(string text) => new() { Text = text, Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap };
    private static Border InfoCard(string title, string body) => new() { Background = new SolidColorBrush(Color.FromRgb(247, 245, 239)), CornerRadius = new CornerRadius(4), Padding = new Thickness(10), Margin = new Thickness(0, 0, 0, 9), Child = new StackPanel { Children = { new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap }, new TextBlock { Text = body, Foreground = Muted, FontSize = 11, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap } } } };
}
