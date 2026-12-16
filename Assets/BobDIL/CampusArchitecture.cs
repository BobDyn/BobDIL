using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace BobDIL
{
    // Authored exterior proportions, referenced to photos; not survey dimensions.
    // Shared GIS footprints remain authoritative for placement and orientation.
    [Serializable] public sealed class CampusArchitecture
    {
        [Serializable] public sealed class Profile
        {
            public string abbreviation,reference,description;
            public float floorHeight,bayWidth,windowRatio,windowHeight,recess,bevel;
            public Color masonry,glass;public int masonryMode,mullions;
            public float[] windowPattern;
        }
        public string schema;public Profile[] profiles;
        public static CampusArchitecture Load()
        {
            var asset=Resources.Load<TextAsset>("Environment/Campus/architecture");
            if(asset==null)throw new InvalidOperationException("Offline campus architecture profiles are missing.");
            var data=JsonUtility.FromJson<CampusArchitecture>(asset.text);
            if(data.schema!="bobdil.architecture.v1")throw new InvalidOperationException("Unsupported campus architecture profiles.");
            return data;
        }
        public Profile Find(string abbreviation)
        {foreach(var p in profiles)if(p.abbreviation==abbreviation)return p;return null;}

        public static int Build(Transform parent,CampusLayout.Building building,Profile profile,
            Vector2 offset,float elevation,Func<Vector2,float> terrain,List<Object> owned,Renderer fallback)
        {
            var masonry=new LotMesh();var glass=new LotMesh();var frames=new LotMesh();
            int windows=0;
            foreach(var ring in building.rings)
            for(int i=0;i<ring.points.Length;i++)
            {
                Vector2 a=ring.points[i],b=ring.points[(i+1)%ring.points.Length];
                Vector2 direction=(b-a).normalized,outward=new Vector2(direction.y,-direction.x);
                float length=Vector2.Distance(a,b),height=building.height;
                Vector3 P(float u,float y,float depth=0)=>CampusLayout.World(a+direction*u-outward*depth+offset,elevation+y);
                void Rectangle(LotMesh mesh,float x0,float x1,float y0,float y1,float depth=0)
                {
                    if(x1-x0<.0001f||y1-y0<.0001f)return;
                    mesh.Quad(P(x0,y0,depth),P(x0,y1,depth),P(x1,y1,depth),P(x1,y0,depth),Color.white);
                }
                float bottom=Mathf.Min(0,Mathf.Min(terrain(a),terrain(b))-elevation)-.5f;
                Rectangle(masonry,0,length,bottom,0);
                if(length<profile.bayWidth*.65f)
                {Rectangle(masonry,0,length,0,height);continue;}
                int bays=Mathf.Max(1,Mathf.RoundToInt(length/profile.bayWidth));float bay=length/bays;
                bool atrium=building.abbr=="EER"&&height<30;
                int floors=Mathf.Max(1,Mathf.RoundToInt((height-.8f)/profile.floorHeight));
                float pitch=(height-.8f)/floors;
                for(int floor=0;floor<floors;floor++)
                for(int j=0;j<bays;j++)
                {
                    float lo=j*bay,hi=(j+1)*bay;
                    float ratio=atrium?.96f:profile.windowPattern!=null&&profile.windowPattern.Length>0?profile.windowPattern[(j+floor)%profile.windowPattern.Length]:profile.windowRatio;
                    float left=lo+bay*(1-ratio)*.5f,right=hi-bay*(1-ratio)*.5f;
                    float y0=floor*pitch,y1=(floor+1)*pitch;
                    float sill=y0+Mathf.Max(.55f,pitch-profile.windowHeight-.65f),head=Mathf.Min(y1-.45f,sill+profile.windowHeight);
                    if(atrium){sill=y0+.10f;head=y1-.10f;}
                    Rectangle(masonry,lo,hi,y0,sill);Rectangle(masonry,lo,hi,head,y1);
                    Rectangle(masonry,lo,left,sill,head);Rectangle(masonry,right,hi,sill,head);
                    // Real holes in the wall: sloping sills/reveals lead to inset glazing.
                    float bevel=Mathf.Min(profile.bevel,(head-sill)*.25f),depth=profile.recess;
                    Vector3 l0=P(left,sill),l1=P(left,head),r1=P(right,head),r0=P(right,sill);
                    Vector3 il0=P(left+bevel,sill+bevel,depth),il1=P(left+bevel,head-bevel,depth),
                        ir1=P(right-bevel,head-bevel,depth),ir0=P(right-bevel,sill+bevel,depth);
                    masonry.Quad(l1,il1,il0,l0,Color.white);masonry.Quad(r0,ir0,ir1,r1,Color.white);
                    masonry.Quad(il0,ir0,r0,l0,Color.white);masonry.Quad(r1,ir1,il1,l1,Color.white);
                    Rectangle(glass,left+bevel,right-bevel,sill+bevel,head-bevel,depth);
                    const float trim=.055f;
                    Rectangle(frames,left+bevel,left+bevel+trim,sill+bevel,head-bevel,depth-.015f);
                    Rectangle(frames,right-bevel-trim,right-bevel,sill+bevel,head-bevel,depth-.015f);
                    Rectangle(frames,left+bevel,right-bevel,sill+bevel,sill+bevel+trim,depth-.015f);
                    Rectangle(frames,left+bevel,right-bevel,head-bevel-trim,head-bevel,depth-.015f);
                    for(int m=1;m<=profile.mullions;m++)
                    {
                        float x=Mathf.Lerp(left+bevel,right-bevel,m/(profile.mullions+1f));
                        Rectangle(frames,x-trim*.5f,x+trim*.5f,sill+bevel,head-bevel,depth-.02f);
                    }
                    windows++;
                }
                Rectangle(masonry,0,length,height-.8f,height);
                // Cap and coping project slightly beyond the footprint without moving it.
                masonry.Quad(P(0,height,-.12f),P(0,height+.12f,-.12f),P(length,height+.12f,-.12f),P(length,height,-.12f),Color.white);
                masonry.Quad(P(0,height+.12f,-.12f),P(0,height+.12f,.3f),P(length,height+.12f,.3f),P(length,height+.12f,-.12f),Color.white);
            }
            var detail=new GameObject(building.abbr+" reference facade"){hideFlags=HideFlags.HideAndDontSave,layer=parent.gameObject.layer};
            detail.transform.SetParent(parent,false);
            Material Make(string name,string shader,Color color,float smooth,float metal)
            {
                var m=new Material(Shader.Find(shader)){name=name,color=color,hideFlags=HideFlags.HideAndDontSave,enableInstancing=true};
                if(m.HasProperty("_Mode"))m.SetFloat("_Mode",profile.masonryMode);
                if(m.HasProperty("_Glossiness"))m.SetFloat("_Glossiness",smooth);
                if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",metal);
                owned.Add(m);return m;
            }
            Renderer Part(string name,LotMesh source,Material material)
            {
                var go=new GameObject(name){hideFlags=HideFlags.HideAndDontSave,layer=parent.gameObject.layer};go.transform.SetParent(detail.transform,false);
                var mesh=source.Build(building.abbr+" "+name);owned.Add(mesh);go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;return r;
            }
            var renderers=new[]{Part("Masonry and recessed reveals",masonry,Make(building.abbr+" masonry","BobDIL/Campus Surface",profile.masonry,.18f,0)),
                Part("Inset glazing",glass,Make(building.abbr+" glazing","Standard",profile.glass,.72f,.25f)),
                Part("Window frames",frames,Make(building.abbr+" frames","Standard",new Color(.13f,.12f,.105f),.35f,.5f))};
            var lod=detail.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.12f,renderers),new LOD(.001f,new[]{fallback})});lod.RecalculateBounds();
            return windows;
        }
    }
}
