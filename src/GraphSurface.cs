using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ModelDrawer
{
    internal enum Part { Canvas, Node, Item, Add, Port, Grip, Wire }
    internal class Hit
    {
        public Part Part;
        public Node Node;
        public NodeItem Item;
        public Port Port;
        public Wire Wire;
    }

    internal class GraphSurface : FrameworkElement
    {
        readonly MainWindow host;
        internal Scene Scene { get; private set; }
        internal Hit Selection { get; private set; } = new Hit();
        readonly HashSet<Node> selectedNodes=new HashSet<Node>();
        internal IEnumerable<Node> SelectedNodes => selectedNodes;
        readonly Dictionary<Node,Point> dragOrigins=new Dictionary<Node,Point>();
        Rect Marquee => new Rect(World(down),mouse);
        readonly DispatcherTimer referenceClick=new DispatcherTimer();
        readonly DispatcherTimer panTimer=new DispatcherTimer(DispatcherPriority.Render) { Interval=TimeSpan.FromMilliseconds(16) };
        readonly System.Diagnostics.Stopwatch panClock=new System.Diagnostics.Stopwatch();
        Point panStart,panEnd;
        double panDuration;
        VarRef pendingReference;
        Hit hover=new Hit(), pressed;
        string gesture,before,oldSide;
        bool moved;
        Point down,original,mouse;
        double oldPosition;
        Wire reconnect;
        bool movingSource;
        NodeView targetNode;
        string targetSide;
        double targetPosition;
        bool SameNode => movingSource ? target!=null && Scene.Ports[target.Key].Owner.Node==pressed.Node :
            targetNode!=null && targetNode.Node==pressed.Node;
        bool ValidLink => !SameNode && ( movingSource ? target!=null && !string.IsNullOrEmpty(target.ReturnId) :
            targetNode!=null && !string.IsNullOrEmpty(pressed.Port.ReturnId));
        Port target;
        double sceneDpi;
        Diagram D => host.Active;
        Preferences S => host.Prefs;
        public GraphSurface(MainWindow host)
        {
            panTimer.Tick+=(sender,e)=>AdvanceReferencePan();
            Unloaded+=(sender,e)=>CancelReferenceNavigation();
            referenceClick.Interval=TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime);
            referenceClick.Tick+=(sender,e)=>FollowReference();
            LostKeyboardFocus+=(sender,e)=>CancelReferenceNavigation();
            this.host=host; Focusable=true; ClipToBounds=true; FocusVisualStyle=null;
            System.Windows.Automation.AutomationProperties.SetName(this,"结构图画布");
        }
        VarRef ReferenceAt(Hit hit)
        {
            VarRef reference;
            return hit.Item?.Kind=="variable" && Scene.NodeReferences.TryGetValue(hit.Item.Value,out reference)
                && reference.Node!=hit.Node ? reference : null;
        }
        void CancelReferenceNavigation()
        {
            referenceClick.Stop(); pendingReference=null;
            panTimer.Stop(); panClock.Reset();
        }
        void FollowReference()
        {
            var reference=pendingReference;
            CancelReferenceNavigation();
            if(reference==null) return;
            if(reference.Owner!=D) host.Switch(reference.Owner);
            var view=Scene.Nodes.First(n=>n.Node==reference.Node);
            selectedNodes.Clear(); hover=new Hit();
            Select(new Hit { Part=Part.Node,Node=view.Node });
            panStart=Center; panEnd=view.Center;
            if(panStart!=panEnd)
            {
                panDuration=Routing.Clamp(200+(panEnd-panStart).Length*D.Zoom*.20,220,480);
                panClock.Restart(); panTimer.Start();
            }
            host.Hint("定位到「"+view.Node.Name+"」。");
        }
        void AdvanceReferencePan()
        {
            double t=Math.Min(1,panClock.Elapsed.TotalMilliseconds/panDuration);
            double eased=t*t*(3-2*t);
            Point position=t==1?panEnd:panStart+(panEnd-panStart)*eased;
            D.CenterX=position.X; D.CenterY=position.Y;
            if(t==1) { panTimer.Stop(); panClock.Reset(); }
            InvalidateVisual();
        }
        public void Rebuild(bool clear=false)
        {
            CancelReferenceNavigation();
            Scene=null; hover=new Hit();
            if (clear) { Selection=new Hit(); selectedNodes.Clear(); }
            EnsureScene(); InvalidateVisual();
        }
        void EnsureScene()
        {
            double dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (Scene==null || Math.Abs(sceneDpi-dpi)>.001)
            { sceneDpi=dpi; Scene=new Scene(host.Document,D,S,dpi); }
        }
        void GeometryChanged() { Scene=null; EnsureScene(); InvalidateVisual(); }
        public Point World(Point screen) => new Point(D.CenterX+(screen.X-ActualWidth/2)/D.Zoom,D.CenterY+(screen.Y-ActualHeight/2)/D.Zoom);
        public Point Screen(Point world) => new Point((world.X-D.CenterX)*D.Zoom+ActualWidth/2,(world.Y-D.CenterY)*D.Zoom+ActualHeight/2);
        public Point Center => new Point(D.CenterX,D.CenterY);
        public void Zoom(double factor,Point? anchor=null)
        {
            if (gesture!=null) return;
            CancelReferenceNavigation();
            Point here=anchor??new Point(ActualWidth/2,ActualHeight/2), world=World(here);
            D.Zoom=Routing.Clamp(D.Zoom*factor,.2,3);
            D.CenterX=world.X-(here.X-ActualWidth/2)/D.Zoom; D.CenterY=world.Y-(here.Y-ActualHeight/2)/D.Zoom;
            InvalidateVisual(); host.ViewChanged();
        }
        public void Fit()
        {
            if (gesture!=null) return;
            EnsureScene();
            CancelReferenceNavigation();
            if (Scene.Bounds.IsEmpty) { D.Zoom=1; D.CenterX=0; D.CenterY=0; }
            else
            {
                var b=Scene.Bounds;
                var placed=new List<Rect>();
                foreach(var pv in Scene.Ports.Values.Where(p=>p.Port.Pinned || S.PinAll))
                {
                    var label=BubbleText(pv);
                    if(label==null) continue;
                    var box=BubbleBox(pv,label,placed); placed.Add(box); b.Union(box);
                }
                D.CenterX=b.Left+b.Width/2; D.CenterY=b.Top+b.Height/2;
                D.Zoom=Routing.Clamp(Math.Min((ActualWidth-94)/Math.Max(1,b.Width),(ActualHeight-88)/Math.Max(1,b.Height)),.2,1.22);
            }
            InvalidateVisual(); host.ViewChanged();
        }
        public void Select(Hit hit)
        {
            CancelReferenceNavigation();
            if(hit==null || (hit.Part!=Part.Node && hit.Part!=Part.Item) || !selectedNodes.Contains(hit.Node))
                selectedNodes.Clear();
            Selection=hit??new Hit(); InvalidateVisual();
        }
        protected override void OnRenderSizeChanged(SizeChangedInfo info) { base.OnRenderSizeChanged(info); InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            EnsureScene();
            dc.DrawRectangle(Ui.B(S.Canvas),null,new Rect(RenderSize));
            if (ActualWidth<1 || ActualHeight<1) return;
            DrawGrid(dc);
            var transform=new Matrix(D.Zoom,0,0,D.Zoom,ActualWidth/2-D.CenterX*D.Zoom,ActualHeight/2-D.CenterY*D.Zoom);
            dc.PushTransform(new MatrixTransform(transform));
            const string referenceColor="#ACB6BB";
            var referencePen=new Pen(Ui.B(referenceColor),1.4) { DashStyle=DashStyles.Dash };
            foreach(var reference in Scene.References)
            {
                dc.DrawGeometry(null,referencePen,reference.Path);
                DrawArrow(dc,reference.Tip,reference.Direction,referenceColor);
            }
            foreach (var w in Scene.Wires) if (!moved || w.Wire!=reconnect) DrawWire(dc,w);
            foreach (var n in Scene.Nodes) DrawNode(dc,n);
            foreach (var n in Scene.Nodes) foreach (var p in n.Ports) DrawPort(dc,p);
            if (gesture=="link" && moved) DrawPreview(dc);
            var bubbles=new List<Rect>();
            foreach (var pv in Scene.Ports.Values)
                if (pv.Port.Pinned || S.PinAll || (hover.Port==pv.Port && gesture==null)) DrawBubble(dc,pv,bubbles);
            if(gesture=="box" && moved) dc.DrawRectangle(Ui.B("#202E8269"),Ui.Pen("#669B88",1/D.Zoom),Marquee);
            dc.Pop();
            if (Scene.Nodes.Count==0)
            {
                var text=Scene.Text("双击画布，创建第一个节点",16,Ui.Muted);
                var x=ActualWidth/2; var y=ActualHeight/2;
                Glyph.Draw(dc,"node",new Rect(x-17,y-40,34,34),"#87A297");
                dc.DrawText(text,new Point(x-text.Width/2,y+6));
            }
        }
        void DrawGrid(DrawingContext dc)
        {
            double step=S.GridSize*D.Zoom;
            int stride=step<8?2:1; step*=stride;
            double ox=ActualWidth/2-D.CenterX*D.Zoom,oy=ActualHeight/2-D.CenterY*D.Zoom;
            var minor=Ui.Pen(S.Grid,.65); var major=Ui.Pen(S.Grid,1.15);
            Action<double,double,bool> axis=(origin,length,isX)=>{
                double index=Math.Ceiling(-origin/step),first=origin+index*step;
                int count=(int)Math.Ceiling(length/step)+1;
                for(int i=0;i<count;i++)
                {
                    double v=first+i*step;
                    var pen=((index+i)*stride)%5==0?major:minor;
                    dc.DrawLine(pen,isX?new Point(v,0):new Point(0,v),isX?new Point(v,ActualHeight):new Point(ActualWidth,v));
                }
            };
            axis(ox,ActualWidth,true); axis(oy,ActualHeight,false);
        }
        void DrawWire(DrawingContext dc,WireView w)
        {
            bool selected=Selection.Wire==w.Wire;
            if (selected) dc.DrawGeometry(null,Ui.Pen("#B7DDC9",S.LineWidth+6),w.Path);
            dc.DrawGeometry(null,Ui.Pen(w.Color,S.LineWidth),w.Path);
            DrawArrow(dc,w.Tip,-w.To.Normal,w.Color);
            var box=w.Label;
            dc.DrawRoundedRectangle(Ui.B("#F9FBF9"),Ui.Pen(selected?w.Color:"#CFDAD3",.9),box,4,4);
            dc.DrawText(w.Text,new Point(box.Left+6.5,box.Top+2.5));
        }
        static void DrawArrow(DrawingContext dc,Point tip,Vector direction,string color)
        {
            if (direction.LengthSquared<.0001) return;
            direction.Normalize(); var normal=new Vector(-direction.Y,direction.X);
            var geometry=new StreamGeometry();
            using(var g=geometry.Open())
            {
                g.BeginFigure(tip,true,true); g.LineTo(tip-direction*9+normal*4.5,true,false);
                g.LineTo(tip-direction*9-normal*4.5,true,false);
            }
            dc.DrawGeometry(Ui.B(color),null,geometry);
        }
        void DrawNode(DrawingContext dc,NodeView n)
        {
            var r=n.Box;
            string accent=Preferences.IsColor(n.Node.Accent)?n.Node.Accent:Ui.Green;
            bool selected=gesture=="box" && moved?Marquee.IntersectsWith(r):
                selectedNodes.Contains(n.Node) || (Selection.Node==n.Node && Selection.Wire==null);
            var shadow=r; shadow.Offset(0,2);
            dc.DrawGeometry(Ui.B("#180F2E21"),null,Routing.Beveled(shadow,S.Bevel));
            var geom=Routing.Beveled(r,S.Bevel);
            if (selected || (gesture=="link" && targetNode==n && ValidLink)) dc.DrawGeometry(null,Ui.Pen("#A9D7BF",4.5),geom);
            dc.DrawGeometry(Ui.B(S.NodeFill),Ui.Pen(selected?Ui.Green:S.NodeBorder,selected?1.6:1),geom);
            var badge=new Rect(r.X+14,r.Y+11,24,24);
            dc.DrawRoundedRectangle(Ui.B(accent),null,badge,5,5);
            Glyph.Draw(dc,"nodes",new Rect(badge.X+4,badge.Y+4,16,16),Ui.White);
            dc.DrawText(n.Title,new Point(r.X+47,r.Y+(45-n.Title.Height)/2));
            var plus=n.Add;
            dc.DrawRoundedRectangle(Ui.B(hover.Node==n.Node && hover.Part==Part.Add?Ui.Pale:"#F1F4F1"),null,plus,4,4);
            Glyph.Draw(dc,"plus",new Rect(plus.X+4,plus.Y+4,14,14),Ui.Muted);
            dc.DrawLine(Ui.Pen(Ui.Line,1),new Point(r.X+1,r.Y+45),new Point(r.Right-1,r.Y+45));
            foreach (var item in n.Items)
            {
                bool variable=item.Item.Kind=="variable",active=Selection.Item==item.Item;
                var b=item.Box;
                if (variable)
                {
                    dc.DrawRoundedRectangle(Ui.B(S.VariableFill),active?Ui.Pen(Ui.Green,1.1):null,b,4,4);
                    dc.DrawText(item.Text,new Point(b.X+9,b.Y+3.5));
                }
                else
                {
                    if (active) dc.DrawRoundedRectangle(Ui.B(Ui.Pale),null,b,3,3);
                    dc.DrawLine(Ui.Pen("#D4DFD8",2),new Point(b.X+2,b.Y+4),new Point(b.X+2,b.Bottom-4));
                    dc.DrawText(item.Text,new Point(b.X+12,b.Y+2));
                }
            }
            if (n.Items.Count==0)
                dc.DrawText(Scene.Text("从 ＋ 添加内容",S.TextSize-1,"#7A8C80"),new Point(r.X+16,r.Y+58));
        }
        void DrawPort(DrawingContext dc,PortView p)
        {
            string color=Preferences.IsColor(p.Port.Accent)?p.Port.Accent:S.PortText;
            if (p.Port==target && gesture=="link")
                color=ValidLink?"#247551":"#B95642";
            bool active=Selection.Port==p.Port || hover.Port==p.Port || target==p.Port;
            dc.DrawGeometry(Ui.B(S.PortFill),Ui.Pen(color,active?1.8:1),Routing.Beveled(p.Box,Math.Min(4,S.Bevel)));
            double textX=p.Box.X+(p.Box.Width-p.Title.Width)/2,textY=p.Box.Y+(p.Box.Height-p.Title.Height)/2;
            dc.DrawText(p.Title,new Point(textX,textY));
            
            if(p.Incoming==null)
            {
                var tangent=new Vector(-p.Normal.Y,p.Normal.X);
                dc.DrawLine(Ui.Pen(color,1.7),p.Grip-tangent*4,p.Grip+tangent*4);
            }
            for(int i=0;i<p.Dots.Count;i++)
                dc.DrawEllipse(Ui.B(p.Incoming==null && i==p.Dots.Count-1?S.NodeFill:color),Ui.Pen(color,1.35),p.Dots[i],3.9,3.9);
        }
        void DrawPreview(DrawingContext dc)
        {
            var p=Scene.Ports[pressed.Port.Key];
            var anchor=reconnect==null?p.Free:p.Socket(reconnect.Key);
            var t=target==null?null:Scene.Ports[target.Key];
            Point end=t==null?mouse:t.Free+t.Normal*4;
            Vector norm=t==null?Routing.Normal(Math.Abs(end.X-anchor.X)>Math.Abs(end.Y-anchor.Y)?
                (end.X>anchor.X?"left":"right"):(end.Y>anchor.Y?"top":"bottom")):t.Normal;
            string color=(SameNode || (movingSource && t!=null && !ValidLink))?"#B95642":S.Line;
            var points=Routing.Points(anchor+p.Normal*4,p.Normal,end,norm,reconnect!=null && reconnect.Route!="default"?reconnect.Route:S.Route,24,Scene.Nodes.Select(n=>n.Box).ToList());
            var pen=new Pen(Ui.B(color),S.LineWidth) { DashStyle=new DashStyle(new double[] { 4,3 },0),DashCap=PenLineCap.Round };
            dc.DrawGeometry(null,pen,Routing.Smooth(points,10)); DrawArrow(dc,movingSource?anchor+p.Normal*4:end,movingSource?-p.Normal:-norm,color);
        }
        FormattedText BubbleText(PortView p)
        {
            var lines=new List<string>();
            if(p.Incoming!=null) lines.Add("来源节点  "+Scene.Ports[p.Incoming.From].Owner.Node.Name);
            if (p.Port.Inputs.Count>0) lines.Add("传入  "+string.Join("、",p.Port.Inputs.Select(id=>Scene.Names[id])));
            if (!string.IsNullOrEmpty(p.Port.ReturnId)) lines.Add("输出  "+Scene.Names[p.Port.ReturnId]);
            if (!string.IsNullOrWhiteSpace(p.Port.Note)) lines.Add(p.Port.Note);
            return lines.Count==0?null:Scene.Text(string.Join("\n",lines),S.TextSize-1,S.NoteText,false,false,230,true);
        }
        Rect BubbleBox(PortView p,FormattedText text,List<Rect> placed)
        {
            double w=text.Width+19,h=text.Height+14; var a=p.Box;
            var choices=new[] { new Rect(a.X+(a.Width-w)/2,a.Top-h-9,w,h),new Rect(a.X+(a.Width-w)/2,a.Bottom+9,w,h),
                new Rect(a.Right+10,a.Y+(a.Height-h)/2,w,h),new Rect(a.Left-w-10,a.Y+(a.Height-h)/2,w,h) };
            return choices.OrderBy(r=>Scene.Nodes.Count(n=>n.Box.IntersectsWith(r))*10+
                Scene.Ports.Values.Count(v=>v.Box.IntersectsWith(r))*2+placed.Count(b=>b.IntersectsWith(r))*8).First();
        }
        void DrawBubble(DrawingContext dc,PortView p,List<Rect> placed)
        {
            var text=BubbleText(p); if(text==null) return;
            var box=BubbleBox(p,text,placed);
            placed.Add(box);
            dc.DrawRoundedRectangle(Ui.B(S.BubbleFill),Ui.Pen("#C9D2CC",1),box,5,5);
            dc.DrawText(text,new Point(box.X+9,box.Y+7));
        }
        PortView PortAt(Point world)
        {
            return Scene.Nodes.AsEnumerable().Reverse().SelectMany(n=>n.Ports.AsEnumerable().Reverse())
                .FirstOrDefault(p=>p.Box.Contains(world) || p.Dots.Any(dot=>(dot-world).Length<=6/D.Zoom+1));
        }
        internal Hit HitAt(Point world)
        {
            EnsureScene();
            var port=PortAt(world);
            if (port!=null)
            {
                if(port.Incoming!=null) return new Hit { Part=(port.Free-world).Length<=Math.Min(6.5,5/D.Zoom)?Part.Wire:Part.Grip,Node=port.Owner.Node,Port=port.Port,Wire=port.Incoming };
                var hit=new Hit { Part=Part.Port,Node=port.Owner.Node,Port=port.Port };
                for(int i=0;i<port.Ends.Count;i++)
                    if ((port.Dots[i]-world).Length<=Math.Min(6.5,5/D.Zoom))
                    { hit.Part=Part.Wire; hit.Wire=Scene.Wires.First(w=>w.Wire.Key==port.Ends[i]).Wire; return hit; }
                if ((world-port.Free).Length>6) hit.Part=Part.Grip;
                return hit;
            }
            foreach (var nv in Scene.Nodes.AsEnumerable().Reverse())
            {
                if (!nv.Box.Contains(world)) continue;
                var item=nv.Items.FirstOrDefault(i=>i.Box.Contains(world));
                return new Hit { Node=nv.Node,Item=item?.Item,Part=nv.Add.Contains(world)?Part.Add:item!=null?Part.Item:Part.Node };
            }
            var tolerance=Ui.Pen(Ui.Ink,Math.Max(8/D.Zoom,S.LineWidth+5));
            var wire=Scene.Wires.AsEnumerable().Reverse().FirstOrDefault(w=>w.Label.Contains(world)||w.Path.StrokeContains(tolerance,world));
            return wire==null?new Hit():new Hit { Part=Part.Wire, Wire=wire.Wire };
        }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if(e.ChangedButton==MouseButton.Middle && gesture==null)
            {
                Focus(); StartGesture(new Hit(),e.GetPosition(this),true); e.Handled=true;
            }
        }
        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            if(e.ChangedButton==MouseButton.Middle && gesture=="pan")
            { FinishGesture(e.GetPosition(this)); e.Handled=true; }
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e); if (gesture!=null) return;
            var screen=e.GetPosition(this); Point world=World(screen);
            var hit=HitAt(world); Focus(); if(hit.Part!=Part.Canvas) Select(hit); e.Handled=true;
            if (hit.Part==Part.Add) { host.AddMenu(hit.Node); return; }
            if (e.ClickCount>=2)
            {
                if (hit.Part==Part.Canvas) host.AddNodeAt(world);
                else host.EditHit(hit);
                return;
            }
            StartGesture(hit,screen);
        }
        internal void StartGesture(Hit hit,Point screen,bool pan=false)
        {
            CancelReferenceNavigation();
            pressed=hit; down=screen; moved=false; target=null; mouse=World(screen); before=null;
            if (pan) { gesture="pan"; original=Center; }
            else if(hit.Part==Part.Canvas) gesture="box";
            else if (hit.Part==Part.Port || hit.Part==Part.Grip)
            {
                gesture=hit.Part==Part.Grip ? "dock" : "link";
                oldPosition=hit.Port.Position; oldSide=hit.Port.Side;
            }
            else if (hit.Part==Part.Wire && hit.Port!=null)
            {
                reconnect=hit.Wire; movingSource=hit.Port.Key==reconnect.From;
                var fixedPort=Scene.Ports[movingSource?reconnect.Key:reconnect.From];
                pressed=new Hit { Part=Part.Port,Port=fixedPort.Port,Node=fixedPort.Owner.Node };
                gesture="link";
            }
            else if (hit.Part==Part.Node || hit.Part==Part.Item)
            {
                gesture="node"; dragOrigins.Clear();
                if(selectedNodes.Contains(hit.Node))
                    foreach(var node in selectedNodes) dragOrigins.Add(node,new Point(node.X,node.Y));
                else dragOrigins.Add(hit.Node,new Point(hit.Node.X,hit.Node.Y));
            }
            else { pressed=null; host.SelectionHint(hit); return; }
            CaptureMouse(); SetCursor(hit);
        }
        internal void MoveGesture(Point screen)
        {
            if (gesture==null) return;
            var delta=screen-down; mouse=World(screen);
            if (!moved && delta.Length<3) return;
            if (!moved && gesture!="pan" && gesture!="box") before=host.Snapshot();
            moved=true;
            if(gesture=="box") { InvalidateVisual(); return; }
            if (gesture=="pan")
            {
                D.CenterX=original.X-delta.X/D.Zoom; D.CenterY=original.Y-delta.Y/D.Zoom; InvalidateVisual();
                return;
            }
            if (gesture=="node")
            {
                foreach(var pair in dragOrigins) { pair.Key.X=pair.Value.X+delta.X/D.Zoom; pair.Key.Y=pair.Value.Y+delta.Y/D.Zoom; }
                GeometryChanged(); return;
            }
            if (gesture=="dock")
            {
                string side; double position;
                var port=Scene.Ports[pressed.Port.Key];
                if (Scene.TryDock(port,mouse,S.Bevel,out side,out position)
                    && (side!=port.Port.Side || Math.Abs(position-port.Port.Position)>.00001))
                { SetDock(pressed,side,position); GeometryChanged(); }
            }
            if (gesture=="link")
            {
                if(movingSource)
                {
                    var candidate=PortAt(mouse);
                    target=candidate!=null && candidate.Incoming==null?candidate.Port:null;
                }
                else
                {
                    targetNode=Scene.Nodes.AsEnumerable().Reverse().FirstOrDefault(n=>n.Box.Contains(mouse));
                    if(targetNode!=null)
                    {
                        var box=targetNode.Box;
                        var direction=mouse-targetNode.Center;
                        if(direction.Length<1) direction=Scene.Ports[pressed.Port.Key].Free-targetNode.Center;
                        bool horizontal=Math.Abs(direction.X/box.Width)>Math.Abs(direction.Y/box.Height);
                        targetSide=horizontal?(direction.X<0?"left":"right"):(direction.Y<0?"top":"bottom");
                        targetPosition=Routing.Clamp(horizontal?(mouse.Y-box.Top)/box.Height:(mouse.X-box.Left)/box.Width,0,1);
                    }
                }
                string hint=SameNode?"接口不能连接到自身所在节点。":ValidLink?"松开鼠标完成关联。":movingSource?"拖到具有输出的起点接口。":
                    string.IsNullOrEmpty(pressed.Port.ReturnId)?"起点接口尚未设置输出。":"拖到目标节点后松开，Esc 取消。";
                host.Hint(hint);
            }
            InvalidateVisual();
        }
        static void SetDock(Hit hit,string side,double position)
        {
            if(hit.Wire!=null) { hit.Wire.TargetSide=side; hit.Wire.TargetPosition=position; }
            else { hit.Port.Side=side; hit.Port.Position=position; }
        }
        internal void FinishGesture(Point screen,bool cancel=false)
        {
            if (gesture==null) return;
            if (!cancel) MoveGesture(screen);
            string action=gesture, snapshot=before; var hit=pressed; bool changed=moved;
            var end=target; string message=null;
            if (action=="link" && moved && !cancel)
            {
                if(!ValidLink)
                {
                    if(reconnect==null) { cancel=true; message=SameNode?"接口不能连接到自身所在节点。":"未连接，请从有输出的接口拖到目标节点。"; }
                    else { D.Wires.Remove(reconnect); Selection=new Hit(); message="已断开连接。"; }
                }
                else
                {
                    Wire wire=reconnect;
                    if(wire==null) wire=Rules.Connect(D,hit.Port,targetNode.Node,targetSide,targetPosition);
                    else if(movingSource) wire.From=end.Key;
                    else { wire.To=targetNode.Node.Key; wire.TargetSide=targetSide; wire.TargetPosition=targetPosition; }
                    Selection=new Hit { Part=Part.Wire,Wire=wire }; message="已关联目标节点。";
                }
            }
            if (cancel && moved)
            {
                if (action=="node") foreach(var pair in dragOrigins) { pair.Key.X=pair.Value.X; pair.Key.Y=pair.Value.Y; }
                if (action=="dock") SetDock(hit,oldSide,oldPosition);
                if (action=="pan") { D.CenterX=original.X; D.CenterY=original.Y; }
            }
            if(action=="box" && !cancel)
            {
                selectedNodes.Clear();
                if(moved) foreach(var view in Scene.Nodes.Where(n=>Marquee.IntersectsWith(n.Box))) selectedNodes.Add(view.Node);
                Selection=new Hit();
                if(selectedNodes.Count>0) message="已选中 "+selectedNodes.Count+" 个节点。拖动可一起移动，Delete 删除。";
            }
            dragOrigins.Clear();
            reconnect=null; targetNode=null; movingSource=false; gesture=null; pressed=null; target=null; before=null; moved=false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if(action=="box" || action=="pan") InvalidateVisual();
            else if (cancel || changed) GeometryChanged();
            if (!cancel && changed && action!="pan" && action!="box") host.Commit(snapshot,message??(action=="dock"?"已移动接口。":"已移动节点。"));
            else if (message!=null || cancel) host.Hint(message??"已取消。");
            else host.SelectionHint(hit);
            if(action=="node" && !cancel && !changed)
            {
                pendingReference=ReferenceAt(hit);
                if(pendingReference!=null) referenceClick.Start();
            }
            Cursor=Cursors.Arrow;
        }
        public bool CancelGesture()
        {
            if (gesture==null) return false;
            FinishGesture(down,true); return true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); var screen=e.GetPosition(this);
            if (gesture!=null) { MoveGesture(screen); return; }
            Hit hit=HitAt(World(screen));
            if (hit.Part!=hover.Part || hit.Node!=hover.Node || hit.Port!=hover.Port || hit.Wire!=hover.Wire)
            { hover=hit; InvalidateVisual(); }
            SetCursor(hit);
        }
        void SetCursor(Hit hit)
        {
            Cursor=gesture=="pan" || gesture=="node"?Cursors.SizeAll:
                hit.Part==Part.Grip?Cursors.ScrollAll:hit.Part==Part.Port?Cursors.Cross:
                hit.Part==Part.Add || hit.Part==Part.Wire || ReferenceAt(hit)!=null?Cursors.Hand:Cursors.Arrow;
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        { base.OnMouseLeftButtonUp(e); if (gesture!=null && gesture!="pan") { FinishGesture(e.GetPosition(this)); e.Handled=true; } }
        protected override void OnLostMouseCapture(MouseEventArgs e)
        { base.OnLostMouseCapture(e); if (gesture!=null) CancelGesture(); }
        protected override void OnMouseLeave(MouseEventArgs e)
        { base.OnMouseLeave(e); if (gesture==null) { hover=new Hit(); InvalidateVisual(); } }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonUp(e); if (gesture!=null) { CancelGesture(); return; }
            var world=World(e.GetPosition(this)); Focus(); var hit=HitAt(world); Select(hit); host.PartMenu(hit,world); e.Handled=true;
        }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        { base.OnMouseWheel(e); Zoom(Math.Pow(1.12,e.Delta/120.0),e.GetPosition(this)); e.Handled=true; }
    }
}
