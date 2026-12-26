using System;
using System.Collections.Generic;
using System.Threading;
using Stopwatch = System.Diagnostics.Stopwatch;
using UnityEngine;

namespace BobDIL
{
    // One thread owns the model for its entire native lifetime. Locks only protect
    // small command/result copies; rendering never waits on a native solver call.
    public sealed class DrivingWorker : IDisposable
    {
        public struct Result
        {
            public DrivingState state;
            public DriverCommand command;
            public double time;
            public bool reset;
            public Exception error;
        }
        struct Job
        {
            public int generation;
            public bool reset;
            public Vector3 position;
            public Quaternion rotation;
            public DriverCommand command;
        }
        readonly object gate=new object();
        readonly Queue<Job> pending=new Queue<Job>(32);
        readonly Queue<Result> completed=new Queue<Result>(32);
        readonly AutoResetEvent wake=new AutoResetEvent(false);
        readonly IDrivingModel model;
        readonly Thread thread;
        int generation;
        bool stopping,failed,busy;
        bool paced;
        long origin;
        int issued;
        double pacedStart,scheduledTime;
        DriverCommand latest;
        public DrivingWorker(IDrivingModel model)
        {
            this.model=model;
            thread=new Thread(Run) {IsBackground=true,Name="BobDIL FMU"}; thread.Start();
        }
        public void Reset(Vector3 position,Quaternion rotation)
        {
            lock(gate)
            {
                if(stopping) return;
                generation++; pending.Clear(); completed.Clear(); failed=false;
                paced=false; scheduledTime=0;
                pending.Enqueue(new Job {generation=generation,reset=true,position=position,rotation=rotation});
                wake.Set();
            }
        }
        public bool Submit(DriverCommand command)
        {
            lock(gate)
            {
                if(stopping || failed || paced || pending.Count+completed.Count+(busy?1:0)>=30) return false;
                pending.Enqueue(new Job {generation=generation,command=command}); wake.Set(); return true;
            }
        }
        // The main thread samples controls. The model owner reads the latest
        // sample when each physics interval starts, independently of frame rate.
        public double Publish(DriverCommand command)
        {
            lock(gate)
            {
                // A failed step can arrive between DrainWorker and Publish.
                // Leave its original diagnostic queued for the session.
                if(!stopping && failed && completed.Count>0) return scheduledTime;
                if(stopping || failed || pending.Count!=0)
                    throw new InvalidOperationException("FMU worker is unavailable for paced driving.");
                latest=command;
                if(!paced)
                {
                    origin=Stopwatch.GetTimestamp(); issued=0; pacedStart=scheduledTime;
                    paced=true; wake.Set();
                }
                return pacedStart+(Stopwatch.GetTimestamp()-origin)/(double)Stopwatch.Frequency;
            }
        }
        public bool TryRead(out Result result)
        {
            lock(gate)
            {
                if(completed.Count>0) { result=completed.Dequeue(); return true; }
                result=default; return false;
            }
        }
        public void Pause()
        {
            // An in-flight step finishes normally and is still authoritative.
            lock(gate) { paced=false; pending.Clear(); }
        }
        void Run()
        {
            double time=0;
            try
            {
                while(true)
                {
                    Job job=default; bool found;
                    int wait=Timeout.Infinite;
                    lock(gate)
                    {
                        if(stopping) break;
                        found=pending.Count>0;
                        if(found) { job=pending.Dequeue(); busy=true; }
                        else if(paced)
                        {
                            double elapsed=(Stopwatch.GetTimestamp()-origin)/(double)Stopwatch.Frequency;
                            double remaining=issued*DrivingClock.Step-elapsed;
                            if(completed.Count>=30 || remaining < -.25)
                            {
                                paced=false; failed=true;
                                completed.Enqueue(new Result {error=new TimeoutException("FMU driving clock overrun.")});
                            }
                            else if(remaining<=0)
                            {
                                job=new Job {generation=generation,command=latest};
                                issued++; found=true; busy=true;
                            }
                            else wait=Math.Max(1,(int)Math.Ceiling(remaining*1000));
                        }
                        if(found) scheduledTime=job.reset?0:time+DrivingClock.Step;
                    }
                    if(!found) { wake.WaitOne(wait); continue; }
                    var result=new Result {reset=job.reset,command=job.command};
                    try
                    {
                        if(job.reset) { model.Reset(job.position,job.rotation); time=0; }
                        else { model.Step(job.command,(float)DrivingClock.Step,1,0); time+=DrivingClock.Step; }
                        result.state=model.State; result.time=time;
                    }
                    catch(Exception error) { result.error=error; }
                    lock(gate)
                    {
                        busy=false;
                        if(!stopping && job.generation==generation)
                        {
                            completed.Enqueue(result);
                            if(result.error!=null) { paced=false; failed=true; pending.Clear(); }
                        }
                    }
                }
            }
            finally { model.Dispose(); wake.Dispose(); }
        }
        public void Dispose()
        {
            lock(gate)
            {
                if(stopping) return;
                stopping=true; pending.Clear(); wake.Set();
            }
            // Never dispose the FMU under an executing fmi2DoStep. If the solver is
            // stuck, its background owner retains it and cleans up when it returns.
            thread.Join(5000);
        }
    }
}
