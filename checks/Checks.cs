using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ModelDrawer;

internal static class Checks
{
    static int assertions;
    static void Check(bool test,string reason)
    { assertions++; if(!test) throw new InvalidOperationException(reason); }
    static void Reject(Action act,string reason)
    {
        try { act(); } catch(IOException) { assertions++; return; } catch(InvalidDataException) { assertions++; return; }
        throw new InvalidOperationException(reason);
    }
    static void Model()
    {
        var p=Rules.New("多图测试"); var a=p.Diagrams[0]; Rules.RenameDiagram(p,a,"A");
        Rules.AddCategory(a,"数据"); var data=Rules.AddVariable(p,a,"Payload","数据");
        var local=Rules.AddVariable(p,a,"Private","Default"); var n=Rules.AddNode(p,a,"Reader",-50,30);
        var sink=Rules.AddNode(p,a,"Sink",420,150);
        var input=new Port { Name="输入",Inputs={data.Id} }; sink.Ports.Add(input);
        var output=new Port { Name="输出",ReturnId=data.Id }; n.Ports.Add(output);
        Reject(()=>Rules.Connect(a,input,n),"missing output accepted");
        Reject(()=>Rules.Connect(a,output,n),"self connection accepted");
        var edge=Rules.Connect(a,output,sink); Rules.Connect(a,output,sink);
        Check(a.Wires.Count==2,"parallel connections should have independent sockets");
        Reject(()=>Rules.AddVariable(p,a,"Reader","Default"),"node/variable name collision");
        Reject(()=>Rules.AddNode(p,a,"Payload",0,0),"regular variable/node name collision");
        var b=Rules.AddDiagram(p,"A_B");
        Rules.AddVariable(p,b,"C","Default"); Reject(()=>Rules.AddVariable(p,a,"B_C","Default"),"underscore ID collision");
        Check(Rules.Available(p,b).All(v=>v.Id!=data.Id && v.Id!=local.Id),"private reference leaked");
        var shared=new VarRef { Owner=a,Variable=data }; Rules.SetGlobal(p,shared,true);
        var nodeRef=new VarRef { Owner=a,Node=n }; Rules.SetGlobal(p,nodeRef,true);
        Check(Rules.Available(p,b).Count(v=>v.Owner==a)==2,"global choices missing");
        var log=Rules.AddNode(p,b,"Log",30,20);
        log.Items.Add(new NodeItem { Kind="variable",Value=data.Id }); log.Items.Add(new NodeItem { Kind="variable",Value=n.VariableId });
        var trace=new Port { Name="Trace",Inputs={data.Id},ReturnId=n.VariableId }; log.Ports.Add(trace);
        Reject(()=>Rules.SetGlobal(p,shared,false),"demotion orphaned cross-graph references");
        Rules.Rename(p,shared,"Task"); Rules.Rename(p,nodeRef,"Queue"); Rules.RenameDiagram(p,a,"执行图");
        Check(data.Id=="执行图_Task" && n.VariableId=="执行图_Queue","renamed IDs incorrect");
        Check(output.ReturnId==data.Id && input.Inputs.Single()==data.Id && a.Wires.Contains(edge),"edge lost on rename");
        Check(trace.Inputs.Single()==data.Id && trace.ReturnId==n.VariableId && log.Items[0].Value==data.Id && log.Items[1].Value==n.VariableId,"cross-graph remapping failed");
        Rules.Validate(p); var copy=Storage.Parse(Storage.Pack(p)); Check(Storage.Pack(copy)==Storage.Pack(p),"project round trip");
        var legacy=Storage.Unpack<Project>(Storage.Pack(p));
        var legacyWire=legacy.Diagrams[0].Wires[0]; legacyWire.To=input.Key;
        var migrated=Storage.Parse(Storage.Pack(legacy)).Diagrams[0].Wires[0];
        Check(migrated.To==sink.Key && migrated.TargetSide==input.Side && migrated.TargetPosition==input.Position,"legacy destination migration");
        output.ReturnId=local.Id; Rules.Prune(p);
        var view=new Scene(p,a,new Preferences(),1);
        Check(view.Ports[edge.Key].Title.Text==local.Name && view.Ports[edge.Key].Incoming==edge,"generated endpoint failed to follow changed output");
        output.ReturnId=data.Id;
        a.Variables.Remove(data); Rules.Prune(p);
        Check(a.Wires.Count==0 && input.Inputs.Count==0 && output.ReturnId==null && trace.Inputs.Count==0 && log.Items.Count==1,"deletion left stale uses");
        a.Nodes.Remove(n); Rules.Prune(p); Check(trace.ReturnId==null && log.Items.Count==0,"node variable removal");
        Rules.Validate(p);
        Reject(()=>Storage.Parse("{}"),"unrecognised format accepted");
        Reject(()=>Storage.Parse(Storage.Pack(p).Replace("\"Version\":1","\"Version\":2")),"unknown format version accepted");
        var damaged=Storage.Parse(Storage.Pack(p)); damaged.Diagrams[0].Wires.Add(new Wire { From="bad",To="bad" });
        Reject(()=>Rules.Validate(damaged),"dangling edge accepted");
    }
    static void Geometry()
    {
        var p=Example.Create(); var d=p.Diagrams[0]; var s=new Preferences();
        var scene=new Scene(p,d,s,1);
        foreach(var port in scene.Ports.Values) Check(port.Dots.Count==port.Ends.Count+(port.Incoming==null?1:0),"empty socket missing");
        var src=scene.Ports[d.Wires[0].From]; var rect=src.Owner.Box; var c=src.Owner.Center;
        string side; double fraction;
        Check(!Scene.TryDock(src,rect.TopRight,s.Bevel,out side,out fraction),"corner should cancel slide");
        foreach(var move in new[] { new Vector(240,15),new Vector(-240,-18),new Vector(14,210),new Vector(-11,-220) })
        {
            Check(Scene.TryDock(src,c+move,s.Bevel,out side,out fraction),"straight face projection failed");
            src.Port.Side=side; src.Port.Position=fraction;
            scene=new Scene(p,d,s,1); src=scene.Ports[src.Port.Key]; c=src.Owner.Center;
            var chip=new Point(src.Box.X+src.Box.Width/2,src.Box.Y+src.Box.Height/2);
            Check(Math.Abs(Vector.CrossProduct(chip-c,move))<.001,"interface centre is not on cursor ray");
        }
        var referenced=d.Nodes[1]; var owner=d.Nodes[0];
        owner.Items.Add(new NodeItem { Kind="variable",Value=referenced.VariableId });
        owner.Items.Add(new NodeItem { Kind="variable",Value=referenced.VariableId });
        scene=new Scene(p,d,s,1);
        var ownerView=scene.Nodes.First(v=>v.Node==owner);
        var rows=ownerView.Items.Where(i=>i.Item.Value==referenced.VariableId).ToList();
        Check(scene.References.Count==2,"Expected one reference arrow per variable row");
        for(int i=0;i<rows.Count;i++)
        {
            var arrow=scene.References[i];
            Check(!ownerView.Box.Contains(arrow.Tip) && Math.Abs(arrow.Tip.Y-rows[i].Box.Top-rows[i].Box.Height/2)<.001,"Reference arrow misses variable row");
        }
        var start=new Point(100,113); var end=new Point(444,258); var sn=new Vector(1,0); var en=new Vector(-1,0);
        var obstacles=new List<Rect> { new Rect(220,72,90,244) };
        var points=Routing.Points(start,sn,end,en,"grid",24,obstacles);
        for(int i=1;i<points.Count;i++)
        {
            Vector v=points[i]-points[i-1]; Check(Math.Abs(v.X)<.001 || Math.Abs(v.Y)<.001,"grid route contains diagonal");
            for(int k=0;k<=10;k++) Check(!obstacles[0].Contains(points[i-1]+v*k/10.0),"route intersects obstacle");
        }
        var direct=Routing.Points(start,sn,end,new Vector(0,-1),"direct",24,obstacles);
        Check(direct.Count==4 && (direct[1]-direct[0]).Y==0 && (direct[3]-direct[2]).X==0,"direct stubs are not perpendicular");
        foreach(var pts in new[]{points,direct})
            Check(Routing.Smooth(pts,12).Figures[0].Segments.Any(x=>x is QuadraticBezierSegment),"path does not round bends");
        var n=d.Nodes[0]; double oldH=scene.Nodes[0].Box.Height;
        n.Items.Add(new NodeItem { Kind="note",Value=string.Join("\n",Enumerable.Repeat("多行说明文字",8)) });
        scene=new Scene(p,d,s,1); Check(scene.Nodes[0].Box.Height>oldH+80,"content container did not grow");
    }
    static void Disk(string dir)
    {
        string legacy=Path.Combine(dir,"CodeCanvas"), current=Path.Combine(dir,"ModelDrawer");
        Directory.CreateDirectory(legacy);
        new Preferences { GridSize=32 }.Save(Path.Combine(legacy,"settings.json"));
        File.WriteAllText(Path.Combine(legacy,"recent-project.json"),Storage.Pack("last.codegraph"));
        Preferences.ImportLegacySettings(dir);
        Check(Preferences.Load(Path.Combine(current,"settings.json")).GridSize==32,"old settings were not imported");
        Check(Storage.Unpack<string>(File.ReadAllText(Path.Combine(current,"recent-project.json")))=="last.codegraph","recent project was not imported");
        new Preferences { GridSize=28 }.Save(Path.Combine(current,"settings.json"));
        Preferences.ImportLegacySettings(dir);
        Check(Preferences.Load(Path.Combine(current,"settings.json")).GridSize==28,"migration replaced newer settings");
        var p=Example.Create(); string file=Path.Combine(dir,"中文项目.codegraph");
        string version=Storage.Write(file,Storage.Pack(p)),read;
        var reopened=Storage.Read(file,out read); Check(read==version && Storage.Pack(p)==Storage.Pack(reopened),"disk round trip");
        p.Name="第二次保存"; string next=Storage.Write(file,Storage.Pack(p),version); Check(next!=version,"save version did not change");
        Reject(()=>Storage.Write(file,"{}",version),"stale writer overwrote project");
        Check(Storage.Read(file,out read).Name=="第二次保存","failed write damaged disk project");
        Check(!Directory.EnumerateFiles(dir,"*.tmp").Any(),"temporary file remained after save");
    }
    static void Layout(FrameworkElement root,double width,double height)
    { root.Measure(new Size(width,height)); root.Arrange(new Rect(0,0,width,height)); root.UpdateLayout(); }
    static void Capture(FrameworkElement root,int w,int h,string path)
    {
        Layout(root,w,h); var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        image.Render(root); var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using(var file=File.Create(path)) encoder.Save(file);
    }
    static void Gestures(string dir)
    {
        var settings=Path.Combine(dir,"gesture-settings.json");
        var host=new MainWindow(null,new Preferences(),settings);
        Check(host.Active.Nodes.Count==0,"Startup should show an empty diagram");
        host.LoadProject(Example.Create(),null,null,true);
        var root=(FrameworkElement)host.Content; Layout(root,1160,714); var g=host.Surface; g.Fit();
        Check(g.ActualWidth>800 && g.ActualHeight>400,"canvas was not laid out");
        Capture(root,1160,714,Path.Combine(dir,"主窗口.png"));
        var d=host.Active; var edge=d.Wires[0]; var src=g.Scene.Ports[edge.From]; var dest=g.Scene.Ports[edge.Key];
        var hit=new Hit { Part=Part.Port,Node=src.Owner.Node,Port=src.Port };
        int links=d.Wires.Count; string srcKey=src.Port.Key,destKey=dest.Owner.Node.Key;
        Point start=g.Screen(src.Free),end=g.Screen(dest.Owner.Center);
        g.StartGesture(hit,start); g.MoveGesture(end); g.FinishGesture(end);
        Check(d.Wires.Count==links+1 && host.Dirty,"mouse drag did not create a valid wire");
        Check(g.Scene.Ports[srcKey].Dots.Count==3 && g.Scene.Nodes.Single(x=>x.Node.Key==destKey).Ports.Count(x=>x.Incoming!=null)==2,"parallel wire did not get its own socket");
        var wv=g.Scene.Wires.Last(); Check(wv.Text.Text==Rules.Display(host.Document,src.Port.ReturnId),"wire return label");
        Check(g.HitAt(g.Scene.Ports[srcKey].Socket(d.Wires.Last().Key)).Wire==d.Wires.Last(),"occupied socket does not select its wire");
        host.History(false); Check(host.Active.Wires.Count==links && !host.Dirty,"undo link");
        host.History(true); Check(host.Active.Wires.Count==links+1 && host.Dirty,"redo link");
        d=host.Active; src=g.Scene.Ports[srcKey]; var badTarget=g.Scene.Ports.Values.First(x=>x.Port.Key!=srcKey && x.Port.Key!=destKey && !x.Port.Inputs.Contains(src.Port.ReturnId));
        hit=new Hit { Part=Part.Port,Node=src.Owner.Node,Port=src.Port };
        string before=host.Snapshot(); end=g.Screen(badTarget.Free);
        g.StartGesture(hit,g.Screen(src.Free)); g.MoveGesture(end); g.FinishGesture(end);
        Check(host.Snapshot()==before,"rejected link changed the model or dock");
        g.StartGesture(hit,g.Screen(src.Free)); var blank=g.Screen(new Point(-700,-320)); g.MoveGesture(blank); g.CancelGesture();
        Check(host.Snapshot()==before,"Escape did not roll back the source dock");
        g.StartGesture(hit,g.Screen(src.Free)); g.FinishGesture(g.Screen(src.Owner.Center));
        Check(host.Snapshot()==before,"new wire connected to its own node");
        var existing=d.Wires.Last();
        var receiver=g.Scene.Ports[existing.Key];
        var fromSameNode=receiver.Owner.Ports.First(x=>x.Incoming==null && x.Port.ReturnId!=null);
        var sourceSocket=src.Socket(existing.Key);
        g.StartGesture(g.HitAt(sourceSocket),g.Screen(sourceSocket)); g.FinishGesture(g.Screen(fromSameNode.Free));
        Check(d.Wires.Count==links,"rewiring the source created a loop");
        host.History(false); d=host.Active;
        var alternate=g.Scene.Nodes.Last();
        var movedWire=d.Wires.Last();
        var connected=g.Scene.Ports[movedWire.Key].Socket(movedWire.Key);
        g.StartGesture(g.HitAt(connected),g.Screen(connected));
        g.FinishGesture(g.Screen(alternate.Center));
        Check(movedWire.To==alternate.Node.Key && movedWire.From==srcKey && d.Wires.Count==links+1,"reconnect did not retain wire");
        host.History(false); d=host.Active;
        foreach(var portKey in new[] { srcKey,d.Wires.Last().Key })
        {
            var socket=g.Scene.Ports[portKey].Socket(d.Wires.Last().Key);
            g.StartGesture(g.HitAt(socket),g.Screen(socket)); g.FinishGesture(blank);
            Check(d.Wires.Count==links,"invalid endpoint drop failed to disconnect");
            host.History(false); d=host.Active;
            Check(d.Wires.Count==links+1,"undo endpoint removal");
        }
        var incoming=d.Wires.Last();
        var endView=g.Scene.Ports[incoming.Key];
        var body=g.HitAt(endView.Grip);
        Check(body.Part==Part.Grip && body.Wire==incoming,"receiver body should slide");
        var slideEnd=g.Screen(endView.Owner.Center+new Vector(0,-160));
        var priorState=host.Snapshot();
        g.StartGesture(body,g.Screen(endView.Grip)); g.MoveGesture(slideEnd);
        Check(incoming.TargetSide=="top" && g.Scene.Ports[incoming.Key].Port.Side=="top","receiver slide did not update placement");
        g.CancelGesture(); Check(host.Snapshot()==priorState,"cancel receiver slide");
        g.StartGesture(body,g.Screen(endView.Grip)); g.FinishGesture(slideEnd);
        Check(g.Scene.Ports[incoming.Key].Owner.Node.Key==destKey && d.Wires.Count==links+1,"receiver slide changed connection");
        g.Rebuild(); src=g.Scene.Ports[srcKey];
        var grip=g.HitAt(src.Grip); Check(grip.Part==Part.Grip,"manual slide handle not hittable");
        end=g.Screen(src.Owner.Center+new Vector(0,170));
        g.StartGesture(grip,g.Screen(src.Grip)); g.MoveGesture(end); g.FinishGesture(end);
        Check(src.Port.Side=="bottom" && d.Wires.Count==links+1,"manual slide connected or failed");
        Point anchor=new Point(195,215),world=g.World(anchor); g.Zoom(1.21,anchor);
        Check((g.World(anchor)-world).Length<.0001,"wheel zoom moved pointer's world coordinate");
        var oldCenter=g.Center; g.StartGesture(new Hit(),anchor,true); g.MoveGesture(anchor+new Vector(70,45)); g.FinishGesture(anchor+new Vector(70,45));
        Check((g.Center-oldCenter).Length>50,"background pan failed");
        var node=d.Nodes[0]; Point prior=new Point(node.X,node.Y); var nHit=new Hit { Part=Part.Node,Node=node };
        g.StartGesture(nHit,anchor); g.MoveGesture(anchor+new Vector(90,30)); g.FinishGesture(anchor+new Vector(90,30));
        Check((new Point(node.X,node.Y)-prior).Length>40,"node drag failed");
        var region=g.Scene.Bounds; region.Inflate(15,15);
        g.StartGesture(new Hit(),g.Screen(region.TopLeft)); g.FinishGesture(g.Screen(region.BottomRight));
        Check(g.SelectedNodes.Count()==d.Nodes.Count,"Marquee did not select all nodes");
        var oldPositions=d.Nodes.ToDictionary(n=>n,n=>new Point(n.X,n.Y));
        g.StartGesture(nHit,anchor); g.FinishGesture(anchor+new Vector(36,12));
        Check(oldPositions.All(pair=>Math.Abs(pair.Key.X-pair.Value.X-36/d.Zoom)<.001),"Group drag changed relative positions");
        var file=Path.Combine(dir,"交互保存.codegraph"); string stamp=Storage.Write(file,host.Snapshot());
        var editing=new MainWindow(file,new Preferences(),settings); Check(editing.Active.Wires.Count==links+1,"startup file argument was ignored");
        editing.Change("校验保存",()=>editing.Document.Name="已从编辑器保存");
        Check(editing.Save(false) && !editing.Dirty,"normal save entry point did not save");
        string verified; var reopened=Storage.Read(file,out verified); Check(verified!=stamp && reopened.Name==editing.Document.Name,"edited project not reopened");
        var restored=new MainWindow(null,new Preferences(),settings);
        Check(restored.Snapshot()==editing.Snapshot() && !restored.Dirty,"last project was not restored");
        var another=Path.Combine(dir,"启动优先级.codegraph");
        Storage.Write(another,Storage.Pack(Rules.New("指定项目")));
        var explicitFile=new MainWindow(another,new Preferences(),settings);
        Check(explicitFile.Document.Name=="指定项目","explicit project should override recent project");
        File.Move(another,another+"."+Guid.NewGuid().ToString("N"));
        var missing=new MainWindow(null,new Preferences(),settings);
        Check(missing.Active.Nodes.Count==0 && !missing.Dirty,"missing recent project should fall back to empty");
        var project=Rules.New("定位测试"); var first=project.Diagrams[0];
        var owner=Rules.AddNode(project,first,"引用者",20,20);
        var local=Rules.AddNode(project,first,"本图目标",600,-300);
        var second=Rules.AddDiagram(project,"第二图"); var remote=Rules.AddNode(project,second,"跨图目标",-500,400);
        remote.Global=true;
        owner.Items.Add(new NodeItem { Kind="variable",Value=local.VariableId });
        owner.Items.Add(new NodeItem { Kind="variable",Value=remote.VariableId });
        project.ActiveDiagram=first.Key; host.LoadProject(project,null,null,false);
        foreach(var target in new[]{local,remote})
        {
            var item=g.Scene.Nodes.Single(n=>n.Node==owner).Items.Single(i=>i.Item.Value==target.VariableId);
            var worldPoint=new Point(item.Box.Left+5,item.Box.Top+4);
            var click=g.HitAt(worldPoint); var screen=g.Screen(worldPoint);
            g.Select(click); g.StartGesture(click,screen); g.FinishGesture(screen);
            var deadline=DateTime.UtcNow.AddSeconds(6);
            var destination=target==local?first:second;
            var initial=new Point(destination.CenterX,destination.CenterY);
            double zoom=destination.Zoom; bool sawIntermediate=false;
            while(DateTime.UtcNow<deadline)
            {
                g.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle,new Action(()=>{}));
                if(g.Selection.Node==target)
                {
                    if(g.Center==g.Scene.Nodes.Single(n=>n.Node==target).Center) break;
                    if(g.Center!=initial) sawIntermediate=true;
                }
                System.Threading.Thread.Sleep(15);
            }
            Check(sawIntermediate && destination.Zoom==zoom,"reference navigation should animate without zooming");
            Check(g.Selection.Node==target && g.Center==g.Scene.Nodes.Single(n=>n.Node==target).Center,"reference click failed to center target");
        }
        host.LoadProject(Example.Create(),null,null,true); new WindowInteropHelper(host).EnsureHandle();

    }
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            string dir=args.Length>0?Path.GetFullPath(args[0]):Path.Combine(Path.GetTempPath(),"CodeCanvas-checks-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown }; Ui.LoadTheme(app);
            Model(); Console.WriteLine("OK  project model, names, scope and cross-diagram references");
            Geometry(); Console.WriteLine("OK  routing, corner projection, sockets and adaptive layout");
            Disk(dir); Console.WriteLine("OK  save, reopen, conflict detection and atomic replacement");
            Gestures(dir); Console.WriteLine("OK  native UI layout, link gestures, manual slide, zoom, pan, undo and save");
            if(args.Contains("--dialogs")) { DialogChecks.Run(dir); Console.WriteLine("OK  native editor dialogs, node menu, variable picker, project save and persisted style settings"); }
            Console.WriteLine(assertions+" assertions passed. "+dir); return 0;
        }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
