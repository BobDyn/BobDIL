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
