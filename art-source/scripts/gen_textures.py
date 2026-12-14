#!/usr/bin/env python3
"""
Procedural PBR texture & Radiance HDR generator for Shanghai 1937 VR.
Generates seamless sRGB BaseColor, OpenGL Normal, and ORM (R=AO, G=Roughness, B=Metalness) maps,
plus shop sign atlas and overcast-street.hdr environment map.
"""
import os
import struct
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

BASE = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TEX_DIR = os.path.join(BASE, "assets", "textures")
HDR_DIR = os.path.join(BASE, "assets", "lighting")
FONT_SERIF = "/usr/share/fonts/opentype/noto/NotoSerifCJK-Bold.ttc"


def periodic_noise(h, w, gh, gw, seed=0):
    """Seamless bilinear value noise on a (gh x gw) periodic grid."""
    rng = np.random.default_rng(seed)
    grid = rng.random((gh, gw), dtype=np.float32)
    y = np.linspace(0, gh, h, endpoint=False, dtype=np.float32)
    x = np.linspace(0, gw, w, endpoint=False, dtype=np.float32)
    yi = np.floor(y).astype(np.int32)
    xi = np.floor(x).astype(np.int32)
    yf = y - yi
    xf = x - xi
    # Smoothstep
    yf = yf * yf * (3.0 - 2.0 * yf)
    xf = xf * xf * (3.0 - 2.0 * xf)
    y0 = yi % gh
    y1 = (yi + 1) % gh
    x0 = xi % gw
    x1 = (xi + 1) % gw
    v00 = grid[np.ix_(y0, x0)]
    v10 = grid[np.ix_(y1, x0)]
    v01 = grid[np.ix_(y0, x1)]
    v11 = grid[np.ix_(y1, x1)]
    top = v00 * (1 - xf[None, :]) + v01 * xf[None, :]
    bot = v10 * (1 - xf[None, :]) + v11 * xf[None, :]
    return top * (1 - yf[:, None]) + bot * yf[:, None]


def fbm(h, w, octaves=((4, 0.5), (8, 0.25), (16, 0.14), (32, 0.08), (64, 0.03)), seed=42):
    out = np.zeros((h, w), dtype=np.float32)
    norm = 0.0
    for idx, (freq, amp) in enumerate(octaves):
        out += amp * periodic_noise(h, w, freq, freq, seed=seed + idx * 97)
        norm += amp
    return out / max(norm, 1e-6)


def height_to_normal(height, strength=3.0):
    """Convert seamless heightmap [0,1] to OpenGL tangent-space normal RGB uint8."""
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    # OpenGL normal: +X right, +Y up (image y goes down, so +dy points up-slope)
    nx = -dx
    ny = dy
    nz = np.ones_like(height)
    length = np.sqrt(nx * nx + ny * ny + nz * nz) + 1e-6
    nx /= length
    ny /= length
    nz /= length
    rgb = np.stack([(nx * 0.5 + 0.5), (ny * 0.5 + 0.5), (nz * 0.5 + 0.5)], axis=-1)
    return np.clip(rgb * 255.0, 0, 255).astype(np.uint8)


def save_pbr(subdir, name, basecolor, height, ao, roughness, metalness, normal_strength=4.0):
    out_dir = os.path.join(TEX_DIR, subdir)
    os.makedirs(out_dir, exist_ok=True)
    bc = np.clip(basecolor * 255.0, 0, 255).astype(np.uint8)
    Image.fromarray(bc, mode="RGB").save(os.path.join(out_dir, f"{name}_basecolor.png"), optimize=True)
    nrm = height_to_normal(height, strength=normal_strength)
    Image.fromarray(nrm, mode="RGB").save(os.path.join(out_dir, f"{name}_normal.png"), optimize=True)
    orm = np.stack([
        np.clip(ao * 255.0, 0, 255),
        np.clip(roughness * 255.0, 0, 255),
        np.clip(metalness * 255.0, 0, 255),
    ], axis=-1).astype(np.uint8)
    Image.fromarray(orm, mode="RGB").save(os.path.join(out_dir, f"{name}_orm.png"), optimize=True)
    print(f"  [PBR] {subdir}/{name}")


def gen_brick(name, base_rgb, var_rgb, mortar_rgb, rows=16, cols=8, seed=10, damp=0.18, size=512):
    H = W = size
    y = np.arange(H, dtype=np.float32) / H
    x = np.arange(W, dtype=np.float32) / W
    yy, xx = np.meshgrid(y, x, indexing="ij")

    row_f = yy * rows
    row_i = np.floor(row_f).astype(np.int32)
    row_frac = row_f - row_i
    col_f = xx * cols + (row_i % 2) * 0.5
    col_i = np.floor(col_f).astype(np.int32) % cols
    col_frac = col_f - np.floor(col_f)

    # Slight organic mortar wobble
    wob = (fbm(H, W, ((8, 0.5), (24, 0.5)), seed=seed + 1) - 0.5) * 0.035
    mortar_y = 0.085
    mortar_x = 0.042
    in_y = np.clip(np.minimum(row_frac + wob, 1.0 - row_frac - wob) / mortar_y, 0.0, 1.0)
    in_x = np.clip(np.minimum(col_frac + wob * 0.5, 1.0 - col_frac - wob * 0.5) / mortar_x, 0.0, 1.0)
    brick_mask = np.minimum(in_y, in_x)
    brick_mask = brick_mask * brick_mask * (3.0 - 2.0 * brick_mask)

    rng = np.random.default_rng(seed)
    brick_rand = rng.random((rows, cols), dtype=np.float32)
    brick_tint = brick_rand[row_i % rows, col_i]

    grain = fbm(H, W, ((8, 0.2), (24, 0.35), (64, 0.3), (128, 0.15)), seed=seed + 7)
    weather = fbm(H, W, ((4, 0.6), (12, 0.4)), seed=seed + 23)
    streaks = fbm(H, W, ((4, 0.3), (16, 0.7)), seed=seed + 31)
    # Subtle vertical rain streaks
    streaks = 0.6 * streaks + 0.4 * periodic_noise(H, W, 3, 24, seed=seed + 41)

    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        b_col = base_rgb[c] + (brick_tint - 0.5) * var_rgb[c] + (grain - 0.5) * 0.08
        m_col = mortar_rgb[c] + (grain - 0.5) * 0.05
        col = m_col * (1.0 - brick_mask) + b_col * brick_mask
        # Subtle dampness & moss/soot patches near mortar & streaks
        col *= 1.0 - damp * (1.0 - weather) * 0.38 - 0.10 * (1.0 - streaks)
        bc[:, :, c] = col

    height = brick_mask * (0.65 + 0.25 * grain + 0.1 * brick_tint) + (1.0 - brick_mask) * (0.2 + 0.12 * grain)
    ao = 0.58 + 0.42 * brick_mask - 0.12 * (1.0 - grain) * (1.0 - brick_mask)
    rough = 0.86 - 0.14 * brick_mask + 0.08 * (grain - 0.5) - damp * 0.18 * (1.0 - weather)
    metal = np.zeros((H, W), dtype=np.float32)
    save_pbr("environment", name, bc, height, ao, np.clip(rough, 0.45, 0.96), metal, normal_strength=7.5)


def gen_plaster(size=512):
    H = W = size
    n1 = fbm(H, W, ((4, 0.45), (12, 0.3), (32, 0.15), (96, 0.1)), seed=101)
    streak = periodic_noise(H, W, 2, 20, seed=105) * 0.6 + periodic_noise(H, W, 6, 48, seed=109) * 0.4
    base = np.array([0.56, 0.54, 0.49], dtype=np.float32)
    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        bc[:, :, c] = base[c] * (0.84 + 0.26 * n1) - 0.08 * (1.0 - streak)
    # Fine plaster cracks
    cr = np.abs(fbm(H, W, ((8, 0.5), (24, 0.5)), seed=113) - 0.5)
    crack = np.clip((0.018 - cr) / 0.018, 0.0, 1.0)
    bc *= (1.0 - 0.28 * crack[:, :, None])
    height = 0.6 * n1 - 0.25 * crack
    ao = 0.88 - 0.35 * crack - 0.1 * (1.0 - n1)
    rough = 0.84 + 0.1 * (n1 - 0.5) - 0.12 * (1.0 - streak)
    save_pbr("environment", "aged-plaster", bc, height, ao, np.clip(rough, 0.55, 0.96), np.zeros((H, W)), 4.0)


def gen_stone_trim(size=512):
    H = W = size
    n = fbm(H, W, ((4, 0.35), (16, 0.35), (48, 0.2), (128, 0.1)), seed=131)
    speck = periodic_noise(H, W, 96, 96, seed=133)
    # Horizontal ashlar joints
    y = np.arange(H, dtype=np.float32) / H
    yy = np.broadcast_to(y[:, None], (H, W))
    seam = np.minimum(np.mod(yy * 4.0, 1.0), 1.0 - np.mod(yy * 4.0, 1.0))
    seam_m = np.clip(seam / 0.025, 0.0, 1.0)
    base = np.array([0.48, 0.47, 0.44], dtype=np.float32)
    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        bc[:, :, c] = (base[c] + (n - 0.5) * 0.12 + (speck - 0.5) * 0.05) * (0.72 + 0.28 * seam_m)
    height = (0.5 + 0.3 * n + 0.1 * speck) * seam_m
    ao = 0.68 + 0.32 * seam_m
    rough = 0.72 + 0.15 * (1.0 - n)
    save_pbr("environment", "stone-trim", bc, height, ao, np.clip(rough, 0.5, 0.92), np.zeros((H, W)), 5.0)


def gen_roof_tile(size=512):
    H = W = size
    y = np.arange(H, dtype=np.float32) / H
    x = np.arange(W, dtype=np.float32) / W
    yy, xx = np.meshgrid(y, x, indexing="ij")
    cols = 14.0
    rows = 12.0
    wave = 0.5 + 0.5 * np.cos(xx * cols * 2.0 * np.pi)
    step = np.mod(yy * rows, 1.0)
    row_i = np.floor(yy * rows).astype(np.int32)
    col_i = np.floor(xx * cols).astype(np.int32)
    rng = np.random.default_rng(151)
    tile_v = rng.random((12, 14), dtype=np.float32)[row_i % 12, col_i % 14]
    n = fbm(H, W, ((8, 0.4), (32, 0.4), (96, 0.2)), seed=155)
    # Overlap shadow under each row
    lip = np.clip(step / 0.12, 0.0, 1.0)
    height = 0.45 * wave + 0.4 * step * lip + 0.15 * n
    base = np.array([0.23, 0.25, 0.27], dtype=np.float32)
    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        bc[:, :, c] = (base[c] + (tile_v - 0.5) * 0.06 + (n - 0.5) * 0.05) * (0.65 + 0.35 * lip)
    ao = (0.55 + 0.45 * wave) * (0.6 + 0.4 * lip)
    rough = 0.68 - 0.14 * (1.0 - n)
    save_pbr("environment", "roof-tile", bc, height, ao, np.clip(rough, 0.45, 0.88), np.zeros((H, W)), 8.0)


def gen_wet_cobble(size=512):
    """Rain-slicked 1930s Shanghai granite sett/cobblestone road with realistic puddles."""
    H = W = size
    y = np.arange(H, dtype=np.float32) / H
    x = np.arange(W, dtype=np.float32) / W
    yy, xx = np.meshgrid(y, x, indexing="ij")
    rows, cols = 18, 12
    row_f = yy * rows
    row_i = np.floor(row_f).astype(np.int32)
    row_frac = row_f - row_i
    col_f = xx * cols + (row_i % 2) * 0.5
    col_i = np.floor(col_f).astype(np.int32) % cols
    col_frac = col_f - np.floor(col_f)

    wob = (fbm(H, W, ((8, 0.5), (24, 0.5)), seed=201) - 0.5) * 0.06
    in_y = np.clip(np.minimum(row_frac + wob, 1.0 - row_frac - wob) / 0.12, 0.0, 1.0)
    in_x = np.clip(np.minimum(col_frac + wob, 1.0 - col_frac - wob) / 0.09, 0.0, 1.0)
    stone_m = np.minimum(in_y, in_x)
    stone_m = stone_m * stone_m * (3.0 - 2.0 * stone_m)

    rng = np.random.default_rng(202)
    sv = rng.random((rows, cols), dtype=np.float32)[row_i % rows, col_i]
    grain = fbm(H, W, ((12, 0.35), (40, 0.4), (96, 0.25)), seed=205)

    # Large-scale puddle map (low-frequency basins where rainwater collects)
    puddle_n = fbm(H, W, ((2, 0.55), (4, 0.3), (8, 0.15)), seed=211)
    puddle = np.clip((0.46 - puddle_n) / 0.14, 0.0, 1.0)
    puddle = puddle * puddle * (3.0 - 2.0 * puddle)

    # Wet stone is darker, puddles flatten height & drop roughness dramatically
    base = np.array([0.27, 0.28, 0.29], dtype=np.float32)
    grout = np.array([0.13, 0.14, 0.14], dtype=np.float32)
    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        s_col = base[c] + (sv - 0.5) * 0.09 + (grain - 0.5) * 0.05
        col = grout[c] * (1.0 - stone_m) + s_col * stone_m
        # Wet darkening around and inside puddles
        col *= (1.0 - 0.42 * puddle - 0.15 * (1.0 - puddle_n))
        bc[:, :, c] = col

    raw_h = stone_m * (0.72 + 0.18 * grain + 0.1 * sv) + (1.0 - stone_m) * 0.22
    # Puddle water surface flattens normal
    height = raw_h * (1.0 - 0.88 * puddle) + 0.5 * 0.88 * puddle
    ao = 0.52 + 0.48 * stone_m
    ao = ao * (1.0 - 0.35 * puddle) + 0.85 * 0.35 * puddle
    # Roughness: puddles ~0.07 (mirror-like wet reflection), damp stones ~0.38-0.62
    rough = (0.58 - 0.12 * stone_m + 0.12 * (grain - 0.5)) * (1.0 - puddle) + 0.07 * puddle
    metal = np.zeros((H, W), dtype=np.float32)
    save_pbr("environment", "wet-cobble", bc, height, ao, np.clip(rough, 0.05, 0.82), metal, normal_strength=7.0)


def gen_sidewalk(size=512):
    H = W = size
    y = np.arange(H, dtype=np.float32) / H
    x = np.arange(W, dtype=np.float32) / W
    yy, xx = np.meshgrid(y, x, indexing="ij")
    rows, cols = 6, 4
    rf = np.mod(yy * rows, 1.0)
    cf = np.mod(xx * cols, 1.0)
    seam = np.minimum(np.minimum(rf, 1.0 - rf), np.minimum(cf, 1.0 - cf))
    m = np.clip(seam / 0.035, 0.0, 1.0)
    n = fbm(H, W, ((4, 0.4), (16, 0.35), (64, 0.25)), seed=231)
    wet = np.clip((0.45 - fbm(H, W, ((3, 0.6), (8, 0.4)), seed=233)) / 0.2, 0.0, 1.0)
    base = np.array([0.41, 0.40, 0.37], dtype=np.float32)
    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        bc[:, :, c] = (base[c] + (n - 0.5) * 0.09) * (0.68 + 0.32 * m) * (1.0 - 0.28 * wet)
    height = (0.6 + 0.25 * n) * m
    ao = 0.62 + 0.38 * m
    rough = 0.68 * (1.0 - 0.55 * wet) + 0.14 * wet
    save_pbr("environment", "sidewalk-slab", bc, height, ao, np.clip(rough, 0.14, 0.88), np.zeros((H, W)), 5.5)


def gen_wood(subdir, name, base_rgb, dark_rgb, planks=6, seed=301, rough_base=0.72, size=512):
    H = W = size
    y = np.arange(H, dtype=np.float32) / H
    x = np.arange(W, dtype=np.float32) / W
    yy, xx = np.meshgrid(y, x, indexing="ij")
    # Stretched wood grain along X
    grain = (
        0.55 * periodic_noise(H, W, 48, 6, seed=seed)
        + 0.30 * periodic_noise(H, W, 96, 12, seed=seed + 1)
        + 0.15 * periodic_noise(H, W, 192, 24, seed=seed + 2)
    )
    rings = 0.5 + 0.5 * np.sin((yy * 28.0 + grain * 4.5) * np.pi)
    grain_mix = 0.55 * grain + 0.45 * rings

    if planks > 0:
        pf = yy * planks
        pi = np.floor(pf).astype(np.int32)
        pfrac = pf - pi
        seam = np.minimum(pfrac, 1.0 - pfrac)
        pmask = np.clip(seam / 0.032, 0.0, 1.0)
        rng = np.random.default_rng(seed + 10)
        pvar = rng.random(planks, dtype=np.float32)[pi % planks]
    else:
        pmask = np.ones((H, W), dtype=np.float32)
        pvar = np.full((H, W), 0.5, dtype=np.float32)

    dirt = fbm(H, W, ((4, 0.5), (16, 0.5)), seed=seed + 20)
    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        col = dark_rgb[c] * (1.0 - grain_mix) + base_rgb[c] * grain_mix
        col *= (0.88 + 0.24 * pvar) * (0.85 + 0.2 * dirt) * (0.45 + 0.55 * pmask)
        bc[:, :, c] = col
    height = (0.55 + 0.3 * grain_mix) * pmask
    ao = (0.75 + 0.25 * grain_mix) * (0.45 + 0.55 * pmask)
    rough = rough_base + (0.5 - grain_mix) * 0.14 + (1.0 - dirt) * 0.08
    save_pbr(subdir, name, bc, height, ao, np.clip(rough, 0.28, 0.94), np.zeros((H, W)), 4.5)


def gen_metal(subdir, name, base_rgb, metal_val=0.86, rough_base=0.34, wear=0.25, seed=401, size=512):
    H = W = size
    brush = 0.6 * periodic_noise(H, W, 16, 128, seed=seed) + 0.4 * periodic_noise(H, W, 64, 192, seed=seed + 1)
    mottle = fbm(H, W, ((4, 0.4), (16, 0.35), (48, 0.25)), seed=seed + 2)
    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        bc[:, :, c] = base_rgb[c] * (0.82 + 0.26 * mottle + 0.12 * (brush - 0.5))
    height = 0.5 * brush + 0.5 * mottle
    ao = 0.85 + 0.15 * mottle
    rough = rough_base + (0.5 - mottle) * wear + (brush - 0.5) * 0.08
    metal = np.clip(metal_val - (1.0 - mottle) * 0.18, 0.2, 0.98)
    save_pbr(subdir, name, bc, height, ao, np.clip(rough, 0.16, 0.75), metal, 2.2)


def gen_fabric(subdir, name, base_rgb, seed=501, size=512):
    H = W = size
    y = np.arange(H, dtype=np.float32)
    x = np.arange(W, dtype=np.float32)
    yy, xx = np.meshgrid(y, x, indexing="ij")
    weave = 0.5 + 0.25 * np.sin(xx * np.pi * 0.9) + 0.25 * np.sin(yy * np.pi * 0.9)
    fold = fbm(H, W, ((3, 0.55), (8, 0.3), (24, 0.15)), seed=seed)
    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        bc[:, :, c] = base_rgb[c] * (0.82 + 0.28 * fold) * (0.94 + 0.08 * weave)
    height = 0.65 * fold + 0.35 * weave
    ao = 0.72 + 0.28 * fold
    rough = 0.88 + 0.08 * (1.0 - fold)
    save_pbr(subdir, name, bc, height, ao, np.clip(rough, 0.72, 0.98), np.zeros((H, W)), 3.5)


def gen_leather(subdir, name, base_rgb, seed=601, rough_base=0.46, size=512):
    H = W = size
    pebble = periodic_noise(H, W, 80, 80, seed=seed) * 0.65 + periodic_noise(H, W, 160, 160, seed=seed + 1) * 0.35
    wear = fbm(H, W, ((4, 0.5), (16, 0.5)), seed=seed + 2)
    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        bc[:, :, c] = base_rgb[c] * (0.85 + 0.25 * wear) * (0.9 + 0.16 * pebble)
    height = 0.7 * pebble + 0.3 * wear
    ao = 0.75 + 0.25 * pebble
    rough = rough_base + (0.5 - pebble) * 0.14 + (0.5 - wear) * 0.1
    save_pbr(subdir, name, bc, height, ao, np.clip(rough, 0.25, 0.78), np.zeros((H, W)), 4.5)


def gen_car_paint(size=512):
    H = W = size
    n = fbm(H, W, ((4, 0.5), (16, 0.3), (48, 0.2)), seed=701)
    # Deep 1930s racing/forest dark green-blue lacquer with subtle dust
    base = np.array([0.07, 0.12, 0.11], dtype=np.float32)
    bc = np.zeros((H, W, 3), dtype=np.float32)
    for c in range(3):
        bc[:, :, c] = base[c] * (0.88 + 0.22 * n)
    height = 0.5 + 0.08 * n
    ao = np.full((H, W), 0.95, dtype=np.float32)
    rough = 0.16 + 0.14 * (1.0 - n)
    metal = np.full((H, W), 0.35, dtype=np.float32)
    save_pbr("props", "car-paint", bc, height, ao, rough, metal, 0.8)


def gen_shop_signs_atlas():
    """High-res weathered 1930s Shanghai shop signs atlas (4x2 grid in 2048x1024)."""
    W, H = 2048, 1024
    img = Image.new("RGB", (W, H), (30, 32, 30))
    draw = ImageDraw.Draw(img)
    signs = [
        ("永安百货", (28, 42, 36), (222, 194, 132), (178, 146, 86)),
        ("同春药房", (64, 29, 25), (232, 206, 146), (186, 152, 88)),
        ("上海商行", (24, 32, 42), (228, 212, 168), (166, 148, 104)),
        ("德兴茶馆", (52, 36, 26), (234, 206, 142), (184, 148, 86)),
        ("顺昌布庄", (32, 46, 44), (228, 212, 170), (170, 150, 102)),
        ("四海照相", (26, 36, 38), (236, 208, 144), (192, 158, 92)),
        ("永 安 里", (30, 38, 34), (236, 214, 162), (186, 160, 104)),
        ("亨得利钟表", (48, 30, 28), (232, 204, 140), (182, 148, 86)),
    ]
    font_big = ImageFont.truetype(FONT_SERIF, 118)
    font_sm = ImageFont.truetype(FONT_SERIF, 96)
    cw, ch = W // 2, H // 4
    for idx, (text, bg, fg, border) in enumerate(signs):
        col = idx % 2
        row = idx // 2
        x0, y0 = col * cw, row * ch
        draw.rectangle([x0, y0, x0 + cw - 1, y0 + ch - 1], fill=bg)
        # Double carved vintage wooden border
        draw.rectangle([x0 + 18, y0 + 18, x0 + cw - 19, y0 + ch - 19], outline=border, width=6)
        draw.rectangle([x0 + 30, y0 + 30, x0 + cw - 31, y0 + ch - 31], outline=border, width=2)
        font = font_sm if len(text) >= 5 else font_big
        bbox = draw.textbbox((0, 0), text, font=font)
        tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
        tx = x0 + (cw - tw) // 2 - bbox[0]
        ty = y0 + (ch - th) // 2 - bbox[1]
        # Subtle carved drop shadow
        draw.text((tx + 3, ty + 4), text, font=font, fill=(12, 12, 12))
        draw.text((tx, ty), text, font=font, fill=fg)

    # Add realistic wood grain + rain weathering
    arr = np.asarray(img, dtype=np.float32) / 255.0
    n = fbm(H, W, ((6, 0.4), (24, 0.35), (64, 0.25)), seed=808)
    grain = periodic_noise(H, W, 64, 8, seed=809)
    arr *= (0.86 + 0.18 * n[:, :, None]) * (0.94 + 0.1 * grain[:, :, None])
    out_dir = os.path.join(TEX_DIR, "props")
    os.makedirs(out_dir, exist_ok=True)
    Image.fromarray(np.clip(arr * 255, 0, 255).astype(np.uint8)).save(
        os.path.join(out_dir, "shop-signs_basecolor.png"), optimize=True
    )
    height = 0.55 * n + 0.45 * grain
    ao = 0.85 + 0.15 * n
    rough = 0.62 + 0.2 * (1.0 - n)
    Image.fromarray(height_to_normal(height, 2.5)).save(os.path.join(out_dir, "shop-signs_normal.png"), optimize=True)
    orm = np.stack([ao * 255, rough * 255, np.full((H, W), 20.0)], axis=-1).astype(np.uint8)
    Image.fromarray(orm).save(os.path.join(out_dir, "shop-signs_orm.png"), optimize=True)
    print("  [PBR] props/shop-signs (2048x1024 atlas)")


def write_rgbe_hdr(path, rgb_float):
    """Write float32 RGB (H, W, 3) image to Radiance RGBE .hdr format."""
    H, W, _ = rgb_float.shape
    os.makedirs(os.path.dirname(path), exist_ok=True)
    rgb = np.maximum(rgb_float, 0.0)
    max_v = np.max(rgb, axis=-1)
    mantissa, exp = np.frexp(max_v)
    scale = np.where(max_v > 1e-32, mantissa * 256.0 / np.maximum(max_v, 1e-32), 0.0)
    rgbe = np.zeros((H, W, 4), dtype=np.uint8)
    rgbe[:, :, 0] = np.clip(rgb[:, :, 0] * scale, 0, 255).astype(np.uint8)
    rgbe[:, :, 1] = np.clip(rgb[:, :, 1] * scale, 0, 255).astype(np.uint8)
    rgbe[:, :, 2] = np.clip(rgb[:, :, 2] * scale, 0, 255).astype(np.uint8)
    rgbe[:, :, 3] = np.where(max_v > 1e-32, np.clip(exp + 128, 0, 255), 0).astype(np.uint8)
    with open(path, "wb") as f:
        f.write(b"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n")
        f.write(f"-Y {H} +X {W}\n".encode("ascii"))
        f.write(rgbe.tobytes())


def gen_overcast_hdr():
    """Generate 1930s rain-after-overcast Shanghai sky + street bounce HDRI."""
    W, H = 512, 256
    u = np.linspace(0, 1, W, endpoint=False, dtype=np.float32)
    v = np.linspace(0, 1, H, endpoint=False, dtype=np.float32)
    vv, uu = np.meshgrid(v, u, indexing="ij")
    theta = vv * np.pi          # 0 = zenith, pi/2 = horizon, pi = nadir
    phi = uu * 2.0 * np.pi      # azimuth
    elev = np.cos(theta)        # +1 zenith, 0 horizon, -1 nadir

    clouds = fbm(H, W, ((4, 0.5), (10, 0.3), (24, 0.2)), seed=909)
    rgb = np.zeros((H, W, 3), dtype=np.float32)

    # Upper hemisphere: cool overcast slate-blue sky with soft cloud break
    sky_t = np.clip(elev, 0.0, 1.0)
    zenith = np.array([0.52, 0.60, 0.67], dtype=np.float32) * 1.95
    horizon = np.array([0.74, 0.77, 0.76], dtype=np.float32) * 1.45
    cloud_mod = 0.78 + 0.44 * clouds
    for c in range(3):
        sky = (horizon[c] * (1.0 - sky_t ** 0.65) + zenith[c] * (sky_t ** 0.65)) * cloud_mod
        rgb[:, :, c] = np.where(elev >= 0.0, sky, 0.0)

    # Soft diffused sun patch breaking through clouds at upper-left
    sx, sy, sz = -0.45, 0.72, 0.53
    dx = np.sin(theta) * np.cos(phi)
    dy = np.cos(theta)
    dz = np.sin(theta) * np.sin(phi)
    dot = np.clip(dx * sx + dy * sy + dz * sz, 0.0, 1.0)
    sun_glow = (dot ** 14) * 2.6 + (dot ** 4) * 0.45
    rgb[:, :, 0] += sun_glow * 1.05
    rgb[:, :, 1] += sun_glow * 0.98
    rgb[:, :, 2] += sun_glow * 0.88

    # Building silhouette band near horizon (0 < elev < 0.24) for realistic reflections
    bldg_h = 0.14 + 0.09 * periodic_noise(H, W, 2, 24, seed=915)
    bldg_mask = np.clip((bldg_h - elev) / 0.03, 0.0, 1.0) * (elev >= -0.02)
    bldg_col = np.array([0.16, 0.18, 0.18], dtype=np.float32)
    for c in range(3):
        rgb[:, :, c] = rgb[:, :, c] * (1.0 - 0.78 * bldg_mask) + bldg_col[c] * 0.78 * bldg_mask

    # Warm shop-lamp accents along the street horizon for metallic/wet highlights
    for az in [0.4, 1.1, 2.2, 3.6, 4.9, 5.7]:
        dphi = np.angle(np.exp(1j * (phi - az)))
        lamp = np.exp(-((dphi / 0.08) ** 2 + ((elev - 0.04) / 0.045) ** 2))
        rgb[:, :, 0] += lamp * 2.2
        rgb[:, :, 1] += lamp * 1.45
        rgb[:, :, 2] += lamp * 0.65

    # Lower hemisphere: wet dark cobblestone bounce
    gnd_t = np.clip(-elev, 0.0, 1.0)
    gnd_col = np.array([0.14, 0.15, 0.16], dtype=np.float32)
    for c in range(3):
        gnd = gnd_col[c] * (1.15 - 0.45 * gnd_t) * (0.85 + 0.3 * clouds)
        rgb[:, :, c] = np.where(elev < 0.0, gnd, rgb[:, :, c])

    out_path = os.path.join(HDR_DIR, "overcast-street.hdr")
    write_rgbe_hdr(out_path, rgb)
    print(f"  [HDR] lighting/overcast-street.hdr ({os.path.getsize(out_path) // 1024} KB)")


def main():
    print("Generating PBR textures & HDR environment...")
    # Environment
    gen_brick("shanghai-grey-brick", [0.38, 0.40, 0.41], [0.10, 0.10, 0.09], [0.50, 0.49, 0.46], seed=11, damp=0.22)
    gen_brick("shanghai-red-brick", [0.44, 0.25, 0.21], [0.12, 0.08, 0.06], [0.47, 0.45, 0.41], seed=21, damp=0.18)
    gen_plaster()
    gen_stone_trim()
    gen_roof_tile()
    gen_wood("environment", "wood-shutter", [0.22, 0.17, 0.13], [0.11, 0.08, 0.06], planks=10, seed=305, rough_base=0.68)
    gen_wet_cobble()
    gen_sidewalk()
    # Characters
    gen_fabric("characters", "soldier-uniform", [0.36, 0.38, 0.28], seed=501)
    gen_fabric("characters", "officer-uniform", [0.22, 0.24, 0.21], seed=511)
    gen_leather("characters", "leather-boots", [0.16, 0.12, 0.09], seed=601, rough_base=0.42)
    gen_metal("characters", "helmet-metal", [0.26, 0.29, 0.25], metal_val=0.45, rough_base=0.48, wear=0.22, seed=405)
    # Items
    gen_metal("items", "gun-steel", [0.20, 0.22, 0.24], metal_val=0.88, rough_base=0.32, wear=0.24, seed=411)
    gen_wood("items", "walnut-wood", [0.38, 0.22, 0.12], [0.20, 0.10, 0.05], planks=0, seed=315, rough_base=0.46)
    gen_leather("items", "camera-leather", [0.10, 0.10, 0.11], seed=611, rough_base=0.48)
    gen_metal("items", "aged-brass", [0.76, 0.60, 0.30], metal_val=0.90, rough_base=0.28, wear=0.20, seed=421)
    # Props
    gen_wood("props", "crate-wood", [0.46, 0.34, 0.21], [0.28, 0.19, 0.11], planks=6, seed=325, rough_base=0.78)
    gen_car_paint()
    gen_metal("props", "cast-iron", [0.15, 0.16, 0.17], metal_val=0.78, rough_base=0.45, wear=0.25, seed=431)
    gen_shop_signs_atlas()
    gen_overcast_hdr()
    print("All textures & HDR generated.")


if __name__ == "__main__":
    main()
