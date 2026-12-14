#!/usr/bin/env python3
"""Fail closed on a missing/corrupt/non-ARM64 Unity OpenXR APK; emit a portable SHA-256."""
import hashlib
import json
from pathlib import Path
import sys
import zipfile


def verify(path):
    path = Path(path)
    if not path.is_file() or path.stat().st_size == 0:
        raise ValueError("New APK is missing or empty")
    with zipfile.ZipFile(path) as archive:
        corrupt = archive.testzip()
        if corrupt:
            raise ValueError("APK CRC failure: " + corrupt)
        names = set(archive.namelist())
        required = {"AndroidManifest.xml", "lib/arm64-v8a/libil2cpp.so", "lib/arm64-v8a/libunity.so"}
        if not required <= names:
            raise ValueError("APK is missing manifest or ARM64 IL2CPP/Unity libraries")
        native = sorted(name for name in names if name.startswith("lib/") and name.endswith(".so"))
        if any(not name.startswith("lib/arm64-v8a/") for name in native):
            raise ValueError("APK contains an unexpected native architecture")
        if not any("openxr" in name.lower() for name in native):
            raise ValueError("APK is missing an OpenXR native library")
    digest = hashlib.sha256(path.read_bytes()).hexdigest()
    result = {"file": path.name, "bytes": path.stat().st_size, "sha256": digest, "native_libraries": native}
    path.with_suffix(path.suffix + ".sha256").write_text(digest + "  " + path.name + "\n")
    path.with_suffix(path.suffix + ".json").write_text(json.dumps(result, indent=2) + "\n")
    return result


if __name__ == "__main__":
    if len(sys.argv) != 2:
        raise SystemExit("Usage: verify-apk.py PATH")
    print(json.dumps(verify(sys.argv[1]), indent=2))
