# BobDIL

[BobDIL](https://bobdyn.org/bobdil/) is the Unity driver-in-the-loop application for BobDyn. It consumes driver-controlled FMI 2.0 Co-Simulation vehicles built with BobLib and BobSim.

The initial target is Linux x86-64. Vehicle binaries, garages and logs stay local.

| Task | Source |
| --- | --- |
| Prepare or load a vehicle | [FMU importer](importers/prepare_fmu.py), [vehicle library](Assets/BobDIL/Vehicles/VehicleLibrary.cs) and [managed session](Assets/BobDIL/Vehicles/FmuSession.cs) |
| Change simulation timing | [Native FMI host](native/bobdil_fmi.c), [worker](Assets/BobDIL/Driving/DrivingWorker.cs) and [driving session](Assets/BobDIL/Driving/DrivingSession.cs) |
| Edit input or telemetry | [Keyboard](Assets/BobDIL/Driving/KeyboardDriver.cs), [forces](Assets/BobDIL/Driving/DrivingForces.cs) and [telemetry](Assets/BobDIL/Driving/DrivingTelemetry.cs) |
| Build a course | [Paired cones](importers/import_track.py), [Michigan plans](importers/import_michigan.py) and [Unity track format](Assets/BobDIL/Courses/TrackConfig.cs) |
| Play back a lap | [Replay export](replay/export_replay.py) and [Unity playback](Assets/BobDIL/Driving/LapPlayback.cs) |

## Checks

`make ci` runs the same checks as CI: the native build and its boundary tests, the script checks and the importer, campus and replay tests. `make help` lists each target. The importer tests read a BobSim clone at `BOBSIM_ROOT` (`../BobSim` by default). Course imports use `bobsim/analyses/lap/core/track.py` and `bobsim/tracks` from the [BobSim package layout](https://github.com/BobDyn/BobSim/pull/229). The [CI workflow](.github/workflows/ci.yml) pins a matching revision. `make clean` removes `build/`, the Unity caches and the Python caches.

## Native host

The host loads a trusted Linux FMU in process. Model binaries run with the permissions of the application. The import checks validate the archive layout and FMI contract.

```sh
cmake -S native -B build/native -DCMAKE_BUILD_TYPE=Release
cmake --build build/native
python3 -m unittest discover -s tests -p test_boundary.py -v
```

The tests build fixture libraries for held inputs and interpolated commands. The wrapper supports FMI time stepping, status propagation and clean instance teardown.

## Course and vehicle assets

The 2019 Michigan endurance route has a paired-gate import and a separate SAE drawing import. The latter preserves 414 upright cones, 113 pointers, a timing stripe and an independent guide for measuring progress. The drawing approximates the event layout. The commissioning tests use the public BobSim example and track.

The [June 2022 drawing](https://www.fsaeonline.com/CompResources/2022/1eed5fd6-ae07-4aac-a9e2-58358188140d/2022-Endurance-vPost.pdf) provides 383 upright cones, 58 pointers and a 1,048.84 m progress guide. Six annotated slalom intervals determine the scale. Both courses appear in the driving menu. Each map represents the published drawing, with possible differences from placement on event day.

The importer uses Poppler’s `pdftocairo` and checks the original PDF digest, symbol counts and timing direction. Each output directory receives a marker map, `cones.csv` and `other-marks.csv`. The 2019 command also remains available as `importers/import_michigan_2019.py`.

```sh
python -m pip install numpy scipy PyYAML
BOBSIM_ROOT=../BobSim python -m unittest discover -s tests -p 'test_*_import.py'
python importers/import_track.py --help
python importers/import_michigan.py --year 2019 plan-2019.pdf --output build/2019
python importers/import_michigan.py --year 2022 plan-2022.pdf --output build/2022
python importers/import_visuals.py --help
```

The visual importer keeps frame attachment references, tube topology and finishes separate from the FMU calibration. Importing a visual configuration leaves the simulation parameters alone.

## Driving practice

Unity 6000.6.12f1 opens `Assets/BobDIL/Practice.unity` with the built-in renderer. After the native build, `cmake --install build/native` installs the plugin under Assets. A trusted driver-controlled FMU can be staged before building or imported in the Garage. The placeholder EV is available separately for testing the scene. The public project includes no vehicle binaries.

```sh
python importers/prepare_fmu.py ../BobSim/Build/driving/LiteDirect.fmu --destination Assets/StreamingAssets/LiteDIL
"$UNITY" -batchmode -nographics -quit -projectPath "$PWD" -executeMethod PracticeBuild.Run
build/practice-player/BobDIL.x86_64 -michiganPractice
```

The Garage accepts local FMI 2.0 Co-Simulation archives through **Import FMU**. Each saved vehicle has a content-addressed copy under the user's application data directory. The Linux picker uses Zenity. A launch with `-importFmu /path/to/vehicle.fmu -vehicleName Baseline` selects the imported vehicle. Any import failure leaves the existing selection intact.

Practice runs physics at 120 Hz on its own worker and presents interpolated frames. The LiteDirect adapter ramps accelerator, brake and handwheel commands over each interval. A paused or failed session can be reset from the menu. Steering torque and the tire force display are available when the FMU exposes the relevant channels. Ellipse axes use the MF5.2 pure-slip peak at zero camber and the measured load.

The Design page edits frame attachment references, tube topology and visual finish. The example body and seat are illustrative. Changes to finishes and panels have no effect on the compiled dynamics. The Michigan paddock, perimeter, grandstands and garage positions are approximate. Speedway Campus Loop is also selectable.

## Asset sources

Environment credits and licensing are in [ATTRIBUTION.txt](Assets/BobDIL/Resources/Environment/ATTRIBUTION.txt). The project includes the Inter license alongside the font, Clipper2 with its Boost license and FMI headers with the original BSD notices. OpenStreetMap contributors provide surrounding street geometry under the [Open Database License](https://www.openstreetmap.org/copyright). Vehicle redistribution depends on the specific export and its dependencies.

## Campus data

[Geographic source notes](importers/data/README.md) document the projection, authorship and map limits. The shipped grid runs offline. The optional generators use NumPy, pyproj, rasterio and Shapely 2.1 or later. The first command fetches the public USGS crop, which stays outside Git.

```sh
python importers/fetch_campus_elevation.py
python importers/create_speedway.py
python importers/create_campus_elevation.py
```

## Michigan lap playback

The BobSim Michigan study records a continuous approach and one or more timed laps. Every timed lap must pass clearance and marker checks. The study exports the fastest lap by default, with `--lap 2` selecting the second lap. The exporter checks the clean result and the hashes of the course, trace, telemetry and FMU. It reads MF5.2 start values from the matching archive to estimate tire force peaks. NumPy and SciPy are required.

```sh
python replay/export_replay.py ../BobSim/Build/lap ../BobSim/Build/driving/LiteDirect.fmu
build/practice-player/BobDIL.x86_64 -recordedLap ../BobSim/Build/lap/lap.bin
```

The player loads the matching course from the header and interpolates the recorded poses and forces at display time. Space pauses, the arrow keys seek five seconds, R restarts, C changes cameras and Escape exits. Adding `-batchmode -nographics -verifyLap` checks the course bounds, direction, timing and seven intermediate gates, then exits. The local `replay.html` viewer in the study directory includes a scrubber, map, plots and links to the CSV files.

The recording begins with a little-endian identifier (2019120 for 2019 and 2022120 for 2022), 32-bit frame count and two doubles for the offset to the timing stripe and elapsed seconds. Each 120 Hz sample has 44 single-precision values in the order read by `LapPlayback.cs`. The local `replay.json` records the year, lap number, duration and SHA-256 digests of the recording and timing report. Generated recordings and vehicle files stay local.

## License

BobDyn-owned material in this repository is licensed under the
[GNU General Public License, version 3 only](LICENSE) (`GPL-3.0-only`).
Third-party code, assets and data retain their respective licenses and notices.
