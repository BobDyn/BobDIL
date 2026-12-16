using System;
using UnityEngine;

namespace BobDIL
{
    // Offline USGS bare-earth elevations. Presentation only: never modifies FMU states.
    [Serializable] public sealed class CampusElevation
    {
        public string schema,source,verticalDatum,acquired;
        public float originElevationMetres,sourceResolutionMetres,minX,minZ,step;
        public int width,height;
        [NonSerialized] float[] samples;
        static CampusElevation cached;static TextAsset cachedRaster;static string cachedMetadata;
        public static CampusElevation Load()
        {
            var metadata=Resources.Load<TextAsset>("Environment/Campus/elevation");
            var raster=Resources.Load<TextAsset>("Environment/Campus/elevation-grid");
            if(metadata==null||raster==null)throw new InvalidOperationException("Campus elevation data is missing.");
            string json=metadata.text;
            if(cached!=null&&json==cachedMetadata&&raster==cachedRaster)return cached;
            var field=JsonUtility.FromJson<CampusElevation>(json);
            if(field.schema!="bobdil.elevation.v1"||field.width<2||field.height<2||field.step<=0)
                throw new InvalidOperationException("Invalid campus elevation grid.");
            byte[] bytes=raster.bytes;
            if(bytes.Length!=checked(field.width*field.height*4))throw new InvalidOperationException("Truncated campus elevation grid.");
            if(!BitConverter.IsLittleEndian)for(int i=0;i<bytes.Length;i+=4)Array.Reverse(bytes,i,4);
            field.samples=new float[field.width*field.height];Buffer.BlockCopy(bytes,0,field.samples,0,bytes.Length);
            foreach(float value in field.samples)if(float.IsNaN(value)||float.IsInfinity(value)||Mathf.Abs(value)>1000)
                throw new InvalidOperationException("Invalid campus elevation sample.");
            cached=field;cachedMetadata=json;cachedRaster=raster;return field;
        }
        public float Height(float x,float z)
        {
            float u=Mathf.Clamp((x-minX)/step,0,width-1),v=Mathf.Clamp((z-minZ)/step,0,height-1);
            int i=Mathf.Min((int)u,width-2),j=Mathf.Min((int)v,height-2);u-=i;v-=j;
            int k=j*width+i;
            return Mathf.Lerp(Mathf.Lerp(samples[k],samples[k+1],u),Mathf.Lerp(samples[k+width],samples[k+width+1],u),v);
        }
    }
}
