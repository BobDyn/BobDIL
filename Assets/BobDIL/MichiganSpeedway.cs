using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BobDIL
{
    // Track-relative scenery for the imported 2019 Michigan endurance map.
    // All coordinates are metres. Only the imported boundary samples determine timing.
    internal sealed class MichiganSpeedway
    {
        readonly Transform parent;
        readonly List<Object> owned;
        readonly Dictionary<Material,LotMesh> batches=new Dictionary<Material,LotMesh>();
        readonly System.Random rng=new System.Random(2019);
        Material contact;
        readonly Material wall,white,steel,navy,black,pane,concrete,red,straw,wire;
        static readonly Vector3 X=Vector3.right,Y=Vector3.up,Z=Vector3.forward;
        float Range(float a,float b)=>Mathf.Lerp(a,b,(float)rng.NextDouble());

        MichiganSpeedway(Transform parent,List<Object> owned)
        {
            this.parent=parent;
            this.owned=owned;
            wall=Masonry("Painted retaining wall",.64f,.64f,.62f);
            white=Finish("Painted concrete",.82f,.81f,.77f);
            steel=Finish("Galvanized steel",.43f,.46f,.47f,.28f);
            navy=Finish("Blue fascia",.095f,.19f,.31f);
            black=Finish("Black rubber",.09f,.10f,.105f);
            pane=Finish("Press box windows",.16f,.24f,.29f,.48f);
            concrete=Masonry("Concrete terrace",.47f,.46f,.44f);
            red=Finish("Grandstand red",.57f,.215f,.20f);
            straw=Finish("Grandstand yellow",.78f,.69f,.425f);
            wire=Finish("Catch mesh",.29f,.31f,.32f,0,"BobDIL/Michigan Wire");
        }

        Material Finish(string label,float r,float g,float b,float gloss=.12f,string shader="Standard")
        {
            var m=new Material(Shader.Find(shader)){name=label,color=new Color(r,g,b),hideFlags=HideFlags.HideAndDontSave};
            if(m.HasProperty("_Glossiness"))m.SetFloat("_Glossiness",gloss);
            if(shader=="BobDIL/Michigan Wear")
                m.SetTexture("_Grain",Resources.Load<Texture2D>("Environment/asphalt_diff"));
            owned.Add(m);
            return m;
        }
        Material Masonry(string label,float r,float g,float b)
        {
            var m=Finish(label,r,g,b,0,"BobDIL/Michigan Concrete");
            m.SetTexture("_Diffuse",Resources.Load<Texture2D>("Environment/concrete_wall_007_diff"));
            m.SetTexture("_Normal",Resources.Load<Texture2D>("Environment/concrete_wall_007_nor_gl"));
            m.SetTexture("_Roughness",Resources.Load<Texture2D>("Environment/concrete_wall_007_rough"));
            return m;
        }
        Material Plastic(string label,float r,float g,float b,bool seats=false)
        {
            var m=Finish(label,r,g,b,0,"BobDIL/Michigan Trim");
            m.SetFloat("_Seating",seats?1:0);
            m.SetTexture("_Wear",Resources.Load<Texture2D>("Environment/concrete_wall_007_diff"));
            return m;
        }
        LotMesh Mesh(Material material)
        {
            if(!batches.TryGetValue(material,out var mesh))batches[material]=mesh=new LotMesh();
            return mesh;
        }
        void Box(Material material,Vector3 point,float x,float y,float z)=>Mesh(material).Box(point,new Vector3(x,y,z));
        void Bar(Material material,Vector3 a,Vector3 b,float radius)=>Mesh(material).Tube(a,b,radius,radius,6);
        void Flush(string group)
        {
            foreach(var pair in batches)
            {
                var mesh=pair.Value.Build(group+" / "+pair.Key.name);
                owned.Add(mesh);
                var go=new GameObject(mesh.name){layer=parent.gameObject.layer,hideFlags=HideFlags.HideAndDontSave};
                go.transform.SetParent(parent,false);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial=pair.Key;
                if(pair.Key==wire || pair.Key==contact)renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            batches.Clear();
        }

        public static void Build(Transform parent,List<Object> owned,Bounds bounds,Vector3[] centerline)
        {
            var venue=new MichiganSpeedway(parent,owned);
            Vector3 a=bounds.min,b=bounds.max;
            venue.Fence(a,new Vector3(a.x,0,b.z),true);
            venue.Fence(b,new Vector3(b.x,0,a.z),false);
            venue.Fence(new Vector3(a.x,0,b.z),b,false);
            venue.Fence(new Vector3(b.x,0,a.z),a,false);
            for(int i=-3;i<=3;i++)
            {
                Vector3 point=new Vector3(a.x+.2f,.57f,bounds.center.z+84*i);
                venue.Lettering(point,"FORMULA SAE",.094f,new Color(.09f,.17f,.26f));
            }
            venue.Flush("Perimeter");
            venue.Stands(a.x-9,bounds.center.z);
            venue.Flush("Front stretch");
            venue.Paddock(bounds);
            venue.Flush("Paddock");
            venue.Rubber(centerline);
            venue.Flush("Course wear");
        }

        void Fence(Vector3 a,Vector3 b,bool tall)
        {
            var along=(b-a).normalized;
            var inward=Vector3.Cross(Y,along);
            var profile=tall ? new[]{Y*1.05f,Y*4.1f,Y*4.88f+inward*.16f,Y*5.46f+inward*.54f,Y*5.88f+inward*1.13f}
                             : new[]{Y*.77f,Y*2.82f};
            int bays=Mathf.CeilToInt((b-a).magnitude/(tall?5.2f:4.1f));
            var step=(b-a)/bays;
            var wallHeight=profile[0].y;
            Vector3 size=new Vector3(Mathf.Abs(step.x),0,Mathf.Abs(step.z));
            Vector3 depth=new Vector3(Mathf.Abs(inward.x),0,Mathf.Abs(inward.z));
            for(int i=0;i<=bays;i++)
            {
                var p=a+step*i;
                for(int j=1;j<profile.Length;j++)
                    Bar(steel,p+profile[j-1],p+profile[j],tall?.066f:.045f);
                if(i==bays)break;
                Mesh(wall).Box(p+step*.5f+Y*(wallHeight*.5f),size*.997f+depth*.38f+Y*wallHeight);
                Mesh(concrete).Box(p+step*.5f+Y*.065f,size+depth*.55f+Y*.16f);
                if(i%12==1)Bar(steel,p+profile[0],p+step+profile[1],.042f);
            }
            for(int j=1;j<profile.Length;j++)
                Mesh(wire).Quad(a+profile[j-1],a+profile[j],b+profile[j],b+profile[j-1],Color.white);
            Bar(steel,a+profile[profile.Length-1],b+profile[profile.Length-1],.036f);
            if(tall)
                for(int i=1;i<=6;i++)Bar(steel,a+Y*(1.05f+i*.51f),b+Y*(1.05f+i*.51f),.015f);
        }

        void Lettering(Vector3 p,string label,float size,Color color,float yaw=-90)
        {
            var go=new GameObject(label){layer=parent.gameObject.layer,hideFlags=HideFlags.HideAndDontSave};
            go.transform.SetParent(parent,false);
            go.transform.localPosition=p;
            go.transform.localRotation=Quaternion.Euler(0,yaw,0);
            var text=go.AddComponent<TextMesh>();
            text.font=Resources.Load<Font>("Menu/Inter");
            text.fontSize=86;text.characterSize=size;text.anchor=TextAnchor.MiddleCenter;
            text.color=color;text.text=label;
            go.AddComponent<CampusSign>().Build(text);
            var ink=go.GetComponent<MeshRenderer>().sharedMaterial;
            ink.shader=Resources.Load<Shader>("MichiganLettering");
            ink.color=color;
        }

        void Stands(float face,float center)
        {
            var seatRed=Plastic("Red seats",.55f,.215f,.18f,true);
            var seatYellow=Plastic("Yellow seats",.76f,.64f,.36f,true);
            const int sections=32,rows=38;
            const float width=17.5f;
            float length=sections*width;
            Vector3 mid=new Vector3(face,0,center);
            Box(concrete,mid-X*2+Y*2,4,4,length);
            Box(navy,mid+Y*3.95f,.36f,.96f,length);
            Box(steel,mid+Y*4.54f,.42f,.16f,length);
            for(int i=0;i<sections;i++)
            {
                Vector3 bay=mid+Z*((i+.5f-sections/2)*width);
                Box(pane,bay+Y*1.8f,.04f,2.2f,width-1);
                for(int k=0;k<6;k++)Box(white,bay+X*.05f+Y*1.8f+Z*((k-2.5f)*2.7f),.16f,2.4f,.15f);
                Vector3 stair=bay-Z*(width*.5f);
                Vector3 origin=stair-X*2.1f+Y*4.6f;
                Vector3 rise=Y*.435f-X*.805f;
                Bar(steel,origin+Y,origin+Y+rise*rows,.045f);
                for(int j=0;j<rows;j++)
                {
                    var tier=origin+rise*j;
                    var seats=((i+j/19)%2==0)?seatRed:seatYellow;
                    Box(concrete,tier+Z*(width*.5f)-Y*.24f,.83f,.46f,width);
                    Box(seats,tier+Z*(width*.5f)+Y*.14f,.44f,.27f,width-1.35f);
                    if(j%4==0)Bar(steel,tier,tier+Y,.035f);
                }
                var top=origin+rise*rows;
                Bar(steel,top-Y*top.y,top+Y*1.15f,.18f);
                Bar(steel,top,origin,.24f);
                Bar(steel,top+Y,top+Y+Z*width,.05f);
                if(i%4==0)Floodlights(top-Y*top.y,29);
            }
            for(int i=-2;i<=2;i++)
            {
                Vector3 sign=mid+Z*(i*111)+X*.4f+Y*6.28f;
                Box(navy,sign,.33f,2.83f,37);
                Box(white,sign-Y*1.42f,.37f,.13f,37.3f);
                Lettering(sign+X*.19f,"M I C H I G A N",.26f,Color.white);
            }
            Vector3 press=mid-X*30.4f+Y*23.7f;
            Box(white,press,9,7.4f,178);
            for(int level=-1;level<=1;level+=2)
            {
                Vector3 row=press+X*4.6f+Y*level*1.6f;
                Box(pane,row,.3f,2.2f,177);
                for(int j=-29;j<=29;j++)Box(steel,row+X*.2f+Z*j*3,.15f,2.4f,.15f);
            }
            Box(navy,press+Y*3.8f,11,.62f,182);
            Box(navy,press-Y*3.8f,10,.65f,181);
            for(int i=-4;i<=4;i++)Box(concrete,press+Y*4.8f+Z*i*18,2,1.55f,4.5f);
            for(int i=-2;i<=2;i++)Bar(steel,press+Y*4+Z*i*30,press+Y*Range(7,12)+Z*i*30,.064f);
        }
        void Floodlights(Vector3 p,float height)
        {
            var top=p+Y*height;
            Mesh(steel).Tube(p,top,.20f,.105f);
            Box(steel,top,.4f,1.4f,4.65f);
            for(int i=-3;i<=3;i++)for(int j=0;j<2;j++)
                Box(white,top+Z*(i*.64f)+Y*((j-.5f)*.66f)+X*.26f,.26f,.52f,.52f);
        }

        void Paddock(Bounds bounds)
        {
            // The two Michigan maps use different origins. Paddock offsets are
            // measured from the centre of the apron, independent of the timing line.
            Vector3 Infield(float x,float z)=>bounds.center+X*x+Z*z;
            var grass=Finish("Infield grass",.29f,.39f,.15f,0,"BobDIL/Campus Surface");
            grass.SetFloat("_Mode",3);
            Box(grass,Infield(-43,78.5f)-Y*.017f,46,.038f,258);
            Box(grass,Infield(34,-156.5f)-Y*.017f,48,.038f,203);
            var roofs=Finish("Garage roof",.59f,.61f,.62f);
            foreach(var p in new[]{Infield(17,-166.5f),Infield(-1,18.5f),Infield(-1,161.5f)})
            {
                Box(white,p+Y*2.2f,16,4.4f,103);
                Box(navy,p+Y*4.24f,16.55f,.52f,104);
                Box(roofs,p+Y*4.64f,17,.32f,104.4f);
                for(int i=-8;i<=8;i++)
                {
                    var door=p+Z*i*5.95f;
                    Box(i%4==0?pane:steel,door+Y*1.81f,16.1f,3.62f,5.04f);
                    Box(pane,door+Y*2.55f,16.16f,.44f,4.8f);
                    if(i%3==0)Box(steel,door+Y*5.27f,2,.96f,2.6f);
                }
            }
            foreach(int side in new[]{-1,1})
            {
                for(int i=-3;i<=3;i++)
                {
                    var p=bounds.center+Z*side*(bounds.extents.z+8)+X*i*42;
                    if(i%2==0)Floodlights(p,18);
                    for(int k=-1;k<=1;k++)Trailer(p+X*k*11+Z*side*Range(5,12));
                }
            }
            for(int i=-5;i<=5;i++)
            {
                Vector3 p=new Vector3(bounds.max.x+5,0,bounds.center.z+i*54);
                Floodlights(p,16);
                for(int j=-2;j<=2;j++)
                {
                    var spot=p+Z*(j*9);
                    Trailer(spot+X*Range(10,19));
                    if(rng.NextDouble()<.62)Canopy(spot,i%3==0?navy:white);
                }
            }
            for(int i=-3;i<=4;i++){
                var p=Infield(-61,i*28+75.5f);
                Canopy(p,i%2==0?white:navy);
                if(i%3==0)Canopy(p+Z*4.3f,red);
                Trailer(p+X*7);
            }
            // A scoring pylon provides a single, distant braking reference.
            Vector3 tower=Infield(-56,218.5f);
            Box(concrete,tower+Y*2,4.8f,4,4.8f);
            Box(navy,tower+Y*14,3.35f,22,3.35f);
            Box(white,tower+Y*24.4f,3.8f,2.3f,3.8f);
            Box(black,tower+Y*14,3.42f,17,3.42f);
            for(int i=0;i<10;i++){
                var at=tower+Y*(6.6f+i*1.64f);
                Box(steel,at,3.48f,.07f,3.48f);
                Box(straw,at+Y*.72f,1.7f,.38f,3.46f);
                Box(straw,at+Y*.72f,3.46f,.38f,1.7f);
            }
            for(int i=-3;i<=3;i++)Floodlights(Infield(-18,i*75-14.5f),14);
        }
        void Trailer(Vector3 p)
        {
            float h=Range(2.45f,3.3f);
            Box(black,p+Y*.47f,2.28f,.34f,7.2f);
            Box(rng.NextDouble()>.18?white:steel,p+Y*(.55f+h*.5f),2.46f,h,7.45f);
            Box(navy,p+Y*(.5f+h*.34f),2.49f,.18f,7.49f);
            Box(pane,p+Y*(.55f+h*.67f),2.5f,.67f,3.6f);
            foreach(float z in new[]{-1.45f,-.60f})Bar(black,p+X*1.25f+Z*z+Y*.38f,p-X*1.25f+Z*z+Y*.38f,.38f);
        }
        void Canopy(Vector3 p,Material fabric)
        {
            Vector3 peak=p+Y*3.72f;
            Vector3[] points={X+Z,X-Z,-X-Z,-X+Z};
            for(int i=0;i<4;i++){
                Vector3 a=p+points[i]*1.9f,b=p+points[(i+1)%4]*1.9f;
                Bar(white,a,a+Y*2.58f,.033f);
                Mesh(fabric).Triangle(a+Y*2.55f,b+Y*2.55f,peak,Color.white);
                Mesh(fabric).Quad(a+Y*2.55f,a+Y*2.31f,b+Y*2.31f,b+Y*2.55f,Color.white);
            }
            Box(steel,p+Y*.8f,1.8f,.13f,.8f);
            foreach(int sign in new[]{-1,1})Box(steel,p+Y*.4f+X*sign*.71f,.065f,.8f,.64f);
        }

        void Rubber(Vector3[] path)
        {
            var material=Finish("Tire scrub",.08f,.075f,.07f,0,"BobDIL/Michigan Wear");
            var marks=Mesh(material);
            int n=path.Length;
            Vector3 Normal(int i)=>Vector3.Cross(Y,path[(i+1)%n]-path[(i+n-1)%n]).normalized;
            for(int i=0;i<n;i++)
            {
                int j=(i+1)%n;
                var a=Normal(i);var b=Normal(j);
                var p=path[i]-Y*.008f;var q=path[j]-Y*.008f;
                float bend=1-Vector3.Dot(Normal((i+n-12)%n),Normal((i+12)%n));
                var color=new Color(1,1,1,.12f+.26f*Mathf.Clamp01(bend));
                foreach(int sign in new[]{-1,1})
                    marks.Quad(p+a*(sign*.65f-.40f),q+b*(sign*.65f-.40f),
                        q+b*(sign*.65f+.40f),p+a*(sign*.65f+.40f),color);
            }
        }

        public static void MarkCourse(Transform parent,List<Object> owned,TrackConfig map,Vector3[] path)
        {
            var venue=new MichiganSpeedway(parent,owned);
            venue.contact=venue.Finish("Cone contact",0,0,0,0,"BobDIL/Michigan Contact");
            var orange=venue.Plastic("Safety orange",.99f,.325f,.045f);
            var worn=venue.Plastic("Worn orange",.86f,.29f,.065f);
            var foot=venue.Plastic("Molded rubber",.52f,.17f,.075f);
            var chalk=venue.Mesh(venue.Finish("Faded course chalk",.86f,.84f,.78f,0,"BobDIL/Michigan Wear"));
            if(map.IndependentMarkers)
            {
                // Each annotation is an individual cone. The pointer axis runs from base to tip.
                int pointers=0;
                foreach(var mark in map.markers)
                {
                    Vector3 p=TrackConfig.World(mark.position),axis=TrackConfig.World(mark.axis);
                    var body=venue.rng.NextDouble()<.23?worn:orange;
                    if(mark.pointer)
                    {
                        pointers++;
                        Vector3 tilt=(axis-Y*.263f).normalized;
                        venue.Cone(p-axis*(.231f*Vector3.Dot(tilt,axis))+Y*.148f,tilt,body,foot);
                    }
                    else venue.Cone(p,Y,body,foot,axis);
                }
                Vector3 a=TrackConfig.World(map.timing[0]),b=TrackConfig.World(map.timing[1]);
                Vector3 half=Vector3.Cross(Y,b-a).normalized*.06f;
                chalk.Quad(a-half,a+half,b+half,b-half,Color.white);
                venue.Flush("Endurance");
                Debug.Log($"Michigan plan loaded {map.markers.Length-pointers} uprights and {pointers} pointers");
                return;
            }
            foreach(var edge in new[]{map.boundary1,map.boundary2})
            {
                int n=edge.Length;
                Vector3 Normal(int i)=>Vector3.Cross(Y,TrackConfig.World(edge[(i+1)%n]-edge[(i+n-1)%n])).normalized*.047f;
                for(int i=0;i<n;i++)
                {
                    int j=(i+1)%n;
                    var p=TrackConfig.World(edge[i])-Y*.007f;var q=TrackConfig.World(edge[j])-Y*.007f;
                    float wear=Mathf.PerlinNoise(i*.18f,3.7f);
                    chalk.Quad(p-Normal(i),q-Normal(j),q+Normal(j),p+Normal(i),new Color(1,1,1,.14f+wear*.37f));
                }
            }
            var cones=new[]{map.cones1,map.cones2};
            for(int i=0;i<cones[0].Length;i++)
            {
                var across=TrackConfig.World(cones[1][i])-TrackConfig.World(cones[0][i]);
                for(int side=0;side<2;side++)
                {
                    var spot=TrackConfig.World(cones[side][i]);
                    var material=venue.rng.NextDouble()<.23?worn:orange;
                    venue.Cone(spot,Y,material,foot);
                    // Tipped cones point toward the lane at selected apexes.
                    var row=cones[side];
                    Vector3 incoming=spot-TrackConfig.World(row[(i+row.Length-1)%row.Length]);
                    Vector3 outgoing=TrackConfig.World(row[(i+1)%row.Length])-spot;
                    Vector3 inward=across.normalized*(side==0?1:-1);
                    if(i!=0 && Vector3.Dot(outgoing.normalized-incoming.normalized,inward)<-.32f)
                        venue.Cone(spot-inward*.72f+Y*.148f,(inward-Y*.263f).normalized,material,foot);
                }
            }
            var left=TrackConfig.World(cones[0][0]);var right=TrackConfig.World(cones[1][0]);
            var acrossStart=(right-left).normalized;
            var tangent=(path[1]-path[0]).normalized;
            // Chalk stripe and two timing cells just outside the start gate.
            chalk.Quad(left-tangent*.06f,left+tangent*.06f,right+tangent*.06f,right-tangent*.06f,Color.white);
            foreach(int sign in new[]{-1,1}){
                Vector3 p=(sign<0?left:right)+acrossStart*sign*.74f;
                venue.Box(venue.black,p+Y*.38f,.18f,.13f,.14f);
                venue.Bar(venue.steel,p,p+Y*.36f,.024f);
                venue.Box(venue.black,p+Y*.02f,.33f,.04f,.33f);
            }
            // Keep the marshal station well outside the gate and runoff.
            Vector3 marshal=right+acrossStart*13+tangent*8;
            venue.Canopy(marshal,venue.white);
            for(int i=0;i<6;i++){
                Vector3 p=marshal-X*2.4f+Z*(i*.86f-2.2f);
                Material block=i%2==0?venue.red:venue.white;
                venue.Box(block,p+Y*.38f,.47f,.76f,.83f);
                for(int j=0;j<4;j++)venue.Box(block,p+Y*(.13f+j*.18f),.54f,.10f,.82f);
            }
            venue.Flush("Endurance");
        }

        static void Shade(LotMesh mesh,Vector3 center,Vector3 across,Vector3 along,float darkness)
        {
            center.y=-.008f;
            mesh.Quad(center-across-along,center-across+along,center+across+along,
                center+across-along,new Color(1,1,1,darkness));
        }

        // One small mesh follows the displayed car on the flat Michigan apron.
        internal static Mesh Footprint(VehicleVisuals car)
        {
            var mesh=new LotMesh();
            var points=car.Vehicle.Hardpoints();
            Bounds axles=new Bounds(points[car.Vehicle.wheels[0].center]-car.Origin,Vector3.zero);
            foreach(var wheel in car.Vehicle.wheels)
            {
                var p=points[wheel.center]-car.Origin;
                axles.Encapsulate(p);
                Shade(mesh,p,X*(wheel.SectionWidth*.87f),Z*wheel.radius_m,.79f);
            }
            Shade(mesh,axles.center,X*(axles.extents.x*1.18f),Z*(axles.extents.z*1.48f),.55f);
            return mesh.Build("Apron contact shadows");
        }

        void Cone(Vector3 p,Vector3 axis,Material body,Material foot,Vector3 baseEdge=default)
        {
            // A rolled lip around a hollow tip and a weighted square foot.
            var u=baseEdge.sqrMagnitude>.99f ? baseEdge.normalized :
                Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Z:Y).normalized;
            var v=Vector3.Cross(axis,u);
            var a=p+axis*.031f;
            bool upright=axis.y>.9f;
            var length=upright?Z:Vector3.ProjectOnPlane(axis,Y).normalized;
            Shade(Mesh(contact),p+(upright?Vector3.zero:length*.18f),
                Vector3.Cross(Y,length)*.23f,length*(upright?.23f:.36f),.55f);
            Vector3[] corners={u+v,u-v,-u-v,-u+v};
            for(int j=0;j<4;j++){
                Vector3 k=corners[j]*.148f,l=corners[(j+1)%4]*.148f;
                Mesh(foot).Quad(a+k,a+l,p+l,p+k,Color.white);
            }
            Mesh(foot).Quad(a+corners[3]*.148f,a+corners[2]*.148f,a+corners[1]*.148f,a+corners[0]*.148f,Color.white);
            Mesh(foot).Quad(p+corners[0]*.148f,p+corners[1]*.148f,p+corners[2]*.148f,p+corners[3]*.148f,Color.white);
            Mesh(body).Tube(a,p+axis*.448f,.122f,.020f,16);
            Mesh(body).Tube(p+axis*.448f,p+axis*.462f,.022f,.022f,16);
            Mesh(black).Tube(p+axis*.461f,p+axis*.462f,.019f,0,16);
        }
    }
}
