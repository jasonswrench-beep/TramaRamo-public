using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TramaRamo.Core;

var root = Path.Combine(Path.GetTempPath(), "StoryCanvasLegacyOleChecks", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var cases = new List<object>();
var failures = 0;
var serial = 0;

void Require(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }
void Reject(Action action)
{
    try { action(); }
    catch (Exception error) when (error is ArgumentException or InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException) { return; }
    throw new InvalidDataException("Expected complete legacy-container rejection.");
}
void Check(string name, Action action)
{
    try { action(); cases.Add(new { name, passed = true }); }
    catch (Exception error) { failures++; cases.Add(new { name, passed = false, detail = error.ToString() }); }
}
string WriteFixture(byte[] bytes, string extension = ".story")
{
    var path = Path.Combine(root, "fixture-" + (++serial) + extension);
    File.WriteAllBytes(path, bytes); return path;
}
string Hash(string path)
{
    using var stream = File.OpenRead(path);
    return Convert.ToHexString(SHA256.HashData(stream));
}
byte[] Fixture()
{
    const uint free = 0xFFFFFFFF, end = 0xFFFFFFFE, fat = 0xFFFFFFFD;
    var bytes = new byte[1536];
    byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    signature.CopyTo(bytes, 0);
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(24), 0x003E);
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), 3);
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), 0xFFFE);
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(30), 9);
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(32), 6);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(44), 1);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(48), 0);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(56), 4096);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(60), end);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(68), end);
    for (var index = 0; index < 109; index++) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(76 + index * 4), free);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(76), 1);

    void DirectoryEntry(int index, string name, byte type, uint child)
    {
        var offset = 512 + index * 128;
        var encoded = Encoding.Unicode.GetBytes(name + "\0");
        encoded.CopyTo(bytes, offset);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset + 64), checked((ushort)encoded.Length));
        bytes[offset + 66] = type; bytes[offset + 67] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 68), free);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 72), free);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 76), child);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 116), end);
    }
    DirectoryEntry(0, "Root Entry", 5, 1);
    DirectoryEntry(1, "UnknownPayload", 2, free);

    var fatOffset = 1024;
    for (var offset = 0; offset < 512; offset += 4) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fatOffset + offset), free);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fatOffset), end);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fatOffset + 4), fat);
    return bytes;
}
byte[] AllocatedFixture()
{
    const uint free = 0xFFFFFFFF, end = 0xFFFFFFFE, fat = 0xFFFFFFFD;
    const int physicalSectors = 12, fatSector = 11, miniFatSector = 10, rootMiniStreamSector = 9;
    var bytes = new byte[(physicalSectors + 1) * 512];
    byte[] signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]; signature.CopyTo(bytes, 0);
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(24), 0x003E);
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(26), 3);
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(28), 0xFFFE);
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(30), 9);
    BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(32), 6);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(44), 1);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(48), 0);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(56), 4096);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(60), miniFatSector);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(64), 1);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(68), end);
    for (var index = 0; index < 109; index++) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(76 + index * 4), free);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(76), fatSector);

    void Entry(int index, string name, byte type, uint left, uint right, uint child, uint start, ulong size)
    {
        var offset = 512 + index * 128; var encoded = Encoding.Unicode.GetBytes(name + "\0"); encoded.CopyTo(bytes, offset);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset + 64), checked((ushort)encoded.Length));
        bytes[offset + 66] = type; bytes[offset + 67] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 68), left);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 72), right);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 76), child);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset + 116), start);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(offset + 120), size);
    }
    Entry(0, "Root Entry", 5, free, free, 1, rootMiniStreamSector, 128);
    Entry(1, "RegularPayload", 2, free, 2, free, 1, 4096);
    Entry(2, "SmallPayload", 2, free, free, free, 0, 65);

    for (var sector = 1; sector <= 8; sector++)
        for (var offset = 0; offset < 512; offset++)
            bytes[(sector + 1) * 512 + offset] = checked((byte)((sector * 17 + offset) & 0xFF));
    for (var offset = 0; offset < 128; offset++)
        bytes[(rootMiniStreamSector + 1) * 512 + offset] = checked((byte)(0x40 + offset));

    var miniFatOffset = (miniFatSector + 1) * 512;
    for (var offset = 0; offset < 512; offset += 4) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(miniFatOffset + offset), free);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(miniFatOffset), 1);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(miniFatOffset + 4), end);

    var fatOffset = (fatSector + 1) * 512;
    for (var offset = 0; offset < 512; offset += 4) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fatOffset + offset), free);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fatOffset), end);
    for (uint sector = 1; sector < 8; sector++) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fatOffset + checked((int)sector * 4)), sector + 1);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fatOffset + 8 * 4), end);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fatOffset + rootMiniStreamSector * 4), end);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fatOffset + miniFatSector * 4), end);
    BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(fatOffset + fatSector * 4), fat);
    return bytes;
}
string ChainHash(params uint[] sectors)
{
    var bytes = new byte[sectors.Length * 4];
    for (var index = 0; index < sectors.Length; index++) BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(index * 4), sectors[index]);
    return Convert.ToHexString(SHA256.HashData(bytes));
}
string PayloadHash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

try
{
    Check("Bounded read-only CFB header and directory inventory retains raw unknown declarations", () =>
    {
        var path = WriteFixture(Fixture()); var before = Hash(path); var inventory = StoryLegacyOleReader.Inspect(path);
        Require(Hash(path) == before, "Inspection changed the explicit legacy source.");
        Require(inventory.SourcePath == Path.GetFullPath(path) && inventory.SourceSize == 1536 && inventory.SourceSha256 == before,
            "Inventory lost exact source identity, size or hash evidence.");
        Require(inventory.Header is { MajorVersion: 3, MinorVersion: 0x003E, SectorSize: 512, MiniSectorSize: 64,
            FatSectorCount: 1, FirstDirectorySector: 0, MiniStreamCutoff: 4096, MiniFatSectorCount: 0, DifatSectorCount: 0 },
            "Inventory lost closed CFB header evidence.");
        Require(inventory.DirectoryEntries is [
            { Index: 0, Name: "Root Entry", ObjectType: StoryLegacyOleDirectoryObjectType.RootStorage, ChildIndex: 1 },
            { Index: 1, Name: "UnknownPayload", ObjectType: StoryLegacyOleDirectoryObjectType.Stream, DeclaredStreamSize: 0 }
        ] && inventory.StorageCount == 0 && inventory.StreamCount == 1 && inventory.DeclaredStreamBytes == 0,
            "Inventory inferred or lost raw directory ownership, order or declared stream evidence.");
        Require(inventory.Allocations is [
            { DirectoryEntryIndex: 0, Kind: StoryLegacyOleAllocationKind.RootMiniStream, SectorCount: 0, DeclaredBytes: 0, AllocatedBytes: 0 },
            { DirectoryEntryIndex: 1, Kind: StoryLegacyOleAllocationKind.EmptyStream, SectorCount: 0, DeclaredBytes: 0, AllocatedBytes: 0 }
        ] && inventory.OwnedPhysicalSectorCount == 2 && inventory.FreePhysicalSectorCount == 0
          && inventory.OwnedMiniSectorCount == 0 && inventory.FreeMiniSectorCount == 0,
            "Empty allocation evidence lost infrastructure or zero-length ownership.");
        Require(inventory.StreamFingerprints is [
            { DirectoryEntryIndex: 1, DirectoryEntryName: "UnknownPayload", Kind: StoryLegacyOleAllocationKind.EmptyStream,
              DeclaredBytes: 0, PayloadSha256: "E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855" }
        ] && inventory.FingerprintedStreamBytes == 0,
            "Empty directory-stream fingerprint evidence is not exact.");
    });
    Check("Regular and mini-stream allocations retain exact bounded chain evidence without payload bytes", () =>
    {
        var path = WriteFixture(AllocatedFixture()); var before = Hash(path); var inventory = StoryLegacyOleReader.Inspect(path);
        Require(Hash(path) == before && inventory.SourceSize == 6656, "Allocation inspection changed or lost the explicit source.");
        Require(inventory.Allocations is [
            { DirectoryEntryIndex: 0, DirectoryEntryName: "Root Entry", Kind: StoryLegacyOleAllocationKind.RootMiniStream, FirstSector: 9, SectorCount: 1, SectorSize: 512, DeclaredBytes: 128, AllocatedBytes: 512, ChainSha256: var rootChain },
            { DirectoryEntryIndex: 1, DirectoryEntryName: "RegularPayload", Kind: StoryLegacyOleAllocationKind.RegularStream, FirstSector: 1, SectorCount: 8, SectorSize: 512, DeclaredBytes: 4096, AllocatedBytes: 4096, ChainSha256: var regularChain },
            { DirectoryEntryIndex: 2, DirectoryEntryName: "SmallPayload", Kind: StoryLegacyOleAllocationKind.MiniStream, FirstSector: 0, SectorCount: 2, SectorSize: 64, DeclaredBytes: 65, AllocatedBytes: 128, ChainSha256: var miniChain }
        ] && rootChain == ChainHash(9) && regularChain == ChainHash(1,2,3,4,5,6,7,8) && miniChain == ChainHash(0,1),
            "Allocation evidence lost classification, exact coverage, sector units or deterministic chain hashes.");
        Require(inventory.OwnedPhysicalSectorCount == 12 && inventory.FreePhysicalSectorCount == 0
          && inventory.OwnedMiniSectorCount == 2 && inventory.FreeMiniSectorCount == 0,
            "Allocation ownership totals do not cover the fixture exactly.");
        var fixture = File.ReadAllBytes(path);
        Require(inventory.StreamFingerprints is [
            { DirectoryEntryIndex: 1, DirectoryEntryName: "RegularPayload", Kind: StoryLegacyOleAllocationKind.RegularStream,
              DeclaredBytes: 4096, PayloadSha256: var regularPayload },
            { DirectoryEntryIndex: 2, DirectoryEntryName: "SmallPayload", Kind: StoryLegacyOleAllocationKind.MiniStream,
              DeclaredBytes: 65, PayloadSha256: var smallPayload }
        ] && regularPayload == PayloadHash(fixture.AsSpan(2 * 512, 4096))
          && smallPayload == PayloadHash(fixture.AsSpan(10 * 512, 65))
          && inventory.FingerprintedStreamBytes == 4161,
            "Opaque directory-stream fingerprints lost order, exact length, allocation class or payload hash.");
        Require(typeof(StoryLegacyOleAllocation).GetProperties().All(property => property.PropertyType != typeof(byte[]))
          && typeof(StoryLegacyOleStreamFingerprint).GetProperties().All(property => property.PropertyType != typeof(byte[]))
          && typeof(StoryLegacyOleInventory).GetProperties().All(property => property.PropertyType != typeof(byte[])),
            "Detached allocation or fingerprint inventory exposes payload bytes.");
    });
    Check("Stream fingerprints hash declared bytes only and exclude root mini-stream infrastructure", () =>
    {
        const int rootPayloadOffset = 10 * 512;
        var baselineBytes = AllocatedFixture();
        var baselinePath = WriteFixture(baselineBytes); var baselineHash = Hash(baselinePath);
        var baseline = StoryLegacyOleReader.Inspect(baselinePath);
        Require(Hash(baselinePath) == baselineHash && baseline.StreamFingerprints.Count == 2
          && baseline.StreamFingerprints.All(item => item.Kind != StoryLegacyOleAllocationKind.RootMiniStream),
            "Fingerprinting changed input or exposed root mini-stream infrastructure as a directory stream.");
        var baselineSmall = baseline.StreamFingerprints.Single(item => item.DirectoryEntryName == "SmallPayload").PayloadSha256;

        var changedPayload = AllocatedFixture(); changedPayload[rootPayloadOffset + 10] ^= 0x5A;
        var changed = StoryLegacyOleReader.Inspect(WriteFixture(changedPayload));
        Require(changed.StreamFingerprints.Single(item => item.DirectoryEntryName == "SmallPayload").PayloadSha256 != baselineSmall,
            "A changed declared mini-stream byte did not change its fingerprint.");

        var changedSlack = AllocatedFixture(); changedSlack[rootPayloadOffset + 65] ^= 0x5A;
        var slack = StoryLegacyOleReader.Inspect(WriteFixture(changedSlack));
        Require(slack.StreamFingerprints.Single(item => item.DirectoryEntryName == "SmallPayload").PayloadSha256 == baselineSmall,
            "A byte beyond the declared mini-stream length changed its fingerprint.");
    });
    Check("Attested legacy working copy preserves every source byte at one fresh destination", () =>
    {
        var sourceBytes = AllocatedFixture(); var sourcePath = WriteFixture(sourceBytes); var sourceBefore = Hash(sourcePath);
        var destination = Path.Combine(root, "legacy-working-copy-" + (++serial) + ".story");
        var inventory = StoryLegacyOleReader.Inspect(sourcePath);
        var plan = StoryLegacyOleReader.PlanWorkingCopy(inventory, destination);
        Require(plan.SourcePath == Path.GetFullPath(sourcePath) && plan.SourceSize == sourceBytes.LongLength
          && plan.SourceSha256 == sourceBefore && plan.DestinationPath == Path.GetFullPath(destination),
            "Working-copy plan lost exact inspected source or fresh destination evidence.");
        var result = StoryLegacyOleReader.WriteWorkingCopy(plan);
        Require(result.SourcePath == plan.SourcePath && result.DestinationPath == plan.DestinationPath
          && result.Size == sourceBytes.LongLength && result.Sha256 == sourceBefore,
            "Working-copy result lost exact source, destination, size or hash evidence.");
        Require(File.ReadAllBytes(destination).AsSpan().SequenceEqual(sourceBytes) && Hash(destination) == sourceBefore
          && Hash(sourcePath) == sourceBefore,
            "Working-copy transaction changed its source or failed to preserve every unknown byte.");
        Reject(() => StoryLegacyOleReader.WriteWorkingCopy(plan));
        Require(Directory.EnumerateFiles(root, ".*.storycanvas-*.tmp").Count() == 0,
            "Successful or reused working-copy transaction left owned staging behind.");
    });
    Check("Legacy working-copy planning rejects forged evidence and unsafe destinations without output", () =>
    {
        var sourcePath = WriteFixture(AllocatedFixture()); var sourceBefore = Hash(sourcePath);
        var inventory = StoryLegacyOleReader.Inspect(sourcePath);
        var forgedInventory = inventory with { SourceSha256 = new string('0', 64) };
        Reject(() => StoryLegacyOleReader.PlanWorkingCopy(forgedInventory, Path.Combine(root, "forged.story")));

        var plannedDestination = Path.Combine(root, "planned-" + (++serial) + ".story");
        var plan = StoryLegacyOleReader.PlanWorkingCopy(inventory, plannedDestination);
        var forgedPlan = plan with { DestinationPath = Path.Combine(root, "substituted.story") };
        Reject(() => StoryLegacyOleReader.WriteWorkingCopy(forgedPlan));
        Reject(() => StoryLegacyOleReader.PlanWorkingCopy(inventory, sourcePath));
        Reject(() => StoryLegacyOleReader.PlanWorkingCopy(inventory, Path.Combine(root, "wrong.bin")));
        Reject(() => StoryLegacyOleReader.PlanWorkingCopy(inventory,
            Path.Combine(root, "missing-" + Guid.NewGuid().ToString("N"), "copy.story")));
        var existing = Path.Combine(root, "existing-" + (++serial) + ".story"); File.WriteAllText(existing, "marker");
        Reject(() => StoryLegacyOleReader.PlanWorkingCopy(inventory, existing));
        Require(File.ReadAllText(existing) == "marker" && Hash(sourcePath) == sourceBefore
          && !File.Exists(plannedDestination) && !File.Exists(Path.Combine(root, "forged.story"))
          && !File.Exists(Path.Combine(root, "substituted.story")),
            "Forged or unsafe working-copy rejection changed source, marker or destination state.");
    });
    Check("Legacy working-copy transaction rejects stale source and destination races and cleans staging", () =>
    {
        var stalePath = WriteFixture(AllocatedFixture());
        var staleInventory = StoryLegacyOleReader.Inspect(stalePath);
        var staleDestination = Path.Combine(root, "stale-copy-" + (++serial) + ".story");
        var stalePlan = StoryLegacyOleReader.PlanWorkingCopy(staleInventory, staleDestination);
        var changed = File.ReadAllBytes(stalePath); changed[2 * 512 + 10] ^= 0x5A; File.WriteAllBytes(stalePath, changed);
        var changedHash = Hash(stalePath); Reject(() => StoryLegacyOleReader.WriteWorkingCopy(stalePlan));
        Require(Hash(stalePath) == changedHash && !File.Exists(staleDestination),
            "Stale-source rejection changed the source or created a destination.");

        var racePath = WriteFixture(AllocatedFixture()); var raceBefore = Hash(racePath);
        var raceInventory = StoryLegacyOleReader.Inspect(racePath);
        var raceDestination = Path.Combine(root, "raced-copy-" + (++serial) + ".story");
        var racePlan = StoryLegacyOleReader.PlanWorkingCopy(raceInventory, raceDestination);
        File.WriteAllText(raceDestination, "destination-race");
        Reject(() => StoryLegacyOleReader.WriteWorkingCopy(racePlan));
        Require(File.ReadAllText(raceDestination) == "destination-race" && Hash(racePath) == raceBefore
          && Directory.EnumerateFiles(root, ".*.storycanvas-*.tmp").Count() == 0,
            "Destination-race rejection overwrote data, changed the source or left staging behind.");
    });
    Check("Legacy inspection rejects non-CFB, non-story and unsafe structural ownership without changing inputs", () =>
    {
        var badMagic = Fixture(); badMagic[0] = 0; var magicPath = WriteFixture(badMagic); var magicHash = Hash(magicPath); Reject(() => StoryLegacyOleReader.Inspect(magicPath)); Require(Hash(magicPath) == magicHash, "Bad-magic rejection changed input.");
        var badFat = Fixture(); BinaryPrimitives.WriteUInt32LittleEndian(badFat.AsSpan(1028), 0); var fatPath = WriteFixture(badFat); var fatHash = Hash(fatPath); Reject(() => StoryLegacyOleReader.Inspect(fatPath)); Require(Hash(fatPath) == fatHash, "Bad-FAT rejection changed input.");
        var streamChild = Fixture(); BinaryPrimitives.WriteUInt32LittleEndian(streamChild.AsSpan(512 + 128 + 76), 1); var childPath = WriteFixture(streamChild); var childHash = Hash(childPath); Reject(() => StoryLegacyOleReader.Inspect(childPath)); Require(Hash(childPath) == childHash, "Directory-cycle rejection changed input.");
        var unreachable = Fixture(); BinaryPrimitives.WriteUInt32LittleEndian(unreachable.AsSpan(512 + 76), 0xFFFFFFFF); var unreachablePath = WriteFixture(unreachable); var unreachableHash = Hash(unreachablePath); Reject(() => StoryLegacyOleReader.Inspect(unreachablePath)); Require(Hash(unreachablePath) == unreachableHash, "Unreachable-entry rejection changed input.");
        var excessiveSize = Fixture(); BinaryPrimitives.WriteUInt64LittleEndian(excessiveSize.AsSpan(512 + 128 + 120), 1537); var sizePath = WriteFixture(excessiveSize); var sizeHash = Hash(sizePath); Reject(() => StoryLegacyOleReader.Inspect(sizePath)); Require(Hash(sizePath) == sizeHash, "Declared-size rejection changed input.");
        var badShift = Fixture(); BinaryPrimitives.WriteUInt16LittleEndian(badShift.AsSpan(30), 10); var shiftPath = WriteFixture(badShift); var shiftHash = Hash(shiftPath); Reject(() => StoryLegacyOleReader.Inspect(shiftPath)); Require(Hash(shiftPath) == shiftHash, "Sector-shift rejection changed input.");
        var wrongExtension = WriteFixture(Fixture(), ".bin"); Reject(() => StoryLegacyOleReader.Inspect(wrongExtension));
        Require(Directory.EnumerateFiles(root).All(file => Path.GetExtension(file) is ".story" or ".bin"), "Inspection created an unexpected output file.");
    });
    Check("Allocation inspection rejects short, cyclic, overlapping, undersized-root and orphan chains atomically", () =>
    {
        const int fatOffset = 12 * 512, miniFatOffset = 11 * 512, regularEntry = 512 + 128;
        void RejectUnchanged(byte[] bytes, string message)
        {
            var path = WriteFixture(bytes); var before = Hash(path); Reject(() => StoryLegacyOleReader.Inspect(path)); Require(Hash(path) == before, message);
        }
        var shortRegular = AllocatedFixture(); BinaryPrimitives.WriteUInt32LittleEndian(shortRegular.AsSpan(fatOffset + 4 * 4), 0xFFFFFFFE); RejectUnchanged(shortRegular, "Short regular-chain rejection changed input.");
        var miniCycle = AllocatedFixture(); BinaryPrimitives.WriteUInt32LittleEndian(miniCycle.AsSpan(miniFatOffset + 4), 0); RejectUnchanged(miniCycle, "Mini-chain cycle rejection changed input.");
        var miniOverlap = AllocatedFixture(); BinaryPrimitives.WriteUInt32LittleEndian(miniOverlap.AsSpan(regularEntry + 116), 0); BinaryPrimitives.WriteUInt64LittleEndian(miniOverlap.AsSpan(regularEntry + 120), 65); RejectUnchanged(miniOverlap, "Mini-sector overlap rejection changed input.");
        var shortRoot = AllocatedFixture(); BinaryPrimitives.WriteUInt64LittleEndian(shortRoot.AsSpan(512 + 120), 64); RejectUnchanged(shortRoot, "Root mini-stream capacity rejection changed input.");
        var aggregateRead = AllocatedFixture(); BinaryPrimitives.WriteUInt64LittleEndian(aggregateRead.AsSpan(512 + 2 * 128 + 120), 3000); RejectUnchanged(aggregateRead, "Aggregate fingerprint-read bound rejection changed input.");
        var orphan = AllocatedFixture(); BinaryPrimitives.WriteUInt32LittleEndian(orphan.AsSpan(regularEntry + 116), 0xFFFFFFFE); BinaryPrimitives.WriteUInt64LittleEndian(orphan.AsSpan(regularEntry + 120), 0); RejectUnchanged(orphan, "Orphan physical-sector rejection changed input.");
    });
}
finally
{
    var report = JsonSerializer.Serialize(new { passed = cases.Count - failures, failed = failures, cases }, new JsonSerializerOptions { WriteIndented = true });
    Console.WriteLine(report);
    try { Directory.Delete(root, true); } catch { }
}
return failures == 0 ? 0 : 1;
