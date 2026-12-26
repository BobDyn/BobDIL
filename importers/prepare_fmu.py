#!/usr/bin/env python3
"""Stage a trusted FMI 2.0 CS Linux x64 FMU without Python runtime dependencies."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import shutil
import tempfile
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]


def prepare(source, target):
    source, target = Path(source).resolve(), Path(target).resolve()
    target.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(source) as archive:
        model = ET.fromstring(archive.read('modelDescription.xml'))
        cs = model.find('CoSimulation')
        if model.get('fmiVersion') != '2.0' or cs is None:
            raise ValueError('Requires FMI 2.0 Co-Simulation')
        if cs.get('needsExecutionTool') == 'true':
            raise ValueError('External execution tools are not supported')
        if cs.get('canRunAsynchronuously') == 'true' or cs.get('canBeInstantiatedOnlyOncePerProcess') == 'true':
            raise ValueError('Requires synchronous, restartable FMUs')
        identifier = cs.get('modelIdentifier', '')
        if not re.fullmatch(r'[A-Za-z_][A-Za-z_0-9]*', identifier):
            raise ValueError('Invalid modelIdentifier')
        binary = f'binaries/linux64/{identifier}.so'
        if binary not in archive.namelist():
            raise ValueError('FMU does not contain a Linux x64 binary')
        if target.exists():
            raise FileExistsError(f'{target} already exists; remove or choose another destination')
        with tempfile.TemporaryDirectory(dir=target.parent) as work:
            stage = Path(work) / 'VehicleFMU'
            stage.mkdir()
            for entry in archive.infolist():
                # Preserve all binaries/resources, including exporter-specific files.
                if entry.filename != 'modelDescription.xml' and not entry.filename.startswith(('binaries/', 'resources/')):
                    continue
                destination = (stage / entry.filename).resolve()
                if not destination.is_relative_to(stage.resolve()):
                    raise ValueError('Archive path escapes staging directory')
                if entry.is_dir():
                    destination.mkdir(parents=True, exist_ok=True)
                else:
                    destination.parent.mkdir(parents=True, exist_ok=True)
                    with archive.open(entry) as src, destination.open('wb') as dst:
                        shutil.copyfileobj(src, dst)
            (stage / 'resources').mkdir(exist_ok=True)
            provenance = {
                'source': str(source), 'sha256': hashlib.sha256(source.read_bytes()).hexdigest(),
                'model': model.get('modelName'), 'guid': model.get('guid'),
                'generationTool': model.get('generationTool'), 'binary': binary,
            }
            (stage / 'bobdil-source.json').write_text(json.dumps(provenance, indent=2) + '\n')
            shutil.move(str(stage), str(target))
    return provenance


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('fmu', type=Path)
    parser.add_argument('--destination', type=Path, default=ROOT / 'Assets/StreamingAssets/VehicleFMU')
    args = parser.parse_args()
    print(json.dumps(prepare(args.fmu, args.destination), indent=2))
