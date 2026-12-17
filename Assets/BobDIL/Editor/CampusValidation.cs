using System;
using System.IO;
using UnityEditor;
using UnityEngine;
namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public static class CampusValidation
    {
        static CampusValidation(){EditorApplication.update+=()=>{
            if(!File.Exists("build/campus-check.request")||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
            if(EditorApplication.isPlayingOrWillChangePlaymode){EditorApplication.isPlaying=false;return;}
            File.Delete("build/campus-check.request");Run();
        };}
        [MenuItem("BobDIL/Validate Speedway Campus")]
        public static void Run()
        {
            const string output="build/campus-check";Directory.CreateDirectory(output);int checks=0;
            void Require(bool value,string message){if(!value)throw new Exception(message);checks++;}
            FrameDesignPreview preview=null;GameObject camera=null;
            try
            {
                TrackEditor.Speedway();DrivingMenuCatalogBuilder.Refresh();
                var session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>();var track=session.track;var campus=track.Lot.Campus;
                Require(track.Config.environment=="speedway"&&track.Length>2100&&track.Length<2250,"Speedway loop is unavailable.");
                Require(campus!=null&&campus.LandmarkCount>=10&&campus.MappedBuildings>500&&campus.MappedRoads>1000,"Missing a requested UT landmark.");
                Require(campus.NorthTreeCount>2000&&campus.SkylineBuildings>=5&&campus.NeighborhoodCount==2,$"Missing woodland/city/neighborhood: {campus.NorthTreeCount}/{campus.SkylineBuildings}/{campus.NeighborhoodCount}.");
                Require(campus.TreeCount>300&&campus.TerrainTiles>=100,"Campus woodland/terrain is incomplete.");
                Require(campus.DetailedBuildings>=7&&campus.RecessedWindows>600,"Reference-based campus facades are missing.");
                bool atrium=false;
                foreach(var b in campus.Map.buildings)if(b.abbr=="EER"&&b.height<30)atrium=true;
                Require(atrium,"EER has lost its lower atrium.");
                foreach(var lod in track.Lot.GetComponentsInChildren<LODGroup>())
                {
                    var levels=lod.GetLODs();
                    Require(levels.Length==2&&levels[0].renderers.Length==3&&levels[1].renderers.Length==1,"Facade LOD is incomplete.");
                    Require(levels[0].screenRelativeTransitionHeight>levels[1].screenRelativeTransitionHeight,"Facade LOD transitions are reversed.");
                }
                Require(campus.TerrainBounds.size.x>1500&&campus.TerrainBounds.size.z>1500,"Ground ends within driving view.");
                float low=campus.Height(0,0),high=campus.Height(-1100,400);
                Require(high-low>10,"Terrain is still flat.");
                Require(Math.Abs(campus.Map.originLatitude-30.283473995364)<.000001,"Campus lost its geographic origin.");
                var mappedPoints=campus.Map.centerline;
                Require(track.Points.Length==mappedPoints.Length,"Course and campus source data diverged.");
                for(int i=0;i<mappedPoints.Length;i++)Require(Vector3.Distance(track.Points[i],CampusLayout.World(mappedPoints[i]))<.01f,"Course left its mapped street centerline.");
                bool stadiumEast=false,pmaNorth=false,jesterSouth=false;
                foreach(var b in campus.Map.buildings)
                {if(b.abbr=="STD")stadiumEast|=b.center.x>350;if(b.abbr=="PMA")pmaNorth|=b.center.y>600;if(b.abbr=="JCD")jesterSouth|=b.center.y<0;}
                Require(stadiumEast&&pmaNorth&&jesterSouth,"Campus landmarks moved off their geographic sides.");
                Require(campus.Elevation!=null&&campus.Elevation.source.Contains("2017"),"Measured terrain source is missing.");
                Require(campus.SurfaceHeight(-435,665)-campus.SurfaceHeight(-3,665)>10,"Dean Keeton's measured climb is missing.");
                Require(campus.SurfaceHeight(-429,0)-campus.SurfaceHeight(-3,2)>8,"21st Street's measured descent is missing.");
                Require(Mathf.Abs(campus.SurfaceHeight(0,0))<.001f,"Elevation datum shifted the geographic origin.");
                foreach(var point in track.Points)
                {
                    Require(Mathf.Abs(track.SurfacePoint(point).y-campus.Height(point.x,point.z)-.08f)<.001f,"Road and terrain elevation disagree.");
                    var original=new DrivingState{position=point+Vector3.up*.3f,rotation=Quaternion.identity};
                    var display=track.DisplayState(original);
                    Require(original.position.y==.3f&&Mathf.Abs(display.position.y-track.SurfacePoint(point).y-.3f)<.001f,"Display grade altered FMU state or vehicle heave.");
                    Require(Vector3.Dot(display.rotation*Vector3.up,campus.SurfaceNormal(point.x,point.z))>.9999f,"Vehicle does not follow road grade.");
                }
                for(int i=0;i<track.Points.Length;i+=8)Require(!track.Lot.TryContact(track.Points[i],new Vector3(.7f,0,1.4f),out _),"Campus course traps the car on its centerline.");
                foreach(var renderer in track.Lot.GetComponentsInChildren<MeshRenderer>())
                {
                    Require(renderer.sharedMaterial!=null&&renderer.sharedMaterial.shader.isSupported,"Unsupported campus material.");
                    Require(renderer.bounds.size.magnitude<2500,"Invalid scenery bounds.");
                }
                var shader=Resources.Load<Shader>("BobDILCampus");Require(shader!=null&&!ShaderUtil.ShaderHasError(shader),"Campus material failed compilation.");
                shader=Resources.Load<Shader>("BobDILCampusLettering");Require(shader!=null&&!ShaderUtil.ShaderHasError(shader),"Campus lettering failed compilation.");
                shader=Resources.Load<Shader>("BobDILWoodlandDistant");Require(shader!=null&&!ShaderUtil.ShaderHasError(shader),"Distant woodland shader failed compilation.");
                var treeCard=Resources.Load<Texture2D>("Environment/Woodland/distant_tree");Require(treeCard!=null,"Missing baked woodland silhouette.");
                var pixels=new Texture2D(2,2);ImageConversion.LoadImage(pixels,File.ReadAllBytes("Assets/BobDIL/Resources/Environment/Woodland/distant_tree.png"));
                int green=0,covered=0;foreach(var pixel in pixels.GetPixels32())if(pixel.g>pixel.r*1.08f&&pixel.g>pixel.b*1.1f&&pixel.g>20){green++;if(pixel.a>64)covered++;}
                UnityEngine.Object.DestroyImmediate(pixels);Require(green>5000&&covered>green*.65f,"Distant foliage lost alpha coverage and renders bare branches.");
                shader=Resources.Load<Shader>("BobDILLeaves");Require(shader!=null&&!ShaderUtil.ShaderHasError(shader),"Woodland material failed compilation.");
                camera=new GameObject("Campus validation camera");var sourceCamera=camera.AddComponent<Camera>();sourceCamera.enabled=false;
                preview=new FrameDesignPreview(session.visuals,sourceCamera);preview.Rebuild(session.visuals.Frame);preview.Prepare(1600,1000);preview.Render();Capture(preview.Texture,output+"/menu.png");
                var transforms=track.GetComponentsInChildren<Transform>();var layers=new int[transforms.Length];
                try
                {
                    for(int i=0;i<transforms.Length;i++){layers[i]=transforms[i].gameObject.layer;transforms[i].gameObject.layer=31;}
                    preview.Camera.fieldOfView=65;
                    void View(string name,Vector3 p,Vector3 target){p=track.SurfacePoint(p);target=track.SurfacePoint(target);preview.Camera.transform.SetPositionAndRotation(p,Quaternion.LookRotation(target-p));preview.Render(false);Capture(preview.Texture,output+"/"+name+".png");}
                    View("speedway",new Vector3(0,1.15f,85),new Vector3(0,1.4f,175));
                    View("gdc",new Vector3(0,1.4f,285),new Vector3(60,12,317));
                    View("eer",new Vector3(70,2,485),new Vector3(152,19,549));
                    View("etc",new Vector3(0,1.4f,667),new Vector3(132,18,732));
                    View("etc-detail",new Vector3(80,2,690),new Vector3(132,20,731));
                    View("eer-atrium",new Vector3(76,3,547),new Vector3(130,18,547));
                    View("tower",new Vector3(-110,2,195),new Vector3(-212,46,264));
                    View("pma",new Vector3(0,1.4f,545),new Vector3(55,34,610));
                    View("jester",new Vector3(0,1.4f,0),new Vector3(110,22,-115));
                    View("dkr",new Vector3(275,4,-30),new Vector3(470,28,63));
                    View("stadium",new Vector3(350,115,-100),new Vector3(470,8,63));
                    View("guadalupe",new Vector3(-438,1.5f,620),new Vector3(-438,1.5f,480));
                    View("dean-keeton",new Vector3(-25,1.5f,667),new Vector3(-160,1.5f,668));
                    View("21st",new Vector3(-370,1.5f,0),new Vector3(-200,1.5f,0));
                    View("west-campus",new Vector3(-438,7,320),new Vector3(-620,40,320));
                    View("north-woodland",new Vector3(0,40,1000),new Vector3(0,45,1300));
                    View("taco-joint",new Vector3(115,2,920),new Vector3(165,4,918));
                    View("oakview",new Vector3(115,2,1005),new Vector3(165,5,1005));
                    View("campus",new Vector3(-650,600,-500),new Vector3(0,0,330));
                    preview.Camera.orthographic=true;preview.Camera.orthographicSize=600;
                    View("layout",new Vector3(0,1100,330),new Vector3(0,0,330));

                }
                finally{for(int i=0;i<transforms.Length;i++)transforms[i].gameObject.layer=layers[i];}
                File.WriteAllText(output+"/result.txt",$"PASS: {checks} campus checks; {campus.MappedBuildings} mapped building polygons, {campus.DetailedBuildings} detailed sections / {campus.RecessedWindows} recessed windows, {campus.MappedRoads} roads/walks; {campus.TreeCount} trees ({campus.NorthTreeCount} north), {campus.SkylineBuildings} skyline buildings, {campus.NeighborhoodCount} San Jacinto landmarks, {campus.TerrainTiles} terrain tiles, {track.Length:F0} m loop.\n");
                Debug.Log(File.ReadAllText(output+"/result.txt"));
            }
            catch(Exception e){File.WriteAllText(output+"/result.txt","FAIL: "+e);Debug.LogException(e);}
            finally{preview?.Dispose();if(camera!=null)UnityEngine.Object.DestroyImmediate(camera);}
        }
        static void Capture(RenderTexture rt,string path)
        {
            var old=RenderTexture.active;RenderTexture.active=rt;var image=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);image.Apply();File.WriteAllBytes(path,image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);RenderTexture.active=old;
        }
    }
}
