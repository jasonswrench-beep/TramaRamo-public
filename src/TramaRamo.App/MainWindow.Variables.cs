using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<VariableDefaultDialog, bool?> _showVariableDefaultDialog = dialog => dialog.ShowDialog();
    private Func<VariableRenameDialog, bool?> _showVariableRenameDialog = dialog => dialog.ShowDialog();
    private Func<VariableCreationDialog, bool?> _showVariableCreationDialog = dialog => dialog.ShowDialog();
    private Button? _newVariableButton;
    private Button? _deleteVariableButton;
    private Button NewVariableButton
    {
        get
        {
            if (_newVariableButton != null) return _newVariableButton;
            _newVariableButton = new Button { Name = "NewVariableButton", Content = "New...", IsEnabled = false, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 7, 0) };
            AutomationProperties.SetName(_newVariableButton, "Create project variable"); _newVariableButton.Click += NewVariable_Click;
            if (EditVariableDefaultButton.Parent is Panel row) row.Children.Insert(0, _newVariableButton);
            RegisterName(_newVariableButton.Name, _newVariableButton); return _newVariableButton;
        }
    }
    private Button DeleteVariableButton
    {
        get
        {
            if (_deleteVariableButton != null) return _deleteVariableButton;
            _deleteVariableButton = new Button { Name = "DeleteVariableButton", Content = "Delete...", IsEnabled = false,
                Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(7, 0, 0, 0) };
            AutomationProperties.SetName(_deleteVariableButton, "Delete selected mapped variable"); _deleteVariableButton.Click += DeleteUnusedVariable_Click;
            if (RenameUnusedVariableButton.Parent is Panel row) row.Children.Add(_deleteVariableButton);
            RegisterName(_deleteVariableButton.Name, _deleteVariableButton); return _deleteVariableButton;
        }
    }

    private void RefreshVariables(string? selectedName = null)
    {
        if (VariablePanel == null || EditableVariableCombo == null || EditVariableDefaultButton == null || RenameUnusedVariableButton == null || NewVariableButton == null || DeleteVariableButton == null) return;
        selectedName ??= (EditableVariableCombo.SelectedItem as StoryVariable)?.Name;
        VariablePanel.Children.Clear();
        if (_project == null)
        {
            EditableVariableCombo.ItemsSource = null; EditableVariableCombo.IsEnabled = false; EditVariableDefaultButton.IsEnabled = false; RenameUnusedVariableButton.IsEnabled = false; NewVariableButton.IsEnabled = false; DeleteVariableButton.IsEnabled = false;
            VariableEditHelp.Text = "Open a project to inspect variables."; VariablePanel.Children.Add(Hint("No project is open.")); return;
        }
        foreach (var variable in _project.Variables)
            VariablePanel.Children.Add(InfoCard(variable.Name, $"{variable.DataType} | {variable.Kind}\n{variable.Value}"));
        if (_project.Variables.Count == 0) VariablePanel.Children.Add(Hint("No project variables were found."));
        var editable = _project.Variables.Where(variable => _project.CanEditVariableDefault(variable.Name)).ToArray();
        var previous = _loading; _loading = true;
        try
        {
            EditableVariableCombo.ItemsSource = editable;
            EditableVariableCombo.SelectedItem = editable.FirstOrDefault(variable => variable.Name.Equals(selectedName, StringComparison.OrdinalIgnoreCase)) ?? editable.FirstOrDefault();
        }
        finally { _loading = previous; }
        EditableVariableCombo.IsEnabled = !_busy && editable.Length > 0;
        EditVariableDefaultButton.IsEnabled = !_busy && EditableVariableCombo.SelectedItem is StoryVariable;
        RefreshVariableRenameCapability();
        NewVariableButton.IsEnabled = !_busy && _project.CanCreateVariable();
        RefreshVariableDeleteCapability();
        VariableEditHelp.Text = editable.Length == 0
            ? "Built-in, random, interaction-owned and ambiguously stored defaults remain read-only."
            : "Create Text, Number or True/False values, edit an existing user default, rename an unused mapped variable, or rename a Number variable referenced only by exact mapped Number conditions.";
    }

    private void RefreshVariableRenameCapability()
    {
        var selected = EditableVariableCombo.SelectedItem as StoryVariable;
        var unused = !_busy && selected != null && _project?.CanRenameUnusedVariable(selected.Name) == true;
        var conditionReferenced = !_busy && selected != null && _project?.CanRenameNumberVariableReferencedOnlyByMappedConditions(selected.Name) == true;
        RenameUnusedVariableButton.IsEnabled = unused || conditionReferenced;
        RenameUnusedVariableButton.Content = conditionReferenced ? "Rename condition variable..." : unused ? "Rename unused..." : "Rename...";
        AutomationProperties.SetName(RenameUnusedVariableButton, "Rename selected mapped variable");
        AutomationProperties.SetHelpText(RenameUnusedVariableButton, conditionReferenced
            ? "Changes only the Number variable name. Exact mapped Number conditions retain their GUID reference."
            : "Renames only an unused mapped variable; unknown references remain blocked.");
    }

    private void RefreshVariableDeleteCapability()
    {
        var selected = EditableVariableCombo.SelectedItem as StoryVariable;
        var unused = !_busy && selected != null && _project?.CanDeleteUnusedVariable(selected.Name) == true;
        var withConditions = !_busy && selected != null && _project?.CanDeleteNumberVariableWithMappedConditions(selected.Name) == true;
        DeleteVariableButton.IsEnabled = unused || withConditions;
        DeleteVariableButton.Content = withConditions ? "Delete variable and conditions" : unused ? "Delete unused" : "Delete...";
        AutomationProperties.SetName(DeleteVariableButton, "Delete selected mapped variable");
        AutomationProperties.SetHelpText(DeleteVariableButton, withConditions
            ? "Removes the complete Number variable and every exact mapped Number condition that references it in one Undo-safe action. Trigger blocks remain."
            : "Removes only one unused mapped variable record. Unknown references remain blocked.");
    }

    private void EditableVariable_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading) UpdateChrome();
    }

    private void EditVariableDefault_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || EditableVariableCombo.SelectedItem is not StoryVariable selected || !ResolveDrafts()) return;
        try
        {
            var current = _project.Variables.SingleOrDefault(variable => variable.Name.Equals(selected.Name, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("The selected variable is no longer available.");
            if (!_project.CanEditVariableDefault(current.Name)) throw new NotSupportedException("Choose one mapped user variable with a direct stored default.");
            var dialog = new VariableDefaultDialog(current); if (IsVisible) dialog.Owner = this;
            if (_showVariableDefaultDialog(dialog) != true || dialog.DefaultValue == null) return;
            _project.UpdateVariableDefault(current.Name, dialog.DefaultValue);
            RefreshVariables(current.Name); UpdateChrome(); ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Updated the stored default for {current.Name}. Its name, type, identities and references are unchanged; Undo restores the prior value.");
        }
        catch (Exception error) { RefreshVariables(selected.Name); ShowError("Could not edit variable default", error); }
    }

    private void RenameUnusedVariable_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || EditableVariableCombo.SelectedItem is not StoryVariable selected || !ResolveDrafts()) return;
        try
        {
            var current = _project.Variables.SingleOrDefault(variable => variable.Name.Equals(selected.Name, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("The selected variable is no longer available.");
            var conditionReferenced = _project.CanRenameNumberVariableReferencedOnlyByMappedConditions(current.Name);
            var unused = _project.CanRenameUnusedVariable(current.Name);
            if (!conditionReferenced && !unused) throw new NotSupportedException("Choose one mapped unused variable or a Number variable referenced only by exact mapped Number conditions.");
            var dialog = new VariableRenameDialog(current.Name); if (IsVisible) dialog.Owner = this;
            if (_showVariableRenameDialog(dialog) != true || dialog.VariableName == null) return;
            if (conditionReferenced) _project.RenameNumberVariableReferencedOnlyByMappedConditions(current.Name, dialog.VariableName);
            else _project.RenameUnusedVariable(current.Name, dialog.VariableName);
            RefreshVariables(dialog.VariableName); UpdateChrome(); ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus(conditionReferenced
                ? $"Renamed condition-referenced Number variable {current.Name} to {dialog.VariableName}. Exact mapped condition GUID references were preserved; Undo restores the prior name."
                : $"Renamed unused variable {current.Name} to {dialog.VariableName}. Its type, default and identities were preserved; Undo restores the prior name.");
        }
        catch (Exception error) { RefreshVariables(selected.Name); ShowError("Could not rename unused variable", error); }
    }

    private void NewVariable_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || !_project.CanCreateVariable() || !ResolveDrafts()) return;
        var dialog = new VariableCreationDialog(); if (IsVisible) dialog.Owner = this;
        if (_showVariableCreationDialog(dialog) != true || dialog.Options is not { } options) return;
        try
        {
            var created = _project.CreateVariable(options); RefreshVariables(created.Name); UpdateChrome(); ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Created {created.Name} as a {created.DataType} user variable. Undo removes the complete independent record.");
        }
        catch (Exception error) { RefreshVariables(options.Name); ShowError("Could not create variable", error); }
    }

    private void DeleteUnusedVariable_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || EditableVariableCombo.SelectedItem is not StoryVariable selected || !ResolveDrafts()) return;
        try
        {
            var withConditions = _project.CanDeleteNumberVariableWithMappedConditions(selected.Name);
            var unused = _project.CanDeleteUnusedVariable(selected.Name);
            if (!withConditions && !unused) throw new NotSupportedException("Choose one unused mapped variable or a Number variable whose complete reference set is exact mapped Number conditions.");
            if (withConditions) _project.DeleteNumberVariableWithMappedConditions(selected.Name);
            else _project.DeleteUnusedVariable(selected.Name);
            RefreshVariables(); UpdateChrome(); ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus(withConditions
                ? $"Deleted Number variable {selected.Name} and every exact mapped Number condition that referenced it. Trigger blocks were preserved; Undo restores all affected parts together."
                : $"Deleted unused variable {selected.Name}. Undo restores its complete record and original position.");
        }
        catch (Exception error) { RefreshVariables(selected.Name); ShowError("Could not delete unused variable", error); }
    }
}
