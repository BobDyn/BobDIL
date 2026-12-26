"""Offline replay contract tests. No vehicle or recording is required."""

import hashlib
import json
from pathlib import Path
import struct
import tempfile
import unittest
from unittest.mock import patch

import numpy as np

from replay.export_replay import (
    COURSE,
    COURSES,
    course_year,
    dashboard,
    frames_for,
    interval,
    packet,
    validate,
)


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

    def test_recording_limits_and_year(self):
        values = np.zeros((3, 44))
        data = packet(values, 0, 2 / 120, year=2022)
        self.assertEqual(struct.unpack_from("<i", data)[0], 2022120)
        with self.assertRaisesRegex(ValueError, "course"):
            packet(values, 0, 2 / 120, year=2020)
        with self.assertRaisesRegex(ValueError, "Wrong course"):
            course_year({"course_sha256": "unrecognized"})
        values[1, 1] = 1e100
        with self.assertRaisesRegex(ValueError, "finite"):
            packet(values, 0, 2 / 120)

    def test_validate_every_lap(self):
        times = np.array([0.1, 1.1, 3.1])
        first = dict(clean=True, lap_s=1.0)
        second = dict(clean=True, lap_s=2.0)
        result = dict(**second, lap=2, laps=[first, second])
        np.testing.assert_equal(interval(times, result), times[1:])
        for bad in (0, 3, True, 1.5):
            with self.assertRaisesRegex(ValueError, "selection"):
                interval(times, dict(result, lap=bad))
        with self.assertRaisesRegex(ValueError, "summary"):
            interval(times, dict(result, lap=1))
        with self.assertRaisesRegex(ValueError, "crossings"):
            interval(times[::-1], result)
        first["clean"] = False
        with self.assertRaisesRegex(ValueError, "unclean"):
            interval(times, result)

    def test_frame_offsets_for_second_lap(self):
        raw = np.zeros((7, 90))
        raw[:, 3] = raw[:, 8] = 1
        raw[:, 9] = np.arange(7)
        raw[:, 18:30:3] = 1
        raw[:, 32:35] = [-0.7747, 0, 0.3]
        commands = np.zeros((6, 3))
        commands[:, 0] = np.arange(6) / 10
        z = dict(
            cross=np.array([1, 3, 6]) / 120,
            raw=raw,
            commands=commands,
            R=np.eye(2),
            anchor=np.zeros(2),
            origin=np.zeros(2),
        )
        lap = dict(clean=True, lap_s=3 / 120, frames=4)
        result = dict(
            **lap,
            lap=2,
            laps=[dict(clean=True, lap_s=2 / 120), lap],
            course_sha256=hashlib.sha256(COURSES[2022].read_bytes()).hexdigest(),
        )
        with patch("replay.export_replay.peaks", return_value=(np.zeros((4, 4)),) * 2):
            data = frames_for(z, None, result)
        self.assertEqual(struct.unpack_from("<ii", data), (2022120, 4))
        frames = np.frombuffer(data, dtype="<f4", offset=24).reshape(-1, 44)
        np.testing.assert_equal(frames[:, 7], np.arange(3, 7))
        np.testing.assert_allclose(frames[:, -3], commands[2:, 0])

    def test_dashboard_tracks_recorded_course_and_duration(self):
        with tempfile.TemporaryDirectory() as folder:
            study = Path(folder)
            a = np.zeros((121, 98))
            a[:, 0] = np.arange(121) / 120
            np.savetxt(study / "telemetry.csv", a, delimiter=",", header="test")
            for year, count in ((2019, 527), (2022, 441)):
                result = dict(
                    lap=2,
                    lap_s=1.0,
                    path_m=12.0,
                    max_kmh=43.2,
                    steering_max_deg=9.0,
                    course_sha256=hashlib.sha256(
                        COURSES[year].read_bytes()
                    ).hexdigest(),
                )
                dashboard(study, result)
                html = (study / "replay.html").read_text()
                self.assertIn(f"{year} SAE plan", html)
                self.assertIn("Flying lap 2", html)
                payload, _ = json.JSONDecoder().raw_decode(
                    html.split("const data=", 1)[1]
                )
                self.assertEqual(len(payload["cones"]), count)
                self.assertEqual(payload["v"][-1][0], 1.0)
