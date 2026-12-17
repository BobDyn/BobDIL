#!/usr/bin/env python3
"""Exercise the exact native plugin used by Unity against the staged FMU."""
import argparse
import ctypes as C
import json
import math
from pathlib import Path
import time
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]


def run(directory, steps, dt):
    directory = directory.resolve()
    model = ET.parse(directory / 'modelDescription.xml').getroot()
    variables = {v.get('name'): v for v in model.findall('./ModelVariables/ScalarVariable')}
    plugin = C.CDLL(str(ROOT / 'Assets/Plugins/Linux/x86_64/libbobdil_fmi.so'))
    signatures = {
        'bd_open': (C.c_void_p, [C.c_char_p, C.c_char_p, C.c_char_p, C.c_char_p, C.c_int]),
        'bd_close': (None, [C.c_void_p]), 'bd_error': (C.c_char_p, [C.c_void_p]),
        'bd_time': (C.c_double, [C.c_void_p]),
        'bd_initialize': (C.c_int, [C.c_void_p, C.c_double, C.c_double]),
        'bd_step': (C.c_int, [C.c_void_p, C.c_double]),
        'bd_set_real': (C.c_int, [C.c_void_p, C.POINTER(C.c_uint), C.POINTER(C.c_double), C.c_int]),
        'bd_get_real': (C.c_int, [C.c_void_p, C.POINTER(C.c_uint), C.POINTER(C.c_double), C.c_int]),
    }
    for name, (result, args) in signatures.items():
        fn = getattr(plugin, name)
        fn.restype, fn.argtypes = result, args
    error = C.create_string_buffer(2048)
    binary = directory / 'binaries/linux64' / (model.find('CoSimulation').get('modelIdentifier') + '.so')
    h = plugin.bd_open(str(binary).encode(), model.get('guid').encode(),
                       ((directory / 'resources').as_uri() + '/').encode(), error, len(error))
    if not h:
        raise RuntimeError(error.value.decode())

    def check(result):
        if result:
            raise RuntimeError(plugin.bd_error(h).decode())

    def refs(names):
        return (C.c_uint * len(names))(*(int(variables[n].get('valueReference')) for n in names))

    try:
        inputs = refs(['steeringAngleCommand', 'acceleratorPedalCommand', 'brakePedalCommand'])
        command = (C.c_double * 3)(0, 0, 0)
        names = ['vehicleSpeed', 'velX', 'velY', 'yawVel', 'roll', 'handwheelTorque']
        names += [f'chassis.chassisFrame.r_0[{i}]' for i in range(1, 4)]
        names += [f'chassis.chassisFrame.R.T[{i},{j}]' for i in (1, 3) for j in range(1, 4)]
        outputs, values = refs(names), (C.c_double * len(names))()
        check(plugin.bd_set_real(h, inputs, command, 3))
        started = time.perf_counter()
        check(plugin.bd_initialize(h, 0, 1e-6))
        initialized = time.perf_counter()
        assert plugin.bd_step(h, -dt) == -1
        assert plugin.bd_time(h) == 0
        maximum_step = 0
        for i in range(steps):
            # Changes after initialization exercise driver input updates.
            command[1] = 0.05 if i >= steps // 2 else 0
            check(plugin.bd_set_real(h, inputs, command, 3))
            before = time.perf_counter()
            check(plugin.bd_step(h, dt))
            maximum_step = max(maximum_step, time.perf_counter() - before)
            check(plugin.bd_get_real(h, outputs, values, len(names)))
            assert all(math.isfinite(x) for x in values), list(values)
        elapsed = time.perf_counter() - initialized
        assert math.isclose(plugin.bd_time(h), steps * dt, rel_tol=1e-10)
        report = {
            'steps': steps, 'simulation_seconds': plugin.bd_time(h),
            'initialization_wall_seconds': initialized - started,
            'stepping_wall_seconds': elapsed, 'maximum_step_wall_seconds': maximum_step,
            'simulation_to_wall_ratio': steps * dt / elapsed,
            'final_outputs': dict(zip(names, values)),
        }
        print(json.dumps(report, indent=2))
        return report
    finally:
        plugin.bd_close(h)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--directory', type=Path, default=ROOT / 'Assets/StreamingAssets/VehicleFMU')
    parser.add_argument('--steps', type=int, default=100)
    parser.add_argument('--dt', type=float, default=0.002)
    parser.add_argument('--report', type=Path)
    args = parser.parse_args()
    if args.steps <= 0 or not math.isfinite(args.dt) or args.dt <= 0:
        parser.error('steps and dt must be positive and finite')
    report = run(args.directory, args.steps, args.dt)
    if args.report:
        args.report.parent.mkdir(parents=True, exist_ok=True)
        args.report.write_text(json.dumps(report, indent=2) + '\n')
