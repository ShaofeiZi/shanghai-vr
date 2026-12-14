#!/usr/bin/env python3
"""Generate detailed weathered skin/face and fingerless tactical leather glove PBR maps
for close-up first-person hands and realistic soldier/officer heads.
"""
from pathlib import Path
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

ROOT = Path(__file__).resolve().parents[1]
OUTS = (
    ROOT / "unity-project" / "Assets" / "ShanghaiVR" / "Textures" / "characters",
    ROOT / "assets" / "textures" / "characters",
)


def fbm(size: int, seed: int, min_freq: int = 4, octaves: int = 5) -> np.ndarray:
    rng = np.random.default_rng(seed)
    acc = np.zeros((size, size), dtype=np.float32)
    amp, total = 1.0, 0.0
    coords = np.arange(size, dtype=np.float32)
    for o in range(octaves):
        freq = min(size // 2, min_freq * (2 ** o))
        grid = rng.random((freq, freq), dtype=np.float32)
        pos = (coords / size) * freq
        i0 = np.floor(pos).astype(np.int32) % freq
        i1 = (i0 + 1) % freq
        f = pos - np.floor(pos)
        f = f * f * (3.0 - 2.0 * f)
        c00 = grid[i0[:, None], i0[None, :]]
        c10 = grid[i0[:, None], i1[None, :]]
        c01 = grid[i1[:, None], i0[None, :]]
        c11 = grid[i1[:, None], i1[None, :]]
        acc += ((c00 * (1 - f[None, :]) + c10 * f[None, :]) * (1 - f[:, None]) +
                (c01 * (1 - f[None, :]) + c11 * f[None, :]) * f[:, None]) * amp
        total += amp
        amp *= 0.52
    return acc / total


def to_normal(h: np.ndarray, strength: float = 2.4) -> np.ndarray:
    dx = (np.roll(h, -1, axis=1) - np.roll(h, 1, axis=1)) * strength
    dy = (np.roll(h, -1, axis=0) - np.roll(h, 1, axis=0)) * strength
    nx, ny, nz = -dx, dy, np.ones_like(h)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    return np.clip(np.stack([nx * inv * 0.5 + 0.5, ny * inv * 0.5 + 0.5, nz * inv * 0.5 + 0.5], axis=2) * 255, 0, 255).astype(np.uint8)


def save_set(name: str, rgb: np.ndarray, height: np.ndarray, ao: np.ndarray, rough: np.ndarray, metal: np.ndarray, nstr: float):
    b_u8 = np.clip(rgb * 255, 0, 255).astype(np.uint8)
    n_u8 = to_normal(height, nstr)
    o_u8 = np.clip(np.stack([ao, rough, metal], axis=2) * 255, 0, 255).astype(np.uint8)
    for out in OUTS:
        out.mkdir(parents=True, exist_ok=True)
        Image.fromarray(b_u8, "RGB").save(out / f"{name}_basecolor.png", optimize=True)
        Image.fromarray(n_u8, "RGB").save(out / f"{name}_normal.png", optimize=True)
        Image.fromarray(o_u8, "RGB").save(out / f"{name}_orm.png", optimize=True)
    print(f"OK char PBR: {name}")


def build_weathered_skin():
    s = 512
    n_macro = fbm(s, 301, 4, 5)
    n_pores = fbm(s, 302, 24, 4)
    n_grime = fbm(s, 303, 3, 4)
    # Natural warm East-Asian skin tone with subtle battle dust, sweat sheen & knuckle warmth
    base = np.array([0.66, 0.50, 0.39], dtype=np.float32)[None, None, :]
    col = base * (0.88 + n_macro[..., None] * 0.20)
    col += (n_pores[..., None] - 0.5) * 0.045
    # Subtle soot/battle grime patches
    grime = np.clip((n_grime - 0.54) * 2.2, 0.0, 0.45)
    col = col * (1.0 - grime[..., None] * 0.42) + np.array([0.20, 0.18, 0.16]) * (grime[..., None] * 0.42)
    h = 0.5 + n_pores * 0.35 + n_macro * 0.15
    ao = np.clip(0.84 + n_pores * 0.16 - grime * 0.18, 0.55, 1.0)
    rough = np.clip(0.62 + grime * 0.25 + (n_pores - 0.5) * 0.12, 0.44, 0.90)
    metal = np.zeros((s, s), dtype=np.float32)
    save_set("battle-skin", col, h, ao, rough, metal, 1.8)


def build_combat_glove():
    s = 512
    n_grain = fbm(s, 401, 12, 5)
    n_wear = fbm(s, 402, 4, 5)
    y = np.arange(s, dtype=np.float32)[:, None] / s
    # Subtle leather crease folds across knuckles
    creases = np.sin(y * np.pi * 10.0 + n_wear * 3.0) * 0.5 + 0.5
    base = np.array([0.24, 0.17, 0.12], dtype=np.float32)[None, None, :]
    worn = np.array([0.38, 0.29, 0.21], dtype=np.float32)[None, None, :]
    wear_m = np.clip((n_wear - 0.52) * 2.4, 0.0, 0.72)
    col = base * (1.0 - wear_m[..., None]) + worn * wear_m[..., None]
    col *= (0.85 + n_grain[..., None] * 0.28)
    h = 0.52 + creases * 0.22 + n_grain * 0.26
    ao = np.clip(0.68 + creases * 0.26, 0.45, 1.0)
    rough = np.clip(0.58 - wear_m * 0.18 + (n_grain - 0.5) * 0.16, 0.34, 0.84)
    metal = np.zeros((s, s), dtype=np.float32)
    save_set("combat-glove", col, h, ao, rough, metal, 2.8)


def build_bandage_cloth():
    s = 512
    y = np.arange(s, dtype=np.float32)[:, None]
    x = np.arange(s, dtype=np.float32)[None, :]
    weave = (np.sin(x * 1.4) ** 2 * 0.5 + np.sin(y * 1.4) ** 2 * 0.5)
    n_dirt = fbm(s, 501, 4, 5)
    base = np.array([0.74, 0.69, 0.58], dtype=np.float32)[None, None, :]
    dirt = np.clip((n_dirt - 0.42) * 2.1, 0.0, 0.75)
    col = base * (0.86 + weave[..., None] * 0.20) * (1.0 - dirt[..., None] * 0.45)
    h = 0.5 + weave * 0.35 + n_dirt * 0.15
    ao = np.clip(0.75 + weave * 0.25 - dirt * 0.15, 0.45, 1.0)
    rough = np.clip(0.90 + (1.0 - weave) * 0.08, 0.80, 0.99)
    metal = np.zeros((s, s), dtype=np.float32)
    save_set("wrist-bandage", col, h, ao, rough, metal, 2.2)


def main():
    build_weathered_skin()
    build_combat_glove()
    build_bandage_cloth()


if __name__ == "__main__":
    main()
