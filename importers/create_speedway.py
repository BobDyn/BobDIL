"""Generate BobDIL's campus from cached public geographic data.
Dependencies: shapely>=2.1, pyproj. No runtime network dependency.
Geometry sources and attribution: importers/data/README.md.
"""
import json, math
from pathlib import Path
from pyproj import Transformer, CRS
from shapely.geometry import shape, Polygon, LineString, Point, box
from shapely.ops import unary_union
from shapely import constrained_delaunay_triangles, make_valid, orient_polygons, transform as project_shape

ROOT=Path(__file__).resolve().parents[1]
DATA=ROOT/'importers/data'
ORIGIN=(-97.737441248848,30.283473995364)  # UT street junction: 21st / Speedway
project=Transformer.from_crs(4326,CRS.from_proj4(f'+proj=aeqd +lat_0={ORIGIN[1]} +lon_0={ORIGIN[0]} +datum=WGS84 +units=m'),always_xy=True)
e,n=project.transform(-97.736814310509,30.289462555535)
angle=math.atan2(e,n)
def xy(lon,lat):
    e,n=project.transform(lon,lat)
    return (e*math.cos(angle)-n*math.sin(angle),e*math.sin(angle)+n*math.cos(angle))
def geom(g):return project_shape(shape(g),xy,interleaved=False)
def p2(p):return {'x':round(p[0],3),'y':round(p[1],3)}
def polys(g):
    if g.geom_type=='Polygon':return [g]
    return [p for p in getattr(g,'geoms',[]) if p.geom_type=='Polygon']

o=json.loads((DATA/'ut-surroundings.osm.json').read_text())
nodes={e['id']:xy(e['lon'],e['lat']) for e in o['elements'] if e['type']=='node'}
ways=[e for e in o['elements'] if e['type']=='way']
# The selected UT street records form the requested loop. One Guadalupe block
# is absent in UT's published centerline service: use its OSM centerline there.
s=json.loads((DATA/'ut-streets.geojson').read_text())
streets={f['properties']['FID']:f for f in s['features']}
sequence=[(28621,False),(24247,False),(6733,False),(24090,True),(24145,False),(49134,False),(5091,False),
          (17346,True),(28383,True),(19687,True),(50590,True),(43064,True),(40001,True),
          (54073,True),(32282,True),(3517,True),(35238,False)]
raw=[]
missing=[]
for fid,reverse in sequence:
    coords=list(geom(streets[fid]['geometry']).coords)
    if reverse:coords.reverse()
    if raw and math.dist(raw[-1],coords[0])>1:
        # Interpolate along the mapped OSM Guadalupe block nearest the gap.
        candidates=[]
        for w in ways:
            if w.get('tags',{}).get('name')!='Guadalupe Street':continue
            line=LineString([nodes[i] for i in w['nodes']])
            if line.distance(LineString([raw[-1],coords[0]]))<12:candidates.extend(line.coords)
        direction=(coords[0][0]-raw[-1][0],coords[0][1]-raw[-1][1]);length=math.hypot(*direction)
        def station(p):return ((p[0]-raw[-1][0])*direction[0]+(p[1]-raw[-1][1])*direction[1])/length
        points=[p for p in candidates if 1<station(p)<length-1 and Point(p).distance(LineString([raw[-1],coords[0]]))<5]
        points.sort(key=station)
        # Select one point per two-metre station to avoid duplicate OSM fragments.
        bins={round(station(p)/2):p for p in points}
        missing=list(bins.values());raw.extend(missing)
    raw.extend(coords if not raw else coords[1:])
assert math.dist(raw[-1],raw[0])<.01
raw.pop()
reference=LineString(raw+[raw[0]])
assert reference.is_simple, 'Mapped street loop self-intersects'
# Small rounded junctions fit inside the intersecting streets. Preserve all
# other mapped centerline vertices; smooth only turns greater than 25 degrees.
rounded=[]
for i,b in enumerate(raw):
    a,c=raw[i-1],raw[(i+1)%len(raw)]
    u=(a[0]-b[0],a[1]-b[1]);v=(c[0]-b[0],c[1]-b[1]);lu=math.hypot(*u);lv=math.hypot(*v)
    turn=math.acos(max(-1,min(1,-(u[0]*v[0]+u[1]*v[1])/lu/lv)))
    if turn<math.radians(25):rounded.append(b);continue
    trim=min(10,lu*.35,lv*.35)
    a=(b[0]+u[0]*trim/lu,b[1]+u[1]*trim/lu);c=(b[0]+v[0]*trim/lv,b[1]+v[1]*trim/lv)
    for j in range(13):
        t=j/12;rounded.append(((1-t)**2*a[0]+2*(1-t)*t*b[0]+t*t*c[0],(1-t)**2*a[1]+2*(1-t)*t*b[1]+t*t*c[1]))
loop=LineString(rounded+[rounded[0]])
count=math.ceil(loop.length/2)
centers=[loop.interpolate(i*loop.length/count).coords[0] for i in range(count)]
# Start 85 m north of 21st, with the heading north along Speedway.
start=min(range(count),key=lambda i:math.dist(centers[i],(0,85)))
centers=centers[start:]+centers[:start]
a=[];b=[]
for i,(x,z) in enumerate(centers):
    p,q=centers[i-1],centers[(i+1)%count];dx,dz=q[0]-p[0],q[1]-p[1];d=math.hypot(dx,dz)
    def gate(side):return {'x':round(z-side*dx/d*4.57,6),'y':round(-(x+side*dz/d*4.57),6)}
    a.append(gate(-1));b.append(gate(1))
assert loop.is_simple and max(Point(p).distance(reference) for p in centers)<4
track={'schema':'bobdil.track.v1','name':'Speedway Campus Loop','environment':'speedway','coordinate_system':'bobsim_xy_metres','closed':True,
 'source_path':'UT TRecs street centerlines; Speedway > Dean Keeton > Guadalupe > 21st. OSM supplements missing Guadalupe block. Rounded race junctions.',
 'cones1':a[::5],'cones2':b[::5],'boundary1':a,'boundary2':b}
(ROOT/'Assets/BobDIL/Config/Tracks/speedway-campus.json').write_text(json.dumps(track,separators=(',',':'))+'\n')

extent=box(-780,-310,710,1190)
buildings=[];occupied=[]
osm_buildings=[]
for w in ways:
    t=w.get('tags',{})
    if 'building' not in t or len(w['nodes'])<4:continue
    g=make_valid(Polygon([nodes[i] for i in w['nodes']]))
    for poly in polys(g):
        if extent.covers(poly.centroid):osm_buildings.append((poly,t,w['id']))

known={'MAI':14,'PMA':70,'GDC':22,'EER':37,'ETC':35,'JES':12,'D21':85,'KIN':19,'SJH':24,'PCL':27,'STD':36,'BEL':40,'NEZ':35,'SEZ':24}
def output_building(poly,name,abbr,height,source,identifier,style=0):
    poly=orient_polygons(poly.simplify(.12,preserve_topology=True))
    if poly.area<8:return
    rings=[list(poly.exterior.coords)[:-1]]+[list(r.coords)[:-1] for r in poly.interiors]
    roof=[]
    for tri in constrained_delaunay_triangles(poly).geoms:roof.extend(p2(p) for p in list(tri.exterior.coords)[:3])
    mnx,mnz,mxx,mxz=poly.bounds
    buildings.append({'name':name,'abbr':abbr,'source':source,'id':str(identifier),'height':round(height,2),'style':style,
        'center':p2(poly.centroid.coords[0]),'min':p2((mnx,mnz)),'max':p2((mxx,mxz)),
        'rings':[{'points':[p2(p) for p in ring]} for ring in rings],'roof':roof})

for f in json.loads((DATA/'ut-buildings.geojson').read_text())['features']:
    g=make_valid(geom(f['geometry']));props=f['properties'];abbr=props['Building_Abbr']
    for poly in polys(g):
        if not extent.covers(poly.centroid):continue
        occupied.append(poly)
        match=max(osm_buildings,key=lambda p:poly.intersection(p[0]).area,default=None)
        tags=match[1] if match and poly.intersection(match[0]).area>poly.area*.3 else {}
        height=float(tags.get('height','0').split()[0]) if tags.get('height','0').replace('.','').isdigit() else 0
        if not height:
            try:height=float(tags.get('building:levels',4))*3.5
            except ValueError:height=14
        height=known.get(abbr,height)
        if abbr=='JCD':height=45 if poly.centroid.x<95 else 33
        # Height articulation is modeled from exterior references; its union
        # remains exactly the source footprint (no landmark relocation).
        parts=[(poly,height)]
        if abbr=='PMA':
            parts=[(poly.intersection(box(-10000,-10000,60,10000)),70),
                   (poly.intersection(box(60,-10000,10000,10000)),52)]
        if abbr=='EER':
            # Architect's plan/aerial: lower glazed connector between two towers.
            # Heights and split stations are reference estimates, not a survey.
            parts=[(poly.intersection(box(-10000,-10000,10000,536.6)),37),
                   (poly.intersection(box(-10000,536.6,10000,558.0)),25),
                   (poly.intersection(box(-10000,558.0,10000,10000)),37)]
            assert abs(unary_union([p for p,h in parts]).symmetric_difference(poly).area)<.001
        if abbr=='D21':
            tower=poly.intersection(box(-397,-62,-365,-22))
            parts=[(tower,85),(poly.difference(tower),9)]
        for part,h in parts:
            for outline in polys(part):
                output_building(outline,props['Description'],abbr,h,'UT TRecs GIS',props['OBJECTID'],1 if abbr in ['GDC','JCD','JES'] else 0)

campus_union=unary_union(occupied)
# Taco Joint business POI, matched to the containing OSM building footprint.
# Coordinates: https://www.latlong.net/poi/taco-joint-215171 (address verified by restaurant).
taco=Point(xy(-97.734917,30.291558))
taco_id=min(osm_buildings,key=lambda item:item[0].distance(taco))[2]
for poly,t,identifier in osm_buildings:
    if poly.intersection(campus_union).area>poly.area*.12:continue
    try:height=float(t.get('height',float(t.get('building:levels',3))*3.3))
    except ValueError:height=10
    name='Taco Joint' if identifier==taco_id else 'Oakview Condominiums' if identifier==382062151 else t.get('name',t.get('addr:street','Surrounding building'))
    output_building(poly,name,'TACO' if identifier==taco_id else t.get('ref',''),4.4 if identifier==taco_id else height,'OpenStreetMap',identifier,2 if height>38 else 1)

roads=[]
for w in ways:
    t=w.get('tags',{});kind=t.get('highway')
    if not kind or kind in ['steps','construction','proposed'] or t.get('area')=='yes':continue
    g=LineString([nodes[i] for i in w['nodes']])
    if not extent.intersects(g) or g.length<3:continue
    g=g.intersection(extent)
    lines=[g] if g.geom_type=='LineString' else list(getattr(g,'geoms',[]))
    width=3 if kind in ['footway','path','cycleway'] else 9.14 if kind=='pedestrian' else 7 if kind in ['service','residential'] else 14
    for line in lines:
        if line.geom_type!='LineString':continue
        roads.append({'name':t.get('name',''),'width':width,'brick':kind=='pedestrian','path':kind in ['footway','path','cycleway'],
            'points':[p2(p) for p in line.coords]})

# Reference route segments let Unity classify paving and place furniture using
# actual street tangents, rather than assuming an axis-aligned rectangle.
route=[]
for fid,rev in sequence:
    f=streets[fid];pts=list(geom(f['geometry']).coords)
    if rev:pts.reverse()
    route.append({'name':f['properties']['full_stree'],'width':9.14,'brick':f['properties']['full_stree']=='SPEEDWAY','path':False,'points':[p2(p) for p in pts]})
scene={'schema':'bobdil.campus.v1','originLongitude':ORIGIN[0],'originLatitude':ORIGIN[1],'northRotationDegrees':math.degrees(angle),
       'buildings':buildings,'roads':roads,'route':route,'centerline':[p2(p) for p in centers]}
path=ROOT/'Assets/BobDIL/Resources/Environment/Campus/campus.json';path.parent.mkdir(parents=True,exist_ok=True);path.write_text(json.dumps(scene,separators=(',',':'))+'\n')
# Check pavement and full tire/plant corridor against real building footprints.
corridor=loop.buffer(6.2)
conflicts=[b['name'] for b in buildings if Polygon([(p['x'],p['y']) for p in b['rings'][0]['points']]).intersection(corridor).area>1]
print(f'Route: {loop.length:.1f} m, {count} samples; {len(buildings)} mapped building polygons; {len(roads)} mapped street/walk segments')
print('Building / race corridor conflicts:',conflicts)
assert not conflicts
print('Origin:',ORIGIN,'campus north bearing:',math.degrees(angle))
