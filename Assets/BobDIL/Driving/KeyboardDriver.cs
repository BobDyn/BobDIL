using System;
using UnityEngine;

namespace BobDIL
{
    public enum DriverAction { Throttle,Brake,Left,Right,BrakeHold,Reverse,Neutral,Camera,Cockpit,LookBack,Reset,Pause,Settings,Record }
    [Serializable] public sealed class DriverKey { public DriverAction action; public KeyCode key; }
    [Serializable] public sealed class DriverSettings
    {
        public DriverKey[] keys;
        public float steeringResponse=2.8f,pedalResponse=6,cameraFov=70,seatHeight=.48f,seatForward=-.18f,volume=.25f;
        public int cameraMode=0;
        // Old PlayerPrefs omit these fields, so both instruments start visible.
        public bool hideHandwheelTorque,hideTireUtilization;
        public static DriverSettings Defaults()
        {
            KeyCode[] defaults={KeyCode.W,KeyCode.S,KeyCode.A,KeyCode.D,KeyCode.Space,
                KeyCode.G,KeyCode.N,KeyCode.C,KeyCode.Alpha1,KeyCode.V,KeyCode.R,KeyCode.P,KeyCode.Tab,KeyCode.F9};
            var settings=new DriverSettings {keys=new DriverKey[defaults.Length]};
            for(int i=0;i<defaults.Length;i++) settings.keys[i]=new DriverKey {action=(DriverAction)i,key=defaults[i]};
            return settings;
        }
    }
    public interface IDriverInput
    {
        DriverCommand Read(float dt);
        void Clear();
    }
    public sealed class DriverButtonLatch
    {
        public bool Pressed { get; private set; }
        bool blocked;
        public void Update(bool down,bool held,bool up)
        {
            if(blocked)
            {
                if(up || (!held && !down)) blocked=false;
                Pressed=false; return;
            }
            if(down) Pressed=true;
            if(up) Pressed=false;
        }
        public void Clear(bool physicallyHeld)
        {
            blocked|=Pressed || physicallyHeld;
            Pressed=false;
        }
    }
    public sealed class KeyboardDriver : IDriverInput
    {
        const string Preference="BobDIL.DriverSettings.ev.v2";
        public DriverSettings Settings { get; private set; }
        DriverCommand input;
        public float HandwheelLimitRadians { get; private set; }
        float referenceLock;
        public void ConfigureSteering(float referenceRadians,float limitRadians)
        {
            referenceLock=referenceRadians;
            HandwheelLimitRadians=limitRadians;
            input.steering=0;
        }
        public void ResumeSteering(float measuredRadians)
        {
            if(HandwheelLimitRadians>0) input.steering=Mathf.Clamp(measuredRadians/HandwheelLimitRadians,-1,1);
        }
        public static float AdvanceSteering(float value,float target,float dt,float response,float reference,float limit)
        {
            // A tap commands the same angular change at every lock setting.
            float rate=limit>0 ? response*reference/limit : response;
            return Mathf.MoveTowards(value,target,rate*dt*(target==0?1.35f:1));
        }
        readonly DriverButtonLatch[] buttons=new DriverButtonLatch[Enum.GetValues(typeof(DriverAction)).Length];
        // Capture edges every render frame, even when no simulation tick runs.
        // Clearing these latches requires a fresh press after focus loss/reset.
        public void UpdateButtons()
        {
            foreach(var binding in Settings.keys)
            {
                buttons[(int)binding.action].Update(Input.GetKeyDown(binding.key),Input.GetKey(binding.key),Input.GetKeyUp(binding.key));
            }
        }
        public KeyboardDriver()
        {
            for(int i=0;i<buttons.Length;i++) buttons[i]=new DriverButtonLatch();
            Settings=DriverSettings.Defaults();
            if(PlayerPrefs.HasKey(Preference))
            {
                try
                {
                    var saved=JsonUtility.FromJson<DriverSettings>(PlayerPrefs.GetString(Preference));
                    if(saved.keys!=null && saved.keys.Length==Settings.keys.Length) Settings=saved;
                }
                catch(Exception) { /* Old/invalid preferences fall back to usable keyboard defaults. */ }
            }
        }
        public KeyCode Key(DriverAction action) => Settings.keys[(int)action].key;
        public bool Down(DriverAction action) => Input.GetKeyDown(Key(action));
        public bool Held(DriverAction action) => buttons[(int)action].Pressed;
        public DriverCommand Read(float dt)
        {
            float target=(Held(DriverAction.Right)?1:0)-(Held(DriverAction.Left)?1:0);
            input.handwheelLimitRadians=HandwheelLimitRadians;
            input.steering=AdvanceSteering(input.steering,target,dt,Settings.steeringResponse,referenceLock,HandwheelLimitRadians);
            input.throttle=Mathf.MoveTowards(input.throttle,Held(DriverAction.Throttle)?1:0,Settings.pedalResponse*dt);
            input.brake=Mathf.MoveTowards(input.brake,Held(DriverAction.Brake)?1:0,Settings.pedalResponse*dt);
            input.brakeHold=Held(DriverAction.BrakeHold)?1:0;
            return input;
        }
        public void Clear()
        {
            input=default;
            foreach(var binding in Settings.keys) buttons[(int)binding.action].Clear(Input.GetKey(binding.key));
        }
        public void Save() { PlayerPrefs.SetString(Preference,JsonUtility.ToJson(Settings)); PlayerPrefs.Save(); }
        public void Defaults() { Settings=DriverSettings.Defaults(); Clear(); Save(); }
        public bool Bind(DriverAction action,KeyCode key)
        {
            foreach(var binding in Settings.keys)
                if(binding.action!=action && binding.key==key) return false;
            Settings.keys[(int)action].key=key; Save(); return true;
        }
    }
}
