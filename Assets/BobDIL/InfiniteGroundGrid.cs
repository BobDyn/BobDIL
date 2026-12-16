using UnityEngine;
using UnityEngine.Rendering;

namespace BobDIL
{
    // One quad follows each rendering camera; the shader uses stationary world coordinates.
    // Its edge always lies beyond the camera's far plane, including in Scene view.
    [ExecuteAlways]
    public sealed class InfiniteGroundGrid : MonoBehaviour
    {
        Mesh mesh;
        Material material;
        void OnEnable()
        {
            var shader=Resources.Load<Shader>("BobDILWorldGrid");
            if(shader==null) { Debug.LogError("BobDIL world grid shader is missing.",this); return; }
            mesh=new Mesh {name="World grid quad",hideFlags=HideFlags.HideAndDontSave};
            mesh.vertices=new[] {new Vector3(-1,0,-1),new Vector3(-1,0,1),new Vector3(1,0,1),new Vector3(1,0,-1)};
            mesh.triangles=new[] {0,1,2,0,2,3}; mesh.RecalculateNormals(); mesh.RecalculateBounds();
            material=new Material(shader) {hideFlags=HideFlags.HideAndDontSave};
            var filter=GetComponent<MeshFilter>();
            if(filter==null) filter=gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh=mesh;
            var renderer=GetComponent<MeshRenderer>();
            if(renderer==null) renderer=gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material; renderer.shadowCastingMode=ShadowCastingMode.Off;
            Camera.onPreCull+=PrepareCamera;
        }
        void PrepareCamera(Camera camera)
        {
            Vector3 p=camera.transform.position;
            transform.position=new Vector3(Mathf.Floor(p.x/10)*10,-.02f,Mathf.Floor(p.z/10)*10);
            transform.rotation=Quaternion.identity;
            float radius=Mathf.Max(100,camera.farClipPlane*1.1f+20);
            transform.localScale=new Vector3(radius,1,radius);
        }
        void OnDisable()
        {
            Camera.onPreCull-=PrepareCamera;
            Release(mesh); Release(material); mesh=null; material=null;
        }
        static void Release(Object value)
        {
            if(value==null) return;
            if(Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }
    }
}
