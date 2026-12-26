using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BobDIL.Editor
{
    public sealed class FrameEditor : EditorWindow
    {
        public const string ConfigDir = "Assets/BobDIL/Config";
        const string FramePath = ConfigDir + "/frame.yaml";
        [SerializeField] FrameConfig draft;
        [SerializeField] string loadedHash;
        [SerializeField] bool dirty;
        [SerializeField] string selectedNode;
        [SerializeField] string endpointA, endpointB, endpointC;
        [SerializeField] float diameter = .025f;
        [SerializeField] string newId = "node";
        [SerializeField] int anchorIndex;
        [SerializeField] Vector3 newPosition;
        Vector2 scroll;
        string message;
        bool showHardpoints, showLabels;
        VehicleVisualConfig vehicle;
        VehicleVisuals visuals;

        [MenuItem("BobDIL/Frame Editor")]
        public static void Open()
        {
            var window = GetWindow<FrameEditor>("BobDIL Frame");
            window.FocusVehicle();
            window.Show();
        }
        void FocusVehicle()
        {
            if (EditorApplication.isPlaying) return;
            if (visuals == null) visuals = FindAnyObjectByType<VehicleVisuals>();
            if (visuals == null) return;
            var scene = GetWindow<SceneView>();
            scene.LookAt(visuals.transform.position + Vector3.up*.15f,Quaternion.Euler(22,-35,0),1.9f);
            scene.Focus(); scene.Repaint();
        }
        void OnEnable()
        {
            minSize = new Vector2(480,640);
            saveChangesMessage = "Save the frame configuration before closing?";
            hasUnsavedChanges = dirty;
            SceneView.duringSceneGui += SceneGUI;
            Undo.undoRedoPerformed += UndoChanged;
            if (draft == null) Load();
        }
        void OnDisable()
        {
            SceneView.duringSceneGui -= SceneGUI;
            Undo.undoRedoPerformed -= UndoChanged;
            // Unsaved window edits never become the scene's runtime config.
            if (visuals != null) visuals.Rebuild();
        }
        public override void SaveChanges() { Save(); if (!dirty) base.SaveChanges(); }
        public override void DiscardChanges() { dirty=false; base.DiscardChanges(); }
        void UndoChanged() { hasUnsavedChanges=dirty; RefreshPreview(); Repaint(); }
        void Load()
        {
            try
            {
                vehicle = JsonUtility.FromJson<VehicleVisualConfig>(File.ReadAllText(ConfigDir + "/vehicle.json"));
                draft = JsonUtility.FromJson<FrameConfig>(File.ReadAllText(ConfigDir + "/frame.json"));
                draft.Validate(vehicle);
                loadedHash = Hash(File.ReadAllBytes(FramePath));
                if (loadedHash != draft.source_sha256)
                    throw new InvalidOperationException("Frame YAML changed externally. Use BobDIL → Import Frame YAML before editing.");
                dirty = false; hasUnsavedChanges=false; message = null;
                RefreshPreview();
            }
            catch (Exception error) { draft = null; message = error.Message; }
        }
        void RefreshPreview()
        {
            if (visuals == null) visuals = FindAnyObjectByType<VehicleVisuals>();
            if (visuals != null && draft != null && !EditorApplication.isPlaying) visuals.Rebuild(draft);
            SceneView.RepaintAll();
        }
        void Change(string label, Action action)
        {
            string before = JsonUtility.ToJson(draft);
            Undo.RecordObject(this, label);
            try
            {
                action(); draft.Validate(vehicle); dirty = true; hasUnsavedChanges=true; message = null;
                RefreshPreview();
            }
            catch (Exception error) { draft = JsonUtility.FromJson<FrameConfig>(before); message = error.Message; }
        }
        void OnGUI()
        {
            EditorGUILayout.LabelField("CONFIGURED CHASSIS", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Metres · X forward · Y left · Z up", EditorStyles.miniLabel);
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
            if (EditorApplication.isPlaying)
            {
                EditorGUILayout.HelpBox("Stop Play mode to edit the frame.", MessageType.Info); return;
            }
            if (draft == null)
            {
                if (GUILayout.Button("Load imported config")) Load(); return;
            }
            if (vehicle == null) vehicle = JsonUtility.FromJson<VehicleVisualConfig>(File.ReadAllText(ConfigDir + "/vehicle.json"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(dirty ? "Save frame *" : "Save frame")) Save();
            if (GUILayout.Button("Reload") && (!dirty || EditorUtility.DisplayDialog("Reload frame", "Discard unsaved frame edits?", "Reload", "Cancel"))) Load();
            if (GUILayout.Button("Show in Scene")) FocusVehicle();
            GUILayout.EndHorizontal();
            EditorGUILayout.LabelField($"{draft.nodes.Count} nodes · {draft.tubes.Count} tubes · {draft.panels.Count} panels", EditorStyles.boldLabel);
            if ((draft.kind == "spaceframe" ? draft.tubes.Count : draft.panels.Count) == 0)
                EditorGUILayout.HelpBox("No chassis surfaces are defined yet. Add connections below or use BobDIL → Import Frame YAML to load a frame config.", MessageType.Info);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField(vehicle.name, EditorStyles.wordWrappedMiniLabel);
            string name = EditorGUILayout.TextField("Frame name", draft.name);
            if (name != draft.name) Change("Rename frame", () => draft.name = name);
            int kind = EditorGUILayout.Popup("Chassis", draft.kind == "spaceframe" ? 0 : 1, new[] { "Spaceframe (tubes)", "Monocoque (panels)" });
            if ((kind == 0) != (draft.kind == "spaceframe")) Change("Change chassis type", () => draft.kind = kind == 0 ? "spaceframe" : "monocoque");
            EditorGUILayout.HelpBox("Vehicle hardpoints are read-only. Add frame nodes at a hardpoint or at XYZ coordinates. Click nodes in Scene view to select tube endpoints; drag a free node to move it.", MessageType.None);
            showHardpoints = EditorGUILayout.Toggle("Show all hardpoints", showHardpoints);
            showLabels = EditorGUILayout.Toggle("Node labels", showLabels);

            EditorGUILayout.Space(); EditorGUILayout.LabelField("Add node", EditorStyles.boldLabel);
            newId = EditorGUILayout.TextField("Unique name", newId);
            string[] hardpoints = new[] { "Independent position" }.Concat(vehicle.points.Select(p=>p.id)).ToArray();
            anchorIndex = Mathf.Clamp(anchorIndex, 0, hardpoints.Length-1);
            anchorIndex = EditorGUILayout.Popup("Location", anchorIndex, hardpoints);
            if (anchorIndex == 0) newPosition = EditorGUILayout.Vector3Field("XYZ (m)", newPosition);
            if (GUILayout.Button("Add node")) Change("Add frame node", () => {
                draft.nodes.Add(new FrameNode { id = newId.Trim(), hardpoint = anchorIndex == 0 ? null : hardpoints[anchorIndex],
                    position_m = anchorIndex == 0 ? new[] {newPosition.x,newPosition.y,newPosition.z} : null });
                selectedNode = newId.Trim();
            });
            if (draft.nodes.Count == 0)
            {
                EditorGUILayout.HelpBox("No frame nodes yet. Add a node to begin.", MessageType.Info);
                EditorGUILayout.EndScrollView(); return;
            }
            string[] ids = draft.nodes.Select(n=>n.id).ToArray();
            EditorGUILayout.Space(); EditorGUILayout.LabelField($"Nodes ({ids.Length})", EditorStyles.boldLabel);
            selectedNode = Pick("Selected", selectedNode, ids);
            var node = draft.nodes.First(n=>n.id == selectedNode);
            string renamed = EditorGUILayout.DelayedTextField("Name", node.id);
            if (renamed != node.id)
            {
                Change("Rename frame node", () => {
                    string old = node.id; node.id = renamed.Trim();
                    foreach (var tube in draft.tubes) { if (tube.a==old) tube.a=node.id; if(tube.b==old) tube.b=node.id; }
                    foreach (var panel in draft.panels) { if(panel.a==old) panel.a=node.id; if(panel.b==old) panel.b=node.id; if(panel.c==old) panel.c=node.id; }
                    selectedNode = node.id;
                });
                GUIUtility.ExitGUI();
            }
            int oldAnchor = string.IsNullOrEmpty(node.hardpoint) ? 0 : Array.IndexOf(hardpoints,node.hardpoint);
            int chosenAnchor = EditorGUILayout.Popup("Location", oldAnchor, hardpoints);
            if (chosenAnchor != oldAnchor)
            {
                Change("Change node anchor", () => {
                    Vector3 p = draft.Validate(vehicle)[node.id];
                    node.hardpoint = chosenAnchor == 0 ? null : hardpoints[chosenAnchor];
                    node.position_m = chosenAnchor == 0 ? ConfigGeometry.Modelica(p) : null;
                });
            }
            if (string.IsNullOrEmpty(node.hardpoint))
            {
                Vector3 p = new Vector3(node.position_m[0],node.position_m[1],node.position_m[2]);
                Vector3 next = EditorGUILayout.Vector3Field("XYZ (m)", p);
                if (next != p) Change("Move frame node", () => node.position_m = new[] {next.x,next.y,next.z});
            }
            else EditorGUILayout.LabelField(node.hardpoint, EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button("Remove selected node and its connections"))
            {
                Change("Remove frame node", () => {
                    draft.tubes.RemoveAll(t=>t.a==selectedNode || t.b==selectedNode);
                    draft.panels.RemoveAll(p=>p.a==selectedNode || p.b==selectedNode || p.c==selectedNode);
                    draft.nodes.RemoveAll(n=>n.id==selectedNode); selectedNode=null;
                });
                GUIUtility.ExitGUI();
            }
            EditorGUILayout.Space(); EditorGUILayout.LabelField("Connections", EditorStyles.boldLabel);
            endpointA = Pick("A", endpointA, ids); endpointB = Pick("B", endpointB, ids);
            if (draft.kind == "spaceframe")
            {
                diameter = EditorGUILayout.FloatField("Tube diameter (m)", diameter);
                if (GUILayout.Button("Add tube A → B")) Change("Add tube", () => draft.tubes.Add(new FrameTube {
                    id = Unique("tube",draft.tubes.Select(t=>t.id)), a=endpointA,b=endpointB,diameter_m=diameter }));
                EditorGUILayout.LabelField($"Tubes ({draft.tubes.Count})", EditorStyles.boldLabel);
                foreach (var tube in draft.tubes.ToArray())
                {
                    GUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(tube.a+" → "+tube.b, EditorStyles.wordWrappedMiniLabel);
                    float next = EditorGUILayout.DelayedFloatField(tube.diameter_m, GUILayout.Width(60));
                    if (next != tube.diameter_m) Change("Resize tube", () => tube.diameter_m=next);
                    if (GUILayout.Button("×",GUILayout.Width(24))) Change("Remove tube", () => draft.tubes.Remove(tube));
                    GUILayout.EndHorizontal();
                }
            }
            else
            {
                endpointC = Pick("C", endpointC, ids);
                if (GUILayout.Button("Add triangular panel A / B / C")) Change("Add panel", () => draft.panels.Add(new FramePanel {
                    id=Unique("panel",draft.panels.Select(p=>p.id)), a=endpointA,b=endpointB,c=endpointC }));
                EditorGUILayout.LabelField($"Panels ({draft.panels.Count})", EditorStyles.boldLabel);
                foreach (var panel in draft.panels.ToArray())
                {
                    GUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(panel.a+" / "+panel.b+" / "+panel.c, EditorStyles.wordWrappedMiniLabel);
                    if (GUILayout.Button("×",GUILayout.Width(24))) Change("Remove panel", () => draft.panels.Remove(panel));
                    GUILayout.EndHorizontal();
                }
            }
            EditorGUILayout.EndScrollView();
        }
        static string Pick(string label, string current, string[] ids) => ids[EditorGUILayout.Popup(label, Mathf.Max(0,Array.IndexOf(ids,current)),ids)];
        static string Unique(string prefix, IEnumerable<string> names)
        {
            var used = new HashSet<string>(names); int index=1;
            while (used.Contains(prefix+index)) index++;
            return prefix+index;
        }
        void SceneGUI(SceneView scene)
        {
            if (draft == null || vehicle == null || EditorApplication.isPlaying) return;
            if (visuals == null) visuals = FindAnyObjectByType<VehicleVisuals>();
            if (visuals == null) return;
            var positions = draft.Validate(vehicle);
            if (showHardpoints)
            {
                Handles.color = new Color(.2f,.8f,1,.5f);
                foreach (var point in vehicle.Hardpoints())
                {
                    Vector3 p = visuals.DesignToWorld(point.Value);
                    Handles.DotHandleCap(0,p,Quaternion.identity,HandleUtility.GetHandleSize(p)*.035f,EventType.Repaint);
                }
            }
            foreach (var node in draft.nodes)
            {
                Vector3 p = visuals.DesignToWorld(positions[node.id]);
                Handles.color = node.id == selectedNode ? Color.yellow : new Color(1,.45f,.12f);
                float size = HandleUtility.GetHandleSize(p)*.055f;
                if (Handles.Button(p,Quaternion.identity,size,size*1.3f,Handles.SphereHandleCap))
                {
                    selectedNode = node.id; endpointA = endpointB; endpointB = node.id; Repaint();
                }
                if (showLabels || node.id == selectedNode) Handles.Label(p+Vector3.up*size,node.id);
                if (node.id == selectedNode && string.IsNullOrEmpty(node.hardpoint))
                {
                    EditorGUI.BeginChangeCheck();
                    Vector3 moved = Handles.PositionHandle(p,visuals.transform.rotation);
                    if (EditorGUI.EndChangeCheck()) Change("Move frame node", () => node.position_m=ConfigGeometry.Modelica(visuals.WorldToDesign(moved)));
                }
            }
        }
        void Save()
        {
            try
            {
                draft.Validate(vehicle);
                if (Hash(File.ReadAllBytes(FramePath)) != loadedHash)
                    throw new IOException("Frame YAML changed externally. Import/reload it before saving to avoid overwriting those changes.");
                byte[] bytes = ExportYaml(draft);
                draft.source_sha256 = Hash(bytes);
                AtomicWrite(FramePath,bytes);
                AtomicWrite(ConfigDir+"/frame.json",Encoding.UTF8.GetBytes(JsonUtility.ToJson(draft,true)+"\n"));
                loadedHash = draft.source_sha256; dirty=false; hasUnsavedChanges=false; message="Saved " + FramePath;
                AssetDatabase.Refresh(); RefreshPreview();
            }
            catch (Exception error) { message=error.Message; }
        }
        internal static byte[] ExportYaml(FrameConfig frame) => FrameSerialization.ExportYaml(frame);
        internal static string Hash(byte[] bytes) => FrameSerialization.Hash(bytes);
        static void AtomicWrite(string path, byte[] bytes)
        {
            File.WriteAllBytes(path+".tmp",bytes);
            if (File.Exists(path)) File.Replace(path+".tmp",path,null); else File.Move(path+".tmp",path);
        }

        [MenuItem("BobDIL/Import Vehicle YAML")]
        public static void ImportVehicle()
        {
            string path = EditorUtility.OpenFilePanel("BobSim vehicle YAML",Path.GetFullPath("../BobSim"),"");
            if (!string.IsNullOrEmpty(path)) Import(path,null);
        }
        [MenuItem("BobDIL/Import Frame YAML")]
        public static void ImportFrame()
        {
            string path = EditorUtility.OpenFilePanel("BobDIL frame YAML",Path.GetFullPath(ConfigDir),"");
            if (!string.IsNullOrEmpty(path)) Import(null,path);
        }
        [MenuItem("BobDIL/Set YAML Import Python")]
        static void SetPython()
        {
            string path = EditorUtility.OpenFilePanel("Python with PyYAML installed",Path.GetFullPath("../BobSim/.venv/bin"),"");
            if (!string.IsNullOrEmpty(path)) EditorPrefs.SetString("BobDIL.YamlPython",path);
        }
        static string Arg(string s) => "\""+s.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";
        public static void Import(string vehiclePath, string framePath)
        {
            string temp = Path.Combine(Path.GetTempPath(),"bobdil-import-"+Guid.NewGuid().ToString("N"));
            try
            {
                if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before importing config.");
                foreach (var window in Resources.FindObjectsOfTypeAll<FrameEditor>())
                    if (window.dirty) throw new InvalidOperationException("Save or reload the unsaved frame in Frame Editor before importing.");
                Directory.CreateDirectory(temp);
                if (vehiclePath == null) File.Copy(ConfigDir+"/vehicle.json",Path.Combine(temp,"vehicle.json"));
                string python = EditorPrefs.GetString("BobDIL.YamlPython",Path.GetFullPath("../BobSim/.venv/bin/python"));
                if (!File.Exists(python)) throw new FileNotFoundException("Choose BobDIL → Set YAML Import Python (requires PyYAML).",python);
                string args = Arg(Path.GetFullPath("importers/import_visuals.py"))+" --output "+Arg(temp);
                if (vehiclePath != null) args += " --vehicle "+Arg(Path.GetFullPath(vehiclePath));
                args += " --frame "+Arg(Path.GetFullPath(framePath ?? FramePath));
                using (var process = Process.Start(new ProcessStartInfo(python,args) {
                    UseShellExecute=false, RedirectStandardOutput=true, RedirectStandardError=true, CreateNoWindow=true }))
                {
                    var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(15000)) { process.Kill(); throw new TimeoutException("YAML importer timed out."); }
                    if (process.ExitCode != 0) throw new InvalidOperationException(stderr.Result);
                    UnityEngine.Debug.Log(stdout.Result);
                }
                if (vehiclePath != null) AtomicWrite(ConfigDir+"/vehicle.json",File.ReadAllBytes(Path.Combine(temp,"vehicle.json")));
                AtomicWrite(ConfigDir+"/frame.json",File.ReadAllBytes(Path.Combine(temp,"frame.json")));
                if (framePath != null && Path.GetFullPath(framePath) != Path.GetFullPath(FramePath)) AtomicWrite(FramePath,File.ReadAllBytes(framePath));
                AssetDatabase.Refresh();
                foreach (var window in Resources.FindObjectsOfTypeAll<FrameEditor>()) window.Load();
                foreach (var visual in FindObjectsByType<VehicleVisuals>(FindObjectsSortMode.None)) visual.Rebuild();
            }
            catch (Exception error) { UnityEngine.Debug.LogError("BobDIL import: "+error.Message); EditorUtility.DisplayDialog("Config import failed",error.Message,"OK"); }
            finally { if (Directory.Exists(temp)) Directory.Delete(temp,true); }
        }
    }
}
