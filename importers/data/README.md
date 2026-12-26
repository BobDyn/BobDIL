# UT Austin campus geographic sources

Cached on 2026-12-13. Runtime rendering is offline. Building footprints and
street geometry retain their source coordinates; the simulator does not move
landmarks to make a composition. `importers/create_speedway.py` projects WGS84 into
a local azimuthal equidistant metric frame, then rotates it 5.191200882° to align
+Z with Speedway. Origin: longitude -97.737441248848, latitude 30.283473995364,
the mapped Speedway / East 21st Street junction.

- `ut-buildings.geojson`: public UT TRecs LIS building footprints, filtered to
  the main campus GeoDomain. Only building name, abbreviation, public reference
  URLs, object ID and geometry are retained. © UT Austin / TRecs LIS.
  https://services9.arcgis.com/w9x0fkENXvuWZY26/ArcGIS/rest/services/Austin_Active_Bldgs_WGS/FeatureServer/0
- `ut-streets.geojson`: UT's public Street_Centerline layer, with only FID,
  street name and geometry retained.
  https://services9.arcgis.com/w9x0fkENXvuWZY26/ArcGIS/rest/services/Street_Centerline/FeatureServer/0
- `ut-surroundings.osm.json`: streets, walks, building polygons and referenced
  nodes in the campus/surrounding neighborhood. © OpenStreetMap contributors,
  Open Database License (ODbL) 1.0: https://www.openstreetmap.org/copyright
  https://opendatacommons.org/licenses/odbl/1-0/
  Original Overpass query: `(way[building](30.277,-97.746,30.298,-97.727);
  way[highway](30.277,-97.746,30.298,-97.727);
  way[leisure=pitch](30.277,-97.746,30.298,-97.727););out body;>;out skel qt;`

The generated `Resources/Environment/Campus/campus.json` combines these inputs;
retain their attribution and ODbL requirements when distributing the data.
It includes 821 source building footprints (825 rendered height sections) and 2,511 street/walk segments within the local
map extent. UT footprints take priority over overlapping OSM building polygons.
The cached source files and generator accompany the generated data.

The race follows Speedway north, Dean Keeton west, Guadalupe south, and 21st
east. UT's published centerline layer omits one Guadalupe block; mapped OSM
points supply that gap. Race junctions have small rounded corners within 4 m of
the source centerlines. Race width is 9.14 m; it is not a claim about road width.

Building *positions and footprints* are geographic. Many building heights,
facades, rooftop equipment, vegetation and race furniture are presentation
approximations. OSM height/level tags are used where present, with explicit
landmark estimates and a documented 14 m campus / 9.9 m neighborhood fallback.
Jester's west/east towers use 14/10-story silhouettes, based on UT Housing:
https://housing.utexas.edu/housing/residence-halls/residence-hall-locations
PMA and Dobie have separately modeled height sections within their source footprints.
EER's two towers and lower atrium use three sections whose union equals the
original footprint. The split stations and heights are estimated from Ennead's
public plans and aerial photographs: https://ennead.com/work/eerc/.
The facade profiles in `Resources/Environment/Campus/architecture.json` are
authored geometry based on photo references; those photographs are not runtime
textures. Window dimensions, recess depths and mullion spacing are explicitly
estimates. All runtime data remains local and requires no map service account.

Terrain source: `ut-dem-2017.tif`, a bounded crop of public-domain USGS 3DEP
`USGS_one_meter_x62y336_TX_Central_B1_2017.tif`. Acquisition: 2017-01-28 to
2017-03-22; publication 2020-03-30. Horizontal CRS NAD83 / UTM 14N (EPSG:26914),
vertical datum NAVD88 metres. The source catalog, URL, crop bounds, retrieval
date and cached-file SHA-256 are in `ut-dem-source.json`. Source:
https://prd-tnm.s3.amazonaws.com/StagedProducts/Elevation/1m/Projects/TX_Central_B1_2017/TIFF/USGS_one_meter_x62y336_TX_Central_B1_2017.tif

`create_campus_elevation.py` averages 3 × 3 one-metre sample locations and
resamples to a 5 m local grid, subtracting 163.71594 m at Speedway / 21st.
Rows run south to north, columns west to east; `elevation-grid.bytes` contains
little-endian float32 relative metres. `elevation.json` carries dimensions,
origin, spacing, datum and the grid hash. Remote terrain points beyond the
source crop are clamped to its edge; the entire race route is inside coverage.
The measured route ranges approximately 163.77–182.74 m NAVD88. This is a
2017 bare-earth representation, not a current survey or a claim of centimetre
road accuracy. There are no new road-height inputs to the FMU: grades currently
affect presentation only, including camera/vehicle pose.
PMA reference: https://astronomy.utexas.edu/events/analog-digital-student-inquiry-activity
PMA, Jester, DKR and Dobie are modeled at their actual footprint locations.
Ground remains flat across campus for the FMU; surrounding hills are decorative.

Taco Joint's business POI (-97.734917, 30.291558) is matched to its containing
OSM building (382062327); the building includes adjacent retail space.
https://www.latlong.net/poi/taco-joint-215171
Restaurant address reference: https://austintacojoint.com/
Oakview uses the mapped 2901 San Jacinto footprint (OSM way 382062151).
https://oakview.psprop.net/

Regenerate with Python 3 and `shapely>=2.1`, `pyproj` installed:

```
python3 importers/create_speedway.py
```

The generator checks loop closure, self-intersection, junction deviation and
building clearance for the full tire corridor before accepting the output.
