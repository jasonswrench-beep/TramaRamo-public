using System.Buffers.Binary;
using System.Text;

namespace TramaRamo.Core;

// Validates bounded container structure before resource capture/import. This is
// not a bitmap decoder: zlib, scanline filters and pixels still need WPF checks.
internal static class StoryPortablePng
{
    internal static long Validate(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (bytes.Length < 57 || !bytes[..8].SequenceEqual(signature)) throw new InvalidDataException("The resource has no mapped PNG signature.");
        var offset = 8; var chunks = 0; var width = 0u; var height = 0u;
        var depth = 0; var color = -1; var palette = 0; var transparency = false;
        var dataSeen = false; var dataEnded = false; var dataBytes = 0L;
        while (offset < bytes.Length)
        {
            if (++chunks > 4096) throw new NotSupportedException("The PNG exceeds the 4096-chunk limit.");
            if (bytes.Length - offset < 12) throw new InvalidDataException("The PNG chunk is truncated.");
            var length = BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(offset, 4));
            if (length > (uint)(bytes.Length - offset - 12)) throw new InvalidDataException("The PNG chunk exceeds its resource bytes.");
            var size = (int)length; var typeBytes = bytes.Slice(offset + 4, 4);
            foreach (var c in typeBytes) if (!(c is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z')) throw new InvalidDataException("Invalid PNG chunk name.");
            if ((typeBytes[2] & 32) != 0) throw new InvalidDataException("The PNG reserved chunk bit is set.");
            var type = Encoding.ASCII.GetString(typeBytes); var body = bytes.Slice(offset + 8, size);
            if (Crc(bytes.Slice(offset + 4, size + 4)) != BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(offset + 8 + size, 4)))
                throw new InvalidDataException("The PNG chunk checksum does not match its bytes.");
            if (chunks == 1 && type != "IHDR") throw new InvalidDataException("The PNG header must be first.");
            if (type != "IDAT" && dataSeen) dataEnded = true;
            switch (type)
            {
                case "IHDR":
                    if (chunks != 1 || size != 13) throw new InvalidDataException("The PNG header is repeated or incomplete.");
                    width = BinaryPrimitives.ReadUInt32BigEndian(body[..4]); height = BinaryPrimitives.ReadUInt32BigEndian(body.Slice(4, 4));
                    if (width is < 1 or > 16384 || height is < 1 or > 16384 || (long)width * height > 64000000)
                        throw new NotSupportedException("The PNG dimensions exceed the portable resource bounds.");
                    depth = body[8]; color = body[9];
                    var validDepth = color switch { 0 => depth is 1 or 2 or 4 or 8 or 16, 2 or 4 or 6 => depth is 8 or 16, 3 => depth is 1 or 2 or 4 or 8, _ => false };
                    if (!validDepth || body[10] != 0 || body[11] != 0 || body[12] > 1) throw new InvalidDataException("The PNG header uses an invalid sample or encoding mode.");
                    break;
                case "PLTE":
                    if (dataSeen || palette != 0 || transparency || color is 0 or 4 || size is < 3 or > 768 || size % 3 != 0 || color == 3 && size / 3 > (1 << depth))
                        throw new InvalidDataException("The PNG palette is invalid or out of order.");
                    palette = size / 3; break;
                case "tRNS":
                    if (dataSeen || transparency || !(color == 0 && size == 2 || color == 2 && size == 6 || color == 3 && palette > 0 && size > 0 && size <= palette))
                        throw new InvalidDataException("The PNG transparency is invalid or out of order.");
                    transparency = true; break;
                case "IDAT":
                    if (dataEnded || color == 3 && palette == 0) throw new InvalidDataException("The PNG image data is out of order or missing a palette.");
                    dataSeen = true; dataBytes += size; break;
                case "IEND":
                    if (size != 0 || !dataSeen || dataBytes == 0 || offset + 12 != bytes.Length) throw new InvalidDataException("The PNG end record is invalid or image data is missing.");
                    return (long)width * height;
                case "acTL": case "fcTL": case "fdAT":
                    throw new NotSupportedException("Animated PNG resources need a separate frame contract.");
                default:
                    if ((typeBytes[0] & 32) == 0) throw new NotSupportedException("The PNG contains an unsupported critical chunk.");
                    break;
            }
            offset += size + 12;
        }
        throw new InvalidDataException("The PNG end record is missing.");
    }

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;
        foreach (var value in bytes)
        {
            crc ^= value;
            for (var bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xEDB88320u : 0u);
        }
        return ~crc;
    }
}
