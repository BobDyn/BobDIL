using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BobDIL.Editor
{
    // Runs in the real Editor, including mesh generation and native FMU reference binding.
    [InitializeOnLoad]
    public static class VisualValidation
    {
        const string Output = "build/visual-check";
        static VisualValidation()
        {
            EditorApplication.delayCall += () => {
                const string request = "build/validate-visuals.request";
                if (!File.Exists(request) || EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying) return;
                File.Delete(request); Run(); FrameEditor.Open();
            };
        }
        [MenuItem("BobDIL/Validate Config Visuals")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            Directory.CreateDirectory(Output);
            var root = new GameObject("Visual validation fixture") { hideFlags = HideFlags.HideAndDontSave };
            var cameraObject = new GameObject("Validation camera") { hideFlags = HideFlags.HideAndDontSave };
            TextAsset fixtureAsset = null;
            try
            {
                var visual = root.AddComponent<VehicleVisuals>();
                visual.vehicleConfig = AssetDatabase.LoadAssetAtPath<TextAsset>(FrameEditor.ConfigDir+"/vehicle.json");
                visual.frameConfig = AssetDatabase.LoadAssetAtPath<TextAsset>(FrameEditor.ConfigDir+"/frame.json");
                visual.surfaceShader = Shader.Find("Standard");
                visual.Rebuild();
                Require(visual.LastError == null && visual.Vehicle != null,"Default config failed to build.");
                var fixture = new FrameConfig { name="Validation \"fixture\" — only\nNot vehicle geometry" };
                string[] names = { "a", "b", "c", "d" };
                string[] anchors = {
                    "front.left.suspension.lower_fore_i_m", "front.right.suspension.lower_fore_i_m",
                    "rear.left.suspension.lower_aft_i_m", "rear.right.suspension.lower_aft_i_m" };
                for (int i=0;i<4;i++) fixture.nodes.Add(new FrameNode {id=names[i],hardpoint=anchors[i]});
                fixture.nodes.Add(new FrameNode {id="e",position_m=new[] {-.9f,.28f,.65f}});
                fixture.nodes.Add(new FrameNode {id="f",position_m=new[] {-.9f,-.28f,.65f}});
                string[,] edges = { {"a","b"},{"a","c"},{"b","d"},{"c","d"},{"a","e"},{"c","e"},{"b","f"},{"d","f"},{"e","f"} };
                for (int i=0;i<edges.GetLength(0);i++) fixture.tubes.Add(new FrameTube { id="tube"+i,a=edges[i,0],b=edges[i,1],diameter_m=.025f });
                fixture.panels.Add(new FramePanel {id="floor1",a="a",b="b",c="c"});
                fixture.panels.Add(new FramePanel {id="floor2",a="b",b="d",c="c"});
                fixture.panels.Add(new FramePanel {id="left",a="a",b="c",c="e"});
                fixture.panels.Add(new FramePanel {id="right",a="b",b="f",c="d"});
                fixture.Validate(visual.Vehicle);
                File.WriteAllBytes(Output+"/frame-roundtrip.yaml",FrameEditor.ExportYaml(fixture));
                File.WriteAllText(Output+"/frame-roundtrip.json",JsonUtility.ToJson(fixture,true));
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled=false; camera.cullingMask=1<<31;
                camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.085f,.12f,.16f);
                camera.fieldOfView=35; camera.nearClipPlane=.01f;
                foreach (string kind in new[] {"spaceframe","monocoque"})
                {
                    fixture.kind=kind;
                    // Exercise serialization/deserialization, not only in-memory preview.
                    fixtureAsset = new TextAsset(JsonUtility.ToJson(fixture));
                    visual.frameConfig=fixtureAsset; visual.Rebuild();
                    Require(visual.LastError==null,"Fixture build failed: "+visual.LastError);
                    root.transform.position=visual.Origin;
                    foreach (var child in root.GetComponentsInChildren<Transform>()) child.gameObject.layer=31;
                    var meshes = root.GetComponentsInChildren<MeshFilter>();
                    Require(meshes.Length==28 && visual.AnimatedWheelCount==4,"Expected four detailed animated wheels and four chassis/suspension surfaces.");
                    foreach (var filter in meshes)
                    {
                        Require(filter.sharedMesh.vertexCount>0,"Empty mesh.");
                        foreach (var p in filter.sharedMesh.vertices)
                            Require(ConfigGeometry.Finite(p.x)&&ConfigGeometry.Finite(p.y)&&ConfigGeometry.Finite(p.z),"Invalid mesh vertex.");
                    }
                    Vector3 focus=visual.Origin+Vector3.up*.06f;
                    camera.transform.position=focus+new Vector3(2.6f,1.65f,2.7f); camera.transform.LookAt(focus);
                    Render(camera,Output+"/"+kind+"-fixture.png");
                    UnityEngine.Object.DestroyImmediate(fixtureAsset); fixtureAsset=null;
                }
                // Confirm that the extra runtime binding exists in the actual staged FMU.
                using (var fmu = new FmuSession(Path.Combine(Application.streamingAssetsPath,"VehicleFMU")))
                {
                    uint[] refs = Enumerable.Range(1,3).Select(i=>fmu.ResolveReal("chassis.chassisReferencePosition["+i+"]")).ToArray();
                    fmu.Initialize(); var position=new double[3]; fmu.GetReal(refs,position);
                    Require(position.All(v=>!double.IsNaN(v)&&!double.IsInfinity(v)),"Invalid FMU reference position.");
                    File.WriteAllText(Output+"/fmu-reference.txt",string.Join(", ",position.Select(v=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture))));
                }
                File.WriteAllText(Output+"/result.txt","PASS: config validation, both mesh modes, YAML export, FMU reference binding.\n");
                Debug.Log("BobDIL visual validation passed. Artifacts: "+Path.GetFullPath(Output));
            }
            catch (Exception error)
            {
                File.WriteAllText(Output+"/result.txt","FAIL: "+error); Debug.LogException(error);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(cameraObject);
                if (fixtureAsset != null) UnityEngine.Object.DestroyImmediate(fixtureAsset);
            }
        }
        static void Require(bool condition,string message) { if(!condition) throw new InvalidOperationException(message); }
        static void Render(Camera camera,string path)
        {
            var target = new RenderTexture(1200,800,24); target.antiAliasing=4;
            var pixels = new Texture2D(1200,800,TextureFormat.RGB24,false);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture=target; camera.Render(); RenderTexture.active=target;
                pixels.ReadPixels(new Rect(0,0,1200,800),0,0); pixels.Apply();
                File.WriteAllBytes(path,pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=null; RenderTexture.active=previous;
                UnityEngine.Object.DestroyImmediate(pixels); target.Release(); UnityEngine.Object.DestroyImmediate(target);
            }
        }
    }
}
