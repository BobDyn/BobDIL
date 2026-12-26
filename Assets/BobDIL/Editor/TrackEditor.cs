using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BobDIL.Editor
{
    [InitializeOnLoad]
    public static class TrackEditor
    {
        public const string DefaultMap="Assets/BobDIL/Config/Tracks/michigan-2019-sae.json";
        const string Request="build/cone-practice.request";
        static TrackEditor()
        {
            EditorApplication.delayCall+=Requested;
            EditorApplication.playModeStateChanged+=state => {
                if(state==PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall+=Requested;
            };
        }
        static void Requested()
        {
            bool fmuRequest=File.Exists("build/fmu-practice.request");
            if(!File.Exists(Request) && !fmuRequest) return;
            if(EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying)
            { EditorApplication.isPlaying=false; EditorApplication.delayCall+=Requested; return; }
            File.Delete(Request);
            try
            {
                if(fmuRequest)
                {
                    File.Delete("build/fmu-practice.request");
                    DrivingSceneSetup.Open(); SelectFmu();
                    PracticeValidation.Run(); CompactFmuValidation.Run();
                }
                else ValidateDefault();
            }
            catch(Exception error) { UnityEngine.Debug.LogException(error); }
        }
        public static void ValidateDefault()
        {
            DrivingSceneSetup.Open();
            Configure(UnityEngine.Object.FindAnyObjectByType<DrivingSession>(),AssetDatabase.LoadAssetAtPath<TextAsset>(DefaultMap));
            PracticeValidation.Run();
        }
        [MenuItem("BobDIL/Import BobSim Cone Map CSV")]
        public static void Import()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) { UnityEngine.Debug.LogWarning("Stop Play before importing a course."); return; }
            string bobsim=EditorPrefs.GetString("BobDIL.TrackSource",Path.GetFullPath("../BobSim"));
            string tracks=Path.Combine(bobsim,"bobsim/tracks");
            if(!Directory.Exists(tracks)) tracks=Path.Combine(bobsim,"simulations/lap/tracks");
            string source=EditorUtility.OpenFilePanel("BobSim paired cone map (metres)",tracks,"csv");
            if(string.IsNullOrEmpty(source)) return;
            string temporary=Path.Combine(Path.GetTempPath(),"bobdil-track-"+Guid.NewGuid().ToString("N")+".json");
            try
            {
                string python=EditorPrefs.GetString("BobDIL.TrackPython",Path.Combine(bobsim,".venv/bin/python"));
                if(!File.Exists(python)) throw new FileNotFoundException("Use BobDIL → Set Cone Map Import Tools to select BobSim's Python (NumPy and SciPy).",python);
                string args=Arg(Path.GetFullPath("importers/import_track.py"))+" "+Arg(source)+" --bobsim "+Arg(bobsim)+" --output "+Arg(temporary);
                using(var process=Process.Start(new ProcessStartInfo(python,args) {UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true}))
                {
                    var stdout=process.StandardOutput.ReadToEndAsync(); var stderr=process.StandardError.ReadToEndAsync();
                    if(!process.WaitForExit(30000)) { process.Kill(); throw new TimeoutException("Track import timed out."); }
                    if(process.ExitCode!=0) throw new InvalidOperationException(stderr.Result);
                    UnityEngine.Debug.Log(stdout.Result);
                }
                string json=File.ReadAllText(temporary); var data=TrackConfig.Read(json);
                string directory="Assets/BobDIL/Config/Tracks"; Directory.CreateDirectory(directory);
                string asset=AssetDatabase.GenerateUniqueAssetPath(directory+"/track-"+data.source_sha256.Substring(0,12)+".json");
                File.WriteAllText(asset,json); File.Copy(source,Path.ChangeExtension(asset,".csv"));
                AssetDatabase.Refresh();
                var session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>();
                if(session==null) { DrivingSceneSetup.Open(); session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>(); }
                Configure(session,AssetDatabase.LoadAssetAtPath<TextAsset>(asset));
            }
            catch(Exception error) { UnityEngine.Debug.LogError(error); EditorUtility.DisplayDialog("Cone map import failed",error.Message,"OK"); }
            finally { if(File.Exists(temporary)) File.Delete(temporary); }
        }
        [MenuItem("BobDIL/Set Cone Map Import Tools")]
        static void SetTools()
        {
            string root=EditorUtility.OpenFolderPanel("BobSim repository",Path.GetFullPath(".."),"BobSim");
            if(string.IsNullOrEmpty(root)) return;
            string python=EditorUtility.OpenFilePanel("BobSim Python with NumPy and SciPy",Path.Combine(root,".venv/bin"),"");
            if(string.IsNullOrEmpty(python)) return;
            EditorPrefs.SetString("BobDIL.TrackSource",root); EditorPrefs.SetString("BobDIL.TrackPython",python);
        }
        [MenuItem("BobDIL/Courses/Michigan 2019 (SAE plan)")]
        static void Michigan() { Select(AssetDatabase.LoadAssetAtPath<TextAsset>(DefaultMap)); }
        [MenuItem("BobDIL/Courses/Michigan 2022 (SAE plan)")]
        static void Michigan2022() { Select(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BobDIL/Config/Tracks/michigan-2022-sae.json")); }
        [MenuItem("BobDIL/Courses/Speedway Campus Loop")]
        public static void Speedway() { Select(AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/BobDIL/Config/Tracks/speedway-campus.json")); }
        [MenuItem("BobDIL/Courses/Club Circuit")]
        static void Club() { Select(null); }
        static void Select(TextAsset map)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            var session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>();
            if(session==null) { DrivingSceneSetup.Open(); session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>(); }
            Configure(session,map);
        }
        [MenuItem("BobDIL/Models/Compact DIL FMU")]
        public static void SelectFmu()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            const string path="Assets/BobDIL/Config/compact-dil-fmu.asset";
            var provider=AssetDatabase.LoadAssetAtPath<CompactFmuModelProvider>(path);
            if(provider==null) { provider=ScriptableObject.CreateInstance<CompactFmuModelProvider>(); AssetDatabase.CreateAsset(provider,path); }
            SelectModel(provider);
        }
        [MenuItem("BobDIL/Models/Lite DIL FMU (Clutch LSD)")]
        public static void SelectLiteFmu()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) return;
            const string path="Assets/BobDIL/Config/lite-dil-fmu.asset";
            var provider=AssetDatabase.LoadAssetAtPath<CompactFmuModelProvider>(path);
            if(provider==null) { provider=ScriptableObject.CreateInstance<CompactFmuModelProvider>(); AssetDatabase.CreateAsset(provider,path); }
            provider.streamingAssetsDirectory="LiteDIL"; provider.layout=FmuVehicleLayout.LiteDIL;
            EditorUtility.SetDirty(provider); SelectModel(provider);
        }
        // Validate the candidate before changing the scene's selected provider.
        public static void ValidateLitePractice()
        {
            DrivingSceneSetup.Open(); CompactFmuValidation.RunLite(); PresentationValidation.RunLite();
            SelectLiteFmu(); PracticeValidation.Run();
        }
        [MenuItem("BobDIL/Models/Placeholder EV")]
        public static void SelectPlaceholder() { if(!EditorApplication.isPlayingOrWillChangePlaymode) SelectModel(DefaultModel()); }
        static void SelectModel(DrivingModelProvider provider)
        {
            var session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>();
            if(session==null) { DrivingSceneSetup.Open(); session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>(); }
            Undo.RecordObject(session,"Select vehicle model"); session.modelProvider=provider;
            EditorSceneManager.MarkSceneDirty(session.gameObject.scene); EditorSceneManager.SaveScene(session.gameObject.scene); AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log("BobDIL selected vehicle model: "+provider.DisplayName);
        }
        public static void ValidateFmuPractice()
        {
            DrivingSceneSetup.Open(); SelectFmu(); PracticeValidation.Run(); CompactFmuValidation.Run();
        }
        public static DrivingModelProvider DefaultModel()
        {
            const string path="Assets/BobDIL/Config/placeholder-ev.asset";
            var provider=AssetDatabase.LoadAssetAtPath<SimpleEvModelProvider>(path);
            if(provider==null) { provider=ScriptableObject.CreateInstance<SimpleEvModelProvider>(); AssetDatabase.CreateAsset(provider,path); }
            return provider;
        }
        public static void Configure(DrivingSession session,TextAsset map)
        {
            if(session==null) throw new InvalidOperationException("Open Driving Practice first.");
            if(map!=null) TrackConfig.Read(map.text);
            Undo.RecordObjects(new UnityEngine.Object[] {session,session.track,session.vehicle,session.view},"Configure driving course");
            session.track.coneMap=map; session.track.Build();
            if(session.modelProvider==null) session.modelProvider=DefaultModel();
            session.vehicle.SetPositionAndRotation(session.track.GridPosition+Vector3.up*(session.visuals.Origin.y+.033f),session.track.GridRotation);
            session.view.SetMode(DrivingView.Cockpit); session.view.Apply(0);
            EditorSceneManager.MarkSceneDirty(session.gameObject.scene);
            EditorSceneManager.SaveScene(session.gameObject.scene);
            AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log($"BobDIL course ready: {session.track.TrackName}, {session.track.Length:F0} m. First-person EV practice.");
        }
        static string Arg(string value) => "\""+value.Replace("\\","\\\\").Replace("\"","\\\"")+"\"";
    }
}
