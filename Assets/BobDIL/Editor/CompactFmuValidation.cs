using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BobDIL.Editor
{
    public static class CompactFmuValidation
    {
        [MenuItem("BobDIL/Validate Compact DIL FMU")]
        public static void Run() => Validate("CompactDIL",FmuVehicleLayout.CompactDIL,"unity-adapter.txt");
        [MenuItem("BobDIL/Validate Lite DIL FMU")]
        public static void RunLite()
        {
            if(!Validate("LiteDIL",FmuVehicleLayout.LiteDIL,"lite-unity-adapter.txt"))
                throw new InvalidOperationException("Lite DIL validation failed; see build/fmu-check/lite-unity-adapter.txt");
        }
        static bool Validate(string directory,FmuVehicleLayout layout,string report)
        {
            Directory.CreateDirectory("build/fmu-check"); int checks=0,ticks=0;
            var timings=new System.Collections.Generic.List<double>();
            Action<bool,string> require=(condition,message)=> { if(!condition) throw new InvalidOperationException(message); checks++; };
            try
            {
                var session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>();
                if(session==null && Application.isBatchMode)
                {
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/BobDIL/Practice.unity");
                    session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>();
                }
                if(session==null) throw new InvalidOperationException("Open the Driving Practice scene to validate the FMU.");
                Vector3 origin=session.visuals.Origin;
                using(var model=new CompactFmuModel(Path.Combine(Application.streamingAssetsPath,directory),origin,.5f,layout))
                {
                    var start=new Vector3(100,.3f,200); var heading=Quaternion.Euler(0,40,0);
                    model.Reset(start,heading);
                    require(Mathf.Abs(model.State.position.x-start.x)<.001f && Mathf.Abs(model.State.position.z-start.z)<.001f,"FMU spawn must match map coordinates.");
                    require(Vector3.Dot(model.State.rotation*Vector3.forward,heading*Vector3.forward)>.999f,"FMU heading does not align with the map.");
                    Action<DriverCommand,int> run=(command,count)=> {
                        for(int i=0;i<count;i++)
                        {
                            var timer=Stopwatch.StartNew(); model.Step(command,(float)DrivingClock.Step,1,0); timer.Stop(); timings.Add(timer.Elapsed.TotalMilliseconds); ticks++;
                            require(ConfigGeometry.Finite(model.State.speed) && ConfigGeometry.Finite(model.State.position.y),"Non-finite FMU state.");
                        }
                    };
                    run(new DriverCommand {direction=DriveSelection.Neutral,throttle=1},120);
                    require(Mathf.Abs(model.State.speed)<.1f,"Neutral must suppress accelerator demand.");
                    run(new DriverCommand {direction=DriveSelection.Drive,throttle=.15f},240);
                    require(model.State.speed>2,"FMU accelerator did not drive from standstill.");
                    require(model.State.wheelAngles.magnitude>1,"FMU wheel-speed feedback did not animate wheels.");
                    run(new DriverCommand {direction=DriveSelection.Drive,brake=1},240);
                    require(Mathf.Abs(model.State.speed)<.2f,"FMU friction brake did not stop the car.");
                    run(new DriverCommand {direction=DriveSelection.Drive,throttle=.15f,steering=.2f},360);
                    require(model.State.yawRate>.01f,"Positive keyboard steering must turn right through the FMU.");
                    require(model.State.steeringAngle>0,"Actual front-wheel steering must agree with right steering.");
                    require(model.State.handwheelAngle>.09f && model.State.handwheelAngle<.11f,"Cockpit feedback must use the actual filtered handwheel angle.");
                    var state=model.State;
                    require(state.hasHandwheelTorque && ConfigGeometry.Finite(state.handwheelTorque),"Missing handwheel torque.");
                    if(state.hasTireUtilization)
                    {
                        require(state.tireFy.sqrMagnitude>1,"Missing lateral forces during steering.");
                        for(int i=0;i<4;i++)
                        {
                            require(state.tireFz[i]>0 && state.tirePeakX[i]>0 && state.tirePeakY[i]>0,"Invalid tire envelope.");
                            require(ConfigGeometry.Finite(state.tireFx[i]/state.tirePeakX[i]) &&
                                    ConfigGeometry.Finite(state.tireFy[i]/state.tirePeakY[i]),"Invalid normalized force.");
                        }
                    }
                    var prefs=DriverSettings.Defaults();
                    require(!prefs.hideHandwheelTorque && !prefs.hideTireUtilization,"Instruments should start enabled.");
                    prefs.hideHandwheelTorque=true;
                    var restored=JsonUtility.FromJson<DriverSettings>(JsonUtility.ToJson(prefs));
                    require(restored.hideHandwheelTorque && !restored.hideTireUtilization,"Instrument preferences must round-trip independently.");
                    bool rejected=false;
                    try { model.Step(new DriverCommand {direction=DriveSelection.Reverse},(float)DrivingClock.Step,1,0); }
                    catch(NotSupportedException) { rejected=true; }
                    require(rejected,"Unsupported reverse must be explicit.");
                    require(Math.Abs(model.Time-ticks*DrivingClock.Step)<1e-9,"FMU time drifted from the session clock.");
                    model.Reset(start,heading);
                    require(Mathf.Abs(model.State.speed)<.01f && model.State.wheelAngles==Vector4.zero && model.Time==0,"FMU restart retained previous motion/time.");
                    run(new DriverCommand {direction=DriveSelection.Drive,throttle=.15f},60);
                    require(model.State.speed>.1f,"Restarted FMU did not accept driver inputs.");
                }
                double total=0,maximum=0; int overruns=0;
                foreach(double time in timings) { total+=time; maximum=Math.Max(maximum,time); if(time>DrivingClock.Step*1000) overruns++; }
                string result=$"PASS: {checks} checks; {ticks} steps. Spawn/heading, neutral, acceleration, braking, steering sign, wheel feedback, unsupported reverse, time and restart.\n"+
                    $"Stepping: {total/1000:F3} s wall for {ticks*DrivingClock.Step:F3} s simulation; mean {total/ticks:F3} ms; max {maximum:F3} ms; {overruns} steps exceeded 8.333 ms. Not a hard-real-time qualification.\n";
                File.WriteAllText("build/fmu-check/"+report,result); UnityEngine.Debug.Log(result); return true;
            }
            catch(Exception error)
            { File.WriteAllText("build/fmu-check/"+report,"FAIL: "+error); UnityEngine.Debug.LogException(error); return false; }
        }
    }
}
