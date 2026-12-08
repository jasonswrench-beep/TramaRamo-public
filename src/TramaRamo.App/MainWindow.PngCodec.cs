using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using TramaRamo.Core;

namespace TramaRamo.App;

/// <summary>
/// The one place the editor encodes and decodes PNG pixels. PNG file import, JPEG normalization, crop, rotate and flip all
/// go through these two methods, so every path applies the same 1 MiB byte limit, 16 million pixel limit, container and
/// scanline validation, and single-frame decode.
/// </summary>
public partial class MainWindow
{
    internal const int MaxPictureBytes = 1048576, MaxPicturePixels = 16000000, MaxDecoderMessage = 240;

    /// <summary>
    /// Turns a Windows imaging (WIC/COM) or file-format failure into one short line for the error banner. The editor's own
    /// validation messages are already short and specific, so every other exception is returned unchanged.
    /// </summary>
    private static Exception DescribeImageFailure(Exception error)
    {
        if (error is not (System.Runtime.InteropServices.ExternalException or FileFormatException)) return error;
        var line = string.Join(" ", error.Message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (line.Length > MaxDecoderMessage) line = line[..(MaxDecoderMessage - 1)] + "…";
        return new InvalidDataException("Windows could not decode this image: " + (line.Length == 0 ? error.GetType().Name : line), error);
    }

    /// <summary>
    /// Security review T-M2: the built-in WIC decoder for one sniffed raster kind, reading only the header until a frame is
    /// copied, so the caller can refuse a picture by its pixel size first. Kept here with the other PNG codec use.
    /// </summary>
    private static BitmapDecoder CreatePreviewDecoder(PreviewImageKind kind, Stream stream) => kind switch
    {
        PreviewImageKind.Png => new PngBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None),
        PreviewImageKind.Jpeg => new JpegBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None),
        PreviewImageKind.Gif => new GifBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None),
        PreviewImageKind.Bmp => new BmpBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.None),
        _ => throw new NotSupportedException("This picture format is not previewed.")
    };

    /// <summary>Validates and fully decodes one static PNG. <paramref name="pixelLimitMessage"/> names the caller's limit.</summary>
    private static (StoryImageResourceBundle Bundle, BitmapSource Frame) DecodeBoundedPng(byte[]? bytes, string pixelLimitMessage)
    {
        if (bytes == null || bytes.Length is < 1 or > MaxPictureBytes) throw new NotSupportedException("Choose a PNG no larger than 1 MiB.");
        var bundle = StoryImageResourceBundle.FromPng(bytes);
        if (bundle.TotalPixels > MaxPicturePixels) throw new NotSupportedException(pixelLimitMessage);
        ValidatePngScanlines(bytes);
        using var input = new MemoryStream(bytes, false);
        var decoder = new PngBitmapDecoder(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count != 1 || decoder.Frames[0].PixelWidth < 1 || decoder.Frames[0].PixelHeight < 1)
            throw new InvalidDataException("The PNG has no supported static image.");
        var frame = decoder.Frames[0];
        // Copy every row once so a decoder failure surfaces here, not later inside a transform or crop.
        var stride = checked((frame.PixelWidth * frame.Format.BitsPerPixel + 7) / 8);
        if (stride < 1) throw new InvalidDataException("The PNG pixel format could not be decoded.");
        var row = new byte[stride];
        for (var y = 0; y < frame.PixelHeight; y++)
            frame.CopyPixels(new Int32Rect(0, y, frame.PixelWidth, 1), row, stride, 0);
        return (bundle, frame);
    }

    /// <summary>Encodes pixels as a PNG resource, stopping as soon as the output passes 1 MiB, then validates the result.</summary>
    private static StoryImageResourceBundle EncodePicturePng(BitmapSource bitmap, CancellationToken cancellationToken)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new BoundedPngStream(cancellationToken);
        try { encoder.Save(output); }
        catch (Exception error) when (output.LimitExceeded)
        { throw new NotSupportedException("The transformed image produces a PNG larger than the 1 MiB project-media import limit.", error); }
        var png = output.ToArray();
        var bundle = StoryImageResourceBundle.FromPng(png);
        ValidatePngScanlines(png);
        cancellationToken.ThrowIfCancellationRequested();
        return bundle;
    }

    private sealed class BoundedPngStream : MemoryStream
    {
        private readonly CancellationToken _cancellationToken;
        public BoundedPngStream(CancellationToken cancellationToken) { _cancellationToken = cancellationToken; }
        public bool LimitExceeded { get; private set; }
        private void Check(long end)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (end is < 0 or > MaxPictureBytes)
            { LimitExceeded = true; throw new NotSupportedException("The resulting PNG exceeds the 1 MiB project-media import limit."); }
        }
        public override long Position { get => base.Position; set { Check(value); base.Position = value; } }
        public override void SetLength(long value) { Check(value); base.SetLength(value); }
        public override long Seek(long offset, SeekOrigin origin)
        {
            var start = origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => Position, SeekOrigin.End => Length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) };
            Check(checked(start + offset)); return base.Seek(offset, origin);
        }
        public override void Write(byte[] buffer, int offset, int count) { Check(checked(Position + count)); base.Write(buffer, offset, count); }
        public override void Write(ReadOnlySpan<byte> buffer) { Check(checked(Position + buffer.Length)); base.Write(buffer); }
        public override void WriteByte(byte value) { Check(checked(Position + 1)); base.WriteByte(value); }
    }
}
