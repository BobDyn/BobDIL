using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BobDIL.Editor
{
    // Runs across real Play-mode frames so loading, worker shutdown and menu input
    // isolation are checked against the same lifecycle used by the application.
    [InitializeOnLoad]
    public static class MainMenuValidation
    {
        const string Request="build/main-menu-check.request",Running="BobDIL.MenuValidation.Running";
        static int stage,checks;
        static double deadline,next;
        static DrivingModelProvider original;
        static TextAsset originalCourse;
        static CompactFmuModelProvider missing;
        static double stoppedTime;
        static MainMenuValidation() { EditorApplication.update+=Update; }
        [MenuItem("BobDIL/Validate Main Menu")]
        public static void Run() { Directory.CreateDirectory("build"); File.WriteAllText(Request,""); }
        static void Require(bool pass,string message)
        { if(!pass) throw new InvalidOperationException(message); checks++; }
        static void Update()
        {
            if(File.Exists(Request) && !SessionState.GetBool(Running,false))
            {
                if(EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                if(EditorApplication.isPlayingOrWillChangePlaymode) { EditorApplication.isPlaying=false; return; }
                File.Delete(Request); DrivingMenuCatalogBuilder.Refresh(); DrivingSceneSetup.Open();
                SessionState.SetBool(Running,true); EditorApplication.isPlaying=true; return;
            }
            if(!SessionState.GetBool(Running,false) || !EditorApplication.isPlaying) return;
            if(deadline==0) deadline=EditorApplication.timeSinceStartup+35;
            try
            {
                if(EditorApplication.timeSinceStartup>deadline) throw new TimeoutException("Main menu flow timed out at stage "+stage);
                if(EditorApplication.timeSinceStartup<next) return;
                var session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>();
                if(session==null || !session.Initialized) return;
                switch(stage)
                {
                    case 0:
                        Require(session.MainMenu && !session.HasActiveModel && !session.Initializing,"Opening the menu initialized the FMU.");
                        Require(session.Catalog!=null && session.Catalog.models.Length>=3 && session.Catalog.courses.Length>0,"Build-safe model/course catalog is incomplete.");
                        original=session.modelProvider;originalCourse=session.track.coneMap;
                        Require(session.MenuPage==DrivingMenuPage.Home,"Menu did not start at Home.");
                        session.view.ApplyVisibility();
                        Require(session.view.GetComponent<Camera>().cullingMask==0,"Menu renders a hidden duplicate driving scene.");
                        foreach(DrivingMenuPage page in Enum.GetValues(typeof(DrivingMenuPage)))
                        {
                            session.NavigateMenu(page);
                            Require(session.MenuPage==page && !session.HasActiveModel && !session.Initializing,"Menu navigation started a simulation.");
                        }
                        session.SettingsOpen=true; session.Binding=DriverAction.Throttle;
                        session.NavigateMenu(DrivingMenuPage.Home);
                        Require(!session.SettingsOpen && !session.Binding.HasValue,"Home retained settings key capture.");
                        session.SelectCourse(null); Require(!session.track.HasCones,"Club selection failed.");
                        session.SelectCourse(session.Catalog.courses[0]); Require(session.track.HasCones,"Imported closed-course selection failed.");
                        session.SettingsOpen=true; session.Binding=DriverAction.Throttle; session.CloseSettings();
                        Require(!session.SettingsOpen && !session.Binding.HasValue,"Settings close left key capture active.");
                        session.modelProvider=session.Catalog.models.First(m=>m is SimpleEvModelProvider);
                        session.StartPractice();
                        Require(!session.MainMenu && session.ModelReady && !session.Paused,"Start did not enter placeholder practice.");
                        next=EditorApplication.timeSinceStartup+.2; stage++; break;
                    case 1:
                        Require(session.Elapsed>0,"Practice clock failed to advance.");
                        session.view.ApplyVisibility();
                        Require(session.view.GetComponent<Camera>().cullingMask!=0,"Driving camera did not restore the campus after leaving menu.");
                        session.Pause(); Require(session.Paused,"Pause failed.");
                        session.Resume(); Require(!session.Paused,"Resume failed.");
                        session.ToggleRecording(); Require(session.Recording,"Recording did not open.");
                        session.ReturnToMenu();
                        Require(session.MainMenu && session.MenuPage==DrivingMenuPage.Home && !session.HasActiveModel && !session.Recording,"Returning home leaked a model or recording.");
                        stoppedTime=session.Elapsed; next=EditorApplication.timeSinceStartup+.2; stage++; break;
                    case 2:
                        Require(session.Elapsed==stoppedTime,"Simulation continued behind the menu.");
                        missing=ScriptableObject.CreateInstance<CompactFmuModelProvider>(); missing.streamingAssetsDirectory="MissingMenuValidationFMU";
                        session.modelProvider=missing; session.StartPractice();
                        next=EditorApplication.timeSinceStartup+.1; stage++; break;
                    case 3:
                        if(session.Initializing) return;
                        Require(!session.ModelReady && session.Paused,"Missing FMU did not leave a recoverable loading error.");
                        session.ReturnToMenu(); Require(session.MainMenu && !session.HasActiveModel,"Failed model could not return to menu.");
                        UnityEngine.Object.DestroyImmediate(missing); missing=null;
                        session.SelectCourse(originalCourse);
                        session.modelProvider=original; session.StartPractice(); stage++; break;
                    case 4:
                        if(session.Initializing) return;
                        Require(session.ModelReady,"Selected real FMU failed to load from menu.");
                        // Focus loss is allowed to leave loading paused; it must still be resumable.
                        session.Resume(); Require(!session.Paused,"Loaded FMU could not enter practice.");
                        session.Pause();
                        var expected=session.track.DisplayState(session.State);
                        Require(Vector3.Distance(session.vehicle.position,expected.position)<.001f,"Paused FMU vehicle lost its displayed road elevation.");
                        Require(Quaternion.Angle(session.vehicle.rotation,expected.rotation)<.01f,"Paused FMU vehicle lost its displayed road slope.");
                        session.ReturnToMenu();
                        Require(!session.HasActiveModel && session.MainMenu,"Returning from FMU retained a worker.");
                        session.StartPractice(); Require(session.Initializing,"FMU restart was not asynchronous.");
                        session.ReturnToMenu();
                        Require(session.MainMenu && !session.HasActiveModel && !session.Initializing,"Leaving during loading retained a stale session.");
                        next=EditorApplication.timeSinceStartup+.3; stage++; break;
                    case 5:
                        session.SelectCourse(originalCourse);
                        Require(session.MainMenu && !session.HasActiveModel,"Late FMU results escaped into the menu.");
                        Directory.CreateDirectory("build/menu-check");
                        File.WriteAllText("build/menu-check/result.txt",$"PASS: {checks} checks. Home/Drive/Garage/Design navigation, lazy initialization, catalog, course selection, settings/key-capture exit, start/pause/resume, telemetry close, idle menu, missing-FMU recovery, real FMU load, worker disposal, cancellation during loading, and stale-result isolation.\n");
                        Debug.Log("BobDIL main menu validation passed: "+checks+" checks.");
                        SessionState.SetBool(Running,false); stage=checks=0; deadline=next=0; break;
                }
            }
            catch(Exception error)
            {
                Directory.CreateDirectory("build/menu-check"); File.WriteAllText("build/menu-check/result.txt","FAIL: "+error);
                SessionState.SetBool(Running,false); Debug.LogException(error);
                var session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>();
                if(session!=null) { session.ReturnToMenu(); if(original!=null) session.modelProvider=original; }
                if(missing!=null) UnityEngine.Object.DestroyImmediate(missing);
                stage=checks=0; deadline=next=0;
            }
        }
    }
}
