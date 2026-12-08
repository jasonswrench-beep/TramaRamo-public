using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Xml.Linq;
using TramaRamo.Core;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var output = System.IO.Path.GetFullPath(args.Length > 0 ? args[0] : "quiz-rendering-check-output");
        Directory.CreateDirectory(output);
        var corpusRoot = args.Length > 1 ? CorpusPaths.Resolve(args[1]) : CorpusPaths.Resolve(@"{cmm125-2017}");
        var results = new List<object>();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var glyphRenderer = typeof(TramaRamo.App.MainWindow).GetMethod("CreateChoiceGlyph", BindingFlags.NonPublic | BindingFlags.Static)!;
        var textRenderer = typeof(TramaRamo.App.MainWindow).GetMethod("CreateText", BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (var module in new[] { "1", "5", "6" })
        {
            var path = System.IO.Path.Combine(corpusRoot, "M" + module, "Sample Quiz Module " + module + ".story");
            var before = Hash(path);
            var project = StoryProject.Open(path);
            using var zip = ZipFile.OpenRead(path);
            var controls = 0; var selected = 0; var containers = 0;
            foreach (var slide in project.Slides)
            {
                using var stream = zip.GetEntry(slide.PartName)!.Open();
                var xml = XDocument.Load(stream);
                var elements = xml.Descendants().Where(element => Attr(element, "g").Length > 0).GroupBy(element => Attr(element, "g")).ToDictionary(group => group.Key, group => group.First());
                foreach (var item in slide.Objects.Concat(slide.Layers.SelectMany(layer => layer.Objects)))
                {
                    if (item.Kind == "multiChoiceIntr") { Require(item.IsVisualContainer, "Logical interaction emitted visible placeholder art"); containers++; }
                    if (item.Kind != "radio" || !item.IsVisible || !elements.TryGetValue(item.Id, out var source)) continue;
                    var states = source.Element("stateLst")?.Elements().ToArray() ?? [];
                    if (states.Length == 0) continue;
                    var normal = states.First(state => Attr(state, "name") == "Normal");
                    var normalShape = normal.Element("shapeLst")!.Elements().Single(element => Attr(element, "g") == Attr(normal, "defG"));
                    var expected = normalShape.Element("plain")?.Value ?? "";
                    var visual = item.StateVisuals.FirstOrDefault(child => child.ChoiceGlyph != null);
                    Require(visual != null, "Missing visual for answer " + slide.PartName + ":" + item.Id);
                    Require(item.Text == expected && visual!.Text == expected && expected.Length > 0, "Choice label was not inherited from its actual Normal state");
                    Require(!item.IsEditableText && !item.CanEditBounds && !visual.IsEditableText && !visual.CanEditBounds && visual.IsInherited, "Quiz visual unexpectedly became editable");
                    var reserve = double.Parse(Attr(normalShape.Element("margins"), "l", "0"), System.Globalization.CultureInfo.InvariantCulture);
                    Require(visual.MarginLeft >= reserve, "Choice text overlaps the reserved glyph margin");
                    var isSelected = Attr(source, "initState") == "Selected";
                    Require(visual.ChoiceGlyph!.Kind == "radio" && visual.ChoiceGlyph.IsSelected == isSelected, "Stored initial selected state was not respected");
                    var canvas = (Canvas)glyphRenderer.Invoke(null, [visual.ChoiceGlyph, visual.Width, visual.Height])!;
                    Require(canvas.Children[0] is Ellipse && canvas.Children.Count == (isSelected ? 2 : 1), "Radio glyph/selected mark did not render");
                    var text = (Canvas)textRenderer.Invoke(null, [visual])!;
                    Require(text.Children.Count > 0, "Choice label has no text visual");
                    controls++; if (isSelected) selected++;
                }
            }
            Require(controls >= 40 && containers >= 10 && selected >= 10, "Expected question-bank/quiz controls were not covered");
            Require(!project.IsDirty && before == Hash(path), "Opening quiz visuals changed source bytes");
            if (module == "5")
            {
                var target = project.Slides.Single(slide => slide.PartName == "story/slides/slide4.xml");
                var labels = target.Objects.Where(item => item.Kind == "radio").Select(item => item.Text).ToArray();
                Require(labels.ToHashSet(StringComparer.Ordinal).SetEquals(["people-oriented", "content-oriented", "action-oriented", "time-oriented"]), "Reported question's four labels were not restored");
                var noOp = System.IO.Path.Combine(output, "quiz-m5-no-op-" + Guid.NewGuid().ToString("N") + ".story");
                project.SaveCopy(noOp); Require(before == Hash(noOp), "Quiz no-op copy was not byte identical");
            }
            results.Add(new { project = System.IO.Path.GetFileName(path), controls, selected, containers, sourceSha256 = before, passed = true });
        }
        var fixture = CheckboxFixture(output);
        var fixtureProject = StoryProject.Open(fixture);
        var checkbox = fixtureProject.Slides.Single().Objects.Single();
        var checkboxVisual = checkbox.StateVisuals.Single();
        Require(checkboxVisual.Text == "An authored checkbox choice" && checkboxVisual.ChoiceGlyph is { Kind: "checkbox", IsSelected: true }, "Checkbox state inheritance failed");
        var checkboxCanvas = (Canvas)glyphRenderer.Invoke(null, [checkboxVisual.ChoiceGlyph!, checkboxVisual.Width, checkboxVisual.Height])!;
        Require(checkboxCanvas.Children[0] is Rectangle && checkboxCanvas.Children[1] is Polyline, "Checkbox square/check mark did not render");
        results.Add(new { check = "Synthetic selected checkbox with inherited label", passed = true });
        var callCenter = System.IO.Path.Combine(Environment.CurrentDirectory, "work", "storycanvas-v03", "call-center-source.story");
        if (File.Exists(callCenter))
        {
            var before = Hash(callCenter); var source = StoryProject.Open(callCenter);
            var play = source.Slides.SelectMany(slide => slide.Layers.SelectMany(layer => layer.Objects)).Single(item => item.Id == "cb42af6a-9ffd-422d-8700-073f57c6a68e");
            Require(play.StateVisuals.Single() is { Text: "PLAY", Geometry: "pill", ChoiceGlyph: null }, "Ordinary button-state rendering regressed");
            Require(before == Hash(callCenter), "Button-state regression check changed source bytes");
            results.Add(new { check = "Existing Call Center PLAY button", passed = true });
        }
        CorpusPaths.WriteAllText(System.IO.Path.Combine(output, "quiz-rendering-check-results.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(results)); app.Shutdown(); return 0;
    }
    private static string Attr(XElement? element, string name, string fallback = "") => (string?)element?.Attribute(name) ?? fallback;
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static string CheckboxFixture(string output)
    {
        var path = System.IO.Path.Combine(output, "checkbox-" + Guid.NewGuid().ToString("N") + ".story");
        var rich = new XElement("Document", new XElement("Content", new XElement("Block", new XElement("Span", new XAttribute("Text", "An authored checkbox choice"))))).ToString();
        var normal = new XElement("checkBox", new XAttribute("g", "normal-shape"), new XElement("stateLst"), new XElement("loc", new XAttribute("l", "0"), new XAttribute("t", "0"), new XAttribute("r", "300"), new XAttribute("b", "43")), new XElement("text", rich), new XElement("plain", "An authored checkbox choice"), new XElement("margins", new XAttribute("l", "33")));
        var selected = new XElement("checkBox", new XAttribute("g", "selected-shape"), new XElement("stateLst"), new XElement("loc", new XAttribute("l", "0"), new XAttribute("t", "0"), new XAttribute("r", "200"), new XAttribute("b", "43")), new XElement("plain", "An authored checkbox choice"));
        var control = new XElement("checkBox", new XAttribute("g", "checkbox"), new XAttribute("initState", "Selected"), new XElement("loc", new XAttribute("l", "40"), new XAttribute("t", "100"), new XAttribute("r", "340"), new XAttribute("b", "143")), new XElement("stateLst", new XElement("checkBoxShapeState", new XAttribute("name", "Normal"), new XAttribute("defG", "normal-shape"), new XElement("shapeLst", normal)), new XElement("checkBoxShapeState", new XAttribute("name", "Selected"), new XAttribute("defG", "selected-shape"), new XElement("shapeLst", selected))));
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        void Part(string name, string content) { using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); writer.Write(content); }
        Part("story/story.xml", "<story><sceneLst><scene g=\"scene\" name=\"Fixture\"><sldIdLst><sldId>R1</sldId></sldIdLst></scene></sceneLst></story>");
        Part("story/_rels/story.xml.rels", "<Relationships><Relationship Id=\"R1\" Target=\"slides/slide.xml\"/></Relationships>");
        Part("story/slides/slide.xml", new XElement("sld", new XAttribute("g", "slide"), new XElement("shapeLst", control)).ToString());
        return path;
    }
}
