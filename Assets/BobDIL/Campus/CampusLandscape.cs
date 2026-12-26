using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace BobDIL
{
    // Presentation terrain. FMUs and race timing retain their horizontal coordinates.
    public sealed partial class CampusLandscape : IDisposable
    {
        readonly List<Object> owned=new List<Object>();
        readonly Transform root;Bounds protectedGround;readonly float ground;readonly bool parkingLot;
        readonly List<Bounds> plots=new List<Bounds>();
        readonly Action<Mesh,Material,List<Matrix4x4>,Mesh,Material,float> instances;
        readonly Material[] materials;
        readonly System.Random random=new System.Random(1947);
        public int TreeCount{get;private set;}
        public int NorthTreeCount{get;private set;}
        public int SkylineBuildings{get;private set;}
        public int NeighborhoodCount{get;private set;}
        public int LandmarkCount{get;private set;}
        public int TerrainTiles{get;private set;}
        public Bounds TerrainBounds{get;private set;}
        public Vector3 TowerPosition{get;private set;}
        float R(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
        Material Surface(string name,Color color,float mode)
        {
            var m=new Material(Shader.Find("BobDIL/Campus Surface")){name=name,color=color,enableInstancing=true,hideFlags=HideFlags.HideAndDontSave};
            m.SetFloat("_Mode",mode);owned.Add(m);return m;
        }
        Material Standard(string name,Color color,float metal,float smooth)
        {
            var m=new Material(Shader.Find("Standard")){name=name,color=color,enableInstancing=true,hideFlags=HideFlags.HideAndDontSave};
            m.SetFloat("_Metallic",metal);m.SetFloat("_Glossiness",smooth);owned.Add(m);return m;
        }
        public CampusLandscape(Transform parent,Bounds bounds,bool speedway,Action<Mesh,Material,List<Matrix4x4>,Mesh,Material,float> draw,bool michigan=false)
        {
            instances=draw;ground=bounds.min.y-.035f;parkingLot=!speedway;
            var go=new GameObject(parkingLot?"Parking lot surroundings":"Speedway campus landscape"){hideFlags=HideFlags.HideAndDontSave,layer=parent.gameObject.layer};
            root=go.transform;root.SetParent(parent,false);
            materials=new[]{Surface("Austin limestone",new Color(.68f,.62f,.49f),0),Surface("Warm campus brick",new Color(.48f,.28f,.15f),1),
                Standard("Blue grey glazing",new Color(.20f,.29f,.33f),.55f,.84f),Standard("Bronze window frames",new Color(.17f,.15f,.115f),.65f,.40f),
                Surface("Clay roof tile",new Color(.40f,.15f,.065f),4),Standard("Deep window reveals",new Color(.06f,.07f,.07f),0,.3f),
                Surface("Golden herringbone brick",new Color(.61f,.46f,.27f),2),Standard("Clock gilding",new Color(.66f,.46f,.13f),.72f,.55f),
                Standard("Clock enamel",new Color(.88f,.85f,.72f),.1f,.35f),Surface("Grey clapboard",new Color(.48f,.51f,.49f),5),Surface("Slate shingle",new Color(.22f,.23f,.23f),4),Standard("Football turf",new Color(.12f,.24f,.075f),0,.12f)};
            protectedGround=bounds;
            if(speedway) BuildMappedCampus(false);
            BuildTerrain();BuildTrees(speedway,false,bounds,michigan);
        }
        void Place(string name,Vector3 p,float yaw,int kind)
        {
            p.y=ground;var building=new CampusBuildings(root,name,p,yaw,materials,owned);
            if(kind==0){building.Tower();TowerPosition=p;}
            else if(kind==1)building.Gdc();else if(kind==2)building.Eer();else if(kind==3)building.Etc();else if(kind==6)building.TacoJoint();else if(kind==7)building.Oakview();else building.Hall(name,kind==4?3:4);
            building.Finish();if(kind<4)LandmarkCount++;if(kind>=6)NeighborhoodCount++;
            // Conservative footprints reserve lawns, forecourts and clear sight lines.
            var size=kind==0?new Vector3(84,1,53):kind==6?new Vector3(27,1,24):kind==7?new Vector3(36,1,42):new Vector3(58,1,64);
            if(Mathf.Abs(Mathf.Sin(yaw*Mathf.Deg2Rad))>.5f)size=new Vector3(size.z,1,size.x);
            plots.Add(new Bounds(p,size));
            var pad=new LotMesh();pad.Box(p+Vector3.up*.045f,new Vector3(size.x,.09f,size.z));
            MeshObject(name+" forecourt",pad,materials[6]);
        }
        void BuildSkyline()
        {
            // West is -X, north is +Z. Only the taller, layered roofline reaches
            // above the campus foreground; heights/shapes are artistic approximations.
            for(int i=0;i<22;i++)
            {
                float x=protectedGround.min.x-110-(i%3)*65-R(0,25);
                float z=protectedGround.center.z-310+i*29+R(-16,16);
                var p=new Vector3(x,Height(x,z)-1,z);float height=R(42,108);
                var building=new CampusBuildings(root,"West Campus skyline "+(i+1),p,R(-8,8),materials,owned);
                building.Skyline(height,i%4);building.Finish();SkylineBuildings++;
                plots.Add(new Bounds(p,new Vector3(45,height,48)));
            }
        }
        void BuildCourseCampus(Bounds bounds)
        {
            float x=bounds.max.x+40,z=bounds.center.z;
            Place("UT Tower",new Vector3(bounds.min.x-65,0,z+35),0,0);
            Place("Gates Dell Complex",new Vector3(x,0,z-75),90,1);
            Place("Engineering Education and Research Center",new Vector3(x,0,z+15),90,2);
            Place("Engineering Teaching Center",new Vector3(x,0,z+110),90,3);
            foreach(var plot in plots){protectedGround.Encapsulate(plot.min);protectedGround.Encapsulate(plot.max);}
        }
        public float Height(float x,float z)
        {
            if(elevation!=null)return SurfaceHeight(x,z)-.08f;
            float dx=Mathf.Max(protectedGround.min.x-x,0,x-protectedGround.max.x);
            float dz=Mathf.Max(protectedGround.min.z-z,0,z-protectedGround.max.z);
            float distance=Mathf.Sqrt(dx*dx+dz*dz),blend=Mathf.SmoothStep(0,1,distance/100);
            if(parkingLot)return ground+Mathf.SmoothStep(0,1,distance/180)*(1+5*Mathf.PerlinNoise(x*.004f+19,z*.004f+37));
            float hills=9+24*Mathf.PerlinNoise(x*.0031f+19,z*.0031f+37)+9*Mathf.PerlinNoise(x*.009f+7,z*.009f+3);
            return ground+blend*hills;
        }
        void BuildTerrain()
        {
            var grass=Surface("Living campus terrain",Color.white,3);
            Vector3 center=protectedGround.center;int tiles=parkingLot?12:20;const float width=120;
            TerrainBounds=new Bounds(new Vector3(center.x,ground+25,center.z),new Vector3(tiles*width,60,tiles*width));
            for(int tx=0;tx<tiles;tx++)for(int tz=0;tz<tiles;tz++)
            {
                float x=center.x+(tx-tiles/2)*width,z=center.z+(tz-tiles/2)*width;
                // Shared edge samples and analytic normals prevent visible tile seams.
                int count=elevation!=null?24:parkingLot?8:16;float step=width/count;var verts=new Vector3[(count+1)*(count+1)];var normals=new Vector3[verts.Length];
                var indices=new int[count*count*6];
                for(int i=0;i<=count;i++)for(int j=0;j<=count;j++)
                {
                    float px=x+i*step,pz=z+j*step;int k=i*(count+1)+j;
                    verts[k]=new Vector3(px,Height(px,pz),pz);
                    normals[k]=new Vector3(Height(px-.3f,pz)-Height(px+.3f,pz),.6f,Height(px,pz-.3f)-Height(px,pz+.3f)).normalized;
                }
                int index=0;for(int i=0;i<count;i++)for(int j=0;j<count;j++)
                {
                    int a=i*(count+1)+j,b=a+count+1;
                    indices[index++]=a;indices[index++]=a+1;indices[index++]=b+1;indices[index++]=a;indices[index++]=b+1;indices[index++]=b;
                }
                var mesh=new Mesh{name="Rolling ground tile",vertices=verts,normals=normals,triangles=indices,hideFlags=HideFlags.HideAndDontSave};mesh.RecalculateBounds();owned.Add(mesh);
                MeshObject("Campus terrain "+tx+" "+tz,mesh,grass);TerrainTiles++;
            }
        }
        bool InPlot(Vector3 p,float margin=0)
        {
            foreach(var plot in plots)if(Mathf.Abs(p.x-plot.center.x)<plot.extents.x+margin&&Mathf.Abs(p.z-plot.center.z)<plot.extents.z+margin)return true;
            return false;
        }
        void BuildTrees(bool street,bool preview,Bounds bounds,bool michigan=false)
        {
            var matrices=new List<Matrix4x4>();
            void Tree(float x,float z,float size)
            {
                Vector3 p=new Vector3(x,Height(x,z),z);if(InPlot(p,-2))return;
                if(mapped!=null&&x>425&&x<510&&z-mapOffset.y>-10&&z-mapOffset.y<135)return;
                if(mapped!=null&&(mapped.InsideBuilding(new Vector2(x,z)-mapOffset,2)||mapped.NearRoad(new Vector2(x,z)-mapOffset,2)))return;
                matrices.Add(Matrix4x4.TRS(p,Quaternion.Euler(0,R(0,360),0),new Vector3(size*R(1.02f,1.28f),size*R(.85f,1.07f),size*R(1.02f,1.28f))));
            }
            if(michigan)
            {
                // Layered, irregular tree masses behind the paddock and stands.
                for(int i=0;i<145;i++)
                {
                    var angle=R(0,Mathf.PI*2);
                    var edge=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                    edge/=Mathf.Max(Mathf.Abs(edge.x),Mathf.Abs(edge.y));
                    float x=bounds.center.x+edge.x*(bounds.extents.x+R(23,102));
                    float z=bounds.center.z+edge.y*(bounds.extents.z+R(23,102));
                    float height=R(1,2.15f);
                    for(int j=0;j<10;j++)Tree(x+R(-22,22),z+R(-22,22),height*R(.55f,1.25f));
                }
            }
            else if(parkingLot)
            {
                // A modest irregular tree belt, with a few distant groves. The
                // lot has no campus buildings or thousands of hidden city trees.
                for(int row=0;row<3;row++)
                {
                    float inset=12+row*15;
                    for(float x=bounds.min.x-15;x<bounds.max.x+15;x+=13)
                    {
                        Tree(x+R(-4,4),bounds.min.z-inset+R(-3,3),R(1.2f,1.85f));
                        Tree(x+R(-4,4),bounds.max.z+inset+R(-3,3),R(1.2f,1.85f));
                    }
                    for(float z=bounds.min.z;z<bounds.max.z;z+=14)
                    {
                        Tree(bounds.min.x-inset+R(-3,3),z+R(-4,4),R(1.2f,1.85f));
                        Tree(bounds.max.x+inset+R(-3,3),z+R(-4,4),R(1.2f,1.85f));
                    }
                }
                for(int i=0;i<110;i++)
                {
                    float x=bounds.center.x+R(-400,400),z=bounds.center.z+R(-400,400);
                    if(x>bounds.min.x-60&&x<bounds.max.x+60&&z>bounds.min.z-60&&z<bounds.max.z+60)continue;
                    Tree(x,z,R(1.25f,2));
                }
            }
            else
            {
            if(mapped!=null)
            {
                // Mapped street tangents keep tree rows parallel to actual bends.
                foreach(var road in mapped.route)
                    for(int i=1;i<road.points.Length;i++)
                    {
                        Vector2 a=road.points[i-1],b=road.points[i],d=(b-a).normalized,n=new Vector2(-d.y,d.x);
                        for(float t=8;t<Vector2.Distance(a,b);t+=16)
                            for(int side=-1;side<=1;side+=2)
                            {var p=a+d*t+n*side*11+mapOffset;Tree(p.x,p.y,R(1.3f,1.75f));}
                    }
                // Campus quads and creek-side canopy, excluding real buildings/walks.
                for(int i=0;i<1800;i++)
                {float x=R(-430,600),z=R(-240,1000)+mapOffset.y;Tree(x,z,R(1.25f,1.8f));}
            }
            // Groves outside the protected driving area, with open building forecourts.
            Bounds exclusion=street?protectedGround:bounds;exclusion.Expand(new Vector3(16,0,16));
            for(int i=0;i<1800;i++)
            {
                float x=protectedGround.center.x+R(-740,740),z=protectedGround.center.z+R(-740,740);
                if(x>exclusion.min.x&&x<exclusion.max.x&&z>exclusion.min.z&&z<exclusion.max.z)continue;
                if(Mathf.PerlinNoise(x*.013f+24,z*.013f+15)<.43f)continue;
                Tree(x,z,R(1.25f,2.1f));
            }
            // A nearer western grove hides the skyline bases so rooftops read
            // as a separate neighborhood beyond the campus foreground.
            for(int row=0;row<5;row++)
                for(float z=protectedGround.min.z;z<protectedGround.max.z;z+=14)
                    Tree(protectedGround.min.x-18-row*14+R(-3,3),z+R(-4,4),R(1.75f,2.4f));
            // A continuous northern woodland, rather than isolated trees on a lawn.
            float north=protectedGround.max.z+12;
            for(float x=-530;x<650;x+=13)for(float z=north;z<north+360;z+=13)
            {
                int before=matrices.Count;Tree(x+R(-4,4),z+R(-4,4),R(1.5f,2.35f));NorthTreeCount+=matrices.Count-before;
            }
            }
            TreeCount=matrices.Count;
            var near=Resources.Load<GameObject>("Environment/Woodland/TreeNear");
            if(near==null)throw new InvalidOperationException("Campus woodland meshes are missing.");
            var dimensions=JsonUtility.FromJson<TreeImpostorDimensions>(Resources.Load<TextAsset>("Environment/Woodland/distant_tree").text);
            // FBX stores centimetre meshes under a 100x node transform. The baked
            // silhouette is measured in world metres, so undo that node scale.
            var first=near.GetComponentInChildren<MeshFilter>();
            float meshUnits=(near.transform.worldToLocalMatrix*first.transform.localToWorldMatrix).GetColumn(1).magnitude;
            float e=dimensions.extent/meshUnits,y=dimensions.centerY/meshUnits;
            var card=new LotMesh();card.Quad(new Vector3(-e,y-e,0),new Vector3(-e,y+e,0),new Vector3(e,y+e,0),new Vector3(e,y-e,0),Color.white);
            var billboard=card.Build("Distant woodland silhouette");billboard.bounds=new Bounds(Vector3.zero,Vector3.one*(2*(y+e)));owned.Add(billboard);
            var empty=new Mesh{name="Distant trunk included in silhouette",hideFlags=HideFlags.HideAndDontSave};owned.Add(empty);
            var distantMaterial=new Material(Resources.Load<Shader>("BobDILWoodlandDistant")){enableInstancing=true,hideFlags=HideFlags.HideAndDontSave};
            distantMaterial.mainTexture=Resources.Load<Texture2D>("Environment/Woodland/distant_tree");owned.Add(distantMaterial);
            foreach(var filter in near.GetComponentsInChildren<MeshFilter>())
            {
                string type=filter.name.Contains("Leaves")?"leaves":filter.name.Contains("Trunk")?"trunk":"branch";
                Material material;
                if(type=="leaves")
                {
                    material=new Material(Shader.Find("BobDIL/Leaves")){name="Photographed woodland foliage",enableInstancing=true,hideFlags=HideFlags.HideAndDontSave};
                    material.SetTexture("_AlphaTex",Resources.Load<Texture2D>("Environment/Woodland/leaves_alpha"));
                    material.color=new Color(.87f,.94f,.76f);material.SetFloat("_Cutoff",.14f);owned.Add(material);
                }
                else material=Standard("Woodland "+type,Color.white,0,.15f);
                material.mainTexture=Resources.Load<Texture2D>("Environment/Woodland/"+type+"_diff");
                material.SetTexture("_BumpMap",Resources.Load<Texture2D>("Environment/Woodland/"+type+"_nor_gl"));material.EnableKeyword("_NORMALMAP");
                Matrix4x4 local=near.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix;
                var transformed=new List<Matrix4x4>(matrices.Count);foreach(var m in matrices)transformed.Add(m*local);
                instances(filter.sharedMesh,material,transformed,type=="leaves"?billboard:empty,distantMaterial,90);
            }
        }
        MeshRenderer MeshObject(string name,LotMesh source,Material material)
        {var mesh=source.Build(name);owned.Add(mesh);return MeshObject(name,mesh,material);}
        MeshRenderer MeshObject(string name,Mesh mesh,Material material)
        {
            var go=new GameObject(name){hideFlags=HideFlags.HideAndDontSave,layer=root.gameObject.layer};go.transform.SetParent(root,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;return renderer;
        }
        public void Dispose(){foreach(var o in owned)if(o!=null){if(Application.isPlaying)Object.Destroy(o);else Object.DestroyImmediate(o);}owned.Clear();}
    }
}
