using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public static class LookValidation
    {
        static LookValidation()
        {
            EditorApplication.update+=()=> {
                const string request="build/look-check.request";
                if(!File.Exists(request)||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating) return;
                File.Delete(request);
                // Linear lighting is project-wide and is also used in player builds.
                if(PlayerSettings.colorSpace!=ColorSpace.Linear)
                {
                    PlayerSettings.colorSpace=ColorSpace.Linear;
                    AssetDatabase.SaveAssets();
                    File.WriteAllText(request,""); return;
                }
                Run();
            };
        }
        [MenuItem("BobDIL/Validate Presentation")]
        public static void Run()
        {
            const string output="build/look-check";
            Directory.CreateDirectory(output);
            GameObject sourceObject=null,cameraObject=null; FrameDesignPreview preview=null;
            var ambient=RenderSettings.ambientMode; var fog=RenderSettings.fog; int checks=0;
            Action<bool,string> require=(ok,message)=>{if(!ok) throw new Exception(message);checks++;};
            try
            {
                require(PlayerSettings.colorSpace==ColorSpace.Linear,"Presentation expects linear lighting.");
                require(Resources.Load<Shader>("BobDILAsphalt").isSupported,"Unsupported pavement shader.");
                require(Resources.Load<Shader>("BobDILFinish").isSupported,"Unsupported tonemapping shader.");
                sourceObject=new GameObject("Presentation fixture"); var source=sourceObject.AddComponent<VehicleVisuals>();
                source.vehicleConfig=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BobDIL/Config/vehicle.json");
                source.frameConfig=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BobDIL/Config/frame.json"); source.surfaceShader=Shader.Find("Standard"); source.Rebuild();
                require(source.LastError==null && source.AnimatedWheelCount==4,"Detailed vehicle failed to build.");
                require(source.GetComponentsInChildren<MeshFilter>().Length==28,"Detailed wheel surfaces missing.");
                cameraObject=new GameObject("Presentation fixture camera"); var camera=cameraObject.AddComponent<Camera>(); camera.enabled=false;
                int mask=camera.cullingMask; preview=new FrameDesignPreview(source,camera);
                foreach(string kind in new[]{"spaceframe","monocoque"})
                {
                    var frame=JsonUtility.FromJson<FrameConfig>(JsonUtility.ToJson(source.Frame)); frame.kind=kind;
                    preview.Rebuild(frame); preview.Prepare(1600,1000); preview.Render();
                    require(preview.Visuals.LastError==null,"Presentation lost config geometry: "+kind);
                    foreach(var renderer in preview.Visuals.GetComponentsInChildren<MeshRenderer>())
                        require(renderer.sharedMaterial.shader.isSupported && !ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader),"Unsupported or broken vehicle shader.");
                    Capture(preview.Texture,output+"/"+kind+".png");
                    require(RenderSettings.ambientMode==ambient && RenderSettings.fog==fog,"Preview render leaked scene lighting state.");
                }
                preview.Dispose(); preview=null;
                require(camera.cullingMask==mask,"Preview camera mask was not restored.");
                File.WriteAllText(output+"/result.txt",$"PASS: {checks} presentation checks; linear lighting, detailed wheels, both chassis types, supported materials and preview isolation.\n");
            }
            catch(Exception error) {File.WriteAllText(output+"/result.txt","FAIL: "+error);Debug.LogException(error);}
            finally
            {
                preview?.Dispose();
                if(sourceObject!=null) UnityEngine.Object.DestroyImmediate(sourceObject);
                if(cameraObject!=null) UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }
        static void Capture(RenderTexture texture,string path)
        {
            var previous=RenderTexture.active;
            var pixels=new Texture2D(texture.width,texture.height,TextureFormat.RGB24,false);
            try {RenderTexture.active=texture;pixels.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);pixels.Apply();
                File.WriteAllBytes(path,pixels.EncodeToPNG());}
            finally {RenderTexture.active=previous;UnityEngine.Object.DestroyImmediate(pixels);}
        }
    }
}
