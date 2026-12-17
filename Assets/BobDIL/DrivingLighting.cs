using UnityEngine;
using UnityEngine.Rendering;

namespace BobDIL
{
    // Presentation only. The model, cone coordinates and driver timing are untouched.
    public sealed class DrivingLighting : MonoBehaviour
    {
        AmbientMode ambientMode;
        Color sky,equator,ground,fogColor;
        int aa;
        Light sun;
        float sunIntensity;
        Color sunColor; Quaternion sunRotation;
        GameObject fill;
        Material oldSky,daySky;
        bool oldFog; FogMode oldFogMode; float oldStart,oldEnd;
        Camera view; CameraClearFlags oldClear; float oldFar;
        void Awake()
        {
            ambientMode=RenderSettings.ambientMode; sky=RenderSettings.ambientSkyColor;
            equator=RenderSettings.ambientEquatorColor; ground=RenderSettings.ambientGroundColor;
            fogColor=RenderSettings.fogColor; aa=QualitySettings.antiAliasing;
            oldSky=RenderSettings.skybox;oldFog=RenderSettings.fog;oldFogMode=RenderSettings.fogMode;
            oldStart=RenderSettings.fogStartDistance;oldEnd=RenderSettings.fogEndDistance;
            daySky=OutdoorMaterials.Sky();RenderSettings.skybox=daySky;
            RenderSettings.fog=true;RenderSettings.fogMode=FogMode.Linear;RenderSettings.fogStartDistance=350;RenderSettings.fogEndDistance=950;
            view=Camera.main;if(view!=null){oldClear=view.clearFlags;oldFar=view.farClipPlane;view.clearFlags=CameraClearFlags.Skybox;view.farClipPlane=1500;}
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=new Color(.43f,.50f,.60f);
            RenderSettings.ambientEquatorColor=new Color(.24f,.27f,.30f);
            RenderSettings.ambientGroundColor=new Color(.13f,.13f,.12f);
            RenderSettings.fogColor=new Color(.64f,.73f,.81f);
            QualitySettings.antiAliasing=4;
            foreach(var light in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude,FindObjectsSortMode.None))
                if(light.type==LightType.Directional && light.gameObject.layer!=31) { sun=light; break; }
            if(sun!=null)
            {
                sunIntensity=sun.intensity; sunColor=sun.color;sunRotation=sun.transform.rotation;sun.transform.rotation=Quaternion.LookRotation(-OutdoorMaterials.SunDirection);
                sun.intensity=1.3f; sun.color=new Color(1,.99f,.97f);
            }
            fill=new GameObject("Driving fill light"); fill.transform.SetParent(transform,false);
            fill.transform.rotation=Quaternion.Euler(25,145,0);
            var rim=fill.AddComponent<Light>(); rim.type=LightType.Directional;
            rim.color=new Color(.78f,.86f,1); rim.intensity=.12f; rim.cullingMask=~(1<<31);
        }
        void OnDestroy()
        {
            RenderSettings.ambientMode=ambientMode; RenderSettings.ambientSkyColor=sky;
            RenderSettings.ambientEquatorColor=equator; RenderSettings.ambientGroundColor=ground;
            RenderSettings.fogColor=fogColor; QualitySettings.antiAliasing=aa;
            RenderSettings.skybox=oldSky;RenderSettings.fog=oldFog;RenderSettings.fogMode=oldFogMode;
            RenderSettings.fogStartDistance=oldStart;RenderSettings.fogEndDistance=oldEnd;
            if(view!=null){view.clearFlags=oldClear;view.farClipPlane=oldFar;}
            if(daySky!=null)Destroy(daySky);
            if(sun!=null) { sun.intensity=sunIntensity; sun.color=sunColor;sun.transform.rotation=sunRotation; }
        }
    }
}
