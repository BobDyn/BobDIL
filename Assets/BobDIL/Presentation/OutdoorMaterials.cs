using UnityEngine;
namespace BobDIL
{
    public static class OutdoorMaterials
    {
        static Vector3 sunDirection;
        public const float SkyExposure=1.25f;
        public static Texture2D Panorama=>Resources.Load<Texture2D>("Environment/daylight");
        public static Material Sky()
        {
            var material=new Material(Resources.Load<Shader>("BobDILDaySky")){hideFlags=HideFlags.HideAndDontSave};
            var panorama=Panorama;if(panorama!=null){material.SetTexture("_SkyTex",panorama);material.SetFloat("_Photographic",1);material.SetFloat("_Exposure",SkyExposure);}
            return material;
        }
        public static Vector3 SunDirection
        {
            get
            {
                if(sunDirection.sqrMagnitude>.5f)return sunDirection;
                sunDirection=new Vector3(-.38f,.72f,.57f).normalized;
                var panorama=Panorama;if(panorama==null||!panorama.isReadable)return sunDirection;
                Color[] pixels=panorama.GetPixels();float best=0;
                for(int y=panorama.height/2;y<panorama.height;y++)for(int x=0;x<panorama.width;x++)
                {
                    Color c=pixels[y*panorama.width+x];float energy=c.r+c.g+c.b;
                    if(energy<=best)continue;best=energy;
                    float longitude=((x+.5f)/panorama.width-.5f)*Mathf.PI*2,latitude=((y+.5f)/panorama.height-.5f)*Mathf.PI;
                    sunDirection=new Vector3(Mathf.Cos(latitude)*Mathf.Cos(longitude),Mathf.Sin(latitude),Mathf.Cos(latitude)*Mathf.Sin(longitude));
                }
                return sunDirection;
            }
        }
    }
}
