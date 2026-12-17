using System;
using System.IO;
using UnityEditor;
using UnityEngine;
namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public static class LotValidation
    {
        static LotValidation(){EditorApplication.update+=()=>{
            const string request="build/lot-check.request";
            if(!File.Exists(request)||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
            if(EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.isPlaying=false;return;}
            File.Delete(request);Run();
        };}
        // Remove the obsolete, unsaved stage left by the earlier editor hot reload.
        [InitializeOnLoadMethod]
        static void RemoveLegacyStage(){EditorApplication.delayCall+=()=>{
            foreach(var renderer in Resources.FindObjectsOfTypeAll<MeshRenderer>())
                if(renderer.name=="Studio floor" && renderer.gameObject.layer==31 && renderer.gameObject.hideFlags==HideFlags.HideAndDontSave
                    && renderer.sharedMaterial!=null && renderer.sharedMaterial.shader.name=="BobDIL/Studio Floor")
                    UnityEngine.Object.DestroyImmediate(renderer.gameObject);
        };}
        [MenuItem("BobDIL/Validate Test Lot")]
        public static void Run()
        {
            int checks=0;const string output="build/lot-check";Directory.CreateDirectory(output);
            GameObject obj=null,sourceObject=null,cameraObject=null;FrameDesignPreview preview=null;
            void Require(bool value,string message){if(!value)throw new Exception(message);checks++;}
            try
            {
                var sceneReport=new System.Text.StringBuilder();
                foreach(var renderer in Resources.FindObjectsOfTypeAll<MeshRenderer>())
                    if(renderer.gameObject.layer==31)sceneReport.AppendLine(renderer.name+" | "+renderer.transform.position+" | "+renderer.sharedMaterial?.shader?.name);
                File.WriteAllText(output+"/existing-preview-objects.txt",sceneReport.ToString());
                foreach(string shader in new[]{"BobDILAsphalt","BobDILCannabis","BobDILDaySky"})
                    Require(Resources.Load<Shader>(shader).isSupported && !ShaderUtil.ShaderHasError(Resources.Load<Shader>(shader)),"Unsupported shader: "+shader);
                var leafTexture=Resources.Load<Texture2D>("Environment/Cannabis/fan_leaf");
                Require(leafTexture!=null,"Missing cannabis leaf texture.");
                var leafImporter=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(leafTexture));
                Require(leafImporter.DoesSourceTextureHaveAlpha() && leafImporter.mipMapsPreserveCoverage,"Leaf silhouettes lose alpha at distance.");
                for(int variant=0;variant<3;variant++)
                {
                    CannabisPlantMesh.Build(810+variant,false,out Mesh stems,out Mesh leaves);
                    CannabisPlantMesh.Build(810+variant,true,out Mesh farStems,out Mesh farLeaves);
                    try
                    {
                        Require(leaves.bounds.size.y>2 && leaves.bounds.size.y<4,"Plant height outside intended range.");
                        Require(leaves.uv.Length==leaves.vertexCount,"Missing leaf texture coordinates.");
                        Require(farLeaves.triangles.Length<leaves.triangles.Length/2,"Distant foliage did not reduce geometry.");
                        Require(Vector3.Distance(leaves.bounds.center,farLeaves.bounds.center)<.05f && Vector3.Distance(leaves.bounds.size,farLeaves.bounds.size)<.1f,"LOD changes the plant silhouette.");
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(stems);UnityEngine.Object.DestroyImmediate(leaves);
                        UnityEngine.Object.DestroyImmediate(farStems);UnityEngine.Object.DestroyImmediate(farLeaves);
                    }
                }
                Require(OutdoorMaterials.Panorama!=null && OutdoorMaterials.Panorama.isReadable,"HDR panorama is unavailable for reflections.");
                Require(OutdoorMaterials.SunDirection.y>0,"Sun alignment is below the horizon.");
                var activeTrack=UnityEngine.Object.FindAnyObjectByType<PracticeTrack>();
                if(activeTrack!=null && activeTrack.HasCones) {
                    activeTrack.Build();
                    if(activeTrack.Config.environment=="michigan")
                    {
                        var lotBounds=activeTrack.Lot.Bounds;
                        Require(activeTrack.Lot.Course==null && activeTrack.Lot.TireStacks==0 && activeTrack.Lot.PlantCount==0,
                            "Michigan requires open runoff between the cones and the perimeter wall.");
                        foreach(string name in new[]{"MichiganPaving","MichiganWire","MichiganWear","MichiganLettering"})
                        {
                            var shader=Resources.Load<Shader>(name);
                            Require(shader!=null && shader.isSupported && !ShaderUtil.ShaderHasError(shader),"Invalid shader "+name);
                        }
                        Require(activeTrack.Lot.transform.Find("Endurance apron")!=null,"Missing apron");
                        Require(activeTrack.Lot.TryContact(lotBounds.max,Vector3.one,out _),"Missing perimeter contact");
                        var samples=activeTrack.Config.IndependentMarkers
                            ? new[]{activeTrack.Config.guide}
                            : new[]{activeTrack.Config.boundary1,activeTrack.Config.boundary2};
                        foreach(var side in samples)
                            foreach(var sample in side)
                                Require(!activeTrack.Lot.TryContact(TrackConfig.World(sample),new Vector3(20,0,20),out _),
                                    "Fence too close to the Michigan cone corridor.");
                    }
                    else Require(activeTrack.Lot.Course!=null,"Course still uses rectangular barriers.");
                    float DistanceToBoundary(Vector3 p,Vector2[] boundary)
                    {
                        p.y=0; // Clearance is horizontal; rendered tires follow campus elevation.
                        float nearest=float.PositiveInfinity;
                        for(int i=0;i<boundary.Length;i++)
                        {
                            Vector3 a=TrackConfig.World(boundary[i]),d=TrackConfig.World(boundary[(i+1)%boundary.Length])-a;
                            float t=Mathf.Clamp01(Vector3.Dot(p-a,d)/d.sqrMagnitude);
                            nearest=Mathf.Min(nearest,(p-a-d*t).sqrMagnitude);
                        }
                        return Mathf.Sqrt(nearest);
                    }
                    if(activeTrack.Config.IndependentMarkers)
                    {
                        foreach(var marker in activeTrack.Config.markers)
                            Require(!activeTrack.Lot.TryContact(TrackConfig.World(marker.position),Vector3.one*.15f,out _),"Course barrier clips a marker.");
                    }
                    else
                    {
                        foreach(var tire in activeTrack.Lot.TirePositions)
                        {
                            float gap=Mathf.Min(DistanceToBoundary(tire,activeTrack.Config.boundary1),DistanceToBoundary(tire,activeTrack.Config.boundary2))-CoursePerimeter.TireRadius;
                            Require(gap>.89f && gap<.95f,"Tire barrier is not three feet from the course: "+gap);
                        }

                        foreach(var cone in activeTrack.Config.cones1)Require(!activeTrack.Lot.TryContact(TrackConfig.World(cone),Vector3.one*.15f,out _),"Course barrier clips a cone.");
                        foreach(var cone in activeTrack.Config.cones2)Require(!activeTrack.Lot.TryContact(TrackConfig.World(cone),Vector3.one*.15f,out _),"Course barrier clips a cone.");
                    }
                }
                var outer=new[]{new Vector3(-10,0,-10),new Vector3(-10,0,10),new Vector3(10,0,10),new Vector3(10,0,-10)};
                var inner=new[]{new Vector3(-6,0,-6),new Vector3(-6,0,6),new Vector3(6,0,6),new Vector3(6,0,-6)};
                var ring=new CoursePerimeter(outer,inner);
                Require(!ring.TryContact(new Vector3(8,0,0),Vector3.one*.3f,out _),"Course centerline has false barrier contact.");
                Require(ring.TryContact(new Vector3(50,2,0),Vector3.one*.3f,out var outerHit) && outerHit.position.x<11 && outerHit.position.y==2 && outerHit.normal.x<-.99f,"Outer course barrier did not contain an overshoot.");
                Require(ring.TryContact(new Vector3(0,2,0),Vector3.one*.3f,out var innerHit) && innerHit.position.magnitude>5 && innerHit.position.y==2,"Inner island did not contain an overshoot.");
                obj=new GameObject("Lot check"){layer=31};var lot=obj.AddComponent<TestLotEnvironment>();
                lot.Build(new Bounds(Vector3.zero,new Vector3(64,0,80)));
                Require(lot.Campus.Map==null && lot.Campus.Elevation==null && lot.Campus.MappedBuildings==0,"Parking lot loaded the archived campus.");
                Require(lot.Campus.TreeCount>50 && lot.Campus.TreeCount<1000,"Parking lot woodland exceeds its intended scope.");
                var pavement=lot.transform.Find("Continuous parking lot asphalt");
                Require(pavement!=null && pavement.GetComponent<MeshRenderer>().sharedMaterial.GetFloat("_ParkingLot")==1,"Missing continuous marked parking pavement.");
                Require(pavement.GetComponent<MeshFilter>().sharedMesh.bounds.size.x>=64 && pavement.GetComponent<MeshFilter>().sharedMesh.bounds.size.z>=80,"Parking pavement does not cover the full lot.");
                Require(lot.TireStacks>400&&lot.PlantCount>200,"Missing perimeter scenery.");
                Require(!lot.TryContact(Vector3.zero,Vector3.one,out _),"Interior generated contact.");
                Require(lot.TryContact(new Vector3(100,2,0),Vector3.one,out var hit)&&hit.position.x<31&&hit.position.y==2&&hit.normal==Vector3.left,"High-speed overshoot was not constrained.");
                Require(lot.TryContact(new Vector3(-100,2,-100),Vector3.one,out hit)&&hit.position.x>-31&&hit.position.z>-39,"Corner penetration not corrected.");
                var spring=new BarrierSpring();var split=new BarrierSpring();spring.Kick(Vector3.right*2);split.Kick(Vector3.right*2);
                spring.Step(.1f);for(int i=0;i<10;i++)split.Step(.01f);
                Require(Vector3.Distance(spring.Offset,split.Offset)<.00001f,"Spring depends on render rate.");
                Require(spring.Offset.x>0&&spring.Offset.magnitude<.32f,"Tires did not deflect within bound.");
                for(int i=0;i<600;i++)spring.Step(1f/60);
                Require(!spring.Moving&&spring.Offset==Vector3.zero,"Tires did not settle.");
                lot.Impact(new Vector3(32,0,0),Vector3.left,30);lot.StepVisuals(.016f);
                var model=new SimpleEvModel(1.6f);model.Reset(Vector3.zero,Quaternion.identity);
                var input=new DriverCommand{throttle=1,direction=DriveSelection.Drive};for(int i=0;i<200;i++)model.Step(input,.01f,1,0);
                float speed=model.State.speed;model.Constrain(Vector3.zero,Vector3.back);
                Require(model.State.speed<0&&Mathf.Abs(model.State.speed)<speed*.2f,"Head-on bounce gained energy or failed to rebound.");
                sourceObject=new GameObject("Lot vehicle");var source=sourceObject.AddComponent<VehicleVisuals>();
                source.vehicleConfig=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BobDIL/Config/vehicle.json");
                source.frameConfig=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BobDIL/Config/frame.json");source.surfaceShader=Shader.Find("Standard");source.Rebuild();
                cameraObject=new GameObject("Lot camera");var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;
                UnityEngine.Object.DestroyImmediate(obj);obj=null;
                preview=new FrameDesignPreview(source,camera);
                foreach(string finish in new[]{"steel","powder_coat"})
                {
                    var frame=JsonUtility.FromJson<FrameConfig>(JsonUtility.ToJson(source.Frame));frame.finish=finish;frame.powder_color="#123F2B";
                    preview.Rebuild(frame);preview.Prepare(1600,1000);preview.Render();Capture(preview.Texture,output+"/"+finish+".png");
                    Require(preview.Visuals.LastError==null,"Finish render failed.");
                }
                preview.SetView(new Vector3(12,38,0));preview.Distance=16;preview.Prepare(1600,1000);preview.Render();Capture(preview.Texture,output+"/lot.png");
                preview.Camera.fieldOfView=55;
                preview.Camera.transform.SetPositionAndRotation(new Vector3(-3.3f,1,-3.3f),Quaternion.Euler(0,45,0));
                preview.Render();Capture(preview.Texture,output+"/midday.png");
                preview.Camera.transform.SetPositionAndRotation(new Vector3(2,1.3f,0),Quaternion.Euler(0,90,0));
                preview.Render();Capture(preview.Texture,output+"/foliage.png");
                if(activeTrack!=null)
                {
                    var transforms=activeTrack.GetComponentsInChildren<Transform>();var layers=new int[transforms.Length];
                    try
                    {
                        for(int i=0;i<transforms.Length;i++){layers[i]=transforms[i].gameObject.layer;transforms[i].gameObject.layer=31;}
                        preview.Camera.transform.SetPositionAndRotation(activeTrack.GridPosition+Vector3.up*1.2f,activeTrack.GridRotation);
                        preview.Render(false);Capture(preview.Texture,output+"/course.png");
                    }
                    finally{for(int i=0;i<transforms.Length;i++)transforms[i].gameObject.layer=layers[i];}
                }
                File.WriteAllText(output+"/result.txt",$"PASS: {checks} lot checks; shaders, containment, spring stability, dissipative bounce, steel and coat previews.\n");
            }
            catch(Exception e){File.WriteAllText(output+"/result.txt","FAIL: "+e);Debug.LogException(e);}
            finally{preview?.Dispose();if(obj!=null)UnityEngine.Object.DestroyImmediate(obj);if(sourceObject!=null)UnityEngine.Object.DestroyImmediate(sourceObject);if(cameraObject!=null)UnityEngine.Object.DestroyImmediate(cameraObject);}
        }
        static void Capture(RenderTexture texture,string path)
        {
            var old=RenderTexture.active;var pixels=new Texture2D(texture.width,texture.height,TextureFormat.RGB24,false);
            try{RenderTexture.active=texture;pixels.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);pixels.Apply();File.WriteAllBytes(path,pixels.EncodeToPNG());}
            finally{RenderTexture.active=old;UnityEngine.Object.DestroyImmediate(pixels);}
        }
    }
}
