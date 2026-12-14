#!/usr/bin/env python3
import importlib.util
from pathlib import Path
import tempfile
import unittest
import zipfile

spec = importlib.util.spec_from_file_location("verify_apk", Path(__file__).with_name("verify-apk.py"))
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class ApkVerificationTests(unittest.TestCase):
    def fixture(self, directory, extra=(), missing=()):
        path = Path(directory) / "test.apk"
        names = {"AndroidManifest.xml", "lib/arm64-v8a/libil2cpp.so", "lib/arm64-v8a/libunity.so", "lib/arm64-v8a/libopenxr_loader.so"}
        with zipfile.ZipFile(path, "w") as archive:
            for name in (names | set(extra)) - set(missing):
                archive.writestr(name, b"fixture")
        return path

    def test_valid_arm64_package_records_checksum(self):
        with tempfile.TemporaryDirectory() as directory:
            path = self.fixture(directory)
            result = module.verify(path)
            self.assertEqual(len(result["sha256"]), 64)
            self.assertTrue(path.with_suffix(".apk.sha256").exists())
            self.assertTrue(path.with_suffix(".apk.json").exists())

    def test_missing_and_empty_packages_fail(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "test.apk"
            with self.assertRaises(ValueError): module.verify(path)
            path.touch()
            with self.assertRaises(ValueError): module.verify(path)

    def test_unexpected_abi_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            path = self.fixture(directory, extra=["lib/armeabi-v7a/libunity.so"])
            with self.assertRaisesRegex(ValueError, "architecture"): module.verify(path)

    def test_missing_il2cpp_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            path = self.fixture(directory, missing=["lib/arm64-v8a/libil2cpp.so"])
            with self.assertRaisesRegex(ValueError, "IL2CPP"): module.verify(path)

    def test_missing_openxr_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            path = self.fixture(directory, missing=["lib/arm64-v8a/libopenxr_loader.so"])
            with self.assertRaisesRegex(ValueError, "OpenXR"): module.verify(path)

    def test_invalid_zip_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "test.apk"
            path.write_bytes(b"not a zip")
            with self.assertRaises(zipfile.BadZipFile): module.verify(path)


if __name__ == "__main__": unittest.main()
