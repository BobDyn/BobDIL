using UnityEngine;

namespace BobDIL
{
    // Analytic damped oscillator: stable even when the rendering frame rate drops.
    public sealed class BarrierSpring
    {
        public Vector3 Offset {get;private set;}
        public Vector3 Velocity {get;private set;}
        public bool Moving=>Offset.sqrMagnitude+Velocity.sqrMagnitude>1e-7f;
        public void Kick(Vector3 impulse) {Velocity=Vector3.ClampMagnitude(Velocity+impulse,3);}
        public void Step(float dt)
        {
            if(!ConfigGeometry.Finite(dt)||dt<=0) return;
            const float damping=5,frequency=12;
            float decay=Mathf.Exp(-damping*dt),c=Mathf.Cos(frequency*dt),s=Mathf.Sin(frequency*dt);
            Vector3 a=Offset,b=(Velocity+damping*a)/frequency;
            Offset=Vector3.ClampMagnitude(decay*(a*c+b*s),.32f);
            Velocity=decay*((frequency*b-damping*a)*c-(frequency*a+damping*b)*s);
            if(!Moving) {Offset=Vector3.zero;Velocity=Vector3.zero;}
        }
    }
}
