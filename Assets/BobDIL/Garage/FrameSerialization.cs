using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace BobDIL
{
    public static class FrameSerialization
    {
        public static byte[] ExportYaml(FrameConfig draft)
        {
                var yaml = new StringBuilder("schema: bobdil.frame.v1\nname: ").Append(Quote(draft.name))
                    .Append("\nkind: ").Append(draft.kind).Append("\n");
                yaml.Append("finish: ").Append(string.IsNullOrEmpty(draft.finish)?"steel":draft.finish)
                    .Append("\npowder_color: ").Append(Quote(string.IsNullOrEmpty(draft.powder_color)?"#2675C9":draft.powder_color)).Append('\n');
                yaml.Append(draft.nodes.Count == 0 ? "nodes: []\n" : "nodes:\n");
                foreach (var node in draft.nodes)
                {
                    yaml.Append("  - id: ").Append(Quote(node.id)).Append('\n');
                    if (!string.IsNullOrEmpty(node.hardpoint)) yaml.Append("    hardpoint: ").Append(Quote(node.hardpoint)).Append('\n');
                    else yaml.Append("    position_m: [").Append(string.Join(", ",node.position_m.Select(v=>v.ToString("R",CultureInfo.InvariantCulture)))).Append("]\n");
                }
                yaml.Append(draft.tubes.Count == 0 ? "tubes: []\n" : "tubes:\n");
                foreach (var tube in draft.tubes) yaml.Append("  - id: ").Append(Quote(tube.id)).Append("\n    a: ").Append(Quote(tube.a))
                    .Append("\n    b: ").Append(Quote(tube.b)).Append("\n    diameter_m: ").Append(tube.diameter_m.ToString("R",CultureInfo.InvariantCulture)).Append('\n');
                yaml.Append(draft.panels.Count == 0 ? "panels: []\n" : "panels:\n");
                foreach (var panel in draft.panels) yaml.Append("  - id: ").Append(Quote(panel.id)).Append("\n    a: ").Append(Quote(panel.a))
                    .Append("\n    b: ").Append(Quote(panel.b)).Append("\n    c: ").Append(Quote(panel.c)).Append('\n');
                return new UTF8Encoding(false).GetBytes(yaml.ToString());
        }
        public static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        static string Quote(string s)
        {
            var b = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '\\' || c == '"') b.Append('\\').Append(c);
                else if (char.IsControl(c)) b.Append("\\u").Append(((int)c).ToString("x4"));
                else b.Append(c);
            }
            return b.Append('"').ToString();
        }
    }
}
