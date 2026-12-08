using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace TramaRamo.Core;

public enum StoryLegacyOleDirectoryObjectType : byte
{
    Storage = 1,
    Stream = 2,
    RootStorage = 5
}

public enum StoryLegacyOleAllocationKind
{
    EmptyStream,
    RootMiniStream,
    RegularStream,
    MiniStream
}

public sealed record StoryLegacyOleHeader(
    ushort MinorVersion,
    ushort MajorVersion,
    int SectorSize,
    int MiniSectorSize,
    uint DirectorySectorCount,
    uint FatSectorCount,
    uint FirstDirectorySector,
    uint TransactionSignature,
    uint MiniStreamCutoff,
    uint FirstMiniFatSector,
    uint MiniFatSectorCount,
    uint FirstDifatSector,
    uint DifatSectorCount);

public sealed record StoryLegacyOleDirectoryEntry(
    int Index,
    string Name,
    StoryLegacyOleDirectoryObjectType ObjectType,
    byte ColorFlag,
    uint LeftSiblingIndex,
    uint RightSiblingIndex,
    uint ChildIndex,
    Guid ClassId,
    uint StateBits,
    ulong CreationFileTime,
    ulong ModifiedFileTime,
    uint StartSector,
    long DeclaredStreamSize);

public sealed record StoryLegacyOleAllocation(
    int DirectoryEntryIndex,
    string DirectoryEntryName,
    StoryLegacyOleAllocationKind Kind,
    uint FirstSector,
    int SectorCount,
    int SectorSize,
    long DeclaredBytes,
    long AllocatedBytes,
    string ChainSha256);

public sealed record StoryLegacyOleStreamFingerprint(
    int DirectoryEntryIndex,
    string DirectoryEntryName,
    StoryLegacyOleAllocationKind Kind,
    long DeclaredBytes,
    string PayloadSha256);

public sealed record StoryLegacyOleInventory(
    string SourcePath,
    long SourceSize,
    string SourceSha256,
    StoryLegacyOleHeader Header,
    IReadOnlyList<StoryLegacyOleDirectoryEntry> DirectoryEntries,
    IReadOnlyList<StoryLegacyOleAllocation> Allocations,
    IReadOnlyList<StoryLegacyOleStreamFingerprint> StreamFingerprints,
    int StorageCount,
    int StreamCount,
    long DeclaredStreamBytes,
    long FingerprintedStreamBytes,
    int OwnedPhysicalSectorCount,
    int FreePhysicalSectorCount,
    int OwnedMiniSectorCount,
    int FreeMiniSectorCount);

public static partial class StoryLegacyOleReader
{
    private const long MaximumSourceBytes = 512L * 1024 * 1024;
    private const int MaximumFatSectors = 4096;
    private const int MaximumDirectorySectors = 4096;
    private const int MaximumDirectoryEntries = 16384;
    private const uint FreeSector = 0xFFFFFFFF;
    private const uint EndOfChain = 0xFFFFFFFE;
    private const uint FatSector = 0xFFFFFFFD;
    private const uint DifatSector = 0xFFFFFFFC;
    private const uint MaximumRegularSector = 0xFFFFFFFA;
    private const uint NoStream = 0xFFFFFFFF;
    private static readonly byte[] Signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private static readonly UnicodeEncoding StrictUtf16Le = new(false, false, true);

    public static StoryLegacyOleInventory Inspect(string sourcePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var path = Path.GetFullPath(sourcePath);
        if (!Path.GetExtension(path).Equals(".story", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose one explicit legacy .story file.", nameof(sourcePath));
        var initial = ValidateSourcePath(path);

        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (source.Length != initial.Length || source.Length is < 512 or > MaximumSourceBytes)
            throw new InvalidDataException("The legacy container changed or is outside the 512-byte to 512-MiB inspection bound.");
        var firstHash = Hash(source);
        source.Position = 0;
        var parsed = Parse(source, path, firstHash);
        source.Position = 0;
        if (!CryptographicOperations.FixedTimeEquals(firstHash, SHA256.HashData(source)))
            throw new IOException("The legacy source changed during inspection.");

        var current = ValidateSourcePath(path);
        if (current.Length != initial.Length)
            throw new IOException("The legacy source path changed during inspection.");
        using var currentSource = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (!CryptographicOperations.FixedTimeEquals(firstHash, SHA256.HashData(currentSource)))
            throw new IOException("The legacy source path changed during inspection.");
        RegisterInventory(parsed);
        return parsed;
    }

    private static StoryLegacyOleInventory Parse(FileStream source, string path, byte[] sourceHash)
    {
        Span<byte> headerBytes = stackalloc byte[512];
        source.ReadExactly(headerBytes);
        if (!headerBytes[..Signature.Length].SequenceEqual(Signature))
            throw new InvalidDataException("The file is not an OLE Compound File Binary container.");
        if (!headerBytes.Slice(8, 16).ToArray().All(value => value == 0))
            throw new InvalidDataException("The compound-file header CLSID must be empty.");
        var minor = U16(headerBytes, 24);
        var major = U16(headerBytes, 26);
        if (U16(headerBytes, 28) != 0xFFFE)
            throw new InvalidDataException("The compound-file byte order is unsupported.");
        var sectorShift = U16(headerBytes, 30);
        var miniSectorShift = U16(headerBytes, 32);
        if (!((major == 3 && sectorShift == 9) || (major == 4 && sectorShift == 12)) || miniSectorShift != 6
            || !headerBytes.Slice(34, 6).ToArray().All(value => value == 0))
            throw new InvalidDataException("The compound-file version or sector declaration is invalid.");
        var sectorSize = 1 << sectorShift;
        var miniSectorSize = 1 << miniSectorShift;
        if (source.Length % sectorSize != 0 || source.Length < sectorSize * 2L)
            throw new InvalidDataException("The compound-file length is not sector aligned.");
        var physicalSectorCount = checked((uint)(source.Length / sectorSize - 1));

        var directorySectorCount = U32(headerBytes, 40);
        var fatSectorCount = U32(headerBytes, 44);
        var firstDirectorySector = U32(headerBytes, 48);
        var transactionSignature = U32(headerBytes, 52);
        var miniStreamCutoff = U32(headerBytes, 56);
        var firstMiniFatSector = U32(headerBytes, 60);
        var miniFatSectorCount = U32(headerBytes, 64);
        var firstDifatSector = U32(headerBytes, 68);
        var difatSectorCount = U32(headerBytes, 72);
        if (major == 3 && directorySectorCount != 0)
            throw new InvalidDataException("Version 3 compound files cannot declare directory-sector counts.");
        if (miniStreamCutoff != 4096)
            throw new InvalidDataException("The compound-file mini-stream cutoff is invalid.");
        if (fatSectorCount is < 1 or > MaximumFatSectors || fatSectorCount > physicalSectorCount)
            throw new InvalidDataException("The compound-file FAT count is outside the inspection bound.");
        RequireRegular(firstDirectorySector, physicalSectorCount, "directory start");
        ValidateOptionalChainDeclaration(firstMiniFatSector, miniFatSectorCount, "MiniFAT");
        ValidateOptionalChainDeclaration(firstDifatSector, difatSectorCount, "DIFAT");

        var fatSectors = new List<uint>(checked((int)fatSectorCount));
        var encounteredFree = false;
        for (var index = 0; index < 109; index++)
        {
            var sector = U32(headerBytes, 76 + index * 4);
            AppendDifatEntry(sector, physicalSectorCount, fatSectors, ref encounteredFree);
        }
        var difatSectors = new List<uint>();
        var nextDifat = firstDifatSector;
        for (uint index = 0; index < difatSectorCount; index++)
        {
            RequireRegular(nextDifat, physicalSectorCount, "DIFAT sector");
            if (!difatSectors.AddUnique(nextDifat))
                throw new InvalidDataException("The compound-file DIFAT chain contains a cycle.");
            var bytes = ReadSector(source, nextDifat, sectorSize, physicalSectorCount);
            for (var slot = 0; slot < sectorSize / 4 - 1; slot++)
                AppendDifatEntry(U32(bytes, slot * 4), physicalSectorCount, fatSectors, ref encounteredFree);
            nextDifat = U32(bytes, sectorSize - 4);
        }
        if (nextDifat != EndOfChain || fatSectors.Count != checked((int)fatSectorCount) || fatSectors.Distinct().Count() != fatSectors.Count)
            throw new InvalidDataException("The compound-file DIFAT does not own the declared distinct FAT sectors.");

        var fat = new List<uint>(fatSectors.Count * (sectorSize / 4));
        foreach (var sector in fatSectors)
        {
            var bytes = ReadSector(source, sector, sectorSize, physicalSectorCount);
            for (var offset = 0; offset < bytes.Length; offset += 4) fat.Add(U32(bytes, offset));
        }
        if (fat.Count < checked((int)physicalSectorCount))
            throw new InvalidDataException("The compound-file FAT does not cover every physical sector.");
        foreach (var sector in fatSectors)
            if (fat[checked((int)sector)] != FatSector) throw new InvalidDataException("A declared FAT sector is not marked as FAT-owned.");
        foreach (var sector in difatSectors)
            if (fat[checked((int)sector)] != DifatSector) throw new InvalidDataException("A declared DIFAT sector is not marked as DIFAT-owned.");

        var ownedInfrastructure = new HashSet<uint>(fatSectors);
        if (!ownedInfrastructure.AddRangeUnique(difatSectors))
            throw new InvalidDataException("Compound-file FAT and DIFAT ownership overlaps.");
        var directorySectors = ReadChain(firstDirectorySector, fat, physicalSectorCount, MaximumDirectorySectors, "directory");
        if (major == 4 && checked((int)directorySectorCount) != directorySectors.Count)
            throw new InvalidDataException("The version 4 directory-sector count does not match its FAT chain.");
        if (!ownedInfrastructure.AddRangeUnique(directorySectors))
            throw new InvalidDataException("Compound-file directory ownership overlaps FAT or DIFAT sectors.");
        var miniFatSectors = miniFatSectorCount == 0
            ? new List<uint>()
            : ReadChain(firstMiniFatSector, fat, physicalSectorCount, checked((int)miniFatSectorCount), "MiniFAT", exactCount: checked((int)miniFatSectorCount));
        if (!ownedInfrastructure.AddRangeUnique(miniFatSectors))
            throw new InvalidDataException("Compound-file MiniFAT ownership overlaps another infrastructure chain.");

        var directoryBytes = new byte[checked(directorySectors.Count * sectorSize)];
        for (var index = 0; index < directorySectors.Count; index++)
            ReadSector(source, directorySectors[index], sectorSize, physicalSectorCount).CopyTo(directoryBytes, index * sectorSize);
        var rawEntryCount = directoryBytes.Length / 128;
        if (rawEntryCount is < 1 or > MaximumDirectoryEntries)
            throw new InvalidDataException("The compound-file directory is outside the entry bound.");
        var entries = ParseDirectory(directoryBytes, rawEntryCount, major, physicalSectorCount, source.Length, miniStreamCutoff);
        var allocation = ValidateAllocations(source, entries, fat, miniFatSectors, ownedInfrastructure,
            sectorSize, miniSectorSize, physicalSectorCount, miniStreamCutoff);

        var header = new StoryLegacyOleHeader(minor, major, sectorSize, miniSectorSize, directorySectorCount,
            fatSectorCount, firstDirectorySector, transactionSignature, miniStreamCutoff, firstMiniFatSector,
            miniFatSectorCount, firstDifatSector, difatSectorCount);
        return new StoryLegacyOleInventory(path, source.Length, Convert.ToHexString(sourceHash), header, entries,
            allocation.Records, allocation.Fingerprints,
            entries.Count(item => item.ObjectType == StoryLegacyOleDirectoryObjectType.Storage),
            entries.Count(item => item.ObjectType == StoryLegacyOleDirectoryObjectType.Stream),
            entries.Where(item => item.ObjectType == StoryLegacyOleDirectoryObjectType.Stream).Sum(item => item.DeclaredStreamSize),
            allocation.FingerprintedBytes,
            allocation.OwnedPhysical, allocation.FreePhysical, allocation.OwnedMini, allocation.FreeMini);
    }

    private sealed record AllocationValidation(IReadOnlyList<StoryLegacyOleAllocation> Records,
        IReadOnlyList<StoryLegacyOleStreamFingerprint> Fingerprints, long FingerprintedBytes,
        int OwnedPhysical, int FreePhysical, int OwnedMini, int FreeMini);

    private sealed record ValidatedStreamAllocation(StoryLegacyOleDirectoryEntry Entry,
        StoryLegacyOleAllocationKind Kind, IReadOnlyList<uint> Chain);

    private static AllocationValidation ValidateAllocations(FileStream source,
        IReadOnlyList<StoryLegacyOleDirectoryEntry> entries, IReadOnlyList<uint> fat,
        IReadOnlyList<uint> miniFatSectors, IReadOnlySet<uint> infrastructure,
        int sectorSize, int miniSectorSize, uint physicalSectorCount, uint miniStreamCutoff)
    {
        var records = new List<StoryLegacyOleAllocation>();
        var streamAllocations = new List<ValidatedStreamAllocation>();
        var physicalOwners = new HashSet<uint>(infrastructure);
        var root = entries.Single(item => item.ObjectType == StoryLegacyOleDirectoryObjectType.RootStorage);
        var rootChain = AllocationChain(root.StartSector, root.DeclaredStreamSize, sectorSize, fat,
            physicalSectorCount, "root mini-stream");
        if (!physicalOwners.AddRangeUnique(rootChain))
            throw new InvalidDataException("The compound-file root mini-stream overlaps infrastructure or another physical allocation.");
        records.Add(AllocationRecord(root, StoryLegacyOleAllocationKind.RootMiniStream, rootChain, sectorSize));

        var miniFat = new List<uint>(miniFatSectors.Count * (sectorSize / 4));
        foreach (var sector in miniFatSectors)
        {
            var bytes = ReadSector(source, sector, sectorSize, physicalSectorCount);
            for (var offset = 0; offset < bytes.Length; offset += 4) miniFat.Add(U32(bytes, offset));
        }
        var miniCapacity = checked((int)CeilingSectors(root.DeclaredStreamSize, miniSectorSize));
        if ((miniCapacity == 0) != (miniFat.Count == 0))
            throw new InvalidDataException("The compound-file root mini-stream and MiniFAT declarations are inconsistent.");
        if (miniFat.Count < miniCapacity)
            throw new InvalidDataException("The compound-file MiniFAT does not cover the declared root mini-stream.");

        var miniOwners = new HashSet<uint>();
        foreach (var entry in entries.Where(item => item.ObjectType == StoryLegacyOleDirectoryObjectType.Stream))
        {
            if (entry.DeclaredStreamSize == 0)
            {
                records.Add(AllocationRecord(entry, StoryLegacyOleAllocationKind.EmptyStream, [], miniSectorSize));
                streamAllocations.Add(new ValidatedStreamAllocation(entry, StoryLegacyOleAllocationKind.EmptyStream, []));
                continue;
            }
            if (entry.DeclaredStreamSize < miniStreamCutoff)
            {
                if (miniCapacity == 0)
                    throw new InvalidDataException("A mini-stream allocation has no root mini-stream.");
                var chain = AllocationChain(entry.StartSector, entry.DeclaredStreamSize, miniSectorSize, miniFat,
                    checked((uint)miniCapacity), "mini-stream");
                if (!miniOwners.AddRangeUnique(chain))
                    throw new InvalidDataException("Two compound-file mini-streams overlap.");
                records.Add(AllocationRecord(entry, StoryLegacyOleAllocationKind.MiniStream, chain, miniSectorSize));
                streamAllocations.Add(new ValidatedStreamAllocation(entry, StoryLegacyOleAllocationKind.MiniStream, chain));
            }
            else
            {
                var chain = AllocationChain(entry.StartSector, entry.DeclaredStreamSize, sectorSize, fat,
                    physicalSectorCount, "regular stream");
                if (!physicalOwners.AddRangeUnique(chain))
                    throw new InvalidDataException("A compound-file regular stream overlaps infrastructure or another physical allocation.");
                records.Add(AllocationRecord(entry, StoryLegacyOleAllocationKind.RegularStream, chain, sectorSize));
                streamAllocations.Add(new ValidatedStreamAllocation(entry, StoryLegacyOleAllocationKind.RegularStream, chain));
            }
        }

        var freePhysical = 0;
        for (uint sector = 0; sector < physicalSectorCount; sector++)
        {
            if (physicalOwners.Contains(sector)) continue;
            if (fat[checked((int)sector)] != FreeSector)
                throw new InvalidDataException("The compound-file FAT contains an allocated physical sector without an owner.");
            freePhysical++;
        }
        var freeMini = 0;
        for (var sector = 0; sector < miniFat.Count; sector++)
        {
            if (sector < miniCapacity && miniOwners.Contains(checked((uint)sector))) continue;
            if (miniFat[sector] != FreeSector)
                throw new InvalidDataException("The compound-file MiniFAT contains an allocated mini-sector without an owner.");
            if (sector < miniCapacity) freeMini++;
        }
        long fingerprintedBytes = 0;
        foreach (var stream in streamAllocations)
            fingerprintedBytes = checked(fingerprintedBytes + stream.Entry.DeclaredStreamSize);
        if (fingerprintedBytes > source.Length)
            throw new InvalidDataException("The aggregate stream fingerprint read exceeds the source container bound.");
        var fingerprints = streamAllocations
            .OrderBy(item => item.Entry.Index)
            .Select(item => FingerprintStream(source, item, rootChain, sectorSize, miniSectorSize))
            .ToArray();
        return new AllocationValidation(records.OrderBy(item => item.DirectoryEntryIndex).ToArray(),
            fingerprints, fingerprintedBytes, physicalOwners.Count, freePhysical, miniOwners.Count, freeMini);
    }

    private static StoryLegacyOleStreamFingerprint FingerprintStream(FileStream source,
        ValidatedStreamAllocation stream, IReadOnlyList<uint> rootChain, int sectorSize, int miniSectorSize)
    {
        string sha256;
        switch (stream.Kind)
        {
            case StoryLegacyOleAllocationKind.EmptyStream:
                sha256 = Convert.ToHexString(SHA256.HashData(ReadOnlySpan<byte>.Empty));
                break;
            case StoryLegacyOleAllocationKind.RegularStream:
                sha256 = FingerprintPhysical(source, stream.Chain, sectorSize, stream.Entry.DeclaredStreamSize);
                break;
            case StoryLegacyOleAllocationKind.MiniStream:
                sha256 = FingerprintMini(source, stream.Chain, rootChain, sectorSize, miniSectorSize,
                    stream.Entry.DeclaredStreamSize);
                break;
            default:
                throw new InvalidDataException("Root mini-stream infrastructure is not a directory-stream fingerprint.");
        }
        return new StoryLegacyOleStreamFingerprint(stream.Entry.Index, stream.Entry.Name, stream.Kind,
            stream.Entry.DeclaredStreamSize, sha256);
    }

    private static string FingerprintPhysical(FileStream source, IReadOnlyList<uint> chain,
        int sectorSize, long declaredBytes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[sectorSize];
        var remaining = declaredBytes;
        foreach (var sector in chain)
        {
            var take = checked((int)Math.Min(sectorSize, remaining));
            source.Position = checked(((long)sector + 1) * sectorSize);
            source.ReadExactly(buffer.AsSpan(0, take));
            hash.AppendData(buffer.AsSpan(0, take));
            remaining -= take;
        }
        if (remaining != 0)
            throw new InvalidDataException("A validated regular stream did not supply its exact declared bytes.");
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static string FingerprintMini(FileStream source, IReadOnlyList<uint> chain,
        IReadOnlyList<uint> rootChain, int sectorSize, int miniSectorSize, long declaredBytes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[miniSectorSize];
        var remaining = declaredBytes;
        foreach (var miniSector in chain)
        {
            var rootOffset = checked((long)miniSector * miniSectorSize);
            var rootChainIndex = checked((int)(rootOffset / sectorSize));
            if (rootChainIndex >= rootChain.Count)
                throw new InvalidDataException("A validated mini-stream exceeds the root mini-stream chain.");
            var offsetInSector = checked((int)(rootOffset % sectorSize));
            var take = checked((int)Math.Min(miniSectorSize, remaining));
            source.Position = checked(((long)rootChain[rootChainIndex] + 1) * sectorSize + offsetInSector);
            source.ReadExactly(buffer.AsSpan(0, take));
            hash.AppendData(buffer.AsSpan(0, take));
            remaining -= take;
        }
        if (remaining != 0)
            throw new InvalidDataException("A validated mini-stream did not supply its exact declared bytes.");
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static List<uint> AllocationChain(uint first, long declaredBytes, int unitBytes,
        IReadOnlyList<uint> allocationTable, uint availableSectors, string label)
    {
        if (declaredBytes == 0)
        {
            if (first != EndOfChain) throw new InvalidDataException($"An empty compound-file {label} has a nonempty start sector.");
            return [];
        }
        var expected = checked((int)CeilingSectors(declaredBytes, unitBytes));
        return ReadChain(first, allocationTable, availableSectors, expected, label, exactCount: expected);
    }

    private static StoryLegacyOleAllocation AllocationRecord(StoryLegacyOleDirectoryEntry entry,
        StoryLegacyOleAllocationKind kind, IReadOnlyList<uint> chain, int sectorSize)
    {
        var allocated = checked((long)chain.Count * sectorSize);
        if (allocated < entry.DeclaredStreamSize || (chain.Count > 0 && allocated - sectorSize >= entry.DeclaredStreamSize))
            throw new InvalidDataException("A compound-file allocation does not exactly cover its declared stream length.");
        return new StoryLegacyOleAllocation(entry.Index, entry.Name, kind, entry.StartSector, chain.Count, sectorSize,
            entry.DeclaredStreamSize, allocated, ChainHash(chain));
    }

    private static long CeilingSectors(long byteCount, int sectorSize) =>
        byteCount == 0 ? 0 : checked((byteCount - 1) / sectorSize + 1);

    private static string ChainHash(IReadOnlyList<uint> chain)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> value = stackalloc byte[4];
        foreach (var sector in chain)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(value, sector);
            hash.AppendData(value);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static IReadOnlyList<StoryLegacyOleDirectoryEntry> ParseDirectory(byte[] bytes, int rawEntryCount,
        ushort majorVersion, uint physicalSectorCount, long sourceLength, uint miniStreamCutoff)
    {
        var entries = new List<StoryLegacyOleDirectoryEntry>();
        var byIndex = new Dictionary<int, StoryLegacyOleDirectoryEntry>();
        for (var index = 0; index < rawEntryCount; index++)
        {
            var span = bytes.AsSpan(index * 128, 128);
            var rawType = span[66];
            if (rawType == 0) continue;
            if (rawType is not (1 or 2 or 5)) throw new InvalidDataException("The compound-file directory contains an unsupported object type.");
            var type = (StoryLegacyOleDirectoryObjectType)rawType;
            if (span[67] is not (0 or 1)) throw new InvalidDataException("The compound-file directory color flag is invalid.");
            var nameLength = U16(span, 64);
            if (nameLength is < 2 or > 64 || (nameLength & 1) != 0 || U16(span, nameLength - 2) != 0)
                throw new InvalidDataException("The compound-file directory name declaration is invalid.");
            string name;
            try { name = StrictUtf16Le.GetString(span[..(nameLength - 2)]); }
            catch (DecoderFallbackException error) { throw new InvalidDataException("The compound-file directory name is not strict UTF-16LE.", error); }
            if (name.Length is < 1 or > 31 || name.Any(character => character == '\0' || character is '/' or '\\' or ':' or '!'))
                throw new InvalidDataException("The compound-file directory name is outside the closed naming contract.");
            var streamSize = U64(span, 120);
            if ((majorVersion == 3 && (streamSize >> 32) != 0) || streamSize > (ulong)sourceLength)
                throw new InvalidDataException("A declared compound-file stream size is outside the source bound.");
            var declaredSize = checked((long)streamSize);
            var startSector = U32(span, 116);
            if (type == StoryLegacyOleDirectoryObjectType.Stream)
            {
                if (declaredSize == 0 && startSector != EndOfChain)
                    throw new InvalidDataException("An empty compound-file stream has a nonempty start sector.");
                if (declaredSize > 0 && (startSector > MaximumRegularSector
                    || (declaredSize >= miniStreamCutoff && startSector >= physicalSectorCount)))
                    throw new InvalidDataException("A compound-file stream start is outside its declared allocation class.");
            }
            var entry = new StoryLegacyOleDirectoryEntry(index, name, type, span[67], U32(span, 68), U32(span, 72),
                U32(span, 76), new Guid(span.Slice(80, 16)), U32(span, 96), U64(span, 100), U64(span, 108),
                startSector, declaredSize);
            entries.Add(entry); byIndex.Add(index, entry);
        }
        if (!byIndex.TryGetValue(0, out var root) || root.ObjectType != StoryLegacyOleDirectoryObjectType.RootStorage
            || entries.Count(item => item.ObjectType == StoryLegacyOleDirectoryObjectType.RootStorage) != 1
            || root.LeftSiblingIndex != NoStream || root.RightSiblingIndex != NoStream)
            throw new InvalidDataException("The compound-file directory must begin with one root storage.");
        foreach (var entry in entries)
        {
            ValidateReference(entry.LeftSiblingIndex, entry.Index, byIndex, "left sibling");
            ValidateReference(entry.RightSiblingIndex, entry.Index, byIndex, "right sibling");
            ValidateReference(entry.ChildIndex, entry.Index, byIndex, "child");
            if (entry.ObjectType == StoryLegacyOleDirectoryObjectType.Stream && entry.ChildIndex != NoStream)
                throw new InvalidDataException("A compound-file stream cannot own child directory entries.");
        }
        var reached = new HashSet<int> { 0 };
        Visit(root.ChildIndex, byIndex, reached);
        if (reached.Count != entries.Count)
            throw new InvalidDataException("The compound-file directory contains unreachable allocated entries.");
        long declared = 0;
        foreach (var entry in entries.Where(item => item.ObjectType == StoryLegacyOleDirectoryObjectType.Stream))
            declared = checked(declared + entry.DeclaredStreamSize);
        if (declared > sourceLength)
            throw new InvalidDataException("The aggregate declared stream bytes exceed the source container.");
        return entries.OrderBy(item => item.Index).ToArray();
    }

    // Security review T-L1: an explicit stack, so a directory whose entries form one long sibling chain cannot overflow
    // the call stack. Only reachability and cycles matter here, not the visiting order.
    private static void Visit(uint start, IReadOnlyDictionary<int, StoryLegacyOleDirectoryEntry> entries, HashSet<int> reached)
    {
        var pending = new Stack<uint>(); pending.Push(start);
        while (pending.Count > 0)
        {
            var reference = pending.Pop();
            if (reference == NoStream) continue;
            var index = checked((int)reference);
            if (!reached.Add(index)) throw new InvalidDataException("The compound-file directory tree contains a cycle or duplicate owner.");
            var entry = entries[index];
            if (entry.ObjectType == StoryLegacyOleDirectoryObjectType.Storage) pending.Push(entry.ChildIndex);
            pending.Push(entry.RightSiblingIndex);
            pending.Push(entry.LeftSiblingIndex);
        }
    }

    private static void ValidateReference(uint reference, int owner, IReadOnlyDictionary<int, StoryLegacyOleDirectoryEntry> entries, string label)
    {
        if (reference == NoStream) return;
        if (reference > int.MaxValue || !entries.ContainsKey((int)reference) || reference == owner || reference == 0)
            throw new InvalidDataException($"A compound-file directory {label} reference is invalid.");
    }

    private static List<uint> ReadChain(uint first, IReadOnlyList<uint> fat, uint physicalSectorCount, int maximum,
        string label, int? exactCount = null)
    {
        var result = new List<uint>();
        var seen = new HashSet<uint>();
        var current = first;
        while (current != EndOfChain)
        {
            RequireRegular(current, physicalSectorCount, label + " sector");
            if (!seen.Add(current)) throw new InvalidDataException($"The compound-file {label} chain contains a cycle.");
            if (result.Count >= maximum) throw new InvalidDataException($"The compound-file {label} chain exceeds its bound.");
            result.Add(current);
            current = fat[checked((int)current)];
        }
        if (result.Count == 0 || (exactCount.HasValue && result.Count != exactCount.Value))
            throw new InvalidDataException($"The compound-file {label} chain does not match its declaration.");
        return result;
    }

    private static void AppendDifatEntry(uint sector, uint physicalSectorCount, List<uint> result, ref bool encounteredFree)
    {
        if (sector == FreeSector) { encounteredFree = true; return; }
        if (encounteredFree) throw new InvalidDataException("The compound-file DIFAT has entries after its free tail.");
        RequireRegular(sector, physicalSectorCount, "FAT sector");
        if (result.Count >= MaximumFatSectors) throw new InvalidDataException("The compound-file FAT count exceeds its bound.");
        result.Add(sector);
    }

    private static void ValidateOptionalChainDeclaration(uint first, uint count, string label)
    {
        if ((count == 0 && first != EndOfChain) || (count > 0 && first > MaximumRegularSector))
            throw new InvalidDataException($"The compound-file {label} declaration is inconsistent.");
        if (count > MaximumFatSectors) throw new InvalidDataException($"The compound-file {label} count exceeds its bound.");
    }

    private static byte[] ReadSector(FileStream source, uint sector, int sectorSize, uint physicalSectorCount)
    {
        RequireRegular(sector, physicalSectorCount, "sector");
        var offset = checked(((long)sector + 1) * sectorSize);
        source.Position = offset;
        var result = new byte[sectorSize];
        source.ReadExactly(result);
        return result;
    }

    private static void RequireRegular(uint sector, uint physicalSectorCount, string label)
    {
        if (sector > MaximumRegularSector || sector >= physicalSectorCount)
            throw new InvalidDataException($"The compound-file {label} is outside the physical sector range.");
    }

    private static FileInfo ValidateSourcePath(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists || (file.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("Choose an existing regular non-reparse legacy .story file.");
        for (DirectoryInfo? directory = file.Directory; directory != null; directory = directory.Parent)
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Legacy inspection does not traverse symbolic links or reparse points.");
        if (file.Length is < 512 or > MaximumSourceBytes)
            throw new InvalidDataException("The legacy container is outside the 512-byte to 512-MiB inspection bound.");
        return file;
    }

    private static byte[] Hash(FileStream source)
    {
        source.Position = 0;
        return SHA256.HashData(source);
    }

    private static ushort U16(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(bytes.Slice(offset, 2));
    private static uint U32(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(offset, 4));
    private static ulong U64(ReadOnlySpan<byte> bytes, int offset) => BinaryPrimitives.ReadUInt64LittleEndian(bytes.Slice(offset, 8));

    private static bool AddUnique(this ICollection<uint> values, uint value)
    {
        if (values.Contains(value)) return false;
        values.Add(value); return true;
    }

    private static bool AddRangeUnique(this ISet<uint> values, IEnumerable<uint> additions)
    {
        foreach (var value in additions) if (!values.Add(value)) return false;
        return true;
    }
}
