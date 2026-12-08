using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace TramaRamo.Core;

/// <summary>
/// Writes an edited copy of a conventional ZIP32 package without recompressing
/// untouched entries. Unknown local-record bytes, central metadata, comments,
/// and extra fields are copied verbatim; only offsets and explicitly replaced
/// entry data, CRCs, sizes, and descriptor flags are changed.
/// </summary>
public static class PreservingZip
{
    private const uint LocalSignature = 0x04034b50;
    private const uint CentralSignature = 0x02014b50;
    private const uint EndSignature = 0x06054b50;
    private const uint DescriptorSignature = 0x08074b50;
    private const int MaxCentralBytes = 64 * 1024 * 1024;
    private const int MaxReplacementBytes = 128 * 1024 * 1024;
    private static readonly uint[] CrcTable = BuildCrcTable();

    /// <summary>
    /// Atomically saves to a different path. An empty replacement set copies
    /// every source byte, including ZIP64 or otherwise unsupported metadata.
    /// Editing ZIP64, encrypted, multi-disk, or digitally signed packages is
    /// deliberately refused rather than normalized or partially reconstructed.
    /// </summary>
    public static void WriteCopy(string source, string destination,
        IReadOnlyDictionary<string, byte[]> replacements, bool overwrite = false)
        => WriteCopy(source, destination, replacements, new Dictionary<string, byte[]>(), Array.Empty<string>(), overwrite);

    /// <summary>
    /// Applies explicit existing-part replacements, new file additions and exact
    /// entry removals together. This ZIP-level operation does not repair OPC
    /// relationships or content types; higher-level authoring must supply those.
    /// New entries use deterministic UTF-8/Deflate ZIP32 metadata. Unknown bytes
    /// outside removed file records remain preserved.
    /// </summary>
    public static void WriteCopy(string source, string destination,
        IReadOnlyDictionary<string, byte[]> replacements, IReadOnlyDictionary<string, byte[]> additions,
        IReadOnlyCollection<string> removals, bool overwrite = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        ArgumentNullException.ThrowIfNull(replacements);
        ArgumentNullException.ThrowIfNull(additions);
        ArgumentNullException.ThrowIfNull(removals);
        var removed = new HashSet<string>(removals, StringComparer.Ordinal);
        if (removed.Count != removals.Count || removed.Any(string.IsNullOrEmpty))
            throw new ArgumentException("Remove each exact entry name at most once.", nameof(removals));
        source = Path.GetFullPath(source);
        destination = Path.GetFullPath(destination);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(CanonicalPath(source), CanonicalPath(destination), comparison))
            throw new IOException("Save a copy with a different filename. The original project is never overwritten.");
        if (File.Exists(destination) && !overwrite)
            throw new IOException("The destination already exists. Choose another filename or confirm replacement.");
        var parent = Path.GetDirectoryName(destination)!;
        if (!Directory.Exists(parent))
            throw new DirectoryNotFoundException("The destination folder does not exist.");

        foreach (var pair in replacements.Concat(additions))
        {
            if (string.IsNullOrEmpty(pair.Key) || pair.Value is null)
                throw new ArgumentException("Every changed part needs an entry name and non-null bytes.");
            if (pair.Value.Length > MaxReplacementBytes)
                throw new NotSupportedException("A changed part exceeds the 128 MiB editing limit.");
        }
        foreach (var name in additions.Keys) ValidateAddedName(name);
        if (removed.Any(name => replacements.ContainsKey(name) || additions.ContainsKey(name)) || additions.Keys.Any(replacements.ContainsKey))
            throw new ArgumentException("A part cannot be added, replaced or removed in more than one change set.");

        // No delete sharing: on Windows an alias cannot replace the original
        // while this read handle is alive. CanonicalPath also resolves links.
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        var archive = replacements.Count == 0 && additions.Count == 0 && removed.Count == 0 ? null : ReadArchive(input, replacements);
        if (archive != null) ValidatePartChanges(archive, additions, removed);
        var temporary = Path.Combine(parent, $".{Path.GetFileName(destination)}.storycanvas-{Guid.NewGuid():N}.tmp");
        var temporaryCreated = false;
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryCreated = true;
                if (archive is null)
                    CopyRange(input, output, 0, input.Length);
                else
                    WriteArchive(input, output, archive, replacements, additions, removed);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, destination, overwrite);
        }
        finally
        {
            // Cleanup is best effort. A sync/indexing process may deny deletion;
            // that failure must not replace the original write/rename exception.
            CleanupOwnedTemporary(temporary, temporaryCreated, File.Delete);
        }
    }

    internal static void CleanupOwnedTemporary(string temporary, bool createdByThisSave, Action<string> delete)
    {
        if (createdByThisSave) CleanupOwnedTemporary(temporary, delete);
    }

    // The caller supplies only its freshly generated temporary path. The delete
    // operation is explicit so regression checks can reproduce cleanup failures
    // deterministically without process-wide hooks or timing-sensitive watchers.
    internal static void CleanupOwnedTemporary(string temporary, Action<string> delete)
    {
        try { delete(temporary); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void ValidateAddedName(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Contains('\\') || name.Contains(':') || name.Any(char.IsControl) ||
            name.Split('/').Any(segment => segment is "" or "." or ".."))
            throw new ArgumentException("New part names must be relative file paths with canonical forward-slash segments.");
        foreach (var segment in name.Split('/'))
        {
            var decoded = Uri.UnescapeDataString(segment);
            if (decoded is "." or ".." || decoded.Contains('/') || decoded.Contains('\\') || decoded.Contains(':') || decoded.Any(char.IsControl))
                throw new ArgumentException("New part names cannot contain encoded path traversal or separators.");
        }
        if (new UTF8Encoding(false, true).GetByteCount(name) > ushort.MaxValue)
            throw new NotSupportedException("A new part's UTF-8 filename exceeds the ZIP32 limit.");
    }

    private static void ValidatePartChanges(Archive archive, IReadOnlyDictionary<string, byte[]> additions, HashSet<string> removed)
    {
        var names = archive.Entries.Select(e => e.Name).ToHashSet(StringComparer.Ordinal);
        var foldedNames = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in removed)
            if (!names.Contains(name)) throw new InvalidDataException($"The removed part does not exist in the package: {name}");
        foreach (var name in additions.Keys)
            if (!foldedNames.Add(name)) throw new InvalidDataException($"The new part conflicts with an existing or added name: {name}");
        var count = (long)archive.Entries.Count - removed.Count + additions.Count;
        if (count >= ushort.MaxValue)
            throw new NotSupportedException("This part change would require ZIP64 entry counts.");
        var centralBytes = archive.CentralSuffix.LongLength + archive.Entries.Where(e => !removed.Contains(e.Name)).Sum(e => (long)e.CentralRecord.Length)
            + additions.Keys.Sum(name => 46L + Encoding.UTF8.GetByteCount(name));
        if (centralBytes > MaxCentralBytes) throw new NotSupportedException("The changed package would exceed the 64 MiB metadata limit.");
    }

    private static Archive ReadArchive(FileStream input, IReadOnlyDictionary<string, byte[]> replacements)
    {
        if (input.Length > uint.MaxValue)
            throw new NotSupportedException("ZIP64 or packages larger than 4 GiB cannot be edited by this version.");
        var tailLength = (int)Math.Min(input.Length, 65535 + 22);
        var tail = ReadBytes(input, input.Length - tailLength, tailLength);
        var endInTail = -1;
        for (var i = tail.Length - 22; i >= 0; i--)
        {
            if (U32(tail, i) == EndSignature && i + 22 + U16(tail, i + 20) == tail.Length)
            {
                endInTail = i;
                break;
            }
        }
        if (endInTail < 0)
            throw new NotSupportedException("The package has no conventional ZIP end record, or has unsupported trailing bytes.");
        var endOffset = input.Length - tailLength + endInTail;
        var end = tail[endInTail..];
        var count = U16(end, 10);
        var centralSize = U32(end, 12);
        var centralOffset = U32(end, 16);
        if (U16(end, 4) != 0 || U16(end, 6) != 0 || U16(end, 8) != count)
            throw new NotSupportedException("Multi-disk ZIP packages are not supported for editing.");
        if (count == ushort.MaxValue || centralSize == uint.MaxValue || centralOffset == uint.MaxValue ||
            (endOffset >= 20 && U32(ReadBytes(input, endOffset - 20, 4), 0) == 0x07064b50))
            throw new NotSupportedException("ZIP64 packages are preserved by no-change saves, but cannot yet be edited.");
        if (centralSize > MaxCentralBytes || (long)centralOffset + centralSize > endOffset)
            throw new InvalidDataException("The ZIP central directory is invalid or exceeds the 64 MiB metadata limit.");
        var directoryEnd = (long)centralOffset + centralSize;
        if (endOffset - directoryEnd >= 4 && U32(ReadBytes(input, directoryEnd, 4), 0) == 0x05054b50)
            throw new NotSupportedException("Digitally signed ZIP archives cannot be edited without invalidating their signature.");
        var central = ReadBytes(input, centralOffset, checked((int)centralSize));
        var entries = new List<Entry>(count);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var position = 0;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var legacyEncoding = Encoding.GetEncoding(437, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        var utf8 = new UTF8Encoding(false, true);
        for (var index = 0; index < count; index++)
        {
            if (position + 46 > central.Length || U32(central, position) != CentralSignature)
                throw new InvalidDataException("A ZIP central-directory entry is malformed.");
            var nameLength = U16(central, position + 28);
            var extraLength = U16(central, position + 30);
            var commentLength = U16(central, position + 32);
            var recordLength = 46 + nameLength + extraLength + commentLength;
            if (position + recordLength > central.Length)
                throw new InvalidDataException("A ZIP entry extends beyond the central directory.");
            var record = central.AsSpan(position, recordLength).ToArray();
            var flags = U16(record, 8);
            if ((flags & 0x0041) != 0)
                throw new NotSupportedException("Encrypted ZIP packages cannot be edited.");
            if (U16(record, 34) != 0)
                throw new NotSupportedException("A ZIP entry refers to another disk.");
            if (U32(record, 20) == uint.MaxValue || U32(record, 24) == uint.MaxValue || U32(record, 42) == uint.MaxValue)
                throw new NotSupportedException("ZIP64 entries cannot be edited.");
            CheckExtras(record.AsSpan(46 + nameLength, extraLength));
            string name;
            try { name = ((flags & 0x0800) != 0 ? utf8 : legacyEncoding).GetString(record, 46, nameLength); }
            catch (DecoderFallbackException e) { throw new InvalidDataException("An entry has an invalid filename encoding.", e); }
            if (!names.Add(name))
                throw new InvalidDataException($"The ZIP contains duplicate entry names: {name}");
            entries.Add(new Entry
            {
                Name = name,
                NameBytes = record.AsSpan(46, nameLength).ToArray(),
                CentralRecord = record,
                Offset = U32(record, 42),
                CompressedSize = U32(record, 20),
                UncompressedSize = U32(record, 24),
                Crc = U32(record, 16),
                Flags = flags,
                Method = U16(record, 10)
            });
            position += recordLength;
        }
        if (position < central.Length && central.Length - position >= 4 && U32(central, position) == 0x05054b50)
            throw new NotSupportedException("Digitally signed ZIP archives cannot be edited without invalidating their signature.");
        foreach (var pair in replacements)
        {
            if (!names.Contains(pair.Key))
                throw new InvalidDataException($"The replacement part does not exist in the package: {pair.Key}");
            if (pair.Key.EndsWith('/'))
                throw new InvalidDataException("Directory records cannot be replaced with file contents.");
        }
        var localOrder = entries.OrderBy(e => e.Offset).ToList();
        for (var i = 0; i < localOrder.Count; i++)
        {
            var entry = localOrder[i];
            var limit = i + 1 < localOrder.Count ? localOrder[i + 1].Offset : centralOffset;
            if (entry.Offset >= limit || (long)entry.Offset + 30 > limit)
                throw new InvalidDataException("ZIP local records overlap or point outside the file data.");
            var header = ReadBytes(input, entry.Offset, 30);
            if (U32(header, 0) != LocalSignature)
                throw new InvalidDataException("A ZIP local-file header is missing.");
            var headerLength = 30 + U16(header, 26) + U16(header, 28);
            if ((long)entry.Offset + headerLength + entry.CompressedSize > limit)
                throw new InvalidDataException("A ZIP compressed entry overlaps the next record.");
            entry.LocalHeader = ReadBytes(input, entry.Offset, headerLength);
            if (!entry.LocalHeader.AsSpan(30, U16(header, 26)).SequenceEqual(entry.NameBytes))
                throw new InvalidDataException("A local ZIP filename disagrees with its central-directory record.");
            if (U16(header, 6) != entry.Flags || U16(header, 8) != entry.Method)
                throw new InvalidDataException("Local ZIP flags or compression disagree with the central directory.");
            CheckExtras(entry.LocalHeader.AsSpan(30 + U16(header, 26), U16(header, 28)));
            entry.DataOffset = (long)entry.Offset + headerLength;
            entry.RecordEnd = limit;
            if ((entry.Flags & 8) != 0)
                entry.DescriptorLength = ReadDescriptorLength(input, entry, limit);
            else if (U32(header, 14) != entry.Crc || U32(header, 18) != entry.CompressedSize || U32(header, 22) != entry.UncompressedSize)
                throw new InvalidDataException("Local ZIP sizes or CRC disagree with the central directory.");
            if (replacements.ContainsKey(entry.Name) && entry.Method is not (0 or 8))
                throw new NotSupportedException($"The replaced entry uses unsupported ZIP compression method {entry.Method}.");
        }
        return new Archive(entries, localOrder, centralOffset, centralSize, central[position..], endOffset, end);
    }

    private static void WriteArchive(FileStream input, FileStream output, Archive archive,
        IReadOnlyDictionary<string, byte[]> replacements, IReadOnlyDictionary<string, byte[]> additions, HashSet<string> removed)
    {
        var firstOffset = archive.LocalOrder.Count == 0 ? archive.CentralOffset : archive.LocalOrder[0].Offset;
        CopyRange(input, output, 0, firstOffset);
        foreach (var entry in archive.LocalOrder)
        {
            if (removed.Contains(entry.Name))
            {
                // Remove only the known header/data/descriptor. The remaining
                // gap is unclassified source data, not owned by this part.
                var tail = entry.DataOffset + entry.CompressedSize + entry.DescriptorLength;
                CopyRange(input, output, tail, entry.RecordEnd - tail);
                continue;
            }
            entry.NewOffset = RequireZip32(output.Position);
            if (!replacements.TryGetValue(entry.Name, out var data))
            {
                CopyRange(input, output, entry.Offset, entry.RecordEnd - entry.Offset);
                continue;
            }
            var crc = Crc32(data);
            byte[] compressed;
            if (entry.Method == 0) compressed = data;
            else
            {
                using var memory = new MemoryStream();
                using (var deflater = new DeflateStream(memory, CompressionLevel.Optimal, leaveOpen: true))
                    deflater.Write(data);
                compressed = memory.ToArray();
            }
            var local = (byte[])entry.LocalHeader.Clone();
            var flags = (ushort)(entry.Flags & ~8);
            Put16(local, 6, flags);
            Put32(local, 14, crc);
            Put32(local, 18, checked((uint)compressed.Length));
            Put32(local, 22, checked((uint)data.Length));
            output.Write(local);
            output.Write(compressed);
            var oldTail = entry.DataOffset + entry.CompressedSize + entry.DescriptorLength;
            CopyRange(input, output, oldTail, entry.RecordEnd - oldTail);
            // All dates, attributes, extras, comments, names, and version fields
            // remain unchanged. The descriptor bit is cleared in both headers.
            Put16(entry.CentralRecord, 8, flags);
            Put32(entry.CentralRecord, 16, crc);
            Put32(entry.CentralRecord, 20, checked((uint)compressed.Length));
            Put32(entry.CentralRecord, 24, checked((uint)data.Length));
        }
        var newRecords = additions.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => WriteAddedEntry(output, pair.Key, pair.Value)).ToArray();
        var newCentralOffset = RequireZip32(output.Position);
        foreach (var entry in archive.Entries.Where(entry => !removed.Contains(entry.Name)))
        {
            Put32(entry.CentralRecord, 42, entry.NewOffset);
            output.Write(entry.CentralRecord);
        }
        foreach (var record in newRecords) output.Write(record);
        output.Write(archive.CentralSuffix);
        var newCentralSize = RequireZip32(output.Position - newCentralOffset);
        // Preserve any unclassified bytes between the directory and its end
        // record, without making a claim about their application semantics.
        var oldDirectoryEnd = (long)archive.CentralOffset + archive.CentralSize;
        CopyRange(input, output, oldDirectoryEnd, archive.EndOffset - oldDirectoryEnd);
        var end = (byte[])archive.EndRecord.Clone();
        var count = checked((ushort)(archive.Entries.Count - removed.Count + additions.Count));
        Put16(end, 8, count); Put16(end, 10, count);
        Put32(end, 12, newCentralSize);
        Put32(end, 16, newCentralOffset);
        output.Write(end);
        RequireZip32(output.Length);
    }

    private static byte[] WriteAddedEntry(FileStream output, string name, byte[] data)
    {
        var offset = RequireZip32(output.Position);
        var nameBytes = new UTF8Encoding(false, true).GetBytes(name);
        var crc = Crc32(data);
        using var memory = new MemoryStream();
        using (var deflater = new DeflateStream(memory, CompressionLevel.Optimal, leaveOpen: true)) deflater.Write(data);
        var compressed = memory.ToArray();
        var local = new byte[30 + nameBytes.Length];
        Put32(local, 0, LocalSignature); Put16(local, 4, 20); Put16(local, 6, 0x0800); Put16(local, 8, 8);
        Put16(local, 12, 0x0021); // Deterministic valid ZIP date: 1980-01-01.
        Put32(local, 14, crc); Put32(local, 18, checked((uint)compressed.Length)); Put32(local, 22, checked((uint)data.Length));
        Put16(local, 26, checked((ushort)nameBytes.Length)); nameBytes.CopyTo(local, 30);
        output.Write(local); output.Write(compressed);
        var central = new byte[46 + nameBytes.Length];
        Put32(central, 0, CentralSignature); Put16(central, 4, 20); Put16(central, 6, 20); Put16(central, 8, 0x0800); Put16(central, 10, 8); Put16(central, 14, 0x0021);
        Put32(central, 16, crc); Put32(central, 20, checked((uint)compressed.Length)); Put32(central, 24, checked((uint)data.Length));
        Put16(central, 28, checked((ushort)nameBytes.Length)); Put32(central, 42, offset); nameBytes.CopyTo(central, 46);
        return central;
    }

    private static int ReadDescriptorLength(FileStream input, Entry entry, long limit)
    {
        var start = entry.DataOffset + entry.CompressedSize;
        if (limit - start < 12)
            throw new InvalidDataException("A ZIP data descriptor is truncated.");
        var bytes = ReadBytes(input, start, (int)Math.Min(16, limit - start));
        if (bytes.Length >= 16 && U32(bytes, 0) == DescriptorSignature &&
            U32(bytes, 4) == entry.Crc && U32(bytes, 8) == entry.CompressedSize && U32(bytes, 12) == entry.UncompressedSize)
            return 16;
        if (U32(bytes, 0) == entry.Crc && U32(bytes, 4) == entry.CompressedSize && U32(bytes, 8) == entry.UncompressedSize)
            return 12;
        throw new InvalidDataException("A ZIP data descriptor disagrees with its central-directory record.");
    }

    private static void CheckExtras(ReadOnlySpan<byte> extras)
    {
        for (var offset = 0; offset < extras.Length;)
        {
            if (extras.Length - offset < 4)
                throw new InvalidDataException("A ZIP extra-field header is truncated.");
            var tag = BinaryPrimitives.ReadUInt16LittleEndian(extras[offset..]);
            var length = BinaryPrimitives.ReadUInt16LittleEndian(extras[(offset + 2)..]);
            if (tag == 1)
                throw new NotSupportedException("ZIP64 extra fields cannot be edited by this version.");
            if (offset + 4 + length > extras.Length)
                throw new InvalidDataException("A ZIP extra field extends beyond its header.");
            offset += 4 + length;
        }
    }

    private static string CanonicalPath(string path)
    {
        var root = Path.GetPathRoot(path)!;
        var current = root;
        var parts = path[root.Length..].Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        for (var index = 0; index < parts.Length; index++)
        {
            if (parts[index].Length == 0) continue;
            current = Path.Combine(current, parts[index]);
            FileSystemInfo info = index == parts.Length - 1 ? new FileInfo(current) : new DirectoryInfo(current);
            if (info.Exists && info.LinkTarget is not null)
                current = info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? current;
        }
        return Path.GetFullPath(current);
    }

    private static byte[] ReadBytes(Stream input, long offset, int count)
    {
        if (offset < 0 || count < 0 || offset > input.Length - count)
            throw new InvalidDataException("A ZIP record points outside the source file.");
        input.Position = offset;
        var bytes = new byte[count];
        input.ReadExactly(bytes);
        return bytes;
    }

    private static void CopyRange(Stream input, Stream output, long offset, long count)
    {
        if (count < 0 || offset < 0 || offset > input.Length - count)
            throw new InvalidDataException("A ZIP record range is invalid.");
        input.Position = offset;
        var buffer = ArrayPool<byte>.Shared.Rent(128 * 1024);
        try
        {
            while (count > 0)
            {
                var request = (int)Math.Min(count, buffer.Length);
                var read = input.Read(buffer, 0, request);
                if (read == 0) throw new EndOfStreamException("The source package changed or ended unexpectedly.");
                output.Write(buffer, 0, read);
                count -= read;
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer); }
    }

    private static uint RequireZip32(long value)
    {
        if (value < 0 || value >= uint.MaxValue)
            throw new NotSupportedException("This save would require ZIP64, which is not yet supported for edits.");
        return (uint)value;
    }

    private static ushort U16(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2));
    private static uint U32(byte[] bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4));
    private static void Put16(byte[] bytes, int offset, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset, 2), value);
    private static void Put32(byte[] bytes, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        var crc = uint.MaxValue;
        foreach (var value in data) crc = CrcTable[(crc ^ value) & 255] ^ (crc >> 8);
        return ~crc;
    }
    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint index = 0; index < table.Length; index++)
        {
            var value = index;
            for (var bit = 0; bit < 8; bit++) value = (value & 1) != 0 ? 0xedb88320u ^ (value >> 1) : value >> 1;
            table[index] = value;
        }
        return table;
    }

    private sealed record Archive(List<Entry> Entries, List<Entry> LocalOrder, uint CentralOffset,
        uint CentralSize, byte[] CentralSuffix, long EndOffset, byte[] EndRecord);
    private sealed class Entry
    {
        public required string Name { get; init; }
        public required byte[] NameBytes { get; init; }
        public required byte[] CentralRecord { get; init; }
        public required uint Offset { get; init; }
        public required uint CompressedSize { get; init; }
        public required uint UncompressedSize { get; init; }
        public required uint Crc { get; init; }
        public required ushort Flags { get; init; }
        public required ushort Method { get; init; }
        public byte[] LocalHeader { get; set; } = [];
        public long DataOffset { get; set; }
        public long RecordEnd { get; set; }
        public int DescriptorLength { get; set; }
        public uint NewOffset { get; set; }
    }
}
