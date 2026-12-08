using System.Buffers.Binary;
using System.Security.Cryptography;

namespace TramaRamo.Core;

public enum StoryWindowsArchitecture
{
    X64,
    Arm64
}

public sealed record StoryWindowsExecutableArchitectureEvidence(
    string RelativePath,
    long Size,
    string Sha256,
    ushort MachineCode,
    StoryWindowsArchitecture Architecture);

public static partial class StoryStandaloneRelease
{
    /// <summary>
    /// Reads only the bounded PE headers of the exact inventoried entry point.
    /// It does not load, map or execute the application.
    /// </summary>
    public static StoryWindowsExecutableArchitectureEvidence InspectWindowsEntrypointArchitecture(
        StoryStandaloneReleaseInventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        VerifyCurrentInventory(inventory);
        var declared = inventory.Files.Single(file => file.RelativePath == inventory.EntryPoint);
        if (declared.Size is < 70 or > 256L * 1024 * 1024)
            throw new InvalidDataException("The TramaRamo entry point is outside the supported PE size boundary.");
        var path = Path.Combine(inventory.SourceDirectory, declared.RelativePath);
        var headerLength = (int)Math.Min(declared.Size, 1024 * 1024);
        var header = new byte[headerLength];
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != declared.Size) throw new IOException("The TramaRamo entry point changed before PE inspection.");
            stream.ReadExactly(header);
        }
        if (header[0] != (byte)'M' || header[1] != (byte)'Z')
            throw new InvalidDataException("The TramaRamo entry point has no DOS/PE signature.");
        var peOffset = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(0x3C, 4));
        if (peOffset < 0x40 || peOffset > header.Length - 6)
            throw new InvalidDataException("The TramaRamo entry point PE header offset is outside the bounded header window.");
        if (!header.AsSpan(peOffset, 4).SequenceEqual(new byte[] { (byte)'P', (byte)'E', 0, 0 }))
            throw new InvalidDataException("The TramaRamo entry point has no canonical PE signature.");
        var machine = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(peOffset + 4, 2));
        var architecture = machine switch
        {
            0x8664 => StoryWindowsArchitecture.X64,
            0xAA64 => StoryWindowsArchitecture.Arm64,
            _ => throw new NotSupportedException("The TramaRamo entry point PE machine is not a supported x64 or ARM64 target.")
        };

        byte[] currentHash;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, FileOptions.SequentialScan))
        {
            if (stream.Length != declared.Size) throw new IOException("The TramaRamo entry point changed during PE inspection.");
            currentHash = SHA256.HashData(stream);
        }
        if (!CryptographicOperations.FixedTimeEquals(currentHash, Convert.FromHexString(declared.Sha256)))
            throw new IOException("The TramaRamo entry point hash changed during PE inspection.");
        VerifyCurrentInventory(inventory);
        return new StoryWindowsExecutableArchitectureEvidence(declared.RelativePath, declared.Size,
            declared.Sha256, machine, architecture);
    }
}
