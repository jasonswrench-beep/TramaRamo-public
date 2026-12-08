using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Linq;
using TramaRamo.App;
using TramaRamo.Core;

internal static class CreationChecks
{
    private static readonly List<object> Cases = []; private static int _failures;
    [STAThread]
    public static int Main(string[] args)
    {
        var root = Path.GetFullPath(args.Length > 0 ? args[0] : Environment.CurrentDirectory);
        var output = Path.Combine(root, "check-results", "creation-ui-v012"); Directory.CreateDirectory(output);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        XNamespace ns = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"; XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var xml = XDocument.Load(Path.Combine(root, "src", "TramaRamo.App", "App.xaml"));
        app.Resources = (ResourceDictionary)XamlReader.Parse(new XElement(ns + "ResourceDictionary", new XAttribute(XNamespace.Xmlns + "x", x), xml.Root!.Element(ns + "Application.Resources")!.Elements()).ToString());

        var temporary=Path.Combine(Path.GetTempPath(),"StoryCanvasCreationUI",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temporary);
        var fixture=Path.Combine(temporary,"empty.story");
        using(var zip=System.IO.Compression.ZipFile.Open(fixture,System.IO.Compression.ZipArchiveMode.Create))
        {
            void Add(string part,string text){using var w=new StreamWriter(zip.CreateEntry(part).Open(),new System.Text.UTF8Encoding(false));w.Write(text);}
            Add("story/story.xml","<story><propLst><sz w='720' h='540'/></propLst><sceneLst><scene g='scene' name='Scene'><sldIdLst><sldId>r1</sldId></sldIdLst></scene></sceneLst></story>");
            Add("story/_rels/story.xml.rels","<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='r1' Type='slide' Target='slides/empty.xml'/></Relationships>");
            Add("story/slides/empty.xml","<sld g='slide' name='Empty slide'><shapeLst/><sldLayerLst><sldLayer g='layer' name='Layer'><shapeLst/></sldLayer></sldLayerLst></sld>");
        }
        var original=Hash(fixture);var project=StoryProject.Open(fixture);var window=new MainWindow{Width=1440,Height=1000};
        Set(window,"_readObjectClipboard",new Func<string?>(()=>null));
        Call(window,"ApplyProject",project);Call(window,"SetWorkspaceMode",false);Control<TabControl>(window,"InspectorTabs").SelectedIndex=1;Layout(window);
        void Show(Func<ObjectCreationDialog,bool?> show)=>Set(window,"_showCreationDialog",show);
        void Click(string button)=>Control<Button>(window,button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Restore(){while(project.CanUndo)project.Undo();Call(window,"RefreshProject",null,null,"",null);Layout(window);}
        Check("Empty slide permits creation without object selection and disables it during busy/story view",()=>
        {
            Require(Control<Button>(window,"NewTextButton").IsEnabled && Control<Button>(window,"NewOvalButton").IsEnabled,"Creation requires an existing source object");
            Call(window,"SetBusy",true,"Testing","",false);Require(!Control<Button>(window,"NewTextButton").IsEnabled,"Busy creation exposed");Call(window,"SetBusy",false,"","",false);
            Call(window,"SetWorkspaceMode",true);Require(!Control<Button>(window,"NewTextButton").IsEnabled,"Story View creation exposed");Call(window,"SetWorkspaceMode",false);Layout(window);
        });
        Check("Routed new-text action commits selected editable object and one Undo",()=>
        {
            Show(d=>{d.ContentInput.Text="Created in editor";d.XInput.Text="37.5";return d.TryCreate();});Click("NewTextButton");Layout(window);
            var item=project.Slides[0].Objects.Single();Require(item.Text=="Created in editor" && item.X==37.5 && Field<StoryObject>(window,"_object").Id==item.Id,"Editor did not select the new source object");
            Require(Control<TextBox>(window,"TextEditor").Text==item.Text && Control<TextBox>(window,"TextEditor").IsEnabled,"Created text is not editable in Properties");
            var saved=Path.Combine(temporary,"created.story");project.SaveCopy(saved);Require(StoryProject.Open(saved).Slides[0].Objects.Single().Text==item.Text,"Editor creation failed reopen");
            Call(window,"Undo_Click",window,new RoutedEventArgs());Require(project.Slides[0].Objects.Count==0 && !project.CanUndo,"Creation Undo was not atomic");
            Call(window,"Redo_Click",window,new RoutedEventArgs());Require(project.Slides[0].Objects.Single().Id==item.Id,"Redo changed object identity");Restore();
        });
        Check("Creation dialog retains invalid drafts, retries once and does not duplicate on repeated acceptance",()=>
        {
            ObjectCreationDialog? observed=null;
            Show(d=>{observed=d;d.ContentInput.Text="Retained text";d.WidthInput.Text="0";Require(!d.TryCreate() && d.ValidationText.Visibility==Visibility.Visible && d.ContentInput.Text=="Retained text" && !project.CanUndo,"Invalid draft changed project or vanished");d.WidthInput.Text="280";Require(d.TryCreate() && d.TryCreate(),"Creation retry failed");return true;});
            Click("NewTextButton");Require(project.Slides[0].Objects.Count==1 && observed!.IsCreated,"Repeated acceptance duplicated the object");Restore();
        });
        Check("Cancel and active input guards leave all source content unchanged",()=>
        {
            Show(d=>false);Click("NewTextButton");Require(!project.CanUndo && project.Slides[0].Objects.Count==0,"Cancel created source content");
            Show(d=>throw new InvalidOperationException("Dialog must not open during drag"));Set(window,"_dragInProgress",true);Call(window,"CreateObject_Click",Control<Button>(window,"NewTextButton"),new RoutedEventArgs());Set(window,"_dragInProgress",false);Require(!project.CanUndo,"Drag created source content");
        });
        Check("Real shape actions create all supported geometry with explicit decorative choice",()=>
        {
            Show(d=>d.TryCreate());foreach(var button in new[]{"NewRectangleButton","NewRoundedRectangleButton","NewOvalButton"})Click(button);Layout(window);
            Require(project.Slides[0].Objects.Select(o=>o.Kind).SequenceEqual(new[]{"rect","roundRect","oval"}),"Shape controls do not create actual source geometry");
            var node=XDocument.Parse(System.Text.Encoding.UTF8.GetString(project.GetPackagePartBytes("story/slides/empty.xml"))).Descendants().Single(e=>e.Attribute("g")?.Value==project.Slides[0].Objects.Last().Id);
            Require(node.Attribute("acc")?.Value=="false","Decorative shape entered accessibility content");Capture(window,Path.Combine(output,"created-shapes-editor.png"));Restore();
        });
        Check("Creation honors the selected layer and dialog layout exposes accessible labels",()=>
        {
            Call(window,"SetSlide",project.Slides[0],"layer",null,-1);Show(d=>{d.ContentInput.Text="Layer label";return d.TryCreate();});Click("NewTextButton");
            Require(project.Slides[0].Objects.Count==0 && project.Slides[0].Layers.Single().Objects.Single().Text=="Layer label","Creation crossed layer boundary");
            var dialog=new ObjectCreationDialog(StoryNewObjectType.TextBox,_=>{});var content=(FrameworkElement)dialog.Content;content.Measure(new Size(490,650));content.Arrange(new Rect(0,0,490,650));content.UpdateLayout();
            Require(System.Windows.Automation.AutomationProperties.GetName(dialog.ContentInput)=="Text" && System.Windows.Automation.AutomationProperties.GetName(dialog.WidthInput)=="Width (px)","Creation fields lack accessible names");
            var image=new RenderTargetBitmap(490,650,96,96,PixelFormats.Pbgra32);var backdrop=new DrawingVisual();using(var dc=backdrop.RenderOpen())dc.DrawRectangle(dialog.Background,null,new Rect(0,0,490,650));image.Render(backdrop);image.Render((Visual)dialog.Content);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using(var file=File.Create(Path.Combine(output,"creation-dialog.png")))png.Save(file);dialog.Close();Restore();
        });
        Check("Cross-project factory clipboard routes through actual editor controls with isolated transport",()=>
        {
            var donor=StoryProject.Open(fixture);var item=donor.CreateObject(donor.Slides[0],new(){Text="Foreign explicit label",Name="Shared label"});
            donor.UpdateTextStyle(item,-1,new(FontFamily:"Georgia",FontSize:28,Bold:true,Underline:true,Color:"#80123456"));
            var targetPath=Path.Combine(temporary,"foreign-target.story");File.Copy(fixture,targetPath);var targetHash=Hash(targetPath);var recipient=StoryProject.Open(targetPath);
            string? json=null;
            Set(window,"_readObjectClipboard",new Func<string?>(()=>json));Set(window,"_writeObjectClipboard",new Action<string,string>((value,_)=>json=value));
            Call(window,"ApplyProject",donor);Call(window,"SetWorkspaceMode",false);Call(window,"SetSlide",donor.Slides[0],"",item.Id,-1);Call(window,"SetObjectSelection",new[]{item.Id},item.Id);
            Click("CopyObjectsButton");Require(json!=null,"Editor did not copy portable factory payload");
            Call(window,"ApplyProject",recipient);Call(window,"SetWorkspaceMode",false);Call(window,"RefreshObjectClipboard");Layout(window);
            Require(Control<Button>(window,"PasteObjectsButton").IsEnabled,"Portable foreign clipboard did not enable Paste");Click("PasteObjectsButton");Layout(window);
            var added=recipient.Slides[0].Objects.Single();Require(added.Text==item.Text && Field<StoryObject>(window,"_object").Id==added.Id,"Foreign routed Paste lost content or selection");
            Require(added.TextRuns.All(r=>r.FontFamily=="Georgia" && r.FontSize==28 && r.Bold && r.Underline && r.Color=="#80123456"),"Routed foreign Paste lost explicit edited formatting");
            Capture(window,Path.Combine(output,"portable-foreign-editor.png"));Call(window,"Undo_Click",window,new RoutedEventArgs());Require(!recipient.CanUndo && recipient.Slides[0].Objects.Count==0,"Foreign routed Undo was not atomic");
            Call(window,"Redo_Click",window,new RoutedEventArgs());Require(recipient.Slides[0].Objects.Single().Id==added.Id,"Foreign routed Redo changed IDs");
            Require(Hash(targetPath)==targetHash && Hash(fixture)==original,"Editor modified original project bytes");
            var reopened=StoryProject.Open(targetPath);Call(window,"ApplyProject",reopened);Call(window,"SetWorkspaceMode",false);Click("PasteObjectsButton");
            Require(reopened.Slides[0].Objects.Single().X==item.X+20,"Paste offset leaked across destination sessions with identical slide part names");
            Set(window,"_readObjectClipboard",new Func<string?>(()=>null));Call(window,"ApplyProject",project);Call(window,"SetWorkspaceMode",false);Restore();
        });
        Require(Hash(fixture)==original,"Source fixture changed");
        var report=new{timestamp_utc=DateTimeOffset.UtcNow,app_sha256=Hash(typeof(MainWindow).Assembly.Location),core_sha256=Hash(typeof(StoryProject).Assembly.Location),passed=Cases.Count-_failures,failed=_failures,cases=Cases,
            approach="Actual WPF creation controls, dialog validation callback, source selection/layers/history/save/reopen and arranged client captures. OS pointer/key injection and native course acceptance remain separate."};
        CorpusPaths.WriteAllText(Path.Combine(root,"docs","creation-ui-pending-check-results.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),new System.Text.UTF8Encoding(false));
        Console.WriteLine(JsonSerializer.Serialize(report));Set(window,"_allowClose",true);window.Close();app.Shutdown();
        if(_failures==0){var allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"StoryCanvasCreationUI"))+Path.DirectorySeparatorChar;if(!Path.GetFullPath(temporary).StartsWith(allowed,StringComparison.OrdinalIgnoreCase))throw new IOException("Unsafe cleanup");Directory.Delete(temporary,true);}return _failures==0?0:1;
    }
    private static void Set(MainWindow window,string name,object value)=>typeof(MainWindow).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(window,value);
    private static void Check(string name, Action action) { try { action(); Cases.Add(new { name, passed = true }); } catch (Exception e) { _failures++; Cases.Add(new { name, passed = false, detail = e.ToString() }); } }
    private static void Require(bool value, string message) { if (!value) throw new InvalidDataException(message); }
    private static T Control<T>(MainWindow window, string name) where T : class => (T)window.FindName(name);
    private static T Field<T>(MainWindow window, string name) => (T)typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
    private static object? Call(MainWindow window, string name, params object?[] values) => typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, values);
    private static void Layout(MainWindow window) { var content = (FrameworkElement)window.Content; content.Measure(new Size(window.Width, window.Height)); content.Arrange(new Rect(0, 0, window.Width, window.Height)); content.UpdateLayout(); var frame = new DispatcherFrame(); Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false)); Dispatcher.PushFrame(frame); content.UpdateLayout(); }
    private static void Capture(MainWindow window, string path)
    {
        Layout(window);
        Require(Control<Canvas>(window,"Stage").Children.OfType<Border>().Where(b=>b.Tag is StoryObject).All(b=>b.ActualWidth>0 && b.ActualHeight>0),"Capture contains unarranged stage objects");
        var image = new RenderTargetBitmap((int)window.Width, (int)window.Height, 96, 96, PixelFormats.Pbgra32); image.Render((Visual)window.Content); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(image)); using var file = File.Create(path); png.Save(file);
    }
    private static string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
}
