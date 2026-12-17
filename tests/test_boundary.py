import ctypes as C
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import zipfile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / 'tools'))
from prepare_fmu import prepare


class NativeBoundaryTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.work = tempfile.TemporaryDirectory()
        cls.binary = Path(cls.work.name) / 'status.so'
        cls.interpolating = Path(cls.work.name) / 'interpolating.so'
        compile_fixture = ['cc', '-shared', '-fPIC', '-Wall', '-Wextra', '-Werror',
                        '-Wno-unused-parameter', '-I', str(ROOT / 'native/fmi2'),
                        str(ROOT / 'tests/status_fmu.c')]
        subprocess.run([*compile_fixture, '-o', str(cls.binary)], check=True)
        subprocess.run([*compile_fixture, '-DTEST_SLOPES', '-o', str(cls.interpolating)], check=True)
        cls.lib = C.CDLL(str(ROOT / 'build/native/libbobdil_fmi.so'))
        signatures = {
            'bd_open': (C.c_void_p, [C.c_char_p, C.c_char_p, C.c_char_p, C.c_char_p, C.c_int]),
            'bd_close': (None, [C.c_void_p]),
            'bd_initialize': (C.c_int, [C.c_void_p, C.c_double, C.c_double]),
            'bd_time': (C.c_double, [C.c_void_p]),
            'bd_step': (C.c_int, [C.c_void_p, C.c_double]),
            'bd_set_real': (C.c_int, [C.c_void_p, C.POINTER(C.c_uint), C.POINTER(C.c_double), C.c_int]),
        }
        signatures['bd_set_input_slopes'] = signatures['bd_set_real']
        for name, (result, args) in signatures.items():
            fn = getattr(cls.lib, name)
            fn.restype, fn.argtypes = result, args

    @classmethod
    def tearDownClass(cls):
        cls.work.cleanup()

    def test_fmi_status_and_clock_contract(self):
        for status in range(6):
            with self.subTest(status=status):
                error = C.create_string_buffer(2048)
                h = self.lib.bd_open(str(self.binary).encode(), b'fixture', b'file:///tmp/', error, len(error))
                self.assertTrue(h, error.value)
                try:
                    self.assertEqual(self.lib.bd_step(h, 0.002), -1)  # not initialized
                    self.assertEqual(self.lib.bd_initialize(h, 2, 1e-6), 0)
                    for bad in (0, -1, float('nan'), float('inf')):
                        self.assertEqual(self.lib.bd_step(h, bad), -1)
                        self.assertEqual(self.lib.bd_time(h), 2)
                    ref, value = (C.c_uint * 1)(0), (C.c_double * 1)(status)
                    self.assertEqual(self.lib.bd_set_real(h, ref, value, 1), 0)
                    result = self.lib.bd_step(h, 0.002)
                    self.assertEqual(result, 0 if status < 2 else -1)
                    self.assertAlmostEqual(self.lib.bd_time(h), 2.002 if status < 2 else 2)
                    if status >= 2:
                        self.assertEqual(self.lib.bd_step(h, 0.002), -1)
                        self.assertEqual(self.lib.bd_time(h), 2)
                finally:
                    self.lib.bd_close(h)

    def test_optional_driver_interpolation(self):
        refs = (C.c_uint * 3)(3, 2, 1)
        values = (C.c_double * 3)(1.5, 0.5, -0.5)
        slopes = self.lib.bd_set_input_slopes
        for binary in (self.binary, self.interpolating):
            with self.subTest(binary=binary):
                error = C.create_string_buffer(2048)
                h = self.lib.bd_open(bytes(binary), b'fixture', b'file:///tmp/', error, len(error))
                self.assertTrue(h, error.value)
                try:
                    self.assertEqual(slopes(h, refs, values, 3), -1)
                    self.assertEqual(self.lib.bd_initialize(h, 0, 1e-6), 0)
                    if binary == self.binary:
                        self.assertEqual(slopes(h, refs, values, 3), -1)
                        self.assertEqual(self.lib.bd_step(h, 1/120), 0)
                        continue
                    for count in (0, 4):
                        self.assertEqual(slopes(h, refs, values, count), -1)
                    self.assertEqual(slopes(h, refs, (C.c_double * 1)(float('nan')), 1), -1)
                    for count in (1, 2, 3):
                        self.assertEqual(slopes(h, refs, values, count), 0)
                    self.assertEqual(self.lib.bd_set_real(h, refs, (C.c_double * 1)(3), 1), 0)
                    self.assertEqual(slopes(h, refs, values, 3), -1)
                    self.assertEqual(self.lib.bd_step(h, 1/120), -1)
                finally:
                    self.lib.bd_close(h)

    def test_missing_library_has_diagnostic(self):
        error = C.create_string_buffer(2048)
        self.assertFalse(self.lib.bd_open(b'/missing/bobdil.so', b'x', b'file:///tmp/', error, len(error)))
        self.assertIn(b'bobdil.so', error.value)


class ImportTests(unittest.TestCase):
    def test_rejects_unsupported_and_traversal_without_partial_install(self):
        for version, extra in [('3.0', ''), ('2.0', 'resources/../../escape')]:
            with self.subTest(version=version, extra=extra), tempfile.TemporaryDirectory() as work:
                source, target = Path(work) / 'test.fmu', Path(work) / 'target'
                with zipfile.ZipFile(source, 'w') as archive:
                    archive.writestr('modelDescription.xml', f'<fmiModelDescription fmiVersion="{version}"><CoSimulation modelIdentifier="Test"/></fmiModelDescription>')
                    archive.writestr('binaries/linux64/Test.so', b'test')
                    if extra:
                        archive.writestr(extra, b'escape')
                with self.assertRaises(ValueError):
                    prepare(source, target)
                self.assertFalse(target.exists())
                self.assertFalse((Path(work) / 'escape').exists())


if __name__ == '__main__':
    unittest.main()
