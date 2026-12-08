using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using TramaRamo.Core;

var root = Path.Combine(Path.GetTempPath(), "StoryCanvasSaveChecks", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var checks = new List<object>();
var failures = 0;
void Check(string name, Action test)
{
    try { test(); checks.Add(new { name, passed = true }); }
    catch (Exception error) { failures++; checks.Add(new { name, passed = false, detail = error.ToString() }); }
}
void Require(bool value, string message) { if (!value) throw new Exception(message); }
string Hash(string file) { using var input = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(input)); }
var source = Path.Combine(root, "original.story");
using (var archive = ZipFile.Open(source, ZipArchiveMode.Create))
{
    var entry = archive.CreateEntry("story/story.xml"); using var writer = new StreamWriter(entry.Open()); writer.Write("<story original='true'/>");
}
var sourceHash = Hash(source);

Check("Cleanup sharing violation cannot replace the primary exception or its stack", () =>
{
    var primary = new IOException("Primary rename failure", unchecked((int)0x80070020));
    var cleanup = new IOException("Cleanup sharing failure", unchecked((int)0x80070020));
    var ownedPath = Path.Combine(root, "owned.tmp"); var calls = 0;
    try
    {
        try { throw primary; }
        finally { PreservingZip.CleanupOwnedTemporary(ownedPath, path => { calls++; Require(path == ownedPath, "Wrong cleanup target"); throw cleanup; }); }
    }
    catch (IOException observed)
    {
        Require(ReferenceEquals(observed, primary), "Cleanup replaced the primary error");
        Require(observed.StackTrace != null, "Primary stack was lost");
        Require(calls == 1, "Cleanup unexpectedly retried"); return;
    }
    throw new Exception("Primary exception was swallowed");
});
Check("Access-denied cleanup does not mask an unrelated write failure", () =>
{
    var primary = new InvalidDataException("Primary archive failure");
    try
    {
        try { throw primary; }
        finally { PreservingZip.CleanupOwnedTemporary(Path.Combine(root, "owned.tmp"), _ => throw new UnauthorizedAccessException("Denied")); }
    }
    catch (InvalidDataException observed) { Require(ReferenceEquals(observed, primary), "Wrong primary error"); return; }
    throw new Exception("Primary exception was swallowed");
});
Check("Successful cleanup and absent temporary files are harmless", () =>
{
    var path = Path.Combine(root, "delete-me.tmp"); File.WriteAllText(path, "owned");
    PreservingZip.CleanupOwnedTemporary(path, File.Delete); Require(!File.Exists(path), "Owned temporary remains");
    PreservingZip.CleanupOwnedTemporary(path, File.Delete);
    Require(Hash(source) == sourceHash, "Source changed during cleanup");
});
Check("Cleanup does not hide programming errors", () =>
{
    var sentinel = new InvalidOperationException("Unexpected programming error");
    try { PreservingZip.CleanupOwnedTemporary("owned", _ => throw sentinel); }
    catch (InvalidOperationException observed) { Require(ReferenceEquals(observed, sentinel), "Wrong error"); return; }
    throw new Exception("Unexpected error was suppressed");
});
Check("Cleanup never deletes a path that this save did not create", () =>
{
    var path=Path.Combine(root,"pre-existing.tmp"); File.WriteAllText(path,"pre-existing",System.Text.Encoding.UTF8); var calls=0;
    PreservingZip.CleanupOwnedTemporary(path,false,p=>{calls++;File.Delete(p);});
    Require(calls==0 && File.ReadAllText(path,System.Text.Encoding.UTF8)=="pre-existing","Cleanup deleted an unowned path");
    PreservingZip.CleanupOwnedTemporary(path,true,File.Delete); Require(!File.Exists(path),"Owned cleanup did not run");
});
Check("Actual package copy preserves original bytes and removes owned temporary files", () =>
{
    var copy = Path.Combine(root, "copy.story"); PreservingZip.WriteCopy(source, copy, new Dictionary<string, byte[]>());
    Require(Hash(copy) == sourceHash && Hash(source) == sourceHash, "No-change copy differs");
    Require(!Directory.EnumerateFiles(root, "*.tmp").Any(), "Temporary leaked after success");
});
Check("Actual failed destination promotion preserves the destination and source", () =>
{
    var directoryDestination = Path.Combine(root, "directory-destination.story"); Directory.CreateDirectory(directoryDestination);
    try { PreservingZip.WriteCopy(source, directoryDestination, new Dictionary<string, byte[]>(), true); }
    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
    {
        Require(Directory.Exists(directoryDestination) && Hash(source) == sourceHash, "Failure changed existing data");
        Require(!Directory.EnumerateFiles(root, "*.tmp").Any(), "Failed promotion leaked an unlocked temporary"); return;
    }
    throw new Exception("Invalid promotion unexpectedly succeeded");
});
var windowsSharingExecuted = OperatingSystem.IsWindows();
if (windowsSharingExecuted)
{
    Check("Real Windows temporary-file lock preserves the primary failure and permits later cleanup", () =>
    {
        var temporary = Path.Combine(root, "locked-owned.tmp"); File.WriteAllText(temporary, "owned", System.Text.Encoding.UTF8);
        var primary = new IOException("Original save failure"); var observed = false;
        using (var locked = new FileStream(temporary, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try
            {
                try { throw primary; }
                finally { PreservingZip.CleanupOwnedTemporary(temporary, File.Delete); }
            }
            catch (IOException error) { Require(ReferenceEquals(error, primary), "Real lock replaced the primary failure"); observed = true; }
            Require(observed && File.Exists(temporary), "Locked temporary was not retained for later cleanup");
        }
        PreservingZip.CleanupOwnedTemporary(temporary, File.Delete);
        Require(!File.Exists(temporary) && Hash(source) == sourceHash, "Unlocked cleanup failed or changed source");
    });
    Check("Windows destination sharing violation keeps source/destination intact and permits retry", () =>
    {
        var destination = Path.Combine(root, "locked-destination.story"); File.WriteAllText(destination, "existing destination");
        var destinationHash = Hash(destination); var rejected = false;
        using (var locked = new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            try { PreservingZip.WriteCopy(source, destination, new Dictionary<string, byte[]>(), true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                var code = error.HResult & 0xffff;
                // MoveFileEx may return access denied (5) when replacing a
                // destination whose open handle denies delete sharing.
                Require(code is 5 or 32 or 33, "Expected Windows access/sharing/locking rejection"); rejected = true;
            }
            Require(rejected && Hash(destination) == destinationHash && Hash(source) == sourceHash, "Lock rejection lost data");
        }
        PreservingZip.WriteCopy(source, destination, new Dictionary<string, byte[]>(), true);
        Require(Hash(destination) == sourceHash, "Retry after releasing lock failed");
        Require(!Directory.EnumerateFiles(root, "*.tmp").Any(), "Temporary leaked after lock/retry");
    });
}
Console.WriteLine(JsonSerializer.Serialize(new { timestamp_utc = DateTimeOffset.UtcNow, passed = checks.Count - failures, failed = failures,
    windows_sharing_executed = windowsSharingExecuted, check_assembly_sha256 = Hash(typeof(PreservingZip).Assembly.Location), checks,
    limitations = windowsSharingExecuted ? "Uses a real destination lock and deterministic cleanup faults; it does not certify every cloud sync provider." : "Windows sharing semantics were not executed on this operating system." }, new JsonSerializerOptions { WriteIndented = true }));
// These are synthetic owned fixtures only. Keep failures for diagnosis.
if (failures == 0)
{
    var allowed = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "StoryCanvasSaveChecks")) + Path.DirectorySeparatorChar;
    if (!Path.GetFullPath(root).StartsWith(allowed, StringComparison.OrdinalIgnoreCase)) throw new IOException("Cleanup root escaped the named temporary directory.");
    Directory.Delete(root, recursive: true);
}
return failures == 0 ? 0 : 1;
