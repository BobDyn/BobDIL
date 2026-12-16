using System;
using UnityEngine;

namespace BobDIL
{
    // Synthetic placeholder feedback. Replace this independently of the vehicle solver.
    public sealed class PracticeAudio : MonoBehaviour
    {
        AudioSource motor,wind;
        AudioClip motorClip,windClip;
        void Awake()
        {
            const int rate=24000;
            float[] tone=new float[rate],noise=new float[rate];
            var random=new System.Random(418); float filtered=0;
            for(int i=0;i<rate;i++)
            {
                double phase=2*Math.PI*350*i/rate;
                tone[i]=(float)(.35*Math.Sin(phase)+.12*Math.Sin(phase*2)+.06*Math.Sin(phase*4));
                filtered=.9f*filtered+.1f*((float)random.NextDouble()*2-1); noise[i]=filtered;
            }
            motorClip=AudioClip.Create("Placeholder EV motor",rate,1,rate,false); motorClip.SetData(tone,0);
            windClip=AudioClip.Create("Wind",rate,1,rate,false); windClip.SetData(noise,0);
            motor=gameObject.AddComponent<AudioSource>(); wind=gameObject.AddComponent<AudioSource>();
            motor.clip=motorClip; wind.clip=windClip; motor.loop=wind.loop=true;
            motor.spatialBlend=wind.spatialBlend=0; motor.volume=wind.volume=0; motor.Play(); wind.Play();
        }
        public void Set(DrivingState state,DriverCommand input,bool running,float volume)
        {
            if(motor==null) return;
            motor.pitch=Mathf.Clamp(.5f+state.motorSpeedRadPerSec/500,.5f,3);
            motor.volume=running ? volume*Mathf.Clamp01(Mathf.Abs(state.speed)/2)*(.08f+.22f*input.throttle) : 0;
            wind.volume=running ? volume*Mathf.Clamp01(Mathf.Abs(state.speed)/45)*.4f : 0;
        }
        void OnDestroy()
        {
            if(motorClip!=null) Destroy(motorClip); if(windClip!=null) Destroy(windClip);
        }
    }
}
