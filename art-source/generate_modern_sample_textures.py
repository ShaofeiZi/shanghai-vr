#!/usr/bin/env python3
"""Generate original, tileable PBR detail maps for the 1.4 street sample.

Uses only the Python standard library. R=AO, G=roughness, B=metallic in ORM.
"""
from pathlib import Path
import math
import struct
import zlib

SIZE = 512
ROOT = Path(__file__).resolve().parents[1]
OUTPUTS = (
    ROOT / "assets" / "textures" / "environment",
    ROOT / "unity-project" / "Assets" / "ShanghaiVR" / "Textures" / "environment",
)


def hash01(x, y, seed=0):
    value = (x * 374761393 + y * 668265263 + seed * 1442695041) & 0xFFFFFFFF
    value = ((value ^ (value >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((value ^ (value >> 16)) & 0xFFFFFF) / 16777215.0


def png(path, rows):
    raw = b"".join(b"\x00" + bytes(channel for pixel in row for channel in pixel) for row in rows)

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)

    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", SIZE, SIZE, 8, 2, 0, 0, 0)) +
                     chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def normal_rows(height, strength):
    rows = []
    for y in range(SIZE):
        row = []
        for x in range(SIZE):
            dx = (height[y][(x + 1) % SIZE] - height[y][(x - 1) % SIZE]) * strength
            dy = (height[(y + 1) % SIZE][x] - height[(y - 1) % SIZE][x]) * strength
            nx, ny, nz = -dx, -dy, 1.0
            length = math.sqrt(nx * nx + ny * ny + nz * nz)
            row.append((round((nx / length * .5 + .5) * 255),
                        round((ny / length * .5 + .5) * 255),
                        round((nz / length * .5 + .5) * 255)))
        rows.append(row)
    return rows


def burlap():
    base, orm, height = [], [], []
    for y in range(SIZE):
        brow, orow, hrow = [], [], []
        for x in range(SIZE):
            warp = (x // 4 + y // 4) % 2
            thread = math.sin((x if warp else y) * math.pi / 2.0)
            cross = math.sin((y if warp else x) * math.pi / 4.0)
            weave = thread * .62 + cross * .22
            grain = hash01(x, y, 17) - .5
            stain = (math.sin(x * math.tau / SIZE * 3 + .7) * math.sin(y * math.tau / SIZE * 4) +
                     math.sin((x + y) * math.tau / SIZE * 2)) * .5
            value = weave * 7 + grain * 11 - max(0, stain) * 15
            brow.append(tuple(max(0, min(255, round(c + value))) for c in (111, 104, 82)))
            orow.append((round(224 + grain * 18), round(232 - weave * 8), 0))
            hrow.append(weave * .32 + grain * .07 - stain * .04)
        base.append(brow); orm.append(orow); height.append(hrow)
    return base, normal_rows(height, .65), orm


def road_repair():
    base, orm, height = [], [], []
    for y in range(SIZE):
        brow, orow, hrow = [], [], []
        for x in range(SIZE):
            grain = hash01(x, y, 31) - .5
            aggregate = hash01(x // 2, y // 2, 43)
            fleck = 19 if aggregate > .94 else -9 if aggregate < .055 else 0
            damp = math.sin(x * math.tau / SIZE * 2) * math.cos(y * math.tau / SIZE * 3)
            value = grain * 24 + fleck + damp * 8
            brow.append(tuple(max(0, min(255, round(c + value))) for c in (65, 68, 66)))
            orow.append((round(225 + grain * 16), round(164 + grain * 34 + damp * 25), 0))
            hrow.append(grain * .20 + fleck * .007 + damp * .04)
        base.append(brow); orm.append(orow); height.append(hrow)
    return base, normal_rows(height, 1.25), orm


def main():
    for output in OUTPUTS:
        output.mkdir(parents=True, exist_ok=True)
        for name, maps in (("burlap", burlap()), ("road-repair", road_repair())):
            for suffix, rows in zip(("_basecolor.png", "_normal.png", "_orm.png"), maps):
                destination = output / (name + suffix)
                png(destination, rows)
                print(destination)


if __name__ == "__main__":
    main()
