using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BobDIL
{
    [ExecuteAlways]
    public sealed class TestLotEnvironment : MonoBehaviour
    {
        sealed class Batch {
            public Mesh mesh,farMesh;public Material material,farMaterial;public Matrix4x4[] matrices;public float lodDistance,meshRadius;public Vector3 meshCenter;
            public readonly Matrix4x4[] near=new Matrix4x4[128],far=new Matrix4x4[128];
        }
        readonly Plane[] frustum=new Plane[6];
        readonly List<Object> owned=new List<Object>();
        readonly List<Batch> batches=new List<Batch>();
        readonly List<Vector3> tires=new List<Vector3>();
        readonly Dictionary<int,BarrierSpring> springs=new Dictionary<int,BarrierSpring>();
        readonly List<int> settled=new List<int>();
        int tireBatchStart;
        VehicleVisuals contactCar;
        Mesh footprint;
        Material contactShade;
        public Bounds Bounds {get;private set;}
        public CoursePerimeter Course {get;private set;}
        public CampusLandscape Campus {get;private set;}
        public IReadOnlyList<Vector3> TirePositions=>tires;
        public int TireStacks=>tires.Count;
        public int PlantCount {get;private set;}
        public Material Sky {get;private set;}
        public struct Contact {public Vector3 position,point,normal;}
        Material Material(string shader,Color color)
        {
            var m=new Material(Shader.Find(shader)){hideFlags=HideFlags.HideAndDontSave,enableInstancing=true};
            m.color=color; owned.Add(m); return m;
        }
        void Plane(string name,Bounds bounds,float y,Material material)
        {
            var m=new LotMesh(); Vector3 a=bounds.min,b=bounds.max;
            if(Campus?.Elevation!=null)
                m.DrapedQuad(new Vector3(a.x,0,a.z),new Vector3(a.x,0,b.z),new Vector3(b.x,0,b.z),new Vector3(b.x,0,a.z),p=>Campus.OnSurface(p)-Vector3.up*.012f);
            else m.Quad(new Vector3(a.x,y,a.z),new Vector3(a.x,y,b.z),new Vector3(b.x,y,b.z),new Vector3(b.x,y,a.z),Color.white);
            var mesh=m.Build(name);owned.Add(mesh);
            var obj=new GameObject(name){hideFlags=HideFlags.HideAndDontSave,layer=gameObject.layer};obj.transform.SetParent(transform,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;obj.AddComponent<MeshRenderer>().sharedMaterial=material;
        }
        void Instances(Mesh mesh,Material material,List<Matrix4x4> matrices,Mesh farMesh=null,Material farMaterial=null,float lodDistance=35)
        {
            for(int i=0;i<matrices.Count;i+=128)
                batches.Add(new Batch{mesh=mesh,farMesh=farMesh,material=material,farMaterial=farMaterial??material,lodDistance=lodDistance,meshCenter=mesh.bounds.center,meshRadius=mesh.bounds.extents.magnitude,matrices=matrices.GetRange(i,Mathf.Min(128,matrices.Count-i)).ToArray()});
        }
        public void BuildMichigan(Bounds bounds,Vector3[] centerline)
        {
            Clear();Bounds=bounds;
            Sky=OutdoorMaterials.Sky();owned.Add(Sky);
            var landscape=bounds;
            landscape.Expand(new Vector3(195,0,155));
            // Keep the grass under the apron clear of the far-depth buffer.
            landscape.center-=Vector3.up*.8f;
            Campus=new CampusLandscape(transform,landscape,false,Instances,true);
            var asphalt=Material("BobDIL/Michigan Paving",Color.white);
            asphalt.SetTexture("_Diffuse",Resources.Load<Texture2D>("Environment/asphalt_diff"));
            asphalt.SetTexture("_Normal",Resources.Load<Texture2D>("Environment/asphalt_nor_gl"));
            asphalt.SetTexture("_Roughness",Resources.Load<Texture2D>("Environment/asphalt_rough"));
            asphalt.SetTexture("_Patch",Resources.Load<Texture2D>("Environment/asphalt_03_diff"));
            asphalt.SetTexture("_PatchNormal",Resources.Load<Texture2D>("Environment/asphalt_03_nor_gl"));
            asphalt.SetTexture("_PatchRoughness",Resources.Load<Texture2D>("Environment/asphalt_03_rough"));
            Plane("Endurance apron",bounds,-.012f,asphalt);
            MichiganSpeedway.Build(transform,owned,bounds,centerline);
            var session=Object.FindAnyObjectByType<DrivingSession>();
            if(session!=null && session.track!=null && session.track.Lot==this &&
                session.visuals!=null && session.visuals.Vehicle?.wheels?.Length>0)
            {
                contactCar=session.visuals;
                footprint=MichiganSpeedway.Footprint(contactCar);
                owned.Add(footprint);
                contactShade=Material("BobDIL/Michigan Contact",Color.black);
            }
        }
        public void Build(Bounds bounds,Vector3[] left=null,Vector3[] right=null,bool speedway=false)
        {
            Clear();Bounds=bounds;
            Course=left!=null && right!=null ? new CoursePerimeter(left,right) : null;
            var loops=Course!=null?Course.loops:new[]{CoursePerimeter.Rectangle(bounds)};
            Sky=OutdoorMaterials.Sky();owned.Add(Sky);
            Campus=new CampusLandscape(transform,bounds,speedway,Instances);
            var asphalt=Material("BobDIL/Asphalt",new Color(.25f,.26f,.27f));
            var diffuse=Resources.Load<Texture2D>("Environment/asphalt_diff");
            if(diffuse!=null){asphalt.SetTexture("_Diffuse",diffuse);asphalt.SetTexture("_Normal",Resources.Load<Texture2D>("Environment/asphalt_nor_gl"));asphalt.SetTexture("_Roughness",Resources.Load<Texture2D>("Environment/asphalt_rough"));asphalt.SetFloat("_Photographic",1);}
            Material brick=null;
            if(speedway)
            {brick=Material("BobDIL/Campus Surface",new Color(.61f,.46f,.27f));brick.SetFloat("_Mode",2);}
            if(!speedway)
            {
                asphalt.SetFloat("_ParkingLot",1);
                asphalt.SetVector("_LotCenter",bounds.center);
                asphalt.SetVector("_LotSize",bounds.size);
                Plane("Continuous parking lot asphalt",bounds,bounds.min.y-.012f,asphalt);
                BuildParkingDetails(bounds,asphalt);
            }
            else if(Course==null)Plane("Speedway brick preview",bounds,bounds.min.y-.012f,brick);
            else
            {
                var ribbons=new[]{new LotMesh(),new LotMesh()};
                var l=Course.pavedLeft;var r=Course.pavedRight;
                for(int i=0;i<l.Length;i++)
                {
                    int j=(i+1)%l.Length;
                    var p=(l[i]+r[i])*.5f;
                    bool onSpeedway=speedway&&Mathf.Abs(p.x)<10&&p.z>12&&p.z<651;
                    if(Campus.Elevation!=null)
                        ribbons[onSpeedway?1:0].DrapedQuad(l[i],l[j],r[j],r[i],p=>Campus.OnSurface(p)-Vector3.up*.012f);
                    else ribbons[onSpeedway?1:0].Quad(l[i]-Vector3.up*.012f,l[j]-Vector3.up*.012f,r[j]-Vector3.up*.012f,r[i]-Vector3.up*.012f,Color.white);
                }
                for(int i=0;i<2;i++)
                {var mesh=ribbons[i].Build(i==0?"Mapped race asphalt":"Speedway golden brick");owned.Add(mesh);if(mesh.vertexCount>0)Instances(mesh,i==0?asphalt:brick,new List<Matrix4x4>{Matrix4x4.identity});}
            }
            var rubber=Material("Standard",new Color(.065f,.068f,.07f));rubber.SetFloat("_Glossiness",.23f);
            Mesh tire=LotMesh.Tires();owned.Add(tire);var matrices=new List<Matrix4x4>();
            foreach(var loop in loops)foreach(var sample in loop.Samples(.66f))
            {
                var p=sample.position;if(Campus.Elevation!=null)p.y=Campus.SurfaceHeight(p.x,p.z);
                tires.Add(p);matrices.Add(Matrix4x4.TRS(p,Quaternion.identity,Vector3.one));
            }
            tireBatchStart=batches.Count;Instances(tire,rubber,matrices);
            var rng=new System.Random(715);float R(float a,float b)=>Mathf.Lerp(a,b,(float)rng.NextDouble());
            var plants=new[]{new List<Matrix4x4>(),new List<Matrix4x4>(),new List<Matrix4x4>()};
            for(int row=0;row<2;row++)
            foreach(var loop in Course!=null?Course.PlantLoops(row):loops)
            foreach(var sample in loop.Samples(1.75f,row==0?.25f:.75f))
            {
                // Trunks sit about 0.6 m beyond the outer tire face; the canopy
                // overhangs the wall instead of leaving another empty apron.
                Vector3 p=sample.position+sample.outward*(Course!=null?0:row==0?.95f:2.30f);
                if(Campus.Elevation!=null)p.y=Campus.SurfaceHeight(p.x,p.z);
                float size=R(.88f,1.14f);
                float height=1;
                plants[rng.Next(plants.Length)].Add(Matrix4x4.TRS(p,Quaternion.Euler(0,R(0,360),0),new Vector3(size,R(.88f,1.15f)*height,size)));
                PlantCount++;
            }
            var leafMaterial=Material("BobDIL/Cannabis Foliage",Color.white);
            leafMaterial.mainTexture=Resources.Load<Texture2D>("Environment/Cannabis/fan_leaf");
            var stemMaterial=Material("Standard",new Color(.27f,.32f,.12f));stemMaterial.SetFloat("_Glossiness",.13f);
            for(int variant=0;variant<plants.Length;variant++)
            {
                CannabisPlantMesh.Build(810+variant,false,out Mesh stems,out Mesh leaves);
                CannabisPlantMesh.Build(810+variant,true,out Mesh farStems,out Mesh farLeaves);
                owned.AddRange(new Object[]{stems,leaves,farStems,farLeaves});
                Instances(stems,stemMaterial,plants[variant],farStems);
                Instances(leaves,leafMaterial,plants[variant],farLeaves);
            }
            if(Course==null)
            {
                // The menu/designer pad uses the same three-foot painted-edge gap.
                var paintBounds=bounds;paintBounds.Expand(new Vector3(-2*(CoursePerimeter.Clearance+CoursePerimeter.TireRadius),0,-2*(CoursePerimeter.Clearance+CoursePerimeter.TireRadius)));
                var edge=CoursePerimeter.Rectangle(paintBounds).points;var paint=new LotMesh();
                for(int i=0;i<edge.Length;i++)
                {
                    Vector3 a=edge[i]+Vector3.up*.003f,b=edge[(i+1)%edge.Length]+Vector3.up*.003f;
                    Vector3 n=Vector3.Cross((b-a).normalized,Vector3.up)*.06f;
                    if(Campus.Elevation!=null)
                        paint.DrapedQuad(a+n,b+n,b-n,a-n,p=>new Vector3(p.x,Campus.SurfaceHeight(p.x,p.z)+.003f,p.z));
                    else paint.Quad(a+n,b+n,b-n,a-n,Color.white);
                }
                var mesh=paint.Build("Preview pad edge");owned.Add(mesh);
                Instances(mesh,Material("Standard",new Color(1,.78f,.025f)),new List<Matrix4x4>{Matrix4x4.identity});
            }
        }
        void BuildParkingDetails(Bounds bounds,Material asphalt)
        {
            var rng=new System.Random(4107);
            float R(float a,float b)=>Mathf.Lerp(a,b,(float)rng.NextDouble());
            float y=bounds.min.y+.001f;
            void Add(string name,LotMesh source,Material material)
            {
                var mesh=source.Build(name);owned.Add(mesh);
                Instances(mesh,material,new List<Matrix4x4>{Matrix4x4.identity});
            }
            var repairs=new LotMesh();var cracks=new LotMesh();
            int count=Mathf.Clamp(Mathf.RoundToInt(bounds.size.x*bounds.size.z/1600),4,40);
            for(int i=0;i<count;i++)
            {
                float x=R(bounds.min.x+8,bounds.max.x-8),z=R(bounds.min.z+8,bounds.max.z-8);
                float w=R(1.2f,3.2f),h=R(1.5f,5);
                if(i%3==0)repairs.Quad(new Vector3(x-w,y,z-h),new Vector3(x-w,y,z+h),new Vector3(x+w,y,z+h),new Vector3(x+w,y,z-h),Color.white);
                Vector3 p=new Vector3(x,y+.001f,z);
                float angle=R(0,Mathf.PI*2);
                for(int j=0;j<12;j++)
                {
                    angle+=R(-.55f,.55f);
                    Vector3 q=p+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*R(.35f,1.2f);
                    q.x=Mathf.Clamp(q.x,bounds.min.x+.5f,bounds.max.x-.5f);
                    q.z=Mathf.Clamp(q.z,bounds.min.z+.5f,bounds.max.z-.5f);
                    Vector3 n=Vector3.Cross((q-p).normalized,Vector3.up)*R(.005f,.018f);
                    cracks.Quad(p+n,q+n,q-n,p-n,Color.white);
                    p=q;
                }
            }
            var repairMaterial=new Material(asphalt){name="Older asphalt repairs",hideFlags=HideFlags.HideAndDontSave,enableInstancing=true};
            repairMaterial.SetFloat("_SurfaceTone",.69f);owned.Add(repairMaterial);
            Add("Asphalt resurfacing patches",repairs,repairMaterial);
            var tar=Material("Standard",new Color(.07f,.068f,.063f));tar.SetFloat("_Glossiness",.13f);
            Add("Irregular sealed pavement cracks",cracks,tar);
            var curb=new LotMesh();
            foreach(int side in new[]{-1,1})
            {
                curb.Box(new Vector3(bounds.center.x,bounds.min.y+.04f,bounds.center.z+side*(bounds.extents.z+.15f)),new Vector3(bounds.size.x+.6f,.12f,.3f));
                curb.Box(new Vector3(bounds.center.x+side*(bounds.extents.x+.15f),bounds.min.y+.04f,bounds.center.z),new Vector3(.3f,.12f,bounds.size.z));
            }
            var concrete=Material("Standard",new Color(.46f,.44f,.39f));concrete.SetFloat("_Glossiness",.1f);
            Add("Parking lot concrete edge",curb,concrete);
            var poles=new LotMesh();var heads=new LotMesh();
            foreach(int side in new[]{-1,1})for(int i=0;i<3;i++)
            {
                Vector3 p=new Vector3(bounds.center.x+side*(bounds.extents.x+4),bounds.min.y,Mathf.Lerp(bounds.min.z+8,bounds.max.z-8,i/2f));
                poles.Tube(p,p+Vector3.up*8.5f,.095f,.065f);
                poles.Tube(p+Vector3.up*8.3f,p+Vector3.up*8.3f+Vector3.left*side*1.1f,.055f,.04f);
                heads.Box(p+Vector3.up*8.3f+Vector3.left*side*1.2f,new Vector3(.65f,.12f,.28f));
            }
            var metal=Material("Standard",new Color(.29f,.30f,.30f));metal.SetFloat("_Metallic",.7f);metal.SetFloat("_Glossiness",.35f);
            Add("Parking lot light poles",poles,metal);Add("Daytime unlit lamp housings",heads,metal);
        }
        void OnEnable(){Camera.onPreCull+=Draw;}
        void OnDisable(){Camera.onPreCull-=Draw;Clear();}
        void Draw(Camera camera)
        {
            if((camera.cullingMask&(1<<gameObject.layer))==0)return;
            if(contactCar!=null && contactCar.isActiveAndEnabled)
            {
                var car=contactCar.transform;
                var position=car.position;
                position.y=0;
                Graphics.DrawMesh(footprint,position,Quaternion.Euler(0,car.eulerAngles.y,0),
                    contactShade,gameObject.layer,camera,0,null,false,false);
            }
            GeometryUtility.CalculateFrustumPlanes(camera,frustum);
            foreach(var batch in batches)
            {
                if(batch.farMesh==null)DrawBatch(camera,batch.mesh,batch.material,batch.matrices,batch.matrices.Length,true);
                else
                {
                    int near=0,far=0;
                    foreach(var matrix in batch.matrices)
                    {
                        Vector3 position=matrix.GetColumn(3);
                        float distance=(position-camera.transform.position).sqrMagnitude;
                        if(distance>950*950)continue;
                        Vector3 center=matrix.MultiplyPoint3x4(batch.meshCenter);
                        float radius=batch.meshRadius*Mathf.Max(matrix.GetColumn(0).magnitude,Mathf.Max(matrix.GetColumn(1).magnitude,matrix.GetColumn(2).magnitude))+4;
                        bool visible=true;foreach(var plane in frustum)if(plane.GetDistanceToPoint(center)<-radius){visible=false;break;}
                        if(!visible)continue;
                        if(distance<batch.lodDistance*batch.lodDistance)batch.near[near++]=matrix;
                        else batch.far[far++]=matrix;
                    }
                    DrawBatch(camera,batch.mesh,batch.material,batch.near,near,true);
                    DrawBatch(camera,batch.farMesh,batch.farMaterial,batch.far,far,false);
                }
            }
        }
        void DrawBatch(Camera camera,Mesh mesh,Material material,Matrix4x4[] matrices,int count,bool shadows)
        {
            if(count==0 || mesh.vertexCount==0)return;
            var casting=shadows?ShadowCastingMode.On:ShadowCastingMode.Off;
            if(SystemInfo.supportsInstancing)Graphics.DrawMeshInstanced(mesh,0,material,matrices,count,null,casting,true,gameObject.layer,camera,LightProbeUsage.Off);
            else for(int i=0;i<count;i++)Graphics.DrawMesh(mesh,matrices[i],material,gameObject.layer,camera,0,null,casting,true,null,LightProbeUsage.Off);
        }

        public bool TryContact(Vector3 position,Vector3 extents,out Contact contact)
        {
            if(Course!=null)return Course.TryContact(position,extents,out contact);
            Vector3 corrected=position,normal=Vector3.zero;float deepest=0;
            for(int axis=0;axis<3;axis+=2)
            {
                float low=Bounds.min[axis]+extents[axis]+.34f,high=Bounds.max[axis]-extents[axis]-.34f;
                float value=Mathf.Clamp(position[axis],low,high),depth=Mathf.Abs(value-position[axis]);corrected[axis]=value;
                if(depth>deepest){deepest=depth;normal=Vector3.zero;normal[axis]=Mathf.Sign(value-position[axis]);}
            }
            Vector3 point=corrected-Vector3.Scale(normal,extents+Vector3.one*.34f);point.y=Bounds.min.y;
            contact=new Contact{position=corrected,point=point,normal=normal};return deepest>0;
        }
        public void Impact(Vector3 point,Vector3 normal,float speed)
        {
            if(speed<.1f)return;
            if(Campus?.Elevation!=null)point.y=Campus.SurfaceHeight(point.x,point.z);
            for(int i=0;i<tires.Count;i++)
            {
                float d=Vector3.Distance(point,tires[i]);if(d>2)continue;
                if(!springs.TryGetValue(i,out var spring)){spring=new BarrierSpring();springs.Add(i,spring);}
                spring.Kick(-normal*Mathf.Min(2,speed*.14f)*(1-d/2));
            }
        }
        void Update(){StepVisuals(Time.deltaTime);}
        public void StepVisuals(float dt)
        {
            settled.Clear();
            foreach(var pair in springs)
            {
                int index=pair.Key;var spring=pair.Value;spring.Step(dt);float squash=spring.Offset.magnitude*.18f;
                batches[tireBatchStart+index/128].matrices[index%128]=Matrix4x4.TRS(tires[index]+spring.Offset,Quaternion.identity,new Vector3(1+squash,1-squash,1+squash));
                if(!spring.Moving)settled.Add(index);
            }
            foreach(int index in settled)springs.Remove(index);
        }
        void Clear()
        {
            contactCar=null;footprint=null;contactShade=null;
            Campus?.Dispose();Campus=null;
            batches.Clear();tires.Clear();springs.Clear();PlantCount=0;Course=null;tireBatchStart=0;
            for(int i=transform.childCount-1;i>=0;i--)Release(transform.GetChild(i).gameObject);
            foreach(var item in owned)Release(item);owned.Clear();Sky=null;
        }
        static void Release(Object value){if(value==null)return;if(Application.isPlaying)Destroy(value);else DestroyImmediate(value);}
    }
}
