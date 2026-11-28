using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace ModelDrawer
{
    internal class ItemView
    {
        public NodeItem Item; public Rect Box; public FormattedText Text;
    }
    internal class NodeView
    {
        public Node Node; public Rect Box,Add; public FormattedText Title;
        public List<ItemView> Items=new List<ItemView>();
        public List<PortView> Ports=new List<PortView>();
        public Point Center => new Point(Box.X+Box.Width/2,Box.Y+Box.Height/2);
    }
    internal class PortView
    {
        public Wire Incoming;
        public NodeView Owner; public Port Port; public Rect Box; public FormattedText Title;
        public Vector Normal; public Point Grip;
        public List<string> Ends=new List<string>(); public List<Point> Dots=new List<Point>();
        public Point Free => Dots[Dots.Count-1];
        public Point Socket(string key) => Dots[Ends.IndexOf(key)];
    }
    internal class WireView
    {
        public Wire Wire; public PortView From,To; public PathGeometry Path;
        public Rect Label; public FormattedText Text; public string Color; public Point Tip;
    }
    internal class ReferenceArrow
    {
        public PathGeometry Path;
        public Point Tip;
        public Vector Direction;
    }
    internal class Scene
    {
        public readonly List<NodeView> Nodes=new List<NodeView>();
        public readonly List<ReferenceArrow> References=new List<ReferenceArrow>();
        public readonly List<WireView> Wires=new List<WireView>();
        public readonly Dictionary<string,PortView> Ports=new Dictionary<string,PortView>();
        public readonly Dictionary<string,string> Names;
        public readonly Dictionary<string,VarRef> NodeReferences;
        readonly Dictionary<string,string> descriptions;
        public readonly Preferences Style;
        public readonly double Dpi;
        public Rect Bounds=Rect.Empty;
        public Scene(Project p,Diagram d,Preferences style,double dpi)
        {
            Style=style; Dpi=dpi;
            var available=Rules.Available(p,d).ToList();
            NodeReferences=available.Where(v=>v.Node!=null).ToDictionary(v=>v.Id);
            descriptions=available.Where(v=>!string.IsNullOrWhiteSpace(v.Variable?.Description)).ToDictionary(v=>v.Id,v=>v.Variable.Description);
            Names=available.ToDictionary(v=>v.Id,v=>v.Name);
            var sources=d.Nodes.SelectMany(n=>n.Ports).ToDictionary(port=>port.Key);
            var connections=d.Wires.ToLookup(w=>w.From,w=>w.Key);
            var incoming=d.Wires.ToLookup(w=>w.To);
            foreach (var node in d.Nodes)
            {
                var nv=LayoutNode(node,connections,incoming[node.Key],sources); Nodes.Add(nv); Bounds.Union(nv.Box);
                foreach (var pv in nv.Ports) { Ports[pv.Port.Key]=pv; Bounds.Union(pv.Box); }
            }
            var obstacles=Nodes.Select(n=>n.Box).ToList();
            var byVariable=Nodes.ToDictionary(view=>view.Node.VariableId);
            foreach(var owner in Nodes)
                foreach(var item in owner.Items)
                {
                    NodeView source;
                    if(item.Item.Kind!="variable" || !byVariable.TryGetValue(item.Item.Value,out source) || source==owner) continue;
                    bool fromLeft=source.Center.X<=owner.Center.X;
                    var outward=new Vector(fromLeft?-1:1,0);
                    var tip=new Point(fromLeft?owner.Box.Left-3:owner.Box.Right+3,item.Box.Top+item.Box.Height/2);
                    var delta=tip-source.Center;
                    bool horizontal=Math.Abs(delta.X/source.Box.Width)>=Math.Abs(delta.Y/source.Box.Height);
                    var normal=horizontal?new Vector(delta.X<0?-1:1,0):new Vector(0,delta.Y<0?-1:1);
                    var start=source.Center+normal*((horizontal?source.Box.Width:source.Box.Height)/2+2);
                    var path=ConnectionPath(start,normal,tip,outward,style.Route,obstacles);
                    References.Add(new ReferenceArrow { Path=path,Tip=tip,Direction=-outward });
                    Bounds.Union(path.Bounds);
                }
            foreach (var w in d.Wires)
            {
                var from=Ports[w.From]; var to=Ports[w.Key];
                var color=Preferences.IsColor(w.Color) ? w.Color : style.Line;
                var tip=to.Socket(w.Key)+to.Normal*4;
                var path=ConnectionPath(from.Socket(w.Key)+from.Normal*4,from.Normal,tip,to.Normal,
                    w.Route=="default" ? style.Route : w.Route,obstacles);
                Point mid,tangent; path.GetPointAtFractionLength(.5,out mid,out tangent);
                var text=Text(Names[from.Port.ReturnId],style.TextSize-1,color,true,false,170);
                var label=new Rect(mid.X-(text.Width+13)/2,mid.Y-(text.Height+5)/2,text.Width+13,text.Height+5);
                Wires.Add(new WireView { Wire=w,From=from,To=to,Path=path,Tip=tip,Text=text,Label=label,Color=color });
                Bounds.Union(path.Bounds); Bounds.Union(label);
            }
        }
        static PathGeometry ConnectionPath(Point start,Vector normal,Point tip,Vector outward,string route,List<Rect> obstacles)
        {
            return Routing.Smooth(Routing.Points(start,normal,tip,outward,route,24,obstacles),12);
        }
        public FormattedText Text(string value,double size,string color,bool mono=false,bool bold=false,double max=0,bool wrap=false)
        {
            var type=new Typeface(mono?Ui.Code:Ui.Font,FontStyles.Normal,bold?FontWeights.SemiBold:FontWeights.Normal,FontStretches.Normal);
            var text=new FormattedText(value??"",CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,type,size,Ui.B(color),Dpi);
            if (max>0 && text.Width>max)
            {
                text.MaxTextWidth=max;
                if (!wrap) { text.MaxLineCount=1; text.Trimming=TextTrimming.CharacterEllipsis; }
            }
            return text;
        }
        public static Size PortSize(PortView pv,string side)
        {
            bool sideways=side=="left" || side=="right";
            double span=18+pv.Ends.Count*12;
            return new Size(Math.Max(pv.Title.Width+27,sideways?48:span),Math.Max(pv.Title.Height+9,sideways?span:24));
        }
        NodeView LayoutNode(Node n,ILookup<string,string> connections,IEnumerable<Wire> incoming,Dictionary<string,Port> sources)
        {
            var nv=new NodeView { Node=n,Title=Text(n.Name,Style.TextSize+3,Style.NodeText,false,true,260) };
            double width=Math.Max(213,nv.Title.Width+88);
            foreach (var item in n.Items)
            {
                bool variable=item.Kind=="variable";
                string value=variable ? Names[item.Value] : item.Value;
                string description;
                if(variable && descriptions.TryGetValue(item.Value,out description)) value+="\n"+description;
                var text=Text(value,Style.TextSize,variable?Style.VariableText:Style.NoteText,variable,false,variable?232:240,true);
                nv.Items.Add(new ItemView { Item=item,Text=text });
                width=Math.Max(width,text.Width+(variable?49:45));
            }
            foreach (var p in n.Ports)
            {
                var pv=new PortView { Owner=nv,Port=p,Ends=connections[p.Key].ToList(),
                    Title=Text(p.Name,Style.TextSize-1,Preferences.IsColor(p.Accent)?p.Accent:Style.PortText,false,true,145) };
                nv.Ports.Add(pv);
            }
            foreach(var wire in incoming)
            {
                var output=Names[sources[wire.From].ReturnId];
                var port=new Port { Key=wire.Key,Name=output,Side=wire.TargetSide,Position=wire.TargetPosition };
                nv.Ports.Add(new PortView { Owner=nv,Port=port,Incoming=wire,Ends={wire.Key},
                    Title=Text(output,Style.TextSize-1,Style.PortText,false,true,145) });
            }
            double height=52+Math.Max(34,nv.Items.Sum(i=>i.Text.Height+(i.Item.Kind=="variable"?12:9)))+11;
            foreach (var group in nv.Ports.GroupBy(p=>p.Port.Side))
            {
                bool vertical=group.Key=="left" || group.Key=="right";
                double space=group.Sum(p=>{ var sz=PortSize(p,group.Key); return (vertical?sz.Height:sz.Width)+7; })+Style.Bevel*2+8;
                if (vertical) height=Math.Max(height,space); else width=Math.Max(width,space);
            }
            nv.Box=new Rect(n.X,n.Y,width,height); nv.Add=new Rect(nv.Box.Right-35,n.Y+11,22,22);
            double y=n.Y+52;
            foreach (var item in nv.Items)
            {
                bool variable=item.Item.Kind=="variable";
                item.Box=new Rect(n.X+15,y,variable?item.Text.Width+18:width-30,item.Text.Height+(variable?7:4));
                y+=item.Box.Height+5;
            }
            foreach (var group in nv.Ports.GroupBy(p=>p.Port.Side)) LayoutSide(nv,group.Key,group.OrderBy(p=>p.Port.Position).ToList());
            return nv;
        }
        static void LayoutSide(NodeView n,string side,List<PortView> ports)
        {
            var normal=Routing.Normal(side); bool horiz=Routing.Horizontal(normal);
            var r=n.Box; var mid=n.Center;
            double along=horiz?r.Height:r.Width,across=horiz?r.Width:r.Height,start=horiz?r.Top:r.Left,center=start+along/2;
            var sizes=ports.Select(p=>PortSize(p,side)).ToList();
            var centers=new double[ports.Count]; double cursor=start+4;
            for(int i=0;i<ports.Count;i++)
            {
                var sz=sizes[i]; double half=(horiz?sz.Height:sz.Width)/2,offset=(horiz?sz.Width:sz.Height)/2-2;
                double desired=center+(ports[i].Port.Position-.5)*along*(1+offset/(across/2));
                centers[i]=Math.Max(desired,cursor+half); cursor=centers[i]+half+7;
            }
            cursor=start+along-4;
            for(int i=ports.Count-1;i>=0;i--)
            {
                var sz=sizes[i]; double half=(horiz?sz.Height:sz.Width)/2;
                centers[i]=Math.Min(centers[i],cursor-half); cursor=centers[i]-half-7;
                var pv=ports[i]; pv.Normal=normal;
                double offset=(horiz?sz.Width:sz.Height)/2-2;
                var c=horiz?new Point(mid.X+normal.X*(across/2+offset),centers[i]):new Point(centers[i],mid.Y+normal.Y*(across/2+offset));
                pv.Box=new Rect(c.X-sz.Width/2,c.Y-sz.Height/2,sz.Width,sz.Height);
                double face=horiz?sz.Width/2:sz.Height/2;
                pv.Grip=c-normal*(face-5);
                var row=horiz?new Vector(0,1):new Vector(1,0);
                if(pv.Incoming!=null) pv.Dots.Add(c+normal*face);
                else for(int k=0;k<=pv.Ends.Count;k++) pv.Dots.Add(c+normal*face+row*((k-pv.Ends.Count/2.0)*12));
            }
        }
        public static bool TryDock(PortView pv,Point mouse,double bevel,out string side,out double position)
        {
            var r=pv.Owner.Box; var mid=pv.Owner.Center; var delta=mouse-mid;
            side=pv.Port.Side; position=pv.Port.Position;
            if (delta.LengthSquared<1) return false;
            bool horiz=Math.Abs(delta.X/r.Width)>Math.Abs(delta.Y/r.Height);
            string face=horiz?(delta.X>0?"right":"left"):(delta.Y>0?"bottom":"top");
            double along=horiz?r.Height:r.Width,across=horiz?r.Width:r.Height;
            double raw=(horiz?delta.Y:delta.X)*across/(2*Math.Abs(horiz?delta.X:delta.Y));
            var sz=PortSize(pv,face);
            double offset=(horiz?sz.Width:sz.Height)/2-2,half=(horiz?sz.Height:sz.Width)/2;
            double chipDelta=raw*(1+offset/(across/2));
            if (Math.Abs(raw)>along/2-bevel-1 || Math.Abs(chipDelta)+half>along/2-4) return false;
            double tangent=(horiz?mid.Y:mid.X)+chipDelta;
            foreach (var other in pv.Owner.Ports.Where(p=>p!=pv && p.Port.Side==face))
            {
                double lo=horiz?other.Box.Top:other.Box.Left,hi=horiz?other.Box.Bottom:other.Box.Right;
                if (tangent+half+6>lo && tangent-half-6<hi) return false;
            }
            side=face; position=.5+raw/along; return true;
        }
    }
}
