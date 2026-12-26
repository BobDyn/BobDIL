#!/usr/bin/env python3
"""Build an offline local-metre height field from the cached USGS bare-earth DEM.

Requires numpy, rasterio, pyproj, matplotlib. Never substitutes invented hills
for missing source pixels. A 3 x 3 metre average removes sub-grid DEM noise;
the runtime grid is 5 m, intended for street grades, not curb/tire-road detail.
"""
import json, math, hashlib
from pathlib import Path
import numpy as np
import rasterio
from pyproj import CRS, Transformer

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'Assets/BobDIL/Resources/Environment/Campus'
campus=json.loads((OUT/'campus.json').read_text())
local=CRS.from_proj4(f"+proj=aeqd +lat_0={campus['originLatitude']} +lon_0={campus['originLongitude']} +datum=WGS84 +units=m")
angle=math.radians(campus['northRotationDegrees']);c,s=math.cos(angle),math.sin(angle)
x0,z0,step,width,height=-1250,-800,5,491,501
with rasterio.open(ROOT/'importers/data/ut-dem-2017.tif') as dem:
    raster=dem.read(1);convert=Transformer.from_crs(local,dem.crs,always_xy=True)
    def sample(x,z):
        e,n=convert.transform(x*c+z*s,-x*s+z*c)
        col=(e-dem.transform.c)/dem.transform.a-.5
        row=(n-dem.transform.f)/dem.transform.e-.5
        # Only the remote southern terrain edge reaches outside this cached tile.
        col=np.clip(col,0,dem.width-1.001);row=np.clip(row,0,dem.height-1.001)
        i,j=col.astype(int),row.astype(int);u,v=col-i,row-j
        return ((1-u)*(1-v)*raster[j,i]+u*(1-v)*raster[j,i+1]
                +(1-u)*v*raster[j+1,i]+u*v*raster[j+1,i+1])
    def averaged(x,z):
        return sum(sample(np.asarray(x)+dx,np.asarray(z)+dz)
                   for dx in (-1,0,1) for dz in (-1,0,1))/9
    xx,zz=np.meshgrid(x0+np.arange(width)*step,z0+np.arange(height)*step)
    values=averaged(xx,zz)
    datum=float(averaged(0,0))
    assert np.all(np.isfinite(values)) and values.min()>100 and values.max()<250
    values=(values-datum).astype('<f4')
    (OUT/'elevation-grid.bytes').write_bytes(values.tobytes())
    metadata={'schema':'bobdil.elevation.v1','source':'USGS 3DEP TX_Central_B1_2017',
              'verticalDatum':'NAVD88 metres','acquired':'2017-01-28 / 2017-03-22',
              'sourceResolutionMetres':1,'originElevationMetres':datum,
              'minX':x0,'minZ':z0,'step':step,'width':width,'height':height,
              'gridSha256':hashlib.sha256(values.tobytes()).hexdigest()}
    (OUT/'elevation.json').write_text(json.dumps(metadata,indent=2)+'\n')
    points=np.array([[p['x'],p['y']] for p in campus['centerline']])
    heights=averaged(points[:,0],points[:,1])
    distances=np.r_[0,np.cumsum(np.linalg.norm(np.diff(points,axis=0),axis=1))]
    # Actual junctions selected from the mapped route, not guessed lat/lon.
    junctions=[('Speedway / Dean Keeton',(0,667)),('Dean Keeton / Guadalupe',(-438,667)),
               ('Guadalupe / 21st',(-430,0)),('21st / Speedway',(0,0))]
    report={'source':metadata,'junctions':[], 'minimumMetres':float(heights.min()),'maximumMetres':float(heights.max())}
    for name,p in junctions:
        i=np.argmin(np.linalg.norm(points-np.array(p),axis=1))
        report['junctions'].append({'name':name,'distanceMetres':float(distances[i]),'elevationMetres':float(heights[i]),'localXZ':points[i].tolist()})
    check=ROOT/'build/campus-check';check.mkdir(parents=True,exist_ok=True)
    (check/'elevation-report.json').write_text(json.dumps(report,indent=2)+'\n')
    import matplotlib
    matplotlib.use('Agg')
    import matplotlib.pyplot as plt
    fig,ax=plt.subplots(figsize=(12,4.5),layout='constrained')
    ax.plot(distances,heights,color='#bf5700',lw=2)
    ax.fill_between(distances,heights,heights.min()-1,color='#bf5700',alpha=.1)
    for j in report['junctions']:
        ax.axvline(j['distanceMetres'],color='.7',lw=.7)
        ax.annotate(j['name'].replace(' / ',' /\n'),(j['distanceMetres'],j['elevationMetres']),xytext=(0,12),textcoords='offset points',ha='center',fontsize=8)
    ax.set(xlabel='Distance from grid (m), north on Speedway → Dean Keeton → Guadalupe → 21st',ylabel='Elevation (m NAVD88)',title='UT campus loop — measured street elevation',ylim=(heights.min()-1,heights.max()+5))
    ax.grid(alpha=.2)
    fig.text(.01,.005,'USGS 3DEP, TX_Central_B1_2017, 1 m bare-earth DEM · 3 × 3 m sample average · road bumps and curbs are not surveyed',fontsize=8,color='.35')
    fig.savefig(check/'elevation-profile.png',dpi=160);plt.close(fig)
    print(json.dumps(report,indent=2))
