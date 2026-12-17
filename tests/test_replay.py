"""Offline replay contract tests. No vehicle or recording is required."""

import hashlib
import json
from pathlib import Path
import struct
import tempfile
import unittest

import numpy as np

from tools.export_replay import COURSE, packet, validate


class ReplayTests(unittest.TestCase):
    def test_clock_and_payload(self):
        values = np.zeros((3, 44))
        values[-1, -1] = 0.75
        start = 0.25 / 120
        duration = 1.5 / 120
        data = packet(values, start, duration)
        self.assertEqual(
            struct.unpack_from("<iidd", data), (2019120, 3, start, duration)
        )
        self.assertEqual(len(data), 24 + 3 * 44 * 4)
        self.assertEqual(struct.unpack("<f", data[-4:]), (0.75,))
        with self.assertRaises(ValueError):
            packet(values, start, 2 / 120)
        values[2, 0] = np.nan
        with self.assertRaises(ValueError):
            packet(values, start, duration)

    def test_study_binding(self):
        with tempfile.TemporaryDirectory() as folder:
            study = Path(folder)
            archive = study / "vehicle.fmu"
            result = {
                "clean": True,
                "course_sha256": hashlib.sha256(COURSE.read_bytes()).hexdigest(),
            }
            for field, path in [
                ("fmu", archive),
                ("trace", study / "lap.npz"),
                ("telemetry", study / "telemetry.csv"),
            ]:
                path.write_bytes(field.encode())
                result[field + "_sha256"] = hashlib.sha256(
                    path.read_bytes()
                ).hexdigest()
            timing = study / "timing.json"
            timing.write_text(json.dumps(result))
            self.assertEqual(validate(study, archive), result)
            with self.assertRaisesRegex(ValueError, "Wrong fmu"):
                validate(study, study / "lap.npz")
            timing.write_text('{"clean":false}')
            with self.assertRaisesRegex(ValueError, "clean"):
                validate(study, archive)
