import os
import csv
import json
from importers import import_track as importer
from pathlib import Path
import tempfile
import unittest
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
BOBSIM = Path(os.environ.get('BOBSIM_ROOT', ROOT.parent / 'BobSim'))


class TrackImportTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.path = Path(self.temp.name) / 'course.csv'
        a = np.arange(12) * 2 * np.pi / 12
        self.rows = np.column_stack([20*np.cos(a),20*np.sin(a),25*np.cos(a),25*np.sin(a)])

    def write(self, rows=None, legacy=False):
        with self.path.open('w', newline='', encoding='utf-8-sig') as f:
            w = csv.writer(f)
            w.writerow(['left_x_m','left_y_m','right_x_m','right_y_m'] if legacy else ['x1','y1','x2','y2'])
            w.writerows(self.rows if rows is None else rows)
        return importer.bake(self.path, BOBSIM)

    def test_track_source_layout(self):
        root = Path(self.temp.name)
        with self.assertRaisesRegex(FileNotFoundError, 'BobSim'):
            importer.track_sources(root)
        for code, data in (("simulations/lap/core", "simulations/lap/tracks"),
                           ("bobsim/analyses/lap/core", "bobsim/tracks")):
            source = root / code / "track.py"
            source.parent.mkdir(parents=True)
            source.touch()
            self.assertEqual(importer.track_sources(root), (source, root / data))

    def test_both_headers_and_duplicate_closure(self):
        modern = self.write()
        legacy = self.write(np.vstack([self.rows,self.rows[0]]), legacy=True)
        for key in ['cones1','cones2','boundary1','boundary2']:
            self.assertEqual(modern[key],legacy[key])
        self.assertEqual(len(modern['cones1']),12)

    def test_every_original_cone_on_baked_boundary(self):
        result = self.write()
        for number in (1,2):
            boundary=np.array([[p['x'],p['y']] for p in result[f'boundary{number}']])
            for p in result[f'cones{number}']:
                self.assertLess(np.min(np.linalg.norm(boundary-[p['x'],p['y']],axis=1)),1e-8)
        self.assertEqual(result['coordinate_system'],'bobsim_xy_metres')
        self.assertEqual(len(result['source_sha256']),64)
        self.assertEqual(len(result['interpolator_sha256']),64)

    def test_invalid_coordinates(self):
        for bad in [float('nan'),float('inf')]:
            rows=self.rows.copy(); rows[3,0]=bad
            with self.assertRaises(ValueError): self.write(rows)

    def test_crossed_pairing(self):
        rows=self.rows.copy(); rows[4]=rows[4,[2,3,0,1]]
        with self.assertRaises(ValueError): self.write(rows)

    def test_duplicate_and_collapsed_gate(self):
        rows=self.rows.copy(); rows[4]=rows[3]
        with self.assertRaises(ValueError): self.write(rows)
        rows=self.rows.copy(); rows[4,2:]=rows[4,:2]
        with self.assertRaises(ValueError): self.write(rows)

    def test_michigan_sae_plans(self):
        from importers.import_michigan import PLANS
        for year, count, pointers, length in [(2019, 527, 113, 2028.55), (2022, 441, 58, 1048.84)]:
            with self.subTest(year=year):
                asset = ROOT / f'Assets/BobDIL/Config/Tracks/michigan-{year}-sae.json'
                plan = json.loads(asset.read_text())
                self.assertEqual(plan['schema'], 'bobdil.markers.v1')
                self.assertEqual(plan['source_sha256'], PLANS[year]['sha'])
                self.assertEqual(plan['source_path'], PLANS[year]['source'])
                self.assertNotIn('cones1', plan)
                self.assertEqual(len(plan['markers']), count)
                self.assertEqual(sum(m['pointer'] for m in plan['markers']), pointers)
                axes = np.array([[m['axis']['x'], m['axis']['y']] for m in plan['markers']])
                np.testing.assert_allclose(np.linalg.norm(axes, axis=1), 1, atol=1e-6)
                guide = np.array([[point['x'], point['y']] for point in plan['guide']])
                np.testing.assert_allclose(guide[0], 0, atol=1e-6)
                timing = np.array([[v['x'], v['y']] for v in plan['timing']])
                dx, dy = timing[1] - timing[0]
                self.assertGreater(guide[1] @ [-dy, dx], 0)
                self.assertLess(timing[0] @ timing[1], 0)
                distances = np.linalg.norm(np.roll(guide, -1, axis=0) - guide, axis=1)
                self.assertGreater(distances.min(), 0.01)
                self.assertAlmostEqual(distances.sum(), length, delta=0.1)

    def test_michigan_import_rejects_unknown_plan_before_conversion(self):
        from importers.import_michigan import extract
        self.path.write_bytes(b'unrecognized')
        for year in (2019, 2022):
            with self.assertRaisesRegex(ValueError, str(year)):
                extract(self.path, self.path.parent / "out", year)
        self.assertFalse((self.path.parent / "out").exists())

    def test_michigan_matches_source_scale_and_cones(self):
        result=importer.bake(importer.track_sources(BOBSIM)[1] / 'endurance_michigan_2019.csv', BOBSIM)
        self.assertEqual(len(result['cones1']),150)
        self.assertEqual(result['cones1'][0],{'x':98.966614,'y':121.217793})
        self.assertEqual(result['cones2'][0],{'x':99.075477,'y':116.982993})
        self.assertEqual(len(result['boundary1']),len(result['boundary2']))


if __name__ == '__main__': unittest.main()
