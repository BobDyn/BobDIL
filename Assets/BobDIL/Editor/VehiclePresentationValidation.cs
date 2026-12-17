using System;
using System.IO;
using UnityEditor;
using UnityEngine;
namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public static class VehiclePresentationValidation
    {
        static VehiclePresentationValidation(){EditorApplication.update+=()=>{
            const string request="build/bodywork-check.request";
            if(!File.Exists(request)||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
            File.Delete(request);Run();
        };}
        [MenuItem("BobDIL/Validate Practice Presentation")]
        public static void Run()
        {
            const string output="build/bodywork-check";Directory.CreateDirectory(output);int checks=0;
            GameObject source=null,cameraObject=null,hiddenLight=null;FrameDesignPreview preview=null;
            void Require(bool pass,string message){if(!pass)throw new Exception(message);checks++;}
            try
            {
                foreach(string name in new[]{"BobDILCarbon","BobDILBodyLettering"})
                {var shader=Resources.Load<Shader>(name);Require(shader!=null&&shader.isSupported&&!ShaderUtil.ShaderHasError(shader),"Invalid shader: "+name);}
                source=new GameObject("Practice visual check");var visual=source.AddComponent<VehicleVisuals>();
                visual.vehicleConfig=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BobDIL/Config/vehicle.json");
                visual.frameConfig=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BobDIL/Config/frame.json");visual.surfaceShader=Shader.Find("Standard");visual.Rebuild();
                Require(visual.LastError==null&&visual.HasPresentation,"Presentation build failed: "+visual.LastError);
                Require(visual.AnimatedWheelCount==4,"Presentation changed wheel animation.");
                Require(visual.Presentation.TriangleCount<30000,"Presentation exceeds its geometry budget.");
                Require(visual.Presentation.GetComponentsInChildren<Collider>().Length==0&&visual.Presentation.GetComponentsInChildren<Rigidbody>().Length==0,"Cosmetic assembly introduced dynamics.");
                var steering=visual.Presentation.transform.Find("Configured steering wheel");var initial=steering.localRotation;
                var shaft=steering.forward;Require(shaft.y<0,"Steering column should slope downward toward the rack.");
                visual.SetDriverSteering(.4f);Require(Vector3.Angle(shaft,steering.forward)<.01f,"Steering animation changed the column axis.");Require(Quaternion.Angle(initial,steering.localRotation)>20,"Configured wheel did not follow steering.");visual.SetDriverSteering(0);
                string frame=JsonUtility.ToJson(visual.Frame),vehicle=JsonUtility.ToJson(visual.Vehicle);
                visual.SetBodyworkVisible(false);Require(!visual.Presentation.gameObject.activeSelf,"Bodywork does not hide for frame editing.");
                visual.Rebuild();Require(!visual.Presentation.gameObject.activeSelf,"Rebuild discarded the designer's visibility choice.");
                visual.SetBodyworkVisible(true);Require(frame==JsonUtility.ToJson(visual.Frame)&&vehicle==JsonUtility.ToJson(visual.Vehicle),"Presentation changed the source geometry.");
                cameraObject=new GameObject("Practice validation camera");var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;
                hiddenLight=new GameObject("Unrelated hidden editor light"){hideFlags=HideFlags.HideAndDontSave};
                var fixture=hiddenLight.AddComponent<Light>();fixture.type=LightType.Directional;fixture.intensity=5;fixture.cullingMask=1<<31;
                var sceneSun=RenderSettings.sun;
                preview=new FrameDesignPreview(visual,camera);preview.SetView(new Vector3(10,215,0));preview.Prepare(1600,1000);
                bool isolated=false;Camera.CameraCallback check=c=>{if(c==preview.Camera)isolated=!fixture.enabled;};
                Camera.onPreRender+=check;
                try{preview.Render();}finally{Camera.onPreRender-=check;}
                Require(isolated,"Hidden editor lights leaked into the preview render.");
                Capture(preview.Texture,output+"/front.png");
                Require(fixture.enabled&&fixture.intensity==5&&RenderSettings.sun==sceneSun,$"Preview restore failed: fixture enabled={fixture.enabled}, intensity={fixture.intensity}; scene sun before={sceneSun}, after={RenderSettings.sun}.");
                Require(!preview.RenderIfChanged(),"Static complete-car preview does not cache.");
                preview.SetView(new Vector3(10,35,0));preview.Prepare(1600,1000);preview.Render();Capture(preview.Texture,output+"/rear.png");
                preview.SetView(new Vector3(3,90,0));preview.Prepare(1600,1000);preview.Render();Capture(preview.Texture,output+"/side.png");
                preview.SetView(new Vector3(55,180,0));preview.Prepare(1600,1000);preview.Render();Capture(preview.Texture,output+"/interior.png");
                preview.SetBodyworkVisible(false);preview.Prepare(1600,1000);Require(preview.RenderIfChanged(),"Frame-only preview did not invalidate its cache.");Capture(preview.Texture,output+"/frame.png");
                preview.SetBodyworkVisible(true);preview.Camera.fieldOfView=70;preview.Camera.transform.SetPositionAndRotation(new Vector3(0,.48f,-.18f),Quaternion.Euler(3,0,0));preview.Render();Capture(preview.Texture,output+"/cockpit.png");
                File.WriteAllText(output+"/render-settings.txt",$"Sun direction: {OutdoorMaterials.SunDirection}\nGPU: {SystemInfo.graphicsDeviceName}\nShadows supported: {SystemInfo.supportsShadows}\nQuality: {QualitySettings.names[QualitySettings.GetQualityLevel()]}\nShadows: {QualitySettings.shadows}\nShadow distance: {QualitySettings.shadowDistance}\nAdded triangles: {visual.Presentation.TriangleCount}\n");
                File.WriteAllText(output+"/result.txt",$"PASS: {checks} checks; shader support, cosmetic-only geometry, steering animation, source preservation, frame visibility and cached preview.\n");
            }
            catch(Exception e){File.WriteAllText(output+"/result.txt","FAIL: "+e);Debug.LogException(e);}
            finally{preview?.Dispose();if(hiddenLight!=null)UnityEngine.Object.DestroyImmediate(hiddenLight);if(source!=null)UnityEngine.Object.DestroyImmediate(source);if(cameraObject!=null)UnityEngine.Object.DestroyImmediate(cameraObject);}
        }
        static void Capture(RenderTexture texture,string path)
        {
            var old=RenderTexture.active;var pixels=new Texture2D(texture.width,texture.height,TextureFormat.RGB24,false);
            try{RenderTexture.active=texture;pixels.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);pixels.Apply();File.WriteAllBytes(path,pixels.EncodeToPNG());}
            finally{RenderTexture.active=old;UnityEngine.Object.DestroyImmediate(pixels);}
        }
    }
}
