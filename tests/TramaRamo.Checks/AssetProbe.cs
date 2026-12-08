using System.Security.Cryptography;
using System.Text.Json;
using TramaRamo.Core;

static class AssetProbe
{
    public static int Run(string[] args)
    {
        var source = Path.GetFullPath(args[0]);
        var asset = args[1];
        var expectedMd5 = args[2];
        var report = Path.GetFullPath(args[3]);
        string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
        var original = Hash(source);
        var bytes = StoryProject.Open(source).GetMediaBytes(asset);
        var actualMd5 = bytes is null ? null : Convert.ToHexString(MD5.HashData(bytes));
        var unchanged = Hash(source) == original;
        var passed = bytes is not null && actualMd5!.Equals(expectedMd5, StringComparison.OrdinalIgnoreCase) && unchanged;
        var result = new
        {
            timestamp_utc = DateTimeOffset.UtcNow,
            source,
            asset,
            status = passed ? "passed" : "failed",
            bytes_resolved = bytes is not null,
            size_bytes = bytes?.Length,
            expected_md5 = expectedMd5,
            actual_md5 = actualMd5,
            sha256 = bytes is null ? null : Convert.ToHexString(SHA256.HashData(bytes)),
            original_sha256 = original,
            source_unchanged = unchanged,
            core_assembly_sha256 = Hash(typeof(StoryProject).Assembly.Location),
            preview_validation = "native codec preview QA pending; this probe verifies bytes only"
        };
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.WriteAllText(report, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine($"{result.status}: {asset}; {bytes?.Length ?? 0} bytes; MD5={actualMd5}; source unchanged={unchanged}");
        return passed ? 0 : 1;
    }
}
