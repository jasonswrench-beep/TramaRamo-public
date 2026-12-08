using System.IO;
using System.Windows;
using Microsoft.Win32;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<string?> _pickLegacySource = PickLegacySource;
    private Func<StoryLegacyOleInventory, string?> _pickLegacyDestination = PickLegacyDestination;
    private Func<string, StoryLegacyOleInventory> _inspectLegacySource = StoryLegacyOleReader.Inspect;
    private Func<StoryLegacyOleInventory, string, StoryLegacyOleWorkingCopyResult> _writeLegacyWorkingCopy =
        (inventory, destination) => StoryLegacyOleReader.WriteWorkingCopy(
            StoryLegacyOleReader.PlanWorkingCopy(inventory, destination));
    private Action<string, string, MessageBoxImage> _showLegacyCopyMessage =
        (title, message, image) => MessageBox.Show(message, title, MessageBoxButton.OK, image);

    private static string? PickLegacySource()
    {
        var picker = new OpenFileDialog
        {
            Title = "Choose one legacy binary Storyline project",
            Filter = "Legacy Storyline project (*.story)|*.story",
            CheckFileExists = true,
            Multiselect = false
        };
        return picker.ShowDialog() == true ? picker.FileName : null;
    }

    private static string? PickLegacyDestination(StoryLegacyOleInventory inventory)
    {
        var baseName = Path.GetFileNameWithoutExtension(inventory.SourcePath);
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "Legacy project";
        var picker = new SaveFileDialog
        {
            Title = "Save a byte-identical legacy working copy",
            Filter = "Storyline project (*.story)|*.story",
            DefaultExt = ".story",
            AddExtension = true,
            OverwritePrompt = false,
            FileName = baseName + " - legacy working copy.story",
            InitialDirectory = Path.GetDirectoryName(inventory.SourcePath)
        };
        return picker.ShowDialog() == true ? picker.FileName : null;
    }

    private async void LegacyCopy_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var source = _pickLegacySource();
        if (string.IsNullOrWhiteSpace(source)) return;
        StoryLegacyOleInventory inventory;
        try
        {
            SetBusy(true, "Inspecting legacy project",
                "Validating the binary container and opaque stream evidence. The source will not be changed.");
            inventory = await Task.Run(() => _inspectLegacySource(source));
        }
        catch (Exception error)
        {
            ShowError("Could not inspect the legacy project", error,
                "The selected source was not changed and no working copy was created.");
            return;
        }
        finally { SetBusy(false); }

        var destination = _pickLegacyDestination(inventory);
        if (string.IsNullOrWhiteSpace(destination)) return;
        try
        {
            SetBusy(true, "Creating legacy working copy",
                "Copying and verifying every byte at a new destination. This does not convert or open the project.");
            var result = await Task.Run(() => _writeLegacyWorkingCopy(inventory, destination));
            SetStatus("Legacy byte-identical working copy created: " + result.DestinationPath);
            _showLegacyCopyMessage("Legacy working copy created",
                $"A verified byte-identical working copy was created at:\n\n{result.DestinationPath}\n\n"
                + $"Bytes: {result.Size:N0}\nSHA-256: {result.Sha256}\n\n"
                + "The original was not changed. This copy was not converted or opened automatically.",
                MessageBoxImage.Information);
        }
        catch (Exception error)
        {
            ShowError("Could not create the legacy working copy", error,
                "The original was not changed. Choose a new destination and try again.");
        }
        finally { SetBusy(false); }
    }
}
