using System;
using UnityEngine;

namespace BobDIL
{
    public sealed class DrivingClock
    {
        public const double Step=1.0/120;
        public double Accumulator { get; private set; }
        public double Dropped { get; private set; }
        public float Advance(double frameTime,Action tick)
        {
            if(double.IsNaN(frameTime) || double.IsInfinity(frameTime) || frameTime<0) throw new ArgumentException("Invalid frame duration.");
            if(frameTime>.25) { Dropped+=frameTime-.25; frameTime=.25; }
            Accumulator+=frameTime;
            int count=0;
            while(Accumulator+1e-10>=Step && count++<32)
            { tick(); Accumulator=Math.Max(0,Accumulator-Step); }
            return Mathf.Clamp01((float)(Accumulator/Step));
        }
        public void ResetInterpolation() { Accumulator=0; }
    }
    public enum DriveSelection { Reverse=-1, Neutral=0, Drive=1 }
    [Serializable] public struct DriverCommand
    {
        // Positive steering turns right. Pedals are normalized 0..1.
        public float steering, throttle, brake, brakeHold;
        // Zero preserves the provider calibration for non-keyboard drivers and recorded inputs.
        public float handwheelLimitRadians;
        public DriveSelection direction;
    }
    public struct DrivingState
    {
        public Vector3 position;
        public Quaternion rotation;
        public float speed, steeringAngle, yawRate, acceleration, motorSpeedRadPerSec, distance;
        public DriveSelection direction;
        public bool hasWheelStates;
        public Vector4 wheelAngles,wheelSteer;
        public float handwheelTorque,handwheelAngle;
        public bool hasHandwheelTorque,hasTireUtilization;
        // Contact axes in wheel order FL, FR, RL, RR. Value types cross the worker queue.
        public Vector4 tireFx,tireFy,tireFz,tirePeakX,tirePeakY;
    }
    public interface IDrivingModel : IDisposable
    {
        DrivingState State { get; }
        void Reset(Vector3 position, Quaternion rotation);
        void Step(DriverCommand command, float dt, float grip, float rollingDrag);
        void Constrain(Vector3 position, Vector3 inwardNormal);
    }

    // Intentionally simple: longitudinal acceleration + a planar bicycle model.
    // No tire solver, suspension solver or FMU required by the practice loop.
    public sealed class SimpleEvModel : IDrivingModel
    {
        readonly float wheelbase;
        DrivingState state;
        float heading;
        public DrivingState State => state;
        public SimpleEvModel(float wheelbase) { this.wheelbase=Mathf.Max(.5f,wheelbase); }
        public void Reset(Vector3 position, Quaternion rotation)
        {
            heading=rotation.eulerAngles.y*Mathf.Deg2Rad;
            state=new DrivingState {position=position,rotation=Quaternion.Euler(0,heading*Mathf.Rad2Deg,0),direction=DriveSelection.Drive};
        }
        public void Step(DriverCommand input,float dt,float grip,float rollingDrag)
        {
            if (!ConfigGeometry.Finite(dt) || dt<=0 || dt>.05f) throw new ArgumentException("Driving step must be in (0, 0.05] seconds.");
            float speed=state.speed, magnitude=Mathf.Abs(speed);
            int direction=Mathf.Clamp((int)input.direction,-1,1);
            // Opposite direction can only engage when nearly stationary.
            if ((direction<0 && speed>.5f) || (direction>0 && speed<-.5f)) direction=0;
            float drive=0;
            if (direction!=0)
            {
                float limit=direction<0 ? 9 : 45;
                float acceleration=direction<0 ? 3.5f : 7.5f;
                drive=Mathf.Sign(direction)*Mathf.Clamp01(input.throttle)
                    *acceleration*Mathf.Clamp01(1-magnitude/limit);
            }
            float braking=12*Mathf.Clamp01(Mathf.Max(input.brake,input.brakeHold))*grip;
            float drag=.12f+rollingDrag+.0008f*speed*speed;
            // Brakes and drag dissipate speed; neither can propel the car backwards.
            float next=speed+drive*dt;
            next=Mathf.MoveTowards(next,0,(braking+drag)*dt);
            next=Mathf.Clamp(next,-9,60);
            float maximum=Mathf.Min(32*Mathf.Deg2Rad,Mathf.Atan(9*grip*wheelbase/Mathf.Max(1,next*next)));
            float target=Mathf.Clamp(input.steering,-1,1)*maximum;
            state.steeringAngle=Mathf.MoveTowards(state.steeringAngle,target,1.7f*dt);
            float yaw=next/wheelbase*Mathf.Tan(state.steeringAngle);
            float middle=heading+yaw*dt*.5f;
            Vector3 delta=new Vector3(Mathf.Sin(middle),0,Mathf.Cos(middle))*((speed+next)*.5f*dt);
            state.position+=delta; heading=Mathf.Repeat(heading+yaw*dt+Mathf.PI,2*Mathf.PI)-Mathf.PI;
            state.rotation=Quaternion.Euler(0,heading*Mathf.Rad2Deg,0);
            state.acceleration=(next-speed)/dt; state.speed=next; state.yawRate=yaw;
            state.distance+=(speed+next)*.5f*dt; state.direction=(DriveSelection)direction;
            // No combustion idle or gear shifts; temporary fixed-reduction motor feedback.
            state.motorSpeedRadPerSec=Mathf.Abs(next)/.2045f*4;
        }
        public void Constrain(Vector3 position,Vector3 inwardNormal)
        {
            state.position=position;
            Vector3 velocity=state.rotation*Vector3.forward*state.speed;
            float outward=Mathf.Max(0,-Vector3.Dot(velocity,inwardNormal));
            if (outward>.01f)
            {
                Vector3 reflected=velocity+inwardNormal*(outward*1.18f);
                state.speed=Vector3.Dot(reflected,state.rotation*Vector3.forward);
            }
        }
        public void Dispose() { }
    }

    public sealed class PracticeLaps
    {
        public int Completed { get; private set; }
        public double Current { get; private set; }
        public double Last { get; private set; }
        public double Best { get; private set; }
        public bool Valid { get; private set; } = true;
        public bool LastValid { get; private set; }
        public string Reason { get; private set; }
        int nextGate=1;
        float previous;
        public void ResetAttempt(float progress=0)
        {
            Current=0; Valid=progress<.01f; Reason=Valid ? "" : "Reset away from start";
            previous=progress; nextGate=1;
        }
        public void Invalidate(string reason) { Valid=false; Reason=reason; }
        public void Step(float progress,double dt,bool offTrack)
        {
            Current+=dt;
            if(offTrack) Invalidate("Off track");
            float delta=progress-previous;
            if(delta<-.5f) delta+=1; else if(delta>.5f) delta-=1;
            if(delta<-.0005f) Invalidate("Wrong direction");
            if(Mathf.Abs(delta)>.08f) Invalidate("Skipped track section");
            int sector=Mathf.Clamp((int)(progress*8),0,7);
            int oldSector=Mathf.Clamp((int)(previous*8),0,7);
            if(delta>0 && sector!=oldSector)
            {
                if(sector==0 && previous>.8f && progress<.2f)
                {
                    // Settling/rolling a few millimetres behind the grid and
                    // crossing it again is not a completed lap attempt.
                    if(nextGate==1) { previous=progress; return; }
                    Last=Current; LastValid=Valid && nextGate==8;
                    if(LastValid && (Best==0 || Last<Best)) Best=Last;
                    Completed++; Current=0; Valid=!offTrack; Reason=offTrack ? "Off track" : ""; nextGate=1;
                }
                else if(sector==nextGate) nextGate++;
                else Invalidate("Missed checkpoint");
            }
            previous=progress;
        }
    }
}
