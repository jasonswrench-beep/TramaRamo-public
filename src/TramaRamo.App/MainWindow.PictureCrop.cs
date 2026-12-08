using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Func<int, int, (Int32Rect Rectangle, bool FitFrame)?>? _chooseCropRectangle = null; // test seam, set by reflection
    private readonly Button CropPictureButton = new()
    {
        Content = "Crop selected picture…", IsEnabled = false,
        Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 0, 0, 8),
        HorizontalAlignment = HorizontalAlignment.Left
    };
    private readonly Button RotatePictureButton = new() { Content = "Rotate clockwise", IsEnabled = false, Margin = new Thickness(0, 0, 6, 8) };
    private readonly Button FlipPictureButton = new() { Content = "Flip horizontally", IsEnabled = false, Margin = new Thickness(0, 0, 6, 8) };
    private readonly Button FlipPictureVerticallyButton = new() { Content = "Flip vertically", IsEnabled = false, Margin = new Thickness(0, 0, 6, 8) };
    private readonly Button RotatePictureCounterclockwiseButton = new() { Content = "Rotate counterclockwise", IsEnabled = false, Margin = new Thickness(0, 0, 6, 8) };

    private void TransformSelectedPicture(Transform transform, string status)
    {
        var project = _project;
        var picture = _object;
        var reference = picture?.ImagePartName;
        if (_busy || _dragInProgress || _marqueeActive || _selectedObjectIds.Count > 1
            || project == null || picture == null || reference == null || !project.CanTransformPicturePixels(picture)) return;
        try
        {
            if (!ResolveDrafts()) return;
            var current = _object;
            if (!ReferenceEquals(project, _project) || current == null || current.Id != picture.Id
                || current.PartName != picture.PartName || current.LayerId != picture.LayerId
                || current.ImagePartName != reference || _selectedObjectIds.Count > 1) return;
            var changed = new TransformedBitmap(ReadTransformFrame(project.GetMediaBytes(reference)), transform);
            var bundle = EncodePicturePng(changed, CancellationToken.None);
            project.ImportPictureReplacement(current, bundle);
            RefreshProject(current.PartName, current.Id, current.LayerId, -1);
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus(status + " The picture frame is unchanged. Undo restores the previous image.");
        }
        catch (Exception error) { ShowError("Could not transform the picture", DescribeImageFailure(error)); }
    }

    private void CropPicture_Click(object sender, RoutedEventArgs e)
    {
        var project = _project;
        var picture = _object;
        var reference = picture?.ImagePartName;
        if (_busy || _dragInProgress || _marqueeActive || _selectedObjectIds.Count > 1
            || project == null || picture == null || reference == null || !project.CanTransformPicturePixels(picture)) return;
        try
        {
            var frame = ReadTransformFrame(project.GetMediaBytes(reference));
            var selection = _chooseCropRectangle == null
                ? ShowCropDialog(frame.PixelWidth, frame.PixelHeight)
                : _chooseCropRectangle(frame.PixelWidth, frame.PixelHeight);
            if (selection is not { } choice) return;
            var rectangle = choice.Rectangle;
            if (!CropPictureDialog.IsValidCrop(frame.PixelWidth, frame.PixelHeight, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height)
                || (rectangle.Width == frame.PixelWidth && rectangle.Height == frame.PixelHeight)
                || !ResolveDrafts()) return;
            var current = _object;
            if (!ReferenceEquals(project, _project) || current == null || current.Id != picture.Id
                || current.PartName != picture.PartName || current.LayerId != picture.LayerId
                || current.ImagePartName != reference || _selectedObjectIds.Count > 1) return;
            var cropped = new CroppedBitmap(frame, rectangle);
            var bundle = EncodePicturePng(cropped, CancellationToken.None);
            project.RunTransaction(() =>
            {
                project.ImportPictureReplacement(current, bundle);
                if (!choice.FitFrame) return;
                var slide = project.Slides.Single(item => item.PartName == current.PartName);
                var objects = current.LayerId.Length == 0 ? slide.Objects : slide.Layers.Single(layer => layer.Id == current.LayerId).Objects;
                var updated = objects.Single(item => item.Id == current.Id);
                var scale = Math.Min(current.Width / rectangle.Width, current.Height / rectangle.Height);
                project.UpdateBounds(updated, current.X, current.Y, rectangle.Width * scale, rectangle.Height * scale);
            });
            RefreshProject(current.PartName, current.Id, current.LayerId, -1);
            ErrorBanner.Visibility = Visibility.Collapsed;
            SetStatus(choice.FitFrame ? "Cropped the picture and fit its frame. One Undo restores both."
                : "Cropped the picture into a new PNG. Undo restores the previous image.");
        }
        catch (Exception error) { ShowError("Could not crop the picture", DescribeImageFailure(error)); }
        finally { if (IsVisible && CropPictureButton.IsEnabled) CropPictureButton.Focus(); }
    }

    private Func<CropPictureDialog, bool?>? _showCropDialog = null; // test seam, set by reflection

    private (Int32Rect Rectangle, bool FitFrame)? ShowCropDialog(int imageWidth, int imageHeight)
    {
        var dialog = new CropPictureDialog(imageWidth, imageHeight) { Owner = this };
        var accepted = _showCropDialog == null ? dialog.ShowDialog() : _showCropDialog(dialog);
        return accepted == true && dialog.Result is { } rectangle ? (rectangle, dialog.FitFrame.IsChecked == true) : null;
    }
}

/// <summary>Pixel rectangle chooser for cropping a picture. Every field is labelled; invalid input is announced.</summary>
public sealed class CropPictureDialog : Window
{
    public TextBox LeftInput { get; }
    public TextBox TopInput { get; }
    public TextBox WidthInput { get; }
    public TextBox HeightInput { get; }
    public CheckBox FitFrame { get; }
    public LiveTextBlock ValidationText { get; } = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Firebrick, Margin = new Thickness(0, 0, 0, 8) };
    public Button ApplyButton { get; } = new() { Content = "Apply crop", IsDefault = true, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
    public Button CancelButton { get; } = new() { Content = "Cancel", IsCancel = true, Padding = new Thickness(12, 5, 12, 5) };
    public Int32Rect? Result { get; private set; }

    public CropPictureDialog(int imageWidth, int imageHeight)
    {
            var panel = new StackPanel { Margin = new Thickness(20) };
            Title = "Crop picture"; Width = 390; SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Content = panel;
            var dialog = this;
            panel.Children.Add(new TextBlock
            {
                Text = $"Source image: {imageWidth} × {imageHeight} pixels. By default, the cropped image fills the existing frame.",
                TextWrapping = TextWrapping.Wrap
            });
            TextBox Field(string label, int value)
            {
                var inputBox = new TextBox { Text = value.ToString(CultureInfo.InvariantCulture) };
                var caption = new Label { Content = label, Target = inputBox };
                AutomationProperties.SetLabeledBy(inputBox, caption);
                panel.Children.Add(caption);
                panel.Children.Add(inputBox);
                return inputBox;
            }
            var x = LeftInput = Field("_Left (pixels)", 0);
            var y = TopInput = Field("_Top (pixels)", 0);
            var w = WidthInput = Field("_Width (pixels)", imageWidth);
            var h = HeightInput = Field("_Height (pixels)", imageHeight);
            var fitFrame = FitFrame = new CheckBox { Content = "_Fit frame to cropped aspect ratio", Margin = new Thickness(0, 8, 0, 8) };
            AutomationProperties.SetHelpText(fitFrame, "Keep the top-left corner in place and shrink the frame to fit the crop without stretching.");
            panel.Children.Add(fitFrame);
            dialog.Loaded += (_, _) => { Keyboard.Focus(x); x.SelectAll(); };
            var message = ValidationText;
            panel.Children.Add(message);
            var apply = ApplyButton;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(apply); buttons.Children.Add(CancelButton); panel.Children.Add(buttons);
            apply.Click += (_, _) =>
            {
                static bool Read(TextBox box, out int value) => int.TryParse(box.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
                if (!Read(x, out var left) || !Read(y, out var top) || !Read(w, out var width) || !Read(h, out var height)
                    || !IsValidCrop(imageWidth, imageHeight, left, top, width, height))
                {
                    message.Text = $"Enter whole numbers for a rectangle at least 1 pixel wide and high that fits inside the {imageWidth} × {imageHeight} source image.";
                    Keyboard.Focus(x); x.SelectAll();
                    return;
                }
                if (width == imageWidth && height == imageHeight)
                {
                    message.Text = "This rectangle is the whole image, so there is nothing to crop. Make it smaller, or choose Cancel.";
                    Keyboard.Focus(w); w.SelectAll();
                    return;
                }
                Result = new Int32Rect(left, top, width, height);
                try { DialogResult = true; } catch (InvalidOperationException) { Close(); } // shown modelessly (tests)
            };
    }

    internal static bool IsValidCrop(int imageWidth, int imageHeight, int left, int top, int width, int height) =>
        left >= 0 && top >= 0 && width > 0 && height > 0
        && (long)left + width <= imageWidth && (long)top + height <= imageHeight;

}

public partial class MainWindow
{
    private static bool IsValidCrop(int imageWidth, int imageHeight, int left, int top, int width, int height) =>
        CropPictureDialog.IsValidCrop(imageWidth, imageHeight, left, top, width, height);

    private static BitmapSource ReadTransformFrame(byte[]? bytes) =>
        DecodeBoundedPng(bytes, "Picture transforms support up to 16 million pixels.").Frame;
}
