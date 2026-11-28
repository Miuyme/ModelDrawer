using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace ModelDrawer
{
    internal static class Ui
    {
        public const string Ink = "#253A31", Muted = "#61736A", Green = "#216B54", Pale = "#E8F2EC",
            Line = "#DDE5DF", Panel = "#F7F9F7", White = "#FFFFFF";
        public static readonly FontFamily Font = new FontFamily("Inter, Microsoft YaHei UI, Segoe UI");
        public static readonly FontFamily Code = new FontFamily("IBM Plex Mono, Consolas, Microsoft YaHei UI");
        static readonly Dictionary<string,SolidColorBrush> brushes = new Dictionary<string,SolidColorBrush>();
        public static SolidColorBrush B(string hex)
        {
            if (string.IsNullOrEmpty(hex)) hex = Ink;
            SolidColorBrush b;
            if (!brushes.TryGetValue(hex,out b))
            {
                b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze();
                brushes[hex] = b;
            }
            return b;
        }
        public static Pen Pen(string hex,double width)
        {
            var p = new Pen(B(hex),width) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            p.Freeze();
            return p;
        }
        public static void LoadTheme(Application app)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ModelDrawer.Theme.xaml"))
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
        }
        public static void WindowStyle(Window w)
        {
            w.Background = B(White); w.Foreground = B(Ink); w.FontFamily = Font; w.FontSize = 13;
            w.UseLayoutRounding = true; w.SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(w,TextFormattingMode.Display);
        }
        public static TextBlock Text(string value,double size=13,string color=Ink,bool bold=false)
        {
            return new TextBlock { Text = value, FontFamily = Font, FontSize = size, Foreground = B(color),
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis };
        }
        public static StackPanel Stack(bool horizontal=false) => new StackPanel { Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical };
        public static T Space<T>(T element,double left=0,double top=0,double right=0,double bottom=0) where T:FrameworkElement
        { element.Margin = new Thickness(left,top,right,bottom); return element; }
        public static Button Button(string label, Action action, string icon=null, string mode="plain", string tip=null)
        {
            string fg = mode == "primary" ? White : mode == "danger" ? "#A33E36" : Ink;
            var b = new Button { ToolTip = tip, MinHeight = 32, Foreground = B(fg) };
            if (mode == "primary") { b.Background = B(Green); b.BorderBrush = B(Green); }
            if (mode == "outline") { b.Background = B(White); b.BorderBrush = B("#CCD7CF"); }
            if (mode == "selected") { b.Background = B(Pale); fg = Green; }
            var row = Stack(true);
            if (icon != null) row.Children.Add(new Glyph(icon,16,fg));
            if (!string.IsNullOrEmpty(label)) row.Children.Add(Space(Text(label,13,fg,mode=="primary"),icon == null ? 0 : 7));
            b.Content = row;
            if (action != null) b.Click += (s,e) => action();
            return b;
        }
        public static Button IconButton(string icon,string tip,Action act)
        {
            var b = Button(null,act,icon,"plain",tip);
            b.Width = 32; b.Height = 32; b.Padding = new Thickness(4);
            System.Windows.Automation.AutomationProperties.SetName(b,tip);
            return b;
        }
        public static Border Rule(bool vertical=false)
        {
            var b = new Border { Background = B(Line) };
            if (vertical) { b.Width=1; b.Height=20; b.Margin=new Thickness(8,0,8,0); }
            else b.Height=1;
            return b;
        }
        public static void Dock(DockPanel panel, UIElement element, Dock side)
        { DockPanel.SetDock(element,side); panel.Children.Add(element); }
        public static void Field(Panel panel,string label,FrameworkElement control)
        {
            panel.Children.Add(Space(Text(label,12,Muted,true),0,11,0,5)); panel.Children.Add(control);
        }
        public static MenuItem Menu(ContextMenu menu,string label,Action act,bool enabled=true,string shortcut=null)
        {
            var mi = new MenuItem { Header=label, IsEnabled=enabled, InputGestureText=shortcut ?? "" };
            mi.Click += (s,e) => act();
            menu.Items.Add(mi); return mi;
        }
        public static void OpenMenu(FrameworkElement target,ContextMenu menu,bool atMouse=false)
        {
            menu.PlacementTarget = target; menu.Placement = atMouse ? PlacementMode.MousePoint : PlacementMode.Bottom; menu.IsOpen = true;
        }
        public static bool Confirm(Window owner,string body)
        {
            var dialog=new EditorDialog(owner,"确认操作",420);
            dialog.Fields.Children.Add(Message(body));
            return dialog.ShowDialog()==true;
        }
        static TextBlock Message(string body)
        {
            var text=Text(body); text.TextWrapping=TextWrapping.Wrap;
            text.Margin=new Thickness(0,12,0,0); return text;
        }
        public static void Error(Window owner,string body)
        {
            var dialog=new EditorDialog(owner,"提示",420);
            dialog.Fields.Children.Add(Message(body)); dialog.ShowDialog();
        }
        public static MessageBoxResult SavePrompt(Window owner,string body)
        {
            var dialog=new EditorDialog(owner,"保存更改",440,"保存");
            var answer=MessageBoxResult.Cancel;
            dialog.Fields.Children.Add(Message(body));
            dialog.Actions.Children.Insert(0,Button("放弃更改",()=>{ answer=MessageBoxResult.No; dialog.DialogResult=false; }));
            return dialog.ShowDialog()==true?MessageBoxResult.Yes:answer;
        }

        public static string Ask(Window owner,string title,string label,string value,bool multiline=false)
        {
            var dialog = new EditorDialog(owner,title,multiline ? 490 : 405);
            var input = new TextBox { Text = value ?? "", AcceptsReturn = multiline,
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden };
            if (multiline) { input.Height = 126; input.VerticalContentAlignment = VerticalAlignment.Top; }
            Field(dialog.Fields,label,input);
            dialog.Accept = () => Rules.Require(!string.IsNullOrWhiteSpace(input.Text),"请填写" + label + "。");
            dialog.Loaded += (s,e) => { input.Focus(); input.SelectAll(); };
            return dialog.ShowDialog() == true ? input.Text.Trim() : null;
        }
        public static string ProjectFile(Window owner,string title,string current,string initialName)
        {
            bool save=initialName!=null;
            var dialog=new EditorDialog(owner,title,590,save?"保存":"打开");
            string folder=current==null?Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments):Path.GetDirectoryName(current);
            if(!Directory.Exists(folder)) folder=Environment.CurrentDirectory;
            string result=null;
            var drives=new ComboBox();
            foreach(var root in Directory.GetLogicalDrives()) drives.Items.Add(root);
            bool syncingDrive=false;
            Action syncDrive=()=>{
                var root=Path.GetPathRoot(folder);
                syncingDrive=true;
                try
                {
                    var match=drives.Items.Cast<string>().FirstOrDefault(item=>string.Equals(item,root,StringComparison.OrdinalIgnoreCase));
                    if(match==null) drives.Items.Add(root);
                    drives.SelectedItem=match??root;
                }
                finally { syncingDrive=false; }
            };
            Field(dialog.Fields,"磁盘",drives);
            var address=new TextBox();
            var list=new ListBox { Height=230,BorderBrush=B(Line) };
            var name=new TextBox { Text=initialName??"" };
            var all=new CheckBox { Content="显示所有文件" };
            Action<string> browse=location=>{
                try {
                    var dir=new DirectoryInfo(Path.GetFullPath(location));
                    var entries=dir.GetDirectories().Cast<FileSystemInfo>().OrderBy(x=>x.Name)
                        .Concat(dir.GetFiles(all.IsChecked==true?"*":"*.codegraph").OrderBy(x=>x.Name)).ToList();
                    folder=dir.FullName; address.Text=folder; list.Items.Clear();
                    foreach(var entry in entries)
                        list.Items.Add(new ListBoxItem { Content=entry is DirectoryInfo?"▸  "+entry.Name:entry.Name,Tag=entry });
                    dialog.Warning.Visibility=Visibility.Collapsed;
                } catch(Exception ex) { dialog.Warning.Text=ex.Message; dialog.Warning.Visibility=Visibility.Visible; }
                syncDrive();
            };
            drives.SelectionChanged+=(sender,e)=>{
                if(!syncingDrive && drives.SelectedItem is string) browse((string)drives.SelectedItem);
            };
            var nav=new DockPanel();
            Dock(nav,Space(Button("前往",()=>browse(address.Text)),5),System.Windows.Controls.Dock.Right);
            Dock(nav,Space(Button("上一级",()=>browse(Directory.GetParent(folder)?.FullName??folder)),0,0,5),System.Windows.Controls.Dock.Left);
            if(save) Dock(nav,Space(Button("新建文件夹",()=>{
                var editor=new EditorDialog(dialog,"新建文件夹",390);
                var input=new TextBox(); Field(editor.Fields,"文件夹名称",input);
                editor.Accept=()=>{
                    string leaf=input.Text.Trim();
                    Rules.Require(leaf.Length>0 && leaf!="." && leaf!=".." && leaf.IndexOfAny(Path.GetInvalidFileNameChars())<0,"请输入有效的文件夹名称。");
                    var location=Path.Combine(folder,leaf);
                    Rules.Require(!Directory.Exists(location),"文件夹已存在。");
                    Directory.CreateDirectory(location); browse(location);
                };
                editor.ShowDialog();
            }),5),System.Windows.Controls.Dock.Right);
            nav.Children.Add(address); Field(dialog.Fields,"文件夹",nav);
            address.KeyDown+=(sender,e)=>{ if(e.Key==Key.Enter) { e.Handled=true; browse(address.Text); } };
            dialog.Fields.Children.Add(Space(list,0,8)); dialog.Fields.Children.Add(all);
            all.Checked+=(sender,e)=>browse(folder); all.Unchecked+=(sender,e)=>browse(folder);
            Field(dialog.Fields,"文件名",name);
            list.SelectionChanged+=(sender,e)=>{
                var file=(list.SelectedItem as ListBoxItem)?.Tag as FileInfo;
                if(file!=null) name.Text=file.Name;
            };
            list.MouseDoubleClick+=(sender,e)=>{
                var dir=(list.SelectedItem as ListBoxItem)?.Tag as DirectoryInfo;
                if(dir!=null) browse(dir.FullName);
                else if(!save && (list.SelectedItem as ListBoxItem)?.Tag is FileInfo)
                { result=Path.Combine(folder,name.Text); dialog.DialogResult=true; }
            };
            dialog.Accept=()=>{
                Rules.Require(!string.IsNullOrWhiteSpace(name.Text),"请输入文件名。");
                var file=Path.GetFullPath(Path.Combine(folder,name.Text.Trim()));
                if(save && !Path.HasExtension(file)) file+=".codegraph";
                Rules.Require(Directory.Exists(Path.GetDirectoryName(file)) && !Directory.Exists(file),"请选择有效的文件路径。");
                Rules.Require(save || File.Exists(file),"文件不存在。");
                if(save && File.Exists(file)) Rules.Require(Confirm(dialog,"覆盖「"+Path.GetFileName(file)+"」？"),"请选择其他文件名。");
                result=file;
            };
            browse(folder); return dialog.ShowDialog()==true?result:null;
        }

        public static ComboBox Combo(IEnumerable<string> choices,string selected)
        {
            var box = new ComboBox { ItemsSource = choices,SelectedItem = selected };
            if (box.SelectedIndex < 0) box.SelectedIndex=0;
            return box;
        }
    }

    internal class EditorDialog : Window
    {
        public readonly StackPanel Fields = Ui.Stack();
        public readonly TextBlock Warning = Ui.Text("",12,"#A33E36");
        public readonly StackPanel Actions=Ui.Stack(true);
        public Action Accept;
        public EditorDialog(Window owner,string title,double width=470,string acceptLabel="确定")
        {
            Owner=owner; Title=title; Width=width; SizeToContent=SizeToContent.Height;
            MaxHeight=Math.Min(800,Math.Max(400,SystemParameters.WorkArea.Height-50));
            WindowStartupLocation=WindowStartupLocation.CenterOwner; ShowInTaskbar=false; ResizeMode=ResizeMode.CanResizeWithGrip;
            MinWidth=Math.Min(width,390); Ui.WindowStyle(this);
            var shell=new DockPanel { Background=Ui.B(Ui.White) };
            var head=new Border { Padding=new Thickness(23,18,23,14),BorderThickness=new Thickness(0,0,0,1),BorderBrush=Ui.B(Ui.Line),Child=Ui.Text(title,21,Ui.Ink,true) };
            Ui.Dock(shell,head,Dock.Top);
            var foot=Actions; foot.HorizontalAlignment=HorizontalAlignment.Right;
            var cancel=Ui.Button("取消",()=>{ DialogResult=false; },"close"); cancel.IsCancel=true;
            var ok=Ui.Button(acceptLabel,()=>{
                try { Accept?.Invoke(); DialogResult=true; }
                catch (Exception ex) { Warning.Text=ex.Message; Warning.Visibility=Visibility.Visible; }
            },null,"primary");
            ok.MinWidth=76; ok.IsDefault=true; foot.Children.Add(cancel); foot.Children.Add(Ui.Space(ok,8));
            Ui.Dock(shell,new Border { Background=Ui.B(Ui.Panel),BorderThickness=new Thickness(0,1,0,0),BorderBrush=Ui.B(Ui.Line),Padding=new Thickness(20,11,20,11),Child=foot },Dock.Bottom);
            Warning.TextWrapping=TextWrapping.Wrap; Warning.Visibility=Visibility.Collapsed; Warning.Margin=new Thickness(23,0,23,9);
            Ui.Dock(shell,Warning,Dock.Bottom);
            Fields.Margin=new Thickness(23,3,23,21);
            shell.Children.Add(new ScrollViewer { Content=Fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled });
            WindowStyle=WindowStyle.None; AllowsTransparency=true; Background=Brushes.Transparent;
            head.MouseLeftButtonDown+=(sender,e)=>{ if(e.LeftButton==System.Windows.Input.MouseButtonState.Pressed) DragMove(); };
            shell.Background=Brushes.Transparent;
            Content=new Border { Background=Ui.B(Ui.White),BorderBrush=Ui.B("#B6CCC0"),BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(11),Padding=new Thickness(4),Child=shell };

        }
    }

    internal class Glyph : FrameworkElement
    {
        static readonly Dictionary<string,string> paths=new Dictionary<string,string> {
            ["plus"]="M12,4 L12,20 M4,12 L20,12", ["close"]="M6,6 L18,18 M18,6 L6,18",
            ["minus"]="M5,12 L19,12", ["down"]="M6,9 L12,15 18,9", ["next"]="M9,5 L16,12 9,19",
            ["file"]="M5,3 L14,3 19,8 19,21 5,21 Z M14,3 L14,8 19,8",
            ["folder"]="M3,6 L9,6 11,8 21,8 21,19 3,19 Z",
            ["save"]="M4,3 L17,3 21,7 21,21 3,21 3,3 Z M7,3 L7,9 16,9 16,3 M7,20 L7,14 17,14 17,20",
            ["diagram"]="M3,3 L11,3 11,9 3,9 Z M13,15 L21,15 21,21 13,21 Z M7,9 L7,18 13,18",
            ["nodes"]="M4,6 L10,3 16,6 10,9 Z M4,6 L4,13 10,16 16,13 16,6 M10,9 L10,16 M13,17 L17,19 21,17 21,11 18,10",
            ["node"]="M4,5 L17,5 20,8 20,19 7,19 4,16 Z M7,10 L17,10",
            ["variable"]="M8,3 L6,3 Q4,3 4,6 L4,9 Q4,12 2,12 Q4,12 4,15 L4,18 Q4,21 7,21 L8,21 M16,3 L18,3 Q20,3 20,6 L20,9 Q20,12 22,12 Q20,12 20,15 L20,18 Q20,21 17,21 L16,21",
            ["settings"]="M4,6 L20,6 M4,12 L20,12 M4,18 L20,18 M8,3 L8,9 M16,9 L16,15 M10,15 L10,21",
            ["undo"]="M8,5 L3,10 8,15 M4,10 L13,10 Q21,10 20,19",
            ["redo"]="M16,5 L21,10 16,15 M20,10 L11,10 Q3,10 4,19",
            ["more"]="M4,12 L5,12 M11.5,12 L12.5,12 M19,12 L20,12",
            ["fit"]="M3,9 L3,3 9,3 M15,3 L21,3 21,9 M21,15 L21,21 15,21 M9,21 L3,21 3,15",
            ["edit"]="M4,16 L15,5 19,9 8,20 3,21 Z M13,7 L17,11",
            ["global"]="M12,3 A9,9 0 1 1 11.99,3 M3,12 L21,12 M12,3 Q4,12 12,21 Q20,12 12,3",
            ["link"]="M4,4 L10,4 10,10 4,10 Z M14,14 L20,14 20,20 14,20 Z M7,10 L7,17 14,17",
            ["note"]="M5,3 L19,3 19,15 13,21 5,21 Z M13,21 L13,15 19,15 M8,7 L16,7 M8,11 L15,11",
            ["search"]="M10,3 A7,7 0 1 1 9.99,3 M15,15 L21,21",
            ["check"]="M4,12 L10,18 21,6",["mouse"]="M6,10 Q6,3 12,3 Q18,3 18,10 L18,15 Q18,21 12,21 Q6,21 6,15 Z M12,3 L12,10",
            ["trash"]="M3,6 L21,6 M7,6 L8,21 16,21 17,6 M9,6 L9,3 15,3 15,6"
        };
        static readonly Dictionary<string,Geometry> cache=new Dictionary<string,Geometry>();
        readonly string key,color;
        public Glyph(string key,double size,string color=Ui.Ink)
        { this.key=key; this.color=color; Width=size; Height=size; VerticalAlignment=VerticalAlignment.Center; IsHitTestVisible=false; }
        public static void Draw(DrawingContext dc,string key,Rect rect,string color)
        {
            Geometry geom;
            if (!cache.TryGetValue(key,out geom))
            {
                geom=Geometry.Parse(paths[key]); geom.Freeze(); cache[key]=geom;
            }
            var m=new Matrix(); m.Scale(rect.Width/24,rect.Height/24); m.Translate(rect.X,rect.Y);
            dc.PushTransform(new MatrixTransform(m));
            dc.DrawGeometry(null,Ui.Pen(color,1.65),geom); dc.Pop();
        }
        protected override void OnRender(DrawingContext dc) { Draw(dc,key,new Rect(0,0,ActualWidth,ActualHeight),color); }
    }
}
