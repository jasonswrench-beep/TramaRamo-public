using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class PreviewSessionWindow : Window
{
    private readonly StoryProject _project;
    private readonly StoryPreviewSession _session;
    private readonly IReadOnlyList<StoryPreviewRelativeRule> _relativePlan;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Stopwatch _clock = new();
    private readonly TextBlock _slide = new() { FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _time = new() { Margin = new Thickness(0, 6, 0, 10) };
    private readonly Slider _seek = new() { Minimum = 0, TickFrequency = 100, IsSnapToTickEnabled = false, TabIndex = 0 };
    private readonly Button _play = new() { Content = "Play", Padding = new Thickness(14, 7, 14, 7), TabIndex = 211 };
    private readonly Button _pause = new() { Content = "Pause", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(7, 0, 0, 0), TabIndex = 212 };
    private readonly Button _back = new() { Content = "Back", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(7, 0, 0, 0), TabIndex = 213 };
    // Rounds 92 and 93: the player's Previous and Next buttons, running the current slide's own trigger for each.
    private readonly Button _previous = new() { Content = "Previous", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(7, 0, 0, 0), TabIndex = 214 };
    private readonly Button _next = new() { Content = "Next", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(7, 0, 0, 0), TabIndex = 215 };
    private readonly Button _closePreview = new() { Content = "Close", Padding = new Thickness(14, 7, 14, 7), Margin = new Thickness(7, 0, 0, 0), TabIndex = 216, IsCancel = true };
    private readonly ComboBox _destinations = new() { MinWidth = 260, Margin = new Thickness(0, 12, 0, 7), TabIndex = 210 };
    private readonly CheckBox _relativeTriggers = new() { Content = "Run mapped Next/Previous timeline-end triggers", Margin = new Thickness(0, 14, 0, 4), TabIndex = 1 };
    private readonly CheckBox _numberConditions = new() { Content = "Run mapped Number comparison timeline-end conditions", Margin = new Thickness(0, 3, 0, 4), TabIndex = 2 };
    private readonly CheckBox _automaticAdvance = new() { Content = "Run stored automatic slide advance", Margin = new Thickness(0, 3, 0, 4), TabIndex = 3 };
    private readonly CheckBox _slideStartNumbers = new() { Content = "Run stored slide-start Number and True/False actions", Margin = new Thickness(0, 3, 0, 4), TabIndex = 4 };
    private readonly TextBlock _status = new LiveTextBlock() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 8), FontSize = 11 };
    private readonly ListBox _numberValues = new() { Height = 72, Margin = new Thickness(0, 3, 0, 8), IsTabStop = true, TabIndex = 5 };
    private readonly ListBox _booleanValues = new() { Height = 52, Margin = new Thickness(0, 3, 0, 8), IsTabStop = true, TabIndex = 6 };
    // Shares Tab index 6 with the True/False list; WPF then follows document order, so it comes right after it.
    private readonly ListBox _textValues = new() { Height = 52, Margin = new Thickness(0, 3, 0, 8), IsTabStop = true, TabIndex = 6 };
    // Shares Tab index 6 too: the current state of each object with states on this slide.
    private readonly ListBox _objectStateList = new() { Height = 52, Margin = new Thickness(0, 3, 0, 8), IsTabStop = true, TabIndex = 6 };
    // Also shares Tab index 6, after the Text values in document order.
    private readonly ListBox _visibleLayers = new() { Height = 44, Margin = new Thickness(0, 3, 0, 8), IsTabStop = true, TabIndex = 6 };
    private readonly StackPanel _quizFeedback = new() { Margin = new Thickness(0, 3, 0, 8) };
    private readonly Dictionary<Button, string> _quizButtons = [];
    private readonly Dictionary<Button, (string InteractionId, string ChoiceId)> _answerButtons = [];
    private string? _quizSlidePart;
    private readonly StackPanel _textEntries = new() { Margin = new Thickness(0, 3, 0, 8) };
    private readonly Dictionary<TextBox, (StoryObject Target, StoryPreviewTextEntryBinding Binding)> _textBoxes = [];
    private string? _textEntrySlidePart;
    // Round 84: by hand, set a tracked variable or show or hide a layer of the current slide (Tab indexes 8 and 9, after the
    // media rows), for what the preview does not run itself, such as a die roll set from JavaScript.
    private readonly ComboBox _manualVariable = new() { MinWidth = 220, Margin = new Thickness(0, 3, 7, 4), TabIndex = 8 };
    private readonly TextBox _manualValue = new() { MinWidth = 120, Margin = new Thickness(0, 3, 7, 4), TabIndex = 8 };
    private readonly Button _manualSet = new() { Content = "Set value", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 3, 0, 4), TabIndex = 8 };
    private readonly ComboBox _manualLayer = new() { MinWidth = 220, Margin = new Thickness(0, 3, 7, 8), TabIndex = 9 };
    private readonly Button _manualShow = new() { Content = "Show layer", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 3, 7, 8), TabIndex = 9 };
    private readonly Button _manualHide = new() { Content = "Hide layer", Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 3, 0, 8), TabIndex = 9 };
    private string? _manualLayerSlidePart;
    private readonly ListBox _mediaTimeline = new() { Height = 72, Margin = new Thickness(0, 3, 0, 8), IsTabStop = true, TabIndex = 7 };
    private readonly ListBox _actionLog = new() { Height = 82, Margin = new Thickness(0, 3, 0, 8), IsTabStop = true, TabIndex = 200 };
    private readonly StackPanel _objectActions = new() { Margin = new Thickness(0, 3, 0, 8) };
    private readonly IReadOnlyDictionary<string, IReadOnlyList<StoryObject>> _objectActionTargets;
    private readonly Dictionary<Button, StoryObject> _objectButtons = [];
    private readonly List<string> _actionEntries = [];
    private string? _objectActionSlidePart;
    // Per object click owner (slide part, object id): its state count and the OnClick actions the preview does not run.
    private readonly Dictionary<(string, string), StoryPreviewObjectClickOwner> _objectClickOwners = new();
    private bool _refreshing;

    public PreviewSessionWindow(StoryProject project, StorySlide initialSlide)
    {
        _project = project ?? throw new ArgumentNullException(nameof(project));
        _session = new StoryPreviewSession(project, initialSlide ?? throw new ArgumentNullException(nameof(initialSlide)));
        _relativePlan = project.GetPreviewRelativeTriggerPlan();
        // One button per click owner (variable actions, a jump, or both), only when the session captured exactly the same set.
        var clickOwners = project.GetPreviewObjectClickOwners();
        var objectCandidates = clickOwners.Select(owner => (owner.SlidePartName, owner.ObjectId)).ToArray();
        _objectActionTargets = clickOwners.Sum(owner => owner.ActionCount) == _session.StoredObjectNumberActionCount + _session.StoredObjectBooleanActionCount + _session.StoredObjectTextCopyCount
                && clickOwners.Count(owner => owner.Jump != null) == _session.StoredObjectClickJumpCount
            ? objectCandidates.GroupBy(candidate => candidate.SlidePartName, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<StoryObject>)group
                    .Select(candidate =>
                    {
                        var slide = project.Slides.Single(item => item.PartName == candidate.SlidePartName);
                        return slide.Objects.Concat(slide.Layers.SelectMany(layer => layer.Objects)).Where(item => !item.IsInherited)
                            .Single(item => item.Id.Equals(candidate.ObjectId, StringComparison.OrdinalIgnoreCase));
                    })
                    .DistinctBy(item => item.Id, StringComparer.OrdinalIgnoreCase).ToArray(), StringComparer.Ordinal)
            : new Dictionary<string, IReadOnlyList<StoryObject>>(StringComparer.Ordinal);
        foreach (var owner in clickOwners)
            _objectClickOwners[(owner.SlidePartName, owner.ObjectId.ToLowerInvariant())] = owner;
        Title = "TramaRamo independent preview"; Width = 620; Height = 690; MinWidth = 500; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetName(_seek, "Preview timeline position");
        AutomationProperties.SetHelpText(_seek, "Seek the detached preview playhead. Mapped interval state updates without playing media or changing the project.");
        AutomationProperties.SetName(_play, "Play preview timeline");
        AutomationProperties.SetName(_pause, "Pause preview timeline");
        AutomationProperties.SetName(_back, "Return to previous preview slide");
        AutomationProperties.SetName(_previous, "Player Previous button");
        AutomationProperties.SetHelpText(_previous, "Runs the current slide's own trigger for the player's Previous button");
        AutomationProperties.SetName(_next, "Player Next button");
        AutomationProperties.SetHelpText(_next, "Runs the current slide's own trigger for the player's Next button");
        AutomationProperties.SetName(_closePreview, "Close preview");
        AutomationProperties.SetHelpText(_closePreview, "Closes this preview window (Esc). The course and its project are unchanged.");
        AutomationProperties.SetName(_destinations, "Preview slide destination");
        AutomationProperties.SetName(_relativeTriggers, "Run mapped relative timeline-end triggers");
        AutomationProperties.SetHelpText(_relativeTriggers, "Opt in to the closed enabled unconditional base-slide Next and Previous subset only.");
        AutomationProperties.SetName(_numberConditions, "Run mapped Number comparison timeline-end conditions");
        AutomationProperties.SetHelpText(_numberConditions, "Opt in to the exact single Number-variable comparison with a finite literal (equal, not equal, less, greater or either or-equal form) for Next and Previous, using transient preview values.");
        AutomationProperties.SetName(_automaticAdvance, "Run stored automatic slide advance");
        AutomationProperties.SetHelpText(_automaticAdvance, "Opt in to advMode=auto navigation to the next slide in the same regular scene. Transition settings remain separate.");
        AutomationProperties.SetName(_slideStartNumbers, "Run stored slide-start Number and True/False actions");
        AutomationProperties.SetHelpText(_slideStartNumbers, "Opt in to the closed stored Number Add, Subtract and Set Literal and True/False Set actions on a slide's own trigger list that run when its timeline starts. They run on each later slide visit, in source order, using transient preview values. Layer triggers are not run.");
        AutomationProperties.SetHelpText(_status, "Preview action status"); // not Name: a live region is announced by its name, which must stay its text
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(_numberValues, "Transient Number variable values");
        AutomationProperties.SetHelpText(_numberValues, "Read-only preview values. Stored project defaults are unchanged.");
        AutomationProperties.SetName(_booleanValues, "Transient True/False variable values");
        AutomationProperties.SetName(_textValues, "Transient Text variable values");
        AutomationProperties.SetName(_objectStateList, "Object states");
        AutomationProperties.SetHelpText(_objectStateList, "Read-only. The current state of each object with states on this slide; built-in Visited and Selected and stored Change state clicks update it. Every visit starts from the initial states.");
        AutomationProperties.SetName(_visibleLayers, "Visible slide layers");
        AutomationProperties.SetHelpText(_visibleLayers, "Read-only. The regular slide layers a mapped click, or you by hand, have shown on this visit, bottom to top. Every visit starts with none.");
        AutomationProperties.SetHelpText(_textValues, "Read-only preview values. Stored project defaults are unchanged.");
        AutomationProperties.SetName(_quizFeedback, "Quiz feedback");
        AutomationProperties.SetHelpText(_quizFeedback, "Buttons that show one of the current question's feedback layers, as if it had been submitted with that result. The preview does not grade answers or record quiz results.");
        AutomationProperties.SetName(_textEntries, "Mapped Text Entry boxes");
        AutomationProperties.SetHelpText(_textEntries, "Typing fields for the Text Entry boxes on the current slide whose stored trigger sets a Text variable when focus leaves the box.");
        AutomationProperties.SetHelpText(_booleanValues, "Read-only preview values. Stored project defaults are unchanged.");
        AutomationProperties.SetName(_manualVariable, "Variable to set by hand");
        AutomationProperties.SetHelpText(_manualVariable, "A variable the preview tracks. Set it by hand when the course sets it in a way the preview does not run, such as JavaScript.");
        AutomationProperties.SetName(_manualValue, "Value to set by hand");
        AutomationProperties.SetHelpText(_manualValue, "A number such as 4 for a Number variable, True or False for a True/False variable, or any text. Press Enter or Set value.");
        AutomationProperties.SetName(_manualSet, "Set the variable by hand");
        AutomationProperties.SetHelpText(_manualSet, "Sets the chosen variable in transient preview state. No trigger runs because of it; the project is unchanged.");
        AutomationProperties.SetName(_manualLayer, "Layer to show or hide by hand");
        AutomationProperties.SetHelpText(_manualLayer, "A regular slide layer of the current slide. Quiz feedback layers have their own buttons.");
        AutomationProperties.SetName(_manualShow, "Show the layer by hand");
        AutomationProperties.SetHelpText(_manualShow, "Shows the chosen layer as a trigger the preview does not run would: it hides the other layers when it says so, runs its start actions and plays its timeline, whose end actions then run. The project is unchanged.");
        AutomationProperties.SetName(_manualHide, "Hide the layer by hand");
        AutomationProperties.SetHelpText(_manualHide, "Hides the chosen layer if it is visible. Its end actions do not run.");
        AutomationProperties.SetName(_mediaTimeline, "Mapped media timeline states");
        AutomationProperties.SetHelpText(_mediaTimeline, "Read-only deterministic Before, Active or Ended positions for closed mapped audio and video intervals. No media is decoded or played.");
        AutomationProperties.SetName(_actionLog, "Preview lifecycle and action log");
        AutomationProperties.SetHelpText(_actionLog, "Read-only bounded log of transient preview events and mapped actions.");
        AutomationProperties.SetName(_objectActions, "Mapped accessible object actions");
        AutomationProperties.SetHelpText(_objectActions, "Explicit preview buttons for the closed stored object Number Add, Subtract and Set Literal, True/False Set and Text copy subset on the current slide.");

        // Each read-only list is one Tab stop. Its rows stay reachable with the arrow keys but are not extra Tab stops;
        // without this, Tab ran past Play back up into every row of the three lists.
        var readOnlyRow = new Style(typeof(ListBoxItem));
        readOnlyRow.Setters.Add(new Setter(IsTabStopProperty, false));
        // Long rows (a named Number change, a long variable name) wrap inside the list instead of being clipped at the
        // minimum window width.
        var wrappedRow = new FrameworkElementFactory(typeof(TextBlock));
        wrappedRow.SetBinding(TextBlock.TextProperty, new Binding());
        wrappedRow.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        var wrappedTemplate = new DataTemplate { VisualTree = wrappedRow };
        foreach (var list in new[] { _numberValues, _booleanValues, _textValues, _visibleLayers, _objectStateList, _mediaTimeline, _actionLog })
        {
            list.ItemContainerStyle = readOnlyRow; list.ItemTemplate = wrappedTemplate;
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        }

        var body = new StackPanel { Margin = new Thickness(22) };
        KeyboardNavigation.SetTabNavigation(body, KeyboardNavigationMode.Continue);
        body.Children.Add(new TextBlock { Text = "READ-ONLY PREVIEW SESSION", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = System.Windows.Media.Brushes.Teal });
        body.Children.Add(_slide); body.Children.Add(_time); body.Children.Add(_seek);
        body.Children.Add(_relativeTriggers); body.Children.Add(_numberConditions); body.Children.Add(_automaticAdvance); body.Children.Add(_slideStartNumbers); body.Children.Add(_status);
        body.Children.Add(new TextBlock { Text = "TRANSIENT NUMBER VALUES", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(_numberValues);
        body.Children.Add(new TextBlock { Text = "TRANSIENT TRUE/FALSE VALUES", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(_booleanValues);
        body.Children.Add(new TextBlock { Text = "TRANSIENT TEXT VALUES", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(_textValues);
        body.Children.Add(new TextBlock { Text = "VISIBLE SLIDE LAYERS", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(_visibleLayers);
        body.Children.Add(new TextBlock { Text = "OBJECT STATES", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(_objectStateList);
        body.Children.Add(new TextBlock { Text = "MAPPED MEDIA TIMELINE", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(_mediaTimeline);
        body.Children.Add(new TextBlock { Text = "BY HAND: SET A VARIABLE, OR SHOW OR HIDE A LAYER", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(new TextBlock { Text = "For what the preview does not run itself, such as a value set by JavaScript or a layer shown when media ends.", FontSize = 11, TextWrapping = TextWrapping.Wrap });
        var manualValueRow = new WrapPanel(); manualValueRow.Children.Add(_manualVariable); manualValueRow.Children.Add(_manualValue); manualValueRow.Children.Add(_manualSet);
        var manualLayerRow = new WrapPanel(); manualLayerRow.Children.Add(_manualLayer); manualLayerRow.Children.Add(_manualShow); manualLayerRow.Children.Add(_manualHide);
        body.Children.Add(manualValueRow); body.Children.Add(manualLayerRow);
        body.Children.Add(new TextBlock { Text = "MAPPED OBJECT ACTIONS", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(_objectActions);
        body.Children.Add(new TextBlock { Text = "QUIZ: ANSWER A QUESTION, OR CHOOSE A FEEDBACK RESULT", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(_quizFeedback);
        body.Children.Add(new TextBlock { Text = "MAPPED TEXT ENTRY BOXES", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(_textEntries);
        body.Children.Add(new TextBlock { Text = "PREVIEW EVENT LOG", FontSize = 10, FontWeight = FontWeights.Bold });
        body.Children.Add(_actionLog);
        body.Children.Add(new TextBlock { Text = "Navigate explicitly at any time. Only the displayed closed object Number Add, Subtract and Set Literal and True/False Set subset, and the separate slide-start opt-in, can change transient values; a mapped Text Entry field sets its Text variable when focus leaves it. The separate condition opt-in runs only exact Number-comparison relative routes. Media rows report deterministic interval state only; no media is decoded or played. Regular slide layers shown or hidden by a mapped click are tracked per visit; a quiz feedback layer appears only when you choose a result above (nothing is graded); states and all other conditions/triggers are not executed.", Margin = new Thickness(0, 5, 0, 0), FontSize = 11, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(_destinations);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_play); row.Children.Add(_pause); row.Children.Add(_back); row.Children.Add(_previous); row.Children.Add(_next); row.Children.Add(_closePreview); body.Children.Add(row);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        foreach (var variable in _session.ManualVariables)
            _manualVariable.Items.Add(new ComboBoxItem { Content = $"{variable.Name} ({ManualKind(variable.Kind)})", Tag = variable.Name });
        if (_manualVariable.Items.Count > 0) _manualVariable.SelectedIndex = 0;
        _manualVariable.SelectionChanged += (_, _) => { if (!_refreshing) Refresh(); };
        _manualLayer.SelectionChanged += (_, _) => { if (!_refreshing) Refresh(); };
        _manualSet.Click += (_, _) => SetVariableByHand();
        _manualValue.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { SetVariableByHand(); e.Handled = true; } };
        _manualShow.Click += (_, _) => ShowLayerByHand();
        _manualHide.Click += (_, _) => HideLayerByHand();
        _destinations.ItemsSource = project.Slides;
        _destinations.SelectionChanged += (_, _) =>
        {
            if (_refreshing || _destinations.SelectedItem is not StorySlide destination) return;
            _session.NavigateTo(destination); AddLog($"Manual navigation: {destination.Name}"); RestartClock(); Refresh();
        };
        _seek.ValueChanged += (_, _) => { if (!_refreshing) { _session.Seek(_seek.Value); RestartClock(); Refresh(); } };
        _play.Click += (_, _) => { _session.Play(); RestartClock(); Refresh(); };
        _pause.Click += (_, _) => { _session.Pause(); RestartClock(); Refresh(); };
        _closePreview.Click += (_, _) => Close();
        _previous.Click += (_, _) => PressPlayerButton(StoryPreviewPlayerButton.Previous);
        _next.Click += (_, _) => PressPlayerButton(StoryPreviewPlayerButton.Next);
        _back.Click += (_, _) => { if (_session.GoBack()) { AddLog($"Back navigation: {_session.Snapshot.SlideName}"); RestartClock(); Refresh(); } };
        _relativeTriggers.IsEnabled = _relativePlan.Count > 0;
        _relativeTriggers.Checked += (_, _) =>
        {
            if (_numberConditions.IsChecked == true) _numberConditions.IsChecked = false;
            if (_automaticAdvance.IsChecked == true) _automaticAdvance.IsChecked = false;
            _session.DrainEvents(); _actionEntries.Clear(); AddLog("Mapped relative trigger execution enabled");
            _status.Text = $"Mapped relative actions enabled for future timeline-end ticks ({_relativePlan.Count} available).";
        };
        _numberConditions.IsEnabled = _session.StoredNumberConditionActionCount > 0;
        _numberConditions.Checked += (_, _) =>
        {
            if (_relativeTriggers.IsChecked == true) _relativeTriggers.IsChecked = false;
            if (_automaticAdvance.IsChecked == true) _automaticAdvance.IsChecked = false;
            _session.DrainEvents(); _actionEntries.Clear(); AddLog("Mapped Number comparison condition execution enabled");
            _status.Text = $"Mapped Number comparison conditions enabled for future timeline-end ticks ({_session.StoredNumberConditionActionCount} available).";
        };
        _automaticAdvance.IsEnabled = _session.StoredAutomaticAdvanceSlideCount > 0;
        _automaticAdvance.Checked += (_, _) =>
        {
            if (_relativeTriggers.IsChecked == true) _relativeTriggers.IsChecked = false;
            if (_numberConditions.IsChecked == true) _numberConditions.IsChecked = false;
            _session.DrainEvents(); _actionEntries.Clear(); AddLog("Stored automatic slide advance enabled");
            _status.Text = $"Stored automatic advance enabled for future timeline-end ticks ({_session.StoredAutomaticAdvanceSlideCount} auto slide{(_session.StoredAutomaticAdvanceSlideCount == 1 ? "" : "s")}).";
        };
        _automaticAdvance.Unchecked += (_, _) =>
        {
            _session.DrainEvents(); _actionEntries.Clear(); AddLog("Stored automatic slide advance disabled");
            _status.Text = "Stored automatic advance is off. Manual navigation remains available.";
        };
        _relativeTriggers.Unchecked += (_, _) =>
        {
            _session.DrainEvents(); _actionEntries.Clear(); AddLog("Stored trigger execution disabled");
            _status.Text = "Stored trigger execution is off. Manual navigation remains available.";
        };
        _numberConditions.Unchecked += (_, _) =>
        {
            _session.DrainEvents(); _actionEntries.Clear(); AddLog("Mapped Number comparison condition execution disabled");
            _status.Text = "Stored Number comparison condition execution is off. Manual navigation remains available.";
        };
        _slideStartNumbers.IsEnabled = _session.StoredSlideStartNumberActionCount + _session.StoredSlideStartBooleanActionCount > 0;
        _slideStartNumbers.Checked += (_, _) =>
        {
            _session.RunStoredSlideStartActions = true; AddLog("Stored slide-start actions enabled");
            _status.Text = $"Stored slide-start actions enabled for future slide visits ({_session.StoredSlideStartNumberActionCount + _session.StoredSlideStartBooleanActionCount} available).";
        };
        _slideStartNumbers.Unchecked += (_, _) =>
        {
            _session.RunStoredSlideStartActions = false; AddLog("Stored slide-start actions disabled");
            _status.Text = "Stored slide-start actions are off. Transient values keep their current preview state.";
        };
        if (_relativePlan.Count == 0 && _session.StoredNumberConditionActionCount == 0 && _session.StoredAutomaticAdvanceSlideCount == 0)
            _status.Text = "No closed mapped timeline-end action is available. Manual navigation remains available.";
        else _status.Text = "Stored execution is off. Select one opt-in checkbox to run its closed timeline-end subset.";
        _timer.Tick += (_, _) =>
        {
            var elapsed = _clock.Elapsed.TotalMilliseconds; _clock.Restart();
            AdvancePreview(elapsed);
        };
        Closed += (_, _) => { _timer.Stop(); _clock.Stop(); };
        Loaded += (_, _) => _seek.Focus(); // keyboard users start on the first tab stop, the timeline
        _timer.Start(); RestartClock(); Refresh();
    }

    internal StoryPreviewSnapshot PreviewSnapshot => _session.Snapshot;

    private void RestartClock() => _clock.Restart();

    private void AdvancePreview(double elapsedMilliseconds)
    {
        var before = _session.Snapshot;
        _session.Advance(elapsedMilliseconds);
        var after = _session.Snapshot;
        var timelineEnded = before.IsPlaying && before.ElapsedMilliseconds < before.DurationMilliseconds
            && after.ElapsedMilliseconds >= after.DurationMilliseconds && after.PendingEvents > before.PendingEvents;
        if (timelineEnded && _numberConditions.IsChecked == true)
        {
            AddLog($"TimelineEnd: {before.SlideName}");
            try
            {
                var result = _session.DispatchStoredNumberEqualsRelativeActions();
                _status.Text = result.ActionsApplied == 0
                    ? "Timeline ended; the mapped Number comparison was false or had no bounded destination."
                    : $"Timeline ended; applied {result.ActionsApplied} mapped Number comparison relative action{(result.ActionsApplied == 1 ? "" : "s")}.";
                if (result.DestinationSlidePartName != null) RestartClock();
                AddLog(result.DestinationSlidePartName == null ? "No true mapped Number condition" : $"Conditional navigation: {_session.Snapshot.SlideName}");
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                _status.Text = "Number condition action blocked: " + error.Message;
                AddLog("Blocked Number condition action: " + error.Message);
            }
        }
        else if (timelineEnded && _relativeTriggers.IsChecked == true)
        {
            AddLog($"TimelineEnd: {before.SlideName}");
            try
            {
                var result = _session.DispatchRelativeActions(_relativePlan);
                _status.Text = result.ActionsApplied == 0
                    ? "Timeline ended; no mapped relative action applied."
                    : $"Timeline ended; applied {result.ActionsApplied} mapped relative action{(result.ActionsApplied == 1 ? "" : "s")}.";
                if (result.DestinationSlidePartName != null) RestartClock();
                AddLog(result.DestinationSlidePartName == null ? "No mapped relative action" : $"Relative navigation: {_session.Snapshot.SlideName}");
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                _status.Text = "Preview action blocked: " + error.Message;
                AddLog("Blocked relative action: " + error.Message);
            }
        }
        else if (timelineEnded && _automaticAdvance.IsChecked == true)
        {
            AddLog($"TimelineEnd: {before.SlideName}");
            try
            {
                var result = _session.DispatchStoredAutomaticAdvance();
                _status.Text = result.ActionsApplied == 0
                    ? "Timeline ended; the current slide has no bounded same-scene automatic destination."
                    : "Timeline ended; applied the stored automatic slide advance.";
                if (result.DestinationSlidePartName != null) RestartClock();
                AddLog(result.DestinationSlidePartName == null ? "No stored automatic destination" : $"Automatic navigation: {_session.Snapshot.SlideName}");
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                _status.Text = "Automatic advance blocked: " + error.Message;
                AddLog("Blocked automatic advance: " + error.Message);
            }
        }
        // Round 83: a visible layer's own timeline ended; its Hide this layer and Jump to slide actions run, as clicks do.
        if (_session.PendingLayerEndCount > 0)
        {
            try
            {
                foreach (var ended in _session.DispatchLayerTimelineEnds())
                {
                    var phrase = $"Layer {ended.LayerName} ended" + (ended.Hidden ? "; hid it" : "")
                        + (ended.Jump is { } jump ? $"; jumped to {jump.DestinationSlideName}" + (jump.Conditions is { Count: > 0 } ? " (its condition held)" : "") : "");
                    _status.Text = phrase + "."; AddLog(phrase);
                    if (ended.Jump != null) RestartClock();
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException)
            {
                _status.Text = "Layer timeline end blocked: " + error.Message;
                AddLog("Blocked layer timeline end: " + error.Message);
            }
        }
        Refresh();
    }

    private void Refresh()
    {
        var state = _session.Snapshot; _refreshing = true;
        try
        {
            _slide.Text = $"{state.SlideIndex:00} / {state.SlideName}";
            _time.Text = $"{Math.Min(state.ElapsedMilliseconds, state.DurationMilliseconds) / 1000:0.00} s of {state.DurationMilliseconds / 1000:0.00} s"
                + (state.ElapsedMilliseconds > state.DurationMilliseconds ? " (a layer is still playing)" : "");
            _seek.Maximum = state.DurationMilliseconds; _seek.Value = state.ElapsedMilliseconds;
            _destinations.SelectedItem = _project.Slides.First(slide => slide.PartName == state.SlidePartName);
            _play.IsEnabled = _session.CanPlay; // round 90: also past the base end while a paused layer still plays
            _pause.IsEnabled = state.IsPlaying; _back.IsEnabled = state.CanGoBack; _previous.IsEnabled = _session.CanPressPrevious; _next.IsEnabled = _session.CanPressNext;
            _numberValues.ItemsSource = _session.NumberValues.Count == 0
                ? new[] { "No mapped user Number variables" }
                : _session.NumberValues.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(item => $"{item.Key} = {item.Value.ToString("0.################", CultureInfo.InvariantCulture)}").ToArray();
            _objectStateList.ItemsSource = _session.ObjectStates.Count == 0 ? new[] { "No object with states on this slide" }
                : _session.ObjectStates.Select(item => $"{item.ObjectName} = {item.State}").ToArray();
            _visibleLayers.ItemsSource = _session.VisibleLayers.Count == 0 ? new[] { "No visible layer" }
                : _session.VisibleLayers.Select(layer => layer.LayerName + (layer.BlocksBase ? " (blocks the base slide)" : "")).ToArray();
            _textValues.ItemsSource = _session.TextValues.Count == 0
                ? new[] { "No mapped user Text variables" }
                : _session.TextValues.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(item => $"{item.Key} = \"{item.Value}\"").ToArray();
            _booleanValues.ItemsSource = _session.BooleanValues.Count == 0
                ? new[] { "No mapped user True/False variables" }
                : _session.BooleanValues.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(item => $"{item.Key} = {(item.Value ? "True" : "False")}").ToArray();
            var media = _session.MediaTimelineState;
            _mediaTimeline.ItemsSource = media.Count == 0
                ? new[] { "No mapped audio/video interval on this slide" }
                : media.Select(item => $"{item.Kind} | {item.ObjectName} | {item.Phase} | "
                    + $"{(item.PositionMilliseconds / 1000).ToString("0.00", CultureInfo.InvariantCulture)} / "
                    + $"{(item.DurationMilliseconds / 1000).ToString("0.00", CultureInfo.InvariantCulture)} s").ToArray();
            RefreshObjectActions(state);
            RefreshManualControls(state);
            RefreshQuizFeedback(state);
            RefreshTextEntries(state);
            LogVariableChangeResults();
            LogSlideStartResults();
            _actionLog.ItemsSource = _actionEntries.Count == 0 ? new[] { "No preview events yet" } : _actionEntries.ToArray();
        }
        finally { _refreshing = false; }
    }

    private void AddLog(string entry)
    {
        if (_actionEntries.Count == 100) _actionEntries.RemoveAt(0);
        _actionEntries.Add(entry);
    }

    private static string ManualKind(StoryPreviewManualVariableKind kind) => kind switch
    {
        StoryPreviewManualVariableKind.Number => "Number",
        StoryPreviewManualVariableKind.TrueFalse => "True/False",
        _ => "Text"
    };

    // The layer list follows the current slide; the buttons follow the selection and whether the layer is visible.
    private void RefreshManualControls(StoryPreviewSnapshot state)
    {
        if (!StringComparer.Ordinal.Equals(_manualLayerSlidePart, state.SlidePartName))
        {
            _manualLayerSlidePart = state.SlidePartName; _manualLayer.Items.Clear();
            foreach (var layer in _session.ManualLayers) _manualLayer.Items.Add(new ComboBoxItem { Content = layer.LayerName, Tag = layer.LayerId });
            if (_manualLayer.Items.Count > 0) _manualLayer.SelectedIndex = 0;
        }
        _manualVariable.IsEnabled = _manualValue.IsEnabled = _manualVariable.Items.Count > 0;
        _manualSet.IsEnabled = _manualVariable.SelectedItem is ComboBoxItem;
        _manualLayer.IsEnabled = _manualLayer.Items.Count > 0;
        var selected = (_manualLayer.SelectedItem as ComboBoxItem)?.Tag as string;
        _manualShow.IsEnabled = selected != null;
        _manualHide.IsEnabled = selected != null && _session.VisibleLayers.Any(layer => layer.LayerId.Equals(selected, StringComparison.OrdinalIgnoreCase));
    }

    internal void SetVariableByHand()
    {
        if (_manualVariable.SelectedItem is not ComboBoxItem { Tag: string name }) return;
        var change = _session.TrySetVariableByHand(name, _manualValue.Text);
        if (change == null)
        {
            var kind = _session.ManualVariables.FirstOrDefault(item => item.Name == name)?.Kind;
            _status.Text = kind switch
            {
                StoryPreviewManualVariableKind.Number => $"Not set: {name} is a Number variable; type a number such as 4 or -2.5.",
                StoryPreviewManualVariableKind.TrueFalse => $"Not set: {name} is a True/False variable; type True or False.",
                _ => $"Not set: the text for {name} is longer than 4,096 characters."
            };
            AddLog("Blocked value set by hand: " + name);
        }
        else
        {
            var quote = change.Kind == StoryPreviewManualVariableKind.Text ? "\"" : "";
            var phrase = $"By hand: set {change.VariableName} from {quote}{change.PreviousValue}{quote} to {quote}{change.Value}{quote}";
            _status.Text = phrase + " (transient; no trigger ran)."; AddLog(phrase);
        }
        Refresh();
    }

    internal void ShowLayerByHand()
    {
        if (_manualLayer.SelectedItem is not ComboBoxItem { Tag: string layerId }) return;
        var change = _session.TryShowLayerByHand(layerId);
        if (change == null)
        {
            _status.Text = "Layer not shown: one of its start actions could not run.";
            AddLog("Blocked layer shown by hand");
        }
        else
        {
            _status.Text = $"Showed layer {change.LayerName} by hand; its timeline plays and its end actions run when it ends.";
            AddLog($"By hand: showed layer {change.LayerName}{(change.AlsoHidden.Count > 0 ? $" (hid {string.Join(", ", change.AlsoHidden)})" : "")}{(change.StartChanges.Count > 0 ? $" [{string.Join("; ", change.StartChanges)}]" : "")}");
            RestartClock();
        }
        Refresh();
    }

    internal void HideLayerByHand()
    {
        if (_manualLayer.SelectedItem is not ComboBoxItem { Tag: string layerId }) return;
        var change = _session.TryHideLayerByHand(layerId);
        if (change == null) { _status.Text = "That layer is not visible."; AddLog("Blocked layer hidden by hand"); }
        else { _status.Text = $"Hid layer {change.LayerName} by hand."; AddLog($"By hand: hid layer {change.LayerName}"); }
        Refresh();
    }

    // One typing field per bound Text Entry box on the current slide, rebuilt when the slide changes. Leaving the field
    // (or pressing Enter) runs the box's stored lost-focus trigger in transient state.
    private void RefreshTextEntries(StoryPreviewSnapshot state)
    {
        if (!StringComparer.Ordinal.Equals(_textEntrySlidePart, state.SlidePartName))
        {
            _textEntrySlidePart = state.SlidePartName; _textEntries.Children.Clear(); _textBoxes.Clear();
            var slide = _project.Slides.Single(item => item.PartName == state.SlidePartName);
            foreach (var binding in _session.TextEntryBindings.Where(item => item.SlidePartName == state.SlidePartName))
            {
                var target = slide.Objects.Single(item => item.Id.Equals(binding.ObjectId, StringComparison.OrdinalIgnoreCase) && item.LayerId.Length == 0 && !item.IsInherited);
                var label = new TextBlock { Text = $"{binding.ObjectName} sets {binding.VariableName}", FontSize = 11, TextWrapping = TextWrapping.Wrap };
                var box = new TextBox { MaxLength = binding.MaxLength, AcceptsReturn = false, Margin = new Thickness(0, 2, 0, 6), TabIndex = 100 + _textBoxes.Count,
                    Text = _session.TextValues.TryGetValue(binding.VariableName, out var current) ? current : "" };
                AutomationProperties.SetName(box, $"Type into {binding.ObjectName} (sets {binding.VariableName})");
                AutomationProperties.SetHelpText(box, $"When focus leaves this field, or you press Enter, the preview sets {binding.VariableName} to what you typed, as the stored Text Entry trigger does. The project is unchanged.");
                box.LostKeyboardFocus += (_, _) => CommitTextEntry(box);
                box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { CommitTextEntry(box); e.Handled = true; } };
                _textBoxes.Add(box, (target, binding)); _textEntries.Children.Add(label); _textEntries.Children.Add(box);
            }
            if (_textBoxes.Count == 0)
                _textEntries.Children.Add(new TextBlock { Text = "No mapped Text Entry box on this slide.", FontSize = 11, TextWrapping = TextWrapping.Wrap });
        }
        foreach (var pair in _textBoxes)
        {
            var start = Math.Max(0, pair.Value.Target.StartMs); var end = start + Math.Max(0, pair.Value.Target.DurationMs);
            pair.Key.IsEnabled = pair.Value.Target.IsVisible && state.ElapsedMilliseconds >= start && state.ElapsedMilliseconds <= end;
        }
    }

    // One button per quiz feedback layer on the current slide, rebuilt when the slide changes; all are disabled while a
    // feedback layer is visible, as after a submission.
    private void RefreshQuizFeedback(StoryPreviewSnapshot state)
    {
        if (!StringComparer.Ordinal.Equals(_quizSlidePart, state.SlidePartName))
        {
            _quizSlidePart = state.SlidePartName; _quizFeedback.Children.Clear(); _quizButtons.Clear(); _answerButtons.Clear();
            // Gradable multiple-choice questions first: submitting an answer grades it from the stored correctness.
            foreach (var question in _session.Questions)
            {
                _quizFeedback.Children.Add(new TextBlock { Text = "Question: " + question.Name, FontSize = 11, TextWrapping = TextWrapping.Wrap });
                foreach (var choice in question.Choices)
                {
                    var answer = new Button { Content = "Answer: " + choice.Label, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 5),
                        HorizontalAlignment = HorizontalAlignment.Stretch, TabIndex = 95 };
                    AutomationProperties.SetName(answer, $"Submit answer {choice.Label}");
                    AutomationProperties.SetHelpText(answer, "Submits this answer: the preview grades it from the question's stored correct answer and shows the feedback layer Storyline names for that result. Points, attempts and quiz results are not recorded.");
                    answer.Click += (_, _) => SubmitAnswer(answer);
                    _answerButtons.Add(answer, (question.InteractionId, choice.ObjectId)); _quizFeedback.Children.Add(answer);
                }
            }
            foreach (var layer in _session.QuizFeedbackLayers)
            {
                var button = new Button { Content = "Show feedback: " + layer.LayerName, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 5),
                    HorizontalAlignment = HorizontalAlignment.Stretch, TabIndex = 95 + Math.Min(4, _quizButtons.Count) };
                AutomationProperties.SetName(button, "Show quiz feedback " + layer.LayerName);
                AutomationProperties.SetHelpText(button, $"Shows the feedback layer {layer.LayerName} as if the question had been submitted with that result, and runs its start actions. The preview does not grade answers, count attempts or record quiz results.");
                button.Click += (_, _) => ShowQuizFeedback(button);
                _quizButtons.Add(button, layer.LayerId); _quizFeedback.Children.Add(button);
            }
            if (_quizButtons.Count == 0 && _answerButtons.Count == 0)
                _quizFeedback.Children.Add(new TextBlock { Text = "No quiz feedback layer on this slide.", FontSize = 11, TextWrapping = TextWrapping.Wrap });
        }
        var feedbackVisible = _session.VisibleLayers.Any(layer => layer.IsQuizFeedback);
        foreach (var button in _quizButtons.Keys.Concat(_answerButtons.Keys)) button.IsEnabled = !feedbackVisible;
    }

    internal void SubmitAnswer(Button button)
    {
        if (!_answerButtons.TryGetValue(button, out var target)) return;
        var grade = _session.TrySubmitAnswer(target.InteractionId, target.ChoiceId);
        if (grade == null)
        {
            _status.Text = "Answer blocked: a feedback layer is visible, or the feedback layer could not be shown.";
            AddLog("Blocked answer");
        }
        else
        {
            var (status, line) = GradeText(grade);
            _status.Text = status;
            AddLog(line);
        }
        Refresh();
    }

    /// <summary>The status text and log line for a graded answer.</summary>
    private static (string Status, string Log) GradeText(StoryPreviewGrade grade)
    {
        var result = grade.IsCorrect ? "correct" : "incorrect";
        var status = $"Graded {grade.ChoiceLabel} as {result}" + (grade.Feedback == null ? " (the question has no feedback layer for this result)." : $"; showed feedback {grade.Feedback.LayerName}.");
        var change = grade.Feedback;
        var submitted = grade.SubmitChanges is { Count: > 0 } list ? $" [{string.Join("; ", list)}]" : "";
        if (grade.PlayedSound != null) submitted += $" (played sound {grade.PlayedSound})";
        // Round 96: a Submit-bound jump whose conditions held left the slide.
        if (grade.Jump != null)
        {
            status = $"Graded {grade.ChoiceLabel} as {result}; the Submit button's jump went to {grade.Jump.DestinationSlideName}.";
            submitted += $" then jumped to {grade.Jump.DestinationSlideName}";
        }
        // Round 98: no feedback layer for this result, so the preview went on to the next slide, as Storyline does.
        if (grade.AdvancedToSlideName != null)
        {
            status = $"Graded {grade.ChoiceLabel} as {result}; with no feedback layer for this result, went on to {grade.AdvancedToSlideName}.";
            submitted += $" then went on to {grade.AdvancedToSlideName}";
        }
        return (status, $"Answer: {grade.ChoiceLabel} graded {result}{submitted}" + (change == null ? "" : $" then showed layer {change.LayerName}{(change.AlsoHidden.Count > 0 ? $" (hid {string.Join(", ", change.AlsoHidden)})" : "")}{(change.StartChanges.Count > 0 ? $" [{string.Join("; ", change.StartChanges)}]" : "")}"));
    }

    internal void ShowQuizFeedback(Button button)
    {
        if (!_quizButtons.TryGetValue(button, out var layerId)) return;
        var change = _session.TryShowQuizFeedback(layerId);
        if (change == null)
        {
            _status.Text = "Quiz feedback blocked: another feedback layer is visible, or its start actions could not run.";
            AddLog("Blocked quiz feedback");
        }
        else
        {
            _status.Text = $"Showed quiz feedback {change.LayerName} (you chose the result; nothing was graded).";
            AddLog($"Quiz feedback: showed layer {change.LayerName}{(change.AlsoHidden.Count > 0 ? $" (hid {string.Join(", ", change.AlsoHidden)})" : "")}{(change.StartChanges.Count > 0 ? $" [{string.Join("; ", change.StartChanges)}]" : "")}");
        }
        Refresh();
    }

    internal void CommitTextEntry(TextBox box)
    {
        if (_refreshing || !_textBoxes.TryGetValue(box, out var entry)) return;
        if (_session.TextValues.TryGetValue(entry.Binding.VariableName, out var current) && current == box.Text) return;
        var change = _session.TryCommitTextEntry(entry.Target, box.Text);
        if (change == null)
        {
            _status.Text = $"Text entry blocked: {entry.Binding.ObjectName} is not active at the current preview position, or the text does not fit.";
            AddLog("Blocked text entry: " + entry.Binding.ObjectName);
        }
        else
        {
            _status.Text = $"Set {change.VariableName} to \"{change.Value}\" in transient preview state.";
            AddLog($"Text entry: {entry.Binding.ObjectName} set {change.VariableName} from \"{change.PreviousValue}\" to \"{change.Value}\"");
        }
        Refresh();
    }

    private void RefreshObjectActions(StoryPreviewSnapshot state)
    {
        if (!StringComparer.Ordinal.Equals(_objectActionSlidePart, state.SlidePartName))
        {
            _objectActionSlidePart = state.SlidePartName; _objectActions.Children.Clear(); _objectButtons.Clear();
            if (!_objectActionTargets.TryGetValue(state.SlidePartName, out var targets) || targets.Count == 0)
            {
                _objectActions.Children.Add(new TextBlock { Text = "No closed mapped object action on this slide.", FontSize = 11, TextWrapping = TextWrapping.Wrap });
            }
            else foreach (var target in targets)
            {
                var layerName = target.LayerId.Length == 0 ? null : _project.Slides.Single(item => item.PartName == state.SlidePartName).Layers
                    .Single(layer => layer.Id.Equals(target.LayerId, StringComparison.OrdinalIgnoreCase)).Name;
                var button = new Button { Content = layerName == null ? target.Name : $"{target.Name} (layer {layerName})", Tag = target, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 5), HorizontalAlignment = HorizontalAlignment.Stretch, TabIndex = 10 + _objectButtons.Count };
                AutomationProperties.SetName(button, "Activate " + target.Name);
                AutomationProperties.SetHelpText(button, "Mouse click or keyboard Enter runs only the closed stored Number Add, Subtract or Set Literal, True/False Set and Text copy actions in transient preview state, then the object's Jump to slide, if it has a closed one." + ClickOwnerNote(target));
                button.PreviewMouseLeftButtonUp += ObjectAction_MousePrimary;
                button.PreviewKeyDown += ObjectAction_KeyDown;
                _objectButtons.Add(button, target); _objectActions.Children.Add(button);
            }
        }
        foreach (var pair in _objectButtons)
        {
            var start = Math.Max(0, pair.Value.StartMs); var end = start + Math.Max(0, pair.Value.DurationMs);
            // A layer object is active whenever its layer is visible; a base object follows the playhead and is blocked
            // while a visible layer blocks the base slide.
            pair.Key.IsEnabled = pair.Value.IsVisible && _session.IsObjectReachable(pair.Value)
                && (pair.Value.LayerId.Length > 0 || state.ElapsedMilliseconds >= start && state.ElapsedMilliseconds <= end);
        }
    }

    // Round 89: what the slide's "when variable changes" Change state actions did since the last refresh, logged before the
    // slide starts, since a click's changes come before the slide its jump opens.
    private void LogVariableChangeResults()
    {
        foreach (var result in _session.DrainVariableChangeResults())
        {
            AddLog(VariableChangePhrase(result));
            _status.Text += $" When {string.Join(", ", result.VariableNames)} changed, {result.StateChanges.Count} object{(result.StateChanges.Count == 1 ? "" : "s")} changed state.";
        }
    }

    // Round 89: "When PiecePosition changed: Picture 3 to 5", at most three state changes shown.
    internal static string VariableChangePhrase(StoryPreviewVariableChangeResult result) =>
        $"When {string.Join(", ", result.VariableNames)} changed: "
        + string.Join("; ", result.StateChanges.Take(3).Select(change => $"{change.ObjectName} {change.PreviousState} to {change.State}"))
        + (result.StateChanges.Count > 3 ? $"; and {result.StateChanges.Count - 3} more" : "");

    // Logs what the stored slide-start actions did on each visit since the last refresh. Every navigation path
    // (manual, Back, a dispatched route) ends in Refresh, so each visit is logged once and in order.
    private void LogSlideStartResults()
    {
        foreach (var result in _session.DrainSlideStartResults())
        {
            if (result.BlockedReason != null)
            {
                _status.Text = $"Slide-start actions on {result.SlideName} blocked: {result.BlockedReason}";
                AddLog($"Blocked slide-start actions: {result.SlideName}: {result.BlockedReason}");
                continue;
            }
            var startTexts = result.TextChanges ?? [];
            var startStates = result.StateChanges ?? [];
            var count = result.Changes.Count + result.BooleanChanges.Count + startTexts.Count;
            _status.Text = $"Slide start on {result.SlideName}: applied {count} stored variable action{(count == 1 ? "" : "s")} to transient preview state.";
            // Round 85: the slide's start Change state actions whose conditions held, such as "Rectangle Normal to Hit".
            var stated = startStates.Count == 0 ? "" : " [states: " + string.Join("; ", startStates.Take(3).Select(change => $"{change.ObjectName} {change.PreviousState} to {change.State}"))
                + (startStates.Count > 3 ? $"; and {startStates.Count - 3} more" : "") + "]";
            if (startStates.Count > 0) _status.Text += $" Changed the state of {startStates.Count} object{(startStates.Count == 1 ? "" : "s")}.";
            // Round 91: the slide's start Show layer actions whose conditions held.
            var layered = StartLayersPhrase(result);
            foreach (var change in (result.LayerChanges ?? []).Where(change => change.Shown)) _status.Text += $" Showed layer {change.LayerName}.";
            AddLog($"Slide start: {result.SlideName} ({DescribeChanges(result.Changes.Select(change => (change.EventSequence, change.RuleOrder, NumberPhrase(change.Operation, change.VariableName, change.PreviousValue, change.Literal, change.Value)))
                .Concat(startTexts.Select(change => (change.Sequence, change.RuleOrder, $"Copy {change.SourceVariableName}: {change.VariableName} from \"{change.PreviousValue}\" to \"{change.Value}\""))), result.BooleanChanges)}){stated}{layered}{StartJumpPhrase(result)}");
            if (result.StartJumpTaken && result.StartJump is { } jumped) _status.Text += $" Its start jump went to {jumped.DestinationSlideName}.";
            if (result.ElseTaken && result.StartJump?.Else is { } otherwise) _status.Text += $" Its start jump's Else went to {otherwise.DestinationSlideName}.";
        }
    }

    /// <summary>One bounded log phrase per change, such as "Subtract 1: Lives from 3 to 2".</summary>
    internal static string DescribeNumberChanges(IReadOnlyList<StoryPreviewObjectNumberChange> changes) =>
        DescribeChanges(changes.Select(change => (change.ActivationSequence, change.RuleOrder,
            NumberPhrase(change.Operation, change.VariableName, change.PreviousValue, change.Literal, change.Value))), []);

    private static string NumberPhrase(StoryNumberOperation operation, string variable, double before, double literal, double after)
    {
        static string Number(double value) => value.ToString("0.################", CultureInfo.InvariantCulture);
        return $"{StoryNumberOperations.Verb(operation)} {Number(literal)}: {variable} from {Number(before)} to {Number(after)}";
    }

    // Number and True/False changes merged in event then source order, at most three shown, such as
    // "Set True: Done from False to True".
    private static string DescribeChanges(IEnumerable<(long Sequence, int Order, string Phrase)> numbers, IEnumerable<StoryPreviewBooleanChange> booleans)
    {
        static string Truth(bool value) => value ? "True" : "False";
        var phrases = numbers.Concat(booleans.Select(change => (change.EventSequence, change.RuleOrder,
                $"Set {Truth(change.Value)}: {change.VariableName} from {Truth(change.PreviousValue)} to {Truth(change.Value)}")))
            .OrderBy(item => item.Item1).ThenBy(item => item.Item2).Select(item => item.Item3).ToArray();
        if (phrases.Length == 0) return "0 Number actions";
        var text = string.Join("; ", phrases.Take(3));
        return phrases.Length > 3 ? $"{text}; and {phrases.Length - 3} more" : text;
    }

    private void ObjectAction_MousePrimary(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Button button || !_objectButtons.TryGetValue(button, out var target)) return;
        e.Handled = true; ActivateObjectAction(button, target, StoryPreviewObjectActivationSource.MousePrimary);
    }

    private void ObjectAction_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not Button button || !_objectButtons.TryGetValue(button, out var target)) return;
        e.Handled = true; ActivateObjectAction(button, target, StoryPreviewObjectActivationSource.KeyboardEnter);
    }

    private void ActivateObjectAction(Button button, StoryObject target, StoryPreviewObjectActivationSource source)
    {
        if (!_session.TryObserveObjectActivation(target, source, button.Focusable && button.IsEnabled, button.IsHitTestVisible && button.IsEnabled))
        {
            _status.Text = "Object action blocked because its exact accessible owner is not active at the current preview position.";
            AddLog("Blocked object activation: " + target.Name); Refresh(); return;
        }
        try
        {
            var result = _session.DispatchStoredObjectNumberAdds();
            var booleanChanges = result.BooleanChanges ?? [];
            var textChanges = result.TextChanges ?? [];
            var applied = result.NumberActionsApplied + booleanChanges.Count + textChanges.Count;
            _status.Text = applied == 0
                ? "The accessible object activation had no closed stored variable action."
                : $"Applied {applied} stored variable action{(applied == 1 ? "" : "s")} to transient preview state.";
            var notRun = NotRunPhrase(target);
            if (notRun.Length > 0) _status.Text += $" Not run in the preview: {notRun}.";
            var layerChanges = result.LayerChanges ?? [];
            var layered = string.Concat(layerChanges.Select(change => change.Shown
                ? $" then showed layer {change.LayerName}{(change.AlsoHidden.Count > 0 ? $" (hid {string.Join(", ", change.AlsoHidden)})" : "")}{(change.StartChanges.Count > 0 ? $" [{string.Join("; ", change.StartChanges)}]" : "")}"
                : $" then hid layer {change.LayerName}"));
            foreach (var change in layerChanges) _status.Text += change.Shown ? $" Showed layer {change.LayerName}." : $" Hid layer {change.LayerName}.";
            var stated = result.StateChanges is { Count: > 0 } states ? " [states: " + string.Join("; ", states.Select(change => $"{change.ObjectName} {change.PreviousState} to {change.State}")) + "]" : "";
            var jumped = layered + stated + (result.Jump == null ? "" : $" then {JumpPhrase(result.Jump)}");
            if (result.Jump != null) _status.Text += $" Jumped to {result.Jump.DestinationSlideName}.";
            // Round 85: a conditional jump whose condition did not hold leaves the click on this slide.
            if (result.JumpNotTaken is { } stayed)
            {
                jumped += $" (stayed: {JumpPhrase(stayed)} runs only when {ConditionPhrase(stayed)})";
                _status.Text += $" Did not jump to {stayed.DestinationSlideName}: its condition does not hold.";
            }
            var described = DescribeChanges(result.Changes.Select(change => (change.ActivationSequence, change.RuleOrder, NumberPhrase(change.Operation, change.VariableName, change.PreviousValue, change.Literal, change.Value)))
                .Concat(textChanges.Select(change => (change.Sequence, change.RuleOrder, $"Copy {change.SourceVariableName}: {change.VariableName} from \"{change.PreviousValue}\" to \"{change.Value}\""))), booleanChanges);
            // A click with only layer actions or a jump says what it did, not "0 Number actions".
            var parenthesis = applied == 0 && jumped.Length > 0 ? "" : $" ({described})";
            AddLog($"{(source == StoryPreviewObjectActivationSource.MousePrimary ? "Mouse" : "Keyboard Enter")} activation: {target.Name}{parenthesis}{jumped}{(notRun.Length > 0 ? $" [not run: {notRun}]" : "")}");
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            _status.Text = "Object action blocked: " + error.Message;
            AddLog("Blocked object action: " + error.Message);
        }
        Refresh();
    }

    // The OnClick actions on this object that the preview does not run, in plain words, such as "Reset results, Jump to slide".
    internal string NotRunPhrase(StoryObject target)
    {
        if (!_objectClickOwners.TryGetValue((target.PartName, target.Id.ToLowerInvariant()), out var owner)) return "";
        return string.Join(", ", owner.NotRunActions.Select(action => action switch
        {
            "ResetQuizSL" => "Reset results",
            "jumpToSlide" => "Jump to slide",
            _ => action
        }));
    }

    private string ClickOwnerNote(StoryObject target)
    {
        if (!_objectClickOwners.TryGetValue((target.PartName, target.Id.ToLowerInvariant()), out var owner)) return "";
        var note = owner.StateCount > 0 ? " Its state changes (such as Hover, Down or Visited) are not shown." : "";
        foreach (var action in owner.LayerActions ?? [])
            note += action.Kind == StoryPreviewLayerActionKind.Show ? $" It shows layer {action.LayerName}." : $" It hides layer {action.LayerName}.";
        if (owner.Jump != null) note += owner.Jump.IsConditional
            ? $" Then it jumps to {owner.Jump.DestinationSlideName} when {ConditionPhrase(owner.Jump)}."
            : $" Then it jumps to {owner.Jump.DestinationSlideName}.";
        var notRun = NotRunPhrase(target);
        return notRun.Length > 0 ? note + $" Not run in the preview: {notRun}." : note;
    }

    // Round 85: a jump's conditions in plain words, such as "Rectangle is Normal" or "Score is equal to 3 or Rectangle is Hit".
    // Round 88: " then Jump to Win" or " (stayed: Jump to Win runs only when PiecePosition is greater than or equal to 44)".
    // Round 91: the layers a slide's start Show layer actions showed, in order, with the layers each one hid.
    internal static string StartLayersPhrase(StoryPreviewSlideStartResult result) =>
        string.Concat((result.LayerChanges ?? []).Where(change => change.Shown)
            .Select(change => $" then showed layer {change.LayerName}{(change.AlsoHidden.Count > 0 ? $" (hid {string.Join(", ", change.AlsoHidden)})" : "")}"));

    // Rounds 92 and 93: presses a player button and logs what the slide's trigger for it did.
    private void PressPlayerButton(StoryPreviewPlayerButton button)
    {
        if (_session.Press(button) is not { } result) return;
        AddLog(PlayerButtonPhrase(result));
        _status.Text = result.Taken ? $"{button} button: {_session.Snapshot.SlideName}."
            : result.ElseTaken ? $"{button} button: its conditions do not hold, so its Else went to {_session.Snapshot.SlideName}."
            : $"{button} button: the slide's {button} trigger did not run (its conditions do not hold).";
        RestartClock(); Refresh();
    }

    internal static string PlayerButtonPhrase(StoryPreviewPlayerButtonResult result)
    {
        var jump = result.Jump;
        var phrase = JumpPhrase(new StoryPreviewObjectClickJump(jump.SlidePartName, "", jump.Kind, jump.DestinationSlidePartName, jump.DestinationSlideName, jump.TriggerId, jump.Order,
            jump.Conditions, jump.StateConditions, jump.AnyOf));
        if (result.ElseTaken && jump.Else is { } other)
            return $"{jump.Button} button on {result.SlideName}: Else, {ElsePhrase(jump.SlidePartName, other)} ({phrase} runs only when {TermsPhrase(jump.Conditions, jump.StateConditions, jump.AnyOf)})";
        return result.Taken ? $"{jump.Button} button on {result.SlideName}: {phrase}"
            : $"{jump.Button} button on {result.SlideName}: stayed ({phrase} runs only when {TermsPhrase(jump.Conditions, jump.StateConditions, jump.AnyOf)})";
    }

    // Round 97: an Else branch's jump, worded like any click jump.
    internal static string ElsePhrase(string slidePartName, StoryPreviewElseJump jump) =>
        JumpPhrase(new StoryPreviewObjectClickJump(slidePartName, "", jump.Kind, jump.DestinationSlidePartName, jump.DestinationSlideName, jump.TriggerId, 0));

    internal static string StartJumpPhrase(StoryPreviewSlideStartResult result)
    {
        if (result.StartJump is not { } jump) return "";
        var phrase = JumpPhrase(new StoryPreviewObjectClickJump(jump.SlidePartName, "", jump.Kind, jump.DestinationSlidePartName, jump.DestinationSlideName, jump.TriggerId, jump.Order,
            jump.Conditions, jump.StateConditions, jump.AnyOf));
        if (result.StartJumpTaken) return $" then {phrase}";
        if (result.ElseTaken && jump.Else is { } other) return $" then, as {TermsPhrase(jump.Conditions, jump.StateConditions, jump.AnyOf)} did not hold, Else {ElsePhrase(jump.SlidePartName, other)}";
        if (result.StartJumpNote != null) return $" ({phrase} {result.StartJumpNote})";
        return jump.IsConditional ? $" (stayed: {phrase} runs only when {TermsPhrase(jump.Conditions, jump.StateConditions, jump.AnyOf)})" : "";
    }

    internal static string ConditionPhrase(StoryPreviewObjectClickJump jump) => TermsPhrase(jump.Conditions, jump.StateConditions, jump.AnyOf);

    internal static string TermsPhrase(IReadOnlyList<StoryPreviewNumberConditionTerm>? conditions, IReadOnlyList<StoryPreviewStateConditionTerm>? stateConditions, bool anyOf)
    {
        static string Number(double value) => value.ToString("0.################", CultureInfo.InvariantCulture);
        static string Variable(StoryPreviewNumberConditionTerm term) => term switch
        {
            { TextOperator: { } text, OtherVariableName: null } => StoryTextComparisons.Describe(term.VariableName, text, term.TextValue ?? ""),
            { TextOperator: { } text } => $"{term.VariableName} {StoryTextComparisons.Label(text)} {term.OtherVariableName}",
            { TrueFalseValue: { } truth, OtherVariableName: null } => $"{term.VariableName} is {(truth ? "True" : "False")}",
            { TrueFalseValue: not null } => $"{term.VariableName} is equal to {term.OtherVariableName}",
            { OtherVariableName: { } other } => $"{term.VariableName} {StoryNumberComparisons.Words(term.Operator)} {other}",
            _ => $"{term.VariableName} {StoryNumberComparisons.Words(term.Operator)} {Number(term.Literal)}"
        };
        var phrases = (conditions ?? []).Select(Variable).Concat((stateConditions ?? []).Select(term => $"{term.ObjectName} is {term.StateName}"));
        return string.Join(anyOf ? " or " : " and ", phrases);
    }

    // "Jump to Gameboard", "Next slide: Slide 2" or "Previous slide: Slide 1".
    private static string JumpPhrase(StoryPreviewObjectClickJump jump) => jump.Kind switch
    {
        StoryPreviewClickJumpKind.Next => $"Next slide: {jump.DestinationSlideName}",
        StoryPreviewClickJumpKind.Previous => $"Previous slide: {jump.DestinationSlideName}",
        _ => $"Jump to {jump.DestinationSlideName}"
    };
}
