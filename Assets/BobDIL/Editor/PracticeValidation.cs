using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BobDIL.Editor
{
    public static class PracticeValidation
    {
        // Test the generated scenery, including structures inside the perimeter.
        // A fence-only check cannot detect a garage built across the course.
        static void CheckPaddock(PracticeTrack track)
        {
            var samples=new System.Collections.Generic.List<Vector3>(track.Points);
            var map=track.Config;
            if(map.IndependentMarkers)
                foreach(var marker in map.markers) samples.Add(TrackConfig.World(marker.position));
            else
                foreach(var side in new[]{map.cones1,map.cones2})
                    foreach(var cone in side) samples.Add(TrackConfig.World(cone));
            int checkedMeshes=0;
            float clearance=float.PositiveInfinity;
            foreach(var filter in track.Lot.GetComponentsInChildren<MeshFilter>())
            {
                if(!filter.name.StartsWith("Paddock / ",StringComparison.Ordinal)) continue;
                checkedMeshes++;
                var mesh=filter.sharedMesh;
                var vertices=mesh.vertices;
                var indices=mesh.triangles;
                for(int i=0;i<vertices.Length;i++)
                    vertices[i]=track.transform.InverseTransformPoint(filter.transform.TransformPoint(vertices[i]));
                for(int i=0;i<indices.Length;i+=3)
                {
                    var a=vertices[indices[i]]; var b=vertices[indices[i+1]]; var c=vertices[indices[i+2]];
                    var lo=Vector3.Min(a,Vector3.Min(b,c)); var hi=Vector3.Max(a,Vector3.Max(b,c));
                    foreach(var p in samples)
                    {
                        float dx=Mathf.Max(0,Mathf.Max(lo.x-p.x,p.x-hi.x));
                        float dz=Mathf.Max(0,Mathf.Max(lo.z-p.z,p.z-hi.z));
                        float d2=dx*dx+dz*dz;
                        if(d2<4) throw new InvalidOperationException($"{filter.name} within 2 m of course at {p}.");
                        clearance=Mathf.Min(clearance,d2);
                    }
                }
            }
            if(checkedMeshes==0) throw new InvalidOperationException("Missing Michigan paddock.");
            Debug.Log($"{track.TrackName}: {samples.Count} guide and cone samples, minimum paddock clearance {Mathf.Sqrt(clearance):F2} m.");
        }

        [MenuItem("BobDIL/Validate Driving Practice")]
        public static void Run()
        {
            Directory.CreateDirectory("build/practice-check");
            int checks=0;
            Action<bool,string> require=(condition,message) => { if(!condition) throw new InvalidOperationException(message); checks++; };
            try
            {
                const float dt=(float)DrivingClock.Step;
                foreach(int fps in new[] {30,60,144})
                {
                    var clock=new DrivingClock(); int ticks=0;
                    for(int frame=0;frame<fps*10;frame++) clock.Advance(1.0/fps,()=>ticks++);
                    require(ticks==1200,"Simulation rate depends on render rate: "+fps);
                    require(clock.Dropped==0,"Normal frame time was discarded.");
                }
                foreach(float limit in new[]{.5f,90*Mathf.Deg2Rad,120*Mathf.Deg2Rad})
                foreach(float sign in new[]{-1f,1f})
                {
                    float input=0;
                    for(int i=0;i<12;i++) input=KeyboardDriver.AdvanceSteering(input,sign,dt,2.8f,.5f,limit);
                    require(Mathf.Abs(limit*input-sign*.14f)<.00001f,"Handwheel tap changed with lock.");
                    for(int i=0;i<200;i++) input=KeyboardDriver.AdvanceSteering(input,sign,dt,2.8f,.5f,limit);
                    require(input==sign,"Handwheel lock not reached.");
                    for(int i=0;i<150;i++) input=KeyboardDriver.AdvanceSteering(input,0,dt,2.8f,.5f,limit);
                    require(input==0,"Handwheel failed to center.");
                }
                var stalled=new DrivingClock(); int caught=0;
                stalled.Advance(1,()=>caught++);
                require(caught==30 && Math.Abs(stalled.Dropped-.75)<1e-9,"Stall handling must cap work and account for discarded time.");
                var model=new SimpleEvModel(1.55f); model.Reset(Vector3.zero,Quaternion.identity);
                var command=new DriverCommand {throttle=1,direction=DriveSelection.Drive};
                for(int i=0;i<1200;i++) model.Step(command,dt,1,0);
                require(model.State.speed>10 && model.State.position.z>50,"Throttle must propel the car forward.");
                require(Mathf.Abs(model.State.position.x)<.001f,"Straight driving drifted sideways.");
                float before=model.State.speed;
                command.throttle=0; for(int i=0;i<120;i++) model.Step(command,dt,1,0);
                require(model.State.speed<before,"Coasting must dissipate speed.");
                command.brake=1; for(int i=0;i<600;i++) model.Step(command,dt,1,0);
                require(Mathf.Abs(model.State.speed)<.001f,"Braking did not stop the vehicle.");
                float stoppedZ=model.State.position.z;
                for(int i=0;i<120;i++) model.Step(command,dt,1,0);
                require(Mathf.Abs(model.State.position.z-stoppedZ)<.001f,"Held brakes caused reverse motion.");
                model.Reset(Vector3.zero,Quaternion.identity); command=new DriverCommand {direction=DriveSelection.Reverse,throttle=1,steering=1};
                for(int i=0;i<120;i++) model.Step(command,dt,1,0);
                require(model.State.speed<0 && model.State.yawRate<0 && model.State.position.z<0,"Reverse steering direction is incorrect.");
                model.Reset(Vector3.zero,Quaternion.identity); command=new DriverCommand {direction=DriveSelection.Drive,throttle=1,steering=1};
                for(int i=0;i<1200;i++) model.Step(command,dt,1,0);
                require(model.State.yawRate>0 && Mathf.Abs(model.State.speed*model.State.yawRate)<9.1f,"Steering must turn right and limit lateral acceleration.");
                float impactSpeed=model.State.speed;
                model.Constrain(Vector3.zero,-(model.State.rotation*Vector3.forward));
                require(model.State.position==Vector3.zero && model.State.speed<0 && Mathf.Abs(model.State.speed)<=Mathf.Abs(impactSpeed)*.181f,"Head-on barrier response must dissipate energy and rebound.");
                model.Reset(Vector3.one,Quaternion.identity);
                require(model.State.position==Vector3.one && model.State.speed==0 && model.State.distance==0,"Reset retained motion.");
                model.Reset(Vector3.zero,Quaternion.identity);
                command=new DriverCommand {direction=DriveSelection.Neutral,throttle=1};
                for(int i=0;i<120;i++) model.Step(command,dt,1,0);
                require(model.State.speed==0 && model.State.motorSpeedRadPerSec==0,"Neutral/standstill must not rev or propel an EV.");
                command.direction=DriveSelection.Drive;
                for(int i=0;i<360;i++) model.Step(command,dt,1,0);
                before=model.State.speed; command.direction=DriveSelection.Reverse;
                model.Step(command,dt,1,0);
                require(model.State.direction==DriveSelection.Neutral && model.State.speed>0 && model.State.speed<before,"Reverse interlock must prevent opposing drive torque while moving.");
                require(DriverSettings.Defaults().cameraMode==(int)DrivingView.Cockpit,"First person must be the default camera.");
                require(TrackConfig.World(new Vector2(7,3))==new Vector3(-3,0,7),"Map and FMU world axes differ.");
                var button=new DriverButtonLatch();
                button.Update(true,true,false); require(button.Pressed,"Keyboard press was lost before a simulation tick.");
                button.Clear(true); require(!button.Pressed,"Reset retained a held pedal.");
                button.Update(true,true,false); require(!button.Pressed,"Auto-repeat rearmed a pedal before physical release.");
                button.Clear(true); button.Update(false,false,true);
                require(!button.Pressed,"Release after reset must not produce throttle.");
                button.Update(true,true,false); require(button.Pressed,"A fresh press after release must drive.");
                button.Clear(true); button.Update(false,false,false); button.Update(true,true,false);
                require(button.Pressed,"Lost key-up during focus loss must recover on the next fresh press.");
                var settling=new PracticeLaps(); settling.Step(.999999f,.1,false); settling.Step(.000001f,.1,false);
                require(settling.Completed==0 && settling.Valid && settling.Last==0,"FMU settling across the grid counted a spurious lap.");
                var laps=new PracticeLaps();
                for(int i=1;i<=800;i++) laps.Step((i%800)/800f,.01,false);
                require(laps.Completed==1 && laps.LastValid && laps.Best>7.9,"A complete forward lap did not count.");
                for(int i=1;i<=800;i++) laps.Step((i%800)/800f,.01,i==200);
                require(laps.Completed==2 && !laps.LastValid && laps.Best<8.1,"Off-track lap incorrectly changed best time.");
                var shortcut=new PracticeLaps(); shortcut.Step(.9f,1,false); shortcut.Step(.001f,1,false);
                require(!shortcut.LastValid && shortcut.Best==0,"A skipped circuit was counted as a valid lap.");
                var wrong=new PracticeLaps(); wrong.Step(.99f,.1,false);
                require(!wrong.Valid,"Reverse line crossing must invalidate the attempt.");
                var track=UnityEngine.Object.FindAnyObjectByType<PracticeTrack>();
                require(track!=null && track.Length>10,"Practice circuit is missing or malformed.");
                for(int i=0;i<track.Points.Length;i+=8)
                {
                    var sample=track.SampleAt(track.Points[i]);
                    require(Mathf.Abs(sample.lateral)<.001f,"Centerline sampling deviates from the track.");
                    require(sample.progress>=0 && sample.progress<1,"Invalid track progress.");
                }
                require(track.SampleAt(track.GridPosition).Outside(.75f)==false,"Car must fit at the starting gate.");
                if(track.HasCones)
                {
                    if(track.Config.environment=="michigan") CheckPaddock(track);
                    if(track.Config.IndependentMarkers)
                    {
                        require(track.Points.Length==track.Config.guide.Length,"Plan guide count mismatch.");
                        require(track.Config.markers.Length>0,"No independent cone markers.");
                    }
                    else require(track.Config.cones1.Length==track.Config.cones2.Length,"Cone pair count mismatch.");
                    var narrow=float.MaxValue; var wide=0f;
                    for(int i=0;i<track.Points.Length;i+=17)
                    {
                        var gate=track.SampleAt(track.Points[i]);
                        require(gate.leftWidth>0 && gate.rightWidth>0,"Boundary sides were reversed.");
                        float width=gate.leftWidth+gate.rightWidth;
                        narrow=Mathf.Min(narrow,width); wide=Mathf.Max(wide,width);
                        var inside=gate; inside.lateral=gate.rightWidth-.8f;
                        require(!inside.Outside(.75f),"Track width rejects a clear vehicle footprint.");
                        inside.lateral=gate.rightWidth-.7f;
                        require(inside.Outside(.75f),"Vehicle footprint may cross the cone boundary.");
                    }
                    require(wide>=narrow,"Invalid variable-width corridor.");
                }
                var session=UnityEngine.Object.FindAnyObjectByType<DrivingSession>();
                require(session!=null && session.modelProvider!=null,"Explicit dynamics provider is required.");
                using(var provided=session.modelProvider.Create(new DrivingModelSetup {wheelbase=1.55f,stepSeconds=DrivingClock.Step}))
                {
                    provided.Reset(Vector3.zero,Quaternion.identity);
                    require(provided.State.direction==DriveSelection.Drive,"Provider reset must initialize EV drive.");
                }
                var visual=UnityEngine.Object.FindAnyObjectByType<VehicleVisuals>();
                require(visual!=null && visual.LastError==null && visual.AnimatedWheelCount==4,"Four animated wheels are required.");
                visual.SetDrivingPose(3,.2f); visual.SetDrivingPose(0,0);
                File.WriteAllText("build/practice-check/result.txt",$"PASS: {checks} checks. 120 Hz at 30/60/144 FPS; acceleration, braking, reverse, steering, barrier response, reset, lap validity, cone corridor/footprint limits, EV direction interlock, neutral, first person, model provider and four animated wheels.\n");
                Debug.Log("BobDIL driving validation passed: "+checks+" checks.");
            }
            catch(Exception error)
            {
                File.WriteAllText("build/practice-check/result.txt","FAIL: "+error); Debug.LogException(error);
            }
        }
    }
}
