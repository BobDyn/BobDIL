using System.Collections.Generic;
using UnityEngine;
namespace BobDIL
{
    // Curved sidewall markings rotate with the wheel; they do not affect dynamics.
    public sealed class TireSidewall : MonoBehaviour
    {
        Font font;Mesh mesh;Material material;float radius,half;bool building;
        public void Build(float tireRadius,float halfWidth)
        {
            radius=tireRadius;half=halfWidth;
            font=Resources.Load<Font>("Menu/Inter");
            material=new Material(Resources.Load<Shader>("BobDILTireLettering")){hideFlags=HideFlags.HideAndDontSave};
            mesh=new Mesh{name="Curved tire markings",hideFlags=HideFlags.HideAndDontSave};
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;gameObject.AddComponent<MeshRenderer>().sharedMaterial=material;
            Font.textureRebuilt+=FontChanged;Rebuild();
        }
        void FontChanged(Font changed){if(changed==font&&!building)Rebuild();}
        void Rebuild()
        {
            building=true;
            font.RequestCharactersInTexture("HOOSIER16 x 7.5-10  R20",96,FontStyle.Bold);
            material.mainTexture=font.material.mainTexture;
            var vertices=new List<Vector3>();var uv=new List<Vector2>();var triangles=new List<int>();
            void Word(string text,float centre,float height)
            {
                float scale=height/96,total=0;
                foreach(char c in text)if(font.GetCharacterInfo(c,out var glyph,96,FontStyle.Bold))total+=glyph.advance*scale;
                for(int side=-1;side<=1;side+=2)
                {
                    float pen=-total*.5f;
                    foreach(char c in text)
                    {
                        if(!font.GetCharacterInfo(c,out var g,96,FontStyle.Bold))continue;
                        float angle=centre+(pen+g.advance*scale*.5f)/(radius*.79f)*side;
                        Vector3 radial=new Vector3(0,Mathf.Cos(angle),Mathf.Sin(angle));
                        Vector3 tangent=new Vector3(0,-Mathf.Sin(angle),Mathf.Cos(angle))*side;
                        Vector3 origin=new Vector3(side*(half+.0008f),0,0)+radial*(radius*.79f-height*.32f);
                        int start=vertices.Count;
                        vertices.Add(origin+tangent*((g.minX-g.advance*.5f)*scale)+radial*(g.minY*scale));
                        vertices.Add(origin+tangent*((g.minX-g.advance*.5f)*scale)+radial*(g.maxY*scale));
                        vertices.Add(origin+tangent*((g.maxX-g.advance*.5f)*scale)+radial*(g.maxY*scale));
                        vertices.Add(origin+tangent*((g.maxX-g.advance*.5f)*scale)+radial*(g.minY*scale));
                        uv.AddRange(new[]{g.uvBottomLeft,g.uvTopLeft,g.uvTopRight,g.uvBottomRight});triangles.AddRange(new[]{start,start+1,start+2,start,start+2,start+3});
                        pen+=g.advance*scale;
                    }
                }
            }
            Word("HOOSIER",0,.024f);Word("16 x 7.5-10  R20",Mathf.PI,.008f);
            mesh.Clear();mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();building=false;
        }
        void OnDestroy()
        {
            Font.textureRebuilt-=FontChanged;
            Release(mesh);Release(material);
        }
        static void Release(Object obj){if(obj==null)return;if(Application.isPlaying)Destroy(obj);else DestroyImmediate(obj);}
    }
}
