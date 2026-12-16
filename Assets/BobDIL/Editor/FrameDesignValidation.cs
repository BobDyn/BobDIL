using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public static class FrameDesignValidation
    {
        const string Output="build/frame-design-check";
        static int checks;
        static FrameDesignValidation()
        {
            EditorApplication.update+=()=> {
                const string request="build/frame-design-check.request";
                if(!File.Exists(request) || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                File.Delete(request); Run();
            };
        }
        static void Require(bool value,string message) { if(!value) throw new Exception(message); checks++; }
        static void Reject(Action action,string message) { bool rejected=false; try { action(); } catch(ArgumentException) { rejected=true; } Require(rejected,message); }
        [MenuItem("BobDIL/Validate Frame Designer")]
        public static void Run()
        {
            checks=0; Directory.CreateDirectory(Output);
            string temp=Path.Combine(Path.GetTempPath(),"bobdil-design-"+Guid.NewGuid().ToString("N"));
            GameObject sourceObject=null,cameraObject=null; FrameDesignPreview preview=null;
            try
            {
                var vehicleAsset=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BobDIL/Config/vehicle.json");
                var vehicle=JsonUtility.FromJson<VehicleVisualConfig>(vehicleAsset.text);
                var doc=new FrameDesignDocument(vehicle,new FrameConfig());
                string h1=vehicle.points[0].id,h2=vehicle.points.First(p=>Vector3.Distance(ConfigGeometry.Point(p.position_m),doc.Hardpoints[h1])>.01f).id;
                doc.Connect(new[] {"h:"+h1,"h:"+h2},.025f);
                Require(doc.Frame.nodes.Count==2 && doc.Frame.tubes.Count==1 && doc.Frame.nodes.All(n=>n.hardpoint!=null),"Hardpoint clicks did not create linked nodes.");
                string before=JsonUtility.ToJson(doc.Frame);
                Reject(()=>doc.Connect(new[] {"h:"+h2,"h:"+h1},.025f),"Duplicate edge was accepted.");
                Require(JsonUtility.ToJson(doc.Frame)==before,"Failed edge modified the draft.");
                var empty=new FrameDesignDocument(vehicle,new FrameConfig());
                Reject(()=>empty.Connect(new[] {"h:"+h1,"h:"+h1},.025f),"Zero-length edge accepted.");
                Require(empty.Frame.nodes.Count==0,"Failed connection left orphan nodes.");
                FrameDesignSheet.Paste(empty,0,0,"Node\tX\tY\tZ\nA\t0\t0\t0\nB\t1\t0\t0\nC\t0\t1\t0");
                Require(empty.Frame.nodes.Count==3 && empty.Positions["B"]==Vector3.forward && empty.Positions["C"]==Vector3.left,"Paste lost coordinate convention.");
                empty.Connect(new[] {"n:A","n:B"},.025f);
                FrameDesignSheet.SetCell(empty,0,0,"renamed");
                Require(empty.Frame.tubes[0].a=="renamed","Cell rename broke a connection.");
                empty.Undo(); Require(empty.Frame.nodes[0].id=="A" && empty.Frame.tubes[0].a=="A","Rename undo failed.");
                empty.Redo(); Require(empty.Frame.tubes[0].a=="renamed","Redo failed.");
                before=JsonUtility.ToJson(empty.Frame);
                Reject(()=>FrameDesignSheet.Paste(empty,0,2,"1\t2\t3\nNaN\t4\t5"),"Non-finite paste was accepted.");
                Require(JsonUtility.ToJson(empty.Frame)==before,"Invalid paste partially applied.");
                Reject(()=>FrameDesignSheet.SetCell(empty,1,0,"renamed"),"Duplicate node id was accepted.");
                FrameDesignSheet.Paste(empty,3,0,"\"new, node\",2,3,4");
                Require(empty.Frame.nodes[3].id=="new, node" && empty.Positions["new, node"]==new Vector3(-3,4,2),"Quoted CSV import failed.");
                FrameDesignSheet.Paste(empty,4,0,"| Name | X | Y | Z |\n|---|---:|---:|---:|\n| md | 5 | 6 | 7 |");
                Require(empty.Frame.nodes[4].id=="md","Markdown paste failed.");
                FrameDesignSheet.Paste(empty,5,0,"8\t9\t10\n11\t12\t13");
                Require(empty.Frame.nodes.Count==7 && empty.Frame.nodes[5].position_m[0]==8,"XYZ block did not append generated ids.");
                FrameDesignSheet.Paste(empty,7,0,"id;x;y;z\nsemi;1;2;3");
                Require(empty.Frame.nodes[7].id=="semi","Semicolon CSV failed.");
                Reject(()=>FrameDesignSheet.SetCell(doc,0,2,"999"),"A cell edit moved a linked hardpoint.");
                var anchoredPosition=doc.Positions[doc.Frame.nodes[0].id];
                FrameDesignSheet.SetCell(doc,0,1,"");
                Require(doc.Frame.nodes[0].hardpoint==null && doc.Positions[doc.Frame.nodes[0].id]==anchoredPosition,"Detaching changed position.");
                doc.AddNode("copied","n:"+doc.Frame.nodes[0].id,Vector3.zero);
                Require(doc.Positions["copied"]==anchoredPosition,"Frame-node position copy failed.");
                doc.AddNode("linked","h:"+h1,Vector3.zero);
                Require(doc.Frame.nodes.Last().hardpoint==h1,"Hardpoint reference was flattened.");
                empty.Edit(f=>f.kind="monocoque");
                empty.Connect(new[] {"n:renamed","n:B","n:C"},.025f);
                Require(empty.Frame.panels.Count==1,"Three-point panel failed.");
                empty.RemoveNode("B");
                Require(empty.Frame.panels.Count==0 && empty.Frame.tubes.Count==0,"Removing a node left broken connections.");
                empty.Undo(); Require(empty.Frame.panels.Count==1 && empty.Frame.tubes.Count==1,"Remove undo failed.");
                Require(empty.Frame.finish=="steel","New frames must default to clean steel.");
                empty.Edit(f=>{f.finish="powder_coat";f.powder_color="#123F2B";});
                empty.Undo();Require(empty.Frame.finish=="steel","Finish undo failed.");
                empty.Redo();Require(empty.Frame.powder_color=="#123F2B" && empty.Frame.finish=="powder_coat","Finish redo failed.");
                Reject(()=>empty.Edit(f=>f.powder_color="#GG0000"),"Invalid coat was accepted.");
                Require(empty.Frame.powder_color=="#123F2B","Invalid coat modified the draft.");
                FrameDesignStore.Save(temp,empty,null);
                var loaded=FrameDesignStore.Load(temp,vehicle);
                Require(!empty.Dirty && loaded.nodes.Count==empty.Frame.nodes.Count && loaded.panels.Count==1,"Save/reload failed.");
                Require(loaded.finish=="powder_coat" && loaded.powder_color=="#123F2B","Finish did not survive save/load.");
                Require(File.ReadAllText(Path.Combine(temp,"frame.yaml")).Contains("#123F2B"),"YAML lost powder coat.");
                string version=FrameDesignStore.Version(temp);
                File.AppendAllText(Path.Combine(temp,"frame.json"),"\n");
                bool conflict=false; try { FrameDesignStore.Save(temp,empty,version); } catch(IOException) { conflict=true; }
                Require(conflict,"External save conflict was overwritten.");
                File.Copy(Path.Combine(temp,"frame.yaml"),Output+"/frame.yaml",true);
                File.Copy(Path.Combine(temp,"frame.json"),Output+"/frame.json",true);
                sourceObject=new GameObject("Design validation vehicle");
                var source=sourceObject.AddComponent<VehicleVisuals>(); source.vehicleConfig=vehicleAsset;
                source.frameConfig=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BobDIL/Config/frame.json"); source.surfaceShader=Shader.Find("Standard"); source.Rebuild();
                cameraObject=new GameObject("Design validation main camera"); var camera=cameraObject.AddComponent<Camera>(); camera.enabled=false;
                int mask=camera.cullingMask;
                preview=new FrameDesignPreview(source,camera); preview.Prepare(900,600); preview.Render();
                Require(preview.Visuals.LastError==null && preview.Texture.IsCreated() && (camera.cullingMask&(1<<31))==0,"Preview isolation failed.");
                Require(!preview.RenderIfChanged(),"Idle preview rendered the campus again.");
                preview.Prepare(900,600);
                Require(!preview.RenderIfChanged(),"Unchanged layout invalidated the cached preview.");
                preview.Rebuild(source.Frame);
                Require(preview.RenderIfChanged(),"Vehicle edit did not refresh the cached preview.");
                Require(!preview.RenderIfChanged(),"Edited preview did not return to idle.");
                var initial=preview.Rotation;
                preview.BeginOrbit(new Vector2(.5f,.5f)); preview.Orbit(new Vector2(.5f,.5f));
                Require(Quaternion.Angle(initial,preview.Rotation)<.01f,"Surface grab jumped on mouse down.");
                preview.Orbit(new Vector2(.6f,.55f)); var moved=preview.Rotation;
                Require(Quaternion.Angle(initial,moved)>1,"Trackball drag did not rotate.");
                preview.Orbit(new Vector2(.6f,.55f));
                Require(Quaternion.Angle(moved,preview.Rotation)<.01f,"Stationary drag accumulated rotation.");
                preview.Orbit(new Vector2(.5f,.5f));
                Require(Quaternion.Angle(initial,preview.Rotation)<.01f,"Returning to grab point did not restore orientation.");
                // Find a real visible mesh hit and check that its projection remains fixed while orbiting around it.
                bool picked=false; Vector3 surface=Vector3.zero; Vector2 cursor=Vector2.zero;
                for(int y=35;y<=65 && !picked;y+=2)
                    for(int x=35;x<=65 && !picked;x+=2)
                    { cursor=new Vector2(x/100f,y/100f); picked=preview.TryPickSurface(cursor,out surface); }
                Require(picked,"No visible mesh could be grabbed.");
                preview.BeginOrbit(cursor); var target=cursor+new Vector2(.002f,.002f); preview.Orbit(target); preview.Prepare(900,600);
                Vector3 projected=preview.Camera.WorldToViewportPoint(surface);
                Require(Vector2.Distance(new Vector2(projected.x,projected.y),cursor)<.001f,"Clicked orbit pivot moved on screen.");
                Require(Vector3.Distance(preview.OrbitPivot,surface)<.0001f,"Orbit did not use the clicked surface coordinate.");
                float pivotDistance=Vector3.Distance(preview.Camera.transform.position,surface);
                preview.Orbit(cursor+new Vector2(.15f,.1f));preview.Prepare(900,600);
                Require(Mathf.Abs(Vector3.Distance(preview.Camera.transform.position,surface)-pivotDistance)<.001f,"Orbit changed distance to clicked pivot.");
                projected=preview.Camera.WorldToViewportPoint(surface);
                Require(Vector2.Distance(new Vector2(projected.x,projected.y),cursor)<.001f,"Pivot drifted during a larger drag.");
                preview.BeginOrbit(new Vector2(0,0)); preview.Orbit(new Vector2(1,1));
                Require(ConfigGeometry.Finite(preview.Rotation.x) && ConfigGeometry.Finite(preview.Rotation.w),"Off-surface drag produced invalid rotation.");
                var previous=RenderTexture.active; RenderTexture.active=preview.Texture;
                var image=new Texture2D(900,600,TextureFormat.RGB24,false); image.ReadPixels(new Rect(0,0,900,600),0,0); image.Apply();
                File.WriteAllBytes(Output+"/preview.png",image.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(image); RenderTexture.active=previous;
                preview.Dispose(); preview=null;
                Require(camera.cullingMask==mask,"Preview did not restore camera mask.");
                File.WriteAllText(Output+"/result.txt",$"PASS: {checks} checks. Linked hardpoints, transactional connections, XYZ/CSV/TSV/Markdown paste, renaming, invalid paste rollback, undo/redo, panels, removal, persistence, conflict protection, surface-grab orbit, and isolated preview.\n");
                Debug.Log("BobDIL frame designer passed: "+checks+" checks.");
            }
            catch(Exception error) { File.WriteAllText(Output+"/result.txt","FAIL: "+error); Debug.LogException(error); }
            finally
            {
                preview?.Dispose();
                if(sourceObject!=null) UnityEngine.Object.DestroyImmediate(sourceObject);
                if(cameraObject!=null) UnityEngine.Object.DestroyImmediate(cameraObject);
                if(Directory.Exists(temp)) Directory.Delete(temp,true);
            }
        }
    }
}
