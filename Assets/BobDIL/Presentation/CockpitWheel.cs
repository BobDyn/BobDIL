using System.Collections.Generic;
using UnityEngine;

namespace BobDIL
{
    // A visible control reference for the adjustable driver eye position.
    public sealed class CockpitWheel : MonoBehaviour
    {
        Transform wheel;
        Mesh mesh;
        Material material;
        VehicleVisuals visuals;
        public void Build(Shader shader)
        {
            visuals=GetComponent<VehicleVisuals>();
            if(visuals!=null&&visuals.HasPresentation)return;
            var obj=new GameObject("Driver steering wheel"); wheel=obj.transform; wheel.SetParent(transform,false);
            wheel.localPosition=new Vector3(0,.22f,.32f);
            var vertices=new List<Vector3>(); var triangles=new List<int>();
            for(int i=0;i<40;i++) for(int j=0;j<8;j++)
            {
                float a=i*Mathf.PI/20,b=j*Mathf.PI/4,r=.105f+.012f*Mathf.Cos(b);
                vertices.Add(new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,Mathf.Sin(b)*.012f));
            }
            for(int i=0;i<40;i++) for(int j=0;j<8;j++)
            {
                int a=i*8+j,b=((i+1)%40)*8+j,c=((i+1)%40)*8+(j+1)%8,d=i*8+(j+1)%8;
                triangles.AddRange(new[] {a,b,c,a,c,d});
            }
            mesh=new Mesh {name="Driver wheel"}; mesh.SetVertices(vertices); mesh.SetTriangles(triangles,0); mesh.RecalculateNormals();
            material=new Material(shader!=null?shader:Shader.Find("Standard")) {color=new Color(.08f,.10f,.12f)};
            material.SetFloat("_Glossiness",.35f);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh; obj.AddComponent<MeshRenderer>().sharedMaterial=material;
            for(int i=0;i<3;i++)
            {
                var spoke=GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(spoke.GetComponent<Collider>());
                spoke.name="Steering spoke"; spoke.transform.SetParent(wheel,false);
                float angle=(i*120+90)*Mathf.Deg2Rad;
                spoke.transform.localPosition=new Vector3(Mathf.Cos(angle)*.05f,Mathf.Sin(angle)*.05f,0);
                spoke.transform.localRotation=Quaternion.Euler(0,0,i*120+90);
                spoke.transform.localScale=new Vector3(.10f,.014f,.015f);
                spoke.GetComponent<Renderer>().sharedMaterial=material;
            }
            Set(0);
        }
        public void Set(float input) { SetAngle(input*160*Mathf.Deg2Rad); }
        public void SetAngle(float radians) { if(visuals!=null&&visuals.HasPresentation)visuals.SetDriverSteering(radians);if(wheel!=null) wheel.localRotation=Quaternion.Euler(-15,0,-radians*Mathf.Rad2Deg); }
        void OnDestroy() { if(mesh!=null) Destroy(mesh); if(material!=null) Destroy(material); }
    }
}
