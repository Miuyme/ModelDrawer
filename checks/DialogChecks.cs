using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ModelDrawer;

internal static class DialogChecks
{
    static ContextMenu openMenu;
    static IEnumerable<T> Children<T>(DependencyObject parent) where T:DependencyObject
    {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++)
        {
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is T) yield return (T)child;
            foreach(var grandchild in Children<T>(child)) yield return grandchild;
        }
    }
    static T Field<T>(Panel panel,string label) where T:FrameworkElement
    {
        var text=panel.Children.OfType<TextBlock>().First(t=>t.Text==label);
        return (T)panel.Children[panel.Children.IndexOf(text)+1];
    }
    static void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
    static Button FindButton(EditorDialog w,string name)
    { return Children<Button>(w).First(b=>(b.Content as StackPanel)?.Children.OfType<TextBlock>().Any(t=>t.Text==name)==true); }
    static void Submit(EditorDialog w) { Click(Children<Button>(w).First(b=>b.IsDefault)); }
    static void Expect(bool ok,string reason) { if(!ok) throw new InvalidOperationException(reason); }
    static void Drive(string title,Action open,Action<EditorDialog> interact)
    {
        Exception failure=null;
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
            var w=Application.Current.Windows.OfType<EditorDialog>().LastOrDefault(x=>x.IsVisible && x.IsEnabled);
            try
            {
                Expect(w!=null && w.Title==title,"Expected dialog: "+title);
                interact(w);
                Expect(!w.IsVisible,"Dialog remained open: "+title+" "+w.Warning.Text);
            }
            catch(Exception ex) { failure=ex; if(w!=null && w.IsVisible) w.DialogResult=false; }
        }));
        open(); if(failure!=null) throw new InvalidOperationException(title,failure);
    }
    static void FromMenu(MainWindow host,Node node,string caption)
    {
        host.AddMenu(node);
        Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Loaded,new Action(()=>{}));
        var menu=openMenu;
        Expect(menu!=null && menu.IsOpen,"Node add menu did not open");
        var item=menu.Items.OfType<MenuItem>().First(m=>(string)m.Header==caption);
        menu.IsOpen=false; item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
    }
    static void Pick(Action open,string category,string id)
    {
        Drive("选择变量",open,w=>{
            var tree=Children<TreeView>(w).Single();
            var group=tree.Items.OfType<TreeViewItem>().Single(i=>(string)i.Tag==category);
            group.IsExpanded=true;
            group.Items.OfType<TreeViewItem>().First(i=>((VarRef)i.Tag).Id==id).IsSelected=true;
            Submit(w);
        });
    }
    public static void Run(string dir)
    {
        EventManager.RegisterClassHandler(typeof(EditorDialog),FrameworkElement.LoadedEvent,new RoutedEventHandler((s,e)=>{
            var w=(Window)s; w.Opacity=0; w.ShowInTaskbar=false;
        }));
        EventManager.RegisterClassHandler(typeof(ContextMenu),ContextMenu.OpenedEvent,new RoutedEventHandler((s,e)=>{
            openMenu=(ContextMenu)s; openMenu.Opacity=0;
        }));
        string settings=Path.Combine(dir,"dialog-prefs.json"),file=Path.Combine(dir,"编辑窗口.codegraph");
        var p=Rules.New("编辑窗口"); var stamp=Storage.Write(file,Storage.Pack(p));
        var host=new MainWindow(file,new Preferences(),settings) { ShowInTaskbar=false,Opacity=0,ShowActivated=false,WindowStartupLocation=WindowStartupLocation.Manual,Left=-16000,Top=-16000 };
        host.Show();
        foreach(string title in new[] { "打开绘图项目","创建绘图项目","保存绘图项目" })
        {
            string initial=title=="打开绘图项目"?null:"新项目.codegraph";
            Drive(title,()=>Ui.ProjectFile(host,title,file,initial),w=>{
                var disks=Field<ComboBox>(w.Fields,"磁盘");
                var address=Field<DockPanel>(w.Fields,"文件夹").Children.OfType<TextBox>().Single();
                string root=Path.GetPathRoot(file);
                Expect((string)disks.SelectedItem==root,"Current drive was not selected");
                foreach(string driveRoot in Directory.GetLogicalDrives()) Expect(disks.Items.Contains(driveRoot),"Missing disk");
                var other=disks.Items.Cast<string>().FirstOrDefault(driveRoot=>driveRoot!=root && Directory.Exists(driveRoot));
                if(other!=null)
                {
                    disks.SelectedItem=other;
                    Expect(address.Text==other,"Drive selection did not navigate to root");
                    address.Text=dir; Click(FindButton(w,"前往"));
                    Expect((string)disks.SelectedItem==root,"Drive did not follow folder navigation");
                }
                w.DialogResult=false;
            });
        }
        foreach(string label in new[] {"发送器","接收器"})
            Drive("添加节点",()=>host.AddNodeAt(label=="发送器"?new Point(0,0):new Point(460,60)),w=>{
                Field<TextBox>(w.Fields,"节点名称").Text=label; Submit(w);
            });
        var d=host.Active; var from=d.Nodes[0]; var to=d.Nodes[1];
        string id=null;
        Drive("新建变量",()=>id=Editors.Variable(host,host,d,null),w=>{
            var name=Field<TextBox>(w.Fields,"变量名称"); name.Text=from.Name;
            var category=Field<ComboBox>(w.Fields,"分类（可输入新分类名称）"); category.Text="消息类型";
            Submit(w);
            Expect(w.IsVisible && !d.Categories.Contains("消息类型") && host.Active==d,"Conflicting variable partially modified the diagram");
            Field<TextBox>(w.Fields,"文字说明").Text="队列消息";
            name.Text="Message"; w.Fields.Children.OfType<CheckBox>().First().IsChecked=true; Submit(w);
        });
        Expect(id=="主图_Message" && d.Variables.Single().Description=="队列消息" && d.Variables.Single().Global && d.Categories.Contains("消息类型"),"Variable editor did not store category/scope");
        Pick(()=>FromMenu(host,from,"添加变量…"),Rules.NodeCategory,to.VariableId);
        Drive("添加说明文字",()=>FromMenu(host,from,"添加说明文字…"),w=>{
            Field<TextBox>(w.Fields,"说明内容").Text="准备消息\n并写入队列。"; Submit(w);
        });
        Expect(from.Items[0].Value==to.VariableId && from.Items[1].Value.Contains("\n"),"Node menu did not add ordered content");
        foreach(var n in d.Nodes.ToArray())
        {
            Drive("创建接口",()=>FromMenu(host,n,"创建接口…"),w=>{
                Field<TextBox>(w.Fields,"接口名称").Text=n==from?"发布":"读取";
                if(n==from) Pick(()=>Click(FindButton(w,"选择输出变量…")),"消息类型",id);
                else Pick(()=>Click(FindButton(w,"添加参数")),"消息类型",id);
                Field<TextBox>(w.Fields,"说明文字").Text="有向消息接口";
                Field<ComboBox>(w.Fields,"依附边缘").SelectedIndex=n==from?0:1;
                w.Fields.Children.OfType<CheckBox>().First().IsChecked=true;
                Submit(w);
            });
        }
        var src=from.Ports.Single(); var dest=to.Ports.Single();
        Expect(src.ReturnId==id && dest.Inputs.SequenceEqual(new[]{id}) && src.Pinned,"Port editor did not store signature");
        var g=host.Surface; g.Fit(); var source=g.Scene.Ports[src.Key]; var target=g.Scene.Ports[dest.Key];
        Point end=g.Screen(target.Owner.Center); g.StartGesture(new Hit { Part=Part.Port,Node=from,Port=src },g.Screen(source.Free));
        g.MoveGesture(end); g.FinishGesture(end); var edge=d.Wires.Single();
        Drive("连线属性",()=>host.EditHit(new Hit { Part=Part.Wire,Wire=edge }),w=>{
            Field<ComboBox>(w.Fields,"路径规则").SelectedIndex=2; Submit(w);
        });
        Expect(edge.Route=="direct","Per-edge route was not applied");
        Drive("外观与交互设置",()=>Editors.Settings(host),w=>{
            var tabs=w.Fields.Children.OfType<TabControl>().Single();
            var panel=(StackPanel)((TabItem)tabs.Items[2]).Content; tabs.SelectedIndex=2;
            var options=panel.Children.OfType<DockPanel>().SelectMany(row=>row.Children.OfType<ComboBox>()).ToArray();
            options[0].SelectedIndex=1;
            panel.Children.OfType<CheckBox>().Single().IsChecked=true; Submit(w);
        });
        var stored=Preferences.Load(settings);
        Expect(stored.PinAll && stored.Route=="direct","Preferences were not persisted");
        Expect(host.Save(false),"Editor project save failed");
        var disk=Storage.Read(file,out stamp);
        Expect(disk.Diagrams[0].Variables.Single().Description=="队列消息","Variable description was not saved");
        Expect(disk.Diagrams[0].Wires.Single().Route=="direct" && disk.Diagrams[0].Nodes[0].Items.Count==2,"Editor content did not survive reopening");
        var saved=host.Snapshot();
        var area=g.Scene.Bounds; area.Inflate(20,20);
        g.StartGesture(new Hit(),g.Screen(area.TopLeft)); g.FinishGesture(g.Screen(area.BottomRight));
        Drive("确认操作",()=>host.DeleteHit(g.Selection),Submit);
        Expect(host.Active.Nodes.Count==0 && host.Active.Wires.Count==0,"Marquee deletion left nodes or wires");
        host.History(false); Expect(host.Snapshot()==saved && !host.Dirty,"Undo did not restore entire deleted group");
        host.UpdateLayout();
        var categoryAdd=Children<Button>(host).First(b=>Equals(b.ToolTip,"在「消息类型」中新建变量"));
        Drive("新建变量",()=>Click(categoryAdd),w=>{
            Expect(Field<ComboBox>(w.Fields,"分类（可输入新分类名称）").Text=="消息类型","Category button did not preselect its category");
            Field<TextBox>(w.Fields,"变量名称").Text="分类按钮测试"; Submit(w);
        });
        Expect(host.Active.Variables.Any(v=>v.Name=="分类按钮测试" && v.Category=="消息类型"),"Variable created in wrong category");
        host.History(false);
        host.Close();
    }
}
