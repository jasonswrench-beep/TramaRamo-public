using System.IO;
using System.Windows;
using Microsoft.Win32;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<string> _getRecoveryRoot = () => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StoryCanvas", "Recovery");
    private Func<string> _getSessionRoot = () => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StoryCanvas", "Session");
    private Func<string> _getRecoveryPreferenceDirectory = () => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StoryCanvas");
    private Func<string> _getRecoveryTrashRoot = () => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StoryCanvas", "RecoveryTrash");
    private Func<DateTimeOffset> _recoveryCleanupClock = () => DateTimeOffset.UtcNow;
    private Func<RecoverySelectionDialog, bool?> _showRecoverySelectionDialog = dialog => dialog.ShowDialog();
    private Func<RecoveryCleanupDialog, bool?> _showRecoveryCleanupDialog = dialog => dialog.ShowDialog();
    private Func<RecoveryTrashDialog, bool?> _showRecoveryTrashDialog = dialog => dialog.ShowDialog();
    private Func<PriorSessionReviewDialog, bool?> _showPriorSessionReviewDialog = dialog => dialog.ShowDialog();
    private Func<StoryRecoverySelectionItem, string?> _pickRecoveryDestination = PickRecoveryDestination;
    private Action _reviewRecoveries = () => { };
    private Action<string, string, MessageBoxImage> _showRecoveryMessage = (title, message, image) =>
        MessageBox.Show(message, title, MessageBoxButton.OK, image);

    private static string? PickRecoveryDestination(StoryRecoverySelectionItem item)
    {
        var baseName = Path.GetFileNameWithoutExtension(item.SourcePath);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "Recovered project";
        var picker = new SaveFileDialog
        {
            Title = "Save recovered project as a separate copy",
            Filter = "Storyline project (*.story)|*.story",
            DefaultExt = ".story",
            AddExtension = true,
            OverwritePrompt = false,
            FileName = baseName + " recovered.story"
        };
        return picker.ShowDialog() == true ? picker.FileName : null;
    }

    private async void Recover_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        StoryRecoverySelectionSession session;
        try
        {
            var root = _getRecoveryRoot();
            if (!Directory.Exists(root))
            {
                // Recovery snapshots are off by default, so a new installation has no Recovery folder yet (round 99).
                _showRecoveryMessage("Recoverable copies", "No recoverable copies are available yet. Turn on Recovery snapshots in the status bar to keep verified copies while you edit.", MessageBoxImage.Information);
                return;
            }
            SetBusy(true, "Checking recoverable copies", "Reading verified recovery snapshots. Nothing will be changed.");
            session = await Task.Run(() => StoryRecoveryCatalog.CreateSelectionSession(StoryRecoveryCatalog.Scan(root)));
        }
        catch (Exception error)
        {
            ShowError("Could not review recoverable copies", error,
                "Recovery review runs only when requested. The current project and recovery files were not changed.");
            return;
        }
        finally { SetBusy(false); }

        var dialog = new RecoverySelectionDialog(session); if (IsVisible) dialog.Owner = this;
        if (_showRecoverySelectionDialog(dialog) != true) return;
        if (dialog.ReviewOldCopiesRequested)
        {
            ReviewOldRecoveries_Click(this, new RoutedEventArgs());
            return;
        }
        if (dialog.SelectedRecoveryId is not Guid recoveryId) return;
        var item = session.Items.Single(candidate => candidate.RecoveryId == recoveryId);
        var destination = _pickRecoveryDestination(item); if (string.IsNullOrWhiteSpace(destination)) return;
        try
        {
            var plan = session.CreateRestorePlan(recoveryId, destination);
            SetBusy(true, "Restoring a separate copy", $"Writing and verifying {Path.GetFileName(destination)}. The original will not be changed.");
            var result = await Task.Run(() => session.RestoreCopy(plan));
            SetStatus($"Recovered separate copy: {result.DestinationPath}");
            _showRecoveryMessage("Recovery copy created",
                $"A verified separate copy was created at:\n\n{result.DestinationPath}\n\nThe original and current TramaRamo workspace were not changed. The copy was not opened automatically.",
                MessageBoxImage.Information);
        }
        catch (Exception error)
        {
            ShowError("Could not create the recovery copy", error,
                "The original, current workspace and recovery snapshot were not replaced. Choose a new destination and try again.");
        }
        finally { SetBusy(false); }
    }

    private async void ReviewOldRecoveries_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        StoryRecoveryRetentionPlan retention;
        try
        {
            SetBusy(true, "Reviewing old recovery copies", "Reading and verifying recovery evidence. Nothing will be changed.");
            var root = _getRecoveryRoot();
            var evaluatedUtc = _recoveryCleanupClock();
            retention = await Task.Run(() => StoryRecoveryCatalog.CreateRetentionPlan(
                StoryRecoveryCatalog.Scan(root), 3, TimeSpan.FromDays(30), evaluatedUtc));
        }
        catch (Exception error)
        {
            ShowError("Could not review old recovery copies", error,
                "The current project, source and recovery files were not changed.");
            return;
        }
        finally { SetBusy(false); }

        var dialog = new RecoveryCleanupDialog(retention); if (IsVisible) dialog.Owner = this;
        if (_showRecoveryCleanupDialog(dialog) != true) return;
        if (dialog.ReviewTrashRequested)
        {
            await ReviewQuarantinedRecoveriesAsync();
            return;
        }
        if (dialog.SelectedRecoveryId is not Guid recoveryId) return;
        var item = retention.Items.Single(candidate => candidate.RecoveryId == recoveryId
            && candidate.Disposition == StoryRecoveryRetentionDisposition.ReviewForCleanup);
        try
        {
            var plan = StoryRecoveryCatalog.CreateQuarantinePlan(retention, item, _getRecoveryTrashRoot());
            SetBusy(true, "Moving one old recovery copy", "Moving and rechecking the selected evidence. Nothing will be permanently deleted.");
            var result = await Task.Run(() => StoryRecoveryCatalog.Quarantine(plan));
            SetStatus($"Moved recovery copy to recoverable storage: {result.DestinationDirectory}");
            _showRecoveryMessage("Recovery copy moved",
                $"The selected recovery copy was moved to recoverable app-owned storage at:\n\n{result.DestinationDirectory}\n\nPackage SHA-256: {result.PackageSha256}\n\nIt was not permanently deleted. The source project and current workspace were not changed.",
                MessageBoxImage.Information);
        }
        catch (Exception error)
        {
            ShowError("Could not move the recovery copy", error,
                "The selected copy was not deliberately deleted. TramaRamo attempted to restore its original location if a move had begun.");
        }
        finally { SetBusy(false); }
    }

    private async Task ReviewQuarantinedRecoveriesAsync()
    {
        StoryRecoveryQuarantineCatalogResult catalog;
        try
        {
            SetBusy(true, "Reviewing RecoveryTrash", "Reading and verifying quarantined recovery evidence. Nothing will be changed.");
            catalog = await Task.Run(() => StoryRecoveryCatalog.ScanRecoveryTrash(_getRecoveryTrashRoot()));
        }
        catch (DirectoryNotFoundException)
        {
            _showRecoveryMessage("RecoveryTrash review", "No recoverable quarantine storage exists yet. Nothing was moved or deleted.", MessageBoxImage.Information);
            return;
        }
        catch (Exception error)
        {
            ShowError("Could not review RecoveryTrash", error, "The current project, source, Recovery and RecoveryTrash files were not changed.");
            return;
        }
        finally { SetBusy(false); }
        if (catalog.Entries.Count == 0)
        {
            _showRecoveryMessage("RecoveryTrash review", "No verified recovery copy is currently in RecoveryTrash. Nothing was moved or deleted.", MessageBoxImage.Information);
            return;
        }
        var dialog = new RecoveryTrashDialog(catalog); if (IsVisible) dialog.Owner = this;
        if (_showRecoveryTrashDialog(dialog) != true || dialog.SelectedRecoveryId is not Guid recoveryId) return;
        var entry = catalog.Entries.Single(candidate => candidate.RecoveryId == recoveryId);
        try
        {
            var plan = StoryRecoveryCatalog.CreateQuarantineRestorePlan(entry, _getRecoveryRoot());
            SetBusy(true, "Restoring one recovery copy", "Moving and rechecking the selected evidence. No project will be opened or overwritten.");
            var result = await Task.Run(() => StoryRecoveryCatalog.RestoreQuarantinedRecovery(plan));
            SetStatus($"Restored recovery copy: {result.DestinationDirectory}");
            _showRecoveryMessage("Recovery copy restored",
                $"The selected recovery copy was returned to:\n\n{result.DestinationDirectory}\n\nPackage SHA-256: {result.PackageSha256}\n\nNo project was opened, overwritten or permanently deleted.",
                MessageBoxImage.Information);
        }
        catch (Exception error)
        {
            ShowError("Could not restore the recovery copy", error,
                "No project was deliberately changed. TramaRamo attempted to return the selected copy to RecoveryTrash if a move had begun.");
        }
        finally { SetBusy(false); }
    }

    private async void ReviewPriorSession_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        StoryPriorSessionMarkerEvidence evidence;
        try
        {
            var root = _getSessionRoot();
            // A new installation has no Session folder yet: there is simply no marker (round 99).
            if (!Directory.Exists(root)) throw new FileNotFoundException("No Session folder yet.", root);
            SetBusy(true, "Reading prior-session evidence", "Reading the retained marker without changing it.");
            evidence = await Task.Run(() => StoryPriorSessionMarkerReader.Read(root));
        }
        catch (FileNotFoundException)
        {
            _showRecoveryMessage("Prior session review", "No prior-session marker is available for review.", MessageBoxImage.Information);
            return;
        }
        catch (Exception error)
        {
            ShowError("Could not review prior-session evidence", error, "The marker, source and current workspace were not changed.");
            return;
        }
        finally { SetBusy(false); }
        var dialog = new PriorSessionReviewDialog(evidence); if (IsVisible) dialog.Owner = this;
        if (_showPriorSessionReviewDialog(dialog) == true && dialog.ReviewRecoveries) _reviewRecoveries();
    }
}
