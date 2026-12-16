using System;
using UnityEngine;

namespace BobDIL
{
    // Render-only history. Predicted values never enter the FMU or race timing.
    public sealed class DrivingPresentation
    {
        public const double MaximumPrediction=.100;
        readonly DrivingState[] states=new DrivingState[8];
        readonly double[] times=new double[8];
        int count;
        Vector3 correction;
        Quaternion rotationCorrection=Quaternion.identity;
        DrivingState displayed;
        double lastTarget;
        bool rendered;
        public double PredictionSeconds { get; private set; }
        public bool Holding => PredictionSeconds>MaximumPrediction;
        public bool Reconciling => correction.sqrMagnitude>1e-6f || Quaternion.Angle(rotationCorrection,Quaternion.identity)>.05f;
        public void Reset(DrivingState state,double time=0)
        {
            count=1; states[0]=state; times[0]=time; displayed=state;
            correction=Vector3.zero; rotationCorrection=Quaternion.identity;
            PredictionSeconds=0; rendered=false;
        }
        public void Add(DrivingState state,double time)
        {
            if(count==0) { Reset(state,time); return; }
            if(time<=times[count-1]) throw new ArgumentException("Presentation samples must advance simulation time.");
            if(count==states.Length)
            {
                Array.Copy(states,1,states,0,count-1); Array.Copy(times,1,times,0,count-1); count--;
            }
            states[count]=state; times[count++]=time;
            if(rendered && (PredictionSeconds>0 || Reconciling))
            {
                var corrected=Evaluate(lastTarget);
                correction=displayed.position-corrected.position;
                rotationCorrection=displayed.rotation*Quaternion.Inverse(corrected.rotation);
                // Large discontinuities are not disguised as a long drive through space.
                if(correction.magnitude>2 || Quaternion.Angle(rotationCorrection,Quaternion.identity)>45)
                { correction=Vector3.zero; rotationCorrection=Quaternion.identity; }
            }
        }
        public DrivingState Sample(double targetTime,float frameTime)
        {
            if(count==0) return default;
            PredictionSeconds=Math.Max(0,targetTime-times[count-1]);
            var value=Evaluate(targetTime);
            float decay=Mathf.Exp(-Mathf.Max(0,frameTime)/.06f);
            correction*=decay;
            rotationCorrection=Quaternion.Slerp(Quaternion.identity,rotationCorrection,decay);
            value.position+=correction; value.rotation=rotationCorrection*value.rotation;
            displayed=value; lastTarget=targetTime; rendered=true; return value;
        }
        DrivingState Evaluate(double time)
        {
            if(time<=times[0]) return states[0];
            for(int i=1;i<count;i++)
                if(time<=times[i]) return Blend(states[i-1],states[i],(float)((time-times[i-1])/(times[i]-times[i-1])));
            var latest=states[count-1];
            if(count<2) return latest;
            float horizon=(float)Math.Min(MaximumPrediction,Math.Max(0,time-times[count-1]));
            // Least-squares velocity fit through the newest point, using up to four
            // completed states (~25 ms). This preserves lateral motion in a slide.
            Vector3 velocity=Vector3.zero,angular=Vector3.zero;
            Vector4 spin=Vector4.zero;
            float denominator=0;
            for(int i=Math.Max(0,count-4);i<count-1;i++)
            {
                float t=(float)(times[i]-times[count-1]); denominator+=t*t;
                velocity+=(states[i].position-latest.position)*t;
                Quaternion delta=states[i].rotation*Quaternion.Inverse(latest.rotation);
                delta.ToAngleAxis(out float degrees,out Vector3 axis);
                if(degrees>180) degrees-=360;
                if(Mathf.Abs(degrees)>.0001f) angular+=axis*(degrees*Mathf.Deg2Rad*t);
                spin+=(states[i].wheelAngles-latest.wheelAngles)*t;
            }
            velocity=Vector3.ClampMagnitude(velocity/denominator,100);
            angular=Vector3.ClampMagnitude(angular/denominator,20);
            latest.position+=velocity*horizon;
            if(angular.sqrMagnitude>1e-8f)
                latest.rotation=Quaternion.AngleAxis(angular.magnitude*horizon*Mathf.Rad2Deg,angular.normalized)*latest.rotation;
            latest.wheelAngles+=spin*(horizon/denominator);
            return latest;
        }
        public static DrivingState Blend(DrivingState a,DrivingState b,float t)
        {
            var value=b;
            value.position=Vector3.Lerp(a.position,b.position,t); value.rotation=Quaternion.Slerp(a.rotation,b.rotation,t);
            value.wheelAngles=Vector4.Lerp(a.wheelAngles,b.wheelAngles,t); value.wheelSteer=Vector4.Lerp(a.wheelSteer,b.wheelSteer,t);
            value.handwheelAngle=Mathf.Lerp(a.handwheelAngle,b.handwheelAngle,t);
            value.distance=Mathf.Lerp(a.distance,b.distance,t); value.steeringAngle=Mathf.Lerp(a.steeringAngle,b.steeringAngle,t);
            return value;
        }
    }
}
