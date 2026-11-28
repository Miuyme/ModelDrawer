using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ModelDrawer
{
    internal static class Entry
    {
        [STAThread]
        public static void Main(string[] args)
        {
            var app=new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
            Ui.LoadTheme(app);
            var window=new MainWindow(args.FirstOrDefault());
            app.Run(window);
        }
    }

    internal class MainWindow : Window
    {
        internal Project Document { get; private set; }
        internal Diagram Active => Document.Diagrams.First(d=>d.Key==Document.ActiveDiagram);
        internal Preferences Prefs { get; private set; }
        internal readonly GraphSurface Surface;
        readonly StackPanel diagrams=Ui.Stack(),variables=Ui.Stack();
        readonly TextBlock projectName=Ui.Text("",19,Ui.Ink,true),graphName=Ui.Text("",21,Ui.Ink,true),
            counts=Ui.Text("",12,Ui.Muted),diagramCount=Ui.Text("",12,Ui.Muted),varCount=Ui.Text("",12,Ui.Muted),
            status=Ui.Text("",12,Ui.Muted),zoom=Ui.Text("",12,Ui.Ink,true),saveState=Ui.Text("",12,Ui.Muted);
        Button undo,redo;
        readonly HashSet<string> expanded=new HashSet<string>();
        readonly string preferencesPath;
        readonly string recentPath;
        string path,diskStamp;
        bool example;
        long revision,savedRevision,nextRevision;
        class State { public string Json; public long Revision; }
        readonly List<State> past=new List<State>(),future=new List<State>();
        public bool Dirty => revision!=savedRevision;
        public MainWindow(string file=null,Preferences preferences=null,string preferencesPath=null)
        {
            this.preferencesPath=preferencesPath;
            if(preferencesPath==null)
                Preferences.ImportLegacySettings(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            recentPath=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(preferencesPath??Preferences.SettingsPath)),"recent-project.json");
            Ui.WindowStyle(this); Prefs=preferences??Preferences.Load(preferencesPath); Document=Rules.New("未命名项目");
            string openingError=null;
            bool restoring=string.IsNullOrWhiteSpace(file);
            if(restoring) file=RecentProject();
            if (!string.IsNullOrWhiteSpace(file))
            {
                try { Document=Storage.Read(file,out diskStamp); path=Path.GetFullPath(file); example=false; RememberProject(); }
                catch(Exception ex) { openingError=ex.Message; }
            }
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("ModelDrawer.App.ico"))
            {
                var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                Icon=decoder.Frames.OrderByDescending(f=>f.PixelWidth).First();
            }
            MinWidth=790; MinHeight=470; Width=Math.Max(MinWidth,Math.Min(1400,SystemParameters.WorkArea.Width-42));
            Height=Math.Max(MinHeight,Math.Min(880,SystemParameters.WorkArea.Height-56));
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            Surface=new GraphSurface(this);
            BuildShell(); Refresh(true);
            Hint("中键拖动画布，左键拖动空白处框选节点，滚轮缩放。");
            Loaded+=(s,e)=>{ if (example) Surface.Fit(); Surface.Focus(); if (openingError!=null) {
                if(restoring) Hint("无法恢复上次的项目，已打开空项目。"+openingError);
                else Ui.Error(this,"打开项目失败。\n"+openingError);
            } };
            PreviewKeyDown+=Keys; Closing+=BeforeClose;
            AllowDrop=true;
            DragOver+=(s,e)=>{ e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None; e.Handled=true; };
            Drop+=(s,e)=>{ var files=e.Data.GetData(DataFormats.FileDrop) as string[]; if(files!=null && files.Length==1) OpenFile(files[0]); };
        }
        string RecentProject()
        {
            try { return File.Exists(recentPath)?Storage.Unpack<string>(File.ReadAllText(recentPath)):null; }
            catch(Exception) { return null; }
        }
        void RememberProject()
        {
            if(string.IsNullOrEmpty(path)) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(recentPath));
                Storage.Write(recentPath,Storage.Pack(Path.GetFullPath(path)));
            }
            catch(IOException) { /* Opening a project also works with read-only settings. */ }
            catch(UnauthorizedAccessException) { }
        }
        void BuildShell()
        {
            var root=new DockPanel { LastChildFill=true };
            var top=new DockPanel { Margin=new Thickness(17,0,17,0) };
            var brand=Ui.Stack(true); brand.Width=191;
            brand.Children.Add(new Image { Source=Icon,Width=33,Height=33,VerticalAlignment=VerticalAlignment.Center });
            brand.Children.Add(Ui.Space(Ui.Text("ModelDrawer",22,Ui.Ink,true),9));
            Ui.Dock(top,brand,Dock.Left);
            var right=Ui.Stack(true); right.VerticalAlignment=VerticalAlignment.Center;
            right.Children.Add(saveState); right.Children.Add(Ui.Rule(true));
            right.Children.Add(Ui.Button("设置",()=>Editors.Settings(this),"settings","plain","外观与交互设置"));
            Ui.Dock(top,right,Dock.Right);
            var tools=Ui.Stack(true); tools.VerticalAlignment=VerticalAlignment.Center;
            Button file=null; file=Ui.Button("项目",()=>ProjectMenu(file),"folder","plain","项目文件");
            ((StackPanel)file.Content).Children.Add(Ui.Space(new Glyph("down",12,Ui.Muted),5));
            tools.Children.Add(file); tools.Children.Add(Ui.Space(Ui.Button("保存",()=>Save(false),"save","plain","保存项目 (Ctrl+S)"),4));
            tools.Children.Add(Ui.Rule(true)); undo=Ui.IconButton("undo","撤销 (Ctrl+Z)",()=>History(false));
            redo=Ui.IconButton("redo","重做 (Ctrl+Y)",()=>History(true)); tools.Children.Add(undo); tools.Children.Add(redo);
            top.Children.Add(tools);
            Ui.Dock(root,new Border { Height=58,Background=Ui.B(Ui.White),BorderBrush=Ui.B(Ui.Line),BorderThickness=new Thickness(0,0,0,1),Child=top },Dock.Top);

            var bottom=new DockPanel { Margin=new Thickness(16,0,11,0) };
            var nav=Ui.Stack(true); nav.VerticalAlignment=VerticalAlignment.Center;
            nav.Children.Add(Ui.IconButton("minus","缩小",()=>Surface.Zoom(1/1.15)));
            zoom.Width=47; zoom.TextAlignment=TextAlignment.Center; nav.Children.Add(zoom);
            nav.Children.Add(Ui.IconButton("plus","放大",()=>Surface.Zoom(1.15))); nav.Children.Add(Ui.Rule(true));
            nav.Children.Add(Ui.Button("适应画布",()=>Surface.Fit(),"fit","plain","显示整张图 (F)"));
            Ui.Dock(bottom,nav,Dock.Right);
            Ui.Dock(bottom,Ui.Space(new Glyph("mouse",15,Ui.Muted),0,0,8),Dock.Left);
            bottom.Children.Add(status);
            Ui.Dock(root,new Border { Height=39,Background=Ui.B(Ui.White),BorderBrush=Ui.B(Ui.Line),BorderThickness=new Thickness(0,1,0,0),Child=bottom },Dock.Bottom);

            var sidebar=new DockPanel();
            var sideHead=Ui.Stack(); sideHead.Margin=new Thickness(17,21,12,12);
            sideHead.Children.Add(Ui.Text("当前项目",11,Ui.Muted,true));
            var projectRow=new DockPanel { Margin=new Thickness(0,4,0,0) };
            Button more=null; more=Ui.IconButton("more","项目操作",()=>ProjectMenu(more)); Ui.Dock(projectRow,more,Dock.Right);
            projectRow.Children.Add(projectName); sideHead.Children.Add(projectRow); Ui.Dock(sidebar,sideHead,Dock.Top);
            var lists=Ui.Stack(); lists.Margin=new Thickness(11,1,11,10);
            lists.Children.Add(SideLabel("图像",diagramCount,"添加图像",AddDiagram)); lists.Children.Add(diagrams);
            lists.Children.Add(Ui.Space(Ui.Rule(),5,18,5,12));
            lists.Children.Add(SideLabel("本图变量",varCount,"创建变量或分类",null));
            lists.Children.Add(variables);
            sidebar.Children.Add(new ScrollViewer { Content=lists,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled });
            Ui.Dock(root,new Border { Width=208,Background=Ui.B(Ui.Panel),BorderBrush=Ui.B(Ui.Line),BorderThickness=new Thickness(0,0,1,0),Child=sidebar },Dock.Left);
            var work=new DockPanel();
            var header=new DockPanel { Margin=new Thickness(22,0,19,0) };
            var actions=Ui.Stack(true); actions.VerticalAlignment=VerticalAlignment.Center;
            actions.Children.Add(Ui.Button("添加节点",()=>AddNodeAt(null),"plus","primary","在视野中心创建节点 (N)"));
            Button moreGraph=null; moreGraph=Ui.IconButton("more","图像操作",()=>DiagramMenu(Active,moreGraph,false));
            actions.Children.Add(Ui.Space(moreGraph,7)); Ui.Dock(header,actions,Dock.Right);
            var title=Ui.Stack(); title.VerticalAlignment=VerticalAlignment.Center;
            title.Children.Add(graphName); title.Children.Add(Ui.Space(counts,0,3)); header.Children.Add(title);
            Ui.Dock(work,new Border { Height=76,Background=Ui.B(Ui.White),BorderBrush=Ui.B(Ui.Line),BorderThickness=new Thickness(0,0,0,1),Child=header },Dock.Top);
            work.Children.Add(Surface); root.Children.Add(work); Content=root;
        }
        FrameworkElement SideLabel(string title,TextBlock count,string tip,Action add)
        {
            var row=new DockPanel { Margin=new Thickness(5,4,1,3) };
            var btn=Ui.IconButton("plus",tip,add); if(add==null) btn.Click+=(sender,e)=>{
                var menu=new ContextMenu();
                Ui.Menu(menu,"创建变量",()=>Editors.Variable(this,this,Active,null));
                Ui.Menu(menu,"创建分类",()=>CategoryEditor(Active,null));
                Ui.OpenMenu(btn,menu);
            };
            btn.Width=26; btn.Height=26; btn.MinHeight=26; Ui.Dock(row,btn,Dock.Right);
            var labels=Ui.Stack(true); labels.Children.Add(Ui.Text(title,12,Ui.Muted,true)); labels.Children.Add(Ui.Space(count,7));
            row.Children.Add(labels); return row;
        }
        internal string Snapshot()=>Storage.Pack(Document);
        internal void Change(string message,Action edit,bool clear=false)
        {
            Surface.CancelGesture();
            string before=Snapshot();
            try { edit(); Rules.Validate(Document); }
            catch
            {
                if (Snapshot()!=before) { Document=Storage.Parse(before); Refresh(true); }
                throw;
            }
            Commit(before,message,clear);
        }
        internal void Commit(string before,string message,bool clear=false)
        {
            if (before!=null && before!=Snapshot())
            {
                past.Add(new State { Json=before,Revision=revision });
                if (past.Count>60) past.RemoveAt(0);
                future.Clear(); revision=++nextRevision;
            }
            Refresh(clear); Hint(message);
        }
        internal void History(bool forward)
        {
            Surface.CancelGesture();
            var from=forward?future:past; var to=forward?past:future;
            if (from.Count==0) return;
            var state=from[from.Count-1]; from.RemoveAt(from.Count-1);
            to.Add(new State { Json=Snapshot(),Revision=revision });
            Document=Storage.Parse(state.Json); revision=state.Revision;
            Refresh(true); Hint(forward?"已重做。":"已撤销。");
        }
        void Refresh(bool clear)
        {
            projectName.Text=Document.Name; projectName.ToolTip=Document.Name;
            var d=Active; graphName.Text=d.Name; graphName.ToolTip=d.Name;
            counts.Text=d.Nodes.Count+" 个节点   ·   "+d.Nodes.Sum(n=>n.Ports.Count)+" 个接口   ·   "+d.Wires.Count+" 条连线";
            diagramCount.Text=Document.Diagrams.Count.ToString(); varCount.Text=d.Variables.Count.ToString();
            diagrams.Children.Clear(); variables.Children.Clear();
            foreach (var graph in Document.Diagrams)
            {
                var b=Ui.Button(graph.Name,()=>Switch(graph),"diagram",graph==d?"selected":"plain",graph.Name+"（右键管理）");
                b.HorizontalContentAlignment=HorizontalAlignment.Left; b.Padding=new Thickness(10,7,5,7);
                b.Height=36; b.Margin=new Thickness(0,1,0,1);
                var label=((StackPanel)b.Content).Children.OfType<TextBlock>().First(); label.MaxWidth=137;
                b.PreviewMouseRightButtonUp+=(s,e)=>{ DiagramMenu(graph,b,true); e.Handled=true; };
                diagrams.Children.Add(b);
            }
            foreach (var category in d.Categories.OrderBy(c=>c==Rules.Default?0:1))
            {
                var panel=variables;
                if(category!=Rules.Default)
                {
                    string key=d.Key+"|"+category;
                    panel=Ui.Stack();
                    var header=new DockPanel();
                    var fold=new Expander { Header=header,Content=panel,IsExpanded=expanded.Contains(key),
                        Template=(ControlTemplate)FindResource("CategoryExpander"),
                        Background=Ui.B(Ui.Pale),Padding=new Thickness(6,3,4,3),Margin=new Thickness(0,3,0,1) };
                    var add=Ui.IconButton("plus","在「"+category+"」中新建变量",()=>Editors.Variable(this,this,d,null,category));
                    add.Width=26; add.Height=26; add.MinHeight=26;
                    Ui.Dock(header,add,Dock.Right);
                    var toggle=Ui.Button(null,()=>fold.IsExpanded=!fold.IsExpanded);
                    toggle.MinHeight=26; toggle.Padding=new Thickness(5,2,2,2);
                    toggle.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    var label=new DockPanel();
                    Ui.Dock(label,Ui.Space(new Glyph("down",12,Ui.Muted),0,0,6),Dock.Left);
                    label.Children.Add(Ui.Text(category,13,Ui.Ink,true)); toggle.Content=label;
                    System.Windows.Automation.AutomationProperties.SetName(toggle,category);
                    header.Children.Add(toggle);
                    fold.Expanded+=(sender,e)=>expanded.Add(key);
                    fold.Collapsed+=(sender,e)=>expanded.Remove(key);
                    var menu=new ContextMenu();
                    Ui.Menu(menu,"创建新变量",()=>Editors.Variable(this,this,d,null,category));
                    Ui.Menu(menu,"修改分类名称",()=>CategoryEditor(d,category));
                    Ui.Menu(menu,"删除分类",()=>{
                        if(Ui.Confirm(this,"删除分类「"+category+"」并将其中的变量移到 Default？"))
                            Change("已删除分类。",()=>{
                                foreach(var item in d.Variables.Where(x=>x.Category==category)) item.Category=Rules.Default;
                                d.Categories.Remove(category);
                            });
                    });
                    fold.ContextMenu=menu; variables.Children.Add(fold);
                }
                foreach(var v in d.Variables.Where(x=>x.Category==category))
                {
                    var b=Ui.Button(v.Name,()=>Editors.Variable(this,this,d,v),null,"plain",v.Id+(v.Global?" · 全局变量":""));
                    var menu=new ContextMenu();
                    Ui.Menu(menu,"编辑变量",()=>Editors.Variable(this,this,d,v));
                    Ui.Menu(menu,"删除变量",()=>{
                        if(Ui.Confirm(this,"删除「"+v.Name+"」及其引用？"))
                            Change("已删除变量。",()=>{ d.Variables.Remove(v); Rules.Prune(Document); },true);
                    });
                    b.ContextMenu=menu; b.Background=Ui.B("#CBD8D1");
                    b.Tag="VariablePill"; b.HorizontalAlignment=HorizontalAlignment.Left;
                    b.Margin=new Thickness(0,1,0,1); b.AllowDrop=true;
                    const string variableFormat="CodeCanvas.SidebarVariableId";
                    Point start=new Point();
                    b.PreviewMouseLeftButtonDown+=(sender,e)=>start=e.GetPosition(b);
                    b.PreviewMouseMove+=(sender,e)=>{
                        if(b.IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed &&
                            (e.GetPosition(b)-start).Length>=SystemParameters.MinimumVerticalDragDistance)
                        { b.ReleaseMouseCapture(); DragDrop.DoDragDrop(b,new DataObject(variableFormat,v.Id),DragDropEffects.Move); }
                    };
                    DragEventHandler dragOver=(sender,e)=>{
                        if(!e.Data.GetDataPresent(variableFormat)) return;
                        string id=e.Data.GetData(variableFormat) as string;
                        var dragged=d.Variables.FirstOrDefault(x=>x.Id==id);
                        e.Effects=dragged!=null && dragged.Category==category?DragDropEffects.Move:DragDropEffects.None;
                        e.Handled=true;
                    };
                    b.DragOver+=dragOver; b.DragEnter+=dragOver;
                    b.Drop+=(sender,e)=>{
                        string id=e.Data.GetData(variableFormat) as string;
                        var dragged=d.Variables.FirstOrDefault(x=>x.Id==id);
                        if(dragged==null || dragged==v || dragged.Category!=category) return;
                        e.Handled=true; bool after=e.GetPosition(b).Y>=b.ActualHeight/2;
                        Change("已调整变量顺序。",()=>{
                            d.Variables.Remove(dragged); d.Variables.Insert(d.Variables.IndexOf(v)+(after?1:0),dragged);
                        });
                    };
                    b.MinHeight=26; b.Height=29; b.HorizontalContentAlignment=HorizontalAlignment.Left; b.Padding=new Thickness(10,2,10,2);
                    var row=(StackPanel)b.Content; var t=row.Children.OfType<TextBlock>().First(); t.FontFamily=Ui.Code; t.MaxWidth=v.Global?118:140;
                    if(v.Global) row.Children.Add(Ui.Space(new Glyph("global",12,Ui.Green),7));
                    panel.Children.Add(b);
                    if(!string.IsNullOrWhiteSpace(v.Description))
                    {
                        var summary=Ui.Text(v.Description.Split(new[]{'\r','\n'},2)[0],11,Ui.Muted);
                        summary.MaxWidth=150; summary.HorizontalAlignment=HorizontalAlignment.Left; panel.Children.Add(Ui.Space(summary,10,0,0,3));
                        summary.ToolTip=v.Description; b.ToolTip=b.ToolTip+"\n"+v.Description;
                    }
                }
            }
            if (d.Variables.Count==0) variables.Children.Add(Ui.Space(Ui.Text("暂无变量",12,Ui.Muted),9,5));
            undo.IsEnabled=past.Count>0; redo.IsEnabled=future.Count>0;
            Surface.Rebuild(clear); ViewChanged(); UpdateFileState();
        }
        void UpdateFileState()
        {
            saveState.Text=Dirty?"有未保存的更改":path!=null?"已保存到硬盘":example?"示例项目":"尚未保存";
            saveState.ToolTip=path??"保存后可在硬盘中重新打开";
            Title=(Dirty?"* ":"")+Document.Name+" · ModelDrawer";
        }
        internal void ViewChanged() { zoom.Text=Math.Round(Active.Zoom*100)+"%"; }
        internal void Hint(string text) { status.Text=text; status.ToolTip=text; }
        internal void SelectionHint(Hit hit)
        {
            if (hit.Wire!=null) Hint("已选中连线。双击编辑路径或颜色，Delete 删除。");
            else if (hit.Port!=null) Hint("拖动接口名称调整位置，从空圆点拖出连线。");
            else if (hit.Item!=null) Hint("已选中节点内容。双击编辑，右键调整顺序。");
            else if (hit.Node!=null) Hint("拖动节点移动，双击编辑，右上角 ＋ 添加内容或接口。");
            else Hint("中键拖动画布，左键拖动空白处框选节点，滚轮缩放。");
        }
        internal void Switch(Diagram d)
        {
            Surface.CancelGesture(); Document.ActiveDiagram=d.Key; Refresh(true); Surface.Focus();
            Hint("已切换到「"+d.Name+"」。");
        }
        void CategoryEditor(Diagram d,string old)
        {
            NameEditor(old==null?"创建分类":"修改分类名称","分类名称",old??"",name=>{
                if(name==old) return;
                Change("已更新分类。",()=>{
                    Rules.AddCategory(d,name);
                    if(old==null) return;
                    foreach(var v in d.Variables.Where(x=>x.Category==old)) v.Category=name;
                    d.Categories.Remove(old);
                });
            });
        }
        internal void ApplyPreferences(Preferences value)
        {
            value.Save(preferencesPath); Prefs=value; Refresh(false); Hint("已保存外观与交互设置。");
        }
        internal void NameEditor(string title,string label,string current,Action<string> action)
        {
            var w=new EditorDialog(this,title,410);
            var input=new TextBox { Text=current }; Ui.Field(w.Fields,label,input);
            w.Accept=()=>action(Rules.Name(input.Text)); w.Loaded+=(s,e)=>{ input.Focus(); input.SelectAll(); }; w.ShowDialog();
        }
        void AddDiagram()
        {
            NameEditor("新建图像","图像名称",Rules.FreeName(Document.Diagrams.Select(d=>d.Name),"图像"),
                name=>Change("已创建图像。",()=>Rules.AddDiagram(Document,name),true));
        }
        internal void AddNodeAt(Point? location)
        {
            var d=Active;
            var world=location??new Point(d.CenterX-106,d.CenterY-48);
            if (location==null)
                while(d.Nodes.Any(n=>Math.Abs(n.X-world.X)<27 && Math.Abs(n.Y-world.Y)<27)) world.Offset(32,32);
            string name=Rules.FreeName(Rules.Available(Document,d).Select(v=>v.Name),"节点");
            NameEditor("添加节点","节点名称",name,value=>{
                Node node=null; Change("已创建节点。通过右上角 ＋ 添加变量、说明或接口。",()=>node=Rules.AddNode(Document,d,value,world.X,world.Y));
                Surface.Select(new Hit { Part=Part.Node,Node=node });
            });
        }
        void DiagramMenu(Diagram graph,FrameworkElement anchor,bool atMouse)
        {
            var m=new ContextMenu();
            Ui.Menu(m,"重命名图像…",()=>NameEditor("重命名图像","图像名称",graph.Name,
                name=>Change("已更新图名及项目中的变量引用。",()=>Rules.RenameDiagram(Document,graph,name))));
            Ui.Menu(m,"添加图像…",AddDiagram);
            Ui.Menu(m,"删除图像…",()=>{
                if(!Ui.Confirm(this,"删除图像「"+graph.Name+"」及其内容？其他图像中的相关引用也会移除。")) return;
                Change("已删除图像。",()=>{
                    Document.Diagrams.Remove(graph);
                    if(Document.ActiveDiagram==graph.Key) Document.ActiveDiagram=Document.Diagrams[0].Key;
                    Rules.Prune(Document);
                },true);
            },Document.Diagrams.Count>1);
            Ui.OpenMenu(anchor,m,atMouse);
        }
        void ProjectMenu(FrameworkElement anchor)
        {
            var m=new ContextMenu();
            Ui.Menu(m,"新建项目…",NewFile,true,"Ctrl+N");
            Ui.Menu(m,"打开项目…",OpenDialog,true,"Ctrl+O");
            string recent=RecentProject();
            if(!string.IsNullOrEmpty(recent)) Ui.Menu(m,"打开上次的项目",()=>OpenFile(recent));
            Ui.Menu(m,"保存",()=>Save(false),true,"Ctrl+S");
            Ui.Menu(m,"另存为…",()=>Save(true),true,"Ctrl+Shift+S");
            m.Items.Add(new Separator());
            Ui.Menu(m,"重命名项目…",()=>NameEditor("重命名项目","项目名称",Document.Name,
                value=>Change("已重命名项目。",()=>Document.Name=value)));
            Ui.Menu(m,"打开内置示例",()=>{ if(CanLeave()) LoadProject(Example.Create(),null,null,true); });
            Ui.OpenMenu(anchor,m);
        }
        static string FileName(string raw) => string.Concat(raw.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c)).TrimEnd(' ','.');
        internal bool Save(bool saveAs)
        {
            Surface.CancelGesture();
            string target=path;
            bool remember=saveAs || path==null;
            if(saveAs || target==null)
            {
                target=Ui.ProjectFile(this,"保存绘图项目",path,path==null?FileName(Document.Name)+".codegraph":Path.GetFileName(path));
                if(target==null) return false;
            }
            try
            {
                Rules.Validate(Document);
                string expected=string.Equals(target,path,StringComparison.OrdinalIgnoreCase)?diskStamp:null;
                diskStamp=Storage.Write(target,Snapshot(),expected); path=target; example=false;
                if(remember) RememberProject();
                savedRevision=revision; UpdateFileState(); Hint("已保存到 "+path); return true;
            }
            catch(Exception ex) { Ui.Error(this,ex.Message); return false; }
        }
        void NewFile()
        {
            if(!CanLeave()) return;
            string file=Ui.ProjectFile(this,"创建绘图项目",path,"新项目.codegraph");
            if(file==null) return;
            try
            {
                var p=Rules.New(Path.GetFileNameWithoutExtension(file));
                var stamp=Storage.Write(file,Storage.Pack(p)); LoadProject(p,file,stamp,false);
            }
            catch(Exception ex) { Ui.Error(this,ex.Message); }
        }
        void OpenDialog()
        {
            string file=Ui.ProjectFile(this,"打开绘图项目",path,null);
            if(file!=null) OpenFile(file);
        }
        void OpenFile(string file)
        {
            if(!CanLeave()) return;
            try { string stamp; var doc=Storage.Read(file,out stamp); LoadProject(doc,Path.GetFullPath(file),stamp,false); }
            catch(Exception ex) { Ui.Error(this,"无法打开项目。\n"+ex.Message); }
        }
        internal void LoadProject(Project p,string file,string stamp,bool demo)
        {
            Surface.CancelGesture(); Document=p; path=file; diskStamp=stamp; example=demo; RememberProject();
            past.Clear(); future.Clear(); revision=savedRevision=++nextRevision;
            Refresh(true); if(demo) Surface.Fit(); Hint(file==null?"已打开示例项目。":"已打开 "+file);
        }
        bool CanLeave()
        {
            Surface.CancelGesture();
            if(!Dirty) return true;
            var answer=Ui.SavePrompt(this,"保存对「"+Document.Name+"」的更改？");
            return answer==MessageBoxResult.No || (answer==MessageBoxResult.Yes && Save(false));
        }
        void BeforeClose(object sender,CancelEventArgs e) { if(!CanLeave()) e.Cancel=true; }
        internal void AddMenu(Node node)
        {
            var m=new ContextMenu();
            Ui.Menu(m,"添加变量…",()=>{
                var id=Editors.Pick(this,this,Active,null,nodeName:node.Name);
                if(id!=null) Change("已添加变量引用。",()=>node.Items.Add(new NodeItem { Kind="variable",Value=id }));
            });
            Ui.Menu(m,"添加说明文字…",()=>{
                var note=Ui.Ask(this,"添加说明文字","说明内容","",true);
                if(note!=null) Change("已添加说明文字。",()=>node.Items.Add(new NodeItem { Kind="note",Value=note }));
            });
            m.Items.Add(new Separator()); Ui.Menu(m,"创建接口…",()=>Editors.Port(this,node,null)); Ui.OpenMenu(Surface,m,true);
        }
        internal void EditHit(Hit hit)
        {
            if(hit.Wire!=null) { Editors.Wire(this,hit.Wire); return; }
            if(hit.Port!=null) { Editors.Port(this,hit.Node,hit.Port); return; }
            if(hit.Item!=null)
            {
                bool variable=hit.Item.Kind=="variable";
                string v=variable?Editors.Pick(this,this,Active,hit.Item.Value,nodeName:hit.Node.Name):Ui.Ask(this,"编辑说明文字","说明内容",hit.Item.Value,true);
                if(v!=null) Change("已更新节点内容。",()=>hit.Item.Value=v);
                return;
            }
            if(hit.Node!=null) Editors.Node(this,hit.Node);
        }
        internal void PartMenu(Hit hit,Point world)
        {
            var m=new ContextMenu();
            if(hit.Part==Part.Canvas)
            {
                Ui.Menu(m,"在此处创建节点…",()=>AddNodeAt(world));
                Ui.Menu(m,"适应画布",()=>Surface.Fit(),true,"F");
            }
            else
            {
                Ui.Menu(m,hit.Wire!=null?"连线属性…":hit.Port!=null?"接口属性…":hit.Item!=null?"编辑内容…":"节点属性…",()=>EditHit(hit));
                if(hit.Port!=null && hit.Wire==null) Ui.Menu(m,hit.Port.Pinned?"取消固定详情":"固定显示详情",
                    ()=>Change("已更新接口详情显示方式。",()=>hit.Port.Pinned=!hit.Port.Pinned));
                if(hit.Part==Part.Node || hit.Part==Part.Add) Ui.Menu(m,"添加节点内容…",()=>AddMenu(hit.Node));
                if(hit.Part==Part.Item)
                {
                    int i=hit.Node.Items.IndexOf(hit.Item);
                    Action<int> move=by=>Change("已调整内容顺序。",()=>{ hit.Node.Items.RemoveAt(i); hit.Node.Items.Insert(i+by,hit.Item); });
                    Ui.Menu(m,"上移一项",()=>move(-1),i>0); Ui.Menu(m,"下移一项",()=>move(1),i<hit.Node.Items.Count-1);
                }
                m.Items.Add(new Separator()); Ui.Menu(m,"删除…",()=>DeleteHit(hit),true,"Delete");
            }
            Ui.OpenMenu(Surface,m,true);
        }
        internal void DeleteHit(Hit hit)
        {
            var group=Surface.SelectedNodes.ToList();
            if(group.Count>0)
            {
                if(!Ui.Confirm(this,"删除选中的 "+group.Count+" 个节点及其连线和变量引用？")) return;
                Change("已删除选中节点，可使用 Ctrl+Z 撤销。",()=>{
                    Active.Nodes.RemoveAll(group.Contains);
                    Rules.Prune(Document);
                },true);
                return;
            }
            if(hit.Part==Part.Canvas) return;
            string name=hit.Wire!=null?"这条连线":hit.Port!=null?"接口「"+hit.Port.Name+"」及其连线":hit.Item!=null?"这项节点内容":"节点「"+hit.Node.Name+"」及其连线和变量引用";
            if(!Ui.Confirm(this,"删除"+name+"？")) return;
            Change("已删除，可使用 Ctrl+Z 撤销。",()=>{
                if(hit.Wire!=null) Active.Wires.Remove(hit.Wire);
                else if(hit.Port!=null) hit.Node.Ports.Remove(hit.Port);
                else if(hit.Item!=null) hit.Node.Items.Remove(hit.Item);
                else Active.Nodes.Remove(hit.Node);
                Rules.Prune(Document);
            },true);
        }
        void Keys(object sender,KeyEventArgs e)
        {
            bool ctrl=Keyboard.Modifiers.HasFlag(ModifierKeys.Control),shift=Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if(ctrl)
            {
                switch(e.Key)
                {
                    case Key.S: Save(shift); break; case Key.O: OpenDialog(); break; case Key.N: NewFile(); break;
                    case Key.Z: History(shift); break; case Key.Y: History(true); break; default: return;
                }
            }
            else
            {
                switch(e.Key)
                {
                    case Key.Escape: if(!Surface.CancelGesture()) Surface.Select(null); break;
                    case Key.Delete: DeleteHit(Surface.Selection); break;
                    case Key.Enter: if(!Surface.IsKeyboardFocused) return; EditHit(Surface.Selection); break;
                    case Key.N: AddNodeAt(null); break; case Key.F: Surface.Fit(); break;
                    default:return;
                }
            }
            e.Handled=true;
        }
    }
}
