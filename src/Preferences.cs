using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace ModelDrawer
{
    public class Preferences
    {
        public string Canvas { get; set; } = "#F3F5F4";
        public string Grid { get; set; } = "#DCE2DF";
        public double GridSize { get; set; } = 24;
        public string NodeFill { get; set; } = "#FFFFFF";
        public string NodeBorder { get; set; } = "#9EAFA8";
        public string NodeText { get; set; } = "#233B33";
        public string VariableFill { get; set; } = "#EDF0F8";
        public string VariableText { get; set; } = "#52618C";
        public string NoteText { get; set; } = "#61736B";
        public string PortFill { get; set; } = "#E2F1EB";
        public string PortText { get; set; } = "#286A55";
        public string BubbleFill { get; set; } = "#F0F2F1";
        public string Line { get; set; } = "#478B75";
        public double TextSize { get; set; } = 13;
        public double Bevel { get; set; } = 9;
        public double LineWidth { get; set; } = 2;
        public bool PinAll { get; set; }
        public string Route { get; set; } = "grid";

        public static bool IsColor(string s) => s != null && Regex.IsMatch(s, "^#[0-9a-fA-F]{6}$");
        public static string SettingsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ModelDrawer","settings.json");
        internal static void ImportLegacySettings(string localAppData)
        {
            string oldFolder=Path.Combine(localAppData,"CodeCanvas");
            string newFolder=Path.Combine(localAppData,"ModelDrawer");
            foreach(string name in new[] { "settings.json","recent-project.json" })
            {
                string source=Path.Combine(oldFolder,name), target=Path.Combine(newFolder,name);
                if(File.Exists(target) || !File.Exists(source)) continue;
                try
                {
                    Directory.CreateDirectory(newFolder);
                    File.Copy(source,target,false);
                }
                catch(IOException) { /* A second instance may already have imported this file. */ }
                catch(UnauthorizedAccessException) { /* Keep startup available with read-only settings. */ }
            }
        }
        public void Validate()
        {
            var colors = new[] { Canvas,Grid,NodeFill,NodeBorder,NodeText,VariableFill,VariableText,NoteText,PortFill,PortText,BubbleFill,Line };
            Rules.Require(colors.All(IsColor), "颜色请填写为六位十六进制色值，例如 #478B75。");
            Rules.Require(GridSize >= 12 && GridSize <= 64 && TextSize >= 11 && TextSize <= 20
                && Bevel >= 0 && Bevel <= 18 && LineWidth >= 1 && LineWidth <= 6 && (Route == "grid" || Route == "direct"), "样式数值超出范围。");
        }
        public static Preferences Load(string path=null)
        {
            path=path??SettingsPath;
            try
            {
                if (File.Exists(path))
                {
                    var s = Storage.Unpack<Preferences>(File.ReadAllText(path));
                    s.Validate();
                    return s;
                }
            }
            catch (Exception) { /* A damaged preference file must not prevent opening projects. */ }
            return new Preferences();
        }
        public void Save(string path=null)
        {
            path=path??SettingsPath;
            Validate();
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            Storage.Write(path, Storage.Pack(this));
        }
    }

    public static class Example
    {
        public static Project Create()
        {
            var p = Rules.New("任务调度示例");
            var flow = p.Diagrams[0];
            Rules.RenameDiagram(p,flow,"任务执行流");
            Rules.AddCategory(flow,"运行上下文");
            var task = Rules.AddVariable(p,flow,"Task","Default");
            var result = Rules.AddVariable(p,flow,"TaskResult","Default");
            var trace = Rules.AddVariable(p,flow,"TraceId","运行上下文");
            result.Global = true; trace.Global = true;
            var dispatch = Rules.AddNode(p,flow,"任务调度器",10,165);
            dispatch.Items.Add(new NodeItem { Kind = "variable",Value = task.Id });
            dispatch.Items.Add(new NodeItem { Kind = "note",Value = "从等待队列中取出下一项任务。" });
            var run = Rules.AddNode(p,flow,"任务执行器",467,28);
            run.Accent = "#526C9A";
            run.Items.Add(new NodeItem { Kind = "variable",Value = trace.Id });
            run.Items.Add(new NodeItem { Kind = "note",Value = "运行任务，并记录本次执行结果。" });
            var store = Rules.AddNode(p,flow,"结果仓库",467,370);
            store.Accent = "#966349";
            store.Items.Add(new NodeItem { Kind = "variable",Value = result.Id });
            store.Items.Add(new NodeItem { Kind = "note",Value = "按追踪标识保存结果，供后续查询。" });
            var emit = new Port { Name = "分发", Side = "right", Position = .59, ReturnId = task.Id, Note = "返回一个待执行任务。" };
            var complete = new Port { Name = "完成", Side = "bottom", Position = .54, ReturnId = result.Id };
            dispatch.Ports.Add(emit); run.Ports.Add(complete);
            Rules.Connect(flow,emit,run,"left",.58); Rules.Connect(flow,complete,store,"top",.54);
            var audit = Rules.AddDiagram(p,"审计记录");
            var log = Rules.AddNode(p,audit,"日志记录器",0,0);
            log.Items.Add(new NodeItem { Kind = "variable",Value = trace.Id });
            log.Items.Add(new NodeItem { Kind = "variable",Value = result.Id });
            log.Items.Add(new NodeItem { Kind = "note",Value = "使用执行流共享的变量写入审计记录。" });
            log.Ports.Add(new Port { Name = "记录",Side = "left",Inputs = { result.Id,trace.Id } });
            audit.CenterX = 112; audit.CenterY = 80;
            flow.CenterX = 355; flow.CenterY = 258;
            p.ActiveDiagram = flow.Key;
            Rules.Validate(p);
            return p;
        }
    }
}
