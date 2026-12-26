using System;
using UnityEngine;

namespace BobDIL
{
    public sealed partial class CampusLandscape
    {
        CampusLayout mapped;Vector2 mapOffset;
        CampusElevation elevation;float elevationOffset;
        public int MappedBuildings{get;private set;}
        public int MappedRoads{get;private set;}
        public int DetailedBuildings{get;private set;}
        public int RecessedWindows{get;private set;}
        public CampusLayout Map=>mapped;
        public CampusElevation Elevation=>elevation;
        public float SurfaceHeight(float x,float z)=>ground+.035f+(elevation==null?0:elevation.Height(x-mapOffset.x,z-mapOffset.y)-elevationOffset);
        public Vector3 OnSurface(Vector3 p){p.y+=SurfaceHeight(p.x,p.z);return p;}
        Vector3 GroundPoint(Vector2 p,float offset=0)=>CampusLayout.World(p,SurfaceHeight(p.x,p.y)+offset);
        public Vector3 SurfaceNormal(float x,float z)
        {const float d=3;return new Vector3(SurfaceHeight(x-d,z)-SurfaceHeight(x+d,z),2*d,SurfaceHeight(x,z-d)-SurfaceHeight(x,z+d)).normalized;}
        void BuildMappedCampus(bool preview)
        {
            mapped=CampusLayout.Load();mapOffset=new Vector2(0,preview?-317:0);
            elevation=CampusElevation.Load();elevationOffset=preview?elevation.Height(0,317):0;
            var architecture=CampusArchitecture.Load();
            protectedGround.Encapsulate(new Vector3(-800,ground,-330+mapOffset.y));
            protectedGround.Encapsulate(new Vector3(730,ground,1210+mapOffset.y));
            var facades=new[]{Surface("Mapped limestone facade",new Color(.68f,.62f,.49f),6),
                Surface("Mapped brick facade",new Color(.47f,.30f,.19f),6),
                Surface("Mapped city glazing",new Color(.33f,.38f,.39f),6),
                Surface("PMA concrete bands",new Color(.65f,.56f,.48f),7)};
            var seating=Surface("DKR grandstand seats",new Color(.64f,.26f,.12f),8);
            foreach(var b in mapped.buildings)
            {
                var walls=new LotMesh();var roof=new LotMesh();
                bool stadium=b.abbr=="STD"||b.abbr=="NEZ"||b.abbr=="SEZ";
                float baseHeight=SurfaceHeight(stadium?470:b.center.x, (stadium?63:b.center.y)+mapOffset.y);
                if(b.abbr=="EER")baseHeight=SurfaceHeight(151.824f,548.705f+mapOffset.y);
                Vector3 P(Vector2 p,float h)=>CampusLayout.World(p+mapOffset,baseHeight+h);
                Vector3 Foot(Vector2 p)=>CampusLayout.World(p+mapOffset,Mathf.Min(baseHeight,SurfaceHeight(p.x,p.y+mapOffset.y))-.5f);
                float H(Vector2 p)
                {
                    if(b.abbr=="STD")return Mathf.Clamp(Mathf.Abs(p.x-470)*.62f-14,8,48);
                    if(b.abbr=="NEZ")return Mathf.Clamp((p.y-120)*.47f+8,8,45);
                    if(b.abbr=="SEZ")return Mathf.Clamp((-p.y-2)*.45f+7,7,30);
                    return b.height;
                }
                foreach(var ring in b.rings)
                {
                    var ps=ring.points;
                    for(int i=0;i<ps.Length;i++)
                    {
                        var a=ps[i];var c=ps[(i+1)%ps.Length];
                        walls.Quad(Foot(a),P(a,H(a)),P(c,H(c)),Foot(c),Color.white);
                    }
                }
                for(int i=0;i<b.roof.Length;i+=3)
                {
                    Vector2 a=b.roof[i],c=b.roof[i+1],d=b.roof[i+2];
                    // Source triangles are counterclockwise in the horizontal map.
                    if((c.x-a.x)*(d.y-a.y)-(c.y-a.y)*(d.x-a.x)<0){var t=c;c=d;d=t;}
                    roof.Quad(P(a,H(a)),P(d,H(d)),P(c,H(c)),P(c,H(c)),Color.white);
                }
                var mat=facades[b.abbr=="PMA"?3:Mathf.Clamp(b.style,0,2)];
                var fallback=MeshObject(b.name+" ["+b.source+" "+b.id+"]",walls,mat);
                var profile=architecture.Find(b.abbr);
                if(profile!=null)
                {
                    RecessedWindows+=CampusArchitecture.Build(root,b,profile,mapOffset,baseHeight,p=>SurfaceHeight(p.x,p.y+mapOffset.y),owned,fallback);
                    DetailedBuildings++;
                }
                MeshObject(b.name+" roof",roof,b.abbr=="STD"||b.abbr=="NEZ"||b.abbr=="SEZ"?seating:b.abbr=="EER"&&b.height<30?materials[2]:materials[10]);MappedBuildings++;
                if(b.source=="OpenStreetMap"&&b.center.x<-430&&b.height>30)SkylineBuildings++;
                if(b.abbr=="MAI")
                {
                    var p=P(b.center,0);TowerPosition=p;
                    var tower=new CampusBuildings(root,"UT Tower clock and crown",p,0,materials,owned);tower.Tower(true);tower.Finish();LandmarkCount++;
                }
                if(b.abbr=="PMA"||b.abbr=="GDC"||b.abbr=="EER"||b.abbr=="ETC"||b.abbr=="JCD"||b.abbr=="D21")
                {
                    LandmarkCount++;
                    var detail=new CampusBuildings(root,b.name+" architectural details",P(b.center,0),0,materials,owned);
                    detail.MappedDetails(b);detail.Finish();
                }
                if(b.abbr=="STD")LandmarkCount++;
            }
            BuildMappedStreets();BuildStadium();
            BuildMappedNeighborhood();
        }
        void BuildMappedStreets()
        {
            var asphalt=Surface("Campus street asphalt",new Color(.19f,.20f,.21f),0);
            var concrete=Surface("Campus sidewalk limestone",new Color(.54f,.52f,.46f),0);
            var paving=new[]{new LotMesh(),new LotMesh(),new LotMesh()};
            foreach(var road in mapped.roads)
            {
                var mesh=paving[road.path?2:road.brick?1:0];
                for(int i=1;i<road.points.Length;i++)
                {
                    Vector2 a=road.points[i-1]+mapOffset,b=road.points[i]+mapOffset,d=(b-a).normalized,n=new Vector2(-d.y,d.x)*road.width/2;
                    // Short strips follow the sampled grade even on long source ways.
                    mesh.DrapedQuad(CampusLayout.World(a-n),CampusLayout.World(a+n),CampusLayout.World(b+n),CampusLayout.World(b-n),p=>OnSurface(p)-Vector3.up*.025f);
                }
                MappedRoads++;
            }
            MeshObject("Mapped asphalt street network",paving[0],asphalt);
            MeshObject("Mapped brick pedestrian malls",paving[1],materials[6]);
            MeshObject("Mapped paths and sidewalks",paving[2],concrete);
            var bronze=new LotMesh();var globes=new LotMesh();var seats=new LotMesh();
            foreach(var road in mapped.route)
            for(int i=1;i<road.points.Length;i++)
            {
                var a=road.points[i-1];var b=road.points[i];var d=(b-a).normalized;var n=new Vector2(-d.y,d.x);
                for(float t=7;t<Vector2.Distance(a,b);t+=24)
                for(int side=-1;side<=1;side+=2)
                {
                    var p=a+d*t+n*side*9.5f;
                    if(mapped.InsideBuilding(p,1))continue;
                    var v=GroundPoint(p+mapOffset);
                    bronze.Tube(v,v+Vector3.up*5,.075f,.045f,8);
                    bronze.Tube(v,v+Vector3.up*.45f,.18f,.1f,8);
                    globes.Tube(v+Vector3.up*4.85f,v+Vector3.up*5.3f,.2f,.13f,10);
                    if(road.brick)seats.Box(v+CampusLayout.World(d*3)+Vector3.up*.25f,new Vector3(.55f,.5f,2.4f));
                }
            }
            MeshObject("Street lamps on mapped route",bronze,materials[3]);MeshObject("Opal street lanterns",globes,materials[8]);MeshObject("Speedway limestone seats",seats,materials[0]);
            // Legible street blades at the real four intersections.
            var positions=new[]{new Vector2(0,0),new Vector2(0,667),new Vector2(-438,667),new Vector2(-430,0)};
            var names=new[]{"21ST ST  /  SPEEDWAY","SPEEDWAY  /  DEAN KEETON","DEAN KEETON  /  GUADALUPE","GUADALUPE  /  21ST ST"};
            for(int i=0;i<positions.Length;i++)
            {
                var p=GroundPoint(positions[i]+mapOffset+new Vector2(9,11));
                var sign=new CampusBuildings(root,names[i],p,i==1?0:i==2?-90:i==3?180:90,materials,owned);sign.StreetSign(names[i]);sign.Finish();
            }
        }
        void BuildStadium()
        {
            // Seat tiers sit between the mapped east/west grandstand outlines.
            var p=GroundPoint(new Vector2(470,63)+mapOffset);
            var stadium=new CampusBuildings(root,"DKR field seating press box and scoreboard",p,0,materials,owned);
            stadium.StadiumDetails();stadium.Finish();
        }
        void BuildMappedNeighborhood()
        {
            foreach(var b in mapped.buildings)
            {
                if(b.id!="382062151"&&b.abbr!="TACO")continue;
                bool taco=b.abbr=="TACO";
                var position=CampusLayout.World(new Vector2(b.min.x,b.center.y)+mapOffset,SurfaceHeight(b.center.x,b.center.y+mapOffset.y));
                var building=new CampusBuildings(root,taco?"Taco Joint":"Oakview Condominiums",position,90,materials,owned);
                // Model silhouettes remain approximations; mapped anchors are retained.
                building.MappedStorefront(taco);building.Finish();NeighborhoodCount++;
            }
        }
    }
}
