// Headless checks for the cross-platform shell: open each corpus course (a copy) read-only in the Avalonia
// MainWindow and compare what it shows with what Core reads directly. Usage: TramaRamo.DesktopShellChecks <repo root>
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Automation.Peers;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using TramaRamo.Core;
using TramaRamo.Desktop;

var root = args.Length > 0 ? Path.GetFullPath(args[0]) : Directory.GetCurrentDirectory();
var failures = 0;
var work = Path.Combine(Path.GetTempPath(), "tramaramo-desktop-shell-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(work);

void Check(string name, Func<Task> body)
{
    try { body().GetAwaiter().GetResult(); Console.WriteLine("PASS " + name); }
    catch (Exception ex) { failures++; Console.WriteLine("FAIL " + name + ": " + CorpusPaths.Redact(ex.Message)); }
}
static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

using var session = HeadlessUnitTestSession.StartNew(typeof(App));
// Runs a check body on the Avalonia thread and waits for all of it. HeadlessUnitTestSession.Dispatch has no overload for
// an async body without a result: `Dispatch(async () => ...)` binds to Dispatch<Task>(Func<Task>) and completes at the
// body's first await, so later failures were lost. Returning a value picks Dispatch<int>(Func<Task<int>>), which waits.
Task OnUi(Func<Task> body) => session.Dispatch<int>(async () => { await body(); return 0; }, CancellationToken.None);

Check("The shell starts with no course and a status message", () => OnUi(() =>
{
    var window = new MainWindow(); window.Show();
    Require(window.Project == null && window.SceneItems.Count == 0, "A course was open at start.");
    Require(window.StatusText.StartsWith("Open a Storyline course", StringComparison.Ordinal), "Unexpected start status: " + window.StatusText);
    Require(window.DetailLines.SequenceEqual(["No course is open."]), "Unexpected start details.");
    window.Close();
    return Task.CompletedTask;
}));

Check("A missing file reports a plain message and leaves no course open", () => OnUi(async () =>
{
    var window = new MainWindow(); window.Show();
    await window.OpenPathAsync(Path.Combine(work, "missing.story"));
    Require(window.Project == null, "A course opened from a missing file.");
    Require(window.StatusText.StartsWith("Couldn't open missing.story", StringComparison.Ordinal), "Unexpected status: " + window.StatusText);
    window.Close();
}));

Check("A cancelled file picker changes nothing", () => OnUi(async () =>
{
    var window = new MainWindow(); window.Show();
    window._pickStoryFile = () => Task.FromResult<string?>(null);
    var before = window.StatusText;
    await window.OpenAsync();
    Require(window.Project == null && window.StatusText == before, "Cancelling the picker changed the window.");
    window.Close();
}));

// The async dialog pattern (docs/avalonia-dialog-pattern.md), on a check-only dialog so it is tested apart from any feature.
static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
static void Settle() => Dispatcher.UIThread.RunJobs();

Check("Dialog pattern: Accept, Cancel and closing the window each settle Completion with the right answer", () => OnUi(async () =>
{
    var owner = new MainWindow(); owner.Show();
    var accepted = new ProbeDialog(); accepted.Show(owner); Settle();
    accepted.Answer.Text = "Scene 2"; Click(accepted.OkButton);
    Require(await accepted.Completion == "Scene 2" && accepted.WasAccepted && !accepted.IsVisible, "Accept did not close the dialog with its answer.");
    var cancelled = new ProbeDialog(); cancelled.Show(owner); Settle();
    cancelled.Answer.Text = "ignored"; Click(cancelled.CancelButton);
    Require(await cancelled.Completion == null && !cancelled.WasAccepted && !cancelled.IsVisible, "Cancel did not close the dialog with no answer.");
    var closed = new ProbeDialog(); closed.Show(owner); Settle();
    closed.Close();
    Require(await closed.Completion == null, "Closing the window was not treated as Cancel.");
    var invalid = new ProbeDialog(); invalid.Show(owner); Settle();
    invalid.Answer.Text = "  "; Click(invalid.OkButton); Settle();
    Require(invalid.IsVisible && !invalid.Completion.IsCompleted && invalid.Message.Text == ProbeDialog.EmptyMessage, "An invalid answer closed the dialog or showed no message.");
    invalid.Cancel();
    Require(await invalid.Completion == null, "Cancel after a validation message did not settle Completion.");
    owner.Close();
}));

Check("Dialog pattern: the production modal path (ShowModalAsync) returns the accepted answer", () => OnUi(async () =>
{
    var owner = new MainWindow(); owner.Show();
    var dialog = new ProbeDialog();
    var answer = dialog.ShowModalAsync(owner); Settle();
    Require(dialog.IsVisible && dialog.Owner == owner && !answer.IsCompleted, "ShowModalAsync did not show an owned dialog that waits for an answer.");
    dialog.Answer.Text = "Slide 4"; Click(dialog.OkButton);
    Require(await answer == "Slide 4", "ShowModalAsync did not return the accepted answer.");
    var cancelled = new ProbeDialog();
    var none = cancelled.ShowModalAsync(owner); Settle();
    cancelled.Cancel();
    Require(await none == null, "A cancelled modal dialog did not return null.");
    owner.Close();
}));

Check("Dialog pattern: a dialog opens focused on its first control, Escape cancels and Enter accepts", () => OnUi(async () =>
{
    var owner = new MainWindow(); owner.Show();
    var dialog = new ProbeDialog(); dialog.Show(owner); Settle();
    Require(ReferenceEquals(dialog.FocusedElement, dialog.Answer), "The dialog did not open with focus on its first field (focused: " + (dialog.FocusedElement?.GetType().Name ?? "none") + ").");
    dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Settle();
    Require(await dialog.Completion == null && !dialog.IsVisible, "Escape did not cancel the dialog.");
    var entered = new ProbeDialog(); entered.Show(owner); Settle();
    entered.Answer.Text = "Quiz";
    entered.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); Settle();
    Require(entered.Completion.IsCompleted && await entered.Completion == "Quiz", "Enter did not accept the dialog.");
    var chosen = new ProbeDialog { FocusOk = true }; chosen.Show(owner); Settle();
    Require(ReferenceEquals(chosen.FocusedElement, chosen.OkButton), "A dialog's chosen first control did not get focus.");
    chosen.Cancel(); await chosen.Completion;
    owner.Close();
}));

Check("Dialog pattern: the main window shows one dialog at a time and returns focus to the control that opened it", () => OnUi(async () =>
{
    var window = new MainWindow(); window.Show(); Settle();
    var first = new ProbeDialog();
    var shown = 0;
    Task<string?> ShowNonModal(ProbeDialog d) { shown++; d.Show(window); return d.Completion; }
    var running = window.RunDialogAsync<ProbeDialog, string>(first, ShowNonModal, window.OpenButton); Settle();
    Require(window.IsDialogOpen && shown == 1, "The first dialog did not open.");
    var second = await window.RunDialogAsync<ProbeDialog, string>(new ProbeDialog(), ShowNonModal, window.OpenButton);
    Require(second == null && shown == 1, "A second dialog opened while one was already open.");
    first.Answer.Text = "done"; Click(first.OkButton);
    Require(await running == "done" && !window.IsDialogOpen, "The first dialog's answer did not come back.");
    Settle();
    Require(ReferenceEquals(window.FocusManager?.GetFocusedElement(), window.OpenButton), "Focus did not return to the control that opened the dialog.");
    window.Close();
}));

Check("Caption tracks: unavailable with no course; a new course shows the empty message, focuses Close, and changes nothing", () =>
{
    var path = Path.Combine(work, "new-course.story");
    StoryProject.CreateNew(path, new StoryNewProjectOptions { Title = "Caption check" });
    var before = Hash(path);
    return OnUi(async () =>
    {
        var window = new MainWindow(); window.Show();
        Require(!window.CaptionTracksButton.IsEnabled, "Caption tracks was available with no course open.");
        await window.OpenPathAsync(path);
        Require(window.Project != null && window.CaptionTracksButton.IsEnabled, "Caption tracks was not available after opening a course.");
        CaptionTracksDialog? seen = null;
        window._showCaptionTracksDialog = dialog =>
        {
            seen = dialog; dialog.Show(window); Settle();
            Require(dialog.Owner == window && dialog.Title == "Caption tracks", "The caption dialog is not owned by the window or has the wrong title.");
            Require(dialog.Heading.Text == CaptionTracksDialog.EmptyMessage && !dialog.TrackSelector.IsVisible && !dialog.CueText.IsVisible, "The empty course did not show the empty message alone.");
            Require(dialog.CloseButton.IsDefault && dialog.CloseButton.IsCancel && ReferenceEquals(dialog.FocusedElement, dialog.CloseButton), "Close is not focused, default and cancel in the empty viewer.");
            Click(dialog.CloseButton);
            return dialog.Completion;
        };
        await window.InspectCaptionTracksAsync(); Settle();
        Require(seen != null && !seen.IsVisible && !window.IsDialogOpen, "The caption dialog did not open and close.");
        Require(ReferenceEquals(window.FocusManager?.GetFocusedElement(), window.CaptionTracksButton), "Focus did not return to Caption tracks.");
        window.Close();
    }).ContinueWith(t =>
    {
        t.GetAwaiter().GetResult();
        Require(Hash(path) == before, "Viewing caption tracks changed the course file.");
    });
});

// None of the corpus courses Core opens has caption tracks (2026-12-08), so the non-empty viewer runs on a fixture:
// a new course with one WebVTT and one SRT track added, as the WPF ImageResourceChecks caption fixture does.
Check("Caption tracks: a captioned course lists both tracks, switches transcripts, keeps the text read-only, and changes nothing", () =>
{
    var path = Path.Combine(work, "captioned.story");
    StoryProject.CreateNew(path, new StoryNewProjectOptions { Title = "Captioned check" });
    using (var zip = ZipFile.Open(path, ZipArchiveMode.Update))
    {
        void AddCaption(string name, string content) { using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new System.Text.UTF8Encoding(false)); writer.Write(content); }
        AddCaption("story/media/a-track.vtt", "WEBVTT\n\n00:00:01.000 --> 00:00:02.500\nHello there\n\n00:00:03.000 --> 00:00:04.000\nSecond cue\n");
        AddCaption("story/media/b-track.srt", "1\n00:00:05,000 --> 00:00:06,000\nSRT cue\n");
    }
    var before = Hash(path);
    var tracks = StoryProject.Open(path).GetCaptionCueTrackInventory();
    Require(tracks.Count == 2, "The caption fixture did not produce two supported tracks.");
    return OnUi(async () =>
    {
        var window = new MainWindow(); window.Show();
        await window.OpenPathAsync(path);
        var seen = false;
        window._showCaptionTracksDialog = dialog =>
        {
            seen = true; dialog.Show(window); Settle();
            var items = dialog.TrackSelector.ItemsSource?.Cast<string>().ToList() ?? [];
            Require(items.SequenceEqual(["a-track.vtt, VTT · 2 cues", "b-track.srt, SRT · 1 cue"]), "Unexpected track list: " + string.Join(" | ", items));
            Require(ReferenceEquals(dialog.FocusedElement, dialog.TrackSelector) && dialog.TrackSelector.SelectedIndex == 0, "The track list is not focused on the first track.");
            Require(dialog.CueText.IsReadOnly && dialog.CueText.Text == tracks[0].FormatTranscript() && dialog.CueText.Text!.Contains("00:00:01.000 → 00:00:02.500", StringComparison.Ordinal)
                && dialog.Heading.Text == "VTT · 2 cues. Track language and media assignment are unavailable.", "The first track's transcript or heading is wrong.");
            dialog.TrackSelector.SelectedIndex = 1; Settle();
            Require(dialog.CueText.Text == tracks[1].FormatTranscript() && dialog.CueText.Text!.Contains("SRT cue", StringComparison.Ordinal)
                && dialog.Heading.Text!.StartsWith("SRT · 1 cue.", StringComparison.Ordinal), "Choosing the second track did not show its transcript.");
            Require(!dialog.CloseButton.IsDefault && dialog.CloseButton.IsCancel, "Close should cancel but not be the default button when tracks are listed.");
            dialog.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Settle();
            return dialog.Completion;
        };
        await window.InspectCaptionTracksAsync(); Settle();
        Require(seen && !window.IsDialogOpen, "The caption viewer did not open and close with Escape.");
        Require(ReferenceEquals(window.FocusManager?.GetFocusedElement(), window.CaptionTracksButton), "Focus did not return to Caption tracks.");
        window.Close();
    }).ContinueWith(t =>
    {
        t.GetAwaiter().GetResult();
        Require(Hash(path) == before, "Viewing caption tracks changed the course file.");
    });
});

// Step 2: the read-only stage. First the picture rules, on bytes made here, so each rule is tested apart from any course.
Check("Stage pictures: formats are judged by signature and name, sizes by header, and metafiles show a placeholder", () => OnUi(() =>
{
    var png = Png(3, 2);
    Require(PreviewImages.Sniff(png) == PreviewImageKind.Png && PreviewImages.HeaderSize(png, PreviewImageKind.Png) == (3, 2), "The PNG header was misread.");
    Require(PreviewImages.Decode(png, "story/media/a.png").Bitmap != null, "A small PNG was not decoded.");
    Require(PreviewImages.Decode(png, "story/media/a.jpg").Bitmap != null, "A PNG stored under a .jpg name was refused (Storyline does this).");
    Require(PreviewImages.Decode(png, "story/media/a.emf").Placeholder == PreviewImage.Unavailable, "A PNG under a metafile name was accepted.");
    Require(PreviewImages.Decode(png, "story/media/a.txt").Bitmap == null, "A PNG under a non-picture name was decoded.");
    Require(PreviewImages.Decode([], "a.png").Bitmap == null && PreviewImages.Decode(null, "a.png").Bitmap == null, "Empty bytes were decoded.");
    var huge = Png(5000, 4000);
    Require(PreviewImages.HeaderSize(huge, PreviewImageKind.Png) == (5000, 4000), "The large PNG header was misread.");
    Require(PreviewImages.Decode(huge, "story/media/big.png") is { Bitmap: null, Placeholder: PreviewImage.Unavailable }, "A 20-megapixel picture was decoded.");
    Require(PreviewImages.Decode(png[..20], "story/media/cut.png").Bitmap == null, "A truncated PNG header was decoded.");
    var gif = "GIF89a"u8.ToArray().Concat(new byte[] { 0x40, 0x01, 0xF0, 0x00, 0, 0, 0 }).ToArray();
    Require(PreviewImages.HeaderSize(gif, PreviewImageKind.Gif) == (320, 240), "The GIF header was misread.");
    var bmp = new byte[54]; bmp[0] = (byte)'B'; bmp[1] = (byte)'M';
    BitConverter.GetBytes(40).CopyTo(bmp, 14); BitConverter.GetBytes(640).CopyTo(bmp, 18); BitConverter.GetBytes(-480).CopyTo(bmp, 22);
    Require(PreviewImages.HeaderSize(bmp, PreviewImageKind.Bmp) == (640, 480), "The top-down BMP header was misread.");
    byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x04, 0x4A, 0x46, 0xFF, 0xC4, 0x00, 0x02, 0xFF, 0xC2, 0x00, 0x0B, 0x08, 0x01, 0xE0, 0x02, 0x80, 0x03, 0x01, 0x22, 0x00];
    Require(PreviewImages.HeaderSize(jpeg, PreviewImageKind.Jpeg) == (640, 480), "The progressive JPEG frame header was misread past the APP0 and DHT segments.");
    byte[] scanFirst = [0xFF, 0xD8, 0xFF, 0xDA, 0x00, 0x08, 0, 0, 0, 0, 0, 0];
    Require(PreviewImages.HeaderSize(scanFirst, PreviewImageKind.Jpeg) == null, "A JPEG with no frame header reported a size.");
    var emf = new byte[64]; emf[0] = 1; " EMF"u8.CopyTo(emf.AsSpan(40));
    Require(PreviewImages.Sniff(emf) == PreviewImageKind.Metafile && PreviewImages.Decode(emf, "story/media/v.emf").Placeholder == PreviewImage.VectorNotShown, "A metafile did not show the vector placeholder.");
    Require(PreviewImages.Decode(emf, "story/media/v.png").Placeholder == PreviewImage.Unavailable, "A metafile under a raster name was not refused.");
    return Task.CompletedTask;
}));

Check("Stage: a new course's slide is drawn at the course size; zoom, fit and choosing a scene work; nothing is written", () =>
{
    var path = Path.Combine(work, "stage-new.story");
    StoryProject.CreateNew(path, new StoryNewProjectOptions { Title = "Stage check" });
    var before = Hash(path);
    return OnUi(async () =>
    {
        var window = new MainWindow(); window.Show();
        Require(!window.IsStageShown, "The stage showed with no course open.");
        await window.OpenPathAsync(path);
        var project = window.Project!;
        var sceneItem = window.SceneItems[0];
        var slideItem = sceneItem.Items.OfType<TreeViewItem>().First();
        window.SelectTreeItem(slideItem); Settle();
        var slide = (StorySlide)slideItem.Tag!;
        Require(window.IsStageShown && window.Stage.Width == project.CanvasWidth && window.Stage.Height == project.CanvasHeight,
            $"The stage is {window.Stage.Width} x {window.Stage.Height}, the course {project.CanvasWidth} x {project.CanvasHeight}.");
        RequireStage(window, project, slide, "", null);
        Require(window.LayerSelector.ItemsSource?.Cast<string>().First() == "Base layer" && window.LayerSelector.SelectedIndex == 0, "The base layer is not chosen.");
        Require(window.IsFitView, "The stage did not start fitted to the window.");
        Click(window.ActualSizeButton); Require(window.Zoom == 1 && !window.IsFitView, "100% did not show the actual size.");
        Click(window.ZoomInButton); Require(Math.Abs(window.Zoom - 1.2) < 1e-9, "Zoom in did not enlarge by 20%.");
        Click(window.ZoomOutButton); Click(window.ZoomOutButton); Require(Math.Abs(window.Zoom - 1 / 1.2) < 1e-9, "Zoom out did not shrink.");
        Click(window.FitButton); Require(window.IsFitView, "Fit did not return to the fitted view.");
        var stagePeer = ControlAutomationPeer.CreatePeerForElement(window.Stage);
        Require(stagePeer.GetName() == "Slide stage" && stagePeer.GetLocalizedControlType() == "slide stage", "The stage has no screen-reader name.");
        window.SelectTreeItem(sceneItem); Settle();
        Require(!window.IsStageShown && window.Stage.Children.Count == 0, "The stage stayed up after a scene was chosen.");
        window.Close();
    }).ContinueWith(t =>
    {
        t.GetAwaiter().GetResult();
        Require(Hash(path) == before, "Viewing the stage changed the course file.");
    });
});

var tally = new StageTally();

var inventory = Path.Combine(root, "docs", "corpus-inventory.json");
List<string> courses = [];
try
{
    using var document = JsonDocument.Parse(File.ReadAllText(inventory).TrimStart('﻿'));
    foreach (var project in document.RootElement.GetProperty("projects").EnumerateArray())
        courses.Add(project.GetProperty("path").GetString()!);
}
catch (Exception ex) { failures++; Console.WriteLine("FAIL Read the corpus inventory: " + ex.Message); }

var index = 0;
foreach (var labelled in courses)
{
    index++;
    Check($"Corpus course {index}: the shell shows the same scenes and slides as Core and leaves the file unchanged ({labelled})", () =>
    {
        var original = CorpusPaths.Resolve(labelled);
        var copy = Path.Combine(work, index + "-" + Path.GetFileName(original));
        File.Copy(original, copy);
        var before = Hash(copy);
        StoryProject expected;
        try { expected = StoryProject.Open(copy); }
        catch (NotSupportedException refused)
        {
            // Core refuses legacy binary (Storyline 1) projects; the shell must show Core's message and open nothing.
            return OnUi(async () =>
            {
                var window = new MainWindow(); window.Show();
                await window.OpenPathAsync(copy);
                Require(window.Project == null && window.SceneItems.Count == 0, "A refused course opened.");
                Require(window.StatusText == "Couldn't open " + Path.GetFileName(copy) + ": " + refused.Message, "Unexpected status: " + window.StatusText);
                window.Close();
            }).ContinueWith(t =>
            {
                t.GetAwaiter().GetResult();
                Require(Hash(copy) == before, "Trying to open the course changed the file.");
            });
        }
        return OnUi(async () =>
        {
            var window = new MainWindow(); window.Show();
            window._pickStoryFile = () => Task.FromResult<string?>(copy);
            await window.OpenAsync();
            Require(window.Project != null, "The course did not open: " + window.StatusText);
            Require(window.StatusText.StartsWith("Opened " + expected.Title + ": ", StringComparison.Ordinal), "Unexpected status: " + window.StatusText);
            Require(window.Title == expected.Title + " - TramaRamo", "Unexpected window title: " + window.Title);
            var scenes = window.SceneItems;
            Require(scenes.Count == expected.Scenes.Count, $"Scenes shown {scenes.Count}, Core {expected.Scenes.Count}.");
            for (var s = 0; s < scenes.Count; s++)
            {
                var slides = scenes[s].Items.OfType<TreeViewItem>().Select(i => (string)i.Header!).ToList();
                var core = expected.Scenes[s].Slides.Select(x => x.ToString()).ToList();
                Require(slides.SequenceEqual(core), $"Scene {s + 1} slides differ from Core.");
            }
            var first = scenes.SelectMany(x => x.Items.OfType<TreeViewItem>()).FirstOrDefault();
            if (first != null)
            {
                window.SelectTreeItem(first);
                var slide = (StorySlide)first.Tag!;
                var lines = window.DetailLines;
                Require(lines.Count > 0 && lines[0] == slide.Name, "The details heading is not the slide name.");
                Require(lines.Contains("Objects: " + slide.Objects.Count) && lines.Contains("Triggers: " + slide.Triggers.Count), "The details miss the object or trigger count.");
            }
            // The stage: every slide, on its base layer and on each of its layers, draws exactly the objects Core reads.
            foreach (var slideItem in scenes.SelectMany(x => x.Items.OfType<TreeViewItem>()))
            {
                window.SelectTreeItem(slideItem); Settle();
                var slide = (StorySlide)slideItem.Tag!;
                Require(window.IsStageShown, $"Slide {slide} drew no stage.");
                await window.ImagesReady;
                RequireStage(window, window.Project!, slide, "", tally);
                for (var l = 0; l < slide.Layers.Count; l++)
                {
                    window.LayerSelector.SelectedIndex = l + 1; Settle();
                    Require(window.LayerId == slide.Layers[l].Id, $"Slide {slide} layer {l + 1} was not chosen.");
                    await window.ImagesReady;
                    RequireStage(window, window.Project!, slide, slide.Layers[l].Id, tally);
                    tally.Layers++;
                }
                tally.Slides++;
            }
            // Caption tracks: the viewer lists exactly Core's tracks and shows the first one's transcript.
            var tracks = expected.GetCaptionCueTrackInventory();
            var viewed = false;
            window._showCaptionTracksDialog = dialog =>
            {
                viewed = true; dialog.Show(window); Settle();
                var items = dialog.TrackSelector.ItemsSource?.Cast<string>().ToList() ?? [];
                Require(items.SequenceEqual(tracks.Select(CaptionTracksDialog.TrackLabel)), $"Caption tracks listed {items.Count}, Core {tracks.Count}.");
                if (tracks.Count > 0)
                    Require(dialog.CueText.Text == tracks[0].FormatTranscript() && ReferenceEquals(dialog.FocusedElement, dialog.TrackSelector)
                        && dialog.Heading.Text!.StartsWith(CaptionTracksDialog.FormatLabel(tracks[0]), StringComparison.Ordinal), "The first caption track's transcript, heading or focus is wrong.");
                else Require(dialog.Heading.Text == CaptionTracksDialog.EmptyMessage, "A course with no caption tracks did not show the empty message.");
                dialog.Cancel();
                return dialog.Completion;
            };
            await window.InspectCaptionTracksAsync();
            Require(viewed, "The caption tracks viewer did not open.");
            window.Close();
        }).ContinueWith(t =>
        {
            t.GetAwaiter().GetResult();
            Require(Hash(copy) == before, "Opening the course changed the file.");
        });
    });
}

Check("Stage: the corpus exercised shapes, text, pictures and layers", () =>
{
    Console.WriteLine($"     stage tally: {tally.Slides} slides, {tally.Layers} layers, {tally.Objects} objects, {tally.Texts} with text, {tally.Pictures} pictures drawn, {tally.Placeholders} placeholders ({tally.Vectors} vector)");
    Require(tally.Slides > 0 && tally.Layers > 0 && tally.Texts > 0 && tally.Pictures > 0, "The corpus run drew no slides, layers, text or pictures, so the stage checks proved nothing.");
    return Task.CompletedTask;
});

try { Directory.Delete(work, true); } catch (IOException) { }
Console.WriteLine(failures == 0 ? "All desktop shell checks passed." : failures + " desktop shell check(s) failed.");
return failures == 0 ? 0 : 1;

// The stage must draw, in order, the objects the WPF stage draws for this slide and layer, each named for screen readers,
// with its picture or the placeholder the picture rules call for, and its text.
static void RequireStage(MainWindow window, StoryProject project, StorySlide slide, string layerId, StageTally? tally)
{
    var layer = layerId.Length == 0 ? null : slide.Layers.Single(x => x.Id == layerId);
    var expected = (layer?.HideBaseObjects == true ? [] : slide.InheritedObjects.Concat(slide.Objects))
        .Concat(layer == null ? [] : layer.InheritedObjects.Concat(layer.Objects))
        .Where(x => x.IsVisibleInEditor && double.IsFinite(x.X + x.Y + x.Width + x.Height) && !x.IsVisualContainer).ToList();
    var drawn = window.Stage.Items;
    Require(drawn.Count == expected.Count, $"Slide {slide}{(layer == null ? "" : " layer " + layer.Name)}: the stage drew {drawn.Count} objects, Core has {expected.Count}.");
    for (var i = 0; i < drawn.Count; i++)
    {
        var (item, frame) = drawn[i];
        Require(ReferenceEquals(item, expected[i]), $"Slide {slide}: object {i + 1} is out of order.");
        Require(Avalonia.Controls.Canvas.GetLeft(frame) == item.X && Avalonia.Controls.Canvas.GetTop(frame) == item.Y && frame.Width == Math.Max(1, Math.Abs(item.Width)), $"Slide {slide}: {item.Name} is not at its stored bounds.");
        var peer = ControlAutomationPeer.CreatePeerForElement(frame);
        Require(peer.GetName() == StageObjectFrame.NameFor(item) && peer.GetLocalizedControlType() == "slide object", $"Slide {slide}: {item.Name} has no screen-reader name.");
        if (tally != null) tally.Objects++;
        var descendants = frame.GetLogicalDescendants().ToList();
        if (item.StateVisuals.Count == 0 && item.ImagePartName is string part)
        {
            Require(window.Images.TryGetValue(part, out var prepared), $"Slide {slide}: the picture of {item.Name} was never prepared.");
            var images = descendants.OfType<Avalonia.Controls.Image>().ToList();
            if (prepared!.Bitmap != null)
            {
                Require(images.Count == 1 && ReferenceEquals(images[0].Source, prepared.Bitmap), $"Slide {slide}: {item.Name} does not show its picture.");
                if (tally != null) tally.Pictures++;
            }
            else
            {
                Require(images.Count == 0 && descendants.OfType<TextBlock>().Any(t => t.Text == prepared.Placeholder), $"Slide {slide}: {item.Name} does not show its placeholder.");
                if (tally != null) { tally.Placeholders++; if (prepared.Placeholder == PreviewImage.VectorNotShown) tally.Vectors++; }
            }
        }
        if (item.StateVisuals.Count == 0 && (item.TextRuns.Count > 0 || item.Text.Length > 0))
        {
            var shown = string.Concat(descendants.OfType<TextBlock>().Where(t => t.Inlines != null || t.Text != null)
                .Select(t => t.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)) : t.Text));
            var source = item.Paragraphs.Count > 0 ? string.Concat(item.Paragraphs.Select(p => p.BulletText + string.Concat(p.Runs.Select(r => r.Text)))) : item.TextRuns.Count > 0 ? string.Concat(item.TextRuns.Select(r => r.Text)) : item.Text;
            static string Letters(string text) => new(text.Where(char.IsLetterOrDigit).ToArray());
            Require(Letters(source).Length == 0 || Letters(shown).Contains(Letters(source), StringComparison.Ordinal), $"Slide {slide}: {item.Name} does not show its text.");
            if (tally != null) tally.Texts++;
        }
    }
    foreach (var part in SlideStage.PictureParts(slide, layerId))
        Require(window.Images.ContainsKey(part), $"Slide {slide}: picture {part} was not prepared.");
}

// A valid, unfiltered RGBA PNG of the given size (the pixel data is all zero).
static byte[] Png(int width, int height)
{
    static uint Crc(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data) { crc ^= b; for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1; }
        return ~crc;
    }
    static void Chunk(MemoryStream output, string type, byte[] body)
    {
        var length = new byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(length, (uint)body.Length); output.Write(length);
        var typed = System.Text.Encoding.ASCII.GetBytes(type).Concat(body).ToArray(); output.Write(typed);
        var crc = new byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc, Crc(typed)); output.Write(crc);
    }
    var header = new byte[13];
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(header, (uint)width);
    System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)height);
    header[8] = 8; header[9] = 6;
    using var pixels = new MemoryStream();
    // Only small pictures get real pixel data; a large one needs just its header for the size rule.
    if ((long)width * height <= 1024 * 1024)
        using (var zlib = new ZLibStream(pixels, CompressionLevel.Fastest, leaveOpen: true))
            for (var y = 0; y < height; y++) zlib.Write(new byte[1 + width * 4]);
    using var output = new MemoryStream();
    output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
    Chunk(output, "IHDR", header); Chunk(output, "IDAT", pixels.ToArray()); Chunk(output, "IEND", []);
    return output.ToArray();
}

// Check-only dialog for the pattern checks: one required field, OK (default) and Cancel (cancel).
sealed class ProbeDialog : TramaDialog<string>
{
    public const string EmptyMessage = "Enter an answer.";
    public TextBox Answer { get; } = new();
    public TextBlock Message { get; } = new();
    public Button OkButton { get; } = new() { Content = "OK", IsDefault = true };
    public Button CancelButton { get; } = new() { Content = "Cancel", IsCancel = true };
    public bool FocusOk { get; init; }

    public ProbeDialog()
    {
        Title = "Probe"; Width = 320; Height = 180;
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Answer); panel.Children.Add(Message); panel.Children.Add(OkButton); panel.Children.Add(CancelButton);
        Content = panel;
        OkButton.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(Answer.Text)) { Message.Text = EmptyMessage; return; }
            Accept(Answer.Text.Trim());
        };
        CancelButton.Click += (_, _) => Cancel();
    }

    protected override Control? InitialFocus => FocusOk ? OkButton : null;
}

sealed class StageTally { public int Slides, Layers, Objects, Texts, Pictures, Placeholders, Vectors; }
