using System.IO;
using System.Windows;
using TramaRamo.Core;

namespace TramaRamo.App;

public partial class MainWindow
{
    private const string ObjectClipboardFormat="StoryCanvas.Objects.v1";
    private StoryObjectClipboard? _objectClipboard;
    private string? _objectClipboardJson;
    private string _clipboardPasteScope="";
    private int _clipboardPasteCount;
    // The transport is isolated from authoring transactions. Component checks
    // use an in-memory transport and deterministic sharing faults; user clipboard
    // contents are not changed by those checks. The app uses WPF by default.
    private Func<string?> _readObjectClipboard=()=>Clipboard.GetData(ObjectClipboardFormat) as string;
    private Action<string,string> _writeObjectClipboard=(json,text)=>
    {
        var data=new DataObject();data.SetData(ObjectClipboardFormat,json);
        if(text.Length>0)data.SetText(text,TextDataFormat.UnicodeText);
        Clipboard.SetDataObject(data,true);
    };

    private void RefreshObjectClipboard()
    {
        if(_project==null)return;
        try
        {
            var json=_readObjectClipboard();
            if(json==_objectClipboardJson)return;
            _objectClipboardJson=json;_objectClipboard=null;_clipboardPasteCount=0;_clipboardPasteScope="";
            if(json!=null)_objectClipboard=_project.ReadObjectClipboard(json);
        }
        catch(Exception e)when(e is System.Runtime.InteropServices.ExternalException or System.Threading.ThreadStateException
            or System.Text.Json.JsonException or System.Xml.XmlException or InvalidDataException or ArgumentException
            or InvalidOperationException or KeyNotFoundException or NotSupportedException or FormatException)
        {
            _objectClipboard=null;_objectClipboardJson=null;
        }
        finally{if(CopyObjectsButton!=null)RefreshObjectStructureControls();}
    }

    private bool ClipboardActionReady() => !_busy && !_storyView && !_dragInProgress && !_marqueeActive && _project!=null && _slide!=null;

    private void CopyObjects_Click(object sender,RoutedEventArgs e)
    {
        if(!ClipboardActionReady() || SelectedObjects().Length==0 || !ResolveDrafts())return;
        try
        {
            var data=_project!.CopyObjects(SelectedObjects());var json=data.ToJson();
            _writeObjectClipboard(json,data.PlainText);
            RememberObjectClipboard(data,json);ErrorBanner.Visibility=Visibility.Collapsed;SetStatus($"Copied {Counted.Of(data.ObjectCount, "object", "objects")}.");Stage.Focus();
        }
        catch(Exception error){ShowError("Could not copy the selection",error);}
    }

    private void CutObjects_Click(object sender,RoutedEventArgs e)
    {
        if(!ClipboardActionReady() || SelectedObjects().Length==0 || !ResolveDrafts())return;
        try
        {
            var selected=SelectedObjects();var data=_project!.CopyObjects(selected,true);var json=data.ToJson();
            _project.RunTransaction(()=>{_project.DeleteObjects(selected);_writeObjectClipboard(json,data.PlainText);});
            RememberObjectClipboard(data,json);ReferenceCheck.IsChecked=false;RefreshProject();SetObjectSelection([]);Stage.Focus();
            ErrorBanner.Visibility=Visibility.Collapsed;
            SetStatus($"Cut {Counted.Of(data.ObjectCount, "object", "objects")}. Undo restores the source objects.");
        }
        catch(Exception error){RefreshProject();ShowError("Could not cut the selection",error);}
    }

    private void RememberObjectClipboard(StoryObjectClipboard data,string json)
    {
        _objectClipboard=data;_objectClipboardJson=json;_clipboardPasteCount=0;_clipboardPasteScope="";RefreshObjectStructureControls();
    }

    private void PasteObjects_Click(object sender,RoutedEventArgs e)
    {
        if(!ClipboardActionReady() || !ResolveDrafts())return;
        try
        {
            // Re-read at the action boundary: another app may have replaced the
            // clipboard while this window retained focus.
            var json=_readObjectClipboard();
            if(json==null){_objectClipboard=null;_objectClipboardJson=null;RefreshObjectStructureControls();SetStatus("Copy TramaRamo objects before pasting on the slide.");return;}
            if(json!=_objectClipboardJson)RememberObjectClipboard(_project!.ReadObjectClipboard(json),json);
            var data=_objectClipboard ?? _project!.ReadObjectClipboard(json);
            var scope=_slide!.PartName+"\u0001"+_layerId;
            var count=scope==_clipboardPasteScope?_clipboardPasteCount:0;
            var offset=(data.IsCut?0:20)+20*count;
            var added=_project!.PasteObjects(data,_slide,_layerId,offset,offset);
            _clipboardPasteScope=scope;_clipboardPasteCount=count+1;ReferenceCheck.IsChecked=false;
            RefreshProject(_slide.PartName,added.Last().Id,_layerId,-1);SetObjectSelection(added.Select(o=>o.Id));Stage.Focus();
            ErrorBanner.Visibility=Visibility.Collapsed;
            SetStatus($"Pasted {Counted.Of(added.Count, "object", "objects")}. Undo restores the complete action.");
        }
        catch(Exception error){RefreshProject();ShowError("Could not paste these objects",error);}
    }
}
