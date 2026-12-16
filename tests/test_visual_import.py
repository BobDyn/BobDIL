import os
import copy
import importlib.util
import json
from pathlib import Path
import sys
import struct
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
HAS_YAML = importlib.util.find_spec("yaml") is not None
if HAS_YAML:
    import yaml
    from import_visuals import frame, vehicle, read


@unittest.skipUnless(HAS_YAML, "Visual import tests require PyYAML (BobSim .venv has it)")
class VisualImportTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.path = Path(self.temp.name) / "frame.yaml"
        self.visual = json.loads((ROOT / "Assets/BobDIL/Config/vehicle.json").read_text())
        self.config = dict(schema="bobdil.frame.v1", name="Test", kind="spaceframe", nodes=[
            dict(id="a", hardpoint="front.left.suspension.upper_fore_i_m"),
            dict(id="b", position_m=[0, 0, 0]), dict(id="c", position_m=[1, 0, 0])],
            tubes=[dict(id="tube", a="a", b="b", diameter_m=.025)],
            panels=[dict(id="panel", a="a", b="b", c="c")])

    def load(self, data=None):
        self.path.write_text(yaml.safe_dump(data or self.config))
        return frame(self.path, self.visual)

    def test_anchors_stay_references_and_modes_preserve_topology(self):
        for mode in ("spaceframe", "monocoque"):
            self.config["kind"] = mode
            result = self.load()
            self.assertEqual(result["nodes"][0], self.config["nodes"][0])
            self.assertEqual(result["tubes"], self.config["tubes"])
            self.assertEqual(result["panels"], self.config["panels"])

    def test_finish_defaults_and_custom_coat(self):
        self.assertEqual(self.load()["finish"], "steel")
        self.config.update(finish="powder_coat", powder_color="#123F2B")
        result = self.load()
        self.assertEqual(result["finish"], "powder_coat")
        self.assertEqual(result["powder_color"], "#123F2B")
        self.assertEqual(result["tubes"], self.config["tubes"])
        for update in ({"finish": "rust"}, {"powder_color": "red"},
                       {"powder_color": "#GG0000"}, {"powder_color": "#FFF"}):
            with self.subTest(update=update), self.assertRaises(ValueError):
                self.load(dict(self.config, **update))

    def test_reject_bad_graphs(self):
        mutations = [
            lambda c: c["nodes"].append(dict(id="a", position_m=[2, 0, 0])),
            lambda c: c["nodes"][0].update(hardpoint="missing"),
            lambda c: c["nodes"][0].update(position_m=[0, 0, 1]),
            lambda c: c["tubes"][0].update(a="missing"),
            lambda c: c["tubes"][0].update(a="b"),
            lambda c: c["tubes"][0].update(diameter_m=-.1),
            lambda c: c["tubes"].append(dict(id="duplicate", a="b", b="a", diameter_m=.03)),
            lambda c: c["nodes"][0].update(hardpoint=None),
            lambda c: c["nodes"][2].update(position_m=[float("nan"), 0, 0]),
            lambda c: c["nodes"][2].update(position_m=[1e100, 0, 0]),
            lambda c: c["panels"][0].update(c="b"),
            lambda c: c.update(unrecognized_geometry=[]),
        ]
        for i, mutate in enumerate(mutations):
            with self.subTest(case=i):
                config = copy.deepcopy(self.config)
                mutate(config)
                with self.assertRaises(ValueError): self.load(config)

    def test_reject_collinear_panels(self):
        self.config["nodes"][0] = dict(id="a", position_m=[2, 0, 0])
        with self.assertRaisesRegex(ValueError, "degenerate panel"): self.load()

    def test_duplicate_yaml_keys(self):
        self.path.write_text("schema: bobdil.frame.v1\nschema: something_else\n")
        with self.assertRaisesRegex(ValueError, "Duplicate YAML key"): read(self.path)

    def test_vehicle_dimensions_mirroring_and_no_physics_fields(self):
        source = Path(os.environ.get("BOBSIM_ROOT", ROOT.parent / "BobSim")) / "vehicle.yml"
        if not source.exists(): self.skipTest("Local BobSim reference not available")
        source_data, _ = read(source)
        result = vehicle(source)
        self.assertEqual(len(result["wheels"]), 4)
        points = {p["id"]: p["position_m"] for p in result["points"]}
        for axle in ("front", "rear"):
            for key in source_data[axle]["suspension"]:
                left = points[f"{axle}.left.suspension.{key}"]
                right = points[f"{axle}.right.suspension.{key}"]
                self.assertEqual(left, source_data[axle]["suspension"][key])
                self.assertEqual(right, [left[0], -left[1], left[2]])
        self.assertAlmostEqual(result["wheels"][0]["width_m"], .2045*.625*1.4)
        self.assertNotIn("powertrain", result)

    def test_tire_widths_preserve_rim_and_allow_explicit_casing(self):
        source = Path(os.environ.get("BOBSIM_ROOT", ROOT.parent / "BobSim")) / "vehicle.yml"
        if not source.exists(): self.skipTest("Local BobSim reference not available")
        data, _ = read(source)
        original = vehicle(source)["wheels"][0]
        self.assertGreater(original["section_width_m"], original["tread_width_m"])
        self.assertGreater(original["tread_width_m"], original["width_m"])
        data["front"]["wheel"].update(section_width_m=.21336, tread_width_m=.18542)
        self.path.write_text(yaml.safe_dump(data))
        wheel = vehicle(self.path)["wheels"][0]
        self.assertEqual(wheel["width_m"], original["width_m"])
        self.assertEqual(wheel["section_width_m"], .21336)
        self.assertEqual(wheel["tread_width_m"], .18542)
        data["front"]["wheel"]["tread_width_m"] = .3
        self.path.write_text(yaml.safe_dump(data))
        with self.assertRaisesRegex(ValueError, "section width"):
            vehicle(self.path)

    def test_editor_export_roundtrip_when_available(self):
        exported = ROOT / "build/visual-check/frame-roundtrip.yaml"
        if not exported.exists(): self.skipTest("Run BobDIL → Validate Config Visuals in Unity for editor export")
        parsed = frame(exported, self.visual)
        expected = json.loads(exported.with_suffix(".json").read_text())
        for field in ("name", "kind", "panels"):
            self.assertEqual(parsed[field], expected[field])
        self.assertEqual(len(parsed["tubes"]),len(expected["tubes"]))
        for actual, original in zip(parsed["tubes"],expected["tubes"]):
            for field in ("id", "a", "b"):
                self.assertEqual(actual[field],original[field])
            # Unity JSON emits more digits than Single.ToString("R"); both must
            # round-trip to exactly the same float32 used by the renderer.
            self.assertEqual(struct.pack("<f",actual["diameter_m"]),struct.pack("<f",original["diameter_m"]))
        self.assertEqual(len(parsed["nodes"]), len(expected["nodes"]))
        for actual, original in zip(parsed["nodes"], expected["nodes"]):
            self.assertEqual(actual["id"], original["id"])
            if original.get("hardpoint"):
                self.assertEqual(actual["hardpoint"], original["hardpoint"])
            else:
                for a, b in zip(actual["position_m"], original["position_m"]):
                    self.assertEqual(struct.pack("<f",a),struct.pack("<f",b))


if __name__ == "__main__":
    unittest.main()
