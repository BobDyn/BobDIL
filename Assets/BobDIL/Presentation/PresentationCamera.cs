using UnityEngine;

namespace BobDIL
{
    [RequireComponent(typeof(Camera))]
    public sealed class PresentationCamera : MonoBehaviour
    {
        Material finish;
        void OnEnable()
        {
            var camera=GetComponent<Camera>(); camera.allowHDR=true; camera.allowMSAA=true;
            camera.renderingPath=RenderingPath.Forward;
            var shader=Resources.Load<Shader>("BobDILFinish");
            if(shader!=null && shader.isSupported) finish=new Material(shader) {hideFlags=HideFlags.HideAndDontSave};
        }
        void OnRenderImage(RenderTexture source,RenderTexture destination)
        {
            if(finish!=null) Graphics.Blit(source,destination,finish); else Graphics.Blit(source,destination);
        }
        void OnDisable()
        {
            if(finish!=null) { if(Application.isPlaying) Destroy(finish); else DestroyImmediate(finish); }
        }
    }
}
