using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public static class DrivingSceneSetup
    {
        public const string ScenePath="Assets/BobDIL/Practice.unity";
        const string Request="build/setup-practice.request";
        static DrivingSceneSetup()
        {
            EditorApplication.delayCall+=Requested;
            EditorApplication.playModeStateChanged+=state => {
                if(state==PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall+=Requested;
            };
        }
        static void Requested()
        {
            if(!File.Exists(Request)) return;
            if(EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying)
            { EditorApplication.isPlaying=false; EditorApplication.delayCall+=Requested; return; }
            File.Delete(Request);
            try
            {
                Open(); PracticeValidation.Run();
                if(File.Exists("build/presentation-check.request"))
                { File.Delete("build/presentation-check.request"); PresentationValidation.Run(); }
            }
            catch(Exception error) { Debug.LogException(error); }
        }
        [MenuItem("BobDIL/Open Driving Practice")]
        public static void Open()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            PreserveUnsavedScenes();
            if(!File.Exists(ScenePath)) Build();
            else EditorSceneManager.OpenScene(ScenePath);
            var session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>();
            if(session!=null && SceneView.lastActiveSceneView!=null)
                SceneView.lastActiveSceneView.LookAt(session.vehicle.position+Vector3.up*.4f,Quaternion.Euler(20,145,0),4);
            // Open the Game view so the next Play starts at the driving menu.
            if(!Application.isBatchMode) EditorApplication.ExecuteMenuItem("Window/General/Game");
        }
        static void PreserveUnsavedScenes()
        {
            for(int i=0;i<SceneManager.sceneCount;i++)
            {
                var scene=SceneManager.GetSceneAt(i);
                if(!scene.isDirty) continue;
                string directory="Assets/BobDIL/SceneBackups";
                Directory.CreateDirectory(directory);
                string path=AssetDatabase.GenerateUniqueAssetPath(directory+"/"+(string.IsNullOrEmpty(scene.name)?"Untitled":scene.name)+".unity");
                if(!EditorSceneManager.SaveScene(scene,path,true)) throw new IOException("Could not preserve current scene changes.");
                Debug.Log("BobDIL: preserved unsaved scene changes in "+path);
            }
        }
        static void Build()
        {
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            Shader shader=Shader.Find("Standard");
            var track=new GameObject("Club circuit").AddComponent<PracticeTrack>(); track.surfaceShader=shader;
            track.coneMap=AssetDatabase.LoadAssetAtPath<TextAsset>(TrackEditor.DefaultMap); track.Build();
            var car=new GameObject("Driver vehicle").transform;
            var visuals=car.gameObject.AddComponent<VehicleVisuals>();
            visuals.vehicleConfig=AssetDatabase.LoadAssetAtPath<TextAsset>(FrameEditor.ConfigDir+"/vehicle.json");
            visuals.frameConfig=AssetDatabase.LoadAssetAtPath<TextAsset>(FrameEditor.ConfigDir+"/frame.json");
            visuals.surfaceShader=shader; visuals.Rebuild();
            if(visuals.Vehicle==null || visuals.LastError!=null) throw new InvalidOperationException("Import vehicle and frame configs first.");
            car.SetPositionAndRotation(track.GridPosition+Vector3.up*(visuals.Origin.y+.033f),track.GridRotation);
            var camera=new GameObject("Driver camera").AddComponent<Camera>(); camera.tag="MainCamera";
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black;
            camera.nearClipPlane=.035f; camera.farClipPlane=600; camera.fieldOfView=70; camera.allowMSAA=true;
            camera.gameObject.AddComponent<AudioListener>();
            var view=camera.gameObject.AddComponent<DrivingCamera>(); view.target=car; view.Apply(0);
            var sun=new GameObject("Afternoon sun").AddComponent<Light>(); sun.type=LightType.Directional;
            sun.intensity=1.25f; sun.shadows=LightShadows.Soft; sun.transform.rotation=Quaternion.Euler(38,-30,0);
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.56f,.65f,.75f);
            RenderSettings.ambientEquatorColor=new Color(.42f,.47f,.48f);
            RenderSettings.ambientGroundColor=new Color(.22f,.26f,.20f);
            RenderSettings.fog=true; RenderSettings.fogMode=FogMode.Linear;
            RenderSettings.fogColor=camera.backgroundColor; RenderSettings.fogStartDistance=220; RenderSettings.fogEndDistance=500;
            var session=new GameObject("Driving session").AddComponent<DrivingSession>();
            session.modelProvider=TrackEditor.DefaultModel();
            session.vehicle=car; session.visuals=visuals; session.track=track; session.view=view;
            session.gameObject.AddComponent<DrivingHud>().session=session;
            EditorSceneManager.SaveScene(scene,ScenePath);
            var scenes=EditorBuildSettings.scenes.Where(s=>s.path!=ScenePath).ToList();
            scenes.Insert(0,new EditorBuildSettingsScene(ScenePath,true)); EditorBuildSettings.scenes=scenes.ToArray();
            AssetDatabase.SaveAssets();
            Debug.Log("BobDIL: Driving Practice created. Press Play, then Drive. No FMU is loaded by this scene.");
        }
    }
}
