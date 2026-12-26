using System.Collections.Generic;
using UnityEngine;

namespace BobDIL
{
    // Original, reference-based architecture; deliberately not a surveyed campus model.
    public sealed class CampusBuildings
    {
        readonly Transform root; readonly Material[] materials; readonly List<Object> owned;
        readonly LotMesh[] parts;
        public CampusBuildings(Transform parent,string name,Vector3 position,float yaw,Material[] materials,List<Object> owned)
        {
            this.materials=materials;this.owned=owned;parts=new LotMesh[materials.Length];
            var go=new GameObject(name){hideFlags=HideFlags.HideAndDontSave,layer=parent.gameObject.layer};
            root=go.transform;root.SetParent(parent,false);root.localPosition=position;root.localRotation=Quaternion.Euler(0,yaw,0);
            for(int i=0;i<parts.Length;i++)parts[i]=new LotMesh();
        }
        void B(int m,float x,float y,float z,float w,float h,float d)=>parts[m].Box(new Vector3(x,y,z),new Vector3(w,h,d));
        void Tube(int m,Vector3 a,Vector3 b,float r)=>parts[m].Tube(a,b,r,r,8);
        void Block(float x,float z,float w,float d,int floors,int cladding=0,float floorHeight=3.7f)
        {
            float h=floors*floorHeight;
            B(cladding,x,h/2,z,w,h,d);
            B(0,x,.24f,z,w+1,.48f,d+1);B(0,x,h+.2f,z,w+.7f,.4f,d+.7f);
            for(int floor=0;floor<floors;floor++)
            {
                float y=floor*floorHeight+2;
                for(int side=-1;side<=1;side+=2)
                {
                    for(float a=-w/2+2;a<w/2-1;a+=3.1f)
                    {
                        B(5,x+a,y,z+side*(d/2+.025f),2.05f,1.95f,.08f);
                        B(2,x+a,y+.04f,z+side*(d/2+.075f),1.82f,1.7f,.04f);
                        B(0,x+a,y-1,z+side*(d/2+.18f),2.2f,.14f,.40f);
                        B(3,x+a,y,z+side*(d/2+.105f),.065f,1.8f,.05f);
                    }
                    for(float a=-d/2+2;a<d/2-1;a+=3.1f)
                    {
                        B(5,x+side*(w/2+.025f),y,z+a,.08f,1.95f,2.05f);
                        B(2,x+side*(w/2+.075f),y+.04f,z+a,.04f,1.7f,1.82f);
                        B(0,x+side*(w/2+.18f),y-1,z+a,.4f,.14f,2.2f);
                        B(3,x+side*(w/2+.105f),y,z+a,.05f,1.8f,.065f);
                    }
                }
            }
        }
        void Glass(float x,float y,float z,float w,float h,float d)
        {
            B(2,x,y,z,w,h,d);
            for(float a=-w/2;a<=w/2;a+=1.55f)
            {B(3,x+a,y,z-d/2-.04f,.07f,h,.1f);B(3,x+a,y,z+d/2+.04f,.07f,h,.1f);}
            for(float a=-d/2;a<=d/2;a+=1.55f)
            {B(3,x-w/2-.04f,y,z+a,.1f,h,.07f);B(3,x+w/2+.04f,y,z+a,.1f,h,.07f);}
            for(float a=-h/2;a<h/2;a+=3.7f)
            {B(3,x,y+a,z-d/2-.07f,w,.13f,.12f);B(3,x,y+a,z+d/2+.07f,w,.13f,.12f);
             B(3,x-w/2-.07f,y+a,z,.12f,.13f,d);B(3,x+w/2+.07f,y+a,z,.12f,.13f,d);}
        }
        void Roof(float x,float z,float w,float d,float y,int material=4)
        {
            var a=new Vector3(x-w/2,y,z-d/2);var b=new Vector3(x-w/2,y,z+d/2);
            var c=new Vector3(x+w/2,y,z+d/2);var e=new Vector3(x+w/2,y,z-d/2);
            Vector3 r1=new Vector3(x,y+3,z-d/2),r2=new Vector3(x,y+3,z+d/2);
            parts[material].Quad(a,b,r2,r1,Color.white);parts[material].Quad(r1,r2,c,e,Color.white);
            parts[0].Quad(a,r1,e,e,Color.white);parts[0].Quad(c,r2,b,b,Color.white);
        }
        void Entry(string label,float z,float width=9)
        {
            Glass(0,2,z,width,4,.3f);B(0,0,4.6f,z-.4f,width+2,.35f,2);
            for(int i=0;i<3;i++)B(0,0,.075f+i*.12f,z-1.2f+i*.3f,width+3,.15f,1.8f-i*.3f);
            var go=new GameObject(label){hideFlags=HideFlags.HideAndDontSave,layer=root.gameObject.layer};go.transform.SetParent(root,false);
            go.transform.localPosition=new Vector3(0,5.12f,z-.16f);go.transform.localRotation=Quaternion.Euler(0,180,0);
            var text=go.AddComponent<TextMesh>();text.text=label;text.font=Resources.Load<Font>("Menu/Inter");text.fontSize=64;text.characterSize=.065f;
            text.anchor=TextAnchor.MiddleCenter;text.color=new Color(.22f,.18f,.13f);
            go.AddComponent<CampusSign>().Build(text);
        }
        public void Gdc()
        {
            Block(-14,0,15,42,5,1);Block(14,0,15,42,5,1);
            Glass(0,9.1f,-1,13,18.2f,40);
            // Terracotta lattice sun screens spanning the recessed atrium.
            for(float x=-6.5f;x<7;x+=.65f)B(1,x,11,-21.7f,.09f,14,.32f);
            for(float y=4;y<19;y+=.47f)B(1,0,y,-21.9f,13,.08f,.30f);
            for(int floor=1;floor<5;floor++)B(0,0,floor*3.7f,-21.5f,13,.18f,1);
            B(0,0,19.3f,0,44,.35f,45);Entry("GATES DELL COMPLEX",-22.2f,11);
        }
        public void Eer()
        {
            Block(-14,4,19,42,9);Block(14,4,19,42,9);
            // Two tall wings, glazed corner bays and the lower connecting atrium.
            Glass(-14,17,-18,15,33,1.1f);Glass(14,17,-18,15,33,1.1f);
            Glass(0,6.3f,-2,9,12.6f,36);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*4.5f;
                for(float z=-18;z<16;z+=8)
                {Tube(3,new Vector3(x,1,z),new Vector3(x,12,z+8),.12f);Tube(3,new Vector3(x,12,z),new Vector3(x,1,z+8),.12f);}
            }
            B(0,0,13,-2,10,.4f,37);Entry("ENGINEERING EDUCATION & RESEARCH",-20,9);
        }
        public void Etc()
        {
            Block(0,0,31,49,9,0,3.35f);
            // Heavy pale masonry bands, recessed horizontal window groups.
            for(int floor=1;floor<=9;floor++)B(0,0,floor*3.35f-.3f,0,31.6f,.7f,49.6f);
            for(int side=-1;side<=1;side+=2)
                for(float z=-23;z<25;z+=9.3f)B(0,side*15.8f,15,z,.6f,30,1.05f);
            B(0,0,31.4f,6,21,2.4f,30);Entry("ENGINEERING TEACHING CENTER",-24.7f,12);
        }
        public void Hall(string label,int floors=3)
        {
            Block(0,0,29,39,floors);Roof(0,0,31,41,floors*3.7f+.4f);Entry(label,-19.7f);
        }
        public void Tower(bool shaftOnly=false)
        {
            if(!shaftOnly)
            {
            Block(-24,0,27,35,3);Block(24,0,27,35,3);
            Block(0,2,21,35,4);Roof(-24,0,29,37,11.6f);Roof(24,0,29,37,11.6f);
            }
            B(0,0,45,3,16,62,16);
            for(int side=0;side<4;side++)
            {
                Quaternion q=Quaternion.Euler(0,90*side,0);
                void Bar(int m,Vector3 a,Vector3 b,float r)=>Tube(m,q*a+Vector3.forward*3,q*b+Vector3.forward*3,r);
                for(int x=-5;x<=5;x+=5)for(int y=20;y<72;y+=4)
                {
                    Vector3 a=q*new Vector3(x,y,-8.08f)+Vector3.forward*3;
                    parts[5].Box(a,side%2==0?new Vector3(1.5f,2,.1f):new Vector3(.1f,2,1.5f));
                }
                for(int x=-7;x<=7;x+=7)Bar(0,new Vector3(x,17,-8.2f),new Vector3(x,74,-8.2f),.25f);
                // Four actual clock faces, rings, indices and hands, readable from every approach.
                Vector3 center=new Vector3(0,78,-8.25f);
                for(int i=0;i<64;i++)
                {
                    float a=i*Mathf.PI/32,b=(i+1)*Mathf.PI/32;
                    Vector3 p=new Vector3(Mathf.Sin(a),Mathf.Cos(a),0),v=new Vector3(Mathf.Sin(b),Mathf.Cos(b),0);
                    Vector3 P(Vector3 t)=>q*t+Vector3.forward*3;
                    parts[8].Quad(P(center),P(center+p*2.75f),P(center+v*2.75f),P(center),Color.white);
                    parts[7].Quad(P(center+p*2.75f),P(center+p*2.95f),P(center+v*2.95f),P(center+v*2.75f),Color.white);
                }
                for(int i=0;i<12;i++)
                {
                    float a=i*Mathf.PI/6;Vector3 v=new Vector3(Mathf.Sin(a),Mathf.Cos(a),0);
                    Bar(5,center+v*2.25f+Vector3.back*.04f,center+v*2.58f+Vector3.back*.04f,.045f);
                }
                Bar(5,center+Vector3.back*.08f,center+new Vector3(0,2.1f,-.08f),.065f);
                Bar(5,center+Vector3.back*.09f,center+new Vector3(1.4f,-.8f,-.09f),.09f);
            }
            B(0,0,78,3,16,8,16);B(0,0,82.3f,3,17.3f,.6f,17.3f);
            B(5,0,86,3,12,7,12);
            for(int x=-6;x<=6;x+=3)for(int z=-6;z<=6;z+=3)
                if(Mathf.Abs(x)==6||Mathf.Abs(z)==6)B(0,x,86,z+3,.8f,7,.8f);
            B(0,0,90,3,15,1,15);B(7,0,91,3,11,1,11);B(0,0,92,3,8,1,8);
            Entry("THE UNIVERSITY OF TEXAS AT AUSTIN",-16,15);
        }
        void Sign(string label,Vector3 p,float size)
        {
            var go=new GameObject(label){hideFlags=HideFlags.HideAndDontSave,layer=root.gameObject.layer};go.transform.SetParent(root,false);
            go.transform.localPosition=p;go.transform.localRotation=Quaternion.identity;
            var text=go.AddComponent<TextMesh>();text.text=label;text.font=Resources.Load<Font>("Menu/Inter");text.fontSize=64;text.characterSize=size;
            text.anchor=TextAnchor.MiddleCenter;text.color=new Color(.17f,.29f,.19f);go.AddComponent<CampusSign>().Build(text);
        }
        public void TacoJoint()
        {
            // Low San Jacinto storefront: golden masonry, timber bays, broad canopy
            // and the round cream sign above the glazed entrance.
            B(0,0,2.2f,0,18,4.4f,12);B(5,0,4.5f,0,18.5f,.25f,12.5f);
            Glass(0,1.65f,-6.12f,12,3.1f,.18f);
            for(int side=-1;side<=1;side+=2)
                for(float y=.1f;y<3.8f;y+=.18f)B(1,side*7.1f,y,-6.25f,1.8f,.15f,.18f);
            B(8,0,3.8f,-7.2f,19,.22f,3.1f);
            for(int side=-1;side<=1;side+=2)B(3,side*8.6f,1.9f,-8.3f,.09f,3.8f,.09f);
            Vector3 center=new Vector3(0,5.2f,-6.4f);
            for(int i=0;i<48;i++)
            {
                float a=i*Mathf.PI/24,b=(i+1)*Mathf.PI/24;
                Vector3 u=new Vector3(Mathf.Sin(a),Mathf.Cos(a),0),v=new Vector3(Mathf.Sin(b),Mathf.Cos(b),0);
                parts[8].Quad(center,center+u*1.35f,center+v*1.35f,center,Color.white);
                parts[4].Quad(center+u*1.35f,center+u*1.48f,center+v*1.48f,center+v*1.35f,Color.white);
            }
            Sign("TACO\nJOINT",center+Vector3.back*.035f,.12f);
            for(int side=-1;side<=1;side+=2)
            {
                B(1,side*5,.75f,-8.7f,1.3f,.08f,.75f);
                Tube(3,new Vector3(side*5,0,-8.7f),new Vector3(side*5,.7f,-8.7f),.055f);
                for(int j=-1;j<=1;j+=2){B(7,side*5+j*.85f,.46f,-8.7f,.4f,.08f,.4f);for(int k=-1;k<=1;k+=2)B(3,side*5+j*.85f+k*.14f,.22f,-8.7f,.035f,.44f,.3f);}
            }
        }
        public void Oakview()
        {
            // Parking below two residential levels; grey lap siding, pale trim,
            // open balconies and the characteristic clipped entry corners.
            B(5,0,1.4f,5,22,2.8f,26);B(9,0,6.2f,1,24,6.8f,30);
            B(5,0,1.3f,-12,8,2.6f,3);
            for(int side=-1;side<=1;side+=2)B(9,side*8,1.4f,-13,8,2.8f,2);
            for(float y=3;y<9.6f;y+=.18f)B(8,0,y,-14.04f,24,.035f,.06f);
            for(int floor=0;floor<2;floor++)
            {
                float y=4.2f+floor*3.1f;
                for(int side=-1;side<=1;side+=2)
                {
                    B(5,side*8,y+.4f,-14.1f,5.1f,2.6f,.12f);
                    B(8,side*8,y-.9f,-15.3f,5.6f,.18f,2.8f);
                    for(int j=-1;j<=1;j+=2)B(8,side*8+j*2.7f,y+.4f,-15.8f,.18f,2.7f,.18f);
                    B(3,side*8,y+.15f,-16.1f,5.5f,.055f,.055f);
                    for(float x=-2.6f;x<2.7f;x+=.28f)B(3,side*8+x,y-.3f,-16.1f,.025f,.9f,.025f);
                }
                B(8,0,y+.3f,-14.1f,2.2f,2.55f,.16f);B(2,0,y+.3f,-14.2f,1.9f,2.3f,.1f);
            }
            Roof(0,1,25,31,9.7f,10);
            B(8,0,3.25f,-14.3f,15,.6f,.12f);Sign("OAKVIEW CONDOMINIUMS",new Vector3(0,3.28f,-14.38f),.105f);
            B(8,-4.1f,1.35f,-14.25f,.14f,2.7f,.15f);B(8,4.1f,1.35f,-14.25f,.14f,2.7f,.15f);
            B(8,0,2.73f,-14.25f,8.2f,.14f,.15f);
            Tube(8,new Vector3(-4.1f,2.1f,-14.25f),new Vector3(-3.5f,2.73f,-14.25f),.08f);
            Tube(8,new Vector3(4.1f,2.1f,-14.25f),new Vector3(3.5f,2.73f,-14.25f),.08f);
            Sign("2901",new Vector3(-6,2.1f,-14.3f),.07f);
        }
        public void MappedDetails(CampusLayout.Building b)
        {
            float w=b.max.x-b.min.x,d=b.max.y-b.min.y,h=b.height;
            // Rooftop service cores and cornices sit inside the mapped building.
            if(b.abbr!="EER"||h>30)B(0,0,h+1.2f,0,Mathf.Min(15,w*.35f),2.4f,Mathf.Min(12,d*.3f));
            if(b.abbr=="PMA"&&h>60)
            {
                for(int i=0;i<4;i++)B(3,-8+i*5,h+3,2,2,1.2f,4);
                Tube(3,new Vector3(6,h+2,0),new Vector3(6,h+7,0),.09f);
                // Observatory dome, visible over the west tower roof.
                for(int row=0;row<10;row++)
                {
                    float a=row*Mathf.PI/20,c=(row+1)*Mathf.PI/20;
                    parts[8].Tube(new Vector3(-7,h+2+2*Mathf.Sin(a),0),new Vector3(-7,h+2+2*Mathf.Sin(c),0),2*Mathf.Cos(a),2*Mathf.Cos(c),24);
                }
            }
            if(b.abbr=="GDC")
            {
                // West-facing terracotta screen at the Speedway approach.
                // The GIS entrance is recessed at x=37.34, z=305.7..321.2.
                // Keep the screen in that recess rather than across the west wings.
                float x=37.34f-b.center.x-.45f,z0=313.45f-b.center.y;
                B(2,x+.28f,10.5f,z0,.12f,20,15.3f);
                for(float z=-7.5f;z<=7.5f;z+=.7f)B(1,x,12,z+z0,.3f,16,.09f);
                for(float y=4;y<21;y+=.45f)B(1,x-.1f,y,z0,.3f,.065f,15.3f);
                for(float y=4.3f;y<22;y+=4.3f)B(0,x+.15f,y,z0,.65f,.22f,15.5f);
                for(float z=-7.5f;z<=7.5f;z+=2.5f)B(3,x-.15f,2,z+z0,.1f,4,.075f);
            }
            if(b.abbr=="EER"&&h<30)
            {
                float x=b.min.x-b.center.x-.3f,z0=b.min.y-b.center.y,z1=b.max.y-b.center.y;
                for(float y=5;y<h-4;y+=5)
                {
                    B(3,x,y,(z0+z1)/2,.25f,.25f,z1-z0);
                    for(float z=z0;z<z1-.1f;z+=(z1-z0)/3)
                    {float end=Mathf.Min(z1,z+(z1-z0)/3);Tube(3,new Vector3(x,y,z),new Vector3(x,y+5,end),.09f);Tube(3,new Vector3(x,y+5,z),new Vector3(x,y,end),.09f);}
                }
                for(float x1=b.min.x-b.center.x;x1<b.max.x-b.center.x;x1+=3)
                    B(3,x1,h+.12f,0,.08f,.24f,d);
            }
        }
        public void StreetSign(string label)
        {
            Tube(3,Vector3.zero,Vector3.up*3.6f,.065f);
            B(3,0,3.4f,0,5,.52f,.12f);
            Sign(label,new Vector3(0,3.4f,-.075f),.065f);
        }
        public void MappedStorefront(bool taco)
        {
            // Local -Z faces the street. Only facade details; the GIS footprint
            // provides the building itself and includes adjacent retail units.
            if(taco)
            {
                Glass(0,1.8f,-.12f,12,3.3f,.2f);B(8,0,3.55f,-1.3f,15,.3f,3);
                for(int i=-6;i<=6;i+=3)B(1,i,1.7f,-.24f,.28f,3.4f,.3f);
                B(8,0,4.3f,-.3f,8,1,.2f);Sign("TACO JOINT",new Vector3(0,4.3f,-.45f),.19f);
            }
            else
            {
                B(8,0,3.1f,-.25f,19,.8f,.2f);Sign("OAKVIEW CONDOMINIUMS",new Vector3(0,3.1f,-.38f),.14f);
                for(int floor=0;floor<3;floor++)for(int side=-1;side<=1;side+=2)
                {
                    float y=4+floor*3.3f;B(8,side*8,y,-1,6,.18f,2.3f);
                    Tube(8,new Vector3(side*8-3,y+1,-2),new Vector3(side*8+3,y+1,-2),.06f);
                    for(float x=-3;x<=3;x+=.4f)B(8,side*8+x,y+.5f,-2,.035f,1,.035f);
                }
            }
        }
        public void StadiumDetails()
        {
            // 120-yard field, end zones, goal posts; visual geometry only.
            B(11,0,.05f,0,48.8f,.1f,109.7f);
            for(int side=-1;side<=1;side+=2)B(4,0,.12f,side*50.3f,48.8f,.02f,9.14f);
            for(int i=-5;i<=5;i++)B(8,0,.13f,i*9.14f,48.8f,.02f,.11f);
            for(int side=-1;side<=1;side+=2)
            {
                for(int i=-24;i<=24;i++)B(8,side*6,.14f,i*1.83f,.9f,.02f,.1f);
                Tube(7,new Vector3(0,0,side*57),new Vector3(0,3,side*57),.12f);
                Tube(7,new Vector3(-2.8f,3,side*57),new Vector3(2.8f,3,side*57),.1f);
                for(int a=-1;a<=1;a+=2)Tube(7,new Vector3(a*2.8f,3,side*57),new Vector3(a*2.8f,8,side*57),.09f);
                for(int row=0;row<42;row++)
                {
                    float x=side*(39+row*.95f),y=Mathf.Clamp(Mathf.Abs(x)*.62f-14,8,48)+.45f;
                    // Aisles break the continuous burnt-orange seating banks.
                    for(int section=0;section<9;section++)B(row%7==0?8:4,x,y,-61+section*15,1,.25f,13.2f);
                }
            }
            // West press box, long glazed suite band and recognizable high roof.
            B(0,-83,42,0,16,13,128);Glass(-83,43,0,16.2f,5.5f,126);
            B(0,-83,49,0,21,1.1f,138);
            for(float z=-60;z<=60;z+=12)B(0,-93,25,z,1.8f,42,2.2f);
            // South video board faces the stadium; backs remain visible from Speedway.
            B(3,0,34,-93,56,25,3);B(5,0,35,-91.4f,53,20,.3f);
            for(int side=-1;side<=1;side+=2)B(0,side*21,18,-93,3,36,4);
            Sign("TEXAS LONGHORNS",new Vector3(0,48,-94.6f),.45f);
            for(int side=-1;side<=1;side+=2)
            {
                for(int end=-1;end<=1;end+=2)
                {
                    Vector3 a=new Vector3(side*88,46,end*58);
                    Tube(3,a,a+Vector3.up*7,.18f);
                    B(8,a.x,53,a.z,10,1.5f,1.2f);
                }
            }
        }
        public void Skyline(float height,int style)
        {
            float w=22+style*4,d=27+style*3;
            B(0,0,3,0,w+8,6,d+8);B(style%2==0?2:5,0,height/2+3,0,w,height-6,d);
            for(float y=7;y<height;y+=3.2f)
            {
                B(style==1?1:0,0,y,0,w+.3f,.28f,d+.3f);
                if(style==2)for(int side=-1;side<=1;side+=2)B(0,side*w/2,y,0,2,.22f,d+3);
            }
            for(float x=-w/2;x<=w/2;x+=3.1f)
            {B(3,x,height/2, -d/2-.03f,.12f,height,.1f);B(3,x,height/2,d/2+.03f,.12f,height,.1f);}
            for(float z=-d/2;z<=d/2;z+=3.1f)
            {B(3,-w/2-.03f,height/2,z,.1f,height,.12f);B(3,w/2+.03f,height/2,z,.1f,height,.12f);}
            B(0,0,height+.3f,0,w+1,.6f,d+1);
            B(style==0?2:0,0,height+2.5f,3,w*.6f,4,d*.5f);
            B(3,-w*.25f,height+5,-d*.15f,4,2,5);
            if(style==3){B(0,w*.4f,height*.65f,0,4,height*.7f,d+2);B(0,0,height+6,0,w+3,1,d+3);}
        }
        public void Finish()
        {
            for(int i=0;i<parts.Length;i++)
            {
                Mesh mesh=parts[i].Build(root.name+" / "+i);owned.Add(mesh);if(mesh.vertexCount==0)continue;
                var go=new GameObject(materials[i].name){hideFlags=HideFlags.HideAndDontSave,layer=root.gameObject.layer};go.transform.SetParent(root,false);
                go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshRenderer>().sharedMaterial=materials[i];
            }
        }
    }
}
