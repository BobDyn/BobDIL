using System;
using UnityEngine;

namespace BobDIL
{
    // Cached, offline GIS data. Coordinates are metres from Speedway / 21st,
    // rotated 5.1912 degrees from true north to align with the campus street grid.
    [Serializable] public sealed class CampusLayout
    {
        [Serializable] public sealed class Ring {public Vector2[] points;}
        [Serializable] public sealed class Building
        {
            public string name,abbr,source,id;
            public float height;public int style;
            public Vector2 center,min,max;
            public Ring[] rings;public Vector2[] roof;
        }
        [Serializable] public sealed class Road
        {
            public string name;public float width;public bool brick,path;public Vector2[] points;
        }
        public string schema;public double originLongitude,originLatitude,northRotationDegrees;
        public Building[] buildings;public Road[] roads,route;public Vector2[] centerline;
        static CampusLayout cached;static string cachedText;
        public static CampusLayout Load()
        {
            var asset=Resources.Load<TextAsset>("Environment/Campus/campus");
            if(asset==null)throw new InvalidOperationException("Mapped UT campus data is missing.");
            string source=asset.text;
            if(cached==null||!string.Equals(cachedText,source,StringComparison.Ordinal))
            {
                cached=JsonUtility.FromJson<CampusLayout>(source);cachedText=source;
                if(cached.schema!="bobdil.campus.v1")throw new InvalidOperationException("Unsupported campus geometry.");
            }
            return cached;
        }
        public static Vector3 World(Vector2 p,float y=0)=>new Vector3(p.x,y,p.y);
        public static float Distance(Vector2 p,Vector2 a,Vector2 b)
        {var d=b-a;return Vector2.Distance(p,a+d*Mathf.Clamp01(Vector2.Dot(p-a,d)/Mathf.Max(d.sqrMagnitude,.0001f)));}
        public bool NearRoad(Vector2 p,float extra=0)
        {
            foreach(var road in roads)for(int i=1;i<road.points.Length;i++)
                if(Distance(p,road.points[i-1],road.points[i])<road.width/2+extra)return true;
            return false;
        }
        public bool InsideBuilding(Vector2 p,float margin=0)
        {
            foreach(var b in buildings)
            {
                if(p.x<b.min.x-margin||p.x>b.max.x+margin||p.y<b.min.y-margin||p.y>b.max.y+margin)continue;
                bool inside=false;
                foreach(var ring in b.rings)
                {
                    var pts=ring.points;
                    for(int i=0,j=pts.Length-1;i<pts.Length;j=i++)
                    {
                        var a=pts[i];var c=pts[j];
                        if(margin>0&&Distance(p,a,c)<margin)return true;
                        if((a.y>p.y)!=(c.y>p.y)&&p.x<(c.x-a.x)*(p.y-a.y)/(c.y-a.y)+a.x)inside=!inside;
                    }
                }
                if(inside)return true;
            }
            return false;
        }
    }
}
