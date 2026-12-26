using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BobDIL
{
    // Deterministic ornamental foliage. Near/far meshes share branch and leaf
    // locations; only tessellation changes, so the canopy does not disappear at LOD.
    public static class CannabisPlantMesh
    {
        public static void Build(int seed,bool distant,out Mesh stems,out Mesh leaves)
        {
            var rng=new System.Random(seed);
            float R(float a,float b)=>Mathf.Lerp(a,b,(float)rng.NextDouble());
            var wood=new LotMesh();
            var vertices=new List<Vector3>();var normals=new List<Vector3>();
            var uv=new List<Vector2>();var colors=new List<Color>();var indices=new List<int>();
            int across=distant?2:4,along=distant?2:5;
            void Leaf(Vector3 start,Vector3 direction,float size)
            {
                // Most leaves are oblique to the ground; individual blades bow
                // and twist instead of forming camera-facing flat billboards.
                Vector3 forward=(direction.normalized+Vector3.up*R(.65f,1.65f)).normalized;
                Vector3 right=Vector3.Cross(Vector3.up,forward).normalized;
                Vector3 normal=Vector3.Cross(forward,right).normalized;
                float twist=R(-.18f,.18f),droop=R(.08f,.24f),tone=R(.75f,1.10f);
                Color color=new Color(tone*R(.89f,1.03f),tone,tone*R(.83f,.96f),1);
                int first=vertices.Count;
                for(int y=0;y<=along;y++)for(int x=0;x<=across;x++)
                {
                    float u=x/(float)across,v=y/(float)along,side=u-.5f;
                    float bend=(.08f*Mathf.Sin(v*Mathf.PI)-droop*v*v+twist*side*v);
                    vertices.Add(start+size*(right*side+forward*v+normal*(bend-.10f*Mathf.Abs(side))));
                    normals.Add(normal);uv.Add(new Vector2(u,v));colors.Add(color);
                }
                for(int y=0;y<along;y++)for(int x=0;x<across;x++)
                {
                    int a=first+y*(across+1)+x,b=a+across+1;
                    indices.AddRange(new[]{a,b,a+1,a+1,b,b+1});
                }
            }
            float height=R(2.15f,2.65f),lean=R(-.09f,.09f),azimuth=R(0,Mathf.PI*2);
            Vector3 Spine(float y)=>new Vector3(Mathf.Sin(y*1.4f)*lean,y,Mathf.Sin(y)*lean*.7f);
            for(int i=0;i<12;i++)
            {
                float y=height*i/12,next=height*(i+1)/12;
                wood.Tube(Spine(y),Spine(next),Mathf.Lerp(.024f,.002f,y/height),Mathf.Lerp(.024f,.002f,next/height),distant?5:8);
            }
            for(int level=0;level<9;level++)for(int side=0;side<2;side++)
            {
                float y=height*(.16f+level*.083f)+R(-.04f,.04f);
                float angle=azimuth+level*1.42f+side*Mathf.PI+R(-.18f,.18f);
                Vector3 outward=new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                Vector3 lateral=Vector3.Cross(Vector3.up,outward);
                float reach=Mathf.Lerp(.83f,.13f,Mathf.Pow(level/8f,1.3f))*R(.85f,1.13f);
                Vector3 origin=Spine(y);
                Vector3 Branch(float t)=>origin+outward*reach*t+Vector3.up*(.10f*t+.43f*t*t);
                for(int segment=0;segment<5;segment++)
                {
                    float t=segment/5f,next=(segment+1)/5f;
                    wood.Tube(Branch(t),Branch(next),Mathf.Lerp(.009f,.0015f,t),Mathf.Lerp(.009f,.0015f,next),distant?4:6);
                    if(segment==0)continue;
                    for(int hand=-1;hand<=1;hand+=2)
                    {
                        Vector3 heading=(outward*.38f+lateral*hand*.82f).normalized;
                        Vector3 basePoint=Branch(t),petiole=basePoint+heading*R(.05f,.11f)+Vector3.up*.035f;
                        wood.Tube(basePoint,petiole,.002f,.001f,distant?3:5);
                        float size=R(.43f,.63f)*Mathf.Lerp(1,.65f,level/8f)*Mathf.Lerp(1,.75f,t);
                        Leaf(petiole,heading,size);
                    }
                }
                Leaf(Branch(1),outward,R(.27f,.39f)*Mathf.Lerp(1,.7f,level/8f));
            }
            // Compact new growth continues to the top of the central stem.
            for(int i=0;i<16;i++)
            {
                float y=height*(.48f+i*.031f),a=azimuth+i*2.4f;
                Vector3 direction=new Vector3(Mathf.Cos(a),.25f,Mathf.Sin(a));
                Leaf(Spine(y),direction,Mathf.Lerp(.40f,.16f,i/15f));
            }
            stems=wood.Build("Cannabis stems "+seed+(distant?" far":" near"));
            leaves=new Mesh{name="Cannabis fan leaves "+seed+(distant?" far":" near"),hideFlags=HideFlags.HideAndDontSave};
            if(vertices.Count>65535)leaves.indexFormat=IndexFormat.UInt32;
            leaves.SetVertices(vertices);leaves.SetNormals(normals);leaves.SetUVs(0,uv);leaves.SetColors(colors);
            leaves.SetTriangles(indices,0);leaves.RecalculateBounds();
            // Account for shader wind when Unity culls the shared instances.
            var bounds=leaves.bounds;bounds.Expand(.12f);leaves.bounds=bounds;
        }
    }
}
