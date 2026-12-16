# BobDIL

BobDIL is the Unity driver-in-the-loop application for BobDyn. It consumes driver-controlled FMI 2.0 Co-Simulation vehicles built with BobLib and BobSim.

Linux x86-64 is the initial target. Vehicle binaries, user garages and driving logs stay local.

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

```sh
python -m pip install numpy scipy PyYAML
BOBSIM_ROOT=../BobSim python -m unittest discover -s tests -p 'test_*_import.py'
python tools/import_track.py --help
python tools/import_michigan_2019.py --help
python tools/import_visuals.py --help
```

The visual importer keeps frame attachment references, tube topology and finishes separate from the FMU calibration. Importing a visual configuration leaves the simulation parameters alone.
