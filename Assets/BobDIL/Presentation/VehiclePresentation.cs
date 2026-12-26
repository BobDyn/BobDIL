using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BobDIL
{
    [Serializable] public sealed class VehiclePresentationConfig
    {
        public string schema,name,reference,description,orange,purple,number,team,vehicleName;
        public bool enabled=true;
        public float referenceWheelbase=1.5494f,noseFront=.57f,dash=-.35f,seatBack=-1.12f,bodyHalfWidth=.335f;
        public float steeringHeight=.52f,steeringForeAft=-.46f,steeringAngle=25f;
        public float seatHipHeight=.15f,seatHipForeAft=-.81f,seatShoulderHeight=.70f;
        public float frontWingSpan=1.42f,rearWingSpan=1.13f,rearWingHeight=1.12f;
        public static VehiclePresentationConfig Read(TextAsset asset)
        {
            var c=JsonUtility.FromJson<VehiclePresentationConfig>(asset.text);
            if(c.schema!="bobdil.presentation.v1" || !ConfigGeometry.Finite(c.referenceWheelbase) || c.referenceWheelbase<=0 ||
                !ConfigGeometry.Finite(c.bodyHalfWidth)||c.bodyHalfWidth<=0 || !ConfigGeometry.Finite(c.frontWingSpan)||c.frontWingSpan<=0 ||
                !ConfigGeometry.Finite(c.rearWingSpan)||c.rearWingSpan<=0 || !ConfigGeometry.Finite(c.rearWingHeight)||c.rearWingHeight<=0 ||
                !ConfigGeometry.Finite(c.noseFront)||!ConfigGeometry.Finite(c.dash)||!ConfigGeometry.Finite(c.seatBack)||
                c.noseFront<=c.dash || c.dash<=c.seatBack ||
                !ConfigGeometry.Finite(c.steeringHeight)||c.steeringHeight<=0 ||
                !ConfigGeometry.Finite(c.steeringForeAft)||c.steeringForeAft>=c.dash||c.steeringForeAft<=c.seatBack ||
                !ConfigGeometry.Finite(c.steeringAngle)||Mathf.Abs(c.steeringAngle)>60 ||
                !ConfigGeometry.Finite(c.seatHipHeight)||c.seatHipHeight<=0 ||
                !ConfigGeometry.Finite(c.seatHipForeAft)||c.seatHipForeAft<=c.seatBack||c.seatHipForeAft>=c.steeringForeAft ||
                !ConfigGeometry.Finite(c.seatShoulderHeight)||c.seatShoulderHeight<=c.seatHipHeight)
                throw new ArgumentException("Invalid vehicle presentation dimensions.");
            return c;
        }
    }
    // Cosmetic assemblies only: no colliders, rigidbodies or model parameters.
    public sealed class VehiclePresentation : MonoBehaviour
    {
        readonly List<UnityEngine.Object> owned=new List<UnityEngine.Object>();
        readonly List<Label> labels=new List<Label>();
        Transform steering;
        Font font;Material lettering;Mesh letters;bool updatingFont;
        float front,ground,longScale;VehiclePresentationConfig config;
        struct Label {public string text;public Vector3 center,right,up;public float height;public Color color;}
        public int TriangleCount {get;private set;}
        public string ReferenceName=>config?.name;
        Vector3 P(float x,float y,float z)=>new Vector3(x,ground+y,front+z*longScale);
        Material Standard(string name,Color color,float metal=0,float gloss=.35f)
        {
            var m=new Material(Shader.Find("Standard")){name=name,color=color,hideFlags=HideFlags.HideAndDontSave};
            m.SetFloat("_Metallic",metal);m.SetFloat("_Glossiness",gloss);owned.Add(m);return m;
        }
        Material Carbon(bool livery,float patternOffset=0,bool exteriorOnly=false)
        {
            var m=new Material(Resources.Load<Shader>("BobDILCarbon")){name=livery?"Two-tone carbon panels":"Exposed resin carbon",hideFlags=HideFlags.HideAndDontSave};
            m.SetFloat("_ExteriorOnly",exteriorOnly?1:0);m.color=new Color(.026f,.029f,.034f);m.SetFloat("_Livery",livery?1:0);m.SetFloat("_PatternOffset",patternOffset);
            if(ColorUtility.TryParseHtmlString(config.orange,out var orange))m.SetColor("_Orange",orange);
            if(ColorUtility.TryParseHtmlString(config.purple,out var purple))m.SetColor("_Purple",purple);
            owned.Add(m);return m;
        }
        void MeshObject(string name,LotMesh source,Material material,Transform parent=null)
        {
            var mesh=source.Build(name);
            if(name=="Nose and open cockpit side panels"||name=="Rear accumulator body panels"||name=="Multi element carbon wings"||name=="Suede steering rim")SmoothNormals(mesh);
            owned.Add(mesh);TriangleCount+=mesh.triangles.Length/3;
            var go=new GameObject(name){hideFlags=HideFlags.DontSave};go.transform.SetParent(parent!=null?parent:transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=material;
        }
        static void SmoothNormals(Mesh mesh)
        {
            var positions=mesh.vertices;var normals=mesh.normals;
            var sums=new Dictionary<Vector3,Vector3>();
            for(int i=0;i<positions.Length;i++){sums.TryGetValue(positions[i],out var normal);sums[positions[i]]=normal+normals[i];}
            for(int i=0;i<positions.Length;i++)normals[i]=sums[positions[i]].normalized;
            mesh.normals=normals;
        }
        public void Build(VehicleVisualConfig vehicle,VehiclePresentationConfig profile)
        {
            config=profile;var points=vehicle.Hardpoints();
            front=(points["front.left.suspension.wheel_center_m"].z+points["front.right.suspension.wheel_center_m"].z)*.5f;
            float rear=(points["rear.left.suspension.wheel_center_m"].z+points["rear.right.suspension.wheel_center_m"].z)*.5f;
            longScale=(front-rear)/config.referenceWheelbase;
            if(longScale<=0)throw new ArgumentException("Presentation requires the front axle ahead of the rear axle.");
            ground=float.PositiveInfinity;foreach(var w in vehicle.wheels)ground=Mathf.Min(ground,points[w.center].y-w.radius_m);
            var carbon=Carbon(false);var livery=Carbon(true,0,true);
            var black=Standard("Satin black cockpit",new Color(.025f,.028f,.032f),.1f,.26f);
            var alloy=Standard("Brushed fasteners",new Color(.43f,.45f,.47f),.83f,.48f);
            var orange=Standard("HV cable insulation",new Color(.80f,.18f,.018f),0,.29f);
            var gold=Standard("Damper reservoirs",new Color(.56f,.34f,.075f),.75f,.48f);
            var shell=new LotMesh();
            // Bevelled carbon nose, retaining clearance around imported suspension.
            Loft(shell,new[]{new Vector4(config.noseFront,.17f,.31f,.13f),new Vector4(.35f,.225f,.43f,.10f),
                new Vector4(.04f,.27f,.53f,.095f),new Vector4(config.dash,.295f,.62f,.095f)},false);
            float width=config.bodyHalfWidth;
            for(int side=-1;side<=1;side+=2)
            {
                var a=P(side*.295f,.095f,config.dash);var b=P(side*width,.095f,config.seatBack-.06f);
                var c=P(side*width,.57f,config.seatBack-.06f);var d=P(side*.295f,.44f,config.dash);
                if(side>0)shell.Quad(a,b,c,d,Color.white);else shell.Quad(d,c,b,a,Color.white);
                shell.Quad(d,c,c+Vector3.left*side*.045f,d+Vector3.left*side*.035f,Color.white);
            }
            MeshObject("Nose and open cockpit side panels",shell,livery);
            var rearPack=new LotMesh();Loft(rearPack,new[]{new Vector4(config.seatBack-.05f,.285f,.66f,.105f),new Vector4(-1.58f,.275f,.57f,.105f)});
            MeshObject("Rear accumulator body panels",rearPack,carbon);
            var floor=new LotMesh();floor.Box(P(0,.085f,-.54f),new Vector3(width*2,.018f,2.16f*longScale));MeshObject("Carbon floor",floor,carbon);
            var aero=new LotMesh();var plates=new LotMesh();var rearPlates=new LotMesh();var mounts=new LotMesh();
            Wing(aero,config.frontWingSpan,.64f,.095f,.38f,.01f);
            Wing(aero,config.frontWingSpan*.94f,.44f,.165f,.18f,.04f);
            Wing(aero,config.frontWingSpan*.90f,.34f,.23f,.13f,.04f);
            for(int side=-1;side<=1;side+=2)
            {
                Plate(plates,side*config.frontWingSpan/2,.25f,.86f,.07f,.30f);
                mounts.Tube(P(side*.13f,.15f,.48f),P(side*.18f,.38f,.26f),.009f,.009f);
                mounts.Tube(P(side*.56f,.13f,.58f),P(side*.26f,.39f,.22f),.004f,.004f);
            }
            Wing(aero,config.rearWingSpan,-1.78f,config.rearWingHeight,.36f,.02f);
            Wing(aero,config.rearWingSpan,-1.99f,config.rearWingHeight+.12f,.21f,.065f);
            Wing(aero,config.rearWingSpan,-2.10f,config.rearWingHeight+.23f,.16f,.06f);
            for(int side=-1;side<=1;side+=2)
            {
                Plate(rearPlates,side*config.rearWingSpan/2,-2.21f,-1.56f,config.rearWingHeight-.26f,config.rearWingHeight+.34f);
                mounts.Tube(P(side*.21f,.43f,-1.49f),P(side*.31f,config.rearWingHeight,-1.85f),.011f,.011f);
                mounts.Tube(P(side*.23f,.90f,config.seatBack),P(side*.31f,config.rearWingHeight,-1.85f),.008f,.008f);
            }
            MeshObject("Multi element carbon wings",aero,carbon);MeshObject("Front wing endplates",plates,livery);MeshObject("Rear wing endplates",rearPlates,Carbon(true,config.rearWingHeight-.40f));MeshObject("Wing struts and tension stays",mounts,black);
            var hardware=new LotMesh();
            BuildSeat(carbon,black,alloy,hardware);
            var cables=new LotMesh();
            for(int side=-1;side<=1;side+=2)
            {
                for(int i=0;i<20;i++)
                {
                    float t=i/20f,u=(i+1)/20f;
                    cables.Tube(P(side*(.29f+.025f*Mathf.Sin(t*Mathf.PI)),.30f-.12f*Mathf.Sin(t*Mathf.PI),-1.22f-t*.32f),
                        P(side*(.29f+.025f*Mathf.Sin(u*Mathf.PI)),.30f-.12f*Mathf.Sin(u*Mathf.PI),-1.22f-u*.32f),.012f,.012f);
                }
                for(float z=.25f;z>config.seatBack;z-=.19f)
                    hardware.Tube(P(side*(z>config.dash?.29f:width),z>config.dash?.37f:.32f,z),P(side*(z>config.dash?.295f:width+.005f),z>config.dash?.37f:.32f,z),.0045f,.0045f,8);
            }
            MeshObject("Orange high voltage cables",cables,orange);MeshObject("Panel fasteners and harness buckle",hardware,alloy);
            var dampers=new LotMesh();foreach(var link in vehicle.links)if(link.style=="shock")
            {var a=points[link.a];var b=points[link.b];var offset=Vector3.right*(a.x<0?-.035f:.035f);dampers.Tube(Vector3.Lerp(a,b,.35f)+offset,Vector3.Lerp(a,b,.75f)+offset,.014f,.014f,12);}
            MeshObject("Anodized damper reservoirs",dampers,gold);
            BuildSteering(black,alloy,points);
            BuildMarkings(width);
            foreach(var renderer in GetComponentsInChildren<Renderer>())renderer.receiveShadows=true;
        }
        void Loft(LotMesh mesh,Vector4[] sections,bool capRear=true)
        {
            // A rounded rectangle section keeps broad carbon surfaces while
            // rolling the panel edges smoothly into the sides.
            const int count=32;
            Vector3 Corner(Vector4 section,int k)
            {
                float angle=k*Mathf.PI*2/count;
                float cx=Mathf.Cos(angle),cy=Mathf.Sin(angle);
                float x=section.y*Mathf.Sign(cx)*Mathf.Pow(Mathf.Abs(cx),.40f);
                float mid=(section.z+section.w)/2,half=(section.z-section.w)/2;
                return P(x,mid+half*Mathf.Sign(cy)*Mathf.Pow(Mathf.Abs(cy),.40f),section.x);
            }
            for(int section=0;section<sections.Length-1;section++)
                for(int step=0;step<8;step++)
                {
                    Vector4 a=Vector4.Lerp(sections[section],sections[section+1],step/8f);
                    Vector4 b=Vector4.Lerp(sections[section],sections[section+1],(step+1)/8f);
                    for(int j=0;j<count;j++)mesh.Quad(Corner(a,j),Corner(b,j),Corner(b,(j+1)%count),Corner(a,(j+1)%count),Color.white);
                }
            foreach(int end in capRear?new[]{0,sections.Length-1}:new[]{0})
            {
                var center=P(0,(sections[end].z+sections[end].w)*.5f,sections[end].x);
                for(int j=0;j<count;j++)
                    if(end==0)mesh.Triangle(center,Corner(sections[end],j),Corner(sections[end],(j+1)%count),Color.white);
                    else mesh.Triangle(center,Corner(sections[end],(j+1)%count),Corner(sections[end],j),Color.white);
            }
        }
        void Wing(LotMesh mesh,float span,float z,float y,float chord,float camber)
        {
            Vector3 A(float x,float t,int side)
            {float thick=.30f*chord*(.2969f*Mathf.Sqrt(t)-.126f*t-.3516f*t*t+.2843f*t*t*t-.1036f*t*t*t*t);return P(x,y+camber*Mathf.Sin(t*Mathf.PI)+side*thick,z+chord*(.5f-t));}
            for(int side=-1;side<=1;side+=2)for(int i=0;i<32;i++)
            {float a=(1-Mathf.Cos(i*Mathf.PI/32))*.5f,b=(1-Mathf.Cos((i+1)*Mathf.PI/32))*.5f;if(side>0)mesh.Quad(A(-span/2,a,side),A(span/2,a,side),A(span/2,b,side),A(-span/2,b,side),Color.white);else mesh.Quad(A(-span/2,b,side),A(span/2,b,side),A(span/2,a,side),A(-span/2,a,side),Color.white);}
        }
        void Plate(LotMesh mesh,float x,float back,float ahead,float bottom,float top)
        {
            float bevel=.045f;var corners=new[]{P(x,bottom,back+bevel),P(x,bottom+bevel,back),P(x,top-bevel,back),P(x,top,back+bevel),
                P(x,top,ahead-bevel),P(x,top-bevel,ahead),P(x,bottom+bevel,ahead),P(x,bottom,ahead-bevel)};
            Vector3 center=P(x,(bottom+top)/2,(back+ahead)/2);for(int i=0;i<corners.Length;i++)mesh.Triangle(center,corners[i],corners[(i+1)%corners.Length],Color.white);
        }
        void BuildSeat(Material carbon,Material black,Material alloy,LotMesh hardware)
        {
            // Illustrative seat and harness geometry in the cockpit frame.
            float hip=config.seatHipForeAft,low=config.seatHipHeight,high=config.seatShoulderHeight;
            var seat=new LotMesh();var foam=new LotMesh();var belts=new LotMesh();var tags=new LotMesh();
            seat.Quad(P(-.20f,low+.055f,hip+.30f),P(-.225f,low,hip),P(.225f,low,hip),P(.20f,low+.055f,hip+.30f),Color.white);
            seat.Quad(P(.225f,low,hip),P(.19f,high,config.seatBack),P(-.19f,high,config.seatBack),P(-.225f,low,hip),Color.white);
            for(int side=-1;side<=1;side+=2)
            {
                seat.Quad(P(side*.225f,low,hip),P(side*.19f,high,config.seatBack),P(side*.235f,high,config.seatBack+.045f),P(side*.265f,low+.08f,hip+.035f),Color.white);
                seat.Quad(P(side*.20f,low+.055f,hip+.30f),P(side*.225f,low,hip),P(side*.265f,low+.08f,hip+.035f),P(side*.235f,low+.10f,hip+.30f),Color.white);
                Vector3 bottom=P(side*.075f,low+.022f,hip+.12f),top=P(side*.11f,high-.025f,config.seatBack+.024f);
                Vector3 middle=Vector3.Lerp(bottom,top,.42f)+Vector3.forward*.015f;
                Strap(belts,bottom,middle,.05f);Strap(belts,middle,top,.05f);
                Strap(tags,Vector3.Lerp(middle,top,.48f)+Vector3.forward*.002f,Vector3.Lerp(middle,top,.64f)+Vector3.forward*.002f,.045f);
                Strap(belts,P(side*.24f,low+.07f,hip+.025f),bottom,.06f);
                Strap(belts,P(side*.065f,low+.008f,hip+.27f),bottom,.035f);
                hardware.Tube(top,top+Vector3.back*.045f,.018f,.018f,12);
                hardware.Box(P(side*.245f,low+.065f,hip+.015f),new Vector3(.024f,.038f,.005f));
            }
            // Thin padding follows the reclined seat, not a generic upright bucket.
            foam.Quad(P(.17f,low+.015f,hip+.015f),P(.145f,high-.10f,config.seatBack+.072f),P(-.145f,high-.10f,config.seatBack+.072f),P(-.17f,low+.015f,hip+.015f),Color.white);
            foam.Box(P(0,high+.12f,config.seatBack-.018f),new Vector3(.1524f,.2794f,.045f));
            var restraint=new LotMesh();restraint.Box(P(0,high+.12f,config.seatBack-.048f),new Vector3(.162f,.29f,.009f));
            MeshObject("Carbon seat pan and folded back",seat,carbon);MeshObject("Seat padding and head restraint",foam,black);
            MeshObject("Head restraint backing",restraint,carbon);
            hardware.Tube(P(0,low+.035f,hip+.12f),P(0,low+.045f,hip+.12f),.027f,.027f,20);
            MeshObject("Six point fabric harness",belts,Standard("Harness webbing",new Color(.035f,.036f,.030f),0,.05f));
            MeshObject("Harness identification labels",tags,Standard("Woven yellow labels",new Color(.70f,.55f,.10f),0,.15f));
            // The firewall belongs behind the driver, leaving the forward footwell open.
            var firewall=new LotMesh();firewall.Quad(P(-.28f,.10f,config.seatBack-.035f),P(-.28f,.72f,config.seatBack-.035f),P(.28f,.72f,config.seatBack-.035f),P(.28f,.10f,config.seatBack-.035f),Color.white);
            MeshObject("Accumulator firewall behind seat",firewall,carbon);
        }
        static void Strap(LotMesh mesh,Vector3 a,Vector3 b,float width)
        {
            Vector3 side=Vector3.Cross((b-a).normalized,Vector3.forward).normalized*width*.5f;
            if(side.sqrMagnitude<.000001f)side=Vector3.right*width*.5f;
            mesh.Quad(a+side,b+side,b-side,a-side,Color.white);
        }
        Vector3 Dash(float x,float y,float inset=0)=>P(x,y,config.dash-.018f-inset);
        void BuildSteering(Material black,Material alloy,Dictionary<string,Vector3> points)
        {
            var hub=P(0,config.steeringHeight,config.steeringForeAft);
            var go=new GameObject("Configured steering wheel"){hideFlags=HideFlags.DontSave};steering=go.transform;steering.SetParent(transform,false);steering.localPosition=hub;
            var rim=new LotMesh();var spokes=new LotMesh();
            // Cut-out carbon plate with two moulded handgrips, as in the team's CAD.
            spokes.Box(new Vector3(0,.008f,0),new Vector3(.19f,.035f,.006f));
            spokes.Box(new Vector3(0,-.035f,0),new Vector3(.052f,.085f,.006f));
            for(int side=-1;side<=1;side+=2)spokes.Box(new Vector3(side*.08f,.072f,0),new Vector3(.05f,.018f,.006f));
            spokes.Box(new Vector3(0,-.078f,0),new Vector3(.19f,.018f,.006f));
            for(int side=-1;side<=1;side+=2)
            {
                for(int i=0;i<16;i++)
                {
                    Vector3 Grip(float t)=>new Vector3(side*(.105f+.012f*Mathf.Sin(t*Mathf.PI)),Mathf.Lerp(-.075f,.075f,t),-.006f);
                    rim.Tube(Grip(i/16f),Grip((i+1)/16f),.019f,.019f,10);
                }
            }
            MeshObject("Suede steering rim",rim,black,steering);MeshObject("Steering spoke and hub",spokes,Carbon(false),steering);
            var bolts=new LotMesh();for(int i=0;i<3;i++)
            {float a=i*Mathf.PI*2/3;Vector3 p=new Vector3(Mathf.Sin(a)*.018f,Mathf.Cos(a)*.018f,-.006f);bolts.Tube(p,p-Vector3.forward*.004f,.003f,.003f,8);}
            MeshObject("Wheel mounting bolts",bolts,alloy,steering);
            var column=new LotMesh();var rack=(points["front.left.steering.rack_pickup_m"]+points["front.right.steering.rack_pickup_m"])*.5f;
            Vector3 shaft=Quaternion.Euler(config.steeringAngle,0,0)*Vector3.forward;
            Vector3 joint=hub+shaft*.22f;
            column.Tube(hub,joint,.011f,.011f,12);column.Tube(joint,rack,.009f,.009f,12);
            column.Tube(hub+shaft*.015f,hub+shaft*.065f,.024f,.024f,16);
            column.Tube(joint-shaft*.018f,joint+shaft*.018f,.018f,.018f,12);
            column.Tube(points["front.left.steering.rack_pickup_m"],points["front.right.steering.rack_pickup_m"],.023f,.023f,12);
            MeshObject("Steering column and rack housing",column,alloy);
            var dash=new LotMesh();
            dash.Box(Dash(0,.568f),new Vector3(.19f,.094f,.022f));
            // Raised side pods leave two leg openings below the instrument bridge.
            for(int side=-1;side<=1;side+=2)
            {
                dash.Quad(Dash(side*.09f,.615f),Dash(side*.235f,.575f),Dash(side*.245f,.53f),Dash(side*.09f,.521f),Color.white);
                dash.Tube(Dash(side*.22f,.562f),P(side*.27f,.50f,config.dash+.025f),.008f,.008f,8);
            }
            MeshObject("Instrument bridge with knee cutouts",dash,Carbon(false));
            var display=new LotMesh();display.Quad(Dash(-.079f,.535f,.012f),Dash(-.079f,.602f,.012f),Dash(.079f,.602f,.012f),Dash(.079f,.535f,.012f),Color.white);
            MeshObject("Dash glass",display,Standard("Dash glass",new Color(.07f,.12f,.13f),.1f,.8f));
            var red=new LotMesh();red.Tube(Dash(-.155f,.57f,.006f),Dash(-.155f,.57f,.022f),.013f,.016f,16);
            MeshObject("Dash emergency stop reference",red,Standard("Red switch cap",new Color(.55f,.015f,.008f),0,.32f));
            var controls=new LotMesh();controls.Tube(Dash(-.205f,.555f,.006f),Dash(-.205f,.555f,.02f),.010f,.010f,12);
            controls.Tube(Dash(.15f,.57f,.006f),Dash(.15f,.57f,.015f),.007f,.007f,12);
            MeshObject("Dash bias and switch references",controls,alloy);
            SetSteering(0);
        }
        public void SetSteering(float radians){if(steering!=null)steering.localRotation=Quaternion.Euler(config.steeringAngle,0,0)*Quaternion.AngleAxis(-radians*Mathf.Rad2Deg,Vector3.forward);}
        void BuildMarkings(float width)
        {
            Color ink=new Color(.025f,.025f,.025f),white=new Color(.9f,.9f,.85f);
            var roundels=new LotMesh();
            void Roundel(Vector3 center,Vector3 right,Vector3 up,float radius)
            {for(int i=0;i<48;i++){float a=i*Mathf.PI/24,b=(i+1)*Mathf.PI/24;roundels.Triangle(center,center+radius*(right*Mathf.Cos(b)+up*Mathf.Sin(b)),center+radius*(right*Mathf.Cos(a)+up*Mathf.Sin(a)),Color.white);}}
            void Text(string text,Vector3 center,Vector3 right,Vector3 up,float height,Color color)=>labels.Add(new Label{text=text,center=center,right=right,up=up,height=height,color=color});
            // Number lies on the broad upper nose panel. Letters read from the front.
            float t=(.12f-.04f)/(.35f-.04f),noseY=Mathf.Lerp(.53f,.43f,t)+.004f;
            Vector3 nose=P(0,noseY,.12f),noseUp=new Vector3(0,.10f,-.31f*longScale).normalized;
            Roundel(nose,Vector3.left,noseUp,.112f);Text(config.number,nose+Vector3.up*.002f,Vector3.left,noseUp,.13f,ink);
            for(int side=-1;side<=1;side+=2)
            {
                Vector3 right=Vector3.forward*side;
                Vector3 number=P(side*(config.rearWingSpan/2+.002f),config.rearWingHeight-.08f,-1.92f);
                Roundel(number,right,Vector3.up,.12f);Text(config.number,number+Vector3.right*side*.002f,right,Vector3.up,.145f,ink);
                Text(config.team,P(side*(config.rearWingSpan/2+.003f),config.rearWingHeight+.21f,-1.89f),right,Vector3.up,.033f,white);
                Text("ELECTRIC",P(side*(config.rearWingSpan/2+.003f),config.rearWingHeight+.14f,-1.89f),right,Vector3.up,.037f,white);
                Text(config.team,P(side*(config.frontWingSpan/2+.002f),.17f,.55f),right,Vector3.up,.047f,white);
                Text(config.vehicleName,P(side*(width+.003f),.30f,-.91f),right,Vector3.up,.065f,white);
                Text(config.team,P(side*(width+.003f),.24f,-.91f),right,Vector3.up,.025f,white);
            }
            Text("EV",Dash(0,.568f,.014f),Vector3.right,Vector3.up,.025f,new Color(.35f,.8f,.65f));
            MeshObject("White competition number roundels",roundels,Standard("Number vinyl",white,0,.35f));
            font=Resources.Load<Font>("Menu/Inter");lettering=new Material(Resources.Load<Shader>("BobDILBodyLettering")){hideFlags=HideFlags.HideAndDontSave};owned.Add(lettering);
            letters=new Mesh{name="Practice vehicle lettering",hideFlags=HideFlags.HideAndDontSave};owned.Add(letters);
            var go=new GameObject("Vehicle identity and dash lettering"){hideFlags=HideFlags.DontSave};go.transform.SetParent(transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=letters;var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=lettering;renderer.shadowCastingMode=ShadowCastingMode.Off;
            Font.textureRebuilt+=FontChanged;UpdateText();
        }
        void FontChanged(Font changed){if(changed==font&&!updatingFont)UpdateText();}
        void UpdateText()
        {
            if(font==null)return;updatingFont=true;
            try
            {
                foreach(var label in labels)font.RequestCharactersInTexture(label.text,96,FontStyle.Bold);
                lettering.mainTexture=font.material.mainTexture;
                var verts=new List<Vector3>();var uv=new List<Vector2>();var colors=new List<Color>();var triangles=new List<int>();
                foreach(var label in labels)
                {
                    float scale=label.height/96,total=0;foreach(char c in label.text)if(font.GetCharacterInfo(c,out var g,96,FontStyle.Bold))total+=g.advance*scale;
                    float pen=-total/2;
                    foreach(char c in label.text)
                    {
                        if(!font.GetCharacterInfo(c,out var g,96,FontStyle.Bold))continue;
                        Vector3 P(float x,float y)=>label.center+label.right*(pen+x*scale)+label.up*(y*scale-label.height*.36f);
                        int n=verts.Count;verts.AddRange(new[]{P(g.minX,g.minY),P(g.minX,g.maxY),P(g.maxX,g.maxY),P(g.maxX,g.minY)});
                        uv.AddRange(new[]{g.uvBottomLeft,g.uvTopLeft,g.uvTopRight,g.uvBottomRight});triangles.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});for(int i=0;i<4;i++)colors.Add(label.color);pen+=g.advance*scale;
                    }
                }
                letters.Clear();letters.SetVertices(verts);letters.SetUVs(0,uv);letters.SetColors(colors);letters.SetTriangles(triangles,0);letters.RecalculateNormals();letters.RecalculateBounds();
            }
            finally{updatingFont=false;}
        }
        void OnDestroy(){Font.textureRebuilt-=FontChanged;foreach(var o in owned)if(o!=null){if(Application.isPlaying)Destroy(o);else DestroyImmediate(o);}owned.Clear();}
    }
}
