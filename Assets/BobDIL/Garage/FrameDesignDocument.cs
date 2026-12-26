using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace BobDIL
{
    // Model-space edits are transactional: a bad connection cannot leave orphan nodes.
    public sealed class FrameDesignDocument
    {
        public readonly VehicleVisualConfig Vehicle;
        public FrameConfig Frame { get; private set; }
        public Dictionary<string,Vector3> Positions { get; private set; }
        public readonly Dictionary<string,Vector3> Hardpoints;
        readonly List<string> undo=new List<string>(),redo=new List<string>();
        string saved;
        public bool Dirty => JsonUtility.ToJson(Frame)!=saved;
        public bool CanUndo => undo.Count>0;
        public bool CanRedo => redo.Count>0;
        public int Revision { get; private set; }
        public FrameDesignDocument(VehicleVisualConfig vehicle,FrameConfig frame)
        {
            Vehicle=vehicle; Hardpoints=vehicle.Hardpoints(); Frame=Clone(frame);
            Positions=Frame.Validate(vehicle); saved=JsonUtility.ToJson(Frame);
        }
        static FrameConfig Clone(FrameConfig frame) => JsonUtility.FromJson<FrameConfig>(JsonUtility.ToJson(frame));
        public void Edit(Action<FrameConfig> change)
        {
            var next=Clone(Frame); change(next); var positions=next.Validate(Vehicle);
            string before=JsonUtility.ToJson(Frame);
            if(before==JsonUtility.ToJson(next)) return;
            undo.Add(before); if(undo.Count>64) undo.RemoveAt(0); redo.Clear();
            Frame=next; Positions=positions; Revision++;
        }
        public void Undo() { Restore(undo,redo); }
        public void Redo() { Restore(redo,undo); }
        void Restore(List<string> from,List<string> to)
        {
            if(from.Count==0) return;
            var next=JsonUtility.FromJson<FrameConfig>(from[from.Count-1]);
            var positions=next.Validate(Vehicle);
            to.Add(JsonUtility.ToJson(Frame)); from.RemoveAt(from.Count-1);
            Frame=next; Positions=positions; Revision++;
        }
        public void MarkSaved() { saved=JsonUtility.ToJson(Frame); }
        public void Revert()
        {
            var next=JsonUtility.FromJson<FrameConfig>(saved);
            Edit(f=> { f.nodes=next.nodes; f.tubes=next.tubes; f.panels=next.panels; f.kind=next.kind; f.name=next.name; });
        }
        public static string Unique(string prefix,IEnumerable<string> names)
        {
            var used=new HashSet<string>(names); int i=1;
            while(used.Contains(prefix+i)) i++; return prefix+i;
        }
        public string NextNodeId => Unique("node",Frame.nodes.Select(n=>n.id));
        public Vector3 Point(string key) => key.StartsWith("h:",StringComparison.Ordinal)?Hardpoints[key.Substring(2)]:Positions[key.Substring(2)];
        public string SourceLabel(string key) => key.Substring(2);
        public void AddNode(string id,string source,Vector3 xyz)
        {
            Edit(f=> {
                var node=new FrameNode {id=id.Trim()};
                if(source==null) node.position_m=new[] {xyz.x,xyz.y,xyz.z};
                else if(source.StartsWith("h:",StringComparison.Ordinal)) node.hardpoint=source.Substring(2);
                else
                {
                    var origin=f.nodes.First(n=>n.id==source.Substring(2));
                    if(!string.IsNullOrEmpty(origin.hardpoint)) node.hardpoint=origin.hardpoint;
                    else node.position_m=ConfigGeometry.Modelica(Point(source));
                }
                f.nodes.Add(node);
            });
        }
        string Materialize(FrameConfig frame,string key)
        {
            if(key.StartsWith("n:",StringComparison.Ordinal)) return key.Substring(2);
            string hardpoint=key.Substring(2);
            if(!Hardpoints.ContainsKey(hardpoint)) throw new ArgumentException("Unknown hardpoint.");
            var existing=frame.nodes.FirstOrDefault(n=>n.hardpoint==hardpoint);
            if(existing!=null) return existing.id;
            string id=hardpoint;
            if(frame.nodes.Any(n=>n.id==id)) id=Unique("node",frame.nodes.Select(n=>n.id));
            frame.nodes.Add(new FrameNode {id=id,hardpoint=hardpoint}); return id;
        }
        public void Connect(IReadOnlyList<string> keys,float diameter)
        {
            int count=Frame.kind=="spaceframe"?2:3;
            if(keys.Count!=count) throw new ArgumentException("Select "+count+" points.");
            Edit(f=> {
                string[] ids=keys.Select(k=>Materialize(f,k)).ToArray();
                if(count==2) f.tubes.Add(new FrameTube {id=Unique("tube",f.tubes.Select(t=>t.id)),a=ids[0],b=ids[1],diameter_m=diameter});
                else f.panels.Add(new FramePanel {id=Unique("panel",f.panels.Select(p=>p.id)),a=ids[0],b=ids[1],c=ids[2]});
            });
        }
        public void RemoveNode(string id)
        {
            Edit(f=> { f.nodes.RemoveAll(n=>n.id==id); f.tubes.RemoveAll(t=>t.a==id||t.b==id); f.panels.RemoveAll(p=>p.a==id||p.b==id||p.c==id); });
        }
    }

    public static class FrameDesignStore
    {
        public static string DirectoryFor(TextAsset vehicle)
        {
            string key=FrameSerialization.Hash(Encoding.UTF8.GetBytes(vehicle.text));
            return Path.Combine(Application.persistentDataPath,"Design",key.Substring(0,16));
        }
        public static FrameConfig Load(string directory,VehicleVisualConfig vehicle)
        {
            string path=Path.Combine(directory,"frame.json");
            if(!File.Exists(path)) return null;
            var frame=JsonUtility.FromJson<FrameConfig>(File.ReadAllText(path)); frame.Validate(vehicle); return frame;
        }
        public static string Version(string directory)
        {
            string path=Path.Combine(directory,"frame.json");
            return File.Exists(path)?FrameSerialization.Hash(File.ReadAllBytes(path)):null;
        }
        public static void Save(string directory,FrameDesignDocument document,string expectedVersion)
        {
            if(Version(directory)!=expectedVersion) throw new IOException("Saved design changed elsewhere. Reopen Design before saving.");
            document.Frame.Validate(document.Vehicle);
            Directory.CreateDirectory(directory);
            // JSON is the authoritative commit; YAML is an interchangeable export.
            var yaml=FrameSerialization.ExportYaml(document.Frame);
            var copy=JsonUtility.FromJson<FrameConfig>(JsonUtility.ToJson(document.Frame));
            copy.source_sha256=FrameSerialization.Hash(yaml);
            AtomicWrite(Path.Combine(directory,"frame.yaml"),yaml);
            AtomicWrite(Path.Combine(directory,"frame.json"),Encoding.UTF8.GetBytes(JsonUtility.ToJson(copy,true)+"\n"));
            document.MarkSaved();
        }
        static void AtomicWrite(string path,byte[] data)
        {
            string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try { File.WriteAllBytes(temp,data); if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path); }
            finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }
}
