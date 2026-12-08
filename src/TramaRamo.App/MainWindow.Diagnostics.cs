using System.IO;
using System.Windows;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<DateTimeOffset> _diagnosticsClock = () => DateTimeOffset.UtcNow;
    private Func<StoryProject, DateTimeOffset, StoryDiagnosticsReport>? _createDiagnosticsReport = null; // test seam, set by reflection
    private Func<StoryDiagnosticsTextDocument, DiagnosticsDialog> _createDiagnosticsDialog = document => new(document);
    private Func<DiagnosticsDialog, bool?> _showDiagnosticsDialog = dialog => dialog.ShowDialog();

    private StoryDiagnosticsReport CreateCurrentDiagnosticsReport(StoryProject project, DateTimeOffset generatedUtc)
    {
        var recoveryRoot = _getRecoveryRoot();
        var catalog = Directory.Exists(recoveryRoot) ? StoryRecoveryCatalog.Scan(recoveryRoot)
            : new StoryRecoveryCatalogResult(Array.Empty<StoryRecoveryCandidate>(), Array.Empty<StoryRecoveryDiagnostic>());
        var retention = StoryRecoveryCatalog.CreateRetentionPlan(catalog, 3, TimeSpan.FromDays(7), generatedUtc);
        StoryPriorSessionMarkerEvidence? priorSession = null;
        // A new installation has no Session folder yet; that means no marker, not an error (round 99).
        var sessionRoot = _getSessionRoot();
        if (Directory.Exists(sessionRoot))
        {
            try { priorSession = StoryPriorSessionMarkerReader.Read(sessionRoot); }
            catch (FileNotFoundException) { }
        }
        return project.CreateDiagnosticsReport(catalog, retention, priorSession, generatedUtc);
    }

    private async void Diagnostics_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project is null) return;
        StoryDiagnosticsTextDocument document;
        var project = _project; var generatedUtc = _diagnosticsClock();
        try
        {
            SetBusy(true, "Creating diagnostics", "Revalidating current read-only evidence. Nothing will be changed.");
            var report = await Task.Run(() => (_createDiagnosticsReport ?? CreateCurrentDiagnosticsReport)(project, generatedUtc));
            document = await Task.Run(() => StoryDiagnosticsTextRenderer.Render(report));
        }
        catch (Exception error)
        {
            ShowError("Could not create diagnostics", error,
                "The source, current workspace, recovery evidence and prior-session marker were not changed.");
            return;
        }
        finally { SetBusy(false); }
        var dialog = _createDiagnosticsDialog(document); if (IsVisible) dialog.Owner = this;
        _showDiagnosticsDialog(dialog);
    }
}
