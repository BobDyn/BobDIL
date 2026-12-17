using UnityEngine;

namespace BobDIL
{
    public enum DrivingView { Cockpit, Chase, Bonnet }
    public sealed class DrivingCamera : MonoBehaviour
    {
        public Transform target;
        public DrivingView mode=DrivingView.Cockpit;
        public float fov=70,seatHeight=.48f,seatForward=-.18f;
        public bool lookBack;
        [System.NonSerialized] public bool menuPreview;
        bool snap=true;
        Camera cameraComponent;
        int sceneMask;bool hasSceneMask;
        public int SceneMask
        {
            get
            {
                if(cameraComponent==null)cameraComponent=GetComponent<Camera>();
                if(!hasSceneMask){sceneMask=cameraComponent.cullingMask;hasSceneMask=true;}
                return sceneMask;
            }
        }
        public void ApplyVisibility()
        {
            int mask=SceneMask;
            // The menu owns a separate preview camera. Do not draw the entire
            // driving campus underneath that opaque UI and preview texture.
            cameraComponent.cullingMask=menuPreview?0:mask&~(1<<31);
        }
        void OnDisable(){if(cameraComponent!=null&&hasSceneMask)cameraComponent.cullingMask=sceneMask;}
        public void Cycle() { SetMode((DrivingView)(((int)mode+1)%3)); }
        public void SetMode(DrivingView next) { mode=next; snap=true; }
        public void Snap() { snap=true; }
        void LateUpdate() { Apply(Time.unscaledDeltaTime); }
        public void Apply(float dt)
        {
            if(target==null) return;
            if(cameraComponent==null) cameraComponent=GetComponent<Camera>();
            ApplyVisibility();
            cameraComponent.fieldOfView=fov;
            if(menuPreview)
            {
                cameraComponent.fieldOfView=48;
                Vector3 focus=target.position+Vector3.up*.15f;
                Vector3 offset=target.rotation*new Vector3(3.0f,1.55f,3.5f);
                transform.SetPositionAndRotation(focus+offset,Quaternion.LookRotation(-offset,Vector3.up));
                return;
            }
            Quaternion heading=target.rotation;
            if(lookBack) heading*=Quaternion.Euler(0,180,0);
            Vector3 position; Quaternion rotation;
            if(mode==DrivingView.Chase)
            {
                position=target.position+heading*new Vector3(0,1.65f,-4.2f);
                rotation=Quaternion.LookRotation(target.position+Vector3.up*.25f-position,Vector3.up);
                float alpha=snap?1:1-Mathf.Exp(-10*dt);
                transform.position=Vector3.Lerp(transform.position,position,alpha);
                transform.rotation=Quaternion.Slerp(transform.rotation,rotation,alpha);
            }
            else
            {
                Vector3 offset=mode==DrivingView.Cockpit ? new Vector3(0,seatHeight,seatForward) : new Vector3(0,.25f,.72f);
                position=target.TransformPoint(offset); rotation=heading*Quaternion.Euler(mode==DrivingView.Cockpit?3:0,0,0);
                transform.SetPositionAndRotation(position,rotation);
            }
            snap=false;
        }
    }
}
