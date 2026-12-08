using System.IO;
using System.Windows;
using System.Windows.Threading;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private readonly DispatcherTimer _recoverySnapshotTimer = new()
        { Interval = TimeSpan.FromSeconds(30) };
    private Func<StoryRecoveryCoordinator>? _createRecoveryCoordinator = null; // test seam, set by reflection
    private StoryRecoveryCoordinator? _recoveryCoordinator;
    private CancellationTokenSource? _recoverySnapshotCancellation;
    private int _recoverySnapshotTickInFlight;
    private bool _changingRecoverySnapshotPreference;
    private bool _recoveryPreferenceLoaded;

    private void InitializeRecoverySnapshotTimer()
    {
        _recoverySnapshotTimer.Tick += async (_, _) => await RunRecoverySnapshotTickAsync();
        Loaded += (_, _) => LoadRecoverySnapshotPreference();
    }

    private void LoadRecoverySnapshotPreference()
    {
        if (_recoveryPreferenceLoaded) return;
        _recoveryPreferenceLoaded = true;
        StoryRecoveryPreferenceReadResult stored;
        try { stored = StoryRecoveryPreferenceStore.Read(_getRecoveryPreferenceDirectory()); }
        catch (Exception error)
        {
            SetStatus("Could not read the recovery preference: " + error.Message);
            return;
        }
        _changingRecoverySnapshotPreference = true;
        try
        {
            RememberRecoveryChoiceCheck.IsChecked = stored.IsValid && stored.RememberChoice;
            RecoverySnapshotsCheck.IsChecked = stored.IsValid && stored.RememberChoice && stored.AutomaticSnapshots;
        }
        finally { _changingRecoverySnapshotPreference = false; }
        if (!stored.IsValid)
        {
            SetStatus(stored.Diagnostic);
            return;
        }
        if (RecoverySnapshotsCheck.IsChecked == true)
            _ = Dispatcher.BeginInvoke(new Action(() =>
                RecoverySnapshots_Changed(RecoverySnapshotsCheck, new RoutedEventArgs())));
    }

    private async void RecoverySnapshots_Changed(object sender, RoutedEventArgs e)
    {
        if (_changingRecoverySnapshotPreference) return;
        if (RecoverySnapshotsCheck.IsChecked != true)
        {
            DisableRecoverySnapshots("Automatic recovery snapshots are off for this session.");
            PersistRecoverySnapshotPreference();
            return;
        }
        if (_busy)
        {
            SetRecoverySnapshotPreference(false);
            SetStatus("Finish the current operation before enabling recovery snapshots.");
            return;
        }
        try
        {
            var root = EnsureAppRecoveryRoot(_getRecoveryRoot());
            _recoveryCoordinator ??= _createRecoveryCoordinator?.Invoke()
                ?? new StoryRecoveryCoordinator(() => _project, root,
                    TimeSpan.FromMinutes(5), TimeSpan.FromSeconds(30));
            _recoveryCoordinator.Enable();
            _recoverySnapshotCancellation?.Dispose();
            _recoverySnapshotCancellation = new CancellationTokenSource();
            _recoverySnapshotTimer.Start();
            SetStatus("Recovery snapshots enabled for this session. The source project is never overwritten.");
            PersistRecoverySnapshotPreference();
            await RunRecoverySnapshotTickAsync();
        }
        catch (Exception error)
        {
            DisableRecoverySnapshots(null);
            SetRecoverySnapshotPreference(false);
            SetStatus("Could not enable recovery snapshots: " + error.Message);
        }
    }

    private void RecoveryRememberChoice_Changed(object sender, RoutedEventArgs e)
    {
        if (_changingRecoverySnapshotPreference) return;
        PersistRecoverySnapshotPreference();
    }

    private void PersistRecoverySnapshotPreference()
    {
        if (_changingRecoverySnapshotPreference || !_recoveryPreferenceLoaded) return;
        try
        {
            var result = StoryRecoveryPreferenceStore.Write(_getRecoveryPreferenceDirectory(),
                RememberRecoveryChoiceCheck.IsChecked == true,
                RecoverySnapshotsCheck.IsChecked == true);
            if (RememberRecoveryChoiceCheck.IsChecked == true)
                SetStatus(result.AutomaticSnapshots
                    ? "Automatic recovery snapshots will be enabled next time."
                    : "Automatic recovery snapshots will remain off next time.");
        }
        catch (Exception error)
        {
            _changingRecoverySnapshotPreference = true;
            try { RememberRecoveryChoiceCheck.IsChecked = false; }
            finally { _changingRecoverySnapshotPreference = false; }
            SetStatus("Could not save the recovery preference: " + error.Message);
        }
    }

    private async Task RunRecoverySnapshotTickAsync()
    {
        var coordinator = _recoveryCoordinator;
        var cancellation = _recoverySnapshotCancellation;
        if (_busy || coordinator?.IsEnabled != true || cancellation == null
            || Interlocked.CompareExchange(ref _recoverySnapshotTickInFlight, 1, 0) != 0) return;
        try
        {
            var status = await coordinator.TickAsync(cancellation.Token);
            if (status.Outcome == StoryRecoveryCoordinatorOutcome.Succeeded && status.WriteResult != null)
                SetStatus("Recovery snapshot created: " + status.WriteResult.RecoveryDirectory, announce: false);
            else if (status.Outcome == StoryRecoveryCoordinatorOutcome.Failed)
                SetStatus("Recovery snapshot was not created: " + status.ErrorMessage);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        finally { Interlocked.Exchange(ref _recoverySnapshotTickInFlight, 0); }
    }

    private void DisableRecoverySnapshots(string? status)
    {
        _recoverySnapshotTimer.Stop();
        _recoveryCoordinator?.Disable();
        _recoverySnapshotCancellation?.Cancel();
        _recoverySnapshotCancellation?.Dispose();
        _recoverySnapshotCancellation = null;
        if (status != null) SetStatus(status);
    }

    private void StopRecoverySnapshotsForClose()
    {
        DisableRecoverySnapshots(null);
        SetRecoverySnapshotPreference(false);
    }

    private void SetRecoverySnapshotPreference(bool enabled)
    {
        _changingRecoverySnapshotPreference = true;
        try { RecoverySnapshotsCheck.IsChecked = enabled; }
        finally { _changingRecoverySnapshotPreference = false; }
    }

    private static string EnsureAppRecoveryRoot(string requestedRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestedRoot);
        var root = Path.GetFullPath(requestedRoot)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var storyCanvas = Path.GetDirectoryName(root);
        var existingParent = storyCanvas == null ? null : Path.GetDirectoryName(storyCanvas);
        if (!Path.GetFileName(root).Equals("Recovery", StringComparison.Ordinal)
            || storyCanvas == null || !Path.GetFileName(storyCanvas).Equals("StoryCanvas", StringComparison.Ordinal)
            || string.IsNullOrWhiteSpace(existingParent) || !Directory.Exists(existingParent)
            || File.Exists(storyCanvas) || File.Exists(root))
            throw new IOException("Recovery snapshots require the app-owned StoryCanvas/Recovery location.");
        for (DirectoryInfo? item = new(existingParent); item != null; item = item.Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Recovery setup cannot traverse a symbolic link or reparse point.");

        var createdStoryCanvas = false; var createdRoot = false;
        try
        {
            if (!Directory.Exists(storyCanvas))
            {
                Directory.CreateDirectory(storyCanvas); createdStoryCanvas = true;
            }
            if ((new DirectoryInfo(storyCanvas).Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The StoryCanvas application-data directory is a symbolic link or reparse point.");
            if (!Directory.Exists(root))
            {
                Directory.CreateDirectory(root); createdRoot = true;
            }
            if ((new DirectoryInfo(root).Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The recovery directory is a symbolic link or reparse point.");
            return root;
        }
        catch
        {
            try { if (createdRoot && Directory.Exists(root) && !Directory.EnumerateFileSystemEntries(root).Any()) Directory.Delete(root); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            try { if (createdStoryCanvas && Directory.Exists(storyCanvas) && !Directory.EnumerateFileSystemEntries(storyCanvas).Any()) Directory.Delete(storyCanvas); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
    }
}
