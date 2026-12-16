using System;
using System.IO;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace BobDIL.Editor
{
    public static class PresentationValidation
    {
        static DrivingWorker.Result Read(DrivingWorker worker,int milliseconds=3000)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(timer.ElapsedMilliseconds<milliseconds)
            { if(worker.TryRead(out var value)) return value; Thread.Sleep(1); }
            throw new TimeoutException("Worker failed to publish a result.");
        }
        sealed class ControlledModel : IDrivingModel
        {
            public readonly ManualResetEventSlim entered=new ManualResetEventSlim(false),release=new ManualResetEventSlim(false);
            public bool block;
            public int owner,disposedBy;
            public DrivingState State {get;private set;}
            void Ownership()
            {
                int id=Thread.CurrentThread.ManagedThreadId;
                if(owner==0) owner=id;
                if(owner!=id) throw new InvalidOperationException("Native owner changed threads.");
            }
            public void Reset(Vector3 p,Quaternion q) { Ownership(); State=new DrivingState {position=p,rotation=q}; }
            public void Step(DriverCommand input,float dt,float grip,float drag)
            {
                Ownership();
                if(block) { entered.Set(); if(!release.Wait(3000)) throw new TimeoutException("Test release missing."); }
                if(input.brake>0) throw new InvalidOperationException("Injected solver failure");
                var value=State; value.position+=Vector3.forward; State=value;
            }
            public void Constrain(Vector3 p,Vector3 n) { throw new NotSupportedException(); }
            public void Dispose() { Ownership(); disposedBy=Thread.CurrentThread.ManagedThreadId; }
        }
        [MenuItem("BobDIL/Validate Prediction and FMU Worker")]
        public static void Run() => Validate("CompactDIL",FmuVehicleLayout.CompactDIL,"result.txt");
        public static void RunLite() => Validate("LiteDIL",FmuVehicleLayout.LiteDIL,"lite-result.txt");
        static void Validate(string directory,FmuVehicleLayout layout,string reportFile)
        {
            Directory.CreateDirectory("build/presentation-check"); int checks=0;
            Action<bool,string> require=(pass,message)=>{if(!pass) throw new InvalidOperationException(message); checks++;};
            try
            {
                var history=new DrivingPresentation();
                for(int i=0;i<4;i++)
                {
                    var sample=new DrivingState {position=new Vector3(i*.1f,0,0),rotation=Quaternion.Euler(0,178+i,0),wheelAngles=Vector4.one*i};
                    if(i==0) history.Reset(sample); else history.Add(sample,i*.01);
                }
                var interpolated=history.Sample(.025f,0);
                require(Mathf.Abs(interpolated.position.x-.25f)<1e-5 && history.PredictionSeconds==0,"Buffered states must interpolate without prediction.");
                var predicted=history.Sample(.05,0);
                require(Mathf.Abs(predicted.position.x-.5f)<1e-5,"Four-point fit did not preserve lateral velocity.");
                require(Quaternion.Angle(predicted.rotation,Quaternion.Euler(0,183,0))<.01,"Angular fit failed across yaw wrap.");
                require(Mathf.Abs(predicted.wheelAngles.x-5)<1e-4,"Wheel rotation was not projected with the chassis.");
                var held=history.Sample(1,0);
                require(Mathf.Abs(held.position.x-1.3f)<1e-5 && history.Holding,"Prediction continued beyond 100 ms.");
                history.Reset(new DrivingState {rotation=Quaternion.identity});
                require(history.Sample(.05,0).position==Vector3.zero,"A single sample invented velocity.");
                history.Add(new DrivingState {position=Vector3.right*.1f,rotation=Quaternion.identity},.01);
                var before=history.Sample(.03,0);
                var authoritative=new DrivingState {position=Vector3.right*.15f,rotation=Quaternion.identity};
                history.Add(authoritative,.03);
                require(Vector3.Distance(before.position,history.Sample(.03,0).position)<1e-5,"FMU arrival snapped the display instead of reconciling.");
                DrivingState settled=default;
                for(int i=0;i<60;i++) settled=history.Sample(.03,1f/120);
                require(Vector3.Distance(settled.position,authoritative.position)<.0001,"Presentation correction failed to converge.");
                require(authoritative.position==Vector3.right*.15f,"Prediction mutated an authoritative sample.");

                var fake=new ControlledModel();
                using(var worker=new DrivingWorker(fake))
                {
                    worker.Reset(Vector3.zero,Quaternion.identity);
                    require(Read(worker).reset && fake.owner!=Thread.CurrentThread.ManagedThreadId,"Model initialized on render thread.");
                    fake.block=true;
                    require(worker.Submit(default) && fake.entered.Wait(3000),"Delayed step was not started.");
                    require(!worker.TryRead(out _),"Blocking solver published before finishing.");
                    worker.Submit(default); worker.Pause(); fake.release.Set();
                    var paused=Read(worker);
                    require(paused.state.position.z==1 && Math.Abs(paused.time-DrivingClock.Step)<1e-9,"Pause lost its in-flight authoritative step.");
                    require(!worker.TryRead(out _),"Pause executed a queued command.");
                    fake.entered.Reset(); fake.release.Reset(); worker.Submit(default);
                    require(fake.entered.Wait(3000),"Reset test did not enter the solver.");
                    worker.Reset(Vector3.right*7,Quaternion.identity); fake.release.Set();
                    var reset=Read(worker);
                    require(reset.reset && reset.time==0 && reset.state.position.x==7,"Reset accepted stale in-flight telemetry.");
                    fake.block=false;
                    worker.Submit(new DriverCommand {brake=1});
                    require(Read(worker).error!=null && !worker.Submit(default),"Solver errors must stop command acceptance.");
                    worker.Reset(Vector3.zero,Quaternion.identity); Read(worker);
                    require(worker.Submit(default) && Read(worker).state.position.z==1,"Reset failed to recover after solver error.");
                    worker.Reset(Vector3.zero,Quaternion.identity); Read(worker);
                    fake.entered.Reset(); fake.release.Reset(); fake.block=true;
                    worker.Publish(new DriverCommand {throttle=.25f});
                    require(fake.entered.Wait(3000) && !worker.Submit(default),"Mixed scheduled and queued driving.");
                    worker.Pause(); fake.release.Set();
                    var first=Read(worker);
                    require(first.command.throttle==.25f && first.time==DrivingClock.Step,"Paced pause lost a step.");
                    Thread.Sleep(30);
                    require(!worker.TryRead(out _),"Physics advanced while paused.");
                    fake.block=false;
                    var restart=worker.Publish(new DriverCommand {steering=.125f});
                    var resumed=Read(worker);
                    require(restart>=first.time && resumed.time==2*DrivingClock.Step &&
                        resumed.command.steering==.125f,"Paced resume lost its clock or latest input.");
                    var continued=Read(worker);
                    require(continued.time==3*DrivingClock.Step && continued.command.steering==.125f,
                        "Worker failed to hold the latest input between display frames.");
                    worker.Reset(Vector3.zero,Quaternion.identity);
                    require(Read(worker).reset,"Paced reset failed to clear the old clock.");
                    worker.Publish(new DriverCommand {brake=1});
                    require(Read(worker).error!=null && !worker.Submit(default),"Paced error allowed further steps.");
                }
                require(fake.disposedBy==fake.owner,"FMU disposal changed native owner threads.");

                // Exercise the actual export on its new owner thread, including native
                // initialization and math bindings that a synthetic model cannot cover.
                using(var worker=new DrivingWorker(new CompactFmuModel(Path.Combine(Application.streamingAssetsPath,directory),Vector3.zero,.5f,layout)))
                {
                    worker.Reset(Vector3.zero,Quaternion.identity);
                    var reset=Read(worker,15000); if(reset.error!=null) throw reset.error;
                    require(reset.reset,"Real FMU did not initialize on its worker.");
                    DrivingWorker.Result last=reset;
                    for(int i=0;i<120;i++)
                    {
                        require(worker.Submit(new DriverCommand {throttle=.15f,direction=DriveSelection.Drive}),"Real FMU rejected a command.");
                        last=Read(worker); if(last.error!=null) throw last.error;
                    }
                    require(last.state.speed>1 && Math.Abs(last.time-1)<1e-8,"Worker FMU failed to accelerate or preserve fixed simulation time.");
                    worker.Reset(Vector3.right*10,Quaternion.identity);
                    var again=Read(worker,15000); if(again.error!=null) throw again.error;
                    require(again.reset && again.time==0 && Mathf.Abs(again.state.position.x-10)<.001,"Worker FMU restart failed.");
                }
                string report=$"PASS: {checks} checks. Interpolation, four-state fit, yaw wrap, wheel projection, prediction cap, reconciliation, authoritative isolation, blocked solver, pause, stale-result rejection, error recovery, thread ownership/disposal, and actual FMU acceleration/restart.\n";
                File.WriteAllText("build/presentation-check/"+reportFile,report); Debug.Log(report);
            }
            catch(Exception error)
            {
                File.WriteAllText("build/presentation-check/"+reportFile,"FAIL: "+error); Debug.LogException(error); throw;
            }
        }
    }
}
