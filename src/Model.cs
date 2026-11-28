using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace ModelDrawer
{
    public class Project
    {
        public string Format { get; set; } = "CodeCanvas";
        public int Version { get; set; } = 1;
        public string Name { get; set; }
        public string ActiveDiagram { get; set; }
        public List<Diagram> Diagrams { get; set; } = new List<Diagram>();
    }

    public class Diagram
    {
        public string Key { get; set; } = Rules.Key();
        public string Name { get; set; }
        public List<string> Categories { get; set; } = new List<string> { Rules.Default };
        public List<Variable> Variables { get; set; } = new List<Variable>();
        public List<Node> Nodes { get; set; } = new List<Node>();
        public List<Wire> Wires { get; set; } = new List<Wire>();
        public double CenterX { get; set; }
        public double CenterY { get; set; }
        public double Zoom { get; set; } = 1;
    }

    public class Variable
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Category { get; set; } = Rules.Default;
        public bool Global { get; set; }
    }

    public class Node
    {
        public string Key { get; set; } = Rules.Key();
        public string Name { get; set; }
        public string VariableId { get; set; }
        public bool Global { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public string Accent { get; set; }
        public List<NodeItem> Items { get; set; } = new List<NodeItem>();
        public List<Port> Ports { get; set; } = new List<Port>();
    }

    public class NodeItem
    {
        public string Kind { get; set; } // "variable" or "note"
        public string Value { get; set; }
    }

    public class Port
    {
        public string Key { get; set; } = Rules.Key();
        public string Name { get; set; }
        public string Side { get; set; } = "right";
        public double Position { get; set; } = .5;
        public List<string> Inputs { get; set; } = new List<string>();
        public string ReturnId { get; set; }
        public string Note { get; set; }
        public bool Pinned { get; set; }
        public string Accent { get; set; }
    }

    public class Wire
    {
        public string Key { get; set; } = Rules.Key();
        public string From { get; set; }
        public string To { get; set; } // Target node key
        public string TargetSide { get; set; } = "left";
        public double TargetPosition { get; set; } = .5;
        public string Route { get; set; } = "default";
        public string Color { get; set; }
    }

    public class VarRef
    {
        public Diagram Owner;
        public Variable Variable;
        public Node Node;
        public string Id => Variable != null ? Variable.Id : Node.VariableId;
        public string Name => Variable != null ? Variable.Name : Node.Name;
        public string Category => Variable != null ? Variable.Category : Rules.NodeCategory;
        public bool Global => Variable != null ? Variable.Global : Node.Global;
    }

    public static class Rules
    {
        public const string Default = "Default", NodeCategory = "节点变量";
        public static readonly string[] Sides = { "right", "left", "bottom", "top" };
        public static string Key() => Guid.NewGuid().ToString("N");
        public static string Id(string diagramName, string name) => diagramName + "_" + name;
        public static bool Finite(double value) => !double.IsInfinity(value) && !double.IsNaN(value);
        public static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }
        public static string Name(string value)
        {
            string name = (value ?? "").Trim();
            Require(name.Length > 0 && !name.Any(char.IsControl), "请输入有效的单行名称。");
            return name;
        }
        public static IEnumerable<VarRef> All(Project project)
        {
            foreach (var d in project.Diagrams)
            {
                foreach (var v in d.Variables) yield return new VarRef { Owner = d, Variable = v };
                foreach (var n in d.Nodes) yield return new VarRef { Owner = d, Node = n };
            }
        }
        public static IEnumerable<VarRef> Available(Project project, Diagram d) =>
            All(project).Where(v => v.Owner == d || v.Global);
        public static string Display(Project project, string id) =>
            All(project).FirstOrDefault(v => v.Id == id)?.Name ?? "";
        public static string FreeName(IEnumerable<string> used, string prefix)
        {
            var names = new HashSet<string>(used);
            int index = 1;
            while (names.Contains(prefix + index)) index++;
            return prefix + index;
        }
        public static Project New(string name)
        {
            var project = new Project { Name = Name(name) };
            AddDiagram(project, "主图");
            return project;
        }
        public static Diagram AddDiagram(Project p, string value)
        {
            string name = Name(value);
            Require(!p.Diagrams.Any(d => d.Name == name), "项目中已有同名图像。");
            var diagram = new Diagram { Name = name };
            p.Diagrams.Add(diagram);
            p.ActiveDiagram = diagram.Key;
            return diagram;
        }
        static string NewId(Project p, Diagram d, string name, string previous = null)
        {
            string id = Id(d.Name, name);
            Require(!All(p).Any(v => v.Id == id && v.Id != previous),
                "名称会生成重复的变量 ID。请换一个节点或变量名称。");
            return id;
        }
        public static void AddCategory(Diagram d, string value)
        {
            string name = Name(value);
            Require(name != NodeCategory && !d.Categories.Contains(name), "该分类名称已被使用。");
            d.Categories.Add(name);
        }
        public static Variable AddVariable(Project p, Diagram d, string value, string category)
        {
            Require(d.Categories.Contains(category), "请选择已有的变量分类。");
            return UpdateVariable(p,d,null,value,category,false);
        }
        public static Variable UpdateVariable(Project p, Diagram d, Variable v, string value, string category, bool global)
        {
            string name = Name(value), cat = Name(category), previous = v?.Id;
            Require(cat != NodeCategory, "「节点变量」是保留分类。");
            string id = NewId(p,d,name,previous);
            if (v != null) SetGlobal(p,new VarRef { Owner=d,Variable=v },global);
            else { v = new Variable { Global=global }; d.Variables.Add(v); }
            if (!d.Categories.Contains(cat)) d.Categories.Add(cat);
            v.Id = id; v.Name = name; v.Category = cat;
            if (previous != null && previous != id) Remap(p,new Dictionary<string,string> { [previous]=id });
            return v;
        }
        public static Node AddNode(Project p, Diagram d, string value, double x, double y)
        {
            string name = Name(value);
            var n = new Node { VariableId = NewId(p,d,name), Name = name, X = x, Y = y };
            d.Nodes.Add(n);
            return n;
        }
        public static Port NewPort(Node node)
        {
            var side = Sides.OrderBy(s => node.Ports.Count(port => port.Side == s)).First();
            var positions = node.Ports.Where(p => p.Side == side).Select(p => p.Position)
                .Concat(new double[] { 0,1 }).OrderBy(x => x).ToArray();
            int gap = Enumerable.Range(1, positions.Length-1)
                .OrderByDescending(i => positions[i]-positions[i-1]).First();
            return new Port { Side = side, Position = (positions[gap]+positions[gap-1])/2,
                Name = FreeName(node.Ports.Select(p => p.Name), "接口") };
        }
        public static void Rename(Project p, VarRef item, string value)
        {
            string name = Name(value), old = item.Id, id = NewId(p, item.Owner, name, old);
            if (item.Node != null) { item.Node.Name = name; item.Node.VariableId = id; }
            else { item.Variable.Name = name; item.Variable.Id = id; }
            Remap(p, new Dictionary<string,string> { [old] = id });
        }
        public static void RenameDiagram(Project p, Diagram d, string value)
        {
            string name = Name(value);
            Require(!p.Diagrams.Any(other => other != d && other.Name == name), "项目中已有同名图像。");
            var refs = All(p).ToList();
            var occupied = new HashSet<string>(refs.Where(v => v.Owner != d).Select(v => v.Id));
            var map = new Dictionary<string,string>();
            foreach (var v in refs.Where(v => v.Owner == d))
            {
                string id = Id(name,v.Name);
                Require(occupied.Add(id), "新图名会与其他图像的变量 ID 冲突。");
                map.Add(v.Id, id);
            }
            foreach (var v in refs.Where(v => v.Owner == d))
            {
                if (v.Node != null) v.Node.VariableId = map[v.Id];
                else v.Variable.Id = map[v.Id];
            }
            d.Name = name;
            Remap(p,map);
        }
        static void Remap(Project p, Dictionary<string,string> map)
        {
            Func<string,string> replace = id => id != null && map.ContainsKey(id) ? map[id] : id;
            foreach (var node in p.Diagrams.SelectMany(d => d.Nodes))
            {
                foreach (var item in node.Items.Where(i => i.Kind == "variable")) item.Value = replace(item.Value);
                foreach (var port in node.Ports)
                {
                    port.ReturnId = replace(port.ReturnId);
                    port.Inputs = port.Inputs.Select(replace).ToList();
                }
            }
        }
        public static void SetGlobal(Project p, VarRef item, bool global)
        {
            if (!global)
            {
                var other = p.Diagrams.FirstOrDefault(d => d != item.Owner && d.Nodes.Any(n =>
                    n.Items.Any(i => i.Kind == "variable" && i.Value == item.Id) ||
                    n.Ports.Any(port => port.ReturnId == item.Id || port.Inputs.Contains(item.Id))));
                Require(other == null, "请先移除图像「" + other?.Name + "」中对该变量的引用。");
            }
            if (item.Node != null) item.Node.Global = global;
            else item.Variable.Global = global;
        }
        public static Wire Connect(Diagram d,Port from,Node target,string side="left",double position=.5)
        {
            Require(d.Nodes.Any(n=>n.Ports.Contains(from)) && d.Nodes.Contains(target),"端点必须属于当前图像。");
            Require(!target.Ports.Contains(from),"接口不能连接到自身所在节点。");
            Require(!string.IsNullOrEmpty(from.ReturnId),"起点接口尚未设置输出。");
            var w=new Wire { From=from.Key,To=target.Key,TargetSide=side,TargetPosition=position };
            d.Wires.Add(w);
            return w;
        }
        public static void Prune(Project p)
        {
            foreach (var d in p.Diagrams)
            {
                var ids = new HashSet<string>(Available(p,d).Select(v => v.Id));
                foreach (var n in d.Nodes)
                {
                    n.Items.RemoveAll(i => i.Kind == "variable" && !ids.Contains(i.Value));
                    foreach (var port in n.Ports)
                    {
                        port.Inputs.RemoveAll(id => !ids.Contains(id));
                        if (!ids.Contains(port.ReturnId)) port.ReturnId = null;
                    }
                }
                var ports = d.Nodes.SelectMany(n => n.Ports).ToDictionary(port => port.Key);
                d.Wires.RemoveAll(w => !ports.ContainsKey(w.From) || !d.Nodes.Any(n=>n.Key==w.To) ||
                    string.IsNullOrEmpty(ports[w.From].ReturnId));
            }
        }
        public static void Validate(Project p)
        {
            Require(p != null && p.Format == "CodeCanvas" && p.Version == 1, "不支持此项目格式或版本。");
            Name(p.Name);
            Require(p.Diagrams != null && p.Diagrams.Count > 0, "项目中缺少图像。");
            var keys = new HashSet<string>();
            Action<string> key = k => Require(!string.IsNullOrWhiteSpace(k) && keys.Add(k), "项目中存在缺失或重复的对象标识。");
            var diagramNames = new HashSet<string>();
            foreach (var d in p.Diagrams)
            {
                key(d.Key);
                Require(diagramNames.Add(Name(d.Name)), "项目中存在同名图像。");
                Require(d.Categories != null && d.Categories.Contains(Default) && !d.Categories.Contains(NodeCategory)
                    && d.Categories.Select(Name).Distinct().Count() == d.Categories.Count, "变量分类数据无效。");
                Require(d.Nodes != null && d.Variables != null && d.Wires != null, "图像数据不完整。");
                Require(Finite(d.Zoom) && d.Zoom >= .2 && d.Zoom <= 3 && Finite(d.CenterX) && Finite(d.CenterY), "画布视角无效。");
                foreach (var v in d.Variables) Require(d.Categories.Contains(v.Category), "变量的分类不存在。");
                foreach (var n in d.Nodes)
                {
                    key(n.Key);
                    Require(Finite(n.X) && Finite(n.Y) && n.Items != null && n.Ports != null, "节点数据无效。");
                    foreach (var port in n.Ports)
                    {
                        key(port.Key); Name(port.Name);
                        Require(Sides.Contains(port.Side) && Finite(port.Position) && port.Position >= 0 && port.Position <= 1, "接口位置无效。");
                        Require(port.Inputs != null && port.Inputs.Distinct().Count() == port.Inputs.Count, "接口参数无效。");
                    }
                }
            }
            var ids = new HashSet<string>();
            foreach (var v in All(p)) Require(v.Id == Id(v.Owner.Name,Name(v.Name)) && ids.Add(v.Id), "变量 ID 不符合「图像名称_变量名称」或存在重复。");
            foreach (var d in p.Diagrams)
            {
                var available = new HashSet<string>(Available(p,d).Select(v => v.Id));
                var ports = d.Nodes.SelectMany(n => n.Ports).ToDictionary(port => port.Key);
                foreach (var i in d.Nodes.SelectMany(n => n.Items))
                    Require((i.Kind == "note" && i.Value != null) || (i.Kind == "variable" && available.Contains(i.Value)), "节点内容引用了不可访问的变量。");
                foreach (var port in ports.Values)
                    Require(port.Inputs.All(available.Contains) && (string.IsNullOrEmpty(port.ReturnId) || available.Contains(port.ReturnId)), "接口引用了不可访问的变量。");
                foreach (var w in d.Wires)
                {
                    key(w.Key);
                    Require(w.Route == "default" || w.Route == "grid" || w.Route == "direct", "连线路径规则无效。");
                    Require(ports.ContainsKey(w.From) && d.Nodes.Any(n=>n.Key==w.To && !n.Ports.Contains(ports[w.From])) && !string.IsNullOrEmpty(ports[w.From].ReturnId) && Sides.Contains(w.TargetSide) && Finite(w.TargetPosition) && w.TargetPosition>=0 && w.TargetPosition<=1, "项目中存在无效连线。");
                }
            }
            Require(p.Diagrams.Any(d => d.Key == p.ActiveDiagram), "当前图像不存在。");
        }
    }

    public static class Storage
    {
        static JavaScriptSerializer Json() => new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 128 };
        public static string Pack<T>(T value) => Json().Serialize(value);
        public static T Unpack<T>(string json) => Json().Deserialize<T>(json);
        public static Project Parse(string json)
        {
            var serializer = Json();
            var header = serializer.DeserializeObject(json) as Dictionary<string,object>;
            Rules.Require(header != null && header.ContainsKey("Format") && header.ContainsKey("Version") && header.ContainsKey("Diagrams"), "这不是ModelDrawer项目文件。");
            var project = serializer.ConvertToType<Project>(header);
            // Version 1 originally stored a destination port key. Retain its edge placement.
            foreach(var d in project.Diagrams??new List<Diagram>())
                foreach(var wire in d.Wires??new List<Wire>())
                {
                    var owner=d.Nodes?.FirstOrDefault(n=>n.Ports!=null && n.Ports.Any(port=>port.Key==wire.To));
                    if(owner==null) continue;
                    var old=owner.Ports.First(port=>port.Key==wire.To);
                    wire.To=owner.Key; wire.TargetSide=old.Side; wire.TargetPosition=old.Position;
                }
            // Earlier versions permitted loops. Keep the rest of those projects editable.
            foreach(var d in project.Diagrams??new List<Diagram>())
                d.Wires?.RemoveAll(w=>d.Nodes!=null && d.Nodes.Any(n=>n.Key==w.To && n.Ports!=null && n.Ports.Any(port=>port.Key==w.From)));
            Rules.Validate(project);
            return project;
        }
        static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
        }
        public static Project Read(string path, out string stamp)
        {
            var bytes = File.ReadAllBytes(path);
            var p = Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'));
            stamp = Hash(bytes);
            return p;
        }
        public static string Write(string path, string json, string expectedStamp = null)
        {
            string full = Path.GetFullPath(path);
            var bytes = new UTF8Encoding(false).GetBytes(json);
            using (var mutex = new Mutex(false, @"Local\CodeCanvas_" + Hash(Encoding.UTF8.GetBytes(full.ToUpperInvariant()))))
            {
                try { if (!mutex.WaitOne(5000)) throw new IOException("文件正被另一个窗口保存，请稍后再试。"); }
                catch (AbandonedMutexException) { }
                string tmp = full + "." + Rules.Key() + ".tmp";
                try
                {
                    bool exists = File.Exists(full);
                    if (expectedStamp != null && (!exists || expectedStamp != Hash(File.ReadAllBytes(full))))
                        throw new IOException("磁盘上的文件已被移动或修改。请使用「另存为」保存当前版本。");
                    using (var stream = new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    { stream.Write(bytes,0,bytes.Length); stream.Flush(true); }
                    if (exists) File.Replace(tmp,full,null);
                    else File.Move(tmp,full);
                    return Hash(bytes);
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); }
                    finally { mutex.ReleaseMutex(); }
                }
            }
        }
    }
}
