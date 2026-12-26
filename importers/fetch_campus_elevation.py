#!/usr/bin/env python3
"""Fetch a bounded public USGS crop; run create_campus_elevation.py afterward.
Requires rasterio and pyproj. Network access is only used by this explicit tool.
"""
import json
from pathlib import Path
import rasterio
from rasterio.windows import from_bounds, Window
from pyproj import Transformer

ROOT=Path(__file__).resolve().parents[1]
DATA=ROOT/'importers/data'
meta=json.loads((DATA/'ut-dem-source.json').read_text())
convert=Transformer.from_crs(4326,26914,always_xy=True)
x,y=convert.transform(-97.737441248848,30.283473995364)
bounds=[round(x)-1600,round(y)-1200,round(x)+1600,round(y)+2100]
with rasterio.Env(GDAL_DISABLE_READDIR_ON_OPEN='EMPTY_DIR',CPL_VSIL_CURL_ALLOWED_EXTENSIONS='.tif'):
    with rasterio.open(meta['catalog']['URL']) as src:
        window=from_bounds(*bounds,src.transform).round_offsets().round_lengths()
        window=window.intersection(Window(0,0,src.width,src.height))
        data=src.read(1,window=window)
        profile=src.profile
        profile.update(width=data.shape[1],height=data.shape[0],transform=src.window_transform(window),compress='deflate')
        with rasterio.open(DATA/'ut-dem-2017.tif','w',**profile) as dst:
            dst.write(data,1)
        print('Saved',data.shape,'at',src.window_transform(window))
