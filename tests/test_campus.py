"""Check the terrain grid independently of Unity and the optional GIS packages."""
import hashlib
import json
from pathlib import Path
import unittest

import numpy as np

CAMPUS = Path(__file__).resolve().parents[1] / "Assets/BobDIL/Resources/Environment/Campus"


class CampusTests(unittest.TestCase):
    def test_packed_terrain(self):
        info = json.loads((CAMPUS / "elevation.json").read_text())
        grid = (CAMPUS / "elevation-grid.bytes").read_bytes()
        self.assertEqual(hashlib.sha256(grid).hexdigest(), info["gridSha256"])
        elevations = np.frombuffer(grid, dtype="<f4").reshape(info["height"], info["width"])
        self.assertTrue(np.isfinite(elevations).all())
        self.assertGreater(float(np.ptp(elevations)), 1.0)
        self.assertEqual(info["step"], 5)

    def test_geographic_reference(self):
        campus = json.loads((CAMPUS / "campus.json").read_text())
        self.assertEqual(campus["schema"], "bobdil.campus.v1")
        self.assertAlmostEqual(campus["originLongitude"], -97.737441248848)
        self.assertAlmostEqual(campus["originLatitude"], 30.283473995364)
        self.assertGreater(len(campus["buildings"]), 800)
