using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

// Round 38: "Add click action..." adds a Number Adjust variable trigger to the selected base-slide object.
public partial class MainWindow
{
    private Func<ObjectNumberActionDialog, bool?> _showObjectNumberActionDialog = dialog => dialog.ShowDialog();
    private Button? _addClickActionButton;
    private ComboBox? _clickActionCombo;
    private Button? _deleteClickActionButton;
    private Button? _editClickActionButton;
    private Button? _addBooleanClickActionButton;
    private Func<ObjectBooleanActionDialog, bool?> _showObjectBooleanActionDialog = dialog => dialog.ShowDialog();
    private Button? _moveClickActionEarlierButton;
    private Button? _addTextClickActionButton;
    private Button? _addJumpClickActionButton;
    private Button? _addLayerClickActionButton;
    private Button? _addHideLayerClickActionButton;
    private Button? _addStateClickActionButton;
    private ComboBox? _startActionCombo;
    private Button? _addStartActionButton, _addBooleanStartActionButton, _deleteStartActionButton;
    private Button? _editStartActionButton, _moveStartActionEarlierButton, _moveStartActionLaterButton;

    // Round 55: edit a start action in place and move it earlier or later.
    private Button EditStartActionButton => StartButton(ref _editStartActionButton, "EditStartActionButton", "Edit start action...", "Edit the selected start action", EditStartAction_Click);
    private Button MoveStartActionEarlierButton => StartButton(ref _moveStartActionEarlierButton, "MoveStartActionEarlierButton", "Run start action earlier", "Move the selected start action one place earlier", (_, _) => MoveStartAction(true));
    private Button MoveStartActionLaterButton => StartButton(ref _moveStartActionLaterButton, "MoveStartActionLaterButton", "Run start action later", "Move the selected start action one place later", (_, _) => MoveStartAction(false));

    private void RefreshStartActionSelection()
    {
        var combo = StartActionCombo; var index = combo.SelectedIndex; var count = combo.Items.Count;
        var enabled = StartActionsAvailable && index >= 0 && index < count;
        if (_deleteStartActionButton != null) _deleteStartActionButton.IsEnabled = enabled;
        if (_editStartActionButton != null) _editStartActionButton.IsEnabled = enabled;
        if (_moveStartActionEarlierButton != null) _moveStartActionEarlierButton.IsEnabled = enabled && index > 0;
        if (_moveStartActionLaterButton != null) _moveStartActionLaterButton.IsEnabled = enabled && index < count - 1;
    }

    private void EditStartAction_Click(object sender, RoutedEventArgs e)
    {
        if (!StartActionsAvailable || StartActionCombo.SelectedItem is not StoryObjectNumberActionItem selected || !ResolveDrafts()) return;
        var slide = _slide!; var project = _project!; Action apply;
        if (selected.BooleanValue != null)
        {
            var dialog = new ObjectBooleanActionDialog(slide.Name, project.GetObjectBooleanActionVariables(), selected, slide.Name); if (IsVisible) dialog.Owner = this;
            if (_showObjectBooleanActionDialog(dialog) != true || dialog.VariableName is not { } flag) return;
            var value = dialog.Value; apply = () => project.UpdateSlideStartBooleanAction(slide, selected.TriggerId, flag, value, _layerId);
        }
        else if (selected.SourceVariableName != null)
        {
            var dialog = new ObjectTextActionDialog(slide.Name, project.GetObjectTextActionVariables(), selected, slide.Name); if (IsVisible) dialog.Owner = this;
            if (_showObjectTextActionDialog(dialog) != true || dialog.VariableName is not { } target || dialog.SourceVariableName is not { } source) return;
            apply = () => project.UpdateSlideStartTextCopyAction(slide, selected.TriggerId, target, source, _layerId);
        }
        else
        {
            var variables = project.GetObjectNumberActionVariables(); if (variables.Count == 0) return;
            var dialog = new ObjectNumberActionDialog(slide.Name, variables, selected, slide.Name); if (IsVisible) dialog.Owner = this;
            if (_showObjectNumberActionDialog(dialog) != true || dialog.VariableName is not { } variable || dialog.Literal is not { } literal) return;
            var operation = dialog.Operation; apply = () => project.UpdateSlideStartNumberAction(slide, selected.TriggerId, variable, operation, literal, _layerId);
        }
        try
        {
            apply();
            var updated = project.GetSlideStartActions(slide, _layerId).FirstOrDefault(item => item.TriggerId == selected.TriggerId);
            AfterStartActionChange(slide.PartName, _runIndex, $"Changed start action on {slide.Name}: {selected.Display} is now {updated?.Display}. Undo restores it.");
        }
        catch (Exception error) { ShowError("Could not edit start action", error); }
    }

    private void MoveStartAction(bool earlier)
    {
        if (!StartActionsAvailable || StartActionCombo.SelectedItem is not StoryObjectNumberActionItem selected || !ResolveDrafts()) return;
        var slide = _slide!; var project = _project!;
        try
        {
            project.MoveSlideStartAction(slide, selected.TriggerId, earlier, _layerId);
            var position = project.GetSlideStartActions(slide, _layerId).ToList().FindIndex(item => item.TriggerId == selected.TriggerId) + 1;
            AfterStartActionChange(slide.PartName, _runIndex, $"Moved start action on {slide.Name}: {selected.Display} now runs {Ordinal(position)}. Undo restores the order.");
        }
        catch (Exception error) { ShowError("Could not move start action", error); }
    }

    // Round 54: the selected base slide's "when the timeline starts" Number and True/False actions.
    private ComboBox StartActionCombo
    {
        get
        {
            if (_startActionCombo != null) return _startActionCombo;
            _startActionCombo = new ComboBox { Name = "StartActionCombo", MinWidth = 220, IsEnabled = false, Margin = new Thickness(7, 0, 0, 7), HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(_startActionCombo, "Start actions of the selected slide");
            AutomationProperties.SetHelpText(_startActionCombo, "The Adjust variable triggers that run when the slide's timeline starts, in the order they run.");
            _startActionCombo.SelectionChanged += (_, _) => RefreshStartActionSelection();
            RegisterName(_startActionCombo.Name, _startActionCombo);
            return _startActionCombo;
        }
    }

    private Button StartButton(ref Button? field, string name, string content, string automationName, RoutedEventHandler handler)
    {
        if (field != null) return field;
        field = new Button { Name = name, Content = content, IsEnabled = false, Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
        AutomationProperties.SetName(field, automationName); field.Click += handler; RegisterName(name, field);
        return field;
    }

    private Button AddStartActionButton => StartButton(ref _addStartActionButton, "AddStartActionButton", "Add start action...", "Add a Number action that runs when the slide's timeline starts", AddStartAction_Click);
    private Button AddBooleanStartActionButton => StartButton(ref _addBooleanStartActionButton, "AddBooleanStartActionButton", "Add True/False start action...", "Add a True/False action that runs when the slide's timeline starts", AddBooleanStartAction_Click);
    private Button? _addTextStartActionButton;
    // Round 58: a Text copy that runs when the slide's timeline starts.
    private Button AddTextStartActionButton => StartButton(ref _addTextStartActionButton, "AddTextStartActionButton", "Add Text start action...", "Add a Text copy that runs when the slide's timeline starts", AddTextStartAction_Click);

    private void AddTextStartAction_Click(object sender, RoutedEventArgs e)
    {
        if (!StartActionsAvailable || !ResolveDrafts()) return;
        var slide = _slide!; var variables = _project!.GetObjectTextActionVariables(); if (variables.Count < 2) return;
        var dialog = new ObjectTextActionDialog(slide.Name, variables, null, slide.Name); if (IsVisible) dialog.Owner = this;
        if (_showObjectTextActionDialog(dialog) != true || dialog.VariableName is not { } variable || dialog.SourceVariableName is not { } source) return;
        try
        {
            _project.CreateSlideStartTextCopyAction(slide, variable, source, _layerId);
            AfterStartActionChange(slide.PartName, _runIndex, $"Added start action on {slide.Name}: Set {variable} to the value of {source}. The independent preview runs it on each visit; Undo removes it.");
        }
        catch (Exception error) { ShowError("Could not add start action", error); }
    }

    private Button DeleteStartActionButton => StartButton(ref _deleteStartActionButton, "DeleteStartActionButton", "Delete start action", "Delete the selected start action", DeleteStartAction_Click);

    // Round 59: on the base slide, or on the regular layer being edited.
    private bool StartActionsAvailable => !_busy && !_storyView && _project != null && _slide != null;

    private void RefreshStartActionControls()
    {
        var combo = StartActionCombo; var add = AddStartActionButton; var flag = AddBooleanStartActionButton; var delete = DeleteStartActionButton;
        var edit = EditStartActionButton; var up = MoveStartActionEarlierButton; var down = MoveStartActionLaterButton; var text = AddTextStartActionButton;
        foreach (var element in new FrameworkElement[] { combo, add, flag, text, edit, delete, up, down }) { TriggerPanel.Children.Remove(element); TriggerPanel.Children.Add(element); }
        var available = StartActionsAvailable && _project!.CanCreateSlideStartAction(_slide, _layerId);
        add.IsEnabled = available && _project!.GetObjectNumberActionVariables().Count > 0;
        flag.IsEnabled = available && _project!.GetObjectBooleanActionVariables().Count > 0;
        text.IsEnabled = available && _project!.GetObjectTextActionVariables().Count > 1;
        IReadOnlyList<StoryObjectNumberActionItem> actions = StartActionsAvailable ? _project!.GetSlideStartActions(_slide, _layerId) : [];
        var selectedId = (combo.SelectedItem as StoryObjectNumberActionItem)?.TriggerId;
        combo.ItemsSource = actions;
        combo.SelectedItem = actions.FirstOrDefault(item => item.TriggerId == selectedId) ?? actions.FirstOrDefault();
        combo.IsEnabled = actions.Count > 0;
        RefreshStartActionSelection();
    }

    private void AfterStartActionChange(string part, int run, string status)
    {
        RefreshProject(part, _object?.Id, _layerId, run); RefreshTriggerOrdering();
        ErrorBanner.Visibility = Visibility.Collapsed; SetStatus(status);
    }

    private void AddStartAction_Click(object sender, RoutedEventArgs e)
    {
        if (!StartActionsAvailable || !ResolveDrafts()) return;
        var slide = _slide!; var variables = _project!.GetObjectNumberActionVariables(); if (variables.Count == 0) return;
        var dialog = new ObjectNumberActionDialog(slide.Name, variables, null, slide.Name); if (IsVisible) dialog.Owner = this;
        if (_showObjectNumberActionDialog(dialog) != true || dialog.VariableName is not { } variable || dialog.Literal is not { } literal) return;
        try
        {
            var id = _project.CreateSlideStartNumberAction(slide, variable, dialog.Operation, literal, _layerId);
            var added = _project.GetSlideStartActions(slide, _layerId).FirstOrDefault(item => item.TriggerId == id);
            AfterStartActionChange(slide.PartName, _runIndex, $"Added start action on {slide.Name}: {added?.Display}. The independent preview runs it on each visit; Undo removes it.");
        }
        catch (Exception error) { ShowError("Could not add start action", error); }
    }

    private void AddBooleanStartAction_Click(object sender, RoutedEventArgs e)
    {
        if (!StartActionsAvailable || !ResolveDrafts()) return;
        var slide = _slide!; var variables = _project!.GetObjectBooleanActionVariables(); if (variables.Count == 0) return;
        var dialog = new ObjectBooleanActionDialog(slide.Name, variables, null, slide.Name); if (IsVisible) dialog.Owner = this;
        if (_showObjectBooleanActionDialog(dialog) != true || dialog.VariableName is not { } variable) return;
        try
        {
            _project.CreateSlideStartBooleanAction(slide, variable, dialog.Value, _layerId);
            AfterStartActionChange(slide.PartName, _runIndex, $"Added start action on {slide.Name}: Set {variable} to {(dialog.Value ? "True" : "False")}. The independent preview runs it on each visit; Undo removes it.");
        }
        catch (Exception error) { ShowError("Could not add start action", error); }
    }

    private void DeleteStartAction_Click(object sender, RoutedEventArgs e)
    {
        if (!StartActionsAvailable || StartActionCombo.SelectedItem is not StoryObjectNumberActionItem selected || !ResolveDrafts()) return;
        var slide = _slide!;
        try
        {
            _project!.DeleteSlideStartAction(slide, selected.TriggerId, _layerId);
            AfterStartActionChange(slide.PartName, _runIndex, $"Deleted start action on {slide.Name}: {selected.Display}. Undo restores it.");
        }
        catch (Exception error) { ShowError("Could not delete start action", error); }
    }
    private Func<ObjectStateActionDialog, bool?> _showObjectStateActionDialog = dialog => dialog.ShowDialog();

    // Round 52: a Change state click action.
    private Button AddStateClickActionButton
    {
        get
        {
            if (_addStateClickActionButton != null) return _addStateClickActionButton;
            _addStateClickActionButton = new Button { Name = "AddStateClickActionButton", Content = "Add Change state click action...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_addStateClickActionButton, "Add a Change state click action to the selected object");
            _addStateClickActionButton.Click += AddStateClickAction_Click;
            RegisterName(_addStateClickActionButton.Name, _addStateClickActionButton);
            return _addStateClickActionButton;
        }
    }

    private void AddStateClickAction_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || _object == null || !ResolveDrafts()) return;
        var target = _object; var choices = _project.GetObjectStateChoices(target); if (choices.Count == 0) return;
        var dialog = new ObjectStateActionDialog(target.Name, choices); if (IsVisible) dialog.Owner = this;
        if (_showObjectStateActionDialog(dialog) != true || dialog.Choice is not { } choice) return;
        var part = _slide.PartName; var run = _runIndex;
        try
        {
            _project.CreateObjectStateChangeAction(target, choice);
            RefreshProject(part, target.Id, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Added click action on {target.Name}: {choice.Display}. The independent preview runs it; Undo removes it.");
        }
        catch (Exception error) { ShowError("Could not add click action", error); }
    }

    // Round 50: an object on a layer hides that layer when clicked. Round 72: any object can hide a named layer of its slide.
    private Func<ObjectHideLayerActionDialog, bool?> _showObjectHideLayerActionDialog = dialog => dialog.ShowDialog();
    private Button AddHideLayerClickActionButton
    {
        get
        {
            if (_addHideLayerClickActionButton != null) return _addHideLayerClickActionButton;
            _addHideLayerClickActionButton = new Button { Name = "AddHideLayerClickActionButton", Content = "Add Hide layer click action...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_addHideLayerClickActionButton, "Add a click action that hides a layer of the selected object's slide");
            _addHideLayerClickActionButton.Click += AddHideLayerClickAction_Click;
            RegisterName(_addHideLayerClickActionButton.Name, _addHideLayerClickActionButton);
            return _addHideLayerClickActionButton;
        }
    }

    private void AddHideLayerClickAction_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || _object == null || !ResolveDrafts()) return;
        var target = _object; var part = _slide.PartName; var run = _runIndex;
        var choices = _project.GetObjectHideLayerChoices(target); if (choices.Count == 0) return;
        var dialog = new ObjectHideLayerActionDialog(target.Name, choices); if (IsVisible) dialog.Owner = this;
        if (_showObjectHideLayerActionDialog(dialog) != true || dialog.Choice is not { } choice) return;
        try
        {
            var id = _project.CreateObjectHideLayerAction(target, choice);
            RefreshProject(part, target.Id, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed;
            var added = _project.GetObjectNumberActions(target).FirstOrDefault(item => item.TriggerId == id);
            SetStatus($"Added click action on {target.Name}: {added?.Display}. The independent preview runs it; Undo removes it.");
        }
        catch (Exception error) { ShowError("Could not add click action", error); }
    }
    private Func<ObjectLayerActionDialog, bool?> _showObjectLayerActionDialog = dialog => dialog.ShowDialog();

    // Round 49: a Show layer click action.
    private Button AddLayerClickActionButton
    {
        get
        {
            if (_addLayerClickActionButton != null) return _addLayerClickActionButton;
            _addLayerClickActionButton = new Button { Name = "AddLayerClickActionButton", Content = "Add Show layer click action...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_addLayerClickActionButton, "Add a Show layer click action to the selected object");
            _addLayerClickActionButton.Click += AddLayerClickAction_Click;
            RegisterName(_addLayerClickActionButton.Name, _addLayerClickActionButton);
            return _addLayerClickActionButton;
        }
    }

    private void AddLayerClickAction_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || _object == null || !ResolveDrafts()) return;
        var target = _object; var choices = _project.GetObjectLayerChoices(target); if (choices.Count == 0) return;
        var dialog = new ObjectLayerActionDialog(target.Name, choices); if (IsVisible) dialog.Owner = this;
        if (_showObjectLayerActionDialog(dialog) != true || dialog.Choice is not { } choice) return;
        var part = _slide.PartName; var run = _runIndex;
        try
        {
            _project.CreateObjectShowLayerAction(target, choice);
            RefreshProject(part, target.Id, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Added click action on {target.Name}: {choice.Display}. The independent preview runs it; Undo removes it.");
        }
        catch (Exception error) { ShowError("Could not add click action", error); }
    }
    private Func<ObjectJumpActionDialog, bool?> _showObjectJumpActionDialog = dialog => dialog.ShowDialog();

    // Round 45: a Jump to slide click action.
    private Button AddJumpClickActionButton
    {
        get
        {
            if (_addJumpClickActionButton != null) return _addJumpClickActionButton;
            _addJumpClickActionButton = new Button { Name = "AddJumpClickActionButton", Content = "Add Jump to slide click action...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_addJumpClickActionButton, "Add a Jump to slide click action to the selected object");
            _addJumpClickActionButton.Click += AddJumpClickAction_Click;
            RegisterName(_addJumpClickActionButton.Name, _addJumpClickActionButton);
            return _addJumpClickActionButton;
        }
    }

    private void AddJumpClickAction_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || _object == null || !ResolveDrafts()) return;
        var target = _object; var choices = _project.GetObjectJumpChoices(target); if (choices.Count == 0) return;
        var dialog = new ObjectJumpActionDialog(target.Name, choices); if (IsVisible) dialog.Owner = this;
        if (_showObjectJumpActionDialog(dialog) != true || dialog.Choice is not { } choice) return;
        var part = _slide.PartName; var run = _runIndex;
        try
        {
            _project.CreateObjectJumpAction(target, choice);
            RefreshProject(part, target.Id, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Added click action on {target.Name}: {choice.Display}. The independent preview runs it; Undo removes it.");
        }
        catch (Exception error) { ShowError("Could not add click action", error); }
    }
    private Func<ObjectTextActionDialog, bool?> _showObjectTextActionDialog = dialog => dialog.ShowDialog();

    // Round 44: copy one Text variable into another on click.
    private Button AddTextClickActionButton
    {
        get
        {
            if (_addTextClickActionButton != null) return _addTextClickActionButton;
            _addTextClickActionButton = new Button { Name = "AddTextClickActionButton", Content = "Add Text click action...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_addTextClickActionButton, "Add a Text copy click action to the selected object");
            _addTextClickActionButton.Click += AddTextClickAction_Click;
            RegisterName(_addTextClickActionButton.Name, _addTextClickActionButton);
            return _addTextClickActionButton;
        }
    }

    private void AddTextClickAction_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || _object == null || !ResolveDrafts()) return;
        var target = _object; var variables = _project.GetObjectTextActionVariables(); if (variables.Count < 2) return;
        var dialog = new ObjectTextActionDialog(target.Name, variables); if (IsVisible) dialog.Owner = this;
        if (_showObjectTextActionDialog(dialog) != true || dialog.VariableName is not { } variable || dialog.SourceVariableName is not { } source) return;
        var part = _slide.PartName; var run = _runIndex;
        try
        {
            _project.CreateObjectTextCopyAction(target, variable, source);
            RefreshProject(part, target.Id, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Added click action on {target.Name}: Set {variable} to the value of {source}. The independent preview runs it; Undo removes it.");
        }
        catch (Exception error) { ShowError("Could not add click action", error); }
    }
    private Button? _moveClickActionLaterButton;

    // Round 43: move the selected click action one place earlier or later in run order.
    private Button MoveClickActionEarlierButton => _moveClickActionEarlierButton ??= MoveButton("MoveClickActionEarlierButton", "Run earlier", "Move the selected click action one place earlier", true);
    private Button MoveClickActionLaterButton => _moveClickActionLaterButton ??= MoveButton("MoveClickActionLaterButton", "Run later", "Move the selected click action one place later", false);

    private Button MoveButton(string name, string content, string automationName, bool earlier)
    {
        var button = new Button { Name = name, Content = content, IsEnabled = false, Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
        AutomationProperties.SetName(button, automationName);
        button.Click += (_, _) => MoveClickAction(earlier);
        RegisterName(name, button);
        return button;
    }

    private void RefreshMoveClickActionButtons()
    {
        var items = _clickActionCombo?.ItemsSource as IReadOnlyList<StoryObjectNumberActionItem> ?? [];
        var index = _clickActionCombo?.SelectedIndex ?? -1;
        var enabled = !_busy && !_storyView && _object != null && index >= 0 && index < items.Count;
        if (_moveClickActionEarlierButton != null) _moveClickActionEarlierButton.IsEnabled = enabled && index > 0;
        if (_moveClickActionLaterButton != null) _moveClickActionLaterButton.IsEnabled = enabled && index < items.Count - 1;
    }

    private void MoveClickAction(bool earlier)
    {
        if (_busy || _storyView || _project == null || _slide == null || _object == null
            || ClickActionCombo.SelectedItem is not StoryObjectNumberActionItem selected || !ResolveDrafts()) return;
        var target = _object; var part = _slide.PartName; var run = _runIndex;
        try
        {
            _project.MoveObjectNumberAction(target, selected.TriggerId, earlier);
            RefreshProject(part, target.Id, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed;
            var position = _project.GetObjectNumberActions(target).ToList().FindIndex(item => item.TriggerId == selected.TriggerId) + 1;
            SetStatus($"Moved click action on {target.Name}: {selected.Display} now runs {Ordinal(position)}. Undo restores the order.");
        }
        catch (Exception error) { ShowError("Could not move click action", error); }
    }

    private static string Ordinal(int value) => value switch { 1 => "first", 2 => "second", 3 => "third", 4 => "fourth", 5 => "fifth", _ => value.ToString(CultureInfo.InvariantCulture) + "th" };

    private Button AddBooleanClickActionButton
    {
        get
        {
            if (_addBooleanClickActionButton != null) return _addBooleanClickActionButton;
            _addBooleanClickActionButton = new Button { Name = "AddBooleanClickActionButton", Content = "Add True/False click action...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_addBooleanClickActionButton, "Add a True/False click action to the selected object");
            _addBooleanClickActionButton.Click += AddBooleanClickAction_Click;
            RegisterName(_addBooleanClickActionButton.Name, _addBooleanClickActionButton);
            return _addBooleanClickActionButton;
        }
    }

    private Button EditClickActionButton
    {
        get
        {
            if (_editClickActionButton != null) return _editClickActionButton;
            _editClickActionButton = new Button { Name = "EditClickActionButton", Content = "Edit click action...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_editClickActionButton, "Edit the selected Number click action");
            _editClickActionButton.Click += EditClickAction_Click;
            RegisterName(_editClickActionButton.Name, _editClickActionButton);
            return _editClickActionButton;
        }
    }

    // Round 39: the selected object's closed Number click actions, and deleting one.
    private ComboBox ClickActionCombo
    {
        get
        {
            if (_clickActionCombo != null) return _clickActionCombo;
            _clickActionCombo = new ComboBox { Name = "ClickActionCombo", MinWidth = 220, IsEnabled = false, Margin = new Thickness(7, 0, 0, 7), HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(_clickActionCombo, "Number click actions of the selected object");
            AutomationProperties.SetHelpText(_clickActionCombo, "The Adjust variable triggers that run when the user clicks the selected object, in the order they run.");
            _clickActionCombo.SelectionChanged += (_, _) =>
            {
                var enabled = !_busy && _clickActionCombo.SelectedItem != null;
                if (_deleteClickActionButton != null) _deleteClickActionButton.IsEnabled = enabled;
                if (_editClickActionButton != null) _editClickActionButton.IsEnabled = enabled && _clickActionCombo.SelectedItem is StoryObjectNumberActionItem { IsEditable: true };
                RefreshMoveClickActionButtons();
            };
            RegisterName(_clickActionCombo.Name, _clickActionCombo);
            return _clickActionCombo;
        }
    }

    private Button DeleteClickActionButton
    {
        get
        {
            if (_deleteClickActionButton != null) return _deleteClickActionButton;
            _deleteClickActionButton = new Button { Name = "DeleteClickActionButton", Content = "Delete click action", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_deleteClickActionButton, "Delete the selected Number click action");
            _deleteClickActionButton.Click += DeleteClickAction_Click;
            RegisterName(_deleteClickActionButton.Name, _deleteClickActionButton);
            return _deleteClickActionButton;
        }
    }

    private Button AddClickActionButton
    {
        get
        {
            if (_addClickActionButton != null) return _addClickActionButton;
            _addClickActionButton = new Button { Name = "AddClickActionButton", Content = "Add click action...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_addClickActionButton, "Add a Number click action to the selected object");
            AutomationProperties.SetHelpText(_addClickActionButton, "Adds one Adjust variable trigger (Add, Subtract or Set a Number variable) that runs when the user clicks the selected object.");
            _addClickActionButton.Click += AddClickAction_Click;
            RegisterName(_addClickActionButton.Name, _addClickActionButton);
            return _addClickActionButton;
        }
    }

    // Kept last in the trigger panel and enabled only for an object the Core factory accepts.
    private void RefreshClickActionButton()
    {
        if (TriggerPanel == null) return;
        var button = AddClickActionButton; var combo = ClickActionCombo; var edit = EditClickActionButton; var delete = DeleteClickActionButton; var flag = AddBooleanClickActionButton;
        var up = MoveClickActionEarlierButton; var down = MoveClickActionLaterButton; var copy = AddTextClickActionButton; var jump = AddJumpClickActionButton; var layer = AddLayerClickActionButton; var hide = AddHideLayerClickActionButton; var state = AddStateClickActionButton;
        foreach (var element in new FrameworkElement[] { button, flag, copy, jump, layer, hide, state, combo, edit, delete, up, down }) { TriggerPanel.Children.Remove(element); TriggerPanel.Children.Add(element); }
        var available = !_busy && !_storyView && _object != null;
        button.IsEnabled = available && _project?.CanCreateObjectNumberAction(_object) == true;
        flag.IsEnabled = available && _project?.CanCreateObjectBooleanAction(_object) == true;
        copy.IsEnabled = available && _project?.CanCreateObjectTextCopyAction(_object) == true;
        jump.IsEnabled = available && _project?.CanCreateObjectJumpAction(_object) == true;
        layer.IsEnabled = available && _project?.CanCreateObjectShowLayerAction(_object) == true;
        hide.IsEnabled = available && _project?.CanCreateObjectHideLayerAction(_object) == true;
        state.IsEnabled = available && _project?.CanCreateObjectStateChangeAction(_object) == true;
        RefreshStartActionControls();
        IReadOnlyList<StoryObjectNumberActionItem> actions = available && _project != null ? _project.GetObjectNumberActions(_object) : [];
        var selectedId = (combo.SelectedItem as StoryObjectNumberActionItem)?.TriggerId;
        combo.ItemsSource = actions;
        combo.SelectedItem = actions.FirstOrDefault(item => item.TriggerId == selectedId) ?? actions.FirstOrDefault();
        combo.IsEnabled = actions.Count > 0;
        delete.IsEnabled = available && combo.SelectedItem != null;
        edit.IsEnabled = available && combo.SelectedItem is StoryObjectNumberActionItem { IsEditable: true };
        RefreshMoveClickActionButtons();
    }

    private void AddBooleanClickAction_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || _object == null || !ResolveDrafts()) return;
        var target = _object; var variables = _project.GetObjectBooleanActionVariables(); if (variables.Count == 0) return;
        var dialog = new ObjectBooleanActionDialog(target.Name, variables); if (IsVisible) dialog.Owner = this;
        if (_showObjectBooleanActionDialog(dialog) != true || dialog.VariableName is not { } variable) return;
        var part = _slide.PartName; var run = _runIndex;
        try
        {
            _project.CreateObjectBooleanAction(target, variable, dialog.Value);
            RefreshProject(part, target.Id, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Added click action on {target.Name}: Set {variable} to {(dialog.Value ? "True" : "False")}. The independent preview runs it; Undo removes it.");
        }
        catch (Exception error) { ShowError("Could not add click action", error); }
    }

    private void EditClickAction_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || _object == null
            || ClickActionCombo.SelectedItem is not StoryObjectNumberActionItem { IsEditable: true } selected || !ResolveDrafts()) return;
        var target = _object; var project = _project; Action apply;
        if (selected.BooleanValue != null)
        {
            var dialog = new ObjectBooleanActionDialog(target.Name, project.GetObjectBooleanActionVariables(), selected); if (IsVisible) dialog.Owner = this;
            if (_showObjectBooleanActionDialog(dialog) != true || dialog.VariableName is not { } flag) return;
            var value = dialog.Value; apply = () => project.UpdateObjectBooleanAction(target, selected.TriggerId, flag, value);
        }
        else if (selected.SourceVariableName != null)
        {
            var dialog = new ObjectTextActionDialog(target.Name, project.GetObjectTextActionVariables(), selected); if (IsVisible) dialog.Owner = this;
            if (_showObjectTextActionDialog(dialog) != true || dialog.VariableName is not { } text || dialog.SourceVariableName is not { } source) return;
            apply = () => project.UpdateObjectTextCopyAction(target, selected.TriggerId, text, source);
        }
        else if (selected.JumpKind != null)
        {
            var dialog = new ObjectJumpActionDialog(target.Name, project.GetObjectJumpChoices(target, selected.TriggerId), selected); if (IsVisible) dialog.Owner = this;
            if (_showObjectJumpActionDialog(dialog) != true || dialog.Choice is not { } jump) return;
            apply = () => project.UpdateObjectJumpAction(target, selected.TriggerId, jump);
        }
        else if (selected.HidesLayer)
        {
            var dialog = new ObjectHideLayerActionDialog(target.Name, project.GetObjectHideLayerChoices(target, selected.TriggerId), selected); if (IsVisible) dialog.Owner = this;
            if (_showObjectHideLayerActionDialog(dialog) != true || dialog.Choice is not { } hide) return;
            apply = () => project.UpdateObjectHideLayerAction(target, selected.TriggerId, hide);
        }
        else if (selected.LayerName != null)
        {
            var dialog = new ObjectLayerActionDialog(target.Name, project.GetObjectLayerChoices(target, selected.TriggerId), selected); if (IsVisible) dialog.Owner = this;
            if (_showObjectLayerActionDialog(dialog) != true || dialog.Choice is not { } layer) return;
            apply = () => project.UpdateObjectShowLayerAction(target, selected.TriggerId, layer);
        }
        else if (selected.StateName != null)
        {
            var dialog = new ObjectStateActionDialog(target.Name, project.GetObjectStateChoices(target, selected.TriggerId), selected); if (IsVisible) dialog.Owner = this;
            if (_showObjectStateActionDialog(dialog) != true || dialog.Choice is not { } state) return;
            apply = () => project.UpdateObjectStateChangeAction(target, selected.TriggerId, state);
        }
        else
        {
            var variables = project.GetObjectNumberActionVariables(); if (variables.Count == 0) return;
            var dialog = new ObjectNumberActionDialog(target.Name, variables, selected); if (IsVisible) dialog.Owner = this;
            if (_showObjectNumberActionDialog(dialog) != true || dialog.VariableName is not { } variable || dialog.Literal is not { } literal) return;
            var operation = dialog.Operation; apply = () => project.UpdateObjectNumberAction(target, selected.TriggerId, variable, operation, literal);
        }
        var part = _slide.PartName; var run = _runIndex;
        try
        {
            apply();
            RefreshProject(part, target.Id, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed;
            var updated = _project.GetObjectNumberActions(target).FirstOrDefault(item => item.TriggerId == selected.TriggerId);
            SetStatus($"Changed click action on {target.Name}: {selected.Display} is now {updated?.Display}. Undo restores it.");
        }
        catch (Exception error) { ShowError("Could not edit click action", error); }
    }

    private void DeleteClickAction_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || _object == null
            || ClickActionCombo.SelectedItem is not StoryObjectNumberActionItem selected || !ResolveDrafts()) return;
        var target = _object; var part = _slide.PartName; var run = _runIndex;
        try
        {
            _project.DeleteObjectNumberAction(target, selected.TriggerId);
            RefreshProject(part, target.Id, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Deleted click action on {target.Name}: {selected.Display}. Undo restores it.");
        }
        catch (Exception error) { ShowError("Could not delete click action", error); }
    }

    private void AddClickAction_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || _object == null || !ResolveDrafts()) return;
        var target = _object; var variables = _project.GetObjectNumberActionVariables(); if (variables.Count == 0) return;
        var dialog = new ObjectNumberActionDialog(target.Name, variables); if (IsVisible) dialog.Owner = this;
        if (_showObjectNumberActionDialog(dialog) != true || dialog.VariableName is not { } variable || dialog.Literal is not { } literal) return;
        var part = _slide.PartName; var objectId = target.Id; var run = _runIndex;
        try
        {
            _project.CreateObjectNumberAction(target, variable, dialog.Operation, literal);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed;
            var verb = dialog.Operation == StoryNumberOperation.Assign ? "Set" : StoryNumberOperations.Verb(dialog.Operation);
            SetStatus($"Added click action on {target.Name}: {verb} {literal.ToString("R", CultureInfo.InvariantCulture)} {(dialog.Operation == StoryNumberOperation.Assign ? "as" : "to")} {variable}. The independent preview runs it; Undo removes it.");
        }
        catch (Exception error) { ShowError("Could not add click action", error); }
    }
}
