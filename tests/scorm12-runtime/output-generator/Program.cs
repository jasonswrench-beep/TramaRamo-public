// Generates real StoryCanvas export output through the same Core chain as the HTML export dialog:
// <root>/static (static HTML), <root>/player (accessible HTML player) and <root>/scorm-runtime (SCORM 1.2 resume runtime).
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using TramaRamo.Core;
if (args.Length != 1) { Console.Error.WriteLine("usage: ScoGen <fresh output parent folder>"); return 2; }
var root = Path.GetFullPath(args[0]); if (Directory.Exists(root)) { Console.Error.WriteLine("output parent must be fresh"); return 2; }
Directory.CreateDirectory(root);
var project = StoryProject.CreateNew(Path.Combine(root, "course.story"), new());
var scene = project.Scenes[0];
project.CreateBlankSlide(scene, new() { Name = "Second slide" });
project.CreateBlankSlide(scene, new() { Name = "Third slide" });
var index = 0;
foreach (var slide in project.Slides.ToArray())
    project.CreateObject(project.Slides[index], new() { Text = $"Body text for slide {++index}", Name = $"Body {index}" });
// A realistic paragraph in a fixed-size box, so text-spacing and zoom checks have something to overflow.
project.CreateObject(project.Slides[0], new() { Name = "Paragraph", X = 40, Y = 200, Width = 600, Height = 160, FontSize = 20,
    Text = "Customers call when something is wrong. Listen first, confirm what you heard, and explain the next step in plain words before you act." });
// A large bold heading, so browser checks can compare authored run sizes.
var heading = project.CreateObject(project.Slides[0], new() { Name = "Heading", X = 40, Y = 130, Width = 600, Height = 60, FontSize = 36, Text = "Handling customer calls" });
project.UpdateTextStyle(heading, 0, new(Bold: true));
// A bulleted checklist with a subscript, written the way Storyline stores list and elevation styles
// (the editor has no list command yet), so browser checks see real list markers.
var checklist = project.CreateObject(project.Slides[0], new() { Name = "Checklist", X = 700, Y = 200, Width = 500, Height = 200, FontSize = 20, Text = "Listen\nConfirm\nExplain the next step\nCO2 levels" });
var listCopy = Path.Combine(root, "course-lists.story"); project.SaveCopy(listCopy);
using (var zip = ZipFile.Open(listCopy, ZipArchiveMode.Update))
{
    var entry = zip.GetEntry(checklist.PartName.TrimStart('/'))!; string xml; using (var reader = new StreamReader(entry.Open())) xml = reader.ReadToEnd(); entry.Delete();
    var slideXml = XDocument.Parse(xml); var node = slideXml.Descendants().Single(e => (string?)e.Attribute("g") == checklist.Id);
    foreach (var name in new[] { "text", "fmtText" })
    {
        var element = node.Elements().Single(e => e.Name.LocalName == name); var doc = XDocument.Parse(element.Value);
        var blocks = doc.Descendants().Where(e => e.Name.LocalName == "Block").ToArray();
        foreach (var block in blocks[..3]) block.Element("Style")!.Add(new XElement("ListStyle", new XAttribute("ListType", "Bullet"), new XAttribute("BulletChar", "\u2022")));
        var span = blocks[3].Element("Span")!; var style = span.Element("Style")!; span.Remove();
        XElement Part(string text, string elevation) => new("Span", new XAttribute("Text", text), new XElement(style.Name, style.Attributes().Where(a => a.Name != "Elevation"), new XAttribute("Elevation", elevation)));
        blocks[3].Add(Part("CO", "Normal"), Part("2", "Subscript"), Part(" levels", "Normal"));
        element.Value = doc.Root!.ToString(SaveOptions.DisableFormatting);
    }
    using var writer = new StreamWriter(zip.CreateEntry(checklist.PartName.TrimStart('/')).Open(), new UTF8Encoding(false)); writer.Write(slideXml.ToString(SaveOptions.DisableFormatting));
}
project = StoryProject.Open(listCopy);
var plan = project.CreateAccessibleHtmlExportPlan(project.Slides, new Dictionary<StoryHtmlDescriptionKey, string>(), "SCORM browser check");
if (plan.HasUnresolvedInclusion) { Console.Error.WriteLine("unresolved inclusion"); return 3; }
var written = project.WriteAccessibleHtmlExport(plan, Path.Combine(root, "static"));
var playerPlan = StoryHtmlPlayerPackaging.CreatePlan(written.Destination, StoryHtmlPlayerRuntime.GetScript());
var player = StoryHtmlPlayerPackagingWriter.WriteFresh(playerPlan, Path.Combine(root, "player"));
var playerVerified = StoryHtmlPlayerVerifier.Verify(player.DestinationDirectory);
Console.WriteLine($"player={player.DestinationDirectory} slides={playerVerified.SlideCount}");
var packagePlan = StoryScorm12Packaging.CreatePlan(written.Destination, "storycanvas-browser-check", plan.Title);
var scoPlan = StoryScorm12Packaging.CreateScoExportPlan(packagePlan, StoryScorm12Packaging.GetRuntimeScript());
var integration = StoryScorm12Packaging.CreateResumeIntegrationPlan(scoPlan, StoryScorm12Packaging.GetLocationScript());
var bootstrap = StoryScorm12Packaging.RenderResumeBootstrap(integration);
var outputPlan = StoryScorm12Packaging.CreateResumeOutputPlan(integration, bootstrap);
var metadata = StoryScorm12Packaging.RenderResumeRuntimeMetadata(outputPlan);
var runtime = StoryScorm12Packaging.WriteResumeOutput(outputPlan, metadata, Path.Combine(root, "scorm-runtime"));
var verified = StoryScorm12Packaging.VerifyResumeOutput(runtime.DestinationDirectory);
Console.WriteLine($"slides={plan.Slides.Count} runtime={runtime.DestinationDirectory} verified={verified.Directory}");
foreach (var file in Directory.EnumerateFiles(runtime.DestinationDirectory, "*", SearchOption.AllDirectories).Order())
    Console.WriteLine($"  {Path.GetRelativePath(runtime.DestinationDirectory, file)} {new FileInfo(file).Length}");
return 0;
