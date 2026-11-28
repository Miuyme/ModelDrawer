using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ModelDrawer
{
    internal class ColorField : DockPanel
    {
        readonly TextBox value;
        readonly Button swatch;
        readonly CheckBox custom;
        public string Value
        {
            get
            {
                if(custom!=null && custom.IsChecked!=true) return null;
                var s=value.Text.Trim().ToUpperInvariant();
                Rules.Require(Preferences.IsColor(s),"颜色请输入 # 加六位十六进制数字。"); return s;
            }
        }
        public ColorField(Window owner,string current,string fallback=null)
        {
            if(fallback!=null)
            {
                custom=new CheckBox { Content="自定义",IsChecked=Preferences.IsColor(current),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,9,0) };
                Ui.Dock(this,custom,Dock.Left);
            }
            value=new TextBox { Text=Preferences.IsColor(current)?current:(fallback??"#FFFFFF"),FontFamily=Ui.Code };
            swatch=Ui.Button(null,()=>{
                var picker=new EditorDialog(owner,"选择颜色",400);
                var input=new TextBox { Text=value.Text };
                Ui.Field(picker.Fields,"十六进制颜色",input);
                var palette=new WrapPanel { Margin=new Thickness(0,10,0,0) };
                foreach(var color in new[] { "#FFFFFF","#F3F5F4","#263C32","#286A55","#478B75","#526C9A","#966349","#B95642" })
                {
                    var button=Ui.Button(null,()=>input.Text=color,null,"outline",color);
                    button.Width=32; button.Margin=new Thickness(2); button.Background=Ui.B(color); palette.Children.Add(button);
                }
                picker.Fields.Children.Add(palette);
                picker.Accept=()=>{ Rules.Require(Preferences.IsColor(input.Text.Trim()),"请输入六位十六进制颜色。"); value.Text=input.Text.Trim(); };
                picker.ShowDialog();
            },null,"outline","选择颜色");
            swatch.Content=new Border { Width=18,Height=15,CornerRadius=new CornerRadius(2),BorderBrush=Ui.B("#719083"),BorderThickness=new Thickness(.6) };
            swatch.Width=37; swatch.MinHeight=29; swatch.Padding=new Thickness(3);
            Ui.Dock(this,Ui.Space(swatch,6),Dock.Right); Children.Add(value);
            Action update=()=>{
                ((Border)swatch.Content).Background=Ui.B(Preferences.IsColor(value.Text)?value.Text:"#FFFFFF");
                swatch.IsEnabled=value.IsEnabled=custom==null || custom.IsChecked==true;
            };
            value.TextChanged+=(s,e)=>update();
            if(custom!=null) { custom.Checked+=(s,e)=>update(); custom.Unchecked+=(s,e)=>update(); }
            update();
        }
    }

    internal static class Editors
    {
        public static string Variable(Window owner,MainWindow host,Diagram diagram,Variable existing,string initialCategory=null)
        {
            string diagramKey=diagram.Key,original=existing?.Id,result=null;
            var w=new EditorDialog(owner,existing==null?"新建变量":"编辑变量",445,existing==null?"创建":"保存");
            var name=new TextBox { Text=existing?.Name??"" }; Ui.Field(w.Fields,"变量名称",name);
            var description=new TextBox { Text=existing?.Description??"",AcceptsReturn=true,Height=65,
                TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalContentAlignment=VerticalAlignment.Top };
            Ui.Field(w.Fields,"文字说明",description);
            var category=new ComboBox { IsEditable=true,ItemsSource=diagram.Categories.ToArray(),Text=existing?.Category??initialCategory??Rules.Default };
            Ui.Field(w.Fields,"分类（可输入新分类名称）",category);
            var global=new CheckBox { Content="设为全局变量，供项目中的所有图像使用",IsChecked=existing?.Global??false };
            w.Fields.Children.Add(Ui.Space(global,0,13));
            var id=Ui.Text("",12,Ui.Muted); id.TextWrapping=TextWrapping.Wrap; id.FontFamily=Ui.Code;
            Action showId=()=>id.Text=diagram.Name+"_"+name.Text.Trim();
            name.TextChanged+=(s,e)=>showId(); showId(); Ui.Field(w.Fields,"变量 ID",id);
            w.Accept=()=>{
                string label=Rules.Name(name.Text),cat=Rules.Name(category.Text);
                Rules.Require(cat!=Rules.NodeCategory,"「节点变量」是保留分类。");
                host.Change(existing==null?"已创建变量。":"已更新变量及其引用。",()=>{
                    var d=host.Document.Diagrams.First(x=>x.Key==diagramKey);
                    var v=original==null?null:d.Variables.First(x=>x.Id==original);
                    var updated=Rules.UpdateVariable(host.Document,d,v,label,cat,global.IsChecked==true);
                    updated.Description=string.IsNullOrWhiteSpace(description.Text)?null:description.Text.Trim();
                    result=updated.Id;
                });
            };
            w.Loaded+=(s,e)=>{ name.Focus(); name.SelectAll(); };
            return w.ShowDialog()==true?result:null;
        }
        public static string Pick(Window owner,MainWindow host,Diagram diagram,string current,IEnumerable<string> excluded=null,string nodeName=null)
        {
            string result=null,key=diagram.Key; var exclude=new HashSet<string>(excluded??Enumerable.Empty<string>());
            var w=new EditorDialog(owner,"选择变量",478,"使用变量");
            var search=new TextBox(); Ui.Field(w.Fields,"搜索名称或 ID",search);
            var tree=new TreeView { Height=270,BorderBrush=Ui.B(Ui.Line),Padding=new Thickness(5) };
            w.Fields.Children.Add(Ui.Space(tree,0,9));
            Action<string,bool> refresh=(selected,reveal)=>{
                var d=host.Document.Diagrams.First(x=>x.Key==key);
                var refs=Rules.Available(host.Document,d).Where(v=>!exclude.Contains(v.Id)).ToList();
                var names=d.Categories.Concat(refs.Select(v=>v.Category)).Distinct().ToList();
                string open=names.Contains(nodeName)?nodeName:Rules.Default;
                if(reveal) open=refs.FirstOrDefault(v=>v.Id==selected)?.Category??open;
                tree.Items.Clear();
                foreach(var category in names)
                {
                    var header=Ui.Text(category,13,Ui.Green,true);
                    var group=new TreeViewItem { Header=header,Tag=category,IsExpanded=category==open || search.Text.Length>0 };
                    header.MouseLeftButtonDown+=(sender,e)=>{ group.IsExpanded=!group.IsExpanded; group.IsSelected=true; e.Handled=true; };
                    foreach(var v in refs.Where(x=>x.Category==category && x.Id.IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0))
                    {
                        var item=new TreeViewItem { Header=v.Owner==d?v.Name:v.Name+" · "+v.Owner.Name,Tag=v,ToolTip=string.IsNullOrEmpty(v.Variable?.Description)?v.Id:v.Id+"\n"+v.Variable.Description };
                        group.Items.Add(item);
                        if(v.Id==selected && group.IsExpanded) item.IsSelected=true;
                    }
                    if(group.Items.Count>0 || search.Text.Length==0) tree.Items.Add(group);
                }
            };
            search.TextChanged+=(sender,e)=>refresh(null,false); refresh(current,false);
            var add=Ui.Button("新建变量",()=>{
                var d=host.Document.Diagrams.First(x=>x.Key==key);
                var tag=(tree.SelectedItem as TreeViewItem)?.Tag;
                string category=tag as string ?? (tag as VarRef)?.Category;
                string id=Variable(w,host,d,null,d.Categories.Contains(category)?category:null);
                if(id!=null) { search.Clear(); refresh(id,true); }
            },"plus","outline"); w.Fields.Children.Add(Ui.Space(add,0,8));
            w.Accept=()=>{
                var v=(tree.SelectedItem as TreeViewItem)?.Tag as VarRef;
                Rules.Require(v!=null,"请选择一个变量。"); result=v.Id;
            };
            tree.MouseDoubleClick+=(sender,e)=>{
                if((tree.SelectedItem as TreeViewItem)?.Tag is VarRef) { w.Accept(); w.DialogResult=true; }
            };
            return w.ShowDialog()==true?result:null;
        }
        public static void Node(MainWindow host,Node node)
        {
            var w=new EditorDialog(host,"节点属性",448,"保存");
            var name=new TextBox { Text=node.Name }; Ui.Field(w.Fields,"节点名称",name);
            var accent=new ColorField(w,node.Accent,Ui.Green); Ui.Field(w.Fields,"节点标识颜色",accent);
            var global=new CheckBox { Content="将节点名称作为全局节点变量",IsChecked=node.Global };
            w.Fields.Children.Add(Ui.Space(global,0,14));
            string key=node.Key;
            w.Accept=()=>{
                string color=accent.Value,label=Rules.Name(name.Text);
                host.Change("已更新节点及其变量引用。",()=>{
                    var n=host.Active.Nodes.First(x=>x.Key==key);
                    var v=new VarRef { Owner=host.Active,Node=n };
                    Rules.SetGlobal(host.Document,v,global.IsChecked==true);
                    Rules.Rename(host.Document,v,label); n.Accent=color;
                });
            };
            w.Loaded+=(s,e)=>{ name.Focus(); name.SelectAll(); }; w.ShowDialog();
        }
        public static void Port(MainWindow host,Node node,Port original)
        {
            var draft=original==null?Rules.NewPort(node):Storage.Unpack<Port>(Storage.Pack(original));
            var w=new EditorDialog(host,original==null?"创建接口":"接口属性",495,original==null?"创建":"保存");
            var name=new TextBox { Text=draft.Name }; Ui.Field(w.Fields,"接口名称",name);
            var inputs=Ui.Stack(); Ui.Field(w.Fields,"传入变量参数",inputs);
            var ret=new DockPanel(); Ui.Field(w.Fields,"输出",ret);
            Action fill=null;
            fill=()=>{
                inputs.Children.Clear(); ret.Children.Clear();
                foreach(string value in draft.Inputs)
                {
                    string id=value;
                    var row=new DockPanel { Margin=new Thickness(0,1,0,3) };
                    Ui.Dock(row,Ui.IconButton("close","移除此参数",()=>{ draft.Inputs.Remove(id); fill(); }),Dock.Right);
                    var label=Ui.Text(Rules.Display(host.Document,id),13,"#52618C"); label.FontFamily=Ui.Code; label.ToolTip=id;
                    row.Children.Add(new Border { Padding=new Thickness(9,5,9,5),Background=Ui.B("#EEF1F7"),CornerRadius=new CornerRadius(4),Child=label });
                    inputs.Children.Add(row);
                }
                var add=Ui.Button("添加参数",()=>{
                    string id=Pick(w,host,host.Active,null,draft.Inputs,node.Name);
                    if(id!=null) { draft.Inputs.Add(id); fill(); }
                },"plus","outline"); add.HorizontalAlignment=HorizontalAlignment.Left; inputs.Children.Add(add);
                if(!string.IsNullOrEmpty(draft.ReturnId))
                    Ui.Dock(ret,Ui.Space(Ui.IconButton("close","清除输出",()=>{ draft.ReturnId=null; fill(); }),4),Dock.Right);
                var choose=Ui.Button(draft.ReturnId==null?"选择输出变量…":Rules.Display(host.Document,draft.ReturnId),
                    ()=>{ var id=Pick(w,host,host.Active,draft.ReturnId,nodeName:node.Name); if(id!=null) { draft.ReturnId=id; fill(); } },"variable","outline");
                choose.HorizontalContentAlignment=HorizontalAlignment.Left; choose.ToolTip=draft.ReturnId; ret.Children.Add(choose);
            };
            fill();
            var note=new TextBox { Text=draft.Note??"",AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=65,
                VerticalContentAlignment=VerticalAlignment.Top,VerticalScrollBarVisibility=ScrollBarVisibility.Auto }; Ui.Field(w.Fields,"说明文字",note);
            var side=Ui.Combo(new[] {"右侧","左侧","底部","顶部"},"右侧"); side.SelectedIndex=Array.IndexOf(Rules.Sides,draft.Side);
            Ui.Field(w.Fields,"依附边缘",side);
            var pinned=new CheckBox { Content="在接口旁固定显示参数、输出和说明",IsChecked=draft.Pinned };
            w.Fields.Children.Add(Ui.Space(pinned,0,11));
            var color=new ColorField(w,draft.Accent,host.Prefs.PortText); Ui.Field(w.Fields,"接口标识颜色",color);
            w.Accept=()=>{
                draft.Name=Rules.Name(name.Text); draft.Accent=color.Value; draft.Note=note.Text.Trim(); draft.Pinned=pinned.IsChecked==true;
                string face=Rules.Sides[side.SelectedIndex];
                if(face!=draft.Side) { draft.Side=face; draft.Position=.5; }
                var d=host.Active;
                int lost=string.IsNullOrEmpty(draft.ReturnId)?d.Wires.Count(wire=>wire.From==draft.Key):0;
                if(lost>0) Rules.Require(Ui.Confirm(w,"这些参数更改将移除 "+lost+" 条不再匹配的连线。继续保存？"),"已保留原设置，可以继续编辑。");
                host.Change(original==null?"已创建接口。从空圆点拖到目标节点即可连接。":"已更新接口。",()=>{
                    var n=d.Nodes.First(x=>x.Key==node.Key);
                    if(original==null) n.Ports.Add(draft);
                    else n.Ports[n.Ports.FindIndex(p=>p.Key==draft.Key)]=draft;
                    Rules.Prune(host.Document);
                },true);
            };
            w.Loaded+=(s,e)=>{ name.Focus(); name.SelectAll(); }; w.ShowDialog();
        }
        public static void Wire(MainWindow host,Wire wire)
        {
            var w=new EditorDialog(host,"连线属性",465,"保存");
            var src=host.Surface.Scene.Ports[wire.From]; var dest=host.Surface.Scene.Ports[wire.Key];
            var heading=Ui.Text(src.Owner.Node.Name+" / "+src.Port.Name+"  →  "+dest.Owner.Node.Name+" / "+dest.Port.Name,14,Ui.Ink,true);
            heading.TextWrapping=TextWrapping.Wrap; w.Fields.Children.Add(Ui.Space(heading,0,12));
            Ui.Field(w.Fields,"起点输出",Ui.Text(Rules.Display(host.Document,src.Port.ReturnId),13,Ui.Green));
            var route=Ui.Combo(new[] {"跟随应用设置","正交折线","垂直引出后直连"},"跟随应用设置");
            route.SelectedIndex=wire.Route=="grid"?1:wire.Route=="direct"?2:0; Ui.Field(w.Fields,"路径规则",route);
            var color=new ColorField(w,wire.Color,host.Prefs.Line); Ui.Field(w.Fields,"连线颜色",color);
            w.Accept=()=>{
                string custom=color.Value;
                host.Change("已更新连线样式。",()=>{ wire.Color=custom; wire.Route=new[] {"default","grid","direct"}[route.SelectedIndex]; });
            };
            w.ShowDialog();
        }
        public static void Settings(MainWindow host)
        {
            var w=new EditorDialog(host,"外观与交互设置",535,"保存设置");
            var tabs=new TabControl { Margin=new Thickness(0,14,0,0),Background=Ui.B(Ui.White),BorderBrush=Ui.B(Ui.Line) };
            w.Fields.Children.Add(tabs);
            var readers=new List<Action>(); Preferences draft=null;
            Action<Preferences> build=p=>{
                draft=p; tabs.Items.Clear(); readers.Clear();
                Func<string,StackPanel> tab=label=>{
                    var panel=Ui.Stack(); panel.Margin=new Thickness(11,8,11,12);
                    tabs.Items.Add(new TabItem { Header=label,Padding=new Thickness(11,6,11,6),Content=panel }); return panel;
                };
                var canvas=tab("画布"); var nodes=tab("节点与内容"); var ports=tab("接口与连线");
                Action<Panel,string,FrameworkElement> row=(panel,label,control)=>{
                    var pair=new DockPanel { Margin=new Thickness(0,5,0,5) };
                    var t=Ui.Text(label,12,Ui.Muted); t.Width=153; Ui.Dock(pair,t,Dock.Left); pair.Children.Add(control); panel.Children.Add(pair);
                };
                Action<Panel,string,string,Action<string>> color=(panel,label,val,set)=>{
                    var field=new ColorField(w,val); row(panel,label,field); readers.Add(()=>set(field.Value));
                };
                Action<Panel,string,double,Action<double>> number=(panel,label,val,set)=>{
                    var field=new TextBox { Text=val.ToString(CultureInfo.CurrentCulture) }; row(panel,label,field);
                    readers.Add(()=>{ double v; Rules.Require(double.TryParse(field.Text,out v),"请输入有效的数值。"); set(v); });
                };
                color(canvas,"背景颜色",p.Canvas,v=>p.Canvas=v); color(canvas,"网格颜色",p.Grid,v=>p.Grid=v);
                number(canvas,"网格间距（12–64）",p.GridSize,v=>p.GridSize=v);
                color(nodes,"节点底色",p.NodeFill,v=>p.NodeFill=v); color(nodes,"节点边框",p.NodeBorder,v=>p.NodeBorder=v);
                color(nodes,"节点标题",p.NodeText,v=>p.NodeText=v); color(nodes,"变量底色",p.VariableFill,v=>p.VariableFill=v);
                color(nodes,"变量文字",p.VariableText,v=>p.VariableText=v); color(nodes,"说明文字",p.NoteText,v=>p.NoteText=v);
                number(nodes,"基础字号（11–20）",p.TextSize,v=>p.TextSize=v); number(nodes,"圆角半径（0–18）",p.Bevel,v=>p.Bevel=v);
                color(ports,"接口底色",p.PortFill,v=>p.PortFill=v); color(ports,"接口文字与圆点",p.PortText,v=>p.PortText=v);
                color(ports,"详情气泡底色",p.BubbleFill,v=>p.BubbleFill=v); color(ports,"连线颜色",p.Line,v=>p.Line=v);
                number(ports,"线宽（1–6）",p.LineWidth,v=>p.LineWidth=v);
                var route=Ui.Combo(new[] {"正交折线","垂直引出后直连"},p.Route=="grid"?"正交折线":"垂直引出后直连");
                row(ports,"默认路径",route); readers.Add(()=>p.Route=route.SelectedIndex==0?"grid":"direct");
                var pin=new CheckBox { Content="始终显示所有接口详情",IsChecked=p.PinAll }; ports.Children.Add(Ui.Space(pin,0,6));
                readers.Add(()=>p.PinAll=pin.IsChecked==true);
                tabs.SelectedIndex=0;
            };
            build(Storage.Unpack<Preferences>(Storage.Pack(host.Prefs)));
            var reset=Ui.Button("恢复全部默认值",()=>build(new Preferences()),"undo","outline");
            reset.HorizontalAlignment=HorizontalAlignment.Left; w.Fields.Children.Add(Ui.Space(reset,0,14));
            w.Accept=()=>{ foreach(var read in readers) read(); draft.Validate(); host.ApplyPreferences(draft); };
            w.ShowDialog();
        }
    }
}
