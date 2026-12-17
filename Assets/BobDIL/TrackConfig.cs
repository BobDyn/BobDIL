using System;
using UnityEngine;

namespace BobDIL
{
    [Serializable] public sealed class TrackConfig
    {
        public string schema,name,source_path,source_sha256,interpolator_sha256,coordinate_system;
        public bool closed;
        public string environment;
        public Vector2[] cones1,cones2,boundary1,boundary2;
        [Serializable] public struct Marker
        {
            public Vector2 position,axis;
            public bool pointer;
        }
        public Marker[] markers;
        public Vector2[] guide,timing;
        public bool IndependentMarkers => schema=="bobdil.markers.v1";

        static bool Finite(Vector2 p) => ConfigGeometry.Finite(p.x) && ConfigGeometry.Finite(p.y);
        void ValidateMarkers()
        {
            if(environment!="michigan" || markers==null || markers.Length==0 || guide==null ||
               guide.Length<5 || timing==null || timing.Length!=2 || !Finite(timing[0]) ||
               !Finite(timing[1]) || (timing[1]-timing[0]).sqrMagnitude<1e-6f)
                throw new ArgumentException("Invalid Michigan course markers, guide or timing line.");
            foreach(var m in markers)
                if(!Finite(m.position) || !Finite(m.axis) || Mathf.Abs(m.axis.sqrMagnitude-1)>.001f)
                    throw new ArgumentException("Each marker needs a finite position and a unit axis.");
            for(int i=0;i<guide.Length;i++)
                if(!Finite(guide[i]) || (guide[i]-guide[(i+1)%guide.Length]).sqrMagnitude<1e-6f)
                    throw new ArgumentException("Invalid consecutive guide points.");
        }
        // Same world axes as the vehicle/FMUs: Modelica (x,y,z) -> Unity (-y,z,x).
        public static Vector3 World(Vector2 point) => new Vector3(-point.y,0,point.x);
        public static TrackConfig Read(string json)
        {
            var config=JsonUtility.FromJson<TrackConfig>(json);
            if(config==null || (config.schema!="bobdil.track.v1" && !config.IndependentMarkers) || !config.closed || config.coordinate_system!="bobsim_xy_metres")
                throw new ArgumentException("Expected a closed bobdil.track.v1 map in BobSim metres.");
            if(config.IndependentMarkers) { config.ValidateMarkers(); return config; }
            Validate(config.cones1,config.cones2,"cones");
            Validate(config.boundary1,config.boundary2,"boundaries");
            return config;
        }
        static void Validate(Vector2[] a,Vector2[] b,string label)
        {
            if(a==null || b==null || a.Length!=b.Length || a.Length<5)
                throw new ArgumentException("Map needs at least five matching "+label+" pairs.");
            for(int i=0;i<a.Length;i++)
            {
                if(!ConfigGeometry.Finite(a[i].x) || !ConfigGeometry.Finite(a[i].y) || !ConfigGeometry.Finite(b[i].x) || !ConfigGeometry.Finite(b[i].y)
                    || (a[i]-b[i]).sqrMagnitude<1e-12f)
                    throw new ArgumentException("Map has invalid "+label+" at pair "+(i+1));
                int j=(i+1)%a.Length;
                if(((a[i]+b[i])-(a[j]+b[j])).sqrMagnitude<1e-12f)
                    throw new ArgumentException("Map has duplicate consecutive gates.");
            }
        }
    }
}
