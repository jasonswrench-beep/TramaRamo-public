using System.Reflection;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TramaRamo.Core;

internal static class Program
{
    private static bool _saveImages;
    private static string _output = "";

    [STAThread]
    private static int Main(string[] args)
    {
        string Option(string name, string fallback)
        {
            var index = Array.IndexOf(args, name);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
        }
        var apaPath = Option("--apa", CorpusPaths.Resolve(@"{articulate-projects}\Understanding the 7th Edition of APA Style.story"));
        var coronaPath = Option("--corona", CorpusPaths.Resolve(@"{articulate-projects}\Coronavirus Presentation - backup.story"));
        var output = Path.GetFullPath(Option("--output", Path.Combine(Environment.CurrentDirectory, "rendering-check-output")));
        Directory.CreateDirectory(output);
        _saveImages = args.Contains("--images", StringComparer.Ordinal);
        _output = output;
        var checks = new List<object>();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var method = typeof(TramaRamo.App.MainWindow).GetMethod("CreateText", BindingFlags.Static | BindingFlags.NonPublic)!;
        var apa = StoryProject.Open(apaPath);
        var body = apa.Slides.Single(x => x.PartName == "story/slides/slide40.xml").Objects.Single(x => x.Id == "cc7c3cf5-ba4e-4e4f-870f-4817f5bfbd26");
        Canvas Render(StoryObject value) => (Canvas)method.Invoke(null, [value])!;
        var natural = Render(body); Arrange(natural, body.Width, body.Height);
        var stack = (StackPanel)natural.Children[0];
        var pixels = Snapshot(natural, 402, 180, "apa-note-text.png");
        var overflowInk = CountInk(pixels, 402, 82, 179);
        Require(body.TextFitMode == "none" && body.WordWrap && !natural.ClipToBounds && overflowInk > 20, "Source default no-autofit keeps all overflow lines visible");
        checks.Add(new { check = "Big Note overflow", sourceMode = body.TextFitMode, boxHeight = body.Height, textHeight = stack.Height, overflowInk });
        var superscript = stack.Children.OfType<TextBlock>().SelectMany(x => x.Inlines.OfType<Run>()).Single(x => x.Text == "th");
        Require(superscript.BaselineAlignment == BaselineAlignment.Superscript && superscript.FontSize < 15, "Source superscript renders raised and smaller");
        checks.Add(new { check = "Superscript", superscript.FontSize, baseline = superscript.BaselineAlignment.ToString() });
        typeof(StoryObject).GetProperty("TextFitMode")!.SetValue(body, "shrink");
        var shrunk = Render(body); Arrange(shrunk, body.Width, body.Height);
        var shrunkStack = (StackPanel)shrunk.Children[0];
        Require(shrunkStack.Height <= body.Height + .15, "Opt-in shrinking fits the anchor height");
        var shrunkPixels = Snapshot(shrunk, 402, 180, "apa-note-shrink.png");
        var shrinkOverflowInk = CountInk(shrunkPixels, 402, 82, 179);
        Require(shrinkOverflowInk == 0, "Fitted text stays within the source anchor");
        checks.Add(new { check = "Source opt-in fitting", body.Height, textHeight = shrunkStack.Height, shrinkOverflowInk });
        typeof(StoryObject).GetProperty("TextFitMode")!.SetValue(body, "none");
        typeof(StoryObject).GetProperty("VerticalAlignment")!.SetValue(body, "bottom");
        var bottom = Render(body);
        Require(Canvas.GetTop((StackPanel)bottom.Children[0]) < 0, "Bottom-anchored no-autofit text overflows upward");
        checks.Add(new { check = "Bottom anchoring", y = Canvas.GetTop((StackPanel)bottom.Children[0]) });
        var corona = StoryProject.Open(coronaPath);
        var title = corona.Slides.Single(x => x.PartName == "story/slides/slide27.xml").Objects.Single(x => x.Id == "f5f97f28-7033-481d-ab29-111ddcf905bf");
        Require(title.TextFitMode == "shrink" && title.TextRuns[0].FontFamily == "Articulate Extrabold" && title.TextRuns[0].FontSize == 24, "Matched computed styles restore the actual saved 24-point title");
        checks.Add(new { check = "Matched formatted styles", title.TextFitMode, title.TextRuns[0].FontFamily, title.TextRuns[0].FontSize });
        typeof(StoryObject).GetProperty("WordWrap")!.SetValue(body, false);
        var nowrapCanvas = Render(body);
        Require(((StackPanel)nowrapCanvas.Children[0]).Children.OfType<TextBlock>().All(x => x.TextWrapping == TextWrapping.NoWrap), "Source explicit wrap=false is respected");
        checks.Add(new { check = "Explicit no-wrap rendering mode", note = "Mode applied to the real long-note content for an independent overflow case" });
        File.WriteAllText(Path.Combine(output, "render-probe-results.json"), JsonSerializer.Serialize(checks, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(checks));
        app.Shutdown(); return 0;
    }

    private static void Arrange(FrameworkElement element, double width, double height)
    {
        element.Measure(new Size(width, height)); element.Arrange(new Rect(0, 0, width, height)); element.UpdateLayout();
    }
    private static byte[] Snapshot(FrameworkElement element, int width, int height, string path)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(element);
        if (_saveImages)
        {
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(_output, path)); encoder.Save(file);
        }
        var pixels = new byte[width * height * 4]; bitmap.CopyPixels(pixels, width * 4, 0); return pixels;
    }
    private static int CountInk(byte[] pixels, int width, int y0, int y1)
    {
        var count = 0; for(var y = y0; y <= y1; y++) for(var x = 0; x < width; x++) if(pixels[(y * width + x) * 4 + 3] > 20) count++; return count;
    }
    private static void Require(bool condition, string message) { if(!condition) throw new InvalidOperationException(message); }
}
