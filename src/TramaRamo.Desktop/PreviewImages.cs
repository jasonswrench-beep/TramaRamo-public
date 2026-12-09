using System.Buffers.Binary;
using Avalonia.Media.Imaging;

namespace TramaRamo.Desktop;

internal enum PreviewImageKind { Unknown, Png, Jpeg, Gif, Bmp, Metafile }

/// <summary>One course picture prepared for the stage: a bitmap, or the reason a placeholder shows instead.</summary>
internal sealed record PreviewImage(Bitmap? Bitmap, string Placeholder)
{
    public const string Unavailable = "Image unavailable";
    public const string VectorNotShown = "Vector picture (EMF/WMF) not shown in this preview";
    public const string OverBudget = "Image not shown: picture memory limit reached";
    public long Bytes => Bitmap is null ? 0 : (long)Bitmap.PixelSize.Width * Bitmap.PixelSize.Height * 4;
}

// The stage's picture rules, the same as the WPF stage's (security review T-M2 and N1): a picture is decoded only when
// its signature names a built-in raster format, its file extension is a picture extension of the same family, and its
// header shows at most 16 megapixels. It is decoded at most 4096 pixels on a side. Metafiles (.emf/.wmf) have no
// cross-platform decoder, so they always show a placeholder here; the WPF stage draws them through GDI+.
internal static class PreviewImages
{
    internal const long MaxPreviewPixels = 16L * 1024 * 1024;
    internal const int MaxPreviewEdge = 4096;

    internal static PreviewImageKind Sniff(ReadOnlySpan<byte> bytes)
    {
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return PreviewImageKind.Png;
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return PreviewImageKind.Jpeg;
        if (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8)) return PreviewImageKind.Gif;
        if (bytes.Length >= 26 && bytes.StartsWith("BM"u8)) return PreviewImageKind.Bmp;
        if (bytes.Length >= 44 && bytes.StartsWith((ReadOnlySpan<byte>)[0x01, 0x00, 0x00, 0x00]) && bytes[40..44].SequenceEqual(" EMF"u8)) return PreviewImageKind.Metafile;
        if (bytes.StartsWith((ReadOnlySpan<byte>)[0xD7, 0xCD, 0xC6, 0x9A])
            || (bytes.Length >= 18 && (bytes.StartsWith((ReadOnlySpan<byte>)[0x01, 0x00, 0x09, 0x00]) || bytes.StartsWith((ReadOnlySpan<byte>)[0x02, 0x00, 0x09, 0x00]))))
            return PreviewImageKind.Metafile;
        return PreviewImageKind.Unknown;
    }

    internal static PreviewImageKind ExpectedKind(string? partName) => Path.GetExtension(partName ?? "").ToLowerInvariant() switch
    {
        ".png" => PreviewImageKind.Png, ".jpg" or ".jpeg" => PreviewImageKind.Jpeg, ".gif" => PreviewImageKind.Gif, ".bmp" => PreviewImageKind.Bmp,
        ".emf" or ".wmf" => PreviewImageKind.Metafile, _ => PreviewImageKind.Unknown
    };

    /// <summary>The pixel size a raster picture's header declares, or null if the header is missing or malformed.</summary>
    internal static (long Width, long Height)? HeaderSize(ReadOnlySpan<byte> bytes, PreviewImageKind kind)
    {
        (long, long)? Valid(long width, long height) => width > 0 && height > 0 ? (width, height) : null;
        switch (kind)
        {
            case PreviewImageKind.Png:
                // The IHDR chunk must come first: length 13, then the width and height.
                if (bytes.Length < 24 || !bytes[12..16].SequenceEqual("IHDR"u8)) return null;
                return Valid(BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]), BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]));
            case PreviewImageKind.Gif:
                if (bytes.Length < 10) return null;
                return Valid(BinaryPrimitives.ReadUInt16LittleEndian(bytes[6..]), BinaryPrimitives.ReadUInt16LittleEndian(bytes[8..]));
            case PreviewImageKind.Bmp:
                var header = BinaryPrimitives.ReadUInt32LittleEndian(bytes[14..]);
                if (header == 12) return Valid(BinaryPrimitives.ReadUInt16LittleEndian(bytes[18..]), BinaryPrimitives.ReadUInt16LittleEndian(bytes[20..]));
                if (header < 40) return null;
                // A negative height marks a top-down bitmap.
                return Valid(BinaryPrimitives.ReadInt32LittleEndian(bytes[18..]), Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(bytes[22..])));
            case PreviewImageKind.Jpeg:
                var offset = 2;
                while (offset + 4 <= bytes.Length)
                {
                    if (bytes[offset] != 0xFF) return null;
                    var marker = bytes[offset + 1];
                    if (marker == 0xFF) { offset++; continue; }
                    if (marker is 0xD8 or 0x01 || marker is >= 0xD0 and <= 0xD7) { offset += 2; continue; }
                    if (marker is 0xD9 or 0xDA) return null; // End of image or start of scan before any frame header.
                    var length = BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 2)..]);
                    if (length < 2) return null;
                    // Start-of-frame markers C0-CF, except C4 (Huffman tables), C8 (reserved) and CC (arithmetic conditioning).
                    if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
                    {
                        if (offset + 9 > bytes.Length) return null;
                        return Valid(BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(bytes[(offset + 5)..]));
                    }
                    offset += 2 + length;
                }
                return null;
            default: return null;
        }
    }

    /// <summary>Decodes one course picture for the stage, or returns the placeholder text to show instead.</summary>
    internal static PreviewImage Decode(byte[]? bytes, string? partName)
    {
        if (bytes is null || bytes.Length == 0) return new(null, PreviewImage.Unavailable);
        try
        {
            var kind = Sniff(bytes);
            // Storyline often stores a PNG under a .jpg name and the reverse, so any raster name admits any raster
            // signature; a metafile needs a metafile name and signature.
            var expected = ExpectedKind(partName);
            if (kind == PreviewImageKind.Unknown || expected == PreviewImageKind.Unknown
                || (expected == PreviewImageKind.Metafile) != (kind == PreviewImageKind.Metafile)) return new(null, PreviewImage.Unavailable);
            if (kind == PreviewImageKind.Metafile) return new(null, PreviewImage.VectorNotShown);
            if (HeaderSize(bytes, kind) is not var (width, height) || width * height > MaxPreviewPixels) return new(null, PreviewImage.Unavailable);
            using var stream = new MemoryStream(bytes, writable: false);
            var bitmap = Math.Max(width, height) <= MaxPreviewEdge ? new Bitmap(stream)
                : width >= height ? Bitmap.DecodeToWidth(stream, MaxPreviewEdge) : Bitmap.DecodeToHeight(stream, MaxPreviewEdge);
            return new(bitmap, PreviewImage.Unavailable);
        }
        catch (Exception) { return new(null, PreviewImage.Unavailable); }
    }
}
