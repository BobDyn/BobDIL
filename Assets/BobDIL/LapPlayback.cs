using System;
using System.IO;
using UnityEngine;

namespace BobDIL
{
    // Playback uses captured states. Live driving and its FMU worker stay idle.
    public sealed partial class DrivingSession
    {
        DrivingState[] lapFrames;
        DriverCommand[] lapCommands;
        public bool Replaying => lapFrames!=null;
        public double ReplayDuration {get;private set;}
        double replayStart;
        float startupDelay;

        void OpenLap(string file,bool check)
        {
            using(var reader=new BinaryReader(File.OpenRead(file)))
            {
                string courseName=reader.ReadInt32() switch
                {
                    2019120 => "michigan-2019-sae",
                    2022120 => "michigan-2022-sae",
                    _ => throw new InvalidDataException("Unknown recording.")
                };
                int count=reader.ReadInt32();
                replayStart=reader.ReadDouble();
                ReplayDuration=reader.ReadDouble();
                if(count<2 || count>120*600 || replayStart<0 || replayStart>1.0/120+1e-9 || ReplayDuration<=0 ||
                    (replayStart+ReplayDuration)*120<count-2-.001 ||
                    !((replayStart+ReplayDuration)*120<=count-1+.001) || reader.BaseStream.Length!=24L+count*44L*4)
                    throw new InvalidDataException("Invalid replay length.");
                var map=Catalog?.courses==null ? null :
                    Array.Find(Catalog.courses,c=>c!=null && c.name==courseName);
                if(map!=null) SelectCourse(map);
                if(track.Config?.IndependentMarkers!=true || track.coneMap?.name!=courseName)
                    throw new InvalidDataException("Missing replay course "+courseName);
                float F() { float value=reader.ReadSingle(); if(!ConfigGeometry.Finite(value)) throw new InvalidDataException("Non-finite sample."); return value; }
                Vector3 V()=>new Vector3(F(),F(),F());
                Vector4 Q()=>new Vector4(F(),F(),F(),F());
                lapFrames=new DrivingState[count]; lapCommands=new DriverCommand[count];
                for(int i=0;i<count;i++)
                {
                    var p=V();var q=Q();
                    var state=new DrivingState{position=p,rotation=new Quaternion(q.x,q.y,q.z,q.w),
                        speed=F(),yawRate=F(),acceleration=F(),handwheelAngle=F(),handwheelTorque=F(),motorSpeedRadPerSec=F(),
                        direction=DriveSelection.Drive,hasWheelStates=true,hasHandwheelTorque=true,hasTireUtilization=true,
                        wheelAngles=Q(),wheelSteer=Q(),tireFx=Q(),tireFy=Q(),tireFz=Q(),tirePeakX=Q(),tirePeakY=Q()};
                    state.steeringAngle=(state.wheelSteer.x+state.wheelSteer.y)*.5f;
                    lapFrames[i]=state;
                    lapCommands[i]=new DriverCommand{throttle=F(),brake=F(),steering=F(),direction=DriveSelection.Drive,handwheelLimitRadians=Mathf.PI/2};
                }
            }
            if(check)
            {
                float previousProgress=0,maxOffset=0;
                int gates=0;
                foreach(var frame in lapFrames)
                {
                    var v=track.SampleAt(frame.position);
                    if(v.Outside(halfWidth)||!ConfigGeometry.Finite(v.lateral)||
                        Vector3.Dot(frame.rotation*Vector3.forward,v.tangent)<=0)
                        throw new Exception("Invalid frame at "+v.progress);
                    maxOffset=Mathf.Max(maxOffset,Mathf.Abs(v.lateral));
                    float progress=v.progress;
                    if(gates==0 && progress>.99f) progress-=1;
                    if(gates==7 && progress<.01f) progress+=1;
                    if(progress-previousProgress >.01f || progress-previousProgress<-.0005f)
                        throw new Exception("Progress discontinuity "+progress+" after "+previousProgress);
                    if(gates<7 && progress>=(gates+1)/8f)gates++;
                    previousProgress=progress;
                }
                if(gates!=7 || previousProgress<.999f) throw new Exception("Incomplete lap");
                Debug.Log($"Verified {track.coneMap.name} with {lapFrames.Length} frames, {gates} intermediate gates, {maxOffset:F3} m max lateral offset, {ReplayDuration:F5} s.");
            }
            MainMenu=false; Paused=false; Ready=false; modelReady=true; Message=null;
            view.menuPreview=false;view.SetMode(DrivingView.Chase);
            Keyboard.ConfigureSteering(.5f,Mathf.PI/2);
            Application.targetFrameRate=60;
            ShowLap(0); view.Snap();view.Apply(0);startupDelay=1.5f;
            if(check)
            {
                for(int i=0;i<=100;i++) ShowLap(i*ReplayDuration/100);
                Debug.Log("Replay end "+State.position);
                Application.Quit(0);
            }
        }
        void ShowLap(double seconds)
        {
            Elapsed=Math.Clamp(seconds,0,ReplayDuration);
            double frame=(Elapsed+replayStart)*120;
            int i=Math.Min(lapFrames.Length-2,(int)frame);
            authoritative=DrivingPresentation.Blend(lapFrames[i],lapFrames[i+1],(float)(frame-i));
            Inputs=lapCommands[i+1];
            ApplyDisplay(authoritative);
            sound.Set(State,Inputs,!Paused,Settings.volume);
        }
        void UpdateLap()
        {
            if(Input.GetKeyDown(KeyCode.Escape)){Application.Quit();return;}
            if(Input.GetKeyDown(KeyCode.C)) view.Cycle();
            if(Input.GetKeyDown(KeyCode.Alpha1))view.SetMode(DrivingView.Cockpit);
            if(Input.GetKeyDown(KeyCode.R)){Elapsed=0;Paused=false;startupDelay=0;view.Snap();}
            if(Input.GetKeyDown(KeyCode.Space)||Input.GetKeyDown(KeyCode.Return))
            {
                if(Elapsed>=ReplayDuration){Elapsed=0;view.Snap();}
                Paused=!Paused;startupDelay=0;
            }
            if(Input.GetKeyDown(KeyCode.LeftArrow)){Elapsed-=5;view.Snap();}
            if(Input.GetKeyDown(KeyCode.RightArrow)){Elapsed+=5;view.Snap();}
            float delta=Mathf.Min(Time.unscaledDeltaTime,.1f);
            if(!Paused && Application.isFocused)
            {
                if(startupDelay>0)startupDelay-=delta;
                else Elapsed+=delta;
            }
            if(Elapsed>=ReplayDuration)Paused=true;
            ShowLap(Elapsed);
        }
    }
}
