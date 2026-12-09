using System.Security.Cryptography;
using TramaRamo.Core;

if (args.Length != 0)
{
    if (args[0] == "--inspect" && args.Length == 3)
    {
        var inventory = StoryStandaloneRelease.CaptureInventory(args[1], args[2]);
        var deployment = StoryStandaloneRelease.InspectWindowsDeployment(inventory);
        var policy = StoryStandaloneRelease.CreateInstallerPolicyPlan(inventory);
        var security = StoryStandaloneRelease.ReviewFrameworkDependentPayload(inventory);
        StoryReleaseDependencyEvidence? dependencies = security.Passed
            ? StoryStandaloneRelease.InspectFrameworkDependentDependencies(inventory)
            : null;
        StoryReleaseSbomEvidence? sbom = dependencies != null
            ? StoryStandaloneRelease.CreateClosedSbomEvidence(inventory)
            : null;
        StoryWindowsExecutableArchitectureEvidence? architecture = sbom != null
            ? StoryStandaloneRelease.InspectWindowsEntrypointArchitecture(inventory)
            : null;
        StoryRuntimePrerequisitePlan? runtimePrerequisite = architecture != null
            ? StoryStandaloneRelease.CreateRuntimePrerequisitePlan(inventory)
            : null;
        StoryReleaseRidNativeAbsenceEvidence? nativeAbsence = runtimePrerequisite != null
            ? StoryStandaloneRelease.ProveFrameworkDependentNativeAbsence(inventory)
            : null;
        var report = new
        {
            status = security.Passed && dependencies != null && sbom != null
                && architecture != null && runtimePrerequisite != null && nativeAbsence != null ? "passed" : "failed",
            inventory,
            deployment,
            installerPolicy = policy,
            security,
            dependencies,
            sbom,
            architecture,
            runtimePrerequisite,
            nativeAbsence,
            limitations = new[]
            {
                "Read-only framework-dependent payload, closed first-party SBOM/license-scope, PE architecture and non-authoring runtime-prerequisite evidence only; this is not installer, signature, malware, vulnerability or release acceptance.",
                "Native-absence evidence is closed to exactly zero declared runtime-target assets and zero published runtimes-tree files; any nonzero native surface requires a separate binary architecture/provenance contract.",
                "Runtime prerequisite evidence does not probe the current machine, download or run a runtime package, grant bootstrapper authoring, or prove consent/offline/cancel/failure/reboot/install behavior.",
                "C# compilation, actual app launch, Windows installer behavior, Authenticode/timestamp trust and final report-to-binary binding remain separate gates."
            }
        };
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        return security.Passed && dependencies != null && sbom != null
            && architecture != null && runtimePrerequisite != null && nativeAbsence != null ? 0 : 1;
    }
    if (args[0] == "--inspect-installer-plan" && args.Length == 6)
    {
        var inventory = StoryStandaloneRelease.CaptureInventory(args[1], args[2]);
        _ = StoryStandaloneRelease.ProveFrameworkDependentNativeAbsence(inventory);
        var productCode = Guid.ParseExact(args[3], "D");
        var packageCode = Guid.ParseExact(args[4], "D");
        var plan = StoryStandaloneRelease.CreateInstallerComponentPlan(inventory, productCode, packageCode);
        var manifest = StoryStandaloneRelease.RenderInstallerComponentManifest(plan);
        var identityHistory = StoryStandaloneRelease.InspectInstallerIdentityLedger(plan, args[5]);
        var report = new
        {
            status = "planning-only-not-wix-or-msi",
            componentPlan = plan,
            componentManifest = manifest,
            identityHistory,
            limitations = new[]
            {
                "This command reviews explicit installer identities and renders an abstract component manifest in memory; it does not generate GUIDs, create WiX/MSI/bootstrapper bytes, sign or install software.",
                "The caller owns ledger completeness/provenance and must retain its exact reviewed hash; actual install, repair, upgrade, rollback and uninstall behavior remain Windows gates."
            }
        };
        Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    throw new ArgumentException("Use --inspect <published-directory> <three-part-version> or --inspect-installer-plan <published-directory> <three-part-version> <product-code> <package-code> <identity-ledger-json>.");
}

var root = Path.Combine(Path.GetTempPath(), "StoryCanvas-ReleaseInventory-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
var failures = 0;
var passed = 0;
void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
void Reject(Action action) { try { action(); } catch { return; } throw new InvalidOperationException("Expected rejection."); }
void Check(string name, Action action)
{
    try { action(); passed++; Console.WriteLine("PASS " + name); }
    catch (Exception error) { failures++; Console.Error.WriteLine("FAIL " + name + ": " + error.Message); }
}
string Folder(string name)
{
    var path = Path.Combine(root, name); Directory.CreateDirectory(path); return path;
}
void Write(string folder, string relative, params byte[] bytes)
{
    var path = Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));
    Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, bytes);
}
string Hash(params byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
byte[] PortableExecutable(ushort machine)
{
    var bytes = new byte[128];
    bytes[0] = (byte)'M'; bytes[1] = (byte)'Z';
    System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x3C, 4), 0x40);
    bytes[0x40] = (byte)'P'; bytes[0x41] = (byte)'E';
    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(0x44, 2), machine);
    return bytes;
}
void RuntimeConfig(string folder, string body) => File.WriteAllText(Path.Combine(folder, "TramaRamo.runtimeconfig.json"), body, new System.Text.UTF8Encoding(false));
void DependencyConfig(string folder, string body) => File.WriteAllText(Path.Combine(folder, "TramaRamo.deps.json"), body, new System.Text.UTF8Encoding(false));
const string ClosedDependencies = """{"runtimeTarget":{"name":".NETCoreApp,Version=v10.0"},"targets":{".NETCoreApp,Version=v10.0":{"TramaRamo/0.24.0":{"dependencies":{"TramaRamo.Core":"0.24.0"},"runtime":{"TramaRamo.dll":{}}},"TramaRamo.Core/0.24.0":{"runtime":{"TramaRamo.Core.dll":{}}}}},"libraries":{"TramaRamo/0.24.0":{"type":"project","serviceable":false,"sha512":""},"TramaRamo.Core/0.24.0":{"type":"project","serviceable":false,"sha512":""}}}""";

Check("Exact deterministic release evidence and current verification", () =>
{
    var folder = Folder("valid");
    Write(folder, "TramaRamo.exe", 1, 2, 3);
    Write(folder, "TramaRamo.dll", 4, 5);
    Write(folder, "runtimes/win-x64/native/helper.dll", 6);
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    Require(inventory is { ProductName: "TramaRamo", ProductVersion: "0.24.0", EntryPoint: "TramaRamo.exe", FileCount: 3, TotalBytes: 6 }, "Release summary changed.");
    Require(inventory.Files.Select(file => file.RelativePath).SequenceEqual(new[] { "TramaRamo.dll", "TramaRamo.exe", "runtimes/win-x64/native/helper.dll" }), "Release paths are not ordinal and deterministic.");
    Require(inventory.Files.Single(file => file.RelativePath == "TramaRamo.exe") is { Size: 3 } executable && executable.Sha256 == Hash(1, 2, 3), "Entrypoint evidence changed.");
    Require(inventory.InventorySha256.Length == 64 && StoryStandaloneRelease.VerifyCurrentInventory(inventory).InventorySha256 == inventory.InventorySha256, "Current verification changed evidence.");
});

Check("Version, root, entrypoint and path collisions reject", () =>
{
    var missing = Folder("missing-entry"); Write(missing, "Other.exe", 1);
    Reject(() => StoryStandaloneRelease.CaptureInventory(missing, "0.24.0"));
    Reject(() => StoryStandaloneRelease.CaptureInventory(Path.GetPathRoot(root)!, "0.24.0"));
    var version = Folder("version"); Write(version, "TramaRamo.exe", 1);
    Reject(() => StoryStandaloneRelease.CaptureInventory(version, "00.24.0"));
    Reject(() => StoryStandaloneRelease.CaptureInventory(version, "0.24"));
    var collision = Folder("collision"); Write(collision, "TramaRamo.exe", 1); Write(collision, "tramaramo.EXE", 2);
    if (Directory.GetFiles(collision).Length == 2)
        Reject(() => StoryStandaloneRelease.CaptureInventory(collision, "0.24.0"));
});

Check("Forged and changed inventories reject without altering payload", () =>
{
    var folder = Folder("changed"); Write(folder, "TramaRamo.exe", 9); Write(folder, "TramaRamo.dll", 8);
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var forged = inventory with { InventorySha256 = new string('0', 64) };
    Reject(() => StoryStandaloneRelease.VerifyCurrentInventory(forged));
    File.WriteAllBytes(Path.Combine(folder, "TramaRamo.dll"), new byte[] { 7, 6 });
    Reject(() => StoryStandaloneRelease.VerifyCurrentInventory(inventory));
    Require(File.ReadAllBytes(Path.Combine(folder, "TramaRamo.exe")).SequenceEqual(new byte[] { 9 }), "Inventory altered the entrypoint.");
});

Check("Symbolic links reject when the platform supports them", () =>
{
    var folder = Folder("link"); Write(folder, "TramaRamo.exe", 1);
    var outside = Path.Combine(root, "outside.dll"); File.WriteAllBytes(outside, new byte[] { 2 });
    var link = Path.Combine(folder, "linked.dll");
    try { File.CreateSymbolicLink(link, outside); }
    catch (Exception error) when (error is PlatformNotSupportedException or UnauthorizedAccessException or IOException) { return; }
    Reject(() => StoryStandaloneRelease.CaptureInventory(folder, "0.24.0"));
});

Check("A linked folder above the release still rejects; only the macOS system links are trusted", () =>
{
    var real = Folder("linked-ancestor-real"); var payload = Path.Combine(real, "app"); Directory.CreateDirectory(payload);
    Write(payload, "TramaRamo.exe", 1);
    var linkedParent = Path.Combine(root, "linked-ancestor");
    var made = true;
    try { Directory.CreateSymbolicLink(linkedParent, real); }
    catch (Exception error) when (error is PlatformNotSupportedException or UnauthorizedAccessException or IOException) { made = false; }
    if (made) Reject(() => StoryStandaloneRelease.CaptureInventory(Path.Combine(linkedParent, "app"), "0.24.0"));
    if (OperatingSystem.IsMacOS())
    {
        // /tmp is Apple's link to /private/tmp: a release folder below it is accepted.
        var underTmp = Path.Combine("/tmp", "StoryCanvas-ReleaseInventory-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(underTmp);
        try
        {
            Write(underTmp, "TramaRamo.exe", 1);
            Require(StoryStandaloneRelease.CaptureInventory(underTmp, "0.24.0").Files.Count == 1, "A release folder below /tmp was not inventoried.");
        }
        finally { Directory.Delete(underTmp, true); }
    }
});

Check("Framework-dependent Windows Desktop runtime evidence is exact", () =>
{
    var folder = Folder("framework-dependent"); Write(folder, "TramaRamo.exe", 1);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.1"}],"configProperties":{"System.GC.Server":false}}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var evidence = StoryStandaloneRelease.InspectWindowsDeployment(inventory);
    Require(evidence is { Kind: StoryWindowsDeploymentKind.FrameworkDependent, TargetFramework: "net10.0", RuntimeConfigPath: "TramaRamo.runtimeconfig.json", RequiresWindowsDesktopRuntime: true }, "Framework-dependent classification changed.");
    Require(evidence.Frameworks.Select(item => item.Name).SequenceEqual(new[] { "Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App" }) && evidence.RuntimeConfigSha256 == inventory.Files.Single(file => file.RelativePath == evidence.RuntimeConfigPath).Sha256, "Runtime evidence order or hash changed.");
});

Check("Self-contained declarations do not claim a runtime prerequisite", () =>
{
    var folder = Folder("self-contained"); Write(folder, "TramaRamo.exe", 1);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0-windows","includedFrameworks":[{"name":"Microsoft.WindowsDesktop.App","version":"10.0.2"},{"name":"Microsoft.NETCore.App","version":"10.0.2"}]}}""");
    var evidence = StoryStandaloneRelease.InspectWindowsDeployment(StoryStandaloneRelease.CaptureInventory(folder, "0.24.0"));
    Require(evidence is { Kind: StoryWindowsDeploymentKind.SelfContained, RequiresWindowsDesktopRuntime: false }, "Self-contained classification changed.");
});

Check("Exact entrypoint PE architecture evidence supports x64 and ARM64 without loading code", () =>
{
    var x64Folder = Folder("pe-x64"); Write(x64Folder, "TramaRamo.exe", PortableExecutable(0x8664));
    var x64Inventory = StoryStandaloneRelease.CaptureInventory(x64Folder, "0.24.0");
    var x64 = StoryStandaloneRelease.InspectWindowsEntrypointArchitecture(x64Inventory);
    Require(x64 is { RelativePath: "TramaRamo.exe", MachineCode: 0x8664, Architecture: StoryWindowsArchitecture.X64 }
        && x64.Size == 128 && x64.Sha256 == x64Inventory.Files.Single().Sha256, "x64 PE architecture evidence changed.");
    var armFolder = Folder("pe-arm64"); Write(armFolder, "TramaRamo.exe", PortableExecutable(0xAA64));
    var arm = StoryStandaloneRelease.InspectWindowsEntrypointArchitecture(StoryStandaloneRelease.CaptureInventory(armFolder, "0.24.0"));
    Require(arm is { MachineCode: 0xAA64, Architecture: StoryWindowsArchitecture.Arm64 }, "ARM64 PE architecture evidence changed.");
});

Check("Malformed and unsupported entrypoint PE architecture rejects without execution", () =>
{
    var malformed = Folder("pe-malformed"); Write(malformed, "TramaRamo.exe", new byte[128]);
    Reject(() => StoryStandaloneRelease.InspectWindowsEntrypointArchitecture(StoryStandaloneRelease.CaptureInventory(malformed, "0.24.0")));
    var unsupported = Folder("pe-unsupported"); Write(unsupported, "TramaRamo.exe", PortableExecutable(0x014C));
    Reject(() => StoryStandaloneRelease.InspectWindowsEntrypointArchitecture(StoryStandaloneRelease.CaptureInventory(unsupported, "0.24.0")));
});

Check("Runtime prerequisite plan binds exact framework versions and PE architecture without acquisition", () =>
{
    var folder = Folder("runtime-prerequisite"); Write(folder, "TramaRamo.exe", PortableExecutable(0x8664)); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0-windows","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.2"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.3"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var plan = StoryStandaloneRelease.CreateRuntimePrerequisitePlan(inventory);
    Require(plan is
    {
        Architecture: StoryWindowsArchitecture.X64,
        DeploymentKind: StoryWindowsDeploymentKind.FrameworkDependent,
        RequiredWindowsDesktopVersion: "10.0.3",
        RequiresExternalWindowsDesktopRuntime: true,
        AllowUnattendedNetworkAcquisition: false,
        RequireExplicitUserConsentBeforeOfficialDownload: true,
        RequireOfflinePackageHashAndSignatureEvidence: true,
        BundleAuthoringAllowed: false
    } && plan.RequiredFrameworks.Select(item => item.Name).SequenceEqual(new[] { "Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App" })
        && plan.PayloadInventorySha256 == inventory.InventorySha256, "Runtime prerequisite closed input plan changed.");
    Require(StoryStandaloneRelease.VerifyCurrentRuntimePrerequisitePlan(plan).BlockingReason == plan.BlockingReason, "Current runtime prerequisite plan did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentRuntimePrerequisitePlan(plan with { BundleAuthoringAllowed = true }));

    var report = Path.Combine(root, "installed-runtimes.json");
    File.WriteAllText(report, $$"""{"schema":"storycanvas-installed-runtime-evidence-v1","observed_utc":"2026-11-24T01:00:00Z","collector":"Explicit Windows runtime collector","collector_sha256":"{{new string('A', 64)}}","architecture":"X64","runtimes":[{"name":"Microsoft.NETCore.App","version":"10.0.2","architecture":"X64"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.3","architecture":"X64"}]}""", new System.Text.UTF8Encoding(false));
    var installed = StoryStandaloneRelease.InspectInstalledRuntimeEvidence(plan, report, DateTimeOffset.Parse("2026-11-25T01:00:00Z"));
    Require(installed is { Architecture: StoryWindowsArchitecture.X64, ExactRequirementsSatisfied: true }
        && installed.MissingExactRequirements.Count == 0 && installed.Runtimes.Count == 2, "Exact installed-runtime evidence changed.");
    Require(StoryStandaloneRelease.VerifyCurrentInstalledRuntimeEvidence(installed).ReportSha256 == installed.ReportSha256, "Current installed-runtime evidence did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentInstalledRuntimeEvidence(installed with { ExactRequirementsSatisfied = false }));

    var missingReport = Path.Combine(root, "installed-runtimes-missing.json");
    File.WriteAllText(missingReport, File.ReadAllText(report, System.Text.Encoding.UTF8).Replace(",{\"name\":\"Microsoft.WindowsDesktop.App\",\"version\":\"10.0.3\",\"architecture\":\"X64\"}", "", StringComparison.Ordinal), new System.Text.UTF8Encoding(false));
    var missing = StoryStandaloneRelease.InspectInstalledRuntimeEvidence(plan, missingReport, DateTimeOffset.Parse("2026-11-25T01:00:00Z"));
    Require(!missing.ExactRequirementsSatisfied && missing.MissingExactRequirements.Single().Name == "Microsoft.WindowsDesktop.App", "Missing exact runtime requirement was not retained.");

    var package = Path.Combine(root, "windowsdesktop-runtime-10.0.3-win-x64.exe"); File.WriteAllBytes(package, new byte[] { 7, 8, 9 });
    var packageReport = Path.Combine(root, "offline-runtime-package.json");
    File.WriteAllText(packageReport, $$"""{"schema":"storycanvas-offline-runtime-package-evidence-v1","observed_utc":"2026-11-24T01:00:00Z","package_file_name":"windowsdesktop-runtime-10.0.3-win-x64.exe","package_sha256":"{{Hash(7, 8, 9)}}","framework_name":"Microsoft.WindowsDesktop.App","version":"10.0.3","architecture":"X64","source_kind":"offline-user-supplied","acquisition_consent_recorded":true,"authenticode_status":"Valid","signer_subject":"Microsoft Corporation","timestamp_present":true,"signtool_policy":"pa-all","signtool_exit_code":0}""", new System.Text.UTF8Encoding(false));
    var packageEvidence = StoryStandaloneRelease.InspectOfflineRuntimePackageEvidence(plan, package,
        "Microsoft Corporation", packageReport, DateTimeOffset.Parse("2026-11-25T01:00:00Z"));
    Require(packageEvidence is { Version: "10.0.3", Architecture: StoryWindowsArchitecture.X64,
        AcquisitionConsentRecorded: true, AuthenticodeValid: true, TimestampPresent: true, SigntoolPolicyAllPassed: true }
        && packageEvidence.PackageSha256 == Hash(7, 8, 9), "Offline runtime package evidence changed.");
    Require(StoryStandaloneRelease.VerifyCurrentOfflineRuntimePackageEvidence(packageEvidence).ReportSha256 == packageEvidence.ReportSha256, "Current offline runtime package evidence did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentOfflineRuntimePackageEvidence(packageEvidence with { AuthenticodeValid = false }));
    var readiness = StoryStandaloneRelease.CreateRuntimePrerequisiteReadiness(plan, installed, packageEvidence);
    Require(readiness is
    {
        Architecture: StoryWindowsArchitecture.X64,
        RequiredWindowsDesktopVersion: "10.0.3",
        CurrentMachineExactRuntimeSatisfied: true,
        RuntimeInstallRequired: false,
        OfflinePackageEvidencePassed: true,
        BootstrapperAuthoringAllowed: false
    } && readiness.BlockingGates.Count == 4 && readiness.OfflinePackageSha256 == packageEvidence.PackageSha256,
        "Runtime readiness review weakened a remaining bootstrapper gate.");
    Require(StoryStandaloneRelease.VerifyCurrentRuntimePrerequisiteReadiness(readiness).BlockingGates.SequenceEqual(readiness.BlockingGates), "Current runtime readiness review did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentRuntimePrerequisiteReadiness(readiness with { BootstrapperAuthoringAllowed = true }));
});

Check("Closed framework-dependent payload proves zero RID-native surface", () =>
{
    var folder = Folder("native-absence");
    Write(folder, "TramaRamo.exe", PortableExecutable(0x8664));
    Write(folder, "TramaRamo.dll", 2);
    Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0-windows","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.2"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.3"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var evidence = StoryStandaloneRelease.ProveFrameworkDependentNativeAbsence(inventory);
    Require(evidence is
    {
        RuntimeIdentifier: null,
        EntrypointArchitecture: StoryWindowsArchitecture.X64,
        DistributedManagedAssemblyCount: 2,
        DeclaredRuntimeTargetAssetCount: 0,
        PublishedRuntimeTreeFileCount: 0,
        NativeAssetsAbsent: true
    } && evidence.PayloadInventorySha256 == inventory.InventorySha256,
        "The closed zero-native evidence changed.");
    Require(StoryStandaloneRelease.VerifyCurrentFrameworkDependentNativeAbsence(evidence) == evidence,
        "Current zero-native evidence did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentFrameworkDependentNativeAbsence(evidence with { NativeAssetsAbsent = false }));

    var ridFolder = Folder("native-absence-rid");
    Write(ridFolder, "TramaRamo.exe", PortableExecutable(0x8664));
    Write(ridFolder, "TramaRamo.dll", 2);
    Write(ridFolder, "TramaRamo.Core.dll", 3);
    DependencyConfig(ridFolder, ClosedDependencies.Replace(".NETCoreApp,Version=v10.0", ".NETCoreApp,Version=v10.0/win-x64", StringComparison.Ordinal));
    RuntimeConfig(ridFolder, """{"runtimeOptions":{"tfm":"net10.0-windows","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.2"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.3"}]}}""");
    var ridEvidence = StoryStandaloneRelease.ProveFrameworkDependentNativeAbsence(
        StoryStandaloneRelease.CaptureInventory(ridFolder, "0.24.0"));
    Require(ridEvidence.RuntimeIdentifier == "win-x64" && ridEvidence.NativeAssetsAbsent,
        "The matching RID-specific zero-native evidence changed.");

    DependencyConfig(ridFolder, ClosedDependencies.Replace(".NETCoreApp,Version=v10.0", ".NETCoreApp,Version=v10.0/win-arm64", StringComparison.Ordinal));
    var wrongRid = StoryStandaloneRelease.CaptureInventory(ridFolder, "0.24.0");
    Reject(() => StoryStandaloneRelease.ProveFrameworkDependentNativeAbsence(wrongRid));
});

Check("Malformed, duplicate, unsupported and changed runtime evidence rejects", () =>
{
    var samples = new[]
    {
        "{}",
        "{\"runtimeOptions\":{\"tfm\":\"net9.0\",\"frameworks\":[]}}",
        "{\"runtimeOptions\":{\"tfm\":\"net10.0\",\"framework\":{\"name\":\"Microsoft.WindowsDesktop.App\",\"version\":\"10.0.0\"}}}",
        "{\"runtimeOptions\":{\"tfm\":\"net10.0\",\"frameworks\":[{\"name\":\"Microsoft.NETCore.App\",\"version\":\"10.0.0\"},{\"name\":\"Microsoft.NETCore.App\",\"version\":\"10.0.0\"},{\"name\":\"Microsoft.WindowsDesktop.App\",\"version\":\"10.0.0\"}]}}",
        "{\"runtimeOptions\":{\"tfm\":\"net10.0\",\"tfm\":\"net10.0\",\"frameworks\":[{\"name\":\"Microsoft.NETCore.App\",\"version\":\"10.0.0\"},{\"name\":\"Microsoft.WindowsDesktop.App\",\"version\":\"10.0.0\"}]}}"
    };
    for (var index = 0; index < samples.Length; index++)
    {
        var folder = Folder("invalid-runtime-" + index); Write(folder, "TramaRamo.exe", 1); RuntimeConfig(folder, samples[index]);
        Reject(() => StoryStandaloneRelease.InspectWindowsDeployment(StoryStandaloneRelease.CaptureInventory(folder, "0.24.0")));
    }
    var changed = Folder("changed-runtime"); Write(changed, "TramaRamo.exe", 1);
    RuntimeConfig(changed, samples[1]); var inventory = StoryStandaloneRelease.CaptureInventory(changed, "0.24.0");
    RuntimeConfig(changed, "{} "); Reject(() => StoryStandaloneRelease.InspectWindowsDeployment(inventory));
});

Check("Per-user installer policy retains stable identity and safe defaults", () =>
{
    var folder = Folder("installer-policy"); Write(folder, "TramaRamo.exe", 1);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.3"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var plan = StoryStandaloneRelease.CreateInstallerPolicyPlan(inventory);
    Require(plan is
    {
        ProductName: "TramaRamo", ProductVersion: "0.24.0", Scope: StoryInstallerScope.PerUser,
        InstallRootToken: "LocalAppDataFolder", InstallDirectory: "Programs/TramaRamo", EntryPoint: "TramaRamo.exe",
        DeploymentKind: StoryWindowsDeploymentKind.FrameworkDependent, WindowsDesktopRuntimeVersion: "10.0.3",
        RequiresPrerequisiteBootstrapper: true, CreateStartMenuShortcut: true, CreateDesktopShortcut: false,
        RegisterStoryFileAssociation: false, LaunchAfterInstall: false, AllowDowngrade: false,
        EnableSilentNetworkUpdate: false, PreserveUserDataOnUninstall: true,
        UserDataRootToken: "LocalAppDataFolder/StoryCanvas"
    }, "Installer policy crossed its safe closed defaults.");
    Require(plan.UpgradeCode == StoryStandaloneRelease.InstallerUpgradeCode && plan.PayloadInventorySha256 == inventory.InventorySha256, "Installer family or payload identity changed.");
    Require(StoryStandaloneRelease.VerifyCurrentInstallerPolicy(plan) == plan, "Current installer policy did not reverify exactly.");
});

Check("The TramaRamo installer keeps the original upgrade family and the StoryCanvas user-data folder", () =>
{
    // The rename changes what people see (product name, install folder) but not the family Windows Installer upgrades,
    // and not where the app keeps recovery data and settings.
    var folder = Folder("installer-rename"); Write(folder, "TramaRamo.exe", 1);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.3"}]}}""");
    var plan = StoryStandaloneRelease.CreateInstallerPolicyPlan(StoryStandaloneRelease.CaptureInventory(folder, "0.24.0"));
    Require(plan.ProductName == "TramaRamo" && plan.InstallDirectory == "Programs/TramaRamo" && plan.EntryPoint == "TramaRamo.exe", "The installer does not present TramaRamo");
    Require(StoryStandaloneRelease.InstallerUpgradeCode == Guid.Parse("e6d17f93-2b57-4426-943d-3bb7775fdf60") && plan.UpgradeCode == StoryStandaloneRelease.InstallerUpgradeCode,
        "The installer upgrade family changed, so a TramaRamo install would not upgrade an earlier one");
    Require(plan.UserDataRootToken == "LocalAppDataFolder/StoryCanvas" && plan.PreserveUserDataOnUninstall, "The preserved user-data folder no longer matches the app's StoryCanvas data folder");
});

Check("Installer policy rejects reconstruction, over-limit MSI versions and changed payloads", () =>
{
    var folder = Folder("installer-rejection"); Write(folder, "TramaRamo.exe", 1);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","includedFrameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var plan = StoryStandaloneRelease.CreateInstallerPolicyPlan(inventory);
    Reject(() => StoryStandaloneRelease.VerifyCurrentInstallerPolicy(plan with { CreateDesktopShortcut = true }));
    File.WriteAllBytes(Path.Combine(folder, "TramaRamo.exe"), new byte[] { 2 });
    Reject(() => StoryStandaloneRelease.VerifyCurrentInstallerPolicy(plan));
    var versionFolder = Folder("installer-version"); Write(versionFolder, "TramaRamo.exe", 1);
    RuntimeConfig(versionFolder, """{"runtimeOptions":{"tfm":"net10.0","includedFrameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    Reject(() => StoryStandaloneRelease.CreateInstallerPolicyPlan(StoryStandaloneRelease.CaptureInventory(versionFolder, "256.0.0")));
});

Check("Installer component plan closes exact files with stable collision-safe identities", () =>
{
    var folder = Folder("installer-components"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var productCode = Guid.Parse("11111111-2222-4333-8444-555555555555");
    var packageCode = Guid.Parse("66666666-7777-4888-8999-AAAAAAAAAAAA");
    var plan = StoryStandaloneRelease.CreateInstallerComponentPlan(inventory, productCode, packageCode);
    Require(plan is
    {
        ProductName: "TramaRamo", ProductVersion: "0.24.0", Scope: StoryInstallerScope.PerUser,
        InstallRootToken: "LocalAppDataFolder", InstallDirectory: "Programs/TramaRamo",
        CreateStartMenuShortcut: true, CreateDesktopShortcut: false, RegisterStoryFileAssociation: false,
        PreserveUserDataOnUninstall: true
    } && plan.UpgradeCode == StoryStandaloneRelease.InstallerUpgradeCode
        && plan.ProductCode == productCode && plan.PackageCode == packageCode
        && plan.Components.Count == inventory.FileCount
        && plan.Components.Select(item => item.RelativePath).SequenceEqual(inventory.Files.Select(item => item.RelativePath))
        && plan.Components.Select(item => item.ComponentId).Distinct(StringComparer.OrdinalIgnoreCase).Count() == inventory.FileCount
        && plan.Components.Select(item => item.ComponentGuid).Distinct().Count() == inventory.FileCount
        && plan.Components.Single(item => item.IsApplicationEntryPoint).ComponentId == plan.EntryPointComponentId, "Installer component identity plan changed.");
    var second = StoryStandaloneRelease.CreateInstallerComponentPlan(inventory,
        Guid.Parse("BBBBBBBB-CCCC-4DDD-8EEE-FFFFFFFFFFFF"), Guid.Parse("01234567-89AB-4CDE-8F01-23456789ABCD"));
    Require(second.Components.SequenceEqual(plan.Components), "Per-path component identities changed with fresh product/package identities.");
    Require(StoryStandaloneRelease.VerifyCurrentInstallerComponentPlan(plan).Components.SequenceEqual(plan.Components), "Current installer component plan did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentInstallerComponentPlan(plan with { CreateDesktopShortcut = true }));
    var manifest = StoryStandaloneRelease.RenderInstallerComponentManifest(plan);
    Require(manifest is { Schema: "storycanvas-installer-component-plan-v1", Status: "planning-only-not-wix-or-msi" }
        && manifest.Utf8ByteCount == new System.Text.UTF8Encoding(false, true).GetByteCount(manifest.Utf8Json)
        && manifest.Utf8Sha256 == Hash(new System.Text.UTF8Encoding(false, true).GetBytes(manifest.Utf8Json))
        && manifest.Utf8Json.Contains("\"product_code\": \"11111111-2222-4333-8444-555555555555\"", StringComparison.OrdinalIgnoreCase)
        && manifest.Utf8Json.Contains("\"create_desktop_shortcut\": false", StringComparison.Ordinal)
        && manifest.Utf8Json.Contains(plan.PayloadInventorySha256, StringComparison.Ordinal), "Installer abstract manifest changed or crossed its planning boundary.");
    Require(StoryStandaloneRelease.VerifyCurrentInstallerComponentManifest(manifest).Utf8Sha256 == manifest.Utf8Sha256, "Current installer manifest did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentInstallerComponentManifest(manifest with { Status = "msi-built" }));
    var manifestPath = Path.Combine(root, "installer-component-plan.json");
    File.WriteAllText(manifestPath, manifest.Utf8Json, new System.Text.UTF8Encoding(false));
    var independent = StoryStandaloneRelease.InspectInstallerComponentManifestFile(manifestPath);
    Require(independent.ProductVersion == plan.ProductVersion && independent.UpgradeCode == plan.UpgradeCode
        && independent.ProductCode == plan.ProductCode && independent.PackageCode == plan.PackageCode
        && independent.PayloadInventorySha256 == plan.PayloadInventorySha256
        && independent.Components.Select(item => item.RelativePath).SequenceEqual(plan.Components.Select(item => item.RelativePath))
        && independent.Sha256 == manifest.Utf8Sha256, "Independent installer manifest evidence changed or lost exact identity.");
    var promotedPath = Path.Combine(root, "installer-component-plan-promoted.json");
    File.WriteAllText(promotedPath, manifest.Utf8Json.Replace("planning-only-not-wix-or-msi", "msi-built", StringComparison.Ordinal), new System.Text.UTF8Encoding(false));
    Reject(() => StoryStandaloneRelease.InspectInstallerComponentManifestFile(promotedPath));

    var ledgerPath = Path.Combine(root, "installer-identity-ledger.json");
    File.WriteAllText(ledgerPath, $$"""{"schema":"storycanvas-installer-identity-ledger-v1","status":"planning-history-not-installer","product_name":"TramaRamo","upgrade_code":"{{StoryStandaloneRelease.InstallerUpgradeCode:D}}","releases":[{"version":"0.23.0","product_code":"BBBBBBBB-CCCC-4DDD-8EEE-FFFFFFFFFFFF","package_code":"01234567-89AB-4CDE-8F01-23456789ABCD","payload_inventory_sha256":"{{new string('A', 64)}}","component_manifest_sha256":"{{new string('B', 64)}}"}]}""", new System.Text.UTF8Encoding(false));
    var ledger = StoryStandaloneRelease.InspectInstallerIdentityLedger(plan, ledgerPath);
    Require(ledger is
    {
        PreviousReleaseCount: 1,
        HighestPreviousVersion: "0.23.0",
        ProposedVersion: "0.24.0",
        VersionStrictlyIncreases: true,
        ProductCodeIsFresh: true,
        PackageCodeIsFresh: true
    } && ledger.UpgradeCode == StoryStandaloneRelease.InstallerUpgradeCode
        && ledger.ProposedProductCode == productCode && ledger.ProposedPackageCode == packageCode,
        "Installer identity history evidence changed.");
    Require(StoryStandaloneRelease.VerifyCurrentInstallerIdentityLedger(ledger) == ledger,
        "Current installer identity history did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentInstallerIdentityLedger(ledger with { ProductCodeIsFresh = false }));

    File.WriteAllText(ledgerPath, File.ReadAllText(ledgerPath, System.Text.Encoding.UTF8)
        .Replace("BBBBBBBB-CCCC-4DDD-8EEE-FFFFFFFFFFFF", productCode.ToString("D"), StringComparison.OrdinalIgnoreCase), new System.Text.UTF8Encoding(false));
    Reject(() => StoryStandaloneRelease.InspectInstallerIdentityLedger(plan, ledgerPath));
    File.WriteAllText(ledgerPath, $$"""{"schema":"storycanvas-installer-identity-ledger-v1","status":"planning-history-not-installer","product_name":"TramaRamo","upgrade_code":"{{StoryStandaloneRelease.InstallerUpgradeCode:D}}","releases":[{"version":"0.25.0","product_code":"BBBBBBBB-CCCC-4DDD-8EEE-FFFFFFFFFFFF","package_code":"01234567-89AB-4CDE-8F01-23456789ABCD","payload_inventory_sha256":"{{new string('C', 64)}}","component_manifest_sha256":"{{new string('D', 64)}}"}]}""", new System.Text.UTF8Encoding(false));
    Reject(() => StoryStandaloneRelease.InspectInstallerIdentityLedger(plan, ledgerPath));
});

Check("The WiX installer source matches the installer policy and component plan", () =>
{
    var folder = Folder("installer-wix-source"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    // The highest version an MSI allows, so the plan stays newer than every release recorded in the tracked ledger.
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "255.255.65535");
    var plan = StoryStandaloneRelease.CreateInstallerComponentPlan(inventory,
        Guid.Parse("11111111-2222-4333-8444-555555555555"), Guid.Parse("66666666-7777-4888-8999-AAAAAAAAAAAA"));
    var installerDir = AppContext.BaseDirectory;
    while (installerDir != null && !File.Exists(Path.Combine(installerDir, "installer", "Package.wxs")))
        installerDir = Path.GetDirectoryName(installerDir.TrimEnd(Path.DirectorySeparatorChar));
    Require(installerDir != null, "installer/Package.wxs was not found above the checker.");
    installerDir = Path.Combine(installerDir!, "installer");
    System.Xml.Linq.XNamespace wix = "http://wixtoolset.org/schemas/v4/wxs";
    var doc = System.Xml.Linq.XDocument.Load(Path.Combine(installerDir, "Package.wxs"));
    var package = doc.Root!.Element(wix + "Package")!;
    string Attr(System.Xml.Linq.XElement element, string name) => (string?)element.Attribute(name) ?? "";
    Require(Attr(package, "Name") == plan.ProductName && Guid.Parse(Attr(package, "UpgradeCode")) == StoryStandaloneRelease.InstallerUpgradeCode
        && Attr(package, "Scope") == "perUser" && Attr(package, "Version") == "$(var.ProductVersion)"
        && Attr(package, "ProductCode") == "$(var.ProductCode)", "WiX package identity or scope left the installer policy.");
    var upgrade = package.Element(wix + "MajorUpgrade");
    Require(upgrade != null && upgrade.Attribute("AllowDowngrades") == null && upgrade.Attribute("AllowSameVersionUpgrades") == null
        && Attr(upgrade, "DowngradeErrorMessage").Length > 0, "WiX package must upgrade in place and block downgrades.");
    var local = package.Elements(wix + "StandardDirectory").Single(item => Attr(item, "Id") == plan.InstallRootToken);
    var installPath = string.Join("/", local.Descendants(wix + "Directory").Select(item => Attr(item, "Name")));
    Require(installPath == plan.InstallDirectory && local.Descendants(wix + "Directory").Last().Attribute("Id")!.Value == "INSTALLFOLDER",
        "WiX install folder differs from the installer policy.");
    var payload = doc.Descendants(wix + "ComponentGroup").Single(item => Attr(item, "Id") == "TramaRamoPayload");
    Require(Attr(payload, "Directory") == "INSTALLFOLDER", "WiX payload is not installed into INSTALLFOLDER.");
    var authored = payload.Elements(wix + "Component").Select(item =>
    {
        var files = item.Elements(wix + "File").ToList();
        Require(files.Count == 1 && Attr(files[0], "Source") == "$(var.PayloadDir)\\" + Attr(files[0], "Name"),
            "Each WiX payload component must hold exactly one file from PayloadDir.");
        var keys = item.Elements(wix + "RegistryValue").Where(value => Attr(value, "KeyPath") == "yes").ToList();
        Require(keys.Count == 1 && Attr(keys[0], "Root") == "HKCU", "Each WiX payload component needs one per-user registry key path.");
        return (Id: Attr(item, "Id"), Guid: Guid.Parse(Attr(item, "Guid")), Path: Attr(files[0], "Name"));
    }).OrderBy(item => item.Path, StringComparer.Ordinal).ToList();
    var planned = plan.Components.Select(item => (Id: item.ComponentId, Guid: item.ComponentGuid, Path: item.RelativePath))
        .OrderBy(item => item.Path, StringComparer.Ordinal).ToList();
    Require(authored.SequenceEqual(planned), "WiX payload components differ from the installer component plan: "
        + string.Join(", ", planned.Select(item => item.Path + " " + item.Id + " " + item.Guid.ToString("D").ToUpperInvariant())));
    var allGuids = doc.Descendants(wix + "Component").Select(item => Guid.Parse(Attr(item, "Guid"))).ToList();
    Require(allGuids.Distinct().Count() == allGuids.Count && !allGuids.Contains(StoryStandaloneRelease.InstallerUpgradeCode),
        "WiX component GUIDs must be unique and separate from the UpgradeCode.");
    var shortcuts = doc.Descendants(wix + "Shortcut").ToList();
    Require(plan.CreateStartMenuShortcut && shortcuts.Count == 1 && Attr(shortcuts[0].Parent!, "Directory") == "ProgramMenuFolder"
        && Attr(shortcuts[0], "Target") == "[INSTALLFOLDER]" + plan.EntryPoint, "WiX must create exactly the one Start-menu shortcut to the entry point.");
    var names = doc.Descendants().Select(item => item.Name.LocalName).ToHashSet(StringComparer.Ordinal);
    var text = doc.ToString();
    Require(!plan.CreateDesktopShortcut && !plan.RegisterStoryFileAssociation && plan.PreserveUserDataOnUninstall
        && !text.Contains("DesktopFolder", StringComparison.Ordinal)
        && !names.Overlaps(new[] { "ProgId", "Extension", "Verb", "CustomAction", "ServiceInstall", "RemoveFile" })
        && !doc.Descendants(wix + "Directory").Any(item => Attr(item, "Name") == "StoryCanvas"),
        "WiX source adds a desktop shortcut, file association, custom action or touches the app's own data.");
    var ledger = StoryStandaloneRelease.InspectInstallerIdentityLedger(plan, Path.Combine(installerDir, "identity-ledger.json"));
    Require(ledger.UpgradeCode == StoryStandaloneRelease.InstallerUpgradeCode && ledger.ProductCodeIsFresh && ledger.PackageCodeIsFresh,
        "The tracked installer identity ledger does not pass inspection.");
});

Check("Installer component plan rejects empty, duplicate and family identity reuse", () =>
{
    var folder = Folder("installer-component-reject"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var code = Guid.Parse("11111111-2222-4333-8444-555555555555");
    Reject(() => StoryStandaloneRelease.CreateInstallerComponentPlan(inventory, Guid.Empty, Guid.NewGuid()));
    Reject(() => StoryStandaloneRelease.CreateInstallerComponentPlan(inventory, code, code));
    Reject(() => StoryStandaloneRelease.CreateInstallerComponentPlan(inventory, StoryStandaloneRelease.InstallerUpgradeCode, Guid.NewGuid()));
});

Check("Framework-dependent release security review passes a closed payload", () =>
{
    var folder = Folder("security-pass");
    Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    Write(folder, "TramaRamo.deps.json", 4);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var review = StoryStandaloneRelease.ReviewFrameworkDependentPayload(inventory);
    Require(review is { Passed: true, FileCount: 5, DeploymentKind: StoryWindowsDeploymentKind.FrameworkDependent } && review.Findings.Count == 0 && review.PayloadInventorySha256 == inventory.InventorySha256, "Closed release payload did not pass exactly.");
    Require(StoryStandaloneRelease.VerifyCurrentSecurityReview(review).Passed, "Current security review did not reverify.");
});

Check("Release security review deterministically reports leakage and missing files", () =>
{
    var folder = Folder("security-findings");
    Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "debug.pdb", 3);
    Write(folder, "course.story", 4); Write(folder, "secret.pfx", 5); Write(folder, "helper.exe", 6);
    Write(folder, "settings.json", 7); Write(folder, ".hidden/readme.txt", 8); Write(folder, "empty.dll");
    Write(folder, "TramaRamo.deps.json", 9);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var review = StoryStandaloneRelease.ReviewFrameworkDependentPayload(StoryStandaloneRelease.CaptureInventory(folder, "0.24.0"));
    Require(!review.Passed && review.Findings.Any(item => item is { Code: "release.required-missing", RelativePath: "TramaRamo.Core.dll" })
        && review.Findings.Any(item => item.Code == "release.prohibited-extension" && item.RelativePath == "course.story")
        && review.Findings.Any(item => item.Code == "release.prohibited-extension" && item.RelativePath == "secret.pfx")
        && review.Findings.Any(item => item.Code == "release.unexpected-executable" && item.RelativePath == "helper.exe")
        && review.Findings.Any(item => item.Code == "release.unexpected-json" && item.RelativePath == "settings.json")
        && review.Findings.Any(item => item.Code == "release.hidden-path")
        && review.Findings.Any(item => item.Code == "release.empty-file"), "Release leakage findings are incomplete.");
    Require(review.Findings.SequenceEqual(review.Findings.OrderBy(item => item.RelativePath, StringComparer.Ordinal).ThenBy(item => item.Code, StringComparer.Ordinal)), "Release findings are not deterministic.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentSecurityReview(review with { Passed = true }));
});

Check("Security review refuses self-contained payloads until dependency closure is mapped", () =>
{
    var folder = Folder("security-self-contained"); Write(folder, "TramaRamo.exe", 1);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","includedFrameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    Reject(() => StoryStandaloneRelease.ReviewFrameworkDependentPayload(StoryStandaloneRelease.CaptureInventory(folder, "0.24.0")));
});

Check("Framework-dependent dependency evidence closes every managed DLL", () =>
{
    var folder = Folder("deps-pass"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var evidence = StoryStandaloneRelease.InspectFrameworkDependentDependencies(inventory);
    Require(evidence is { RuntimeTarget: ".NETCoreApp,Version=v10.0", DependencyFilePath: "TramaRamo.deps.json", LibraryCount: 2 }
        && evidence.DependencyFileSha256 == inventory.Files.Single(file => file.RelativePath == "TramaRamo.deps.json").Sha256
        && evidence.RuntimeAssets.Select(asset => asset.PublishedPath).SequenceEqual(new[] { "TramaRamo.Core.dll", "TramaRamo.dll" })
        && evidence.Dependencies.Single() is { SourceLibrary: "TramaRamo/0.24.0", TargetLibrary: "TramaRamo.Core/0.24.0" }, "Dependency closure evidence changed.");
});

Check("Dependency inspection rejects unresolved edges and undeclared or absent DLLs", () =>
{
    var unresolved = Folder("deps-unresolved"); Write(unresolved, "TramaRamo.exe", 1); Write(unresolved, "TramaRamo.dll", 2); Write(unresolved, "TramaRamo.Core.dll", 3);
    DependencyConfig(unresolved, ClosedDependencies.Replace("\"0.24.0\"},\"runtime\"", "\"9.9.9\"},\"runtime\""));
    RuntimeConfig(unresolved, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    Reject(() => StoryStandaloneRelease.InspectFrameworkDependentDependencies(StoryStandaloneRelease.CaptureInventory(unresolved, "0.24.0")));
    var extra = Folder("deps-extra"); Write(extra, "TramaRamo.exe", 1); Write(extra, "TramaRamo.dll", 2); Write(extra, "TramaRamo.Core.dll", 3); Write(extra, "Extra.dll", 4);
    DependencyConfig(extra, ClosedDependencies); RuntimeConfig(extra, File.ReadAllText(Path.Combine(unresolved, "TramaRamo.runtimeconfig.json")));
    Reject(() => StoryStandaloneRelease.InspectFrameworkDependentDependencies(StoryStandaloneRelease.CaptureInventory(extra, "0.24.0")));
    var absent = Folder("deps-absent"); Write(absent, "TramaRamo.exe", 1); Write(absent, "TramaRamo.dll", 2); Write(absent, "TramaRamo.Core.dll", 3);
    DependencyConfig(absent, ClosedDependencies.Replace("</never>", "" ).Replace("\"TramaRamo.Core.dll\":{}", "\"Missing.dll\":{}"));
    RuntimeConfig(absent, File.ReadAllText(Path.Combine(unresolved, "TramaRamo.runtimeconfig.json")));
    Reject(() => StoryStandaloneRelease.InspectFrameworkDependentDependencies(StoryStandaloneRelease.CaptureInventory(absent, "0.24.0")));
});

Check("Closed SBOM is deterministic and proves no distributed third-party component", () =>
{
    var folder = Folder("sbom-pass"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var sbom = StoryStandaloneRelease.CreateClosedSbomEvidence(inventory);
    Require(sbom is { Format: "CycloneDX", SpecificationVersion: "1.6", ComponentCount: 4, DistributedThirdPartyComponentCount: 0, DistributedThirdPartyLicenseReviewComplete: true }, "Closed SBOM summary changed.");
    Require(sbom.Components.Count(component => component.DistributedInPayload) == 2
        && sbom.Components.Count(component => component.ExternallySupplied) == 2
        && sbom.Components.Single(component => component.Name == "TramaRamo.Core").PublishedPaths.SequenceEqual(new[] { "TramaRamo.Core.dll" }), "SBOM component ownership changed.");
    Require(sbom.Dependencies.Single(item => item.SourceBomReference == "component:TramaRamo/0.24.0").DependsOn.SequenceEqual(new[]
        { "component:TramaRamo.Core/0.24.0", "framework:Microsoft.NETCore.App/10.0.0", "framework:Microsoft.WindowsDesktop.App/10.0.0" }), "SBOM dependency order changed.");
    Require(sbom.Utf8Json.Contains("\"bomFormat\": \"CycloneDX\"", StringComparison.Ordinal)
        && sbom.Utf8JsonSha256 == Hash(new System.Text.UTF8Encoding(false, true).GetBytes(sbom.Utf8Json)), "SBOM JSON evidence changed.");
    Require(StoryStandaloneRelease.VerifyCurrentClosedSbomEvidence(sbom).Utf8JsonSha256 == sbom.Utf8JsonSha256, "Current SBOM did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentClosedSbomEvidence(sbom with { DistributedThirdPartyComponentCount = 1 }));
});

Check("Closed SBOM refuses a distributed package without exact license evidence", () =>
{
    var folder = Folder("sbom-package"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3); Write(folder, "ThirdParty.dll", 4);
    DependencyConfig(folder, ClosedDependencies
        .Replace("\"TramaRamo.Core/0.24.0\":{\"runtime\":{\"TramaRamo.Core.dll\":{}}}", "\"TramaRamo.Core/0.24.0\":{\"dependencies\":{\"ThirdParty\":\"1.2.3\"},\"runtime\":{\"TramaRamo.Core.dll\":{}}},\"ThirdParty/1.2.3\":{\"runtime\":{\"ThirdParty.dll\":{}}}")
        .Replace("\"TramaRamo.Core/0.24.0\":{\"type\":\"project\",\"serviceable\":false,\"sha512\":\"\"}", "\"TramaRamo.Core/0.24.0\":{\"type\":\"project\",\"serviceable\":false,\"sha512\":\"\"},\"ThirdParty/1.2.3\":{\"type\":\"package\",\"serviceable\":true,\"sha512\":\"sha512-example\"}"));
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    Reject(() => StoryStandaloneRelease.CreateClosedSbomEvidence(StoryStandaloneRelease.CaptureInventory(folder, "0.24.0")));
});

Check("Offline vulnerability evidence binds a fresh exact SBOM and clean report", () =>
{
    var folder = Folder("vulnerability-pass"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var sbom = StoryStandaloneRelease.CreateClosedSbomEvidence(inventory);
    var report = Path.Combine(root, "vulnerability-clean.json");
    File.WriteAllText(report, $$"""{"schema":"storycanvas-offline-vulnerability-evidence-v1","scanner":{"name":"Offline Scanner","version":"1.2.3","database_updated_utc":"2026-11-24T00:00:00Z","database_sha256":"{{new string('A', 64)}}"},"scan":{"completed_utc":"2026-11-24T01:00:00Z","payload_inventory_sha256":"{{inventory.InventorySha256}}","sbom_sha256":"{{sbom.Utf8JsonSha256}}"},"findings":[]}""", new System.Text.UTF8Encoding(false));
    var evidence = StoryStandaloneRelease.InspectOfflineVulnerabilityEvidence(inventory, sbom, report, DateTimeOffset.Parse("2026-11-25T01:00:00Z"));
    Require(evidence is { Passed: true, FindingCount: 0, UnresolvedFindingCount: 0, ScannerName: "Offline Scanner", ScannerVersion: "1.2.3" }
        && evidence.ReportSha256 == Hash(File.ReadAllBytes(report)), "Clean vulnerability evidence changed.");
    Require(StoryStandaloneRelease.VerifyCurrentOfflineVulnerabilityEvidence(evidence).ReportSha256 == evidence.ReportSha256, "Current vulnerability evidence did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentOfflineVulnerabilityEvidence(evidence with { Passed = false }));
});

Check("Offline vulnerability evidence retains unresolved findings and rejects stale or changed reports", () =>
{
    var folder = Folder("vulnerability-findings"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var sbom = StoryStandaloneRelease.CreateClosedSbomEvidence(inventory);
    var report = Path.Combine(root, "vulnerability-finding.json");
    var body = $$"""{"schema":"storycanvas-offline-vulnerability-evidence-v1","scanner":{"name":"Offline Scanner","version":"1.2.3","database_updated_utc":"2026-11-24T00:00:00Z","database_sha256":"{{new string('B', 64)}}"},"scan":{"completed_utc":"2026-11-24T01:00:00Z","payload_inventory_sha256":"{{inventory.InventorySha256}}","sbom_sha256":"{{sbom.Utf8JsonSha256}}"},"findings":[{"id":"CVE-2026-12345","component_ref":"component:TramaRamo.Core/0.24.0","severity":"high","status":"under_investigation","justification":"Awaiting a verified applicability determination."}]}""";
    File.WriteAllText(report, body, new System.Text.UTF8Encoding(false));
    var evidence = StoryStandaloneRelease.InspectOfflineVulnerabilityEvidence(inventory, sbom, report, DateTimeOffset.Parse("2026-11-25T01:00:00Z"));
    Require(evidence is { Passed: false, FindingCount: 1, UnresolvedFindingCount: 1 }
        && evidence.Findings.Single().Identifier == "CVE-2026-12345", "Unresolved finding evidence changed.");
    File.AppendAllText(report, " ", new System.Text.UTF8Encoding(false));
    Reject(() => StoryStandaloneRelease.VerifyCurrentOfflineVulnerabilityEvidence(evidence));
    var stale = Path.Combine(root, "vulnerability-stale.json");
    File.WriteAllText(stale, body.Replace("2026-11-24T01:00:00Z", "2026-09-01T01:00:00Z"), new System.Text.UTF8Encoding(false));
    Reject(() => StoryStandaloneRelease.InspectOfflineVulnerabilityEvidence(inventory, sbom, stale, DateTimeOffset.Parse("2026-11-25T01:00:00Z")));
});

Check("Offline malware evidence covers every exact file with fresh clean results", () =>
{
    var folder = Folder("malware-pass"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var fileJson = string.Join(',', inventory.Files.Select(item => $$"""{"relative_path":"{{item.RelativePath}}","size":{{item.Size}},"sha256":"{{item.Sha256}}","status":"clean","detection":""}"""));
    var report = Path.Combine(root, "malware-clean.json");
    File.WriteAllText(report, $$"""{"schema":"storycanvas-offline-malware-evidence-v1","scanner":{"product":"Microsoft Defender Antivirus","engine_version":"1.2.3","signature_version":"1.999.1","signature_updated_utc":"2026-11-24T00:00:00Z"},"scan":{"completed_utc":"2026-11-24T01:00:00Z","payload_inventory_sha256":"{{inventory.InventorySha256}}","result":"clean"},"files":[{{fileJson}}]}""", new System.Text.UTF8Encoding(false));
    var evidence = StoryStandaloneRelease.InspectOfflineMalwareEvidence(inventory, report, DateTimeOffset.Parse("2026-11-25T01:00:00Z"));
    Require(evidence is { Passed: true, Result: "clean", ThreatFileCount: 0, UnscannedFileCount: 0 }
        && evidence.CleanFileCount == inventory.FileCount && evidence.Files.Select(item => item.RelativePath).SequenceEqual(inventory.Files.Select(item => item.RelativePath)), "Clean malware evidence changed.");
    Require(StoryStandaloneRelease.VerifyCurrentOfflineMalwareEvidence(evidence).ReportSha256 == evidence.ReportSha256, "Current malware evidence did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentOfflineMalwareEvidence(evidence with { Passed = false }));
});

Check("Offline malware evidence retains threats and rejects incomplete coverage or changed reports", () =>
{
    var folder = Folder("malware-threat"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var first = inventory.Files[0];
    var fileJson = string.Join(',', inventory.Files.Select(item => item == first
        ? $$"""{"relative_path":"{{item.RelativePath}}","size":{{item.Size}},"sha256":"{{item.Sha256}}","status":"threat_detected","detection":"Example.Test.Detection"}"""
        : $$"""{"relative_path":"{{item.RelativePath}}","size":{{item.Size}},"sha256":"{{item.Sha256}}","status":"clean","detection":""}"""));
    var report = Path.Combine(root, "malware-threat.json");
    File.WriteAllText(report, $$"""{"schema":"storycanvas-offline-malware-evidence-v1","scanner":{"product":"Offline Scanner","engine_version":"1.2.3","signature_version":"1.999.1","signature_updated_utc":"2026-11-24T00:00:00Z"},"scan":{"completed_utc":"2026-11-24T01:00:00Z","payload_inventory_sha256":"{{inventory.InventorySha256}}","result":"threats_found"},"files":[{{fileJson}}]}""", new System.Text.UTF8Encoding(false));
    var evidence = StoryStandaloneRelease.InspectOfflineMalwareEvidence(inventory, report, DateTimeOffset.Parse("2026-11-25T01:00:00Z"));
    Require(evidence is { Passed: false, Result: "threats_found", ThreatFileCount: 1, UnscannedFileCount: 0 }
        && evidence.Files.Single(item => item.Status == "threat_detected").Detection == "Example.Test.Detection", "Threat evidence was hidden or changed.");
    File.AppendAllText(report, " ", new System.Text.UTF8Encoding(false));
    Reject(() => StoryStandaloneRelease.VerifyCurrentOfflineMalwareEvidence(evidence));
    var incomplete = Path.Combine(root, "malware-incomplete.json");
    var incompleteFiles = string.Join(',', inventory.Files.Take(inventory.FileCount - 1).Select(item => item == first
        ? $$"""{"relative_path":"{{item.RelativePath}}","size":{{item.Size}},"sha256":"{{item.Sha256}}","status":"threat_detected","detection":"Example.Test.Detection"}"""
        : $$"""{"relative_path":"{{item.RelativePath}}","size":{{item.Size}},"sha256":"{{item.Sha256}}","status":"clean","detection":""}"""));
    File.WriteAllText(incomplete, $$"""{"schema":"storycanvas-offline-malware-evidence-v1","scanner":{"product":"Offline Scanner","engine_version":"1.2.3","signature_version":"1.999.1","signature_updated_utc":"2026-11-24T00:00:00Z"},"scan":{"completed_utc":"2026-11-24T01:00:00Z","payload_inventory_sha256":"{{inventory.InventorySha256}}","result":"threats_found"},"files":[{{incompleteFiles}}]}""", new System.Text.UTF8Encoding(false));
    Reject(() => StoryStandaloneRelease.InspectOfflineMalwareEvidence(inventory, incomplete, DateTimeOffset.Parse("2026-11-25T01:00:00Z")));
});

Check("Manual SmartScreen evidence binds downloaded app and installer observations without bypass", () =>
{
    var folder = Folder("smartscreen-pass"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var installer = Path.Combine(root, "StoryCanvas-Setup.exe"); File.WriteAllBytes(installer, new byte[] { 9, 8, 7 });
    var installerHash = Hash(9, 8, 7);
    var appHash = inventory.Files.Single(item => item.RelativePath == "TramaRamo.exe").Sha256;
    var report = Path.Combine(root, "smartscreen-pass.json");
    File.WriteAllText(report, $$"""{"schema":"storycanvas-manual-smartscreen-evidence-v1","observed_utc":"2026-11-24T01:00:00Z","windows":{"edition":"Windows 11 Pro","version":"24H2","build":"26100.1"},"policy_state":"enabled","observations":[{"subject":"application_entrypoint","sha256":"{{appHash}}","acquired_as_download":true,"zone_identifier_present":true,"launch_attempted":true,"bypass_attempted":false,"outcome":"no_warning","publisher_displayed":"OpenStage Author","screenshot_sha256":"{{new string('A', 64)}}"},{"subject":"installer","sha256":"{{installerHash}}","acquired_as_download":true,"zone_identifier_present":true,"launch_attempted":true,"bypass_attempted":false,"outcome":"no_warning","publisher_displayed":"OpenStage Author","screenshot_sha256":"{{new string('B', 64)}}"}]}""", new System.Text.UTF8Encoding(false));
    var evidence = StoryStandaloneRelease.InspectManualSmartScreenEvidence(inventory, installer, "OpenStage Author", report, DateTimeOffset.Parse("2026-11-25T01:00:00Z"));
    Require(evidence is { Passed: true, PolicyState: "enabled" } && evidence.Observations.Count == 2
        && evidence.InstallerSha256 == installerHash, "Passing SmartScreen observation evidence changed.");
    Require(StoryStandaloneRelease.VerifyCurrentManualSmartScreenEvidence(evidence).ReportSha256 == evidence.ReportSha256, "Current SmartScreen evidence did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentManualSmartScreenEvidence(evidence with { Passed = false }));
});

Check("Manual SmartScreen warnings stay nonpassing and bypass observations reject", () =>
{
    var folder = Folder("smartscreen-warning"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var installer = Path.Combine(root, "StoryCanvas-Warning-Setup.exe"); File.WriteAllBytes(installer, new byte[] { 6, 5, 4 });
    var appHash = inventory.Files.Single(item => item.RelativePath == "TramaRamo.exe").Sha256;
    var report = Path.Combine(root, "smartscreen-warning.json");
    var body = $$"""{"schema":"storycanvas-manual-smartscreen-evidence-v1","observed_utc":"2026-11-24T01:00:00Z","windows":{"edition":"Windows 11 Pro","version":"24H2","build":"26100.1"},"policy_state":"enabled","observations":[{"subject":"application_entrypoint","sha256":"{{appHash}}","acquired_as_download":true,"zone_identifier_present":true,"launch_attempted":true,"bypass_attempted":false,"outcome":"warning","publisher_displayed":"OpenStage Author","screenshot_sha256":"{{new string('C', 64)}}"},{"subject":"installer","sha256":"{{Hash(6, 5, 4)}}","acquired_as_download":true,"zone_identifier_present":true,"launch_attempted":true,"bypass_attempted":false,"outcome":"no_warning","publisher_displayed":"OpenStage Author","screenshot_sha256":"{{new string('D', 64)}}"}]}""";
    File.WriteAllText(report, body, new System.Text.UTF8Encoding(false));
    var evidence = StoryStandaloneRelease.InspectManualSmartScreenEvidence(inventory, installer, "OpenStage Author", report, DateTimeOffset.Parse("2026-11-25T01:00:00Z"));
    Require(!evidence.Passed && evidence.Observations.Single(item => item.Subject == "application_entrypoint").Outcome == "warning", "SmartScreen warning was hidden or promoted.");
    var bypass = Path.Combine(root, "smartscreen-bypass.json");
    File.WriteAllText(bypass, body.Replace("\"bypass_attempted\":false", "\"bypass_attempted\":true", StringComparison.Ordinal), new System.Text.UTF8Encoding(false));
    Reject(() => StoryStandaloneRelease.InspectManualSmartScreenEvidence(inventory, installer, "OpenStage Author", bypass, DateTimeOffset.Parse("2026-11-25T01:00:00Z")));
});

Check("Pre-acceptance aggregation never promotes imported evidence past remaining Windows gates", () =>
{
    var folder = Folder("preacceptance-pass"); Write(folder, "TramaRamo.exe", 1); Write(folder, "TramaRamo.dll", 2); Write(folder, "TramaRamo.Core.dll", 3);
    DependencyConfig(folder, ClosedDependencies);
    RuntimeConfig(folder, """{"runtimeOptions":{"tfm":"net10.0","frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}""");
    var inventory = StoryStandaloneRelease.CaptureInventory(folder, "0.24.0");
    var sbom = StoryStandaloneRelease.CreateClosedSbomEvidence(inventory);
    var evaluated = DateTimeOffset.Parse("2026-11-25T01:00:00Z");

    var vulnerabilityPath = Path.Combine(root, "preacceptance-vulnerability.json");
    File.WriteAllText(vulnerabilityPath, $$"""{"schema":"storycanvas-offline-vulnerability-evidence-v1","scanner":{"name":"Offline Scanner","version":"1.2.3","database_updated_utc":"2026-11-24T00:00:00Z","database_sha256":"{{new string('A', 64)}}"},"scan":{"completed_utc":"2026-11-24T01:00:00Z","payload_inventory_sha256":"{{inventory.InventorySha256}}","sbom_sha256":"{{sbom.Utf8JsonSha256}}"},"findings":[]}""", new System.Text.UTF8Encoding(false));
    var vulnerability = StoryStandaloneRelease.InspectOfflineVulnerabilityEvidence(inventory, sbom, vulnerabilityPath, evaluated);

    var malwareFiles = string.Join(',', inventory.Files.Select(item => $$"""{"relative_path":"{{item.RelativePath}}","size":{{item.Size}},"sha256":"{{item.Sha256}}","status":"clean","detection":""}"""));
    var malwarePath = Path.Combine(root, "preacceptance-malware.json");
    File.WriteAllText(malwarePath, $$"""{"schema":"storycanvas-offline-malware-evidence-v1","scanner":{"product":"Offline Scanner","engine_version":"1.2.3","signature_version":"1.999.1","signature_updated_utc":"2026-11-24T00:00:00Z"},"scan":{"completed_utc":"2026-11-24T01:00:00Z","payload_inventory_sha256":"{{inventory.InventorySha256}}","result":"clean"},"files":[{{malwareFiles}}]}""", new System.Text.UTF8Encoding(false));
    var malware = StoryStandaloneRelease.InspectOfflineMalwareEvidence(inventory, malwarePath, evaluated);

    var installer = Path.Combine(root, "Preacceptance-Setup.exe"); File.WriteAllBytes(installer, new byte[] { 3, 2, 1 });
    var appHash = inventory.Files.Single(item => item.RelativePath == "TramaRamo.exe").Sha256;
    var smartScreenPath = Path.Combine(root, "preacceptance-smartscreen.json");
    File.WriteAllText(smartScreenPath, $$"""{"schema":"storycanvas-manual-smartscreen-evidence-v1","observed_utc":"2026-11-24T01:00:00Z","windows":{"edition":"Windows 11 Pro","version":"24H2","build":"26100.1"},"policy_state":"enabled","observations":[{"subject":"application_entrypoint","sha256":"{{appHash}}","acquired_as_download":true,"zone_identifier_present":true,"launch_attempted":true,"bypass_attempted":false,"outcome":"no_warning","publisher_displayed":"OpenStage Author","screenshot_sha256":"{{new string('B', 64)}}"},{"subject":"installer","sha256":"{{Hash(3, 2, 1)}}","acquired_as_download":true,"zone_identifier_present":true,"launch_attempted":true,"bypass_attempted":false,"outcome":"no_warning","publisher_displayed":"OpenStage Author","screenshot_sha256":"{{new string('C', 64)}}"}]}""", new System.Text.UTF8Encoding(false));
    var smartScreen = StoryStandaloneRelease.InspectManualSmartScreenEvidence(inventory, installer, "OpenStage Author", smartScreenPath, evaluated);

    var review = StoryStandaloneRelease.CreatePreAcceptanceReview(inventory, sbom, vulnerability, malware, smartScreen);
    Require(review is { ImportedSecurityEvidencePassed: true, ReleaseAllowed: false }
        && review.BlockingGates.Count == 7
        && review.BlockingGates.Contains("full serial Windows continuation compile and regression")
        && review.PayloadInventorySha256 == inventory.InventorySha256
        && review.InstallerSha256 == Hash(3, 2, 1), "Pre-acceptance review weakened or lost exact evidence.");
    Require(StoryStandaloneRelease.VerifyCurrentPreAcceptanceReview(review).BlockingGates.SequenceEqual(review.BlockingGates), "Current pre-acceptance review did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentPreAcceptanceReview(review with { ReleaseAllowed = true }));
    var report = StoryStandaloneRelease.RenderPreAcceptanceReport(review);
    Require(report is { Schema: "storycanvas-release-preacceptance-report-v1", Status: "blocked-pending-independent-gates" }
        && report.Utf8ByteCount == new System.Text.UTF8Encoding(false, true).GetByteCount(report.Utf8Json)
        && report.Utf8Sha256 == Hash(new System.Text.UTF8Encoding(false, true).GetBytes(report.Utf8Json))
        && report.Utf8Json.Contains("\"release_allowed\": false", StringComparison.Ordinal)
        && report.Utf8Json.Contains(review.PayloadInventorySha256, StringComparison.Ordinal), "Deterministic pre-acceptance JSON changed or promoted release.");
    Require(StoryStandaloneRelease.VerifyCurrentPreAcceptanceReport(report).Utf8Sha256 == report.Utf8Sha256, "Current pre-acceptance report did not reverify.");
    Reject(() => StoryStandaloneRelease.VerifyCurrentPreAcceptanceReport(report with { Status = "released" }));
    var reportPath = Path.Combine(root, "storycanvas-preacceptance.json");
    var written = StoryStandaloneRelease.WriteFreshPreAcceptanceReport(report, reportPath);
    Require(written is { SourceReportSha256: var sourceHash } && sourceHash == report.Utf8Sha256
        && written.Size == report.Utf8ByteCount && written.Sha256 == report.Utf8Sha256
        && File.ReadAllBytes(reportPath).SequenceEqual(new System.Text.UTF8Encoding(false, true).GetBytes(report.Utf8Json)), "Fresh pre-acceptance report write changed exact bytes.");
    Require(StoryStandaloneRelease.VerifyCurrentPreAcceptanceReportWrite(written).Sha256 == written.Sha256, "Current pre-acceptance report write did not reverify.");
    Reject(() => StoryStandaloneRelease.WriteFreshPreAcceptanceReport(report, reportPath));
    Reject(() => StoryStandaloneRelease.VerifyCurrentPreAcceptanceReportWrite(written with { Sha256 = new string('0', 64) }));
    var independent = StoryStandaloneRelease.InspectPreAcceptanceReportFile(reportPath);
    Require(independent is { ProductVersion: "0.24.0", ImportedSecurityEvidencePassed: true }
        && independent.Sha256 == report.Utf8Sha256
        && independent.PayloadInventorySha256 == review.PayloadInventorySha256
        && independent.BlockingGates.SequenceEqual(review.BlockingGates), "Independent pre-acceptance report evidence changed or lost a gate.");
    var promotedPath = Path.Combine(root, "storycanvas-preacceptance-promoted.json");
    File.WriteAllText(promotedPath, report.Utf8Json.Replace("\"release_allowed\": false", "\"release_allowed\": true", StringComparison.Ordinal), new System.Text.UTF8Encoding(false));
    Reject(() => StoryStandaloneRelease.InspectPreAcceptanceReportFile(promotedPath));
});

if (failures == 0) Directory.Delete(root, true);
Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(new { passed, failed = failures, status = failures == 0 ? "passed" : "failed" }));
return failures == 0 ? 0 : 1;
