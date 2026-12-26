using System.Collections.Generic;
using UnityEngine;

namespace BobDIL
{
    [ExecuteAlways]
    public sealed class PracticeTrack : MonoBehaviour
    {
        public float roadWidth=12, runoff=8;
        public TestLotEnvironment Lot {get;private set;}
        public Shader surfaceShader;
        public TextAsset coneMap;
        public TrackConfig Config { get; private set; }
        public string TrackName => Config!=null ? Config.name : "BobDIL Club Circuit";
        public bool HasCones => Config!=null;
        // A plan with independent markers has no surveyed left/right road edges.
        // In practice the scene roadWidth supplies only a coarse departure check.
        bool HasBoundaries => HasCones && !Config.IndependentMarkers;
        bool Michigan => Config?.environment=="michigan";
        Vector3[] leftBoundary,rightBoundary;
        public Vector3[] Points { get; private set; }
        public float Length { get; private set; }
        float[] distances;
        Transform generated;
        readonly List<Object> owned=new List<Object>();
        public struct Sample
        {
            public Vector3 center,tangent,right;
            public float lateral,progress,distance,leftWidth,rightWidth;
            public bool Outside(float clearance=0) => lateral < -leftWidth+clearance || lateral > rightWidth-clearance;
        }
        void OnEnable() { Build(); }
        void OnDisable() { Clear(); }
        public Sample SampleAt(Vector3 position)
        {
            if(Points==null) BuildPath();
            float best=float.PositiveInfinity; var result=new Sample();
            for(int i=0;i<Points.Length;i++)
            {
                Vector3 a=Points[i],b=Points[(i+1)%Points.Length],segment=b-a;
                Vector3 offset=position-a; offset.y=0;
                float t=Mathf.Clamp01(Vector3.Dot(offset,segment)/segment.sqrMagnitude);
                Vector3 center=a+segment*t,delta=position-center; delta.y=0;
                if(delta.sqrMagnitude>=best) continue;
                best=delta.sqrMagnitude;
                Vector3 tangent=segment.normalized,right=new Vector3(tangent.z,0,-tangent.x);
                result=new Sample {center=center,tangent=tangent,right=right,lateral=Vector3.Dot(delta,right),
                    distance=distances[i]+segment.magnitude*t,
                    leftWidth=HasBoundaries ? -Vector3.Dot(Vector3.Lerp(leftBoundary[i],leftBoundary[(i+1)%Points.Length],t)-center,right) : roadWidth/2,
                    rightWidth=HasBoundaries ? Vector3.Dot(Vector3.Lerp(rightBoundary[i],rightBoundary[(i+1)%Points.Length],t)-center,right) : roadWidth/2};
            }
            result.progress=result.distance/Length;
            return result;
        }
        public Vector3 GridPosition => Points[0];
        public Quaternion GridRotation => Quaternion.LookRotation(Points[1]-Points[0],Vector3.up);
        public Vector3 SurfacePoint(Vector3 p)=>Lot?.Campus?.Elevation!=null?Lot.Campus.OnSurface(p):p;
        public DrivingState DisplayState(DrivingState state)
        {
            // The current FMU exposes driver commands, not road-height inputs.
            // Grade is visual only until a road-aware model is bound.
            if(Lot?.Campus?.Elevation!=null)
            {
                state.position=SurfacePoint(state.position);
                state.rotation=Quaternion.FromToRotation(Vector3.up,Lot.Campus.SurfaceNormal(state.position.x,state.position.z))*state.rotation;
            }
            return state;
        }
        void BuildPath()
        {
            Config=coneMap!=null ? TrackConfig.Read(coneMap.text) : null;
            if(Config!=null)
            {
                if(Config.IndependentMarkers)
                {
                    Points=System.Array.ConvertAll(Config.guide,TrackConfig.World);
                    leftBoundary=rightBoundary=null;
                    Measure(); return;
                }
                int count=Config.boundary1.Length;
                Points=new Vector3[count]; leftBoundary=new Vector3[count]; rightBoundary=new Vector3[count];
                for(int i=0;i<count;i++) Points[i]=(TrackConfig.World(Config.boundary1[i])+TrackConfig.World(Config.boundary2[i]))*.5f;
                Vector3 tangent=Points[1]-Points[count-1],right=new Vector3(tangent.z,0,-tangent.x);
                bool firstIsLeft=Vector3.Dot(TrackConfig.World(Config.boundary1[0])-Points[0],right)<0;
                for(int i=0;i<count;i++)
                {
                    leftBoundary[i]=TrackConfig.World(firstIsLeft?Config.boundary1[i]:Config.boundary2[i]);
                    rightBoundary[i]=TrackConfig.World(firstIsLeft?Config.boundary2[i]:Config.boundary1[i]);
                }
                Measure(); return;
            }
            Vector3[] controls={new Vector3(0,0,0),new Vector3(0,0,65),new Vector3(35,0,105),
                new Vector3(100,0,100),new Vector3(140,0,45),new Vector3(100,0,0),
                new Vector3(135,0,-55),new Vector3(65,0,-105),new Vector3(0,0,-65)};
            const int subdivisions=32;
            Points=new Vector3[controls.Length*subdivisions]; distances=new float[Points.Length]; Length=0;
            for(int i=0;i<controls.Length;i++)
                for(int j=0;j<subdivisions;j++)
                {
                    float t=j/(float)subdivisions,t2=t*t,t3=t2*t;
                    Vector3 a=controls[(i+controls.Length-1)%controls.Length],b=controls[i],
                        c=controls[(i+1)%controls.Length],d=controls[(i+2)%controls.Length];
                    Points[i*subdivisions+j]=.5f*((2*b)+(-a+c)*t+(2*a-5*b+4*c-d)*t2+(-a+3*b-3*c+d)*t3);
                }
            Measure();
        }
        void Measure()
        {
            distances=new float[Points.Length]; Length=0;
            for(int i=0;i<Points.Length;i++) { distances[i]=Length; Length+=Vector3.Distance(Points[i],Points[(i+1)%Points.Length]); }
        }
        Vector3 Edge(int i,float offset,float height)
        {
            Vector3 tangent=(Points[(i+1)%Points.Length]-Points[(i+Points.Length-1)%Points.Length]).normalized;
            return Points[i]+new Vector3(tangent.z,0,-tangent.x)*offset+Vector3.up*height;
        }
        public void Build()
        {
            Clear(); BuildPath();
            generated=new GameObject(TrackName+" (generated)").transform;
            generated.gameObject.hideFlags=HideFlags.DontSave; generated.SetParent(transform,false);
            var lotObject=new GameObject("Test lot") {hideFlags=HideFlags.DontSave};
            lotObject.transform.SetParent(generated,false); Lot=lotObject.AddComponent<TestLotEnvironment>();
            var bounds=new Bounds(Points[0],Vector3.zero);
            foreach(var point in Points) bounds.Encapsulate(point);
            if(Config!=null && Config.IndependentMarkers)
            {
                foreach(var m in Config.markers) bounds.Encapsulate(TrackConfig.World(m.position));
            }
            else if(HasCones) {
                foreach(var point in Config.cones1) bounds.Encapsulate(TrackConfig.World(point));
                foreach(var point in Config.cones2) bounds.Encapsulate(TrackConfig.World(point));
                foreach(var point in leftBoundary) bounds.Encapsulate(point);
                foreach(var point in rightBoundary) bounds.Encapsulate(point);
            }
            else
            {
                leftBoundary=new Vector3[Points.Length];rightBoundary=new Vector3[Points.Length];
                for(int i=0;i<Points.Length;i++)
                {
                    leftBoundary[i]=Edge(i,-roadWidth/2,0);rightBoundary[i]=Edge(i,roadWidth/2,0);
                    bounds.Encapsulate(leftBoundary[i]);bounds.Encapsulate(rightBoundary[i]);
                }
            }
            if(Michigan)
            {
                // Separate the venue wall from the timed cone corridor.
                bounds.Expand(new Vector3(42,0,50));
                Lot.BuildMichigan(bounds,Points);
            }
            else
            {
                bounds.Expand(new Vector3(8,0,8));
                Lot.Build(bounds,leftBoundary,rightBoundary,Config?.environment=="speedway");
            }
            if(HasCones) { BuildCones(); return; }
            var road=new Surface(); var white=new Surface(); var red=new Surface();
            var wall=new Surface(); var dark=new Surface(); var accent=new Surface();
            for(int i=0;i<Points.Length;i++)
            {
                int j=(i+1)%Points.Length;
                road.Quad(Edge(i,-roadWidth/2,0),Edge(j,-roadWidth/2,0),Edge(j,roadWidth/2,0),Edge(i,roadWidth/2,0));
                for(int side=-1;side<=1;side+=2)
                {
                    float edge=side*roadWidth/2;
                    white.Quad(Edge(i,edge-side*.15f,.015f),Edge(j,edge-side*.15f,.015f),Edge(j,edge,.015f),Edge(i,edge,.015f));
                    var curb=(i/3)%2==0 ? red : white;
                    curb.Quad(Edge(i,edge,.012f),Edge(j,edge,.012f),Edge(j,edge+side*.9f,.012f),Edge(i,edge+side*.9f,.012f));
                    float barrier=side*(roadWidth/2+runoff);
                    
                    
                }
            }
            Vector3 start=Points[0],forward=(Points[1]-Points[0]).normalized,right=new Vector3(forward.z,0,-forward.x);
            for(int row=0;row<2;row++) for(int col=0;col<20;col++)
            {
                Vector3 a=start+right*(-roadWidth/2+col*roadWidth/20)+forward*(row*.5f)+Vector3.up*.025f;
                ((row+col)%2==0 ? white : dark).Quad(a,a+forward*.5f,a+forward*.5f+right*roadWidth/20,a+right*roadWidth/20);
            }
            // Start gantry, distance boards and flags provide speed/distance cues.
            for(int side=-1;side<=1;side+=2)
                dark.Box(start+right*side*8+Vector3.up*2.5f,new Vector3(.35f,5,.35f));
            accent.Box(start+Vector3.up*5,new Vector3(16.4f,.5f,.35f));
            for(int i=15;i<Points.Length;i+=24)
            {
                Vector3 p=Edge(i,roadWidth/2+2,0);
                dark.Box(p+Vector3.up*.6f,new Vector3(.12f,1.2f,.12f));
                white.Box(p+Vector3.up*1.3f,new Vector3(.8f,.5f,.12f));
                accent.Box(p+Vector3.up*1.3f+Vector3.forward*.07f,new Vector3(.6f,.15f,.015f));
            }
            Add("Asphalt",road,new Color(.15f,.17f,.19f));
            Add("White lines and kerbs",white,new Color(.85f,.87f,.82f)); Add("Red kerbs",red,new Color(.72f,.13f,.085f));
            Add("Track hardware",dark,new Color(.045f,.065f,.075f));
            Add("Circuit accents",accent,new Color(.04f,.65f,.62f));
        }
        void BuildCones()
        {
            var lines=new Surface(); var blue=new Surface(); var yellow=new Surface();
            var white=new Surface(); var dark=new Surface();
            if(Michigan)
            {
                MichiganSpeedway.MarkCourse(generated,owned,Config,Points);
                return;
            }
            PaintBoundary(leftBoundary,lines); PaintBoundary(rightBoundary,lines);
            Vector3 tangent=(Points[1]-Points[Points.Length-1]).normalized,right=new Vector3(tangent.z,0,-tangent.x);
            bool firstIsLeft=Vector3.Dot(TrackConfig.World(Config.cones1[0])-Points[0],right)<0;
            foreach(var p in Config.cones1) Cone(SurfacePoint(TrackConfig.World(p)),firstIsLeft?blue:yellow,white,dark);
            foreach(var p in Config.cones2) Cone(SurfacePoint(TrackConfig.World(p)),firstIsLeft?yellow:blue,white,dark);
            Vector3 gate=rightBoundary[0]-leftBoundary[0];
            for(int row=0;row<2;row++) for(int col=0;col<16;col++)
            {
                Vector3 a=leftBoundary[0]+gate*(col/16f)+tangent*(row*.22f)+Vector3.up*.012f;
                ((row+col)%2==0?white:dark).Quad(SurfacePoint(a),SurfacePoint(a+tangent*.22f),SurfacePoint(a+tangent*.22f+gate/16),SurfacePoint(a+gate/16));
            }
            Add("Painted spline boundaries",lines,new Color(1,.78f,.025f));
            Add("Left blue cones",blue,new Color(.025f,.28f,.95f));
            Add("Right yellow cones",yellow,new Color(1,.77f,.025f));
            Add("Cone stripes and start line",white,new Color(.94f,.95f,.90f));
            Add("Cone bases and start line",dark,new Color(.035f,.045f,.05f));
        }
        // These are the imported BobSim spline samples, also used for track limits.
        // Shared mitered vertices keep the 12 cm paint ribbon continuous at each join.
        void PaintBoundary(Vector3[] points,Surface paint)
        {
            var offsets=new Vector3[points.Length];
            for(int i=0;i<points.Length;i++)
            {
                Vector3 incoming=(points[i]-points[(i+points.Length-1)%points.Length]).normalized;
                Vector3 outgoing=(points[(i+1)%points.Length]-points[i]).normalized;
                Vector3 normal=new Vector3(outgoing.z,0,-outgoing.x);
                Vector3 miter=(new Vector3(incoming.z,0,-incoming.x)+normal).normalized;
                offsets[i]=miter*(.06f/Mathf.Max(.25f,Vector3.Dot(miter,normal)));
            }
            for(int i=0;i<points.Length;i++)
            {
                int j=(i+1)%points.Length;
                Vector3 a=points[i]+Vector3.up*.004f,b=points[j]+Vector3.up*.004f;
                paint.Quad(SurfacePoint(a-offsets[i]),SurfacePoint(b-offsets[j]),SurfacePoint(b+offsets[j]),SurfacePoint(a+offsets[i]));
            }
        }
        static void Cone(Vector3 p,Surface color,Surface white,Surface dark)
        {
            dark.Box(p+Vector3.up*.018f,new Vector3(.29f,.036f,.29f));
            float[] heights={.036f,.17f,.24f,.34f};
            float[] radii={.115f,.068f,.043f,.008f};
            for(int ring=0;ring<3;ring++) for(int side=0;side<12;side++)
            {
                float a=side*Mathf.PI/6,b=(side+1)*Mathf.PI/6;
                Vector3 u=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)),v=new Vector3(Mathf.Cos(b),0,Mathf.Sin(b));
                (ring==1?white:color).Quad(p+u*radii[ring]+Vector3.up*heights[ring],
                    p+u*radii[ring+1]+Vector3.up*heights[ring+1],p+v*radii[ring+1]+Vector3.up*heights[ring+1],
                    p+v*radii[ring]+Vector3.up*heights[ring]);
            }
        }
        void Add(string name,Surface surface,Color color)
        {
            var obj=new GameObject(name) {hideFlags=HideFlags.DontSave}; obj.transform.SetParent(generated,false);
            var mesh=new Mesh {name=name,hideFlags=HideFlags.HideAndDontSave};
            mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(surface.vertices); mesh.SetTriangles(surface.indices,0); mesh.RecalculateNormals(); mesh.RecalculateBounds(); owned.Add(mesh);
            var mat=new Material(surfaceShader!=null ? surfaceShader : Shader.Find("Standard")) {color=color,hideFlags=HideFlags.HideAndDontSave};
            mat.SetFloat("_Glossiness",.07f); owned.Add(mat);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh; obj.AddComponent<MeshRenderer>().sharedMaterial=mat;
        }
        void Clear()
        {
            if(generated!=null) DestroyOwned(generated.gameObject); generated=null;
            foreach(var obj in owned) if(obj!=null) DestroyOwned(obj); owned.Clear();
        }
        static void DestroyOwned(Object obj) { if(Application.isPlaying) Destroy(obj); else DestroyImmediate(obj); }
        sealed class Surface
        {
            public readonly List<Vector3> vertices=new List<Vector3>();
            public readonly List<int> indices=new List<int>();
            public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,bool both=false)
            {
                if(Mathf.Abs(a.y-b.y)<.00001f && Mathf.Abs(a.y-c.y)<.00001f && Mathf.Abs(a.y-d.y)<.00001f && Vector3.Cross(b-a,c-a).y<0)
                { var old=a; a=d; d=old; old=b; b=c; c=old; }
                int n=vertices.Count; vertices.AddRange(new[] {a,b,c,d}); indices.AddRange(new[] {n,n+1,n+2,n,n+2,n+3});
                if(both) { n=vertices.Count; vertices.AddRange(new[] {d,c,b,a}); indices.AddRange(new[] {n,n+1,n+2,n,n+2,n+3}); }
            }
            public void Box(Vector3 center,Vector3 size)
            {
                Vector3 l=center-size/2,h=center+size/2;
                Quad(new Vector3(l.x,l.y,l.z),new Vector3(l.x,h.y,l.z),new Vector3(h.x,h.y,l.z),new Vector3(h.x,l.y,l.z));
                Quad(new Vector3(h.x,l.y,h.z),new Vector3(h.x,h.y,h.z),new Vector3(l.x,h.y,h.z),new Vector3(l.x,l.y,h.z));
                Quad(new Vector3(l.x,l.y,h.z),new Vector3(l.x,h.y,h.z),new Vector3(l.x,h.y,l.z),new Vector3(l.x,l.y,l.z));
                Quad(new Vector3(h.x,l.y,l.z),new Vector3(h.x,h.y,l.z),new Vector3(h.x,h.y,h.z),new Vector3(h.x,l.y,h.z));
                Quad(new Vector3(l.x,h.y,l.z),new Vector3(l.x,h.y,h.z),new Vector3(h.x,h.y,h.z),new Vector3(h.x,h.y,l.z));
            }
        }
    }
}
