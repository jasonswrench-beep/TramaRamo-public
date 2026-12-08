using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Button? _triggerEnabledButton;
    private Button? _deleteTriggerButton;
    private Button? _addNextTriggerButton;
    private Button? _addPreviousTriggerButton;
    private Button? _addSpecificTriggerButton;
    private Button? _addNumberConditionButton;
    private Button? _renameTriggerButton;
    private ComboBox? _numberConditionCombo;
    private Button? _editNumberConditionButton;
    private Button? _retargetNumberConditionButton;
    private Button? _deleteNumberConditionButton;
    private Button? _andNumberConditionButton;
    private Button? _orNumberConditionButton;
    private Button? _addTrueFalseConditionButton;
    private Button? _groupTrueFalseConditionButton;
    private Button? _addTextConditionButton;
    private Button? _groupTextConditionButton;
    private Button? _addVariableComparisonButton;
    private Button? _groupVariableComparisonButton;
    private Button? _triggerElseButton;
    private Button? _deleteTriggerElseButton;
    private Func<TriggerElseDialog, bool?> _showTriggerElseDialog = dialog => dialog.ShowDialog();
    private Func<SpecificSlideTriggerDialog, bool?> _showSpecificSlideTriggerDialog = dialog => dialog.ShowDialog();
    private Func<TriggerRenameDialog, bool?> _showTriggerRenameDialog = dialog => dialog.ShowDialog();
    private Func<NumberConditionDialog, bool?> _showNumberConditionDialog = dialog => dialog.ShowDialog();
    private Func<TrueFalseConditionDialog, bool?> _showTrueFalseConditionDialog = dialog => dialog.ShowDialog();
    private Func<TextConditionDialog, bool?> _showTextConditionDialog = dialog => dialog.ShowDialog();
    private Func<VariableComparisonDialog, bool?> _showVariableComparisonDialog = dialog => dialog.ShowDialog();
    private Func<NumberConditionLiteralDialog, bool?> _showNumberConditionLiteralDialog = dialog => dialog.ShowDialog();
    private Func<NumberConditionVariableDialog, bool?> _showNumberConditionVariableDialog = dialog => dialog.ShowDialog();
    private Button TriggerEnabledButton
    {
        get
        {
            if (_triggerEnabledButton != null) { AttachTriggerButton(_triggerEnabledButton, 4); return _triggerEnabledButton; }
            _triggerEnabledButton = new Button { Name = "TriggerEnabledButton", Content = "Disable", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 7) };
            AutomationProperties.SetName(_triggerEnabledButton, "Toggle selected slide trigger enabled state");
            _triggerEnabledButton.Click += ToggleTriggerEnabled_Click;
            AttachTriggerButton(_triggerEnabledButton, 4); RegisterName(_triggerEnabledButton.Name, _triggerEnabledButton);
            return _triggerEnabledButton;
        }
    }

    private Button DeleteTriggerButton
    {
        get
        {
            if (_deleteTriggerButton != null) { AttachTriggerButton(_deleteTriggerButton, 6); return _deleteTriggerButton; }
            _deleteTriggerButton = new Button { Name = "DeleteTriggerButton", Content = "Delete trigger", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_deleteTriggerButton, "Delete selected unreferenced slide trigger");
            _deleteTriggerButton.Click += DeleteTrigger_Click;
            AttachTriggerButton(_deleteTriggerButton, 6); RegisterName(_deleteTriggerButton.Name, _deleteTriggerButton);
            return _deleteTriggerButton;
        }
    }

    private Button AddNextTriggerButton => RelativeTriggerButton(ref _addNextTriggerButton, "AddNextTriggerButton", "Add Next", "Add a Next-slide action when this slide timeline ends", StoryRelativeTriggerTarget.Next, 0);
    private Button AddPreviousTriggerButton => RelativeTriggerButton(ref _addPreviousTriggerButton, "AddPreviousTriggerButton", "Add Previous", "Add a Previous-slide action when this slide timeline ends", StoryRelativeTriggerTarget.Previous, 1);
    private Button AddSpecificTriggerButton
    {
        get
        {
            if (_addSpecificTriggerButton != null) { AttachTriggerButton(_addSpecificTriggerButton, 2); return _addSpecificTriggerButton; }
            _addSpecificTriggerButton = new Button { Name = "AddSpecificTriggerButton", Content = "Add jump...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_addSpecificTriggerButton, "Add a timeline-end jump to a specific project slide");
            _addSpecificTriggerButton.Click += AddSpecificTrigger_Click;
            AttachTriggerButton(_addSpecificTriggerButton, 2); RegisterName(_addSpecificTriggerButton.Name, _addSpecificTriggerButton);
            return _addSpecificTriggerButton;
        }
    }

    private Button AddNumberConditionButton
    {
        get
        {
            if (_addNumberConditionButton != null) { AttachTriggerButton(_addNumberConditionButton, 3); return _addNumberConditionButton; }
            _addNumberConditionButton = new Button { Name = "AddNumberConditionButton", Content = "Add condition...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_addNumberConditionButton, "Add Number condition to selected slide trigger");
            AutomationProperties.SetHelpText(_addNumberConditionButton, "Adds one stored condition. Only the separately opted-in exact relative-navigation preview subset can evaluate it.");
            _addNumberConditionButton.Click += AddNumberCondition_Click;
            AttachTriggerButton(_addNumberConditionButton, 3); RegisterName(_addNumberConditionButton.Name, _addNumberConditionButton);
            return _addNumberConditionButton;
        }
    }

    private Button RenameTriggerButton
    {
        get
        {
            if (_renameTriggerButton != null) { AttachTriggerButton(_renameTriggerButton, 5); return _renameTriggerButton; }
            _renameTriggerButton = new Button { Name = "RenameTriggerButton", Content = "Rename...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 7) };
            AutomationProperties.SetName(_renameTriggerButton, "Rename selected unreferenced slide trigger");
            _renameTriggerButton.Click += RenameTrigger_Click;
            AttachTriggerButton(_renameTriggerButton, 5); RegisterName(_renameTriggerButton.Name, _renameTriggerButton);
            return _renameTriggerButton;
        }
    }

    private ComboBox NumberConditionCombo
    {
        get
        {
            if (_numberConditionCombo != null) return _numberConditionCombo;
            _numberConditionCombo = new ComboBox { Name = "NumberConditionCombo", DisplayMemberPath = "Display", MinWidth = 210,
                HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 4, 0, 6), Visibility = Visibility.Collapsed };
            AutomationProperties.SetName(_numberConditionCombo, "Mapped Number conditions");
            AutomationProperties.SetHelpText(_numberConditionCombo, "Select one exact stored Number condition for variable retarget, comparison and literal edit, or reference-safe deletion.");
            _numberConditionCombo.SelectionChanged += NumberCondition_Changed; RegisterName(_numberConditionCombo.Name, _numberConditionCombo);
            return _numberConditionCombo;
        }
    }

    private Button RetargetNumberConditionButton
    {
        get
        {
            if (_retargetNumberConditionButton != null) return _retargetNumberConditionButton;
            _retargetNumberConditionButton = new Button { Name = "RetargetNumberConditionButton", Content = "Change condition variable...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 6), Visibility = Visibility.Collapsed };
            AutomationProperties.SetName(_retargetNumberConditionButton, "Change selected Number condition variable");
            AutomationProperties.SetHelpText(_retargetNumberConditionButton, "Changes only the variable reference to another eligible Number variable; identities, operator, literal and trigger remain unchanged.");
            _retargetNumberConditionButton.Click += RetargetNumberCondition_Click; RegisterName(_retargetNumberConditionButton.Name, _retargetNumberConditionButton);
            return _retargetNumberConditionButton;
        }
    }

    private Button EditNumberConditionButton
    {
        get
        {
            if (_editNumberConditionButton != null) return _editNumberConditionButton;
            _editNumberConditionButton = new Button { Name = "EditNumberConditionButton", Content = "Edit condition...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed };
            AutomationProperties.SetName(_editNumberConditionButton, "Edit selected Number condition comparison and literal");
            AutomationProperties.SetHelpText(_editNumberConditionButton, "Changes only the finite literal; the variable, operator and trigger remain unchanged.");
            _editNumberConditionButton.Click += EditNumberCondition_Click; RegisterName(_editNumberConditionButton.Name, _editNumberConditionButton);
            return _editNumberConditionButton;
        }
    }

    private Button AndNumberConditionButton
    {
        get
        {
            if (_andNumberConditionButton != null) return _andNumberConditionButton;
            _andNumberConditionButton = new Button { Name = "AndNumberConditionButton", Content = "Add AND condition...", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 6), Visibility = Visibility.Collapsed };
            AutomationProperties.SetName(_andNumberConditionButton, "Add another Number condition to the selected condition's trigger");
            AutomationProperties.SetHelpText(_andNumberConditionButton, "The trigger then runs only when every one of its Number conditions holds (AND). Undo removes the added condition.");
            _andNumberConditionButton.Click += AndNumberCondition_Click; RegisterName(_andNumberConditionButton.Name, _andNumberConditionButton);
            return _andNumberConditionButton;
        }
    }

    // Round 72: OR groups and Else branches, the forms Storyline's own save wrote (round 72 capture).
    private Button OrNumberConditionButton => ConditionGroupButton(ref _orNumberConditionButton, "OrNumberConditionButton", "Add OR condition...",
        "Add another Number condition to the selected condition's trigger, joined with OR",
        "The trigger then runs when any one of its Number conditions holds (OR). A trigger's conditions all join the same way. Undo removes the added condition.",
        OrNumberCondition_Click);

    private Button TriggerElseButton => ConditionGroupButton(ref _triggerElseButton, "TriggerElseButton", "Add Else jump...",
        "Add or change the Else jump of the selected condition's trigger",
        "The Else branch runs when the trigger's conditions are false. Undo removes or restores it.", TriggerElse_Click);

    private Button DeleteTriggerElseButton => ConditionGroupButton(ref _deleteTriggerElseButton, "DeleteTriggerElseButton", "Delete Else",
        "Delete the Else branch of the selected condition's trigger", "Removes the complete Else branch. Undo restores it.", DeleteTriggerElse_Click);

    // Round 75: True/False conditions (variable equals True or False), the form Storyline's own saves use.
    private Button AddTrueFalseConditionButton
    {
        get
        {
            if (_addTrueFalseConditionButton != null) return _addTrueFalseConditionButton;
            var button = ConditionGroupButton(ref _addTrueFalseConditionButton, "AddTrueFalseConditionButton", "Add True/False condition...",
                "Add True/False condition to selected slide trigger",
                "Adds one stored condition that holds when a True/False variable equals True or False. Undo removes it.", AddTrueFalseCondition_Click);
            button.Visibility = Visibility.Visible; button.Margin = new Thickness(7, 0, 0, 7); return button;
        }
    }

    private Button GroupTrueFalseConditionButton => ConditionGroupButton(ref _groupTrueFalseConditionButton, "GroupTrueFalseConditionButton",
        "Add True/False to group...", "Add a True/False condition to the selected condition's trigger",
        "Joins the new condition with AND or OR, the way the trigger's other conditions join. Undo removes it.", GroupTrueFalseCondition_Click);

    // Round 77: Text conditions (variable compared with a text: equal or not, optionally ignoring case), the form
    // Storyline 3.130's own save uses (round 77 capture).
    private Button AddTextConditionButton
    {
        get
        {
            if (_addTextConditionButton != null) return _addTextConditionButton;
            var button = ConditionGroupButton(ref _addTextConditionButton, "AddTextConditionButton", "Add Text condition...",
                "Add Text condition to selected slide trigger",
                "Adds one stored condition that compares a Text variable with a text. Undo removes it.", AddTextCondition_Click);
            button.Visibility = Visibility.Visible; button.Margin = new Thickness(7, 0, 0, 7); return button;
        }
    }

    private Button GroupTextConditionButton => ConditionGroupButton(ref _groupTextConditionButton, "GroupTextConditionButton",
        "Add Text to group...", "Add a Text condition to the selected condition's trigger",
        "Joins the new condition with AND or OR, the way the trigger's other conditions join. Undo removes it.", GroupTextCondition_Click);

    // Round 78: a variable compared with another variable of the same type, the form Storyline 3.130's own save uses when
    // the Trigger Wizard's "value" is switched to "variable" (round 78 capture).
    private Button AddVariableComparisonButton
    {
        get
        {
            if (_addVariableComparisonButton != null) return _addVariableComparisonButton;
            var button = ConditionGroupButton(ref _addVariableComparisonButton, "AddVariableComparisonButton", "Add variable comparison...",
                "Add variable comparison to selected slide trigger",
                "Adds one stored condition that compares a variable with another variable of the same type. Undo removes it.", AddVariableComparison_Click);
            button.Visibility = Visibility.Visible; button.Margin = new Thickness(7, 0, 0, 7); return button;
        }
    }

    private Button GroupVariableComparisonButton => ConditionGroupButton(ref _groupVariableComparisonButton, "GroupVariableComparisonButton",
        "Add comparison to group...", "Add a variable comparison to the selected condition's trigger",
        "Joins the new condition with AND or OR, the way the trigger's other conditions join. Undo removes it.", GroupVariableComparison_Click);

    private Button ConditionGroupButton(ref Button? field, string name, string content, string accessibleName, string help, RoutedEventHandler click)
    {
        if (field != null) return field;
        field = new Button { Name = name, Content = content, IsEnabled = false,
            Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 6), Visibility = Visibility.Collapsed };
        AutomationProperties.SetName(field, accessibleName); AutomationProperties.SetHelpText(field, help);
        field.Click += click; RegisterName(field.Name, field); return field;
    }

    // Shared by RefreshTriggerOrdering and UpdateChrome: the AND, OR and Else buttons follow the selected condition's trigger.
    private void RefreshConditionGroupButtons(StoryNumberEqualsConditionItem? selected, bool enabled)
    {
        var on = enabled && selected != null && _project != null && _slide != null;
        AndNumberConditionButton.IsEnabled = on && _project!.GetNumberEqualsConditionVariables(_slide, selected!.TriggerId, StoryConditionJoin.And).Count > 0;
        OrNumberConditionButton.IsEnabled = on && _project!.GetNumberEqualsConditionVariables(_slide, selected!.TriggerId, StoryConditionJoin.Or).Count > 0;
        GroupTrueFalseConditionButton.IsEnabled = on && TrueFalseGroupJoins(selected!.TriggerId).Count > 0;
        GroupTextConditionButton.IsEnabled = on && TextGroupJoins(selected!.TriggerId).Count > 0;
        GroupVariableComparisonButton.IsEnabled = on && ComparisonGroupJoins(selected!.TriggerId).Count > 0;
        var existing = on ? _project!.GetTriggerElse(_slide, selected!.TriggerId) : null;
        TriggerElseButton.Content = existing != null ? "Change Else jump..." : "Add Else jump...";
        TriggerElseButton.IsEnabled = on && _project!.CanSetTriggerElse(_slide, selected!.TriggerId);
        DeleteTriggerElseButton.IsEnabled = on && existing != null;
        OrNumberConditionButton.Visibility = TriggerElseButton.Visibility = DeleteTriggerElseButton.Visibility = GroupTrueFalseConditionButton.Visibility = GroupTextConditionButton.Visibility = GroupVariableComparisonButton.Visibility = AndNumberConditionButton.Visibility;
    }

    private Button DeleteNumberConditionButton
    {
        get
        {
            if (_deleteNumberConditionButton != null) return _deleteNumberConditionButton;
            _deleteNumberConditionButton = new Button { Name = "DeleteNumberConditionButton", Content = "Delete condition", IsEnabled = false,
                Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(7, 0, 0, 6), Visibility = Visibility.Collapsed };
            AutomationProperties.SetName(_deleteNumberConditionButton, "Delete selected unreferenced Number condition");
            AutomationProperties.SetHelpText(_deleteNumberConditionButton, "Removes the complete condition only when its identities are unreferenced. Undo restores it.");
            _deleteNumberConditionButton.Click += DeleteNumberCondition_Click; RegisterName(_deleteNumberConditionButton.Name, _deleteNumberConditionButton);
            return _deleteNumberConditionButton;
        }
    }

    private Button RelativeTriggerButton(ref Button? field, string name, string content, string accessibleName, StoryRelativeTriggerTarget target, int index)
    {
        if (field != null) { AttachTriggerButton(field, index); return field; }
        field = new Button { Name = name, Content = content, IsEnabled = false, Tag = target,
            Padding = new Thickness(7, 4, 7, 4), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(index == 0 ? 0 : 7, 0, 0, 7) };
        AutomationProperties.SetName(field, accessibleName); field.Click += AddRelativeTrigger_Click;
        AttachTriggerButton(field, index); RegisterName(field.Name, field); return field;
    }

    private void AttachTriggerButton(Button button, int index)
    {
        if (!TriggerPanel.Children.Contains(button)) TriggerPanel.Children.Insert(Math.Min(index, TriggerPanel.Children.Count), button);
    }

    private void ArrangeTriggerButtons()
    {
        Button[] buttons = [AddNextTriggerButton, AddPreviousTriggerButton, AddSpecificTriggerButton, AddNumberConditionButton, AddTrueFalseConditionButton, AddTextConditionButton, AddVariableComparisonButton, TriggerEnabledButton, RenameTriggerButton, DeleteTriggerButton];
        foreach (var button in buttons) TriggerPanel.Children.Remove(button);
        TriggerPanel.Children.Remove(NumberConditionCombo); TriggerPanel.Children.Remove(EditNumberConditionButton); TriggerPanel.Children.Remove(RetargetNumberConditionButton); TriggerPanel.Children.Remove(DeleteNumberConditionButton);
        TriggerPanel.Children.Remove(AndNumberConditionButton); TriggerPanel.Children.Remove(OrNumberConditionButton); TriggerPanel.Children.Remove(GroupTrueFalseConditionButton); TriggerPanel.Children.Remove(GroupTextConditionButton);
        TriggerPanel.Children.Remove(GroupVariableComparisonButton);
        TriggerPanel.Children.Remove(TriggerElseButton); TriggerPanel.Children.Remove(DeleteTriggerElseButton);
        for (var index = 0; index < buttons.Length; index++) TriggerPanel.Children.Insert(index, buttons[index]);
        TriggerPanel.Children.Insert(buttons.Length, NumberConditionCombo);
        TriggerPanel.Children.Insert(buttons.Length + 1, EditNumberConditionButton);
        TriggerPanel.Children.Insert(buttons.Length + 2, RetargetNumberConditionButton);
        TriggerPanel.Children.Insert(buttons.Length + 3, DeleteNumberConditionButton);
        TriggerPanel.Children.Insert(buttons.Length + 4, AndNumberConditionButton);
        TriggerPanel.Children.Insert(buttons.Length + 5, OrNumberConditionButton);
        TriggerPanel.Children.Insert(buttons.Length + 6, GroupTrueFalseConditionButton);
        TriggerPanel.Children.Insert(buttons.Length + 7, GroupTextConditionButton);
        TriggerPanel.Children.Insert(buttons.Length + 8, GroupVariableComparisonButton);
        TriggerPanel.Children.Insert(buttons.Length + 9, TriggerElseButton);
        TriggerPanel.Children.Insert(buttons.Length + 10, DeleteTriggerElseButton);
    }

    private void RefreshTriggerOrdering(string? selectedId = null, string? selectedConditionId = null)
    {
        if (TriggerOrderCombo == null || TriggerEarlierButton == null || TriggerLaterButton == null || TriggerEnabledButton == null || DeleteTriggerButton == null
            || AddNextTriggerButton == null || AddPreviousTriggerButton == null || AddSpecificTriggerButton == null || AddNumberConditionButton == null || RenameTriggerButton == null
            || NumberConditionCombo == null || EditNumberConditionButton == null || RetargetNumberConditionButton == null || DeleteNumberConditionButton == null || AndNumberConditionButton == null || TriggerOrderHelp == null) return;
        ArrangeTriggerButtons(); RefreshClickActionButton();
        selectedId ??= (TriggerOrderCombo.SelectedItem as StoryTriggerOrderItem)?.Id;
        selectedConditionId ??= (NumberConditionCombo.SelectedItem as StoryNumberEqualsConditionItem)?.ConditionId;
        // Round 79: with a layer selected, the panel edits that layer's own triggers (they run when its timeline ends).
        var onLayer = _layerId.Length > 0;
        var choices = _project != null && _slide != null
            ? _project.GetReorderableSlideTriggers(_slide, _layerId) : [];
        var previous = _loading; _loading = true;
        try
        {
            TriggerOrderCombo.ItemsSource = choices;
            TriggerOrderCombo.SelectedItem = choices.FirstOrDefault(item => item.Id.Equals(selectedId, StringComparison.OrdinalIgnoreCase))
                ?? choices.FirstOrDefault();
        }
        finally { _loading = previous; }
        TriggerOrderCombo.IsEnabled = !_busy && choices.Count > 0;
        var selected = TriggerOrderCombo.SelectedItem as StoryTriggerOrderItem;
        TriggerEarlierButton.IsEnabled = !_busy && selected != null
            && _project?.CanReorderSlideTrigger(_slide, selected.Id, StoryTriggerOrder.Earlier) == true;
        TriggerLaterButton.IsEnabled = !_busy && selected != null
            && _project?.CanReorderSlideTrigger(_slide, selected.Id, StoryTriggerOrder.Later) == true;
        TriggerEnabledButton.Content = selected?.IsEnabled == true ? "Disable" : "Enable";
        TriggerEnabledButton.IsEnabled = !_busy && selected != null
            && _project?.CanSetSlideTriggerEnabled(_slide, selected.Id, !selected.IsEnabled) == true;
        DeleteTriggerButton.IsEnabled = !_busy && selected != null && _project?.CanDeleteSlideTrigger(_slide, selected.Id) == true;
        RenameTriggerButton.IsEnabled = !_busy && selected != null && _project?.CanRenameSlideTrigger(_slide, selected.Id) == true;
        var canCreate = !_busy && !_storyView && _project?.CanCreateRelativeSlideTrigger(_slide, _layerId) == true;
        AddNextTriggerButton.IsEnabled = AddPreviousTriggerButton.IsEnabled = canCreate;
        AddSpecificTriggerButton.IsEnabled = canCreate && (_project?.GetSpecificSlideTriggerTargets(_slide, _layerId).Count ?? 0) > 0;
        var timeline = onLayer ? "this layer's timeline" : "this slide timeline";
        AutomationProperties.SetName(AddNextTriggerButton, $"Add a Next-slide action when {timeline} ends");
        AutomationProperties.SetName(AddPreviousTriggerButton, $"Add a Previous-slide action when {timeline} ends");
        AddNumberConditionButton.IsEnabled = !_busy && selected != null
            && (_project?.GetNumberEqualsConditionVariables(_slide, selected.Id).Count ?? 0) > 0;
        AddTrueFalseConditionButton.IsEnabled = !_busy && selected != null
            && (_project?.GetTrueFalseConditionVariables(_slide, selected.Id).Count ?? 0) > 0;
        AddTextConditionButton.IsEnabled = !_busy && selected != null
            && (_project?.GetTextConditionVariables(_slide, selected.Id).Count ?? 0) > 0;
        AddVariableComparisonButton.IsEnabled = !_busy && selected != null
            && (_project?.GetVariableComparisonVariables(_slide, selected.Id).Count ?? 0) > 0;
        var conditions = _project != null && _slide != null
            ? _project.GetEditableNumberEqualsConditions(_slide, _layerId) : [];
        previous = _loading; _loading = true;
        try
        {
            NumberConditionCombo.ItemsSource = conditions;
            NumberConditionCombo.SelectedItem = conditions.FirstOrDefault(item => item.ConditionId.Equals(selectedConditionId, StringComparison.OrdinalIgnoreCase))
                ?? conditions.FirstOrDefault();
        }
        finally { _loading = previous; }
        var hasConditions = conditions.Count > 0; NumberConditionCombo.Visibility = hasConditions ? Visibility.Visible : Visibility.Collapsed;
        EditNumberConditionButton.Visibility = RetargetNumberConditionButton.Visibility = DeleteNumberConditionButton.Visibility = AndNumberConditionButton.Visibility = NumberConditionCombo.Visibility;
        NumberConditionCombo.IsEnabled = !_busy && hasConditions;
        var selectedCondition = NumberConditionCombo.SelectedItem as StoryNumberEqualsConditionItem;
        EditNumberConditionButton.IsEnabled = !_busy && selectedCondition != null
            && _project?.CanEditNumberEqualsCondition(_slide, selectedCondition.ConditionId) == true;
        AutomationProperties.SetName(EditNumberConditionButton, selectedCondition?.IsVariableComparison == true
            ? "Edit selected variable comparison: its variables and comparison" : selectedCondition?.IsTrueFalse == true
            ? "Edit selected True/False condition variable and value" : selectedCondition?.IsText == true
            ? "Edit selected Text condition variable, comparison and text" : "Edit selected Number condition comparison and literal");
        IReadOnlyList<StoryNumberConditionVariable> variableChoices = selectedCondition == null
            ? [] : _project?.GetNumberEqualsConditionVariableChoices(_slide, selectedCondition.ConditionId) ?? [];
        RetargetNumberConditionButton.IsEnabled = !_busy && selectedCondition != null
            && variableChoices.Any(variable => _project?.CanRetargetNumberEqualsCondition(_slide, selectedCondition.ConditionId, variable.Id) == true);
        DeleteNumberConditionButton.IsEnabled = !_busy && selectedCondition != null
            && _project?.CanDeleteNumberEqualsCondition(_slide, selectedCondition.ConditionId) == true;
        RefreshConditionGroupButtons(selectedCondition, !_busy);
        TriggerOrderHelp.Text = onLayer
            ? choices.Count > 0 ? "This layer's actions run top to bottom when its timeline ends."
              : canCreate ? "Add a Next, Previous or destination jump that runs when this layer's timeline ends."
              : "This layer's triggers are outside the mapped form, so they remain read-only."
            : choices.Count > 0
            ? "Direct actions run top to bottom. Add Next/Previous uses the slide timeline-end event."
            : canCreate ? "Add one mapped timeline-end Next or Previous action to this base slide."
            : "Conditional, Else, object, layer, internal and unmapped actions remain read-only.";
    }

    private void TriggerOrder_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) UpdateChrome();
    }

    private void NumberCondition_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) UpdateChrome();
    }

    private void ReorderTrigger_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || TriggerOrderCombo.SelectedItem is not StoryTriggerOrderItem selected || sender is not Button button
            || !Enum.TryParse<StoryTriggerOrder>(button.Tag?.ToString(), out var direction) || !ResolveDrafts()) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            if (!_project.CanReorderSlideTrigger(_slide, selected.Id, direction))
                throw new NotSupportedException("Choose a direct unconditional user navigation trigger that can move in this source list.");
            _project.ReorderSlideTrigger(_slide, selected.Id, direction);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selected.Id);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Moved {selected.Display} {direction.ToString().ToLowerInvariant()}. Its complete action, event, target, identity and condition list were preserved; Undo restores the prior order.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selected.Id); ShowError("Could not reorder trigger", error); }
    }

    private void ToggleTriggerEnabled_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || TriggerOrderCombo.SelectedItem is not StoryTriggerOrderItem selected || !ResolveDrafts()) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex; var enabled = !selected.IsEnabled;
        try
        {
            if (!_project.CanSetSlideTriggerEnabled(_slide, selected.Id, enabled))
                throw new NotSupportedException("Choose a closed direct unconditional user navigation trigger with an explicit enabled state.");
            _project.SetSlideTriggerEnabled(_slide, selected.Id, enabled);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selected.Id);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"{(enabled ? "Enabled" : "Disabled")} {selected.Display}. Its action, event, target, identity, order and empty condition list were preserved; Undo restores the prior state.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selected.Id); ShowError("Could not change trigger enabled state", error); }
    }

    private void DeleteTrigger_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || TriggerOrderCombo.SelectedItem is not StoryTriggerOrderItem selected || !ResolveDrafts()) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            if (!_project.CanDeleteSlideTrigger(_slide, selected.Id))
                throw new NotSupportedException("Choose one closed unreferenced direct slide trigger.");
            _project.DeleteSlideTrigger(_slide, selected.Id);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Deleted {selected.Display}. Undo restores its complete action block and original list position.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selected.Id); ShowError("Could not delete trigger", error); }
    }

    private void AddRelativeTrigger_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || sender is not Button { Tag: StoryRelativeTriggerTarget target }
            || !ResolveDrafts()) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            if (!_project.CanCreateRelativeSlideTrigger(_slide, _layerId))
                throw new NotSupportedException(_layerId.Length > 0 ? "Choose a regular layer with one closed mapped direct trigger list."
                    : "Choose a base slide with one closed mapped direct trigger list.");
            var created = _project.CreateRelativeSlideTrigger(_slide, target, _layerId);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(created.Id);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Added {target.ToString().ToLowerInvariant()}-slide navigation when {(_layerId.Length > 0 ? "this layer's timeline" : "this slide timeline")} ends. It was appended after existing direct actions; Undo removes the complete block.");
        }
        catch (Exception error) { RefreshTriggerOrdering(); ShowError("Could not add slide navigation trigger", error); }
    }

    private void AddSpecificTrigger_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null || !ResolveDrafts()) return;
        var targets = _project.GetSpecificSlideTriggerTargets(_slide, _layerId); if (targets.Count == 0) return;
        var dialog = new SpecificSlideTriggerDialog(targets, _slide); if (IsVisible) dialog.Owner = this;
        if (_showSpecificSlideTriggerDialog(dialog) != true || dialog.Destination is not { } destination) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            if (!_project.CanCreateSpecificSlideTrigger(_slide, destination, _layerId))
                throw new NotSupportedException("Choose a regular destination slide in this open project.");
            var created = _project.CreateSpecificSlideTrigger(_slide, destination, _layerId);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(created.Id);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Added a {(_layerId.Length > 0 ? "layer " : "")}timeline-end jump to {destination.Name}. It was appended after existing direct actions; Undo removes the complete block.");
        }
        catch (Exception error) { RefreshTriggerOrdering(); ShowError("Could not add destination slide trigger", error); }
    }

    private void AddNumberCondition_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || TriggerOrderCombo.SelectedItem is not StoryTriggerOrderItem selected || !ResolveDrafts()) return;
        var variables = _project.GetNumberEqualsConditionVariables(_slide, selected.Id); if (variables.Count == 0) return;
        var dialog = new NumberConditionDialog(variables); if (IsVisible) dialog.Owner = this;
        if (_showNumberConditionDialog(dialog) != true || dialog.Variable is not { } variable || dialog.Literal is not { } literal) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            if (!_project.CanAddNumberEqualsCondition(_slide, selected.Id, variable.Id))
                throw new NotSupportedException("Choose one closed direct unconditional slide-navigation trigger and mapped non-random user Number variable.");
            _project.AddNumberEqualsCondition(_slide, selected.Id, variable.Id, literal, dialog.Comparison);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering();
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Added stored condition {variable.Name} {StoryNumberComparisons.Words(dialog.Comparison)} {literal.ToString("R", CultureInfo.InvariantCulture)} to {selected.Display}. The conditional trigger is now read-only here; Undo removes the complete condition.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selected.Id); ShowError("Could not add Number condition", error); }
    }

    // Round 71: a further condition on the selected condition's trigger, joined with AND (Storyline's native group form).
    private void AndNumberCondition_Click(object sender, RoutedEventArgs e) => AddJoinedNumberCondition(StoryConditionJoin.And);

    // Round 72: the same, joined with OR (Storyline writes andOr="or" on each condition after the first).
    private void OrNumberCondition_Click(object sender, RoutedEventArgs e) => AddJoinedNumberCondition(StoryConditionJoin.Or);

    private void AddJoinedNumberCondition(StoryConditionJoin join)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || NumberConditionCombo.SelectedItem is not StoryNumberEqualsConditionItem selected || !ResolveDrafts()) return;
        var word = join == StoryConditionJoin.Or ? "OR" : "AND";
        var variables = _project.GetNumberEqualsConditionVariables(_slide, selected.TriggerId, join); if (variables.Count == 0) return;
        var dialog = new NumberConditionDialog(variables); if (IsVisible) dialog.Owner = this;
        if (_showNumberConditionDialog(dialog) != true || dialog.Variable is not { } variable || dialog.Literal is not { } literal) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        var trigger = string.IsNullOrWhiteSpace(selected.TriggerName) ? selected.TriggerId : selected.TriggerName;
        try
        {
            if (!_project.CanAddNumberEqualsCondition(_slide, selected.TriggerId, variable.Id, join))
                throw new NotSupportedException($"This trigger cannot take another {word} condition (at most {StoryProject.MaxNumberAndConditions}, all in the mapped form and joined the same way).");
            var created = _project.AddNumberEqualsCondition(_slide, selected.TriggerId, variable.Id, literal, dialog.Comparison, join);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: created.Id);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            var meaning = join == StoryConditionJoin.Or ? "It runs when any of its conditions holds" : "It runs only when all its conditions hold";
            SetStatus($"Added {word} condition {variable.Name} {StoryNumberComparisons.Words(dialog.Comparison)} {literal.ToString("R", CultureInfo.InvariantCulture)} to {trigger}. {meaning}; Undo removes the added condition.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selectedConditionId: selected.ConditionId); ShowError($"Could not add {word} condition", error); }
    }

    // Round 72: the Else jump of the selected condition's trigger.
    private void TriggerElse_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || NumberConditionCombo.SelectedItem is not StoryNumberEqualsConditionItem selected || !ResolveDrafts()) return;
        var choices = _project.GetTriggerElseChoices(_slide, selected.TriggerId); if (choices.Count == 0) return;
        var existing = _project.GetTriggerElse(_slide, selected.TriggerId);
        var trigger = string.IsNullOrWhiteSpace(selected.TriggerName) ? selected.TriggerId : selected.TriggerName;
        var dialog = new TriggerElseDialog(trigger, choices, existing); if (IsVisible) dialog.Owner = this;
        if (_showTriggerElseDialog(dialog) != true || dialog.Choice is not { } choice) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            var result = _project.SetTriggerElse(_slide, selected.TriggerId, choice);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: selected.ConditionId);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus(existing != null
                ? $"Changed the Else branch of {trigger} to {result.Jump.Display}. Undo restores it."
                : $"Added an Else branch to {trigger}: {result.Jump.Display} when its conditions are false. Undo removes it.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selectedConditionId: selected.ConditionId); ShowError("Could not set Else jump", error); }
    }

    private void DeleteTriggerElse_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || NumberConditionCombo.SelectedItem is not StoryNumberEqualsConditionItem selected || !ResolveDrafts()) return;
        var trigger = string.IsNullOrWhiteSpace(selected.TriggerName) ? selected.TriggerId : selected.TriggerName;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            _project.DeleteTriggerElse(_slide, selected.TriggerId);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: selected.ConditionId);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Deleted the Else branch of {trigger}. Undo restores it.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selectedConditionId: selected.ConditionId); ShowError("Could not delete Else branch", error); }
    }

    private void EditNumberCondition_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || NumberConditionCombo.SelectedItem is not StoryNumberEqualsConditionItem selected || !ResolveDrafts()) return;
        if (selected.IsVariableComparison) { EditVariableComparison(selected); return; }
        if (selected.IsTrueFalse) { EditTrueFalseCondition(selected); return; }
        if (selected.IsText) { EditTextCondition(selected); return; }
        var dialog = new NumberConditionLiteralDialog(selected); if (IsVisible) dialog.Owner = this;
        if (_showNumberConditionLiteralDialog(dialog) != true || dialog.Literal is not { } literal) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            if (!_project.CanEditNumberEqualsCondition(_slide, selected.ConditionId))
                throw new NotSupportedException("Choose one exact mapped Number condition.");
            _project.UpdateNumberCondition(_slide, selected.ConditionId, dialog.Comparison, literal);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: selected.ConditionId);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Changed only the stored condition to {selected.VariableName} {StoryNumberComparisons.Words(dialog.Comparison)} {literal.ToString("R", CultureInfo.InvariantCulture)}. The separately opted-in exact preview subset can evaluate it; Undo restores the prior comparison and literal.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selectedConditionId: selected.ConditionId); ShowError("Could not edit Number condition", error); }
    }

    private IReadOnlyList<StoryConditionJoin> TrueFalseGroupJoins(string triggerId)
    {
        if (_project == null || _slide == null) return [];
        return new[] { StoryConditionJoin.And, StoryConditionJoin.Or }
            .Where(join => _project.GetTrueFalseConditionVariables(_slide, triggerId, join).Count > 0).ToArray();
    }

    private void AddTrueFalseCondition_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || TriggerOrderCombo.SelectedItem is not StoryTriggerOrderItem selected || !ResolveDrafts()) return;
        AddTrueFalseCondition(selected.Id, selected.Display, null, null);
    }

    private void GroupTrueFalseCondition_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || NumberConditionCombo.SelectedItem is not StoryNumberEqualsConditionItem selected || !ResolveDrafts()) return;
        var joins = TrueFalseGroupJoins(selected.TriggerId); if (joins.Count == 0) return;
        AddTrueFalseCondition(selected.TriggerId, string.IsNullOrWhiteSpace(selected.TriggerName) ? selected.TriggerId : selected.TriggerName, joins, selected.ConditionId);
    }

    private void AddTrueFalseCondition(string triggerId, string trigger, IReadOnlyList<StoryConditionJoin>? joins, string? selectedConditionId)
    {
        var first = joins?.FirstOrDefault() ?? StoryConditionJoin.And;
        var variables = _project!.GetTrueFalseConditionVariables(_slide, triggerId, first); if (variables.Count == 0) return;
        var dialog = new TrueFalseConditionDialog(variables, "Add True/False condition", joins: joins); if (IsVisible) dialog.Owner = this;
        if (_showTrueFalseConditionDialog(dialog) != true || dialog.Variable is not { } variable) return;
        var part = _slide!.PartName; var objectId = _object?.Id; var run = _runIndex; var join = joins == null ? StoryConditionJoin.And : dialog.Join;
        try
        {
            if (!_project.CanAddTrueFalseCondition(_slide, triggerId, variable.Id, join))
                throw new NotSupportedException($"This trigger cannot take another condition joined with {join.ToString().ToUpperInvariant()} (at most {StoryProject.MaxNumberAndConditions}, all in the mapped form and joined the same way).");
            var created = _project.AddTrueFalseCondition(_slide, triggerId, variable.Id, dialog.Value, join);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: created.Id);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            var joined = joins == null ? "" : $", joined with {join.ToString().ToUpperInvariant()},";
            SetStatus($"Added condition {variable.Name} = {(dialog.Value ? "True" : "False")}{joined} to {trigger}. Undo removes the condition.");
        }
        catch (Exception error) { RefreshTriggerOrdering(triggerId, selectedConditionId); ShowError("Could not add True/False condition", error); }
    }

    private void EditTrueFalseCondition(StoryNumberEqualsConditionItem selected)
    {
        var variables = _project!.GetTrueFalseConditionVariableChoices(_slide, selected.ConditionId); if (variables.Count == 0) return;
        var dialog = new TrueFalseConditionDialog(variables, "Edit True/False condition", selected); if (IsVisible) dialog.Owner = this;
        if (_showTrueFalseConditionDialog(dialog) != true || dialog.Variable is not { } variable) return;
        var part = _slide!.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            _project.UpdateTrueFalseCondition(_slide, selected.ConditionId, variable.Id, dialog.Value);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: selected.ConditionId);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Changed the stored condition to {variable.Name} = {(dialog.Value ? "True" : "False")}. Its identities, join and trigger were preserved; Undo restores the prior condition.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selectedConditionId: selected.ConditionId); ShowError("Could not edit True/False condition", error); }
    }

    private IReadOnlyList<StoryConditionJoin> TextGroupJoins(string triggerId)
    {
        if (_project == null || _slide == null) return [];
        return new[] { StoryConditionJoin.And, StoryConditionJoin.Or }
            .Where(join => _project.GetTextConditionVariables(_slide, triggerId, join).Count > 0).ToArray();
    }

    private void AddTextCondition_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || TriggerOrderCombo.SelectedItem is not StoryTriggerOrderItem selected || !ResolveDrafts()) return;
        AddTextCondition(selected.Id, selected.Display, null, null);
    }

    private void GroupTextCondition_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || NumberConditionCombo.SelectedItem is not StoryNumberEqualsConditionItem selected || !ResolveDrafts()) return;
        var joins = TextGroupJoins(selected.TriggerId); if (joins.Count == 0) return;
        AddTextCondition(selected.TriggerId, string.IsNullOrWhiteSpace(selected.TriggerName) ? selected.TriggerId : selected.TriggerName, joins, selected.ConditionId);
    }

    private void AddTextCondition(string triggerId, string trigger, IReadOnlyList<StoryConditionJoin>? joins, string? selectedConditionId)
    {
        var first = joins?.FirstOrDefault() ?? StoryConditionJoin.And;
        var variables = _project!.GetTextConditionVariables(_slide, triggerId, first); if (variables.Count == 0) return;
        var dialog = new TextConditionDialog(variables, "Add Text condition", joins: joins); if (IsVisible) dialog.Owner = this;
        if (_showTextConditionDialog(dialog) != true || dialog.Variable is not { } variable) return;
        var part = _slide!.PartName; var objectId = _object?.Id; var run = _runIndex; var join = joins == null ? StoryConditionJoin.And : dialog.Join;
        try
        {
            if (!_project.CanAddTextCondition(_slide, triggerId, variable.Id, join))
                throw new NotSupportedException($"This trigger cannot take another condition joined with {join.ToString().ToUpperInvariant()} (at most {StoryProject.MaxNumberAndConditions}, all in the mapped form and joined the same way).");
            var created = _project.AddTextCondition(_slide, triggerId, variable.Id, dialog.Comparison, dialog.Text, join);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: created.Id);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            var joined = joins == null ? "" : $", joined with {join.ToString().ToUpperInvariant()},";
            SetStatus($"Added condition {StoryTextComparisons.Describe(variable.Name, dialog.Comparison, dialog.Text)}{joined} to {trigger}. Undo removes the condition.");
        }
        catch (Exception error) { RefreshTriggerOrdering(triggerId, selectedConditionId); ShowError("Could not add Text condition", error); }
    }

    private void EditTextCondition(StoryNumberEqualsConditionItem selected)
    {
        var variables = _project!.GetTextConditionVariableChoices(_slide, selected.ConditionId); if (variables.Count == 0) return;
        var dialog = new TextConditionDialog(variables, "Edit Text condition", selected); if (IsVisible) dialog.Owner = this;
        if (_showTextConditionDialog(dialog) != true || dialog.Variable is not { } variable) return;
        var part = _slide!.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            _project.UpdateTextCondition(_slide, selected.ConditionId, variable.Id, dialog.Comparison, dialog.Text);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: selected.ConditionId);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Changed the stored condition to {StoryTextComparisons.Describe(variable.Name, dialog.Comparison, dialog.Text)}. Its identities, join and trigger were preserved; Undo restores the prior condition.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selectedConditionId: selected.ConditionId); ShowError("Could not edit Text condition", error); }
    }

    private IReadOnlyList<StoryConditionJoin> ComparisonGroupJoins(string triggerId)
    {
        if (_project == null || _slide == null) return [];
        return new[] { StoryConditionJoin.And, StoryConditionJoin.Or }
            .Where(join => _project.GetVariableComparisonVariables(_slide, triggerId, join).Count > 0).ToArray();
    }

    private void AddVariableComparison_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || TriggerOrderCombo.SelectedItem is not StoryTriggerOrderItem selected || !ResolveDrafts()) return;
        AddVariableComparison(selected.Id, selected.Display, null, null);
    }

    private void GroupVariableComparison_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || NumberConditionCombo.SelectedItem is not StoryNumberEqualsConditionItem selected || !ResolveDrafts()) return;
        var joins = ComparisonGroupJoins(selected.TriggerId); if (joins.Count == 0) return;
        AddVariableComparison(selected.TriggerId, string.IsNullOrWhiteSpace(selected.TriggerName) ? selected.TriggerId : selected.TriggerName, joins, selected.ConditionId);
    }

    private void AddVariableComparison(string triggerId, string trigger, IReadOnlyList<StoryConditionJoin>? joins, string? selectedConditionId)
    {
        var first = joins?.FirstOrDefault() ?? StoryConditionJoin.And;
        var variables = _project!.GetVariableComparisonVariables(_slide, triggerId, first); if (variables.Count == 0) return;
        var dialog = new VariableComparisonDialog(variables, _project.GetComparisonPartners, "Add variable comparison", joins: joins); if (IsVisible) dialog.Owner = this;
        if (_showVariableComparisonDialog(dialog) != true || dialog.Variable is not { } variable || dialog.OtherVariable is not { } other) return;
        var part = _slide!.PartName; var objectId = _object?.Id; var run = _runIndex; var join = joins == null ? StoryConditionJoin.And : dialog.Join;
        try
        {
            if (!_project.CanAddVariableComparison(_slide, triggerId, join))
                throw new NotSupportedException($"This trigger cannot take another condition joined with {join.ToString().ToUpperInvariant()} (at most {StoryProject.MaxNumberAndConditions}, all in the mapped form and joined the same way).");
            var created = _project.AddVariableComparisonCondition(_slide, triggerId, variable.Id, other.Id, dialog.Token, join);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: created.Id);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            var joined = joins == null ? "" : $", joined with {join.ToString().ToUpperInvariant()},";
            SetStatus($"Added condition {StoryVariableComparisons.Describe(variable.Name, variable.Type, dialog.Token, other.Name)}{joined} to {trigger}. Undo removes the condition.");
        }
        catch (Exception error) { RefreshTriggerOrdering(triggerId, selectedConditionId); ShowError("Could not add variable comparison", error); }
    }

    private void EditVariableComparison(StoryNumberEqualsConditionItem selected)
    {
        var variables = _project!.GetVariableComparisonChoices(_slide, selected.ConditionId); if (variables.Count == 0) return;
        var dialog = new VariableComparisonDialog(variables, _project.GetComparisonPartners, "Edit variable comparison", selected); if (IsVisible) dialog.Owner = this;
        if (_showVariableComparisonDialog(dialog) != true || dialog.Variable is not { } variable || dialog.OtherVariable is not { } other) return;
        var part = _slide!.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            _project.UpdateVariableComparisonCondition(_slide, selected.ConditionId, variable.Id, other.Id, dialog.Token);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: selected.ConditionId);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Changed the stored condition to {StoryVariableComparisons.Describe(variable.Name, variable.Type, dialog.Token, other.Name)}. Its identities, join and trigger were preserved; Undo restores the prior condition.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selectedConditionId: selected.ConditionId); ShowError("Could not edit variable comparison", error); }
    }

    private void RetargetNumberCondition_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || NumberConditionCombo.SelectedItem is not StoryNumberEqualsConditionItem selected || !ResolveDrafts()) return;
        var variables = _project.GetNumberEqualsConditionVariableChoices(_slide, selected.ConditionId); if (variables.Count < 2) return;
        var dialog = new NumberConditionVariableDialog(variables, selected); if (IsVisible) dialog.Owner = this;
        if (_showNumberConditionVariableDialog(dialog) != true || dialog.Variable is not { } variable
            || variable.Id.Equals(selected.VariableId, StringComparison.OrdinalIgnoreCase)) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            if (!_project.CanRetargetNumberEqualsCondition(_slide, selected.ConditionId, variable.Id))
                throw new NotSupportedException("Choose another mapped non-random user Number variable for this exact Number condition.");
            _project.RetargetNumberEqualsCondition(_slide, selected.ConditionId, variable.Id);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selectedConditionId: selected.ConditionId);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Changed only the stored condition variable from {selected.VariableName} to {variable.Name}. Its identities, comparison, literal and trigger were preserved; Undo restores the prior variable.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selectedConditionId: selected.ConditionId); ShowError("Could not change Number condition variable", error); }
    }

    private void DeleteNumberCondition_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || NumberConditionCombo.SelectedItem is not StoryNumberEqualsConditionItem selected || !ResolveDrafts()) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            if (!_project.CanDeleteNumberEqualsCondition(_slide, selected.ConditionId))
                throw new NotSupportedException("Choose one mapped Number condition whose identities are unreferenced.");
            _project.DeleteNumberEqualsCondition(_slide, selected.ConditionId);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selected.TriggerId);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            var remaining = _project.GetEditableNumberEqualsConditions(_slide, _layerId).Count(item => item.TriggerId.Equals(selected.TriggerId, StringComparison.OrdinalIgnoreCase));
            SetStatus(remaining > 0
                ? $"Deleted the complete stored {selected.VariableName} condition. The trigger keeps its other {remaining} condition{(remaining == 1 ? "" : "s")}; Undo restores the condition."
                : $"Deleted the complete stored {selected.VariableName} condition. The unchanged trigger is unconditional and editable again; Undo restores the condition.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selectedConditionId: selected.ConditionId); ShowError("Could not delete Number condition", error); }
    }

    private void RenameTrigger_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _storyView || _project == null || _slide == null
            || TriggerOrderCombo.SelectedItem is not StoryTriggerOrderItem selected || !ResolveDrafts()) return;
        var dialog = new TriggerRenameDialog(selected.Display); if (IsVisible) dialog.Owner = this;
        if (_showTriggerRenameDialog(dialog) != true || dialog.TriggerName is not { } name) return;
        var part = _slide.PartName; var objectId = _object?.Id; var run = _runIndex;
        try
        {
            if (!_project.CanRenameSlideTrigger(_slide, selected.Id))
                throw new NotSupportedException("Choose a distinctly named direct trigger with no matching project XML value.");
            _project.RenameSlideTrigger(_slide, selected.Id, name);
            RefreshProject(part, objectId, _layerId, run); RefreshTriggerOrdering(selected.Id);
            ErrorBanner.Visibility = Visibility.Collapsed; Stage.Focus();
            SetStatus($"Renamed the trigger to {name}. Its action, event, target, order, identity and conditions were preserved; Undo restores the prior name.");
        }
        catch (Exception error) { RefreshTriggerOrdering(selected.Id); ShowError("Could not rename trigger", error); }
    }
}
