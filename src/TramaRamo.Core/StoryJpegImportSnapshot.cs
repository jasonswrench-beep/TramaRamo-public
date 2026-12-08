using System.Buffers.Binary;
using System.Security.Cryptography;

namespace TramaRamo.Core;

/// <summary>An immutable bounded baseline-JFIF input for explicit decode-and-import as PNG.</summary>
public sealed class StoryJpegImportSnapshot
{
    public const int MaxBytes = 1024 * 1024;
    private readonly byte[] _bytes;
    public int Width { get; }
    public int Height { get; }
    public int Components { get; }
    public int ByteLength => _bytes.Length;
    public string Sha256 { get; }
    public byte[] CopyBytes() => (byte[])_bytes.Clone();

    private StoryJpegImportSnapshot(byte[] bytes, int width, int height, int components)
    { _bytes = bytes; Width = width; Height = height; Components = components; Sha256 = Convert.ToHexString(SHA256.HashData(bytes)); }

    public static StoryJpegImportSnapshot FromBytes(byte[] bytes) => FromBytes(bytes, CancellationToken.None);

    public static StoryJpegImportSnapshot FromBytes(byte[] bytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length is < 4 or > MaxBytes) throw new NotSupportedException("Choose a JPEG input no larger than 1 MiB.");
        cancellationToken.ThrowIfCancellationRequested();
        var snapshot = (byte[])bytes.Clone();
        var (width, height, components) = Validate(snapshot, cancellationToken);
        return new(snapshot, width, height, components);
    }

    private sealed record Component(byte Id, int Horizontal, int Vertical, int Quantization);
    private sealed class Huffman
    {
        public readonly int[] Minimum = new int[17], Maximum = new int[17], Start = new int[17];
        public readonly byte[] Symbols;
        public Huffman(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> symbols)
        {
            Symbols = symbols.ToArray(); var code = 0; var position = 0;
            for (var length = 1; length <= 16; length++)
            {
                var count = counts[length - 1];
                if (code + count >= 1 << length) throw new InvalidDataException("JPEG Huffman codes are oversubscribed or use the reserved all-ones code.");
                Minimum[length] = code; Maximum[length] = code + count - 1; Start[length] = position;
                position += count; code = (code + count) << 1;
            }
        }
        public int Read(ref EntropyReader input)
        {
            var code = 0;
            for (var length = 1; length <= 16; length++)
            {
                code = (code << 1) | input.Bit();
                if (code >= Minimum[length] && code <= Maximum[length]) return Symbols[Start[length] + code - Minimum[length]];
            }
            throw new InvalidDataException("JPEG entropy uses an undefined Huffman code.");
        }
    }
    private ref struct EntropyReader
    {
        private readonly ReadOnlySpan<byte> _bytes;
        private int _position, _bits, _value;
        public EntropyReader(ReadOnlySpan<byte> bytes) { _bytes = bytes; _position = _bits = _value = 0; }
        public int Bit()
        {
            if (_bits == 0)
            {
                if (_position >= _bytes.Length) throw new InvalidDataException("JPEG entropy is truncated.");
                _value = _bytes[_position++];
                if (_value == 255 && (_position >= _bytes.Length || _bytes[_position++] != 0))
                    throw new InvalidDataException("JPEG entropy ended early or contains an unsupported marker.");
                _bits = 8;
            }
            return (_value >> --_bits) & 1;
        }
        public void Skip(int count) { for (var i = 0; i < count; i++) _ = Bit(); }
        public int Magnitude(int count)
        {
            var value = 0; for (var i = 0; i < count; i++) value = (value << 1) | Bit();
            return count > 0 && value < 1 << (count - 1) ? value - ((1 << count) - 1) : value;
        }
        public void Finish()
        {
            if ((_value & ((1 << _bits) - 1)) != (1 << _bits) - 1
                || !_bytes[_position..].SequenceEqual(new byte[] { 255, 217 }))
                throw new InvalidDataException("JPEG padding, end marker or trailing bytes are invalid.");
        }
    }

    private static (int Width, int Height, int Components) Validate(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        if (bytes[0] != 255 || bytes[1] != 216) throw new InvalidDataException("The input has no JPEG start marker.");
        var position = 2; var segments = 0; var jfif = false; var width = 0; var height = 0;
        Component[]? components = null;
        var quantization = new HashSet<int>(); var huffman = new Dictionary<int, Huffman>();
        while (position < bytes.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++segments > 256) throw new NotSupportedException("JPEG import supports at most 256 header segments.");
            if (bytes.Length - position < 4 || bytes[position++] != 255) throw new InvalidDataException("A JPEG header segment is missing or truncated.");
            var marker = bytes[position++];
            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes.Slice(position, 2));
            if (length < 2 || length > bytes.Length - position) throw new InvalidDataException("A JPEG segment exceeds its input.");
            var body = bytes.Slice(position + 2, length - 2); position += length;
            if (segments == 1 && marker != 224) throw new NotSupportedException("JPEG import currently requires a JFIF header immediately after the start marker.");
            switch (marker)
            {
                case 254:
                    // Opaque bounded comments have no pixel semantics. The
                    // explicit decode-to-raw-bitmap path drops this metadata.
                    break;
                case 224:
                    if (jfif || segments != 1 || body.Length < 14 || !body[..5].SequenceEqual("JFIF\0"u8)
                        || body[5] != 1 || body[6] is < 1 or > 2 || body[7] > 2
                        || BinaryPrimitives.ReadUInt16BigEndian(body.Slice(8, 2)) == 0
                        || !body.Slice(8, 2).SequenceEqual(body.Slice(10, 2))
                        || (body[12] == 0) != (body[13] == 0)
                        || body.Length != 14 + 3 * body[12] * body[13])
                        throw new NotSupportedException("Use baseline JFIF 1.01/1.02 with square pixels and no JFIF extensions.");
                    jfif = true; break;
                case 219:
                    if (body.Length == 0) throw new InvalidDataException("JPEG quantization segment is empty.");
                    for (var i = 0; i < body.Length;)
                    {
                        var id = body[i++];
                        if (id > 3 || !quantization.Add(id) || body.Length - i < 64)
                            throw new InvalidDataException("JPEG quantization tables are repeated, missing or outside the 8-bit subset.");
                        for (var n = 0; n < 64; n++) if (body[i++] == 0) throw new InvalidDataException("JPEG quantization values must be nonzero.");
                    }
                    break;
                case 192:
                    if (components != null || body.Length < 6 || body[0] != 8 || body[5] is not (1 or 3) || body.Length != 6 + 3 * body[5])
                        throw new NotSupportedException("JPEG import supports one 8-bit grayscale or YCbCr baseline frame.");
                    height = BinaryPrimitives.ReadUInt16BigEndian(body.Slice(1, 2)); width = BinaryPrimitives.ReadUInt16BigEndian(body.Slice(3, 2));
                    if (width is < 1 or > 16384 || height is < 1 or > 16384 || (long)width * height > 16000000)
                        throw new NotSupportedException("JPEG import supports up to 16 million pixels within 16,384 pixels per side.");
                    components = new Component[body[5]];
                    for (var i = 0; i < components.Length; i++)
                    {
                        var offset = 6 + 3 * i; var h = body[offset + 1] >> 4; var v = body[offset + 1] & 15;
                        if (body[offset] != i + 1 || body[offset + 2] > 3 || h is < 1 or > 2 || v is < 1 or > 2
                            || (i > 0 || components.Length == 1) && (h != 1 || v != 1) || i == 0 && h == 1 && v == 2)
                            throw new NotSupportedException("JPEG import supports grayscale, 4:4:4, 4:2:2 or 4:2:0 JFIF sampling.");
                        components[i] = new(body[offset], h, v, body[offset + 2]);
                    }
                    break;
                case 196:
                    if (body.Length == 0) throw new InvalidDataException("JPEG Huffman segment is empty.");
                    for (var i = 0; i < body.Length;)
                    {
                        if (body.Length - i < 17) throw new InvalidDataException("JPEG Huffman header is truncated.");
                        var id = body[i++];
                        if (id is not (0 or 1 or 16 or 17) || huffman.ContainsKey(id)) throw new NotSupportedException("JPEG Huffman table identity is repeated or unmapped.");
                        var counts = body.Slice(i, 16); i += 16; var total = 0;
                        foreach (var count in counts) total += count;
                        if (total is < 1 or > 256 || body.Length - i < total) throw new InvalidDataException("JPEG Huffman symbols are truncated or empty.");
                        var symbols = body.Slice(i, total); var unique = new HashSet<byte>();
                        foreach (var symbol in symbols)
                            if (!unique.Add(symbol) || id < 16 && symbol > 11
                                || id >= 16 && ((symbol & 15) > 10 || (symbol & 15) == 0 && symbol is not (0 or 240)))
                                throw new InvalidDataException("JPEG Huffman symbols exceed baseline coefficient bounds.");
                        huffman.Add(id, new Huffman(counts, symbols)); i += total;
                    }
                    break;
                case 218:
                    if (!jfif || components == null || body.Length != 4 + 2 * components.Length || body[0] != components.Length
                        || body[^3] != 0 || body[^2] != 63 || body[^1] != 0)
                        throw new NotSupportedException("JPEG import requires one complete baseline scan without restart intervals.");
                    var tables = new (Huffman Dc, Huffman Ac)[components.Length];
                    for (var i = 0; i < components.Length; i++)
                    {
                        var selector = body[2 + 2 * i];
                        if (body[1 + 2 * i] != components[i].Id || !quantization.Contains(components[i].Quantization)
                            || !huffman.TryGetValue(selector >> 4, out var dc) || !huffman.TryGetValue(16 + (selector & 15), out var ac))
                            throw new InvalidDataException("JPEG scan references missing tables or ambiguous components.");
                        tables[i] = (dc, ac);
                    }
                    var input = new EntropyReader(bytes[position..]);
                    var predictors = new int[components.Length];
                    var columns = (width + components[0].Horizontal * 8 - 1) / (components[0].Horizontal * 8);
                    var rows = (height + components[0].Vertical * 8 - 1) / (components[0].Vertical * 8);
                    for (var mcu = 0; mcu < columns * rows; mcu++)
                    {
                        if ((mcu & 1023) == 0) cancellationToken.ThrowIfCancellationRequested();
                        for (var component = 0; component < components.Length; component++)
                            for (var block = 0; block < components[component].Horizontal * components[component].Vertical; block++)
                            {
                                var dcSize = tables[component].Dc.Read(ref input);
                                var predictor = predictors[component] + input.Magnitude(dcSize);
                                if (predictor is < -2048 or > 2047)
                                    throw new NotSupportedException("The JPEG DC predictor exceeds the admitted bounded coefficient range.");
                                predictors[component] = predictor;
                                var coefficient = 1;
                                while (coefficient < 64)
                                {
                                    var symbol = tables[component].Ac.Read(ref input); var size = symbol & 15;
                                    if (symbol == 0) break;
                                    if (symbol == 240) coefficient += 16;
                                    else { coefficient += symbol >> 4; if (coefficient >= 64) throw new InvalidDataException("JPEG AC run exceeds its block."); input.Skip(size); coefficient++; }
                                    if (coefficient > 64) throw new InvalidDataException("JPEG zero run exceeds its block.");
                                }
                            }
                    }
                    cancellationToken.ThrowIfCancellationRequested();
                    input.Finish(); return (width, height, components.Length);
                default:
                    throw new NotSupportedException("This JPEG needs a separate progressive, metadata/profile, restart, multiframe or non-JFIF import contract.");
            }
        }
        throw new InvalidDataException("The JPEG scan/end marker is missing.");
    }
}
