using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace BobDIL
{
    public sealed class DrivingTelemetry : IDisposable
    {
        StreamWriter writer;
        double nextSample,nextFlush;
        public string Path { get; private set; }
        public bool Recording => writer!=null;
        public void Start()
        {
            Dispose();
            string directory=System.IO.Path.Combine(Application.persistentDataPath,"Sessions");
            Directory.CreateDirectory(directory);
            Path=System.IO.Path.Combine(directory,"practice-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".csv");
            writer=new StreamWriter(Path,false);
            writer.WriteLine("time_s,steering,throttle,brake,brake_hold,direction_request,direction_actual,x_m,y_m,z_m,yaw_deg,speed_m_s,accel_m_s2,track_offset_m,lap,lap_valid");
            nextSample=nextFlush=0;
        }
        public void Sample(double time,DriverCommand command,DrivingState state,float offset,PracticeLaps laps)
        {
            if(writer==null || time+1e-9<nextSample) return;
            nextSample=time+.05;
            writer.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "{0:F4},{1:F5},{2:F5},{3:F5},{4:F5},{5},{6},{7:F5},{8:F5},{9:F5},{10:F4},{11:F5},{12:F5},{13:F5},{14},{15}",
                time,command.steering,command.throttle,command.brake,command.brakeHold,(int)command.direction,(int)state.direction,
                state.position.x,state.position.y,state.position.z,state.rotation.eulerAngles.y,state.speed,state.acceleration,
                offset,laps.Completed+1,laps.Valid?1:0));
            if(time>=nextFlush) { writer.Flush(); nextFlush=time+1; }
        }
        public void Flush() { writer?.Flush(); }
        public void Dispose() { var old=writer; writer=null; old?.Dispose(); }
    }
}
