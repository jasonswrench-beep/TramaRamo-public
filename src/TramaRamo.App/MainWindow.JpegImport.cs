using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private static bool IsJpegImportPath(string path) => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".jpe" or ".jfif";

    private static StoryImageResourceBundle ReadImageImport(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var bundle = IsJpegImportPath(path) ? ReadJpegImport(path, cancellationToken) : ReadPngImport(path);
        cancellationToken.ThrowIfCancellationRequested(); return bundle;
    }

    private static StoryImageResourceBundle ReadJpegImport(string path, CancellationToken cancellationToken)
    {
        if (!IsJpegImportPath(path)) throw new ArgumentException("Choose a JPEG image file.");
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length is < 4 or > StoryJpegImportSnapshot.MaxBytes) throw new NotSupportedException("Choose a JPEG file no larger than 1 MiB.");
        var bytes = new byte[(int)input.Length]; input.ReadExactly(bytes);
        if (input.ReadByte() != -1) throw new IOException("The JPEG changed while being read. Try importing it again.");
        var snapshot = StoryJpegImportSnapshot.FromBytes(bytes, cancellationToken);
        using var encoded = new MemoryStream(snapshot.CopyBytes(), false);
        var decoder = new JpegBitmapDecoder(encoded, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count != 1 || decoder.Frames[0].PixelWidth != snapshot.Width || decoder.Frames[0].PixelHeight != snapshot.Height)
            throw new InvalidDataException("JPEG decoder dimensions disagree with the validated baseline frame.");
        var converted = new FormatConvertedBitmap(decoder.Frames[0], PixelFormats.Bgra32, null, 0);
        var stride = checked(snapshot.Width * 4); var pixels = new byte[checked(stride * snapshot.Height)];
        converted.CopyPixels(pixels, stride, 0);
        cancellationToken.ThrowIfCancellationRequested();
        for (var i = 3; i < pixels.Length; i += 4)
            if (pixels[i] != 255) throw new InvalidDataException("The opaque JPEG unexpectedly decoded with transparency.");
        // A fresh raw bitmap carries no JPEG metadata, profile, source path or
        // thumbnail. Pixels retain their dimensions; physical DPI is explicit.
        var normalized = BitmapSource.Create(snapshot.Width, snapshot.Height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        normalized.Freeze();
        return EncodePicturePng(normalized, cancellationToken);
    }
}
