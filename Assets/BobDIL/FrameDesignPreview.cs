using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace BobDIL
{
    // Isolated render layer: editing never moves the session's car or camera.
    public sealed class FrameDesignPreview : IDisposable
    {
        readonly GameObject root,cameraObject,lightObject,stage;
        readonly TestLotEnvironment lot;
        float lotGround=float.NaN;
        readonly Light[] sceneLights;
        readonly bool[] sceneEnabled;
        Light previewSun;
        readonly Camera sessionCamera;
        readonly int originalMask;
        public readonly VehicleVisuals Visuals;
        public readonly Camera Camera;
        public RenderTexture Texture { get; private set; }
        public float Distance=4.3f;
        public Quaternion Rotation { get; private set; } = Quaternion.Euler(8,215,0);
        Quaternion grabRotation;
        Vector2 grabCursor;
        Vector3 orbitPivot,grabCameraPosition,grabFocus;
        bool orbiting,hasFocus;
        Vector3 focus,vehicleCenter;
        public Vector3 OrbitPivot=>orbitPivot;
        Bounds vehicleBounds;
        float fitDistance,lastAspect;
        bool previewDirty=true,hasRendered;
        Matrix4x4 renderedView,renderedProjection;
        double nextPreviewRender;
        public FrameDesignPreview(VehicleVisuals source,Camera sessionCamera)
        {
            var sceneSun=RenderSettings.sun;
            this.sessionCamera=sessionCamera;
            var driving=sessionCamera.GetComponent<DrivingCamera>();
            originalMask=driving!=null?driving.SceneMask:sessionCamera.cullingMask;
            sessionCamera.cullingMask=originalMask & ~(1<<31);
            if(driving!=null)driving.ApplyVisibility();
            root=new GameObject("Frame design preview") {hideFlags=HideFlags.HideAndDontSave,layer=31};
            Visuals=root.AddComponent<VehicleVisuals>();
            Visuals.vehicleConfig=source.vehicleConfig; Visuals.frameConfig=source.frameConfig; Visuals.surfaceShader=source.surfaceShader;
            Visuals.presentationConfig=source.presentationConfig;
            cameraObject=new GameObject("Frame design camera") {hideFlags=HideFlags.HideAndDontSave};
            Camera=cameraObject.AddComponent<Camera>(); Camera.enabled=false; Camera.cullingMask=1<<31;
            Camera.clearFlags=CameraClearFlags.Skybox;
            Camera.fieldOfView=35; Camera.nearClipPlane=.025f; Camera.farClipPlane=1900;
            cameraObject.AddComponent<PresentationCamera>();
            // Include hidden editor lights: FindObjectsByType omits them, but
            // they still illuminate the preview and can displace its shadow light.
            sceneLights=Resources.FindObjectsOfTypeAll<Light>().Where(light=>light.gameObject.scene.IsValid()||(light.gameObject.hideFlags&HideFlags.DontSave)!=0).ToArray();
            sceneEnabled=new bool[sceneLights.Length];
            lightObject=new GameObject("Daylight lighting") {hideFlags=HideFlags.HideAndDontSave};
            AddLight("Sunlight",new Vector3(48,-35,0),new Color(1,.99f,.97f),1.3f,true);
            AddLight("Cool fill",new Vector3(22,110,0),new Color(.78f,.86f,1),.12f,false);
            AddLight("Rim",new Vector3(20,190,0),new Color(.86f,.92f,1),.10f,false);
            stage=new GameObject("Preview test lot") {hideFlags=HideFlags.HideAndDontSave,layer=31};
            lot=stage.AddComponent<TestLotEnvironment>();
            cameraObject.AddComponent<Skybox>();
            Rebuild(source.Frame);
            RenderSettings.sun=sceneSun;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload+=Dispose;
#endif
        }
        void AddLight(string name,Vector3 angles,Color color,float intensity,bool shadows)
        {
            var obj=new GameObject(name) {hideFlags=HideFlags.HideAndDontSave,layer=31}; obj.transform.SetParent(lightObject.transform,false);
            obj.transform.rotation=shadows?Quaternion.LookRotation(-OutdoorMaterials.SunDirection):Quaternion.Euler(angles);
            var light=obj.AddComponent<Light>(); light.type=LightType.Directional; light.color=color; light.intensity=intensity;
            if(shadows)previewSun=light;
            light.cullingMask=1<<31; light.renderMode=LightRenderMode.ForcePixel;
            light.shadows=shadows?LightShadows.Soft:LightShadows.None; light.shadowStrength=.85f;
            light.shadowBias=.015f; light.shadowNormalBias=.08f;
        }
        public void Rebuild(FrameConfig frame)
        {
            previewDirty=true;
            Visuals.Rebuild(frame);
            foreach(var child in root.GetComponentsInChildren<Transform>()) child.gameObject.layer=31;
            float ground=float.PositiveInfinity;
            var hardpoints=Visuals.Vehicle.Hardpoints();
            foreach(var wheel in Visuals.Vehicle.wheels) ground=Mathf.Min(ground,Visuals.DesignToWorld(hardpoints[wheel.center]).y-wheel.radius_m);
            if(float.IsNaN(lotGround)||Mathf.Abs(ground-lotGround)>.001f)
            {
                lotGround=ground;
                lot.Build(new Bounds(new Vector3(0,ground,0),new Vector3(84,0,112)));
                cameraObject.GetComponent<Skybox>().material=lot.Sky;
            }
            Bounds bounds=new Bounds(Vector3.zero,Vector3.zero);
            foreach(var point in Visuals.Vehicle.Hardpoints()) bounds.Encapsulate(Visuals.DesignToWorld(point.Value));
            vehicleCenter=bounds.center; if(!hasFocus){focus=vehicleCenter;hasFocus=true;}
            vehicleBounds=new Bounds(focus,Vector3.zero);
            foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>()) vehicleBounds.Encapsulate(renderer.bounds);
        }
        public void Prepare(int width,int height,float composition=0)
        {
            width=Mathf.Clamp(width,64,1920); height=Mathf.Clamp(height,64,1440);
            if(Texture==null || Texture.width!=width || Texture.height!=height)
            {
                previewDirty=true; hasRendered=false;
                if(Texture!=null) { Camera.targetTexture=null; Texture.Release(); Release(Texture); }
                Texture=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB) {name="Frame designer",antiAliasing=4}; Texture.Create(); Camera.targetTexture=Texture;
            }
            Camera.aspect=width/(float)height;
            float tangent=Mathf.Tan(Camera.fieldOfView*Mathf.Deg2Rad*.5f),fit=0;
            for(int x=-1;x<=1;x+=2) for(int y=-1;y<=1;y+=2) for(int z=-1;z<=1;z+=2)
            {
                Vector3 corner=vehicleBounds.center+Vector3.Scale(vehicleBounds.extents,new Vector3(x,y,z));
                Vector3 local=Quaternion.Inverse(Rotation)*(corner-focus);
                fit=Mathf.Max(fit,Mathf.Max(Mathf.Abs(local.x)/(tangent*Camera.aspect),Mathf.Abs(local.y)/tangent)*1.12f-local.z);
            }
            if(fitDistance<=0 || Mathf.Abs(Camera.aspect-lastAspect)>.001f) fitDistance=fit;
            lastAspect=Camera.aspect;
            float distance=Distance/4.3f*fitDistance;
            Camera.transform.SetPositionAndRotation(focus+Rotation*(Vector3.back*distance+Vector3.right*composition),Rotation);
        }
        public void SetBodyworkVisible(bool visible)
        {
            if(Visuals.BodyworkVisible==visible)return;
            Visuals.SetBodyworkVisible(visible);previewDirty=true;fitDistance=0;
            vehicleBounds=new Bounds(focus,Vector3.zero);
            foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>())vehicleBounds.Encapsulate(renderer.bounds);
        }
        public Vector3 Project(Vector3 point,Rect rect)
        {
            var p=Camera.WorldToViewportPoint(Visuals.DesignToWorld(point));
            return new Vector3(rect.x+p.x*rect.width,rect.y+(1-p.y)*rect.height,p.z);
        }
        public void BeginOrbit(Vector2 viewport)
        {
            grabRotation=Rotation;grabCursor=viewport;
            grabCameraPosition=Camera.transform.position;grabFocus=focus;
            // Change the pivot without snapping the camera or recentering the hit.
            orbitPivot=TryPickSurface(viewport,out Vector3 surface)?surface:focus;
            orbiting=true;
        }

        public bool TryPickSurface(Vector2 viewport,out Vector3 point)
        {
            Ray ray=Camera.ViewportPointToRay(new Vector3(viewport.x,viewport.y,0));
            float nearest=float.PositiveInfinity;
            // Intersect the visible meshes only on grab. No colliders or physics
            // state are added to the driving scene.
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var renderer=filter.GetComponent<Renderer>();
                if(renderer==null || !renderer.enabled || !filter.gameObject.activeInHierarchy) continue;
                var mesh=filter.sharedMesh; if(mesh==null) continue;
                var vertices=mesh.vertices; var indices=mesh.triangles;
                Vector3 origin=filter.transform.InverseTransformPoint(ray.origin);
                Vector3 direction=filter.transform.InverseTransformVector(ray.direction);
                for(int t=0;t<indices.Length;t+=3)
                {
                    Vector3 a=vertices[indices[t]],b=vertices[indices[t+1]],c=vertices[indices[t+2]];
                    Vector3 ab=b-a,ac=c-a,p=Vector3.Cross(direction,ac);
                    float determinant=Vector3.Dot(ab,p); if(Mathf.Abs(determinant)<1e-9f) continue;
                    float inv=1/determinant; Vector3 offset=origin-a;
                    float u=Vector3.Dot(offset,p)*inv; if(u<0||u>1) continue;
                    Vector3 q=Vector3.Cross(offset,ab); float v=Vector3.Dot(direction,q)*inv;
                    if(v<0||u+v>1) continue;
                    float distance=Vector3.Dot(ac,q)*inv;
                    if(distance>0 && distance<nearest) nearest=distance;
                }
            }
            bool hit=!float.IsPositiveInfinity(nearest);
            point=hit?ray.GetPoint(nearest):Vector3.zero;
            return hit;
        }
        public void Orbit(Vector2 viewport)
        {
            if(!orbiting)return;
            Vector2 drag=viewport-grabCursor;
            Quaternion turn=Quaternion.AngleAxis(drag.x*180,Vector3.up)
                *Quaternion.AngleAxis(-drag.y*180,grabRotation*Vector3.right);
            Rotation=turn*grabRotation;
            focus=orbitPivot+turn*(grabFocus-orbitPivot);
            Camera.transform.SetPositionAndRotation(orbitPivot+turn*(grabCameraPosition-orbitPivot),Rotation);
        }
        public void SetView(Vector3 angles)
        {
            Rotation=Quaternion.Euler(angles); focus=vehicleCenter; orbiting=false; Distance=4.3f; fitDistance=0;
        }
        // The lot and vehicle are static until edited or orbited. Keep the last
        // image instead of drawing the entire campus on every GUI repaint.
        public bool RenderIfChanged()
        {
            if(hasRendered && Application.isPlaying && !Application.isFocused) return false;
            bool cameraChanged=renderedView!=Camera.worldToCameraMatrix || renderedProjection!=Camera.projectionMatrix;
            if(!previewDirty && !cameraChanged) return false;
            if(!previewDirty && Time.realtimeSinceStartupAsDouble<nextPreviewRender) return false;
            Render();
            return true;
        }
        public void Render(bool includePreview=true)
        {
            void Layer(int layer) {foreach(var item in root.GetComponentsInChildren<Transform>())item.gameObject.layer=layer;foreach(var item in stage.GetComponentsInChildren<Transform>())item.gameObject.layer=layer;}
            if(!includePreview)Layer(30);
            // Preview daylight is independent of the session and restored after rendering.
            var previousSun=RenderSettings.sun;
            var mode=RenderSettings.ambientMode; var ambient=RenderSettings.ambientLight; bool fog=RenderSettings.fog;
            var fogMode=RenderSettings.fogMode;var fogColor=RenderSettings.fogColor;float fogStart=RenderSettings.fogStartDistance,fogEnd=RenderSettings.fogEndDistance;
            int lights=QualitySettings.pixelLightCount; float shadowDistance=QualitySettings.shadowDistance;
            try
            {
                for(int i=0;i<sceneLights.Length;i++) if(sceneLights[i]!=null)
                { sceneEnabled[i]=sceneLights[i].enabled; sceneLights[i].enabled=false; }
                RenderSettings.sun=previewSun;
                RenderSettings.ambientMode=AmbientMode.Flat; RenderSettings.ambientLight=new Color(.23f,.27f,.32f); RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogStartDistance=350;RenderSettings.fogEndDistance=950;RenderSettings.fogColor=new Color(.64f,.73f,.81f);
                QualitySettings.pixelLightCount=Mathf.Max(4,lights); QualitySettings.shadowDistance=120;
                Camera.Render();
                if(includePreview)
                {
                    renderedView=Camera.worldToCameraMatrix; renderedProjection=Camera.projectionMatrix;
                    previewDirty=false; hasRendered=true;
                    nextPreviewRender=Time.realtimeSinceStartupAsDouble+1.0/30;
                }
            }
            finally
            {
                if(!includePreview)Layer(31);
                for(int i=0;i<sceneLights.Length;i++) if(sceneLights[i]!=null) sceneLights[i].enabled=sceneEnabled[i];
                RenderSettings.sun=previousSun;
                RenderSettings.ambientMode=mode; RenderSettings.ambientLight=ambient; RenderSettings.fog=fog;RenderSettings.fogMode=fogMode;RenderSettings.fogColor=fogColor;RenderSettings.fogStartDistance=fogStart;RenderSettings.fogEndDistance=fogEnd;
                QualitySettings.pixelLightCount=lights; QualitySettings.shadowDistance=shadowDistance;
            }
        }
        static void Release(UnityEngine.Object value)
        {
            if(value==null) return;
            if(Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value);
        }
        bool disposed;
        public void Dispose()
        {
            if(disposed)return;disposed=true;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload-=Dispose;
#endif
            if(sessionCamera!=null)
            {
                sessionCamera.cullingMask=originalMask;
                var driving=sessionCamera.GetComponent<DrivingCamera>();if(driving!=null)driving.ApplyVisibility();
            }
            if(Camera!=null) Camera.targetTexture=null;
            if(Texture!=null) { Texture.Release(); Release(Texture); }
            Release(root); Release(cameraObject); Release(lightObject); Release(stage);
        }
    }
}
