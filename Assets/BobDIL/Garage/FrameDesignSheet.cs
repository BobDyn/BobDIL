using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace BobDIL
{
    public static class FrameDesignSheet
    {
        public static readonly string[] Headers={"Node","Hardpoint","X","Y","Z"};
        public static string[] Row(FrameDesignDocument document,int index)
        {
            var n=document.Frame.nodes[index]; var p=ConfigGeometry.Modelica(document.Positions[n.id]);
            return new[] {n.id,n.hardpoint??"",p[0].ToString("R",CultureInfo.InvariantCulture),p[1].ToString("R",CultureInfo.InvariantCulture),p[2].ToString("R",CultureInfo.InvariantCulture)};
        }
        public static List<string[]> Parse(string clipboard)
        {
            if(string.IsNullOrWhiteSpace(clipboard)) throw new ArgumentException("Clipboard is empty.");
            string first=clipboard.Split('\n').First(l=>!string.IsNullOrWhiteSpace(l));
            char separator=first.Contains("\t")?'\t':first.Contains("|")?'|':first.Count(c=>c==';')>first.Count(c=>c==',')?';':',';
            if(separator=='|')
            {
                var result=new List<string[]>();
                foreach(string raw in clipboard.Replace("\r","").Split('\n'))
                {
                    if(string.IsNullOrWhiteSpace(raw)) continue;
                    var fields=raw.Trim().Trim('|').Split('|').Select(v=>v.Trim()).ToArray();
                    if(fields.All(f=>f.Length>0 && f.All(c=>c=='-'||c==':'||c==' '))) continue;
                    result.Add(fields);
                }
                return result;
            }
            var rows=new List<string[]>(); var row=new List<string>(); var cell=new StringBuilder(); bool quoted=false;
            for(int i=0;i<clipboard.Length;i++)
            {
                char c=clipboard[i];
                if(c=='"')
                {
                    if(quoted && i+1<clipboard.Length && clipboard[i+1]=='"') { cell.Append('"'); i++; }
                    else quoted=!quoted;
                }
                else if(!quoted && (c==separator||c=='\n'||c=='\r'))
                {
                    row.Add(cell.ToString().Trim()); cell.Clear();
                    if(c!=separator)
                    {
                        if(row.Any(v=>v.Length>0)) rows.Add(row.ToArray()); row.Clear();
                        if(c=='\r' && i+1<clipboard.Length && clipboard[i+1]=='\n') i++;
                    }
                }
                else cell.Append(c);
            }
            if(quoted) throw new ArgumentException("Clipboard has an unclosed quote.");
            row.Add(cell.ToString().Trim()); if(row.Any(v=>v.Length>0)) rows.Add(row.ToArray());
            return rows;
        }
        static int Header(string text)
        {
            string s=text.Trim().ToLowerInvariant().Replace(" (m)","").Replace("_m","");
            switch(s) { case "id": case "name": case "node": return 0; case "hardpoint": case "source": case "reference": return 1; case "x":return 2;case "y":return 3;case "z":return 4;default:return -1; }
        }
        public static void Paste(FrameDesignDocument document,int startRow,int startColumn,string clipboard)
        {
            Apply(document,startRow,startColumn,Parse(clipboard),true);
        }
        public static void SetCell(FrameDesignDocument document,int row,int column,string value)
        {
            Apply(document,row,column,new List<string[]> {new[] {value}},false);
        }
        static void Apply(FrameDesignDocument document,int startRow,int startColumn,List<string[]> incoming,bool recognizeHeaders)
        {
            if(startRow<0 || startRow>document.Frame.nodes.Count || startColumn<0 || startColumn>=5 || incoming.Count==0)
                throw new ArgumentException("Select a node-table cell first.");
            int[] columns=null;
            if(recognizeHeaders)
            {
                var mapped=incoming[0].Select(Header).ToArray();
                if(mapped.All(c=>c>=0) && mapped.Contains(2) && mapped.Contains(3) && mapped.Contains(4))
                {
                    if(mapped.Distinct().Count()!=mapped.Length) throw new ArgumentException("Duplicate table header.");
                    columns=mapped; incoming=incoming.Skip(1).ToList();
                }
            }
            if(incoming.Count==0) throw new ArgumentException("The table contains no data rows.");
            if(columns==null && startColumn==0 && incoming.All(r=>r.Length==3) && incoming.All(r=>r.All(IsNumber)))
                columns=new[] {2,3,4};
            else if(columns==null && startColumn==0 && incoming.All(r=>r.Length==4) && incoming.All(r=>r.Skip(1).All(IsNumber)))
                columns=new[] {0,2,3,4};
            if(incoming.Count>5000) throw new ArgumentException("Paste at most 5,000 nodes at once.");
            var rows=Enumerable.Range(0,document.Frame.nodes.Count).Select(i=>Row(document,i)).ToList();
            var originalIds=document.Frame.nodes.Select(n=>n.id).ToArray();
            while(rows.Count<startRow+incoming.Count)
            {
                string id=FrameDesignDocument.Unique("node",rows.Select(r=>r[0])); rows.Add(new[] {id,"","0","0","0"});
            }
            for(int r=0;r<incoming.Count;r++)
            {
                var values=incoming[r];
                if(columns!=null && values.Length!=columns.Length) throw new ArgumentException("Table row "+(r+1)+" does not match its header.");
                if(columns==null && startColumn+values.Length>5) throw new ArgumentException("Paste would extend beyond Z. Select the correct starting cell.");
                for(int c=0;c<values.Length;c++) rows[startRow+r][columns==null?startColumn+c:columns[c]]=values[c].Trim();
            }
            var nodes=new List<FrameNode>();
            for(int i=0;i<rows.Count;i++)
            {
                var cells=rows[i]; var node=new FrameNode {id=cells[0],hardpoint=string.IsNullOrWhiteSpace(cells[1])?null:cells[1]};
                var numeric=new[] {ParseNumber(cells[2]),ParseNumber(cells[3]),ParseNumber(cells[4])};
                if(node.hardpoint!=null)
                {
                    if(!document.Hardpoints.TryGetValue(node.hardpoint,out var position)) throw new ArgumentException("Unknown hardpoint: "+node.hardpoint);
                    // Linked coordinates are read-only. A paste may include their actual values.
                    var expected=ConfigGeometry.Modelica(position);
                    bool sourceChanged=i>=document.Frame.nodes.Count || document.Frame.nodes[i].hardpoint!=node.hardpoint;
                    if(!sourceChanged)
                        for(int axis=0;axis<3;axis++)
                            if(Math.Abs(numeric[axis]-expected[axis])>1e-6f)
                                throw new ArgumentException(node.id+": clear the Hardpoint cell before changing XYZ.");
                }
                else node.position_m=numeric;
                nodes.Add(node);
            }
            document.Edit(f=> {
                var renamed=new Dictionary<string,string>();
                for(int i=0;i<originalIds.Length;i++) renamed[originalIds[i]]=nodes[i].id;
                foreach(var tube in f.tubes) { tube.a=renamed[tube.a]; tube.b=renamed[tube.b]; }
                foreach(var panel in f.panels) { panel.a=renamed[panel.a]; panel.b=renamed[panel.b]; panel.c=renamed[panel.c]; }
                f.nodes=nodes;
            });
        }
        static float ParseNumber(string text)
        {
            if(!float.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out float value) || !ConfigGeometry.Finite(value))
                throw new ArgumentException("XYZ must be finite numbers with decimal points.");
            return value;
        }
        static bool IsNumber(string text) => float.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out float value) && ConfigGeometry.Finite(value);
        public static string CopyRow(FrameDesignDocument document,int row)
        { return string.Join("\t",Row(document,row).Select(v=>v.Contains("\t")||v.Contains("\n")||v.Contains("\"")?"\""+v.Replace("\"","\"\"")+"\"":v)); }
    }
}
