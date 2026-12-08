using System.Windows;
using System.Windows.Controls;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private readonly Button InspectCaptionTracksButton = new()
    {
        Content = "Inspect caption tracks…", IsEnabled = false, Margin = new Thickness(0, 4, 0, 8)
    };

    /// <summary>Routed-fixture seam: tests replace only how the real dialog is shown. Production shows it modally.</summary>
    private Func<CaptionTracksDialog, bool?> _showCaptionTracksDialog = dialog => dialog.ShowDialog();

    private bool _captionTracksDialogOpen;

    private void InspectCaptionTracks_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _captionTracksDialogOpen || _project is not { } project) return;
        _captionTracksDialogOpen = true;
        try
        {
            var dialog = new CaptionTracksDialog(project.GetCaptionCueTrackInventory()) { Owner = this };
            _showCaptionTracksDialog(dialog);
        }
        catch (Exception error) { ShowError("Could not inspect caption tracks", error); }
        finally
        {
            _captionTracksDialogOpen = false;
            if (IsVisible && InspectCaptionTracksButton.IsEnabled) InspectCaptionTracksButton.Focus();
        }
    }

}
