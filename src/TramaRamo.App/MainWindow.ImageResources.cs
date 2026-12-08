using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.IO;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private readonly Button AddSelectedMediaPictureButton = new()
    {
        Content = "Place selected image", IsEnabled = false, Padding = new Thickness(10, 6, 10, 6),
        HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10),
        ToolTip = "Place the selected owned PNG as a new picture object without duplicating its media bytes."
    };
    private Func<string?>? _choosePngImportPath = null;
    private readonly Button RestoreOpenedPictureImageButton = new()
    {
        Content = "Restore opened image", IsEnabled = false, Margin = new Thickness(0, 0, 6, 8)
    };
    private readonly Button ReplacePictureMediaButton = new()
    {
        Content = "Replace selected picture", IsEnabled = false,
        Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8),
        HorizontalAlignment = HorizontalAlignment.Left
    };
    private readonly Button ReplacePictureFromFileButton = new()
    {
        Content = "Replace picture from file…", IsEnabled = false,
        Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8),
        HorizontalAlignment = HorizontalAlignment.Left
    };
    private readonly Button ImportAndPlacePictureButton = new()
    {
        Content = "Import and place image…", IsEnabled = false,
        Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8),
        HorizontalAlignment = HorizontalAlignment.Left
    };
    private Func<string, CancellationToken, StoryImageResourceBundle> _readImageImport = ReadImageImport;
    private CancellationTokenSource? _imageImportCancellation;

    private void InitializeMediaPictureCreationControl()
    {
        AutomationProperties.SetName(AddSelectedMediaPictureButton, "Place selected project image on the current slide or layer");
        AutomationProperties.SetHelpText(AddSelectedMediaPictureButton, "Create one independent picture from the selected PNG media already owned by this slide. The media resource is not duplicated.");
        AddSelectedMediaPictureButton.Click += AddSelectedMediaPicture_Click;
        if (ImportCopiedImagesButton.Parent is StackPanel panel)
        {
            ImportCopiedImagesButton.Margin = new Thickness(0, 0, 0, 8);
            panel.Children.Insert(panel.Children.IndexOf(ImportCopiedImagesButton) + 1, AddSelectedMediaPictureButton);
            RegisterName(nameof(AddSelectedMediaPictureButton), AddSelectedMediaPictureButton);
            AutomationProperties.SetHelpText(ImportAndPlacePictureButton,
                "Choose a supported PNG or baseline JPEG and place it on the current slide or layer. One Undo removes the picture and its imported media.");
            ImportAndPlacePictureButton.Click += async (_, _) => await ImportImageFileAsync(placePicture: true);
            panel.Children.Insert(panel.Children.IndexOf(ImportPngFileButton) + 1, ImportAndPlacePictureButton);
            RegisterName(nameof(ImportAndPlacePictureButton), ImportAndPlacePictureButton);
            AutomationProperties.SetHelpText(ReplacePictureMediaButton,
                "Use the selected project PNG in the selected picture while keeping the picture’s position and size.");
            ReplacePictureMediaButton.Click += ReplacePictureMedia_Click;
            panel.Children.Add(ReplacePictureMediaButton);
            RegisterName(nameof(ReplacePictureMediaButton), ReplacePictureMediaButton);
            AutomationProperties.SetHelpText(ReplacePictureFromFileButton,
                "Choose a supported PNG or baseline JPEG for the selected picture. Undo restores the previous image and removes the new import.");
            ReplacePictureFromFileButton.Click += async (_, _) => await ImportImageFileAsync(placePicture: false, replacePicture: true);
            panel.Children.Add(ReplacePictureFromFileButton);
            RegisterName(nameof(ReplacePictureFromFileButton), ReplacePictureFromFileButton);
            var transforms = new WrapPanel();
            transforms.Children.Add(CropPictureButton);
            transforms.Children.Add(RotatePictureButton);
            transforms.Children.Add(FlipPictureButton);
            transforms.Children.Add(FlipPictureVerticallyButton);
            transforms.Children.Add(RotatePictureCounterclockwiseButton);
            transforms.Children.Add(RestoreOpenedPictureImageButton);
            RegisterName(nameof(RestoreOpenedPictureImageButton), RestoreOpenedPictureImageButton);
            AutomationProperties.SetHelpText(RestoreOpenedPictureImageButton,
                "Restore the image stored in this picture when the project was opened. Picture size and position are kept.");
            RestoreOpenedPictureImageButton.Click += RestoreOpenedPictureImage_Click;
            panel.Children.Add(transforms);
            panel.Children.Add(InspectCaptionTracksButton);
            InspectCaptionTracksButton.Click += InspectCaptionTracks_Click;
            if (panel.Parent is Grid mediaGrid)
            {
                var index = mediaGrid.Children.IndexOf(panel);
                mediaGrid.Children.RemoveAt(index);
                var commands = new ScrollViewer
                {
                    Content = panel, MaxHeight = 180,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Focusable = false
                };
                AutomationProperties.SetName(commands, "Project media commands");
                mediaGrid.Children.Insert(index, commands);
            }
            foreach (var (name, button) in new[]
            {
                (nameof(CropPictureButton), CropPictureButton),
                (nameof(RotatePictureButton), RotatePictureButton),
                (nameof(FlipPictureButton), FlipPictureButton),
                (nameof(FlipPictureVerticallyButton), FlipPictureVerticallyButton),
                (nameof(RotatePictureCounterclockwiseButton), RotatePictureCounterclockwiseButton)
            })
            {
                AutomationProperties.SetName(button, (string)button.Content);
                RegisterName(name, button);
            }
            AutomationProperties.SetHelpText(CropPictureButton, "Create a cropped PNG from the selected picture. Undo restores the previous image.");
            CropPictureButton.Click += CropPicture_Click;
            RotatePictureButton.Click += (_, _) => TransformSelectedPicture(new RotateTransform(90), "Rotated the picture clockwise.");
            FlipPictureButton.Click += (_, _) => TransformSelectedPicture(new ScaleTransform(-1, 1), "Flipped the picture horizontally.");
            FlipPictureVerticallyButton.Click += (_, _) => TransformSelectedPicture(new ScaleTransform(1, -1), "Flipped the picture vertically.");
            RotatePictureCounterclockwiseButton.Click += (_, _) => TransformSelectedPicture(new RotateTransform(270), "Rotated the picture counterclockwise.");
        }
    }

    private void RefreshImageResourceControls()
    {
        InspectCaptionTracksButton.IsEnabled = !_busy && _project != null;
        RefreshMediaUseControls();
        if (ImportPngFileButton != null)
            ImportPngFileButton.IsEnabled = !_busy && !_dragInProgress && !_marqueeActive && _project != null && _slide != null;
        if (ImportCopiedImagesButton != null)
            ImportCopiedImagesButton.IsEnabled = !_busy && !_dragInProgress && !_marqueeActive && _project != null && _slide != null && _objectClipboard?.ImageResources != null;
        ImportAndPlacePictureButton.IsEnabled = !_busy && !_dragInProgress && !_marqueeActive
            && _project?.CanCreateObject(_slide, _layerId) == true;
        AddSelectedMediaPictureButton.IsEnabled = !_busy && !_dragInProgress && !_marqueeActive && _project != null && _slide != null
            && MediaList?.SelectedItem is MediaChoice choice && _project.CanCreatePictureFromMedia(_slide, choice.Item, _layerId);
        ReplacePictureMediaButton.IsEnabled = !_busy && !_dragInProgress && !_marqueeActive && _selectedObjectIds.Count <= 1
            && MediaList?.SelectedItem is MediaChoice replacement && _project?.CanReplacePictureMedia(_object, replacement.Item) == true;
        ReplacePictureFromFileButton.IsEnabled = !_busy && !_dragInProgress && !_marqueeActive && _selectedObjectIds.Count <= 1
            && _project?.CanImportPictureReplacement(_object) == true;
        CropPictureButton.IsEnabled = ReplacePictureFromFileButton.IsEnabled && _project?.CanTransformPicturePixels(_object) == true;
        RotatePictureButton.IsEnabled = CropPictureButton.IsEnabled;
        FlipPictureButton.IsEnabled = CropPictureButton.IsEnabled;
        FlipPictureVerticallyButton.IsEnabled = CropPictureButton.IsEnabled;
        RotatePictureCounterclockwiseButton.IsEnabled = CropPictureButton.IsEnabled;
        RestoreOpenedPictureImageButton.IsEnabled = !_busy && !_dragInProgress && !_marqueeActive
            && _selectedObjectIds.Count <= 1 && _project?.CanRestoreOpenedPictureImage(_object) == true;
    }

    /// <summary>Keeps keyboard users near the command they used: the command often disables itself or the workspace was
    /// busy, so focus is placed again once layout and enablement have settled.</summary>
    private void FocusMediaCommandAfterLayout(Control target) =>
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (IsVisible && target.IsEnabled && target.IsVisible) target.Focus();
        });

    private void RestoreOpenedPictureImage_Click(object sender, RoutedEventArgs e)
    {
        var project = _project;
        var picture = _object;
        if (_busy || _dragInProgress || _marqueeActive || _selectedObjectIds.Count > 1
            || project == null || picture == null || !project.CanRestoreOpenedPictureImage(picture) || !ResolveDrafts()) return;
        var current = _object;
        if (!ReferenceEquals(project, _project) || current == null || current.Id != picture.Id
            || current.PartName != picture.PartName || current.LayerId != picture.LayerId
            || current.ImagePartName != picture.ImagePartName || _selectedObjectIds.Count > 1) return;
        try
        {
            project.RestoreOpenedPictureImage(current);
            RefreshProject(current.PartName, current.Id, current.LayerId, -1);
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus("Restored the picture’s opened image. Undo restores the previous binding.");
            FocusMediaCommandAfterLayout(ReplacePictureFromFileButton);
        }
        catch (Exception error) { ShowError("Could not restore the opened image", error); }
    }

    private void ReplacePictureMedia_Click(object sender, RoutedEventArgs e)
    {
        var project = _project;
        var picture = _object;
        if (_busy || _dragInProgress || _marqueeActive || _selectedObjectIds.Count > 1 || project == null || picture == null
            || MediaList.SelectedItem is not MediaChoice choice || !project.CanReplacePictureMedia(picture, choice.Item)
            || !ResolveDrafts()) return;
        if (!ReferenceEquals(project, _project) || _object is not { } current || current.Id != picture.Id
            || current.PartName != picture.PartName || current.LayerId != picture.LayerId || _selectedObjectIds.Count > 1
            || MediaList.SelectedItem is not MediaChoice selected || selected.Item.PartName != choice.Item.PartName) return;
        try
        {
            project.ReplacePictureMedia(current, selected.Item);
            RefreshProject(current.PartName, current.Id, current.LayerId, -1);
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus("Replaced the selected picture’s image. Undo restores the previous image.");
        }
        catch (Exception error) { RefreshProject(); ShowError("Could not replace the picture", error); }
    }

    private async void ImportPngFile_Click(object sender, RoutedEventArgs e) => await ImportPngFileAsync();

    private Task ImportPngFileAsync() => ImportImageFileAsync(placePicture: false);

    private async Task ImportImageFileAsync(bool placePicture, bool replacePicture = false)
    {
        if (_busy || _dragInProgress || _marqueeActive || _project == null || _slide == null) return;
        if (placePicture && !_project.CanCreateObject(_slide, _layerId)) return;
        var replacementTarget = replacePicture ? _object : null;
        if (replacePicture && (_selectedObjectIds.Count > 1 || !_project.CanImportPictureReplacement(replacementTarget))) return;
        var originalImage = replacementTarget?.ImagePartName;
        var project = _project;
        var targetPart = _slide.PartName;
        var targetId = _slide.Id;
        var layer = _layerId;
        bool HasOriginalDestination() => ReferenceEquals(project, _project) && _slide?.PartName == targetPart
            && _slide?.Id == targetId && (!(placePicture || replacePicture) || _layerId == layer)
            && (!replacePicture || (_selectedObjectIds.Count <= 1 && _object?.Id == replacementTarget!.Id
                && _object.PartName == targetPart && _object.LayerId == layer && _object.ImagePartName == originalImage));
        string? path;
        if (_choosePngImportPath != null) path = _choosePngImportPath();
        else
        {
            var picker = new OpenFileDialog { Title = replacePicture ? "Choose a replacement image" : placePicture ? "Import and place an image" : "Import an image into project media", Filter = "Supported images (*.png;*.jpg;*.jpeg;*.jpe;*.jfif)|*.png;*.jpg;*.jpeg;*.jpe;*.jfif|PNG image (*.png)|*.png|Baseline JFIF JPEG (*.jpg;*.jpeg;*.jpe;*.jfif)|*.jpg;*.jpeg;*.jpe;*.jfif", CheckFileExists = true, Multiselect = false };
            path = picker.ShowDialog(this) == true ? picker.FileName : null;
        }
        if (path == null || !HasOriginalDestination() || !ResolveDrafts() || !HasOriginalDestination()) return;
        var slide = _slide!;
        var serial = ++_operationSerial;
        var cancellation = new CancellationTokenSource(); _imageImportCancellation = cancellation;
        var token = cancellation.Token; var reader = _readImageImport;
        var imported = false;
        SetBusy(true, "Importing your image", "Reading and checking the image before adding it to project media. Supported JPEG files are decoded into a new PNG.", canCancel: true);
        try
        {
            var bundle = await Task.Run(() => reader(path, token), token);
            // No project mutation happens until file reading, bounded container
            // validation and actual Windows decoding have all completed.
            if (serial != _operationSerial || cancellation.IsCancellationRequested) return;
            if (!HasOriginalDestination())
                throw new InvalidOperationException("The image destination changed during loading. Nothing was imported.");
            if (replacePicture)
            {
                var current = _object!;
                project.ImportPictureReplacement(current, bundle);
                RefreshProject(current.PartName, current.Id, current.LayerId, -1);
                ErrorBanner.Visibility = Visibility.Collapsed;
                SetStatus("Replaced the picture from the file. One Undo restores its previous image.");
                return;
            }
            if (placePicture)
            {
                var picture = project.ImportAndPlacePicture(bundle, slide, layerId: layer);
                RefreshProject(slide.PartName, picture.Id, layer, -1);
                ErrorBanner.Visibility = Visibility.Collapsed;
                SetStatus("Placed the imported image. One Undo removes the picture and its imported media.");
                return;
            }
            var result = project.ImportImageResources(bundle, slide);
            imported = true;
            RefreshProject();
            MediaList.SelectedItem = MediaList.Items.Cast<MediaChoice>().FirstOrDefault(item => item.Item.PartName == result[0].PartName);
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus(IsJpegImportPath(path)
                ? "Imported the decoded JPEG as a new PNG in project media. The original JPEG is unchanged. Undo removes the complete import."
                : "Imported the PNG into project media. Undo removes the complete import.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception error) { if (serial == _operationSerial) { RefreshProject(); ShowError("Could not import this image", DescribeImageFailure(error)); } }
        finally
        {
            if (serial == _operationSerial)
            {
                _imageImportCancellation = null; SetBusy(false);
                if (IsVisible)
                {
                    if (replacePicture) { ReplacePictureFromFileButton.Focus(); FocusMediaCommandAfterLayout(ReplacePictureFromFileButton); }
                    else if (placePicture) ImportAndPlacePictureButton.Focus();
                    else if (imported) MediaList.Focus();
                    else ImportPngFileButton.Focus();
                }
            }
            cancellation.Dispose();
        }
    }

    private static StoryImageResourceBundle ReadPngImport(string path)
    {
        if (!Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("Choose a PNG image file.");
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 1 or > MaxPictureBytes) throw new NotSupportedException("Choose a PNG file no larger than 1 MiB.");
        var bytes = new byte[(int)input.Length]; input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new IOException("The image changed while it was being read. Try importing it again.");
        return DecodeBoundedPng(bytes, "PNG file import currently supports images up to 16 million pixels.").Bundle;
    }

    private void RefreshProjectMedia()
    {
        if (_project == null || MediaList == null) return;
        var selected = (MediaList.SelectedItem as MediaChoice)?.Item.PartName;
        var items = _project.Media.Select(item => new MediaChoice(item)).ToArray();
        MediaList.ItemsSource = items;
        MediaList.SelectedItem = items.FirstOrDefault(item => item.Item.PartName == selected);
        MediaSummary.Text = $"{items.Length:N0} embedded assets | {FormatBytes(items.Sum(item => item.Item.Size))}";
        RefreshMediaUsage();
    }

    private void ImportCopiedImages_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _project == null || _slide == null || !ResolveDrafts()) return;
        try
        {
            var json = _readObjectClipboard();
            if (json == null) { _objectClipboard = null; _objectClipboardJson = null; RefreshImageResourceControls(); SetStatus("Copy supported images in TramaRamo before importing them into project media."); return; }
            var data = _project.ReadObjectClipboard(json);
            RememberObjectClipboard(data, json);
            if (data.ImageResources == null) { SetStatus("These copied objects have no supported images to import."); return; }
            var result = _project.ImportImageResources(data.ImageResources, _slide);
            RefreshProject();
            MediaList.SelectedItem = MediaList.Items.Cast<MediaChoice>().FirstOrDefault(item => item.Item.PartName == result[0].PartName);
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus($"Imported {Counted.Of(result.Count, "image", "images")} into project media. Undo removes the complete import.");
        }
        catch (Exception error) { RefreshProject(); ShowError("Could not import copied images", error); }
    }

    private void AddSelectedMediaPicture_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _dragInProgress || _marqueeActive || _project == null || _slide == null
            || MediaList.SelectedItem is not MediaChoice choice
            || !_project.CanCreatePictureFromMedia(_slide, choice.Item, _layerId)) return;
        var project = _project;
        var targetPart = _slide.PartName;
        var targetLayer = _layerId;
        if (!ResolveDrafts()) return;
        if (!ReferenceEquals(project, _project) || _slide?.PartName != targetPart || _layerId != targetLayer
            || MediaList.SelectedItem is not MediaChoice current || current.Item.PartName != choice.Item.PartName)
        {
            SetStatus("The picture placement target changed. Select the image again.");
            return;
        }
        try
        {
            var picture = project.CreatePictureFromMedia(_slide, current.Item, layerId: targetLayer);
            RefreshProject(targetPart, picture.Id, targetLayer, -1);
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus("Placed the selected PNG as a new picture. The media bytes were reused; Undo removes only the picture.");
        }
        catch (Exception error) { RefreshProject(); ShowError("Could not place this image", error); }
    }
}
