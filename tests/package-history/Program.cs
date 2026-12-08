using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using TramaRamo.Core;

var projectRoot=Path.GetFullPath(args.Length>0 ? args[0] : Environment.CurrentDirectory);
var allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"StoryCanvasHistoryChecks"));
var root=Path.Combine(allowed,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
var cases=new List<object>();var failures=0;var serial=0;
const string StoryName="story/story.xml",RelsName="story/_rels/story.xml.rels",One="story/slides/one.xml",Two="story/slides/two.xml",Types="[Content_Types].xml";
const string Story="<story><propLst><sz w='720' h='540'/></propLst><sceneLst><scene g='scene' name='Scene'><sldIdLst><sldId>r1</sldId></sldIdLst></scene></sceneLst></story>";
const string Rels="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='r1' Target='slides/one.xml' Type='urn:test:slide'/></Relationships>";
const string ContentTypes="<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'><Default Extension='xml' ContentType='application/xml'/><Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/><Default Extension='bin' ContentType='application/octet-stream'/><Default Extension='png' ContentType='image/png'/></Types>";
const string First="<?xml version='1.0' encoding='utf-8'?>\r\n<!-- unknown spacing & owner -->\r\n<sld g='one' name='One' data-unknown='retain'><shapeLst><textBox g='a' name='First' zOrder='0' state='7'><loc l='10' t='20' r='110' b='60'/><text>Original A</text><plain>Original A</plain></textBox><textBox g='b' name='Second' zOrder='1'><loc l='150' t='20' r='250' b='60'/><text>Original B</text><plain>Original B</plain></textBox></shapeLst><opaque attr = 'exact'><!--keep--><![CDATA[unknown <payload>]]></opaque></sld>";
const string Second="<sld g='two' name='Two'><shapeLst><textBox g='c' name='Third' zOrder='0'><loc l='1' t='2' r='101' b='42'/><text>Original C</text><plain>Original C</plain></textBox></shapeLst></sld>";
const string Insert="<textBox g='inserted' name='Inserted' zOrder='2'><loc l='300' t='20' r='400' b='60'/><text>Inserted</text><plain>Inserted</plain></textBox>";
byte[] Utf8(string text)=>new UTF8Encoding(false,true).GetBytes(text);
Dictionary<string,byte[]> Plan(params (string Name,string Text)[] entries)=>entries.ToDictionary(e=>e.Name,e=>Utf8(e.Text),StringComparer.Ordinal);
void Require(bool condition,string message) { if(!condition) throw new InvalidDataException(message); }
void Reject(Action action) { try {action();} catch(Exception e) when(e is ArgumentException or InvalidDataException or InvalidOperationException or NotSupportedException or IOException or System.Xml.XmlException) {return;} throw new Exception("Expected a complete rejection"); }
void Check(string name,Action action) { try {action();cases.Add(new{name,passed=true});} catch(Exception e){failures++;cases.Add(new{name,passed=false,detail=e.ToString()});} }
string Target()=>Path.Combine(root,"copy-"+(++serial)+".story");
StoryProject Open(Dictionary<string,byte[]>? extra=null)
{
    var path=Path.Combine(root,"fixture-"+(++serial)+".story");
    var parts=Plan((StoryName,Story),(RelsName,Rels),(One,First),(Types,ContentTypes));parts["unknown/opaque.bin"]=[0,255,13,10,42];
    if(extra!=null)foreach(var e in extra)parts[e.Key]=e.Value;
    using(var z=ZipFile.Open(path,ZipArchiveMode.Create)) foreach(var e in parts) { var entry=z.CreateEntry(e.Key,CompressionLevel.NoCompression);using var s=entry.Open();s.Write(e.Value); }
    return StoryProject.Open(path);
}
string Text(StoryProject p,string name)=>Encoding.UTF8.GetString(p.GetPackagePartBytes(name));
void AddSlide(StoryProject p)=>p.ApplyPackageChanges(Plan((StoryName,Text(p,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),(RelsName,Text(p,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),Plan((Two,Second)),Array.Empty<string>());
string Hash(string path) {using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f));}
void ExactOriginal(StoryProject p) {var output=Target();p.SaveCopy(output);Require(Hash(output)==Hash(p.FilePath),"Undo did not restore every original package byte");}
string VariableStory(string extra="")=>Story.Replace("</story>","<varLst>"
    +"<var g='11111111-1111-4111-8111-111111111111' verG='11111111-1111-4111-8111-111111111112' name='Greeting' dataType='string' val='Hello' type='user' isRandom='false' defaultEmptyIfZero='false'/>"
    +"<var g='22222222-2222-4222-8222-222222222221' verG='22222222-2222-4222-8222-222222222222' name='Score' dataType='number' val='3' type='user' isRandom='false' defaultEmptyIfZero='false'/>"
    +"<var g='33333333-3333-4333-8333-333333333331' verG='33333333-3333-4333-8333-333333333332' name='Completed' dataType='bool' val='false' type='user' isRandom='false' defaultEmptyIfZero='false'/>"
    +"<var g='44444444-4444-4444-8444-444444444441' verG='44444444-4444-4444-8444-444444444442' name='Player.Zoom' dataType='bool' val='false' type='builtIn' isRandom='false' defaultEmptyIfZero='false'/>"
    +"<var g='55555555-5555-4555-8555-555555555551' verG='55555555-5555-4555-8555-555555555552' name='RandomRoll' dataType='number' val='1' type='user' isRandom='true' randomMin='1' randomMax='6' defaultEmptyIfZero='false'/>"
    +extra+"</varLst></story>");
string NavTrigger(string id,string name,string subtype,string target="",string type="user",string conditions="",string extra="")=>$"<trig g='{id}' name='{name}' type='{type}'><data action='jumpToSlide' actSubType='{subtype}' event='OnTimelineStart' enabled='true'><slide{(target.Length>0?$" jumpG='{target}'":"")}/><scene/></data><condLst>{conditions}</condLst>{extra}</trig>";
string TriggerSlide(string triggers)=>First.Replace("<opaque",$"<trigLst>{triggers}</trigLst><opaque");
string NumberActionTrigger(string id="aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa1",string variable="22222222-2222-4222-8222-222222222221",string literal="1")=>$"<trig g='{id}' name='Add score' type='user'><data enabled='true' event='OnClick' action='adjustVar' actSubType='next' NavigationIntent='Unspecified' NavigationState='None'><slide/><scene/><other open='' email='' js='' varG='{variable}' op='add' varVal1='' useVar='false' dblVal='{literal}' boolVal='True' positiveCompletion='true' time='PT0S' cuePoint='-2147483648' useRandom='false' randomMin='0' randomMax='0'/></data><condLst/></trig>";
string NumberActionSlide(string action)=>First.Replace("</shapeLst>",$"<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1' name='Score button' zOrder='2'><loc l='300' t='100' r='450' b='150'/><trigLst><trig g='aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa0' name='Reset results' type='user'><data action='ResetQuizSL' actSubType='next' event='OnClick' enabled='true'><slide/><scene/></data><condLst/></trig>{action}{NavTrigger("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa2","Route","spec","99999999-9999-4999-8999-999999999998").Replace("OnTimelineStart","OnClick")}</trigLst></roundRect></shapeLst>");

Check("Document-level whitespace remains outside guarded trigger condition and variable ownership",()=>
{
    const string triggerId="77777777-7777-4777-8777-777777777771",scoreId="22222222-2222-4222-8222-222222222221";
    var p=Open(Plan((StoryName,VariableStory()+"\r\n"),(One,TriggerSlide(NavTrigger(triggerId,"Unique route","next"))+"\r\n")));
    Require(XDocument.Parse(Text(p,One),LoadOptions.PreserveWhitespace).Nodes().OfType<XText>().Any(text=>text.Parent==null),"Whitespace regression fixture has no document-owned text");
    var originalStory=p.GetPackagePartBytes(StoryName);var originalSlide=p.GetPackagePartBytes(One);
    p.RenameSlideTrigger(p.Slides.Single(),triggerId,"Renamed route");p.Undo();
    p.DeleteSlideTrigger(p.Slides.Single(),triggerId);p.Undo();
    var condition=p.AddNumberEqualsCondition(p.Slides.Single(),triggerId,scoreId,3);
    p.DeleteNumberEqualsCondition(p.Slides.Single(),condition.Id);p.Undo();p.Undo();
    p.DeleteUnusedVariable("Greeting");p.Undo();
    Require(originalStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&originalSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Whitespace-safe guarded operations did not restore every exact part");
});
Check("Slide fixture extension preserves current variables and unknown root attributes",()=>
{
    var story=VariableStory().Replace("<story>","<story fixture='preserve'>",StringComparison.Ordinal);
    var p=Open(Plan((StoryName,story)));var before=p.GetPackagePartBytes(StoryName);
    AddSlide(p);
    Require(Text(p,StoryName)==story.Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>",StringComparison.Ordinal)
        &&p.Variables.Any(variable=>variable.Name=="Score")&&p.Slides.Count==2,"Slide fixture extension discarded current variable or unknown XML data");
    p.Undo();Require(before.SequenceEqual(p.GetPackagePartBytes(StoryName))&&!p.CanUndo,"Slide fixture extension did not undo exactly");
});
Check("Added slide and applied text each have independent exact Undo/Redo",()=>
{
    var p=Open();var hash=Hash(p.FilePath);var count=p.EntryCount;AddSlide(p);
    Require(p.Slides.Count==2 && p.Scenes.Single().Slides.Count==2 && p.EntryCount==count+1 && p.Slides[1].IsChanged,"Added slide not immediately modeled");
    p.UpdateText(p.Slides[1].Objects.Single(),"Edited C");var target=Target();p.SaveCopy(target);
    Require(!p.IsDirty && StoryProject.Open(target).Slides[1].Objects.Single().Text=="Edited C","Added slide edit/save failed");
    p.Undo();Require(p.Slides[1].Objects.Single().Text=="Original C" && p.IsDirty,"Text Undo failed");
    p.Undo();Require(p.Slides.Count==1 && p.EntryCount==count && p.PendingChanges==0 && p.IsDirty,"Structure Undo or saved-state dirtiness failed");ExactOriginal(p);
    p.Redo();p.Redo();Require(p.Slides[1].Objects.Single().Text=="Edited C" && Hash(p.FilePath)==hash,"Redo or original protection failed");
});
Check("Independent preview session bounds time and navigation without editing package state",()=>
{
    var p=Open();AddSlide(p);
    var timed=Text(p,Two).Replace("<text>Original C</text>","<tmCtxLst><tmCtx start='2000' dur='7000'/></tmCtxLst><text>Original C</text>");
    p.ApplyPackageChanges(Plan((Two,timed)),new Dictionary<string,byte[]>(),Array.Empty<string>());
    var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);
    var before=p.GetPackagePartBytes(Two);var session=new StoryPreviewSession(p,p.Slides[1]);
    Require(session.Snapshot is { SlidePartName:Two, ElapsedMilliseconds:0, DurationMilliseconds:9000, IsPlaying:false, CanGoBack:false, PendingEvents:1 },"Preview did not snapshot the selected slide or effective duration");
    var events=session.DrainEvents();Require(events is [{ Sequence:1, Kind:StoryPreviewEventKind.TimelineStart, SlidePartName:Two, ElapsedMilliseconds:0 }]&&session.Snapshot.PendingEvents==0,"Initial timeline-start event was not deterministic or drainable");
    session.Advance(1000);Require(session.Snapshot.ElapsedMilliseconds==0,"Paused preview advanced");
    session.Play();session.Advance(3500);Require(session.Snapshot is { ElapsedMilliseconds:3500, IsPlaying:true },"Playing preview did not advance deterministically");
    session.Seek(-20);Require(session.Snapshot.ElapsedMilliseconds==0,"Negative seek was not bounded");
    session.Seek(20000);Require(session.Snapshot.ElapsedMilliseconds==9000&&session.DrainEvents().Count==0,"Seek exceeded the slide duration or synthesized execution events");
    session.Seek(8999);session.Play();session.Advance(1);Require(session.Snapshot is { ElapsedMilliseconds:9000, IsPlaying:false, PendingEvents:1 },"End-of-timeline did not stop playback and enqueue one event");
    events=session.DrainEvents();Require(events is [{ Sequence:2, Kind:StoryPreviewEventKind.TimelineEnd, SlidePartName:Two, ElapsedMilliseconds:9000 }],"Timeline-end event lost sequence, owner or exact playhead");session.Play();session.Advance(1);Require(session.DrainEvents().Count==0,"Timeline end was emitted more than once without rewinding");
    session.NavigateTo(p.Slides[0]);Require(session.Snapshot is { SlidePartName:One, ElapsedMilliseconds:0, IsPlaying:false, CanGoBack:true },"Explicit navigation did not reset deterministic state");
    events=session.DrainEvents();Require(events is [{ Sequence:3, Kind:StoryPreviewEventKind.TimelineStart, SlidePartName:One }],"Navigation did not enqueue the destination start in order");Require(session.GoBack() && session.Snapshot is { SlidePartName:Two, ElapsedMilliseconds:0, CanGoBack:false } && !session.GoBack(),"Navigation history did not restore the prior slide exactly once");events=session.DrainEvents();Require(events is [{ Sequence:4, Kind:StoryPreviewEventKind.TimelineStart, SlidePartName:Two }],"Back did not enqueue the restored slide start in order");
    Reject(()=>session.Advance(-1));Reject(()=>session.Seek(double.NaN));
    var foreign=Open();Reject(()=>session.NavigateTo(foreign.Slides[0]));
    Require(before.SequenceEqual(p.GetPackagePartBytes(Two))&&!p.IsDirty&&!p.CanUndo,"Read-only preview modified project bytes or history");
});
Check("Preview object activation is accessibility-aware, visit-scoped, bounded and planner-disconnected",()=>
{
    var source=NumberActionSlide(NumberActionTrigger());var p=Open(Plan((One,source)));AddSlide(p);
    var pendingBefore=p.PendingChanges;var dirtyBefore=p.IsDirty;var undoBefore=p.CanUndo;var redoBefore=p.CanRedo;var beforeOne=p.GetPackagePartBytes(One);var beforeTwo=p.GetPackagePartBytes(Two);var target=p.Slides[0].Objects.Single(item=>item.Name=="Score button");
    var session=new StoryPreviewSession(p);var lifecycle=session.Snapshot.PendingEvents;
    Require(!session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,false,true)
        &&!session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.KeyboardEnter,true,false)
        &&!session.TryObserveObjectActivation(target,(StoryPreviewObjectActivationSource)99,true,true)
        &&session.PendingObjectActivations==0&&session.Snapshot.PendingEvents==lifecycle,"Unsupported or inaccessible activation changed either preview queue");
    Require(session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.KeyboardEnter,true,true),"Explicit mouse/Enter parity was not accepted for the current accessible object");
    var observed=session.DrainObjectActivations();Require(observed is [
        { Sequence:1, VisitSequence:1, Source:StoryPreviewObjectActivationSource.MousePrimary, SlidePartName:One, ObjectName:"Score button", ElapsedMilliseconds:0, Focusable:true, HitTestEligible:true },
        { Sequence:2, VisitSequence:1, Source:StoryPreviewObjectActivationSource.KeyboardEnter, SlidePartName:One, ObjectName:"Score button", ElapsedMilliseconds:0, Focusable:true, HitTestEligible:true }
    ]&&session.Snapshot.PendingEvents==lifecycle,"Activation observations lost provenance/visit identity or entered the lifecycle planner queue");
    session.NavigateTo(p.Slides[1]);var pending=session.Snapshot.PendingEvents;Require(!session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.Snapshot.PendingEvents==pending,"A stale off-slide owner activated or drained lifecycle observations");
    Require(session.GoBack()&&session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.KeyboardEnter,true,true)
        &&session.DrainObjectActivations().Single() is { Sequence:3, VisitSequence:3, Source:StoryPreviewObjectActivationSource.KeyboardEnter },"Revisit activation did not receive a fresh visit identity");
    for(var index=0;index<256;index++)Require(session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true),"Bounded activation queue rejected before its documented limit");
    Require(!session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.PendingObjectActivations==256&&session.DrainObjectActivations().Count==256,"Activation queue did not stop atomically at its bounded limit");

    var foreign=Open(Plan((One,source)));Require(!session.TryObserveObjectActivation(foreign.Slides[0].Objects.Single(item=>item.Name=="Score button"),StoryPreviewObjectActivationSource.MousePrimary,true,true),"Foreign project ownership entered activation observations");
    var hidden=Open(Plan((One,source.Replace(" name='Score button'"," name='Score button' initState='Hidden'"))));var hiddenSession=new StoryPreviewSession(hidden);
    Require(!hiddenSession.TryObserveObjectActivation(hidden.Slides[0].Objects.Single(item=>item.Name=="Score button"),StoryPreviewObjectActivationSource.MousePrimary,true,true),"Initially hidden object activated");
    var timedSource=source.Replace("<loc l='300' t='100' r='450' b='150'/>","<loc l='300' t='100' r='450' b='150'/><tmCtxLst><tmCtx start='2000' dur='1000'/></tmCtxLst>");
    var timed=Open(Plan((One,timedSource)));var timedTarget=timed.Slides[0].Objects.Single(item=>item.Name=="Score button");var timedSession=new StoryPreviewSession(timed);
    Require(!timedSession.TryObserveObjectActivation(timedTarget,StoryPreviewObjectActivationSource.MousePrimary,true,true),"Object activated before its timeline interval");timedSession.Seek(2000);
    Require(timedSession.TryObserveObjectActivation(timedTarget,StoryPreviewObjectActivationSource.MousePrimary,true,true),"Timeline-active object did not activate");
    var duplicate=source.Replace("</shapeLst>","<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1' name='Duplicate owner' zOrder='3'><loc l='470' t='100' r='620' b='150'/></roundRect></shapeLst>");
    var ambiguous=Open(Plan((One,duplicate)));var ambiguousSession=new StoryPreviewSession(ambiguous);
    Require(!ambiguousSession.TryObserveObjectActivation(ambiguous.Slides[0].Objects.First(item=>item.Name=="Score button"),StoryPreviewObjectActivationSource.MousePrimary,true,true),"Ambiguous duplicate object identity entered activation observations");
    Require(beforeOne.SequenceEqual(p.GetPackagePartBytes(One))&&beforeTwo.SequenceEqual(p.GetPackagePartBytes(Two))&&p.PendingChanges==pendingBefore&&p.IsDirty==dirtyBefore&&p.CanUndo==undoBefore&&p.CanRedo==redoBefore,"Activation observation changed package bytes or history");
});
Check("Synthetic object activation Number-add evaluation is pure, typed, provenance-specific and bounded",()=>
{
    var p=Open(Plan((StoryName,VariableStory()),(One,NumberActionSlide(NumberActionTrigger()))));var beforeStory=p.GetPackagePartBytes(StoryName);var beforeOne=p.GetPackagePartBytes(One);
    var target=p.Slides[0].Objects.Single(item=>item.Name=="Score button");var session=new StoryPreviewSession(p);
    Require(session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.KeyboardEnter,true,true),"Fixture activations were not observed");
    var activations=session.DrainObjectActivations();var evaluator=new StoryPreviewSyntheticObjectNumberAddEvaluator(p);
    Require(evaluator.InitialValues.Count==1&&evaluator.InitialValues["Score"]==3,"Object evaluator lost the closed Number default snapshot");
    var rules=new StoryPreviewObjectNumberAddRule[]{
        new(One,target.Id,StoryPreviewObjectActivationSource.MousePrimary,"Score",1,"mouse-a",1),
        new(One,target.Id,StoryPreviewObjectActivationSource.MousePrimary,"Score",0.5,"mouse-b",2),
        new(One,target.Id,StoryPreviewObjectActivationSource.KeyboardEnter,"Score",2,"enter",3)
    };
    var result=evaluator.Evaluate(activations,rules);Require(result.Values["score"]==6.5&&result.Changes is [
        { ActivationSequence:1, VisitSequence:1, Source:StoryPreviewObjectActivationSource.MousePrimary, VariableName:"Score", PreviousValue:3, Literal:1, Value:4, RuleId:"mouse-a", RuleOrder:1 },
        { ActivationSequence:1, Source:StoryPreviewObjectActivationSource.MousePrimary, PreviousValue:4, Literal:0.5, Value:4.5, RuleId:"mouse-b", RuleOrder:2 },
        { ActivationSequence:2, Source:StoryPreviewObjectActivationSource.KeyboardEnter, PreviousValue:4.5, Literal:2, Value:6.5, RuleId:"enter", RuleOrder:3 }
    ],"Object Number additions lost activation provenance, rule order or detached state");
    Require(session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true),"Continuation activation was not observed");
    var continued=evaluator.Evaluate(session.DrainObjectActivations(),[rules[0]],result.Values);Require(continued.Values["Score"]==7.5&&continued.Changes.Single().ActivationSequence==3,"Caller-supplied object Number state did not continue deterministically");
    Require(evaluator.Evaluate([activations[1]],[rules[0]]).Changes.Count==0,"Keyboard activation executed a mouse-primary synthetic rule");

    Reject(()=>evaluator.Evaluate([activations[0] with { Focusable=false }],rules));
    Reject(()=>evaluator.Evaluate([activations[0] with { ObjectName="Other" }],rules));
    Reject(()=>evaluator.Evaluate([activations[0] with { ElapsedMilliseconds=6000 }],rules));
    Reject(()=>evaluator.Evaluate([activations[0] with { SlidePartName="foreign" }],rules));
    Reject(()=>evaluator.Evaluate([activations[0] with { Source=(StoryPreviewObjectActivationSource)99 }],rules));
    Reject(()=>evaluator.Evaluate([activations[1],activations[0]],rules));
    Reject(()=>evaluator.Evaluate([activations[0] with { VisitSequence=2 },activations[1] with { VisitSequence=1 }],rules));
    Reject(()=>evaluator.Evaluate(activations,[new(One,"99999999-9999-4999-8999-999999999999",StoryPreviewObjectActivationSource.MousePrimary,"Score",1)]));
    Reject(()=>evaluator.Evaluate(activations,[new(One,target.Id,StoryPreviewObjectActivationSource.MousePrimary,"Greeting",1)]));
    Reject(()=>evaluator.Evaluate(activations,[new(One,target.Id,StoryPreviewObjectActivationSource.MousePrimary,"RandomRoll",1)]));
    Reject(()=>evaluator.Evaluate(activations,[new(One,target.Id,StoryPreviewObjectActivationSource.MousePrimary,"Score",double.NaN)]));
    Reject(()=>evaluator.Evaluate(activations,[new(One,target.Id,(StoryPreviewObjectActivationSource)99,"Score",1)]));
    Reject(()=>evaluator.Evaluate(activations,[rules[0],rules[0] with { RuleId="mouse-c" }]));
    Reject(()=>evaluator.Evaluate(activations,[rules[0],rules[2] with { RuleId=rules[0].RuleId }]));
    Reject(()=>evaluator.Evaluate(activations,rules,1));
    Reject(()=>evaluator.Evaluate(activations,rules,new Dictionary<string,double>()));
    Reject(()=>evaluator.Evaluate(activations,rules,new Dictionary<string,double>{{"Score",double.PositiveInfinity}}));
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeOne.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo
        &&session.Snapshot.PendingEvents==1,"Pure object Number evaluation read stored actions, drained lifecycle events or changed package/history");
});
Check("Assessment inventory closes ordered multiple-choice ownership without inferring grading or scoring",()=>
{
    const string question="66666666-6666-4666-8666-666666666661",answerA="77777777-7777-4777-8777-777777777771",answerB="88888888-8888-4888-8888-888888888881",orphan="99999999-9999-4999-8999-999999999991";
    string Choice(string kind,string id,string name,string label,string state="")=>$"<{kind} g='{id}' name='{name}' zOrder='2'{(state.Length==0?"":$" initState='{state}'")}><loc l='40' t='100' r='340' b='143'/><text>{label}</text><plain>{label}</plain></{kind}>";
    string Slide(string childList,string firstState="",string secondState="",string secondKind="radio",string interactionExtra="")=>$"<sld g='one' name='Question 1'><shapeLst><multiChoiceIntr g='{question}' name='Question choices' zOrder='1'{interactionExtra}><loc l='20' t='80' r='360' b='220'/><childLst{childList}</multiChoiceIntr>"+Choice("radio",answerA,"Choice A","Alpha",firstState)+Choice(secondKind,answerB,"Choice B","Beta",secondState)+Choice("radio",orphan,"Unreferenced","Ignore me")+"</shapeLst></sld>";
    var closed=Slide($"><g>{answerB}</g><g>{answerA}</g></childLst>",secondState:"Selected");var p=Open(Plan((One,closed)));var before=p.GetPackagePartBytes(One);
    var inventory=p.GetAssessmentQuestionInventory();Require(inventory is [{ SlidePartName:One, SlideId:"one", SlideName:"Question 1", InteractionId:question, InteractionName:"Question choices", SourceKind:"multiChoiceIntr", Form:StoryAssessmentForm.MultipleChoice, Family:StoryAssessmentFamily.Unresolved, Answers:[
        { ObjectId:answerB, ObjectName:"Choice B", Label:"Beta", Order:0, IsInitiallySelected:true },
        { ObjectId:answerA, ObjectName:"Choice A", Label:"Alpha", Order:1, IsInitiallySelected:false }
    ] }],"Closed multiple-choice inventory lost interaction/answer identity, source order, label or explicit selection");
    Require(inventory.Single().Answers.All(answer=>answer.ObjectId!=orphan),"Unreferenced radio leaked into the ordered answer inventory");

    Require(Open(Plan((One,Slide($"><g>{answerA}</g><g>{answerA}</g></childLst>")))).GetAssessmentQuestionInventory().Count==0,"Duplicate answer reference was inventoried");
    Require(Open(Plan((One,Slide($"><g>{answerA}</g><g>aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa9</g></childLst>")))).GetAssessmentQuestionInventory().Count==0,"Missing answer owner was inventoried");
    Require(Open(Plan((One,Slide($"><g>{answerA}</g><g>{answerB}</g></childLst>",secondKind:"checkBox")))).GetAssessmentQuestionInventory().Count==0,"Multiple-response control was mislabeled as multiple choice");
    Require(Open(Plan((One,Slide($"><g>{answerA}</g><g>{answerB}</g></childLst>",firstState:"Selected",secondState:"Selected")))).GetAssessmentQuestionInventory().Count==0,"Multiple initial selections entered single-choice inventory");
    Require(Open(Plan((One,Slide($"><g>{answerA}</g><g>{answerB}</g></childLst>",firstState:"Hover")))).GetAssessmentQuestionInventory().Count==0,"Unknown answer state was inferred");
    Require(Open(Plan((One,Slide($" data-x='1'><g>{answerA}</g><g>{answerB}</g></childLst>")))).GetAssessmentQuestionInventory().Count==0,"Unknown child-list metadata entered the closed inventory");
    Require(Open(Plan((One,Slide($"><g>{answerA}</g><g>{answerB}</g></childLst>",interactionExtra:" parentG='aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa8'")))).GetAssessmentQuestionInventory().Count==0,"Grouped interaction owner entered base-slide inventory");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Assessment inventory changed package bytes or history");
});
Check("Assessment bank inventory retains mapped bank membership and question identity without inferring draws or scoring",()=>
{
    const string bank="aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa1",slideId="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1",plainId="cccccccc-cccc-4ccc-8ccc-ccccccccccc1",question="dddddddd-dddd-4ddd-8ddd-ddddddddddd1",answerA="eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee1",answerB="ffffffff-ffff-4fff-8fff-fffffffffff1";
    const string bankOne="story/slides/bank-one.xml",bankTwo="story/slides/bank-two.xml";
    var story=Story.Replace("</story>",$"<bankLst><scene g='{bank}' name='Bank A'><sldIdLst><sldId>r2</sldId><sldId>r3</sldId></sldIdLst></scene></bankLst></story>");
    var rels=Rels.Replace("</Relationships>",$"<Relationship Id='r2' Target='slides/bank-one.xml' Type='urn:test:slide'/><Relationship Id='r3' Target='slides/bank-two.xml' Type='urn:test:slide'/></Relationships>");
    var questionSlide=$"<sld g='{slideId}' name='Bank question'><shapeLst><multiChoiceIntr g='{question}' name='Choices'><loc l='0' t='0' r='400' b='200'/><childLst><g>{answerA}</g><g>{answerB}</g></childLst></multiChoiceIntr><radio g='{answerA}' name='A'><loc l='0' t='0' r='200' b='40'/><text>One</text><plain>One</plain></radio><radio g='{answerB}' name='B'><loc l='0' t='50' r='200' b='90'/><text>Two</text><plain>Two</plain></radio></shapeLst></sld>";
    var plainSlide=$"<sld g='{plainId}' name='Bank instructions'><shapeLst><textBox g='11111111-1111-4111-8111-111111111111' name='Directions'><loc l='0' t='0' r='200' b='40'/><text>Directions</text><plain>Directions</plain></textBox></shapeLst></sld>";
    var p=Open(Plan((StoryName,story),(RelsName,rels),(bankOne,questionSlide),(bankTwo,plainSlide)));var beforeStory=p.GetPackagePartBytes(StoryName);var beforeOne=p.GetPackagePartBytes(bankOne);var beforeTwo=p.GetPackagePartBytes(bankTwo);
    var inventory=p.GetAssessmentQuestionBankInventory();Require(inventory is [{ BankId:bank, BankName:"Question bank: Bank A", Slides:[
        { SlidePartName:bankOne, SlideId:slideId, SlideName:"Bank question", Order:0, MappedQuestions:[{ InteractionId:question, Family:StoryAssessmentFamily.Unresolved }] },
        { SlidePartName:bankTwo, SlideId:plainId, SlideName:"Bank instructions", Order:1, MappedQuestions:[] }
    ] }],"Question-bank inventory lost bank/slide/question identity, order or explicit unmapped status");
    var duplicateBank=story.Replace("</bankLst>",$"<scene g='{bank}' name='Duplicate'><sldIdLst/></scene></bankLst>");
    Require(Open(Plan((StoryName,duplicateBank),(RelsName,rels),(bankOne,questionSlide),(bankTwo,plainSlide))).GetAssessmentQuestionBankInventory().Count==0,"Duplicate bank identity entered the closed inventory");
    Require(Open(Plan((StoryName,story),(RelsName,rels),(bankOne,questionSlide.Replace($"g='{slideId}'","g='not-a-guid'")),(bankTwo,plainSlide))).GetAssessmentQuestionBankInventory().Count==0,"Malformed bank-slide identity entered the closed inventory");
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeOne.SequenceEqual(p.GetPackagePartBytes(bankOne))&&beforeTwo.SequenceEqual(p.GetPackagePartBytes(bankTwo))&&!p.IsDirty&&!p.CanUndo,"Question-bank inventory changed package bytes or history");
});
Check("Results inventory exposes only direct presence and identity without inferring scoring or tracking",()=>
{
    const string resultId="aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa7";
    var result=$"<rsltsIntr g='{resultId}' name='Quiz results' zOrder='2'><loc l='20' t='80' r='400' b='220'/></rsltsIntr>";
    var source=First.Replace("</shapeLst>",result+"</shapeLst>");var p=Open(Plan((One,source)));var before=p.GetPackagePartBytes(One);
    Require(p.GetAssessmentResultsPresenceInventory() is [{ SlidePartName:One, SlideId:"one", SlideName:"One", SceneName:"Scene", InteractionId:resultId, InteractionName:"Quiz results", SourceKind:"rsltsIntr", SourceOrder:2 }],"Results presence inventory lost direct slide/interaction identity or source order");
    var duplicate=source.Replace("</shapeLst>",result.Replace("name='Quiz results'","name='Duplicate results'")+"</shapeLst>");
    Require(Open(Plan((One,duplicate))).GetAssessmentResultsPresenceInventory().Count==0,"Duplicate results identity entered the presence inventory");
    Require(Open(Plan((One,source.Replace(" name='Quiz results'"," name='Quiz results' parentG='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb7'")))).GetAssessmentResultsPresenceInventory().Count==0,"Grouped results owner entered base-slide presence inventory");
    Require(Open(Plan((One,source.Replace($"g='{resultId}'","g='not-a-guid'")))).GetAssessmentResultsPresenceInventory().Count==0,"Malformed results identity entered the presence inventory");
    var layerOnly=$"<sld g='one' name='One'><shapeLst/><sldLayerLst><sldLayer g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb7' name='Layer'><shapeLst>{result}</shapeLst></sldLayer></sldLayerLst></sld>";
    Require(Open(Plan((One,layerOnly))).GetAssessmentResultsPresenceInventory().Count==0,"Layer-owned results interaction entered direct base-slide presence inventory");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Results presence inventory changed package bytes or history");
});
Check("Audio inventory closes direct ownership through declaration, relationship and checksum without decoding or editing",()=>
{
    const string asset="aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa9",sound="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb9",mediaPart="story/media/narration.mp3",slideRels="story/slides/_rels/one.xml.rels";
    byte[] mediaBytes=[0x49,0x44,0x33,3,0,0,0,0,0,4,1,2,3,4];var md5=Convert.ToHexString(MD5.HashData(mediaBytes));var sha=Convert.ToHexString(SHA256.HashData(mediaBytes));
    var story=Story.Replace("</story>",$"<mediaLst><media g='{asset}' type='Mp3' source='Narration'><md5Checksum><stream>{md5}</stream></md5Checksum></media></mediaLst></story>");
    var audio=$"<sound g='{sound}' name='Narration' zOrder='2' assetG='{asset}'><loc l='0' t='0' r='1' b='1'/><tmCtxLst><tmCtx start='500' dur='1200'/></tmCtxLst></sound>";
    var source=First.Replace("</shapeLst>",audio+"</shapeLst>");
    var rels="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rAudio' Target='/story/media/narration.mp3' Type='media'/></Relationships>";
    var audioTypes=ContentTypes.Replace("</Types>","<Default Extension='mp3' ContentType='audio/mpeg'/></Types>");
    var parts=Plan((StoryName,story),(One,source),(slideRels,rels),(Types,audioTypes));parts[mediaPart]=mediaBytes;
    var p=Open(parts);var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);var beforeMedia=p.GetPackagePartBytes(mediaPart);
    Require(p.GetAudioInventory() is [{ SlidePartName:One, SlideId:"one", SlideName:"One", SceneName:"Scene", LayerId:"", LayerName:"Base slide", ObjectId:sound, ObjectName:"Narration", SourceOrder:2, StartMilliseconds:500, DurationMilliseconds:1200, AssetId:asset, DeclarationType:"Mp3", RelationshipId:"rAudio", MediaPartName:mediaPart, MediaExtension:".mp3", ContentTypeSourceKind:"Default", ContentTypeSourceKey:"mp3", ContentTypeSourceValue:"audio/mpeg", MediaSize:14, Sha256:var audioSha }]&&audioSha==sha,"Audio inventory lost direct owner, timeline, relationship, format declaration, media or byte identity");
    const string layerId="cccccccc-cccc-4ccc-8ccc-ccccccccccc9";var layerSource=$"<sld g='one' name='One'><shapeLst/><sldLayerLst><sldLayer g='{layerId}' name='Details'><shapeLst>{audio}</shapeLst></sldLayer></sldLayerLst></sld>";
    var layerParts=Plan((StoryName,story),(One,layerSource),(slideRels,rels),(Types,audioTypes));layerParts[mediaPart]=mediaBytes;
    Require(Open(layerParts).GetAudioInventory() is [{ LayerId:layerId, LayerName:"Details", ObjectId:sound, SourceOrder:0 }],"Regular-layer audio ownership was not retained independently");
    Dictionary<string,byte[]> Variant(string changedStory,string changedSlide,string changedRels,byte[]? changedBytes=null){var value=Plan((StoryName,changedStory),(One,changedSlide),(slideRels,changedRels),(Types,audioTypes));value[mediaPart]=changedBytes??mediaBytes;return value;}
    Require(Open(Variant(story,source.Replace(" name='Narration'"," name='Narration' parentG='cccccccc-cccc-4ccc-8ccc-ccccccccccc9'"),rels)).GetAudioInventory().Count==0,"Grouped audio entered direct ownership inventory");
    Require(Open(Variant(story.Replace(md5,new string('0',32)),source,rels)).GetAudioInventory().Count==0,"Checksum-mismatched audio entered inventory");
    Require(Open(Variant(story,source,rels.Replace("Type='media'","Type='media' TargetMode='External'"))).GetAudioInventory().Count==0,"External audio relationship entered inventory");
    Require(Open(Variant(story,source,rels.Replace("</Relationships>","<Relationship Id='rAudio2' Target='/story/media/narration.mp3' Type='media'/></Relationships>"))).GetAudioInventory().Count==0,"Ambiguous duplicate audio relationships entered inventory");
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&beforeMedia.SequenceEqual(p.GetPackagePartBytes(mediaPart))&&!p.IsDirty&&!p.CanUndo,"Audio inventory changed package bytes or history");
});
Check("Video inventory separates primary media and poster ownership without interpreting playback or capture subframes",()=>
{
    const string asset="11111111-1111-4111-8111-111111111111",poster="22222222-2222-4222-8222-222222222222",video="33333333-3333-4333-8333-333333333333";
    const string mediaPart="story/media/R5aLb193tJRZ.mpeg",posterPart="story/media/R5g1cdmqk3V4.jpg",slideRels="story/slides/_rels/one.xml.rels";
    byte[] mediaBytes=[0,0,1,0xBA,1,2,3,4,5],posterBytes=[0xFF,0xD8,0xFF,0xD9];var mediaSha=Convert.ToHexString(SHA256.HashData(mediaBytes));var posterSha=Convert.ToHexString(SHA256.HashData(posterBytes));
    var item=$"<video g='{video}' name='Demonstration' zOrder='2' assetG='{asset}' thumbG='{poster}' play='auto' showCtrls='true' loop='false' vidDispMode='sld' vidSrcType='local'><loc l='20' t='30' r='420' b='250'/><tmCtxLst><tmCtx start='750' dur='2500'/></tmCtxLst></video>";
    var source=First.Replace("</shapeLst>",item+"</shapeLst>");
    var rels="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rVideo' Target='/story/media/R5aLb193tJRZ.mpeg' Type='media'/><Relationship Id='rPoster' Target='/story/media/R5g1cdmqk3V4.jpg' Type='media'/></Relationships>";
    var videoTypes=ContentTypes.Replace("</Types>","<Override PartName='/story/media/R5aLb193tJRZ.mpeg' ContentType='video/mpeg'/></Types>");
    Dictionary<string,byte[]> Parts(string slide,string relationships){var value=Plan((One,slide),(slideRels,relationships),(Types,videoTypes));value[mediaPart]=mediaBytes;value[posterPart]=posterBytes;return value;}
    var p=Open(Parts(source,rels));var before=p.GetPackagePartBytes(One);var beforeVideo=p.GetPackagePartBytes(mediaPart);var beforePoster=p.GetPackagePartBytes(posterPart);
    Require(p.GetVideoInventory() is [{ SlidePartName:One, SlideId:"one", SlideName:"One", SceneName:"Scene", LayerId:"", LayerName:"Base slide", ObjectId:video, ObjectName:"Demonstration", SourceOrder:2, StartMilliseconds:750, DurationMilliseconds:2500, AssetId:asset, RelationshipId:"rVideo", MediaPartName:mediaPart, MediaExtension:".mpeg", ContentTypeSourceKind:"Override", ContentTypeSourceKey:"/story/media/R5aLb193tJRZ.mpeg", ContentTypeSourceValue:"video/mpeg", MediaSize:9, Sha256:var actualVideoSha, PosterAssetId:poster, PosterRelationshipId:"rPoster", PosterPartName:posterPart, PosterSize:4, PosterSha256:var actualPosterSha, PlaySourceValue:"auto", ShowControlsSourceValue:"true", LoopSourceValue:"false", DisplayModeSourceValue:"sld", SourceTypeSourceValue:"local" }]&&actualVideoSha==mediaSha&&actualPosterSha==posterSha,"Video inventory lost owner, timeline, format declaration, resource split, raw options or detached hashes");
    const string layerId="44444444-4444-4444-8444-444444444444";var layerSource=$"<sld g='one' name='One'><shapeLst/><sldLayerLst><sldLayer g='{layerId}' name='Video layer'><shapeLst>{item}</shapeLst></sldLayer></sldLayerLst></sld>";
    Require(Open(Parts(layerSource,rels)).GetVideoInventory() is [{ LayerId:layerId, LayerName:"Video layer", ObjectId:video, SourceOrder:0 }],"Regular-layer video ownership was not retained independently");
    Require(Open(Parts(source.Replace("<video ","<actSubFrm ").Replace("</video>","</actSubFrm>"),rels)).GetVideoInventory().Count==0,"Capture subframe was mislabeled as direct video");
    Require(Open(Parts(source.Replace(" name='Demonstration'"," name='Demonstration' parentG='55555555-5555-4555-8555-555555555555'"),rels)).GetVideoInventory().Count==0,"Grouped video entered direct ownership inventory");
    Require(Open(Parts(source.Replace($"thumbG='{poster}'","thumbG='00000000-0000-0000-0000-000000000000'"),rels)).GetVideoInventory().Count==0,"Video without an independently owned poster entered inventory");
    Require(Open(Parts(source,rels.Replace("</Relationships>","<Relationship Id='rVideo2' Target='/story/media/R5aLb193tJRZ.mpeg' Type='media'/></Relationships>"))).GetVideoInventory().Count==0,"Ambiguous primary video relationship entered inventory");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&beforeVideo.SequenceEqual(p.GetPackagePartBytes(mediaPart))&&beforePoster.SequenceEqual(p.GetPackagePartBytes(posterPart))&&!p.IsDirty&&!p.CanUndo,"Video inventory changed package bytes or history");
});
Check("Preview media timeline reports deterministic audio and video phases without decoding or playback",()=>
{
    const string audioAsset="aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa9",sound="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb9",videoAsset="11111111-1111-4111-8111-111111111111",poster="22222222-2222-4222-8222-222222222222",video="33333333-3333-4333-8333-333333333333";
    const string audioPart="story/media/narration.mp3",videoPart="story/media/R5aLb193tJRZ.mpeg",posterPart="story/media/R5g1cdmqk3V4.jpg",slideRels="story/slides/_rels/one.xml.rels";byte[] audioBytes=[0x49,0x44,0x33,3,0,0,0,0,0,4,1,2,3,4],videoBytes=[0,0,1,0xBA,1,2,3,4,5],posterBytes=[0xFF,0xD8,0xFF,0xD9];var md5=Convert.ToHexString(MD5.HashData(audioBytes));
    var story=Story.Replace("</story>",$"<mediaLst><media g='{audioAsset}' type='Mp3' source='Narration'><md5Checksum><stream>{md5}</stream></md5Checksum></media></mediaLst></story>");var audio=$"<sound g='{sound}' name='Narration' zOrder='2' assetG='{audioAsset}'><loc l='0' t='0' r='1' b='1'/><tmCtxLst><tmCtx start='500' dur='1200'/></tmCtxLst></sound>";var movie=$"<video g='{video}' name='Demonstration' zOrder='3' assetG='{videoAsset}' thumbG='{poster}' play='auto' showCtrls='true' loop='false' vidDispMode='sld' vidSrcType='local'><loc l='20' t='30' r='420' b='250'/><tmCtxLst><tmCtx start='750' dur='2500'/></tmCtxLst></video>";var source=First.Replace("</shapeLst>",audio+movie+"</shapeLst>");
    var rels="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rAudio' Target='/story/media/narration.mp3' Type='media'/><Relationship Id='rVideo' Target='/story/media/R5aLb193tJRZ.mpeg' Type='media'/><Relationship Id='rPoster' Target='/story/media/R5g1cdmqk3V4.jpg' Type='media'/></Relationships>";var types=ContentTypes.Replace("</Types>","<Default Extension='mp3' ContentType='audio/mpeg'/><Override PartName='/story/media/R5aLb193tJRZ.mpeg' ContentType='video/mpeg'/></Types>");var parts=Plan((StoryName,story),(One,source),(slideRels,rels),(Types,types));parts[audioPart]=audioBytes;parts[videoPart]=videoBytes;parts[posterPart]=posterBytes;var p=Open(parts);var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);var beforeAudio=p.GetPackagePartBytes(audioPart);var beforeVideo=p.GetPackagePartBytes(videoPart);var beforePoster=p.GetPackagePartBytes(posterPart);
    var plan=p.GetPreviewMediaTimelinePlan();Require(plan is [{ ObjectId:sound, Kind:StoryPreviewMediaKind.Audio, SourceOrder:2, StartMilliseconds:500, DurationMilliseconds:1200, MediaPartName:audioPart },{ ObjectId:video, Kind:StoryPreviewMediaKind.Video, SourceOrder:3, StartMilliseconds:750, DurationMilliseconds:2500, MediaPartName:videoPart }],"Media timeline plan lost owner, kind, source order, interval or primary resource identity");var evaluator=new StoryPreviewMediaTimelineEvaluator();var atZero=evaluator.Evaluate(One,0,plan);Require(atZero.All(item=>item.Phase==StoryPreviewMediaPhase.Before&&item.PositionMilliseconds==0),"Media timeline did not begin before both intervals");var atOneSecond=evaluator.Evaluate(One,1000,plan);Require(atOneSecond is [{ ObjectId:sound, Phase:StoryPreviewMediaPhase.Active, PositionMilliseconds:500 },{ ObjectId:video, Phase:StoryPreviewMediaPhase.Active, PositionMilliseconds:250 }],"Deterministic media seek did not compute exact active positions");var atAudioEnd=evaluator.Evaluate(One,1700,plan);Require(atAudioEnd is [{ ObjectId:sound, Phase:StoryPreviewMediaPhase.Ended, PositionMilliseconds:1200 },{ ObjectId:video, Phase:StoryPreviewMediaPhase.Active, PositionMilliseconds:950 }],"Media end boundary or continuing video position was not deterministic");
    var session=new StoryPreviewSession(p);Require(session.StoredMediaTimelineIntervalCount==2&&session.MediaTimelineState.All(item=>item.Phase==StoryPreviewMediaPhase.Before),"Preview session did not capture the detached media timeline");session.Seek(1000);Require(session.MediaTimelineState.Select(item=>(item.ObjectId,item.Phase,item.PositionMilliseconds)).SequenceEqual(new[]{(sound,StoryPreviewMediaPhase.Active,500d),(video,StoryPreviewMediaPhase.Active,250d)}),"Session seek did not expose deterministic captured media state");session.Seek(session.Snapshot.DurationMilliseconds);Require(session.MediaTimelineState.All(item=>item.Phase==StoryPreviewMediaPhase.Ended),"Bounded end seek did not close all captured media intervals");Reject(()=>evaluator.Evaluate(One,0,plan.Concat([plan[0]]).ToArray()));Reject(()=>evaluator.Evaluate(One,double.NaN,plan));
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&beforeAudio.SequenceEqual(p.GetPackagePartBytes(audioPart))&&beforeVideo.SequenceEqual(p.GetPackagePartBytes(videoPart))&&beforePoster.SequenceEqual(p.GetPackagePartBytes(posterPart))&&!p.IsDirty&&!p.CanUndo,"Media timeline planning or seeking changed package bytes, media or history");
});
Check("Screen-capture frame inventory closes direct background/subframe poster evidence without inferring recording behavior",()=>
{
    const string asset="22222222-2222-4222-8222-222222222222",background="66666666-6666-4666-8666-666666666666",subframe="77777777-7777-4777-8777-777777777777";
    const string posterPart="story/media/R5g1cdmqk3V4.jpg",slideRels="story/slides/_rels/one.xml.rels";
    byte[] posterBytes=[0xFF,0xD8,0xFF,0xD9];var posterSha=Convert.ToHexString(SHA256.HashData(posterBytes));
    var frame=$"<backPic g='{background}' name='Captured frame' zOrder='2' assetG='{asset}'><loc l='0' t='0' r='720' b='405'/></backPic><actSubFrm g='{subframe}' name='Captured action' zOrder='3' thumbG='{asset}'><loc l='0' t='0' r='720' b='405'/><tmCtxLst><tmCtx start='0' dur='1200'/></tmCtxLst></actSubFrm>";
    var source=First.Replace("</shapeLst>",frame+"</shapeLst>");
    var rels="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rPoster' Target='/story/media/R5g1cdmqk3V4.jpg' Type='media'/></Relationships>";
    var captureTypes=ContentTypes.Replace("</Types>","<Default Extension='jpg' ContentType='image/jpeg'/></Types>");
    Dictionary<string,byte[]> Parts(string slide,string relationships){var value=Plan((One,slide),(slideRels,relationships),(Types,captureTypes));value[posterPart]=posterBytes;return value;}
    var p=Open(Parts(source,rels));var before=p.GetPackagePartBytes(One);var beforeRels=p.GetPackagePartBytes(slideRels);var beforePoster=p.GetPackagePartBytes(posterPart);
    Require(p.GetScreenCaptureFrameInventory() is [{ SlidePartName:One, SlideId:"one", SlideName:"One", SceneName:"Scene", LayerId:"", LayerName:"Base slide", BackgroundObjectId:background, BackgroundObjectName:"Captured frame", BackgroundSourceOrder:2, SubframeObjectId:subframe, SubframeObjectName:"Captured action", SubframeSourceOrder:3, SharedPosterAssetId:asset, RelationshipId:"rPoster", PosterPartName:posterPart, PosterExtension:".jpg", ContentTypeSourceKind:"Default", ContentTypeSourceKey:"jpg", ContentTypeSourceValue:"image/jpeg", PosterSize:4, PosterSha256:var actualSha }]&&actualSha==posterSha,"Capture evidence lost exact direct owners, source order, shared poster, relationship, type or bytes");
    const string layerId="88888888-8888-4888-8888-888888888888";var layer=$"<sld g='one' name='One'><shapeLst/><sldLayerLst><sldLayer g='{layerId}' name='Capture layer'><shapeLst>{frame}</shapeLst></sldLayer></sldLayerLst></sld>";
    Require(Open(Parts(layer,rels)).GetScreenCaptureFrameInventory() is [{ LayerId:layerId, LayerName:"Capture layer", BackgroundSourceOrder:0, SubframeSourceOrder:1 }],"Regular-layer capture evidence did not retain independent owner/order");
    Require(Open(Parts(source.Replace("</backPic><actSubFrm","</backPic><roundRect g='99999999-9999-4999-8999-999999999999'/><actSubFrm"),rels)).GetScreenCaptureFrameInventory().Count==0,"Non-adjacent components were associated as one capture frame");
    Require(Open(Parts(source.Replace($"thumbG='{asset}'","thumbG='00000000-0000-0000-0000-000000000000'"),rels)).GetScreenCaptureFrameInventory().Count==0,"Capture components with different poster ownership were associated");
    Require(Open(Parts(source.Replace(" name='Captured action'"," name='Captured action' parentG='aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa'"),rels)).GetScreenCaptureFrameInventory().Count==0,"Grouped capture subframe entered direct evidence");
    Require(Open(Parts(source,rels.Replace("</Relationships>","<Relationship Id='rPoster2' Target='/story/media/R5g1cdmqk3V4.jpg' Type='media'/></Relationships>"))).GetScreenCaptureFrameInventory().Count==0,"Ambiguous capture poster relationships entered evidence");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&beforeRels.SequenceEqual(p.GetPackagePartBytes(slideRels))&&beforePoster.SequenceEqual(p.GetPackagePartBytes(posterPart))&&!p.IsDirty&&!p.CanUndo,"Capture evidence changed package bytes or history");
});
Check("Screen-capture mouse inventory retains exact direct resource evidence without interpreting cursor behavior",()=>
{
    const string asset="22222222-2222-4222-8222-222222222222",mouse="99999999-9999-4999-8999-999999999999",mediaPart="story/media/R5g1cdmqk3V4.png",slideRels="story/slides/_rels/one.xml.rels";
    byte[] mediaBytes=[0x89,0x50,0x4E,0x47,0x0D,0x0A,0x1A,0x0A];var sha=Convert.ToHexString(SHA256.HashData(mediaBytes));
    var item=$"<recMouse g='{mouse}' name='Recorded pointer' zOrder='2' assetG='{asset}'><loc l='100' t='80' r='132' b='112'/><tmCtxLst><tmCtx start='500' dur='700'/></tmCtxLst></recMouse>";
    var source=First.Replace("</shapeLst>",item+"</shapeLst>");
    var rels="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rMouse' Target='/story/media/R5g1cdmqk3V4.png' Type='media'/></Relationships>";
    Dictionary<string,byte[]> Parts(string slide,string relationships){var value=Plan((One,slide),(slideRels,relationships));value[mediaPart]=mediaBytes;return value;}
    var p=Open(Parts(source,rels));var before=p.GetPackagePartBytes(One);var beforeRels=p.GetPackagePartBytes(slideRels);var beforeMedia=p.GetPackagePartBytes(mediaPart);
    Require(p.GetScreenCaptureMouseInventory() is [{ SlidePartName:One, SlideId:"one", SlideName:"One", SceneName:"Scene", LayerId:"", LayerName:"Base slide", ObjectId:mouse, ObjectName:"Recorded pointer", SourceOrder:2, AssetId:asset, RelationshipId:"rMouse", MediaPartName:mediaPart, MediaExtension:".png", ContentTypeSourceKind:"Default", ContentTypeSourceKey:"png", ContentTypeSourceValue:"image/png", MediaSize:8, Sha256:var actualSha }]&&actualSha==sha,"Mouse evidence lost direct owner, source order, asset, relationship, type or bytes");
    const string layerId="aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";var layer=$"<sld g='one' name='One'><shapeLst/><sldLayerLst><sldLayer g='{layerId}' name='Mouse layer'><shapeLst>{item}</shapeLst></sldLayer></sldLayerLst></sld>";
    Require(Open(Parts(layer,rels)).GetScreenCaptureMouseInventory() is [{ LayerId:layerId, LayerName:"Mouse layer", SourceOrder:0 }],"Regular-layer mouse evidence did not retain independent owner/order");
    Require(Open(Parts(source.Replace(" name='Recorded pointer'"," name='Recorded pointer' parentG='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb'"),rels)).GetScreenCaptureMouseInventory().Count==0,"Grouped recMouse entered direct evidence");
    Require(Open(Parts(source.Replace($"assetG='{asset}'","assetG='00000000-0000-0000-0000-000000000000'"),rels)).GetScreenCaptureMouseInventory().Count==0,"Unknown mouse asset entered evidence");
    Require(Open(Parts(source,rels.Replace("Type='media'","Type='media' TargetMode='External'"))).GetScreenCaptureMouseInventory().Count==0,"External mouse resource entered evidence");
    Require(Open(Parts(source,rels.Replace("</Relationships>","<Relationship Id='rMouse2' Target='/story/media/R5g1cdmqk3V4.png' Type='media'/></Relationships>"))).GetScreenCaptureMouseInventory().Count==0,"Ambiguous mouse resources entered evidence");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&beforeRels.SequenceEqual(p.GetPackagePartBytes(slideRels))&&beforeMedia.SequenceEqual(p.GetPackagePartBytes(mediaPart))&&!p.IsDirty&&!p.CanUndo,"Mouse evidence changed package bytes or history");
});
Check("Master-layout inventory retains exact theme ownership and direct slide use without authoring",()=>
{
    const string layoutId="33333333-3333-4333-8333-333333333333",layoutObjectId="44444444-4444-4444-8444-444444444444";
    const string themePart="story/theme/theme.xml",themeRels="story/theme/_rels/theme.xml.rels",masterPart="story/slideMasters/base.xml",masterRels="story/slideMasters/_rels/base.xml.rels",layoutPart="story/slideLayouts/title.xml";
    var storyRels=Rels.Replace("</Relationships>","<Relationship Id='themeOwner' Target='theme/theme.xml' Type='theme'/></Relationships>");
    var theme="<theme name='Course theme'><mstrIdLst><sldId>masterOwner</sldId></mstrIdLst></theme>";
    var themeLinks="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='masterOwner' Target='../slideMasters/base.xml' Type='slideMaster'/></Relationships>";
    var master="<master name='Base master' role='Content'><shapeLst/></master>";
    var masterLinks="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='layoutOwner' Target='../slideLayouts/title.xml' Type='slideLayout'/></Relationships>";
    var layout=$"<layout g='{layoutObjectId}' internalG='{layoutId}' name='Title and content' role='Content'><shapeLst/><trigLst/></layout>";
    var source=First.Replace("name='One'",$"name='One' layoutG='{layoutId}'");
    Dictionary<string,byte[]> Parts(string storyRelationships="",string themeRelationships="",string layoutSource=""){return Plan((RelsName,storyRelationships.Length==0?storyRels:storyRelationships),(One,source),(themePart,theme),(themeRels,themeRelationships.Length==0?themeLinks:themeRelationships),(masterPart,master),(masterRels,masterLinks),(layoutPart,layoutSource.Length==0?layout:layoutSource));}
    var p=Open(Parts());var beforeStoryRels=p.GetPackagePartBytes(RelsName);var beforeSlide=p.GetPackagePartBytes(One);var beforeTheme=p.GetPackagePartBytes(themePart);var beforeMaster=p.GetPackagePartBytes(masterPart);var beforeLayout=p.GetPackagePartBytes(layoutPart);
    Require(p.GetMasterLayoutInventory() is [{ ThemeRelationshipId:"themeOwner", ThemePartName:themePart, ThemeName:"Course theme", MasterRelationshipId:"masterOwner", MasterPartName:masterPart, MasterName:"Base master", MasterRole:"Content", LayoutRelationshipId:"layoutOwner", LayoutPartName:layoutPart, LayoutObjectId:layoutObjectId, LayoutId:layoutId, LayoutName:"Title and content", LayoutRole:"Content", DirectSlideUses:[{ SlidePartName:One, SlideId:"one", SlideName:"One", SceneName:"Scene", SlideIndex:1 }] }],"Master/layout inventory lost exact relationship ownership, source values or direct slide usage");
    Require(Open(Parts(themeRelationships:themeLinks.Replace("Type='slideMaster'","Type='slideMaster' TargetMode='External'"))).GetMasterLayoutInventory().Count==0,"External master entered ownership inventory");
    var duplicateLayout=Parts();duplicateLayout["story/slideLayouts/alias.xml"]=Utf8(layout.Replace(layoutObjectId,"55555555-5555-4555-8555-555555555555"));Require(Open(duplicateLayout).GetMasterLayoutInventory().Count==0,"Duplicate internal layout identity entered inventory");
    var secondTheme="<Relationship Id='themeOwner2' Target='theme/theme2.xml' Type='theme'/>";var duplicateMaster=Parts(storyRels.Replace("</Relationships>",secondTheme+"</Relationships>"));duplicateMaster["story/theme/theme2.xml"]=Utf8(theme.Replace("Course theme","Other theme"));duplicateMaster["story/theme/_rels/theme2.xml.rels"]=Utf8(themeLinks);Require(Open(duplicateMaster).GetMasterLayoutInventory().Count==0,"Master with multiple theme owners entered inventory");
    Require(beforeStoryRels.SequenceEqual(p.GetPackagePartBytes(RelsName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&beforeTheme.SequenceEqual(p.GetPackagePartBytes(themePart))&&beforeMaster.SequenceEqual(p.GetPackagePartBytes(masterPart))&&beforeLayout.SequenceEqual(p.GetPackagePartBytes(layoutPart))&&!p.IsDirty&&!p.CanUndo,"Master/layout inventory changed package bytes or history");
});
Check("Apply Layout changes only an empty slide's explicit layout within one proven master",()=>
{
    const string firstLayout="33333333-3333-4333-8333-333333333333",secondLayout="66666666-6666-4666-8666-666666666666";
    const string themePart="story/theme/theme.xml",themeRels="story/theme/_rels/theme.xml.rels",masterPart="story/slideMasters/base.xml",masterRels="story/slideMasters/_rels/base.xml.rels",firstPart="story/slideLayouts/first.xml",secondPart="story/slideLayouts/second.xml";
    var storyRels=Rels.Replace("</Relationships>","<Relationship Id='themeOwner' Target='theme/theme.xml' Type='theme'/></Relationships>");
    var theme="<theme name='Course theme'><mstrIdLst><sldId>masterOwner</sldId></mstrIdLst></theme>";
    var themeLinks="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='masterOwner' Target='../slideMasters/base.xml' Type='slideMaster'/></Relationships>";
    var master="<master name='Base master' role='Content'><shapeLst/></master>";
    var masterLinks="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='firstOwner' Target='../slideLayouts/first.xml' Type='slideLayout'/><Relationship Id='secondOwner' Target='../slideLayouts/second.xml' Type='slideLayout'/></Relationships>";
    var firstLayoutSource=$"<layout g='44444444-4444-4444-8444-444444444444' internalG='{firstLayout}' name='First layout' role='Content'><shapeLst/><trigLst/></layout>";
    var secondLayoutSource=$"<layout g='77777777-7777-4777-8777-777777777777' internalG='{secondLayout}' name='Second layout' role='Content'><shapeLst><textBox g='88888888-8888-4888-8888-888888888888' name='Inherited title'/></shapeLst><trigLst/></layout>";
    var empty=$"<sld g='one' name='One' layoutG='{firstLayout}'><shapeLst/><opaque keep = 'exact'/></sld>";
    Dictionary<string,byte[]> Parts(string slide=""){return Plan((RelsName,storyRels),(One,slide.Length==0?empty:slide),(themePart,theme),(themeRels,themeLinks),(masterPart,master),(masterRels,masterLinks),(firstPart,firstLayoutSource),(secondPart,secondLayoutSource));}
    var p=Open(Parts());var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();var choices=p.GetApplicableLayoutsForEmptySlide(slide);
    Require(choices is [{ LayoutId:secondLayout, LayoutName:"Second layout", MasterName:"Base master", ThemeName:"Course theme" }]&&p.CanApplyLayoutToEmptySlide(slide,secondLayout)&&!p.CanApplyLayoutToEmptySlide(slide,firstLayout),"Empty-slide layout choices exposed the wrong master family or current layout");
    p.ApplyLayoutToEmptySlide(slide,secondLayout);var expected=empty.Replace($"layoutG='{firstLayout}'",$"layoutG='{secondLayout}'");Require(Text(p,One)==expected&&p.GetMasterLayoutInventory().Single(item=>item.LayoutId==secondLayout).DirectSlideUses.Single().SlidePartName==One,"Apply Layout changed more than layoutG or left stale ownership/use");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.GetPackagePartBytes(One).SequenceEqual(Utf8(expected))&&reopened.GetApplicableLayoutsForEmptySlide(reopened.Slides.Single()).Single().LayoutId==firstLayout,"Applied layout did not save/reopen with inverse family choice");
    p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Apply Layout was not one exact Undo");p.ApplyLayoutToEmptySlide(p.Slides.Single(),firstLayout);Require(p.CanRedo&&!p.CanUndo,"Current-layout no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Apply Layout Redo failed");
    var authored=Open(Parts(empty.Replace("<shapeLst/>","<shapeLst><textBox g='aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa'/></shapeLst>")));var authoredBytes=authored.GetPackagePartBytes(One);Require(!authored.CanApplyLayoutToEmptySlide(authored.Slides.Single(),secondLayout),"Authored slide remained eligible for layout-only change");Reject(()=>authored.ApplyLayoutToEmptySlide(authored.Slides.Single(),secondLayout));Require(authoredBytes.SequenceEqual(authored.GetPackagePartBytes(One))&&!authored.CanUndo,"Rejected authored-slide layout change modified source/history");
    var layered=Open(Parts(empty.Replace("<opaque","<sldLayerLst><sldLayer g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb'/></sldLayerLst><opaque")));Require(!layered.CanApplyLayoutToEmptySlide(layered.Slides.Single(),secondLayout),"Layered slide remained eligible for layout-only change");
    var foreign=Open(Parts());Require(!p.CanApplyLayoutToEmptySlide(foreign.Slides.Single(),firstLayout),"Foreign slide entered Apply Layout capability");Reject(()=>p.ApplyLayoutToEmptySlide(foreign.Slides.Single(),firstLayout));
});
Check("Empty direct notes expand lexically with exact escaping no-op and Undo",()=>
{
    foreach(var raw in new[]{"<note/>","<note />","<notes   />"})
    {
        var source=First.Replace("<opaque",raw+"<opaque",StringComparison.Ordinal);var p=Open(Plan((One,source)));var slide=p.Slides.Single();var before=p.GetPackagePartBytes(One);
        Require(p.CanEditSlideNotes(slide)&&slide.Notes.Length==0,"Mapped empty notes remained read-only");
        p.UpdateSlideNotes(slide,"");Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Empty notes no-op changed history");
        var value="Notes & <plain>\r\nSecond line";var tag=raw.StartsWith("<notes",StringComparison.Ordinal)?"notes":"note";
        var expected=source.Replace(raw,raw[..^2]+">Notes &amp; &lt;plain&gt;&#xD;\nSecond line</"+tag+">",StringComparison.Ordinal);
        p.UpdateSlideNotes(slide,value);Require(Text(p,One)==expected&&p.Slides.Single().Notes==value,"Empty notes expansion lost exact source/escaping or model refresh");
        var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.Slides.Single().Notes==value&&reopened.GetPackagePartBytes(One).SequenceEqual(Utf8(expected)),"Expanded notes did not save/reopen exactly");
        p.Undo();Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Empty notes expansion was not one exact Undo");
        p.UpdateSlideNotes(p.Slides.Single(),"");Require(p.CanRedo&&!p.CanUndo,"Empty notes no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Expanded notes Redo changed bytes");
        p.UpdateSlideNotes(p.Slides.Single(),"");Require(p.Slides.Single().Notes.Length==0&&Text(p,One)==source.Replace(raw,raw[..^2]+"></"+tag+">",StringComparison.Ordinal),"Clearing plain notes changed surrounding source");
        p.Undo();Require(Text(p,One)==expected,"Clear-notes Undo did not restore the prior text");
    }
});
Check("Qualified empty notes retain their source prefix and reject foreign note ownership",()=>
{
    var source=First.Replace("<sld ","<n:sld xmlns:n='urn:notes-test' ",StringComparison.Ordinal).Replace("</sld>","</n:sld>",StringComparison.Ordinal).Replace("<opaque","<n:note /><opaque",StringComparison.Ordinal);
    var p=Open(Plan((One,source)));var before=p.GetPackagePartBytes(One);Require(p.CanEditSlideNotes(p.Slides.Single()),"Inherited-prefix empty note was not mapped");
    p.UpdateSlideNotes(p.Slides.Single(),"Qualified & plain");var expected=source.Replace("<n:note />","<n:note >Qualified &amp; plain</n:note>",StringComparison.Ordinal);
    Require(Text(p,One)==expected&&p.Slides.Single().Notes=="Qualified & plain","Qualified notes lost exact prefix or content escaping");
    p.Undo();Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Qualified note expansion did not undo exactly");
    var foreign=Open(Plan((One,First.Replace("<opaque","<x:note xmlns:x='urn:foreign'/><opaque",StringComparison.Ordinal))));var original=foreign.GetPackagePartBytes(One);
    Require(!foreign.CanEditSlideNotes(foreign.Slides.Single()),"Foreign namespace note entered the closed ownership contract");Reject(()=>foreign.UpdateSlideNotes(foreign.Slides.Single(),"Rejected"));Require(original.SequenceEqual(foreign.GetPackagePartBytes(One))&&!foreign.CanUndo,"Foreign note ownership rejection changed package/history");
});
Check("Plain slide notes edit only mapped text with exact history and ownership guards",()=>
{
    var source=First.Replace("<opaque","<note>Original &amp; notes\nLine 2</note><opaque");var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();
    Require(slide.Notes=="Original & notes\nLine 2"&&p.CanEditSlideNotes(slide),"Existing direct plain notes were not mapped for editing");
    var next="Revised & <notes>\r\nLine 2";p.UpdateSlideNotes(slide,next);var expected=source.Replace("Original &amp; notes\nLine 2","Revised &amp; &lt;notes&gt;&#xD;\nLine 2");Require(Text(p,One)==expected&&p.Slides.Single().Notes==next,"Notes editing changed surrounding source or left a stale model");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.Slides.Single().Notes==next&&reopened.GetPackagePartBytes(One).SequenceEqual(Utf8(expected)),"Edited notes did not save/reopen exactly");
    p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Notes edit was not one exact Undo");p.UpdateSlideNotes(p.Slides.Single(),"Original & notes\nLine 2");Require(p.CanRedo&&!p.CanUndo,"Notes no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Notes Redo failed");
    foreach(var invalid in new[]{First,First.Replace("<opaque","<note future='x'>Text</note><opaque"),First.Replace("<opaque","<note><b>Rich</b></note><opaque"),First.Replace("<opaque","<note>One</note><notes>Two</notes><opaque"),First.Replace("<opaque","<note><![CDATA[Text]]></note><opaque")}){var guarded=Open(Plan((One,invalid)));var before=guarded.GetPackagePartBytes(One);Require(!guarded.CanEditSlideNotes(guarded.Slides.Single()),"Unmapped notes source remained editable");Reject(()=>guarded.UpdateSlideNotes(guarded.Slides.Single(),"Rejected"));Require(before.SequenceEqual(guarded.GetPackagePartBytes(One))&&!guarded.CanUndo,"Rejected notes edit changed source/history");}
    var bounded=Open(Plan((One,source)));var boundedBefore=bounded.GetPackagePartBytes(One);Reject(()=>bounded.UpdateSlideNotes(bounded.Slides.Single(),new string('x',32769)));Reject(()=>bounded.UpdateSlideNotes(bounded.Slides.Single(),"bad\u0001text"));Require(boundedBefore.SequenceEqual(bounded.GetPackagePartBytes(One))&&!bounded.CanUndo,"Invalid notes input changed source/history");
    var foreign=Open(Plan((One,source)));Require(!p.CanEditSlideNotes(foreign.Slides.Single()),"Foreign slide notes remained editable");Reject(()=>p.UpdateSlideNotes(foreign.Slides.Single(),"Rejected"));
});
Check("Slide menu visibility changes only one mapped stored flag with exact history",()=>
{
    var source=First.Replace("data-unknown='retain'","data-unknown='retain' hideToc='false'");var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();
    Require(!slide.IsHiddenFromMenu&&p.CanEditSlideMenuVisibility(slide),"Direct false hideToc flag was not projected or editable");
    p.SetSlideHiddenFromMenu(slide,true);var expected=source.Replace("hideToc='false'","hideToc='true'");Require(Text(p,One)==expected&&p.Slides.Single().IsHiddenFromMenu,"Menu visibility changed surrounding source or left a stale model");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.Slides.Single().IsHiddenFromMenu&&reopened.GetPackagePartBytes(One).SequenceEqual(Utf8(expected)),"Menu visibility did not save/reopen exactly");
    p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Menu visibility was not one exact Undo");p.SetSlideHiddenFromMenu(p.Slides.Single(),false);Require(p.CanRedo&&!p.CanUndo,"Menu visibility no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Menu visibility Redo failed");
    foreach(var invalid in new[]{First,First.Replace("data-unknown='retain'","data-unknown='retain' hideToc='1'"),First.Replace("<sld","<sld xmlns:x='urn:future' x:hideToc='false'"),First.Replace("data-unknown='retain'","data-unknown='retain' hideToc='false' xmlns:x='urn:future' x:hideToc='false'")}){var guarded=Open(Plan((One,invalid)));var before=guarded.GetPackagePartBytes(One);Require(!guarded.CanEditSlideMenuVisibility(guarded.Slides.Single()),"Unmapped menu visibility remained editable");Reject(()=>guarded.SetSlideHiddenFromMenu(guarded.Slides.Single(),true));Require(before.SequenceEqual(guarded.GetPackagePartBytes(One))&&!guarded.CanUndo,"Rejected menu visibility changed source/history");}
    var foreign=Open(Plan((One,source)));Require(!p.CanEditSlideMenuVisibility(foreign.Slides.Single()),"Foreign slide entered menu-visibility capability");Reject(()=>p.SetSlideHiddenFromMenu(foreign.Slides.Single(),false));
});
Check("Slide-count inclusion changes only one mapped stored flag with exact history",()=>
{
    var source=First.Replace("data-unknown='retain'","data-unknown='retain' includeInSlideCounts='true'");var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();
    Require(slide.IsIncludedInSlideCount&&p.CanEditSlideCountInclusion(slide),"Direct true slide-count flag was not projected or editable");
    p.SetSlideIncludedInCount(slide,false);var expected=source.Replace("includeInSlideCounts='true'","includeInSlideCounts='false'");Require(Text(p,One)==expected&&!p.Slides.Single().IsIncludedInSlideCount,"Slide-count inclusion changed surrounding source or left a stale model");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(!reopened.Slides.Single().IsIncludedInSlideCount&&reopened.GetPackagePartBytes(One).SequenceEqual(Utf8(expected)),"Slide-count inclusion did not save/reopen exactly");
    p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Slide-count inclusion was not one exact Undo");p.SetSlideIncludedInCount(p.Slides.Single(),true);Require(p.CanRedo&&!p.CanUndo,"Slide-count no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Slide-count Redo failed");
    foreach(var invalid in new[]{First,First.Replace("data-unknown='retain'","data-unknown='retain' includeInSlideCounts='1'"),First.Replace("<sld","<sld xmlns:x='urn:future' x:includeInSlideCounts='true'"),First.Replace("data-unknown='retain'","data-unknown='retain' includeInSlideCounts='true' xmlns:x='urn:future' x:includeInSlideCounts='true'")}){var guarded=Open(Plan((One,invalid)));var before=guarded.GetPackagePartBytes(One);Require(!guarded.CanEditSlideCountInclusion(guarded.Slides.Single()),"Unmapped slide-count flag remained editable");Reject(()=>guarded.SetSlideIncludedInCount(guarded.Slides.Single(),false));Require(before.SequenceEqual(guarded.GetPackagePartBytes(One))&&!guarded.CanUndo,"Rejected slide-count edit changed source/history");}
    var foreign=Open(Plan((One,source)));Require(!p.CanEditSlideCountInclusion(foreign.Slides.Single()),"Foreign slide entered count capability");Reject(()=>p.SetSlideIncludedInCount(foreign.Slides.Single(),true));
});
Check("Review inclusion changes only one mapped stored flag with exact history",()=>
{
    var source=First.Replace("data-unknown='retain'","data-unknown='retain' showInReview='true'");var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();
    Require(slide.IsIncludedInReview&&p.CanEditSlideReviewInclusion(slide),"Direct true review flag was not projected or editable");
    p.SetSlideIncludedInReview(slide,false);var expected=source.Replace("showInReview='true'","showInReview='false'");Require(Text(p,One)==expected&&!p.Slides.Single().IsIncludedInReview,"Review inclusion changed surrounding source or left a stale model");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(!reopened.Slides.Single().IsIncludedInReview&&reopened.GetPackagePartBytes(One).SequenceEqual(Utf8(expected)),"Review inclusion did not save/reopen exactly");
    p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Review inclusion was not one exact Undo");p.SetSlideIncludedInReview(p.Slides.Single(),true);Require(p.CanRedo&&!p.CanUndo,"Review-inclusion no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Review-inclusion Redo failed");
    foreach(var invalid in new[]{First,First.Replace("data-unknown='retain'","data-unknown='retain' showInReview='1'"),First.Replace("<sld","<sld xmlns:x='urn:future' x:showInReview='true'"),First.Replace("data-unknown='retain'","data-unknown='retain' showInReview='true' xmlns:x='urn:future' x:showInReview='true'")}){var guarded=Open(Plan((One,invalid)));var before=guarded.GetPackagePartBytes(One);Require(!guarded.CanEditSlideReviewInclusion(guarded.Slides.Single()),"Unmapped review flag remained editable");Reject(()=>guarded.SetSlideIncludedInReview(guarded.Slides.Single(),false));Require(before.SequenceEqual(guarded.GetPackagePartBytes(One))&&!guarded.CanUndo,"Rejected review edit changed source/history");}
    var foreign=Open(Plan((One,source)));Require(!p.CanEditSlideReviewInclusion(foreign.Slides.Single()),"Foreign slide entered review capability");Reject(()=>p.SetSlideIncludedInReview(foreign.Slides.Single(),true));
});
Check("Next-transition use changes only one mapped stored flag with exact history",()=>
{
    var source=First.Replace("data-unknown='retain'","data-unknown='retain' useNextTrans='true'");var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();
    Require(slide.UsesNextSlideTransition&&p.CanEditSlideNextTransitionUse(slide),"Direct true next-transition flag was not projected or editable");
    p.SetSlideUsesNextTransition(slide,false);var expected=source.Replace("useNextTrans='true'","useNextTrans='false'");Require(Text(p,One)==expected&&!p.Slides.Single().UsesNextSlideTransition,"Next-transition use changed surrounding source or left a stale model");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(!reopened.Slides.Single().UsesNextSlideTransition&&reopened.GetPackagePartBytes(One).SequenceEqual(Utf8(expected)),"Next-transition use did not save/reopen exactly");
    p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Next-transition use was not one exact Undo");p.SetSlideUsesNextTransition(p.Slides.Single(),true);Require(p.CanRedo&&!p.CanUndo,"Next-transition no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Next-transition Redo failed");
    foreach(var invalid in new[]{First,First.Replace("data-unknown='retain'","data-unknown='retain' useNextTrans='1'"),First.Replace("<sld","<sld xmlns:x='urn:future' x:useNextTrans='true'"),First.Replace("data-unknown='retain'","data-unknown='retain' useNextTrans='true' xmlns:x='urn:future' x:useNextTrans='true'")}){var guarded=Open(Plan((One,invalid)));var before=guarded.GetPackagePartBytes(One);Require(!guarded.CanEditSlideNextTransitionUse(guarded.Slides.Single()),"Unmapped next-transition flag remained editable");Reject(()=>guarded.SetSlideUsesNextTransition(guarded.Slides.Single(),false));Require(before.SequenceEqual(guarded.GetPackagePartBytes(One))&&!guarded.CanUndo,"Rejected next-transition edit changed source/history");}
    var foreign=Open(Plan((One,source)));Require(!p.CanEditSlideNextTransitionUse(foreign.Slides.Single()),"Foreign slide entered next-transition capability");Reject(()=>p.SetSlideUsesNextTransition(foreign.Slides.Single(),true));
});
Check("Slide transition evidence retains bounded exact source without assigning playback semantics",()=>
{
    var transition="<trans future='retain'><kind raw='x'/></trans>";var source=First.Replace("data-unknown='retain'","data-unknown='retain' zoomTransDur='1250'").Replace("<opaque",transition+"<opaque");var p=Open(Plan((One,source)));var before=p.GetPackagePartBytes(One);var slide=p.Slides.Single();
    Require(p.GetSlideTransitionEvidence(slide) is { SlidePartName:One, SlideId:"one", SlideName:"One", SceneName:"Scene", TransitionElementXml:"<trans future='retain'><kind raw='x'/></trans>", TransitionAttributeCount:1, TransitionChildCount:1, ZoomDurationSourceToken:"1250" },"Transition evidence lost exact source, owner or bounded counts");
    foreach(var invalid in new[]{First,First.Replace("<opaque","<trans/><trans/><opaque"),First.Replace("<sld","<sld xmlns:x='urn:future'").Replace("<opaque","<x:trans/><opaque"),First.Replace("data-unknown='retain'","data-unknown='retain' zoomTransDur='bad value'").Replace("<opaque","<trans/><opaque"),First.Replace("data-unknown='retain'","data-unknown='retain' zoomTransDur='1000' xmlns:x='urn:future' x:zoomTransDur='1000'").Replace("<opaque","<trans/><opaque")}){var guarded=Open(Plan((One,invalid)));Require(guarded.GetSlideTransitionEvidence(guarded.Slides.Single())==null,"Ambiguous or unsupported transition source was assigned evidence");}
    var noDuration=Open(Plan((One,First.Replace("<opaque","<trans/><opaque"))));Require(noDuration.GetSlideTransitionEvidence(noDuration.Slides.Single()) is { TransitionAttributeCount:0, TransitionChildCount:0, ZoomDurationSourceToken:null },"Empty transition evidence incorrectly required a duration token");
    var foreign=Open(Plan((One,source)));Require(p.GetSlideTransitionEvidence(foreign.Slides.Single())==null,"Foreign slide entered transition evidence");Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Transition evidence changed source/history");
});
Check("Slide advance mode changes only one mapped stored value with exact history",()=>
{
    var source=First.Replace("data-unknown='retain'","data-unknown='retain' advMode='user'");var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();
    Require(!slide.AdvancesAutomatically&&p.CanEditSlideAdvanceMode(slide),"Direct user advance mode was not projected or editable");
    p.SetSlideAdvancesAutomatically(slide,true);var expected=source.Replace("advMode='user'","advMode='auto'");Require(Text(p,One)==expected&&p.Slides.Single().AdvancesAutomatically,"Advance mode changed surrounding source or left a stale model");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.Slides.Single().AdvancesAutomatically&&reopened.GetPackagePartBytes(One).SequenceEqual(Utf8(expected)),"Advance mode did not save/reopen exactly");
    p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Advance mode was not one exact Undo");p.SetSlideAdvancesAutomatically(p.Slides.Single(),false);Require(p.CanRedo&&!p.CanUndo,"Advance-mode no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Advance-mode Redo failed");
    foreach(var invalid in new[]{First,First.Replace("data-unknown='retain'","data-unknown='retain' advMode='manual'"),First.Replace("<sld","<sld xmlns:x='urn:future' x:advMode='user'"),First.Replace("data-unknown='retain'","data-unknown='retain' advMode='user' xmlns:x='urn:future' x:advMode='user'")}){var guarded=Open(Plan((One,invalid)));var before=guarded.GetPackagePartBytes(One);Require(!guarded.CanEditSlideAdvanceMode(guarded.Slides.Single()),"Unmapped advance mode remained editable");Reject(()=>guarded.SetSlideAdvancesAutomatically(guarded.Slides.Single(),true));Require(before.SequenceEqual(guarded.GetPackagePartBytes(One))&&!guarded.CanUndo,"Rejected advance-mode edit changed source/history");}
    var foreign=Open(Plan((One,source)));Require(!p.CanEditSlideAdvanceMode(foreign.Slides.Single()),"Foreign slide entered advance-mode capability");Reject(()=>p.SetSlideAdvancesAutomatically(foreign.Slides.Single(),false));
});
Check("Slide revisit evidence retains one exact token without assigning semantics",()=>
{
    var source=First.Replace("data-unknown='retain'","data-unknown='retain' resetMode='auto'");var p=Open(Plan((One,source)));var before=p.GetPackagePartBytes(One);var slide=p.Slides.Single();
    Require(p.GetSlideRevisitModeEvidence(slide) is { SlidePartName:One, SlideId:"one", SlideName:"One", SceneName:"Scene", SourceToken:"auto" },"Exact revisit token evidence lost owner, scene or source value");
    foreach(var invalid in new[]{First,First.Replace("data-unknown='retain'","data-unknown='retain' resetMode=''"),First.Replace("data-unknown='retain'","data-unknown='retain' resetMode='future value'"),First.Replace("<sld","<sld xmlns:x='urn:future' x:resetMode='auto'"),First.Replace("data-unknown='retain'","data-unknown='retain' resetMode='auto' xmlns:x='urn:future' x:resetMode='auto'")}){var guarded=Open(Plan((One,invalid)));Require(guarded.GetSlideRevisitModeEvidence(guarded.Slides.Single())==null,"Unsupported revisit source was assigned evidence");}
    var foreign=Open(Plan((One,source)));Require(p.GetSlideRevisitModeEvidence(foreign.Slides.Single())==null,"Foreign slide entered revisit evidence");Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Revisit evidence changed source/history");
});
Check("Layer revisit and seek evidence retain exact tokens without assigning behavior",()=>
{
    const string id="66666666-6666-4666-8666-666666666661";string Layer(string attributes) => $"<sldLayerLst><sldLayer g='{id}' name='Evidence layer' {attributes}><shapeLst/></sldLayer></sldLayerLst>";var source=First.Replace("<opaque",Layer("resetMode='auto' seek='auto'")+"<opaque");var p=Open(Plan((One,source)));var before=p.GetPackagePartBytes(One);var slide=p.Slides.Single();var layer=slide.Layers.Single();
    Require(p.GetLayerRevisitSeekEvidence(slide,layer.Id) is { SlidePartName:One, SlideId:"one", LayerId:id, LayerName:"Evidence layer", ResetModeSourceToken:"auto", SeekSourceToken:"auto" },"Exact layer reset/seek evidence lost owner or tokens");
    foreach(var attributes in new[]{"seek='auto'","resetMode='auto'","resetMode='future value' seek='auto'","resetMode='auto' seek=''","xmlns:x='urn:future' x:resetMode='auto' seek='auto'","xmlns:x='urn:future' resetMode='auto' x:resetMode='auto' seek='auto'","xmlns:x='urn:future' resetMode='auto' seek='auto' x:seek='auto'"}){var guarded=Open(Plan((One,First.Replace("<opaque",Layer(attributes)+"<opaque"))));var guardedSlide=guarded.Slides.Single();Require(guarded.GetLayerRevisitSeekEvidence(guardedSlide,guardedSlide.Layers.Single().Id)==null,"Unsupported layer reset/seek source was assigned evidence");}
    var foreign=Open(Plan((One,source)));Require(p.GetLayerRevisitSeekEvidence(foreign.Slides.Single(),foreign.Slides.Single().Layers.Single().Id)==null,"Foreign layer entered revisit/seek evidence");Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Layer revisit/seek evidence changed source/history");
});
Check("Layer transition evidence retains bounded exact direct source without assigning behavior",()=>
{
    const string id="66666666-6666-4666-8666-666666666661";string Layer(string transition) => $"<sldLayerLst><sldLayer g='{id}' name='Evidence layer'><shapeLst/>{transition}</sldLayer></sldLayerLst>";var exact="<trans future='retain'><kind raw='x'/></trans>";var source=First.Replace("<opaque",Layer(exact)+"<opaque");var p=Open(Plan((One,source)));var before=p.GetPackagePartBytes(One);var slide=p.Slides.Single();var layer=slide.Layers.Single();
    Require(p.GetLayerTransitionEvidence(slide,layer.Id) is { SlidePartName:One, SlideId:"one", LayerId:id, LayerName:"Evidence layer", TransitionElementXml:"<trans future='retain'><kind raw='x'/></trans>", TransitionAttributeCount:1, TransitionChildCount:1 },"Layer transition evidence lost exact source, owner or counts");
    foreach(var transition in new[]{"","<trans/><trans/>","<x:trans xmlns:x='urn:future'/>","<trans>"+new string('x',65537)+"</trans>"}){var guarded=Open(Plan((One,First.Replace("<opaque",Layer(transition)+"<opaque"))));var guardedSlide=guarded.Slides.Single();Require(guarded.GetLayerTransitionEvidence(guardedSlide,guardedSlide.Layers.Single().Id)==null,"Unsupported layer transition source was assigned evidence");}
    var foreign=Open(Plan((One,source)));Require(p.GetLayerTransitionEvidence(foreign.Slides.Single(),foreign.Slides.Single().Layers.Single().Id)==null,"Foreign layer entered transition evidence");Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Layer transition evidence changed source/history");
});
Check("Layer timeline duration changes one exact value without truncating mapped objects",()=>
{
    const string id="66666666-6666-4666-8666-666666666661";string Layer(string minimum) => $"<sldLayerLst><sldLayer g='{id}' name='Timed layer' role='' presentAs='Layer' stop='true' hideEnd='false' pause='false' modal='false' hideAllInheritable='false'><tmProps min='{minimum}' hideAll='false'/><shapeLst><roundRect g='77777777-7777-4777-8777-777777777771' name='Timed object'><loc l='10' t='10' r='110' b='60'/><tmCtxLst><tmCtx start='4000' dur='2000'/></tmCtxLst></roundRect></shapeLst></sldLayer></sldLayerLst>";var source=First.Replace("<opaque",Layer("7000")+"<opaque");var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();var layer=slide.Layers.Single();
    Require(p.CanEditLayerTimelineDuration(slide,layer.Id)&&p.GetLayerTimelineDuration(slide,layer.Id)==7000,"Canonical layer duration was not projected or editable");p.SetLayerTimelineDuration(slide,layer.Id,8000);var expected=source.Replace("min='7000'","min='8000'");Require(Text(p,One)==expected&&p.Slides.Single().Layers.Single().MinimumTimelineMilliseconds==8000,"Layer duration changed surrounding source or left a stale model");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.GetLayerTimelineDuration(reopened.Slides.Single(),id)==8000&&reopened.GetPackagePartBytes(One).SequenceEqual(Utf8(expected)),"Layer duration did not save/reopen exactly");p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Layer duration was not one exact Undo");p.SetLayerTimelineDuration(p.Slides.Single(),id,7000);Require(p.CanRedo&&!p.CanUndo,"Layer duration no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Layer duration Redo failed");
    Reject(()=>p.SetLayerTimelineDuration(p.Slides.Single(),id,5999));Require(Text(p,One)==expected,"Rejected short layer duration changed source");
    foreach(var invalid in new[]{Layer("07000"),Layer("0"),Layer("7000.0"),Layer("7000").Replace(" min='7000'"," xmlns:x='urn:future' x:min='7000'"),Layer("7000").Replace(" min='7000'"," min='7000' xmlns:x='urn:future' x:min='7000'")}){var guarded=Open(Plan((One,First.Replace("<opaque",invalid+"<opaque"))));var guardedSlide=guarded.Slides.Single();var guardedLayer=guardedSlide.Layers.Single();var before=guarded.GetPackagePartBytes(One);Require(!guarded.CanEditLayerTimelineDuration(guardedSlide,guardedLayer.Id),"Unsupported layer duration remained editable");Reject(()=>guarded.SetLayerTimelineDuration(guardedSlide,guardedLayer.Id,8000));Require(before.SequenceEqual(guarded.GetPackagePartBytes(One))&&!guarded.CanUndo,"Rejected layer duration changed source/history");}
    var foreign=Open(Plan((One,source)));Require(!p.CanEditLayerTimelineDuration(foreign.Slides.Single(),id),"Foreign layer entered duration capability");Reject(()=>p.SetLayerTimelineDuration(foreign.Slides.Single(),id,8000));
});
Check("Caption resource inventory retains exact package and inbound relationship evidence without assigning media ownership",()=>
{
    const string vttPart="story/media/narration.vtt",orphanPart="story/media/orphan.srt",slideRels="story/slides/_rels/one.xml.rels";
    byte[] vttBytes=Utf8("WEBVTT\n\n00:00.000 --> 00:01.000\nHello\n"),orphanBytes=Utf8("1\n00:00:00,000 --> 00:00:01,000\nUnowned\n");
    var vttSha=Convert.ToHexString(SHA256.HashData(vttBytes));var orphanSha=Convert.ToHexString(SHA256.HashData(orphanBytes));
    var rels="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rCaption' Target='../media/narration.vtt' Type='urn:storycanvas:test:caption' TargetMode='Internal'/></Relationships>";
    var captionTypes=ContentTypes.Replace("</Types>","<Default Extension='vtt' ContentType='text/vtt'/><Override PartName='/story/media/orphan.srt' ContentType='application/x-subrip'/></Types>");
    var parts=Plan((slideRels,rels),(Types,captionTypes));parts[vttPart]=vttBytes;parts[orphanPart]=orphanBytes;
    var p=Open(parts);var beforeSlide=p.GetPackagePartBytes(One);var beforeRels=p.GetPackagePartBytes(slideRels);var beforeVtt=p.GetPackagePartBytes(vttPart);var beforeOrphan=p.GetPackagePartBytes(orphanPart);
    Require(p.GetCaptionResourceInventory() is [
        { PartName:vttPart, FileName:"narration.vtt", FormatExtension:".vtt", ContentTypeSourceKind:"Default", ContentTypeSourceKey:"vtt", ContentTypeSourceValue:"text/vtt", Size:38, Sha256:var actualVtt, InboundRelationships:[{ SourcePartName:One, RelationshipPartName:slideRels, RelationshipId:"rCaption", RelationshipType:"urn:storycanvas:test:caption", TargetSourceValue:"../media/narration.vtt", TargetModeSourceValue:"Internal", ResolvedTargetPartName:vttPart }] },
        { PartName:orphanPart, FileName:"orphan.srt", FormatExtension:".srt", ContentTypeSourceKind:"Override", ContentTypeSourceKey:"/story/media/orphan.srt", ContentTypeSourceValue:"application/x-subrip", Size:40, Sha256:var actualOrphan, InboundRelationships:[] }
    ]&&actualVtt==vttSha&&actualOrphan==orphanSha,"Caption inventory lost exact bytes, format, resource identity, orphan status or direct relationship evidence");
    var external=Plan((slideRels,rels.Replace("TargetMode='Internal'","TargetMode='External'")));external[vttPart]=vttBytes;
    Require(Open(external).GetCaptionResourceInventory().Single().InboundRelationships.Count==0,"External caption relationship entered internal package evidence");
    var duplicate=Plan((slideRels,rels.Replace("</Relationships>","<Relationship Id='rCaption' Target='../media/narration.vtt' Type='duplicate'/></Relationships>")));duplicate[vttPart]=vttBytes;
    Require(Open(duplicate).GetCaptionResourceInventory().Single().InboundRelationships.Count==0,"Ambiguous relationship IDs entered caption evidence");
    var unsupported=Plan();unsupported["story/media/captions.txt"]=Utf8("not admitted");
    Require(Open(unsupported).GetCaptionResourceInventory().Count==0,"Unclosed caption extension entered package evidence");
    Require(beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&beforeRels.SequenceEqual(p.GetPackagePartBytes(slideRels))&&beforeVtt.SequenceEqual(p.GetPackagePartBytes(vttPart))&&beforeOrphan.SequenceEqual(p.GetPackagePartBytes(orphanPart))&&!p.IsDirty&&!p.CanUndo,"Caption resource inventory changed package bytes or history");
});
Check("WebVTT cue inventory retains bounded ordered timing and payload evidence without assigning media ownership",()=>
{
    const string vttPart="story/media/captions.vtt";
    var source="WEBVTT StoryCanvas\r\n\r\nintro\r\n00:00.000 --> 00:01.500 line:90%\r\nHello <b>world</b>\r\n\r\n00:01.500 --> 00:03.000\r\nSecond line\r\ncontinued\r\n";
    var body=Utf8(source);var bytes=new byte[body.Length+3];bytes[0]=0xEF;bytes[1]=0xBB;bytes[2]=0xBF;body.CopyTo(bytes,3);
    var parts=Plan();parts[vttPart]=bytes;var p=Open(parts);var before=p.GetPackagePartBytes(vttPart);var sha=Convert.ToHexString(SHA256.HashData(bytes));
    Require(p.GetWebVttCueInventory() is [{ PartName:vttPart, Size:var size, Sha256:var actualSha, HasUtf8Bom:true, HeaderSourceValue:" StoryCanvas", Cues:[
        { SourceOrder:0, IdentifierSourceValue:"intro", StartMilliseconds:0, EndMilliseconds:1500, SettingsSourceValue:" line:90%", PayloadText:"Hello <b>world</b>" },
        { SourceOrder:1, IdentifierSourceValue:"", StartMilliseconds:1500, EndMilliseconds:3000, SettingsSourceValue:"", PayloadText:"Second line\ncontinued" }
    ] }]&&size==bytes.LongLength&&actualSha==sha,"WebVTT inventory lost exact resource, BOM/header, identifier, timing, settings, payload or source order evidence");
    Dictionary<string,byte[]> Vtt(string text){var value=Plan();value[vttPart]=Utf8(text);return value;}
    Require(Open(Vtt("WEBVTT\n\n00:02.000 --> 00:03.000\nLater\n\n00:01.000 --> 00:02.000\nEarlier\n")).GetWebVttCueInventory().Count==0,"Nonmonotonic WebVTT cue starts entered inventory");
    Require(Open(Vtt("WEBVTT\n\nsame\n00:00.000 --> 00:01.000\nOne\n\nsame\n00:01.000 --> 00:02.000\nTwo\n")).GetWebVttCueInventory().Count==0,"Duplicate WebVTT identifiers entered inventory");
    Require(Open(Vtt("WEBVTT\n\n00:00.000 --> 00:00.000\nZero\n")).GetWebVttCueInventory().Count==0,"Nonpositive WebVTT cue interval entered inventory");
    Require(Open(Vtt("WEBVTT\r\r00:00.000 --> 00:01.000\rBare CR\r")).GetWebVttCueInventory().Count==0,"Bare-CR WebVTT entered inventory");
    var nativeBody=Utf8("WEBVTT\r\nKind: captions\r\nSource: Articulate Closed Captions Editor\r\nSource Version: 6.79.30834.0\r\n\r\n00:00:00.192 --> 00:00:04.586\r\nNative cue\r\n");var native=new byte[nativeBody.Length+3];native[0]=0xEF;native[1]=0xBB;native[2]=0xBF;nativeBody.CopyTo(native,3);var nativeParts=Plan();nativeParts[vttPart]=native;
    Require(Open(nativeParts).GetWebVttCueInventory() is [{ HasUtf8Bom:true, HeaderSourceValue:"", HeaderLineSourceValues:["Kind: captions","Source: Articulate Closed Captions Editor","Source Version: 6.79.30834.0"], Cues:[{ SourceOrder:0, StartMilliseconds:192, EndMilliseconds:4586, PayloadText:"Native cue" }] }],"Native Storyline WebVTT header lines rejected the track or were not retained exactly");
    Require(Open(Vtt("WEBVTT\nKind: captions\n00:00.000 --> 00:01.000\nNo blank line\n")).GetWebVttCueInventory().Count==0,"WebVTT timing inside the header block entered inventory");
    Require(Open(Vtt("WEBVTT\n\n00:00.000 --> 00:01.000\nPayload --> marker\n")).GetWebVttCueInventory().Count==0,"WebVTT payload arrow entered the closed subset");
    var invalidUtf8=Utf8("WEBVTT\n\n00:00.000 --> 00:01.000\nText\n");invalidUtf8[^2]=0xFF;var invalidParts=Plan();invalidParts[vttPart]=invalidUtf8;Require(Open(invalidParts).GetWebVttCueInventory().Count==0,"Invalid UTF-8 WebVTT entered inventory");
    var srt=Plan();srt["story/media/captions.srt"]=Utf8("1\n00:00:00,000 --> 00:00:01,000\nNot WebVTT\n");Require(Open(srt).GetWebVttCueInventory().Count==0,"Non-VTT resource entered WebVTT inventory");
    Require(before.SequenceEqual(p.GetPackagePartBytes(vttPart))&&!p.IsDirty&&!p.CanUndo,"WebVTT inventory changed resource bytes or package history");
});
Check("SRT cue inventory retains bounded contiguous sequence, timing and payload evidence without assigning media ownership",()=>
{
    const string srtPart="story/media/captions.srt";
    var source="1\r\n00:00:00,000 --> 00:00:01,500\r\nHello <i>world</i>\r\n\r\n2\r\n00:00:01,000 --> 00:00:03,000\r\nSecond line\r\ncontinued\r\n";
    var body=Utf8(source);var bytes=new byte[body.Length+3];bytes[0]=0xEF;bytes[1]=0xBB;bytes[2]=0xBF;body.CopyTo(bytes,3);
    var parts=Plan();parts[srtPart]=bytes;var p=Open(parts);var before=p.GetPackagePartBytes(srtPart);var sha=Convert.ToHexString(SHA256.HashData(bytes));
    Require(p.GetSrtCueInventory() is [{ PartName:srtPart, Size:var size, Sha256:var actualSha, HasUtf8Bom:true, Cues:[
        { SourceOrder:0, SequenceSourceValue:1, StartMilliseconds:0, EndMilliseconds:1500, PayloadText:"Hello <i>world</i>" },
        { SourceOrder:1, SequenceSourceValue:2, StartMilliseconds:1000, EndMilliseconds:3000, PayloadText:"Second line\ncontinued" }
    ] }]&&size==bytes.LongLength&&actualSha==sha,"SRT inventory lost exact resource, BOM, sequence, overlapping timing, payload or source-order evidence");
    Dictionary<string,byte[]> Srt(string text){var value=Plan();value[srtPart]=Utf8(text);return value;}
    Require(Open(Srt("1\n00:00:00,000 --> 00:00:01,000\nOne\n\n3\n00:00:01,000 --> 00:00:02,000\nThree\n")).GetSrtCueInventory().Count==0,"Noncontiguous SRT sequence entered inventory");
    Require(Open(Srt("1\n00:00:02,000 --> 00:00:03,000\nLater\n\n2\n00:00:01,000 --> 00:00:02,000\nEarlier\n")).GetSrtCueInventory().Count==0,"Nonmonotonic SRT cue starts entered inventory");
    Require(Open(Srt("1\n00:00:00,000 --> 00:00:00,000\nZero\n")).GetSrtCueInventory().Count==0,"Nonpositive SRT cue interval entered inventory");
    Require(Open(Srt("1\n00:00:00.000 --> 00:00:01.000\nDot timestamp\n")).GetSrtCueInventory().Count==0,"Non-comma SRT timestamp entered the closed subset");
    Require(Open(Srt("1\r00:00:00,000 --> 00:00:01,000\rBare CR\r")).GetSrtCueInventory().Count==0,"Bare-CR SRT entered inventory");
    Require(Open(Srt("1\n00:00:00,000 --> 00:00:01,000\nPayload --> marker\n")).GetSrtCueInventory().Count==0,"SRT payload arrow entered the closed subset");
    Require(Open(Srt("01\n00:00:00,000 --> 00:00:01,000\nLeading zero\n")).GetSrtCueInventory().Count==0,"Noncanonical SRT sequence entered inventory");
    var invalidUtf8=Utf8("1\n00:00:00,000 --> 00:00:01,000\nText\n");invalidUtf8[^2]=0xFF;var invalidParts=Plan();invalidParts[srtPart]=invalidUtf8;Require(Open(invalidParts).GetSrtCueInventory().Count==0,"Invalid UTF-8 SRT entered inventory");
    var vtt=Plan();vtt["story/media/captions.vtt"]=Utf8("WEBVTT\n\n00:00.000 --> 00:01.000\nNot SRT\n");Require(Open(vtt).GetSrtCueInventory().Count==0,"Non-SRT resource entered SRT inventory");
    Require(before.SequenceEqual(p.GetPackagePartBytes(srtPart))&&!p.IsDirty&&!p.CanUndo,"SRT inventory changed resource bytes or package history");
});
Check("SBV cue inventory retains bounded timing and payload evidence without assigning media ownership",()=>
{
    const string sbvPart="story/media/captions.sbv";
    var source="0:00:00.0,0:00:01.500\r\nHello <b>world</b>\r\n\r\n0:00:01.0,0:00:03.00\r\nSecond line\r\ncontinued\r\n";
    var body=Utf8(source);var bytes=new byte[body.Length+3];bytes[0]=0xEF;bytes[1]=0xBB;bytes[2]=0xBF;body.CopyTo(bytes,3);
    var parts=Plan();parts[sbvPart]=bytes;var p=Open(parts);var before=p.GetPackagePartBytes(sbvPart);var sha=Convert.ToHexString(SHA256.HashData(bytes));
    Require(p.GetSbvCueInventory() is [{ PartName:sbvPart, Size:var size, Sha256:var actualSha, HasUtf8Bom:true, Cues:[
        { SourceOrder:0, StartMilliseconds:0, EndMilliseconds:1500, PayloadText:"Hello <b>world</b>" },
        { SourceOrder:1, StartMilliseconds:1000, EndMilliseconds:3000, PayloadText:"Second line\ncontinued" }
    ] }]&&size==bytes.LongLength&&actualSha==sha,"SBV inventory lost exact resource, BOM, scaled fractional timing, overlapping interval, payload or source-order evidence");
    Dictionary<string,byte[]> Sbv(string text){var value=Plan();value[sbvPart]=Utf8(text);return value;}
    Require(Open(Sbv("0:00:02.0,0:00:03.0\nLater\n\n0:00:01.0,0:00:02.0\nEarlier\n")).GetSbvCueInventory().Count==0,"Nonmonotonic SBV cue starts entered inventory");
    Require(Open(Sbv("0:00:00.0,0:00:00.0\nZero\n")).GetSbvCueInventory().Count==0,"Nonpositive SBV cue interval entered inventory");
    Require(Open(Sbv("0:00:00.0, 0:00:01.0\nSpace\n")).GetSbvCueInventory().Count==0,"Spaced SBV timing entered the closed subset");
    Require(Open(Sbv("00:00:00.0,0:00:01.0\nLeading hour zero\n")).GetSbvCueInventory().Count==0,"Noncanonical SBV hour entered inventory");
    Require(Open(Sbv("0:00:00.0000,0:00:01.0000\nLong fraction\n")).GetSbvCueInventory().Count==0,"Overprecision SBV timing entered inventory");
    Require(Open(Sbv("0:00:00.0,0:00:01.0\rBare CR\r")).GetSbvCueInventory().Count==0,"Bare-CR SBV entered inventory");
    var invalidUtf8=Utf8("0:00:00.0,0:00:01.0\nText\n");invalidUtf8[^2]=0xFF;var invalidParts=Plan();invalidParts[sbvPart]=invalidUtf8;Require(Open(invalidParts).GetSbvCueInventory().Count==0,"Invalid UTF-8 SBV entered inventory");
    var srt=Plan();srt["story/media/captions.srt"]=Utf8("1\n00:00:00,000 --> 00:00:01,000\nNot SBV\n");Require(Open(srt).GetSbvCueInventory().Count==0,"Non-SBV resource entered SBV inventory");
    Require(before.SequenceEqual(p.GetPackagePartBytes(sbvPart))&&!p.IsDirty&&!p.CanUndo,"SBV inventory changed resource bytes or package history");
});
Check("Caption transcript keeps multiline payload inert and formats beyond midnight", () =>
{
    var track = new StoryCaptionCueTrackInventory("story/media/captions.vtt", ".vtt", 0, "", false, "", [
        new StoryCaptionCueTrackCue(1, 90000001, 90001020, "First\n<b>Second</b>", "", null, ""),
        new StoryCaptionCueTrackCue(2, 90002000, 90003000, "Third", "", null, "")
    ]);
    Require(track.FormatTranscript() == "25:00:00.001 → 25:00:01.020\r\nFirst\r\n<b>Second</b>\r\n\r\n25:00:02.000 → 25:00:03.000\r\nThird",
        "Transcript lost source text, cue boundaries or elapsed hours");
    Require((track with { Cues = [] }).FormatTranscript() == "", "Empty track produced transcript content");
});
Check("Caption cue-track projection retains exact format-specific evidence without assigning media ownership",()=>
{
    const string srtPart="story/media/a.srt",vttPart="story/media/b.vtt",sbvPart="story/media/c.sbv",subPart="story/media/d.sub";
    var srt=Utf8("1\n00:00:00,500 --> 00:00:01,500\nSRT text\n");
    var vtt=Utf8("WEBVTT Track\n\nid\n00:00.000 --> 00:01.000 align:start\nVTT <b>text</b>\n");
    var sbv=Utf8("0:00:01.0,0:00:02.5\nSBV text\n");
    var sub=Utf8("{0}{25}Frame-based SUB remains unparsed");
    var parts=Plan();parts[srtPart]=srt;parts[vttPart]=vtt;parts[sbvPart]=sbv;parts[subPart]=sub;
    var p=Open(parts);var beforeSrt=p.GetPackagePartBytes(srtPart);var beforeVtt=p.GetPackagePartBytes(vttPart);var beforeSbv=p.GetPackagePartBytes(sbvPart);var beforeSub=p.GetPackagePartBytes(subPart);
    var srtSha=Convert.ToHexString(SHA256.HashData(srt));var vttSha=Convert.ToHexString(SHA256.HashData(vtt));var sbvSha=Convert.ToHexString(SHA256.HashData(sbv));
    Require(p.GetCaptionCueTrackInventory() is [
        { PartName:srtPart, FormatExtension:".srt", Size:var srtSize, Sha256:var actualSrtSha, HasUtf8Bom:false, HeaderSourceValue:"", Cues:[{ SourceOrder:0, StartMilliseconds:500, EndMilliseconds:1500, PayloadText:"SRT text", IdentifierSourceValue:"", SequenceSourceValue:1, SettingsSourceValue:"" }] },
        { PartName:vttPart, FormatExtension:".vtt", Size:var vttSize, Sha256:var actualVttSha, HasUtf8Bom:false, HeaderSourceValue:" Track", Cues:[{ SourceOrder:0, StartMilliseconds:0, EndMilliseconds:1000, PayloadText:"VTT <b>text</b>", IdentifierSourceValue:"id", SequenceSourceValue:null, SettingsSourceValue:" align:start" }] },
        { PartName:sbvPart, FormatExtension:".sbv", Size:var sbvSize, Sha256:var actualSbvSha, HasUtf8Bom:false, HeaderSourceValue:"", Cues:[{ SourceOrder:0, StartMilliseconds:1000, EndMilliseconds:2500, PayloadText:"SBV text", IdentifierSourceValue:"", SequenceSourceValue:null, SettingsSourceValue:"" }] }
    ]&&srtSize==srt.LongLength&&vttSize==vtt.LongLength&&sbvSize==sbv.LongLength&&actualSrtSha==srtSha&&actualVttSha==vttSha&&actualSbvSha==sbvSha,"Caption cue-track projection lost exact resource, format, BOM, source metadata, timing, payload or order evidence");
    var invalid=Plan();invalid["story/media/invalid.srt"]=Utf8("not an admitted cue block");invalid[subPart]=sub;
    Require(Open(invalid).GetCaptionCueTrackInventory().Count==0,"Invalid or frame-based caption resource entered the closed cue-track projection");
    Require(beforeSrt.SequenceEqual(p.GetPackagePartBytes(srtPart))&&beforeVtt.SequenceEqual(p.GetPackagePartBytes(vttPart))&&beforeSbv.SequenceEqual(p.GetPackagePartBytes(sbvPart))&&beforeSub.SequenceEqual(p.GetPackagePartBytes(subPart))&&!p.IsDirty&&!p.CanUndo,"Caption cue-track projection changed resource bytes or package history");
});
Check("Caption owner projection resolves native sound ccG through story media, MD5 and bytes, slide relationship and theme copy, and reports each unresolved reason without guessing",()=>
{
    const string G="4d575ed0-a74e-492c-9736-0410cc4d776d",Member="story/media/R6HVM9O0iLVQ.vtt",Copy="story/media/R7other.vtt",ThemePart="story/theme/theme.xml",SlideRels="story/slides/_rels/one.xml.rels";
    var vtt=Utf8("WEBVTT\n\n00:00.000 --> 00:01.000\nNarration\n");var md5=Convert.ToHexString(MD5.HashData(vtt)).ToLowerInvariant();var n=vtt.Length;
    string Media(string g=G,string type="Vtt",string bytes="",string sum="",string display="Slide 1.vtt")=>$"<media g='{g}' type='{type}' displayName='{display}' bytes='{(bytes.Length>0?bytes:n.ToString())}' useCnt='0'><md5Checksum><stream>{(sum.Length>0?sum:md5)}</stream><source>{(sum.Length>0?sum:md5)}</source></md5Checksum></media>";
    string Slide(string cc)=>"<sld g='one' name='One'><shapeLst><sound g='b1ba4a47-d153-4dbc-8278-45340d0061cc' assetG='0b080d54-70bc-40fa-9f45-796a7daad741' name='Narration'><loc l='0' t='0' r='10' b='10'/><sndProps vol='100'"+cc+"/></sound><sound g='c2' name='Uncaptioned'><loc l='0' t='0' r='10' b='10'/><sndProps vol='100'/></sound></shapeLst></sld>";
    const string Rel="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='Rf979c05afd144657' Type='media' Target='../media/R6HVM9O0iLVQ.vtt'/></Relationships>";
    Dictionary<string,byte[]> Native(string? storyMedia=null,string? themeMedia=null,string cc=" ccG='"+G+"'",bool rels=true,bool copy=false){
        var parts=Plan((StoryName,Story.Replace("</story>","<mediaLst>"+(storyMedia??Media())+"</mediaLst></story>")),(One,Slide(cc)),(ThemePart,"<theme><mediaLst>"+(themeMedia??Media())+"</mediaLst></theme>"));
        if(rels)parts[SlideRels]=Utf8(Rel);parts[Member]=vtt;if(copy)parts[Copy]=vtt.ToArray();return parts;}
    var p=Open(Native());var before=new[]{StoryName,One,ThemePart,SlideRels,Member}.Select(name=>p.GetPackagePartBytes(name)).ToArray();
    Require(p.GetCaptionOwnerProjection() is [{ SlidePartName:One, OwnerElementName:"sound", OwnerObjectId:"b1ba4a47-d153-4dbc-8278-45340d0061cc", CaptionMediaId:G, UnresolvedReason:StoryCaptionOwnerUnresolvedReason.None, IsResolved:true, CaptionPartName:Member, MediaDisplayNameSourceValue:"Slide 1.vtt", DeclaredBytes:var declared, DeclaredMd5:var declaredMd5, SlideRelationshipId:"Rf979c05afd144657" }]&&declared==n&&declaredMd5==md5,"Native caption owner chain did not resolve to the exact member, relationship and declared evidence");
    void Unresolved(Dictionary<string,byte[]> parts,StoryCaptionOwnerUnresolvedReason reason){var owner=Open(parts).GetCaptionOwnerProjection();Require(owner is [{ IsResolved:false, CaptionPartName:"", SlideRelationshipId:"" }]&&owner[0].UnresolvedReason==reason,"Expected unresolved "+reason+" but got "+string.Join(",",owner.Select(item=>item.UnresolvedReason+":"+item.CaptionPartName)));}
    Unresolved(Native(cc:" ccG=''"),StoryCaptionOwnerUnresolvedReason.MissingCaptionId);
    Unresolved(Native(cc:" ccG='not-a-guid'"),StoryCaptionOwnerUnresolvedReason.MissingCaptionId);
    Unresolved(Native(storyMedia:Media(g:"11111111-1111-4111-8111-111111111111"),themeMedia:""),StoryCaptionOwnerUnresolvedReason.NoMediaEntry);
    Unresolved(Native(storyMedia:Media()+Media()),StoryCaptionOwnerUnresolvedReason.AmbiguousMediaEntry);
    Unresolved(Native(storyMedia:Media(type:"Mp3"),themeMedia:Media(type:"Mp3")),StoryCaptionOwnerUnresolvedReason.NotCaptionMedia);
    Unresolved(Native(storyMedia:Media(bytes:"0"+n),themeMedia:Media(bytes:"0"+n)),StoryCaptionOwnerUnresolvedReason.InvalidChecksumOrSize);
    Unresolved(Native(storyMedia:Media(sum:"xyz"),themeMedia:Media(sum:"xyz")),StoryCaptionOwnerUnresolvedReason.InvalidChecksumOrSize);
    var other=new string('0',32);Unresolved(Native(storyMedia:Media(sum:other),themeMedia:Media(sum:other)),StoryCaptionOwnerUnresolvedReason.NoContentMatch);
    Unresolved(Native(copy:true),StoryCaptionOwnerUnresolvedReason.AmbiguousContentMatch);
    Unresolved(Native(storyMedia:Media(bytes:(n+1).ToString()),themeMedia:Media(bytes:(n+1).ToString())),StoryCaptionOwnerUnresolvedReason.SizeMismatch);
    Unresolved(Native(rels:false),StoryCaptionOwnerUnresolvedReason.MissingSlideRelationship);
    Unresolved(Native(themeMedia:Media(display:"Renamed.vtt")),StoryCaptionOwnerUnresolvedReason.MediaListMismatch);
    Unresolved(Native(themeMedia:Media()+Media()),StoryCaptionOwnerUnresolvedReason.MediaListMismatch);
    Require(Open(Native(themeMedia:"")).GetCaptionOwnerProjection() is [{ IsResolved:true }],"An absent theme copy was treated as a disagreement");
    Require(Open(Native(cc:"")).GetCaptionOwnerProjection().Count==0&&Open().GetCaptionOwnerProjection().Count==0,"A sound without ccG or a package without sounds entered the owner projection");
    Require(new[]{StoryName,One,ThemePart,SlideRels,Member}.Select(name=>p.GetPackagePartBytes(name)).Zip(before).All(pair=>pair.First.SequenceEqual(pair.Second))&&!p.IsDirty&&!p.CanUndo,"Caption owner projection changed package bytes or history");
});
Check("Accessibility inventory retains exact inclusion flags without inventing alt text or focus order",()=>
{
    const string included="11111111-1111-4111-8111-111111111119",excluded="22222222-2222-4222-8222-222222222229",unspecified="33333333-3333-4333-8333-333333333339",layerObject="44444444-4444-4444-8444-444444444449",layerId="55555555-5555-4555-8555-555555555559";
    var source=$"<sld g='one' name='One'><shapeLst><textBox g='{included}' name='Instructions' acc='true' zOrder='0'><loc l='0' t='0' r='200' b='40'/><text>Read this</text><plain>Read this</plain></textBox><rect g='{excluded}' name='Divider' acc='false' zOrder='1'><loc l='0' t='50' r='200' b='52'/></rect><oval g='{unspecified}' name='Status symbol' zOrder='2'><loc l='0' t='70' r='80' b='150'/><text>Ready</text><plain>Ready</plain></oval></shapeLst><sldLayerLst><sldLayer g='{layerId}' name='Details'><shapeLst><textBox g='{layerObject}' name='' acc='true' zOrder='0'><loc l='10' t='10' r='210' b='50'/><text>Layer text</text><plain>Layer text</plain></textBox></shapeLst></sldLayer></sldLayerLst></sld>";
    var p=Open(Plan((One,source)));var before=p.GetPackagePartBytes(One);var inventory=p.GetAccessibilityInventory();
    Require(inventory is [
        { ObjectId:included, ObjectName:"Instructions", ObjectKind:"textBox", SourceOrder:0, AccessibilitySourceValue:"true", Inclusion:StoryAccessibilityInclusion.Included, HasMappedText:true, MappedText:"Read this", HasMappedImage:false, MappedImagePartName:null },
        { ObjectId:excluded, ObjectName:"Divider", ObjectKind:"rect", SourceOrder:1, AccessibilitySourceValue:"false", Inclusion:StoryAccessibilityInclusion.Excluded, HasMappedText:false },
        { ObjectId:unspecified, ObjectName:"Status symbol", ObjectKind:"oval", SourceOrder:2, AccessibilitySourceValue:"", Inclusion:StoryAccessibilityInclusion.Unspecified, HasMappedText:true, MappedText:"Ready" },
        { LayerId:layerId, LayerName:"Details", ObjectId:layerObject, ObjectName:"", SourceOrder:0, Inclusion:StoryAccessibilityInclusion.Included, MappedText:"Layer text" }
    ],"Accessibility inventory inferred or lost exact inclusion, source-name, text, scope or source-order evidence");
    Require(Open(Plan((One,source.Replace("acc='true' zOrder='0'","acc='inherit' zOrder='0'")))).GetAccessibilityInventory().All(item=>item.ObjectId!=included),"Unknown accessibility token entered the closed inventory");
    Require(Open(Plan((One,source.Replace("name='Instructions' acc='true'","name='Instructions' parentG='66666666-6666-4666-8666-666666666669' acc='true'")))).GetAccessibilityInventory().All(item=>item.ObjectId!=included),"Grouped object entered direct accessibility inventory");
    var duplicate=source.Replace($"g='{layerObject}' name=''",$"g='{included}' name='Duplicate'");
    Require(Open(Plan((One,duplicate))).GetAccessibilityInventory().All(item=>item.ObjectId!=included),"Cross-scope duplicate object identity entered accessibility inventory");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Accessibility inventory changed package bytes or history");
});
Check("Direct object accessibility inclusion changes only one closed source flag with exact Undo",()=>
{
    const string included="11111111-1111-4111-8111-111111111119",excluded="22222222-2222-4222-8222-222222222229",unspecified="33333333-3333-4333-8333-333333333339",layerObject="44444444-4444-4444-8444-444444444449",layerId="55555555-5555-4555-8555-555555555559";
    var source=$"<sld g='one' name='One'><shapeLst><textBox g='{included}' name='Instructions' acc='true' zOrder='0'><loc l='0' t='0' r='200' b='40'/><text>Read this</text><plain>Read this</plain></textBox><rect g='{excluded}' name='Divider' acc='false' zOrder='1'><loc l='0' t='50' r='200' b='52'/></rect><oval g='{unspecified}' name='Status symbol' zOrder='2'><loc l='0' t='70' r='80' b='150'/><text>Ready</text><plain>Ready</plain></oval></shapeLst><sldLayerLst><sldLayer g='{layerId}' name='Details'><shapeLst><textBox g='{layerObject}' name='' acc='true' zOrder='0'><loc l='10' t='10' r='210' b='50'/><text>Layer text</text><plain>Layer text</plain></textBox></shapeLst></sldLayer></sldLayerLst></sld>";
    var p=Open(Plan((One,source)));var before=p.GetPackagePartBytes(One);var slide=p.Slides.Single();
    var include=slide.Objects.Single(item=>item.Id==included);var unknown=slide.Objects.Single(item=>item.Id==unspecified);
    Require(p.TryGetObjectAccessibilityInclusion(include,out var inclusion)&&inclusion==StoryAccessibilityInclusion.Included
        &&p.TryGetObjectAccessibilityInclusion(unknown,out inclusion)&&inclusion==StoryAccessibilityInclusion.Unspecified,"Editable accessibility source was not resolved exactly");

    p.SetObjectAccessibilityInclusion(include,StoryAccessibilityInclusion.Excluded);
    Require(Text(p,One)==source.Replace($"g='{included}' name='Instructions' acc='true'",$"g='{included}' name='Instructions' acc='false'")
        &&p.GetAccessibilityInventory().Single(item=>item.ObjectId==included).Inclusion==StoryAccessibilityInclusion.Excluded,"Existing direct accessibility flag changed more than its lexical value");
    p.Undo();Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty,"Undo did not restore the exact existing accessibility source");

    p.SetObjectAccessibilityInclusion(unknown,StoryAccessibilityInclusion.Included);
    Require(Text(p,One)==source.Replace($"g='{unspecified}' name='Status symbol' zOrder='2'",$"g='{unspecified}' name='Status symbol' zOrder='2' acc=\"true\"")
        &&p.GetAccessibilityInventory().Single(item=>item.ObjectId==unspecified) is { Inclusion:StoryAccessibilityInclusion.Included, AccessibilitySourceValue:"true" },"Absent accessibility source was not resolved by one bounded lexical insertion");
    p.Undo();Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty,"Undo did not remove the exact inserted accessibility source");

    var layer=slide.Layers.Single().Objects.Single();p.SetObjectAccessibilityInclusion(layer,StoryAccessibilityInclusion.Excluded);
    Require(Text(p,One)==source.Replace($"g='{layerObject}' name='' acc='true'",$"g='{layerObject}' name='' acc='false'")
        &&p.GetAccessibilityInventory().Single(item=>item.ObjectId==layerObject).Inclusion==StoryAccessibilityInclusion.Excluded,"Direct layer object accessibility did not retain its owner");
    p.Undo();Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Layer accessibility Undo did not restore exact source and history");
    Reject(()=>p.SetObjectAccessibilityInclusion(unknown,StoryAccessibilityInclusion.Unspecified));
    var foreign=Open(Plan((One,source))).Slides.Single().Objects.Single(item=>item.Id==included);
    Require(!p.TryGetObjectAccessibilityInclusion(foreign,out _),"Foreign object entered the accessibility edit boundary");
    Reject(()=>p.SetObjectAccessibilityInclusion(foreign,StoryAccessibilityInclusion.Included));
    var grouped=Open(Plan((One,source.Replace($"name='Instructions' acc='true'",$"name='Instructions' parentG='{excluded}' acc='true'"))));
    Require(grouped.Slides[0].Objects.All(item=>item.Id!=included)||!grouped.TryGetObjectAccessibilityInclusion(grouped.Slides[0].Objects.Single(item=>item.Id==included),out _),"Grouped object entered the direct accessibility edit boundary");
});
Check("Accessible HTML player runtime is an exact inert progressive-navigation resource",() =>
{
    var project=Open();var sourceHash=Hash(project.FilePath);var part=project.GetPackagePartBytes(One);var script=StoryHtmlPlayerRuntime.GetScript();var again=StoryHtmlPlayerRuntime.GetScript();var bytes=script.GetUtf8Bytes();
    Require(ReferenceEquals(script,again)&&script.Utf8Size==bytes.LongLength&&script.Utf8Size is >=2048 and <=32768&&script.Sha256==Convert.ToHexString(SHA256.HashData(bytes))&&!bytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF}),"HTML player resource lost singleton provenance, exact no-BOM bytes, size or SHA-256");
    Require(script.JavaScript.Contains("StoryCanvasAccessiblePlayer",StringComparison.Ordinal)&&script.JavaScript.Contains("MAX_SLIDES = 256",StringComparison.Ordinal)&&script.JavaScript.Contains("all course sections remain visible",StringComparison.Ordinal)&&script.JavaScript.Contains("aria-current",StringComparison.Ordinal)&&!script.JavaScript.Contains("fetch(",StringComparison.Ordinal)&&!script.JavaScript.Contains("innerHTML",StringComparison.Ordinal),"HTML player resource lost progressive/accessibility bounds or left its local-only DOM boundary");
    Require(part.SequenceEqual(project.GetPackagePartBytes(One))&&Hash(project.FilePath)==sourceHash&&!project.IsDirty&&!project.CanUndo,"Loading the HTML player resource changed project/source/history");
});
Check("Accessible HTML export plan is detached, explicitly scoped and description complete without writing output",()=>
{
    const string text="11111111-1111-4111-8111-111111111118",decorative="22222222-2222-4222-8222-222222222228",picture="33333333-3333-4333-8333-333333333338",unknown="44444444-4444-4444-8444-444444444448",asset="77777777-7777-4777-8777-777777777777";
    const string mediaPart="story/media/R68PkkzmzlmZ.png",slideRels="story/slides/_rels/one.xml.rels";
    var story=Story.Replace("</story>",$"<mediaLst><media g='{asset}' type='Png' bytes='8'/></mediaLst></story>");
    var source=$"<sld g='one' name='One'><shapeLst><textBox g='{text}' name='Heading' acc='true' zOrder='0'><loc l='10' t='10' r='310' b='60'/><text>Welcome</text><plain>Welcome</plain></textBox><rect g='{decorative}' name='Rule' acc='false' zOrder='1'><loc l='10' t='70' r='310' b='72'/></rect><pic g='{picture}' name='Process diagram' acc='true' assetG='{asset}' zOrder='2'><loc l='20' t='90' r='320' b='290'/></pic><oval g='{unknown}' name='Unresolved symbol' zOrder='3'><loc l='340' t='90' r='420' b='170'/></oval></shapeLst></sld>";
    var rels="<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'><Relationship Id='rImage' Target='/story/media/R68PkkzmzlmZ.png' Type='media'/></Relationships>";
    var parts=Plan((StoryName,story),(One,source),(slideRels,rels));parts[mediaPart]=[137,80,78,71,13,10,26,10];var p=Open(parts);
    var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);var beforeMedia=p.GetPackagePartBytes(mediaPart);
    var descriptions=new Dictionary<StoryHtmlDescriptionKey,string>{[new(One,"",picture)]="Four-step process diagram",[new(One,"",unknown)]="Status symbol; inclusion decision required"};
    var plan=p.CreateAccessibleHtmlExportPlan([p.Slides[0]],descriptions);
    Require(plan is { CanvasWidth:720, CanvasHeight:540, HasUnresolvedInclusion:true, Slides:[{ SlidePartName:One, SlideId:"one", SlideName:"One", SceneName:"Scene", Order:0, Objects:[
        { ObjectId:text, Role:StoryHtmlObjectRole.Text, RequiresInclusionDecision:false, AccessibleText:"Welcome", ImagePartName:null, X:10, Y:10, Width:300, Height:50 },
        { ObjectId:picture, Role:StoryHtmlObjectRole.Image, RequiresInclusionDecision:false, AccessibleText:"Four-step process diagram", ImagePartName:mediaPart, SourceOrder:2 },
        { ObjectId:unknown, Role:StoryHtmlObjectRole.DescribedObject, RequiresInclusionDecision:true, AccessibleText:"Status symbol; inclusion decision required", SourceOrder:3 }
    ] }] },"HTML plan lost scope, omitted-object behavior, geometry, image ownership, explicit descriptions or unresolved inclusion");
    var missing=new Dictionary<StoryHtmlDescriptionKey,string>{{new(One,"",unknown),"Status symbol"}};Reject(()=>p.CreateAccessibleHtmlExportPlan([p.Slides[0]],missing));
    var textOverride=new Dictionary<StoryHtmlDescriptionKey,string>(descriptions){{new(One,"",text),"Replacement heading"}};Reject(()=>p.CreateAccessibleHtmlExportPlan([p.Slides[0]],textOverride));
    Reject(()=>p.CreateAccessibleHtmlExportPlan([p.Slides[0],p.Slides[0]],descriptions));
    var foreign=Open();Reject(()=>p.CreateAccessibleHtmlExportPlan([foreign.Slides[0]],descriptions));
    var grouped=Open(Plan((One,source.Replace("name='Process diagram'","name='Process diagram' parentG='99999999-9999-4999-8999-999999999999'")),(StoryName,story),(slideRels,rels),(mediaPart,Encoding.Latin1.GetString(parts[mediaPart]))));
    Reject(()=>grouped.CreateAccessibleHtmlExportPlan([grouped.Slides[0]],descriptions));
    var unresolvedDestination=Path.Combine(root,"html-unresolved-"+(++serial));Reject(()=>p.WriteAccessibleHtmlExport(plan,unresolvedDestination));Require(!Directory.Exists(unresolvedDestination),"Unresolved HTML plan created output");

    var resolvedSource=source.Replace($"g='{unknown}' name='Unresolved symbol'",$"g='{unknown}' name='Unresolved symbol' acc='true'");var resolvedParts=Plan((StoryName,story),(One,resolvedSource),(slideRels,rels));resolvedParts[mediaPart]=parts[mediaPart];var resolved=Open(resolvedParts);
    var resolvedDescriptions=new Dictionary<StoryHtmlDescriptionKey,string>{[new(One,"",picture)]="Four-step & process diagram",[new(One,"",unknown)]="Status symbol"};
    var resolvedPlan=resolved.CreateAccessibleHtmlExportPlan([resolved.Slides[0]],resolvedDescriptions);Require(!resolvedPlan.HasUnresolvedInclusion,"Explicit inclusion stayed unresolved");
    var destination=Path.Combine(root,"html-complete-"+(++serial));var written=resolved.WriteAccessibleHtmlExport(resolvedPlan,destination);
    var expectedAsset="assets/"+Convert.ToHexString(SHA256.HashData(parts[mediaPart])).ToLowerInvariant()+".png";
    Require(written.Destination==destination&&written.Files.Select(file=>file.RelativePath).OrderBy(path=>path,StringComparer.Ordinal).SequenceEqual(new[]{expectedAsset,"index.html","integrity.json","manifest.json","styles.css"}),"HTML writer lost deterministic output inventory");
    var indexBytes=File.ReadAllBytes(Path.Combine(destination,"index.html"));var index=Encoding.UTF8.GetString(indexBytes);
    Require(!indexBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&index.Contains("alt=\"Four-step &amp; process diagram\"")&&!index.Contains(decorative)&&!index.Contains("<script",StringComparison.OrdinalIgnoreCase)&&index.Contains("role=\"img\" aria-label=\"Status symbol\""),"HTML output lost UTF-8/semantic escaping, decorative omission, no-script boundary or described object");
    Require(File.ReadAllBytes(Path.Combine(destination,expectedAsset.Replace('/',Path.DirectorySeparatorChar))).SequenceEqual(parts[mediaPart]),"HTML writer changed copied image bytes");
    using(var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(destination,"manifest.json"),Encoding.UTF8)))Require(manifest.RootElement.GetProperty("schema").GetString()=="storycanvas-html-plan-v1"&&manifest.RootElement.GetProperty("slides").GetArrayLength()==1,"HTML manifest is missing deterministic scope");
    using(var integrity=JsonDocument.Parse(File.ReadAllText(Path.Combine(destination,"integrity.json"),Encoding.UTF8)))foreach(var file in integrity.RootElement.GetProperty("files").EnumerateArray())
    {var relative=file.GetProperty("path").GetString()!;var bytes=File.ReadAllBytes(Path.Combine(destination,relative.Replace('/',Path.DirectorySeparatorChar)));Require(file.GetProperty("size").GetInt64()==bytes.LongLength&&file.GetProperty("sha256").GetString()==Convert.ToHexString(SHA256.HashData(bytes)),"HTML integrity record does not match output bytes");}
    var verified=StoryHtmlExportVerifier.Verify(destination);Require(verified.SlideCount==1&&verified.ObjectCount==3&&verified.CanvasWidth==720&&verified.CanvasHeight==540&&verified.Files.Count==5,"Read-only HTML verification lost scope, canvas, object or file evidence");
    var playerRuntime=StoryHtmlPlayerRuntime.GetScript();var playerPlan=StoryHtmlPlayerPackaging.CreatePlan(destination,playerRuntime);Require(playerPlan.SourceDirectory==destination&&playerPlan.Title==resolved.Title&&playerPlan.SlideCount==1&&playerPlan.SourceFiles.SequenceEqual(verified.Files.OrderBy(file=>file.RelativePath,StringComparer.Ordinal))&&playerPlan is { RuntimePath:"storycanvas-player.js", PreviousControlId:"storycanvas-player-previous", PreviousControlLabel:"Previous slide", NextControlId:"storycanvas-player-next", NextControlLabel:"Next slide", PositionRegionId:"storycanvas-player-position", MaximumSlides:256, ProgressiveFallbackAllVisible:true, FocusDestinationHeading:true, UsesNetwork:false, SourceClassification:"static-accessible-html-v1", TargetClassification:"interactive-accessible-html-v1" }&&playerPlan.RuntimeSize==playerRuntime.Utf8Size&&playerPlan.RuntimeSha256==playerRuntime.Sha256&&!File.Exists(Path.Combine(destination,playerPlan.RuntimePath))&&!File.Exists(Path.Combine(destination,"player-policy.json")),"Accessible-player plan lost exact source/runtime/control/policy evidence or wrote output");Reject(()=>StoryHtmlPlayerPackaging.CreatePlan(destination,playerRuntime with{Sha256=new string('0',64)}));Require(StoryHtmlExportVerifier.Verify(destination).Files.SequenceEqual(verified.Files),"Accessible-player planning changed the verified script-free source export");
    var playerDestination=Path.Combine(root,"html-player-"+(++serial));var playerWritten=StoryHtmlPlayerPackagingWriter.WriteFresh(playerPlan,playerDestination);Require(playerWritten.DestinationDirectory==playerDestination&&playerWritten.LaunchFile=="index.html"&&playerWritten.Files.Select(file=>file.RelativePath).SequenceEqual(new[]{expectedAsset,"index.html","integrity.json","manifest.json","player-policy.json","storycanvas-player.js","styles.css"}),"Accessible-player writer lost its fresh destination, launch or closed output inventory");var playerIndex=File.ReadAllText(Path.Combine(playerDestination,"index.html"),new UTF8Encoding(false,true));var playerCss=File.ReadAllText(Path.Combine(playerDestination,"styles.css"),new UTF8Encoding(false,true));Require(playerIndex.Contains("id=\"storycanvas-player-previous\">Previous slide</button>",StringComparison.Ordinal)&&playerIndex.Contains("id=\"storycanvas-player-next\">Next slide</button>",StringComparison.Ordinal)&&playerIndex.Contains("id=\"storycanvas-player-position\" role=\"status\" aria-live=\"polite\"",StringComparison.Ordinal)&&playerIndex.Contains("<script src=\"storycanvas-player.js\"></script>",StringComparison.Ordinal)&&playerCss.Contains(".storycanvas-player-controls button:focus-visible",StringComparison.Ordinal),"Accessible-player writer lost native controls, polite status, exact local runtime reference or visible focus CSS");Require(File.ReadAllBytes(Path.Combine(playerDestination,"storycanvas-player.js")).SequenceEqual(playerRuntime.GetUtf8Bytes()),"Accessible-player writer changed the exact runtime bytes");using(var policy=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(playerDestination,"player-policy.json"))))Require(policy.RootElement.GetProperty("schema").GetString()=="storycanvas-player-policy-v1"&&policy.RootElement.GetProperty("slideCount").GetInt32()==1&&policy.RootElement.GetProperty("sourceClassification").GetString()=="static-accessible-html-v1"&&policy.RootElement.GetProperty("targetClassification").GetString()=="interactive-accessible-html-v1"&&!policy.RootElement.GetProperty("behavior").GetProperty("usesNetwork").GetBoolean()&&policy.RootElement.GetProperty("runtime").GetProperty("sha256").GetString()==playerRuntime.Sha256,"Accessible-player policy lost exact classification/behavior/runtime evidence");using(var playerIntegrity=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(playerDestination,"integrity.json"))))foreach(var file in playerIntegrity.RootElement.GetProperty("files").EnumerateArray()){var relative=file.GetProperty("path").GetString()!;var bytes=File.ReadAllBytes(Path.Combine(playerDestination,relative.Replace('/',Path.DirectorySeparatorChar)));Require(file.GetProperty("size").GetInt64()==bytes.LongLength&&file.GetProperty("sha256").GetString()==Convert.ToHexString(SHA256.HashData(bytes)),"Accessible-player integrity record does not match output bytes");}var playerVerified=StoryHtmlPlayerVerifier.Verify(playerDestination);Require(playerVerified.Directory==playerDestination&&playerVerified.Title==resolved.Title&&playerVerified.SlideCount==1&&playerVerified.RuntimeSha256==playerRuntime.Sha256&&playerVerified.Files.Select(file=>(file.RelativePath,file.Size,file.Sha256)).SequenceEqual(playerWritten.Files.Select(file=>(file.RelativePath,file.Size,file.Sha256))),"Independent accessible-player verifier lost directory/title/slides/runtime or exact inventory evidence");var playerArchivePath=Path.Combine(root,"html-player-"+(++serial)+".zip");var playerArchive=StoryHtmlPlayerArchive.WriteFresh(playerDestination,playerArchivePath);var playerArchiveVerified=StoryHtmlPlayerArchive.Verify(playerArchivePath);Require(playerArchive.ArchivePath==playerArchivePath&&playerArchive.Size==new FileInfo(playerArchivePath).Length&&playerArchive.Sha256==Hash(playerArchivePath)&&playerArchive.Title==resolved.Title&&playerArchive.SlideCount==1&&playerArchive.Entries.SequenceEqual(playerArchiveVerified.Entries)&&playerArchiveVerified.Player.Title==resolved.Title&&playerArchiveVerified.Player.SlideCount==1&&playerArchiveVerified.Player.Files.SequenceEqual(playerVerified.Files),"Portable player archive lost exact ZIP, entry or independently verified player evidence");Reject(()=>StoryHtmlPlayerArchive.WriteFresh(playerDestination,playerArchivePath));Require(StoryHtmlExportVerifier.Verify(destination).Files.SequenceEqual(verified.Files)&&!File.Exists(Path.Combine(destination,"storycanvas-player.js")),"Accessible-player writer/archive/verifier changed or activated the verified static source");var exactPlayerRuntime=File.ReadAllBytes(Path.Combine(playerDestination,"storycanvas-player.js"));File.WriteAllBytes(Path.Combine(playerDestination,"storycanvas-player.js"),[1,2,3]);Reject(()=>StoryHtmlPlayerVerifier.Verify(playerDestination));File.WriteAllBytes(Path.Combine(playerDestination,"storycanvas-player.js"),exactPlayerRuntime);Require(StoryHtmlPlayerVerifier.Verify(playerDestination).Files.SequenceEqual(playerVerified.Files),"Accessible-player verifier did not recover after exact runtime restoration");Reject(()=>StoryHtmlPlayerPackagingWriter.WriteFresh(playerPlan,playerDestination));Reject(()=>StoryHtmlPlayerPackagingWriter.WriteFresh(playerPlan with{Title="Forged"},Path.Combine(root,"html-player-forged-"+(++serial))));
    var unexpected=Path.Combine(destination,"unexpected.txt");File.WriteAllText(unexpected,"not declared",new UTF8Encoding(false,true));Reject(()=>StoryHtmlExportVerifier.Verify(destination));File.Delete(unexpected);
    void CopyExport(string sourceDirectory,string targetDirectory){Directory.CreateDirectory(targetDirectory);foreach(var directory in Directory.EnumerateDirectories(sourceDirectory,"*",SearchOption.AllDirectories))Directory.CreateDirectory(Path.Combine(targetDirectory,Path.GetRelativePath(sourceDirectory,directory)));foreach(var file in Directory.EnumerateFiles(sourceDirectory,"*",SearchOption.AllDirectories)){var target=Path.Combine(targetDirectory,Path.GetRelativePath(sourceDirectory,file));File.Copy(file,target);}}
    void RefreshIntegrity(string folder){var files=Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Where(file=>Path.GetFileName(file)!="integrity.json").Select(file=>{var relative=Path.GetRelativePath(folder,file).Replace(Path.DirectorySeparatorChar,'/');var data=File.ReadAllBytes(file);return new{path=relative,size=data.LongLength,sha256=Convert.ToHexString(SHA256.HashData(data))};}).OrderBy(file=>file.path,StringComparer.Ordinal).ToArray();File.WriteAllText(Path.Combine(folder,"integrity.json"),JsonSerializer.Serialize(new{schema="storycanvas-integrity-v1",files}),new UTF8Encoding(false,true));}
    var corrupt=Path.Combine(root,"html-corrupt-"+(++serial));CopyExport(destination,corrupt);File.WriteAllBytes(Path.Combine(corrupt,expectedAsset.Replace('/',Path.DirectorySeparatorChar)),[1,2,3]);Reject(()=>StoryHtmlExportVerifier.Verify(corrupt));
    var active=Path.Combine(root,"html-active-"+(++serial));CopyExport(destination,active);var activeIndex=Path.Combine(active,"index.html");File.WriteAllText(activeIndex,File.ReadAllText(activeIndex,Encoding.UTF8).Replace("</body>","<script src=\"https://example.invalid/x.js\"></script></body>"),new UTF8Encoding(false,true));RefreshIntegrity(active);Reject(()=>StoryHtmlExportVerifier.Verify(active));
    var scorm=StoryScorm12Packaging.CreatePlan(destination,"Safety_2026.1","Safety & readiness");Require(scorm is { CourseIdentifier:"Safety_2026.1", CourseTitle:"Safety & readiness", ManifestIdentifier:"MANIFEST-Safety_2026.1", OrganizationIdentifier:"ORG-Safety_2026.1", ItemIdentifier:"ITEM-Safety_2026.1", ResourceIdentifier:"RESOURCE-Safety_2026.1", LaunchHref:"index.html", Schema:"ADL SCORM", SchemaVersion:"1.2", ResourceType:"webcontent", ScormType:"asset", Runtime:{ HasLmsApiAdapter:false, ReportsCompletion:false, ReportsScore:false, PersistsResumeState:false } }&&scorm.Files.Select(file=>file.RelativePath).SequenceEqual(new[]{expectedAsset,"index.html","integrity.json","manifest.json","styles.css"}),"SCORM 1.2 package plan lost identity, launch, exact verified files, static-asset classification or explicit no-runtime boundary");
    var runtimeScript=StoryScorm12Packaging.GetRuntimeScript();var runtimeBytes=runtimeScript.GetUtf8Bytes();Require(!runtimeBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&runtimeScript.Utf8Size==runtimeBytes.LongLength&&runtimeScript.Sha256==Convert.ToHexString(SHA256.HashData(runtimeBytes))&&runtimeScript.JavaScript.Contains("LMSInitialize",StringComparison.Ordinal)&&runtimeScript.JavaScript.Contains("cmi.core.lesson_status",StringComparison.Ordinal)&&runtimeScript.JavaScript.Contains("cmi.suspend_data",StringComparison.Ordinal)&&ReferenceEquals(runtimeScript,StoryScorm12Packaging.GetRuntimeScript())&&scorm.ScormType=="asset"&&scorm.Runtime is { HasLmsApiAdapter:false, ReportsCompletion:false, ReportsScore:false, PersistsResumeState:false },"SCORM runtime resource lost exact embedded bytes, required API/data-model surface, stable attestation or detached static-asset boundary");
    var locationScript=StoryScorm12Packaging.GetLocationScript();var locationBytes=locationScript.GetUtf8Bytes();Require(!locationBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&locationScript.Utf8Size==locationBytes.LongLength&&locationScript.Sha256==Convert.ToHexString(SHA256.HashData(locationBytes))&&locationScript.JavaScript.Contains("storycanvas-resume-v1",StringComparison.Ordinal)&&locationScript.JavaScript.Contains("section.slide-section",StringComparison.Ordinal)&&ReferenceEquals(locationScript,StoryScorm12Packaging.GetLocationScript())&&!scorm.Files.Any(file=>file.RelativePath=="storycanvas-scorm12-location.js"),"SCORM static-location resource lost exact bytes/hash/source contract, stable instance or detached package boundary");
    var scoExport=StoryScorm12Packaging.CreateScoExportPlan(scorm,runtimeScript);Require(scoExport is { SourceDirectory:var scoSource, CourseIdentifier:"Safety_2026.1", CourseTitle:"Safety & readiness", LaunchHref:"index.html", SourceLaunchFile.RelativePath:"index.html", RuntimeScriptPath:"storycanvas-scorm12-runtime.js", BootstrapScriptPath:"storycanvas-scorm12-course.js", FinishControlId:"storycanvas-finish-course", FinishControlLabel:"Finish course", StatusRegionId:"storycanvas-lms-status", CompletionPolicy:StoryScorm12CompletionPolicy.ExplicitFinishControl, ScorePolicy:StoryScorm12ScorePolicy.None, ResumePolicy:StoryScorm12ResumePolicy.None, InitializeOnDomReady:true, FinishIncompleteSessionOnPageHide:true, TargetScormType:"sco", PlannedRuntime:{ HasLmsApiAdapter:true, ReportsCompletion:true, ReportsScore:false, PersistsResumeState:false } }&&scoSource==destination&&scoExport.RuntimeScriptSize==runtimeScript.Utf8Size&&scoExport.RuntimeScriptSha256==runtimeScript.Sha256&&scoExport.SourceLaunchFile==scorm.Files.Single(file=>file.RelativePath=="index.html")&&scoExport.SourceFiles.SequenceEqual(scorm.Files)&&scorm.ScormType=="asset"&&!File.Exists(Path.Combine(destination,scoExport.RuntimeScriptPath))&&!File.Exists(Path.Combine(destination,scoExport.BootstrapScriptPath)),"SCO export planning lost exact source/runtime evidence, fixed accessible policy, detached target classification or no-write boundary");
    var resumeIntegration=StoryScorm12Packaging.CreateResumeIntegrationPlan(scoExport,locationScript);Require(resumeIntegration.BasePlan==scoExport&&resumeIntegration.LocationScriptPath=="storycanvas-scorm12-location.js"&&resumeIntegration.LocationScriptSize==locationScript.Utf8Size&&resumeIntegration.LocationScriptSha256==locationScript.Sha256&&resumeIntegration.ResumeSchema=="storycanvas-resume-v1"&&resumeIntegration.MaximumSlides==256&&resumeIntegration.PlannedRuntime is { HasLmsApiAdapter:true, ReportsCompletion:true, ReportsScore:false, PersistsResumeState:true }&&scoExport.ResumePolicy==StoryScorm12ResumePolicy.None&&scoExport.PlannedRuntime.PersistsResumeState==false&&!File.Exists(Path.Combine(destination,resumeIntegration.LocationScriptPath)),"Resume integration planning lost exact base/location evidence, future capability or current no-resume/no-write boundary");Reject(()=>StoryScorm12Packaging.CreateResumeIntegrationPlan(scoExport,locationScript with{Sha256=new string('0',64)}));
    var resumeBootstrap=StoryScorm12Packaging.RenderResumeBootstrap(resumeIntegration);var resumeBootstrapBytes=resumeBootstrap.GetUtf8Bytes();Require(!resumeBootstrapBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&resumeBootstrap.Utf8Size==resumeBootstrapBytes.LongLength&&resumeBootstrap.Sha256==Convert.ToHexString(SHA256.HashData(resumeBootstrapBytes))&&resumeBootstrap.JavaScript.Contains("StoryCanvasScorm12Location",StringComparison.Ordinal)&&resumeBootstrap.JavaScript.Contains("writeResumeState",StringComparison.Ordinal)&&resumeBootstrap.JavaScript.Contains("clearResumeExit",StringComparison.Ordinal)&&!File.Exists(Path.Combine(destination,"storycanvas-scorm12-course-resume.js"))&&scoExport.PlannedRuntime.PersistsResumeState==false,"Resume bootstrap rendering lost exact bytes/hash/lifecycle, no-write or current-policy boundary");Reject(()=>StoryScorm12Packaging.RenderResumeBootstrap(resumeIntegration with{ResumeSchema="forged"}));
    var resumeOutputPlan=StoryScorm12Packaging.CreateResumeOutputPlan(resumeIntegration,resumeBootstrap);Require(resumeOutputPlan.IntegrationPlan==resumeIntegration&&resumeOutputPlan.RuntimeScriptPath==scoExport.RuntimeScriptPath&&resumeOutputPlan.LocationScriptPath==resumeIntegration.LocationScriptPath&&resumeOutputPlan.BootstrapScriptPath==scoExport.BootstrapScriptPath&&resumeOutputPlan.BootstrapScriptSize==resumeBootstrap.Utf8Size&&resumeOutputPlan.BootstrapScriptSha256==resumeBootstrap.Sha256&&resumeOutputPlan.ScriptOrder.SequenceEqual(new[]{"storycanvas-scorm12-runtime.js","storycanvas-scorm12-location.js","storycanvas-scorm12-course.js"})&&resumeOutputPlan.ResumePolicy=="static-slide-location-v1"&&resumeOutputPlan.Runtime is { HasLmsApiAdapter:true, ReportsCompletion:true, ReportsScore:false, PersistsResumeState:true }&&scoExport.PlannedRuntime.PersistsResumeState==false&&!File.Exists(Path.Combine(destination,resumeOutputPlan.LocationScriptPath)),"Resume output planning lost exact integration/script order/evidence/future capability or current no-write boundary");Reject(()=>StoryScorm12Packaging.CreateResumeOutputPlan(resumeIntegration,resumeBootstrap with{Sha256=new string('0',64)}));
    var resumeMetadata=StoryScorm12Packaging.RenderResumeRuntimeMetadata(resumeOutputPlan);var resumeMetadataBytes=resumeMetadata.GetUtf8Bytes();using(var resumeMetadataJson=JsonDocument.Parse(resumeMetadataBytes))Require(!resumeMetadataBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&resumeMetadata.Utf8Size==resumeMetadataBytes.LongLength&&resumeMetadata.Sha256==Convert.ToHexString(SHA256.HashData(resumeMetadataBytes))&&resumeMetadataJson.RootElement.GetProperty("schema").GetString()=="storycanvas-scorm12-runtime-v2"&&resumeMetadataJson.RootElement.GetProperty("scripts").EnumerateArray().Select(item=>item.GetProperty("role").GetString()).SequenceEqual(new[]{"lms-adapter","location-model","course-bootstrap"})&&resumeMetadataJson.RootElement.GetProperty("resume").GetProperty("policy").GetString()=="static-slide-location-v1"&&resumeMetadataJson.RootElement.GetProperty("resume").GetProperty("maximumSlides").GetInt32()==256&&resumeMetadataJson.RootElement.GetProperty("score").GetString()=="none"&&!File.Exists(Path.Combine(destination,"scorm-runtime.json")),"Resume runtime metadata lost deterministic bytes/hash, script order, resume policy or no-write boundary");Reject(()=>StoryScorm12Packaging.RenderResumeRuntimeMetadata(resumeOutputPlan with{ResumePolicy="forged"}));
    var resumeDirectory=Path.Combine(root,"scorm-resume-output-"+(++serial));
    var resumeWritten=StoryScorm12Packaging.WriteResumeOutput(resumeOutputPlan,resumeMetadata,resumeDirectory);
    Require(resumeWritten.DestinationDirectory==resumeDirectory&&resumeWritten.LaunchHref=="index.html"
        &&resumeWritten.Files.Select(file=>file.RelativePath).SequenceEqual(Directory.EnumerateFiles(resumeDirectory,"*",SearchOption.AllDirectories).Select(file=>Path.GetRelativePath(resumeDirectory,file).Replace(Path.DirectorySeparatorChar,'/')).OrderBy(file=>file,StringComparer.Ordinal))
        &&File.ReadAllBytes(Path.Combine(resumeDirectory,resumeOutputPlan.RuntimeScriptPath)).SequenceEqual(runtimeBytes)
        &&File.ReadAllBytes(Path.Combine(resumeDirectory,resumeOutputPlan.LocationScriptPath)).SequenceEqual(locationBytes)
        &&File.ReadAllBytes(Path.Combine(resumeDirectory,resumeOutputPlan.BootstrapScriptPath)).SequenceEqual(resumeBootstrapBytes)
        &&File.ReadAllBytes(Path.Combine(resumeDirectory,"scorm-runtime.json")).SequenceEqual(resumeMetadataBytes),
        "Resume output writer lost destination, exact inventory or attested runtime documents");
    var resumeIndex=File.ReadAllText(Path.Combine(resumeDirectory,"index.html"),Encoding.UTF8);
    Require(resumeIndex.Contains("<button type=\"button\" id=\"storycanvas-finish-course\" disabled>Finish course</button>",StringComparison.Ordinal)
        &&resumeIndex.Contains("id=\"storycanvas-lms-status\" role=\"status\" aria-live=\"polite\"",StringComparison.Ordinal)
        &&resumeOutputPlan.ScriptOrder.Select(path=>resumeIndex.IndexOf(path,StringComparison.Ordinal)).All(index=>index>=0)
        &&resumeOutputPlan.ScriptOrder.Select(path=>resumeIndex.IndexOf(path,StringComparison.Ordinal)).SequenceEqual(resumeOutputPlan.ScriptOrder.Select(path=>resumeIndex.IndexOf(path,StringComparison.Ordinal)).OrderBy(index=>index))
        &&!File.Exists(Path.Combine(resumeDirectory,"imsmanifest.xml")),
        "Resume launch injection lost accessible controls, exact script order or no-package boundary");
    using(var resumeIntegrity=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(resumeDirectory,"integrity.json"))))foreach(var file in resumeIntegrity.RootElement.GetProperty("files").EnumerateArray())
    {var relative=file.GetProperty("path").GetString()!;var bytes=File.ReadAllBytes(Path.Combine(resumeDirectory,relative.Replace('/',Path.DirectorySeparatorChar)));Require(file.GetProperty("size").GetInt64()==bytes.LongLength&&file.GetProperty("sha256").GetString()==Convert.ToHexString(SHA256.HashData(bytes)),"Resume-output integrity record does not match output bytes");}
    var resumeFilesBeforeVerify=Directory.EnumerateFiles(resumeDirectory,"*",SearchOption.AllDirectories).ToDictionary(file=>Path.GetRelativePath(resumeDirectory,file),file=>Hash(file),StringComparer.Ordinal);
    var resumeVerified=StoryScorm12Packaging.VerifyResumeOutput(resumeDirectory);
    Require(resumeVerified.Directory==resumeDirectory&&resumeVerified.CourseIdentifier=="Safety_2026.1"&&resumeVerified.Title==resolved.Title&&resumeVerified.LaunchHref=="index.html"&&resumeVerified.CompletionPolicy=="explicit-finish-control"&&resumeVerified.ResumePolicy=="static-slide-location-v1"&&resumeVerified.Runtime is { HasLmsApiAdapter:true, ReportsCompletion:true, ReportsScore:false, PersistsResumeState:true }&&resumeVerified.Files.Select(file=>file.RelativePath).SequenceEqual(resumeWritten.Files.Select(file=>file.RelativePath))&&resumeFilesBeforeVerify.All(item=>File.Exists(Path.Combine(resumeDirectory,item.Key))&&Hash(Path.Combine(resumeDirectory,item.Key))==item.Value),"Independent resume-output verification lost identity, policy, runtime, inventory or read-only behavior");
    var resumePackagePlan=StoryScorm12Packaging.CreateResumePackagePlan(resumeDirectory);
    Require(resumePackagePlan is { SourceDirectory:var resumeRuntimeSource, SourceTitle:var resumeRuntimeTitle, CourseIdentifier:"Safety_2026.1", CourseTitle:var resumeRuntimeCourseTitle, ManifestIdentifier:"MANIFEST-Safety_2026.1", OrganizationIdentifier:"ORG-Safety_2026.1", ItemIdentifier:"ITEM-Safety_2026.1", ResourceIdentifier:"RESOURCE-Safety_2026.1", LaunchHref:"index.html", Schema:"ADL SCORM", SchemaVersion:"1.2", ResourceType:"webcontent", ScormType:"sco", Runtime:{ HasLmsApiAdapter:true, ReportsCompletion:true, ReportsScore:false, PersistsResumeState:true } }
        &&resumeRuntimeSource==resumeDirectory&&resumeRuntimeTitle==resolved.Title&&resumeRuntimeCourseTitle==resolved.Title
        &&resumePackagePlan.Files.SequenceEqual(resumeVerified.Files.Select(file=>new StoryScorm12PackageFile(file.RelativePath,file.Size,file.Sha256)))
        &&!File.Exists(Path.Combine(resumeDirectory,"imsmanifest.xml")),
        "Resume package planning lost verified identity/files/capabilities or no-write boundary");
    var resumeManifest=StoryScorm12Packaging.RenderResumeManifest(resumePackagePlan);var resumeManifestBytes=resumeManifest.GetUtf8Bytes();var resumeManifestXml=XDocument.Parse(resumeManifest.Xml,LoadOptions.PreserveWhitespace);XNamespace resumeCp="http://www.imsproject.org/xsd/imscp_rootv1p1p2",resumeAdl="http://www.adlnet.org/xsd/adlcp_rootv1p2";var resumeResource=resumeManifestXml.Root!.Element(resumeCp+"resources")!.Element(resumeCp+"resource")!;
    Require(!resumeManifestBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&resumeManifest.Utf8Size==resumeManifestBytes.LongLength&&resumeManifest.Sha256==Convert.ToHexString(SHA256.HashData(resumeManifestBytes))&&(string?)resumeResource.Attribute(resumeAdl+"scormtype")=="sco"&&(string?)resumeResource.Attribute("href")=="index.html"&&resumeResource.Elements(resumeCp+"file").Select(file=>(string)file.Attribute("href")!).SequenceEqual(resumePackagePlan.Files.Select(file=>file.RelativePath))&&!File.Exists(Path.Combine(resumeDirectory,"imsmanifest.xml")),"Resume manifest rendering lost exact bytes/hash, SCO classification/files or no-write boundary");
    Reject(()=>StoryScorm12Packaging.RenderScoManifest(resumePackagePlan));Reject(()=>StoryScorm12Packaging.RenderResumeManifest(resumePackagePlan with{CourseTitle="Forged"}));
    var resumeZip=Path.Combine(root,"scorm-resume-"+(++serial)+".zip");var resumePackaged=StoryScorm12Packaging.WriteResumeArchive(resumePackagePlan,resumeZip);
    Require(resumePackaged.DestinationPath==resumeZip&&resumePackaged.Size==new FileInfo(resumeZip).Length&&resumePackaged.Sha256==Hash(resumeZip)&&resumePackaged.ManifestSize==resumeManifest.Utf8Size&&resumePackaged.ManifestSha256==resumeManifest.Sha256&&resumePackaged.Entries.Select(entry=>entry.RelativePath).SequenceEqual(new[]{"imsmanifest.xml"}.Concat(resumePackagePlan.Files.Select(file=>file.RelativePath))),"Resume archive writer lost destination, archive, manifest or deterministic entry evidence");
    using(var writtenResume=ZipFile.OpenRead(resumeZip)){Require(writtenResume.Entries.Select(entry=>entry.FullName).SequenceEqual(resumePackaged.Entries.Select(entry=>entry.RelativePath)),"Resume archive entry order changed");foreach(var entry in writtenResume.Entries){using var input=entry.Open();var copy=new MemoryStream();input.CopyTo(copy);var expected=entry.FullName=="imsmanifest.xml"?resumeManifestBytes:File.ReadAllBytes(Path.Combine(resumeDirectory,entry.FullName.Replace('/',Path.DirectorySeparatorChar)));Require(copy.ToArray().SequenceEqual(expected)&&entry.LastWriteTime.DateTime==new DateTime(1980,1,1),"Resume archive changed exact source bytes or fixed timestamps");}}
    var validationTempsBefore=Directory.EnumerateDirectories(Path.GetTempPath(),"StoryCanvas-ScormValidation-*",SearchOption.TopDirectoryOnly).ToHashSet(StringComparer.OrdinalIgnoreCase);var resumeArchiveVerified=StoryScorm12Packaging.VerifyResumeArchive(resumeZip);var validationTempsAfter=Directory.EnumerateDirectories(Path.GetTempPath(),"StoryCanvas-ScormValidation-*",SearchOption.TopDirectoryOnly).ToHashSet(StringComparer.OrdinalIgnoreCase);
    Require(resumeArchiveVerified.ArchivePath==resumeZip&&resumeArchiveVerified.ArchiveSize==new FileInfo(resumeZip).Length&&resumeArchiveVerified.ArchiveSha256==Hash(resumeZip)&&resumeArchiveVerified.ManifestSize==resumeManifest.Utf8Size&&resumeArchiveVerified.ManifestSha256==resumeManifest.Sha256&&resumeArchiveVerified.Runtime.CourseIdentifier=="Safety_2026.1"&&resumeArchiveVerified.Runtime.ResumePolicy=="static-slide-location-v1"&&resumeArchiveVerified.Runtime.Runtime.PersistsResumeState&&resumeArchiveVerified.Entries.SequenceEqual(resumePackaged.Entries)&&validationTempsBefore.SetEquals(validationTempsAfter),"Independent resume archive preflight lost archive/manifest/runtime evidence or leaked its owned temporary extraction");
    var corruptResumeZip=Path.Combine(root,"scorm-resume-corrupt-"+(++serial)+".zip");File.Copy(resumeZip,corruptResumeZip);using(var corruptArchive=ZipFile.Open(corruptResumeZip,ZipArchiveMode.Update)){var unexpectedEntry=corruptArchive.CreateEntry("unexpected.txt",CompressionLevel.NoCompression);unexpectedEntry.LastWriteTime=new DateTimeOffset(1980,1,1,0,0,0,TimeSpan.Zero);unexpectedEntry.ExternalAttributes=0;using var output=unexpectedEntry.Open();output.WriteByte(1);}Reject(()=>StoryScorm12Packaging.VerifyResumeArchive(corruptResumeZip));
    var repeatResumeZip=Path.Combine(root,"scorm-resume-repeat-"+(++serial)+".zip");var repeatedResume=StoryScorm12Packaging.WriteResumeArchive(resumePackagePlan,repeatResumeZip);Require(repeatedResume.Sha256==resumePackaged.Sha256&&File.ReadAllBytes(repeatResumeZip).SequenceEqual(File.ReadAllBytes(resumeZip)),"Repeated resume archive writing was not byte deterministic");
    Reject(()=>StoryScorm12Packaging.WriteScoArchive(resumePackagePlan,Path.Combine(root,"wrong-provenance-resume.zip")));Reject(()=>StoryScorm12Packaging.WriteResumeArchive(resumePackagePlan,resumeZip));Reject(()=>StoryScorm12Packaging.WriteResumeArchive(resumePackagePlan with{CourseTitle="Forged"},Path.Combine(root,"forged-resume.zip")));Require(!File.Exists(Path.Combine(resumeDirectory,"imsmanifest.xml"))&&!Directory.EnumerateFiles(root,".*.storycanvas-*.tmp",SearchOption.TopDirectoryOnly).Any(),"Resume archive writing changed the runtime source or leaked staging");
    Reject(()=>StoryScorm12Packaging.VerifyScoExport(resumeDirectory));
    var unexpectedResume=Path.Combine(resumeDirectory,"unexpected.txt");File.WriteAllText(unexpectedResume,"unexpected",new UTF8Encoding(false,true));Reject(()=>StoryScorm12Packaging.VerifyResumeOutput(resumeDirectory));File.Delete(unexpectedResume);
    var locationPath=Path.Combine(resumeDirectory,resumeOutputPlan.LocationScriptPath);var exactLocation=File.ReadAllBytes(locationPath);File.WriteAllBytes(locationPath,[1,2,3]);Reject(()=>StoryScorm12Packaging.VerifyResumeOutput(resumeDirectory));File.WriteAllBytes(locationPath,exactLocation);
    var activeResume=Path.Combine(root,"scorm-resume-active-"+(++serial));CopyExport(resumeDirectory,activeResume);var activeResumeIndex=Path.Combine(activeResume,"index.html");File.WriteAllText(activeResumeIndex,File.ReadAllText(activeResumeIndex,Encoding.UTF8).Replace("</body>","<script src=\"https://example.invalid/x.js\"></script></body>"),new UTF8Encoding(false,true));RefreshIntegrity(activeResume);Reject(()=>StoryScorm12Packaging.VerifyResumeOutput(activeResume));
    var sourceAfterResumeWrite=StoryHtmlExportVerifier.Verify(destination);
    Require(sourceAfterResumeWrite.Files.SequenceEqual(verified.Files)&&!File.Exists(Path.Combine(destination,resumeOutputPlan.RuntimeScriptPath))&&!File.Exists(Path.Combine(destination,resumeOutputPlan.LocationScriptPath))&&!File.Exists(Path.Combine(destination,resumeOutputPlan.BootstrapScriptPath))&&!File.Exists(Path.Combine(destination,"scorm-runtime.json")),"Resume writing changed the verified static source");
    Reject(()=>StoryScorm12Packaging.WriteResumeOutput(resumeOutputPlan,resumeMetadata,resumeDirectory));
    Reject(()=>StoryScorm12Packaging.WriteResumeOutput(resumeOutputPlan,resumeMetadata with{Sha256=new string('0',64)},Path.Combine(root,"forged-resume-output")));
    Reject(()=>StoryScorm12Packaging.WriteResumeOutput(resumeOutputPlan,resumeMetadata,Path.Combine(destination,"nested-resume-output")));
    Reject(()=>StoryScorm12Packaging.CreateScoExportPlan(scorm with{CourseTitle="Forged"},runtimeScript));Reject(()=>StoryScorm12Packaging.CreateScoExportPlan(scorm,runtimeScript with{Sha256=new string('0',64)}));
    var bootstrap=StoryScorm12Packaging.RenderScoBootstrap(scoExport);var bootstrapBytes=bootstrap.GetUtf8Bytes();Require(!bootstrapBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&bootstrap.Utf8Size==bootstrapBytes.LongLength&&bootstrap.Sha256==Convert.ToHexString(SHA256.HashData(bootstrapBytes))&&bootstrap.JavaScript.Contains("storycanvas-finish-course",StringComparison.Ordinal)&&bootstrap.JavaScript.Contains("setCompletion(\"completed\")",StringComparison.Ordinal)&&bootstrap.JavaScript.Contains("pagehide",StringComparison.Ordinal)&&!File.Exists(Path.Combine(destination,scoExport.BootstrapScriptPath))&&scorm.ScormType=="asset","SCO bootstrap rendering lost exact bytes/hash, fixed completion/page-hide behavior or pure static-asset boundary");
    Reject(()=>StoryScorm12Packaging.RenderScoBootstrap(scoExport with{FinishControlLabel="Forged"}));
    var scoDirectory=Path.Combine(root,"scorm-sco-export-"+(++serial));var scoWritten=StoryScorm12Packaging.WriteScoExport(scoExport,bootstrap,scoDirectory);Require(scoWritten.DestinationDirectory==scoDirectory&&scoWritten.LaunchHref=="index.html"&&scoWritten.Files.Select(file=>file.RelativePath).SequenceEqual(Directory.EnumerateFiles(scoDirectory,"*",SearchOption.AllDirectories).Select(file=>Path.GetRelativePath(scoDirectory,file).Replace(Path.DirectorySeparatorChar,'/')).OrderBy(file=>file,StringComparer.Ordinal))&&File.ReadAllBytes(Path.Combine(scoDirectory,scoExport.RuntimeScriptPath)).SequenceEqual(runtimeBytes)&&File.ReadAllBytes(Path.Combine(scoDirectory,scoExport.BootstrapScriptPath)).SequenceEqual(bootstrapBytes),"SCO export writer lost exact destination, inventory or runtime documents");
    var scoIndex=File.ReadAllText(Path.Combine(scoDirectory,"index.html"),Encoding.UTF8);Require(scoIndex.Contains("<button type=\"button\" id=\"storycanvas-finish-course\" disabled>Finish course</button>",StringComparison.Ordinal)&&scoIndex.Contains("id=\"storycanvas-lms-status\" role=\"status\" aria-live=\"polite\"",StringComparison.Ordinal)&&scoIndex.IndexOf(scoExport.RuntimeScriptPath,StringComparison.Ordinal)<scoIndex.IndexOf(scoExport.BootstrapScriptPath,StringComparison.Ordinal)&&!File.Exists(Path.Combine(scoDirectory,"imsmanifest.xml")),"SCO launch injection lost accessible controls, deterministic script order or no-manifest boundary");
    using(var runtimeMetadata=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(scoDirectory,"scorm-runtime.json"))))Require(runtimeMetadata.RootElement.GetProperty("schema").GetString()=="storycanvas-scorm12-runtime-v1"&&runtimeMetadata.RootElement.GetProperty("completion").GetProperty("policy").GetString()=="explicit-finish-control"&&runtimeMetadata.RootElement.GetProperty("score").GetString()=="none"&&runtimeMetadata.RootElement.GetProperty("resume").GetString()=="none","SCO runtime metadata lost fixed policy evidence");
    using(var scoIntegrity=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(scoDirectory,"integrity.json"))))foreach(var file in scoIntegrity.RootElement.GetProperty("files").EnumerateArray()){var relative=file.GetProperty("path").GetString()!;var bytes=File.ReadAllBytes(Path.Combine(scoDirectory,relative.Replace('/',Path.DirectorySeparatorChar)));Require(file.GetProperty("size").GetInt64()==bytes.LongLength&&file.GetProperty("sha256").GetString()==Convert.ToHexString(SHA256.HashData(bytes)),"SCO integrity record does not match output bytes");}
    var scoVerified=StoryScorm12Packaging.VerifyScoExport(scoDirectory);Require(scoVerified.Directory==scoDirectory&&scoVerified.CourseIdentifier=="Safety_2026.1"&&scoVerified.Title==resolved.Title&&scoVerified.LaunchHref=="index.html"&&scoVerified.CompletionPolicy=="explicit-finish-control"&&scoVerified.Runtime is { HasLmsApiAdapter:true, ReportsCompletion:true, ReportsScore:false, PersistsResumeState:false }&&scoVerified.Files.Select(file=>file.RelativePath).SequenceEqual(scoWritten.Files.Select(file=>file.RelativePath)),"Read-only SCO verifier lost identity, policy, runtime or exact inventory evidence");
    var scoPackagePlan=StoryScorm12Packaging.CreateScoPackagePlan(scoDirectory);Require(scoPackagePlan is { SourceDirectory:var runtimeSource, SourceTitle:var runtimeTitle, CourseIdentifier:"Safety_2026.1", CourseTitle:var runtimeCourseTitle, ManifestIdentifier:"MANIFEST-Safety_2026.1", OrganizationIdentifier:"ORG-Safety_2026.1", ItemIdentifier:"ITEM-Safety_2026.1", ResourceIdentifier:"RESOURCE-Safety_2026.1", LaunchHref:"index.html", Schema:"ADL SCORM", SchemaVersion:"1.2", ResourceType:"webcontent", ScormType:"sco", Runtime:{ HasLmsApiAdapter:true, ReportsCompletion:true, ReportsScore:false, PersistsResumeState:false } }&&runtimeSource==scoDirectory&&runtimeTitle==resolved.Title&&runtimeCourseTitle==resolved.Title&&scoPackagePlan.Files.SequenceEqual(scoVerified.Files.Select(file=>new StoryScorm12PackageFile(file.RelativePath,file.Size,file.Sha256)))&&scorm.ScormType=="asset"&&!File.Exists(Path.Combine(scoDirectory,"imsmanifest.xml")),"SCO package planning lost verified runtime identity/files/capabilities, separate static-asset ownership or no-write boundary");
    var scoManifest=StoryScorm12Packaging.RenderScoManifest(scoPackagePlan);var scoManifestBytes=scoManifest.GetUtf8Bytes();var scoManifestXml=XDocument.Parse(scoManifest.Xml,LoadOptions.PreserveWhitespace);XNamespace scoCp="http://www.imsproject.org/xsd/imscp_rootv1p1p2",scoAdl="http://www.adlnet.org/xsd/adlcp_rootv1p2";var scoResource=scoManifestXml.Root!.Element(scoCp+"resources")!.Element(scoCp+"resource")!;Require(!scoManifestBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&scoManifest.Utf8Size==scoManifestBytes.LongLength&&scoManifest.Sha256==Convert.ToHexString(SHA256.HashData(scoManifestBytes))&&(string?)scoResource.Attribute(scoAdl+"scormtype")=="sco"&&(string?)scoResource.Attribute("href")=="index.html"&&scoResource.Elements(scoCp+"file").Select(file=>(string)file.Attribute("href")!).SequenceEqual(scoPackagePlan.Files.Select(file=>file.RelativePath))&&!File.Exists(Path.Combine(scoDirectory,"imsmanifest.xml"))&&scorm.ScormType=="asset","SCO manifest rendering lost exact bytes/hash, verified-runtime classification/files, no-write boundary or static-plan separation");Reject(()=>StoryScorm12Packaging.RenderScoManifest(scoPackagePlan with{ScormType="asset"}));
    var scoZip=Path.Combine(root,"scorm-sco-"+(++serial)+".zip");var scoPackaged=StoryScorm12Packaging.WriteScoArchive(scoPackagePlan,scoZip);Require(scoPackaged.DestinationPath==scoZip&&scoPackaged.Size==new FileInfo(scoZip).Length&&scoPackaged.Sha256==Hash(scoZip)&&scoPackaged.ManifestSha256==scoManifest.Sha256&&scoPackaged.Entries.Select(entry=>entry.RelativePath).SequenceEqual(new[]{"imsmanifest.xml"}.Concat(scoPackagePlan.Files.Select(file=>file.RelativePath))),"SCO archive writer lost destination, archive, manifest or deterministic entry evidence");using(var writtenSco=ZipFile.OpenRead(scoZip)){Require(writtenSco.Entries.Select(entry=>entry.FullName).SequenceEqual(scoPackaged.Entries.Select(entry=>entry.RelativePath)),"SCO archive entry order changed");var manifestEntry=writtenSco.GetEntry("imsmanifest.xml")!;using var input=manifestEntry.Open();var manifestCopy=new MemoryStream();input.CopyTo(manifestCopy);Require(manifestCopy.ToArray().SequenceEqual(scoManifestBytes),"SCO archive changed exact manifest bytes");}
    var repeatScoZip=Path.Combine(root,"scorm-sco-repeat-"+(++serial)+".zip");var repeatedSco=StoryScorm12Packaging.WriteScoArchive(scoPackagePlan,repeatScoZip);Require(repeatedSco.Sha256==scoPackaged.Sha256&&File.ReadAllBytes(repeatScoZip).SequenceEqual(File.ReadAllBytes(scoZip)),"Repeated SCO archive writing was not byte deterministic");Reject(()=>StoryScorm12Packaging.WriteScoArchive(scoPackagePlan,scoZip));Reject(()=>StoryScorm12Packaging.WriteScoArchive(scoPackagePlan with{CourseTitle="Forged"},Path.Combine(root,"forged-sco-package.zip")));Require(!File.Exists(Path.Combine(scoDirectory,"imsmanifest.xml"))&&!Directory.EnumerateFiles(root,".*.storycanvas-*.tmp",SearchOption.TopDirectoryOnly).Any(),"SCO archive writing changed the runtime source or leaked staging");
    var unexpectedSco=Path.Combine(scoDirectory,"unexpected.txt");File.WriteAllText(unexpectedSco,"unexpected",new UTF8Encoding(false,true));Reject(()=>StoryScorm12Packaging.VerifyScoExport(scoDirectory));File.Delete(unexpectedSco);var bootstrapPath=Path.Combine(scoDirectory,scoExport.BootstrapScriptPath);var exactBootstrap=File.ReadAllBytes(bootstrapPath);File.WriteAllBytes(bootstrapPath,[1,2,3]);Reject(()=>StoryScorm12Packaging.VerifyScoExport(scoDirectory));File.WriteAllBytes(bootstrapPath,exactBootstrap);
    var activeSco=Path.Combine(root,"scorm-sco-active-"+(++serial));CopyExport(scoDirectory,activeSco);var activeScoIndex=Path.Combine(activeSco,"index.html");File.WriteAllText(activeScoIndex,File.ReadAllText(activeScoIndex,Encoding.UTF8).Replace("</body>","<script src=\"https://example.invalid/x.js\"></script></body>"),new UTF8Encoding(false,true));RefreshIntegrity(activeSco);Reject(()=>StoryScorm12Packaging.VerifyScoExport(activeSco));
    var sourceStillVerified=StoryHtmlExportVerifier.Verify(destination);Require(!File.Exists(Path.Combine(destination,scoExport.RuntimeScriptPath))&&!File.Exists(Path.Combine(destination,scoExport.BootstrapScriptPath))&&sourceStillVerified.Directory==verified.Directory&&sourceStillVerified.Title==verified.Title&&sourceStillVerified.CanvasWidth==verified.CanvasWidth&&sourceStillVerified.CanvasHeight==verified.CanvasHeight&&sourceStillVerified.SlideCount==verified.SlideCount&&sourceStillVerified.ObjectCount==verified.ObjectCount&&sourceStillVerified.Files.SequenceEqual(verified.Files),"SCO export writing changed the verified static source");Reject(()=>StoryScorm12Packaging.WriteScoExport(scoExport,bootstrap,scoDirectory));Reject(()=>StoryScorm12Packaging.WriteScoExport(scoExport,bootstrap with{Sha256=new string('0',64)},Path.Combine(root,"forged-sco")));Reject(()=>StoryScorm12Packaging.WriteScoExport(scoExport,bootstrap,Path.Combine(destination,"nested-sco")));
    var renderedManifest=StoryScorm12Packaging.RenderManifest(scorm);var renderedBytes=renderedManifest.GetUtf8Bytes();Require(!renderedBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&renderedManifest.Utf8Size==renderedBytes.LongLength&&renderedManifest.Sha256==Convert.ToHexString(SHA256.HashData(renderedBytes)),"SCORM manifest bytes lost no-BOM UTF-8 size/hash evidence");
    var manifestXml=XDocument.Parse(renderedManifest.Xml,LoadOptions.PreserveWhitespace);XNamespace cp="http://www.imsproject.org/xsd/imscp_rootv1p1p2",adl="http://www.adlnet.org/xsd/adlcp_rootv1p2";var manifestRoot=manifestXml.Root!;var organizations=manifestRoot.Element(cp+"organizations")!;var organization=organizations.Element(cp+"organization")!;var item=organization.Element(cp+"item")!;var resource=manifestRoot.Element(cp+"resources")!.Element(cp+"resource")!;
    Require(manifestRoot.Name==cp+"manifest"&&(string?)manifestRoot.Attribute("identifier")==scorm.ManifestIdentifier&&(string?)organizations.Attribute("default")==scorm.OrganizationIdentifier&&(string?)organization.Attribute("identifier")==scorm.OrganizationIdentifier&&(string?)item.Attribute("identifierref")==scorm.ResourceIdentifier&&(string?)resource.Attribute(adl+"scormtype")=="asset"&&(string?)resource.Attribute("href")=="index.html"&&resource.Elements(cp+"file").Select(file=>(string)file.Attribute("href")!).SequenceEqual(scorm.Files.Select(file=>file.RelativePath)),"SCORM manifest lost namespaces, identity references, static-asset launch or exact file order");
    var scormZip=Path.Combine(root,"scorm-static-asset-"+(++serial)+".zip");var packaged=StoryScorm12Packaging.WriteStaticAssetArchive(scorm,scormZip);Require(packaged.DestinationPath==scormZip&&packaged.Size==new FileInfo(scormZip).Length&&packaged.Sha256==Hash(scormZip)&&packaged.ManifestSize==renderedManifest.Utf8Size&&packaged.ManifestSha256==renderedManifest.Sha256&&packaged.Entries.Select(entry=>entry.RelativePath).SequenceEqual(new[]{"imsmanifest.xml"}.Concat(scorm.Files.Select(file=>file.RelativePath))),"SCORM archive writer lost destination, archive, manifest or deterministic entry evidence");
    using(var package=ZipFile.OpenRead(scormZip)){Require(package.Entries.Select(entry=>entry.FullName).SequenceEqual(packaged.Entries.Select(entry=>entry.RelativePath)),"SCORM archive entry order changed");foreach(var entry in package.Entries){using var input=entry.Open();var bytes=new MemoryStream();input.CopyTo(bytes);var expected=entry.FullName=="imsmanifest.xml"?renderedBytes:File.ReadAllBytes(Path.Combine(destination,entry.FullName.Replace('/',Path.DirectorySeparatorChar)));Require(bytes.ToArray().SequenceEqual(expected)&&entry.LastWriteTime.DateTime==new DateTime(1980,1,1),"SCORM archive changed exact source bytes or fixed timestamps");}}
    var secondScormZip=Path.Combine(root,"scorm-static-asset-repeat-"+(++serial)+".zip");var packagedAgain=StoryScorm12Packaging.WriteStaticAssetArchive(scorm,secondScormZip);Require(packagedAgain.Sha256==packaged.Sha256&&File.ReadAllBytes(secondScormZip).SequenceEqual(File.ReadAllBytes(scormZip)),"Repeated SCORM archive writing was not byte deterministic");
    Reject(()=>StoryScorm12Packaging.WriteStaticAssetArchive(scorm,scormZip));Reject(()=>StoryScorm12Packaging.WriteStaticAssetArchive(scorm,Path.Combine(root,"not-a-package.txt")));Reject(()=>StoryScorm12Packaging.WriteStaticAssetArchive(scorm,Path.Combine(root,"missing-parent","course.zip")));Reject(()=>StoryScorm12Packaging.WriteStaticAssetArchive(scorm,Path.Combine(destination,"inside-source.zip")));Reject(()=>StoryScorm12Packaging.WriteStaticAssetArchive(scorm with{CourseTitle="Forged"},Path.Combine(root,"forged-scorm.zip")));
    Reject(()=>StoryScorm12Packaging.RenderManifest(scorm with{CourseTitle="Forged"}));var staleScormFolder=Path.Combine(root,"html-scorm-stale-"+(++serial));CopyExport(destination,staleScormFolder);var staleScormPlan=StoryScorm12Packaging.CreatePlan(staleScormFolder,"Safe","Course");File.WriteAllText(Path.Combine(staleScormFolder,"unexpected.txt"),"changed",new UTF8Encoding(false,true));Reject(()=>StoryScorm12Packaging.RenderManifest(staleScormPlan));var staleScormZip=Path.Combine(root,"stale-scorm.zip");Reject(()=>StoryScorm12Packaging.WriteStaticAssetArchive(staleScormPlan,staleScormZip));Require(!File.Exists(staleScormZip)&&!Directory.EnumerateFiles(root,".*.storycanvas-*.tmp",SearchOption.TopDirectoryOnly).Any(),"Rejected SCORM archive writing published output or leaked owned staging");Require(!File.Exists(Path.Combine(destination,"imsmanifest.xml"))&&!File.Exists(Path.Combine(staleScormFolder,"imsmanifest.xml")),"SCORM packaging changed the verified source folder");
    Reject(()=>StoryScorm12Packaging.CreatePlan(destination,"2026 unsafe","Course"));Reject(()=>StoryScorm12Packaging.CreatePlan(destination,"Safe"," Course "));Reject(()=>StoryScorm12Packaging.CreatePlan(destination,"Safe","Bad\u0001title"));Reject(()=>StoryScorm12Packaging.CreatePlan(corrupt,"Safe","Course"));Reject(()=>StoryScorm12Packaging.CreatePlan(active,"Safe","Course"));Require(!File.Exists(Path.Combine(destination,"imsmanifest.xml")),"SCORM planning wrote a manifest");
    Reject(()=>resolved.WriteAccessibleHtmlExport(resolvedPlan,destination));
    Reject(()=>resolved.WriteAccessibleHtmlExport(resolvedPlan with{Title="Forged"},Path.Combine(root,"html-forged-"+(++serial))));
    var staleDestination=Path.Combine(root,"html-stale-"+(++serial));resolved.UpdateText(resolved.Slides[0].Objects.Single(item=>item.Id==text),"Changed after plan");Reject(()=>resolved.WriteAccessibleHtmlExport(resolvedPlan,staleDestination));Require(!Directory.Exists(staleDestination),"Stale HTML plan created output");resolved.Undo();Require(!resolved.IsDirty&&!resolved.CanUndo,"Writer stale-plan fixture did not restore source state");
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&beforeMedia.SequenceEqual(p.GetPackagePartBytes(mediaPart))&&!p.IsDirty&&!p.CanUndo,"HTML export planning changed package bytes or history");
});
Check("Zero-asset accessible HTML export verifies through player, player ZIP, SCO and resume SCORM folders and archives",()=>
{
    // A course with no image, media or audio asset must pass every independent verifier. The static writer creates an empty assets
    // directory; the player and SCORM writers copy files only, so the verifiers must not demand a directory that is never written.
    // Found by the WPF export-dialog case: StoryHtmlPlayerVerifier, StoryScorm12ResumeOutputVerifier and StoryScorm12ScoExportVerifier
    // rejected such a course with "missing its closed ... inventory".
    const string text="11111111-1111-4111-8111-11111111111a",identifier="ZeroAsset_2026.1",exportTitle="Zero asset & <course title>";
    var source=$"<sld g='one' name='One'><shapeLst><textBox g='{text}' name='Heading' acc='true' zOrder='0'><loc l='10' t='10' r='310' b='60'/><text>Welcome</text><plain>Welcome</plain></textBox></shapeLst></sld>";
    var p=Open(Plan((One,source)));
    var plan=p.CreateAccessibleHtmlExportPlan([p.Slides[0]],new Dictionary<StoryHtmlDescriptionKey,string>(),exportTitle);
    Require(!plan.HasUnresolvedInclusion&&plan.Slides.Single().Objects.Count==1&&plan.Slides.Single().Objects[0].ImagePartName==null,"Zero-asset fixture has an asset or an unresolved inclusion decision");
    var staticDirectory=Path.Combine(root,"zero-asset-static-"+(++serial));var written=p.WriteAccessibleHtmlExport(plan,staticDirectory);var verified=StoryHtmlExportVerifier.Verify(staticDirectory);
    Require(verified.Title==exportTitle,"Zero-asset static output lost the explicit detached export title");
    var staticFiles=new[]{"index.html","integrity.json","manifest.json","styles.css"};
    Require(written.Files.Select(file=>file.RelativePath).OrderBy(path=>path,StringComparer.Ordinal).SequenceEqual(staticFiles)&&verified.SlideCount==1&&verified.Files.Select(file=>file.RelativePath).OrderBy(path=>path,StringComparer.Ordinal).SequenceEqual(staticFiles),"Zero-asset static export lost its closed four-file inventory");

    var playerPlan=StoryHtmlPlayerPackaging.CreatePlan(staticDirectory,StoryHtmlPlayerRuntime.GetScript());
    var playerDirectory=Path.Combine(root,"zero-asset-player-"+(++serial));var player=StoryHtmlPlayerPackagingWriter.WriteFresh(playerPlan,playerDirectory);var playerVerified=StoryHtmlPlayerVerifier.Verify(playerDirectory);
    Require(playerVerified.Title==exportTitle,"Zero-asset player output lost the explicit detached export title");
    Require(playerVerified.SlideCount==1&&playerVerified.Files.Select(file=>file.RelativePath).SequenceEqual(new[]{"index.html","integrity.json","manifest.json","player-policy.json","storycanvas-player.js","styles.css"})&&playerVerified.Files.Select(file=>(file.RelativePath,file.Size,file.Sha256)).SequenceEqual(player.Files.Select(file=>(file.RelativePath,file.Size,file.Sha256))),"Zero-asset player folder did not independently verify with its exact closed inventory");
    var playerZip=Path.Combine(root,"zero-asset-player-"+(++serial)+".zip");var playerArchive=StoryHtmlPlayerArchive.WriteFresh(playerDirectory,playerZip);var playerArchiveVerified=StoryHtmlPlayerArchive.Verify(playerZip);
    Require(playerArchiveVerified.Player.Title==exportTitle,"Zero-asset player archive lost the explicit detached export title");
    Require(playerArchive.Sha256==Hash(playerZip)&&playerArchiveVerified.Sha256==playerArchive.Sha256&&playerArchiveVerified.Player.SlideCount==1&&playerArchiveVerified.Player.Files.SequenceEqual(playerVerified.Files),"Zero-asset player ZIP did not independently verify to the same exact player evidence");

    var scorm=StoryScorm12Packaging.CreatePlan(staticDirectory,identifier,exportTitle);var scoPlan=StoryScorm12Packaging.CreateScoExportPlan(scorm,StoryScorm12Packaging.GetRuntimeScript());
    var scoDirectory=Path.Combine(root,"zero-asset-sco-"+(++serial));var scoWritten=StoryScorm12Packaging.WriteScoExport(scoPlan,StoryScorm12Packaging.RenderScoBootstrap(scoPlan),scoDirectory);var scoVerified=StoryScorm12Packaging.VerifyScoExport(scoDirectory);
    Require(scoVerified.Title==exportTitle,"Zero-asset SCO output lost the explicit detached export title");
    Require(scoVerified.Directory==scoDirectory&&scoVerified.CourseIdentifier==identifier&&scoVerified.LaunchHref=="index.html"&&!scoWritten.Files.Any(file=>file.RelativePath.StartsWith("assets/",StringComparison.Ordinal)),"Zero-asset SCO export did not independently verify with its exact identity and no asset files");
    var scoZip=Path.Combine(root,"zero-asset-sco-"+(++serial)+".zip");var scoPackaged=StoryScorm12Packaging.WriteScoArchive(StoryScorm12Packaging.CreateScoPackagePlan(scoDirectory),scoZip);Require(scoPackaged.DestinationPath==scoZip&&scoPackaged.Sha256==Hash(scoZip),"Zero-asset SCO archive lost its exact path or bytes");

    var integration=StoryScorm12Packaging.CreateResumeIntegrationPlan(scoPlan,StoryScorm12Packaging.GetLocationScript());var bootstrap=StoryScorm12Packaging.RenderResumeBootstrap(integration);var outputPlan=StoryScorm12Packaging.CreateResumeOutputPlan(integration,bootstrap);var metadata=StoryScorm12Packaging.RenderResumeRuntimeMetadata(outputPlan);
    var resumeDirectory=Path.Combine(root,"zero-asset-resume-"+(++serial));var resumeWritten=StoryScorm12Packaging.WriteResumeOutput(outputPlan,metadata,resumeDirectory);var resumeVerified=StoryScorm12Packaging.VerifyResumeOutput(resumeWritten.DestinationDirectory);
    Require(resumeVerified.Title==exportTitle,"Zero-asset resume output lost the explicit detached export title");
    var resumeZip=Path.Combine(root,"zero-asset-resume-"+(++serial)+".zip");var resumeArchive=StoryScorm12Packaging.WriteResumeArchive(StoryScorm12Packaging.CreateResumePackagePlan(resumeVerified.Directory),resumeZip);var resumeArchiveVerified=StoryScorm12Packaging.VerifyResumeArchive(resumeArchive.DestinationPath);
    Require(resumeArchiveVerified.Runtime.Title==exportTitle,"Zero-asset resume archive lost the explicit detached export title");
    Require(resumeVerified.CourseIdentifier==identifier&&resumeArchive.Sha256==Hash(resumeZip)&&resumeArchiveVerified.ArchiveSha256==resumeArchive.Sha256&&resumeArchiveVerified.Runtime.CourseIdentifier==identifier,"Zero-asset SCORM resume folder or archive lost exact identity or bytes");

    // The inventory stays closed: an undeclared asset file or an unexpected directory is still rejected, so the missing assets directory
    // is accepted only when no asset is declared or present.
    var undeclared=Path.Combine(root,"zero-asset-player-undeclared-"+(++serial));Directory.CreateDirectory(Path.Combine(undeclared,"assets"));foreach(var file in Directory.EnumerateFiles(playerDirectory))File.Copy(file,Path.Combine(undeclared,Path.GetFileName(file)));
    File.WriteAllBytes(Path.Combine(undeclared,"assets",new string('0',64)+".png"),[137,80,78,71,13,10,26,10]);Reject(()=>StoryHtmlPlayerVerifier.Verify(undeclared));
    var extraDirectory=Path.Combine(root,"zero-asset-player-extra-"+(++serial));Directory.CreateDirectory(Path.Combine(extraDirectory,"extra"));foreach(var file in Directory.EnumerateFiles(playerDirectory))File.Copy(file,Path.Combine(extraDirectory,Path.GetFileName(file)));Reject(()=>StoryHtmlPlayerVerifier.Verify(extraDirectory));
    Require(StoryHtmlPlayerVerifier.Verify(playerDirectory).Files.SequenceEqual(playerVerified.Files),"Closed-inventory tamper checks changed the verified zero-asset player");
});
Check("Recovery snapshots plan and atomically publish an app-owned reopenable pair without marking saved",()=>
{
    var p=Open();var sourceHash=Hash(p.FilePath);var sourceSize=new FileInfo(p.FilePath).Length;var original=p.GetPackagePartBytes(One);var recoveryRoot=Path.Combine(root,"recovery-fixture-"+(++serial),"StoryCanvas","Recovery");Directory.CreateDirectory(recoveryRoot);
    Reject(()=>p.CreateRecoverySnapshotPlan(recoveryRoot,Guid.NewGuid(),new DateTimeOffset(2026,11,24,1,0,0,TimeSpan.Zero)));
    var editable=p.Slides.Single().Objects.First(item=>item.IsEditableText);p.UpdateText(editable,"Recovery draft");var current=p.GetPackagePartBytes(One);var id=Guid.Parse("11111111-2222-4333-8444-555555555555");var captured=new DateTimeOffset(2026,11,24,1,2,3,TimeSpan.Zero);var plan=p.CreateRecoverySnapshotPlan(recoveryRoot,id,captured);
    Require(plan.RecoveryId==id&&plan.CapturedUtc==captured&&plan.SourcePath==p.FilePath&&plan.SourceSize==sourceSize&&plan.SourceSha256==sourceHash&&plan.RecoveryRoot==recoveryRoot&&Path.GetDirectoryName(plan.RecoveryDirectory)==recoveryRoot&&plan.RecoveryStoryPath==Path.Combine(plan.RecoveryDirectory,"recovery.story")&&plan.MetadataPath==Path.Combine(plan.RecoveryDirectory,"recovery.json")&&plan.SnapshotSha256.Length==64&&plan.ChangedBytes==current.LongLength&&plan.Changes is [{ PartName:One, Kind:StoryRecoveryPartKind.Modified, Size:var changedSize, Sha256:var changedSha }]&&changedSize==current.LongLength&&changedSha==Convert.ToHexString(SHA256.HashData(current)),"Recovery plan lost source, atomic-directory target, timestamp or changed-part evidence");
    Require(!Directory.Exists(plan.RecoveryDirectory)&&!File.Exists(plan.RecoveryStoryPath)&&!File.Exists(plan.MetadataPath)&&p.IsDirty&&p.CanUndo&&current.SequenceEqual(p.GetPackagePartBytes(One))&&Hash(p.FilePath)==sourceHash,"Recovery planning wrote output, changed source/package or marked the project saved");
    Reject(()=>p.CreateRecoverySnapshotPlan(recoveryRoot,Guid.Empty,captured));Reject(()=>p.CreateRecoverySnapshotPlan(recoveryRoot,Guid.NewGuid(),captured.ToOffset(TimeSpan.FromHours(1))));Reject(()=>p.CreateRecoverySnapshotPlan(root,Guid.NewGuid(),captured));
    Directory.CreateDirectory(plan.RecoveryDirectory);Reject(()=>p.CreateRecoverySnapshotPlan(recoveryRoot,id,captured));Directory.Delete(plan.RecoveryDirectory);
    Reject(()=>p.WriteRecoverySnapshot(plan with{SnapshotSha256="FORGED"}));var staleWriter=Open();staleWriter.UpdateText(staleWriter.Slides.Single().Objects.First(item=>item.IsEditableText),"First draft");var staleWriterPlan=staleWriter.CreateRecoverySnapshotPlan(recoveryRoot,Guid.Parse("22222222-3333-4444-8555-666666666666"),captured);staleWriter.UpdateText(staleWriter.Slides.Single().Objects.First(item=>item.IsEditableText),"Second draft");Reject(()=>staleWriter.WriteRecoverySnapshot(staleWriterPlan));Require(!Directory.Exists(staleWriterPlan.RecoveryDirectory),"Stale recovery plan published output");
    var written=p.WriteRecoverySnapshot(plan);Require(written.RecoveryDirectory==plan.RecoveryDirectory&&written.RecoveryStoryPath==plan.RecoveryStoryPath&&written.MetadataPath==plan.MetadataPath&&written.StorySize==new FileInfo(plan.RecoveryStoryPath).Length&&written.StorySha256==Hash(plan.RecoveryStoryPath)&&written.MetadataSize==new FileInfo(plan.MetadataPath).Length&&written.MetadataSha256==Hash(plan.MetadataPath),"Recovery writer lost final paths, sizes or hashes");
    var recovered=StoryProject.Open(plan.RecoveryStoryPath);Require(recovered.Slides.Single().Objects.First(item=>item.Id==editable.Id).Text=="Recovery draft","Recovery story did not independently reopen with the attested edit");var metadataBytes=File.ReadAllBytes(plan.MetadataPath);Require(!metadataBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF}),"Recovery metadata gained a UTF-8 BOM");using(var metadata=JsonDocument.Parse(metadataBytes))Require(metadata.RootElement.GetProperty("schema").GetString()=="storycanvas-recovery-v1"&&metadata.RootElement.GetProperty("snapshotSha256").GetString()==plan.SnapshotSha256&&metadata.RootElement.GetProperty("package").GetProperty("sha256").GetString()==written.StorySha256,"Recovery metadata lost schema, snapshot or package integrity evidence");
    Require(p.IsDirty&&p.CanUndo&&current.SequenceEqual(p.GetPackagePartBytes(One))&&Hash(p.FilePath)==sourceHash&&!Directory.EnumerateDirectories(recoveryRoot).Any(path=>Path.GetFileName(path).StartsWith(".",StringComparison.Ordinal)),"Recovery writing changed source/project history or leaked owned staging");
    (StoryProject Project,StoryRecoverySnapshotPlan Plan) MakeRecovery(string text,Guid recoveryId){var project=Open();project.UpdateText(project.Slides.Single().Objects.First(item=>item.IsEditableText),text);var candidatePlan=project.CreateRecoverySnapshotPlan(recoveryRoot,recoveryId,captured);project.WriteRecoverySnapshot(candidatePlan);return(project,candidatePlan);}
    var missingCandidate=MakeRecovery("Missing source draft",Guid.Parse("33333333-4444-4555-8666-777777777777"));var changedCandidate=MakeRecovery("Changed source draft",Guid.Parse("44444444-5555-4666-8777-888888888888"));var missingHeld=missingCandidate.Project.FilePath+".held";var changedOriginal=File.ReadAllBytes(changedCandidate.Project.FilePath);var corruptDirectory=Path.Combine(recoveryRoot,"catalog-corrupt");Directory.CreateDirectory(corruptDirectory);File.Copy(plan.RecoveryStoryPath,Path.Combine(corruptDirectory,"recovery.story"));File.Copy(plan.MetadataPath,Path.Combine(corruptDirectory,"recovery.json"));using(var corruptStream=new FileStream(Path.Combine(corruptDirectory,"recovery.story"),FileMode.Append,FileAccess.Write,FileShare.None))corruptStream.WriteByte(0);var validStoryHash=Hash(plan.RecoveryStoryPath);
    StoryRecoveryCatalogResult catalog;File.Move(missingCandidate.Project.FilePath,missingHeld);using(var changedStream=new FileStream(changedCandidate.Project.FilePath,FileMode.Append,FileAccess.Write,FileShare.None))changedStream.WriteByte(0);try{catalog=StoryRecoveryCatalog.Scan(recoveryRoot);}finally{File.Move(missingHeld,missingCandidate.Project.FilePath);File.WriteAllBytes(changedCandidate.Project.FilePath,changedOriginal);}
    Require(catalog.Candidates.Count==3&&catalog.Candidates.Single(candidate=>candidate.RecoveryId==id).SourceState==StoryRecoverySourceState.Matching&&catalog.Candidates.Single(candidate=>candidate.RecoveryId==missingCandidate.Plan.RecoveryId).SourceState==StoryRecoverySourceState.Missing&&catalog.Candidates.Single(candidate=>candidate.RecoveryId==changedCandidate.Plan.RecoveryId).SourceState==StoryRecoverySourceState.Changed&&catalog.Diagnostics.Count==1&&catalog.Diagnostics.Single().RecoveryDirectory==corruptDirectory&&Hash(plan.RecoveryStoryPath)==validStoryHash,"Recovery catalog lost valid candidates, source-state classification, bounded diagnostics or read-only behavior");
    var matching=catalog.Candidates.Single(candidate=>candidate.RecoveryId==id);var restoreDestination=Path.Combine(root,"restored-"+(++serial)+".story");var restorePlan=StoryRecoveryCatalog.CreateRestorePlan(matching,restoreDestination);Require(restorePlan is { RecoveryId:var restoreId, OriginalSourceState:StoryRecoverySourceState.Matching }&&restoreId==id&&restorePlan.RecoveryDirectory==plan.RecoveryDirectory&&restorePlan.RecoveryStoryPath==plan.RecoveryStoryPath&&restorePlan.RecoveryStorySize==written.StorySize&&restorePlan.RecoveryStorySha256==written.StorySha256&&restorePlan.OriginalSourcePath==p.FilePath&&restorePlan.DestinationPath==restoreDestination&&!File.Exists(restoreDestination),"Restore planning lost current candidate, package, source-state or fresh destination evidence");
    Reject(()=>StoryRecoveryCatalog.CreateRestorePlan(matching with{SourceState=StoryRecoverySourceState.Missing},Path.Combine(root,"forged.story")));Reject(()=>StoryRecoveryCatalog.CreateRestorePlan(matching,p.FilePath));Reject(()=>StoryRecoveryCatalog.CreateRestorePlan(matching,plan.RecoveryStoryPath));Reject(()=>StoryRecoveryCatalog.CreateRestorePlan(matching,Path.Combine(recoveryRoot,"inside.story")));var existingRestore=Path.Combine(root,"existing.story");File.WriteAllText(existingRestore,"existing",new UTF8Encoding(false,true));Reject(()=>StoryRecoveryCatalog.CreateRestorePlan(matching,existingRestore));File.Delete(existingRestore);
    var recoveryBytes=File.ReadAllBytes(plan.RecoveryStoryPath);using(var changedRecovery=new FileStream(plan.RecoveryStoryPath,FileMode.Append,FileAccess.Write,FileShare.None))changedRecovery.WriteByte(0);try{Reject(()=>StoryRecoveryCatalog.CreateRestorePlan(matching,Path.Combine(root,"stale-restore.story")));}finally{File.WriteAllBytes(plan.RecoveryStoryPath,recoveryBytes);}Require(!File.Exists(restoreDestination),"Restore planning copied or overwrote a file");
    Reject(()=>StoryRecoveryCatalog.WriteRestoreCopy(restorePlan with{DestinationPath=Path.Combine(root,"forged-copy.story")}));var recoveryMetadataHash=Hash(plan.MetadataPath);var restored=StoryRecoveryCatalog.WriteRestoreCopy(restorePlan);Require(restored.DestinationPath==restoreDestination&&restored.Size==written.StorySize&&restored.Sha256==written.StorySha256&&Hash(restoreDestination)==written.StorySha256&&StoryProject.Open(restoreDestination).Slides.Single().Objects.First(item=>item.Id==editable.Id).Text=="Recovery draft","Restore writer lost destination evidence, exact bytes or independent reopen");Require(Hash(plan.RecoveryStoryPath)==validStoryHash&&Hash(plan.MetadataPath)==recoveryMetadataHash&&Hash(p.FilePath)==sourceHash&&!Directory.EnumerateFiles(root,".*.storycanvas-*.tmp").Any(),"Restore writer changed source/recovery or leaked owned staging");Reject(()=>StoryRecoveryCatalog.WriteRestoreCopy(restorePlan));
    var stale=Open();stale.UpdateText(stale.Slides.Single().Objects.First(item=>item.IsEditableText),"Stale draft");using(var altered=new FileStream(stale.FilePath,FileMode.Append,FileAccess.Write,FileShare.None))altered.WriteByte(0);Reject(()=>stale.CreateRecoverySnapshotPlan(recoveryRoot,Guid.NewGuid(),captured));
    p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo&&Hash(p.FilePath)==sourceHash,"Recovery plan disturbed exact Undo or original source");
});
Check("Recovery retention planning only proposes redundant old matching-source snapshots for later review",()=>
{
    var recoveryRoot=Path.Combine(root,"retention-fixture-"+(++serial),"StoryCanvas","Recovery");Directory.CreateDirectory(recoveryRoot);var start=new DateTimeOffset(2026,11,1,1,0,0,TimeSpan.Zero);
    (StoryProject Project,List<StoryRecoverySnapshotPlan> Plans) MakeSeries(string prefix,int count,int identityOffset){var project=Open();var editable=project.Slides.Single().Objects.First(item=>item.IsEditableText);var plans=new List<StoryRecoverySnapshotPlan>();for(var i=0;i<count;i++){project.UpdateText(editable,prefix+" "+(i+1));var identity=new Guid(identityOffset+i,0,0,0x80,0,0,0,0,0,0,1);var plan=project.CreateRecoverySnapshotPlan(recoveryRoot,identity,start.AddDays(i));project.WriteRecoverySnapshot(plan);plans.Add(plan);}return(project,plans);}
    var matching=MakeSeries("Matching",3,100);var changed=MakeSeries("Changed",2,200);var missing=MakeSeries("Missing",1,300);var changedBytes=File.ReadAllBytes(changed.Project.FilePath);var missingHeld=missing.Project.FilePath+".held";using(var stream=new FileStream(changed.Project.FilePath,FileMode.Append,FileAccess.Write,FileShare.None))stream.WriteByte(0);File.Move(missing.Project.FilePath,missingHeld);
    StoryRecoveryCatalogResult? catalog=null;StoryRecoveryRetentionPlan plan;try
    {
        catalog=StoryRecoveryCatalog.Scan(recoveryRoot);Require(catalog.Candidates.Count==6&&catalog.Diagnostics.Count==0,"Retention fixture did not catalog all exact candidates");var before=Directory.EnumerateFiles(recoveryRoot,"*",SearchOption.AllDirectories).ToDictionary(path=>path,path=>Hash(path),StringComparer.Ordinal);plan=StoryRecoveryCatalog.CreateRetentionPlan(catalog,1,TimeSpan.FromDays(3),start.AddDays(10));var after=Directory.EnumerateFiles(recoveryRoot,"*",SearchOption.AllDirectories).ToDictionary(path=>path,path=>Hash(path),StringComparer.Ordinal);
        Require(before.Count==after.Count&&before.All(pair=>after.TryGetValue(pair.Key,out var hash)&&hash==pair.Value),"Retention planning changed recovery files");Require(plan.KeepNewestPerSource==1&&plan.MinimumAge==TimeSpan.FromDays(3)&&plan.EvaluatedUtc==start.AddDays(10)&&plan.ReviewBeforeUtc==start.AddDays(7)&&plan.Items.Count==6&&plan.RetainedCount==4&&plan.ReviewCount==2&&plan.ReviewBytes==matching.Plans.Take(2).Sum(item=>new FileInfo(item.RecoveryStoryPath).Length),"Retention plan lost policy, cutoff, disposition counts or review bytes");
        var matchingItems=plan.Items.Where(item=>item.SourcePath==matching.Project.FilePath).ToArray();Require(matchingItems.Length==3&&matchingItems[0].RecoveryId==matching.Plans[2].RecoveryId&&matchingItems[0].Disposition==StoryRecoveryRetentionDisposition.Retain&&matchingItems[0].Reasons==StoryRecoveryRetentionReason.NewestForSource&&matchingItems.Skip(1).All(item=>item.Disposition==StoryRecoveryRetentionDisposition.ReviewForCleanup&&item.Reasons==StoryRecoveryRetentionReason.RedundantOlderMatchingSource),"Matching-source retention lost newest ordering or conservative old-review boundary");
        Require(plan.Items.Where(item=>item.SourcePath==changed.Project.FilePath).All(item=>item.Disposition==StoryRecoveryRetentionDisposition.Retain&&item.Reasons.HasFlag(StoryRecoveryRetentionReason.OriginalSourceUnavailable))&&plan.Items.Single(item=>item.SourcePath==missing.Project.FilePath) is { SourceState:StoryRecoverySourceState.Missing, Disposition:StoryRecoveryRetentionDisposition.Retain } missingItem&&missingItem.Reasons.HasFlag(StoryRecoveryRetentionReason.OnlyRecoveryForSource)&&missingItem.Reasons.HasFlag(StoryRecoveryRetentionReason.OriginalSourceUnavailable),"Retention plan proposed changed, missing or unique recovery evidence for cleanup review");
        Reject(()=>StoryRecoveryCatalog.CreateRetentionPlan(new StoryRecoveryCatalogResult(catalog.Candidates.Append(catalog.Candidates[0]).ToArray(),catalog.Diagnostics),1,TimeSpan.Zero,start.AddDays(10)));Reject(()=>StoryRecoveryCatalog.CreateRetentionPlan(new StoryRecoveryCatalogResult([catalog.Candidates[0] with{PackageSize=1}],catalog.Diagnostics),1,TimeSpan.Zero,start.AddDays(10)));Reject(()=>StoryRecoveryCatalog.CreateRetentionPlan(catalog,0,TimeSpan.Zero,start.AddDays(10)));Reject(()=>StoryRecoveryCatalog.CreateRetentionPlan(catalog,1,TimeSpan.FromDays(-1),start.AddDays(10)));Reject(()=>StoryRecoveryCatalog.CreateRetentionPlan(catalog,1,TimeSpan.Zero,start.AddDays(10).ToOffset(TimeSpan.FromHours(1))));
        var quarantineItem=matchingItems[1];var quarantineRoot=Path.Combine(Path.GetDirectoryName(recoveryRoot)!,"RecoveryTrash");var quarantinePlan=StoryRecoveryCatalog.CreateQuarantinePlan(plan,quarantineItem,quarantineRoot);Require(!Directory.Exists(quarantineRoot)&&Directory.Exists(quarantinePlan.SourceDirectory)&&!Directory.Exists(quarantinePlan.DestinationDirectory)&&quarantinePlan.RecoveryId==quarantineItem.RecoveryId&&quarantinePlan.PackageSize==quarantineItem.PackageSize&&quarantinePlan.PackageSha256==quarantineItem.PackageSha256,"Quarantine planning wrote output or lost the selected redundant recovery evidence");Reject(()=>StoryRecoveryCatalog.CreateQuarantinePlan(plan,matchingItems[0],quarantineRoot));Reject(()=>StoryRecoveryCatalog.CreateQuarantinePlan(plan,quarantineItem with{PackageSize=1},quarantineRoot));Reject(()=>StoryRecoveryCatalog.Quarantine(quarantinePlan with{PackageSize=1}));var sourceMetadataHash=Hash(Path.Combine(quarantinePlan.SourceDirectory,"recovery.json"));var quarantined=StoryRecoveryCatalog.Quarantine(quarantinePlan);Require(!Directory.Exists(quarantinePlan.SourceDirectory)&&Directory.Exists(quarantinePlan.DestinationDirectory)&&quarantined.RecoveryId==quarantineItem.RecoveryId&&quarantined.PackageSize==quarantineItem.PackageSize&&quarantined.PackageSha256==quarantineItem.PackageSha256&&Hash(Path.Combine(quarantinePlan.DestinationDirectory,"recovery.json"))==sourceMetadataHash&&StoryRecoveryCatalog.Scan(recoveryRoot).Candidates.Count==5,"Quarantine did not atomically move one selected exact recovery or retain its evidence");Reject(()=>StoryRecoveryCatalog.Quarantine(quarantinePlan));Require(Directory.Exists(quarantinePlan.DestinationDirectory),"Rejected repeat quarantine removed the recoverable evidence");
        var trashCatalog=StoryRecoveryCatalog.ScanRecoveryTrash(quarantineRoot);Require(trashCatalog.Diagnostics.Count==0&&trashCatalog.Entries is [{ RecoveryId:var trashId, SourceState:StoryRecoverySourceState.Matching }]&&trashId==quarantineItem.RecoveryId&&trashCatalog.Entries[0].QuarantineDirectory==quarantinePlan.DestinationDirectory&&trashCatalog.Entries[0].PackageSize==quarantineItem.PackageSize&&trashCatalog.Entries[0].PackageSha256==quarantineItem.PackageSha256,"RecoveryTrash catalog lost the exact quarantined recovery evidence");Reject(()=>StoryRecoveryCatalog.CreateQuarantineRestorePlan(trashCatalog.Entries[0] with{PackageSize=1},recoveryRoot));var restorePlan=StoryRecoveryCatalog.CreateQuarantineRestorePlan(trashCatalog.Entries[0],recoveryRoot);Require(Directory.Exists(restorePlan.SourceDirectory)&&!Directory.Exists(restorePlan.DestinationDirectory)&&restorePlan.DestinationDirectory==quarantinePlan.SourceDirectory&&restorePlan.PackageSha256==quarantineItem.PackageSha256,"Quarantine restore planning wrote output or lost the exact original destination/evidence");Reject(()=>StoryRecoveryCatalog.RestoreQuarantinedRecovery(restorePlan with{PackageSize=1}));var restoredQuarantine=StoryRecoveryCatalog.RestoreQuarantinedRecovery(restorePlan);Require(!Directory.Exists(quarantinePlan.DestinationDirectory)&&Directory.Exists(quarantinePlan.SourceDirectory)&&restoredQuarantine.RecoveryId==quarantineItem.RecoveryId&&restoredQuarantine.PackageSha256==quarantineItem.PackageSha256&&Hash(Path.Combine(quarantinePlan.SourceDirectory,"recovery.json"))==sourceMetadataHash&&StoryRecoveryCatalog.Scan(recoveryRoot).Candidates.Count==6&&StoryRecoveryCatalog.ScanRecoveryTrash(quarantineRoot).Entries.Count==0,"Quarantine restore did not atomically return exactly one recovery with unchanged evidence");Reject(()=>StoryRecoveryCatalog.RestoreQuarantinedRecovery(restorePlan));Require(Directory.Exists(quarantinePlan.SourceDirectory),"Rejected repeat quarantine restore removed the recovered evidence");
    }
    finally{File.Move(missingHeld,missing.Project.FilePath);File.WriteAllBytes(changed.Project.FilePath,changedBytes);}
    Require(catalog!=null,"Retention fixture did not return a catalog");Reject(()=>StoryRecoveryCatalog.CreateRetentionPlan(catalog!,1,TimeSpan.Zero,start.AddDays(10)));
});
Check("Manual recovery selection requires one current candidate and writes only a new attested copy",()=>
{
    var project=Open();var sourceHash=Hash(project.FilePath);var editable=project.Slides.Single().Objects.First(item=>item.IsEditableText);project.UpdateText(editable,"Manually selected recovery");var recoveryRoot=Path.Combine(root,"selection-fixture-"+(++serial),"StoryCanvas","Recovery");Directory.CreateDirectory(recoveryRoot);var snapshot=project.CreateRecoverySnapshotPlan(recoveryRoot,Guid.Parse("55555555-6666-4777-8888-999999999999"),new DateTimeOffset(2026,11,24,1,30,0,TimeSpan.Zero));var written=project.WriteRecoverySnapshot(snapshot);var catalog=StoryRecoveryCatalog.Scan(recoveryRoot);var recoveryHash=Hash(snapshot.RecoveryStoryPath);var metadataHash=Hash(snapshot.MetadataPath);var session=StoryRecoveryCatalog.CreateSelectionSession(catalog);
    Require(session.Items is [{ RecoveryId:var selectedId, SourceState:StoryRecoverySourceState.Matching }]&&selectedId==snapshot.RecoveryId&&session.Items[0].CapturedUtc==snapshot.CapturedUtc&&session.Items[0].SourcePath==project.FilePath&&session.Items[0].SourceSize==snapshot.SourceSize&&session.Items[0].SourceSha256==snapshot.SourceSha256&&session.Items[0].RecoveryDirectory==snapshot.RecoveryDirectory&&session.Items[0].PackageSize==written.StorySize&&session.Items[0].PackageSha256==written.StorySha256&&session.Diagnostics.Count==0,"Selection session lost detached candidate, source-state or exact package evidence");
    var destination=Path.Combine(root,"selected-restore-"+(++serial)+".story");var plan=session.CreateRestorePlan(session.Items[0].RecoveryId,destination);Require(!File.Exists(destination)&&plan.RecoveryId==session.Items[0].RecoveryId&&plan.DestinationPath==destination,"Manual selection planning created output or lost the chosen destination");Reject(()=>session.CreateRestorePlan(Guid.NewGuid(),Path.Combine(root,"unknown-selection.story")));Reject(()=>StoryRecoveryCatalog.CreateSelectionSession(new StoryRecoveryCatalogResult([catalog.Candidates[0] with{PackageSha256="FORGED"}],catalog.Diagnostics)));var direct=StoryRecoveryCatalog.CreateRestorePlan(catalog.Candidates[0],Path.Combine(root,"foreign-session-plan.story"));Reject(()=>session.RestoreCopy(direct));Reject(()=>session.RestoreCopy(plan with{DestinationPath=Path.Combine(root,"forged-session-plan.story")}));
    var restored=session.RestoreCopy(plan);Require(restored.DestinationPath==destination&&restored.Size==written.StorySize&&restored.Sha256==written.StorySha256&&Hash(destination)==written.StorySha256&&StoryProject.Open(destination).Slides.Single().Objects.First(item=>item.Id==editable.Id).Text=="Manually selected recovery","Manual selection did not produce the exact independently reopenable copy");Require(Hash(project.FilePath)==sourceHash&&Hash(snapshot.RecoveryStoryPath)==recoveryHash&&Hash(snapshot.MetadataPath)==metadataHash&&!Directory.EnumerateFiles(root,".*.storycanvas-*.tmp").Any(),"Manual selection changed source/recovery evidence or leaked staging");Reject(()=>session.RestoreCopy(plan));
    var recoveryBytes=File.ReadAllBytes(snapshot.RecoveryStoryPath);using(var stream=new FileStream(snapshot.RecoveryStoryPath,FileMode.Append,FileAccess.Write,FileShare.None))stream.WriteByte(0);try{Reject(()=>StoryRecoveryCatalog.CreateSelectionSession(catalog));}finally{File.WriteAllBytes(snapshot.RecoveryStoryPath,recoveryBytes);}
});
Check("Recovery scheduling is a pure bounded current-project dirty/in-flight/interval/retry decision",()=>
{
    var project=Open();var now=new DateTimeOffset(2026,11,24,2,30,0,TimeSpan.Zero);var id=Guid.Parse("77777777-8888-4999-8aaa-bbbbbbbbbbbb");var request=new StoryRecoveryScheduleRequest(true,false,TimeSpan.FromMinutes(5),TimeSpan.FromSeconds(30),now,null,null,id);var clean=project.EvaluateRecoverySnapshotSchedule(request);Require(clean is { Reason:StoryRecoveryScheduleReason.ProjectClean, ShouldSnapshot:false, NextEligibleUtc:null }&&clean.RecoveryId==id&&clean.CapturedUtc==now&&clean.SourcePath==project.FilePath&&clean.PendingChanges==0,"Clean scheduling lost caller identity/time/source or incorrectly requested a snapshot");
    var editable=project.Slides.Single().Objects.First(item=>item.IsEditableText);project.UpdateText(editable,"Scheduled recovery draft");var dirtyBytes=project.GetPackagePartBytes(One);var pending=project.PendingChanges;var ready=project.EvaluateRecoverySnapshotSchedule(request);Require(ready is { Reason:StoryRecoveryScheduleReason.Ready, ShouldSnapshot:true }&&ready.NextEligibleUtc==now&&ready.PendingChanges==pending,"Dirty first scheduling decision was not immediately ready");
    var interval=project.EvaluateRecoverySnapshotSchedule(request with{LastSuccessfulSnapshotUtc=now.AddMinutes(-2)});Require(interval is { Reason:StoryRecoveryScheduleReason.IntervalPending, ShouldSnapshot:false }&&interval.NextEligibleUtc==now.AddMinutes(3),"Scheduling lost the caller interval boundary");var retry=project.EvaluateRecoverySnapshotSchedule(request with{LastSuccessfulSnapshotUtc=now.AddMinutes(-10),LastFailedAttemptUtc=now.AddSeconds(-20)});Require(retry is { Reason:StoryRecoveryScheduleReason.RetryPending, ShouldSnapshot:false }&&retry.NextEligibleUtc==now.AddSeconds(10),"Scheduling lost retry backoff after a current failure");var recovered=project.EvaluateRecoverySnapshotSchedule(request with{LastSuccessfulSnapshotUtc=now.AddMinutes(-2),LastFailedAttemptUtc=now.AddMinutes(-3)});Require(recovered.Reason==StoryRecoveryScheduleReason.IntervalPending&&recovered.NextEligibleUtc==now.AddMinutes(3),"A failure older than success incorrectly delayed the next interval");
    Require(project.EvaluateRecoverySnapshotSchedule(request with{IsCurrentProject=false}).Reason==StoryRecoveryScheduleReason.ProjectNotCurrent&&project.EvaluateRecoverySnapshotSchedule(request with{IsWriteInFlight=true}).Reason==StoryRecoveryScheduleReason.WriteInFlight,"Scheduling ignored current-project or one-in-flight exclusion");Reject(()=>project.EvaluateRecoverySnapshotSchedule(request with{SnapshotInterval=TimeSpan.FromSeconds(59)}));Reject(()=>project.EvaluateRecoverySnapshotSchedule(request with{RetryBackoff=TimeSpan.FromSeconds(9)}));Reject(()=>project.EvaluateRecoverySnapshotSchedule(request with{EvaluatedUtc=now.ToOffset(TimeSpan.FromHours(1))}));Reject(()=>project.EvaluateRecoverySnapshotSchedule(request with{LastSuccessfulSnapshotUtc=now.AddSeconds(1)}));Reject(()=>project.EvaluateRecoverySnapshotSchedule(request with{RecoveryId=Guid.Empty}));Require(dirtyBytes.SequenceEqual(project.GetPackagePartBytes(One))&&project.PendingChanges==pending&&project.IsDirty&&project.CanUndo,"Recovery scheduling changed package bytes or history");
});
Check("Persistent recovery preference storage is app-owned, atomic, strict and fail-closed",()=>
{
    var parent=Path.Combine(root,"recovery-preference-fixture-"+(++serial));Directory.CreateDirectory(parent);var directory=Path.Combine(parent,"StoryCanvas");var missing=StoryRecoveryPreferenceStore.Read(directory);Require(!missing.Exists&&missing.IsValid&&!missing.RememberChoice&&!missing.AutomaticSnapshots&&!Directory.Exists(directory),"Missing recovery preference did not remain a no-write disabled default");
    var enabled=StoryRecoveryPreferenceStore.Write(directory,true,true);var enabledBytes=File.ReadAllBytes(enabled.PreferencePath);var loaded=StoryRecoveryPreferenceStore.Read(directory);Require(enabled.PreferencePath==Path.Combine(directory,"recovery-preferences.json")&&enabled.Size==enabledBytes.LongLength&&enabled.Sha256==Convert.ToHexString(SHA256.HashData(enabledBytes))&&!enabledBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&loaded is { Exists:true, IsValid:true, RememberChoice:true, AutomaticSnapshots:true }&&!Directory.EnumerateFiles(directory,".*.storycanvas-*.tmp").Any(),"Enabled recovery preference lost exact bytes/hash, strict UTF-8, state or staging cleanup");
    var disabled=StoryRecoveryPreferenceStore.Write(directory,false,true);loaded=StoryRecoveryPreferenceStore.Read(directory);Require(disabled is { RememberChoice:false, AutomaticSnapshots:false }&&loaded is { Exists:true, IsValid:true, RememberChoice:false, AutomaticSnapshots:false },"Disabling remembered recovery did not force automatic snapshots off");
    var validBytes=File.ReadAllBytes(disabled.PreferencePath);File.WriteAllText(disabled.PreferencePath,"{\"schema\":\"storycanvas-recovery-preferences-v1\",\"rememberChoice\":false,\"automaticSnapshots\":true}",new UTF8Encoding(false,true));var invalid=StoryRecoveryPreferenceStore.Read(directory);Require(invalid is { Exists:true, IsValid:false, RememberChoice:false, AutomaticSnapshots:false }&&invalid.Diagnostic.Contains("ignored",StringComparison.OrdinalIgnoreCase),"Invalid saved recovery preference did not fail closed with a diagnostic");File.WriteAllBytes(disabled.PreferencePath,validBytes);loaded=StoryRecoveryPreferenceStore.Read(directory);Require(loaded.IsValid&&!loaded.AutomaticSnapshots,"Recovery preference fixture did not restore its valid disabled state");
    Reject(()=>StoryRecoveryPreferenceStore.Read(Path.Combine(parent,"NotStoryCanvas")));Reject(()=>StoryRecoveryPreferenceStore.Write(Path.Combine(parent,"NotStoryCanvas"),true,true));
});
Check("Crash-session marker planning binds exact source/session evidence without writing or changing project state",()=>
{
    var project=Open();var sourceHash=Hash(project.FilePath);var sourceSize=new FileInfo(project.FilePath).Length;var sourcePart=project.GetPackagePartBytes(One);var rootPath=Path.Combine(root,"crash-marker-fixture-"+(++serial),"StoryCanvas","Session");Directory.CreateDirectory(rootPath);var id=Guid.Parse("88888888-9999-4aaa-8bbb-cccccccccccc");var started=new DateTimeOffset(2026,11,24,4,0,0,TimeSpan.Zero);var plan=project.CreateCrashSessionMarkerPlan(rootPath,id,started);
    Require(plan.SessionId==id&&plan.StartedUtc==started&&plan.SessionRoot==rootPath&&plan.MarkerPath==Path.Combine(rootPath,"active-session.json")&&plan.SourcePath==project.FilePath&&plan.SourceSize==sourceSize&&plan.SourceSha256==sourceHash&&plan.MarkerSize>0&&plan.MarkerSha256.Length==64,"Crash-marker plan lost session, path, source or marker integrity evidence");Require(!File.Exists(plan.MarkerPath)&&!Directory.EnumerateFileSystemEntries(rootPath).Any()&&sourcePart.SequenceEqual(project.GetPackagePartBytes(One))&&!project.IsDirty&&!project.CanUndo,"Crash-marker planning wrote output or changed project/package history");
    Reject(()=>project.CreateCrashSessionMarkerPlan(rootPath,Guid.Empty,started));Reject(()=>project.CreateCrashSessionMarkerPlan(rootPath,Guid.NewGuid(),started.ToOffset(TimeSpan.FromHours(1))));Reject(()=>project.CreateCrashSessionMarkerPlan(root,Guid.NewGuid(),started));File.WriteAllText(plan.MarkerPath,"existing",new UTF8Encoding(false,true));Reject(()=>project.CreateCrashSessionMarkerPlan(rootPath,Guid.NewGuid(),started));File.Delete(plan.MarkerPath);Reject(()=>project.WriteCrashSessionMarker(plan with{MarkerSha256="FORGED"}));var written=project.WriteCrashSessionMarker(plan);var markerBytes=File.ReadAllBytes(plan.MarkerPath);Require(written.SessionId==id&&written.MarkerPath==plan.MarkerPath&&written.Size==plan.MarkerSize&&written.Sha256==plan.MarkerSha256&&markerBytes.LongLength==plan.MarkerSize&&Hash(plan.MarkerPath)==plan.MarkerSha256&&!markerBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&!Directory.EnumerateFiles(rootPath,".active-session.*.tmp").Any(),"Crash-marker writer lost exact evidence, no-BOM bytes or staging cleanup");using(var marker=JsonDocument.Parse(markerBytes))Require(marker.RootElement.GetProperty("schema").GetString()=="storycanvas-session-v1"&&marker.RootElement.GetProperty("sessionId").GetGuid()==id&&marker.RootElement.GetProperty("source").GetProperty("sha256").GetString()==sourceHash,"Crash-marker writer lost closed session/source evidence");Reject(()=>project.WriteCrashSessionMarker(plan));Reject(()=>project.CompleteCleanShutdown(written,false,started.AddMinutes(1)));Reject(()=>project.CompleteCleanShutdown(written with{Size=1},true,started.AddMinutes(1)));using(var stream=new FileStream(plan.MarkerPath,FileMode.Append,FileAccess.Write,FileShare.None))stream.WriteByte(0);try{Reject(()=>project.CompleteCleanShutdown(written,true,started.AddMinutes(1)));}finally{File.WriteAllBytes(plan.MarkerPath,markerBytes);}var removed=project.CompleteCleanShutdown(written,true,started.AddMinutes(1));Require(removed.SessionId==id&&removed.MarkerPath==plan.MarkerPath&&removed.CompletedUtc==started.AddMinutes(1)&&!File.Exists(plan.MarkerPath)&&sourcePart.SequenceEqual(project.GetPackagePartBytes(One))&&!project.IsDirty&&!project.CanUndo,"Clean shutdown removed the wrong marker or changed project state");Reject(()=>project.CompleteCleanShutdown(written,true,started.AddMinutes(2)));var original=File.ReadAllBytes(project.FilePath);using(var stream=new FileStream(project.FilePath,FileMode.Append,FileAccess.Write,FileShare.None))stream.WriteByte(0);try{Reject(()=>project.CreateCrashSessionMarkerPlan(rootPath,Guid.NewGuid(),started));}finally{File.WriteAllBytes(project.FilePath,original);}Require(Hash(project.FilePath)==sourceHash&&!Directory.EnumerateFileSystemEntries(rootPath).Any(),"Crash-marker rejection changed source or left output");
});
Check("Prior-session marker reading is strict, read-only and classifies source state without inferring a crash",()=>
{
    var project=Open();var rootPath=Path.Combine(root,"prior-session-fixture-"+(++serial),"StoryCanvas","Session");Directory.CreateDirectory(rootPath);var id=Guid.Parse("99999999-aaaa-4bbb-8ccc-dddddddddddd");var started=new DateTimeOffset(2026,11,24,4,30,0,TimeSpan.Zero);var plan=project.CreateCrashSessionMarkerPlan(rootPath,id,started);project.WriteCrashSessionMarker(plan);var markerHash=Hash(plan.MarkerPath);var sourceHash=Hash(project.FilePath);var matching=StoryPriorSessionMarkerReader.Read(rootPath);Require(matching.SessionId==id&&matching.StartedUtc==started&&matching.MarkerPath==plan.MarkerPath&&matching.MarkerSize==plan.MarkerSize&&matching.MarkerSha256==plan.MarkerSha256&&matching.SourcePath==project.FilePath&&matching.SourceSize==plan.SourceSize&&matching.SourceSha256==plan.SourceSha256&&matching.SourceState==StoryRecoverySourceState.Matching,"Prior-session reader lost exact marker/source evidence");
    var original=File.ReadAllBytes(project.FilePath);using(var stream=new FileStream(project.FilePath,FileMode.Append,FileAccess.Write,FileShare.None))stream.WriteByte(0);Require(StoryPriorSessionMarkerReader.Read(rootPath).SourceState==StoryRecoverySourceState.Changed,"Prior-session reader did not classify a changed source");File.WriteAllBytes(project.FilePath,original);var held=project.FilePath+".prior-held";File.Move(project.FilePath,held);try{Require(StoryPriorSessionMarkerReader.Read(rootPath).SourceState==StoryRecoverySourceState.Missing,"Prior-session reader did not classify a missing source");}finally{File.Move(held,project.FilePath);}var markerBytes=File.ReadAllBytes(plan.MarkerPath);using(var stream=new FileStream(plan.MarkerPath,FileMode.Append,FileAccess.Write,FileShare.None))stream.WriteByte(0);try{Reject(()=>StoryPriorSessionMarkerReader.Read(rootPath));}finally{File.WriteAllBytes(plan.MarkerPath,markerBytes);}Require(Hash(plan.MarkerPath)==markerHash&&Hash(project.FilePath)==sourceHash&&!project.IsDirty&&!project.CanUndo,"Prior-session reading changed marker/source/project state");
});
Check("Detached diagnostics report revalidates exact project/recovery/retention/session evidence without repair",()=>
{
    var project=Open();var sourceHash=Hash(project.FilePath);var editable=project.Slides.Single().Objects.First(item=>item.IsEditableText);project.UpdateText(editable,"Diagnostics recovery draft");var dirty=project.GetPackagePartBytes(One);var recoveryRoot=Path.Combine(root,"diagnostics-fixture-"+(++serial),"StoryCanvas","Recovery");Directory.CreateDirectory(recoveryRoot);var snapshot=project.CreateRecoverySnapshotPlan(recoveryRoot,Guid.Parse("aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeee1"),new DateTimeOffset(2026,11,24,5,30,0,TimeSpan.Zero));project.WriteRecoverySnapshot(snapshot);var catalog=StoryRecoveryCatalog.Scan(recoveryRoot);var retention=StoryRecoveryCatalog.CreateRetentionPlan(catalog,1,TimeSpan.FromDays(7),new DateTimeOffset(2026,11,24,6,0,0,TimeSpan.Zero));var sessionRoot=Path.Combine(root,"diagnostics-session-"+(++serial),"StoryCanvas","Session");Directory.CreateDirectory(sessionRoot);var marker=project.CreateCrashSessionMarkerPlan(sessionRoot,Guid.Parse("aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeee2"),new DateTimeOffset(2026,11,24,5,0,0,TimeSpan.Zero));project.WriteCrashSessionMarker(marker);var prior=StoryPriorSessionMarkerReader.Read(sessionRoot);var markerHash=Hash(marker.MarkerPath);var generated=new DateTimeOffset(2026,11,24,6,30,0,TimeSpan.Zero);var report=project.CreateDiagnosticsReport(catalog,retention,prior,generated);var again=project.CreateDiagnosticsReport(catalog,retention,prior,generated);
    Require(report.GeneratedUtc==generated&&report.Project.SourcePath==project.FilePath&&report.Project.SourceSha256==sourceHash&&report.Project.SourceMatchesOpenedBytes&&report.Project.IsDirty&&report.Project.PendingChanges==project.PendingChanges&&report.Recovery is { CandidateCount:1, CatalogDiagnosticCount:0, MatchingCount:1, ChangedCount:0, MissingCount:0, RetainedCount:1, ReviewCount:0 }&&report.Recovery.PackageBytes==new FileInfo(snapshot.RecoveryStoryPath).Length&&report.PriorSession==prior&&report.Limits is { MaximumPackageParts:30000, MaximumRecoveryEntries:1024, MaximumPriorSessionMarkerBytes:1048576 }&&report.Notices.Any(item=>item.Code=="PRIOR_SESSION_MARKER")&&report.EvidenceSha256.Length==64&&report.EvidenceSha256==again.EvidenceSha256,"Diagnostics report lost exact project/recovery/session/limit evidence or deterministic hash");var rendered=StoryDiagnosticsTextRenderer.Render(report);var renderedAgain=StoryDiagnosticsTextRenderer.Render(again);var renderedBytes=new UTF8Encoding(false,true).GetBytes(rendered.Text);Require(rendered==renderedAgain&&rendered.ReportEvidenceSha256==report.EvidenceSha256&&rendered.Utf8Size==renderedBytes.LongLength&&rendered.Utf8Sha256==Convert.ToHexString(SHA256.HashData(renderedBytes))&&!renderedBytes.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&!rendered.Text.Contains('\r')&&rendered.Text.EndsWith('\n')&&rendered.Text.Contains(project.FilePath,StringComparison.Ordinal)&&rendered.Text.Contains(snapshot.SourceSha256,StringComparison.Ordinal)&&rendered.Text.Contains(marker.MarkerSha256,StringComparison.Ordinal)&&rendered.Text.Contains("Candidates: 1",StringComparison.Ordinal)&&rendered.Text.Contains("[Information] PRIOR_SESSION_MARKER",StringComparison.Ordinal)&&rendered.Text.Contains("did not repair, delete, restore, open, save, or publish",StringComparison.Ordinal),"Diagnostics text rendering lost deterministic UTF-8, exact evidence or the read-only boundary");var exportRoot=Path.Combine(root,"diagnostics-export-"+(++serial));Directory.CreateDirectory(exportRoot);var destination=Path.Combine(exportRoot,"current-diagnostics.txt");var written=StoryDiagnosticsTextWriter.WriteFresh(rendered,destination);var exported=File.ReadAllBytes(destination);Require(written.DestinationPath==destination&&written.Size==rendered.Utf8Size&&written.Sha256==rendered.Utf8Sha256&&written.ReportEvidenceSha256==rendered.ReportEvidenceSha256&&exported.SequenceEqual(renderedBytes)&&!exported.AsSpan().StartsWith(new byte[]{0xEF,0xBB,0xBF})&&Hash(destination)==rendered.Utf8Sha256,"Diagnostics writer lost the fresh destination, exact no-BOM bytes or text/report hash evidence");var detached=new StoryDiagnosticsTextDocument(rendered.Text,rendered.Utf8Size,rendered.Utf8Sha256,rendered.ReportEvidenceSha256);Reject(()=>StoryDiagnosticsTextWriter.WriteFresh(detached,Path.Combine(exportRoot,"detached.txt")));Reject(()=>StoryDiagnosticsTextWriter.WriteFresh(rendered,destination));Reject(()=>StoryDiagnosticsTextWriter.WriteFresh(rendered,Path.Combine(exportRoot,"wrong.log")));Reject(()=>StoryDiagnosticsTextWriter.WriteFresh(rendered,Path.Combine(exportRoot,"missing","missing.txt")));var directoryDestination=Path.Combine(exportRoot,"directory.txt");Directory.CreateDirectory(directoryDestination);Reject(()=>StoryDiagnosticsTextWriter.WriteFresh(rendered,directoryDestination));Require(!Directory.EnumerateFiles(exportRoot,".*.storycanvas-*.tmp",SearchOption.TopDirectoryOnly).Any(),"Diagnostics writer leaked owned staging after rejection");Reject(()=>StoryDiagnosticsTextRenderer.Render(report with{EvidenceSha256=new string('0',64)}));Reject(()=>StoryDiagnosticsTextRenderer.Render(report with{Project=report.Project with{SlideCount=report.Project.SlideCount+1}}));Reject(()=>project.CreateDiagnosticsReport(catalog,retention with{ReviewCount=1},prior,generated));var markerBytes=File.ReadAllBytes(marker.MarkerPath);using(var stream=new FileStream(marker.MarkerPath,FileMode.Append,FileAccess.Write,FileShare.None))stream.WriteByte(0);try{Reject(()=>project.CreateDiagnosticsReport(catalog,retention,prior,generated));}finally{File.WriteAllBytes(marker.MarkerPath,markerBytes);}Require(Hash(project.FilePath)==sourceHash&&Hash(marker.MarkerPath)==markerHash&&dirty.SequenceEqual(project.GetPackagePartBytes(One))&&project.IsDirty&&project.CanUndo,"Diagnostics reporting, rendering or writing changed source/marker/package history");
});
Check("Synthetic preview relative actions are pure, bounded and cycle guarded",()=>
{
    var p=Open();AddSlide(p);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var evaluator=new StoryPreviewSyntheticActionEvaluator(p);var beforeOne=p.GetPackagePartBytes(One);var beforeTwo=p.GetPackagePartBytes(Two);
    var observations=new StoryPreviewEvent[]{new(1,StoryPreviewEventKind.TimelineStart,p.Slides[0].Id,One,0),new(2,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000)};
    var decisions=evaluator.Evaluate(observations,[new(One,StoryPreviewRelativeAction.Next)]);Require(decisions is [{ EventSequence:2, SourceSlidePartName:One, DestinationSlidePartName:Two, Action:StoryPreviewRelativeAction.Next }],"Synthetic Next did not map the queued timeline end to the adjacent slide");
    decisions=evaluator.Evaluate([new(3,StoryPreviewEventKind.TimelineEnd,p.Slides[1].Id,Two,5000)],[new(Two,StoryPreviewRelativeAction.Previous)]);Require(decisions.Single().DestinationSlidePartName==One,"Synthetic Previous did not resolve the adjacent slide");
    Require(evaluator.Evaluate([new(4,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000)],[new(One,StoryPreviewRelativeAction.Previous)]).Count==0,"Boundary Previous wrapped or invented a destination");
    Reject(()=>evaluator.Evaluate([new(5,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000),new(6,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000)],[new(One,StoryPreviewRelativeAction.Next)]));
    Reject(()=>evaluator.Evaluate([new(7,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000),new(8,StoryPreviewEventKind.TimelineEnd,p.Slides[1].Id,Two,5000)],[new(One,StoryPreviewRelativeAction.Next),new(Two,StoryPreviewRelativeAction.Previous)]));
    Reject(()=>evaluator.Evaluate([new(9,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000),new(10,StoryPreviewEventKind.TimelineEnd,p.Slides[1].Id,Two,5000)],[new(One,StoryPreviewRelativeAction.Next),new(Two,StoryPreviewRelativeAction.Previous)],1));
    Reject(()=>evaluator.Evaluate([new(12,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000),new(11,StoryPreviewEventKind.TimelineEnd,p.Slides[1].Id,Two,5000)],[]));
    Require(beforeOne.SequenceEqual(p.GetPackagePartBytes(One))&&beforeTwo.SequenceEqual(p.GetPackagePartBytes(Two))&&!p.IsDirty&&!p.CanUndo,"Synthetic evaluation modified project bytes or history");
});
Check("Synthetic preview Number-add actions are typed, ordered, bounded and pure",()=>
{
    var p=Open(Plan((StoryName,VariableStory())));var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var beforeStory=p.GetPackagePartBytes(StoryName);var beforeOne=p.GetPackagePartBytes(One);var evaluator=new StoryPreviewSyntheticNumberAddEvaluator(p);
    Require(evaluator.InitialValues.Count==1&&evaluator.InitialValues["Score"]==3&&!evaluator.InitialValues.ContainsKey("RandomRoll"),"Preview Number snapshot admitted another type, built-in/random value or lost the mapped user default");
    var events=new StoryPreviewEvent[]{new(1,StoryPreviewEventKind.TimelineStart,p.Slides[0].Id,One,0),new(2,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000)};
    var rules=new StoryPreviewNumberAddRule[]{new(One,StoryPreviewEventKind.TimelineEnd,"Score",1.5,"add-a",2),new(One,StoryPreviewEventKind.TimelineEnd,"Score",-0.25,"add-b",5)};
    var result=evaluator.Evaluate(events,rules);Require(result.Values["score"]==4.25&&result.Changes.Count==2&&result.Changes[0] is { EventSequence:2, VariableName:"Score", PreviousValue:3, Literal:1.5, Value:4.5, RuleId:"add-a", RuleOrder:2 }&&result.Changes[1] is { PreviousValue:4.5, Literal:-0.25, Value:4.25, RuleId:"add-b", RuleOrder:5 },"Number additions did not use matching event/source order or case-insensitive transient state");
    var continued=evaluator.Evaluate([new(3,StoryPreviewEventKind.TimelineStart,p.Slides[0].Id,One,0)],[new(One,StoryPreviewEventKind.TimelineStart,"Score",2,"next",0)],result.Values);Require(continued.Values["Score"]==6.25&&continued.Changes.Single().PreviousValue==4.25,"Caller-supplied transient Number state did not continue deterministically");
    Require(evaluator.Evaluate([events[0]],rules).Changes.Count==0,"A different lifecycle event executed the Number action");
    Reject(()=>evaluator.Evaluate(events,[new(One,StoryPreviewEventKind.TimelineEnd,"Greeting",1)]));
    Reject(()=>evaluator.Evaluate(events,[new(One,StoryPreviewEventKind.TimelineEnd,"RandomRoll",1)]));
    Reject(()=>evaluator.Evaluate(events,[new(One,StoryPreviewEventKind.TimelineEnd,"Score",double.NaN)]));
    Reject(()=>evaluator.Evaluate(events,[new(One,StoryPreviewEventKind.TimelineEnd,"Score",1,"same",0),new(One,StoryPreviewEventKind.TimelineEnd,"Score",1,"same",1)]));
    Reject(()=>evaluator.Evaluate(events,[new(One,StoryPreviewEventKind.TimelineEnd,"Score",1,"later",2),new(One,StoryPreviewEventKind.TimelineEnd,"Score",1,"earlier",1)]));
    Reject(()=>evaluator.Evaluate(events,rules,1));
    Reject(()=>evaluator.Evaluate([new(2,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000),new(1,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000)],[]));
    Reject(()=>evaluator.Evaluate([new(1,StoryPreviewEventKind.TimelineEnd,"foreign",One,5000)],rules));
    Reject(()=>evaluator.Evaluate(events,[new(One,StoryPreviewEventKind.TimelineEnd,"Score",double.MaxValue)],new Dictionary<string,double>{{"Score",double.MaxValue}}));
    Reject(()=>evaluator.Evaluate(events,rules,new Dictionary<string,double>()));
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeOne.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Synthetic Number evaluation changed defaults, package bytes or history");
});
Check("Unified preview batch plans navigation and Number changes atomically in source order",()=>
{
    var p=Open(Plan((StoryName,VariableStory())));AddSlide(p);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var beforeStory=p.GetPackagePartBytes(StoryName);var beforeOne=p.GetPackagePartBytes(One);var planner=new StoryPreviewBatchPlanner(p);
    var events=new StoryPreviewEvent[]{new(1,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000)};
    var navigation=new StoryPreviewRelativeRule[]{new(One,StoryPreviewRelativeAction.Next,"navigate",2)};var numbers=new StoryPreviewNumberAddRule[]{new(One,StoryPreviewEventKind.TimelineEnd,"Score",1,"score",1)};
    var plan=planner.Evaluate(events,navigation,numbers);Require(plan.Observations.Count==1&&plan.Navigation.Single().DestinationSlidePartName==Two&&plan.Numbers.Values["Score"]==4&&plan.Numbers.Changes.Single().PreviousValue==3&&plan.OrderedActions.Select(action=>action.Kind).SequenceEqual(new[]{StoryPreviewPlannedActionKind.NumberAddLiteral,StoryPreviewPlannedActionKind.RelativeNavigation}),"Unified plan lost the shared event, navigation, Number state or cross-action source order");
    Reject(()=>planner.Evaluate(events,[new(One,StoryPreviewRelativeAction.Next,"same",1)],[new(One,StoryPreviewEventKind.TimelineEnd,"Score",1,"other",1)]));
    Reject(()=>planner.Evaluate(events,[new(One,StoryPreviewRelativeAction.Next,"duplicate",2)],[new(One,StoryPreviewEventKind.TimelineEnd,"Score",1,"duplicate",1)]));
    Reject(()=>planner.Evaluate(events,navigation,numbers,1));
    var continued=planner.Evaluate([new(2,StoryPreviewEventKind.TimelineStart,p.Slides[1].Id,Two,0)],[],[new(Two,StoryPreviewEventKind.TimelineStart,"Score",2,"continue",0)],plan.Numbers.Values);Require(continued.Numbers.Values["Score"]==6&&continued.OrderedActions.Single().Kind==StoryPreviewPlannedActionKind.NumberAddLiteral,"Unified planner did not continue detached Number state");
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeOne.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Unified planning changed package bytes, defaults or history");
});
Check("Unified preview session commit drains once and changes only transient state",()=>
{
    var p=Open(Plan((StoryName,VariableStory())));AddSlide(p);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var beforeStory=p.GetPackagePartBytes(StoryName);var beforeOne=p.GetPackagePartBytes(One);var session=new StoryPreviewSession(p,p.Slides[0]);
    var initial=session.DispatchBatch([],[]);Require(initial.ObservationsDrained==1&&initial.OrderedActions.Count==0&&session.NumberValues["Score"]==3,"Initial no-action unified dispatch did not drain exactly once or retained the wrong Number default");
    session.Play();session.Advance(session.Snapshot.DurationMilliseconds);var committed=session.DispatchBatch([new(One,StoryPreviewRelativeAction.Next,"navigate",2)],[new(One,StoryPreviewEventKind.TimelineEnd,"Score",1,"score",1)]);Require(committed is { ObservationsDrained:1, NavigationActionsApplied:1, NumberActionsApplied:1, DestinationSlidePartName:Two }&&committed.NumberValues["Score"]==4&&committed.OrderedActions.Select(action=>action.Kind).SequenceEqual(new[]{StoryPreviewPlannedActionKind.NumberAddLiteral,StoryPreviewPlannedActionKind.RelativeNavigation})&&session.Snapshot is { SlidePartName:Two, PendingEvents:1 },"Unified commit lost its event, order, transient Number result or navigation");
    session.DispatchBatch([],[new(Two,StoryPreviewEventKind.TimelineStart,"Score",2,"continue",0)]);Require(session.NumberValues["Score"]==6&&session.Snapshot.PendingEvents==0,"Unified commit did not continue transient Number state on the queued destination start");
    session.GoBack();session.DispatchBatch([],[]);session.Play();session.Advance(session.Snapshot.DurationMilliseconds);var pending=session.Snapshot.PendingEvents;
    Reject(()=>session.DispatchBatch([new(One,StoryPreviewRelativeAction.Next,"collision-a",1)],[new(One,StoryPreviewEventKind.TimelineEnd,"Score",1,"collision-b",1)]));Require(session.NumberValues["Score"]==6&&session.Snapshot.SlidePartName==One&&session.Snapshot.PendingEvents==pending,"Rejected unified commit consumed observations, Number state or navigation");
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeOne.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Unified transient commit changed package bytes, defaults or history");
});
Check("Closed stored relative triggers project into a read-only ordered preview plan",()=>
{
    const string nextId="11111111-2222-4333-8444-555555555551",previousId="11111111-2222-4333-8444-555555555552",disabledId="11111111-2222-4333-8444-555555555553",startId="11111111-2222-4333-8444-555555555554";
    var blocks=NavTrigger(nextId,"Next end","next").Replace("OnTimelineStart","OnEnd")
        +NavTrigger(previousId,"Previous end","prev").Replace("OnTimelineStart","OnEnd")
        +NavTrigger(disabledId,"Disabled end","next").Replace("OnTimelineStart","OnEnd").Replace("enabled='true'","enabled='false'")
        +NavTrigger(startId,"Next start","next");
    var p=Open(Plan((One,TriggerSlide(blocks))));AddSlide(p);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var before=p.GetPackagePartBytes(One);
    var plan=p.GetPreviewRelativeTriggerPlan();Require(plan.Count==2&&plan[0] is { SlidePartName:One, Action:StoryPreviewRelativeAction.Next, RuleId:nextId, Order:0 }&&plan[1] is { SlidePartName:One, Action:StoryPreviewRelativeAction.Previous, RuleId:previousId, Order:1 },"Closed trigger adapter lost source order or admitted disabled/non-OnEnd actions");
    var evaluator=new StoryPreviewSyntheticActionEvaluator(p);var decisions=evaluator.Evaluate([new(1,StoryPreviewEventKind.TimelineEnd,p.Slides[0].Id,One,5000)],plan);Require(decisions is [{ RuleId:nextId, RuleOrder:0, DestinationSlidePartName:Two }],"Stored closed rules did not feed the pure evaluator with boundary behavior");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Stored trigger projection modified package bytes or history");
    var opaque=TriggerSlide(blocks.Replace("<condLst></condLst>","<condLst><cond/></condLst>"));p.ApplyPackageChanges(Plan((One,opaque)),new Dictionary<string,byte[]>(),[]);Require(p.GetPreviewRelativeTriggerPlan().All(rule=>rule.SlidePartName!=One),"Unclosed trigger list leaked into the preview plan");p.Undo();Require(before.SequenceEqual(p.GetPackagePartBytes(One)),"Plan rejection fixture failed exact Undo");
});
Check("Stored Number equality relative trigger projects into pure detached conditional preview evaluation",()=>
{
    const string triggerId="11111111-2222-4333-8444-555555555551",variableId="22222222-2222-4222-8222-222222222221";var block=NavTrigger(triggerId,"Conditional next","next").Replace("OnTimelineStart","OnEnd");var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(block))));AddSlide(p);p.AddNumberEqualsCondition(p.Slides.Single(slide=>slide.PartName==One),triggerId,variableId,3);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);
    var plan=p.GetPreviewNumberEqualsRelativeTriggerPlan();Require(plan is [{ SlidePartName:One, Action:StoryPreviewRelativeAction.Next, VariableName:"Score", Literal:3, RuleId:triggerId, Order:0 }],"Stored Number condition plan lost exact trigger order, variable, literal or relative action");var evaluator=new StoryPreviewNumberEqualsRelativeEvaluator(p);var observation=new StoryPreviewEvent(1,StoryPreviewEventKind.TimelineEnd,p.Slides.Single(slide=>slide.PartName==One).Id,One,5000);var decisions=evaluator.Evaluate([observation],plan,evaluator.InitialNumberValues);Require(decisions is [{ RuleId:triggerId, RuleOrder:0, SourceSlidePartName:One, DestinationSlidePartName:Two }],"True Number equality condition did not produce the bounded relative decision");var falseValues=evaluator.InitialNumberValues.ToDictionary(item=>item.Key,item=>item.Key.Equals("Score",StringComparison.OrdinalIgnoreCase)?4:item.Value,StringComparer.OrdinalIgnoreCase);Require(evaluator.Evaluate([observation],plan,falseValues).Count==0,"False Number equality condition produced a navigation decision");
    Reject(()=>evaluator.Evaluate([observation],[new(One,StoryPreviewRelativeAction.Next,"Unknown",3,"unknown",0)],evaluator.InitialNumberValues));Reject(()=>evaluator.Evaluate([observation],[new(One,StoryPreviewRelativeAction.Next,"Score",double.NaN,"nan",0)],evaluator.InitialNumberValues));Reject(()=>evaluator.Evaluate([observation],[new(One,StoryPreviewRelativeAction.Next,"Score",3,"same",0),new(One,StoryPreviewRelativeAction.Previous,"Score",3,"same",1)],evaluator.InitialNumberValues));Reject(()=>evaluator.Evaluate([observation],[new(One,StoryPreviewRelativeAction.Next,"Score",3,"later",2),new(One,StoryPreviewRelativeAction.Previous,"Score",3,"earlier",1)],evaluator.InitialNumberValues));Reject(()=>evaluator.Evaluate([observation],[new("foreign",StoryPreviewRelativeAction.Next,"Score",3,"foreign",0)],evaluator.InitialNumberValues));
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Conditional preview planning/evaluation changed package bytes, defaults or history");var disabled=Text(p,One).Replace("enabled='true'","enabled='false'");p.ApplyPackageChanges(Plan((One,disabled)),new Dictionary<string,byte[]>(),[]);Require(p.GetPreviewNumberEqualsRelativeTriggerPlan().Count==0,"Disabled conditional trigger entered the preview plan");p.Undo();Require(beforeSlide.SequenceEqual(p.GetPackagePartBytes(One)),"Conditional-plan rejection fixture failed exact Undo");
});
Check("Stored Number equality relative action dispatches atomically from current transient session state",()=>
{
    const string triggerId="11111111-2222-4333-8444-555555555551",variableId="22222222-2222-4222-8222-222222222221";var block=NavTrigger(triggerId,"Conditional next","next").Replace("OnTimelineStart","OnEnd");var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(block))));AddSlide(p);p.AddNumberEqualsCondition(p.Slides.Single(slide=>slide.PartName==One),triggerId,variableId,3);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);
    var session=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==One));Require(session.StoredNumberConditionActionCount==1&&session.NumberValues["Score"]==3,"Preview session did not capture the exact stored condition or Number default");var start=session.DispatchStoredNumberEqualsRelativeActions();Require(start is { ObservationsDrained:1, ActionsApplied:0, DestinationSlidePartName:null }&&session.Snapshot.SlidePartName==One,"TimelineStart incorrectly dispatched the stored Number condition");session.Play();session.Advance(session.Snapshot.DurationMilliseconds);var pending=session.Snapshot.PendingEvents;Reject(()=>session.DispatchStoredNumberEqualsRelativeActions(0));Require(session.Snapshot.SlidePartName==One&&session.Snapshot.PendingEvents==pending&&session.NumberValues["Score"]==3,"Rejected conditional dispatch consumed observations, state or navigation");var dispatched=session.DispatchStoredNumberEqualsRelativeActions();Require(dispatched is { ObservationsDrained:1, ActionsApplied:1, DestinationSlidePartName:Two }&&session.Snapshot is { SlidePartName:Two, PendingEvents:1, CanGoBack:true }&&session.NumberValues["Score"]==3,"True stored Number condition did not navigate atomically or changed transient state");
    var falseSession=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==One));var adjusted=falseSession.DispatchBatch([],[new(One,StoryPreviewEventKind.TimelineStart,"Score",1,"prepare-false",0)]);Require(adjusted.NumberValues["Score"]==4&&falseSession.Snapshot.PendingEvents==0,"False-condition fixture did not establish detached transient state");falseSession.Play();falseSession.Advance(falseSession.Snapshot.DurationMilliseconds);var blocked=falseSession.DispatchStoredNumberEqualsRelativeActions();Require(blocked is { ObservationsDrained:1, ActionsApplied:0, DestinationSlidePartName:null }&&falseSession.Snapshot.SlidePartName==One&&falseSession.NumberValues["Score"]==4,"False stored Number condition navigated or lost transient state");Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Stored conditional session dispatch changed package bytes, defaults or history");
});
Check("Stored object Number-add candidates require the exact closed native owner and operand contract",()=>
{
    var source=NumberActionSlide(NumberActionTrigger());var p=Open(Plan((StoryName,VariableStory()),(One,source)));var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);
    var candidates=p.GetPreviewObjectNumberAddCandidates();Require(candidates is [{ SlidePartName:One, SlideId:"one", ObjectId:"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1", ObjectName:"Score button", ObjectKind:"roundRect", Event:"OnClick", VariableId:"22222222-2222-4222-8222-222222222221", VariableName:"Score", Literal:1, TriggerId:"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa1", Order:1 }],"Closed stored Number candidate lost owner, variable, literal, identity or direct source order");
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Stored Number discovery changed package bytes or history");
    var invalid=new[]{
        source.Replace("event='OnClick' action='adjustVar'","event='OnEnd' action='adjustVar'"),
        source.Replace("enabled='true' event='OnClick' action='adjustVar'","enabled='false' event='OnClick' action='adjustVar'"),
        source.Replace("randomMax='0'/></data><condLst/></trig>","randomMax='0'/></data><condLst><cond/></condLst></trig>"),
        source.Replace("op='add'","op='subtract'"),
        source.Replace("useVar='false'","useVar='true'"),
        source.Replace("useRandom='false'","useRandom='true'"),
        source.Replace("varG='22222222-2222-4222-8222-222222222221'","varG='11111111-1111-4111-8111-111111111111'"),
        source.Replace("varG='22222222-2222-4222-8222-222222222221'","varG='99999999-9999-4999-8999-999999999999'"),
        source.Replace("dblVal='1'","dblVal='NaN'"),
        source.Replace("NavigationState='None'","NavigationState='Future'"),
        source.Replace("name='Score button' zOrder='2'","name='Score button' zOrder='2' parentG='cccccccc-cccc-4ccc-8ccc-ccccccccccc1'").Replace("<opaque","<group g='cccccccc-cccc-4ccc-8ccc-ccccccccccc1' name='Group'/><opaque"),
        source.Replace("randomMax='0'","randomMax='0' future='x'")
    };
    foreach(var guardedSource in invalid)
    {
        var guarded=Open(Plan((StoryName,VariableStory()),(One,guardedSource)));var guardedStory=guarded.GetPackagePartBytes(StoryName);var guardedSlide=guarded.GetPackagePartBytes(One);
        Require(guarded.GetPreviewObjectNumberAddCandidates().Count==0,"An unsupported stored owner, event, condition, operand, variable or metadata field leaked into candidates");
        Require(guardedStory.SequenceEqual(guarded.GetPackagePartBytes(StoryName))&&guardedSlide.SequenceEqual(guarded.GetPackagePartBytes(One))&&!guarded.IsDirty&&!guarded.CanUndo,"Rejected stored Number discovery changed package bytes or history");
    }
});
Check("Stored object Number-add dispatch commits only explicit accessible activations atomically",()=>
{
    var source=NumberActionSlide(NumberActionTrigger());var p=Open(Plan((StoryName,VariableStory()),(One,source)));var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);
    var target=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");var session=new StoryPreviewSession(p);var lifecycle=session.Snapshot.PendingEvents;
    Require(session.NumberValues["Score"]==3&&session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.KeyboardEnter,true,true),"Closed stored dispatch fixture did not capture explicit accessible activations");
    var dispatched=session.DispatchStoredObjectNumberAdds();Require(dispatched is { ObservationsDrained:2, NumberActionsApplied:2 }
        &&dispatched.NumberValues["score"]==5&&session.NumberValues["Score"]==5&&session.PendingObjectActivations==0
        &&dispatched.Changes is [
            { ActivationSequence:1, Source:StoryPreviewObjectActivationSource.MousePrimary, PreviousValue:3, Literal:1, Value:4, RuleOrder:1 },
            { ActivationSequence:2, Source:StoryPreviewObjectActivationSource.KeyboardEnter, PreviousValue:4, Literal:1, Value:5, RuleOrder:1 }
        ],"Stored object dispatch lost provenance, source order or atomic detached Number state");
    Require(session.Snapshot.PendingEvents==lifecycle,"Stored object dispatch drained the separate lifecycle FIFO");
    Require(session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true),"Continuation activation was not observed");
    var pending=session.PendingObjectActivations;var prior=session.NumberValues;Reject(()=>session.DispatchStoredObjectNumberAdds(0));
    Require(session.PendingObjectActivations==pending&&ReferenceEquals(prior,session.NumberValues)&&session.NumberValues["Score"]==5,"Rejected stored object dispatch drained observations or replaced Number state");
    var continued=session.DispatchStoredObjectNumberAdds();Require(continued is { ObservationsDrained:1, NumberActionsApplied:1 }
        &&continued.NumberValues["Score"]==6,"Stored object dispatch did not continue from prior detached state");
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,
        "Stored object dispatch changed package bytes, defaults or history");
});
Check("Stored object Number Subtract and Set actions follow the native minus and ass tokens in source order",()=>
{
    string Op(string trigger,string token)=>trigger.Replace("op='add'",$"op='{token}'");
    var source=NumberActionSlide(Op(NumberActionTrigger(literal:"0.5"),"minus")+Op(NumberActionTrigger("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa3",literal:"10"),"ass")+NumberActionTrigger("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa4",literal:"-2"));
    var p=Open(Plan((StoryName,VariableStory()),(One,source)));var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);
    Require(p.GetPreviewObjectNumberAddCandidates() is [
        { Operation:StoryNumberOperation.Subtract, Literal:0.5, Order:1, TriggerId:"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa1" },
        { Operation:StoryNumberOperation.Assign, Literal:10, Order:2, TriggerId:"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa3" },
        { Operation:StoryNumberOperation.Add, Literal:-2, Order:3, TriggerId:"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa4" }
    ],"Stored minus/ass/add candidates lost their operation, literal, identity or source order");
    var target=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");var session=new StoryPreviewSession(p);
    Require(session.StoredObjectNumberActionCount==3&&session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.KeyboardEnter,true,true),"Subtract/Set fixture did not capture all three stored actions or the explicit activation");
    var result=session.DispatchStoredObjectNumberAdds();
    Require(result.NumberActionsApplied==3&&session.NumberValues["Score"]==8&&result.Changes is [
        { Operation:StoryNumberOperation.Subtract, PreviousValue:3, Literal:0.5, Value:2.5, RuleOrder:1 },
        { Operation:StoryNumberOperation.Assign, PreviousValue:2.5, Literal:10, Value:10, RuleOrder:2 },
        { Operation:StoryNumberOperation.Add, PreviousValue:10, Literal:-2, Value:8, RuleOrder:3 }
    ],"Stored Subtract, Set and Add did not apply in source order to transient state");
    Require(StoryNumberOperations.All.Select(StoryNumberOperations.Token).SequenceEqual(["add","minus","ass"])
        &&StoryNumberOperations.All.All(operation=>StoryNumberOperations.TryParse(StoryNumberOperations.Token(operation),out var back)&&back==operation)
        &&StoryNumberOperations.All.Select(StoryNumberOperations.Verb).SequenceEqual(["Add","Subtract","Set"]),"Number operation tokens or verbs are not the native closed set");
    foreach(var token in new[]{"Minus","ASS","subtract","sub","assign","mult","div","",null," add"})
        Require(!StoryNumberOperations.TryParse(token,out _),"A non-native Number operation token was accepted: "+token);
    foreach(var token in new[]{"mult","div","Minus","assign"})
        Require(Open(Plan((StoryName,VariableStory()),(One,NumberActionSlide(Op(NumberActionTrigger(),token))))).GetPreviewObjectNumberAddCandidates().Count==0,"An unsupported stored Number operation became a candidate: "+token);
    var overflow=Open(Plan((StoryName,VariableStory()),(One,NumberActionSlide(Op(NumberActionTrigger(literal:"1.7976931348623157E+308"),"minus")+Op(NumberActionTrigger("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa3",literal:"1.7976931348623157E+308"),"minus")))));
    var overflowSession=new StoryPreviewSession(overflow);var overflowTarget=overflow.Slides.Single().Objects.Single(item=>item.Name=="Score button");
    Require(overflowSession.TryObserveObjectActivation(overflowTarget,StoryPreviewObjectActivationSource.MousePrimary,true,true),"Overflow fixture activation was not observed");
    Reject(()=>overflowSession.DispatchStoredObjectNumberAdds());
    Require(overflowSession.NumberValues["Score"]==3&&overflowSession.PendingObjectActivations==1,"A non-finite subtraction changed transient state or dropped the observation");
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Subtract/Set preview changed package bytes or history");
});
string NativeStartTrigger(string id,string version,string op,string literal,string navigation="",string browser="")=>$"<trig g='{id}' verG='{version}' name='' type='user' edit='all' group='none' copiedG='cccccccc-cccc-4ccc-8ccc-ccccccccccc9'><data enabled='true' event='OnStart' action='adjustVar' actSubType='next'{navigation}><keyPress keys='None' case='false'/><slide showNav='false'/><scene/><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst/><dropLst/><intersectLst/><stopIntersectLst/><hoverLst/></shape><clickLst/><sldLayer/><video/><audio/><other open='' email='' js='' varG='22222222-2222-4222-8222-222222222221' op='{op}' varVal1='' useVar='false' dblVal='{literal}' boolVal='False' time='PT0S' cuePoint='0'>{browser}</other><interaction/><frame restore='true'/></data><condLst/></trig>";
const string DefaultBrowser="<browserOptions action='new' ctrls='def' wndSz='def'><custWndSz w='800' h='600'/></browserOptions>";
Check("Stored slide-start Number actions follow Storyline's native OnStart form in source order",()=>
{
    var triggers=NativeStartTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd1","dddddddd-dddd-4ddd-8ddd-ddddddddddd2","ass","10")
        +NavTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd3","Route","next")
        +NativeStartTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd4","dddddddd-dddd-4ddd-8ddd-ddddddddddd5","minus","0.5"," NavigationIntent='Unspecified' NavigationState='None'")
        +NativeStartTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd6","dddddddd-dddd-4ddd-8ddd-ddddddddddd7","add","-2",browser:DefaultBrowser);
    var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(triggers))));var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);
    Require(p.GetPreviewSlideStartNumberCandidates() is [
        { SlidePartName:One, SlideId:"one", SlideName:"One", Event:"OnStart", VariableId:"22222222-2222-4222-8222-222222222221", VariableName:"Score", Operation:StoryNumberOperation.Assign, Literal:10, Order:0, TriggerId:"dddddddd-dddd-4ddd-8ddd-ddddddddddd1" },
        { Operation:StoryNumberOperation.Subtract, Literal:0.5, Order:2, TriggerId:"dddddddd-dddd-4ddd-8ddd-ddddddddddd4" },
        { Operation:StoryNumberOperation.Add, Literal:-2, Order:3, TriggerId:"dddddddd-dddd-4ddd-8ddd-ddddddddddd6" }
    ],"Native slide-start Number candidates lost their operation, literal, identity or source order");
    Require(p.GetPreviewObjectNumberAddCandidates().Count==0,"Slide-owned start actions leaked into the object candidates");
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Slide-start discovery changed package bytes or history");

    AddSlide(p);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var one=p.Slides.Single(slide=>slide.PartName==One);var two=p.Slides.Single(slide=>slide.PartName==Two);
    var session=new StoryPreviewSession(p,one);
    Require(session.StoredSlideStartNumberActionCount==3&&!session.RunStoredSlideStartActions&&session.NumberValues["Score"]==3&&session.PendingSlideStartResults==0,"Slide-start actions were not captured, were on by default, or ran at construction");
    session.NavigateTo(two);session.NavigateTo(one);
    Require(session.NumberValues["Score"]==3&&session.PendingSlideStartResults==0,"Slide-start actions ran without the explicit opt-in");
    session.RunStoredSlideStartActions=true;
    Require(session.NumberValues["Score"]==3,"Switching the opt-in on re-ran the current visit");
    session.NavigateTo(two);Require(session.PendingSlideStartResults==0&&session.NumberValues["Score"]==3,"A slide without stored start actions produced a result");
    var pendingEvents=session.Snapshot.PendingEvents;session.NavigateTo(one);
    Require(session.NumberValues["Score"]==7.5&&session.Snapshot.PendingEvents==pendingEvents+1,"Opted-in slide start did not run Set 10, Subtract 0.5, Add -2, or consumed the TimelineStart observation");
    var results=session.DrainSlideStartResults();
    Require(results is [{ SlidePartName:One, SlideName:"One", BlockedReason:null, Changes:[
        { Event:StoryPreviewEventKind.TimelineStart, Operation:StoryNumberOperation.Assign, PreviousValue:3, Literal:10, Value:10, RuleOrder:0 },
        { Operation:StoryNumberOperation.Subtract, PreviousValue:10, Literal:0.5, Value:9.5, RuleOrder:2 },
        { Operation:StoryNumberOperation.Add, PreviousValue:9.5, Literal:-2, Value:7.5, RuleOrder:3 }] }]&&session.PendingSlideStartResults==0,"The slide-start result lost provenance, order or values");
    Require(session.GoBack()&&session.Snapshot.SlidePartName==Two&&session.GoBack()&&session.Snapshot.SlidePartName==One&&session.NumberValues["Score"]==7.5
        &&session.DrainSlideStartResults() is [{ Changes:[{ PreviousValue:7.5, Value:10 },_,_] }],"Back to the slide did not run its start actions again from the current transient value");
    session.RunStoredSlideStartActions=false;session.NavigateTo(two);session.NavigateTo(one);
    Require(session.PendingSlideStartResults==0&&session.NumberValues["Score"]==7.5,"Switching the opt-in off did not stop slide-start actions");
    var condition=session.DispatchStoredNumberEqualsRelativeActions();Require(condition.ActionsApplied==0&&session.Snapshot.PendingEvents==0,"Slide-start TimelineStart observations were not left for the other dispatchers");
    Require(p.Variables.Single(variable=>variable.Name=="Score").Value=="3"&&!p.IsDirty&&!p.CanUndo,"Slide-start preview changed stored defaults or history");

    var single=TriggerSlide(NativeStartTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd1","dddddddd-dddd-4ddd-8ddd-ddddddddddd2","add","1"));
    Require(Open(Plan((StoryName,VariableStory()),(One,single))).GetPreviewSlideStartNumberCandidates().Count==1,"The single native start trigger fixture is not a candidate");
    var invalid=new[]{
        single.Replace("event='OnStart'","event='OnClick'"),
        single.Replace("event='OnStart'","event='OnEnd'"),
        single.Replace("enabled='true'","enabled='false'"),
        single.Replace("<condLst/>","<condLst><trigCond g='eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee1'/></condLst>"),
        single.Replace("op='add'","op='mult'"),
        single.Replace("useVar='false'","useVar='true'"),
        single.Replace("dblVal='1'","dblVal='Infinity'"),
        single.Replace("varG='22222222-2222-4222-8222-222222222221'","varG='11111111-1111-4111-8111-111111111111'"),
        single.Replace("edit='all'","edit='none'"),
        single.Replace("group='none'","group='g1'"),
        single.Replace("copiedG='cccccccc-cccc-4ccc-8ccc-ccccccccccc9'","copiedG='copy'"),
        single.Replace("verG='dddddddd-dddd-4ddd-8ddd-ddddddddddd2'","verG='dddddddd-dddd-4ddd-8ddd-ddddddddddd1'"),
        single.Replace("type='user'","type='system'"),
        single.Replace("cuePoint='0'","cuePoint='5'"),
        single.Replace("boolVal='False'","boolVal='maybe'"),
        single.Replace("time='PT0S'","time='PT1S'"),
        single.Replace("keys='None'","keys='Enter'"),
        single.Replace("stateInclude='all'","stateInclude='none'"),
        single.Replace("<sldLayer/>","<sldLayer jumpG='eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee1'/>"),
        single.Replace("<interaction/>","<interaction/><extra/>"),
        single.Replace("<clickLst/>",""),
        single.Replace("cuePoint='0'>","cuePoint='0' future='x'>"),
        single.Replace("cuePoint='0'></other>","cuePoint='0'>"+DefaultBrowser.Replace("w='800'","w='640'")+"</other>"),
        single.Replace("actSubType='next'>","actSubType='next' NavigationIntent='Unspecified'>"),
        single.Replace("<trigLst>","<trigLst order='1'>")
    };
    foreach(var guardedSource in invalid)
    {
        var guarded=Open(Plan((StoryName,VariableStory()),(One,guardedSource)));var guardedSlide=guarded.GetPackagePartBytes(One);
        Require(guarded.GetPreviewSlideStartNumberCandidates().Count==0,"An unsupported slide-start event, condition, operand, field or inert block became a candidate");
        Require(guardedSlide.SequenceEqual(guarded.GetPackagePartBytes(One))&&!guarded.IsDirty&&!guarded.CanUndo,"Rejected slide-start discovery changed package bytes or history");
    }

    var overflow=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(NativeStartTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd1","dddddddd-dddd-4ddd-8ddd-ddddddddddd2","minus","1.7976931348623157E+308")
        +NativeStartTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd4","dddddddd-dddd-4ddd-8ddd-ddddddddddd5","minus","1.7976931348623157E+308")))));
    AddSlide(overflow);var overflowSaved=Target();overflow.SaveCopy(overflowSaved);overflow=StoryProject.Open(overflowSaved);
    var overflowSession=new StoryPreviewSession(overflow,overflow.Slides.Single(slide=>slide.PartName==One));overflowSession.RunStoredSlideStartActions=true;
    overflowSession.NavigateTo(overflow.Slides.Single(slide=>slide.PartName==Two));overflowSession.NavigateTo(overflow.Slides.Single(slide=>slide.PartName==One));
    Require(overflowSession.Snapshot.SlidePartName==One&&overflowSession.NumberValues["Score"]==3
        &&overflowSession.DrainSlideStartResults() is [{ Changes.Count:0, BlockedReason:{ Length:>0 } }],"A non-finite slide-start result changed transient state or was not reported as blocked");
});
Check("Stored object Number actions also accept Storyline's native trigger form",()=>
{
    var native=NativeStartTrigger("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa5","aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa6","minus","2").Replace("event='OnStart'","event='OnClick'");
    var p=Open(Plan((StoryName,VariableStory()),(One,NumberActionSlide(native))));
    Require(p.GetPreviewObjectNumberAddCandidates() is [{ ObjectName:"Score button", Event:"OnClick", Operation:StoryNumberOperation.Subtract, Literal:2, Order:1, TriggerId:"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa5" }],"A native-form object OnClick Number action was not a candidate");
    Require(p.GetPreviewSlideStartNumberCandidates().Count==0,"An object-owned action leaked into the slide-start candidates");
    Require(Open(Plan((StoryName,VariableStory()),(One,NumberActionSlide(native.Replace("keys='None'","keys='Enter'"))))).GetPreviewObjectNumberAddCandidates().Count==0,"A native object action with a key press became a candidate");
    Require(Open(Plan((StoryName,VariableStory()),(One,NumberActionSlide(native.Replace("event='OnClick'","event='OnStart'"))))).GetPreviewObjectNumberAddCandidates().Count==0,"An object OnStart action became a click candidate");
});
string NativeBooleanTrigger(string id,string version,string value)=>NativeStartTrigger(id,version,"ass","0").Replace("varG='22222222-2222-4222-8222-222222222221'","varG='33333333-3333-4333-8333-333333333331'").Replace("boolVal='False'",$"boolVal='{value}'");
Check("Stored True/False Set actions follow Storyline's native form on slide start and object click",()=>
{
    var triggers=NativeBooleanTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd1","dddddddd-dddd-4ddd-8ddd-ddddddddddd2","False")
        +NativeStartTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd4","dddddddd-dddd-4ddd-8ddd-ddddddddddd5","add","2")
        +NativeBooleanTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd6","dddddddd-dddd-4ddd-8ddd-ddddddddddd7","True");
    var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(triggers))));var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);
    Require(p.GetPreviewSlideStartBooleanCandidates() is [
        { SlidePartName:One, SlideId:"one", ObjectId:"", ObjectName:"", Event:"OnStart", VariableId:"33333333-3333-4333-8333-333333333331", VariableName:"Completed", Value:false, Order:0, TriggerId:"dddddddd-dddd-4ddd-8ddd-ddddddddddd1" },
        { VariableName:"Completed", Value:true, Order:2, TriggerId:"dddddddd-dddd-4ddd-8ddd-ddddddddddd6" }
    ]&&p.GetPreviewSlideStartNumberCandidates() is [{ Order:1, Literal:2 }]&&p.GetPreviewObjectBooleanCandidates().Count==0,"Native True/False slide-start candidates lost their value, identity or source order, or leaked across kinds");
    Require(beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"True/False discovery changed package bytes or history");

    AddSlide(p);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var one=p.Slides.Single(slide=>slide.PartName==One);var two=p.Slides.Single(slide=>slide.PartName==Two);
    var session=new StoryPreviewSession(p,one);
    Require(session.StoredSlideStartBooleanActionCount==2&&session.BooleanValues.Count==1&&session.BooleanValues["completed"]==false,"True/False state did not map exactly the user True/False variable with its stored default");
    session.RunStoredSlideStartActions=true;session.NavigateTo(two);session.NavigateTo(one);
    Require(session.BooleanValues["Completed"]&&session.NumberValues["Score"]==5&&session.DrainSlideStartResults() is [{ BlockedReason:null, Changes:[{ Value:5, RuleOrder:1 }], BooleanChanges:[
        { SlidePartName:One, ObjectId:"", VariableName:"Completed", PreviousValue:false, Value:false, RuleOrder:0, RuleId:"dddddddd-dddd-4ddd-8ddd-ddddddddddd1" },
        { PreviousValue:false, Value:true, RuleOrder:2 }] }],"Slide start did not run Set False, Add 2 and Set True in source order");
    Require(p.Variables.Single(variable=>variable.Name=="Completed").Value=="false"&&!p.IsDirty&&!p.CanUndo,"True/False preview changed the stored default or history");

    var single=TriggerSlide(NativeBooleanTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd1","dddddddd-dddd-4ddd-8ddd-ddddddddddd2","True"));
    Require(Open(Plan((StoryName,VariableStory()),(One,single))).GetPreviewSlideStartBooleanCandidates().Count==1,"The single native True/False trigger fixture is not a candidate");
    var reduced=TriggerSlide(NumberActionTrigger(variable:"33333333-3333-4333-8333-333333333331",literal:"0").Replace("op='add'","op='ass'").Replace("event='OnClick'","event='OnStart'"));
    var invalid=new[]{
        single.Replace("boolVal='True'","boolVal='true'"),
        single.Replace("boolVal='True'","boolVal=''"),
        single.Replace("op='ass'","op='add'"),
        single.Replace("op='ass'","op='toggle'"),
        single.Replace("dblVal='0'","dblVal='1'"),
        single.Replace("useVar='false'","useVar='true'"),
        single.Replace("varG='33333333-3333-4333-8333-333333333331'","varG='44444444-4444-4444-8444-444444444441'"),
        single.Replace("varG='33333333-3333-4333-8333-333333333331'","varG='22222222-2222-4222-8222-222222222221'"),
        single.Replace("event='OnStart'","event='OnClick'"),
        single.Replace("<condLst/>","<condLst><trigCond g='eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee1'/></condLst>"),
        single.Replace("keys='None'","keys='Enter'"),
        reduced
    };
    foreach(var guardedSource in invalid)
        Require(Open(Plan((StoryName,VariableStory()),(One,guardedSource))).GetPreviewSlideStartBooleanCandidates().Count==0,"An unsupported True/False value, operator, operand, variable, event, condition, inert block or spelling became a candidate");

    var blocked=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(NativeBooleanTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd1","dddddddd-dddd-4ddd-8ddd-ddddddddddd2","True")
        +NativeStartTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd4","dddddddd-dddd-4ddd-8ddd-ddddddddddd5","minus","1.7976931348623157E+308")
        +NativeStartTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddddd6","dddddddd-dddd-4ddd-8ddd-ddddddddddd7","minus","1.7976931348623157E+308")))));
    AddSlide(blocked);var blockedSaved=Target();blocked.SaveCopy(blockedSaved);blocked=StoryProject.Open(blockedSaved);
    var blockedSession=new StoryPreviewSession(blocked,blocked.Slides.Single(slide=>slide.PartName==One));blockedSession.RunStoredSlideStartActions=true;
    blockedSession.NavigateTo(blocked.Slides.Single(slide=>slide.PartName==Two));blockedSession.NavigateTo(blocked.Slides.Single(slide=>slide.PartName==One));
    Require(!blockedSession.BooleanValues["Completed"]&&blockedSession.NumberValues["Score"]==3&&blockedSession.DrainSlideStartResults() is [{ BlockedReason:{ Length:>0 }, Changes.Count:0, BooleanChanges.Count:0 }],"A blocked slide start applied its True/False Set or Number changes");

    var click=NativeBooleanTrigger("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa5","aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa6","True").Replace("event='OnStart'","event='OnClick'");
    var clicked=Open(Plan((StoryName,VariableStory()),(One,NumberActionSlide(click))));var clickedSlide=clicked.GetPackagePartBytes(One);
    Require(clicked.GetPreviewObjectBooleanCandidates() is [{ ObjectName:"Score button", ObjectId:"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1", Event:"OnClick", VariableName:"Completed", Value:true, Order:1, TriggerId:"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa5" }]
        &&clicked.GetPreviewObjectNumberAddCandidates().Count==0&&clicked.GetPreviewSlideStartBooleanCandidates().Count==0,"A native object True/False click action was not exactly one click candidate");
    var target=clicked.Slides.Single().Objects.Single(item=>item.Name=="Score button");var clickSession=new StoryPreviewSession(clicked);
    Require(clickSession.StoredObjectBooleanActionCount==1&&clickSession.StoredObjectNumberActionCount==0&&clickSession.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.KeyboardEnter,true,true),"True/False click fixture did not capture the action or the explicit activation");
    Reject(()=>clickSession.DispatchStoredObjectNumberAdds(0));
    Require(!clickSession.BooleanValues["Completed"]&&clickSession.PendingObjectActivations==1,"A rejected object dispatch applied its True/False Set or dropped the activation");
    var dispatched=clickSession.DispatchStoredObjectNumberAdds();
    Require(dispatched is { ObservationsDrained:1, NumberActionsApplied:0, BooleanChanges:[{ ObjectId:"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1", VariableName:"Completed", PreviousValue:false, Value:true, RuleOrder:1 }] }
        &&clickSession.BooleanValues["Completed"]&&clickSession.PendingObjectActivations==0,"The object click did not set the transient True/False value exactly once");
    Require(clickedSlide.SequenceEqual(clicked.GetPackagePartBytes(One))&&clicked.Variables.Single(variable=>variable.Name=="Completed").Value=="false"&&!clicked.IsDirty&&!clicked.CanUndo,"True/False click preview changed package bytes, defaults or history");
});
Check("Stored object click actions also run on owners with states, in Storyline's trigger order, and report what they leave out",()=>
{
    string Click(string trigger)=>trigger.Replace("event='OnStart'","event='OnClick'");
    var actions=Click(NativeStartTrigger("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee1","eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee2","ass","7"))
        +Click(NativeBooleanTrigger("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee3","eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee4","True"));
    string Stateful(string slide)=>slide.Replace("name='Score button' zOrder='2'>","name='Score button' zOrder='2' initState='Normal'>")
        .Replace("</trigLst></roundRect>","</trigLst><stateLst><state name='Normal'/><state name='Hover'/><state name='Down'/><state name='Visited'/><state name='Disabled'/></stateLst></roundRect>");
    var source=Stateful(NumberActionSlide(actions));
    var p=Open(Plan((StoryName,VariableStory()),(One,source)));var before=p.GetPackagePartBytes(One);
    Require(p.Slides.Single().Objects.Single(item=>item.Name=="Score button").StateNames.Count==5,"The stateful fixture owner has no states");
    Require(p.GetPreviewObjectNumberAddCandidates() is [{ ObjectName:"Score button", Operation:StoryNumberOperation.Assign, Literal:7, Order:1, TriggerId:"eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee1" }]
        &&p.GetPreviewObjectBooleanCandidates() is [{ ObjectName:"Score button", VariableName:"Completed", Value:true, Order:2, TriggerId:"eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee3" }]
        &&p.GetPreviewObjectClickOwners() is [{ SlidePartName:One, ObjectId:"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1", ObjectName:"Score button", StateCount:5, ActionCount:2, NotRunActions:["ResetQuizSL","jumpToSlide"] }],
        "A stateful owner's Set actions were not candidates, or the actions it does not run were not reported in order");

    var target=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");var session=new StoryPreviewSession(p);
    Require(session.StoredObjectNumberActionCount==1&&session.StoredObjectBooleanActionCount==1
        &&session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true),"The stateful owner's actions were not captured or its activation was refused");
    var result=session.DispatchStoredObjectNumberAdds();
    Require(result is { ObservationsDrained:1, NumberActionsApplied:1, Changes:[{ Operation:StoryNumberOperation.Assign, PreviousValue:3, Value:7, RuleOrder:1 }],
            BooleanChanges:[{ VariableName:"Completed", PreviousValue:false, Value:true, RuleOrder:2 }] }
        &&session.NumberValues["Score"]==7&&session.BooleanValues["Completed"],"The stateful owner's click did not set Score and Completed once, in source order");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"The stateful click preview changed package bytes or history");

    const string hider="<textBox g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb2' name='Hider' zOrder='3'><loc l='10' t='200' r='110' b='240'/><text>Hide</text><plain>Hide</plain><trigLst><trig g='ffffffff-ffff-4fff-8fff-fffffffffff1' name='Hide' type='user'><data action='changeState' actSubType='next' event='OnClick' enabled='true'><shape shapeG='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1' stateName='Disabled'/></data><condLst/></trig></trigLst></textBox>";
    string Layer(string modal)=>source.Replace("<opaque",$"<sldLayerLst><sldLayer g='ffffffff-ffff-4fff-8fff-fffffffffff3' name='Results'{modal}><shapeLst/></sldLayer></sldLayerLst><opaque");
    string SlideClick(string type,string name)=>source.Replace("<opaque",$"<trigLst><trig g='ffffffff-ffff-4fff-8fff-fffffffffff2' name='{name}' type='{type}'><data action='jumpToSlide' actSubType='next' event='OnClick' enabled='true'><slide/><scene/></data><condLst/></trig></trigLst><opaque");
    var rejected=new (string Source,string Why)[]{
        (source.Replace("initState='Normal'","initState='Disabled'"),"an owner that starts Disabled"),
        (source.Replace("</shapeLst>",hider+"</shapeLst>"),"an owner that another trigger can change"),
        (SlideClick("user","Slide click"),"a slide with its own click trigger"),
        (source.Replace("action='ResetQuizSL'","action='jumpToSlide'"),"an owner whose Jump to slide comes before its variable actions"),
        (Stateful(NumberActionSlide(actions+NumberActionTrigger("ffffffff-ffff-4fff-8fff-fffffffffff4").Replace("useVar='false'","useVar='true'"))),"an owner with an Adjust variable the preview does not run"),
        (Stateful(NumberActionSlide(actions+Click(NativeStartTrigger("ffffffff-ffff-4fff-8fff-fffffffffff5","ffffffff-ffff-4fff-8fff-fffffffffff6","add","1")).Replace("<condLst/>","<condLst><trigCond g='ffffffff-ffff-4fff-8fff-fffffffffff7'/></condLst>"))),"an owner with a conditional Adjust variable")
    };
    foreach(var (rejectedSource,why) in rejected)
    {
        var q=Open(Plan((StoryName,VariableStory()),(One,rejectedSource)));
        Require(q.GetPreviewObjectClickOwners().Count==0&&q.GetPreviewObjectNumberAddCandidates().Count==0&&q.GetPreviewObjectBooleanCandidates().Count==0,"Click actions became candidates on "+why);
    }
    foreach(var (acceptedSource,why) in new (string,string)[]{ (Layer(" modal='false'"),"a slide whose layer leaves the base clickable"), (Layer(" modal='true'"),"a slide whose layer blocks the base only while shown"), (Layer(""),"a slide whose layer does not say whether it blocks the base, until shown"), (SlideClick("internal","fakeTrigger"),"a slide with Storyline's internal placeholder trigger") })
        Require(Open(Plan((StoryName,VariableStory()),(One,acceptedSource))).GetPreviewObjectClickOwners() is [{ ActionCount:2, StateCount:5 }],"Click actions were refused on "+why);

    const string lives="<var g='66666666-6666-4666-8666-666666666661' verG='22222222-2222-4222-8222-222222222222' name='Lives' dataType='number' val='2' type='user' isRandom='false' defaultEmptyIfZero='false'/>";
    var shared=Open(Plan((StoryName,VariableStory(lives)),(One,source)));
    Require(!shared.CanEditVariableDefault("Score")&&!shared.CanEditVariableDefault("Lives")&&shared.CanReadVariableDefault("Score")&&shared.CanReadVariableDefault("Lives")
        &&new StoryPreviewSession(shared).NumberValues is { Count:2 } values&&values["Score"]==3&&values["Lives"]==2&&shared.GetPreviewObjectClickOwners().Count==1,
        "Variables sharing a native verG were not readable for the preview, or became editable");
    var clash=Open(Plan((StoryName,VariableStory(lives.Replace("verG='22222222-2222-4222-8222-222222222222'","verG='22222222-2222-4222-8222-222222222221'"))),(One,source)));
    Require(!clash.CanReadVariableDefault("Lives")&&clash.CanReadVariableDefault("Completed"),"A verG equal to another variable's g was readable for the preview");
});
Check("A stored object click runs its Jump to slide after its variable actions, and nothing listed after the jump",()=>
{
    const string twoId="abababab-abab-4bab-8bab-abababababab";
    string Click(string trigger)=>trigger.Replace("event='OnStart'","event='OnClick'");
    string Jump(string id,string subtype,string target="")=>NavTrigger(id,"Jump",subtype,target).Replace("OnTimelineStart","OnClick");
    string Owner(string triggers)=>First.Replace("</shapeLst>",$"<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1' name='Replay button' zOrder='2'><loc l='300' t='100' r='450' b='150'/><trigLst>{triggers}</trigLst></roundRect></shapeLst>");
    StoryProject TwoSlides(string slide)
    {
        var p=Open(Plan((StoryName,VariableStory()),(One,slide)));
        p.ApplyPackageChanges(Plan((StoryName,Text(p,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),(RelsName,Text(p,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),
            Plan((Two,Second.Replace("g='two'",$"g='{twoId}'"))),Array.Empty<string>());
        var saved=Target();p.SaveCopy(saved);return StoryProject.Open(saved);
    }
    var set=Click(NativeStartTrigger("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee1","eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee2","ass","7"));
    var native=Click(NativeStartTrigger("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee3","eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee4","ass","0"))
        .Replace("action='adjustVar' actSubType='next'","action='jumpToSlide' actSubType='spec'").Replace("<slide showNav='false'/>",$"<slide jumpG='{twoId}' showNav='false'/>")
        .Replace("varG='22222222-2222-4222-8222-222222222221' ","");
    var after=Click(NativeStartTrigger("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee5","eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee6","add","100"));
    var p=TwoSlides(Owner(set+native+after));var before=p.GetPackagePartBytes(One);
    Require(p.Scenes.Single(scene=>!scene.IsQuestionBank).Slides.Count==2,"The jump fixture does not have two slides in one scene");
    Require(p.GetPreviewObjectClickOwners() is [{ ObjectName:"Replay button", ActionCount:1, NotRunActions.Count:0,
            Jump:{ Kind:StoryPreviewClickJumpKind.Slide, DestinationSlidePartName:Two, DestinationSlideName:"Two", TriggerId:"eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee3", Order:1 } }]
        &&p.GetPreviewObjectNumberAddCandidates() is [{ Literal:7, Order:0 }],"A native named jump was not the owner's last action, or an action after it was kept");
    var session=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==One));var target=p.Slides.Single(slide=>slide.PartName==One).Objects.Single(item=>item.Name=="Replay button");
    Require(session.StoredObjectClickJumpCount==1&&session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.KeyboardEnter,true,true),"The jump was not captured or the activation was refused");
    var result=session.DispatchStoredObjectNumberAdds();
    Require(result is { NumberActionsApplied:1, Changes:[{ Value:7 }], Jump:{ DestinationSlidePartName:Two } }&&session.NumberValues["Score"]==7&&session.Snapshot.SlidePartName==Two
        &&before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"The click did not set Score, then jump to the named slide, without changing the project");
    Require(session.GoBack()&&session.Snapshot.SlidePartName==One&&session.NumberValues["Score"]==7,"Back did not return from the jump with the transient value kept");

    var next=TwoSlides(Owner(Jump("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee7","next")));
    Require(next.GetPreviewObjectClickOwners() is [{ ActionCount:0, Jump:{ Kind:StoryPreviewClickJumpKind.Next, DestinationSlidePartName:Two } }],"A jump-only Next button was not a click owner");
    var nextSession=new StoryPreviewSession(next);var button=next.Slides.Single(slide=>slide.PartName==One).Objects.Single(item=>item.Name=="Replay button");
    Require(nextSession.TryObserveObjectActivation(button,StoryPreviewObjectActivationSource.MousePrimary,true,true)&&nextSession.TryObserveObjectActivation(button,StoryPreviewObjectActivationSource.MousePrimary,true,true),"Two activations were not queued");
    Reject(()=>nextSession.DispatchStoredObjectNumberAdds());
    Require(nextSession.PendingObjectActivations==2&&nextSession.Snapshot.SlidePartName==One,"A jump that was not the last pending activation changed the slide or dropped activations");
    nextSession.DrainObjectActivations();Require(nextSession.TryObserveObjectActivation(button,StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&nextSession.DispatchStoredObjectNumberAdds() is { NumberActionsApplied:0, Jump:{ Kind:StoryPreviewClickJumpKind.Next } }&&nextSession.Snapshot.SlidePartName==Two,"A jump-only Next click did not move to the next slide in the scene");

    var notRun=new (string Triggers,string Why)[]{
        (set+Jump("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee7","prev"),"a Previous jump from the first slide"),
        (set+Jump("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee7","spec","99999999-9999-4999-8999-999999999998"),"a jump to a slide that does not exist"),
        (set+Jump("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee7","spec","one"),"a jump back to its own slide"),
        (set+Jump("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee7","next").Replace("<condLst></condLst>","<condLst><trigCond g='eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee8'/></condLst>"),"a conditional jump"),
        (set+Jump("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee7","next").Replace("enabled='true'","enabled='false'"),"a disabled jump"),
        (set+native.Replace("<keyPress keys='None' case='false'/>","<keyPress keys='Enter' case='false'/>"),"a jump with a key press")
    };
    foreach(var (triggers,why) in notRun)
        Require(TwoSlides(Owner(triggers)).GetPreviewObjectClickOwners() is [{ ActionCount:1, Jump:null, NotRunActions:["jumpToSlide"] }],"The preview ran or dropped the owner for "+why);
    Require(TwoSlides(Owner(Jump("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee7","next").Replace("enabled='true'","enabled='false'")+set)).GetPreviewObjectClickOwners().Count==0,"An unsupported jump before the variable actions did not leave the owner out");
    Require(TwoSlides(Owner(Jump("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee7","next")+after.Replace("useVar='false'","useVar='true'"))).GetPreviewObjectClickOwners() is [{ ActionCount:0, Jump:{ } }],"A skipped Adjust variable listed after a jump blocked the owner, though Storyline never runs it");

    const string playerPrevious="<trig g='eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee9' name='Previous' type='user'><data enabled='true' event='OnClick' action='jumpToSlide' actSubType='prev' NavigationIntent='Previous' NavigationState='Button, Gesture'><slide/><scene/></data><condLst/></trig>";
    Require(TwoSlides(Owner(set).Replace("<opaque",$"<trigLst>{playerPrevious}</trigLst><opaque")).GetPreviewObjectClickOwners().Count==1
        &&TwoSlides(Owner(set).Replace("<opaque",$"<trigLst>{playerPrevious.Replace("NavigationState='Button, Gesture'","NavigationState='None'")}</trigLst><opaque")).GetPreviewObjectClickOwners().Count==0,
        "A player Previous-button trigger blocked object clicks, or a plain slide click trigger stopped blocking them");
});
Check("A Text Entry box's stored lost-focus trigger sets its Text variable in the preview, in Storyline's native form only",()=>
{
    const string entryId="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbc1",triggerId="cccccccc-cccc-4ccc-8ccc-cccccccccc01";
    string Entry(string data="NavigationIntent='Unspecified' NavigationState='None'",string other="",string owner="",string trigger="",string extraTrigger="")=>First.Replace("</shapeLst>",
        $"<textEntry g='{entryId}' name='Name box' zOrder='2' initState='' multi='false' numeric='false' maxLength='5'{owner}><loc l='300' t='100' r='450' b='150'/><text>x</text><plain>x</plain><trigLst>"
        +$"<textEntryTrig g='{triggerId}' verG='cccccccc-cccc-4ccc-8ccc-cccccccccc02' name='{entryId}' type='internalEdit' edit='variablename, keypresskeys' group='none' copiedG='{entryId}'{trigger}>"
        +$"<data enabled='true' event='OnLostFocus' action='adjustVar' actSubType='next' {data}><keyPress keys='None' case='false'/><slide showNav='false'/><scene/><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst/><dropLst/><intersectLst/><stopIntersectLst/><hoverLst/></shape><clickLst/><sldLayer/><video/><audio/>"
        +$"<other open='' email='' js='' varG='11111111-1111-4111-8111-111111111111' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='' time='PT0S' cuePoint='0'{other}/><interaction/><frame restore='true'/></data><condLst/></textEntryTrig>{extraTrigger}</trigLst></textEntry></shapeLst>");
    var p=Open(Plan((StoryName,VariableStory()),(One,Entry())));var beforeStory=p.GetPackagePartBytes(StoryName);var beforeSlide=p.GetPackagePartBytes(One);
    Require(p.GetPreviewTextEntryBindings() is [{ SlidePartName:One, ObjectId:entryId, ObjectName:"Name box", VariableId:"11111111-1111-4111-8111-111111111111", VariableName:"Greeting", MaxLength:5, TriggerId:triggerId }],
        "The native Text Entry binding was not discovered exactly");
    Require(p.GetPreviewObjectClickOwners().Count==0&&p.GetPreviewSlideStartNumberCandidates().Count==0&&beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty,"The Text Entry binding leaked into click or slide-start actions, or discovery changed the package");

    AddSlide(p);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var one=p.Slides.Single(slide=>slide.PartName==One);var box=one.Objects.Single(item=>item.Name=="Name box");
    var session=new StoryPreviewSession(p,one);
    Require(session.TextEntryBindings.Count==1&&session.TextValues is { Count:1 } texts&&texts["greeting"]=="Hello","Text state did not map exactly the user Text variable with its stored default");
    Require(session.TryCommitTextEntry(box,"Ada") is { Sequence:1, SlidePartName:One, ObjectId:entryId, VariableName:"Greeting", PreviousValue:"Hello", Value:"Ada", RuleId:triggerId }
        &&session.TextValues["Greeting"]=="Ada","Committing the Text Entry did not set Greeting once");
    Require(session.TryCommitTextEntry(box,"toolong")==null&&session.TryCommitTextEntry(box,"a\nb")==null
        &&session.TryCommitTextEntry(one.Objects.Single(item=>item.Name=="First"),"Bob")==null&&session.TextValues["Greeting"]=="Ada","Over-long, multi-line or unbound text entry changed the value");
    Require(session.TryCommitTextEntry(box,"")!=null&&session.TextValues["Greeting"]=="","An empty Text Entry did not clear the value, as Storyline's binding does");
    session.NavigateTo(p.Slides.Single(slide=>slide.PartName==Two));
    Require(session.TryCommitTextEntry(box,"Cy")==null&&session.TextValues["Greeting"]=="","A Text Entry on another slide changed the value");
    Require(p.Variables.Single(variable=>variable.Name=="Greeting").Value=="Hello"&&!p.IsDirty&&!p.CanUndo,"Text Entry preview changed the stored default or history");

    var accepted=new[]{ Entry(data:""), Entry(other:" useRandom='false' randomMin='0' randomMax='0'"), Entry().Replace("maxLength='5'","maxLength='0'") };
    foreach(var source in accepted)
        Require(Open(Plan((StoryName,VariableStory()),(One,source))).GetPreviewTextEntryBindings().Count==1,"An older or corpus-native Text Entry spelling was refused");
    var rejected=new[]{
        Entry().Replace("event='OnLostFocus'","event='OnClick'"),
        Entry().Replace("varVal1=''","varVal1='Hi'"),
        Entry().Replace("useVar='false'","useVar='true'"),
        Entry().Replace("multi='false'","multi='true'"),
        Entry().Replace("numeric='false'","numeric='true'"),
        Entry().Replace("initState=''","initState='Disabled'"),
        Entry().Replace("type='internalEdit'","type='user'"),
        Entry().Replace("varG='11111111-1111-4111-8111-111111111111'","varG='22222222-2222-4222-8222-222222222221'"),
        Entry().Replace("<condLst/></textEntryTrig>","<condLst><trigCond g='cccccccc-cccc-4ccc-8ccc-cccccccccc03'/></condLst></textEntryTrig>"),
        Entry().Replace("enabled='true'","enabled='false'"),
        Entry().Replace("<keyPress keys='None' case='false'/>","<keyPress keys='Enter' case='false'/>"),
        Entry(other:" useRandom='true' randomMin='0' randomMax='0'"),
        Entry(extraTrigger:NumberActionTrigger("cccccccc-cccc-4ccc-8ccc-cccccccccc04").Replace("event='OnClick'","event='OnLostFocus'"))
    };
    foreach(var source in rejected)
        Require(Open(Plan((StoryName,VariableStory()),(One,source))).GetPreviewTextEntryBindings().Count==0,"An unsupported Text Entry trigger, box or variable became a binding");
});
Check("A stored object click Text copy sets one Text variable to another's current value, in source order, in Storyline's native form only",()=>
{
    const string nickname="<var g='77777777-7777-4777-8777-777777777771' verG='77777777-7777-4777-8777-777777777772' name='Nickname' dataType='text' val='Ace' type='user' isRandom='false' defaultEmptyIfZero='false'/>";
    string Copy(string id,string version,string target,string source,string browser="")=>NativeStartTrigger(id,version,"ass","0",browser:browser).Replace("event='OnStart'","event='OnClick'")
        .Replace("varG='22222222-2222-4222-8222-222222222221'",$"varG='{target}' var1G='{source}'").Replace("useVar='false'","useVar='true'");
    const string greeting="11111111-1111-4111-8111-111111111111",nick="77777777-7777-4777-8777-777777777771";
    var copy=Copy("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeef1","eeeeeeee-eeee-4eee-8eee-eeeeeeeeeef2",greeting,nick,DefaultBrowser);
    var back=Copy("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeef3","eeeeeeee-eeee-4eee-8eee-eeeeeeeeeef4",nick,greeting);
    var p=Open(Plan((StoryName,VariableStory(nickname)),(One,NumberActionSlide(copy+back))));var before=p.GetPackagePartBytes(One);
    Require(p.GetPreviewObjectTextCopyCandidates() is [
            { SlidePartName:One, ObjectId:"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1", ObjectName:"Score button", Event:"OnClick", TargetVariableId:greeting, TargetVariableName:"Greeting", SourceVariableId:nick, SourceVariableName:"Nickname", TriggerId:"eeeeeeee-eeee-4eee-8eee-eeeeeeeeeef1", Order:1 },
            { TargetVariableName:"Nickname", SourceVariableName:"Greeting", Order:2 }]
        &&p.GetPreviewObjectClickOwners() is [{ ActionCount:2, NotRunActions:["ResetQuizSL","jumpToSlide"] }]&&p.GetPreviewObjectNumberAddCandidates().Count==0,
        "Native Text copies were not two ordered click candidates on the owner");
    var target=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");var session=new StoryPreviewSession(p);
    Require(session.StoredObjectTextCopyCount==2&&session.TextValues["Greeting"]=="Hello"&&session.TextValues["Nickname"]=="Ace"
        &&session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true),"The Text copies were not captured or the activation was refused");
    var result=session.DispatchStoredObjectNumberAdds();
    Require(result is { ObservationsDrained:1, NumberActionsApplied:0, TextChanges:[
            { VariableName:"Greeting", PreviousValue:"Hello", Value:"Ace", SourceVariableName:"Nickname", RuleOrder:1, RuleId:"eeeeeeee-eeee-4eee-8eee-eeeeeeeeeef1", ObjectId:"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1" },
            { VariableName:"Nickname", PreviousValue:"Ace", Value:"Ace", SourceVariableName:"Greeting", RuleOrder:2 }] }
        &&session.TextValues["Greeting"]=="Ace"&&session.TextValues["Nickname"]=="Ace","The copies did not run once each, in source order, each seeing the value before it");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&p.Variables.Single(v=>v.Name=="Greeting").Value=="Hello"&&!p.IsDirty&&!p.CanUndo,"The Text copy preview changed the package, a stored default or history");

    var single=NumberActionSlide(copy);
    Require(Open(Plan((StoryName,VariableStory(nickname)),(One,single))).GetPreviewObjectTextCopyCandidates().Count==1,"The single native Text copy fixture is not a candidate");
    var rejected=new[]{
        single.Replace("op='ass'","op='add'"),
        single.Replace($"var1G='{nick}'","var1G='22222222-2222-4222-8222-222222222221'"),
        single.Replace($"var1G='{nick}'","var1G='99999999-9999-4999-8999-999999999991'"),
        single.Replace($"var1G='{nick}'",$"var1G='{greeting}'"),
        single.Replace($"var1G='{nick}' ",""),
        single.Replace("useVar='true'","useVar='false'").Replace($" var1G='{nick}'",""),
        single.Replace("boolVal='False'","boolVal='True'"),
        single.Replace("dblVal='0'","dblVal='1'"),
        single.Replace("cuePoint='0'","cuePoint='0' useRandom='false'"),
        single.Replace("<condLst/></trig>","<condLst><trigCond g='eeeeeeee-eeee-4eee-8eee-eeeeeeeeeef9'/></condLst></trig>"),
        NumberActionSlide(NumberActionTrigger(variable:greeting).Replace("useVar='false'",$"useVar='true' var1G='{nick}'"))
    };
    foreach(var source in rejected)
    {
        var q=Open(Plan((StoryName,VariableStory(nickname)),(One,source)));
        Require(q.GetPreviewObjectTextCopyCandidates().Count==0&&q.GetPreviewObjectClickOwners().Count==0,"An unsupported copy became a candidate, or a skipped copy did not leave its owner out");
    }
});
Check("Regular slide layers: a click shows a layer, which runs its start actions; its objects become clickable; a hide closes it; a blocking layer stops base clicks only while shown",()=>
{
    const string detailsId="abab0000-abab-4bab-8bab-abababab0001",extraId="abab0000-abab-4bab-8bab-abababab0002";
    string Click(string trigger)=>trigger.Replace("event='OnStart'","event='OnClick'");
    string LayerAction(string id,string version,string action,string subtype,string target)=>Click(NativeStartTrigger(id,version,"ass","0"))
        .Replace("action='adjustVar' actSubType='next'",$"action='{action}' actSubType='{subtype}'").Replace("<sldLayer/>",target).Replace("varG='22222222-2222-4222-8222-222222222221' ","");
    string Show(string id,string version,string layer)=>LayerAction(id,version,"showSubSlide","next",$"<sldLayer showG='{layer}'/>");
    string Hide(string id,string version)=>LayerAction(id,version,"hideSubSlide","me","<sldLayer/>");
    var set=Click(NativeStartTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0001","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0002","ass","7"));
    var layerStart=NativeStartTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0005","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0006","add","1");
    var close=Hide("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0007","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0008")
        +Click(NativeBooleanTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0009","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0010","True"));
    string Layer(string id,string name,string attributes,string objectTriggers,string startTriggers,string element="sldLayer")=>
        $"<{element} g='{id}' name='{name}'{attributes}><shapeLst><roundRect g='{id.Replace("abab0000","bcbc0000")}' name='{name} close' zOrder='0'><loc l='10' t='10' r='60' b='40'/><trigLst>{objectTriggers}</trigLst></roundRect></shapeLst>"
        +(startTriggers.Length>0?$"<trigLst>{startTriggers}</trigLst>":"")+$"</{element}>";
    string Slide(string baseTriggers,string layers)=>First.Replace("</shapeLst>",$"<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1' name='Open details' zOrder='2'><loc l='300' t='100' r='450' b='150'/><trigLst>{baseTriggers}</trigLst></roundRect></shapeLst>")
        .Replace("<opaque",$"<sldLayerLst>{layers}</sldLayerLst><opaque");
    var details=Layer(detailsId,"Details"," stop='true' modal='true'",close,layerStart);
    var extra=Layer(extraId,"Extra"," stop='false' modal='false'","","");
    StoryProject TwoSlides(string slide){var q=Open(Plan((StoryName,VariableStory()),(One,slide)));AddSlide(q);var saved=Target();q.SaveCopy(saved);return StoryProject.Open(saved);}

    var p=TwoSlides(Slide(set+Show("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0003","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0004",detailsId),details+extra));
    Require(p.GetPreviewLayers() is [
            { SlidePartName:One, LayerId:detailsId, LayerName:"Details", HidesOtherLayers:true, BlocksBase:true, HidesBaseObjects:false, StartActions:[{ VariableName:"Score", NumberOperation:StoryNumberOperation.Add, NumberLiteral:1, Order:0 }], NotRunActions.Count:0 },
            { LayerId:extraId, HidesOtherLayers:false, BlocksBase:false, StartActions.Count:0 }],
        "The regular layers, their flags or their start actions were not discovered");
    var owners=p.GetPreviewObjectClickOwners();
    Require(owners.Count==2&&owners.Single(owner=>owner.ObjectName=="Open details") is { LayerId:"", ActionCount:1, LayerActions:[{ Kind:StoryPreviewLayerActionKind.Show, LayerId:detailsId, LayerName:"Details", Order:1 }] }
        &&owners.Single(owner=>owner.ObjectName=="Details close") is { LayerId:detailsId, ActionCount:1, LayerActions:[{ Kind:StoryPreviewLayerActionKind.Hide, LayerName:"Details", Order:0 }] },
        "The base Show layer owner or the layer's Hide owner was not discovered: "+string.Join(" | ",owners.Select(owner=>owner.ObjectName)));

    var one=p.Slides.Single(slide=>slide.PartName==One);var open=one.Objects.Single(item=>item.Name=="Open details");var shut=one.Layers.Single(layer=>layer.Id==detailsId).Objects.Single(item=>item.Name=="Details close");
    var session=new StoryPreviewSession(p,one);
    Require(session.PreviewLayerCount==2&&session.StoredObjectLayerActionCount==2&&session.VisibleLayers.Count==0&&!session.IsObjectReachable(shut)
        &&!session.TryObserveObjectActivation(shut,StoryPreviewObjectActivationSource.MousePrimary,true,true),"A hidden layer's object was reachable");
    Require(session.TryObserveObjectActivation(open,StoryPreviewObjectActivationSource.MousePrimary,true,true),"The base Show layer button was refused");
    var shown=session.DispatchStoredObjectNumberAdds();
    Require(shown is { NumberActionsApplied:1, LayerChanges:[{ LayerId:detailsId, LayerName:"Details", Shown:true, AlsoHidden.Count:0, StartChanges:["Add 1: Score from 7 to 8"] }] }
        &&session.NumberValues["Score"]==8&&session.VisibleLayers is [{ LayerName:"Details" }],"The click did not set Score, then show the layer and run its start action");
    Require(!session.IsObjectReachable(open)&&!session.TryObserveObjectActivation(open,StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.IsObjectReachable(shut),
        "A layer that blocks the base did not stop base clicks, or its own object was not reachable");
    Require(session.TryObserveObjectActivation(shut,StoryPreviewObjectActivationSource.KeyboardEnter,true,true)
        &&session.DispatchStoredObjectNumberAdds() is { LayerChanges:[{ Shown:false, LayerName:"Details" }], BooleanChanges:[{ VariableName:"Completed", Value:true }] }
        &&session.VisibleLayers.Count==0&&session.BooleanValues["Completed"]&&session.IsObjectReachable(open),"The layer's button did not hide its layer and set Completed");
    Require(session.TryObserveObjectActivation(open,StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { LayerChanges.Count:1 }&&session.VisibleLayers.Count==1,"The layer could not be shown again");
    session.NavigateTo(p.Slides.Single(slide=>slide.PartName==Two));session.GoBack();
    Require(session.VisibleLayers.Count==0&&p.Variables.Single(v=>v.Name=="Score").Value=="3"&&!p.IsDirty&&!p.CanUndo,"A new visit kept the layer, or the preview changed the project");

    var both=TwoSlides(Slide(set+Show("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0003","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0004",extraId)+Show("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0011","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0012",detailsId),details+extra));
    var bothSession=new StoryPreviewSession(both,both.Slides.Single(slide=>slide.PartName==One));
    Require(bothSession.TryObserveObjectActivation(both.Slides.Single(slide=>slide.PartName==One).Objects.Single(item=>item.Name=="Open details"),StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&bothSession.DispatchStoredObjectNumberAdds() is { LayerChanges:[{ LayerName:"Extra", Shown:true }, { LayerName:"Details", AlsoHidden:["Extra"] }] }&&bothSession.VisibleLayers is [{ LayerName:"Details" }],
        "Showing a layer that hides other layers did not hide the one shown before it");

    var showFirst=Open(Plan((StoryName,VariableStory()),(One,Slide(Show("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0003","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0004",detailsId)+set,details))));
    Require(showFirst.GetPreviewObjectClickOwners().All(owner=>owner.ObjectName!="Open details"),"A Show layer before a variable action did not leave the owner out");
    foreach(var (layers,why) in new[]{
        (Layer(detailsId,"Details"," stop='true' modal='true'",close,layerStart.Replace("useVar='false'","useVar='true'")),"a layer with a start action the preview cannot run"),
        (Layer(detailsId,"Details"," stop='true' modal='true'",close,layerStart,"feedBackLayer"),"a quiz feedback layer") })
    {
        var q=Open(Plan((StoryName,VariableStory()),(One,Slide(set+Show("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0003","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0004",detailsId),layers))));
        // Since round 32 a feedback layer is listed (IsQuizFeedback) but a stored click still never shows it.
        Require(q.GetPreviewLayers().All(layer=>layer.IsQuizFeedback)&&q.GetPreviewObjectClickOwners().Single(owner=>owner.ObjectName=="Open details") is { ActionCount:1, LayerActions.Count:0, NotRunActions:["showSubSlide"] },"The preview showed "+why);
    }
});
Check("Click owners with a stale parentG or state copies of their triggers run; real group children run only in a supported group that leaves their click alone; layer objects follow their layer's own clock",()=>
{
    const string layerId="abab0000-abab-4bab-8bab-abababab0031";
    string Click(string trigger)=>trigger.Replace("event='OnStart'","event='OnClick'");
    var set=Click(NativeStartTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0031","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0032","ass","7"));
    var show=Click(NativeStartTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0033","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0034","ass","0"))
        .Replace("action='adjustVar'","action='showSubSlide'").Replace("<sldLayer/>",$"<sldLayer showG='{layerId}'/>").Replace("varG='22222222-2222-4222-8222-222222222221' ","");
    var add=Click(NativeStartTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0035","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0036","add","1"));
    // The owner carries a parentG naming nothing, and its two states each hold a copy of its shape with the same triggers.
    string StateCopy(string name)=>$"<state name='{name}'><shapeLst><roundRect g='bcbc0000-bcbc-4bcb-8bcb-bcbcbcbc00{(name=="Normal"?"01":"02")}' name='Copy' zOrder='0' parentG='dede0000-dede-4ded-8ded-dededede0001'><loc l='0' t='0' r='10' b='10'/><trigLst>{set}{show}</trigLst></roundRect></shapeLst></state>";
    string Slide(string ownerExtra,string layerObjectTiming,string layerPause=" pause='false'")=>First.Replace("</shapeLst>",
            $"<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1' name='Start' zOrder='2' initState='Normal'{ownerExtra}><loc l='300' t='100' r='450' b='150'/><trigLst>{set}{show}</trigLst><stateLst>{StateCopy("Normal")}{StateCopy("Hover")}</stateLst></roundRect></shapeLst>")
        .Replace("<opaque",$"<sldLayerLst><sldLayer g='{layerId}' name='Layer 1' stop='true' modal='false'{layerPause}><shapeLst><roundRect g='bcbc0000-bcbc-4bcb-8bcb-bcbcbcbc0031' name='Late button' zOrder='0'><tmCtxLst>{layerObjectTiming}</tmCtxLst><loc l='10' t='10' r='60' b='40'/><trigLst>{add}</trigLst></roundRect></shapeLst></sldLayer></sldLayerLst><opaque");
    const string late="<txtTmCtx start='1000' dur='2000' untilEnd='false'/>";
    var p=Open(Plan((StoryName,VariableStory()),(One,Slide(" parentG='dede0000-dede-4ded-8ded-dededede0001'",late))));
    var owners=p.GetPreviewObjectClickOwners();
    Require(owners.Single(owner=>owner.ObjectName=="Start") is { ActionCount:1, LayerActions:[{ Kind:StoryPreviewLayerActionKind.Show, LayerName:"Layer 1" }] }
        &&owners.Single(owner=>owner.ObjectName=="Late button") is { LayerId:layerId, LayerWindowStartMs:1000, LayerWindowEndMs:3000 }&&owners.All(owner=>owner.ObjectName!="Copy"),
        "A stale-parent owner with state copies, or the late layer button, was not discovered, or a state copy became an owner: "+string.Join(" | ",owners.Select(owner=>owner.ObjectName)));
    var slide=p.Slides.Single();var start=slide.Objects.Single(item=>item.Name=="Start");var button=slide.Layers.Single().Objects.Single(item=>item.Name=="Late button");
    var session=new StoryPreviewSession(p,slide);session.Seek(500);
    Require(session.TryObserveObjectActivation(start,StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { NumberActionsApplied:1, LayerChanges:[{ Shown:true }] }
        &&session.NumberValues["Score"]==7,"The stale-parent owner did not run its Set and Show layer");
    Require(session.LayerElapsedMilliseconds(layerId)==0&&!session.IsObjectReachable(button)&&!session.TryObserveObjectActivation(button,StoryPreviewObjectActivationSource.MousePrimary,true,true),
        "A layer object was reachable before its start on the layer's own timeline");
    session.Seek(1700);
    Require(session.LayerElapsedMilliseconds(layerId)==1200&&session.IsObjectReachable(button)&&session.TryObserveObjectActivation(button,StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&session.DispatchStoredObjectNumberAdds() is { Changes:[{ PreviousValue:7, Value:8 }] },"The layer object was not reachable inside its window on the layer's timeline");
    session.Seek(3600);Require(!session.IsObjectReachable(button),"The layer object stayed reachable after its window ended");
    Require(Open(Plan((StoryName,VariableStory()),(One,Slide("",late.Replace("untilEnd='false'","untilEnd='true'"))))).GetPreviewObjectClickOwners()
            .Single(owner=>owner.ObjectName=="Late button").LayerWindowEndMs==double.PositiveInfinity,"An until-end layer object did not get an open window");
    Require(Open(Plan((StoryName,VariableStory()),(One,Slide("",late," pause='true'")))).GetPreviewObjectClickOwners().Single(owner=>owner.ObjectName=="Late button").LayerWindowStartMs==1000,
        "A late object on a layer that pauses the base slide did not get its window on the layer clock (round 32)");
    var grouped=Slide(" parentG='dede0000-dede-4ded-8ded-dededede0002'",late).Replace("<opaque","<group g='dede0000-dede-4ded-8ded-dededede0002' name='Group' zOrder='9'><loc l='0' t='0' r='500' b='500'/><childLst><g>bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1</g></childLst></group><opaque");
    Require(Open(Plan((StoryName,VariableStory()),(One,grouped))).GetPreviewObjectClickOwners().All(owner=>owner.ObjectName!="Start"),"A child of a real group became a click owner");
    // Round 70: members of a group the editor supports run their clicks, unless a group above them changes what a click does.
    const string groupId="dede0000-dede-4ded-8ded-dededede0003",tileId="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb2";
    string InGroup(string groupAttributes="",string groupTriggers="",string timing="<tmCtxLst version='2'><tmCtx start='0' dur='5000' untilEnd='true'/></tmCtxLst>",string visible="true",string layerTrigger="")=>
        Slide($" parentG='{groupId}'",late).Replace("<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1'",
            $"<group g='{groupId}' name='Buttons' zOrder='5' initState=''{groupAttributes}><tmProps visible='{visible}' hideAll='false'/>{timing}<loc l='290' t='90' r='460' b='220'/><childLst><g>bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1</g><g>{tileId}</g></childLst><trigLst>{groupTriggers}</trigLst><stateLst/></group>"
            +$"<roundRect g='{tileId}' name='Tile' zOrder='3' initState='Normal' parentG='{groupId}'><loc l='300' t='160' r='450' b='210'/><trigLst/></roundRect><roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1'")
        .Replace("<trigLst>"+add+"</trigLst>","<trigLst>"+add+layerTrigger+"</trigLst>");
    var member=Open(Plan((StoryName,VariableStory()),(One,InGroup())));
    Require(member.Slides.Single().Groups is [{ CanMove:true, MemberIds.Count:2 }]&&member.GetPreviewObjectClickOwners().Single(owner=>owner.ObjectName.EndsWith("Start",StringComparison.Ordinal)) is { ActionCount:1, LayerActions.Count:1 },
        "A member of a supported group was not a click owner: "+string.Join(" | ",member.GetPreviewObjectClickOwners().Select(owner=>owner.ObjectName))+" "+member.Slides.Single().Groups.FirstOrDefault()?.UnsupportedReason);
    var groupedStart=member.Slides.Single().Objects.Single(item=>item.Id=="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1");var groupedSession=new StoryPreviewSession(member,member.Slides.Single());groupedSession.Seek(500);
    Require(!groupedStart.CanEditBounds&&groupedSession.TryObserveObjectActivation(groupedStart,StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&groupedSession.DispatchStoredObjectNumberAdds() is { NumberActionsApplied:1, LayerChanges:[{ Shown:true }] }&&groupedSession.NumberValues["Score"]==7,"The preview did not run a group member's Set and Show layer");
    // Authoring on a member writes into the member's own trigger list, as Storyline stores the one corpus grouped click owner.
    var memberBytes=member.GetPackagePartBytes(One);var tile=member.Slides.Single().Objects.Single(item=>item.Id==tileId);
    Require(member.CanCreateObjectNumberAction(tile)&&member.FindContainingGroup(tile)?.Id==groupId,"A group member could not take a click action");
    var tileAdd=member.CreateObjectNumberAction(tile,"Score",StoryNumberOperation.Add,2);var tileXml=Text(member,One);
    var tileStart=tileXml.IndexOf($"<roundRect g=\"{tileId}\"",StringComparison.Ordinal) is var at and >= 0 ? at : tileXml.IndexOf($"<roundRect g='{tileId}'",StringComparison.Ordinal);
    Require(tileStart>=0&&tileXml.IndexOf(tileAdd,StringComparison.Ordinal) is var written&&written>tileStart&&written<tileXml.IndexOf("</roundRect>",tileStart,StringComparison.Ordinal)
        &&tileXml.Contains($"copiedG=\"{tileId}\"",StringComparison.Ordinal),"The member's click action was not written into its own trigger list");
    tile=member.Slides.Single().Objects.Single(item=>item.Id==tileId);var tileSession=new StoryPreviewSession(member,member.Slides.Single());tileSession.Seek(500);
    Require(member.GetObjectNumberActions(tile) is [{ Display:"Add 2 to Score" }]&&tileSession.TryObserveObjectActivation(tile,StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&tileSession.DispatchStoredObjectNumberAdds() is { Changes:[{ PreviousValue:3, Value:5 }] },"The preview did not run the Add authored on a group member");
    member.Undo();Require(memberBytes.SequenceEqual(member.GetPackagePartBytes(One))&&!member.CanUndo,"Undo did not remove the member's click action exactly");
    // A group's non-click trigger (corpus groups show a layer OnEnd) leaves its members' clicks alone.
    var onEnd=show.Replace("event='OnClick'","event='OnEnd'").Replace("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0033","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0037").Replace("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0034","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0038");
    Require(Open(Plan((StoryName,VariableStory()),(One,InGroup(groupTriggers:onEnd)))).GetPreviewObjectClickOwners().Any(owner=>owner.ObjectName.EndsWith("Start",StringComparison.Ordinal)),"A group's OnEnd trigger stopped its member's click");
    var groupClick=add.Replace("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0035","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0039").Replace("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0036","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0040");
    foreach(var (label,variant) in new[]{
        ("a group click trigger",InGroup(groupTriggers:groupClick)),("no group timeline",InGroup(timing:"")),("a late group",InGroup(timing:"<tmCtxLst version='2'><tmCtx start='1000' dur='5000' untilEnd='true'/></tmCtxLst>")),
        ("a hidden group",InGroup(visible:"false")),("a group starting in another state",InGroup().Replace("name='Buttons' zOrder='5' initState=''","name='Buttons' zOrder='5' initState='Hidden'")),("a rotated group",InGroup(" rot='45'")),
        ("a group another trigger names",InGroup(layerTrigger:groupClick.Replace("<clickLst/>",$"<clickLst objG='{groupId}'/>").Replace("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0039","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0041").Replace("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0040","cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0042")))})
        Require(Open(Plan((StoryName,VariableStory()),(One,variant))).GetPreviewObjectClickOwners().All(owner=>!owner.ObjectName.EndsWith("Start",StringComparison.Ordinal)),"A member of "+label+" became a click owner");
});
Check("Quiz feedback layers appear only on an explicit result choice, run their start actions, and their Continue button runs its actions, hides the layer and jumps",()=>
{
    const string twoId="abab0000-abab-4bab-8bab-abababab0302",correctId="abab0000-abab-4bab-8bab-abababab0321",incorrectId="abab0000-abab-4bab-8bab-abababab0322";
    string Click(string trigger)=>trigger.Replace("event='OnStart'","event='OnClick'");
    string Native(string id,string op,string literal)=>NativeStartTrigger(id,id.Replace("-8cdc-","-9cdc-"),op,literal);
    string Layered(string id,string action,string subtype,string slide,string layer)=>Click(Native(id,"ass","0")).Replace("action='adjustVar' actSubType='next'",$"action='{action}' actSubType='{subtype}'")
        .Replace("<slide showNav='false'/>",slide).Replace("<sldLayer/>",layer).Replace("varG='22222222-2222-4222-8222-222222222221' ","");
    var cont=Click(Native("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0321","add","200"))
        +Layered("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0322","hideSubSlide","me","<slide showNav='false'/>","<sldLayer/>")
        +Layered("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0323","jumpToSlide","spec",$"<slide jumpG='{twoId}' showNav='false'/>","<sldLayer/>");
    string Feedback(string id,string label,string buttons,string start)=>$"<feedBackLayer g='{id}' name='' defaultName='{label}' modal='true' pause='true' stop='true'><shapeLst><feedBackBtn g='{id.Replace("abab0000","bcbc0000")}' name='Continue' zOrder='0'><tmCtxLst><txtTmCtx start='0' dur='5000' untilEnd='true'/></tmCtxLst><loc l='10' t='10' r='90' b='40'/><trigLst>{buttons}</trigLst></feedBackBtn></shapeLst>"
        +(start.Length>0?$"<trigLst>{start}</trigLst>":"")+"</feedBackLayer>";
    const string submit="<trig g='cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0331' name='SubmitInteraction' type='internalEdit' edit='all'><data enabled='true' event='OnClick' action='submitInteraction' actSubType='next'><slide/><scene/></data><condLst/></trig>";
    const string previous="<trig g='cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0332' name='Previous' type='user' edit='variablename, subslides, keypresskeys, actions, operators, variablevalue, variableoperators'><data enabled='true' event='OnClick' action='jumpToSlide' actSubType='prev'><slide/><scene/></data><condLst/></trig>";
    var showFeedback=Layered("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0333","showSubSlide","next","<slide showNav='false'/>",$"<sldLayer showG='{correctId}'/>");
    string Slide(string slideTriggers)=>First.Replace("</shapeLst>",$"<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb1' name='Cheat' zOrder='2'><loc l='300' t='100' r='450' b='150'/><trigLst>{Click(Native("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0334","ass","1"))}{showFeedback}</trigLst></roundRect></shapeLst>")
        .Replace("<opaque",$"<trigLst>{slideTriggers}</trigLst><sldLayerLst>{Feedback(correctId,"Correct",cont,Native("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0324","add","1"))}{Feedback(incorrectId,"Incorrect",Layered("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0325","hideSubSlide","me","<slide showNav='false'/>","<sldLayer/>"),"")}</sldLayerLst><opaque");
    StoryProject TwoSlides(string slide)
    {
        var q=Open(Plan((StoryName,VariableStory()),(One,slide)));
        q.ApplyPackageChanges(Plan((StoryName,Text(q,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),(RelsName,Text(q,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),
            Plan((Two,Second.Replace("g='two'",$"g='{twoId}'"))),Array.Empty<string>());
        var saved=Target();q.SaveCopy(saved);return StoryProject.Open(saved);
    }
    var p=TwoSlides(Slide(submit+previous));
    Require(p.GetPreviewLayers() is [
            { LayerId:correctId, LayerName:"Correct", IsQuizFeedback:true, BlocksBase:true, HidesOtherLayers:true, StartActions:[{ VariableName:"Score", NumberOperation:StoryNumberOperation.Add, NumberLiteral:1 }] },
            { LayerId:incorrectId, LayerName:"Incorrect", IsQuizFeedback:true, StartActions.Count:0 }],
        "The feedback layers were not discovered with their defaultName labels and start action");
    var owners=p.GetPreviewObjectClickOwners();
    Require(owners.Single(owner=>owner.LayerId==correctId) is { ObjectName:"Continue", ActionCount:1, LayerActions:[{ Kind:StoryPreviewLayerActionKind.Hide, LayerName:"Correct" }], Jump:{ Kind:StoryPreviewClickJumpKind.Slide, DestinationSlidePartName:Two } }
        &&owners.Single(owner=>owner.ObjectName=="Cheat") is { ActionCount:1, LayerActions.Count:0, NotRunActions:["showSubSlide"] },
        "The Continue button was not an owner with its Add, Hide and jump, or a stored click could show a feedback layer: "+string.Join(" | ",owners.Select(owner=>owner.ObjectName)));
    Require(Open(Plan((StoryName,VariableStory()),(One,Slide(submit.Replace("name='SubmitInteraction'","name='Grade'"))))).GetPreviewObjectClickOwners().Count==0,
        "A slide click trigger that is not the player's Submit button stopped blocking object clicks");

    var one=p.Slides.Single(slide=>slide.PartName==One);var cheat=one.Objects.Single(item=>item.Name=="Cheat");var button=one.Layers.Single(layer=>layer.Id==correctId).Objects.Single(item=>item.Name=="Continue");
    var session=new StoryPreviewSession(p,one);
    Require(session.QuizFeedbackLayers.Select(layer=>layer.LayerName).SequenceEqual(new[]{"Correct","Incorrect"})&&!session.IsObjectReachable(button)&&session.TryShowQuizFeedback("abab0000-abab-4bab-8bab-abababab0399")==null,
        "Feedback layers were not listed, a hidden feedback button was reachable, or an unknown layer was shown");
    Require(session.TryShowQuizFeedback(correctId) is { LayerName:"Correct", Shown:true, StartChanges:["Add 1: Score from 3 to 4"] }&&session.NumberValues["Score"]==4
        &&session.VisibleLayers is [{ IsQuizFeedback:true }]&&session.TryShowQuizFeedback(incorrectId)==null&&!session.IsObjectReachable(cheat)&&session.IsObjectReachable(button),
        "Choosing Correct did not show its layer once, run its start action, block the base and a second result");
    Require(session.TryObserveObjectActivation(button,StoryPreviewObjectActivationSource.KeyboardEnter,true,true)
        &&session.DispatchStoredObjectNumberAdds() is { Changes:[{ PreviousValue:4, Value:204 }], LayerChanges:[{ Shown:false, LayerName:"Correct" }], Jump:{ DestinationSlidePartName:Two } }
        &&session.NumberValues["Score"]==204&&session.Snapshot.SlidePartName==Two,"Continue did not add 200, hide the feedback and jump");
    session.GoBack();Require(session.VisibleLayers.Count==0&&session.TryShowQuizFeedback(incorrectId) is { LayerName:"Incorrect" }&&p.Variables.Single(v=>v.Name=="Score").Value=="3"&&!p.IsDirty,
        "A new visit kept the feedback, refused the other result, or the preview changed the project");
});
Check("A multiple-choice answer is graded from the stored correct choice and shows the feedback layer Storyline names for that result",()=>
{
    const string q="abab0000-abab-4bab-8bab-abababab0331",right="abab0000-abab-4bab-8bab-abababab0332",wrong="abab0000-abab-4bab-8bab-abababab0333";
    const string correctId="abab0000-abab-4bab-8bab-abababab0334",incorrectId="abab0000-abab-4bab-8bab-abababab0335";
    string Radio(string id,string label,bool correct,string feedback="00000000-0000-0000-0000-000000000000")=>
        $"<radio g='{id}' name='Radio Button' zOrder='1' parentG='{q}'><loc l='10' t='10' r='200' b='40'/><text>{label}</text><plain>{label}</plain><scoreData correct='{(correct?"true":"false")}' pts='0' feedBkG='{feedback}' showFeedBk='false'/></radio>";
    string Slide(string mode="intr",string corFb=correctId,string rightRadio="",string start="")=>First.Replace("</shapeLst>",
            $"<multiChoiceIntr g='{q}' name='Capital question' zOrder='0'><loc l='0' t='0' r='400' b='200'/><childLst><g>{right}</g><g>{wrong}</g></childLst><intrProps feedbk='{mode}' corPts='10' incPts='0' corFbG='{corFb}' incFbG='{incorrectId}' attempts='one'/></multiChoiceIntr>"
            +(rightRadio.Length>0?rightRadio:Radio(right,"Paris",true,mode=="choice"?correctId:"00000000-0000-0000-0000-000000000000"))+Radio(wrong,"Lyon",false,mode=="choice"?incorrectId:"00000000-0000-0000-0000-000000000000")+"</shapeLst>")
        .Replace("<opaque",$"<sldLayerLst><feedBackLayer g='{correctId}' name='' defaultName='Correct' modal='true' pause='true' stop='true'><shapeLst/>{start}</feedBackLayer><feedBackLayer g='{incorrectId}' name='' defaultName='Incorrect' modal='true' pause='true' stop='true'><shapeLst/></feedBackLayer></sldLayerLst><opaque");
    var start="<trigLst>"+NativeStartTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0336","cdcd0000-cdcd-4cdc-9cdc-cdcdcdcd0336","add","10")+"</trigLst>";
    var p=Open(Plan((StoryName,VariableStory()),(One,Slide(start:start))));
    Require(p.GetPreviewQuestions() is [{ SlidePartName:One, InteractionId:q, Name:"Capital question", FeedbackByChoice:false, CorrectLayerId:correctId, IncorrectLayerId:incorrectId, CorrectPoints:10,
            Choices:[{ ObjectId:right, Label:"Paris", Order:0, IsCorrect:true }, { ObjectId:wrong, Label:"Lyon", Order:1, IsCorrect:false }] }],
        "The multiple-choice question, its choices or its feedback layers were not discovered: "+p.GetPreviewQuestions().Count);
    var session=new StoryPreviewSession(p);
    Require(session.Questions.Count==1&&session.TrySubmitAnswer(q,"abab0000-abab-4bab-8bab-abababab0399")==null&&session.VisibleLayers.Count==0,"An unknown choice was graded");
    Require(session.TrySubmitAnswer(q,wrong) is { IsCorrect:false, ChoiceLabel:"Lyon", Feedback:{ LayerName:"Incorrect", Shown:true } }&&session.VisibleLayers is [{ LayerName:"Incorrect" }]
        &&session.TrySubmitAnswer(q,right)==null&&session.NumberValues["Score"]==3,"A wrong answer did not show Incorrect, or a second answer was accepted while feedback was visible");
    var again=new StoryPreviewSession(p);
    Require(again.TrySubmitAnswer(q,right) is { IsCorrect:true, Feedback:{ LayerName:"Correct", StartChanges:["Add 10: Score from 3 to 13"] } }&&again.NumberValues["Score"]==13,
        "The right answer did not show Correct and run its start action");
    var byChoice=new StoryPreviewSession(Open(Plan((StoryName,VariableStory()),(One,Slide("choice")))));
    Require(byChoice.TrySubmitAnswer(q,wrong) is { IsCorrect:false, Feedback:{ LayerName:"Incorrect" } },"Feedback by choice did not show the chosen answer's layer");
    var none=new StoryPreviewSession(Open(Plan((StoryName,VariableStory()),(One,Slide(corFb:"00000000-0000-0000-0000-000000000000")))));
    Require(none.TrySubmitAnswer(q,right) is { IsCorrect:true, Feedback:null }&&none.VisibleLayers.Count==0,"A result without a feedback layer was not graded without showing one");
    foreach(var (source,why) in new[]{
        (Slide(rightRadio:Radio(right,"Paris",false)),"no correct answer"),
        (Slide(mode:"none"),"another feedback mode"),
        (Slide(corFb:wrong),"a correct feedback id naming an element that is not a feedback layer"),
        (Slide(rightRadio:Radio(right,"Paris",true).Replace($"parentG='{q}'","parentG='abab0000-abab-4bab-8bab-abababab0397'")),"a choice owned by another parent") })
        Require(Open(Plan((StoryName,VariableStory()),(One,source))).GetPreviewQuestions().Count==0,"A question with "+why+" became gradable");
    var dangling=new StoryPreviewSession(Open(Plan((StoryName,VariableStory()),(One,Slide(corFb:"abab0000-abab-4bab-8bab-abababab0398")))));
    Require(dangling.Questions is [{ CorrectLayerId:"" }]&&dangling.TrySubmitAnswer(q,right) is { IsCorrect:true, Feedback:null },"A feedback id naming nothing on the slide (round 36) was not treated as no feedback");
    Require(p.Variables.Single(v=>v.Name=="Score").Value=="3"&&!p.IsDirty&&!p.CanUndo,"Grading changed the project");
});
Check("A graded answer whose result has no feedback layer goes on to the next slide, as Storyline does; with a feedback layer or no next slide it stays (round 98)",()=>
{
    // Storyline 3.130, 2026-12-07: in the bananas game a correct answer, whose Correct reference names a deleted layer, went straight to the next question.
    const string q="abab0000-abab-4bab-8bab-abababab0981",right="abab0000-abab-4bab-8bab-abababab0982",wrong="abab0000-abab-4bab-8bab-abababab0983",incorrectId="abab0000-abab-4bab-8bab-abababab0984";
    const string twoId="abab0000-abab-4bab-8bab-abababab0985";
    string Radio(string id,string label,bool correct)=>$"<radio g='{id}' name='Radio Button' zOrder='1' parentG='{q}'><loc l='10' t='10' r='200' b='40'/><text>{label}</text><plain>{label}</plain><scoreData correct='{(correct?"true":"false")}' pts='0' feedBkG='00000000-0000-0000-0000-000000000000' showFeedBk='false'/></radio>";
    string Slide(string corFb)=>First.Replace("</shapeLst>",
            $"<multiChoiceIntr g='{q}' name='Capital question' zOrder='0'><loc l='0' t='0' r='400' b='200'/><childLst><g>{right}</g><g>{wrong}</g></childLst><intrProps feedbk='intr' corPts='10' incPts='0' corFbG='{corFb}' incFbG='{incorrectId}' attempts='one'/></multiChoiceIntr>"
            +Radio(right,"Paris",true)+Radio(wrong,"Lyon",false)+"</shapeLst>")
        .Replace("<opaque",$"<sldLayerLst><feedBackLayer g='{incorrectId}' name='' defaultName='Incorrect' modal='true' pause='true' stop='true'><shapeLst/></feedBackLayer></sldLayerLst><opaque");
    StoryProject TwoSlides(string corFb)
    {
        var p=Open(Plan((StoryName,VariableStory()),(One,Slide(corFb))));
        p.ApplyPackageChanges(Plan((StoryName,Text(p,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),(RelsName,Text(p,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),
            Plan((Two,Second.Replace("g='two'",$"g='{twoId}'"))),Array.Empty<string>());
        var saved=Target();p.SaveCopy(saved);return StoryProject.Open(saved);
    }
    foreach(var (corFb,why) in new[]{("00000000-0000-0000-0000-000000000000","no Correct layer"),("abab0000-abab-4bab-8bab-abababab0989","a Correct reference naming a deleted layer")})
    {
        var p=TwoSlides(corFb);var one=p.Slides.Single(slide=>slide.PartName==One);
        Require(p.GetPreviewQuestions() is [{ CorrectLayerId:"", NextSlidePartName:Two }],$"With {why}, the question was not read with its next slide");
        var session=new StoryPreviewSession(p,one);
        Require(session.TrySubmitAnswer(q,right) is { IsCorrect:true, Feedback:null, AdvancedToSlideName:"Two" }&&session.Snapshot.SlidePartName==Two,$"With {why}, a correct answer did not go on to the next slide");
        var stays=new StoryPreviewSession(p,one);
        Require(stays.TrySubmitAnswer(q,wrong) is { IsCorrect:false, Feedback:{ LayerName:"Incorrect" }, AdvancedToSlideName:null }&&stays.Snapshot.SlidePartName==One,$"With {why}, a wrong answer did not show Incorrect and stay");
        Require(!p.IsDirty&&!p.CanUndo,"Grading changed the project");
    }
    // The last slide of its scene has no next slide: the answer is graded and the preview stays.
    var last=new StoryPreviewSession(Open(Plan((StoryName,VariableStory()),(One,Slide("00000000-0000-0000-0000-000000000000")))));
    Require(last.Questions is [{ NextSlidePartName:"" }]&&last.TrySubmitAnswer(q,right) is { IsCorrect:true, Feedback:null, AdvancedToSlideName:null }&&last.Snapshot.SlidePartName==One,
        "An answer on the scene's last slide did not stay");
});
Check("Submitting an answer makes its choice Selected and runs the slide's Submit-bound actions conditioned on it, before the feedback",()=>
{
    const string q="abab0000-abab-4bab-8bab-abababab0341",right="abab0000-abab-4bab-8bab-abababab0342",wrong="abab0000-abab-4bab-8bab-abababab0343",correctId="abab0000-abab-4bab-8bab-abababab0344";
    string Radio(string id,string label,bool correct)=>$"<radio g='{id}' name='Radio Button' zOrder='1' parentG='{q}'><loc l='10' t='10' r='200' b='40'/><text>{label}</text><plain>{label}</plain><scoreData correct='{(correct?"true":"false")}' pts='0' feedBkG='00000000-0000-0000-0000-000000000000' showFeedBk='false'/></radio>";
    string Bound(string id,string op,string literal,string choice)=>NativeStartTrigger(id,id.Replace("-8cdc-","-9cdc-"),op,literal).Replace("event='OnStart'","event='OnClick'")
        .Replace("<frame restore='true'/>","<frame actionG='dede0000-dede-4ded-8ded-dededede0341' restore='true'/>")
        .Replace("<condLst/>",$"<condLst><trigCond g='{id.Replace("cdcd0000","cece0000")}' op='ass' dataType='state' andOr='and'><shapeState shapeG='{choice}' op='eq' name='Selected'/></trigCond></condLst>");
    var triggers=Bound("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0341","add","5",right)+Bound("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0342","minus","1",wrong);
    string Slide(string slideTriggers)=>First.Replace("</shapeLst>",
            $"<multiChoiceIntr g='{q}' name='Capital question' zOrder='0'><loc l='0' t='0' r='400' b='200'/><childLst><g>{right}</g><g>{wrong}</g></childLst><intrProps feedbk='intr' corPts='10' incPts='0' corFbG='{correctId}' incFbG='00000000-0000-0000-0000-000000000000' attempts='one'/></multiChoiceIntr>"
            +Radio(right,"Paris",true)+Radio(wrong,"Lyon",false)+"</shapeLst>")
        .Replace("<opaque",$"<trigLst>{slideTriggers}</trigLst><sldLayerLst><feedBackLayer g='{correctId}' name='' defaultName='Correct' modal='true' pause='true' stop='true'><shapeLst/></feedBackLayer></sldLayerLst><opaque");
    var p=Open(Plan((StoryName,VariableStory()),(One,Slide(triggers))));
    Require(p.GetPreviewQuestions() is [{ SubmitActions:[{ ChoiceObjectId:right, Action:{ VariableName:"Score", NumberOperation:StoryNumberOperation.Add, NumberLiteral:5 } }, { ChoiceObjectId:wrong, Action:{ NumberOperation:StoryNumberOperation.Subtract } }] }],
        "The Submit-bound actions conditioned on a Selected choice were not discovered");
    var session=new StoryPreviewSession(p);
    Require(session.TrySubmitAnswer(q,right) is { IsCorrect:true, SubmitChanges:["Add 5: Score from 3 to 8"], Feedback:{ LayerName:"Correct" } }
        &&session.NumberValues["Score"]==8&&session.SelectedChoices[q]==right,"The right answer did not run its conditioned action before showing Correct, or its choice was not Selected");
    var wrongSession=new StoryPreviewSession(p);
    Require(wrongSession.TrySubmitAnswer(q,wrong) is { IsCorrect:false, SubmitChanges:["Subtract 1: Score from 3 to 2"], Feedback:null }&&wrongSession.NumberValues["Score"]==2,
        "The wrong answer did not run only its own conditioned action");
    foreach(var variant in new[]{ triggers.Replace("name='Selected'","name='Visited'"), triggers.Replace("dataType='state'","dataType='var'"), triggers.Replace("event='OnClick'","event='OnStart'") })
        Require(Open(Plan((StoryName,VariableStory()),(One,Slide(variant)))).GetPreviewQuestions() is [{ SubmitActions.Count:0 }],"A trigger with another state, condition type or event became a submit action");
});
Check("Object states: clicks set built-in Visited or toggle Selected, stored Change state actions set a named state, and a Disabled object stops taking clicks",()=>
{
    const string disabledState="efef0000-efef-4efe-8efe-efefefef0351";
    string Click(string trigger)=>trigger.Replace("event='OnStart'","event='OnClick'");
    var add=Click(NativeStartTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0351","cdcd0000-cdcd-4cdc-9cdc-cdcdcdcd0351","add","1"));
    var disable=Click(NativeStartTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0352","cdcd0000-cdcd-4cdc-9cdc-cdcdcdcd0352","ass","0"))
        .Replace("action='adjustVar'","action='changeShapeState'").Replace("varG='22222222-2222-4222-8222-222222222221' ","")
        .Replace("<shape setStateName='' stateInclude='all' statesNot='are' stateName=''>","<shape setStateG='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb352' setStateName='Disabled' stateInclude='all' statesNot='are' stateName=''>"); // round 81: the target object's id
    var add2=Click(NativeStartTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0353","cdcd0000-cdcd-4cdc-9cdc-cdcdcdcd0353","add","10"));
    var add3=Click(NativeStartTrigger("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd0354","cdcd0000-cdcd-4cdc-9cdc-cdcdcdcd0354","add","100"));
    string Owner(string id,string name,string triggers,string states)=>$"<roundRect g='{id}' name='{name}' zOrder='2' initState='Normal'><loc l='300' t='100' r='450' b='150'/><trigLst>{triggers}</trigLst><stateLst>{states}</stateLst></roundRect>";
    var slide=First.Replace("</shapeLst>",Owner("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb351","Lock",add+disable,"<state g='efef0000-efef-4efe-8efe-efefefef0352' name='Normal'/><state g='efef0000-efef-4efe-8efe-efefefef0353' name='Visited'/>")
        +Owner("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb352","Target",add2,$"<state g='efef0000-efef-4efe-8efe-efefefef0354' name='Normal'/><state g='{disabledState}' name='Disabled'/>")
        +Owner("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb353","Toggle",add3,"<state g='efef0000-efef-4efe-8efe-efefefef0355' name='Normal'/><state g='efef0000-efef-4efe-8efe-efefefef0356' name='Selected'/>")+"</shapeLst>");
    var p=Open(Plan((StoryName,VariableStory()),(One,slide)));
    Require(p.GetPreviewObjectClickOwners().Single(owner=>owner.ObjectName=="Lock") is { ActionCount:1, NotRunActions.Count:0, StateChanges:[{ TargetName:"Target", StateName:"Disabled", Order:1 }] }
        &&p.GetPreviewObjectClickOwners().Count==3,"The Change state action was not a closed action, or an owner was lost");
    var objects=p.Slides.Single().Objects;var lockButton=objects.Single(item=>item.Name=="Lock");var target=objects.Single(item=>item.Name=="Target");var toggle=objects.Single(item=>item.Name=="Toggle");
    var session=new StoryPreviewSession(p);
    Require(session.StoredObjectStateChangeCount==1&&session.ObjectStates.Select(item=>item.ObjectName+"="+item.State).SequenceEqual(new[]{"Lock=Normal","Target=Normal","Toggle=Normal"})&&session.IsObjectReachable(target),
        "The initial object states were not Normal, or Target was unreachable");
    Require(session.TryObserveObjectActivation(lockButton,StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { NumberActionsApplied:1,
            StateChanges:[{ ObjectName:"Lock", PreviousState:"Normal", State:"Visited", BuiltIn:true }, { ObjectName:"Target", PreviousState:"Normal", State:"Disabled", BuiltIn:false }] },
        "The click did not set Lock to Visited and Target to Disabled");
    Require(!session.IsObjectReachable(target)&&!session.TryObserveObjectActivation(target,StoryPreviewObjectActivationSource.MousePrimary,true,true),"A Disabled object still took clicks");
    foreach(var expected in new[]{"Selected","Normal"})
        Require(session.TryObserveObjectActivation(toggle,StoryPreviewObjectActivationSource.KeyboardEnter,true,true)&&session.DispatchStoredObjectNumberAdds() is { StateChanges:[{ ObjectName:"Toggle", State:var state, BuiltIn:true }] }&&state==expected,
            "Clicking an object with a Selected state did not toggle it to "+expected);
    session.NavigateTo(p.Slides.Single());Require(session.ObjectStates.All(item=>item.State=="Visited"||item.ObjectName!="Lock"),"NavigateTo the same slide must not start a visit");
    Require(session.NumberValues["Score"]==3+1+100+100&&!p.IsDirty&&!p.CanUndo,"Values or the project changed unexpectedly");
    Require(Open(Plan((StoryName,VariableStory()),(One,slide.Replace("setStateName='Disabled'","setStateName='Hidden'")))).GetPreviewObjectClickOwners()
        .Single(owner=>owner.ObjectName=="Lock") is { StateChanges.Count:0, NotRunActions:["changeShapeState"] },"A Change state whose name does not match its state element became a closed action");
});
Check("Group chains are walked without recursion: 20 levels keep the full name, 50,000 levels are refused or skipped instead of overflowing the stack",()=>
{
    string Chain(int count,string leaf)
    {
        var xml=new StringBuilder();
        for(var i=0;i<count;i++)
            xml.Append($"<group g='chain-{i}' name='G{i}' zOrder='{i}'{(i>0?$" parentG='chain-{i-1}'":"")}><childLst>{(i<count-1?$"<g>chain-{i+1}</g>":"")}</childLst></group>");
        return First.Replace("</shapeLst>",xml+leaf+"</shapeLst>");
    }
    var shallow=Open(Plan((StoryName,VariableStory()),(One,Chain(20,"<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb601' name='Leaf' zOrder='99' parentG='chain-19'><loc l='0' t='0' r='10' b='10'/></roundRect>"))));
    var expected=string.Join(" / ",Enumerable.Range(0,20).Select(i=>"G"+i))+" / Leaf";
    Require(shallow.Slides.Single().Objects.Any(item=>item.Name==expected),"A 20-level group chain lost its leaf or its name path");
    Exception? error=null;StoryProject? deep=null;
    try { deep=Open(Plan((StoryName,VariableStory()),(One,Chain(50000,"")))); } catch(Exception caught) { error=caught; }
    Require(error is null or InvalidDataException or NotSupportedException or InvalidOperationException,"A 50,000-level group chain failed with an unexpected error: "+error);
    Require(deep==null||deep.Slides.All(slide=>slide.Objects.Count<=33),"A 50,000-level group chain was walked past the depth cap");
    // Security review T-L2: an object list over 20,000 shapes is refused (the corpus maximum is 90).
    var many=new StringBuilder();for(var i=0;i<20001;i++)many.Append($"<roundRect g='many-{i}' name='M' zOrder='{i}'><loc l='0' t='0' r='1' b='1'/></roundRect>");
    Exception? crowdError=null;StoryProject? crowded=null;
    try { crowded=Open(Plan((StoryName,VariableStory()),(One,First.Replace("</shapeLst>",many+"</shapeLst>")))); } catch(Exception caught) { crowdError=caught; }
    Require(crowdError is InvalidDataException or NotSupportedException or InvalidOperationException||(crowdError==null&&crowded!.Slides.All(slide=>slide.Objects.Count<=20000)),"An object list of 20,001 shapes was opened: "+crowdError);
});
Check("Authoring slide-start Number and True/False actions writes Storyline's native OnStart record, which the preview finds, as one undoable change each",()=>
{
    var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(""))));var original=p.GetPackagePartBytes(One);
    StorySlide S()=>p.Slides.Single();
    Require(p.CanCreateSlideStartAction(S())&&!p.CanCreateSlideStartAction(null),"Slide-start authoring availability is wrong");
    var set=p.CreateSlideStartNumberAction(S(),"score",StoryNumberOperation.Assign,5);
    var flag=p.CreateSlideStartBooleanAction(S(),"Completed",true);
    var xml=Text(p,One);
    Require(xml.Contains("event=\"OnStart\" action=\"adjustVar\" actSubType=\"next\"",StringComparison.Ordinal)&&!xml.Contains("copiedG",StringComparison.Ordinal)
        &&xml.Contains("varG=\"22222222-2222-4222-8222-222222222221\" op=\"ass\" varVal1=\"\" useVar=\"false\" dblVal=\"5\" boolVal=\"False\"",StringComparison.Ordinal)
        &&xml.Contains("varG=\"33333333-3333-4333-8333-333333333331\" op=\"ass\" varVal1=\"\" useVar=\"false\" dblVal=\"0\" boolVal=\"True\"",StringComparison.Ordinal),
        "The slide-start actions were not written in Storyline's native OnStart form");
    Require(p.GetSlideStartActions(S()) is [{ Display:"Set Score to 5", TriggerId:var listedSet }, { Display:"Set Completed to True", TriggerId:var listedFlag }]&&listedSet==set&&listedFlag==flag
        &&p.GetPreviewSlideStartNumberCandidates() is [{ VariableName:"Score", Literal:5, TriggerId:var candidate }]&&candidate==set
        &&p.GetPreviewSlideStartBooleanCandidates() is [{ VariableName:"Completed", Value:true, TriggerId:var flagCandidate }]&&flagCandidate==flag,
        "The slide-start actions were not listed in order or found by the preview");
    Reject(()=>p.CreateSlideStartNumberAction(S(),"Greeting",StoryNumberOperation.Add,1));Reject(()=>p.CreateSlideStartNumberAction(S(),"Score",StoryNumberOperation.Add,double.NaN));
    Reject(()=>p.CreateSlideStartBooleanAction(S(),"Score",true));
    var beforeEdit=p.GetPackagePartBytes(One);p.UpdateSlideStartNumberAction(S(),set,"Score",StoryNumberOperation.Add,2);
    Require(p.GetSlideStartActions(S()) is [{ Display:"Add 2 to Score", TriggerId:var editedSet }, _]&&editedSet==set&&p.GetPreviewSlideStartNumberCandidates() is [{ Literal:2, Operation:StoryNumberOperation.Add }],
        "Editing the Number start action did not change it in place");
    p.UpdateSlideStartBooleanAction(S(),flag,"completed",false);Require(p.GetSlideStartActions(S()) is [_, { Display:"Set Completed to False", TriggerId:var editedFlag }]&&editedFlag==flag,"Editing the True/False start action did not change it in place");
    Reject(()=>p.UpdateSlideStartNumberAction(S(),flag,"Score",StoryNumberOperation.Add,1));Reject(()=>p.UpdateSlideStartBooleanAction(S(),set,"Completed",true));
    p.MoveSlideStartAction(S(),flag,true);Require(p.GetSlideStartActions(S()) is [{ TriggerId:var movedFirst }, { TriggerId:var movedSecond }]&&movedFirst==flag&&movedSecond==set,"Moving the True/False start action earlier did not swap the two");
    Reject(()=>p.MoveSlideStartAction(S(),flag,true));Reject(()=>p.MoveSlideStartAction(S(),set,false));
    p.Undo();p.Undo();p.Undo();Require(beforeEdit.SequenceEqual(p.GetPackagePartBytes(One)),"Undo did not restore the edited and moved start actions exactly");
    p.DeleteSlideStartAction(S(),set);Require(p.GetSlideStartActions(S()) is [{ TriggerId:var left }]&&left==flag&&p.GetPreviewSlideStartNumberCandidates().Count==0,"Deleting the Number start action did not leave only the True/False one");
    Reject(()=>p.DeleteSlideStartAction(S(),set));
    p.Undo();p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&p.GetSlideStartActions(S()).Count==0,"Undo did not restore the exact slide");
    // Round 56: navigation triggers stay orderable beside start actions, which keep their place.
    const string firstId="77777777-7777-4777-8777-777777777756",secondId="88888888-8888-4888-8888-888888888856";
    var mixed=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(NavTrigger(firstId,"First route","next")+NavTrigger(secondId,"Second route","prev")))));
    StorySlide M()=>mixed.Slides.Single();
    var start=mixed.CreateSlideStartNumberAction(M(),"Score",StoryNumberOperation.Add,1);
    Require(mixed.GetReorderableSlideTriggers(M()).Select(item=>item.Id).SequenceEqual(new[]{firstId,secondId})&&mixed.CanReorderSlideTrigger(M(),secondId,StoryTriggerOrder.Earlier),
        "The navigation triggers were not orderable on a slide with a start action");
    mixed.ReorderSlideTrigger(M(),secondId,StoryTriggerOrder.Earlier);var reordered=Text(mixed,One);
    Require(mixed.GetReorderableSlideTriggers(M()).Select(item=>item.Id).SequenceEqual(new[]{secondId,firstId})&&reordered.IndexOf(secondId,StringComparison.Ordinal)<reordered.IndexOf(firstId,StringComparison.Ordinal)
        &&reordered.IndexOf(firstId,StringComparison.Ordinal)<reordered.IndexOf(start,StringComparison.Ordinal)&&mixed.GetSlideStartActions(M()) is [{ TriggerId:var kept }]&&kept==start,
        "Reordering moved the start action or did not swap the navigation triggers");
    Require(mixed.GetPreviewSlideStartNumberCandidates().Count==1,"The start action was lost after reordering");
});
Check("Start actions can be added to a regular layer's own trigger list, which the preview runs when the layer appears",()=>
{
    var dir=Path.Combine(Path.GetTempPath(),"sc-layerstart-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        var p=StoryProject.CreateNew(Path.Combine(dir,"course.story"),new());var part=p.Slides[0].PartName;
        p.CreateVariable(new StoryNewVariableOptions{Name="Score",Type=StoryVariableType.Number,DefaultValue="0"});
        var layer=p.CreateLayer(p.Slides.Single(slide=>slide.PartName==part),new StoryNewLayerOptions{Name="Details"});
        p.CreateObject(p.Slides.Single(slide=>slide.PartName==part),new(){Type=StoryNewObjectType.Rectangle,Name="Open",Text="Open",X=40,Y=40,Width=200,Height=80});
        StorySlide S()=>p.Slides.Single(slide=>slide.PartName==part);StoryObject Open()=>S().Objects.Single(item=>item.Name=="Open");
        p.CreateObjectShowLayerAction(Open(),p.GetObjectLayerChoices(Open()).Single());
        var original=p.GetPackagePartBytes(part);
        Require(p.CanCreateSlideStartAction(S(),layer.Id)&&!p.CanCreateSlideStartAction(S(),"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"),"Layer start authoring availability is wrong");
        var set=p.CreateSlideStartNumberAction(S(),"Score",StoryNumberOperation.Assign,3,layer.Id);
        Require(p.GetSlideStartActions(S(),layer.Id) is [{ Display:"Set Score to 3", TriggerId:var listed }]&&listed==set&&p.GetSlideStartActions(S()).Count==0&&p.GetPreviewSlideStartNumberCandidates().Count==0
            &&p.GetPreviewLayers() is [{ LayerName:"Details", StartActions:[{ VariableName:"Score", TriggerId:var started }] }]&&started==set,
            "The layer start action was not written to the layer, listed there only, or found by the preview's layer");
        Reject(()=>p.CreateSlideStartNumberAction(S(),"Score",StoryNumberOperation.Assign,1,"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa"));
        var session=new StoryPreviewSession(p);
        Require(session.TryObserveObjectActivation(Open(),StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { LayerChanges.Count:1 }
            &&session.NumberValues["Score"]==3,"Showing the layer did not run its start action");
        p.UpdateSlideStartNumberAction(S(),set,"Score",StoryNumberOperation.Add,2,layer.Id);Require(p.GetSlideStartActions(S(),layer.Id) is [{ Display:"Add 2 to Score" }],"Editing the layer start action failed");
        p.DeleteSlideStartAction(S(),set,layer.Id);Require(p.GetSlideStartActions(S(),layer.Id).Count==0,"Deleting the layer start action failed");
        p.Undo();p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(part)),"Undo did not restore the exact slide");
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
});
Check("Slide-start Text copies are written in the native copy form, listed, edited, and run by the opted-in preview on each visit",()=>
{
    var seed=Open(Plan((StoryName,VariableStory("<var g='66666666-6666-4666-8666-666666666661' verG='66666666-6666-4666-8666-666666666662' name='Nickname' dataType='string' val='' type='user' isRandom='false' defaultEmptyIfZero='false'/>")),(One,TriggerSlide(""))));
    AddSlide(seed);var saved=Target();seed.SaveCopy(saved);var p=StoryProject.Open(saved);var original=p.GetPackagePartBytes(One);
    StorySlide S()=>p.Slides.Single(slide=>slide.PartName==One);
    Require(p.CanCreateSlideStartAction(S()),"Slide-start authoring was not available");
    var copy=p.CreateSlideStartTextCopyAction(S(),"nickname","greeting");var xml=Text(p,One);
    Require(xml.Contains("event=\"OnStart\" action=\"adjustVar\"",StringComparison.Ordinal)
        &&xml.Contains("varG=\"66666666-6666-4666-8666-666666666661\" var1G=\"11111111-1111-4111-8111-111111111111\" op=\"ass\" varVal1=\"\" useVar=\"true\" dblVal=\"0\" boolVal=\"False\"",StringComparison.Ordinal)
        &&p.GetSlideStartActions(S()) is [{ Display:"Set Nickname to the value of Greeting", IsEditable:true, TriggerId:var listed }]&&listed==copy
        &&p.GetPreviewSlideStartTextCopyCandidates() is [{ TargetVariableName:"Nickname", SourceVariableName:"Greeting", Event:"OnStart", TriggerId:var candidate }]&&candidate==copy,
        "The slide-start Text copy was not written natively, listed or found by the preview");
    Reject(()=>p.CreateSlideStartTextCopyAction(S(),"Nickname","nickname"));Reject(()=>p.CreateSlideStartTextCopyAction(S(),"Nickname","Score"));
    p.UpdateSlideStartTextCopyAction(S(),copy,"Greeting","Nickname");
    Require(p.GetPreviewSlideStartTextCopyCandidates() is [{ TargetVariableName:"Greeting", SourceVariableName:"Nickname", TriggerId:var edited }]&&edited==copy,"Editing the start Text copy did not swap it in place");
    Reject(()=>p.UpdateSlideStartTextCopyAction(S(),copy,"Greeting","greeting"));p.Undo();
    var two=p.Slides.Single(slide=>slide.PartName==Two);var session=new StoryPreviewSession(p,S());
    Require(session.StoredSlideStartTextCopyCount==1&&session.TextValues["Nickname"]=="","The preview did not capture the start Text copy or ran it at construction");
    session.RunStoredSlideStartActions=true;session.NavigateTo(two);session.NavigateTo(S());
    Require(session.TextValues["Nickname"]=="Hello"&&session.DrainSlideStartResults() is [{ BlockedReason:null, TextChanges:[{ VariableName:"Nickname", PreviousValue:"", Value:"Hello", SourceVariableName:"Greeting" }] }],
        "The opted-in slide start did not copy Greeting into Nickname");
    p.DeleteSlideStartAction(S(),copy);p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One)),"Undo did not restore the exact slide");
});
Check("Authoring a Number Adjust variable click action writes Storyline's native record, which the preview then runs, as one undoable change",()=>
{
    var source=First.Replace("</shapeLst>","<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb371' name='Score button' zOrder='2'><loc l='300' t='100' r='450' b='150'/><trigLst/></roundRect></shapeLst>");
    var p=Open(Plan((StoryName,VariableStory()),(One,source)));var original=p.GetPackagePartBytes(One);
    var button=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");var text=p.Slides.Single().Objects.Single(item=>item.Name=="First");
    Require(p.CanCreateObjectNumberAction(button)&&!p.CanCreateObjectNumberAction(text)&&!p.CanCreateObjectNumberAction(null),"Authoring availability is wrong for a GUID button, a non-GUID text box or no object");
    var add=p.CreateObjectNumberAction(button,"score",StoryNumberOperation.Add,2);
    button=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");
    var set=p.CreateObjectNumberAction(button,"Score",StoryNumberOperation.Assign,7.5);
    Require(p.IsDirty&&p.CanUndo&&Guid.TryParse(add,out _)&&add!=set,"Authoring did not make two undoable changes with fresh ids");
    var xml=Text(p,One);
    Require(xml.Contains("<other open=\"\" email=\"\" js=\"\" varG=\"22222222-2222-4222-8222-222222222221\" op=\"add\" varVal1=\"\" useVar=\"false\" dblVal=\"2\" boolVal=\"False\" time=\"PT0S\" cuePoint=\"0\" />",StringComparison.Ordinal)
        &&xml.Contains("op=\"ass\"",StringComparison.Ordinal)&&xml.Contains("dblVal=\"7.5\"",StringComparison.Ordinal)&&xml.Contains("copiedG=\"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb371\"",StringComparison.Ordinal),
        "The written operand or trigger identity is not Storyline's native spelling");
    Require(p.GetPreviewObjectNumberAddCandidates() is [{ ObjectName:"Score button", Operation:StoryNumberOperation.Add, Literal:2, Order:0 } first, { Operation:StoryNumberOperation.Assign, Literal:7.5, Order:1 }]&&first.TriggerId==add,
        "The authored actions are not the preview's click candidates in order");
    var session=new StoryPreviewSession(p);var owner=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");
    Require(session.TryObserveObjectActivation(owner,StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { Changes:[{ Value:5 }, { Value:7.5 }] },
        "The preview did not run the authored Add then Set");
    Reject(()=>p.CreateObjectNumberAction(owner,"Greeting",StoryNumberOperation.Add,1));
    Reject(()=>p.CreateObjectNumberAction(owner,"Score",StoryNumberOperation.Add,double.NaN));
    Reject(()=>p.CreateObjectNumberAction(owner,"Score",(StoryNumberOperation)99,1));
    Reject(()=>p.CreateObjectNumberAction(owner,"RandomRoll",StoryNumberOperation.Add,1));
    Require(p.GetObjectNumberActions(owner) is [{ Display:"Add 2 to Score", Order:0 } listed, { Display:"Set Score to 7.5", Order:1 }]&&listed.TriggerId==add,"The object click actions were not listed in order with readable names");
    var beforeDelete=p.GetPackagePartBytes(One);p.DeleteObjectNumberAction(owner,add);
    Require(p.GetObjectNumberActions(p.Slides.Single().Objects.Single(item=>item.Name=="Score button")) is [{ Display:"Set Score to 7.5", Order:0 }]&&p.GetPreviewObjectNumberAddCandidates() is [{ Literal:7.5 }],"Deleting the Add did not leave only the Set");
    Reject(()=>p.DeleteObjectNumberAction(p.Slides.Single().Objects.Single(item=>item.Name=="Score button"),add));
    p.Undo();Require(beforeDelete.SequenceEqual(p.GetPackagePartBytes(One)),"Undo did not restore the deleted action exactly");
    var tile=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");var beforeEdit=p.GetPackagePartBytes(One);
    p.UpdateObjectNumberAction(tile,set,"Score",StoryNumberOperation.Subtract,1);
    Require(p.GetObjectNumberActions(tile) is [{ Display:"Add 2 to Score" }, { TriggerId:var edited, Display:"Subtract 1 from Score", Order:1 }]&&edited==set,"Editing the Set in place did not keep its id and position");
    Reject(()=>p.UpdateObjectNumberAction(tile,set,"Score",StoryNumberOperation.Add,double.PositiveInfinity));
    p.Undo();Require(beforeEdit.SequenceEqual(p.GetPackagePartBytes(One)),"Undo did not restore the edited action exactly");
    Require(p.CanCreateObjectBooleanAction(tile)&&p.GetObjectBooleanActionVariables().SequenceEqual(new[]{"Completed"}),"True/False click actions were not available");
    var flag=p.CreateObjectBooleanAction(tile,"completed",true);tile=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");
    Require(Text(p,One).Contains("op=\"ass\" varVal1=\"\" useVar=\"false\" dblVal=\"0\" boolVal=\"True\"",StringComparison.Ordinal)
        &&p.GetObjectNumberActions(tile) is [_, _, { Display:"Set Completed to True", BooleanValue:true, Order:2 } listedFlag]&&listedFlag.TriggerId==flag
        &&p.GetPreviewObjectBooleanCandidates() is [{ VariableName:"Completed", Value:true, TriggerId:var candidate }]&&candidate==flag,"The True/False click action was not written natively, listed or run by the preview");
    Reject(()=>p.UpdateObjectNumberAction(tile,flag,"Score",StoryNumberOperation.Add,1));
    var beforeFlagEdit=p.GetPackagePartBytes(One);p.UpdateObjectBooleanAction(tile,flag,"completed",false);
    Require(p.GetObjectNumberActions(tile) is [_, _, { Display:"Set Completed to False", BooleanValue:false, Order:2, TriggerId:var editedFlag }]&&editedFlag==flag
        &&p.GetPreviewObjectBooleanCandidates() is [{ VariableName:"Completed", Value:false }]&&beforeFlagEdit.Length+1==p.GetPackagePartBytes(One).Length,
        "Editing the True/False action did not change only its value in place");
    Reject(()=>p.UpdateObjectBooleanAction(tile,flag,"Score",true));Reject(()=>p.UpdateObjectBooleanAction(tile,set,"Completed",true));
    p.Undo();Require(beforeFlagEdit.SequenceEqual(p.GetPackagePartBytes(One)),"Undo did not restore the edited True/False action exactly");
    Reject(()=>p.CreateObjectBooleanAction(tile,"Score",true));
    var beforeMove=p.GetPackagePartBytes(One);p.MoveObjectNumberAction(tile,flag,true);tile=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");
    Require(p.GetObjectNumberActions(tile) is [{ Display:"Add 2 to Score" }, { Display:"Set Completed to True", TriggerId:var moved }, { Display:"Set Score to 7.5", TriggerId:var after }]&&moved==flag&&after==set
        &&Text(p,One).IndexOf(flag,StringComparison.Ordinal)<Text(p,One).IndexOf(set,StringComparison.Ordinal)&&beforeMove.Length==p.GetPackagePartBytes(One).Length,
        "Moving the True/False action earlier did not swap only those two triggers");
    Reject(()=>p.MoveObjectNumberAction(tile,add,true));
    p.MoveObjectNumberAction(tile,flag,false);Reject(()=>p.MoveObjectNumberAction(p.Slides.Single().Objects.Single(item=>item.Name=="Score button"),flag,false));
    p.Undo();p.Undo();tile=p.Slides.Single().Objects.Single(item=>item.Name=="Score button");Require(beforeMove.SequenceEqual(p.GetPackagePartBytes(One)),"Undo did not restore the click action order exactly");
    p.DeleteObjectNumberAction(tile,flag);Require(p.GetPreviewObjectBooleanCandidates().Count==0,"Deleting the True/False click action did not remove it");
    p.Undo();p.Undo();Require(beforeEdit.SequenceEqual(p.GetPackagePartBytes(One)),"Undo did not remove the True/False click action exactly");
    p.Undo();p.Undo();
    Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&p.GetPreviewObjectNumberAddCandidates().Count==0,"Undo did not restore the exact slide");
});
Check("Authoring a Text copy click action writes Storyline's native record, which the preview then runs, as one undoable change",()=>
{
    var source=First.Replace("</shapeLst>","<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb372' name='Name button' zOrder='2'><loc l='300' t='100' r='450' b='150'/><trigLst/></roundRect></shapeLst>");
    var p=Open(Plan((StoryName,VariableStory("<var g='66666666-6666-4666-8666-666666666661' verG='66666666-6666-4666-8666-666666666662' name='Nickname' dataType='string' val='' type='user' isRandom='false' defaultEmptyIfZero='false'/>")),(One,source)));
    var original=p.GetPackagePartBytes(One);var button=p.Slides.Single().Objects.Single(item=>item.Name=="Name button");
    Require(p.CanCreateObjectTextCopyAction(button)&&p.GetObjectTextActionVariables().SequenceEqual(new[]{"Greeting","Nickname"}),"Text copy click actions were not available with two Text variables");
    Reject(()=>p.CreateObjectTextCopyAction(button,"Nickname","nickname"));
    Reject(()=>p.CreateObjectTextCopyAction(button,"Nickname","Score"));
    var copy=p.CreateObjectTextCopyAction(button,"nickname","greeting");button=p.Slides.Single().Objects.Single(item=>item.Name=="Name button");
    Require(Text(p,One).Contains("varG=\"66666666-6666-4666-8666-666666666661\" var1G=\"11111111-1111-4111-8111-111111111111\" op=\"ass\" varVal1=\"\" useVar=\"true\" dblVal=\"0\" boolVal=\"False\" time=\"PT0S\" cuePoint=\"0\"",StringComparison.Ordinal)
        &&p.GetObjectNumberActions(button) is [{ Display:"Set Nickname to the value of Greeting", IsNumber:false, TriggerId:var listed }]&&listed==copy
        &&p.GetPreviewObjectTextCopyCandidates() is [{ TargetVariableName:"Nickname", SourceVariableName:"Greeting", TriggerId:var candidate }]&&candidate==copy,
        "The Text copy was not written in the corpus's native form, listed or found by the preview");
    var session=new StoryPreviewSession(p);
    Require(session.TryObserveObjectActivation(button,StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { TextChanges:[{ VariableName:"Nickname", Value:"Hello" }] },
        "The preview did not run the authored Text copy");
    Reject(()=>p.UpdateObjectNumberAction(button,copy,"Score",StoryNumberOperation.Add,1));
    var beforeCopyEdit=p.GetPackagePartBytes(One);p.UpdateObjectTextCopyAction(button,copy,"Greeting","Nickname");
    Require(Text(p,One).Contains("varG=\"11111111-1111-4111-8111-111111111111\" var1G=\"66666666-6666-4666-8666-666666666661\" op=\"ass\"",StringComparison.Ordinal)
        &&p.GetObjectNumberActions(button) is [{ Display:"Set Greeting to the value of Nickname", TriggerId:var editedCopy }]&&editedCopy==copy,"Editing the Text copy did not swap its variables in place");
    Reject(()=>p.UpdateObjectTextCopyAction(button,copy,"Greeting","greeting"));Reject(()=>p.UpdateObjectTextCopyAction(button,copy,"Greeting","Score"));
    p.Undo();Require(beforeCopyEdit.SequenceEqual(p.GetPackagePartBytes(One)),"Undo did not restore the edited Text copy exactly");
    p.DeleteObjectNumberAction(button,copy);Require(p.GetPreviewObjectTextCopyCandidates().Count==0,"Deleting the Text copy did not remove it");
    p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Undo did not restore the exact slide");
});
Check("Authoring a Change state click action writes Storyline's native record for a stored state on the slide, which the preview runs",()=>
{
    const string happy="efef0000-efef-4efe-8efe-efefefef0522";
    var source=First.Replace("</shapeLst>","<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb521' name='Smile' zOrder='2' initState='Normal'><loc l='300' t='100' r='450' b='150'/><trigLst/><stateLst><state g='efef0000-efef-4efe-8efe-efefefef0521' name='Normal'/><state g='"+happy+"' name='Happy'/></stateLst></roundRect>"
        +"<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb522' name='Go' zOrder='3'><loc l='300' t='200' r='450' b='250'/><trigLst/></roundRect></shapeLst>");
    var p=Open(Plan((StoryName,VariableStory()),(One,source)));var original=p.GetPackagePartBytes(One);
    StoryObject Go()=>p.Slides.Single().Objects.Single(item=>item.Name=="Go");
    var choices=p.GetObjectStateChoices(Go());
    Require(p.CanCreateObjectStateChangeAction(Go())&&choices is [{ TargetName:"Smile", StateName:"Normal" }, { TargetName:"Smile", StateName:"Happy", Display:"Change Smile to Happy" } happyChoice]&&happyChoice.StateId==happy,
        "The slide's stored states were not offered: "+string.Join(" | ",choices));
    var change=p.CreateObjectStateChangeAction(Go(),choices[1]);
    // Round 81: setStateG names the target object (Smile), as every corpus Change state action does; round 52 wrote the state element's id.
    Require(Text(p,One).Contains("<shape setStateG=\"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb521\" setStateName=\"Happy\" stateInclude=\"all\" statesNot=\"are\" stateName=\"\"><stateLst /><dropLst /><hoverLst /></shape>",StringComparison.Ordinal)
        &&Text(p,One).Contains("action=\"changeShapeState\" actSubType=\"next\"",StringComparison.Ordinal)
        &&p.GetObjectNumberActions(Go()) is [{ Display:"Change Smile to Happy", IsNumber:false, IsEditable:true, TriggerId:var listed }]&&listed==change
        &&p.GetPreviewObjectClickOwners().Single(owner=>owner.ObjectName=="Go") is { StateChanges:[{ TargetName:"Smile", StateName:"Happy", TriggerId:var owned }] }&&owned==change
        &&p.GetObjectStateChoices(Go()) is [{ StateName:"Normal" }],"The Change state action was not written natively, listed, found by the preview, or the same state stayed available");
    Reject(()=>p.CreateObjectStateChangeAction(Go(),choices[1]));
    var stateEdits=p.GetObjectStateChoices(Go(),change);Require(stateEdits.Count==2,"Editing a Change state did not offer its own state back");
    p.UpdateObjectStateChangeAction(Go(),change,stateEdits[0]);
    Require(p.GetObjectNumberActions(Go()) is [{ Display:"Change Smile to Normal", TriggerId:var editedState }]&&editedState==change&&Text(p,One).Contains("setStateName=\"Normal\"",StringComparison.Ordinal),
        "Editing the Change state did not retarget it in place");
    Reject(()=>p.UpdateObjectStateChangeAction(Go(),change,new StoryObjectStateChoice("x","y","z","w")));
    p.Undo();Require(p.GetObjectNumberActions(Go()) is [{ Display:"Change Smile to Happy" }],"Undo did not restore the Change state");
    var session=new StoryPreviewSession(p);
    Require(session.TryObserveObjectActivation(Go(),StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { StateChanges.Count:>0 }
        &&session.ObjectStates.Single(item=>item.ObjectName=="Smile").State=="Happy","The preview did not change Smile to Happy on the click");
    p.DeleteObjectNumberAction(Go(),change);Require(p.GetObjectStateChoices(Go()).Count==2,"Deleting the Change state action did not free its state");
    p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One)),"Undo did not restore the exact slide");
});
Check("Click actions can be added to an object on a regular layer, including Hide this layer in Storyline's native form, which the preview runs",()=>
{
    var dir=Path.Combine(Path.GetTempPath(),"sc-hidelayer-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        var p=StoryProject.CreateNew(Path.Combine(dir,"course.story"),new());var part=p.Slides[0].PartName;
        var layer=p.CreateLayer(p.Slides[0],new StoryNewLayerOptions{Name="Details"});
        p.CreateObject(p.Slides[0],new(){Type=StoryNewObjectType.Rectangle,Name="Open",Text="Open",X=40,Y=40,Width=200,Height=80});
        p.CreateObject(p.Slides.Single(slide=>slide.PartName==part),new(){Type=StoryNewObjectType.Rectangle,Name="Close",Text="Close",X=40,Y=200,Width=200,Height=80},layer.Id);
        var original=p.GetPackagePartBytes(part);
        StoryObject Find(string name){var slide=p.Slides.Single(item=>item.PartName==part);return slide.Objects.Concat(slide.Layers.SelectMany(item=>item.Objects)).Single(item=>item.Name==name);}
        Require(Find("Close").LayerId.Length>0&&p.CanCreateObjectHideLayerAction(Find("Close"))&&p.GetObjectHideLayerChoices(Find("Open")) is [{ IsOwnLayer:false, LayerName:"Details" }]
            &&p.GetObjectLayerChoices(Find("Close")).Count==0&&p.GetObjectJumpChoices(Find("Close")).Count==0,"A layer object could not take a Hide layer action, a base object was not offered the named layer (round 72), or a layer object was offered its own layer to show");
        p.CreateObjectShowLayerAction(Find("Open"),p.GetObjectLayerChoices(Find("Open")).Single());
        var hide=p.CreateObjectHideLayerAction(Find("Close"));
        Require(Text(p,part).Contains("action=\"hideSubSlide\" actSubType=\"me\"",StringComparison.Ordinal)&&Text(p,part).Contains($"<sldLayer hideG=\"{Find("Close").LayerId}\" />",StringComparison.Ordinal)
            &&p.GetObjectNumberActions(Find("Close")) is [{ Display:"Hide layer Details", HidesLayer:true, IsNumber:false, TriggerId:var listed }]&&listed==hide&&!p.CanCreateObjectHideLayerAction(Find("Close"))
            &&p.GetPreviewObjectClickOwners().Single(owner=>owner.ObjectName=="Close") is { LayerActions:[{ Kind:StoryPreviewLayerActionKind.Hide, TriggerId:var owned }] }&&owned==hide,
            "The Hide layer action was not written natively, listed, found by the preview, or a second one stayed available");
        Reject(()=>p.CreateObjectHideLayerAction(Find("Close")));Reject(()=>p.CreateObjectHideLayerAction(Find("Open")));
        var session=new StoryPreviewSession(p);
        Require(session.TryObserveObjectActivation(Find("Open"),StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { LayerChanges.Count:1 }&&session.VisibleLayers.Count==1,"The base button did not show the layer");
        Require(session.TryObserveObjectActivation(Find("Close"),StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { LayerChanges.Count:1 }&&session.VisibleLayers.Count==0,"The layer button did not hide its layer");
        p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(part)),"Undo did not restore the exact slide");
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
});
Check("Authoring a Show layer click action writes Storyline's native record, which the preview runs after the variable actions, as one undoable change",()=>
{
    var dir=Path.Combine(Path.GetTempPath(),"sc-showlayer-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        var p=StoryProject.CreateNew(Path.Combine(dir,"course.story"),new());var part=p.Slides[0].PartName;
        var layer=p.CreateLayer(p.Slides[0],new StoryNewLayerOptions{Name="Details"});
        p.CreateObject(p.Slides[0],new(){Type=StoryNewObjectType.Rectangle,Name="Open",Text="Open",X=40,Y=40,Width=200,Height=80});
        var original=p.GetPackagePartBytes(part);
        StoryObject Open()=>p.Slides.Single(slide=>slide.PartName==part).Objects.Single(item=>item.Name=="Open");
        var choices=p.GetObjectLayerChoices(Open());
        Require(p.CanCreateObjectShowLayerAction(Open())&&choices is [{ LayerName:"Details", Display:"Show layer Details" } choice]&&choice.LayerId.Equals(layer.Id,StringComparison.OrdinalIgnoreCase),
            "The slide's layer was not offered: "+string.Join(" | ",choices));
        var shown=p.CreateObjectShowLayerAction(Open(),choices[0]);
        Require(Text(p,part).Contains("action=\"showSubSlide\" actSubType=\"next\"",StringComparison.Ordinal)&&Text(p,part).Contains($"<sldLayer showG=\"{choices[0].LayerId}\" />",StringComparison.Ordinal)
            &&p.GetObjectNumberActions(Open()) is [{ Display:"Show layer Details", IsNumber:false, LayerName:"Details", TriggerId:var listed }]&&listed==shown
            &&p.GetPreviewObjectClickOwners().Single(owner=>owner.ObjectName=="Open") is { LayerActions:[{ Kind:StoryPreviewLayerActionKind.Show, LayerName:"Details", TriggerId:var owned }] }&&owned==shown
            &&!p.CanCreateObjectShowLayerAction(Open()),"The Show layer action was not written natively, listed, found by the preview, or the same layer stayed available");
        Reject(()=>p.CreateObjectShowLayerAction(Open(),choices[0]));
        var session=new StoryPreviewSession(p);
        Require(session.TryObserveObjectActivation(Open(),StoryPreviewObjectActivationSource.MousePrimary,true,true)
            &&session.DispatchStoredObjectNumberAdds() is { LayerChanges.Count:1 }&&session.VisibleLayers is [{ LayerName:"Details" }],"The preview did not show the layer on the click");
        p.DeleteObjectNumberAction(Open(),shown);Require(p.CanCreateObjectShowLayerAction(Open())&&p.GetObjectNumberActions(Open()).Count==0,"Deleting the Show layer action did not remove it");
        p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(part)),"Undo did not restore the exact slide");
        p.CreateLayer(p.Slides.Single(slide=>slide.PartName==part),new StoryNewLayerOptions{Name="More"});
        var again=p.CreateObjectShowLayerAction(Open(),p.GetObjectLayerChoices(Open()).Single(item=>item.LayerName=="Details"));
        var layerEdits=p.GetObjectLayerChoices(Open(),again);
        Require(layerEdits.Select(item=>item.LayerName).SequenceEqual(new[]{"Details","More"}),"Editing a Show layer did not offer its own layer back: "+string.Join(" | ",layerEdits));
        p.UpdateObjectShowLayerAction(Open(),again,layerEdits[1]);
        Require(p.GetObjectNumberActions(Open()) is [{ Display:"Show layer More", TriggerId:var editedLayer }]&&editedLayer==again&&Text(p,part).Contains($"<sldLayer showG=\"{layerEdits[1].LayerId}\" />",StringComparison.Ordinal),
            "Editing the Show layer did not retarget it in place");
        Reject(()=>p.UpdateObjectShowLayerAction(Open(),again,new StoryObjectLayerChoice("x","y")));
        p.Undo();p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(part)),"Undo did not remove the second layer and its action");
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
});
Check("Authoring a Jump to slide click action writes Storyline's native trigger shape, which the preview runs after the variable actions, as one undoable change",()=>
{
    const string twoId="acacacac-acac-4cac-8cac-acacacacacac";
    var source=First.Replace("</shapeLst>","<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbb373' name='Go button' zOrder='2'><loc l='300' t='100' r='450' b='150'/><trigLst/></roundRect></shapeLst>");
    var seed=Open(Plan((StoryName,VariableStory()),(One,source)));
    seed.ApplyPackageChanges(Plan((StoryName,Text(seed,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),(RelsName,Text(seed,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),
        Plan((Two,Second.Replace("g='two'",$"g='{twoId}'"))),Array.Empty<string>());
    var saved=Target();seed.SaveCopy(saved);var p=StoryProject.Open(saved);var original=p.GetPackagePartBytes(One);
    StoryObject Go()=>p.Slides.Single(slide=>slide.PartName==One).Objects.Single(item=>item.Name=="Go button");
    var choices=p.GetObjectJumpChoices(Go());
    Require(p.CanCreateObjectJumpAction(Go())&&choices is [{ Kind:StoryPreviewClickJumpKind.Next, DestinationSlidePartName:Two, Display:"Jump to next slide (Two)" }, { Kind:StoryPreviewClickJumpKind.Slide, DestinationSlidePartName:Two, Display:"Jump to slide Two" }],
        "The jump destinations were not Next and the named second slide: "+string.Join(" | ",choices));
    Reject(()=>p.CreateObjectJumpAction(Go(),new StoryObjectJumpChoice(StoryPreviewClickJumpKind.Previous,Two,"Two")));
    p.CreateObjectNumberAction(Go(),"Score",StoryNumberOperation.Add,1);
    var jump=p.CreateObjectJumpAction(Go(),choices[1]);
    Require(Text(p,One).Contains("action=\"jumpToSlide\" actSubType=\"spec\"",StringComparison.Ordinal)&&Text(p,One).Contains($"<slide jumpG=\"{twoId}\" showNav=\"false\" />",StringComparison.Ordinal)
        &&p.GetObjectNumberActions(Go()) is [{ Display:"Add 1 to Score" }, { Display:"Jump to slide Two", IsNumber:false, JumpKind:StoryPreviewClickJumpKind.Slide, TriggerId:var listed }]&&listed==jump
        &&p.GetPreviewObjectClickOwners() is [{ ObjectName:"Go button", ActionCount:1, NotRunActions.Count:0, Jump:{ Kind:StoryPreviewClickJumpKind.Slide, DestinationSlidePartName:Two, TriggerId:var owned } }]&&owned==jump
        &&!p.CanCreateObjectJumpAction(Go()),"The jump was not written natively, listed after the Add, run by the preview as the owner's jump, or a second jump stayed available");
    Reject(()=>p.CreateObjectJumpAction(Go(),choices[0]));
    var jumpEdits=p.GetObjectJumpChoices(Go(),jump);Require(jumpEdits.SequenceEqual(choices),"Editing a jump did not offer every destination");
    p.UpdateObjectJumpAction(Go(),jump,jumpEdits[0]);
    Require(Text(p,One).Contains("action=\"jumpToSlide\" actSubType=\"next\"",StringComparison.Ordinal)&&!Text(p,One).Contains($"jumpG=\"{twoId}\"",StringComparison.Ordinal)
        &&p.GetObjectNumberActions(Go()) is [_, { Display:"Jump to next slide (Two)", TriggerId:var editedJump }]&&editedJump==jump
        &&p.GetPreviewObjectClickOwners() is [{ Jump:{ Kind:StoryPreviewClickJumpKind.Next, DestinationSlidePartName:Two } }],"Editing the jump did not change it to Next in place");
    p.UpdateObjectJumpAction(Go(),jump,jumpEdits[1]);Require(Text(p,One).Contains($"<slide jumpG=\"{twoId}\" showNav=\"false\" />",StringComparison.Ordinal),"Editing the jump back to the named slide did not write jumpG");
    p.Undo();p.Undo();Require(p.GetObjectNumberActions(Go()) is [_, { Display:"Jump to slide Two" }],"Undo did not restore the jump");
    var session=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==One));
    Require(session.TryObserveObjectActivation(Go(),StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&session.DispatchStoredObjectNumberAdds() is { NumberActionsApplied:1, Jump:{ DestinationSlidePartName:Two } }&&session.Snapshot.SlidePartName==Two&&session.NumberValues["Score"]==4,
        "The preview did not add 1 to Score and then jump to slide Two");
    var next=p.GetObjectNumberActions(Go());p.DeleteObjectNumberAction(Go(),jump);
    Require(p.GetObjectNumberActions(Go()).Count==1&&p.CanCreateObjectJumpAction(Go()),"Deleting the jump did not make jumps available again");
    p.Undo();p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Undo did not restore the exact slide");
});











Check("Stored automatic advance consumes only current TimelineEnd within a regular scene",()=>
{
    var autoFirst=First.Replace("data-unknown='retain'","data-unknown='retain' advMode='auto'");var p=Open(Plan((One,autoFirst)));AddSlide(p);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var beforeOne=p.GetPackagePartBytes(One);var beforeTwo=p.GetPackagePartBytes(Two);var session=new StoryPreviewSession(p,p.Slides[0]);
    Require(session.StoredAutomaticAdvanceSlideCount==1,"Stored automatic-advance snapshot lost the exact auto slide");var initial=session.DispatchStoredAutomaticAdvance();Require(initial is { ObservationsDrained:1, ActionsApplied:0, DestinationSlidePartName:null }&&session.Snapshot.SlidePartName==One,"TimelineStart caused automatic navigation");
    session.Play();session.Advance(session.Snapshot.DurationMilliseconds);var moved=session.DispatchStoredAutomaticAdvance();Require(moved is { ObservationsDrained:1, ActionsApplied:1, DestinationSlidePartName:Two }&&session.Snapshot is { SlidePartName:Two, ElapsedMilliseconds:0, IsPlaying:false, CanGoBack:true, PendingEvents:1 },"Automatic mode did not move exactly once to the next same-scene slide");
    session.Play();session.Advance(session.Snapshot.DurationMilliseconds);var boundary=session.DispatchStoredAutomaticAdvance();Require(boundary is { ObservationsDrained:2, ActionsApplied:0, DestinationSlidePartName:null }&&session.Snapshot.SlidePartName==Two&&session.Snapshot.PendingEvents==0,"User-mode or last-slide boundary navigated or retained consumed observations");
    var user=Open();AddSlide(user);var userSession=new StoryPreviewSession(user);userSession.DrainEvents();userSession.Play();userSession.Advance(userSession.Snapshot.DurationMilliseconds);Require(userSession.DispatchStoredAutomaticAdvance() is { ObservationsDrained:1, ActionsApplied:0 }&&userSession.Snapshot.SlidePartName==One,"Stored user advance mode navigated automatically");
    var ambiguous=Open(Plan((One,autoFirst.Replace("<sld","<sld xmlns:x='urn:future' x:advMode='auto'"))));Require(new StoryPreviewSession(ambiguous).StoredAutomaticAdvanceSlideCount==0,"Qualified duplicate advance mode entered the strict automatic snapshot");
    Require(beforeOne.SequenceEqual(p.GetPackagePartBytes(One))&&beforeTwo.SequenceEqual(p.GetPackagePartBytes(Two))&&!p.IsDirty&&!p.CanUndo,"Automatic preview advance changed project bytes or history");
});
Check("Stored automatic advance stops at its scene's end and ignores question-bank and unassigned slides",()=>
{
    const string Three="story/slides/three.xml";
    var autoFirst=First.Replace("data-unknown='retain'","data-unknown='retain' advMode='auto'");
    var autoSecond=Second.Replace("<sld g='two' name='Two'>","<sld g='two' name='Two' advMode='auto'>");
    var third=Second.Replace("<sld g='two' name='Two'>","<sld g='three' name='Three'>").Replace("g='c' name='Third'","g='d' name='Fourth'");
    var rels=Rels.Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/><Relationship Id='r3' Target='slides/three.xml' Type='urn:test:slide'/></Relationships>");
    string Scenes(string scenes,string banks="")=>Story.Replace("<sceneLst><scene g='scene' name='Scene'><sldIdLst><sldId>r1</sldId></sldIdLst></scene></sceneLst>",scenes+banks);
    StoryPreviewSession Ended(StoryProject project,string part){var session=new StoryPreviewSession(project,project.Slides.Single(slide=>slide.PartName==part));session.DrainEvents();session.Play();session.Advance(session.Snapshot.DurationMilliseconds);return session;}
    // Control: in two regular scenes both auto slides count, and the second scene's auto slide advances within its own scene.
    var regular=Open(Plan((StoryName,Scenes("<sceneLst><scene g='scene-a' name='A'><sldIdLst><sldId>r1</sldId></sldIdLst></scene><scene g='scene-b' name='B'><sldIdLst><sldId>r2</sldId><sldId>r3</sldId></sldIdLst></scene></sceneLst>")),(RelsName,rels),(One,autoFirst),(Two,autoSecond),(Three,third)));
    var regularBefore=regular.GetPackagePartBytes(StoryName);
    Require(new StoryPreviewSession(regular).StoredAutomaticAdvanceSlideCount==2,"The two-scene control did not capture both automatic slides");
    var crossing=Ended(regular,One);Require(crossing.DispatchStoredAutomaticAdvance() is { ActionsApplied:0, DestinationSlidePartName:null }&&crossing.Snapshot.SlidePartName==One,"Automatic advance crossed from the last slide of one scene into the next scene");
    var within=Ended(regular,Two);Require(within.DispatchStoredAutomaticAdvance() is { ActionsApplied:1, DestinationSlidePartName:Three }&&within.Snapshot.SlidePartName==Three,"Automatic advance did not move to the next slide of its own scene");
    // Question bank: the same automatic slide, followed by another bank slide, is not captured and never advances.
    var bank=Open(Plan((StoryName,Scenes("<sceneLst><scene g='scene-a' name='A'><sldIdLst><sldId>r1</sldId></sldIdLst></scene></sceneLst>","<bankLst><scene g='bank-a' name='Bank'><sldIdLst><sldId>r2</sldId><sldId>r3</sldId></sldIdLst></scene></bankLst>")),(RelsName,rels),(One,First),(Two,autoSecond),(Three,third)));
    Require(bank.Scenes.Single(scene=>scene.IsQuestionBank).Slides.Count==2&&new StoryPreviewSession(bank).StoredAutomaticAdvanceSlideCount==0,"A question-bank slide entered the automatic-advance snapshot");
    var banked=Ended(bank,Two);Require(banked.DispatchStoredAutomaticAdvance() is { ActionsApplied:0 }&&banked.Snapshot.SlidePartName==Two,"A question-bank slide advanced automatically");
    // Unassigned: the same slides in no scene are not captured and never advance.
    var loose=Open(Plan((StoryName,Story),(RelsName,rels),(One,First),(Two,autoSecond),(Three,third)));
    Require(loose.Scenes.Any(scene=>scene.Id=="unassigned"&&scene.Slides.Count==2)&&new StoryPreviewSession(loose).StoredAutomaticAdvanceSlideCount==0,"An unassigned slide entered the automatic-advance snapshot");
    var unassigned=Ended(loose,Two);Require(unassigned.DispatchStoredAutomaticAdvance() is { ActionsApplied:0 }&&unassigned.Snapshot.SlidePartName==Two,"An unassigned slide advanced automatically");
    Require(regularBefore.SequenceEqual(regular.GetPackagePartBytes(StoryName))&&!regular.CanUndo&&!bank.CanUndo&&!loose.CanUndo,"Automatic-advance boundary checks changed package bytes or history");
});
Check("Relative preview dispatch applies one transient destination and preserves failures",()=>
{
    var p=Open();AddSlide(p);var saved=Target();p.SaveCopy(saved);p=StoryProject.Open(saved);var before=p.GetPackagePartBytes(One);var session=new StoryPreviewSession(p,p.Slides[0]);
    var empty=session.DispatchRelativeActions([new(One,StoryPreviewRelativeAction.Next,"next",0)]);Require(empty is { ObservationsDrained:1, ActionsApplied:0, DestinationSlidePartName:null }&&session.Snapshot.SlidePartName==One,"TimelineStart incorrectly dispatched a relative action");
    session.Play();session.Advance(session.Snapshot.DurationMilliseconds);var dispatched=session.DispatchRelativeActions([new(One,StoryPreviewRelativeAction.Next,"next",0)]);Require(dispatched is { ObservationsDrained:1, ActionsApplied:1, DestinationSlidePartName:Two }&&session.Snapshot is { SlidePartName:Two, ElapsedMilliseconds:0, IsPlaying:false, CanGoBack:true, PendingEvents:1 },"TimelineEnd did not apply exactly one transient relative destination");
    session.DrainEvents();session.GoBack();session.DrainEvents();session.Play();session.Advance(session.Snapshot.DurationMilliseconds);var pending=session.Snapshot.PendingEvents;
    Reject(()=>session.DispatchRelativeActions([new(One,StoryPreviewRelativeAction.Next,"a",0),new(One,StoryPreviewRelativeAction.Next,"b",1)]));Require(session.Snapshot.SlidePartName==One&&session.Snapshot.PendingEvents==pending,"Rejected dispatch consumed observations or changed navigation");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty&&!p.CanUndo,"Transient relative dispatch modified project bytes or history");
});
Check("Structural rebase retains preceding lexical drafts and resolves stale shifted objects",()=>
{
    var p=Open();var a=p.Slides[0].Objects[0];var b=p.Slides[0].Objects[1];var slide=p.Slides[0];
    p.UpdateText(a,"Draft A");var xml=Text(p,One).Replace("<shapeLst>","<shapeLst>"+Insert);
    p.ApplyPackageChanges(Plan((One,xml)),new Dictionary<string,byte[]>(),Array.Empty<string>());
    p.UpdateBounds(b,210,35,100,40);p.UpdateText(a,"Final A");p.RenameSlide(slide,"Renamed");
    Require(p.Slides[0].Objects.Single(o=>o.Id=="b").X==210 && p.Slides[0].Objects.Single(o=>o.Id=="a").Text=="Final A" && p.Slides[0].Objects.Single(o=>o.Id=="inserted").Text=="Inserted","Stale index edited another source object");
    var target=Target();p.SaveCopy(target);var reopened=StoryProject.Open(target);Require(reopened.Slides[0].Name=="Renamed" && reopened.Slides[0].Objects.Count==3,"Rebased save/reopen failed");
    p.Undo();p.Undo();p.Undo();p.Undo();Require(p.Slides[0].Objects.Count==2 && p.Slides[0].Objects[0].Text=="Draft A","Rebase Undo lost prior lexical edits");p.Undo();ExactOriginal(p);
});
Check("Referenced removal rejects atomically and preserves an existing Redo branch",()=>
{
    var p=Open();AddSlide(p);p.UpdateText(p.Slides[1].Objects.Single(),"Redo text");p.Undo();var before=Text(p,StoryName);var count=p.EntryCount;var changes=p.PendingChanges;
    Reject(()=>p.ApplyPackageChanges(new Dictionary<string,byte[]>(),new Dictionary<string,byte[]>(),[Two]));
    Require(p.CanRedo && p.EntryCount==count && p.PendingChanges==changes && Text(p,StoryName)==before && p.Slides.Count==2,"Failed deletion mutated model/history");
    p.Redo();Require(p.Slides[1].Objects.Single().Text=="Redo text","Failure destroyed Redo");
    p.ApplyPackageChanges(Plan((StoryName,Story),(RelsName,Rels)),new Dictionary<string,byte[]>(),[Two]);
    Require(p.Slides.Count==1 && p.EntryCount==count-1,"Valid unlink/remove failed");p.Undo();Require(p.Slides.Count==2 && p.Slides[1].Objects.Single().Text=="Redo text","Deletion Undo lost edited new part");
});
Check("New media uses immutable versions in reads, replacement, Undo and saved copies",()=>
{
    var p=Open();var bytes=new byte[]{1,2,3,4};p.ApplyPackageChanges(new Dictionary<string,byte[]>(),new Dictionary<string,byte[]>{{"story/media/new.bin",bytes}},Array.Empty<string>());bytes[0]=99;
    var detached=p.GetMediaBytes("story/media/new.bin")!;detached[1]=98;
    Require(p.GetMediaBytes("story/media/new.bin")!.SequenceEqual(new byte[]{1,2,3,4}) && p.Media.Single().Size==4,"Caller mutated stored version");
    p.ApplyPackageChanges(new Dictionary<string,byte[]>{{"story/media/new.bin",[5,6]}},new Dictionary<string,byte[]>(),Array.Empty<string>());
    p.Undo();Require(p.GetMediaBytes("story/media/new.bin")!.Length==4,"Media Undo failed");p.Redo();Require(p.Media.Single().Size==2,"Media size cache stale");
    var output=Target();p.SaveCopy(output);Require(StoryProject.Open(output).GetMediaBytes("story/media/new.bin")!.SequenceEqual(new byte[]{5,6}),"Media save/reopen failed");
    p.Undo();p.Undo();Require(p.Media.Count==0 && p.GetMediaBytes("story/media/new.bin")==null,"New media Undo remained visible");ExactOriginal(p);
});
Check("Original media removal and exact restoration retain source ownership",()=>
{
    var p=Open(new Dictionary<string,byte[]>{{"story/media/original.bin",[7,8,9]}});var count=p.EntryCount;
    p.ApplyPackageChanges(new Dictionary<string,byte[]>(),new Dictionary<string,byte[]>(),["story/media/original.bin"]);
    Require(p.GetMediaBytes("story/media/original.bin")==null && p.Media.Count==0 && p.EntryCount==count-1,"Removed media remained cached");
    p.Undo();Require(p.GetMediaBytes("story/media/original.bin")!.SequenceEqual(new byte[]{7,8,9}),"Original media Undo failed");ExactOriginal(p);
});
Check("Root and last readable slide cannot be removed and failures keep applied text",()=>
{
    var p=Open();p.UpdateText(p.Slides[0].Objects[0],"Keep draft");var count=p.EntryCount;
    Reject(()=>p.ApplyPackageChanges(new Dictionary<string,byte[]>(),new Dictionary<string,byte[]>(),[StoryName]));
    Reject(()=>p.ApplyPackageChanges(Plan((StoryName,Story.Replace("<sldId>r1</sldId>","")),(RelsName,Rels.Replace("<Relationship Id='r1' Target='slides/one.xml' Type='urn:test:slide'/>",""))),new Dictionary<string,byte[]>(),[One]));
    Require(p.Slides.Count==1 && p.EntryCount==count && p.Slides[0].Objects[0].Text=="Keep draft","Failed root/last slide removal lost applied edit");p.Undo();Require(!p.CanUndo,"Failed operation left history");ExactOriginal(p);
});
Check("Content types are required for additions and override removal is coordinated",()=>
{
    var p=Open();var addition=new Dictionary<string,byte[]>{{"story/media/new.weird",[1]}};
    Reject(()=>p.ApplyPackageChanges(new Dictionary<string,byte[]>(),addition,Array.Empty<string>()));Require(!p.CanUndo && p.PendingChanges==0,"Missing content type partly applied");
    var typed=ContentTypes.Replace("</Types>","<Override PartName='/story/media/new.weird' ContentType='application/x-test'/></Types>");
    p.ApplyPackageChanges(Plan((Types,typed)),addition,Array.Empty<string>());Require(p.Media.Count==1,"Typed addition failed");
    Reject(()=>p.ApplyPackageChanges(new Dictionary<string,byte[]>(),new Dictionary<string,byte[]>(),["story/media/new.weird"]));
    p.ApplyPackageChanges(Plan((Types,ContentTypes)),new Dictionary<string,byte[]>(),["story/media/new.weird"]);Require(p.PendingChanges==0,"Add/remove did not normalize to original state");ExactOriginal(p);
});
Check("Malformed XML and duplicate object IDs reject without destroying history",()=>
{
    var p=Open();p.UpdateText(p.Slides[0].Objects[0],"Redo");p.Undo();
    Reject(()=>p.ApplyPackageChanges(Plan((One,"<sld>")),new Dictionary<string,byte[]>(),Array.Empty<string>()));
    Reject(()=>p.ApplyPackageChanges(Plan((One,First.Replace("g='b'","g='a'"))),new Dictionary<string,byte[]>(),Array.Empty<string>()));
    Require(p.CanRedo && p.PendingChanges==0 && p.Slides[0].Objects.Count==2,"Invalid source changed state");p.Redo();Require(p.Slides[0].Objects[0].Text=="Redo","Redo lost after invalid source");
});
Check("Mixed lexical and structural actions combine into one transaction and roll back on failure",()=>
{
    var p=Open();p.RunTransaction(()=>{p.UpdateText(p.Slides[0].Objects[0],"Combined A");AddSlide(p);p.UpdateText(p.Slides[1].Objects[0],"Combined C");});
    p.Undo();Require(p.Slides.Count==1 && !p.CanUndo && p.PendingChanges==0,"Combined transaction required multiple Undo actions");p.Redo();Require(p.Slides.Count==2 && p.Slides[1].Objects[0].Text=="Combined C","Combined Redo failed");
    p.Undo();Reject(()=>p.RunTransaction(()=>{AddSlide(p);p.UpdateText(p.Slides[0].Objects[0],"Rollback");throw new InvalidOperationException("Injected after structural changes");}));
    Require(p.CanRedo && p.Slides.Count==1 && p.PendingChanges==0,"Transaction failure left structure/history");p.Redo();Require(p.Slides[1].Objects[0].Text=="Combined C","Rollback destroyed preexisting Redo");
});
Check("Exact full-part no-ops preserve Redo and replacement with original bytes clears edits",()=>
{
    var p=Open();p.UpdateText(p.Slides[0].Objects[0],"Draft");p.Undo();
    p.ApplyPackageChanges(Plan((One,First)),new Dictionary<string,byte[]>(),Array.Empty<string>());
    Require(p.CanRedo && !p.CanUndo && p.PendingChanges==0,"Full-part no-op changed history");p.Redo();
    p.ApplyPackageChanges(Plan((One,First)),new Dictionary<string,byte[]>(),Array.Empty<string>());Require(p.PendingChanges==0 && !p.IsDirty,"Original full bytes did not normalize");
    p.Undo();Require(p.Slides[0].Objects[0].Text=="Draft","Replacement Undo lost draft");
});
Check("Foreign slides and removed objects cannot target current source by matching identity strings",()=>
{
    var p=Open();var other=StoryProject.Open(p.FilePath);Reject(()=>p.RenameSlide(other.Slides[0],"Foreign"));
    var stale=p.Slides[0].Objects[0];p.ApplyPackageChanges(Plan((One,First.Replace(First[First.IndexOf("<textBox")..(First.IndexOf("</textBox>")+10)],""))),new Dictionary<string,byte[]>(),Array.Empty<string>());
    Reject(()=>p.UpdateBounds(stale,1,2,100,40));Reject(()=>p.UpdateText(stale,"Wrong"));
    Require(p.Slides[0].Objects.Single().Id=="b" && p.Slides[0].Objects[0].Text=="Original B","Removed model edited another object");p.Undo();p.UpdateText(stale,"Restored owner");Require(p.Slides[0].Objects[0].Text=="Restored owner","Owned stale model failed after restoration");
});
Check("UTF-16 BOM and unknown XML stay exact through structural rebase and lexical edits",()=>
{
    var original=First.Replace("encoding='utf-8'","encoding='utf-16'");var enc=new UnicodeEncoding(false,true,true);var bytes=enc.GetPreamble().Concat(enc.GetBytes(original)).ToArray();var p=Open(new Dictionary<string,byte[]>{{One,bytes}});
    var changed=original.Replace("<shapeLst>","<shapeLst>"+Insert);var replacement=enc.GetPreamble().Concat(enc.GetBytes(changed)).ToArray();
    p.ApplyPackageChanges(new Dictionary<string,byte[]>{{One,replacement}},new Dictionary<string,byte[]>(),Array.Empty<string>());p.UpdateText(p.Slides[0].Objects.Single(o=>o.Id=="a"),"UTF-16 draft");
    var result=p.GetPackagePartBytes(One);Require(result.AsSpan().StartsWith(new byte[]{255,254}) && enc.GetString(result,2,result.Length-2).Contains("<opaque attr = 'exact'><!--keep--><![CDATA[unknown <payload>]]></opaque>"),"Encoding or unknown XML changed");
    var output=Target();p.SaveCopy(output);Require(StoryProject.Open(output).Slides[0].Objects.Single(o=>o.Id=="a").Text=="UTF-16 draft","UTF-16 reopen failed");p.Undo();p.Undo();ExactOriginal(p);
});
Check("Relationship mode, traversal, duplicate IDs and scene references reject coherently",()=>
{
    var p=Open();var invalid=new[]{Rels.Replace("slides/one.xml","../../escape.xml"),Rels.Replace("slides/one.xml","https://example.invalid/private"),Rels.Replace("</Relationships>","<Relationship Id='r1' Target='slides/one.xml' Type='urn:test:slide'/></Relationships>"),Rels.Replace("Id='r1'","Id='missing'")};
    foreach(var rels in invalid) {Reject(()=>p.ApplyPackageChanges(Plan((RelsName,rels)),new Dictionary<string,byte[]>(),Array.Empty<string>()));Require(!p.CanUndo && p.PendingChanges==0,"Rejected relationship left history");}
    var external=Rels.Replace("</Relationships>","<Relationship Id='outside' Target='https://example.invalid/never-fetch' Type='urn:test:external' TargetMode='External'/></Relationships>");
    p.ApplyPackageChanges(Plan((RelsName,external)),new Dictionary<string,byte[]>(),Array.Empty<string>());Require(p.Slides.Count==1,"External link preservation failed");p.Undo();ExactOriginal(p);
});
Check("Root dimensions, variables, layout rendering and summary caches refresh across history",()=>
{
    const string layoutName="story/slideLayouts/layout.xml";var layout="<sldLayout g='layout'><bg><solidFill><clr><srgbClr val='112233'/></clr></solidFill></bg><shapeLst/></sldLayout>";
    var p=Open(Plan((layoutName,layout),(One,First.Replace("name='One'","name='One' layoutG='layout'")),("docProps/summary.xml","<summary><slide g='one' name='One' thumbnail='AQID'/></summary>")));
    var initial=p.Slides[0].BackgroundColor;Require(p.GetSlideThumbnail(p.Slides[0])!.SequenceEqual(new byte[]{1,2,3}),"Initial summary fixture failed");
    p.ApplyPackageChanges(Plan((StoryName,Story.Replace("w='720'","w='900'").Replace("</story>","<varLst><var name='Score' dataType='number' val='3' type='user'/></varLst></story>")),(layoutName,layout.Replace("112233","445566")),("docProps/summary.xml","<summary><slide g='one' name='One' thumbnail='BAUG'/></summary>")),new Dictionary<string,byte[]>(),Array.Empty<string>());
    Require(p.CanvasWidth==900 && p.Variables.Single().Name=="Score" && p.GetSlideThumbnail(p.Slides[0])!.SequenceEqual(new byte[]{4,5,6}) && p.Slides[0].BackgroundColor!=initial,"Structural rendering/metadata caches stale");
    p.Undo();Require(p.CanvasWidth==720 && p.Variables.Count==0 && p.Slides[0].BackgroundColor==initial && p.GetSlideThumbnail(p.Slides[0])![0]==1,"Metadata Undo caches stale");ExactOriginal(p);
});
Check("Closed project variable factory creates mapped Text, Number and True-False records",()=>
{
    var empty=Story.Replace("</story>","<varLst/></story>");var p=Open(Plan((StoryName,empty)));var original=p.GetPackagePartBytes(StoryName);var count=p.EntryCount;Require(p.CanCreateVariable(),"Closed empty variable list was not eligible");var text=p.CreateVariable(new(){Name="Greeting",Type=StoryVariableType.Text,DefaultValue="Hello & ready"});var number=p.CreateVariable(new(){Name="Score",Type=StoryVariableType.Number,DefaultValue=" -12.50 "});var boolean=p.CreateVariable(new(){Name="Completed",Type=StoryVariableType.TrueFalse,DefaultValue=" TRUE "});Require(text.Name=="Greeting"&&text.DataType=="text"&&text.Value=="Hello & ready"&&number.DataType=="num"&&number.Value=="-12.5"&&boolean.DataType=="bool"&&boolean.Value=="true"&&p.EntryCount==count,"Created variable models, normalization or package ownership were wrong");var xml=XDocument.Parse(Text(p,StoryName));var nodes=xml.Root!.Elements().Single(e=>e.Name.LocalName=="varLst").Elements().ToArray();var identities=nodes.SelectMany(node=>new[]{(string?)node.Attribute("g"),(string?)node.Attribute("verG")}).ToArray();Require(nodes.Length==3&&nodes.Select(node=>(string?)node.Attribute("name")).SequenceEqual(new[]{"Greeting","Score","Completed"})&&nodes.Select(node=>(string?)node.Attribute("dataType")).SequenceEqual(new[]{"text","num","bool"})&&nodes.All(node=>(string?)node.Attribute("type")=="user"&&(string?)node.Attribute("isRandom")=="false"&&(string?)node.Attribute("defaultEmptyIfZero")=="false"&&(string?)node.Attribute("propPath")==""&&(string?)node.Attribute("randomMin")=="0"&&(string?)node.Attribute("randomMax")=="0"&&node.Attributes().Count()==11&&!node.HasElements)&&identities.All(identity=>Guid.TryParseExact(identity,"D",out var id)&&id!=Guid.Empty)&&identities.Distinct(StringComparer.OrdinalIgnoreCase).Count()==6,"Variable source records or identities were incomplete/ambiguous");var saved=Target();p.SaveCopy(saved);Require(StoryProject.Open(saved).Variables.Select(variable=>variable.Name).SequenceEqual(new[]{"Greeting","Score","Completed"}),"Created variables did not save/reopen");p.Undo();p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(StoryName))&&!p.CanUndo,"Variable creation history did not restore exact empty-list source");
    foreach(var options in new[]{new StoryNewVariableOptions{Name="2Bad",Type=StoryVariableType.Text},new StoryNewVariableOptions{Name="Bad_Name",Type=StoryVariableType.Text},new StoryNewVariableOptions{Name="BadNumber",Type=StoryVariableType.Number,DefaultValue="NaN"},new StoryNewVariableOptions{Name="BadBool",Type=StoryVariableType.TrueFalse,DefaultValue="maybe"},new StoryNewVariableOptions{Name="LongText",Type=StoryVariableType.Text,DefaultValue=new string('x',4097)}})Reject(()=>p.CreateVariable(options));Require(original.SequenceEqual(p.GetPackagePartBytes(StoryName))&&!p.CanUndo,"Invalid variable creation changed source/history");
    p.CreateVariable(new(){Name="Greeting",Type=StoryVariableType.Text});var once=p.GetPackagePartBytes(StoryName);Reject(()=>p.CreateVariable(new(){Name="greeting",Type=StoryVariableType.Number,DefaultValue="0"}));Require(once.SequenceEqual(p.GetPackagePartBytes(StoryName)),"Case-insensitive variable-name collision changed source");p.Undo();
    var full=string.Concat(Enumerable.Range(0,256).Select(i=>$"<var g='{Guid.NewGuid()}' verG='{Guid.NewGuid()}' name='V{i}' dataType='string' val='' type='user' isRandom='false' defaultEmptyIfZero='false'/>"));var bounded=Open(Plan((StoryName,Story.Replace("</story>",$"<varLst>{full}</varLst></story>"))));var before=bounded.GetPackagePartBytes(StoryName);Require(!bounded.CanCreateVariable(),"Variable factory exceeded its 256-record limit");Reject(()=>bounded.CreateVariable(new(){Name="Overflow"}));Require(before.SequenceEqual(bounded.GetPackagePartBytes(StoryName))&&!bounded.CanUndo,"Variable-limit rejection changed source/history");
    foreach(var bad in new[]{Story.Replace("</story>","<varLst future='x'/></story>"),Story.Replace("</story>","<varLst><future/></varLst></story>"),VariableStory().Replace("verG='22222222-2222-4222-8222-222222222222'","verG='11111111-1111-4111-8111-111111111111'")}){var guarded=Open(Plan((StoryName,bad)));before=guarded.GetPackagePartBytes(StoryName);Require(!guarded.CanCreateVariable(),"Ambiguous variable list remained creatable");Reject(()=>guarded.CreateVariable(new(){Name="Rejected"}));Require(before.SequenceEqual(guarded.GetPackagePartBytes(StoryName))&&!guarded.CanUndo,"Ambiguous variable creation changed source/history");}
});
Check("One unreferenced mapped user variable deletes as a complete exact record",()=>
{
    var story=VariableStory();var p=Open(Plan((StoryName,story)));var original=p.GetPackagePartBytes(StoryName);Require(p.CanDeleteUnusedVariable("Greeting")&&p.CanDeleteUnusedVariable("Score")&&!p.CanDeleteUnusedVariable("Player.Zoom")&&!p.CanDeleteUnusedVariable("RandomRoll"),"Unused-variable Delete capability exposed the wrong records");var record="<var g='11111111-1111-4111-8111-111111111111' verG='11111111-1111-4111-8111-111111111112' name='Greeting' dataType='string' val='Hello' type='user' isRandom='false' defaultEmptyIfZero='false'/>";p.DeleteUnusedVariable("Greeting");var expected=story.Replace(record,"");Require(Text(p,StoryName)==expected&&p.Variables.All(variable=>variable.Name!="Greeting")&&p.Variables.Any(variable=>variable.Name=="Score"),"Variable deletion changed a sibling or left a stale model");var saved=Target();p.SaveCopy(saved);Require(StoryProject.Open(saved).Variables.All(variable=>variable.Name!="Greeting"),"Variable deletion did not save/reopen");p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(StoryName))&&!p.CanUndo&&p.CanRedo,"Variable deletion was not one exact Undo");p.Redo();Require(Text(p,StoryName)==expected,"Variable deletion Redo failed");
    foreach(var (label,part) in new[]{("name","<sld g='one' name='One' variableName='Greeting'><shapeLst/></sld>"),("identity","<sld g='one' name='One' variableG='11111111-1111-4111-8111-111111111111'><shapeLst/></sld>"),("version","<sld g='one' name='One' variableVersion='11111111-1111-4111-8111-111111111112'><shapeLst/></sld>"),("text","<sld g='one' name='One'><shapeLst/><opaque>Greeting</opaque></sld>")}){var guarded=Open(Plan((StoryName,story),(One,part)));var before=guarded.GetPackagePartBytes(StoryName);Require(!guarded.CanDeleteUnusedVariable("Greeting"),"Referenced variable remained deletable: "+label);Reject(()=>guarded.DeleteUnusedVariable("Greeting"));Require(before.SequenceEqual(guarded.GetPackagePartBytes(StoryName))&&!guarded.CanUndo,"Referenced variable deletion changed source/history: "+label);}
});
Check("Mapped user variable defaults edit one exact stored value and survive save, Undo and Redo",()=>
{
    var p=Open(Plan((StoryName,VariableStory())));var original=p.GetPackagePartBytes(StoryName);Require(p.CanEditVariableDefault("Greeting") && p.CanEditVariableDefault("Score") && p.CanEditVariableDefault("Completed") && !p.CanEditVariableDefault("Player.Zoom") && !p.CanEditVariableDefault("RandomRoll"),"Variable-default capability exposed the wrong source types");
    p.UpdateVariableDefault("Greeting","Updated & ready");Require(p.Variables.Single(v=>v.Name=="Greeting").Value=="Updated & ready" && p.Variables.Single(v=>v.Name=="Score").Value=="3" && Text(p,StoryName)==Encoding.UTF8.GetString(original).Replace("val='Hello'","val='Updated &amp; ready'"),"Text default changed another field or rewrote surrounding XML");var saved=Target();p.SaveCopy(saved);Require(StoryProject.Open(saved).Variables.Single(v=>v.Name=="Greeting").Value=="Updated & ready","Text default did not save/reopen");p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(StoryName)) && !p.CanUndo,"Text default was not one exact Undo");p.UpdateVariableDefault("Greeting","Hello");Require(p.CanRedo && !p.CanUndo,"Variable-default no-op consumed Redo");p.Redo();Require(p.Variables.Single(v=>v.Name=="Greeting").Value=="Updated & ready","Text default Redo failed");
    p=Open(Plan((StoryName,VariableStory())));p.UpdateVariableDefault("Score","-12.5");Require(p.Variables.Single(v=>v.Name=="Score").Value=="-12.5" && p.Variables.Single(v=>v.Name=="Score").DataType=="number","Number default or immutable type changed");p.Undo();p.UpdateVariableDefault("Completed"," TRUE ");Require(p.Variables.Single(v=>v.Name=="Completed").Value=="true" && p.Variables.Single(v=>v.Name=="Completed").DataType=="bool","True/False default or immutable type changed");p.Undo();ExactOriginal(p);
});
Check("Built-in, random, malformed and invalid variable defaults reject before history changes",()=>
{
    var p=Open(Plan((StoryName,VariableStory("<var g='66666666-6666-4666-8666-666666666661' verG='66666666-6666-4666-8666-666666666662' name='Opaque' dataType='future' val='x' type='user' isRandom='false' defaultEmptyIfZero='false'/>") )));var original=p.GetPackagePartBytes(StoryName);
    foreach(var action in new Action[]{()=>p.UpdateVariableDefault("Player.Zoom","true"),()=>p.UpdateVariableDefault("RandomRoll","4"),()=>p.UpdateVariableDefault("Opaque","next"),()=>p.UpdateVariableDefault("Missing","x"),()=>p.UpdateVariableDefault("Completed","maybe"),()=>p.UpdateVariableDefault("Score","NaN"),()=>p.UpdateVariableDefault("Score","1,2"),()=>p.UpdateVariableDefault("Greeting",new string('x',4097))})Reject(action);
    Require(original.SequenceEqual(p.GetPackagePartBytes(StoryName)) && !p.CanUndo,"Rejected variable default changed source/history");
    foreach(var story in new[]{VariableStory().Replace("verG='11111111-1111-4111-8111-111111111112'","verG='11111111-1111-4111-8111-111111111111'"),VariableStory().Replace("name='Score'","name='Greeting'"),VariableStory().Replace("name='Score' dataType='number' val='3' type='user' isRandom='false' defaultEmptyIfZero='false'","name='Score' dataType='number' val='3' type='user' isRandom='false' defaultEmptyIfZero='true'")})
    {var guarded=Open(Plan((StoryName,story)));var bytes=guarded.GetPackagePartBytes(StoryName);Require(!guarded.CanEditVariableDefault("Greeting") || story.Contains("defaultEmptyIfZero='true'") && !guarded.CanEditVariableDefault("Score"),"Ambiguous variable ownership remained editable");Reject(()=>guarded.UpdateVariableDefault(story.Contains("defaultEmptyIfZero='true'")?"Score":"Greeting","next"));Require(bytes.SequenceEqual(guarded.GetPackagePartBytes(StoryName)) && !guarded.CanUndo,"Guarded variable source changed");}
});
Check("One unused mapped user variable renames lexically with exact Undo, save and Redo",()=>
{
    var p=Open(Plan((StoryName,VariableStory())));var original=p.GetPackagePartBytes(StoryName);Require(p.CanRenameUnusedVariable("Greeting") && p.CanRenameUnusedVariable("Score") && !p.CanRenameUnusedVariable("Player.Zoom") && !p.CanRenameUnusedVariable("RandomRoll"),"Unused-variable capability exposed the wrong source types");
    p.RenameUnusedVariable("Greeting"," Greeting2 ");Require(p.Variables.Single(v=>v.Name=="Greeting2").Value=="Hello" && p.Variables.Single(v=>v.Name=="Greeting2").DataType=="string" && Text(p,StoryName)==Encoding.UTF8.GetString(original).Replace("name='Greeting'","name='Greeting2'"),"Rename changed the default/type or rewrote surrounding source");
    var saved=Target();p.SaveCopy(saved);Require(StoryProject.Open(saved).Variables.Any(v=>v.Name=="Greeting2"),"Unused-variable rename did not save/reopen");p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(StoryName)) && !p.CanUndo,"Unused-variable rename was not one exact Undo");p.RenameUnusedVariable("Greeting","Greeting");Require(p.CanRedo && !p.CanUndo,"Unused-variable rename no-op consumed Redo");p.Redo();Require(p.Variables.Any(v=>v.Name=="Greeting2"),"Unused-variable rename Redo failed");
});
Check("Referenced, colliding and invalid variable rename attempts reject before mutation",()=>
{
    foreach(var (story,part) in new[]{
        (VariableStory(),"<sld g='one' name='One' variableName='Greeting'><shapeLst/></sld>"),
        (VariableStory(),"<sld g='one' name='One' variableG='11111111-1111-4111-8111-111111111111'><shapeLst/></sld>"),
        (VariableStory(),"<sld g='one' name='One' future='Greeting2'><shapeLst/></sld>")})
    {
        var p=Open(Plan((StoryName,story),(One,part)));var original=p.GetPackagePartBytes(StoryName);Require(!p.CanRenameUnusedVariable("Greeting"),"Referenced variable remained eligible");Reject(()=>p.RenameUnusedVariable("Greeting","Greeting2"));Require(original.SequenceEqual(p.GetPackagePartBytes(StoryName)) && !p.CanUndo,"Referenced rename changed source/history");
    }
    var guarded=Open(Plan((StoryName,VariableStory())));var before=guarded.GetPackagePartBytes(StoryName);
    foreach(var value in new[]{"Score","2Greeting","Greeting name","Greeting_2",new string('x',65)})Reject(()=>guarded.RenameUnusedVariable("Greeting",value));
    Require(before.SequenceEqual(guarded.GetPackagePartBytes(StoryName)) && !guarded.CanUndo,"Invalid or colliding rename changed source/history");
});
Check("Direct unconditional user navigation triggers reorder as complete exact blocks",()=>
{
    const string firstId="77777777-7777-4777-8777-777777777771",secondId="88888888-8888-4888-8888-888888888881";var first=NavTrigger(firstId,"First route","next");var second=NavTrigger(secondId,"Second route","prev");var source=TriggerSlide(first+second);var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();var choices=p.GetReorderableSlideTriggers(slide);Require(choices.Select(choice=>choice.Id).SequenceEqual(new[]{firstId,secondId})&&!p.CanReorderSlideTrigger(slide,firstId,StoryTriggerOrder.Earlier)&&p.CanReorderSlideTrigger(slide,secondId,StoryTriggerOrder.Earlier),"Trigger-order capability or source order was wrong");
    p.ReorderSlideTrigger(slide,secondId,StoryTriggerOrder.Earlier);var expected=source.Replace(first+second,second+first);Require(Text(p,One)==expected&&p.Slides.Single().Triggers.Take(2).Select(trigger=>trigger.Name).SequenceEqual(new[]{"Second route","First route"}),"Trigger blocks did not move intact in source/model order");var saved=Target();p.SaveCopy(saved);Require(StoryProject.Open(saved).Slides.Single().Triggers.Take(2).Select(trigger=>trigger.Name).SequenceEqual(new[]{"Second route","First route"}),"Trigger order did not save/reopen");
    p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Trigger order was not one exact Undo");p.ReorderSlideTrigger(p.Slides.Single(),firstId,StoryTriggerOrder.Earlier);Require(p.CanRedo&&!p.CanUndo,"Boundary trigger-order no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Trigger-order Redo failed");
    Require(!p.CanReorderSlideTrigger(p.Slides.Single(),firstId,(StoryTriggerOrder)99),"Unknown trigger-order direction remained eligible");Reject(()=>p.ReorderSlideTrigger(p.Slides.Single(),firstId,(StoryTriggerOrder)99));Require(Text(p,One)==expected,"Unknown trigger-order direction changed source");
});
Check("Direct unconditional navigation trigger enabled state patches one explicit Boolean",()=>
{
    const string firstId="77777777-7777-4777-8777-777777777771",secondId="88888888-8888-4888-8888-888888888881";var first=NavTrigger(firstId,"First route","next");var second=NavTrigger(secondId,"Second route","prev").Replace("enabled='true'","enabled='false'");var source=TriggerSlide(first+second);var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();var choices=p.GetReorderableSlideTriggers(slide);Require(choices.Single(item=>item.Id==firstId).IsEnabled&&!choices.Single(item=>item.Id==secondId).IsEnabled&&p.CanSetSlideTriggerEnabled(slide,firstId,false)&&p.CanSetSlideTriggerEnabled(slide,secondId,true),"Explicit trigger enabled values or capabilities were wrong");
    p.SetSlideTriggerEnabled(slide,firstId,false);var expected=source.Replace("enabled='true'","enabled='false'");Require(Text(p,One)==expected&&p.GetReorderableSlideTriggers(p.Slides.Single()).All(item=>!item.IsEnabled),"Enabled edit rewrote another trigger field or left a stale model");var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.GetReorderableSlideTriggers(reopened.Slides.Single()).Count==2&&reopened.GetReorderableSlideTriggers(reopened.Slides.Single()).All(item=>!item.IsEnabled),"Disabled trigger did not save/reopen");
    p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Trigger enabled edit was not one exact Undo");p.SetSlideTriggerEnabled(p.Slides.Single(),firstId,true);Require(p.CanRedo&&!p.CanUndo,"Trigger enabled no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Trigger enabled Redo failed");
});
Check("Distinct unreferenced trigger display name patches one existing attribute",()=>
{
    const string firstId="77777777-7777-4777-8777-777777777771",secondId="88888888-8888-4888-8888-888888888881";var first=NavTrigger(firstId,"First route","next");var second=NavTrigger(secondId,"Second route","prev");var source=TriggerSlide(first+second);var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();Require(p.CanRenameSlideTrigger(slide,firstId),"Distinct unreferenced trigger name was not editable");p.RenameSlideTrigger(slide,firstId,"Primary & route");var expected=source.Replace("name='First route'","name='Primary &amp; route'");Require(Text(p,One)==expected&&p.GetReorderableSlideTriggers(p.Slides.Single()).First().Display=="Primary & route","Trigger rename changed another field or left a stale model");var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.GetReorderableSlideTriggers(reopened.Slides.Single()).First().Display=="Primary & route","Trigger rename did not save/reopen");p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Trigger rename was not one exact Undo");p.RenameSlideTrigger(p.Slides.Single(),firstId,"First route");Require(p.CanRedo&&!p.CanUndo,"Trigger rename no-op consumed Redo");p.Redo();Require(Text(p,One)==expected,"Trigger rename Redo failed");p.Undo();
    foreach(var name in new[]{"","Second route",new string('x',256),"Bad\nname"})Reject(()=>p.RenameSlideTrigger(p.Slides.Single(),firstId,name));Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Invalid or duplicate trigger rename changed source/history");
    var referenced=Open(Plan((One,source.Replace("<opaque","<reference label='First route'/><opaque"))));var before=referenced.GetPackagePartBytes(One);Require(!referenced.CanRenameSlideTrigger(referenced.Slides.Single(),firstId),"Referenced trigger name remained editable");Reject(()=>referenced.RenameSlideTrigger(referenced.Slides.Single(),firstId,"Primary route"));Require(before.SequenceEqual(referenced.GetPackagePartBytes(One))&&!referenced.CanUndo,"Referenced trigger rename changed source/history");
    var unnamed=Open(Plan((One,TriggerSlide(first.Replace(" name='First route'","")+second))));before=unnamed.GetPackagePartBytes(One);Require(!unnamed.CanRenameSlideTrigger(unnamed.Slides.Single(),firstId),"Missing name attribute remained editable");Reject(()=>unnamed.RenameSlideTrigger(unnamed.Slides.Single(),firstId,"Named"));Require(before.SequenceEqual(unnamed.GetPackagePartBytes(One))&&!unnamed.CanUndo,"Missing-name rejection changed source/history");
});
Check("Relative timeline-end navigation trigger factory owns a bounded exact block",()=>
{
    var source=TriggerSlide("");var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var count=p.EntryCount;var slide=p.Slides.Single();Require(p.CanCreateRelativeSlideTrigger(slide),"Closed empty trigger list was not eligible");
    var next=p.CreateRelativeSlideTrigger(slide,StoryRelativeTriggerTarget.Next);var xml=XDocument.Parse(Text(p,One),LoadOptions.PreserveWhitespace);var list=xml.Root!.Elements().Single(e=>e.Name.LocalName=="trigLst");var first=list.Elements().Single();var data=first.Elements().Single(e=>e.Name.LocalName=="data");Require(Guid.TryParseExact(next.Id,"D",out var id)&&id!=Guid.Empty&&(string?)first.Attribute("g")==next.Id&&(string?)first.Attribute("name")=="Next slide when timeline ends"&&(string?)first.Attribute("type")=="user"&&(string?)data.Attribute("action")=="jumpToSlide"&&(string?)data.Attribute("actSubType")=="next"&&(string?)data.Attribute("event")=="OnEnd"&&(string?)data.Attribute("enabled")=="true"&&Guid.TryParseExact((string?)first.Attribute("verG"),"D",out var ver)&&ver!=Guid.Empty&&ver!=id&&(string?)first.Attribute("edit")=="all"&&(string?)first.Attribute("group")=="none"&&data.Elements().Select(e=>e.Name.LocalName).SequenceEqual(new[]{"keyPress","slide","scene","shape","clickLst","sldLayer","video","audio","other","interaction","frame"})&&data.Elements().Single(e=>e.Name.LocalName=="slide").Attributes().Select(a=>a.Name.LocalName+"="+a.Value).SequenceEqual(new[]{"showNav=false"})&&!data.Elements().Single(e=>e.Name.LocalName=="scene").HasAttributes&&first.Elements().Single(e=>e.Name.LocalName=="condLst").IsEmpty&&p.EntryCount==count,"Next factory block, identity or package ownership was wrong");
    var previous=p.CreateRelativeSlideTrigger(p.Slides.Single(),StoryRelativeTriggerTarget.Previous);var items=p.GetReorderableSlideTriggers(p.Slides.Single());Require(items.Select(item=>item.Id).SequenceEqual(new[]{next.Id,previous.Id})&&items.Select(item=>item.Display).SequenceEqual(new[]{"Next slide when timeline ends","Previous slide when timeline ends"})&&items.All(item=>item.Event=="OnEnd"&&item.IsEnabled),"Second relative action did not append in exact execution order");
    var duplicate=p.CreateRelativeSlideTrigger(p.Slides.Single(),StoryRelativeTriggerTarget.Next);Require(duplicate.Display=="Next slide when timeline ends 2"&&new[]{next.Id,previous.Id,duplicate.Id}.Distinct(StringComparer.OrdinalIgnoreCase).Count()==3,"Trigger name or identity collision was not resolved");var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.GetReorderableSlideTriggers(reopened.Slides.Single()).Count==3,"Created triggers did not save/reopen");
    p.Undo();Require(p.GetReorderableSlideTriggers(p.Slides.Single()).Count==2,"Factory Undo did not remove exactly one appended block");p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Factory history did not restore exact empty-list source");Reject(()=>p.CreateRelativeSlideTrigger(p.Slides.Single(),(StoryRelativeTriggerTarget)99));Require(original.SequenceEqual(p.GetPackagePartBytes(One)),"Unknown relative target changed source");
    var full=string.Concat(Enumerable.Range(0,64).Select(i=>NavTrigger(Guid.NewGuid().ToString(),"Route "+i,(i&1)==0?"next":"prev")));var bounded=Open(Plan((One,TriggerSlide(full))));var before=bounded.GetPackagePartBytes(One);Require(!bounded.CanCreateRelativeSlideTrigger(bounded.Slides.Single()),"Factory exceeded its direct-action limit");Reject(()=>bounded.CreateRelativeSlideTrigger(bounded.Slides.Single(),StoryRelativeTriggerTarget.Next));Require(before.SequenceEqual(bounded.GetPackagePartBytes(One))&&!bounded.CanUndo,"Payload-limit rejection changed source/history");
});
Check("Specific timeline-end slide trigger targets one owned project slide",()=>
{
    const string targetId="99999999-9999-4999-8999-999999999991";var story=Story.Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>");var rels=Rels.Replace("Type='urn:test:slide'","Type='slide'").Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='slide'/></Relationships>");var source=TriggerSlide("");var p=Open(Plan((StoryName,story),(RelsName,rels),(One,source),(Two,Second.Replace("g='two'",$"g='{targetId}'").Replace("name='Two'","name='Destination slide'"))));var slide=p.Slides.Single(item=>item.PartName==One);var destination=p.Slides.Single(item=>item.Id==targetId);var original=p.GetPackagePartBytes(One);var targets=p.GetSpecificSlideTriggerTargets(slide);Require(targets.Count==1&&targets.Single().Id==targetId&&p.CanCreateSpecificSlideTrigger(slide,destination),"Specific factory exposed the wrong destination ownership");
    var created=p.CreateSpecificSlideTrigger(slide,destination);var xml=XDocument.Parse(Text(p,One));var trigger=xml.Descendants().Single(e=>e.Name.LocalName=="trig");var data=trigger.Elements().Single(e=>e.Name.LocalName=="data");Require(created.Display=="Jump to Destination slide when timeline ends"&&(string?)data.Attribute("action")=="jumpToSlide"&&(string?)data.Attribute("actSubType")=="spec"&&(string?)data.Attribute("event")=="OnEnd"&&(string?)data.Attribute("enabled")=="true"&&(string?)data.Elements().Single(e=>e.Name.LocalName=="slide").Attribute("jumpG")==targetId&&!data.Elements().Single(e=>e.Name.LocalName=="scene").HasAttributes&&p.NavigationLinks.Single(link=>link.TriggerId==created.Id).TargetSlideId==targetId,"Specific factory emitted or resolved the wrong target");var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.NavigationLinks.Single(link=>link.TriggerId==created.Id).TargetSlideId==targetId,"Specific target did not save/reopen");var duplicate=p.CreateSpecificSlideTrigger(p.Slides.Single(item=>item.PartName==One),p.Slides.Single(item=>item.Id==targetId));Require(duplicate.Display=="Jump to Destination slide when timeline ends 2"&&duplicate.Id!=created.Id,"Specific factory did not resolve a name/identity collision");p.Undo();Require(p.GetReorderableSlideTriggers(p.Slides.Single(item=>item.PartName==One)).Single().Id==created.Id,"Specific duplicate Undo removed the wrong action");p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Specific factory Undo did not restore exact source");
    var other=StoryProject.Open(p.FilePath);var foreign=other.Slides.Single(item=>item.Id==targetId);Require(!p.CanCreateSpecificSlideTrigger(p.Slides.Single(item=>item.PartName==One),foreign),"Foreign target remained eligible");Reject(()=>p.CreateSpecificSlideTrigger(p.Slides.Single(item=>item.PartName==One),foreign));Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Foreign target rejection changed source/history");
});
Check("Font sizes use Storyline's Font Size box units: stored × max(1, min(width/720, height/540)) whatever the flag, across create, format and paste (round 98)",()=>
{
    // Storyline 3.130 measurements (storyline-roundtrip/r82acc, 2026-12-07, D5): the box shows FontSize × max(1, min(w/720, h/540)) of the
    // slide size, for UseNewFontScaling "true", "false" or absent. A typed 24 on a 1280×720 slide is stored as 18 with resize fontSz 24.
    var dir=Path.Combine(Path.GetTempPath(),"sc-d5-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        var modern=StoryProject.CreateNew(Path.Combine(dir,"modern.story"),new());
        Require(Math.Abs(modern.FontScale-4.0/3.0)<1e-12&&modern.CanvasWidth==1280&&modern.CanvasHeight==720&&(string?)XDocument.Parse(Text(modern,StoryName)).Root!.Attribute("UseNewFontScaling")=="true",
            "A new 1280×720 course did not start with Storyline 360's modern font scaling and a 4/3 box factor");
        var made=modern.CreateObject(modern.Slides[0],new(){Text="Sized",Name="Sized",FontSize=24});
        XElement Node(StoryProject p,StoryObject o)=>XDocument.Parse(Text(p,o.PartName)).Descendants().Single(e=>(string?)e.Attribute("g")==o.Id&&e.Elements().Any(c=>c.Name.LocalName=="text"));
        string StoredSize(StoryProject p,StoryObject o)=>(string?)XDocument.Parse(Node(p,o).Elements().Single(e=>e.Name.LocalName=="text").Value).Descendants().Single(e=>e.Name.LocalName=="Span").Elements().Single(e=>e.Name.LocalName=="Style").Attribute("FontSize")??"";
        Require(made.TextRuns.Single().FontSize==24&&StoredSize(modern,made)=="18"&&(string?)Node(modern,made).Elements().Single(e=>e.Name.LocalName=="resize").Attribute("fontSz")=="24","A shown 24 was not stored as Storyline's FontSize 18 with resize fontSz 24");
        modern.UpdateTextStyle(made,0,new(FontSize:30));var formatted=modern.Slides[0].Objects.Single(o=>o.Id==made.Id);
        Require(formatted.TextRuns.Single().FontSize==30&&StoredSize(modern,formatted)=="22.5","Formatting to a shown 30 did not store 22.5 in a 1280×720 course");
        // The flag does not change the factor: the same 1280×720 course marked legacy still shows the stored 22.5 as 30.
        foreach(var flag in new[]{"UseNewFontScaling=\"false\"",""})
        {
            var legacyPath=Path.Combine(dir,$"legacy{flag.Length}.story");modern.SaveCopy(legacyPath);
            using(var zip=ZipFile.Open(legacyPath,ZipArchiveMode.Update))
            {
                var entry=zip.GetEntry(StoryName)!;string story;using(var reader=new StreamReader(entry.Open()))story=reader.ReadToEnd();entry.Delete();
                using var writer=new StreamWriter(zip.CreateEntry(StoryName).Open(),new UTF8Encoding(false));writer.Write(story.Replace("UseNewFontScaling=\"true\"",flag));
            }
            var legacy=StoryProject.Open(legacyPath);
            Require(Math.Abs(legacy.FontScale-4.0/3.0)<1e-12&&legacy.Slides[0].Objects.Single(o=>o.Id==made.Id).TextRuns.Single().FontSize==30,$"A 1280×720 course with the flag {(flag.Length==0?"absent":"false")} did not keep the 4/3 factor");
        }
        // The factor follows the slide size: the scale at which 720×540 fits, never below 1.
        foreach(var (w,h,factor) in new[]{(720,540,1.0),(960,540,1.0),(720,405,1.0),(540,720,1.0),(720,720,1.0),(1920,540,1.0),(1024,768,768.0/540),(1000,750,750.0/540),(1920,1080,2.0)})
        {
            var sized=StoryProject.CreateNew(Path.Combine(dir,$"s{w}x{h}.story"),new(){Width=w,Height=h});
            Require(Math.Abs(sized.FontScale-factor)<1e-12,$"A {w}×{h} course had font scale {sized.FontScale}, not {factor}");
            Require(Math.Abs(StoryProject.Open(sized.FilePath).FontScale-factor)<1e-12,$"A reopened {w}×{h} course lost its font scale");
        }
        var large=StoryProject.CreateNew(Path.Combine(dir,"large.story"),new(){Width=1000,Height=750});
        var big=large.CreateObject(large.Slides[0],new(){Text="Big",Name="Big",FontSize=40});
        Require(big.TextRuns.Single().FontSize==40&&StoredSize(large,big)=="28.8","A shown 40 on a 1000×750 slide was not stored as 28.8: "+StoredSize(large,big));
        // Paste between scales keeps the shown size.
        var small=StoryProject.CreateNew(Path.Combine(dir,"small.story"),new(){Width=720,Height=540});
        var data=small.ReadObjectClipboard(modern.CopyObjects([formatted]).ToJson());Require(data.SourceFontScale is double s&&Math.Abs(s-4.0/3.0)<1e-12,"The clipboard did not carry its source font scale");
        var pasted=small.PasteObjects(data,small.Slides[0]).Single();
        Require(small.FontScale==1&&pasted.TextRuns.Single().FontSize==30&&StoredSize(small,pasted)=="30","Paste from a 1280×720 to a 720×540 course changed the shown size");
        var oldJson=System.Text.Json.Nodes.JsonNode.Parse(modern.CopyObjects([formatted]).ToJson())!.AsObject();oldJson.Remove("fontScale");
        var oldData=small.ReadObjectClipboard(oldJson.ToJsonString());var oldPasted=small.PasteObjects(oldData,small.Slides[0]).Single();
        Require(oldData.SourceFontScale==null&&StoredSize(small,oldPasted)=="22.5","A clipboard without a recorded scale was converted");
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
});

Check("Accessible HTML export keeps each run's authored size, font, emphasis and readable color, and emits only closed CSS values",()=>
{
    var dir=Path.Combine(Path.GetTempPath(),"sc-htmlruns-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        var p=StoryProject.CreateNew(Path.Combine(dir,"course.story"),new());
        var title=p.CreateObject(p.Slides[0],new(){Text="Heading",Name="Heading",FontSize=36});
        p.UpdateTextStyle(title,0,new(FontFamily:"Georgia",Bold:true,Italic:true,Underline:true,Color:"#1A5C2E"));
        var pale=p.CreateObject(p.Slides[0],new(){Text="Pale",Name="Pale",FontSize=18,Y=200});
        p.UpdateTextStyle(pale,0,new(Color:"#DDDDDD"));
        var evil=p.CreateObject(p.Slides[0],new(){Text="Evil",Name="Evil",FontSize=18,Y=300});
        try { p.UpdateTextStyle(evil,0,new(FontFamily:"X;background:url(http:/x)")); } catch(Exception e) when(e is ArgumentException or InvalidDataException or InvalidOperationException or NotSupportedException) { }
        var plan=p.CreateAccessibleHtmlExportPlan(p.Slides,new Dictionary<StoryHtmlDescriptionKey,string>());
        var heading=plan.Slides[0].Objects.Single(o=>o.ObjectId==title.Id);
        Require(heading.Paragraphs.Count==1&&heading.Paragraphs[0].Runs.Single() is {FontSize:36,Bold:true,Italic:true,Underline:true}&&string.Concat(heading.Paragraphs[0].Runs.Select(r=>r.Text))==heading.AccessibleText,"The plan did not carry the authored run");
        var written=p.WriteAccessibleHtmlExport(plan,Path.Combine(dir,"out"));StoryHtmlExportVerifier.Verify(written.Destination);
        var html=File.ReadAllText(Path.Combine(written.Destination,"index.html"));var css=File.ReadAllText(Path.Combine(written.Destination,"styles.css"));
        // 36 pt is 48 slide-canvas px, as the editor draws it.
        Require(html.Contains("<span class=\"run\" style=\"--fs:48;font-family:&#39;Georgia&#39;,system-ui,sans-serif;font-weight:700;font-style:italic;text-decoration:underline;color:#1A5C2E;\">Heading</span>"),"The heading run lost its size, font, emphasis or color");
        Require(System.Text.RegularExpressions.Regex.IsMatch(html,"<span class=\"run\" style=\"--fs:24;[^\"]*\">Pale</span>")&&!html.Contains("#DDDDDD"),"A low-contrast authored color reached the white page");
        Require(!html.Contains("url(")&&!html.Contains("background:url")&&!html.Contains("X;"),"An authored font name injected CSS");
        Require(css.Contains("container-type:inline-size")&&css.Contains("calc(var(--fs) * 100cqw / var(--canvas-w))")&&css.Contains("clamp(.875rem,calc(var(--fs) * 1rem / 24),2.5rem)")&&html.Contains(";--canvas-w:"),"Run sizes are not scaled with the slide or clamped on reflow");
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
});

Check("Slide text naming the exports' own control ids and script files no longer blocks the player, SCORM and resume exports",()=>
{
    var dir=Path.Combine(Path.GetTempPath(),"sc-export-words-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        var words="See storycanvas-player-previous, storycanvas-player-next, storycanvas-player.js, storycanvas-finish-course, storycanvas-scorm12-runtime.js and storycanvas-scorm12-bootstrap.js. Also /online= here, onclick=x, href=elsewhere and style=red in plain text.";
        var p=StoryProject.CreateNew(Path.Combine(dir,"course.story"),new());
        p.CreateObject(p.Slides[0],new(){Text=words,Name="Words",FontSize=18});
        var plan=p.CreateAccessibleHtmlExportPlan(p.Slides,new Dictionary<StoryHtmlDescriptionKey,string>());
        var staticDirectory=Path.Combine(dir,"static");p.WriteAccessibleHtmlExport(plan,staticDirectory);StoryHtmlExportVerifier.Verify(staticDirectory);
        var page=File.ReadAllText(Path.Combine(staticDirectory,"index.html"));
        var playerPlan=StoryHtmlPlayerPackaging.CreatePlan(staticDirectory,StoryHtmlPlayerRuntime.GetScript());
        var scorm=StoryScorm12Packaging.CreatePlan(staticDirectory,"Words_1","Words");var sco=StoryScorm12Packaging.CreateScoExportPlan(scorm,StoryScorm12Packaging.GetRuntimeScript());
        Require(page.Contains(playerPlan.PreviousControlId,StringComparison.Ordinal)&&page.Contains(playerPlan.RuntimePath,StringComparison.Ordinal)
            &&page.Contains(sco.FinishControlId,StringComparison.Ordinal)&&page.Contains(sco.RuntimeScriptPath,StringComparison.Ordinal),
            "The fixture text does not name the exports' own ids and scripts: "+playerPlan.PreviousControlId+" "+playerPlan.RuntimePath+" "+sco.FinishControlId+" "+sco.RuntimeScriptPath);
        var playerDirectory=Path.Combine(dir,"player");StoryHtmlPlayerPackagingWriter.WriteFresh(playerPlan,playerDirectory);StoryHtmlPlayerVerifier.Verify(playerDirectory);
        StoryScorm12Packaging.WriteScoExport(sco,StoryScorm12Packaging.RenderScoBootstrap(sco),Path.Combine(dir,"sco"));
        var resume=StoryScorm12Packaging.CreateResumeIntegrationPlan(sco,StoryScorm12Packaging.GetLocationScript());
        var resumePlan=StoryScorm12Packaging.CreateResumeOutputPlan(resume,StoryScorm12Packaging.RenderResumeBootstrap(resume));
        var resumeDirectory=Path.Combine(dir,"resume");StoryScorm12Packaging.WriteResumeOutput(resumePlan,StoryScorm12Packaging.RenderResumeRuntimeMetadata(resumePlan),resumeDirectory);
        StoryScorm12Packaging.VerifyResumeOutput(resumeDirectory);
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
});
Check("A theme colour from the course file reaches exported styles only as a closed hex colour, and the verifier rejects any inline style outside the export grammar",()=>
{
    var dir=Path.Combine(Path.GetTempPath(),"sc-theme-m1-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        const string hostile="x;background-image:url(https://example.net/p)";
        var p=StoryProject.CreateNew(Path.Combine(dir,"course.story"),new());
        var box=p.CreateObject(p.Slides[0],new(){Type=StoryNewObjectType.Rectangle,Name="Themed",Text="Themed",FillColor="#123456",X=40,Y=40,Width=200,Height=80});
        var changes=new Dictionary<string,byte[]>();var patched=0;
        foreach(var master in new[]{"story/slideMasters/slideMaster.xml","story/slideMasters/slideMaster2.xml","story/slideMasters/slideMaster3.xml"})
        {
            string text;try{text=Text(p,master);}catch(Exception e) when(e is ArgumentException or KeyNotFoundException or InvalidOperationException or FileNotFoundException or InvalidDataException){continue;}
            var hostileText=System.Text.RegularExpressions.Regex.Replace(text,"<accent1><srgbClr val=\"[0-9A-Fa-f]{6}\"","<accent1><srgbClr val=\""+hostile+"\"");
            if(hostileText!=text){changes[master]=Encoding.UTF8.GetBytes(hostileText);patched++;}
        }
        var slidePart=p.Slides[0].PartName;var slideText=Text(p,slidePart);
        var themed=System.Text.RegularExpressions.Regex.Replace(slideText,"<srgbClr val=[\"']123456[\"']","<schemeClr val=\"accent1\"");
        Require(patched>0&&themed!=slideText,"The fixture could not plant a hostile theme colour or a scheme fill");
        changes[slidePart]=Encoding.UTF8.GetBytes(themed);p.ApplyPackageChanges(changes,new Dictionary<string,byte[]>(),[]);
        var plan=p.CreateAccessibleHtmlExportPlan(p.Slides,new Dictionary<StoryHtmlDescriptionKey,string>());
        var item=plan.Slides[0].Objects.Single(o=>o.ObjectId==box.Id);
        Require(item.FillColor is null || System.Text.RegularExpressions.Regex.IsMatch(item.FillColor,"\\A#[0-9A-F]{8}\\z"),"A hostile theme colour reached the export plan: "+item.FillColor);
        var written=p.WriteAccessibleHtmlExport(plan,Path.Combine(dir,"out"));StoryHtmlExportVerifier.Verify(written.Destination);
        var html=File.ReadAllText(Path.Combine(written.Destination,"index.html"));
        Require(!html.Contains("url(",StringComparison.OrdinalIgnoreCase)&&!html.Contains("background-image",StringComparison.OrdinalIgnoreCase)&&!html.Contains("example.net",StringComparison.OrdinalIgnoreCase),"A hostile theme colour injected CSS into the exported page");
        Require(System.Text.RegularExpressions.Regex.IsMatch(html,"data-object-kind=\"[^\"]*\" style=\"[^\"]*background:#[0-9A-F]{6}(?:[0-9A-F]{2})?;"),"The themed rectangle lost its closed fallback fill");
        Require(System.Text.RegularExpressions.Regex.Matches(html,"<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src 'self'; style-src 'self' 'unsafe-inline'; script-src 'self'; base-uri 'none'; form-action 'none'\">").Count==1,
            "The exported page does not carry its Content-Security-Policy exactly once");
        void RefreshIntegrity(string folder){var files=Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories).Where(file=>Path.GetFileName(file)!="integrity.json").Select(file=>{var relative=Path.GetRelativePath(folder,file).Replace(Path.DirectorySeparatorChar,'/');var data=File.ReadAllBytes(file);return new{path=relative,size=data.LongLength,sha256=Convert.ToHexString(SHA256.HashData(data))};}).OrderBy(file=>file.path,StringComparer.Ordinal).ToArray();File.WriteAllText(Path.Combine(folder,"integrity.json"),JsonSerializer.Serialize(new{schema="storycanvas-integrity-v1",files}),new UTF8Encoding(false,true));}
        foreach(var (name,tamper) in new (string,Func<string,string>)[]{
            ("injected background",h=>System.Text.RegularExpressions.Regex.Replace(h,"background:#[0-9A-F]{6}(?:[0-9A-F]{2})?;","background:#123456;background-image:url(https://example.net/p);",System.Text.RegularExpressions.RegexOptions.None,TimeSpan.FromSeconds(2))),
            ("unknown property",h=>h.Replace("<p style=\"","<p style=\"position:fixed;")),
            ("encoded url",h=>h.Replace("<p style=\"","<p style=\"color:#000000;--x:u&#114;l(a);")),
            ("style element",h=>h.Replace("</head>","<style>p{background:url(https://example.net/p)}</style></head>")),
            ("unquoted style",h=>h.Replace("<p style=\"","<p style=background:red title=\"")),
            ("slash-separated style",h=>h.Replace("<p style=\"","<p/style=\"background:url(https://example.net/p)\" title=\"")),
            ("slash-separated event",h=>h.Replace("<p style=\"","<p/onclick=\"x\" style=\"")),
            ("missing CSP",h=>System.Text.RegularExpressions.Regex.Replace(h,"<meta http-equiv=\"Content-Security-Policy\"[^\n]*\n","")),
            ("refresh meta",h=>h.Replace("</head>","<meta http-equiv=\"refresh\" content=\"0;url=https://example.net/\">\n</head>")),
            ("single-quoted external link",h=>h.Replace("<p style=\"","<a href='https://example.net/p'>x</a><p style=\"")),
            ("unquoted external link",h=>h.Replace("<p style=\"","<a href=https://example.net/p>x</a><p style=\"")),
            ("quote inside an unquoted value",h=>h.Replace("<p style=\"","<a a=x\"y b='>' href=javascript:alert(1) onclick=z>q</a><p style=\"")),
            ("event hidden behind a quoted gt",h=>h.Replace("<p style=\"","<p title=\">\" onclick=\"x\" style=\""))})
        {
            var copy=Path.Combine(dir,"tamper-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(copy);
            foreach(var file in Directory.EnumerateFiles(written.Destination,"*",SearchOption.AllDirectories)){var target=Path.Combine(copy,Path.GetRelativePath(written.Destination,file));Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.Copy(file,target);}
            var index=Path.Combine(copy,"index.html");var tampered=tamper(File.ReadAllText(index,Encoding.UTF8));Require(tampered!=html,"The "+name+" tamper did not change the page");
            File.WriteAllText(index,tampered,new UTF8Encoding(false,true));RefreshIntegrity(copy);
            Reject(()=>StoryHtmlExportVerifier.Verify(copy));
        }
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
});

Check("Accessible HTML export writes authored bullets and numbering as real lists, sub/superscript as sub/sup, and paragraph spacing, with the text unchanged",()=>
{
    var dir=Path.Combine(Path.GetTempPath(),"sc-htmllists-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        var made=StoryProject.CreateNew(Path.Combine(dir,"made.story"),new());
        var box=made.CreateObject(made.Slides[0],new(){Text="Steps\nListen\nConfirm\nFirst\nSecond\nH2O and E=mc2",Name="Lists",FontSize=18,Height=300});
        var path=Path.Combine(dir,"lists.story");made.SaveCopy(path);
        // Storyline stores list and elevation styles inside the rich text document; patch both text and fmtText the same way.
        string Patch(string document)
        {
            var doc=XDocument.Parse(document);var blocks=doc.Descendants().Where(e=>e.Name.LocalName=="Block").ToArray();
            blocks[0].Element("Style")!.SetAttributeValue("SpacingBefore","12");blocks[0].Element("Style")!.SetAttributeValue("SpacingAfter","6");
            foreach(var b in blocks[1..3])b.Element("Style")!.Add(new XElement("ListStyle",new XAttribute("ListType","Bullet"),new XAttribute("BulletChar","•")));
            foreach(var b in blocks[3..5])b.Element("Style")!.Add(new XElement("ListStyle",new XAttribute("ListType","NumberArabicPeriod")));
            var last=blocks[5];var span=last.Element("Span")!;var style=span.Element("Style")!;span.Remove();
            XElement Part(string text,string elevation)=>new("Span",new XAttribute("Text",text),new XElement(style.Name,style.Attributes().Where(a=>a.Name!="Elevation"),new XAttribute("Elevation",elevation)));
            last.Add(Part("H","Normal"),Part("2","Subscript"),Part("O and E=mc","Normal"),Part("2","Superscript"));
            return doc.Root!.ToString(SaveOptions.DisableFormatting);
        }
        using(var zip=ZipFile.Open(path,ZipArchiveMode.Update))
        {
            var entry=zip.GetEntry(box.PartName.TrimStart('/'))!;string xml;using(var reader=new StreamReader(entry.Open()))xml=reader.ReadToEnd();entry.Delete();
            var slide=XDocument.Parse(xml);var node=slide.Descendants().Single(e=>(string?)e.Attribute("g")==box.Id);
            foreach(var name in new[]{"text","fmtText"}){var t=node.Elements().Single(e=>e.Name.LocalName==name);t.Value=Patch(t.Value);}
            using var writer=new StreamWriter(zip.CreateEntry(box.PartName.TrimStart('/')).Open(),new UTF8Encoding(false));writer.Write(slide.ToString(SaveOptions.DisableFormatting));
        }
        var p=StoryProject.Open(path);var model=p.Slides[0].Objects.Single(o=>o.Id==box.Id);
        Require(model.Paragraphs.Count==6&&model.Paragraphs[1].BulletText=="• "&&model.Paragraphs[3].BulletText.EndsWith(". ")&&model.TextRuns.Any(r=>r.Elevation=="Subscript"),"The list and elevation fixture did not load as the editor reads it");
        var plan=p.CreateAccessibleHtmlExportPlan(p.Slides,new Dictionary<StoryHtmlDescriptionKey,string>());
        var planned=plan.Slides[0].Objects.Single(o=>o.ObjectId==box.Id);
        Require(planned.Paragraphs.Select(x=>x.ListKind).SequenceEqual(new[]{StoryHtmlListKind.None,StoryHtmlListKind.Bullet,StoryHtmlListKind.Bullet,StoryHtmlListKind.Number,StoryHtmlListKind.Number,StoryHtmlListKind.None}),"The plan did not classify list paragraphs");
        var written=p.WriteAccessibleHtmlExport(plan,Path.Combine(dir,"out"));StoryHtmlExportVerifier.Verify(written.Destination);
        var html=File.ReadAllText(Path.Combine(written.Destination,"index.html"));
        var div=System.Text.RegularExpressions.Regex.Match(html,"<div class=\"object text\" data-object-id=\""+box.Id+"\"[^>]*>(?<body>.*?)</div>\n").Groups["body"].Value;
        Require(System.Text.RegularExpressions.Regex.Matches(div,"<ul class=\"list\" style=\"list-style-type:disc\">").Count==1&&System.Text.RegularExpressions.Regex.Matches(div,"<ol class=\"list\">").Count==1
            &&System.Text.RegularExpressions.Regex.Matches(div,"<li ").Count==4&&!div.Contains("start=")&&!div.Contains("•"),"Bullets and numbering were not written as two real lists without marker text");
        Require(div.Contains("<sub>2</sub>")&&div.Contains("<sup>2</sup>"),"Subscript and superscript were not written as sub and sup");
        Require(div.Contains("<p style=\"--sb:16;--sa:8;\">"),"Paragraph spacing (12 and 6 pt) was not written in canvas px");
        var text=string.Join("\n",System.Text.RegularExpressions.Regex.Matches(div,"<p[^>]*>(?<t>.*?)</p>").Select(m=>System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Replace(m.Groups["t"].Value,"<[^>]+>",""))));
        Require(text==planned.AccessibleText,"The exported paragraphs do not reproduce the authored text exactly");
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
});

Check("Storyline-native trigger, variable and condition records stay editable, and native key settings stay read-only",()=>
{
    // Shapes copied from Storyline 360 3.130 saves (storyline-roundtrip/FINDINGS.md): full data block, verG/edit/group, num variable with propPath, trigCond with shapeState.
    const string a="99999999-9999-4999-8999-999999999991",aVer="99999999-9999-4999-8999-999999999992",b="99999999-9999-4999-8999-999999999993",bVer="99999999-9999-4999-8999-999999999994";
    const string nativeVar="88888888-8888-4888-8888-888888888881",empty="00000000-0000-0000-0000-000000000000";
    string Native(string id,string ver,string name,string subtype,string conditions="",string keys="None")=>$"<trig g='{id}' verG='{ver}' name='{name}' type='user' edit='all' group='none'><data enabled='true' event='OnEnd' action='jumpToSlide' actSubType='{subtype}'><keyPress keys='{keys}' case='false'/><slide showNav='false'/><scene/><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst/><dropLst/><hoverLst/></shape><clickLst/><sldLayer/><video/><audio/><other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0'/><interaction/><frame restore='true'/></data><condLst>{conditions}</condLst></trig>";
    var variables=VariableStory($"<var g='{nativeVar}' verG='88888888-8888-4888-8888-888888888882' name='NativeScore' dataType='num' val='2' type='user' propPath='' isRandom='false' randomMin='0' randomMax='0' defaultEmptyIfZero='false'/>");
    var p=Open(Plan((StoryName,variables),(One,TriggerSlide(Native(a,aVer,"Native next","next")+Native(b,bVer,"Native previous","prev")))));
    var slide=p.Slides.Single();var originalSlide=p.GetPackagePartBytes(One);var originalStory=p.GetPackagePartBytes(StoryName);
    Require(p.GetReorderableSlideTriggers(slide).Select(item=>item.Id).SequenceEqual(new[]{a,b}),"Native trigger blocks were not mapped as orderable");
    p.ReorderSlideTrigger(slide,b,StoryTriggerOrder.Earlier);Require(p.GetReorderableSlideTriggers(p.Slides.Single()).Select(item=>item.Id).SequenceEqual(new[]{b,a}),"Native trigger reorder failed");
    p.SetSlideTriggerEnabled(p.Slides.Single(),a,false);p.RenameSlideTrigger(p.Slides.Single(),a,"Renamed native");p.DeleteSlideTrigger(p.Slides.Single(),b);
    Require(p.GetReorderableSlideTriggers(p.Slides.Single()) is [{ Display:"Renamed native", IsEnabled:false }],"Native trigger enable, rename or delete failed");
    var kept=XDocument.Parse(Text(p,One)).Descendants().Single(e=>e.Name.LocalName=="trig");Require((string?)kept.Attribute("verG")==aVer&&(string?)kept.Attribute("edit")=="all"&&kept.Descendants().Count(e=>e.Name.LocalName=="data")==1&&kept.Element(kept.Name.Namespace+"data")!.Elements().Count()==11,"Native trigger edits dropped native fields");
    p.Undo();p.Undo();p.Undo();p.Undo();Require(originalSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Native trigger history did not restore exact source");
    var choices=p.GetNumberEqualsConditionVariables(p.Slides.Single(),a).Select(variable=>variable.Name).ToArray();Require(choices.Contains("NativeScore")&&choices.Contains("Score")&&!choices.Contains("RandomRoll"),"Native num and legacy number variables were not both condition targets");
    var created=p.AddNumberEqualsCondition(p.Slides.Single(),a,nativeVar,4);var condition=XDocument.Parse(Text(p,One)).Descendants().Single(e=>e.Name.LocalName=="trigCond");
    Require(condition.Elements().Single() is var state&&state.Name.LocalName=="shapeState"&&(string?)state.Attribute("shapeG")==empty&&p.GetEditableNumberEqualsConditions(p.Slides.Single()) is [{ VariableName:"NativeScore", Literal:4 }],"Condition added to a native trigger was not native or not editable");
    p.UpdateNumberEqualsConditionLiteral(p.Slides.Single(),created.Id,6);Require(p.GetEditableNumberEqualsConditions(p.Slides.Single()) is [{ Literal:6 }],"Native condition literal did not update");
    p.Undo();p.Undo();Require(originalSlide.SequenceEqual(p.GetPackagePartBytes(One))&&originalStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&!p.CanUndo,"Native condition history did not restore exact source");
    var storedCondition=$"<trigCond g='99999999-9999-4999-8999-999999999995' verG='99999999-9999-4999-8999-999999999996' lightBox='false' op='eq' strVal1='' strVal2='' floatVal1='7' floatVal2='0' boolVal='' varG='{nativeVar}' varG2='{empty}' dataType='value' andOr='and'><shapeState shapeG='{empty}' op='eq' name='Normal'/></trigCond>";
    var q=Open(Plan((StoryName,variables),(One,TriggerSlide(Native(a,aVer,"Native next","next",storedCondition)))));
    Require(q.GetEditableNumberEqualsConditions(q.Slides.Single()) is [{ VariableName:"NativeScore", Literal:7 }],"Stored native condition with shapeState was not editable");
    var r=Open(Plan((StoryName,variables),(One,TriggerSlide(Native(a,aVer,"Key trigger","next",keys:"F1")))));
    Require(r.GetReorderableSlideTriggers(r.Slides.Single()).Count==0&&!r.CanDeleteSlideTrigger(r.Slides.Single(),a),"A native trigger with a key setting left the closed read-only boundary");
    var s=Open(Plan((StoryName,variables),(One,TriggerSlide(Native(a,aVer,"Bad state","next").Replace("<stateLst/>","<stateLst><state name='Hover'/></stateLst>")))));
    Require(s.GetReorderableSlideTriggers(s.Slides.Single()).Count==0,"A native trigger with a state list left the closed read-only boundary");
});

Check("One closed Number equality condition appends with collision-safe native source ownership",()=>
{
    const string triggerId="77777777-7777-4777-8777-777777777771",variableId="22222222-2222-4222-8222-222222222221";var trigger=NavTrigger(triggerId,"Conditional route","next");var source=TriggerSlide(trigger);var p=Open(Plan((StoryName,VariableStory()),(One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();
    var choices=p.GetNumberEqualsConditionVariables(slide,triggerId);Require(choices.Count==1&&choices.Single() is { Id:variableId, Name:"Score", DefaultValue:3 }&&p.CanAddNumberEqualsCondition(slide,triggerId,variableId),"Closed Number condition did not expose exactly the eligible mapped variable");
    var created=p.AddNumberEqualsCondition(slide,triggerId,variableId,5);var changed=p.GetPackagePartBytes(One);var xml=XDocument.Parse(Text(p,One),LoadOptions.PreserveWhitespace);var condition=xml.Descendants().Single(element=>element.Name.LocalName=="trigCond");var attributes=condition.Attributes().ToDictionary(attribute=>attribute.Name.LocalName,attribute=>attribute.Value,StringComparer.Ordinal);
    Require(Guid.TryParseExact(created.Id,"D",out var id)&&id!=Guid.Empty&&Guid.TryParseExact(created.VersionId,"D",out var version)&&version!=Guid.Empty&&id!=version&&created.VariableId==variableId&&created.VariableName=="Score"&&created.Literal==5,"Condition result lost identities, variable or literal");
    Require(attributes.Count==13&&attributes["g"]==created.Id&&attributes["verG"]==created.VersionId&&attributes["lightBox"]=="false"&&attributes["op"]=="eq"&&attributes["strVal1"]==""&&attributes["strVal2"]==""&&attributes["floatVal1"]=="5"&&attributes["floatVal2"]=="0"&&attributes["boolVal"]==""&&attributes["varG"]==variableId&&attributes["varG2"]==Guid.Empty.ToString()&&attributes["dataType"]=="value"&&attributes["andOr"]=="and"&&condition.Elements().Single() is var state&&state.Name.LocalName=="shapeState"&&(string?)state.Attribute("shapeG")==Guid.Empty.ToString()&&(string?)state.Attribute("op")=="eq"&&(string?)state.Attribute("name")=="Normal","Number condition emitted a different field or ownership contract");
    var link=p.NavigationLinks.Single(item=>item.TriggerId==triggerId);Require(link.HasConditions&&link.ConditionSummary=="Score == 5","Created condition was not inspectable through the existing non-executing navigation summary");var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.NavigationLinks.Single(item=>item.TriggerId==triggerId).ConditionSummary=="Score == 5","Number condition did not save/reopen exactly");
    var second=p.AddNumberEqualsCondition(p.Slides.Single(),triggerId,variableId,6,StoryNumberComparison.Greater);var both=XDocument.Parse(Text(p,One)).Descendants().Where(element=>element.Name.LocalName=="trigCond").ToArray();Require(both.Length==2&&both[0].Parent==both[1].Parent&&(string?)both[1].Attribute("g")==second.Id&&(string?)both[1].Attribute("andOr")=="and"&&(string?)both[1].Attribute("op")=="gt"&&both[1].Attributes().Count()==13,"A second condition was not appended to the same list in the native AND form (round 71)");Require(p.GetEditableNumberEqualsConditions(p.Slides.Single()).Select(item=>item.ConditionId).SequenceEqual(new[]{created.Id,second.Id})&&p.NavigationLinks.Single(item=>item.TriggerId==triggerId).ConditionSummary=="Score == 5 AND Score > 6","The AND group was not listed and summarized");p.Undo();Require(changed.SequenceEqual(p.GetPackagePartBytes(One)),"Undo of the second condition did not restore the one-condition source exactly");p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Number condition was not one exact Undo");p.Redo();Require(changed.SequenceEqual(p.GetPackagePartBytes(One)),"Number condition Redo changed generated identities or source");p.Undo();
    foreach(var bad in new[]{"11111111-1111-4111-8111-111111111111","55555555-5555-4555-8555-555555555551",Guid.Empty.ToString()}){Require(!p.CanAddNumberEqualsCondition(p.Slides.Single(),triggerId,bad),"Unsupported variable remained condition-eligible");Reject(()=>p.AddNumberEqualsCondition(p.Slides.Single(),triggerId,bad,5));}
    foreach(var bad in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity})Reject(()=>p.AddNumberEqualsCondition(p.Slides.Single(),triggerId,variableId,bad));Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Rejected Number condition changed source/history");
    var foreign=Open(Plan((StoryName,VariableStory()),(One,source)));Require(!p.CanAddNumberEqualsCondition(foreign.Slides.Single(),triggerId,variableId),"Foreign trigger owner remained condition-eligible");Reject(()=>p.AddNumberEqualsCondition(foreign.Slides.Single(),triggerId,variableId,5));Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Foreign condition rejection changed source/history");
});
Check("Several Number conditions on one trigger join with AND: native list, editing, summary, cap of 8, preview and refusals (round 71)",()=>
{
    const string triggerId="77777777-7777-4777-8777-777777777781",score="22222222-2222-4222-8222-222222222221",lives="66666666-6666-4666-8666-666666666661";
    const string livesVariable="<var g='66666666-6666-4666-8666-666666666661' verG='66666666-6666-4666-8666-666666666662' name='Lives' dataType='number' val='2' type='user' isRandom='false' defaultEmptyIfZero='false'/>";
    StoryProject Fresh(){var block=NavTrigger(triggerId,"Gate","next").Replace("OnTimelineStart","OnEnd");var p=Open(Plan((StoryName,VariableStory(livesVariable)),(One,TriggerSlide(block))));AddSlide(p);return p;}
    StorySlide S(StoryProject p)=>p.Slides.Single(slide=>slide.PartName==One);
    // Score starts at 3 and Lives at 2: the jump runs only when both comparisons hold.
    foreach(var (scoreLiteral,livesOp,livesLiteral,runs) in new[]{(3.0,StoryNumberComparison.Equal,2.0,true),(3.0,StoryNumberComparison.Greater,2.0,false),(4.0,StoryNumberComparison.Equal,2.0,false),(3.0,StoryNumberComparison.LessOrEqual,2.0,true)})
    {
        var p=Fresh();var a=p.AddNumberEqualsCondition(S(p),triggerId,score,scoreLiteral);var b=p.AddNumberEqualsCondition(S(p),triggerId,lives,livesLiteral,livesOp);
        var list=XDocument.Parse(Text(p,One)).Descendants().Single(element=>element.Name.LocalName=="condLst").Elements().ToArray();
        Require(list.Length==2&&(string?)list[0].Attribute("g")==a.Id&&(string?)list[1].Attribute("g")==b.Id&&list.All(condition=>condition.Name.LocalName=="trigCond"&&(string?)condition.Attribute("andOr")=="and"&&condition.Attributes().Count()==13),"Two conditions were not stored as one native AND list");
        var saved=Target();p.SaveCopy(saved);var r=StoryProject.Open(saved);var summary=$"Score == {scoreLiteral} AND Lives {StoryNumberComparisons.Symbol(livesOp)} {livesLiteral}";
        Require(r.GetEditableNumberEqualsConditions(S(r)).Select(item=>item.ConditionId).SequenceEqual(new[]{a.Id,b.Id})&&r.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary==summary,"The AND group did not reopen as two editable conditions with a joined summary");
        var plan=r.GetPreviewNumberEqualsRelativeTriggerPlan();Require(plan.Count==1&&plan.Single().VariableName=="Score"&&plan.Single().AlsoRequired is {Count:1} extra&&extra[0].VariableName=="Lives"&&extra[0].Operator==livesOp,"The preview plan did not make one rule with one AND term");
        var session=new StoryPreviewSession(r,S(r));session.DrainEvents();session.Play();session.Advance(session.Snapshot.DurationMilliseconds);
        var result=session.DispatchStoredNumberEqualsRelativeActions();Require(result.ActionsApplied==(runs?1:0)&&session.Snapshot.SlidePartName==(runs?Two:One),$"The preview did not navigate exactly when {summary} holds");
    }
    {
        var p=Fresh();var original=p.GetPackagePartBytes(One);var ids=new List<string>();
        for(var i=0;i<StoryProject.MaxNumberAndConditions;i++)ids.Add(p.AddNumberEqualsCondition(S(p),triggerId,i%2==0?score:lives,i).Id);
        var full=p.GetPackagePartBytes(One);
        Require(!p.CanAddNumberEqualsCondition(S(p),triggerId,score)&&p.GetNumberEqualsConditionVariables(S(p),triggerId).Count==0,"A ninth condition stayed available");
        Reject(()=>p.AddNumberEqualsCondition(S(p),triggerId,score,9));Require(full.SequenceEqual(p.GetPackagePartBytes(One)),"A refused ninth condition changed the source");
        p.UpdateNumberCondition(S(p),ids[3],StoryNumberComparison.Less,40);var edited=p.GetEditableNumberEqualsConditions(S(p));
        Require(edited.Count==8&&edited.Single(item=>item.ConditionId==ids[3]) is {Operator:StoryNumberComparison.Less,Literal:40}&&edited.Where(item=>item.ConditionId!=ids[3]).All(item=>item.Operator==StoryNumberComparison.Equal),"Editing one grouped condition changed more than that condition");
        p.Undo();Require(full.SequenceEqual(p.GetPackagePartBytes(One)),"Editing a grouped condition was not one exact Undo");
        p.DeleteNumberEqualsCondition(S(p),ids[0]);Require(p.GetEditableNumberEqualsConditions(S(p)).Select(item=>item.ConditionId).SequenceEqual(ids.Skip(1))&&p.CanAddNumberEqualsCondition(S(p),triggerId,score),"Deleting one grouped condition did not keep the others and free a place");
        p.Undo();Require(full.SequenceEqual(p.GetPackagePartBytes(One)),"Deleting a grouped condition was not one exact Undo");
        for(var i=0;i<StoryProject.MaxNumberAndConditions;i++)p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One)),"Each added condition was not its own exact Undo");
    }
    {
        // A mixed AND/OR join (round 72: an all-OR group is mapped), or a non-Number part, keeps the whole group read-only: nothing is listed, added or previewed.
        var p=Fresh();var a=p.AddNumberEqualsCondition(S(p),triggerId,score,3);var b=p.AddNumberEqualsCondition(S(p),triggerId,lives,2);var c=p.AddNumberEqualsCondition(S(p),triggerId,score,4);var text=Text(p,One);
        var at=text.IndexOf("andOr=\"and\"",text.IndexOf(c.Id,StringComparison.Ordinal),StringComparison.Ordinal);var orText=text[..at]+"andOr=\"or\""+text[(at+11)..];text=Text(p,One);
        // Round 77 maps Text conditions, so the non-Number part is a Text condition outside its contract (a second text).
        var textPart=text.Replace($"varG=\"{lives}\"","varG=\"11111111-1111-4111-8111-111111111111\"",StringComparison.Ordinal).Replace("strVal2=\"\" floatVal1=\"2\"","strVal2=\"x\" floatVal1=\"2\"",StringComparison.Ordinal);
        foreach(var (source,expected) in new[]{(orText,"Condition present (not evaluated)"),(textPart,"Score == 3 AND Greeting == \"\" AND Score == 4")})
        {
            var q=Open(Plan((StoryName,VariableStory(livesVariable)),(One,source)));var before=q.GetPackagePartBytes(One);
            Require(q.GetEditableNumberEqualsConditions(S(q)).Count==0&&!q.CanAddNumberEqualsCondition(S(q),triggerId,score)&&q.GetNumberEqualsConditionVariables(S(q),triggerId).Count==0
                &&q.GetPreviewNumberEqualsRelativeTriggerPlan().Count==0&&q.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary==expected,$"A group outside the Number AND form became editable or previewable ({expected})");
            Reject(()=>q.AddNumberEqualsCondition(S(q),triggerId,score,1));Require(before.SequenceEqual(q.GetPackagePartBytes(One))&&!q.CanUndo,"A refused condition on an unmapped group changed the source");
        }
    }
    {
        // A second trigger on a slide whose first trigger already holds a condition can take one too.
        const string otherId="77777777-7777-4777-8777-777777777782";
        var blocks=NavTrigger(triggerId,"Gate","next").Replace("OnTimelineStart","OnEnd")+NavTrigger(otherId,"Back","prev").Replace("OnTimelineStart","OnEnd");
        var p=Open(Plan((StoryName,VariableStory(livesVariable)),(One,TriggerSlide(blocks))));var a=p.AddNumberEqualsCondition(S(p),triggerId,score,3);
        Require(p.CanAddNumberEqualsCondition(S(p),otherId,lives),"A trigger beside a conditional trigger could not take a condition");var b=p.AddNumberEqualsCondition(S(p),otherId,lives,2);
        Require(p.GetEditableNumberEqualsConditions(S(p)).Select(item=>(item.TriggerId,item.ConditionId)).SequenceEqual(new[]{(triggerId,a.Id),(otherId,b.Id)})&&p.GetPreviewNumberEqualsRelativeTriggerPlan().Select(rule=>rule.RuleId).SequenceEqual(new[]{triggerId,otherId}),"Two conditional triggers on one slide were not listed and planned separately");
        // Round 79: a list whose triggers hold mapped conditions can be ordered.
        Require(p.GetReorderableSlideTriggers(S(p)).Select(item=>item.Id).SequenceEqual(new[]{triggerId,otherId}),"Conditional triggers with mapped conditions were not listed for ordering");
    }
});
Check("OR groups of Number conditions and Else jumps on conditional triggers are written in Storyline's form, listed, summarized, previewed and undone exactly (round 72)",()=>
{
    const string triggerId="77777777-7777-4777-8777-777777777791",triggerVer="77777777-7777-4777-8777-777777777792",score="22222222-2222-4222-8222-222222222221",lives="66666666-6666-4666-8666-666666666661";
    const string livesVariable="<var g='66666666-6666-4666-8666-666666666661' verG='66666666-6666-4666-8666-666666666662' name='Lives' dataType='number' val='2' type='user' isRandom='false' defaultEmptyIfZero='false'/>";
    string Native(string subtype)=>$"<trig g='{triggerId}' verG='{triggerVer}' name='Gate' type='user' edit='all' group='none'><data enabled='true' event='OnEnd' action='jumpToSlide' actSubType='{subtype}'><keyPress keys='None' case='false'/><slide showNav='false'/><scene/><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst/><dropLst/><hoverLst/></shape><clickLst/><sldLayer/><video/><audio/><other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0'/><interaction/><frame restore='true'/></data><condLst/></trig>";
    // Slide two gets a GUID identity so it can also be a named Else destination.
    StoryProject Fresh(){var p=Open(Plan((StoryName,VariableStory(livesVariable)),(One,TriggerSlide(Native("next")))));AddSlide(p);p.ApplyPackageChanges(Plan((Two,Second.Replace("g='two'","g='44444444-4444-4444-8444-444444444472'"))),new Dictionary<string,byte[]>(),Array.Empty<string>());return p;}
    StorySlide S(StoryProject p)=>p.Slides.Single(slide=>slide.PartName==One);
    XElement[] Conditions(StoryProject p)=>XDocument.Parse(Text(p,One)).Descendants().Single(element=>element.Name.LocalName=="condLst"&&element.Parent!.Name.LocalName=="trig").Elements().ToArray();
    // OR: Score starts at 3 and Lives at 2; the jump runs when either comparison holds.
    foreach(var (scoreLiteral,livesLiteral,runs) in new[]{(3.0,5.0,true),(4.0,2.0,true),(4.0,5.0,false)})
    {
        var p=Fresh();var original=p.GetPackagePartBytes(One);
        Require(p.GetNumberEqualsConditionVariables(S(p),triggerId,StoryConditionJoin.Or).Count>0,"An unconditional trigger was not offered a first condition through the OR path");
        var a=p.AddNumberEqualsCondition(S(p),triggerId,score,scoreLiteral);var one=p.GetPackagePartBytes(One);
        var b=p.AddNumberEqualsCondition(S(p),triggerId,lives,livesLiteral,StoryNumberComparison.Equal,StoryConditionJoin.Or);var list=Conditions(p);
        Require(list.Length==2&&(string?)list[0].Attribute("andOr")=="and"&&(string?)list[1].Attribute("andOr")=="or"&&list.All(condition=>condition.Attributes().Count()==13),"The OR group was not stored as Storyline writes it (first and, then or)");
        Require(p.GetEditableNumberEqualsConditions(S(p)).All(item=>item.GroupJoin==StoryConditionJoin.Or)&&!p.CanAddNumberEqualsCondition(S(p),triggerId,score)&&p.GetNumberEqualsConditionVariables(S(p),triggerId).Count==0
            &&p.CanAddNumberEqualsCondition(S(p),triggerId,score,StoryConditionJoin.Or),"An OR group offered an AND condition or refused another OR condition");
        var before=p.GetPackagePartBytes(One);Reject(()=>p.AddNumberEqualsCondition(S(p),triggerId,score,9));Require(before.SequenceEqual(p.GetPackagePartBytes(One)),"A refused AND condition on an OR group changed the source");
        var saved=Target();p.SaveCopy(saved);var r=StoryProject.Open(saved);var summary=$"Score == {scoreLiteral} OR Lives == {livesLiteral}";
        Require(r.GetEditableNumberEqualsConditions(S(r)).Select(item=>item.ConditionId).SequenceEqual(new[]{a.Id,b.Id})&&r.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary==summary,"The OR group did not reopen as two editable conditions with an OR summary");
        Require(r.GetPreviewNumberEqualsRelativeTriggerPlan() is [{ AnyOf:true, ElseAction:null, AlsoRequired.Count:1 }],"The preview plan did not mark the OR group");
        var session=new StoryPreviewSession(r,S(r));session.DrainEvents();session.Play();session.Advance(session.Snapshot.DurationMilliseconds);
        var result=session.DispatchStoredNumberEqualsRelativeActions();Require(result.ActionsApplied==(runs?1:0)&&session.Snapshot.SlidePartName==(runs?Two:One),$"The preview did not navigate exactly when {summary} holds");
        p.DeleteNumberEqualsCondition(S(p),a.Id);Require(Conditions(p) is [var left]&&(string?)left.Attribute("g")==b.Id&&(string?)left.Attribute("andOr")=="and","Deleting the first OR condition did not leave the next one as Storyline's first (and)");
        p.Undo();Require(before.SequenceEqual(p.GetPackagePartBytes(One)),"Deleting an OR condition was not one exact Undo");
        p.Undo();Require(one.SequenceEqual(p.GetPackagePartBytes(One)),"Adding an OR condition was not one exact Undo");p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One)),"The OR history did not restore the source");
    }
    {
        // Else: the jump runs when the conditions are false.
        var p=Fresh();Require(!p.CanSetTriggerElse(S(p),triggerId)&&p.GetTriggerElseChoices(S(p),triggerId).Count==0,"An unconditional trigger was offered an Else branch");
        Reject(()=>p.SetTriggerElse(S(p),triggerId,new StoryObjectJumpChoice(StoryPreviewClickJumpKind.Next,Two,"Two")));
        var gate=p.AddNumberEqualsCondition(S(p),triggerId,score,4);var conditional=p.GetPackagePartBytes(One);
        var choices=p.GetTriggerElseChoices(S(p),triggerId);var next=choices.Single(choice=>choice.Kind==StoryPreviewClickJumpKind.Next);var named=choices.Single(choice=>choice.Kind==StoryPreviewClickJumpKind.Slide);
        var made=p.SetTriggerElse(S(p),triggerId,next);var withElse=p.GetPackagePartBytes(One);
        var data=XDocument.Parse(Text(p,One)).Descendants().Single(element=>element.Name.LocalName=="trig").Elements().Single(element=>element.Name.LocalName=="data");
        var names=data.Elements().Select(element=>element.Name.LocalName).ToArray();var branch=data.Elements().Single(element=>element.Name.LocalName=="elseTrigger");var elseData=branch.Elements().First();
        Require(names.Length==12&&names[^2]=="elseTrigger"&&names[^1]=="frame"&&Guid.TryParse((string?)data.Elements().Last().Attribute("actionG"),out _)&&(string?)data.Elements().Last().Attribute("restore")=="true"
            &&branch.Attributes().Select(attribute=>attribute.Name.LocalName).SequenceEqual(new[]{"g","verG","name","type","edit","group"})&&(string?)branch.Attribute("name")==""&&(string?)branch.Attribute("g")==made.ElseTriggerId
            &&(string?)elseData.Attribute("event")=="OnStart"&&(string?)elseData.Attribute("actSubType")=="next"&&elseData.Elements().Count()==11&&(string?)elseData.Elements().Single(element=>element.Name.LocalName=="other").Attribute("boolVal")=="True"
            &&branch.Elements().Last() is { Name.LocalName:"condLst", HasElements:false },"The Else branch was not written in Storyline's form (elseTrigger before the frame, frame actionG, OnStart data, empty condLst)");
        Require(p.GetTriggerElse(S(p),triggerId) is { Display:var display, Jump.Kind:StoryPreviewClickJumpKind.Next }&&display.StartsWith("Else: Jump to next slide",StringComparison.Ordinal)
            &&p.GetEditableNumberEqualsConditions(S(p)) is [{ ConditionId:var kept }]&&kept==gate.Id,"The Else branch was not listed or its trigger's condition stopped being editable");
        Require(!p.CanDeleteNumberEqualsCondition(S(p),gate.Id),"The last condition stayed deletable under an Else branch");Reject(()=>p.DeleteNumberEqualsCondition(S(p),gate.Id));Require(withElse.SequenceEqual(p.GetPackagePartBytes(One)),"A refused delete changed the source");
        var saved=Target();p.SaveCopy(saved);var r=StoryProject.Open(saved);
        Require(r.GetTriggerElse(S(r),triggerId)!=null&&r.NavigationLinks.Any(link=>link.IsElseBranch&&link.ParentTriggerId==triggerId),"The Else branch did not reopen or reach the flow map");
        Require(r.GetPreviewNumberEqualsRelativeTriggerPlan() is [{ ElseAction:StoryPreviewRelativeAction.Next }],"The preview plan lost the Else action");
        var session=new StoryPreviewSession(r,S(r));session.DrainEvents();session.Play();session.Advance(session.Snapshot.DurationMilliseconds);
        Require(session.DispatchStoredNumberEqualsRelativeActions().ActionsApplied==1&&session.Snapshot.SlidePartName==Two,"The preview did not take the Else jump while Score == 4 is false");
        // Change the Else to a named slide: only the branch changes; the relative preview then leaves the trigger out.
        var changed=p.SetTriggerElse(S(p),triggerId,named);Require(changed.ElseTriggerId==made.ElseTriggerId&&changed.Jump==named&&Text(p,One).Contains("actSubType=\"spec\"",StringComparison.Ordinal)
            &&p.GetPreviewNumberEqualsRelativeTriggerPlan().Count==0,"Changing the Else jump did not keep its identity, write spec, or leave the relative preview");
        p.Undo();Require(withElse.SequenceEqual(p.GetPackagePartBytes(One)),"Changing the Else jump was not one exact Undo");
        // Storyline's own save adds copiedG to the branch; that form stays readable. Without the frame's actionG it is read-only.
        var text=Text(p,One);var copied=Open(Plan((StoryName,VariableStory(livesVariable)),(One,text.Replace("<elseTrigger ","<elseTrigger copiedG=\"12121212-1212-4121-8121-121212121212\" ",StringComparison.Ordinal))));
        Require(copied.GetTriggerElse(copied.Slides.Single(),triggerId)!=null,"Storyline's copiedG on an Else branch made it unreadable");
        var bare=Open(Plan((StoryName,VariableStory(livesVariable)),(One,System.Text.RegularExpressions.Regex.Replace(text,"<frame actionG=\"[^\"]+\" ","<frame "))));
        Require(bare.GetTriggerElse(bare.Slides.Single(),triggerId)==null&&bare.GetEditableNumberEqualsConditions(bare.Slides.Single()).Count==0,"An Else branch without Storyline's actionG became editable");
        p.DeleteTriggerElse(S(p),triggerId);Require(p.GetTriggerElse(S(p),triggerId)==null&&!Text(p,One).Contains("elseTrigger",StringComparison.Ordinal)&&!Text(p,One).Contains("actionG",StringComparison.Ordinal)&&p.CanDeleteNumberEqualsCondition(S(p),gate.Id),"Deleting the Else branch left part of it behind");
        p.Undo();Require(withElse.SequenceEqual(p.GetPackagePartBytes(One)),"Deleting the Else branch was not one exact Undo");
        p.Undo();Require(conditional.SequenceEqual(p.GetPackagePartBytes(One)),"Adding the Else branch was not one exact Undo");
    }
});
Check("True/False conditions are written in Storyline's native form, listed, edited, joined with Number conditions, summarized, previewed and undone exactly (round 75)",()=>
{
    const string triggerId="77777777-7777-4777-8777-7777777777a1",score="22222222-2222-4222-8222-222222222221",completed="33333333-3333-4333-8333-333333333331";
    StoryProject Fresh(){var block=NavTrigger(triggerId,"Gate","next").Replace("OnTimelineStart","OnEnd");var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(block))));AddSlide(p);return p;}
    StorySlide S(StoryProject p)=>p.Slides.Single(slide=>slide.PartName==One);
    XElement[] Conditions(StoryProject p)=>XDocument.Parse(Text(p,One)).Descendants().Single(element=>element.Name.LocalName=="condLst"&&element.Parent!.Name.LocalName=="trig").Elements().ToArray();
    bool Runs(StoryProject r){var session=new StoryPreviewSession(r,S(r));session.DrainEvents();session.Play();session.Advance(session.Snapshot.DurationMilliseconds);return session.DispatchStoredNumberEqualsRelativeActions().ActionsApplied==1&&session.Snapshot.SlidePartName==Two;}
    const string empty="00000000-0000-0000-0000-000000000000";
    // Completed starts false: "Completed = False" lets the jump run, "Completed = True" does not.
    foreach(var (value,runs) in new[]{(false,true),(true,false)})
    {
        var p=Fresh();var original=p.GetPackagePartBytes(One);
        Require(p.GetTrueFalseConditionVariables(S(p),triggerId) is [{ Name:"Completed", DefaultValue:false }]&&p.GetNumberEqualsConditionVariables(S(p),triggerId).All(variable=>variable.Name!="Completed")
            &&p.CanAddTrueFalseCondition(S(p),triggerId,completed)&&!p.CanAddTrueFalseCondition(S(p),triggerId,score),"Only the True/False variable was not offered for a True/False condition");
        var c=p.AddTrueFalseCondition(S(p),triggerId,completed,value);var x=Conditions(p).Single();
        Require(x.Attributes().Count()==13&&(string?)x.Attribute("g")==c.Id&&(string?)x.Attribute("op")=="eq"&&(string?)x.Attribute("boolVal")==(value?"True":"False")&&(string?)x.Attribute("varG")==completed
            &&(string?)x.Attribute("varG2")==empty&&(string?)x.Attribute("dataType")=="value"&&(string?)x.Attribute("floatVal1")=="0"&&(string?)x.Attribute("andOr")=="and"&&(string?)x.Attribute("lightBox")=="false"
            &&x.Elements().Single() is var state&&state.Name.LocalName=="shapeState"&&(string?)state.Attribute("shapeG")==empty,"The True/False condition was not written in Storyline's native form");
        var saved=Target();p.SaveCopy(saved);var r=StoryProject.Open(saved);
        Require(r.GetEditableNumberEqualsConditions(S(r)) is [var item]&&item.IsTrueFalse&&item.TrueFalseValue==value&&item.ConditionId==c.Id&&item.VariableName=="Completed"&&item.Display=="Gate: Completed = "+(value?"True":"False")
            &&r.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary=="Completed == "+(value?"true":"false"),"The True/False condition did not reopen as one listed condition with its summary");
        Require(r.GetPreviewNumberEqualsRelativeTriggerPlan() is [{ VariableName:"Completed" } rule]&&rule.TrueFalseValue==value&&Runs(r)==runs,$"The preview did not navigate exactly when Completed = {value}");
        p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One)),"Adding a True/False condition was not one exact Undo");
    }
    {
        var p=Fresh();var c=p.AddTrueFalseCondition(S(p),triggerId,completed,true);var one=p.GetPackagePartBytes(One);var oneText=Text(p,One);
        // Number-only edits refuse a True/False condition and change nothing.
        Reject(()=>p.UpdateNumberCondition(S(p),c.Id,StoryNumberComparison.Equal,1));Reject(()=>p.RetargetNumberEqualsCondition(S(p),c.Id,score));
        Require(!p.CanRetargetNumberEqualsCondition(S(p),c.Id,score)&&p.GetNumberEqualsConditionVariableChoices(S(p),c.Id).Count==0&&p.GetTrueFalseConditionVariableChoices(S(p),c.Id) is [{ Name:"Completed" }]
            &&one.SequenceEqual(p.GetPackagePartBytes(One)),"A Number-only edit touched a True/False condition");
        p.UpdateTrueFalseCondition(S(p),c.Id,completed,true);Require(one.SequenceEqual(p.GetPackagePartBytes(One)),"An unchanged True/False edit changed the source");
        p.UpdateTrueFalseCondition(S(p),c.Id,completed,false);
        Require(Text(p,One)==oneText.Replace("boolVal=\"True\"","boolVal=\"False\"",StringComparison.Ordinal),"Editing the value changed more than boolVal");
        p.Undo();Require(one.SequenceEqual(p.GetPackagePartBytes(One)),"Editing a True/False condition was not one exact Undo");
        // AND with a Number condition: Completed = True is false at the start, so the jump does not run.
        var n=p.AddNumberEqualsCondition(S(p),triggerId,score,3);
        Require(Conditions(p).Select(condition=>(string?)condition.Attribute("andOr")).SequenceEqual(new[]{"and","and"})&&p.GetEditableNumberEqualsConditions(S(p)).Select(item=>item.IsTrueFalse).SequenceEqual(new[]{true,false})
            &&p.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary=="Completed == true AND Score == 3","A True/False and a Number condition did not form one AND group");
        Require(p.GetPreviewNumberEqualsRelativeTriggerPlan() is [{ TrueFalseValue:true, AlsoRequired:[{ VariableName:"Score", TrueFalseValue:null }] }]&&!Runs(p),"The mixed AND group was not planned or evaluated");
        var grouped=p.GetPackagePartBytes(One);Reject(()=>p.AddTrueFalseCondition(S(p),triggerId,completed,true,StoryConditionJoin.Or));
        Require(grouped.SequenceEqual(p.GetPackagePartBytes(One))&&p.GetTrueFalseConditionVariables(S(p),triggerId,StoryConditionJoin.Or).Count==0,"An AND group took an OR condition");
        p.DeleteNumberEqualsCondition(S(p),c.Id);Require(Conditions(p) is [var left]&&(string?)left.Attribute("g")==n.Id&&(string?)left.Attribute("andOr")=="and","Deleting the True/False condition did not keep the Number condition");
        p.Undo();Require(grouped.SequenceEqual(p.GetPackagePartBytes(One)),"Deleting a True/False condition was not one exact Undo");
    }
    {
        // OR: Score = 4 is false at the start, Completed = False is true, so the jump runs.
        var p=Fresh();p.AddNumberEqualsCondition(S(p),triggerId,score,4);var c=p.AddTrueFalseCondition(S(p),triggerId,completed,false,StoryConditionJoin.Or);
        Require(Conditions(p).Select(condition=>(string?)condition.Attribute("andOr")).SequenceEqual(new[]{"and","or"})
            &&p.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary=="Score == 4 OR Completed == false"&&Runs(p),"The OR group with a True/False condition was not stored or evaluated");
        // Storyline leaves a stale floatVal1 on True/False conditions (seen in the corpus); that stays readable. A lower-case boolVal does not.
        var text=Text(p,One);
        var stale=Open(Plan((StoryName,VariableStory()),(One,text.Replace("floatVal1=\"0\" floatVal2=\"0\" boolVal=\"False\"","floatVal1=\"2\" floatVal2=\"0\" boolVal=\"False\"",StringComparison.Ordinal))));
        var lower=Open(Plan((StoryName,VariableStory()),(One,text.Replace("boolVal=\"False\" varG","boolVal=\"false\" varG",StringComparison.Ordinal))));
        var localized=Open(Plan((StoryName,VariableStory()),(One,text.Replace("name=\"Normal\" /></trigCond>","name=\"Normal\" /><localizedValue1 /></trigCond>",StringComparison.Ordinal))));
        Require(stale.GetEditableNumberEqualsConditions(stale.Slides.Single()).Count(item=>item.IsTrueFalse)==1&&lower.GetEditableNumberEqualsConditions(lower.Slides.Single()).Count==0
            &&Text(localized,One).Contains("<localizedValue1 />",StringComparison.Ordinal)&&localized.GetEditableNumberEqualsConditions(localized.Slides.Single()).Count==0,"The True/False source contract accepted or refused the wrong spellings");
    }
});
Check("Triggers and variable lists in Storyline 3.130's own saved form stay editable, and near misses stay read-only (round 76)",()=>
{
    // Storyline's own save (round 76 capture): every trigger gains copiedG = its owner's g, navigation data gains
    // NavigationIntent/NavigationState, a SeekTimeline, positiveCompletion and the random trio, the frame an actionG; the
    // variable list gains built-ins whose Text ones hold an empty <localizedValue/>.
    const string triggerId="77777777-7777-4777-8777-7777777777b1",completed="33333333-3333-4333-8333-333333333331",action="99999999-9999-4999-8999-99999999aa01";
    const string zero="00000000-0000-0000-0000-000000000000";
    const string builtIn="<var g='66666666-6666-4666-8666-666666666661' verG='66666666-6666-4666-8666-666666666662' name='Project.SlideTitle' dataType='text' val='' type='builtIn' propPath='_playerVars.projectSlideTitle' isRandom='false' randomMin='0' randomMax='0' defaultEmptyIfZero='false'><localizedValue /></var>";
    const string seek="<SeekTimeline target='"+zero+"' timeSeconds='0' cuePoint='-1' variableReference='false' useRelativeTime='false' relativeTime='NaN' modifyPlaybackState='false' playbackState='Play'/>";
    const string other="<other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' positiveCompletion='true' time='PT0S' cuePoint='0' useRandom='false' randomMin='0' randomMax='0'/>";
    string Native(string copied="one",string intent=" NavigationIntent='Next' NavigationState='Button'",string seekTimeline=seek,string operand=other)=>
        $"<trig g='{triggerId}' verG='77777777-7777-4777-8777-7777777777b2' name='Gate' type='user' edit='all' group='none' copiedG='{copied}'><data enabled='true' event='OnEnd' action='jumpToSlide' actSubType='next'{intent}>"
        +"<keyPress keys='None' case='false'/><slide showNav='false'/><scene/><shape setStateName='' setstateop='ass' stateInclude='all' statesNot='are' stateName=''><stateLst/><dropLst/><intersectLst/><stopIntersectLst/><hoverLst/></shape>"
        +$"<clickLst/><sldLayer/><video/><audio/>{operand}<interaction/>{seekTimeline}<frame actionG='{action}' restore='true'/></data><condLst/></trig>";
    StoryProject Make(string trigger,string variables=builtIn){var p=Open(Plan((StoryName,VariableStory(variables)),(One,TriggerSlide(trigger))));AddSlide(p);return p;}
    StorySlide S(StoryProject p)=>p.Slides.Single(slide=>slide.PartName==One);
    {
        var p=Make(Native());var original=p.GetPackagePartBytes(One);var story=p.GetPackagePartBytes(StoryName);
        Require(p.GetReorderableSlideTriggers(S(p)) is [{ Id:triggerId }]&&p.CanCreateVariable()&&p.GetTrueFalseConditionVariables(S(p),triggerId) is [{ Name:"Completed" }],
            "A trigger and variable list in Storyline's saved form were not editable");
        var c=p.AddTrueFalseCondition(S(p),triggerId,completed,false);
        Require(p.GetEditableNumberEqualsConditions(S(p)) is [{ IsTrueFalse:true, TrueFalseValue:false } item]&&item.ConditionId==c.Id
            &&Text(p,One).Contains("copiedG='one'",StringComparison.Ordinal)&&Text(p,One).Contains("NavigationIntent='Next'",StringComparison.Ordinal)
            &&p.GetPreviewNumberEqualsRelativeTriggerPlan() is [{ VariableName:"Completed", TrueFalseValue:false }],"The condition on a Storyline-saved trigger was not listed, kept or planned");
        // An Else keeps the actionG Storyline already gave the frame.
        var withCondition=p.GetPackagePartBytes(One);
        var made=p.SetTriggerElse(S(p),triggerId,p.GetTriggerElseChoices(S(p),triggerId).Single(choice=>choice.Kind==StoryPreviewClickJumpKind.Next));
        var data=XDocument.Parse(Text(p,One)).Descendants().Single(element=>element.Name.LocalName=="trig").Element("data")!;
        Require(data.Elements().Select(element=>element.Name.LocalName).TakeLast(3).SequenceEqual(new[]{"SeekTimeline","elseTrigger","frame"})
            &&(string?)data.Elements().Last().Attribute("actionG")==action&&p.GetTriggerElse(S(p),triggerId)?.ElseTriggerId==made.ElseTriggerId,"The Else branch did not keep Storyline's frame actionG");
        p.Undo();Require(withCondition.SequenceEqual(p.GetPackagePartBytes(One)),"Adding an Else was not one exact Undo");
        p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One)),"Adding the condition was not one exact Undo");
        var created=p.CreateVariable(new() { Name="Attempts", Type=StoryVariableType.Number, DefaultValue="0" });
        Require(created.Name=="Attempts"&&Text(p,StoryName).Contains("<localizedValue />",StringComparison.Ordinal),"A variable could not be added beside Storyline's built-ins");
        p.Undo();Require(story.SequenceEqual(p.GetPackagePartBytes(StoryName)),"Creating a variable was not one exact Undo");
    }
    // Near misses stay read-only: each one leaves no condition variables to offer.
    var misses=new (string Why,StoryProject Project)[]
    {
        ("copiedG of another owner",Make(Native(copied:"two"))),
        ("an intent without a state",Make(Native(intent:" NavigationIntent='Next'"))),
        ("an unknown state",Make(Native(intent:" NavigationIntent='Next' NavigationState='Gesture'"))),
        ("a SeekTimeline that changes playback",Make(Native(seekTimeline:seek.Replace("modifyPlaybackState='false'","modifyPlaybackState='true'",StringComparison.Ordinal)))),
        ("a delayed jump",Make(Native(operand:other.Replace("time='PT0S'","time='PT2S'",StringComparison.Ordinal)))),
        ("a localizedValue with text",Make(Native(),builtIn.Replace("<localizedValue />","<localizedValue>Title</localizedValue>",StringComparison.Ordinal))),
        ("a localizedValue on a user variable",Make(Native(),builtIn.Replace("type='builtIn'","type='user'",StringComparison.Ordinal))),
    };
    foreach(var (why,project) in misses)
        Require(project.GetTrueFalseConditionVariables(S(project),triggerId).Count==0&&project.GetNumberEqualsConditionVariables(S(project),triggerId).Count==0,$"A trigger with {why} was offered conditions");
    Require(!misses[^2].Project.CanCreateVariable()&&!misses[^1].Project.CanCreateVariable(),"A variable list with an unmapped localizedValue took a new variable");
});

Check("Change state click actions name the target object in setStateG, as every corpus action does: read, listed, offered, written and run, including a character's states and a Hidden object's built-in Normal, and near misses are not (round 81)",()=>
{
    // Round 81 (survey-r81.py: 199 of 199 corpus Change state actions): shape/@setStateG is the target object's id and
    // @setStateName one of its states; an object without stored states is only ever set to Normal (multiple_dots shows its
    // Hidden pictures that way). Round 52 had read setStateG as a state element's id.
    const string face="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb8101", ghost="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb8102", go="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb8103";
    const string happyState="efef0000-efef-4efe-8efe-efefefef8102";
    string StateTrig(string id,string target,string state)=>$"<trig g='{id}' verG='{id.Replace("cdcd","dcdc")}' name='' type='user' edit='all' group='none' copiedG='{go}'><data enabled='true' event='OnClick' action='changeShapeState' actSubType='next'>"
        +"<keyPress keys='None' case='false' /><slide showNav='false' /><scene />"
        +$"<shape setStateG='{target}' setStateName='{state}' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><hoverLst /></shape>"
        +"<clickLst /><sldLayer /><video /><audio /><other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0'>"
        +"<browserOptions action='new' ctrls='def' wndSz='def'><custWndSz w='800' h='600' /></browserOptions></other><interaction /><frame restore='true' /></data><condLst /></trig>";
    string Slide(string triggers)=>First.Replace("</shapeLst>",
        $"<roundRect g='{face}' name='Face' zOrder='2' initState='Normal'><loc l='300' t='100' r='450' b='150'/><trigLst/><stateLst><charState g='efef0000-efef-4efe-8efe-efefefef8101' name='Normal'/><charState g='{happyState}' name='Happy'/></stateLst></roundRect>"
        +$"<roundRect g='{ghost}' name='Ghost' zOrder='3' initState='Hidden'><loc l='300' t='200' r='450' b='250'/><trigLst/></roundRect>"
        +$"<roundRect g='{go}' name='Go' zOrder='4'><loc l='300' t='300' r='450' b='350'/><trigLst>{triggers}</trigLst></roundRect>"
        +"<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb8104' name='Other' zOrder='5'><loc l='500' t='300' r='650' b='350'/><trigLst/></roundRect></shapeLst>");
    var native=StateTrig("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8101",face,"Happy")+StateTrig("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8102",ghost,"Normal");
    var p=Open(Plan((StoryName,VariableStory()),(One,Slide(native))));var original=p.GetPackagePartBytes(One);
    StoryObject O(string name)=>p.Slides.Single().Objects.Single(item=>item.Name==name);
    Require(p.GetObjectNumberActions(O("Go")) is [{ Display:"Change Face to Happy", IsEditable:true }, { Display:"Change Ghost to Normal", IsEditable:true }]
        &&p.GetPreviewObjectClickOwners().Single(owner=>owner.ObjectName=="Go") is { NotRunActions.Count:0, StateChanges:[{ TargetName:"Face", StateName:"Happy" }, { TargetName:"Ghost", StateName:"Normal" }] },
        "The native Change state actions were not listed or found by the preview: "+string.Join(" | ",p.GetObjectNumberActions(O("Go")).Select(item=>item.Display)));
    var session=new StoryPreviewSession(p);
    Require(!session.IsObjectReachable(O("Ghost"))&&session.ObjectStates.Any(item=>item.ObjectName=="Ghost"&&item.State=="Hidden"),"The Hidden Ghost was reachable or not tracked before the click");
    Require(session.TryObserveObjectActivation(O("Go"),StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { StateChanges.Count:2 }
        &&session.ObjectStates.Single(item=>item.ObjectName=="Face").State=="Happy"&&session.ObjectStates.Single(item=>item.ObjectName=="Ghost").State=="Normal"&&session.IsObjectReachable(O("Ghost")),
        "The click did not set Face to Happy and show Ghost");
    var offered=p.GetObjectStateChoices(O("Other"));
    Require(offered.Select(item=>item.Display).SequenceEqual(new[]{"Change Face to Normal","Change Face to Happy","Change Ghost to Normal"})&&offered[1].TargetObjectId==face&&offered[1].StateId==happyState
        &&p.GetObjectStateChoices(O("Go")).Select(item=>item.Display).SequenceEqual(new[]{"Change Face to Normal"}),"The offered states were wrong: "+string.Join(" | ",offered));
    var created=p.CreateObjectStateChangeAction(O("Other"),offered[1]);
    Require(Text(p,One).Contains($"<shape setStateG=\"{face}\" setStateName=\"Happy\" stateInclude=\"all\" statesNot=\"are\" stateName=\"\"><stateLst /><dropLst /><hoverLst /></shape>",StringComparison.Ordinal)
        &&p.GetObjectNumberActions(O("Other")) is [{ Display:"Change Face to Happy", TriggerId:var listed }]&&listed==created,"The created action did not name Face by its object id");
    p.UpdateObjectStateChangeAction(O("Other"),created,p.GetObjectStateChoices(O("Other"),created).Single(item=>item.TargetName=="Ghost"));
    Require(p.GetObjectNumberActions(O("Other")) is [{ Display:"Change Ghost to Normal" }]&&Text(p,One).Contains($"setStateG=\"{ghost}\" setStateName=\"Normal\"",StringComparison.Ordinal),"Editing did not retarget the action to Ghost");
    p.Undo();p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Undo did not restore the exact slide");
    foreach(var (label,miss) in new[]{
        ("round 52's state element id",StateTrig("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8103",happyState,"Happy")),
        ("a state the object does not have",StateTrig("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8104",face,"Sad")),
        ("a built-in state other than Normal on an object without states",StateTrig("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8105",ghost,"Hidden")),
        ("an object that is not on the slide",StateTrig("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8106","bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb8199","Normal"))})
    {
        var missed=Open(Plan((StoryName,VariableStory()),(One,Slide(miss))));
        Require(missed.GetObjectNumberActions(missed.Slides.Single().Objects.Single(item=>item.Name=="Go")).All(item=>item.StateName==null)
            &&missed.GetPreviewObjectClickOwners().All(owner=>owner.StateChanges is not { Count:>0 }),"A Change state naming "+label+" was read as native");
    }
    // Storyline 3.130's own save of these actions (r81cap: all 40 multiple_dots actions after its upgrade): navigation
    // attributes, setstateop='ass' on the shape, positiveCompletion and the random trio at defaults, a no-op SeekTimeline.
    string Saved130(string trigger,string setStateOp="ass",string seek="00000000-0000-0000-0000-000000000000")=>trigger
        .Replace("actSubType='next'>","actSubType='next' NavigationIntent='Unspecified' NavigationState='None'>")
        .Replace(" stateInclude='all'",$" setstateop='{setStateOp}' stateInclude='all'")
        .Replace("time='PT0S' cuePoint='0'>","positiveCompletion='true' time='PT0S' cuePoint='0' useRandom='false' randomMin='0' randomMax='0'>")
        .Replace("<frame restore='true' />",$"<SeekTimeline target='{seek}' timeSeconds='0' cuePoint='-1' variableReference='false' useRelativeTime='false' relativeTime='NaN' modifyPlaybackState='false' playbackState='Play' /><frame restore='true' />");
    var saved=Open(Plan((StoryName,VariableStory()),(One,Slide(Saved130(StateTrig("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8107",face,"Happy"))))));
    Require(Text(saved,One).Contains("setstateop='ass'",StringComparison.Ordinal)&&Text(saved,One).Contains("<SeekTimeline",StringComparison.Ordinal)
        &&saved.GetObjectNumberActions(saved.Slides.Single().Objects.Single(item=>item.Name=="Go")) is [{ Display:"Change Face to Happy", IsEditable:true }]
        &&saved.GetPreviewObjectClickOwners().Single(owner=>owner.ObjectName=="Go") is { StateChanges:[{ TargetName:"Face", StateName:"Happy" }] },"Storyline 3.130's saved Change state was not read as native");
    foreach(var (label,miss) in new[]{ ("another setstateop",Saved130(StateTrig("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8108",face,"Happy"),"tgl")),
        ("a real seek",Saved130(StateTrig("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8109",face,"Happy"),seek:"cccccccc-cccc-4ccc-8ccc-cccccccc8109")) })
    {
        var missed=Open(Plan((StoryName,VariableStory()),(One,Slide(miss))));
        Require(missed.GetPreviewObjectClickOwners().All(owner=>owner.StateChanges is not { Count:>0 }),"A 3.130 Change state with "+label+" was read as native");
    }
});

Check("The preview runs a layer's own timeline-end actions: the clock plays past the base end while the layer plays, Hide this layer hides it, the first jump whose condition holds wins, a seek past the end runs nothing, and near misses are not read (round 83)",()=>
{
    // Round 83: the dice game's six layers each end with Hide this layer and then 47 jumps, each conditioned on a Number
    // equals (282 corpus jumps), stored with leftover operand fields (time='PT2S' on jumps; varG, op and dblVal on hides).
    var dir=Path.Combine(Path.GetTempPath(),"sc-layerend-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        StoryProject Build(Func<XElement,XNamespace,string,string,bool>? spoil=null,bool elseBranch=false)
        {
            var p=StoryProject.CreateNew(Path.Combine(dir,"course-"+Guid.NewGuid().ToString("N")+".story"),new());var part=p.Slides[0].PartName;
            foreach(var name in new[]{"Branch A","Branch B"}) p.CreateBlankSlide(p.Scenes.First(scene=>scene.Slides.Any(slide=>slide.PartName==part)),new(){Name=name});
            p.CreateVariable(new StoryNewVariableOptions{Name="Roll",Type=StoryVariableType.Number,DefaultValue="5"});
            StorySlide S()=>p.Slides.Single(slide=>slide.PartName==part);StorySlide Named(string name)=>p.Slides.Single(slide=>slide.Name==name);
            var L=p.CreateLayer(S(),new StoryNewLayerOptions{Name="Dispatch",DurationMilliseconds=2000}).Id;
            p.CreateObject(S(),new(){Type=StoryNewObjectType.Rectangle,Name="Open",Text="Open",X=40,Y=40,Width=200,Height=80});
            p.CreateObject(S(),new(){Type=StoryNewObjectType.Rectangle,Name="Set",Text="Set",X=40,Y=200,Width=200,Height=80});
            StoryObject Base(string name)=>S().Objects.Single(item=>item.Name==name);
            p.CreateObjectShowLayerAction(Base("Open"),p.GetObjectLayerChoices(Base("Open")).Single());
            p.CreateObjectNumberAction(Base("Set"),"Roll",StoryNumberOperation.Assign,2);
            var a1=p.CreateSpecificSlideTrigger(S(),Named("Branch A"),L);var b2=p.CreateSpecificSlideTrigger(S(),Named("Branch B"),L);var a2=p.CreateSpecificSlideTrigger(S(),Named("Branch A"),L);
            var roll=p.GetNumberEqualsConditionVariables(S(),a1.Id).Single(v=>v.Name=="Roll").Id;
            p.AddNumberEqualsCondition(S(),a1.Id,roll,1);p.AddNumberEqualsCondition(S(),b2.Id,roll,2);p.AddNumberEqualsCondition(S(),a2.Id,roll,2);
            if(elseBranch) p.SetTriggerElse(S(),b2.Id,p.GetTriggerElseChoices(S(),b2.Id).First(choice=>choice.DestinationSlideName=="Branch A"));
            // The dice game's spelling: a native Hide this layer first, with the leftover operand fields, and time='PT2S' on a jump.
            var xml=XDocument.Parse(Text(p,part));var ns=xml.Root!.Name.Namespace;
            var list=xml.Root!.Element(ns+"sldLayerLst")!.Elements(ns+"sldLayer").Single(layer=>((string?)layer.Attribute("g")??"").Equals(L,StringComparison.OrdinalIgnoreCase)).Element(ns+"trigLst")!;
            var jump=list.Elements().Single(trigger=>trigger.Attribute("g")!.Value==b2.Id);
            var hide=new XElement(list.Elements().Single(trigger=>trigger.Attribute("g")!.Value==a1.Id));
            hide.SetAttributeValue("g","abab0000-abab-4bab-8bab-abababab0831");hide.SetAttributeValue("verG","abab0000-abab-4bab-8bab-abababab0832");hide.Element(ns+"condLst")!.RemoveNodes();
            var data=hide.Element(ns+"data")!;data.SetAttributeValue("action","hideSubSlide");data.SetAttributeValue("actSubType","me");
            data.Element(ns+"slide")!.Attribute("jumpG")?.Remove();data.Element(ns+"sldLayer")!.RemoveAttributes();
            var other=data.Element(ns+"other")!;other.SetAttributeValue("varG",roll);other.SetAttributeValue("op","add");other.SetAttributeValue("dblVal","1");
            jump.Element(ns+"data")!.Element(ns+"other")!.SetAttributeValue("time","PT2S");
            list.AddFirst(hide);
            if(spoil!=null) Require(spoil(list,ns,b2.Id,L),"The near miss did not apply");
            p.ApplyPackageChanges(Plan((part,xml.Declaration+xml.ToString(SaveOptions.DisableFormatting))),Plan(),Array.Empty<string>());
            return p;
        }
        var p=Build();var part=p.Slides[0].PartName;string PartOf(string name)=>p.Slides.Single(slide=>slide.Name==name).PartName;
        StoryObject Base(string name)=>p.Slides.Single(slide=>slide.PartName==part).Objects.Single(item=>item.Name==name);
        var before=p.GetPackagePartBytes(part);
        var layer=p.GetPreviewLayers().Single(item=>item.LayerName=="Dispatch");
        Require(layer is { DurationMilliseconds:2000, NotRunActions.Count:0 }&&layer.EndActions is [
                { Kind:StoryPreviewLayerEndKind.HideLayer, Order:0, Conditions:null },
                { Kind:StoryPreviewLayerEndKind.Jump, Order:1, JumpKind:StoryPreviewClickJumpKind.Slide, DestinationSlideName:"Branch A", Conditions:[{ VariableName:"Roll", Literal:1 }] },
                { Kind:StoryPreviewLayerEndKind.Jump, Order:2, DestinationSlideName:"Branch B", Conditions:[{ VariableName:"Roll", Literal:2 }] },
                { Kind:StoryPreviewLayerEndKind.Jump, Order:3, DestinationSlideName:"Branch A", Conditions:[{ VariableName:"Roll", Literal:2 }] }],
            "The layer's end actions were not read in order with their conditions: "+string.Join(" | ",layer.EndActions??[])+" notRun "+string.Join(",",layer.NotRunActions));
        Require(before.SequenceEqual(p.GetPackagePartBytes(part)),"Reading the layer's end actions changed the slide");
        bool Click(StoryPreviewSession session,string name)=>session.TryObserveObjectActivation(Base(name),StoryPreviewObjectActivationSource.MousePrimary,true,true)&&session.DispatchStoredObjectNumberAdds() is { ObservationsDrained:>0 };
        var session=new StoryPreviewSession(p);session.DrainEvents();var end=session.Snapshot.DurationMilliseconds;
        // Shown 1 s before the base end, the 2 s layer keeps the clock running 1 s past it; no jump holds (Roll is 5), so it only hides.
        session.Seek(end-1000);Require(Click(session,"Open")&&session.VisibleLayers is [{ LayerName:"Dispatch" }],"The click did not show the layer");
        session.Play();session.Advance(5000);
        Require(session.Snapshot.ElapsedMilliseconds==end+1000&&!session.Snapshot.IsPlaying&&session.PendingLayerEndCount==1
            &&session.DrainEvents().Count(item=>item.Kind==StoryPreviewEventKind.TimelineEnd)==1,"The clock did not run to the layer's end past the base end, or the ends were not queued once each");
        Require(session.DispatchLayerTimelineEnds() is [{ LayerName:"Dispatch", Hidden:true, Jump:null }]&&session.VisibleLayers.Count==0&&session.Snapshot.SlidePartName==part
            &&session.DispatchLayerTimelineEnds().Count==0,"Hide this layer did not run alone when no jump condition held, or ran twice");
        // A seek past the layer's end runs nothing; shown again, it ends again.
        session.Seek(0);Require(Click(session,"Open"),"The layer was not shown again");session.Seek(2500);session.Play();session.Advance(100);
        Require(session.PendingLayerEndCount==0&&session.DispatchLayerTimelineEnds().Count==0&&session.VisibleLayers.Count==1,"A seek past the layer's end ran its end actions");
        // With Roll set to 2 the first true jump (Branch B) wins over the later one, after the hide.
        session.Seek(0);Require(Click(session,"Set")&&Click(session,"Open"),"The Set or Open click did not run");session.Play();session.Advance(2000);
        Require(session.PendingLayerEndCount==1&&session.DispatchLayerTimelineEnds() is [{ Hidden:true, Jump:{ DestinationSlideName:"Branch B", Order:2 } }]
            &&session.Snapshot.SlidePartName==PartOf("Branch B"),"The first jump whose condition held did not win: "+session.Snapshot.SlidePartName);
        // Near misses: script in the jump's operand, an Else branch, a hide naming another layer, a disabled jump.
        foreach(var (why,spoil,elseBranch) in new (string,Func<XElement,XNamespace,string,string,bool>?,bool)[]{
            ("script in the operand",(list,ns,id,L)=>{list.Elements().Single(t=>t.Attribute("g")!.Value==id).Element(ns+"data")!.Element(ns+"other")!.SetAttributeValue("js","alert(1)");return true;},false),
            ("an Else branch",null,true),
            ("a disabled trigger",(list,ns,id,L)=>{list.Elements().Single(t=>t.Attribute("g")!.Value==id).Element(ns+"data")!.SetAttributeValue("enabled","false");return true;},false),
            ("a hide naming another layer",(list,ns,id,L)=>{list.Elements().First().Element(ns+"data")!.Element(ns+"sldLayer")!.SetAttributeValue("hideG","abab0000-abab-4bab-8bab-abababab0839");return true;},false)})
        {
            var q=Build(spoil,elseBranch);var ends=q.GetPreviewLayers().Single(item=>item.LayerName=="Dispatch").EndActions??[];
            var expected=why=="a hide naming another layer"?ends.Count==3&&ends.All(item=>item.Kind==StoryPreviewLayerEndKind.Jump)
                :ends.Count==3&&ends.All(item=>item.DestinationSlideName!="Branch B");
            Require(expected,"A layer end action with "+why+" was read: "+string.Join(" | ",ends));
        }
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
});

Check("Conditions and Else on a slide list that mixes navigation with other trigger kinds, Storyline's leftover watch and state-test fields, and older variable records: listed, edited and undone exactly, the other triggers untouched, and near misses read-only (round 87)",()=>
{
    // Round 87 (survey-r87*.py): the 14 corpus slides whose own list holds a conditional jump all mix it with show layer,
    // change state, adjust variable or submit triggers; each jump's data keeps varChangeG, 7 of the conditions keep a former
    // object-state test in varG2 and shapeState, and both courses store variables in the older 7-attribute form.
    const string jump="87878787-8787-4787-8787-8787878787a1",before="87878787-8787-4787-8787-8787878787b1",after="87878787-8787-4787-8787-8787878787c1";
    const string position="87878787-8787-4787-8787-8787878787d1",stale="87878787-8787-4787-8787-8787878787e1",condition="87878787-8787-4787-8787-8787878787f1";
    const string score="22222222-2222-4222-8222-222222222221",completed="33333333-3333-4333-8333-333333333331";
    string Older(string extra="")=>$"<var g='{position}' verG='87878787-8787-4787-8787-8787878787d2' name='PiecePosition' dataType='num' val='0' type='user' propPath=''{extra}/>";
    string Passenger(string id,string action,string type="user")=>$"<trig g='{id}' verG='{id.Replace("8787878787","7878787878")}' name='' type='{type}' edit='all' group='none'><data enabled='true' event='OnStart' action='{action}' actSubType='spec'><sldLayer showG='{stale}'/><other varChangeG='{position}'/></data><condLst/></trig>";
    string Condition(string g2=stale,string shape=stale,string state="Normal")=>$"<trigCond g='{condition}' verG='87878787-8787-4787-8787-8787878787f2' lightBox='false' op='gte' strVal1='' strVal2='' floatVal1='44' floatVal2='0' boolVal='' varG='{position}' varG2='{g2}' dataType='value' andOr='and'><shapeState shapeG='{shape}' op='eq' name='{state}' /></trigCond>";
    string Jump(string watch=position,string condition_="")=>$"<trig g='{jump}' verG='87878787-8787-4787-8787-8787878787a2' name='Win' type='user' edit='all' group='none'><data enabled='true' event='OnClick' action='jumpToSlide' actSubType='next' NavigationIntent='Unspecified' NavigationState='None'>"
        +"<keyPress keys='None' case='false' /><slide showNav='false' /><scene /><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><intersectLst /><stopIntersectLst /><hoverLst /></shape>"
        +$"<clickLst /><sldLayer /><video /><audio /><other open='' email='' js='' varChangeG='{watch}' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='' time='PT0S' cuePoint='0' /><interaction /><frame actionG='87878787-8787-4787-8787-8787878787a3' restore='true' /></data>"
        +$"<condLst>{(condition_.Length>0?condition_:Condition())}</condLst></trig>";
    StoryProject Make(string? jumpTrigger=null,string passenger="user",string variable="")=>
        Open(Plan((StoryName,VariableStory(variable.Length>0?variable:Older())),(One,TriggerSlide(Passenger(before,"showSubSlide",passenger)+(jumpTrigger??Jump())+Passenger(after,"adjustVar")))));
    StorySlide S(StoryProject p)=>p.Slides.Single(slide=>slide.PartName==One);
    string Others(StoryProject p)=>string.Concat(XDocument.Parse(Text(p,One)).Descendants().Where(element=>element.Name.LocalName=="trig"&&(string?)element.Attribute("g")!=jump).Select(element=>element.ToString(SaveOptions.DisableFormatting)));
    {
        var p=Make();AddSlide(p);var original=p.GetPackagePartBytes(One);var others=Others(p);
        Require(p.GetEditableNumberEqualsConditions(S(p)) is [{ IsNumber:true, VariableName:"PiecePosition", Literal:44, Operator:StoryNumberComparison.GreaterOrEqual } item]&&item.ConditionId==condition,
            "The conditional jump in a mixed list, with Storyline's leftovers and an older variable record, was not listed");
        Require(p.GetReorderableSlideTriggers(S(p)).Count==0,"A mixed list was offered for reordering");
        p.UpdateNumberCondition(S(p),condition,StoryNumberComparison.GreaterOrEqual,45);var edited=p.GetPackagePartBytes(One);
        Require(p.GetEditableNumberEqualsConditions(S(p)) is [{ Literal:45 }]&&Others(p)==others&&Text(p,One).Contains($"varChangeG='{position}'",StringComparison.Ordinal)
            &&Text(p,One).Contains($"varG2='{stale}'",StringComparison.Ordinal)&&Text(p,One).Contains($"<shapeState shapeG='{stale}'",StringComparison.Ordinal),
            "Editing the literal changed another trigger or dropped Storyline's leftover fields");
        Require(p.GetVariableComparisonChoices(S(p),condition).Count==0,"A condition with a former state test was offered a variable comparison");
        try{p.UpdateVariableComparisonCondition(S(p),condition,position,score,"gte");throw new InvalidDataException("A condition with a former state test became a variable comparison");}catch(NotSupportedException){}
        Require(edited.SequenceEqual(p.GetPackagePartBytes(One)),"A refused comparison changed the slide");
        var tf=p.AddTrueFalseCondition(S(p),jump,completed,true);
        var made=p.SetTriggerElse(S(p),jump,p.GetTriggerElseChoices(S(p),jump).Single(choice=>choice.Kind==StoryPreviewClickJumpKind.Next));
        Require(p.GetEditableNumberEqualsConditions(S(p)).Count==2&&p.GetTriggerElse(S(p),jump)?.ElseTriggerId==made.ElseTriggerId&&Others(p)==others,
            "Adding a condition or an Else in a mixed list failed or changed another trigger");
        p.Undo();p.Undo();Require(edited.SequenceEqual(p.GetPackagePartBytes(One)),"The added condition and Else were not exact Undo steps");
        p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One)),"The literal edit was not one exact Undo");
        Require(tf.Id.Length>0,"The True/False condition had no identity");
    }
    // Near misses: each leaves the mixed list's condition unlisted and offers no new condition.
    var misses=new (string Why,StoryProject Project)[]
    {
        ("a non-user trigger beside the jump",Make(passenger:"system")),
        ("a watch that is not an identity",Make(Jump(watch:"position"))),
        ("a zero watch",Make(Jump(watch:"00000000-0000-0000-0000-000000000000"))),
        ("a state test naming another object than varG2",Make(Jump(condition_:Condition(shape:"87878787-8787-4787-8787-8787878787e9")))),
        ("a state test for a state other than Normal",Make(Jump(condition_:Condition(state:"Hit")))),
        ("a stale varG2 equal to the variable",Make(Jump(condition_:Condition(g2:position,shape:position)))),
        ("an older variable with random bounds",Make(variable:Older(" randomMin='0'"))),
        ("an older variable with a non-empty propPath",Make(variable:Older().Replace("propPath=''","propPath='x'",StringComparison.Ordinal))),
    };
    foreach(var (why,project) in misses)
        Require(project.GetEditableNumberEqualsConditions(project.Slides.Single(slide=>slide.PartName==One)).Count==0
            &&project.GetTrueFalseConditionVariables(project.Slides.Single(slide=>slide.PartName==One),jump).Count==0,$"A mixed list with {why} was editable");
});

Check("Play resumes a layer that still plays past the base timeline's end after a pause, and is not offered while playing or once every timeline has ended (round 90)",()=>
{
    // Round 84 left Play disabled past the base end: a layer shown near the end and paused there could not be resumed.
    var dir=Path.Combine(Path.GetTempPath(),"sc-resume-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        var p=StoryProject.CreateNew(Path.Combine(dir,"course.story"),new());var part=p.Slides[0].PartName;StorySlide S()=>p.Slides.Single(slide=>slide.PartName==part);
        var layer=p.CreateLayer(S(),new StoryNewLayerOptions{Name="Long",DurationMilliseconds=3000}).Id;
        var session=new StoryPreviewSession(p);session.DrainEvents();var end=session.Snapshot.DurationMilliseconds;
        Require(session.CanPlay,"A new session did not offer Play");
        session.Play();Require(!session.CanPlay,"Play was offered while playing");
        session.Pause();session.Seek(end-1000);Require(session.TryShowLayerByHand(layer)!=null&&session.CanPlay,"The layer was not shown before the base end");
        session.Play();session.Advance(1500);
        Require(session.Snapshot is { IsPlaying:true } snap&&snap.ElapsedMilliseconds==end+500,"The clock did not run past the base end while the layer played");
        session.Pause();
        Require(session.CanPlay&&!session.Snapshot.IsPlaying,"Play was not offered while paused past the base end with the layer still playing");
        session.Play();session.Advance(5000);
        Require(session.Snapshot.ElapsedMilliseconds==end+2000&&!session.Snapshot.IsPlaying&&session.PendingLayerEndCount==1&&!session.CanPlay,
            "The resumed layer did not play to its end, or Play stayed offered after it");
        // Without a layer, the clock at the base end offers no Play.
        var plain=new StoryPreviewSession(p);plain.Seek(end);Require(!plain.CanPlay,"Play was offered at the base end with nothing left to play");
    }
    finally { Directory.Delete(dir,true); }
});

Check("The preview runs a slide's own \"when variable changes\" Change state actions, with conditions, after a slide start, a click or a value set by hand changes the watched variable; an unchanged value runs nothing, near misses are not run, and the project is unchanged (round 89)",()=>
{
    // Round 89 (survey-r89*.py): the dice game's Board moves its piece picture to the square PiecePosition names and shows
    // the die face RandomNumber names, by 50 "when variable changes" Change state triggers on its own list; the 44
    // PiecePosition conditions keep a leftover strVal1 ("Blue") on their Number comparison.
    const string cellA="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb8901", cellB="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb8902";
    const string empty="00000000-0000-0000-0000-000000000000", score="22222222-2222-4222-8222-222222222221", done="33333333-3333-4333-8333-333333333331";
    string VarChange(string id,string target,string state,string watched,string conditions,string enabled="true",string action="changeShapeState")=>
        $"<trig g='{id}' verG='{id.Replace("cdcd","dcdc")}' name='' type='user' edit='all' group='none' copiedG='cccccccc-cccc-4ccc-8ccc-ccccccccccc9'>"
        +$"<data enabled='{enabled}' event='OnVariableValueChange' action='{action}' actSubType='next'><keyPress keys='None' case='false' /><slide showNav='false' /><scene />"
        +$"<shape setStateG='{target}' setStateName='{state}' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><hoverLst /></shape><clickLst /><sldLayer /><video /><audio />"
        +$"<other open='' email='' js='' varChangeG='{watched}' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0' /><interaction /><frame restore='true' /></data>"
        +$"<condLst>{conditions}</condLst></trig>";
    string Cond(string g,string variable,string literal,string strVal1="",string boolVal="")=>$"<trigCond g='{g}' verG='{g.Replace("cdcd","dcdc")}' lightBox='false' op='eq' strVal1='{strVal1}' strVal2='' floatVal1='{literal}' floatVal2='0' boolVal='{boolVal}' varG='{variable}' varG2='{empty}' dataType='value' andOr='and'><shapeState shapeG='{empty}' op='eq' name='Normal' /></trigCond>";
    string Cell(string id,string name,string triggers)=>$"<roundRect g='{id}' name='{name}' zOrder='2' initState='Normal'><loc l='300' t='100' r='450' b='150'/><trigLst>{triggers}</trigLst><stateLst>"
        +$"<state g='{id[..^4]}e{id[^2..]}1' name='Normal'/><state g='{id[..^4]}e{id[^2..]}2' name='Hit'/><state g='{id[..^4]}e{id[^2..]}3' name='Miss'/></stateLst></roundRect>";
    StoryProject Course(string slideTriggers,string bTriggers="")
    {
        var slide=First.Replace("</shapeLst>",Cell(cellA,"Cell A","")+Cell(cellB,"Cell B",bTriggers)+"</shapeLst>").Replace("<opaque",$"<trigLst>{slideTriggers}</trigLst><opaque");
        var q=Open(Plan((StoryName,VariableStory()),(One,slide)));AddSlide(q);var saved=Target();q.SaveCopy(saved);return StoryProject.Open(saved);
    }
    // When Score changes: Cell A is Hit at 4 (with the leftover strVal1) and Miss at 5; when Completed changes: Normal once True.
    var hit=VarChange("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8901",cellA,"Hit",score,Cond("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8911",score,"4","Blue"));
    var miss=VarChange("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8902",cellA,"Miss",score,Cond("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8912",score,"5"));
    var normal=VarChange("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8903",cellA,"Normal",done,Cond("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8913",done,"0",boolVal:"True"));
    var start=NativeStartTrigger("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8921","cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8922","add","1");
    var click=NativeStartTrigger("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8931","cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8932","add","1").Replace("event='OnStart'","event='OnClick'");
    {
        var p=Course(start+hit+miss+normal,click);var before=p.GetPackagePartBytes(One);var beforeStory=p.GetPackagePartBytes(StoryName);
        Require(p.GetPreviewVariableChangeStateChanges() is [{ SlidePartName:One, VariableName:"Score", Change:{ TargetName:"Cell A", StateName:"Hit", Order:1 }, Conditions:[{ VariableName:"Score", Literal:4 }] },
            { VariableName:"Score", Change.StateName:"Miss" }, { VariableName:"Completed", Change.StateName:"Normal", Conditions:[{ TrueFalseValue:true }] }],
            "The \"when variable changes\" Change state actions were not read in source order with their conditions");
        var slideOne=p.Slides.Single(slide=>slide.PartName==One);
        var session=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==Two)){ RunStoredSlideStartActions=true };
        Require(session.StoredVariableChangeStateChangeCount==3,"The session did not capture the actions");
        string StateA()=>session.ObjectStates.Single(item=>item.ObjectName=="Cell A").State;
        // Slide start: Add 1 makes Score 4, so Cell A becomes Hit, reported with the start's state changes.
        session.NavigateTo(slideOne);
        Require(session.DrainSlideStartResults() is [{ Changes:[{ Value:4 }], StateChanges:[{ ObjectName:"Cell A", PreviousState:"Normal", State:"Hit" }] }]&&StateA()=="Hit"&&session.PendingVariableChangeResults==0,
            "The slide start's change of Score did not run its \"when variable changes\" action");
        // A click: Add 1 makes Score 5, so Cell A becomes Miss.
        Require(session.TryObserveObjectActivation(slideOne.Objects.Single(item=>item.Name=="Cell B"),StoryPreviewObjectActivationSource.MousePrimary,true,true),"Cell B was not activated");
        var clicked=session.DispatchStoredObjectNumberAdds();
        Require(clicked.Changes is [{ Value:5 }]&&StateA()=="Miss"&&session.DrainVariableChangeResults() is [{ VariableNames:["Score"], StateChanges:[{ PreviousState:"Hit", State:"Miss" }] }],
            "The click's change of Score did not run its \"when variable changes\" action: "+StateA());
        // By hand: Completed True makes Cell A Normal; Score 4 makes it Hit; Score 4 again runs nothing.
        Require(session.TrySetVariableByHand("Completed","True")!=null&&StateA()=="Normal"&&session.DrainVariableChangeResults() is [{ VariableNames:["Completed"] }],"Setting Completed by hand did not run its action");
        Require(session.TrySetVariableByHand("Score","4")!=null&&StateA()=="Hit"&&session.PendingVariableChangeResults==1,"Setting Score by hand did not run its action");
        session.DrainVariableChangeResults();
        Require(session.TrySetVariableByHand("Score","4")!=null&&StateA()=="Hit"&&session.PendingVariableChangeResults==0,"Setting Score to its own value ran an action");
        // Score 7 changes the variable, but no condition holds: no state changes and nothing recorded.
        Require(session.TrySetVariableByHand("Score","7")!=null&&StateA()=="Hit"&&session.PendingVariableChangeResults==0,"A change no condition matches recorded a result");
        // On another slide the actions are not run.
        session.NavigateTo(p.Slides.Single(slide=>slide.PartName==Two));session.DrainSlideStartResults();
        Require(session.TrySetVariableByHand("Score","5")!=null&&session.PendingVariableChangeResults==0,"Another slide ran slide One's actions");
        Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&!p.IsDirty,"Running the actions changed the project");
        // Without them, setting a value by hand still changes no state (the pre-round-89 behavior for other slides).
        var other=Course(start);var plain=new StoryPreviewSession(other,other.Slides.Single(slide=>slide.PartName==One));
        Require(plain.StoredVariableChangeStateChangeCount==0&&plain.TrySetVariableByHand("Score","4")!=null&&plain.PendingVariableChangeResults==0,"A slide without the actions recorded a result");
    }
    // Near misses: the slide's actions are not run at all.
    var misses=new (string Why,StoryProject Project)[]
    {
        ("a \"when variable changes\" trigger that is not a Change state",Course(hit+VarChange("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8904",cellA,"Hit",score,"",action:"adjustVar"))),
        ("a \"when variable changes\" trigger on an object's own list",Course(hit,VarChange("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8905",cellA,"Miss",score,""))),
        ("a zero watched variable",Course(VarChange("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8906",cellA,"Hit",empty,""))),
        ("a watched variable the preview does not track",Course(VarChange("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8907",cellA,"Hit","44444444-4444-4444-8444-444444444441",""))),
        ("a state the object does not have",Course(VarChange("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8908",cellA,"Gone",score,""))),
        ("a disabled trigger",Course(VarChange("cdcd8900-cdcd-4cdc-8cdc-cdcdcdcd8909",cellA,"Hit",score,"",enabled:"false"))),
    };
    foreach(var (why,project) in misses)
        Require(project.GetPreviewVariableChangeStateChanges().Count==0,$"A slide with {why} had its \"when variable changes\" actions run");
});

Check("The preview runs the Else branch the editor gives a conditional Next-button trigger or slide-start jump when the conditions do not hold; an Else outside the mapped form leaves the trigger out (round 97)",()=>
{
    // Round 97: the corpus holds no Else branch (survey-r97.py); these are written by SetTriggerElse (round 72).
    const string triggerId="97970000-9797-4979-8979-979797970001",Third="story/slides/three.xml";
    string Trigger(string evt)=>$"<trig g='{triggerId}' verG='{triggerId[..^1]}f' name='' type='user' edit='all' group='none'><data enabled='true' event='{evt}' action='jumpToSlide' actSubType='next'><keyPress keys='None' case='false' /><slide showNav='false' /><scene /><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><intersectLst /><stopIntersectLst /><hoverLst /></shape>"
        +"<clickLst /><sldLayer /><video /><audio /><other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0' /><interaction /><frame restore='true' /></data><condLst /></trig>";
    StorySlide S(StoryProject p,string part=One)=>p.Slides.Single(slide=>slide.PartName==part);
    StoryProject Make(string evt)
    {
        var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(Trigger(evt)))));
        p.ApplyPackageChanges(Plan((StoryName,Text(p,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId><sldId>r3</sldId></sldIdLst>")),
                (RelsName,Text(p,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/><Relationship Id='r3' Target='slides/three.xml' Type='urn:test:slide'/></Relationships>"))),
            Plan((Two,Second.Replace("g='two'","g='97970000-9797-4979-8979-979797970002'")),(Third,Second.Replace("<sld g='two' name='Two'>","<sld g='97970000-9797-4979-8979-979797970003' name='Three'>").Replace("g='c' name='Third'","g='d' name='Fourth'"))),Array.Empty<string>());
        p.AddNumberEqualsCondition(S(p),triggerId,p.GetNumberEqualsConditionVariables(S(p),triggerId).Single(variable=>variable.Name=="Score").Id,4);
        p.SetTriggerElse(S(p),triggerId,p.GetTriggerElseChoices(S(p),triggerId).Single(choice=>choice.DestinationSlidePartName==Third));
        return p;
    }
    {
        // Next button: Score is 3, so Next (Score == 4) does not run and its Else goes to Three; at 4, Next goes to Two.
        var p=Make(StoryProject.NextButtonEvent);var elseId=p.GetTriggerElse(S(p),triggerId)!.ElseTriggerId;
        var bytes=p.GetPackagePartBytes(One);var dirty=p.IsDirty;var undo=p.CanUndo;
        Require(p.GetPreviewPlayerButtonJumps() is [{ Button:StoryPreviewPlayerButton.Next, DestinationSlidePartName:Two, IsConditional:true, Else:{ Kind:StoryPreviewClickJumpKind.Slide, DestinationSlidePartName:Third, DestinationSlideName:"Three" } branch }]
            &&branch.TriggerId==elseId,"The Next-button trigger's Else branch was not read");
        var session=new StoryPreviewSession(p,S(p));
        Require(session.PressNext() is { Taken:false, ElseTaken:true }&&session.Snapshot.SlidePartName==Third,"Next did not run its Else when the condition failed");
        var held=new StoryPreviewSession(p,S(p));
        Require(held.TrySetVariableByHand("Score","4")!=null&&held.PressNext() is { Taken:true, ElseTaken:false }&&held.Snapshot.SlidePartName==Two,"Next ran its Else although the condition held");
        Require(bytes.SequenceEqual(p.GetPackagePartBytes(One))&&p.IsDirty==dirty&&p.CanUndo==undo,"Pressing Next changed the project");
        var source=Text(p,One);
        foreach(var (why,text) in new (string,string)[]{
            ("a condition on the Else",source.Replace("<condLst /></elseTrigger>","<condLst><trigCond g='97970000-9797-4979-8979-9797979700c1' op='eq' dataType='value' /></condLst></elseTrigger>")),
            ("a disabled Else",source.Replace("enabled=\"true\" event=\"OnStart\"","enabled=\"false\" event=\"OnStart\"")),
            ("an Else jump of an unknown kind",source.Replace("actSubType=\"spec\"","actSubType=\"last\"")),
        })
        {
            Require(text!=source,$"The near miss with {why} did not change the slide");
            var q=Make(StoryProject.NextButtonEvent);q.ApplyPackageChanges(Plan((One,text)),new Dictionary<string,byte[]>(),Array.Empty<string>());
            Require(q.GetPreviewPlayerButtonJumps().Count==0&&new StoryPreviewSession(q,S(q)).PressNext()==null,$"Next was offered with {why}");
        }
    }
    {
        // Slide start: the jump runs on arrival, or else its Else.
        var p=Make("OnStart");
        Require(p.GetPreviewSlideStartJumps() is [{ DestinationSlidePartName:Two, IsConditional:true, Else:{ DestinationSlidePartName:Third } }],"The slide-start jump's Else branch was not read");
        var session=new StoryPreviewSession(p,S(p,Two));session.RunStoredSlideStartActions=true;session.NavigateTo(S(p));
        var first=session.DrainSlideStartResults();
        Require(first.Count>=1&&first[0] is { SlidePartName:One, StartJumpTaken:false, ElseTaken:true }&&session.Snapshot.SlidePartName==Third,"The slide start did not run its Else when the condition failed");
        Require(session.TrySetVariableByHand("Score","4")!=null,"Score could not be set by hand");
        session.NavigateTo(S(p,Two));session.DrainSlideStartResults();session.NavigateTo(S(p));
        var second=session.DrainSlideStartResults();
        Require(second.Count>=1&&second[0] is { SlidePartName:One, StartJumpTaken:true, ElseTaken:false }&&session.Snapshot.SlidePartName==Two,"The slide start ran its Else although the condition held");
    }
});
Check("Each gradable question records the triggers that submit it (player Submit, a Submit button), and the slide's Submit-bound jumps run at submit in list order; near misses are left out (round 96)",()=>
{
    // Round 96 (r96submit probe): all 153 gradable corpus questions are submitted by the player Submit (122) or a button (31);
    // the bananas game's 24 question slides jump to its end slide at submit when NumberCorrect reaches 5. Coverage 2826 -> 3003.
    const string zero="00000000-0000-0000-0000-000000000000",q="96960000-9696-4969-8969-969696960001",right="96960000-9696-4969-8969-969696960002",wrong="96960000-9696-4969-8969-969696960003";
    const string incorrectId="96960000-9696-4969-8969-969696960004",twoId="96960000-9696-4969-8969-969696960005",bound="96960000-9696-4969-8969-9696969600aa";
    const string submitId="96960000-9696-4969-8969-969696960011",jumpId="96960000-9696-4969-8969-969696960012",addId="96960000-9696-4969-8969-969696960013",buttonId="96960000-9696-4969-8969-969696960021";
    string Radio(string id,string label,bool correct)=>$"<radio g='{id}' name='Radio Button' zOrder='1' parentG='{q}'><loc l='10' t='10' r='200' b='40'/><text>{label}</text><plain>{label}</plain><scoreData correct='{(correct?"true":"false")}' pts='0' feedBkG='{zero}' showFeedBk='false'/></radio>";
    string Selected(string id,string choice,string state="Selected")=>$"<condLst><trigCond g='{id.Replace("96960000","97970000")}' op='ass' dataType='state' andOr='and'><shapeState shapeG='{choice}' op='eq' name='{state}'/></trigCond></condLst>";
    string Add(string state="Selected")=>NativeStartTrigger(addId,addId.Replace("-8969-","-9969-"),"add","1").Replace("event='OnStart'","event='OnClick'")
        .Replace("<frame restore='true'/>",$"<frame actionG='{bound}' restore='true'/>").Replace("<condLst/>",Selected(addId,right,state));
    string ScoreIs(string literal)=>$"<trigCond g='96960000-9696-4969-8969-9696969600c1' verG='96960000-9696-4969-8969-9696969600c2' lightBox='false' op='eq' strVal1='' strVal2='' floatVal1='{literal}' floatVal2='0' boolVal='' varG='22222222-2222-4222-8222-222222222221' varG2='{zero}' dataType='value' andOr='and'><shapeState shapeG='{zero}' op='eq' name='Normal' /></trigCond>";
    string Jump(string conditions,string binding=bound)=>NativeStartTrigger(jumpId,jumpId.Replace("-8969-","-9969-"),"ass","0").Replace("event='OnStart'","event='OnClick'")
        .Replace("action='adjustVar' actSubType='next'","action='jumpToSlide' actSubType='spec'").Replace("varG='22222222-2222-4222-8222-222222222221' ","")
        .Replace("<slide showNav='false'/>",$"<slide jumpG='{twoId}' showNav='false'/>").Replace("<frame restore='true'/>",$"<frame actionG='{binding}' restore='true'/>").Replace("<condLst/>",$"<condLst>{conditions}</condLst>");
    string Submit(string id=submitId,string target=q,string binding=bound,string layer="<sldLayer />",string head="name='SubmitInteraction' type='internalEdit' edit='all' group='next'",string subtype="next",string conditions="")=>
        $"<trig g='{id}' verG='{id[..^1]}f' {head}><data enabled='true' event='OnClick' action='submitInteraction' actSubType='{subtype}' NavigationIntent='Unspecified' NavigationState='None'><keyPress keys='None' case='false' /><slide showNav='false' /><scene /><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><intersectLst /><stopIntersectLst /><hoverLst /></shape>"
        +$"<clickLst />{layer}<video /><audio /><other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0' /><interaction submitG='{target}' /><frame {(binding.Length>0?$"actionG='{binding}' ":"")}restore='true' /></data><condLst>{conditions}</condLst></trig>";
    string Button(string trigger)=>$"<roundRect g='{buttonId}' name='Check' zOrder='5'><loc l='300' t='300' r='400' b='340'/><trigLst>{trigger}</trigLst></roundRect>";
    string Slide(string slideTriggers,string button="")=>First.Replace("</shapeLst>",
            $"<multiChoiceIntr g='{q}' name='Capital question' zOrder='0'><loc l='0' t='0' r='400' b='200'/><childLst><g>{right}</g><g>{wrong}</g></childLst><intrProps feedbk='intr' corPts='10' incPts='0' corFbG='{zero}' incFbG='{incorrectId}' attempts='one'/></multiChoiceIntr>"
            +Radio(right,"Paris",true)+Radio(wrong,"Lyon",false)+button+"</shapeLst>")
        .Replace("<opaque",$"{(slideTriggers.Length>0?$"<trigLst>{slideTriggers}</trigLst>":"")}<sldLayerLst><feedBackLayer g='{incorrectId}' name='' defaultName='Incorrect' modal='true' pause='true' stop='true'><shapeLst/></feedBackLayer></sldLayerLst><opaque");
    StoryProject TwoSlides(string slide)
    {
        var made=Open(Plan((StoryName,VariableStory()),(One,slide)));
        made.ApplyPackageChanges(Plan((StoryName,Text(made,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),(RelsName,Text(made,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),
            Plan((Two,Second.Replace("g='two'",$"g='{twoId}'"))),Array.Empty<string>());
        return made;
    }
    StoryPreviewSession Session(StoryProject project)=>new(project,project.Slides.Single(slide=>slide.PartName==One));
    // The right answer adds 1 (Score 3 -> 4); the jump listed before the Submit then holds, so the slide is left ungraded.
    var p=TwoSlides(Slide(Add()+Jump(ScoreIs("4"))+Submit()));
    var bytes=p.GetPackagePartBytes(One);var dirty=p.IsDirty;var undo=p.CanUndo;
    Require(p.GetPreviewQuestions() is [{ Submits:[{ TriggerId:submitId, ObjectId:"", Order:2 }], SubmitJumps:[{ TriggerId:jumpId, ObjectId:"", Order:1, DestinationSlidePartName:Two, IsConditional:true }] }],
        "The player Submit or the Submit-bound jump was not read");
    var session=Session(p);
    Require(session.TrySubmitAnswer(q,right) is { IsCorrect:true, Feedback:null, SubmitChanges:["Add 1: Score from 3 to 4"], Jump.DestinationSlidePartName:Two }
        &&session.Snapshot.SlidePartName==Two&&session.NumberValues["Score"]==4,"The Submit-bound jump did not run after the answer's action and leave the slide");
    var wrongSession=Session(p);
    Require(wrongSession.TrySubmitAnswer(q,wrong) is { IsCorrect:false, Feedback.LayerName:"Incorrect", Jump:null }&&wrongSession.Snapshot.SlidePartName==One&&wrongSession.NumberValues["Score"]==3,
        "A Submit-bound jump whose condition fails left the slide, or the answer was not graded");
    // Listed after the Submit, a jump that holds runs once the answer is graded and its feedback shown.
    var after=TwoSlides(Slide(Add()+Submit()+Jump(ScoreIs("3"))));var late=Session(after);
    Require(late.TrySubmitAnswer(q,wrong) is { Feedback.LayerName:"Incorrect", Jump.DestinationSlidePartName:Two }&&late.Snapshot.SlidePartName==Two,"A jump listed after the Submit did not run after the feedback");
    Require(bytes.SequenceEqual(p.GetPackagePartBytes(One))&&p.IsDirty==dirty&&p.CanUndo==undo,"Submitting changed the project");
    // A custom Submit button on the slide (an earlier Show layer's id left in it), with no player Submit: no Submit-bound jumps.
    var buttonSubmit=Submit(buttonId.Replace("0021","0022"),binding:"",layer:$"<sldLayer showG='{incorrectId}' />",head:"name='' type='user' edit='all' group='none'");
    Require(TwoSlides(Slide(Jump(ScoreIs("3")),Button(buttonSubmit))).GetPreviewQuestions() is [{ Submits:[{ ObjectId:buttonId, ObjectName:"Check" }], SubmitJumps.Count:0 }],
        "The Submit button was not read, or a jump ran without the player Submit");
    foreach(var (why,slide) in new (string,string)[]{
        ("a Submit naming another interaction",Slide(Submit(target:right))),
        ("a conditional Submit",Slide(Submit(conditions:ScoreIs("3")))),
        ("another action subtype",Slide(Submit(subtype:"all"))),
        ("a layer hide id left in the Submit",Slide(Submit(layer:$"<sldLayer hideG='{incorrectId}' />"))),
        ("another trigger group",Slide(Submit(head:"name='SubmitInteraction' type='internalEdit' edit='all' group='prev'"))),
    })
        Require(TwoSlides(slide).GetPreviewQuestions() is [{ Submits.Count:0, SubmitJumps.Count:0 }],$"A Submit was read with {why}");
    foreach(var (why,slide) in new (string,string)[]{
        ("a bound trigger before it that the preview does not run",Slide(Add("Visited")+Jump(ScoreIs("4"))+Submit())),
        ("a jump bound to another action",Slide(Add()+Jump(ScoreIs("4"),binding:"96960000-9696-4969-8969-9696969600bb")+Submit())),
        ("an object-state condition",Slide(Add()+Jump($"<trigCond g='96960000-9696-4969-8969-9696969600c3' op='ass' dataType='state' andOr='and'><shapeState shapeG='{right}' op='eq' name='Selected'/></trigCond>")+Submit())),
    })
    {
        var project=TwoSlides(slide);var missed=Session(project);
        Require(project.GetPreviewQuestions() is [{ Submits.Count:1, SubmitJumps.Count:0 }]&&missed.TrySubmitAnswer(q,right) is { Jump:null, AdvancedToSlideName:"Two" }&&missed.Snapshot.SlidePartName==Two,
            $"A Submit-bound jump ran with {why}, or the answer with no Correct layer did not go on to the next slide (round 98)");
    }
});
Check("Slide triggers bound to the player's Submit button no longer block object clicks; a copiedG naming another object and a leftover hide target on a Continue that then leaves the slide do not stop its click; near misses still do (round 95)",()=>
{
    // Round 95 (r95layer probe): the bananas game's 24 and Sample Quiz Module 1's 11 question slides bind their own OnClick
    // triggers to the Submit button; the Jeopardy game's and Sample Quiz Module 2's Incorrect Continue buttons are named by a
    // copiedG and carry a hideG naming the Correct layer. Coverage by trigger id 2580 -> 2826 of 3807.
    const string twoId="95950000-9595-4959-8959-959595950002",correctId="95950000-9595-4959-8959-959595950021",incorrectId="95950000-9595-4959-8959-959595950022";
    const string bound="95950000-9595-4959-8959-9595959500aa",other="95950000-9595-4959-8959-9595959500bb";
    string incorrectButton=incorrectId.Replace("95950000","bcbc0000");
    string Click(string trigger)=>trigger.Replace("event='OnStart'","event='OnClick'");
    string Native(string id,string op,string literal)=>NativeStartTrigger(id,id.Replace("-8959-","-9959-"),op,literal);
    string Layered(string id,string action,string subtype,string slide,string layer)=>Click(Native(id,"ass","0")).Replace("action='adjustVar' actSubType='next'",$"action='{action}' actSubType='{subtype}'")
        .Replace("<slide showNav='false'/>",slide).Replace("<sldLayer/>",layer).Replace("varG='22222222-2222-4222-8222-222222222221' ","");
    string Jump(string id)=>Layered(id,"jumpToSlide","spec",$"<slide jumpG='{twoId}' showNav='false'/>","<sldLayer/>");
    var correctContinue=Click(Native("95950000-9595-4959-8959-959595950031","add","200"))
        +Layered("95950000-9595-4959-8959-959595950032","hideSubSlide","me","<slide showNav='false'/>","<sldLayer/>").Replace("copiedG='cccccccc-cccc-4ccc-8ccc-ccccccccccc9'",$"copiedG='{incorrectButton}'")
        +Jump("95950000-9595-4959-8959-959595950033");
    string IncorrectContinue(bool jump=true)=>Layered("95950000-9595-4959-8959-959595950034","hideSubSlide","me","<slide showNav='false'/>",$"<sldLayer hideG='{correctId}'/>")
        +(jump?Jump("95950000-9595-4959-8959-959595950035"):"");
    string Feedback(string id,string label,string buttons)=>$"<feedBackLayer g='{id}' name='' defaultName='{label}' modal='true' pause='true' stop='true'><shapeLst><feedBackBtn g='{id.Replace("95950000","bcbc0000")}' name='Continue' zOrder='0'><tmCtxLst><txtTmCtx start='0' dur='5000' untilEnd='true'/></tmCtxLst><loc l='10' t='10' r='90' b='40'/><trigLst>{buttons}</trigLst></feedBackBtn></shapeLst></feedBackLayer>";
    string Submit(string id,string binding)=>$"<trig g='{id}' name='SubmitInteraction' type='internalEdit' edit='all'><data enabled='true' event='OnClick' action='submitInteraction' actSubType='next'><slide/><scene/><frame actionG='{binding}' restore='true'/></data><condLst/></trig>";
    // A slide OnClick Adjust variable bound to the Submit action (the bananas game's spelling: frame actionG = the Submit's).
    string Bound(string binding)=>Click(Native("95950000-9595-4959-8959-959595950041","add","1")).Replace("<frame restore='true'/>",$"<frame actionG='{binding}' restore='true'/>");
    string Slide(string slideTriggers,string incorrect)=>First.Replace("</shapeLst>",$"<roundRect g='bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb9501' name='Cheat' zOrder='2'><loc l='300' t='100' r='450' b='150'/><trigLst>{Click(Native("95950000-9595-4959-8959-959595950051","ass","1"))}</trigLst></roundRect></shapeLst>")
        .Replace("<opaque",$"<trigLst>{slideTriggers}</trigLst><sldLayerLst>{Feedback(correctId,"Correct",correctContinue)}{Feedback(incorrectId,"Incorrect",incorrect)}</sldLayerLst><opaque");
    StoryProject TwoSlides(string slide)
    {
        var q=Open(Plan((StoryName,VariableStory()),(One,slide)));
        q.ApplyPackageChanges(Plan((StoryName,Text(q,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),(RelsName,Text(q,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),
            Plan((Two,Second.Replace("g='two'",$"g='{twoId}'"))),Array.Empty<string>());
        return q;
    }
    var p=TwoSlides(Slide(Submit("95950000-9595-4959-8959-959595950061",bound)+Bound(bound),IncorrectContinue()));
    var owners=p.GetPreviewObjectClickOwners();
    Require(owners.Any(owner=>owner.ObjectName=="Cheat")&&owners.Single(owner=>owner.LayerId==correctId) is { ActionCount:1, LayerActions:[{ Kind:StoryPreviewLayerActionKind.Hide, LeftoverTarget:false }], Jump.DestinationSlidePartName:Two }
        &&owners.Single(owner=>owner.LayerId==incorrectId) is { ActionCount:0, LayerActions:[{ Kind:StoryPreviewLayerActionKind.Hide, LayerName:"Incorrect", LeftoverTarget:true }], Jump.DestinationSlidePartName:Two },
        "Object clicks stayed blocked by a Submit-bound slide trigger, or a Continue button named by a copiedG or carrying a leftover hide target was not an owner: "+string.Join(" | ",owners.Select(owner=>owner.ObjectName)));
    var one=p.Slides.Single(slide=>slide.PartName==One);var button=one.Layers.Single(layer=>layer.Id==incorrectId).Objects.Single(item=>item.Name=="Continue");
    var session=new StoryPreviewSession(p,one);var bytes=p.GetPackagePartBytes(One);
    Require(session.TryShowQuizFeedback(incorrectId) is { Shown:true }&&session.TryObserveObjectActivation(button,StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&session.DispatchStoredObjectNumberAdds() is { LayerChanges:[{ Shown:false, LayerName:"Incorrect" }], Jump.DestinationSlidePartName:Two }&&session.Snapshot.SlidePartName==Two
        &&bytes.SequenceEqual(p.GetPackagePartBytes(One)),"The Incorrect Continue did not hide its layer and leave the slide, or the preview changed the project");
    Require(p.GetObjectNumberActions(button) is var listed&&listed.All(item=>item.TriggerId!="95950000-9595-4959-8959-959595950034"),"The editor listed a Hide this layer whose target is a leftover");
    foreach(var (why,project,blocked) in new (string,StoryProject,bool)[]{
        ("a slide trigger bound to another action",TwoSlides(Slide(Submit("95950000-9595-4959-8959-959595950061",bound)+Bound(other),IncorrectContinue())),true),
        ("two Submit triggers",TwoSlides(Slide(Submit("95950000-9595-4959-8959-959595950061",bound)+Submit("95950000-9595-4959-8959-959595950062",bound)+Bound(bound),IncorrectContinue())),true),
        ("a leftover hide target and no jump after it",TwoSlides(Slide(Submit("95950000-9595-4959-8959-959595950061",bound)+Bound(bound),IncorrectContinue(jump:false))),false),
    })
    {
        var found=project.GetPreviewObjectClickOwners();
        Require(blocked?found.Count==0:found.Any(owner=>owner.ObjectName=="Cheat")&&found.All(owner=>owner.LayerId!=incorrectId),$"Clicks were not refused as before with {why}");
    }
});
Check("Sounds declared the older way (story.xml audio bytes) are linked by exact size, and an answer replays its radio's click-to-play sound in the preview; near misses are not (round 94)",()=>
{
    // Round 94 (r94media probe): every corpus sound is declared as <audio g type bytes> without a checksum (547 now linked),
    // and 120 quiz radios (the Jeopardy game, Sample Quiz Module 2) play a click sound.
    const string q="94940000-9494-4949-8949-949494940001",right="94940000-9494-4949-8949-949494940002",wrong="94940000-9494-4949-8949-949494940003";
    const string asset="94940000-9494-4949-8949-949494940004",sound="94940000-9494-4949-8949-949494940005",play="94940000-9494-4949-8949-949494940006";
    const string slideRels="story/slides/_rels/one.xml.rels",mediaPart="story/media/Rclick.mp3";
    byte[] mediaBytes=[0x49,0x44,0x33,3,0,0,0,0,0,4,1,2,3,4];
    string Play(string target=sound,string extra="",string conditions="")=>$"<trig g='{play}' verG='{play[..^1]}f' name='' type='user' edit='all' group='none'><data enabled='true' event='OnClick' action='playMedia' actSubType='audio' NavigationIntent='Unspecified' NavigationState='None'><keyPress keys='None' case='false' /><slide showNav='false' /><scene /><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><intersectLst /><stopIntersectLst /><hoverLst /></shape><clickLst /><sldLayer /><video /><audio playG='{target}' /><other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0' /><interaction /><frame restore='true' /></data><condLst>{conditions}</condLst></trig>{extra}";
    string Radio(string id,string label,bool correct,string triggers="")=>
        $"<radio g='{id}' name='Radio Button' zOrder='1' parentG='{q}'><loc l='10' t='10' r='200' b='40'/><text>{label}</text><plain>{label}</plain><scoreData correct='{(correct?"true":"false")}' pts='0' feedBkG='00000000-0000-0000-0000-000000000000' showFeedBk='false'/>{(triggers.Length>0?$"<trigLst>{triggers}</trigLst>":"")}</radio>";
    string Slide(string rightTriggers)=>First.Replace("</shapeLst>",
        $"<multiChoiceIntr g='{q}' name='Capital question' zOrder='0'><loc l='0' t='0' r='400' b='200'/><childLst><g>{right}</g><g>{wrong}</g></childLst><intrProps feedbk='intr' corPts='10' incPts='0' corFbG='00000000-0000-0000-0000-000000000000' incFbG='00000000-0000-0000-0000-000000000000' attempts='one'/></multiChoiceIntr>"
        +Radio(right,"Paris",true,rightTriggers)+Radio(wrong,"Lyon",false)
        +$"<sound g='{sound}' name='click.mp3' zOrder='4' assetG='{asset}'><loc l='-38' t='511' r='-8' b='540'/><tmCtxLst><tmCtx start='500' dur='1200'/></tmCtxLst></sound></shapeLst>");
    string StoryWith(string bytes="14")=>Story.Replace("</story>",$"<audioLst><audio g='{asset}' verG='{asset[..^1]}f' type='Mp3' displayName='click.mp3' bytes='{bytes}'><props valid='true' /></audio></audioLst></story>");
    var audioTypes=ContentTypes.Replace("</Types>","<Default Extension='mp3' ContentType='audio/mpeg'/></Types>");
    StoryProject Make(string triggers,string story,string rels="<Relationship Id='rAudio' Target='/story/media/Rclick.mp3' Type='media'/>",Dictionary<string,byte[]>? more=null)
    {
        var parts=Plan((StoryName,story),(One,Slide(triggers)),(slideRels,$"<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>{rels}</Relationships>"),(Types,audioTypes));
        parts[mediaPart]=mediaBytes; foreach(var pair in more??[]) parts[pair.Key]=pair.Value;
        return Open(parts);
    }
    {
        var p=Make(Play(),StoryWith());
        var bytes=p.GetPackagePartBytes(One);var dirty=p.IsDirty;var undo=p.CanUndo;
        Require(p.GetAudioInventory() is [{ ObjectId:sound, ObjectName:"click.mp3", AssetId:asset, DeclarationType:"Mp3", RelationshipId:"rAudio", MediaPartName:mediaPart, MediaSize:14, StartMilliseconds:500, DurationMilliseconds:1200 }],
            "A sound declared the older way (audio bytes) was not linked by its size");
        Require(p.GetPreviewQuestions() is [{ Choices:[{ ObjectId:right, PlaysSoundId:sound, PlaysTriggerId:play }, { ObjectId:wrong, PlaysSoundId:"" }] }],"The answer's click-to-play sound was not read");
        var session=new StoryPreviewSession(p);
        Require(session.MediaTimelineState is [{ ObjectId:sound, Phase:StoryPreviewMediaPhase.Before }],"The sound did not wait for its timeline start");
        Require(session.TrySubmitAnswer(q,right) is { IsCorrect:true, PlayedSound:"click.mp3" }&&session.PlayedSounds.ContainsKey(sound)
            &&session.MediaTimelineState is [{ ObjectId:sound, Phase:StoryPreviewMediaPhase.Active, PositionMilliseconds:0 }],"The answer did not play its radio's sound from the start");
        var other=new StoryPreviewSession(p);
        Require(other.TrySubmitAnswer(q,wrong) is { IsCorrect:false, PlayedSound:null }&&other.PlayedSounds.Count==0,"An answer without a click-to-play trigger played a sound");
        Require(bytes.SequenceEqual(p.GetPackagePartBytes(One))&&p.IsDirty==dirty&&p.CanUndo==undo,"Playing the sound changed the project");
    }
    // The size must name exactly one audio part of the slide, and a part named for the sound must be that one.
    const string otherPart="story/media/other.mp3";
    var twin=new Dictionary<string,byte[]>{[otherPart]=mediaBytes};
    var stray=new Dictionary<string,byte[]>{[otherPart]=[1,2,3]};
    foreach(var (why,project) in new (string,StoryProject)[]{
        ("a different declared size",Make(Play(),StoryWith("15"))),
        ("two audio parts of that size",Make(Play(),StoryWith(),"<Relationship Id='rAudio' Target='/story/media/Rclick.mp3' Type='media'/><Relationship Id='rAudio2' Target='/story/media/other.mp3' Type='media'/>",twin)),
        ("a part named for the sound that is not the one of that size",Make(Play(),StoryWith(),"<Relationship Id='rAudio2' Target='/story/media/other.mp3' Type='media'/><Relationship Id='rAudio' Target='/story/media/Rclick.mp3' Type='media'/>",
            new Dictionary<string,byte[]>{[otherPart]=mediaBytes,[mediaPart]=[1,2,3]})),
    })
        Require(project.GetAudioInventory().Count==0,$"A sound was linked with {why}");
    Require(Make(Play(),StoryWith(),"<Relationship Id='rAudio' Target='/story/media/Rclick.mp3' Type='media'/><Relationship Id='rAudio2' Target='/story/media/other.mp3' Type='media'/>",stray).GetAudioInventory().Count==1,
        "A sound was refused although only one audio part has its size");
    foreach(var (why,triggers) in new[]{
        ("a second trigger on the radio",Play(extra:Play().Replace(play,"94940000-9494-4949-8949-949494940007").Replace("verG='94940000-9494-4949-8949-94949494000f'","verG='94940000-9494-4949-8949-94949494017f'"))),
        ("a condition",Play(conditions:"<trigCond g='94940000-9494-4949-8949-949494940008' op='eq' dataType='value' />")),
        ("a play of something that is not a sound of the slide",Play(target:"94940000-9494-4949-8949-949494940009")),
    })
    {
        var session=new StoryPreviewSession(Make(triggers,StoryWith()));
        Require(session.TrySubmitAnswer(q,right) is { PlayedSound:null }&&session.PlayedSounds.Count==0,$"An answer played a sound with {why}");
    }
});
Check("The preview's Previous button runs the slide's own player Previous trigger (Storyline's OnClick spelling bound to itself); near misses offer no Previous (round 93)",()=>
{
    // Round 93: 377 corpus slides carry Storyline's built-in "Previous" trigger: an OnClick Jump to previous slide on the slide's
    // own list whose frame actionG is the trigger's own id, with NavigationIntent="Previous".
    const string own="93930000-9393-4939-8939-939393930a01";
    string Prev(string id=own,string bound="",string intent=" NavigationIntent='Previous' NavigationState='Button, Gesture'",string name="Previous")=>
        $"<trig g='{id}' verG='{id[..^1]}f' name='{name}' type='user' edit='variablename, subslides, keypresskeys, actions, operators, variablevalue, variableoperators' group='none'>"
        +$"<data enabled='true' event='OnClick' action='jumpToSlide' actSubType='prev'{intent}><keyPress keys='None' case='false' /><slide showNav='false' /><scene /><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><intersectLst /><stopIntersectLst /><hoverLst /></shape>"
        +$"<clickLst /><sldLayer /><video /><audio /><other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0' /><interaction /><frame actionG='{(bound.Length>0?bound:id)}' restore='true' /></data>"
        +"<condLst /></trig>";
    // Slide Two comes first, so the triggers' slide (One) has a previous slide.
    StoryProject Make(string triggers,string extra="")
    {
        var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(triggers).Replace("</sld>",extra+"</sld>",StringComparison.Ordinal))));
        p.ApplyPackageChanges(Plan((StoryName,Text(p,StoryName).Replace("<sldIdLst>","<sldIdLst><sldId>r2</sldId>")),(RelsName,Text(p,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),
            Plan((Two,Second)),Array.Empty<string>());
        return p;
    }
    {
        var p=Make(Prev());
        var bytes=p.GetPackagePartBytes(One);var dirty=p.IsDirty;var undo=p.CanUndo;
        Require(p.Slides.Select(slide=>slide.PartName).SequenceEqual(new[]{Two,One}),"The test slides are not in the order Two, One");
        Require(p.GetPreviewPlayerButtonJumps() is [{ Button:StoryPreviewPlayerButton.Previous, SlidePartName:One, Kind:StoryPreviewClickJumpKind.Previous, DestinationSlidePartName:Two, TriggerId:own, IsConditional:false }]
            &&p.GetPreviewNextButtonJumps().Count==0,"The slide's Previous trigger was not read as the Previous button");
        var session=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==One));
        Require(session.StoredPlayerButtonJumpCount==1&&session.CanPressPrevious&&!session.CanPressNext,"The session does not offer Previous (and only Previous) on the slide");
        Require(session.PressPrevious() is { Taken:true, SlidePartName:One, Jump.Button:StoryPreviewPlayerButton.Previous }&&session.Snapshot.SlidePartName==Two&&session.Snapshot.CanGoBack,"Previous did not go to the previous slide");
        Require(!session.CanPressPrevious&&session.PressPrevious()==null&&session.Snapshot.SlidePartName==Two,"Previous was offered on a slide without a Previous trigger");
        Require(bytes.SequenceEqual(p.GetPackagePartBytes(One))&&p.IsDirty==dirty&&p.CanUndo==undo,"Pressing Previous changed the project");
        // Older saves leave out the navigation attributes.
        Require(Make(Prev(intent:"")).GetPreviewPlayerButtonJumps() is [{ Button:StoryPreviewPlayerButton.Previous }],"A Previous trigger without navigation attributes was not read");
    }
    var misses=new (string Why,StoryProject Project)[]
    {
        ("the slide hiding the player's Previous button",Make(Prev(),"<navData default='true' prev='false' next='true' />")),
        ("a frame bound to another action",Make(Prev(bound:"93930000-9393-4939-8939-939393930aff"))),
        ("another trigger name",Make(Prev(name:"Back"))),
        ("a layer with its own Previous trigger",Make(Prev(),$"<sldLayerLst><sldLayer g='93930000-9393-4939-8939-939393930101' name='Layer'><shapeLst /><trigLst>{Prev("93930000-9393-4939-8939-939393930b01")}</trigLst></sldLayer></sldLayerLst>")),
        ("two Previous triggers",Make(Prev()+Prev("93930000-9393-4939-8939-939393930c01"))),
        ("a navigation intent other than Previous",Make(Prev(intent:" NavigationIntent='Next' NavigationState='Button, Gesture'"))),
    };
    foreach(var (why,project) in misses)
        Require(project.GetPreviewPlayerButtonJumps().Count==0&&!new StoryPreviewSession(project,project.Slides.Single(slide=>slide.PartName==One)).CanPressPrevious,$"Previous was offered with {why}");
});
Check("The preview's Next button runs the slide's own player Next trigger (Storyline's Navigation spelling), with conditions; near misses offer no Next (round 92)",()=>
{
    // Round 92 (r92next probe): 354 corpus slides carry Storyline's built-in "Navigation" trigger for the player's Next button.
    const string zero="00000000-0000-0000-0000-000000000000";
    string Condition(string op,string literal)=>$"<trigCond g='92920000-9292-4929-8929-92929292c001' verG='92920000-9292-4929-8929-92929292c002' lightBox='false' op='{op}' strVal1='' strVal2='' floatVal1='{literal}' floatVal2='0' boolVal='' varG='22222222-2222-4222-8222-222222222221' varG2='{zero}' dataType='value' andOr='and'><shapeState shapeG='{zero}' op='eq' name='Normal' /></trigCond>";
    string Next(string id="92920000-9292-4929-8929-929292920a01",string conditions="",string intent=" NavigationIntent='Next' NavigationState='Button, Gesture'",string enabled="true",string action="jumpToSlide")=>
        $"<trig g='{id}' verG='{id[..^1]}f' name='Navigation' type='user' edit='variablename, subslides, keypresskeys, actions, operators, variablevalue, variableoperators' group='next' copiedG='9cdafb09-126f-49bc-a206-8ce79b1a2bf9'>"
        +$"<data enabled='{enabled}' event='OnNextButtonClick' action='{action}' actSubType='next'{intent}><keyPress keys='None' case='false' /><slide showNav='false' /><scene /><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><intersectLst /><stopIntersectLst /><hoverLst /></shape>"
        +"<clickLst /><sldLayer /><video /><audio /><other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0' /><interaction /><frame actionG='0ec0db78-2e1d-4919-bde6-6824587f77c4' restore='true' /></data>"
        +$"<condLst>{conditions}</condLst></trig>";
    StoryProject Make(string triggers,string extra="")
    {
        var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(triggers).Replace("</sld>",extra+"</sld>",StringComparison.Ordinal))));
        p.ApplyPackageChanges(Plan((StoryName,Text(p,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),(RelsName,Text(p,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),
            Plan((Two,Second)),Array.Empty<string>());
        return p;
    }
    {
        var p=Make(Next());
        var bytes=p.GetPackagePartBytes(One);var dirty=p.IsDirty;var undo=p.CanUndo;var one=p.Slides.Single(slide=>slide.PartName==One);
        Require(p.GetPreviewNextButtonJumps() is [{ SlidePartName:One, Kind:StoryPreviewClickJumpKind.Next, DestinationSlidePartName:Two, IsConditional:false }],"The slide's Next trigger was not read");
        var session=new StoryPreviewSession(p,one);
        Require(session.StoredNextButtonJumpCount==1&&session.CanPressNext,"The session does not offer Next on the slide");
        var result=session.PressNext();
        Require(result is { Taken:true, SlidePartName:One }&&session.Snapshot.SlidePartName==Two&&session.Snapshot.CanGoBack,"Next did not go to the next slide");
        Require(!session.CanPressNext&&session.PressNext()==null&&session.Snapshot.SlidePartName==Two,"Next was offered on a slide without a Next trigger");
        Require(bytes.SequenceEqual(p.GetPackagePartBytes(One))&&p.IsDirty==dirty&&p.CanUndo==undo,"Pressing Next changed the project");
    }
    {
        // Older saves leave out the navigation attributes; a condition is read like any jump's.
        var p=Make(Next(conditions:Condition("gte","5"),intent:""));
        var session=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==One));
        Require(session.PressNext() is { Taken:false, Jump.IsConditional:true }&&session.Snapshot.SlidePartName==One,"Next ran though Score 3 is not >= 5");
        Require(session.TrySetVariableByHand("Score","5")!=null&&session.PressNext() is { Taken:true }&&session.Snapshot.SlidePartName==Two,"Next did not run once Score >= 5");
    }
    var misses=new (string Why,StoryProject Project)[]
    {
        ("the slide hiding the player's Next button",Make(Next(),"<navData default='true' prev='false' next='false' />")),
        ("a layer with its own Next trigger",Make(Next(),$"<sldLayerLst><sldLayer g='92920000-9292-4929-8929-929292920101' name='Layer'><shapeLst /><trigLst>{Next("92920000-9292-4929-8929-929292920b01")}</trigLst></sldLayer></sldLayerLst>")),
        ("two Next triggers",Make(Next()+Next("92920000-9292-4929-8929-929292920c01"))),
        ("a navigation intent other than Next",Make(Next(intent:" NavigationIntent='Previous' NavigationState='Button, Gesture'"))),
        ("an action other than a jump",Make(Next(action:"adjustVar"))),
        ("a disabled trigger",Make(Next(enabled:"false"))),
    };
    foreach(var (why,project) in misses)
        Require(project.GetPreviewNextButtonJumps().Count==0&&!new StoryPreviewSession(project,project.Slides.Single(slide=>slide.PartName==One)).CanPressNext,$"Next was offered with {why}");
});
Check("The preview runs a slide's own start Show layer actions whose conditions hold, reading the values as the visit began, before its start variable actions; an older save's stale varG2 is read; near misses are not run (round 91)",()=>
{
    // Round 91 (r91startlayers probe): the bananas game's question slides and the results slides of a sample quiz pick one
    // layer by a score when the timeline starts.
    const string pass="91910000-9191-4919-8919-919191910001",retry="91910000-9191-4919-8919-919191910002",zero="00000000-0000-0000-0000-000000000000",stale="91910000-9191-4919-8919-9191919199ff";
    string Condition(string op,string literal,string other=zero,string shape=zero,string variable="22222222-2222-4222-8222-222222222221")=>$"<trigCond g='91910000-9191-4919-8919-91919191{(op=="lt"?"c1":"d1")}01' verG='91910000-9191-4919-8919-91919191{(op=="lt"?"c1":"d1")}02' lightBox='false' op='{op}' strVal1='' strVal2='' floatVal1='{literal}' floatVal2='0' boolVal='' varG='{variable}' varG2='{other}' dataType='value' andOr='and'><shapeState shapeG='{shape}' op='eq' name='Normal' /></trigCond>";
    string Show(string id,string layer,string conditions)=>NativeStartTrigger(id,id[..^1]+"f","ass","0")
        .Replace("action='adjustVar'","action='showSubSlide'").Replace("<sldLayer/>",$"<sldLayer showG='{layer}'/>").Replace("varG='22222222-2222-4222-8222-222222222221' ","")
        .Replace("<condLst/>",$"<condLst>{conditions}</condLst>");
    string Add()=>NativeStartTrigger("91910000-9191-4919-8919-919191910ad1","91910000-9191-4919-8919-919191910ad2","add","1");
    string Layers(string passTriggers="")=>$"<sldLayerLst><sldLayer g='{pass}' name='Pass'><shapeLst /><trigLst>{passTriggers}</trigLst></sldLayer><sldLayer g='{retry}' name='Retry'><shapeLst /><trigLst /></sldLayer></sldLayerLst>";
    // Show Pass if Score >= 5 (with round 87's leftover state test: a stale varG2 echoed as the shapeState's object), Show
    // Retry if Score < 5, then Add 1 to Score.
    string ShowPass(string conditions="")=>Show("91910000-9191-4919-8919-919191910a01",pass,conditions.Length>0?conditions:Condition("gte","5",stale,stale));
    string ShowRetry()=>Show("91910000-9191-4919-8919-919191910b01",retry,Condition("lt","5"));
    StoryProject Make(string triggers,string layers)
    {
        var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(triggers).Replace("</sld>",layers+"</sld>",StringComparison.Ordinal))));
        p.ApplyPackageChanges(Plan((StoryName,Text(p,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),(RelsName,Text(p,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),
            Plan((Two,Second)),Array.Empty<string>());
        return p;
    }
    {
        var p=Make(ShowPass()+ShowRetry()+Add(),Layers());
        var bytes=p.GetPackagePartBytes(One);var dirty=p.IsDirty;var undo=p.CanUndo;var one=p.Slides.Single(slide=>slide.PartName==One);var two=p.Slides.Single(slide=>slide.PartName==Two);
        Require(p.GetPreviewSlideStartLayerShows() is [{ SlidePartName:One, LayerName:"Pass", Order:0, IsConditional:true } first, { LayerName:"Retry", Order:1 } second]
            &&first.Conditions is [{ VariableName:"Score", Operator:StoryNumberComparison.GreaterOrEqual, Literal:5 }]&&second.Conditions is [{ Operator:StoryNumberComparison.Less, Literal:5 }],
            "The slide's two start Show layer actions were not read with their conditions");
        var session=new StoryPreviewSession(p,two);
        Require(session.StoredSlideStartLayerShowCount==2,"The session did not capture the start shows");
        session.NavigateTo(one);Require(!session.VisibleLayers.Any(),"A start show ran without the slide-start opt-in");
        session.RunStoredSlideStartActions=true;session.NavigateTo(two);session.DrainSlideStartResults();
        session.NavigateTo(one);
        var low=session.DrainSlideStartResults();
        Require(low is [{ LayerChanges:[{ LayerName:"Retry", Shown:true }] }]&&session.VisibleLayers.Select(layer=>layer.LayerName).SequenceEqual(["Retry"])&&session.NumberValues["Score"]==4,
            "Score 3 did not show Retry alone before adding 1");
        Require(session.TrySetVariableByHand("Score","5")!=null,"Score could not be set by hand");
        session.NavigateTo(two);session.DrainSlideStartResults();session.NavigateTo(one);
        var high=session.DrainSlideStartResults();
        Require(high is [{ LayerChanges:[{ LayerName:"Pass", Shown:true }] }]&&session.VisibleLayers.Select(layer=>layer.LayerName).SequenceEqual(["Pass"])&&session.NumberValues["Score"]==6,
            "Score 5 did not show Pass alone before adding 1");
        Require(bytes.SequenceEqual(p.GetPackagePartBytes(One))&&p.IsDirty==dirty&&p.CanUndo==undo,"Running start shows changed the project");
    }
    // Near misses: none of these slides' shows is run.
    var misses=new (string Why,StoryProject Project)[]
    {
        ("a layer with its own start trigger",Make(ShowPass()+ShowRetry(),Layers(Add()))),
        ("an earlier start action the preview runs after the shows",Make(Add()+ShowPass()+ShowRetry(),Layers())),
        ("a condition on a variable the story does not have",Make(ShowPass(Condition("gte","5",variable:"91910000-9191-4919-8919-9191919199ee"))+ShowRetry(),Layers())),
        ("an operand that opens a page",Make(ShowPass().Replace("open=''","open='https://example.test/'")+ShowRetry(),Layers())),
        ("a layer the slide does not have",Make(Show("91910000-9191-4919-8919-919191910c01","91910000-9191-4919-8919-919191910009","")+ShowRetry(),Layers())),
    };
    foreach(var (why,project) in misses)
        Require(project.GetPreviewSlideStartLayerShows().All(show=>show.SlidePartName!=One),$"A start show with {why} was run");
});
Check("The preview runs a slide's own start Jump to slide, with conditions, after the slide's start actions: it reads the values they set, stays when its conditions do not hold, stops a start-jump loop, and near misses are not run (round 88)",()=>
{
    // Round 88 (r88start probe): the dice game's Board ends its start list with "Jump to next slide if PiecePosition >= 44",
    // after a Show layer whose layer has no start triggers and three Change state actions the preview does not run.
    const string jumpId="88888888-8888-4888-8888-8888888888a1",zero="00000000-0000-0000-0000-000000000000";
    string Condition(string op="gte",string literal="5")=>$"<trigCond g='88888888-8888-4888-8888-8888888888c1' verG='88888888-8888-4888-8888-8888888888c2' lightBox='false' op='{op}' strVal1='' strVal2='' floatVal1='{literal}' floatVal2='0' boolVal='' varG='22222222-2222-4222-8222-222222222221' varG2='{zero}' dataType='value' andOr='and'><shapeState shapeG='{zero}' op='eq' name='Normal' /></trigCond>";
    string StartJump(string id=jumpId,string subtype="next",string conditions="",string enabled="true")=>$"<trig g='{id}' verG='{id.Replace("8888888888a","8888888888b")}' name='' type='user' edit='all' group='none'><data enabled='{enabled}' event='OnStart' action='jumpToSlide' actSubType='{subtype}'>"
        +"<keyPress keys='None' case='false' /><slide showNav='false' /><scene /><shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><intersectLst /><stopIntersectLst /><hoverLst /></shape>"
        +$"<clickLst /><sldLayer /><video /><audio /><other open='' email='' js='' varChangeG='22222222-2222-4222-8222-222222222221' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='' time='PT0S' cuePoint='0' /><interaction /><frame restore='true' /></data><condLst>{conditions}</condLst></trig>";
    string Add(string id)=>NativeStartTrigger(id,id.Replace("8888888888d","8888888888e"),"add","1");
    string ShowLayer(string layerStart="")=>"<trig g='88888888-8888-4888-8888-8888888888f1' verG='88888888-8888-4888-8888-8888888888f2' name='' type='user' edit='all' group='none'><data enabled='true' event='OnStart' action='showSubSlide' actSubType='spec'><sldLayer showG='88888888-8888-4888-8888-888888888801' /></data><condLst /></trig>";
    string Layer(string triggers="")=>$"<sldLayerLst><sldLayer g='88888888-8888-4888-8888-888888888801' name='Start over'><shapeLst /><trigLst>{triggers}</trigLst></sldLayer></sldLayerLst>";
    StoryProject Make(string triggers,string layer="",string second="")
    {
        var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(triggers).Replace("</sld>",layer+"</sld>",StringComparison.Ordinal))));
        p.ApplyPackageChanges(Plan((StoryName,Text(p,StoryName).Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>")),(RelsName,Text(p,RelsName).Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='urn:test:slide'/></Relationships>"))),
            Plan((Two,second.Length==0?Second:Second.Replace("</shapeLst>","</shapeLst><trigLst>"+second+"</trigLst>",StringComparison.Ordinal))),Array.Empty<string>());
        return p;
    }
    {
        var p=Make(ShowLayer()+Add("88888888-8888-4888-8888-8888888888d1")+StartJump(conditions:Condition()),Layer());
        var bytes=p.GetPackagePartBytes(One);var dirty=p.IsDirty;var undo=p.CanUndo;var one=p.Slides.Single(slide=>slide.PartName==One);var two=p.Slides.Single(slide=>slide.PartName==Two);
        Require(p.GetPreviewSlideStartJumps() is [{ SlidePartName:One, Kind:StoryPreviewClickJumpKind.Next, DestinationSlidePartName:Two, TriggerId:jumpId, Order:2, IsConditional:true } rule]
            &&rule.Conditions is [{ VariableName:"Score", Operator:StoryNumberComparison.GreaterOrEqual, Literal:5 }],"The slide's start jump was not read with its condition");
        var session=new StoryPreviewSession(p,two);
        Require(session.StoredSlideStartJumpCount==1,"The session did not capture the start jump");
        session.NavigateTo(one);Require(session.Snapshot.SlidePartName==One&&session.PendingSlideStartResults==0,"The start jump ran without the slide-start opt-in");
        session.RunStoredSlideStartActions=true;session.NavigateTo(two);session.DrainSlideStartResults();
        session.NavigateTo(one);
        var first=session.DrainSlideStartResults();
        Require(first is [{ StartJump:{ TriggerId:jumpId }, StartJumpTaken:false }]&&session.Snapshot.SlidePartName==One&&session.NumberValues["Score"]==4,
            "Score 3 + 1 took the jump that runs only when Score >= 5");
        Require(session.TrySetVariableByHand("Score","4")!=null,"Score could not be set by hand");
        session.NavigateTo(two);session.DrainSlideStartResults();session.NavigateTo(one);
        var second=session.DrainSlideStartResults();
        Require(second.Count>=1&&second[0] is { SlidePartName:One, StartJumpTaken:true }&&second[0].Changes.Single().Value==5&&session.Snapshot.SlidePartName==Two,
            "The start jump did not read the value its slide's start action set (4 + 1 = 5)");
        Require(bytes.SequenceEqual(p.GetPackagePartBytes(One))&&p.IsDirty==dirty&&p.CanUndo==undo,"Running a start jump changed the project");
    }
    {
        // Two slides whose start jumps lead to each other: the preview stops after 16 in a row instead of looping.
        var p=Make(StartJump(),second:StartJump("88888888-8888-4888-8888-8888888888a5","prev"));
        Require(p.GetPreviewSlideStartJumps().Count==2,"Both unconditional start jumps were not read");
        var session=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==Two));session.RunStoredSlideStartActions=true;
        session.NavigateTo(p.Slides.Single(slide=>slide.PartName==One));
        var results=session.DrainSlideStartResults();
        Require(results.Count==17&&results[^1] is { StartJumpTaken:false, StartJumpNote:not null }&&results.Take(16).All(result=>result.StartJumpTaken),"A start-jump loop was not stopped after 16 jumps");
    }
    // Near misses: none of these is run.
    var misses=new (string Why,StoryProject Project)[]
    {
        ("an OnStart action after the jump",Make(StartJump(conditions:Condition())+Add("88888888-8888-4888-8888-8888888888d1"))),
        ("two start jumps",Make(StartJump()+StartJump("88888888-8888-4888-8888-8888888888a7","prev"))),
        ("an earlier variable action the preview does not run",Make(Add("88888888-8888-4888-8888-8888888888d1").Replace("<condLst/>","<condLst>"+Condition("eq","1")+"</condLst>",StringComparison.Ordinal)+StartJump())),
        ("an earlier Show layer whose layer has its own start trigger",Make(ShowLayer()+StartJump(),Layer(Add("88888888-8888-4888-8888-8888888888d3")))),
        ("a disabled start jump",Make(StartJump(enabled:"false"))),
        ("a start jump to the slide itself",Make(StartJump(subtype:"prev"))),
    };
    foreach(var (why,project) in misses)
        Require(project.GetPreviewSlideStartJumps().All(jump=>jump.SlidePartName!=One),$"A start jump with {why} was run");
});

Check("The preview runs object click jumps with conditions on object states or variables, and a slide's start Change state actions with conditions: a jump whose condition does not hold stays on the slide, leftover fields are read, near misses are not, and the project is unchanged (round 85)",()=>
{
    // Round 85 (survey-r85.py): all 8 corpus conditional click jumps are the battleship board's grid cells, each jumping to its
    // question only while the cell is Normal; the board's own start triggers set the cells to Hit or Misfire by Number
    // conditions (carrying a leftover boolVal) and back to Normal by a True/False one.
    const string cellA="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb8501", cellB="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb8502", hover="bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbb8503";
    const string empty="00000000-0000-0000-0000-000000000000", score="22222222-2222-4222-8222-222222222221", done="33333333-3333-4333-8333-333333333331";
    const string inertShape="<shape setStateName='' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><hoverLst /></shape>";
    string Operand()=>$"<other open='' email='' js='' op='ass' varVal1='' useVar='false' dblVal='0' boolVal='False' time='PT0S' cuePoint='0'>{DefaultBrowser}</other>";
    string Trig(string id,string copied,string eventName,string action,string shape,string conditions)=>$"<trig g='{id}' verG='{id.Replace("cdcd","dcdc")}' name='' type='user' edit='all' group='none' copiedG='{copied}'>"
        +$"<data enabled='true' event='{eventName}' action='{action}' actSubType='next'><keyPress keys='None' case='false' /><slide showNav='false' /><scene />{shape}"
        +$"<clickLst /><sldLayer /><video /><audio />{Operand()}<interaction /><frame restore='true' /></data><condLst>{conditions}</condLst></trig>";
    string Jump(string id,string owner,string conditions,string shape=inertShape)=>Trig(id,owner,"OnClick","jumpToSlide",shape,conditions);
    string StartState(string id,string target,string state,string conditions)=>Trig(id,"cccccccc-cccc-4ccc-8ccc-ccccccccccc9","OnStart","changeShapeState",
        $"<shape setStateG='{target}' setStateName='{state}' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><hoverLst /></shape>",conditions);
    string StateCond(string g,string target,string state,string join="and",string op="eq")=>$"<trigCond g='{g}' verG='{g.Replace("cdcd","dcdc")}' lightBox='false' op='ass' strVal1='' strVal2='' floatVal1='0' floatVal2='0' boolVal='' varG='{empty}' varG2='{empty}' dataType='state' andOr='{join}'><shapeState shapeG='{target}' op='{op}' name='{state}' /></trigCond>";
    string ValueCond(string g,string variable,string literal,string boolVal,string join="and")=>$"<trigCond g='{g}' verG='{g.Replace("cdcd","dcdc")}' lightBox='false' op='eq' strVal1='' strVal2='' floatVal1='{literal}' floatVal2='0' boolVal='{boolVal}' varG='{variable}' varG2='{empty}' dataType='value' andOr='{join}'><shapeState shapeG='{empty}' op='eq' name='Normal' /></trigCond>";
    string Cell(string id,string name,string triggers,string states="<state g='efef0000-efef-4efe-8efe-efefefef8501' name='Normal'/><state g='efef0000-efef-4efe-8efe-efefefef8502' name='Hit'/>")=>
        $"<roundRect g='{id}' name='{name}' zOrder='2' initState='Normal'><loc l='300' t='100' r='450' b='150'/><trigLst>{triggers}</trigLst><stateLst>{states}</stateLst></roundRect>";
    // Cell A jumps while it is Normal (the leftover state fields of a former Change state stay on the jump); cell B jumps when
    // Score is 9 or cell A is Hit. At slide start cell A becomes Hit when Score is 4 (leftover boolVal) and Normal again when Done.
    var aJump=Jump("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8501",cellA,StateCond("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8511",cellA,"Normal"),
        $"<shape setStateG='{cellA}' setStateName='Hit' stateInclude='all' statesNot='are' stateName=''><stateLst /><dropLst /><hoverLst /></shape>");
    var bJump=Jump("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8502",cellB,ValueCond("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8512",score,"9","")+StateCond("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8513",cellA,"Hit","or"));
    var starts=StartState("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8521",cellA,"Hit",ValueCond("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8522",score,"4","False"))
        +StartState("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8523",cellA,"Normal",ValueCond("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8524",done,"0","True"));
    StoryProject Course(string a,string b,string slideTriggers,string extra="")
    {
        var slide=First.Replace("</shapeLst>",Cell(cellA,"Cell A",a)+Cell(cellB,"Cell B",b)+extra+"</shapeLst>").Replace("<opaque",$"<trigLst>{slideTriggers}</trigLst><opaque");
        var q=Open(Plan((StoryName,VariableStory()),(One,slide)));AddSlide(q);var saved=Target();q.SaveCopy(saved);return StoryProject.Open(saved);
    }
    var p=Course(aJump,bJump,starts);var before=p.GetPackagePartBytes(One);var beforeStory=p.GetPackagePartBytes(StoryName);
    var owners=p.GetPreviewObjectClickOwners();
    Require(owners.Single(owner=>owner.ObjectName=="Cell A").Jump is { Kind:StoryPreviewClickJumpKind.Next, DestinationSlidePartName:Two, IsConditional:true, AnyOf:false, StateConditions:[{ ObjectName:"Cell A", StateName:"Normal" }] }
        &&owners.Single(owner=>owner.ObjectName=="Cell B").Jump is { AnyOf:true, Conditions:[{ VariableName:"Score", Literal:9 }], StateConditions:[{ ObjectId:cellA, StateName:"Hit" }] },
        "The conditional click jumps were not read: "+string.Join(" | ",owners.Select(owner=>owner.ObjectName+" "+owner.Jump)));
    Require(p.GetPreviewSlideStartStateChanges() is [{ Change:{ TargetName:"Cell A", StateName:"Hit" }, Conditions:[{ VariableName:"Score", Literal:4, TrueFalseValue:null }] },
        { Change:{ StateName:"Normal" }, Conditions:[{ VariableName:"Completed", TrueFalseValue:true }] }],"The slide-start Change state actions were not read in source order with their conditions");
    StoryObject O(string name)=>p.Slides.Single(slide=>slide.PartName==One).Objects.Single(item=>item.Name==name);
    var slideOne=p.Slides.Single(slide=>slide.PartName==One);
    // Opened on slide Two, so the navigation below is a new visit that runs the start actions.
    var session=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==Two)){ RunStoredSlideStartActions=true };
    string StateA()=>session.ObjectStates.Single(item=>item.ObjectName=="Cell A").State;
    StoryPreviewObjectNumberDispatchResult Click(string name)
    {
        Require(session.TryObserveObjectActivation(O(name),StoryPreviewObjectActivationSource.MousePrimary,true,true),name+" was not activated");
        return session.DispatchStoredObjectNumberAdds();
    }
    session.NavigateTo(slideOne);
    Require(session.DrainSlideStartResults() is [{ StateChanges.Count:0 }]&&StateA()=="Normal","With Score 3 the start actions changed Cell A");
    Require(Click("Cell B") is { Jump:null, JumpNotTaken:{ DestinationSlidePartName:Two } }&&session.Snapshot.SlidePartName==One,"Cell B jumped although Score is 3 and Cell A is Normal");
    Require(Click("Cell A") is { Jump:{ DestinationSlidePartName:Two }, JumpNotTaken:null }&&session.Snapshot.SlidePartName==Two,"Cell A did not jump while Normal");
    // Score 4: the next visit's start sets Cell A to Hit, so Cell A stays and Cell B (A is Hit) jumps.
    Require(session.TrySetVariableByHand("Score","4")!=null,"Score was not set");session.NavigateTo(slideOne);
    Require(session.DrainSlideStartResults() is [{ BlockedReason:null, StateChanges:[{ ObjectName:"Cell A", PreviousState:"Normal", State:"Hit", BuiltIn:false }] }]&&StateA()=="Hit",
        "The start action did not set Cell A to Hit when Score is 4 (leftover boolVal)");
    Require(Click("Cell A") is { Jump:null, JumpNotTaken:{ } }&&session.Snapshot.SlidePartName==One,"Cell A jumped while Hit");
    Require(Click("Cell B") is { Jump:{ DestinationSlidePartName:Two } }&&session.Snapshot.SlidePartName==Two,"Cell B did not jump when Cell A is Hit (OR)");
    // Completed True: Hit then Normal in source order, so Cell A jumps again.
    Require(session.TrySetVariableByHand("Completed","True")!=null,"Completed was not set");session.NavigateTo(slideOne);
    Require(session.DrainSlideStartResults() is [{ StateChanges:[{ State:"Hit" }, { PreviousState:"Hit", State:"Normal" }] }]&&StateA()=="Normal","The start actions did not run in source order");
    Require(Click("Cell A") is { Jump:{ } }&&session.Snapshot.SlidePartName==Two,"Cell A did not jump after the start set it back to Normal");
    // With slide-start actions off the states are not set: Cell A starts Normal on every visit.
    var off=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==Two));Require(off.TrySetVariableByHand("Score","4")!=null,"Score was not set (off)");off.NavigateTo(slideOne);
    Require(off.ObjectStates.Single(item=>item.ObjectName=="Cell A").State=="Normal"&&off.DrainSlideStartResults().Count==0,"Start state changes ran while slide-start actions were off");
    Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&beforeStory.SequenceEqual(p.GetPackagePartBytes(StoryName))&&!p.IsDirty,"Reading or running the conditions changed the project");
    // Near misses: Cell A is left out (its jump, or the start action naming it, is not read).
    foreach(var (why,a,b,slideTriggers,extra) in new (string,string,string,string,string)[]{
        ("a state condition with op neq",Jump("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8501",cellA,StateCond("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8511",cellA,"Normal",op:"neq")),bJump,starts,""),
        ("a state the object does not have",Jump("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8501",cellA,StateCond("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8511",cellA,"Sunk")),bJump,starts,""),
        ("a condition on an object with a Hover state",Jump("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8501",cellA,StateCond("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8511",hover,"Normal")),bJump,starts,
            Cell(hover,"Hover cell","","<state g='efef0000-efef-4efe-8efe-efefefef8503' name='Normal'/><state g='efef0000-efef-4efe-8efe-efefefef8504' name='Hover'/>")),
        ("a conditional jump with a trigger after it",aJump+Jump("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8509",cellA,""),bJump,starts,""),
        ("a start action on an unmapped variable",aJump,bJump,StartState("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8521",cellA,"Hit",ValueCond("cdcd0000-cdcd-4cdc-8cdc-cdcdcdcd8522","55555555-5555-4555-8555-555555555551","4","")),""),
        ("a start action after a slide-start variable action",aJump,bJump,NativeStartTrigger("dddddddd-dddd-4ddd-8ddd-ddddddddd851","dddddddd-dddd-4ddd-8ddd-ddddddddd852","add","1")+starts,"")})
    {
        var q=Course(a,b,slideTriggers,extra);
        Require(q.GetPreviewObjectClickOwners().All(owner=>owner.ObjectName!="Cell A"),"Cell A was read as a click owner with "+why);
    }
});

Check("Preview controls set a tracked variable or show or hide a regular layer by hand: values are parsed by kind, a layer shown by hand runs its start actions, plays past the base end and runs its timeline-end jump, quiz feedback is refused, and the project is unchanged (round 84)",()=>
{
    // Round 84: the dice game's die roll is set by JavaScript and its die layers are shown by an OnMediaComplete trigger, neither
    // of which the preview runs; by hand the person sets the value or shows the layer, and the layer's own chain then runs.
    var dir=Path.Combine(Path.GetTempPath(),"sc-manual-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        var p=StoryProject.CreateNew(Path.Combine(dir,"course.story"),new());var part=p.Slides[0].PartName;
        p.CreateBlankSlide(p.Scenes.First(scene=>scene.Slides.Any(slide=>slide.PartName==part)),new(){Name="Branch B"});
        p.CreateVariable(new StoryNewVariableOptions{Name="Roll",Type=StoryVariableType.Number,DefaultValue="5"});
        p.CreateVariable(new StoryNewVariableOptions{Name="Attempts",Type=StoryVariableType.Number,DefaultValue="0"});
        p.CreateVariable(new StoryNewVariableOptions{Name="Flag",Type=StoryVariableType.TrueFalse,DefaultValue="false"});
        p.CreateVariable(new StoryNewVariableOptions{Name="Note",Type=StoryVariableType.Text,DefaultValue="hi"});
        StorySlide S()=>p.Slides.Single(slide=>slide.PartName==part);
        var L=p.CreateLayer(S(),new StoryNewLayerOptions{Name="Die",DurationMilliseconds=2000}).Id;
        var other=p.CreateLayer(S(),new StoryNewLayerOptions{Name="Other",DurationMilliseconds=4000}).Id;
        p.CreateSlideStartNumberAction(S(),"Attempts",StoryNumberOperation.Add,1,L);
        var jump=p.CreateSpecificSlideTrigger(S(),p.Slides.Single(slide=>slide.Name=="Branch B"),L);
        p.AddNumberEqualsCondition(S(),jump.Id,p.GetNumberEqualsConditionVariables(S(),jump.Id).Single(v=>v.Name=="Roll").Id,2);
        var slideBytes=p.GetPackagePartBytes(part);var storyBytes=p.GetPackagePartBytes("story/story.xml");var pending=p.PendingChanges;
        var session=new StoryPreviewSession(p);
        Require(session.ManualVariables.Select(item=>item.Name+":"+item.Kind+":"+item.Value).SequenceEqual(new[]{"Attempts:Number:0","Roll:Number:5","Flag:TrueFalse:False","Note:Text:hi"}),
            "The variables offered by hand were not every tracked one, by kind then name: "+string.Join(", ",session.ManualVariables));
        Require(session.ManualLayers.Select(layer=>layer.LayerName).SequenceEqual(new[]{"Die","Other"}),"The layers offered by hand were not the slide's regular layers in order");
        // Values: parsed by kind; a wrong form, a non-finite number, over-long text or an unknown variable changes nothing.
        Require(session.TrySetVariableByHand("roll"," 7 ") is { VariableName:"Roll", Kind:StoryPreviewManualVariableKind.Number, PreviousValue:"5", Value:"7" }&&session.NumberValues["Roll"]==7,"A Number was not set by hand (name in any case)");
        foreach(var bad in new[]{"seven","NaN","Infinity","1e400",""}) Require(session.TrySetVariableByHand("Roll",bad)==null&&session.NumberValues["Roll"]==7,"A Number took a bad value: "+bad);
        Require(session.TrySetVariableByHand("Flag","TRUE") is { Kind:StoryPreviewManualVariableKind.TrueFalse, PreviousValue:"False", Value:"True" }&&session.BooleanValues["Flag"]
            &&session.TrySetVariableByHand("Flag","yes")==null&&session.BooleanValues["Flag"],"A True/False was not set by hand, or took a bad value");
        Require(session.TrySetVariableByHand("Note","a b") is { Kind:StoryPreviewManualVariableKind.Text, PreviousValue:"hi", Value:"a b" }&&session.TextValues["Note"]=="a b"
            &&session.TrySetVariableByHand("Note",new string('x',4097))==null&&session.TrySetVariableByHand("Missing","1")==null,"A Text was not set by hand, or over-long text or an unknown name was taken");
        // Layers: shown by hand at the base end, the layer runs its start action, plays 2 s past the end and hides on Hide by hand.
        var end=session.Snapshot.DurationMilliseconds;session.Seek(end);
        Require(session.TryShowLayerByHand(L) is { LayerName:"Die", Shown:true, StartChanges:[var started] }&&started.Contains("Attempts from 0 to 1",StringComparison.Ordinal)
            &&session.Snapshot.IsPlaying&&session.VisibleLayers is [{ LayerName:"Die" }]&&session.NumberValues["Attempts"]==1,"Showing the layer by hand did not run its start action or start the clock past the base end");
        Require(session.TryHideLayerByHand(L) is { Shown:false, LayerName:"Die" }&&session.VisibleLayers.Count==0&&session.TryHideLayerByHand(L)==null&&session.TryHideLayerByHand(other)==null,
            "Hiding by hand did not hide the visible layer once, or hid a layer that was not visible");
        // Roll is 7, so the layer's end runs no jump; set Roll to 2 by hand and the shown layer's end jumps to Branch B.
        Require(session.TryShowLayerByHand(L)!=null,"The layer was not shown again");session.Advance(2000);
        Require(session.PendingLayerEndCount==1&&session.DispatchLayerTimelineEnds() is [{ Jump:null }]&&session.Snapshot.SlidePartName==part,"With Roll 7 the layer's end jumped");
        session.Seek(end);Require(session.TrySetVariableByHand("Roll","2")!=null&&session.TryShowLayerByHand(L)!=null&&session.NumberValues["Attempts"]==3,"Roll was not set or the layer not shown a third time");
        session.Advance(2000);
        Require(session.DispatchLayerTimelineEnds() is [{ LayerName:"Die", Jump:{ DestinationSlideName:"Branch B" } }]&&session.Snapshot.SlideName=="Branch B"&&session.ManualLayers.Count==0
            &&session.TryShowLayerByHand(L)==null,"Setting the value and showing the layer by hand did not run the layer's conditional end jump, or a layer of another slide was shown");
        Require(slideBytes.SequenceEqual(p.GetPackagePartBytes(part))&&storyBytes.SequenceEqual(p.GetPackagePartBytes("story/story.xml"))&&p.PendingChanges==pending,"The controls by hand changed the project");
        // A quiz feedback layer is not offered or shown by hand: it has its own buttons.
        var xml=XDocument.Parse(Text(p,part));var ns=xml.Root!.Name.Namespace;
        var die=xml.Root!.Element(ns+"sldLayerLst")!.Elements(ns+"sldLayer").Single(layer=>((string?)layer.Attribute("g")??"").Equals(other,StringComparison.OrdinalIgnoreCase));
        die.Name=ns+"feedBackLayer";p.ApplyPackageChanges(Plan((part,xml.Declaration+xml.ToString(SaveOptions.DisableFormatting))),Plan(),Array.Empty<string>());
        var quiz=new StoryPreviewSession(p);
        Require(quiz.QuizFeedbackLayers.Any(layer=>layer.LayerName=="Other")&&!quiz.ManualLayers.Any(layer=>layer.LayerName=="Other")&&quiz.TryShowLayerByHand(other)==null&&quiz.VisibleLayers.Count==0,
            "A quiz feedback layer was offered or shown by hand");
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
});

Check("Object click jumps and Show or Hide layer actions in Storyline 3.130's own save spelling are read and listed as native, and near misses are not (round 80)",()=>
{
    // Round 80 (survey-r80.py over Storyline 3.130's own saves: 48 Next, 8 Previous, 8 Show/Hide layer clicks): the save adds
    // the navigation attributes, setstateop='ass' on the shape, positiveCompletion and the random attributes at their
    // defaults on the operand, and a no-op SeekTimeline before the frame.
    const string layerId="abab0000-abab-4bab-8bab-abababab0081",seekNoOp="timeSeconds='0' cuePoint='-1'";
    string Saved130(string trigger,string random="useRandom='false' randomMin='0' randomMax='0'",string seek=seekNoOp,string op="ass",string frame="<frame restore='true'/>")=>trigger
        .Replace("><keyPress"," NavigationIntent='Unspecified' NavigationState='None'><keyPress")
        .Replace("<shape setStateName=''",$"<shape setStateName='' setstateop='{op}'")
        .Replace("time='PT0S' cuePoint='0'>",$"positiveCompletion='true' time='PT0S' cuePoint='0' {random}>")
        .Replace("<interaction/><frame restore='true'/>",$"<interaction/><SeekTimeline target='00000000-0000-0000-0000-000000000000' {seek} variableReference='false' useRelativeTime='false' relativeTime='NaN' modifyPlaybackState='false' playbackState='Play'/>{frame}");
    string Click(string id,string action,string subtype,string layer="<sldLayer/>")=>NativeStartTrigger(id,id.Replace("abab","acac"),"ass","0").Replace("event='OnStart'","event='OnClick'")
        .Replace("action='adjustVar' actSubType='next'",$"action='{action}' actSubType='{subtype}'").Replace("<sldLayer/>",layer).Replace("varG='22222222-2222-4222-8222-222222222221' ","");
    string Owner(string name,string id,string triggers)=>$"<roundRect g='{id}' name='{name}' zOrder='2'><loc l='300' t='100' r='450' b='150'/><trigLst>{triggers}</trigLst></roundRect>";
    StoryProject Course(string next,string show,string hide)
    {
        var slide=First.Replace("</shapeLst>",Owner("Next button","bbbb0000-bbbb-4bbb-8bbb-bbbbbbbb0081",next)+Owner("Open details","bbbb0000-bbbb-4bbb-8bbb-bbbbbbbb0082",show)+"</shapeLst>")
            .Replace("<opaque",$"<sldLayerLst><sldLayer g='{layerId}' name='Details' stop='false' modal='false'><shapeLst>{Owner("Details close","bbbb0000-bbbb-4bbb-8bbb-bbbbbbbb0083",hide)}</shapeLst></sldLayer></sldLayerLst><opaque");
        var q=Open(Plan((StoryName,VariableStory()),(One,slide)));AddSlide(q);var saved=Target();q.SaveCopy(saved);return StoryProject.Open(saved);
    }
    string Next(Func<string,string> form)=>form(Click("abab0000-abab-4bab-8bab-abababab0091","jumpToSlide","next"));
    string Show(Func<string,string> form)=>form(Click("abab0000-abab-4bab-8bab-abababab0092","showSubSlide","next",$"<sldLayer showG='{layerId}'/>"));
    string Hide(Func<string,string> form)=>form(Click("abab0000-abab-4bab-8bab-abababab0093","hideSubSlide","me"));
    var p=Course(Next(t=>Saved130(t)),Show(t=>Saved130(t)),Hide(t=>Saved130(t)));var before=p.GetPackagePartBytes(One);
    var owners=p.GetPreviewObjectClickOwners();
    Require(owners.Count==3&&owners.Single(owner=>owner.ObjectName=="Next button") is { ActionCount:0, NotRunActions.Count:0, Jump:{ Kind:StoryPreviewClickJumpKind.Next, DestinationSlidePartName:Two } }
        &&owners.Single(owner=>owner.ObjectName=="Open details") is { NotRunActions.Count:0, LayerActions:[{ Kind:StoryPreviewLayerActionKind.Show, LayerId:layerId, LayerName:"Details" }] }
        &&owners.Single(owner=>owner.ObjectName=="Details close") is { LayerId:layerId, NotRunActions.Count:0, LayerActions:[{ Kind:StoryPreviewLayerActionKind.Hide, LayerName:"Details" }] },
        "Storyline 3.130's saved click jump or layer actions were not read as native: "+string.Join(" | ",owners.Select(owner=>owner.ObjectName+" "+string.Join(",",owner.NotRunActions))));
    StoryObject Base(StoryProject q,string name)=>q.Slides.Single(slide=>slide.PartName==One).Objects.Single(item=>item.Name==name);
    Require(p.GetObjectNumberActions(Base(p,"Next button")) is [{ IsNumber:false, JumpKind:StoryPreviewClickJumpKind.Next, TriggerId:"abab0000-abab-4bab-8bab-abababab0091" }]
        &&p.GetObjectNumberActions(Base(p,"Open details")) is [{ LayerId:layerId, TriggerId:"abab0000-abab-4bab-8bab-abababab0092" }],
        "The 3.130 click actions were not listed for editing");
    var session=new StoryPreviewSession(p,p.Slides.Single(slide=>slide.PartName==One));
    Require(session.TryObserveObjectActivation(Base(p,"Next button"),StoryPreviewObjectActivationSource.MousePrimary,true,true)
        &&session.DispatchStoredObjectNumberAdds() is { Jump:{ Kind:StoryPreviewClickJumpKind.Next } }&&session.Snapshot.SlidePartName==Two
        &&before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty,"The 3.130 Next click did not run in the preview, or reading it changed the project");
    // Near misses stay unmapped: a random range, a real seek, another setstateop, a frame that names an Else action.
    foreach(var (why,form) in new (string,Func<string,string>)[]{
        ("a random range",t=>Saved130(t,random:"useRandom='true' randomMin='1' randomMax='6'")),
        ("a real seek",t=>Saved130(t,seek:"timeSeconds='3' cuePoint='-1'")),
        ("another setstateop",t=>Saved130(t,op:"toggle")),
        ("a frame with actionG",t=>Saved130(t,frame:"<frame restore='true' actionG='abab0000-abab-4bab-8bab-abababab0099'/>"))})
    {
        var q=Course(Next(form),Show(form),Hide(form));
        Require(q.GetPreviewObjectClickOwners().All(owner=>owner.Jump==null&&owner.LayerActions is not { Count:>0 })&&q.GetObjectNumberActions(Base(q,"Next button")).Count==0
            &&q.GetObjectNumberActions(Base(q,"Open details")).Count==0,"A 3.130-form click action with "+why+" was read as native");
    }
});

Check("Slide-start Number actions in Storyline 3.130's own save spelling are read as native, and near misses are not (round 79)",()=>
{
    // Round 79 (r79rt capture): Storyline 3.130's save adds setstateop='ass' on the shape, positiveCompletion, useRandom,
    // randomMin and randomMax on the operand, a no-op SeekTimeline before the frame, and the navigation attributes.
    string Saved130(string id,string version,string op,string literal,string random="useRandom='false' randomMin='0' randomMax='0'",string seek="timeSeconds='0' cuePoint='-1'")=>
        NativeStartTrigger(id,version,op,literal," NavigationIntent='Unspecified' NavigationState='None'")
        .Replace("<shape setStateName=''","<shape setStateName='' setstateop='ass'")
        .Replace("time='PT0S' cuePoint='0'>",$"positiveCompletion='true' time='PT0S' cuePoint='0' {random}>")
        .Replace("<interaction/><frame",$"<interaction/><SeekTimeline target='00000000-0000-0000-0000-000000000000' {seek} variableReference='false' useRelativeTime='false' relativeTime='NaN' modifyPlaybackState='false' playbackState='Play'/><frame");
    var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(Saved130("dddddddd-dddd-4ddd-8ddd-ddddddddddd1","dddddddd-dddd-4ddd-8ddd-ddddddddddd2","add","1")
        +Saved130("dddddddd-dddd-4ddd-8ddd-ddddddddddd3","dddddddd-dddd-4ddd-8ddd-ddddddddddd4","ass","4")))));
    var beforeSlide=p.GetPackagePartBytes(One);
    Require(p.GetPreviewSlideStartNumberCandidates() is [
        { Event:"OnStart", VariableName:"Score", Operation:StoryNumberOperation.Add, Literal:1, Order:0, TriggerId:"dddddddd-dddd-4ddd-8ddd-ddddddddddd1" },
        { Operation:StoryNumberOperation.Assign, Literal:4, Order:1, TriggerId:"dddddddd-dddd-4ddd-8ddd-ddddddddddd3" }],
        "Storyline 3.130's saved start actions were not read as native Number actions");
    Require(beforeSlide.SequenceEqual(p.GetPackagePartBytes(One))&&!p.IsDirty,"Reading the 3.130 form changed the slide");
    foreach(var nearMiss in new[]{
        Saved130("dddddddd-dddd-4ddd-8ddd-ddddddddddd5","dddddddd-dddd-4ddd-8ddd-ddddddddddd6","add","1",random:"useRandom='true' randomMin='1' randomMax='6'"),
        Saved130("dddddddd-dddd-4ddd-8ddd-ddddddddddd5","dddddddd-dddd-4ddd-8ddd-ddddddddddd6","add","1",random:"useRandom='false' randomMin='0' randomMax='5'"),
        Saved130("dddddddd-dddd-4ddd-8ddd-ddddddddddd5","dddddddd-dddd-4ddd-8ddd-ddddddddddd6","add","1",seek:"timeSeconds='3' cuePoint='-1'"),
        Saved130("dddddddd-dddd-4ddd-8ddd-ddddddddddd5","dddddddd-dddd-4ddd-8ddd-ddddddddddd6","add","1").Replace("setstateop='ass'","setstateop='toggle'")})
    {
        var q=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(nearMiss))));
        Require(q.GetPreviewSlideStartNumberCandidates().Count==0,"A 3.130-form near miss was read as a plain Number action: "+nearMiss);
    }
});

Check("A regular layer's own timeline-end jumps are created, listed, ordered, renamed, enabled, deleted and given every mapped condition kind and an Else, apart from the slide's list, mapped by the flow map and undone exactly (round 79)",()=>
{
    // Round 79: Storyline stores a layer's "when the timeline ends on this layer" jumps in the layer's own trigLst with the
    // same OnEnd/jumpToSlide form as a slide's (282 corpus layer triggers, all Number equals: a layer that dispatches on a
    // rolled value). The trigger and condition editors resolve that list the same way.
    var dir=Path.Combine(Path.GetTempPath(),"sc-layertrig-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
    try
    {
        var p=StoryProject.CreateNew(Path.Combine(dir,"course.story"),new());var part=p.Slides[0].PartName;
        foreach(var name in new[]{"Branch A","Branch B","Finish"}) p.CreateBlankSlide(p.Scenes.First(scene=>scene.Slides.Any(slide=>slide.PartName==part)),new(){Name=name});
        p.CreateVariable(new StoryNewVariableOptions{Name="Roll",Type=StoryVariableType.Number,DefaultValue="1"});
        p.CreateVariable(new StoryNewVariableOptions{Name="Target",Type=StoryVariableType.Number,DefaultValue="3"});
        p.CreateVariable(new StoryNewVariableOptions{Name="Done",Type=StoryVariableType.TrueFalse,DefaultValue="false"});
        p.CreateVariable(new StoryNewVariableOptions{Name="Answer",Type=StoryVariableType.Text,DefaultValue="Yes"});
        StorySlide S()=>p.Slides.Single(slide=>slide.PartName==part);StorySlide Named(string name)=>p.Slides.Single(slide=>slide.Name==name);
        var layer=p.CreateLayer(S(),new StoryNewLayerOptions{Name="Dispatch",DurationMilliseconds=2000});var L=layer.Id;
        var start=p.CreateSlideStartNumberAction(S(),"Roll",StoryNumberOperation.Add,1,L);
        var original=p.GetPackagePartBytes(part);
        const string missing="aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
        Require(p.CanCreateRelativeSlideTrigger(S(),L)&&!p.CanCreateRelativeSlideTrigger(S(),missing)&&p.GetReorderableSlideTriggers(S(),L).Count==0
            &&p.GetSpecificSlideTriggerTargets(S(),L).Count==4&&!p.CanCreateSpecificSlideTrigger(S(),Named("Finish"),missing),"Layer trigger authoring availability is wrong");
        Reject(()=>p.CreateRelativeSlideTrigger(S(),StoryRelativeTriggerTarget.Next,missing));
        Require(original.SequenceEqual(p.GetPackagePartBytes(part)),"A refused layer trigger changed the slide");
        var t1=p.CreateSpecificSlideTrigger(S(),Named("Branch A"),L);var t2=p.CreateSpecificSlideTrigger(S(),Named("Branch B"),L);
        var t3=p.CreateRelativeSlideTrigger(S(),StoryRelativeTriggerTarget.Next,L);var t4=p.CreateRelativeSlideTrigger(S(),StoryRelativeTriggerTarget.Previous,L);
        Require(t1.Display=="Jump to Branch A when layer timeline ends"&&t3.Display=="Next slide when layer timeline ends"&&t3.Event=="OnEnd"&&t3.Action=="jumpToSlide",
            "Layer triggers were not named or stored as timeline-end jumps");
        // Written into the layer's own list, after its start action, in Storyline's full trigger form; the slide's list stays empty.
        var xml=XDocument.Parse(Text(p,part));
        var layerList=xml.Root!.Elements().Single(element=>element.Name.LocalName=="sldLayerLst").Elements().Single().Elements().Single(element=>element.Name.LocalName=="trigLst");
        var slideList=xml.Root!.Elements().Single(element=>element.Name.LocalName=="trigLst");
        Require(!slideList.HasElements&&layerList.Elements().Select(element=>element.Attribute("g")!.Value).SequenceEqual(new[]{start,t1.Id,t2.Id,t3.Id,t4.Id})
            &&layerList.Elements().Skip(1).All(trigger=>trigger.Attribute("verG")!=null&&trigger.Attribute("edit")?.Value=="all"&&trigger.Attribute("group")?.Value=="none"
                &&trigger.Element(trigger.Name.Namespace+"data")!.Elements().Count()==11&&trigger.Element(trigger.Name.Namespace+"data")!.Attribute("event")!.Value=="OnEnd")
            &&p.GetReorderableSlideTriggers(S()).Count==0&&p.GetReorderableSlideTriggers(S(),L).Select(item=>item.Id).SequenceEqual(new[]{t1.Id,t2.Id,t3.Id,t4.Id})
            &&p.GetSlideStartActions(S(),L) is [{ TriggerId:var listedStart }]&&listedStart==start,"The layer triggers were not written to the layer's own list in Storyline's form, apart from the slide's");
        string V(string name)=>p.GetNumberEqualsConditionVariables(S(),t1.Id).Select(v=>(v.Name,v.Id)).Concat(p.GetTrueFalseConditionVariables(S(),t1.Id).Select(v=>(v.Name,v.Id)))
            .Concat(p.GetTextConditionVariables(S(),t1.Id).Select(v=>(v.Name,v.Id))).Distinct().Single(v=>v.Name==name).Id;
        // Every condition kind on layer triggers, and an Else.
        var c1=p.AddNumberEqualsCondition(S(),t1.Id,V("Roll"),1);
        p.AddNumberEqualsCondition(S(),t2.Id,V("Roll"),2);p.AddTrueFalseCondition(S(),t2.Id,V("Done"),true,StoryConditionJoin.Or);
        p.SetTriggerElse(S(),t2.Id,p.GetTriggerElseChoices(S(),t2.Id).Single(choice=>choice.DestinationSlideName=="Finish"));
        p.AddTextCondition(S(),t3.Id,V("Answer"),StoryTextComparison.EqualIgnoreCase,"yes");
        var compared=p.AddVariableComparisonCondition(S(),t3.Id,V("Roll"),V("Target"),"lt");
        var layerConditions=p.GetEditableNumberEqualsConditions(S(),L);
        Require(layerConditions.Count==5&&layerConditions.All(item=>item.IsOnLayer&&item.LayerId==L)&&p.GetEditableNumberEqualsConditions(S()).Count==0
            &&p.GetEditableNumberEqualsConditions(S(),null).Count==5&&p.GetTriggerElse(S(),t2.Id) is { Display:"Else: Jump to slide Finish" }
            &&layerConditions.Select(item=>item.Display).SequenceEqual(new[]{"Jump to Branch A when layer timeline ends: Roll == 1","Jump to Branch B when layer timeline ends: Roll == 2",
                "Jump to Branch B when layer timeline ends: Done = True","Next slide when layer timeline ends: Answer = \"yes\" (ignore case)","Next slide when layer timeline ends: Roll < Target"}),
            "The layer conditions were not listed for the layer only");
        // List edits on a list whose triggers hold mapped conditions (round 79): order, rename, enable, delete.
        p.ReorderSlideTrigger(S(),t3.Id,StoryTriggerOrder.Earlier);p.ReorderSlideTrigger(S(),t3.Id,StoryTriggerOrder.Earlier);
        p.RenameSlideTrigger(S(),t1.Id,"Roll one");p.SetSlideTriggerEnabled(S(),t4.Id,false);
        Require(p.GetReorderableSlideTriggers(S(),L).Select(item=>(item.Id,item.IsEnabled)).SequenceEqual(new[]{(t3.Id,true),(t1.Id,true),(t2.Id,true),(t4.Id,false)})
            &&p.GetReorderableSlideTriggers(S(),L)[1].Display=="Roll one"&&p.CanDeleteSlideTrigger(S(),t1.Id)
            &&XDocument.Parse(Text(p,part)).Root!.Elements().Single(element=>element.Name.LocalName=="sldLayerLst").Elements().Single().Elements().Single(element=>element.Name.LocalName=="trigLst")
                .Elements().First().Attribute("g")!.Value==start,"Ordering, renaming or disabling conditional layer triggers failed, or the start action moved");
        // The flow map names the layer and summarizes each condition; the base-slide preview plans leave layer triggers out.
        var links=p.NavigationLinks.Where(link=>link.SourceLayerName=="Dispatch").ToArray();
        Require(links.Length==5&&links.Single(link=>link.TriggerId==t1.Id).ConditionSummary=="Roll == 1"
            &&links.Single(link=>link.TriggerId==t2.Id).ConditionSummary=="Roll == 2 OR Done == true"
            &&links.Single(link=>link.TriggerId==t3.Id).ConditionSummary=="Answer == \"yes\" (ignore case) AND Roll < Target"
            &&links.Single(link=>link.IsElseBranch).ConditionSummary.StartsWith("Otherwise (parent condition: Roll == 2 OR Done == true)",StringComparison.Ordinal),
            "The flow map did not map the layer's jumps and conditions");
        Require(p.GetPreviewRelativeTriggerPlan().All(rule=>rule.RuleId!=t3.Id&&rule.RuleId!=t4.Id)&&p.GetPreviewNumberEqualsRelativeTriggerPlan().All(rule=>rule.RuleId!=t3.Id),
            "Layer timeline-end jumps entered the base-slide preview plan");
        // The slide's own list is separate: adding a slide trigger and a condition leaves the layer's list alone, and a slide list
        // whose trigger has a condition still takes another trigger (round 79).
        var slideNext=p.CreateRelativeSlideTrigger(S(),StoryRelativeTriggerTarget.Next);p.AddNumberEqualsCondition(S(),slideNext.Id,V("Roll"),5,StoryNumberComparison.Greater);
        var slidePrevious=p.CreateRelativeSlideTrigger(S(),StoryRelativeTriggerTarget.Previous);p.ReorderSlideTrigger(S(),slidePrevious.Id,StoryTriggerOrder.Earlier);
        Require(p.GetReorderableSlideTriggers(S()).Select(item=>item.Id).SequenceEqual(new[]{slidePrevious.Id,slideNext.Id})&&p.GetEditableNumberEqualsConditions(S()) is [{ Display:var shown }]
            &&shown=="Next slide when timeline ends: Roll > 5"&&p.GetReorderableSlideTriggers(S(),L).Count==4&&p.GetEditableNumberEqualsConditions(S(),L).Count==5,"The slide and layer lists mixed");
        // Edits and deletion by id find the layer list; renaming a variable updates layer conditions too.
        p.UpdateNumberCondition(S(),c1.Id,StoryNumberComparison.GreaterOrEqual,7);
        p.UpdateVariableComparisonCondition(S(),compared.Id,V("Roll"),V("Target"),"lte");
        Require(p.GetEditableNumberEqualsConditions(S(),L).Select(item=>item.Display).Contains("Roll one: Roll >= 7")
            &&p.GetEditableNumberEqualsConditions(S(),L).Select(item=>item.Display).Contains("Next slide when layer timeline ends: Roll <= Target"),"Editing layer conditions failed");
        Require(p.CanRenameNumberVariableReferencedOnlyByMappedConditions("Target"),"A variable used only by mapped layer and slide conditions could not be renamed");
        p.RenameNumberVariableReferencedOnlyByMappedConditions("Target","Goal");
        Require(p.GetEditableNumberEqualsConditions(S(),L).Select(item=>item.Display).Contains("Next slide when layer timeline ends: Roll <= Goal"),"Renaming did not reach the layer condition");
        p.DeleteSlideTrigger(S(),t4.Id);p.DeleteSlideTrigger(S(),t2.Id);
        Require(p.GetReorderableSlideTriggers(S(),L).Select(item=>item.Id).SequenceEqual(new[]{t3.Id,t1.Id})&&p.GetEditableNumberEqualsConditions(S(),L).Count==3
            &&p.NavigationLinks.Count(link=>link.SourceLayerName=="Dispatch")==2,"Deleting conditional layer triggers failed");
        // Everything above is one Undo step each.
        while(p.CanUndo&&!original.SequenceEqual(p.GetPackagePartBytes(part))) p.Undo();
        Require(original.SequenceEqual(p.GetPackagePartBytes(part))&&p.GetSlideStartActions(S(),L).Count==1,"Undo did not restore the exact slide");
        var saved=Path.Combine(dir,"saved.story");p.Redo();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);
        Require(reopened.GetReorderableSlideTriggers(reopened.Slides.Single(slide=>slide.PartName==part),L) is [{ Display:"Jump to Branch A when layer timeline ends" }],"A saved layer trigger did not read back");
    }
    finally { try { Directory.Delete(dir,true); } catch (IOException) { } }
    // Lists outside the mapped forms stay read-only: a layer whose trigger holds an unmapped (state) condition, and a quiz
    // feedback layer. The slide's own list keeps working beside them.
    const string gate="cccccccc-cccc-4ccc-8ccc-cccccccc7901",feedback="cccccccc-cccc-4ccc-8ccc-cccccccc7902";
    var state="<trigCond g='cccccccc-cccc-4ccc-8ccc-cccccccc7903' verG='cccccccc-cccc-4ccc-8ccc-cccccccc7904' op='ass' dataType='state' andOr='and'/>";
    var block=NavTrigger("cccccccc-cccc-4ccc-8ccc-cccccccc7905","Gate jump","next",conditions:state).Replace("OnTimelineStart","OnEnd");
    var source=First.Replace("<opaque",$"<trigLst/><sldLayerLst><sldLayer g='{gate}' name='Gate'><shapeLst/><trigLst>{block}</trigLst></sldLayer>"
        +$"<feedBackLayer g='{feedback}' name='' defaultName='Correct'><shapeLst/><trigLst/></feedBackLayer></sldLayerLst><opaque");
    var q=Open(Plan((StoryName,VariableStory()),(One,source)));AddSlide(q);StorySlide Q()=>q.Slides.Single(slide=>slide.PartName==One);var before=q.GetPackagePartBytes(One);
    Require(q.GetReorderableSlideTriggers(Q(),gate).Count==0&&!q.CanCreateRelativeSlideTrigger(Q(),gate)&&q.GetEditableNumberEqualsConditions(Q(),gate).Count==0
        &&!q.CanCreateRelativeSlideTrigger(Q(),feedback)&&!q.CanDeleteSlideTrigger(Q(),"cccccccc-cccc-4ccc-8ccc-cccccccc7905")&&q.CanCreateRelativeSlideTrigger(Q()),
        "A layer list outside the mapped forms, or a feedback layer, was editable, or it blocked the slide's own list");
    Reject(()=>q.CreateRelativeSlideTrigger(Q(),StoryRelativeTriggerTarget.Next,gate));Reject(()=>q.CreateRelativeSlideTrigger(Q(),StoryRelativeTriggerTarget.Next,feedback));
    Require(before.SequenceEqual(q.GetPackagePartBytes(One)),"A refused layer edit changed the slide");
});
Check("Variable comparisons are written in Storyline 3.130's native form for every type and operator, listed, switched, edited, summarized, previewed and undone exactly (round 78)",()=>
{
    // Round 78 capture: switching the Trigger Wizard's "value" to "variable" changes dataType to "var" and sets varG2 to
    // the chosen variable of the same type; the literal stays as it was. Score 3, Target 5; Completed false, Flag false;
    // Greeting "Hello", Expected "hello".
    const string triggerId="77777777-7777-4777-8777-7777777777d1",greeting="11111111-1111-4111-8111-111111111111",score="22222222-2222-4222-8222-222222222221",completed="33333333-3333-4333-8333-333333333331";
    const string target="66666666-6666-4666-8666-666666666661",flag="66666666-6666-4666-8666-666666666663",expected="66666666-6666-4666-8666-666666666665",zoom="44444444-4444-4444-8444-444444444441",random="55555555-5555-4555-8555-555555555551";
    const string empty="00000000-0000-0000-0000-000000000000";
    const string extra="<var g='66666666-6666-4666-8666-666666666661' verG='66666666-6666-4666-8666-666666666662' name='Target' dataType='number' val='5' type='user' isRandom='false' defaultEmptyIfZero='false'/>"
        +"<var g='66666666-6666-4666-8666-666666666663' verG='66666666-6666-4666-8666-666666666664' name='Flag' dataType='bool' val='false' type='user' isRandom='false' defaultEmptyIfZero='false'/>"
        +"<var g='66666666-6666-4666-8666-666666666665' verG='66666666-6666-4666-8666-666666666666' name='Expected' dataType='string' val='hello' type='user' isRandom='false' defaultEmptyIfZero='false'/>";
    StoryProject Fresh(string? story=null,string conditions=""){var block=NavTrigger(triggerId,"Gate","next",conditions:conditions).Replace("OnTimelineStart","OnEnd");var p=Open(Plan((StoryName,story??VariableStory(extra)),(One,TriggerSlide(block))));AddSlide(p);return p;}
    StorySlide S(StoryProject p)=>p.Slides.Single(slide=>slide.PartName==One);
    XElement[] Conditions(StoryProject p)=>XDocument.Parse(Text(p,One)).Descendants().Single(element=>element.Name.LocalName=="condLst"&&element.Parent!.Name.LocalName=="trig").Elements().ToArray();
    bool Runs(StoryProject r){var session=new StoryPreviewSession(r,S(r));session.DrainEvents();session.Play();session.Advance(session.Snapshot.DurationMilliseconds);return session.DispatchStoredNumberEqualsRelativeActions().ActionsApplied==1&&session.Snapshot.SlidePartName==Two;}
    string Summary(StoryProject p)=>p.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary;
    {
        var p=Fresh();
        Require(p.GetVariableComparisonVariables(S(p),triggerId).Select(variable=>(variable.Name,variable.Type)).SequenceEqual(new[]{("Score",StoryConditionVariableType.Number),("Target",StoryConditionVariableType.Number),
                ("Completed",StoryConditionVariableType.TrueFalse),("Flag",StoryConditionVariableType.TrueFalse),("Greeting",StoryConditionVariableType.Text),("Expected",StoryConditionVariableType.Text)})
            &&p.GetComparisonPartners(score) is [{ Name:"Target" }]&&p.GetComparisonPartners(flag) is [{ Name:"Completed" }]&&p.GetComparisonPartners(random).Count==0&&p.GetComparisonPartners(zoom).Count==0
            &&p.CanAddVariableComparison(S(p),triggerId),"The comparable variables or their partners were not the mapped user variables of one type");
        var lone=Fresh(VariableStory());
        Require(lone.GetVariableComparisonVariables(S(lone),triggerId).Count==0&&!lone.CanAddVariableComparison(S(lone),triggerId),"A variable with no partner of its type was offered for a comparison");
        Require(StoryVariableComparisons.Operators(StoryConditionVariableType.Number).Select(o=>o.Token).SequenceEqual(new[]{"eq","noteq","lt","lte","gt","gte"})
            &&StoryVariableComparisons.Operators(StoryConditionVariableType.TrueFalse).Select(o=>o.Token).SequenceEqual(new[]{"eq"})
            &&StoryVariableComparisons.Operators(StoryConditionVariableType.Text).Select(o=>o.Label).SequenceEqual(StoryTextComparisons.All.Select(StoryTextComparisons.Label)),"The operator lists did not follow the variable type");
        var original=p.GetPackagePartBytes(One);
        foreach(var (why,first,second,token) in new[]{("two types",score,flag,"eq"),("the same variable",score,score,"eq"),("a True/False order",completed,flag,"lt"),("a Number ignore-case",score,target,"eqIgnore"),
            ("a Text order",greeting,expected,"gt"),("a random variable",score,random,"eq"),("a built-in variable",completed,zoom,"eq"),("an unknown token",score,target,"ne")})
            Reject(()=>p.AddVariableComparisonCondition(S(p),triggerId,first,second,token));
        Reject(()=>p.AddVariableComparisonCondition(S(p),triggerId,score,target,"eq",(StoryConditionJoin)7));
        Require(original.SequenceEqual(p.GetPackagePartBytes(One)),"A refused comparison changed the source");
    }
    var cases=new (string First,string Other,string Token,bool Runs,string Display,string Summary,string Bool)[]
    {
        (score,target,"eq",false,"Score == Target","Score == Target",""),(score,target,"noteq",true,"Score != Target","Score != Target",""),
        (score,target,"lt",true,"Score < Target","Score < Target",""),(score,target,"lte",true,"Score <= Target","Score <= Target",""),
        (score,target,"gt",false,"Score > Target","Score > Target",""),(target,score,"gte",true,"Target >= Score","Target >= Score",""),
        (completed,flag,"eq",true,"Completed = Flag","Completed == Flag","True"),
        (greeting,expected,"eq",false,"Greeting = Expected","Greeting == Expected",""),(greeting,expected,"eqIgnore",true,"Greeting = Expected (ignore case)","Greeting == Expected (ignore case)",""),
        (greeting,expected,"noteq",true,"Greeting ≠ Expected","Greeting != Expected",""),(expected,greeting,"noteqIgnore",false,"Expected ≠ Greeting (ignore case)","Expected != Greeting (ignore case)",""),
    };
    foreach(var item in cases)
    {
        var p=Fresh();var original=p.GetPackagePartBytes(One);
        var c=p.AddVariableComparisonCondition(S(p),triggerId,item.First,item.Other,item.Token);var x=Conditions(p).Single();var isText=item.First is greeting or expected;
        Require(x.Attributes().Count()==13&&(string?)x.Attribute("g")==c.Id&&(string?)x.Attribute("verG")==c.VersionId&&(string?)x.Attribute("op")==item.Token&&(string?)x.Attribute("strVal1")==""&&(string?)x.Attribute("strVal2")==""
            &&(string?)x.Attribute("boolVal")==item.Bool&&(string?)x.Attribute("floatVal1")=="0"&&(string?)x.Attribute("floatVal2")=="0"&&(string?)x.Attribute("varG")==item.First&&(string?)x.Attribute("varG2")==item.Other
            &&(string?)x.Attribute("dataType")=="var"&&(string?)x.Attribute("andOr")=="and"&&(string?)x.Attribute("lightBox")=="false"
            &&x.Elements().First() is { Name.LocalName:"shapeState" } state&&(string?)state.Attribute("shapeG")==empty
            &&x.Elements().Count()==(isText?2:1)&&(!isText||x.Elements().Last() is { Name.LocalName:"localizedValue1", HasAttributes:false } localized&&!localized.Nodes().Any())
            &&c.OtherVariableId==item.Other&&c.Operator==item.Token,$"The {item.Token} comparison was not written in Storyline 3.130's native form");
        var saved=Target();p.SaveCopy(saved);var r=StoryProject.Open(saved);
        Require(r.GetEditableNumberEqualsConditions(S(r)) is [var listed]&&listed.IsVariableComparison&&listed.OtherVariableId==item.Other&&listed.OperatorToken==item.Token&&listed.ConditionId==c.Id
            &&listed.Display=="Gate: "+item.Display&&Summary(r)==item.Summary,$"The {item.Display} comparison did not reopen as one listed condition with its summary");
        Require(r.GetPreviewNumberEqualsRelativeTriggerPlan() is [var rule]&&rule.OtherVariableName==r.GetEditableNumberEqualsConditions(S(r)).Single().OtherVariableName&&Runs(r)==item.Runs,$"The preview did not navigate exactly when {item.Display}");
        p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&p.GetEditableNumberEqualsConditions(S(p)).Count==0,"Adding a comparison was not one exact Undo");
    }
    {
        // A value test becomes a comparison the way Storyline's wizard switches it: op, dataType and varG2 change, the literal stays.
        var p=Fresh();var c=p.AddNumberEqualsCondition(S(p),triggerId,score,3);var value=Text(p,One);var valueBytes=p.GetPackagePartBytes(One);
        p.UpdateVariableComparisonCondition(S(p),c.Id,score,target,"lte");
        Require(Text(p,One)==value.Replace("op=\"eq\" strVal1","op=\"lte\" strVal1").Replace($"varG2=\"{empty}\" dataType=\"value\"",$"varG2=\"{target}\" dataType=\"var\"")
            &&p.GetEditableNumberEqualsConditions(S(p)) is [{ IsVariableComparison:true, Literal:3, OtherVariableName:"Target", Operator:StoryNumberComparison.LessOrEqual }]&&Summary(p)=="Score <= Target"&&Runs(p),
            "Switching a value test to a comparison changed more than op, dataType and varG2");
        var compared=p.GetPackagePartBytes(One);
        p.UpdateVariableComparisonCondition(S(p),c.Id,score,target,"lte");Require(compared.SequenceEqual(p.GetPackagePartBytes(One))&&p.CanUndo,"An unchanged comparison edit changed the source");
        Reject(()=>p.UpdateVariableComparisonCondition(S(p),c.Id,greeting,expected,"eq"));Reject(()=>p.UpdateVariableComparisonCondition(S(p),c.Id,score,score,"eq"));
        Reject(()=>p.RetargetNumberEqualsCondition(S(p),c.Id,target));
        Require(compared.SequenceEqual(p.GetPackagePartBytes(One))&&p.GetVariableComparisonChoices(S(p),c.Id).Select(v=>v.Name).SequenceEqual(new[]{"Score","Target"}),"A refused comparison edit changed the source");
        // The value edit turns it back into a value test.
        p.UpdateNumberCondition(S(p),c.Id,StoryNumberComparison.Greater,2);
        Require(Text(p,One)==value.Replace("op=\"eq\" strVal1","op=\"gt\" strVal1").Replace("floatVal1=\"3\"","floatVal1=\"2\"")&&p.GetEditableNumberEqualsConditions(S(p)) is [{ IsVariableComparison:false, Literal:2 }]&&Summary(p)=="Score > 2"&&Runs(p),
            "The Number value edit did not restore the value form");
        p.Undo();Require(compared.SequenceEqual(p.GetPackagePartBytes(One)),"The value edit was not one exact Undo");
        p.Undo();Require(valueBytes.SequenceEqual(p.GetPackagePartBytes(One)),"The switch to a comparison was not one exact Undo");
        // True/False and Text comparisons go back to value tests through their own edits.
        var t=p.AddVariableComparisonCondition(S(p),triggerId,completed,flag,"eq");var x=p.AddVariableComparisonCondition(S(p),triggerId,expected,greeting,"eqIgnore");
        Require(Summary(p)=="Score == 3 AND Completed == Flag AND Expected == Greeting (ignore case)"&&Runs(p)
            &&p.GetPreviewNumberEqualsRelativeTriggerPlan() is [{ OtherVariableName:null, AlsoRequired:[{ OtherVariableName:"Flag", TrueFalseValue:true },{ OtherVariableName:"Greeting", TextOperator:StoryTextComparison.EqualIgnoreCase }] }],
            "A value test and two comparisons did not form one AND group");
        p.UpdateTrueFalseCondition(S(p),t.Id,completed,false);p.UpdateTextCondition(S(p),x.Id,expected,StoryTextComparison.Equal,"hello");
        Require(Conditions(p).Skip(1).All(condition=>(string?)condition.Attribute("dataType")=="value"&&(string?)condition.Attribute("varG2")==empty)
            &&Summary(p)=="Score == 3 AND Completed == false AND Expected == \"hello\""&&p.GetEditableNumberEqualsConditions(S(p)).All(item=>!item.IsVariableComparison),
            "The True/False or Text value edit did not restore the value form");
    }
    {
        // OR group, and the evaluator reads the current values it is given for both variables.
        var p=Fresh();p.AddVariableComparisonCondition(S(p),triggerId,score,target,"gt");p.AddVariableComparisonCondition(S(p),triggerId,greeting,expected,"eq",StoryConditionJoin.Or);
        Require(Conditions(p).Select(condition=>(string?)condition.Attribute("andOr")).SequenceEqual(new[]{"and","or"})&&Summary(p)=="Score > Target OR Greeting == Expected"&&!Runs(p),
            "The OR group of comparisons was not stored or evaluated");
        var plan=p.GetPreviewNumberEqualsRelativeTriggerPlan();var evaluator=new StoryPreviewNumberEqualsRelativeEvaluator(p);
        var observation=new StoryPreviewEvent(1,StoryPreviewEventKind.TimelineEnd,S(p).Id,One,5000);
        var numbers=new Dictionary<string,double>(evaluator.InitialNumberValues){["Score"]=9};
        var texts=new Dictionary<string,string>{["Greeting"]="Hello",["Expected"]="hello"};
        Require(evaluator.Evaluate([observation],plan,numbers,64,null,texts).Count==1&&evaluator.Evaluate([observation],plan,evaluator.InitialNumberValues,64,null,texts).Count==0
            &&evaluator.Evaluate([observation],plan,evaluator.InitialNumberValues,64,null,new Dictionary<string,string>{["Greeting"]="Same",["Expected"]="Same"}).Count==1,
            "The evaluator did not compare the current values of both variables");
        Reject(()=>evaluator.Evaluate([observation],plan,evaluator.InitialNumberValues,64,null,new Dictionary<string,string>{["Greeting"]="Hello"}));
    }
    {
        // The six conditions exactly as Storyline 3.130 saved them (round 78 capture, stale literals kept) read back;
        // near misses stay read-only and unsummarized.
        string Cond(string index,string op,string first,string second,string literal="0",string boolVal="",string text="",string tail="",string dataType="var")=>
            $"<trigCond g='aaaaaaaa-0000-4000-8000-00000000000{index}' verG='bbbbbbbb-0000-4000-8000-00000000000{index}' lightBox='false' op='{op}' strVal1='{text}' strVal2='' floatVal1='{literal}' floatVal2='0' boolVal='{boolVal}' varG='{first}' varG2='{second}' dataType='{dataType}' andOr='and'><shapeState shapeG='{empty}' op='eq' name='Normal' />{tail}</trigCond>";
        var native=Cond("0","eq",score,target,"5")+Cond("1","gt",score,target,"3")+Cond("2","eq",completed,flag,boolVal:"True")+Cond("3","eq",completed,flag,boolVal:"False")
            +Cond("4","eq",greeting,expected,text:"x",tail:"<localizedValue1 />")+Cond("5","noteqIgnore",greeting,expected,text:"y",tail:"<localizedValue1 />")+Cond("6","eq",flag,completed);
        var read=Fresh(conditions:native);
        Require(read.GetEditableNumberEqualsConditions(S(read)).Select(item=>item.Display).SequenceEqual(new[]{"Gate: Score == Target","Gate: Score > Target","Gate: Completed = Flag","Gate: Completed = Flag",
                "Gate: Greeting = Expected","Gate: Greeting ≠ Expected (ignore case)","Gate: Flag = Completed"})
            &&Summary(read)=="Score == Target AND Score > Target AND Completed == Flag AND Completed == Flag AND Greeting == Expected AND Greeting != Expected (ignore case) AND Flag == Completed",
            "Storyline's own comparison spellings did not read back");
        foreach(var (why,miss,summarized) in new[]{
            ("the variable itself",Cond("9","eq",score,score),false),("another type",Cond("9","eq",score,flag),false),("an unknown variable",Cond("9","eq",score,"66666666-6666-4666-8666-666666666699"),false),
            ("a random variable",Cond("9","eq",score,random),true),("a built-in variable",Cond("9","eq",completed,zoom),true),("no second variable",Cond("9","eq",score,empty),false),
            ("a True/False order",Cond("9","noteq",completed,flag),false),("a second variable on a value test",Cond("9","eq",score,target,dataType:"value"),false),("an unknown data type",Cond("9","eq",score,target,dataType:"variable"),false)})
        {
            var project=Fresh(conditions:miss);
            Require(project.GetEditableNumberEqualsConditions(S(project)).Count==0&&project.GetPreviewNumberEqualsRelativeTriggerPlan().Count==0,$"A comparison with {why} was listed as editable");
            Require(summarized!=(Summary(project)=="Condition present (not evaluated)"),$"A comparison with {why} was {(summarized?"not ":"")}summarized");
        }
    }
});
Check("Text conditions are written in Storyline 3.130's native form for all four operators, listed, edited, joined, summarized, previewed and undone exactly (round 77)",()=>
{
    // Round 77 capture: Storyline stores a Text condition like a Number one, with op eq / eqIgnore / noteq / noteqIgnore,
    // the text in strVal1 (empty for "(blank)"), boolVal "" and floatVal1 "0". Greeting is a user Text variable, "Hello".
    const string triggerId="77777777-7777-4777-8777-7777777777c1",greeting="11111111-1111-4111-8111-111111111111",score="22222222-2222-4222-8222-222222222221",completed="33333333-3333-4333-8333-333333333331";
    const string empty="00000000-0000-0000-0000-000000000000";
    StoryProject Fresh(){var block=NavTrigger(triggerId,"Gate","next").Replace("OnTimelineStart","OnEnd");var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(block))));AddSlide(p);return p;}
    StorySlide S(StoryProject p)=>p.Slides.Single(slide=>slide.PartName==One);
    XElement[] Conditions(StoryProject p)=>XDocument.Parse(Text(p,One)).Descendants().Single(element=>element.Name.LocalName=="condLst"&&element.Parent!.Name.LocalName=="trig").Elements().ToArray();
    bool Runs(StoryProject r){var session=new StoryPreviewSession(r,S(r));session.DrainEvents();session.Play();session.Advance(session.Snapshot.DurationMilliseconds);return session.DispatchStoredNumberEqualsRelativeActions().ActionsApplied==1&&session.Snapshot.SlidePartName==Two;}
    string Summary(StoryProject p)=>p.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary;
    var cases=new (StoryTextComparison Op,string Token,string Text,bool Runs,string Display,string Summary)[]
    {
        (StoryTextComparison.Equal,"eq","Hello",true,"Greeting = \"Hello\"","Greeting == \"Hello\""),
        (StoryTextComparison.Equal,"eq","hello",false,"Greeting = \"hello\"","Greeting == \"hello\""),
        (StoryTextComparison.EqualIgnoreCase,"eqIgnore","hELLO",true,"Greeting = \"hELLO\" (ignore case)","Greeting == \"hELLO\" (ignore case)"),
        (StoryTextComparison.NotEqual,"noteq","Hello",false,"Greeting ≠ \"Hello\"","Greeting != \"Hello\""),
        (StoryTextComparison.NotEqual,"noteq","hello",true,"Greeting ≠ \"hello\"","Greeting != \"hello\""),
        (StoryTextComparison.NotEqualIgnoreCase,"noteqIgnore","HELLO",false,"Greeting ≠ \"HELLO\" (ignore case)","Greeting != \"HELLO\" (ignore case)"),
        (StoryTextComparison.Equal,"eq","",false,"Greeting = \"\"","Greeting == \"\""),
    };
    foreach(var item in cases)
    {
        var p=Fresh();var original=p.GetPackagePartBytes(One);
        Require(p.GetTextConditionVariables(S(p),triggerId) is [{ Name:"Greeting", DefaultValue:"Hello" }]&&p.CanAddTextCondition(S(p),triggerId,greeting)&&!p.CanAddTextCondition(S(p),triggerId,score)
            &&p.GetNumberEqualsConditionVariables(S(p),triggerId).All(variable=>variable.Name!="Greeting")&&p.GetTrueFalseConditionVariables(S(p),triggerId).All(variable=>variable.Name!="Greeting"),
            "Only the Text variable was not offered for a Text condition");
        var c=p.AddTextCondition(S(p),triggerId,greeting,item.Op,item.Text);var x=Conditions(p).Single();
        Require(x.Attributes().Count()==13&&(string?)x.Attribute("g")==c.Id&&(string?)x.Attribute("op")==item.Token&&(string?)x.Attribute("strVal1")==item.Text&&(string?)x.Attribute("strVal2")==""
            &&(string?)x.Attribute("boolVal")==""&&(string?)x.Attribute("floatVal1")=="0"&&(string?)x.Attribute("floatVal2")=="0"&&(string?)x.Attribute("varG")==greeting&&(string?)x.Attribute("varG2")==empty
            &&(string?)x.Attribute("dataType")=="value"&&(string?)x.Attribute("andOr")=="and"&&(string?)x.Attribute("lightBox")=="false"
            &&x.Elements().ToArray() is [var state,var localized]&&state.Name.LocalName=="shapeState"&&(string?)state.Attribute("shapeG")==empty
            &&localized.Name.LocalName=="localizedValue1"&&!localized.HasAttributes&&!localized.Nodes().Any(),$"The {item.Token} Text condition was not written in Storyline 3.130's native form");
        var saved=Target();p.SaveCopy(saved);var r=StoryProject.Open(saved);
        Require(r.GetEditableNumberEqualsConditions(S(r)) is [var listed]&&listed.IsText&&!listed.IsNumber&&!listed.IsTrueFalse&&listed.TextOperator==item.Op&&listed.TextValue==item.Text
            &&listed.ConditionId==c.Id&&listed.Display=="Gate: "+item.Display&&Summary(r)==item.Summary,$"The {item.Token} Text condition did not reopen as one listed condition with its summary");
        Require(r.GetPreviewNumberEqualsRelativeTriggerPlan() is [{ VariableName:"Greeting" } rule]&&rule.TextOperator==item.Op&&rule.TextValue==item.Text&&Runs(r)==item.Runs,
            $"The preview did not navigate exactly when Greeting {item.Token} \"{item.Text}\"");
        p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One)),"Adding a Text condition was not one exact Undo");
    }
    {
        var p=Fresh();var c=p.AddTextCondition(S(p),triggerId,greeting,StoryTextComparison.Equal,"Hello");var one=p.GetPackagePartBytes(One);var oneText=Text(p,One);
        // Number-only and True/False-only edits refuse a Text condition and change nothing.
        Reject(()=>p.UpdateNumberCondition(S(p),c.Id,StoryNumberComparison.Equal,1));Reject(()=>p.RetargetNumberEqualsCondition(S(p),c.Id,score));Reject(()=>p.UpdateTrueFalseCondition(S(p),c.Id,completed,true));
        Require(p.GetNumberEqualsConditionVariableChoices(S(p),c.Id).Count==0&&p.GetTrueFalseConditionVariableChoices(S(p),c.Id).Count==0&&p.GetTextConditionVariableChoices(S(p),c.Id) is [{ Name:"Greeting" }]
            &&one.SequenceEqual(p.GetPackagePartBytes(One)),"A Number or True/False edit touched a Text condition");
        p.UpdateTextCondition(S(p),c.Id,greeting,StoryTextComparison.Equal,"Hello");Require(one.SequenceEqual(p.GetPackagePartBytes(One)),"An unchanged Text edit changed the source");
        // Invalid text is refused before anything changes: a tab, a line break, a lone surrogate, too long.
        foreach(var bad in new[]{"a\tb","a\nb","x\uD800",new string('a',StoryProject.MaxConditionTextLength+1)})
        {
            Reject(()=>p.UpdateTextCondition(S(p),c.Id,greeting,StoryTextComparison.Equal,bad));Reject(()=>p.AddTextCondition(S(p),triggerId,greeting,StoryTextComparison.Equal,bad));
        }
        Require(one.SequenceEqual(p.GetPackagePartBytes(One))&&!StoryProject.IsValidConditionText(null)&&StoryProject.IsValidConditionText("")&&StoryProject.IsValidConditionText("😀"),"Invalid condition text was not refused");
        // One edit changes the operator and the text, escaping XML characters as Storyline does (&amp; &lt; &gt;).
        const string special="Yes & \"no\" <ok> 5";
        p.UpdateTextCondition(S(p),c.Id,greeting,StoryTextComparison.NotEqualIgnoreCase,special);
        Require(Text(p,One)==oneText.Replace("op=\"eq\" strVal1=\"Hello\"","op=\"noteqIgnore\" strVal1=\"Yes &amp; &quot;no&quot; &lt;ok&gt; 5\"",StringComparison.Ordinal)
            &&p.GetEditableNumberEqualsConditions(S(p)) is [{ TextOperator:StoryTextComparison.NotEqualIgnoreCase, TextValue:special }],"Editing the operator and text changed more than op and strVal1");
        p.Undo();Require(one.SequenceEqual(p.GetPackagePartBytes(One)),"Editing a Text condition was not one exact Undo");
        // AND with True/False and Number conditions: all hold at the start (Hello, Completed false, Score 3), so the jump runs.
        p.AddTrueFalseCondition(S(p),triggerId,completed,false);var n=p.AddNumberEqualsCondition(S(p),triggerId,score,3);
        Require(Conditions(p).Select(condition=>(string?)condition.Attribute("andOr")).SequenceEqual(new[]{"and","and","and"})
            &&p.GetEditableNumberEqualsConditions(S(p)).Select(item=>(item.IsText,item.IsTrueFalse,item.IsNumber)).SequenceEqual(new[]{(true,false,false),(false,true,false),(false,false,true)})
            &&Summary(p)=="Greeting == \"Hello\" AND Completed == false AND Score == 3"&&Runs(p)
            &&p.GetPreviewNumberEqualsRelativeTriggerPlan() is [{ TextOperator:StoryTextComparison.Equal, AlsoRequired:[{ TrueFalseValue:false },{ TextOperator:null, VariableName:"Score" }] }],"A Text, a True/False and a Number condition did not form one AND group");
        var grouped=p.GetPackagePartBytes(One);
        Reject(()=>p.AddTextCondition(S(p),triggerId,greeting,StoryTextComparison.Equal,"x",StoryConditionJoin.Or));
        Require(grouped.SequenceEqual(p.GetPackagePartBytes(One))&&p.GetTextConditionVariables(S(p),triggerId,StoryConditionJoin.Or).Count==0,"An AND group took an OR Text condition");
        p.DeleteNumberEqualsCondition(S(p),c.Id);Require(Conditions(p).Length==2&&(string?)Conditions(p)[0].Attribute("andOr")=="and"&&(string?)Conditions(p)[1].Attribute("g")==n.Id,"Deleting the Text condition did not keep the others");
        p.Undo();Require(grouped.SequenceEqual(p.GetPackagePartBytes(One)),"Deleting a Text condition was not one exact Undo");
    }
    {
        // OR: Score = 4 is false, Greeting = "hello" (ignore case) is true, so the jump runs. The evaluator also reads
        // the current Text values it is given, so a changed Greeting changes the decision.
        var p=Fresh();p.AddNumberEqualsCondition(S(p),triggerId,score,4);p.AddTextCondition(S(p),triggerId,greeting,StoryTextComparison.EqualIgnoreCase,"hello",StoryConditionJoin.Or);
        Require(Conditions(p).Select(condition=>(string?)condition.Attribute("andOr")).SequenceEqual(new[]{"and","or"})&&Summary(p)=="Score == 4 OR Greeting == \"hello\" (ignore case)"&&Runs(p),
            "The OR group with a Text condition was not stored or evaluated");
        var plan=p.GetPreviewNumberEqualsRelativeTriggerPlan();var evaluator=new StoryPreviewNumberEqualsRelativeEvaluator(p);
        var observation=new StoryPreviewEvent(1,StoryPreviewEventKind.TimelineEnd,S(p).Id,One,5000);
        Require(evaluator.Evaluate([observation],plan,evaluator.InitialNumberValues,64,null,new Dictionary<string,string>{["Greeting"]="HeLLo"}).Count==1
            &&evaluator.Evaluate([observation],plan,evaluator.InitialNumberValues,64,null,new Dictionary<string,string>{["Greeting"]="Goodbye"}).Count==0,"The evaluator did not compare the current Text value");
        Reject(()=>evaluator.Evaluate([observation],plan,evaluator.InitialNumberValues,64,null,new Dictionary<string,string>()));
    }
    {
        // The four spellings exactly as Storyline 3.130 saved them (round 77 capture, with its empty localizedValue1) and
        // the older corpus form without it read back; near misses stay read-only.
        string Cond(string g,string v,string op,string text,string extra="",string tail="<localizedValue1 />")=>$"<trigCond g='{g}' verG='{v}' lightBox='false' op='{op}' strVal1='{text}' strVal2='' floatVal1='0' floatVal2='0' boolVal='' varG='{greeting}' varG2='{empty}' dataType='value' andOr='and'{extra}><shapeState shapeG='{empty}' op='eq' name='Normal' />{tail}</trigCond>";
        string Slide(string conditions)=>TriggerSlide(NavTrigger(triggerId,"Gate","next",conditions:conditions).Replace("OnTimelineStart","OnEnd"));
        var native=string.Join("",new[]{("eq","T1"),("eqIgnore","T3"),("noteq","T4"),("noteqIgnore","T5"),("eq",""),("eq","Yes &amp; no &lt;ok&gt; 5")}.Select((pair,index)=>
            Cond($"aaaaaaaa-0000-4000-8000-00000000000{index}",$"bbbbbbbb-0000-4000-8000-00000000000{index}",pair.Item1,pair.Item2,tail:index==4?"":"<localizedValue1 />")));
        var read=Open(Plan((StoryName,VariableStory()),(One,Slide(native))));
        Require(read.GetEditableNumberEqualsConditions(read.Slides.Single()).Select(item=>(item.TextOperator,item.TextValue)).SequenceEqual(new (StoryTextComparison?,string?)[]{
            (StoryTextComparison.Equal,"T1"),(StoryTextComparison.EqualIgnoreCase,"T3"),(StoryTextComparison.NotEqual,"T4"),(StoryTextComparison.NotEqualIgnoreCase,"T5"),(StoryTextComparison.Equal,""),(StoryTextComparison.Equal,"Yes & no <ok> 5")}),
            "Storyline's own Text spellings did not read back");
        foreach(var (why,miss) in new[]{
            ("an unknown operator",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","contains","T")),
            ("a second text",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","eq","T").Replace("strVal2=''","strVal2='U'")),
            ("a boolVal",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","eq","T").Replace("boolVal=''","boolVal='True'")),
            ("a compared variable",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","eq","T").Replace($"varG2='{empty}'",$"varG2='{greeting}'")),
            ("a variable data type",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","eq","T").Replace("dataType='value'","dataType='var'")),
            ("a tab in the text",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","eq","a&#x9;b")),
            ("a Number operator",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","gt","T")),
            ("a localized text",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","eq","T",tail:"<localizedValue1>T</localizedValue1>")),
            ("a localized attribute",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","eq","T",tail:"<localizedValue1 lang='en' />")),
            ("two localized values",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","eq","T",tail:"<localizedValue1 /><localizedValue1 />")),
            ("a localized value before the state",Cond("aaaaaaaa-0000-4000-8000-000000000009","bbbbbbbb-0000-4000-8000-000000000009","eq","T").Replace("<shapeState shapeG='"+empty+"' op='eq' name='Normal' /><localizedValue1 />","<localizedValue1 /><shapeState shapeG='"+empty+"' op='eq' name='Normal' />"))})
        {
            var project=Open(Plan((StoryName,VariableStory()),(One,Slide(miss))));
            Require(project.GetEditableNumberEqualsConditions(project.Slides.Single()).Count==0,$"A Text condition with {why} was listed as editable");
        }
    }
});
Check("Number conditions store, read, edit and evaluate all six comparison operators with Storyline's tokens",()=>
{
    const string triggerId="11111111-2222-4333-8444-555555555551",variableId="22222222-2222-4222-8222-222222222221";
    // Tokens: eq/lt/lte/gte are in the corpus; Storyline 360's player also labels gt and noteq.
    var expected=new (StoryNumberComparison Op,string Token,string Symbol,Func<double,double,bool> Truth)[]{
        (StoryNumberComparison.Equal,"eq","==",(a,b)=>a==b),(StoryNumberComparison.NotEqual,"noteq","!=",(a,b)=>a!=b),
        (StoryNumberComparison.Less,"lt","<",(a,b)=>a<b),(StoryNumberComparison.LessOrEqual,"lte","<=",(a,b)=>a<=b),
        (StoryNumberComparison.Greater,"gt",">",(a,b)=>a>b),(StoryNumberComparison.GreaterOrEqual,"gte",">=",(a,b)=>a>=b)};
    Require(StoryNumberComparisons.All.SequenceEqual(expected.Select(item=>item.Op)),"The comparison list is not exactly the six mapped operators");
    StoryProject Fresh(){var block=NavTrigger(triggerId,"Conditional next","next").Replace("OnTimelineStart","OnEnd");var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(block))));AddSlide(p);return p;}
    foreach(var (op,token,symbol,truth) in expected)foreach(var literal in new[]{2.0,3.0,4.0})
    {
        var p=Fresh();var slide=p.Slides.Single(item=>item.PartName==One);var created=p.AddNumberEqualsCondition(slide,triggerId,variableId,literal,op);
        var condition=XDocument.Parse(Text(p,One)).Descendants().Single(element=>element.Name.LocalName=="trigCond");
        Require(created.Operator==op&&(string?)condition.Attribute("op")==token&&condition.Attributes().Count()==13,$"{op} did not store the exact {token} token in the 13-field form");
        var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);var item=reopened.GetEditableNumberEqualsConditions(reopened.Slides.Single(s=>s.PartName==One)).Single();
        var text=literal.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
        Require(item.Operator==op&&item.Literal==literal&&item.Display.EndsWith($"Score {symbol} {text}",StringComparison.Ordinal)&&reopened.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary==$"Score {symbol} {text}",$"{token} did not reopen with its operator, display and flow-map summary");
        var plan=reopened.GetPreviewNumberEqualsRelativeTriggerPlan();var evaluator=new StoryPreviewNumberEqualsRelativeEvaluator(reopened);
        var observation=new StoryPreviewEvent(1,StoryPreviewEventKind.TimelineEnd,reopened.Slides.Single(s=>s.PartName==One).Id,One,5000);
        Require(plan.Single().Operator==op&&evaluator.Evaluate([observation],plan,evaluator.InitialNumberValues).Count==(truth(3,literal)?1:0),$"Score 3 {symbol} {text} evaluated wrongly in preview");
        var session=new StoryPreviewSession(reopened,reopened.Slides.Single(s=>s.PartName==One));session.DrainEvents();session.Play();session.Advance(session.Snapshot.DurationMilliseconds);
        var result=session.DispatchStoredNumberEqualsRelativeActions();Require(result.ActionsApplied==(truth(3,literal)?1:0)&&session.Snapshot.SlidePartName==(truth(3,literal)?Two:One),$"The preview session did not navigate exactly when Score 3 {symbol} {text}");
    }
    // Editing the operator and the literal: one Undo each, an unchanged pair keeps Redo, and only op/floatVal1 change.
    var edit=Fresh();var editSlide=edit.Slides.Single(item=>item.PartName==One);var added=edit.AddNumberEqualsCondition(editSlide,triggerId,variableId,5);var withEquality=edit.GetPackagePartBytes(One);
    edit.UpdateNumberCondition(editSlide,added.Id,StoryNumberComparison.GreaterOrEqual,5);var opOnly=Text(edit,One);
    Require(opOnly==Encoding.UTF8.GetString(withEquality).Replace("op='eq' strVal1","op='gte' strVal1").Replace("op=\"eq\" strVal1","op=\"gte\" strVal1")&&edit.GetEditableNumberEqualsConditions(editSlide).Single().Operator==StoryNumberComparison.GreaterOrEqual,"Changing only the operator changed other source or did not read back");
    edit.UpdateNumberCondition(editSlide,added.Id,StoryNumberComparison.NotEqual,7.5);var both=edit.GetEditableNumberEqualsConditions(editSlide).Single();
    Require(both is { Operator:StoryNumberComparison.NotEqual, Literal:7.5 }&&both.ConditionId==added.Id&&both.VariableId==variableId,"Changing operator and literal together lost identities or values");
    edit.Undo();Require(Text(edit,One)==opOnly,"Operator-and-literal edit was not one exact Undo");edit.Undo();Require(withEquality.SequenceEqual(edit.GetPackagePartBytes(One))&&edit.CanRedo,"Operator edit was not one exact Undo");
    edit.Redo();edit.UpdateNumberCondition(editSlide,added.Id,StoryNumberComparison.GreaterOrEqual,5);Require(edit.CanRedo&&Text(edit,One)==opOnly,"An unchanged operator and literal consumed Redo or changed source");
    edit.UpdateNumberEqualsConditionLiteral(editSlide,added.Id,6);Require(edit.GetEditableNumberEqualsConditions(editSlide).Single() is { Operator:StoryNumberComparison.GreaterOrEqual, Literal:6 },"The literal-only edit reset the operator");
    var current=edit.GetPackagePartBytes(One);
    Reject(()=>edit.UpdateNumberCondition(editSlide,added.Id,(StoryNumberComparison)99,6));Reject(()=>edit.UpdateNumberCondition(editSlide,added.Id,StoryNumberComparison.Less,double.NaN));Reject(()=>edit.AddNumberEqualsCondition(editSlide,triggerId,variableId,1,(StoryNumberComparison)(-1)));
    Require(current.SequenceEqual(edit.GetPackagePartBytes(One)),"A rejected operator edit changed source");
    // Unmapped spellings and Storyline's native form with a leftover second-variable reference stay read-only.
    foreach(var other in new[]{"ne","neq","GTE","iceq","icneq",""})
    {
        var unmapped=Fresh();var unmappedSlide=unmapped.Slides.Single(item=>item.PartName==One);unmapped.AddNumberEqualsCondition(unmappedSlide,triggerId,variableId,5);
        unmapped.ApplyPackageChanges(Plan((One,Text(unmapped,One).Replace("op='eq' strVal1",$"op='{other}' strVal1").Replace("op=\"eq\" strVal1",$"op=\"{other}\" strVal1"))),new Dictionary<string,byte[]>(),[]);
        Require(unmapped.GetEditableNumberEqualsConditions(unmappedSlide).Count==0&&unmapped.GetPreviewNumberEqualsRelativeTriggerPlan().Count==0,$"The unmapped operator '{other}' became editable or executable");
    }
    var native=Fresh();var nativeSlide=native.Slides.Single(item=>item.PartName==One);native.AddNumberEqualsCondition(nativeSlide,triggerId,variableId,5,StoryNumberComparison.GreaterOrEqual);
    native.ApplyPackageChanges(Plan((One,Text(native,One).Replace($"varG2='{Guid.Empty}'","varG2='3fbcdf72-da3d-4e08-8c2b-1f15bf73cfb1'").Replace($"varG2=\"{Guid.Empty}\"","varG2=\"3fbcdf72-da3d-4e08-8c2b-1f15bf73cfb1\""))),new Dictionary<string,byte[]>(),[]);
    Require(native.GetEditableNumberEqualsConditions(nativeSlide).Count==0&&native.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary=="Condition present (not evaluated)","A native comparison with a leftover second-variable reference became editable or was summarized");
});
Check("Mapped Number equality literal edits and reference-safe deletion restore the unconditional boundary",()=>
{
    const string triggerId="77777777-7777-4777-8777-777777777771",variableId="22222222-2222-4222-8222-222222222221";var source=TriggerSlide(NavTrigger(triggerId,"Conditional route","next"));var p=Open(Plan((StoryName,VariableStory()),(One,source)));var slide=p.Slides.Single();var added=p.AddNumberEqualsCondition(slide,triggerId,variableId,5);var conditionBytes=p.GetPackagePartBytes(One);var item=p.GetEditableNumberEqualsConditions(p.Slides.Single()).Single();Require(item.TriggerId==triggerId&&item.TriggerName=="Conditional route"&&item.ConditionId==added.Id&&item.ConditionVersionId==added.VersionId&&item.VariableId==variableId&&item.VariableName=="Score"&&item.Literal==5&&p.CanEditNumberEqualsCondition(p.Slides.Single(),item.ConditionId)&&p.CanDeleteNumberEqualsCondition(p.Slides.Single(),item.ConditionId),"Mapped condition inventory lost exact owner, variable, literal or capabilities");
    p.UpdateNumberEqualsConditionLiteral(p.Slides.Single(),item.ConditionId,6.25);var edited=p.GetPackagePartBytes(One);Require(p.GetEditableNumberEqualsConditions(p.Slides.Single()).Single().Literal==6.25&&p.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary=="Score == 6.25","Literal edit changed ownership or left inspection stale");var saved=Target();p.SaveCopy(saved);var editedReopened=StoryProject.Open(saved);Require(editedReopened.GetEditableNumberEqualsConditions(editedReopened.Slides.Single()).Single().Literal==6.25,"Edited condition did not save/reopen");p.Undo();Require(conditionBytes.SequenceEqual(p.GetPackagePartBytes(One))&&p.CanRedo,"Condition literal edit was not one exact Undo");p.UpdateNumberEqualsConditionLiteral(p.Slides.Single(),item.ConditionId,5);Require(p.CanRedo&&conditionBytes.SequenceEqual(p.GetPackagePartBytes(One)),"Condition literal no-op consumed Redo");p.Redo();Require(edited.SequenceEqual(p.GetPackagePartBytes(One)),"Condition literal Redo failed");p.Undo();
    var referenced=Text(p,One).Replace("<opaque",$"<reference condG='{item.ConditionId}'/><opaque");p.ApplyPackageChanges(Plan((One,referenced)),new Dictionary<string,byte[]>(),[]);var referencedBytes=p.GetPackagePartBytes(One);Require(!p.CanDeleteNumberEqualsCondition(p.Slides.Single(),item.ConditionId),"Referenced condition identity remained deletable");Reject(()=>p.DeleteNumberEqualsCondition(p.Slides.Single(),item.ConditionId));Require(referencedBytes.SequenceEqual(p.GetPackagePartBytes(One)),"Referenced condition rejection changed source/history");p.Undo();Require(conditionBytes.SequenceEqual(p.GetPackagePartBytes(One)),"Reference fixture Undo did not restore exact condition source");
    p.DeleteNumberEqualsCondition(p.Slides.Single(),item.ConditionId);var deleted=p.GetPackagePartBytes(One);Require(p.GetEditableNumberEqualsConditions(p.Slides.Single()).Count==0&&p.GetReorderableSlideTriggers(p.Slides.Single()).Single().Id==triggerId&&!XDocument.Parse(Text(p,One)).Descendants().Any(element=>element.Name.LocalName=="trigCond"),"Condition delete did not restore the closed unconditional trigger boundary");saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.GetEditableNumberEqualsConditions(reopened.Slides.Single()).Count==0&&reopened.GetReorderableSlideTriggers(reopened.Slides.Single()).Single().Id==triggerId,"Deleted condition did not save/reopen as unconditional");p.Undo();Require(conditionBytes.SequenceEqual(p.GetPackagePartBytes(One))&&p.GetEditableNumberEqualsConditions(p.Slides.Single()).Single().ConditionId==item.ConditionId,"Condition delete Undo did not restore exact source/identity");p.Redo();Require(deleted.SequenceEqual(p.GetPackagePartBytes(One)),"Condition delete Redo failed");
    foreach(var bad in new[]{double.NaN,double.PositiveInfinity,double.NegativeInfinity})Reject(()=>p.UpdateNumberEqualsConditionLiteral(p.Slides.Single(),item.ConditionId,bad));
});
Check("Mapped Number equality condition retargets only its owned variable reference",()=>
{
    const string triggerId="77777777-7777-4777-8777-777777777771",scoreId="22222222-2222-4222-8222-222222222221",alternateId="66666666-6666-4666-8666-666666666661";
    const string alternate="<var g='66666666-6666-4666-8666-666666666661' verG='66666666-6666-4666-8666-666666666662' name='AlternateScore' dataType='number' val='9' type='user' isRandom='false' defaultEmptyIfZero='false'/>";
    var p=Open(Plan((StoryName,VariableStory(alternate)),(One,TriggerSlide(NavTrigger(triggerId,"Conditional route","next")))));var added=p.AddNumberEqualsCondition(p.Slides.Single(),triggerId,scoreId,5);var original=p.GetPackagePartBytes(One);var choices=p.GetNumberEqualsConditionVariableChoices(p.Slides.Single(),added.Id);
    Require(choices.Select(item=>item.Id).SequenceEqual(new[]{scoreId,alternateId})&&p.CanRetargetNumberEqualsCondition(p.Slides.Single(),added.Id,alternateId)&&!p.CanRetargetNumberEqualsCondition(p.Slides.Single(),added.Id,scoreId),"Condition retarget choices or capability crossed the closed Number-variable boundary");
    p.RetargetNumberEqualsCondition(p.Slides.Single(),added.Id,alternateId);var changed=p.GetPackagePartBytes(One);var item=p.GetEditableNumberEqualsConditions(p.Slides.Single()).Single();var condition=XDocument.Parse(Text(p,One)).Descendants().Single(element=>element.Name.LocalName=="trigCond");
    Require(item.ConditionId==added.Id&&item.ConditionVersionId==added.VersionId&&item.VariableId==alternateId&&item.VariableName=="AlternateScore"&&item.Literal==5&&(string?)condition.Attribute("varG")==alternateId&&(string?)condition.Attribute("op")=="eq"&&(string?)condition.Attribute("floatVal1")=="5"&&p.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary=="AlternateScore == 5","Retarget changed condition identity/operator/literal or left inspection stale");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.GetEditableNumberEqualsConditions(reopened.Slides.Single()).Single().VariableName=="AlternateScore","Retargeted condition did not save/reopen");p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&p.CanRedo,"Condition retarget was not one exact Undo");p.RetargetNumberEqualsCondition(p.Slides.Single(),added.Id,scoreId);Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&p.CanRedo,"Condition variable no-op consumed Redo");p.Redo();Require(changed.SequenceEqual(p.GetPackagePartBytes(One)),"Condition retarget Redo changed another field");
    foreach(var bad in new[]{"11111111-1111-4111-8111-111111111111","55555555-5555-4555-8555-555555555551",Guid.Empty.ToString()}){Require(!p.CanRetargetNumberEqualsCondition(p.Slides.Single(),added.Id,bad),"Unsupported retarget variable remained eligible");Reject(()=>p.RetargetNumberEqualsCondition(p.Slides.Single(),added.Id,bad));}Require(changed.SequenceEqual(p.GetPackagePartBytes(One)),"Rejected condition retarget changed source/history");
});
Check("Number variable referenced only by exact mapped equality conditions renames without rewriting GUID references",()=>
{
    const string triggerId="77777777-7777-4777-8777-777777777771",scoreId="22222222-2222-4222-8222-222222222221";var p=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(NavTrigger(triggerId,"Conditional route","next")))));var added=p.AddNumberEqualsCondition(p.Slides.Single(),triggerId,scoreId,5);var storyBefore=p.GetPackagePartBytes(StoryName);var slideBefore=p.GetPackagePartBytes(One);Require(p.CanRenameNumberVariableReferencedOnlyByMappedConditions("Score")&&!p.CanRenameUnusedVariable("Score"),"Exact condition-only Number reference was not separated from the unused-variable boundary");
    p.RenameNumberVariableReferencedOnlyByMappedConditions("Score","RenamedScore");var storyChanged=p.GetPackagePartBytes(StoryName);Require(p.Variables.Single(variable=>variable.Name=="RenamedScore") is { DataType:"number", Value:"3" }&&slideBefore.SequenceEqual(p.GetPackagePartBytes(One))&&p.GetEditableNumberEqualsConditions(p.Slides.Single()).Single() is { ConditionId:var conditionId, VariableId:scoreId, VariableName:"RenamedScore", Literal:5 }&&conditionId==added.Id&&p.NavigationLinks.Single(link=>link.TriggerId==triggerId).ConditionSummary=="RenamedScore == 5","Condition-aware rename rewrote the GUID reference or left variable/inspection state stale");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.Variables.Any(variable=>variable.Name=="RenamedScore")&&reopened.GetEditableNumberEqualsConditions(reopened.Slides.Single()).Single().VariableName=="RenamedScore","Condition-aware rename did not save/reopen");p.Undo();Require(storyBefore.SequenceEqual(p.GetPackagePartBytes(StoryName))&&slideBefore.SequenceEqual(p.GetPackagePartBytes(One))&&p.CanRedo,"Condition-aware rename was not one exact story-part Undo");p.RenameNumberVariableReferencedOnlyByMappedConditions("Score","Score");Require(storyBefore.SequenceEqual(p.GetPackagePartBytes(StoryName))&&p.CanRedo,"Condition-aware rename no-op consumed Redo");p.Redo();Require(storyChanged.SequenceEqual(p.GetPackagePartBytes(StoryName))&&slideBefore.SequenceEqual(p.GetPackagePartBytes(One)),"Condition-aware rename Redo rewrote condition source");
    p.Undo();foreach(var bad in new[]{"Greeting","2Score","Score name"})Reject(()=>p.RenameNumberVariableReferencedOnlyByMappedConditions("Score",bad));Require(storyBefore.SequenceEqual(p.GetPackagePartBytes(StoryName))&&slideBefore.SequenceEqual(p.GetPackagePartBytes(One)),"Rejected condition-aware rename changed source/history");
    var opaque=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(NavTrigger(triggerId,"Conditional route","next")).Replace("<opaque",$"<future varG='{scoreId}'/><opaque"))));opaque.AddNumberEqualsCondition(opaque.Slides.Single(),triggerId,scoreId,5);var opaqueStory=opaque.GetPackagePartBytes(StoryName);var opaqueSlide=opaque.GetPackagePartBytes(One);Require(!opaque.CanRenameNumberVariableReferencedOnlyByMappedConditions("Score"),"Unknown identity reference remained rename-eligible");Reject(()=>opaque.RenameNumberVariableReferencedOnlyByMappedConditions("Score","RenamedScore"));Require(opaqueStory.SequenceEqual(opaque.GetPackagePartBytes(StoryName))&&opaqueSlide.SequenceEqual(opaque.GetPackagePartBytes(One)),"Unknown-reference rejection changed source/history");
});
Check("Number variable and its complete exact mapped equality-condition reference set delete atomically",()=>
{
    const string firstTrigger="77777777-7777-4777-8777-777777777771",secondTrigger="88888888-8888-4888-8888-888888888881",scoreId="22222222-2222-4222-8222-222222222221";var story=VariableStory().Replace("</sldIdLst>","<sldId>r2</sldId></sldIdLst>");var rels=Rels.Replace("Type='urn:test:slide'","Type='slide'").Replace("</Relationships>","<Relationship Id='r2' Target='slides/two.xml' Type='slide'/></Relationships>");var first=TriggerSlide(NavTrigger(firstTrigger,"First conditional route","next"));var second=Second.Replace("<shapeLst>",$"<trigLst>{NavTrigger(secondTrigger,"Second conditional route","prev")}</trigLst><shapeLst>");var p=Open(Plan((StoryName,story),(RelsName,rels),(One,first),(Two,second)));p.AddNumberEqualsCondition(p.Slides.Single(slide=>slide.PartName==One),firstTrigger,scoreId,5);p.AddNumberEqualsCondition(p.Slides.Single(slide=>slide.PartName==Two),secondTrigger,scoreId,7);var storyBefore=p.GetPackagePartBytes(StoryName);var oneBefore=p.GetPackagePartBytes(One);var twoBefore=p.GetPackagePartBytes(Two);Require(p.CanDeleteNumberVariableWithMappedConditions("Score")&&!p.CanDeleteUnusedVariable("Score"),"Complete mapped condition reference set was not separated from unused deletion");
    p.DeleteNumberVariableWithMappedConditions("Score");var storyDeleted=p.GetPackagePartBytes(StoryName);var oneDeleted=p.GetPackagePartBytes(One);var twoDeleted=p.GetPackagePartBytes(Two);Require(p.Variables.All(variable=>variable.Name!="Score")&&p.GetEditableNumberEqualsConditions(p.Slides.Single(slide=>slide.PartName==One)).Count==0&&p.GetEditableNumberEqualsConditions(p.Slides.Single(slide=>slide.PartName==Two)).Count==0&&p.GetReorderableSlideTriggers(p.Slides.Single(slide=>slide.PartName==One)).Single().Id==firstTrigger&&p.GetReorderableSlideTriggers(p.Slides.Single(slide=>slide.PartName==Two)).Single().Id==secondTrigger,"Reference-aware delete did not remove exactly the variable and mapped conditions or preserve the triggers");
    var saved=Target();p.SaveCopy(saved);var reopened=StoryProject.Open(saved);Require(reopened.Variables.All(variable=>variable.Name!="Score")&&reopened.GetEditableNumberEqualsConditions(reopened.Slides.Single(slide=>slide.PartName==One)).Count==0&&reopened.GetEditableNumberEqualsConditions(reopened.Slides.Single(slide=>slide.PartName==Two)).Count==0,"Reference-aware delete did not save/reopen");p.Undo();Require(storyBefore.SequenceEqual(p.GetPackagePartBytes(StoryName))&&oneBefore.SequenceEqual(p.GetPackagePartBytes(One))&&twoBefore.SequenceEqual(p.GetPackagePartBytes(Two))&&p.CanRedo,"Reference-aware delete was not one atomic exact Undo");p.Redo();Require(storyDeleted.SequenceEqual(p.GetPackagePartBytes(StoryName))&&oneDeleted.SequenceEqual(p.GetPackagePartBytes(One))&&twoDeleted.SequenceEqual(p.GetPackagePartBytes(Two)),"Reference-aware delete Redo did not restore all exact parts");
    var opaque=Open(Plan((StoryName,VariableStory()),(One,TriggerSlide(NavTrigger(firstTrigger,"Conditional route","next")).Replace("<opaque",$"<future varG='{scoreId}'/><opaque"))));opaque.AddNumberEqualsCondition(opaque.Slides.Single(),firstTrigger,scoreId,5);var opaqueStory=opaque.GetPackagePartBytes(StoryName);var opaqueSlide=opaque.GetPackagePartBytes(One);Require(!opaque.CanDeleteNumberVariableWithMappedConditions("Score"),"Unknown variable reference remained cascade-delete eligible");Reject(()=>opaque.DeleteNumberVariableWithMappedConditions("Score"));Require(opaqueStory.SequenceEqual(opaque.GetPackagePartBytes(StoryName))&&opaqueSlide.SequenceEqual(opaque.GetPackagePartBytes(One)),"Unknown-reference cascade-delete rejection changed source/history");
});
Check("One unreferenced direct navigation trigger deletes as a complete exact block",()=>
{
    const string firstId="77777777-7777-4777-8777-777777777771",secondId="88888888-8888-4888-8888-888888888881";var first=NavTrigger(firstId,"First route","next");var second=NavTrigger(secondId,"Second route","prev");var source=TriggerSlide(first+second);var p=Open(Plan((One,source)));var original=p.GetPackagePartBytes(One);var slide=p.Slides.Single();Require(p.CanDeleteSlideTrigger(slide,firstId),"Unreferenced direct trigger was not deletable");
    p.DeleteSlideTrigger(slide,firstId);var expected=source.Replace(first,"");Require(Text(p,One)==expected&&p.Slides.Single().Triggers.Count==1&&p.Slides.Single().Triggers.Single().Name=="Second route","Trigger deletion changed its sibling or left stale models");var saved=Target();p.SaveCopy(saved);Require(StoryProject.Open(saved).Slides.Single().Triggers.Single().Name=="Second route","Trigger deletion did not save/reopen");p.Undo();Require(original.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo&&p.CanRedo,"Trigger deletion was not one exact Undo");p.Redo();Require(Text(p,One)==expected,"Trigger deletion Redo failed");
    var referenced=Open(Plan((One,TriggerSlide(first+second).Replace("<opaque",$"<reference trigG='{firstId}'/><opaque"))));var before=referenced.GetPackagePartBytes(One);Require(!referenced.CanDeleteSlideTrigger(referenced.Slides.Single(),firstId),"Referenced trigger remained deletable");Reject(()=>referenced.DeleteSlideTrigger(referenced.Slides.Single(),firstId));Require(before.SequenceEqual(referenced.GetPackagePartBytes(One))&&!referenced.CanUndo,"Referenced trigger deletion changed source/history");
});
Check("Conditional, nested, internal, ambiguous and unmapped trigger lists reject atomically",()=>
{
    const string firstId="77777777-7777-4777-8777-777777777771",secondId="88888888-8888-4888-8888-888888888881",target="99999999-9999-4999-8999-999999999991";var first=NavTrigger(firstId,"First route","spec",target);var second=NavTrigger(secondId,"Second route","prev");
    var invalid=new[]{
        first.Replace("<condLst></condLst>","<condLst><trigCond op='eq'/></condLst>")+second,
        first.Replace("</data>","<elseTrigger/></data>")+second,
        first.Replace("type='user'","type='internal'")+second,
        first+second.Replace(secondId,firstId),
        first.Replace("<trig g=","<trig order='1' g=")+second,
        first.Replace("type='user'","type='user' future='opaque'")+second,
        first.Replace("event='OnTimelineStart'","event='OnTimelineStart' future='opaque'")+second,
        first.Replace("</trig>","<future/></trig>")+second,
        first.Replace("<scene/>","<scene/><future/>")+second,
        first.Replace("action='jumpToSlide'","action='adjustVariable'")+second,
        first.Replace($"jumpG='{target}'",$"jumpG='{target}'/><scene jumpG='{target}'").Replace("<scene/>","")+second
    };
    foreach(var triggers in invalid){var p=Open(Plan((One,TriggerSlide(triggers))));var before=p.GetPackagePartBytes(One);Require(p.GetReorderableSlideTriggers(p.Slides.Single()).Count==0&&!p.CanSetSlideTriggerEnabled(p.Slides.Single(),firstId,false)&&!p.CanRenameSlideTrigger(p.Slides.Single(),firstId)&&!p.CanDeleteSlideTrigger(p.Slides.Single(),firstId)&&!p.CanCreateRelativeSlideTrigger(p.Slides.Single()),"Unmapped trigger list remained authorable");Reject(()=>p.ReorderSlideTrigger(p.Slides.Single(),firstId,StoryTriggerOrder.Later));Reject(()=>p.SetSlideTriggerEnabled(p.Slides.Single(),firstId,false));Reject(()=>p.RenameSlideTrigger(p.Slides.Single(),firstId,"Renamed"));Reject(()=>p.DeleteSlideTrigger(p.Slides.Single(),firstId));Reject(()=>p.CreateRelativeSlideTrigger(p.Slides.Single(),StoryRelativeTriggerTarget.Next));Require(before.SequenceEqual(p.GetPackagePartBytes(One))&&!p.CanUndo,"Rejected trigger action changed source/history");}
});
Check("Image checksum resolution sees added and replaced media without stale hashes",()=>
{
    var p=Open();var id=Guid.NewGuid().ToString();var bytes=new byte[]{2,4,6,8};var sum=Convert.ToHexString(MD5.HashData(bytes));var media=$"<mediaLst><media g='{id}'><md5Checksum><stream>{sum}</stream></md5Checksum></media></mediaLst>";
    p.ApplyPackageChanges(Plan((StoryName,Story.Replace("</story>",media+"</story>"))),new Dictionary<string,byte[]>{{"story/media/picture.png",bytes}},Array.Empty<string>());
    Require(p.GetMediaBytes("asset:"+id)!.SequenceEqual(bytes),"New media missing from checksum index");
    var next=new byte[]{1,3,5};var newStory=Text(p,StoryName).Replace(sum,Convert.ToHexString(MD5.HashData(next)));
    p.ApplyPackageChanges(new Dictionary<string,byte[]>{{StoryName,Utf8(newStory)},{"story/media/picture.png",next}},new Dictionary<string,byte[]>(),Array.Empty<string>());
    Require(p.GetMediaBytes("asset:"+id)!.SequenceEqual(next),"Replaced media retained stale checksum index");p.Undo();Require(p.GetMediaBytes("asset:"+id)!.SequenceEqual(bytes),"Image checksum Undo stale");p.Undo();Require(p.GetMediaBytes("asset:"+id)==null,"Removed image asset remained resolved");
});
if(OperatingSystem.IsWindows()) Check("Real Windows structural save failure retains dirty state and retryable Undo",()=>
{
    var p=Open();var sourceHash=Hash(p.FilePath);AddSlide(p);var target=Target();File.WriteAllText(target,"Existing output",Encoding.UTF8);var old=Hash(target);
    using(var held=new FileStream(target,FileMode.Open,FileAccess.Read,FileShare.Read))
    {
        var failed=false;try {p.SaveCopy(target,true);}catch(IOException){failed=true;}catch(UnauthorizedAccessException){failed=true;}
        Require(failed && p.IsDirty && p.CanUndo && Hash(target)==old && p.Slides.Count==2,"Save failure lost source/history/destination");
    }
    p.SaveCopy(target,true);Require(!p.IsDirty && StoryProject.Open(target).Slides.Count==2 && Hash(p.FilePath)==sourceHash,"Structural save retry failed");p.Undo();Require(p.Slides.Count==1 && p.IsDirty,"Save retry lost Undo");
    Require(!Directory.EnumerateFiles(root,"*.tmp").Any(),"Structural save leaked temporary output");
});
if(!args.Contains("--fixtures-only"))
{
    using var baseline=JsonDocument.Parse(File.ReadAllText(Path.Combine(projectRoot,"docs/corpus-v05-check-results.json"),Encoding.UTF8));
    foreach(var c in baseline.RootElement.GetProperty("cases").EnumerateArray().Where(c=>c.GetProperty("Status").GetString()=="passed"))
    {
        var source=CorpusPaths.Resolve(c.GetProperty("File").GetString()!);
        Check("Structural snapshot corpus: "+Path.GetFileName(source),()=>
        {
            var originalHash=Hash(source);var p=StoryProject.Open(source);var slide=p.Slides.First(s=>s.Objects.Any(o=>o.IsEditableText && o.CanEditFullText && !o.IsInherited));
            var originalBytes=p.GetPackagePartBytes(slide.PartName);var originalXml=Encoding.UTF8.GetString(originalBytes);
            Require(!originalXml.StartsWith('\ufffd'),"Corpus sample requires a mapped UTF-8 source");
            var offset=originalXml.IndexOf('>',originalXml.IndexOf("<",StringComparison.Ordinal)+1)+1;
            // Insert only a comment after the XML declaration/root start. This
            // isolates full-part history/preservation from native shape metadata.
            var changed=originalXml.Insert(offset,"<!--StoryCanvas snapshot preservation check-->");
            var item=slide.Objects.First(o=>o.IsEditableText && o.CanEditFullText && !o.IsInherited);var oldText=item.Text;
            p.ApplyPackageChanges(new Dictionary<string,byte[]>{{slide.PartName,Utf8(changed)}},new Dictionary<string,byte[]>(),Array.Empty<string>());
            p.UpdateText(item,oldText+" snapshot check");var output=Target();p.SaveCopy(output);var reopened=StoryProject.Open(output);
            var actual=reopened.Slides.Single(s=>s.PartName==slide.PartName).Objects.Single(o=>o.Id==item.Id && o.LayerId==item.LayerId);
            Require(actual.Text==oldText+" snapshot check" && reopened.Slides.Count==p.Slides.Count,"Corpus snapshot text or model count differs");
            using(var before=ZipFile.OpenRead(source))using(var after=ZipFile.OpenRead(output))foreach(var entry in before.Entries.Where(e=>e.FullName!=slide.PartName))
            {
                using var a=entry.Open();using var b=after.GetEntry(entry.FullName)!.Open();
                Require(SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b)),"Unrelated corpus part changed: "+entry.FullName);
            }
            p.Undo();Require(p.Slides.Single(s=>s.PartName==slide.PartName).Objects.Single(o=>o.Id==item.Id && o.LayerId==item.LayerId).Text==oldText,"Corpus lexical Undo lost source text");
            p.Undo();Require(p.PendingChanges==0 && !p.CanUndo,"Corpus structural Undo left changes");ExactOriginal(p);Require(Hash(source)==originalHash,"Original corpus source changed");
        });
    }
}
var report=new{timestamp_utc=DateTimeOffset.UtcNow,core_sha256=Hash(typeof(StoryProject).Assembly.Location),passed=cases.Count-failures,failed=failures,windows_sharing_executed=OperatingSystem.IsWindows(),cases,
    limitations="Explicit structural package transactions, known scene/relationship/content-type graph checks, model/history preservation, closed existing user-variable default/unused-rename patches, guarded direct unconditional slide-trigger ordering, and pure synthetic Number Add Literal preview evaluation. Caller owns other native source identifiers/metadata, trigger owners/conditions and unknown embedded references. No native Storyline acceptance or runtime equivalence claimed."};
CorpusPaths.WriteAllText(Path.Combine(projectRoot,"docs/package-history-v012-check-results.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}),Encoding.UTF8);
Console.WriteLine(JsonSerializer.Serialize(report));
if(failures==0){if(!Path.GetFullPath(root).StartsWith(allowed+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Unsafe fixture cleanup target");Directory.Delete(root,true);}
return failures==0?0:1;
