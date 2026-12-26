using System;
using System.Collections.Generic;
using UnityEngine;

namespace BobDIL
{
    public enum FmuVehicleLayout { CompactDIL, LiteDIL, FullMBD }
    // FMI calls remain on one owning thread (the driving worker in a live session).
    // Only value-type Unity math is used here. CVODE inside this export owns
    // adaptive integration; BobDIL exchanges commands/telemetry at 120 Hz.
    public sealed class CompactFmuModel : IDrivingModel
    {
        readonly string directory;
        readonly Vector3 visualOrigin;
        readonly float handwheelLimit;
        readonly FmuVehicleLayout layout;
        FmuSession fmu;
        uint[] inputRefs,outputRefs;
        readonly double[] input=new double[3];
        readonly double[] previousInput=new double[3], slopes=new double[3];
        double[] output;
        int forceOffset;
        TireEnvelope frontEnvelope,rearEnvelope;

        // MF5.2 pure-slip D at zero camber. These FMU outputs precede road scaling.
        // The actual combined-slip curve can go beyond this reference ellipse.
        struct TireEnvelope
        {
            float minimum,nominalX,nominalY,x1,x2,y1,y2;
            public static bool TryRead(FmuSession fmu,string axle,out TireEnvelope result)
            {
                result=default;
                string prefix="pVehicle.chassis."+axle+"Axle.tire.force.";
                string[] fields={"setup.FNOMIN","setup.FZMIN","fxPure.LFZO","fxPure.LMUX",
                    "fxPure.PDX1","fxPure.PDX2","fyPure.LFZO","fyPure.LMUY","fyPure.PDY1","fyPure.PDY2"};
                uint[] refs=new uint[fields.Length];
                for(int i=0;i<fields.Length;i++)
                {
                    string name=prefix+fields[i];
                    if(!fmu.HasReal(name,"parameter")) return false;
                    refs[i]=fmu.ResolveReal(name);
                }
                var p=new double[fields.Length];
                fmu.GetReal(refs,p);
                foreach(double value in p) if(!ConfigGeometry.Finite((float)value)) return false;
                if(p[0]<=0 || p[1]<0 || p[2]<=0 || p[6]<=0) return false;
                result=new TireEnvelope {
                    minimum=(float)p[1],nominalX=(float)(p[0]*p[2]),nominalY=(float)(p[0]*p[6]),
                    x1=(float)(p[3]*p[4]),x2=(float)(p[3]*p[5]),
                    y1=(float)(p[7]*p[8]),y2=(float)(p[7]*p[9])
                };
                return true;
            }
            public Vector2 Peaks(float load)
            {
                if(load<=.001f) return Vector2.zero;
                float eval=Mathf.Max(load,minimum);
                return new Vector2(load*Mathf.Abs(x1+x2*(eval/nominalX-1)),
                                   load*Mathf.Abs(y1+y2*(eval/nominalY-1)));
            }
        }
        void AddTireChannels(List<string> names)
        {
            forceOffset=-1;
            if(layout!=FmuVehicleLayout.LiteDIL) return;
            string[] corners={"FL","FR","RL","RR"};
            int offset=names.Count;
            for(int i=0;i<4;i++)
            {
                names.Add($"chassis.tire{i+1}.Fx");
                names.Add($"chassis.tire{i+1}.Fy");
                names.Add("Fz_"+corners[i]);
            }
            for(int i=offset;i<names.Count;i++)
                if(!fmu.HasReal(names[i],"output")) { names.RemoveRange(offset,12); return; }
            forceOffset=offset;
        }
        DrivingState state;
        Vector3 designReference,translation;
        Quaternion worldRotation;
        Vector4 restSteer,previousWheelSpeed;
        public DrivingState State => state;
        public double Time => fmu==null ? 0 : fmu.Time;
        public CompactFmuModel(string directory,Vector3 visualOrigin,float handwheelLimit,FmuVehicleLayout layout=FmuVehicleLayout.CompactDIL)
        { this.directory=directory; this.visualOrigin=visualOrigin; this.handwheelLimit=handwheelLimit; this.layout=layout; }
        public static Vector3 ToUnity(double x,double y,double z) => new Vector3(-(float)y,(float)z,(float)x);
        internal static readonly string[] Commands={"steeringAngleCommand","acceleratorPedalCommand","brakePedalCommand"};
        internal static readonly string[] Reference={"chassis.chassisReferencePosition[1]","chassis.chassisReferencePosition[2]","chassis.chassisReferencePosition[3]"};
        internal static List<string> Channels(FmuVehicleLayout layout)
        {
            var names=new List<string>();
            bool lite=layout==FmuVehicleLayout.LiteDIL,full=layout==FmuVehicleLayout.FullMBD;
            for(int i=1;i<=3;i++) names.Add((lite||full)?$"chassis.chassisFrame.r_0[{i}]":$"position[{i}]"); // 0..2
            foreach(int row in new[] {1,3}) for(int col=1;col<=3;col++)
                names.Add((lite||full)?$"chassis.chassisFrame.R.T[{row},{col}]":$"orientation[{row},{col}]"); // 3..8
            if(full)
            {
                names.AddRange(new[]{"velX","velY","chassis.bodyVelocity[3]","yawVel","handwheelTorque"});
                foreach(string axle in new[]{"frAxleDW","rrAxleDW"})
                    foreach(string side in new[]{"left","right"})
                        names.Add($"chassis.{axle}.{side}Tire.wheelModel.hubAxis.w");
                names.AddRange(new[]{"leftSteerAngle","rightSteerAngle","handwheelAngle","motor.w"});
                return names;
            }
            names.AddRange(lite ? new[] {"chassis.core.velocity[1]","chassis.core.velocity[2]","chassis.core.velocity[3]","yawVel","handwheelTorque"}
                : new[] {"velX","velY","chassis.velocity[3]","yawVel","handwheelTorque"}); // 9..13
            for(int i=1;i<=4;i++) names.Add(lite?$"chassis.tire{i}.wheelModel.hubAxis.w":$"wheelSpeed[{i}]"); // 14..17
            if(lite)
            {
                // Contact-frame forward axes in world coordinates, including tire alignment.
                for(int i=1;i<=4;i++) for(int col=1;col<=3;col++) names.Add($"chassis.tire{i}.cpFrame.R.T[1,{col}]"); // 18..29
                names.Add("handwheelAngle"); names.Add("motor.w"); // 30..31
            }
            else
            {
                for(int i=1;i<=4;i++) for(int row=1;row<=2;row++) names.Add($"chassis.wheelRotation[{i},{row},1]"); // 18..25
                names.Add("chassis.handwheel"); // 26
            }
            return names;
        }
        public void Reset(Vector3 position,Quaternion rotation)
        {
            Dispose();
            try
            {
                fmu=new FmuSession(directory);
                inputRefs=Array.ConvertAll(Commands,name=>fmu.ResolveReal(name,true));
                var names=Channels(layout);
                AddTireChannels(names);
                outputRefs=new uint[names.Count]; output=new double[names.Count];
                for(int i=0;i<names.Count;i++) outputRefs[i]=fmu.ResolveReal(names[i]);
                fmu.SetReal(new[] {fmu.ResolveReal("initialVel")},new[] {0.0});
                Array.Clear(input,0,input.Length); fmu.SetReal(inputRefs,input); fmu.Initialize();
                Array.Clear(previousInput,0,previousInput.Length);
                var reference=new double[3];
                fmu.GetReal(Array.ConvertAll(Reference,name=>fmu.ResolveReal(name)),reference);
                designReference=ToUnity(reference[0],reference[1],reference[2]);
                Read();
                var nativeRotation=NativeRotation();
                // Start at the map's first gate and heading; keep the FMU's actual
                // vertical position/roll/pitch and flat-road datum (Modelica z=0).
                worldRotation=rotation*Quaternion.Inverse(Quaternion.Euler(0,nativeRotation.eulerAngles.y,0));
                Vector3 nativeRoot=NativePosition()+nativeRotation*(visualOrigin-designReference);
                Vector3 rotated=worldRotation*nativeRoot;
                translation=new Vector3(position.x-rotated.x,0,position.z-rotated.z);
                state=new DrivingState {direction=DriveSelection.Drive,hasWheelStates=true,hasHandwheelTorque=true};
                state.hasTireUtilization=forceOffset>=0 && TireEnvelope.TryRead(fmu,"front",out frontEnvelope)
                    && TireEnvelope.TryRead(fmu,"rear",out rearEnvelope);
                restSteer=WheelSteer(); previousWheelSpeed=WheelSpeed();
                UpdateState(0,DriveSelection.Drive);
            }
            catch { Dispose(); throw; }
        }
        void Read()
        {
            fmu.GetReal(outputRefs,output);
            foreach(double value in output)
                if(double.IsNaN(value) || double.IsInfinity(value)) throw new InvalidOperationException("FMU returned non-finite vehicle telemetry.");
        }
        Vector3 NativePosition() => ToUnity(output[0],output[1],output[2]);
        Quaternion NativeRotation()
        {
            Vector3 forward=ToUnity(output[3],output[4],output[5]),up=ToUnity(output[6],output[7],output[8]);
            if(forward.sqrMagnitude<.9f || up.sqrMagnitude<.9f || Mathf.Abs(Vector3.Dot(forward,up))>.05f)
                throw new InvalidOperationException("FMU returned an invalid chassis orientation.");
            return Quaternion.LookRotation(forward,up);
        }
        Vector4 WheelSpeed() => new Vector4((float)output[14],(float)output[15],(float)output[16],(float)output[17]);
        Vector4 WheelSteer()
        {
            if(layout==FmuVehicleLayout.FullMBD)
                return new Vector4(-(float)output[18],-(float)output[19],0,0);
            var angles=new Vector4();
            if(layout==FmuVehicleLayout.LiteDIL)
            {
                Quaternion toBody=Quaternion.Inverse(NativeRotation());
                for(int i=0;i<4;i++)
                {
                    Vector3 heading=toBody*ToUnity(output[18+3*i],output[19+3*i],output[20+3*i]);
                    angles[i]=Mathf.Atan2(heading.x,heading.z);
                }
            }
            else for(int i=0;i<4;i++) angles[i]=-Mathf.Atan2((float)output[19+2*i],(float)output[18+2*i]);
            return angles;
        }
        void UpdateState(float dt,DriveSelection direction)
        {
            Quaternion nativeRotation=NativeRotation();
            // Lite and full VehicleFMI report body velocity. Compact reports world velocity.
            float speed=layout!=FmuVehicleLayout.CompactDIL ? (float)output[9]
                : Vector3.Dot(ToUnity(output[9],output[10],output[11]),nativeRotation*Vector3.forward);
            float previousSpeed=state.speed;
            state.position=translation+worldRotation*(NativePosition()+nativeRotation*(visualOrigin-designReference));
            state.rotation=worldRotation*nativeRotation;
            state.speed=speed; state.acceleration=dt>0 ? (speed-previousSpeed)/dt : 0;
            state.yawRate=-(float)output[12]; state.handwheelTorque=(float)output[13];
            state.handwheelAngle=-(float)output[layout==FmuVehicleLayout.LiteDIL?30:layout==FmuVehicleLayout.FullMBD?20:26];
            if(state.hasTireUtilization)
                for(int i=0;i<4;i++)
                {
                    int j=forceOffset+3*i;
                    state.tireFx[i]=(float)output[j];
                    state.tireFy[i]=(float)output[j+1];
                    state.tireFz[i]=(float)output[j+2];
                    Vector2 peaks=(i<2?frontEnvelope:rearEnvelope).Peaks(state.tireFz[i]);
                    state.tirePeakX[i]=peaks.x;
                    state.tirePeakY[i]=peaks.y;
                }
            state.distance+=(speed+previousSpeed)*.5f*dt;
            state.wheelSteer=WheelSteer()-restSteer;
            state.steeringAngle=(state.wheelSteer.x+state.wheelSteer.y)*.5f;
            Vector4 speeds=WheelSpeed(); state.wheelAngles+=(previousWheelSpeed+speeds)*(.5f*dt); previousWheelSpeed=speeds;
            state.hasWheelStates=true; state.direction=direction;
            // Lite has a physical motor; the original Compact export has ideal wheel torques.
            state.motorSpeedRadPerSec=layout==FmuVehicleLayout.CompactDIL ? 0 : Mathf.Abs((float)output[layout==FmuVehicleLayout.FullMBD?21:31]);
        }
        public void Step(DriverCommand command,float dt,float grip,float rollingDrag)
        {
            if(fmu==null) throw new InvalidOperationException("FMU has not been initialized.");
            if(command.direction==DriveSelection.Reverse) throw new NotSupportedException("This FMU exposes no reverse command.");
            if(!ConfigGeometry.Finite(dt) || dt<=0 || dt>.05f) throw new ArgumentException("Invalid driving step.");
            // Keyboard positive-right -> BobLib positive-left handwheel radians.
            float limit=command.handwheelLimitRadians>0 ? command.handwheelLimitRadians : handwheelLimit;
            input[0]=-Mathf.Clamp(command.steering,-1,1)*limit;
            input[1]=command.direction==DriveSelection.Drive ? Mathf.Clamp01(command.throttle) : 0;
            input[2]=Mathf.Clamp01(Mathf.Max(command.brake,command.brakeHold));
            // Avoid float roundoff accumulating against the session's double clock.
            double step=Math.Abs(dt-DrivingClock.Step)<1e-8 ? DrivingClock.Step : dt;
            if(layout==FmuVehicleLayout.LiteDIL && fmu.ModelName=="BobLib.LiteDirect" &&
               fmu.CanInterpolateInputs && step==DrivingClock.Step)
            {
                // A causal ramp ends at this sample. The physics clock never
                // waits for the next control sample or extrapolates driver input.
                for(int i=0;i<input.Length;i++)slopes[i]=(input[i]-previousInput[i])/step;
                fmu.SetReal(inputRefs,previousInput);
                fmu.SetInputSlopes(inputRefs,slopes);
            }
            else fmu.SetReal(inputRefs,input);
            fmu.Step(step);
            Array.Copy(input,previousInput,input.Length);
            Read(); UpdateState(dt,command.direction);
        }
        public void Constrain(Vector3 position,Vector3 inwardNormal) =>
            throw new NotSupportedException("Compact DIL has no barrier-contact input; external pose clamping would replace its physics.");
        public void Dispose() { fmu?.Dispose(); fmu=null; }
    }
}
