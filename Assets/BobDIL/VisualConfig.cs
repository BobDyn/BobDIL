using System;
using System.Collections.Generic;
using UnityEngine;

namespace BobDIL
{
    [Serializable] public sealed class VisualPoint { public string id; public float[] position_m; }
    [Serializable] public sealed class VisualLink { public string a, b, style; }
    [Serializable] public sealed class VisualWheel
    {
        public string center;
        public float radius_m, rim_radius_m, width_m, toe_deg, camber_deg;
        public int side;
        // width_m is the imported rim width; the casing and tread are wider.
        public float section_width_m,tread_width_m;
        public float SectionWidth=>section_width_m>0?section_width_m:width_m*1.19f;
        public float TreadWidth=>tread_width_m>0?tread_width_m:width_m*1.036f;
    }
    [Serializable] public sealed class VehicleVisualConfig
    {
        public string schema, name, source_path, source_sha256;
        public float[] preview_origin_m;
        public VisualPoint[] points;
        public VisualLink[] links;
        public VisualWheel[] wheels;
        public Dictionary<string, Vector3> Hardpoints()
        {
            if (schema != "bobdil.visuals.v1" || points == null || links == null || wheels == null)
                throw new ArgumentException("Import a boblib.vehicle.v1 vehicle YAML first.");
            var result = new Dictionary<string, Vector3>();
            foreach (var p in points) result.Add(p.id, ConfigGeometry.Point(p.position_m));
            return result;
        }
    }
    [Serializable] public sealed class FrameNode
    {
        public string id, hardpoint;
        public float[] position_m;
    }
    [Serializable] public sealed class FrameTube { public string id, a, b; public float diameter_m = 0.025f; }
    [Serializable] public sealed class FramePanel { public string id, a, b, c; }
    [Serializable] public sealed class FrameConfig
    {
        public string schema = "bobdil.frame.v1", name = "Frame", kind = "spaceframe", source_sha256;
        public string finish = "steel", powder_color = "#2675C9";
        public List<FrameNode> nodes = new List<FrameNode>();
        public List<FrameTube> tubes = new List<FrameTube>();
        public List<FramePanel> panels = new List<FramePanel>();

        public Dictionary<string, Vector3> Validate(VehicleVisualConfig vehicle)
        {
            if (schema != "bobdil.frame.v1" || (kind != "spaceframe" && kind != "monocoque") ||
                nodes == null || tubes == null || panels == null)
                throw new ArgumentException("Invalid bobdil.frame.v1 config.");
            var hardpoints = vehicle.Hardpoints();
            if(!string.IsNullOrEmpty(finish) && finish!="steel" && finish!="powder_coat")
                throw new ArgumentException("Frame finish must be steel or powder_coat.");
            if(!string.IsNullOrEmpty(powder_color) &&
                (powder_color.Length!=7 || powder_color[0]!='#' || !ColorUtility.TryParseHtmlString(powder_color,out _)))
                throw new ArgumentException("Powder coat color must be #RRGGBB.");
            var result = new Dictionary<string, Vector3>();
            foreach (var node in nodes)
            {
                if (string.IsNullOrWhiteSpace(node.id) || result.ContainsKey(node.id))
                    throw new ArgumentException("Node ids must be nonempty and unique: " + node.id);
                bool anchored = !string.IsNullOrEmpty(node.hardpoint);
                if (anchored && node.position_m != null && node.position_m.Length != 0)
                    throw new ArgumentException(node.id + ": choose a hardpoint OR a position.");
                Vector3 position;
                if (anchored)
                {
                    if (!hardpoints.TryGetValue(node.hardpoint, out position))
                        throw new ArgumentException(node.id + ": unknown hardpoint " + node.hardpoint);
                }
                else position = ConfigGeometry.Point(node.position_m);
                result.Add(node.id, position);
            }
            var ids = new HashSet<string>();
            var edges = new HashSet<string>();
            foreach (var tube in tubes)
            {
                CheckId(tube.id, ids);
                Vector3 a = Endpoint(tube.a, result), b = Endpoint(tube.b, result);
                if ((b-a).sqrMagnitude < 1e-12f || !ConfigGeometry.Finite(tube.diameter_m) || tube.diameter_m <= 0)
                    throw new ArgumentException(tube.id + ": invalid tube length or diameter.");
                if (!edges.Add(Key(tube.a, tube.b))) throw new ArgumentException("Duplicate tube: " + tube.id);
            }
            ids.Clear(); edges.Clear();
            foreach (var panel in panels)
            {
                CheckId(panel.id, ids);
                Vector3 a = Endpoint(panel.a, result), b = Endpoint(panel.b, result), c = Endpoint(panel.c, result);
                if (Vector3.Cross(b-a, c-a).sqrMagnitude < 1e-16f)
                    throw new ArgumentException(panel.id + ": panel vertices must form a triangle.");
                if (!edges.Add(Key(panel.a, panel.b, panel.c))) throw new ArgumentException("Duplicate panel: " + panel.id);
            }
            return result;
        }
        static void CheckId(string id, HashSet<string> ids)
        {
            if (string.IsNullOrWhiteSpace(id) || !ids.Add(id)) throw new ArgumentException("Duplicate or empty member id: " + id);
        }
        static string Key(params string[] ids)
        {
            Array.Sort(ids, StringComparer.Ordinal);
            // Length prefixes avoid ambiguous user-defined ids.
            string key = "";
            foreach (string id in ids) key += id.Length + ":" + id;
            return key;
        }
        static Vector3 Endpoint(string id, Dictionary<string, Vector3> nodes)
        {
            if (id == null || !nodes.TryGetValue(id, out var point)) throw new ArgumentException("Unknown frame node: " + id);
            return point;
        }
    }
    public static class ConfigGeometry
    {
        public static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        public static Vector3 Point(float[] xyz)
        {
            if (xyz == null || xyz.Length != 3 || !Finite(xyz[0]) || !Finite(xyz[1]) || !Finite(xyz[2]))
                throw new ArgumentException("Position must contain three finite coordinates in metres.");
            return new Vector3(-xyz[1], xyz[2], xyz[0]);
        }
        public static float[] Modelica(Vector3 unity) => new[] { unity.z, -unity.x, unity.y };
    }
}
