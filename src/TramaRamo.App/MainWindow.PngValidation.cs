using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;

namespace TramaRamo.App;

public partial class MainWindow
{
    // WIC can return pixels for a PNG whose IDAT is not a valid zlib stream.
    // Validate the bounded decompressed scanline structure before asking WIC
    // to interpret pixels. Container CRCs/dimensions were checked by Core.
    private static void ValidatePngScanlines(byte[] bytes)
    {
        var width = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4));
        var height = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4));
        var channels = bytes[25] switch { 0 or 3 => 1, 2 => 3, 4 => 2, 6 => 4, _ => throw new InvalidDataException("Invalid PNG color mode.") };
        var bits = channels * bytes[24];
        using var compressed = new MemoryStream();
        for (var offset = 8; offset < bytes.Length;)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset, 4));
            if (bytes.AsSpan(offset + 4, 4).SequenceEqual("IDAT"u8)) compressed.Write(bytes, offset + 8, length);
            offset += length + 12;
        }
        var data = compressed.ToArray();
        if (data.Length < 6 || (data[0] & 15) != 8 || data[0] >> 4 > 7 || ((data[0] << 8) + data[1]) % 31 != 0 || (data[1] & 32) != 0)
            throw new InvalidDataException("The PNG compressed data header is invalid.");
        compressed.Position = 0;
        using var decoded = new ZLibStream(compressed, CompressionMode.Decompress);
        var row = new byte[checked((width * bits + 7) / 8)];
        uint a = 1, b = 0;
        void Sum(byte value) { a = (a + value) % 65521; b = (b + a) % 65521; }
        void Pass(int startX, int startY, int stepX, int stepY)
        {
            var columns = width <= startX ? 0 : (width - startX + stepX - 1) / stepX;
            var rows = height <= startY ? 0 : (height - startY + stepY - 1) / stepY;
            if (columns == 0 || rows == 0) return;
            var count = checked((columns * bits + 7) / 8);
            for (var y = 0; y < rows; y++)
            {
                var filter = decoded.ReadByte();
                if (filter is < 0 or > 4) throw new InvalidDataException("The PNG scanline filter is missing or invalid.");
                Sum((byte)filter);
                try { decoded.ReadExactly(row.AsSpan(0, count)); }
                catch (EndOfStreamException error) { throw new InvalidDataException("The PNG scanline data is truncated.", error); }
                for (var x = 0; x < count; x++) Sum(row[x]);
            }
        }
        if (bytes[28] == 0) Pass(0, 0, 1, 1);
        else
        {
            Pass(0, 0, 8, 8); Pass(4, 0, 8, 8); Pass(0, 4, 4, 8);
            Pass(2, 0, 4, 4); Pass(0, 2, 2, 4); Pass(1, 0, 2, 2); Pass(0, 1, 1, 2);
        }
        if (decoded.ReadByte() != -1 || (b << 16 | a) != BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(data.Length - 4)))
            throw new InvalidDataException("The PNG decompressed length or checksum is invalid.");
    }
}
