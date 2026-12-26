#!/usr/bin/env python3
"""Bake BobSim's exact paired-cone corridor into a portable Unity asset.

BobSim/NumPy/SciPy are editor-time dependencies only. The original CSV and
interpolator digests identify the geometry used; Unity never runs Python.
"""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import sys


def track_sources(bobsim):
    """Resolve the track implementation and its matching bundled courses."""
    root = Path(bobsim).resolve()
    for module, tracks in (('bobsim/analyses/lap/core/track.py', 'bobsim/tracks'),
                           ('simulations/lap/core/track.py', 'simulations/lap/tracks')):
        if (root / module).is_file():
            return root / module, root / tracks
    raise FileNotFoundError(f'No BobSim track implementation under {root}. Check --bobsim.')


def load_corridor_type(bobsim):
    source, _ = track_sources(bobsim)
    spec = importlib.util.spec_from_file_location('bobdil_bobsim_track', source)
    module = importlib.util.module_from_spec(spec)
    sys.modules[spec.name] = module
    spec.loader.exec_module(module)
    return module.TrackCorridor, source


def bake(source, bobsim, name=None):
    """Preserve source cones and BobSim's width-constrained boundary splines."""
    source = Path(source).resolve()
    corridor_type, implementation = load_corridor_type(bobsim)
    corridor = corridor_type.from_csv(source)
    first, second = corridor.interpolated_boundaries(sample_step_m=1.0)
    def points(values):
        return [{'x': float(x), 'y': float(y)} for x, y in values]
    return {
        'schema': 'bobdil.track.v1', 'name': name or source.stem.replace('_', ' '),
        'source_path': source.name,
        'source_sha256': hashlib.sha256(source.read_bytes()).hexdigest(),
        'interpolator_sha256': hashlib.sha256(implementation.read_bytes()).hexdigest(),
        'coordinate_system': 'bobsim_xy_metres', 'closed': True,
        'cones1': points(corridor.left_boundary_m), 'cones2': points(corridor.right_boundary_m),
        'boundary1': points(first[:-1]), 'boundary2': points(second[:-1]),
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path)
    parser.add_argument('--bobsim', type=Path, default=Path(__file__).resolve().parents[2] / 'BobSim')
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--name')
    args = parser.parse_args()
    payload = bake(args.source, args.bobsim, args.name)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    temporary = args.output.with_suffix('.tmp')
    temporary.write_text(json.dumps(payload, indent=2, allow_nan=False) + '\n')
    temporary.replace(args.output)
    print(f"Imported {len(payload['cones1'])} cone pairs; {len(payload['boundary1'])} boundary samples.")


if __name__ == '__main__':
    main()
