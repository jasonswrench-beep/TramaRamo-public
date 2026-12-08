using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TramaRamo.Core;

public sealed record StoryHtmlPlayerVerification(
    string Directory,
    string Title,
    int SlideCount,
    string RuntimeSha256,
    IReadOnlyList<StoryHtmlVerifiedFile> Files);

public static class StoryHtmlPlayerVerifier
{
    private const long MaximumTotalBytes = 512L * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Regex AssetPath = new("\\Aassets/[0-9a-f]{64}\\.(?:jpg|jpeg|png|gif|bmp|tif|tiff|emf|wmf)\\z", RegexOptions.CultureInvariant);
    private static readonly Regex EventAttribute = new("[\\s/]on[a-z][a-z0-9_-]*\\s*=", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex UrlAttribute = new("\\b(?<name>href|src|action|formaction)\\s*=\\s*\"(?<value>[^\"]*)\"", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex ForbiddenElement = new("<\\s*(?:iframe|object|embed|frame|frameset|base|form|input|video|audio|canvas|svg)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static StoryHtmlPlayerVerification Verify(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var requested = Path.GetFullPath(directory); var full = requested.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (full == Path.GetPathRoot(full) || !System.IO.Directory.Exists(full) || File.Exists(full))
            throw new DirectoryNotFoundException("The accessible-player folder does not exist.");
        RejectReparse(new DirectoryInfo(full));
        var required = new HashSet<string>(StringComparer.Ordinal)
        {
            "index.html", "styles.css", "manifest.json", "integrity.json", "player-policy.json", "storycanvas-player.js"
        };
        var physical = new Dictionary<string, FileInfo>(StringComparer.Ordinal); var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase); DirectoryInfo? assets = null;
        foreach (var entry in new DirectoryInfo(full).EnumerateFileSystemInfos())
        {
            RejectReparse(entry); if (!names.Add(entry.Name)) throw new InvalidDataException("The accessible-player folder contains case-colliding paths.");
            if (entry is DirectoryInfo child)
            {
                if (child.Name != "assets" || assets != null) throw new InvalidDataException("The accessible-player folder contains an unexpected directory.");
                assets = child;
            }
            else if (entry is FileInfo file)
            {
                if (!required.Contains(file.Name)) throw new InvalidDataException("The accessible-player folder contains an unexpected top-level file.");
                physical.Add(file.Name, file);
            }
        }
        if (!required.SetEquals(physical.Keys)) throw new InvalidDataException("The accessible-player folder is missing its closed top-level inventory.");
        var assetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in assets?.EnumerateFileSystemInfos() ?? Enumerable.Empty<FileSystemInfo>())
        {
            RejectReparse(entry); if (entry is not FileInfo file || !assetNames.Add(entry.Name)) throw new InvalidDataException("The accessible-player assets contain a directory or case collision.");
            var relative = "assets/" + file.Name; if (!AssetPath.IsMatch(relative)) throw new InvalidDataException("An accessible-player asset path is outside the hash-name contract."); physical.Add(relative, file);
        }
        if (physical.Count > 4102) throw new InvalidDataException("The accessible-player folder exceeds its file-count bound.");
        long total = 0; var bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal); var evidence = new Dictionary<string, StoryHtmlVerifiedFile>(StringComparer.Ordinal);
        foreach (var item in physical.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            var maximum = item.Key.StartsWith("assets/", StringComparison.Ordinal) ? 64L*1024*1024 : item.Key.EndsWith(".json", StringComparison.Ordinal) ? 64L*1024*1024 : item.Key=="styles.css" ? 1024L*1024 : 128L*1024*1024;
            if (item.Value.Length < 1 || item.Value.Length > maximum || total > MaximumTotalBytes-item.Value.Length) throw new InvalidDataException("The accessible-player output exceeds a file or total byte bound."); total += item.Value.Length;
            var value=File.ReadAllBytes(item.Value.FullName); if(value.LongLength!=item.Value.Length)throw new IOException("An accessible-player file changed while being read."); bytes.Add(item.Key,value); evidence.Add(item.Key,new StoryHtmlVerifiedFile(item.Key,value.LongLength,Convert.ToHexString(SHA256.HashData(value))));
        }
        var runtime=StoryHtmlPlayerRuntime.GetScript(); if(!bytes["storycanvas-player.js"].SequenceEqual(runtime.GetUtf8Bytes())||evidence["storycanvas-player.js"].Sha256!=runtime.Sha256)throw new InvalidDataException("The accessible-player runtime is not the exact embedded local resource.");
        using var policy=ParseJson(bytes["player-policy.json"],"player-policy.json");using var manifest=ParseJson(bytes["manifest.json"],"manifest.json");using var integrity=ParseJson(bytes["integrity.json"],"integrity.json");
        RequireProperties(policy.RootElement,"schema","title","slideCount","sourceClassification","targetClassification","runtime","controls","behavior","sourceFiles");
        if(policy.RootElement.GetProperty("schema").GetString()!="storycanvas-player-policy-v1"||policy.RootElement.GetProperty("sourceClassification").GetString()!="static-accessible-html-v1"||policy.RootElement.GetProperty("targetClassification").GetString()!="interactive-accessible-html-v1")throw new InvalidDataException("The accessible-player policy schema or classification is unsupported.");
        var title=RequiredString(policy.RootElement,"title",16384);var slideCount=RequiredInt(policy.RootElement,"slideCount",1,256);
        var runtimeNode=policy.RootElement.GetProperty("runtime");RequireProperties(runtimeNode,"path","size","sha256");if(runtimeNode.GetProperty("path").GetString()!="storycanvas-player.js"||runtimeNode.GetProperty("size").GetInt64()!=runtime.Utf8Size||runtimeNode.GetProperty("sha256").GetString()!=runtime.Sha256)throw new InvalidDataException("The accessible-player runtime policy disagrees with exact bytes.");
        VerifyControls(policy.RootElement.GetProperty("controls"));VerifyBehavior(policy.RootElement.GetProperty("behavior"));VerifySourceFiles(policy.RootElement.GetProperty("sourceFiles"),evidence);
        RequireProperties(manifest.RootElement,"schema","title","canvas","slides","assets");if(manifest.RootElement.GetProperty("schema").GetString()!="storycanvas-html-plan-v1"||manifest.RootElement.GetProperty("title").GetString()!=title)throw new InvalidDataException("The static manifest identity disagrees with player policy.");var slides=manifest.RootElement.GetProperty("slides");if(slides.ValueKind!=JsonValueKind.Array||slides.GetArrayLength()!=slideCount)throw new InvalidDataException("The static manifest slide count disagrees with player policy.");
        VerifyIntegrity(integrity.RootElement,evidence);
        var html=Decode(bytes["index.html"],"index.html");var css=Decode(bytes["styles.css"],"styles.css");VerifyHtml(html,slideCount);VerifyCss(css);
        return new StoryHtmlPlayerVerification(full,title,slideCount,runtime.Sha256,evidence.Values.OrderBy(file=>file.RelativePath,StringComparer.Ordinal).ToList().AsReadOnly());
    }

    private static void VerifyControls(JsonElement controls)
    {
        RequireProperties(controls,"previous","next","position");var previous=controls.GetProperty("previous");var next=controls.GetProperty("next");var position=controls.GetProperty("position");RequireProperties(previous,"id","label");RequireProperties(next,"id","label");RequireProperties(position,"id","role","live");
        if(previous.GetProperty("id").GetString()!="storycanvas-player-previous"||previous.GetProperty("label").GetString()!="Previous slide"||next.GetProperty("id").GetString()!="storycanvas-player-next"||next.GetProperty("label").GetString()!="Next slide"||position.GetProperty("id").GetString()!="storycanvas-player-position"||position.GetProperty("role").GetString()!="status"||position.GetProperty("live").GetString()!="polite")throw new InvalidDataException("The accessible-player control policy is unsupported.");
    }
    private static void VerifyBehavior(JsonElement behavior){RequireProperties(behavior,"maximumSlides","progressiveFallbackAllVisible","focusDestinationHeading","usesNetwork");if(behavior.GetProperty("maximumSlides").GetInt32()!=256||behavior.GetProperty("progressiveFallbackAllVisible").GetBoolean()!=true||behavior.GetProperty("focusDestinationHeading").GetBoolean()!=true||behavior.GetProperty("usesNetwork").GetBoolean()!=false)throw new InvalidDataException("The accessible-player behavior policy is unsupported.");}
    private static void VerifySourceFiles(JsonElement files,IReadOnlyDictionary<string,StoryHtmlVerifiedFile> evidence)
    {
        if(files.ValueKind!=JsonValueKind.Array||files.GetArrayLength()<4||files.GetArrayLength()>4100)throw new InvalidDataException("The source lineage file list is invalid.");var seen=new HashSet<string>(StringComparer.Ordinal);string? previous=null;
        foreach(var file in files.EnumerateArray()){RequireProperties(file,"path","size","sha256");var path=RequiredString(file,"path",128);var size=file.GetProperty("size").GetInt64();var sha=file.GetProperty("sha256").GetString()!;if(size<1||!IsSha(sha)||!seen.Add(path)||(previous!=null&&StringComparer.Ordinal.Compare(previous,path)>=0)||path.StartsWith('/')||path.Contains('\\')||path.Split('/').Any(segment=>segment is "" or "." or ".."))throw new InvalidDataException("A source lineage file is unsafe, duplicate or unordered.");previous=path;if((path.StartsWith("assets/",StringComparison.Ordinal)||path=="manifest.json")&&(!evidence.TryGetValue(path,out var physical)||physical.Size!=size||physical.Sha256!=sha))throw new InvalidDataException("An unchanged source-lineage file disagrees with player output.");}
        if(!seen.Contains("index.html")||!seen.Contains("styles.css")||!seen.Contains("manifest.json")||!seen.Contains("integrity.json")||seen.Contains("storycanvas-player.js")||seen.Contains("player-policy.json")||!new HashSet<string>(seen.Where(path=>path.StartsWith("assets/",StringComparison.Ordinal)),StringComparer.Ordinal).SetEquals(evidence.Keys.Where(path=>path.StartsWith("assets/",StringComparison.Ordinal))))throw new InvalidDataException("The source lineage inventory is incomplete or contains interactive/asset drift.");
    }
    private static void VerifyIntegrity(JsonElement root,IReadOnlyDictionary<string,StoryHtmlVerifiedFile> evidence)
    {
        RequireProperties(root,"schema","files");if(root.GetProperty("schema").GetString()!="storycanvas-integrity-v1")throw new InvalidDataException("The player integrity schema is unsupported.");var files=root.GetProperty("files");if(files.ValueKind!=JsonValueKind.Array||files.GetArrayLength()!=evidence.Count-1)throw new InvalidDataException("The player integrity file count is invalid.");var seen=new HashSet<string>(StringComparer.Ordinal);string? previous=null;foreach(var item in files.EnumerateArray()){RequireProperties(item,"path","size","sha256");var path=RequiredString(item,"path",128);if(path=="integrity.json"||!seen.Add(path)||(previous!=null&&StringComparer.Ordinal.Compare(previous,path)>=0)||!evidence.TryGetValue(path,out var actual)||item.GetProperty("size").GetInt64()!=actual.Size||item.GetProperty("sha256").GetString()!=actual.Sha256)throw new InvalidDataException("A player integrity record is missing, unordered or incorrect.");previous=path;}if(!seen.SetEquals(evidence.Keys.Where(path=>path!="integrity.json")))throw new InvalidDataException("The player integrity inventory is incomplete.");
    }
    private static void VerifyHtml(string html,int slideCount)
    {
        string controls="<div class=\"storycanvas-player-controls\" role=\"group\" aria-label=\"Course slide controls\"><button type=\"button\" id=\"storycanvas-player-previous\">Previous slide</button><p id=\"storycanvas-player-position\" role=\"status\" aria-live=\"polite\">All course sections are visible until interactive navigation starts.</p><button type=\"button\" id=\"storycanvas-player-next\">Next slide</button></div>";
        if(!html.StartsWith("<!doctype html>\n<html lang=\"en\">",StringComparison.OrdinalIgnoreCase)||Count(html,controls)!=1||Count(html,"<script src=\"storycanvas-player.js\"></script>")!=1||Regex.Matches(html,"<\\s*script\\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant).Count!=1||Regex.Matches(html,"<\\s*button\\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant).Count!=2||Count(html,"class=\"slide-section\"")!=slideCount||Count(html,"<nav aria-label=\"Slide navigation\">")!=1||EventAttribute.IsMatch(StoryHtmlExportVerifier.StartTags(html))||ForbiddenElement.IsMatch(html)||!StoryHtmlExportVerifier.HasExactlyTheExportPolicy(html))throw new InvalidDataException("The accessible-player launch document is outside the exact semantic contract.");
        for(var i=1;i<=slideCount;i++)if(Count(html,"id=\"slide-"+i+"\"")!=1||Count(html,"href=\"#slide-"+i+"\"")!=1)throw new InvalidDataException("The accessible-player slide/link identity sequence is incomplete.");
        foreach(Match match in UrlAttribute.Matches(html)){var name=match.Groups["name"].Value.ToLowerInvariant();var value=match.Groups["value"].Value;var allowed=name=="href"?(value=="styles.css"||value=="#course"||Regex.IsMatch(value,"\\A#slide-[1-9][0-9]*\\z",RegexOptions.CultureInvariant)):name=="src"&&(value=="storycanvas-player.js"||AssetPath.IsMatch(value));if(!allowed)throw new InvalidDataException("The accessible-player launch document contains an external or unsupported URL.");}
    }
    private static void VerifyCss(string css){var lowered=css.ToLowerInvariant();if(lowered.Contains("@import")||lowered.Contains("url(")||lowered.Contains("expression(")||lowered.Contains("javascript:")||lowered.Contains("http:")||lowered.Contains("https:")||lowered.Contains("//")||!css.Contains(":focus-visible",StringComparison.Ordinal)||!css.Contains("prefers-reduced-motion",StringComparison.Ordinal)||!css.Contains(".storycanvas-player-controls button:focus-visible",StringComparison.Ordinal))throw new InvalidDataException("The accessible-player CSS is active, external or missing focus/reduced-motion safeguards.");}
    private static JsonDocument ParseJson(byte[] bytes,string name){if(bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))throw new InvalidDataException(name+" must be no-BOM UTF-8.");try{return JsonDocument.Parse(bytes,new JsonDocumentOptions{AllowTrailingCommas=false,CommentHandling=JsonCommentHandling.Disallow,MaxDepth=32});}catch(JsonException exception){throw new InvalidDataException(name+" is not strict bounded JSON.",exception);}}
    private static string Decode(byte[] bytes,string name){if(bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))throw new InvalidDataException(name+" must be no-BOM UTF-8.");try{return StrictUtf8.GetString(bytes);}catch(DecoderFallbackException exception){throw new InvalidDataException(name+" is not strict UTF-8.",exception);}}
    private static void RequireProperties(JsonElement value,params string[] expected){if(value.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("A player JSON record is not an object.");var names=value.EnumerateObject().Select(item=>item.Name).ToArray();if(names.Length!=expected.Length||!new HashSet<string>(names,StringComparer.Ordinal).SetEquals(expected))throw new InvalidDataException("A player JSON record is outside the closed schema.");}
    private static string RequiredString(JsonElement parent,string name,int maximum){var value=parent.GetProperty(name);if(value.ValueKind!=JsonValueKind.String)throw new InvalidDataException(name+" must be a string.");var result=value.GetString()!;if(string.IsNullOrWhiteSpace(result)||result.Length>maximum)throw new InvalidDataException(name+" is blank or too long.");return result;}
    private static int RequiredInt(JsonElement parent,string name,int minimum,int maximum){if(!parent.GetProperty(name).TryGetInt32(out var result)||result<minimum||result>maximum)throw new InvalidDataException(name+" is outside its bound.");return result;}
    private static bool IsSha(string value)=>value.Length==64&&value.All(character=>character is >= '0' and <= '9' or >= 'A' and <= 'F');
    private static int Count(string value,string token){int count=0,index=0;while((index=value.IndexOf(token,index,StringComparison.Ordinal))>=0){count++;index+=token.Length;}return count;}
    private static void RejectReparse(FileSystemInfo item){if((item.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Symbolic links and reparse points are not allowed in accessible-player output.");}
}
