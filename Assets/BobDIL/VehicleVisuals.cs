using System;
using System.Collections.Generic;
using UnityEngine;

namespace BobDIL
{
    // Generated meshes are disposable; the two small config assets are the source of truth.
    [ExecuteAlways]
    public sealed class VehicleVisuals : MonoBehaviour
    {
        public TextAsset vehicleConfig, frameConfig;
        public TextAsset presentationConfig;
        public Shader surfaceShader;
        [NonSerialized] public VehicleVisualConfig Vehicle;
        [NonSerialized] public FrameConfig Frame;
        FrameConfig frameOverride;
        public void UseFrame(FrameConfig frame) { frameOverride=frame; Rebuild(); }
        public string LastError { get; private set; }
        public Vector3 Origin { get; private set; }
        Transform generated;
        bool hasReflections;
        VehiclePresentation presentation;
        bool bodyworkVisible=true;
        public bool HasPresentation=>presentation!=null;
        public bool BodyworkVisible=>bodyworkVisible;
        public VehiclePresentation Presentation=>presentation;
        public void SetBodyworkVisible(bool visible){bodyworkVisible=visible;if(presentation!=null)presentation.gameObject.SetActive(visible);}
        public void SetDriverSteering(float radians){if(presentation!=null)presentation.SetSteering(radians);}
        readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        sealed class WheelVisual
        {
            public Transform steer,spin;
            public Quaternion alignment;
            public float radius;
            public bool front;
        }
        readonly List<WheelVisual> wheelVisuals = new List<WheelVisual>();
        public int AnimatedWheelCount => wheelVisuals.Count;
        public void SetDrivingPose(float distance,float steeringAngle)
        {
            foreach(var wheel in wheelVisuals)
            {
                wheel.steer.localRotation=Quaternion.AngleAxis(wheel.front ? steeringAngle*Mathf.Rad2Deg : 0,Vector3.up)*wheel.alignment;
                wheel.spin.localRotation=Quaternion.AngleAxis(Mathf.Repeat(distance/wheel.radius*Mathf.Rad2Deg,360),Vector3.right);
            }
        }

        public void SetWheelPose(Vector4 spinRadians,Vector4 steerRadians)
        {
            // Config import and compact FMU use FL, FR, RL, RR order.
            for(int i=0;i<Mathf.Min(4,wheelVisuals.Count);i++)
            {
                var wheel=wheelVisuals[i];
                wheel.steer.localRotation=Quaternion.AngleAxis(steerRadians[i]*Mathf.Rad2Deg,Vector3.up)*wheel.alignment;
                wheel.spin.localRotation=Quaternion.AngleAxis(Mathf.Repeat(spinRadians[i]*Mathf.Rad2Deg,360),Vector3.right);
            }
        }

        void OnEnable() { Rebuild(); }
        void OnDisable() { Clear(); }
        public void Rebuild(FrameConfig preview = null)
        {
            try
            {
                if (vehicleConfig == null || frameConfig == null) return;
                var vehicle = JsonUtility.FromJson<VehicleVisualConfig>(vehicleConfig.text);
                var frame = preview ?? frameOverride ?? JsonUtility.FromJson<FrameConfig>(frameConfig.text);
                var points = vehicle.Hardpoints();
                var nodes = frame.Validate(vehicle);
                Clear();
                Vehicle = vehicle; Frame = frame;
                Origin = ConfigGeometry.Point(vehicle.preview_origin_m);
                generated = new GameObject("Config geometry (generated)").transform;
                generated.gameObject.hideFlags = HideFlags.DontSave;
                generated.SetParent(transform, false);
                generated.localPosition = -Origin;
                VehicleReflections.Attach(generated.gameObject); hasReflections=true;

                var arms = new MeshBatch(); var metal = new MeshBatch(); var rubber = new MeshBatch();
                var springs = new MeshBatch(); var chassis = new MeshBatch();
                foreach (var link in vehicle.links)
                {
                    Vector3 a = points[link.a], b = points[link.b];
                    if (link.style == "shock")
                    {
                        metal.Tube(a, b, .012f);
                        metal.Tube(Vector3.Lerp(a,b,.2f), Vector3.Lerp(a,b,.65f), .027f);
                        springs.Spring(Vector3.Lerp(a,b,.15f), Vector3.Lerp(a,b,.8f), .022f);
                    }
                    else (link.style == "upright" ? metal : arms).Tube(a,b,link.style == "upright" ? .018f : .012f);
                }
                foreach (var wheel in vehicle.wheels)
                {
                    Vector3 center = Vector3.zero;
                    // Left-side toe/camber signs mirrored about the vehicle centre plane.
                    // BobLib uses intrinsic Modelica axes {1,2,3}: camber then toe.
                    Quaternion rotation = Quaternion.AngleAxis(-wheel.side*wheel.camber_deg,Vector3.forward)
                        * Quaternion.AngleAxis(-wheel.side*wheel.toe_deg,Vector3.up);
                    var steer = new GameObject(wheel.center+" steering").transform;
                    steer.gameObject.hideFlags=HideFlags.DontSave; steer.SetParent(generated,false);
                    steer.localPosition=points[wheel.center]; steer.localRotation=rotation;
                    var spin = new GameObject("Wheel rotation").transform;
                    spin.gameObject.hideFlags=HideFlags.DontSave; spin.SetParent(steer,false);
                    wheelVisuals.Add(new WheelVisual {steer=steer,spin=spin,alignment=rotation,
                        radius=wheel.radius_m,front=wheel.center.StartsWith("front.")});
                    rotation=Quaternion.identity;
                    var wheelRubber=new MeshBatch(); var wheelMetal=new MeshBatch();
                    var machined=new MeshBatch(); var brakes=new MeshBatch(); var caliper=new MeshBatch();
                    float r = wheel.radius_m, rim = wheel.rim_radius_m, half = wheel.width_m/2;
                    float section=wheel.SectionWidth/2,tread=wheel.TreadWidth/2;
                    // Broad, nearly flat 43075-style slick crown and a bulged casing.
                    // Radius and wheel centres remain those supplied by the vehicle config.
                    wheelRubber.Ring(center, rotation, new[] {
                        new Vector2(-half,rim),new Vector2(-section*.94f,rim*1.12f),
                        new Vector2(-section,r*.79f),new Vector2(-section*.99f,r*.86f),
                        new Vector2(-section*.95f,r*.92f),new Vector2(-tread,r*.975f),
                        new Vector2(-tread*.94f,r*.995f),new Vector2(-tread*.72f,r),
                        new Vector2(tread*.72f,r),new Vector2(tread*.94f,r*.995f),
                        new Vector2(tread,r*.975f),new Vector2(section*.95f,r*.92f),
                        new Vector2(section*.99f,r*.86f),new Vector2(section,r*.79f),
                        new Vector2(section*.94f,rim*1.12f),new Vector2(half,rim) });
                    wheelMetal.Ring(center, rotation, new[] {
                        new Vector2(-half*.97f,rim*.94f),new Vector2(-half*.97f,rim),
                        new Vector2(half*.97f,rim),new Vector2(half*.97f,rim*.94f),
                        new Vector2(-half*.97f,rim*.94f) });
                    for (int face=-1;face<=1;face+=2)
                    {
                        float x=face*half*.98f;
                        machined.Ring(center,rotation,new[] {new Vector2(x-face*.006f,rim*.96f),new Vector2(x,rim*1.015f),new Vector2(x+face*.004f,rim),new Vector2(x-face*.006f,rim*.96f)});
                        Vector3 hub=new Vector3(face*half*.48f,0,0);
                        wheelMetal.Tube(hub-Vector3.right*.012f,hub+Vector3.right*.012f,.07f);
                        for(int spoke=0;spoke<5;spoke++)
                        {
                            float angle=spoke*Mathf.PI*2/5;
                            for(int branch=-1;branch<=1;branch+=2)
                            {
                                Vector3 a=hub+new Vector3(0,Mathf.Cos(angle)*rim*.18f,Mathf.Sin(angle)*rim*.18f);
                                float end=angle+branch*.13f;
                                Vector3 b=new Vector3(x,Mathf.Cos(end)*rim*.96f,Mathf.Sin(end)*rim*.96f);
                                wheelMetal.Spoke(a,b,.022f,.012f);
                            }
                            Vector3 bolt=hub+new Vector3(face*.014f,Mathf.Cos(angle)*.024f,Mathf.Sin(angle)*.024f);
                            machined.Tube(bolt,bolt+Vector3.right*face*.005f,.008f);
                        }
                        // Cosmetic brake hardware follows wheel dimensions; it does not alter the model.
                        float disc=face*half*.18f;
                        brakes.Ring(center,rotation,new[] {new Vector2(disc-.004f,rim*.32f),new Vector2(disc-.004f,rim*.79f),new Vector2(disc+.004f,rim*.79f),new Vector2(disc+.004f,rim*.32f),new Vector2(disc-.004f,rim*.32f)});
                        caliper.Spoke(new Vector3(disc,-rim*.35f,rim*.65f),new Vector3(disc,rim*.35f,rim*.65f),.052f,.042f);
                        // Fine moulding beads give slick sidewalls a readable edge.
                        wheelRubber.Ring(center,rotation,new[] {new Vector2(face*section*.994f,r*.84f),new Vector2(face*section*1.002f,r*.845f),new Vector2(face*section*.994f,r*.85f)});
                    }
                    AddMesh("Slick tire",wheelRubber,new Color(.035f,.037f,.039f),0,.19f,spin);
                    if(Mathf.Abs(r-.2045f)<.015f && Mathf.Abs(rim-.127f)<.01f && wheel.TreadWidth>.175f && wheel.TreadWidth<.2f)
                    {
                        var lettering=new GameObject("Hoosier sidewall markings"){hideFlags=HideFlags.DontSave};
                        lettering.transform.SetParent(spin,false);lettering.AddComponent<TireSidewall>().Build(r,section);
                    }
                    AddMesh("Forged wheel",wheelMetal,new Color(.24f,.27f,.31f),.85f,.67f,spin);
                    AddMesh("Machined edges and fasteners",machined,new Color(.7f,.73f,.76f),.92f,.78f,spin);
                    AddMesh("Brake rotor",brakes,new Color(.38f,.40f,.43f),.85f,.48f,spin);
                    AddMesh("Brake caliper",caliper,new Color(.10f,.12f,.15f),.6f,.43f,steer);
                }
                if (frame.kind == "spaceframe")
                    foreach (var tube in frame.tubes) chassis.Tube(nodes[tube.a], nodes[tube.b], tube.diameter_m);
                else
                    foreach (var panel in frame.panels) chassis.Panel(nodes[panel.a], nodes[panel.b], nodes[panel.c]);
                AddMesh("Suspension links", arms, new Color(.12f,.14f,.17f), .72f,.58f);
                AddMesh("Rims and hardware", metal, new Color(.62f,.67f,.71f), .8f,.65f);
                AddMesh("Tires", rubber, new Color(.035f,.042f,.05f), 0,.23f);
                AddMesh("Springs", springs, new Color(.16f,.33f,.53f), .45f,.56f);
                bool coated=frame.finish=="powder_coat";
                Color coat=new Color(.15f,.46f,.79f);
                if(coated && !string.IsNullOrEmpty(frame.powder_color)) ColorUtility.TryParseHtmlString(frame.powder_color,out coat);
                AddMesh("Configured " + frame.kind, chassis,
                    coated?coat:new Color(.69f,.71f,.73f),coated?.04f:.94f,coated?.37f:.52f);
                var appearance=presentationConfig!=null?presentationConfig:Resources.Load<TextAsset>("Vehicles/practice");
                if(appearance!=null)
                {
                    var profile=VehiclePresentationConfig.Read(appearance);
                    if(profile.enabled)
                    {
                        var body=new GameObject(profile.name){hideFlags=HideFlags.DontSave};body.transform.SetParent(generated,false);
                        presentation=body.AddComponent<VehiclePresentation>();presentation.Build(vehicle,profile);body.SetActive(bodyworkVisible);
                    }
                }
                LastError = null;
            }
            catch (Exception error) { LastError = error.Message; Debug.LogError("BobDIL visuals: " + error.Message, this); }
        }
        public void SetOrigin(Vector3 origin)
        {
            Origin = origin;
            if (generated != null) generated.localPosition = -origin;
        }
        public Vector3 DesignToWorld(Vector3 designPoint) => transform.TransformPoint(designPoint - Origin);
        public Vector3 WorldToDesign(Vector3 worldPoint) => transform.InverseTransformPoint(worldPoint) + Origin;
        void AddMesh(string name, MeshBatch batch, Color color, float metallic, float gloss,Transform parent=null)
        {
            if (batch.vertices.Count == 0) return;
            var obj = new GameObject(name);
            obj.hideFlags = HideFlags.DontSave;
            obj.transform.SetParent(parent!=null ? parent : generated, false);
            var mesh = batch.Build(name); owned.Add(mesh);
            var material = new Material(name=="Slick tire" ? Resources.Load<Shader>("BobDILTireRubber") : (surfaceShader != null ? surfaceShader : Shader.Find("Standard")));
            material.hideFlags = HideFlags.HideAndDontSave;
            material.color = color; material.SetFloat("_Metallic",metallic); material.SetFloat("_Glossiness",gloss);
            owned.Add(material);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterial = material;
        }
        void Clear()
        {
            presentation=null;
            wheelVisuals.Clear();
            if(hasReflections) { VehicleReflections.Release(); hasReflections=false; }
            if(generated!=null) generated.gameObject.SetActive(false);
            if (generated != null) DestroyOwned(generated.gameObject);
            generated = null;
            foreach (var item in owned) if (item != null) DestroyOwned(item);
            owned.Clear();
        }
        static void DestroyOwned(UnityEngine.Object obj)
        {
            if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj);
        }

        sealed class MeshBatch
        {
            public readonly List<Vector3> vertices = new List<Vector3>();
            readonly List<int> triangles = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int n = vertices.Count; vertices.AddRange(new[] {a,b,c,d});
                triangles.AddRange(new[] {n,n+1,n+2,n,n+2,n+3});
            }
            public void Panel(Vector3 a, Vector3 b, Vector3 c)
            {
                int n = vertices.Count; vertices.AddRange(new[] {a,b,c,c,b,a});
                triangles.AddRange(new[] {n,n+1,n+2,n+3,n+4,n+5});
            }
            public void Tube(Vector3 a, Vector3 b, float diameter)
            {
                if ((b-a).sqrMagnitude < 1e-12f) return;
                Vector3 axis = (b-a).normalized;
                Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y)<.9f ? Vector3.up : Vector3.right).normalized * diameter/2;
                Vector3 v = Vector3.Cross(axis,u);
                const int sides=16;
                int start=vertices.Count;
                for(int i=0;i<sides;i++)
                {
                    float t=i*Mathf.PI*2/sides;
                    Vector3 r=u*Mathf.Cos(t)+v*Mathf.Sin(t);
                    vertices.Add(a+r); vertices.Add(b+r);
                }
                for(int i=0;i<sides;i++)
                {
                    int n=start+i*2,next=start+((i+1)%sides)*2;
                    triangles.AddRange(new[] {n,next,next+1,n,next+1,n+1});
                    float t=i*Mathf.PI*2/sides,t2=(i+1)*Mathf.PI*2/sides;
                    Vector3 r=u*Mathf.Cos(t)+v*Mathf.Sin(t),q=u*Mathf.Cos(t2)+v*Mathf.Sin(t2);
                    int cap=vertices.Count; vertices.AddRange(new[] {a,a+q,a+r,b,b+r,b+q});
                    triangles.AddRange(new[] {cap,cap+1,cap+2,cap+3,cap+4,cap+5});
                }
            }
            public void Spoke(Vector3 a,Vector3 b,float width,float depth)
            {
                Vector3 axis=(b-a).normalized;
                Vector3 u=Vector3.Cross(axis,Vector3.right).normalized*width*.5f,v=Vector3.right*depth*.5f;
                Quad(a-u-v,a+u-v,b+u-v,b-u-v); Quad(a-u+v,b-u+v,b+u+v,a+u+v);
                Quad(a-u-v,b-u-v,b-u+v,a-u+v); Quad(a+u-v,a+u+v,b+u+v,b+u-v);
                Quad(a-u-v,a-u+v,a+u+v,a+u-v); Quad(b-u-v,b+u-v,b+u+v,b-u+v);
            }
            public void Spring(Vector3 a, Vector3 b, float radius)
            {
                Vector3 axis = (b-a).normalized;
                Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y)<.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 v = Vector3.Cross(axis,u), last = a+u*radius;
                for (int i=1;i<=80;i++)
                {
                    float t = i/80f, angle = t*Mathf.PI*16;
                    Vector3 next = Vector3.Lerp(a,b,t)+radius*(u*Mathf.Cos(angle)+v*Mathf.Sin(angle));
                    Tube(last,next,.004f); last=next;
                }
            }
            public void Ring(Vector3 center, Quaternion rotation, Vector2[] profile)
            {
                int start=vertices.Count;
                // Shared vertices give tires and rims smooth circumferential normals.
                for (int i=0;i<80;i++)
                    foreach (var p in profile)
                    {
                        float angle = i*Mathf.PI/40;
                        vertices.Add(center+rotation*new Vector3(p.x,p.y*Mathf.Cos(angle),p.y*Mathf.Sin(angle)));
                    }
                for (int i=0;i<80;i++)
                    for (int j=0;j<profile.Length-1;j++)
                    {
                        int a=start+i*profile.Length+j, b=start+((i+1)%80)*profile.Length+j;
                        triangles.AddRange(new[] {a,b,a+1,b,b+1,a+1});
                    }
            }
            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
                if (vertices.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(vertices); mesh.SetTriangles(triangles,0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
