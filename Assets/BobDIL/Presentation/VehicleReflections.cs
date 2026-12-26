using UnityEngine;
using UnityEngine.Rendering;

namespace BobDIL
{
    // Shared, static daylight. No realtime cubemap captures in the driving loop.
    public static class VehicleReflections
    {
        static Cubemap texture;
        static int users;
        public static void Attach(GameObject owner)
        {
            if(texture==null) texture=Build();
            users++;
            var probe=owner.AddComponent<ReflectionProbe>();
            probe.mode=ReflectionProbeMode.Custom; probe.customBakedTexture=texture;
            probe.size=Vector3.one*10000; probe.intensity=.8f;
            probe.boxProjection=false; probe.importance=1;
        }
        public static void Release()
        {
            if(--users>0) return;
            users=0;
            if(texture!=null) { if(Application.isPlaying) Object.Destroy(texture); else Object.DestroyImmediate(texture); }
            texture=null;
        }
        static Cubemap Build()
        {
            const int size=128;
            var panorama=OutdoorMaterials.Panorama;
            var map=new Cubemap(size,TextureFormat.RGBAHalf,true) {name="BobDIL daylight reflections",hideFlags=HideFlags.HideAndDontSave};
            for(int face=0;face<6;face++)
            {
                var pixels=new Color[size*size];
                for(int y=0;y<size;y++) for(int x=0;x<size;x++)
                {
                    float u=2*(x+.5f)/size-1,v=2*(y+.5f)/size-1;
                    Vector3 d;
                    switch(face)
                    {
                        case 0:d=new Vector3(1,-v,-u);break; case 1:d=new Vector3(-1,-v,u);break;
                        case 2:d=new Vector3(u,1,v);break; case 3:d=new Vector3(u,-1,-v);break;
                        case 4:d=new Vector3(u,-v,1);break; default:d=new Vector3(-u,-v,-1);break;
                    }
                    d.Normalize();
                    Color color=d.y<0 ? Color.Lerp(new Color(.055f,.06f,.065f),new Color(.18f,.20f,.18f),Mathf.Pow(1+d.y,5))
                        : Color.Lerp(new Color(.52f,.63f,.72f),new Color(.13f,.29f,.52f),Mathf.Pow(d.y,.5f));
                    float cloud=Mathf.Pow(Mathf.Max(0,Mathf.Sin(d.x*9+d.z*6)*Mathf.Cos(d.z*12-d.y*8)),3)*Mathf.Clamp01(d.y*4);
                    float sun=Mathf.Pow(Mathf.Max(0,Vector3.Dot(d,new Vector3(-.38f,.72f,.57f).normalized)),500);
                    if(panorama!=null && panorama.isReadable && d.y>0)
                    {
                        float longitude=Mathf.Atan2(d.z,d.x)/(2*Mathf.PI)+.5f,latitude=Mathf.Asin(d.y)/Mathf.PI+.5f;
                        color=panorama.GetPixelBilinear(longitude,latitude)*OutdoorMaterials.SkyExposure;
                        color.r=Mathf.Min(color.r,8);color.g=Mathf.Min(color.g,8);color.b=Mathf.Min(color.b,8);
                        pixels[y*size+x]=color;
                    }
                    else pixels[y*size+x]=color+Color.white*(cloud*.25f+sun*3);

                }
                map.SetPixels(pixels,(CubemapFace)face);
            }
            map.Apply(true,false); return map;
        }
    }
}
