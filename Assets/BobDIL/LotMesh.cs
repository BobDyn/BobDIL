using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BobDIL
{
    // Small shared meshes: instance counts do not multiply mesh allocations.
    public sealed class LotMesh
    {
        readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<int> triangles=new List<int>();
        readonly List<Vector2> uv=new List<Vector2>();
        readonly List<Color> colors=new List<Color>();
        public void Triangle(Vector3 a,Vector3 b,Vector3 c,Color color)
        {
            int n=vertices.Count;vertices.AddRange(new[]{a,b,c});triangles.AddRange(new[]{n,n+1,n+2});
            uv.AddRange(new[]{Vector2.zero,Vector2.up,Vector2.one});colors.AddRange(new[]{color,color,color});
        }
        public void DrapedQuad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,System.Func<Vector3,Vector3> project,float spacing=2)
        {
            int rows=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(Vector3.Distance(a,d),Vector3.Distance(b,c))/spacing));
            int columns=Mathf.Max(1,Mathf.CeilToInt(Mathf.Max(Vector3.Distance(a,b),Vector3.Distance(d,c))/spacing));
            for(int i=0;i<rows;i++)for(int j=0;j<columns;j++)
            {
                Vector3 P(float u,float v)=>project(Vector3.Lerp(Vector3.Lerp(a,b,u),Vector3.Lerp(d,c,u),v));
                float u=j/(float)columns,v=i/(float)rows,un=(j+1f)/columns,vn=(i+1f)/rows;
                Quad(P(u,v),P(un,v),P(un,vn),P(u,vn),Color.white);
            }
        }
        public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color)
        {
            int n=vertices.Count; vertices.AddRange(new[]{a,b,c,d});
            triangles.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
            uv.AddRange(new[]{new Vector2(0,0),new Vector2(0,1),new Vector2(1,1),new Vector2(1,0)});
            for(int i=0;i<4;i++) colors.Add(color);
        }
        public void Box(Vector3 center,Vector3 size)
        {
            Vector3 l=center-size/2,h=center+size/2;Color c=Color.white;
            Quad(new Vector3(l.x,l.y,l.z),new Vector3(l.x,h.y,l.z),new Vector3(h.x,h.y,l.z),new Vector3(h.x,l.y,l.z),c);
            Quad(new Vector3(h.x,l.y,h.z),new Vector3(h.x,h.y,h.z),new Vector3(l.x,h.y,h.z),new Vector3(l.x,l.y,h.z),c);
            Quad(new Vector3(l.x,l.y,h.z),new Vector3(l.x,h.y,h.z),new Vector3(l.x,h.y,l.z),new Vector3(l.x,l.y,l.z),c);
            Quad(new Vector3(h.x,l.y,l.z),new Vector3(h.x,h.y,l.z),new Vector3(h.x,h.y,h.z),new Vector3(h.x,l.y,h.z),c);
            Quad(new Vector3(l.x,h.y,l.z),new Vector3(l.x,h.y,h.z),new Vector3(h.x,h.y,h.z),new Vector3(h.x,h.y,l.z),c);
            Quad(new Vector3(l.x,l.y,h.z),new Vector3(l.x,l.y,l.z),new Vector3(h.x,l.y,l.z),new Vector3(h.x,l.y,h.z),c);
        }
        public void Tube(Vector3 a,Vector3 b,float bottom,float top,int sides=8)
        {
            Vector3 axis=(b-a).normalized,u=Vector3.Cross(axis,Mathf.Abs(axis.y)<.9f?Vector3.up:Vector3.right).normalized,v=Vector3.Cross(axis,u);
            for(int i=0;i<sides;i++)
            {
                float angle=i*Mathf.PI*2/sides,next=(i+1)*Mathf.PI*2/sides;
                Vector3 p=u*Mathf.Cos(angle)+v*Mathf.Sin(angle),q=u*Mathf.Cos(next)+v*Mathf.Sin(next);
                Quad(a+p*bottom,a+q*bottom,b+q*top,b+p*top,Color.white);
            }
        }
        public void Ring(float height,Vector2[] profile,int sides=28)
        {
            int start=vertices.Count;
            for(int i=0;i<sides;i++) foreach(var p in profile)
            {
                float a=i*Mathf.PI*2/sides;
                vertices.Add(new Vector3(Mathf.Cos(a)*p.y,height+p.x,Mathf.Sin(a)*p.y));
                uv.Add(new Vector2(i/(float)sides,p.x)); colors.Add(Color.white);
            }
            for(int i=0;i<sides;i++) for(int j=0;j<profile.Length-1;j++)
            {
                int a=start+i*profile.Length+j,b=start+(i+1)%sides*profile.Length+j;
                triangles.AddRange(new[]{a,a+1,b,b,a+1,b+1});
            }
        }
        public Mesh Build(string name)
        {
            var m=new Mesh{name=name,hideFlags=HideFlags.HideAndDontSave};
            if(vertices.Count>65535) m.indexFormat=IndexFormat.UInt32;
            m.SetVertices(vertices);m.SetTriangles(triangles,0);m.SetUVs(0,uv);m.SetColors(colors);m.RecalculateNormals();m.RecalculateTangents();m.RecalculateBounds();return m;
        }
        public static Mesh Tires()
        {
            var m=new LotMesh();
            for(int i=0;i<3;i++) m.Ring(i*.225f,new[]{new Vector2(.025f,.16f),new Vector2(.005f,.25f),new Vector2(.026f,.315f),new Vector2(.06f,.337f),new Vector2(.17f,.337f),new Vector2(.204f,.315f),new Vector2(.22f,.25f),new Vector2(.20f,.16f),new Vector2(.025f,.16f)});
            return m.Build("Three recycled tires");
        }
    }
}
