#!/usr/bin/env python3
"""Generate 1024x1024 weathered wartime 1937 Shanghai PBR textures and decals/VFX maps.

Follows the project's glTFast PBR channel contract:
  - *_basecolor.png : sRGB weathered albedo (deliberately restrained/low-sat for ACES)
  - *_normal.png    : OpenGL tangent-space normal map (+Y up)
  - *_orm.png       : R = AO, G = Roughness, B = Metallic
  - decals/*.png & vfx/*.png : RGBA alpha textures for Stereo-safe WarAtmosphereUnlit
"""
from pathlib import Path
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

ROOT = Path(__file__).resolve().parents[1]
OUT_ROOTS = (
    ROOT / "unity-project" / "Assets" / "ShanghaiVR" / "Textures",
    ROOT / "assets" / "textures",
)
SIZE = 1024


def tileable_fbm(size: int, seed: int, min_freq: int = 4, octaves: int = 6, persistence: float = 0.52) -> np.ndarray:
    """Fast tileable periodic multi-octave fBm in [0, 1]."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((size, size), dtype=np.float32)
    amp = 1.0
    total = 0.0
    coords = np.arange(size, dtype=np.float32)
    for o in range(octaves):
        freq = min(size // 2, min_freq * (2 ** o))
        grid = rng.random((freq, freq), dtype=np.float32)
        pos = (coords / size) * freq
        i0 = np.floor(pos).astype(np.int32) % freq
        i1 = (i0 + 1) % freq
        f = pos - np.floor(pos)
        f = f * f * (3.0 - 2.0 * f)
        fx = f[None, :]
        fy = f[:, None]
        c00 = grid[i0[:, None], i0[None, :]]
        c10 = grid[i0[:, None], i1[None, :]]
        c01 = grid[i1[:, None], i0[None, :]]
        c11 = grid[i1[:, None], i1[None, :]]
        val = (c00 * (1.0 - fx) + c10 * fx) * (1.0 - fy) + (c01 * (1.0 - fx) + c11 * fx) * fy
        acc += val * amp
        total += amp
        amp *= persistence
    return acc / total


def height_to_normal(height: np.ndarray, strength: float = 3.0) -> np.ndarray:
    """Convert tileable height [0, 1] to OpenGL tangent-space normal RGB uint8."""
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * strength
    nx = -dx
    ny = dy  # OpenGL +Y up (row 0 is top of image)
    nz = np.ones_like(height)
    inv_len = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz + 1e-8)
    rgb = np.stack([nx * inv_len * 0.5 + 0.5, ny * inv_len * 0.5 + 0.5, nz * inv_len * 0.5 + 0.5], axis=2)
    return np.clip(rgb * 255.0, 0, 255).astype(np.uint8)


def save_pbr(rel_prefix: str, base_rgb: np.ndarray, height: np.ndarray, ao: np.ndarray,
             rough: np.ndarray, metal: np.ndarray, normal_strength: float) -> None:
    base_u8 = np.clip(base_rgb * 255.0, 0, 255).astype(np.uint8)
    normal_u8 = height_to_normal(height, normal_strength)
    orm_u8 = np.clip(np.stack([ao, rough, metal], axis=2) * 255.0, 0, 255).astype(np.uint8)
    for root in OUT_ROOTS:
        for suffix, arr in (("_basecolor.png", base_u8), ("_normal.png", normal_u8), ("_orm.png", orm_u8)):
            path = root / (rel_prefix + suffix)
            path.parent.mkdir(parents=True, exist_ok=True)
            Image.fromarray(arr, mode="RGB").save(path, optimize=True)
    print(f"PBR 1K: {rel_prefix}")


def save_rgba(rel_path: str, rgba: np.ndarray) -> None:
    arr = np.clip(rgba * 255.0, 0, 255).astype(np.uint8)
    for root in OUT_ROOTS:
        path = root / rel_path
        path.parent.mkdir(parents=True, exist_ok=True)
        Image.fromarray(arr, mode="RGBA").save(path, optimize=True)
    print(f"RGBA:   {rel_path}")


def make_bricks(seed: int, base_tone: tuple, mortar_tone: tuple, red_variant: bool = False):
    """Weathered 1930s Shanghai Shikumen masonry with soot streaks, chipped edges & deep mortar AO."""
    rows, cols = 16, 8
    y = np.arange(SIZE, dtype=np.float32)[:, None]
    x = np.arange(SIZE, dtype=np.float32)[None, :]

    n_macro = tileable_fbm(SIZE, seed + 1, min_freq=3, octaves=5)
    n_micro = tileable_fbm(SIZE, seed + 2, min_freq=16, octaves=5)
    n_soot = tileable_fbm(SIZE, seed + 3, min_freq=2, octaves=4)
    # Rainwater vertical streaks
    streak = tileable_fbm(SIZE, seed + 4, min_freq=8, octaves=4)
    streak = gaussian_filter(streak, sigma=(18.0, 1.5), mode="wrap")

    # Warp brick coordinates slightly for hand-laid historic irregularity
    wy = (y + (n_macro - 0.5) * 6.0) % SIZE
    row_id = np.floor(wy / (SIZE / rows)).astype(np.int32)
    wx = (x + (row_id % 2) * (SIZE / cols * 0.5) + (n_macro - 0.5) * 7.0) % SIZE
    col_id = np.floor(wx / (SIZE / cols)).astype(np.int32)

    u = (wx % (SIZE / cols)) / (SIZE / cols)
    v = (wy % (SIZE / rows)) / (SIZE / rows)

    # Per-brick deterministic hash
    brick_hash = np.sin(row_id * 127.1 + col_id * 311.7 + seed * 19.3) * 43758.5453
    brick_hash = brick_hash - np.floor(brick_hash)
    brick_hash2 = np.sin(row_id * 269.5 + col_id * 183.3 + seed * 7.1) * 43758.5453
    brick_hash2 = brick_hash2 - np.floor(brick_hash2)

    # Irregular mortar joints with edge chipping
    chip = (n_micro - 0.5) * 0.055
    mx = np.minimum(u, 1.0 - u) + chip
    my = np.minimum(v, 1.0 - v) + chip
    joint_x = np.clip((mx - 0.032) / 0.035, 0.0, 1.0)
    joint_y = np.clip((my - 0.058) / 0.052, 0.0, 1.0)
    brick_mask = joint_x * joint_y

    # Spalled / damaged brick pits
    spall = np.clip((n_micro * 0.7 + n_macro * 0.3 - 0.74) * 5.0, 0.0, 1.0) * brick_mask
    height = (
        brick_mask * (0.58 + (brick_hash - 0.5) * 0.14 + n_micro * 0.24 - spall * 0.22)
        + (1.0 - brick_mask) * (0.14 + n_micro * 0.08)
    )
    height = gaussian_filter(height, sigma=0.7, mode="wrap")

    # Rich low-saturation weathered brick palette
    bt = np.array(base_tone, dtype=np.float32)[None, None, :]
    mt = np.array(mortar_tone, dtype=np.float32)[None, None, :]
    tone_var = (0.78 + brick_hash * 0.36)[..., None]
    warm_shift = ((brick_hash2 - 0.5) * (0.08 if red_variant else 0.045))[..., None]
    brick_col = bt * tone_var + np.concatenate([warm_shift, warm_shift * 0.3, -warm_shift * 0.5], axis=2)
    brick_col *= (0.86 + n_micro[..., None] * 0.28)
    # Chipped spots show lighter dusty interior
    brick_col = brick_col * (1.0 - spall[..., None] * 0.3) + np.array([0.32, 0.30, 0.27]) * (spall[..., None] * 0.3)

    mortar_col = mt * (0.78 + n_micro[..., None] * 0.38)
    albedo = brick_col * brick_mask[..., None] + mortar_col * (1.0 - brick_mask[..., None])

    # War soot & rainwater darkening
    soot_mask = np.clip((n_soot - 0.46) * 2.1, 0.0, 0.78)
    damp_mask = np.clip((streak - 0.42) * 1.8, 0.0, 0.55)
    albedo *= (1.0 - soot_mask[..., None] * 0.56) * (1.0 - damp_mask[..., None] * 0.28)

    ao = np.clip(0.32 + 0.68 * brick_mask - spall * 0.22 - (1.0 - n_micro) * 0.10, 0.18, 1.0)
    # Damp vertical streaks slightly lower roughness so moonlight/firelight catches wet walls
    rough = np.clip(0.86 - damp_mask * 0.24 + (1.0 - brick_mask) * 0.10 + soot_mask * 0.08 + (n_micro - 0.5) * 0.10, 0.52, 0.98)
    metal = np.zeros((SIZE, SIZE), dtype=np.float32)
    return albedo, height, ao, rough, metal


def make_aged_plaster(seed: int):
    """Peeling 1930s wartime plaster with cracks, soot stains & exposed grey brick underneath."""
    brick_col, brick_h, brick_ao, brick_r, _ = make_bricks(seed + 50, (0.28, 0.29, 0.30), (0.16, 0.16, 0.15))
    n1 = tileable_fbm(SIZE, seed + 1, min_freq=3, octaves=6)
    n2 = tileable_fbm(SIZE, seed + 2, min_freq=10, octaves=5)
    streak = gaussian_filter(tileable_fbm(SIZE, seed + 3, min_freq=6, octaves=4), sigma=(22.0, 2.0), mode="wrap")
    cracks = np.abs(tileable_fbm(SIZE, seed + 4, min_freq=6, octaves=5) - 0.5)
    crack_mask = np.clip(1.0 - cracks * 28.0, 0.0, 1.0)

    # Exposed brick patches where plaster blew off
    peel = np.clip((n1 * 0.78 + n2 * 0.22 - 0.68) * 10.0, 0.0, 1.0)
    peel_edge = np.clip((n1 * 0.78 + n2 * 0.22 - 0.64) * 14.0, 0.0, 1.0) * (1.0 - peel)

    plaster_base = np.array([0.41, 0.39, 0.35], dtype=np.float32)[None, None, :]
    plaster_col = plaster_base * (0.82 + n2[..., None] * 0.30)
    # Water & smoke staining
    soot = np.clip((n1 - 0.44) * 1.9, 0.0, 0.72)
    damp = np.clip((streak - 0.45) * 1.9, 0.0, 0.55)
    plaster_col *= (1.0 - soot[..., None] * 0.46) * (1.0 - damp[..., None] * 0.28)
    plaster_col *= (1.0 - crack_mask[..., None] * 0.42)

    albedo = plaster_col * (1.0 - peel[..., None]) + brick_col * peel[..., None]
    # Dusty crumbling plaster rim around peeled holes
    albedo = albedo * (1.0 - peel_edge[..., None] * 0.4) + np.array([0.48, 0.45, 0.40]) * (peel_edge[..., None] * 0.4)

    plaster_h = 0.72 + n2 * 0.14 - crack_mask * 0.25 + peel_edge * 0.08
    height = plaster_h * (1.0 - peel) + (brick_h * 0.55) * peel
    ao = np.clip((0.88 - crack_mask * 0.38 - peel_edge * 0.28) * (1.0 - peel) + brick_ao * 0.78 * peel, 0.20, 1.0)
    rough = np.clip(0.88 - damp * 0.22 + crack_mask * 0.08 + (n2 - 0.5) * 0.10, 0.55, 0.98)
    metal = np.zeros((SIZE, SIZE), dtype=np.float32)
    return albedo, height, ao, rough, metal


def make_wet_cobble(seed: int):
    """Rain-slicked wartime Shanghai granite cobblestones with muddy joints & reflective wet tops."""
    rows, cols = 14, 10
    y = np.arange(SIZE, dtype=np.float32)[:, None]
    x = np.arange(SIZE, dtype=np.float32)[None, :]
    n_macro = tileable_fbm(SIZE, seed + 1, min_freq=3, octaves=5)
    n_micro = tileable_fbm(SIZE, seed + 2, min_freq=18, octaves=5)
    n_puddle = tileable_fbm(SIZE, seed + 3, min_freq=2, octaves=4)

    wy = (y + (n_macro - 0.5) * 8.0) % SIZE
    row_id = np.floor(wy / (SIZE / rows)).astype(np.int32)
    wx = (x + (row_id % 2) * (SIZE / cols * 0.5) + (n_macro - 0.5) * 10.0) % SIZE
    col_id = np.floor(wx / (SIZE / cols)).astype(np.int32)
    u = (wx % (SIZE / cols)) / (SIZE / cols)
    v = (wy % (SIZE / rows)) / (SIZE / rows)

    h_id = np.sin(row_id * 91.7 + col_id * 213.3 + seed * 11.1) * 43758.5453
    h_id = h_id - np.floor(h_id)

    # Rounded worn stone dome
    du = np.minimum(u, 1.0 - u)
    dv = np.minimum(v, 1.0 - v)
    edge = np.minimum(du * 1.15, dv) + (n_micro - 0.5) * 0.04
    stone_mask = np.clip((edge - 0.065) / 0.075, 0.0, 1.0)
    dome = np.sqrt(np.clip(stone_mask, 0.0, 1.0))

    height = dome * (0.62 + (h_id - 0.5) * 0.14 + n_micro * 0.22) + (1.0 - stone_mask) * (0.12 + n_micro * 0.07)
    height = gaussian_filter(height, sigma=0.8, mode="wrap")

    # Dark wet granite tops + muddy dark ash mortar
    stone_col = np.array([0.22, 0.24, 0.26], dtype=np.float32)[None, None, :] * (0.76 + h_id[..., None] * 0.42)
    stone_col *= (0.85 + n_micro[..., None] * 0.30)
    mud_col = np.array([0.09, 0.09, 0.085], dtype=np.float32)[None, None, :] * (0.8 + n_micro[..., None] * 0.35)
    albedo = stone_col * stone_mask[..., None] + mud_col * (1.0 - stone_mask[..., None])

    # Wet puddles darken albedo and drop roughness dramatically so firelight/moonlight gleams!
    wet = np.clip((n_puddle - 0.38) * 2.4, 0.0, 1.0)
    albedo *= (1.0 - wet[..., None] * 0.30)

    ao = np.clip(0.24 + 0.76 * dome, 0.18, 1.0)
    rough_stone = 0.62 - wet * 0.36 + (n_micro - 0.5) * 0.12
    rough_mud = 0.90 - wet * 0.42
    rough = np.clip(rough_stone * stone_mask + rough_mud * (1.0 - stone_mask), 0.18, 0.96)
    metal = np.zeros((SIZE, SIZE), dtype=np.float32)
    return albedo, height, ao, rough, metal


def make_stone_trim(seed: int):
    """Chipped weathered dark granite trim & curbstone."""
    n1 = tileable_fbm(SIZE, seed + 1, min_freq=4, octaves=6)
    n2 = tileable_fbm(SIZE, seed + 2, min_freq=20, octaves=5)
    n_stain = tileable_fbm(SIZE, seed + 3, min_freq=3, octaves=4)
    # Ashlar block joints
    y = np.arange(SIZE, dtype=np.float32)[:, None]
    x = np.arange(SIZE, dtype=np.float32)[None, :]
    vy = (y % (SIZE // 4)) / (SIZE // 4)
    vx = ((x + ((y // (SIZE // 4)) % 2) * (SIZE // 4)) % (SIZE // 2)) / (SIZE // 2)
    joint = np.clip((np.minimum(np.minimum(vx, 1 - vx) * 1.4, np.minimum(vy, 1 - vy)) - 0.014) / 0.02, 0.0, 1.0)

    height = joint * (0.65 + n1 * 0.18 + n2 * 0.17) + (1.0 - joint) * 0.2
    albedo = np.array([0.33, 0.34, 0.34], dtype=np.float32)[None, None, :] * (0.78 + n1[..., None] * 0.28 + (n2[..., None] - 0.5) * 0.16)
    soot = np.clip((n_stain - 0.45) * 1.8, 0.0, 0.65)
    albedo *= (1.0 - soot[..., None] * 0.42) * (0.65 + 0.35 * joint[..., None])
    ao = np.clip(0.35 + 0.65 * joint - (1.0 - n2) * 0.12, 0.22, 1.0)
    rough = np.clip(0.76 - soot * 0.15 + (n2 - 0.5) * 0.14 + (1.0 - joint) * 0.14, 0.48, 0.96)
    metal = np.zeros((SIZE, SIZE), dtype=np.float32)
    return albedo, height, ao, rough, metal


def make_weathered_wood(seed: int, base_rgb: tuple, planks: int = 8, charred: float = 0.35):
    """Dark weathered & battle-scarred timber planks (veranda, shutters, ammo crates)."""
    y = np.arange(SIZE, dtype=np.float32)[:, None]
    x = np.arange(SIZE, dtype=np.float32)[None, :]
    n_grain = tileable_fbm(SIZE, seed + 1, min_freq=4, octaves=6)
    # Stretch noise horizontally for fibrous wood grain
    grain_x = gaussian_filter(n_grain, sigma=(1.2, 16.0), mode="wrap")
    n_fine = tileable_fbm(SIZE, seed + 2, min_freq=16, octaves=5)
    n_char = tileable_fbm(SIZE, seed + 3, min_freq=3, octaves=4)

    plank_h = SIZE / planks
    plank_id = np.floor(y / plank_h).astype(np.int32)
    pv = (y % plank_h) / plank_h
    p_hash = np.sin(plank_id * 157.3 + seed * 13.7) * 43758.5453
    p_hash = p_hash - np.floor(p_hash)

    seam = np.clip((np.minimum(pv, 1.0 - pv) - 0.025) / 0.032, 0.0, 1.0)
    rings = 0.5 + 0.5 * np.sin((pv * 18.0 + grain_x * 9.0 + p_hash * 6.0) * np.pi)
    wood_detail = rings * 0.55 + n_fine * 0.45

    height = seam * (0.58 + wood_detail * 0.32) + (1.0 - seam) * 0.12
    albedo = np.array(base_rgb, dtype=np.float32)[None, None, :] * (0.72 + p_hash[..., None] * 0.36)
    albedo = albedo * (0.78 + wood_detail[..., None] * 0.38)
    char_mask = np.clip((n_char - 0.48) * 2.2, 0.0, 1.0) * charred
    albedo *= (1.0 - char_mask[..., None] * 0.65) * (0.55 + 0.45 * seam[..., None])

    ao = np.clip(0.28 + 0.72 * seam - (1.0 - wood_detail) * 0.14, 0.18, 1.0)
    rough = np.clip(0.82 + char_mask * 0.14 - rings * 0.10 + (1.0 - seam) * 0.12, 0.58, 0.98)
    metal = np.zeros((SIZE, SIZE), dtype=np.float32)
    return albedo, height, ao, rough, metal


def make_burlap(seed: int):
    """Dirty coarse woven Hessian burlap sandbag fabric with soot & mud."""
    y = np.arange(SIZE, dtype=np.float32)[:, None]
    x = np.arange(SIZE, dtype=np.float32)[None, :]
    n_macro = tileable_fbm(SIZE, seed + 1, min_freq=3, octaves=5)
    n_micro = tileable_fbm(SIZE, seed + 2, min_freq=24, octaves=4)

    cell = 6.0
    warp = ((np.floor(x / cell) + np.floor(y / cell)) % 2)
    tx = np.sin((x / cell) * np.pi) ** 2
    ty = np.sin((y / cell) * np.pi) ** 2
    weave = np.where(warp > 0.5, tx * 0.75 + ty * 0.25, ty * 0.75 + tx * 0.25)

    height = weave * 0.55 + n_micro * 0.25 + n_macro * 0.20
    albedo = np.array([0.34, 0.31, 0.24], dtype=np.float32)[None, None, :] * (0.80 + weave[..., None] * 0.30)
    mud = np.clip((n_macro - 0.46) * 2.1, 0.0, 0.75)
    albedo *= (1.0 - mud[..., None] * 0.48) * (0.88 + n_micro[..., None] * 0.24)
    ao = np.clip(0.55 + weave * 0.40 - mud * 0.15, 0.30, 1.0)
    rough = np.clip(0.92 - mud * 0.08 + (1.0 - weave) * 0.06, 0.78, 0.99)
    metal = np.zeros((SIZE, SIZE), dtype=np.float32)
    return albedo, height, ao, rough, metal


def make_gun_steel(seed: int):
    """Worn blued military gun steel with brushed machining, oil sheen & bright worn scratches."""
    n_macro = tileable_fbm(SIZE, seed + 1, min_freq=4, octaves=5)
    n_brush = gaussian_filter(tileable_fbm(SIZE, seed + 2, min_freq=16, octaves=5), sigma=(0.8, 12.0), mode="wrap")
    n_scratch = np.abs(tileable_fbm(SIZE, seed + 3, min_freq=12, octaves=5) - 0.5)
    scratches = np.clip(1.0 - n_scratch * 36.0, 0.0, 1.0) * np.clip((n_macro - 0.45) * 3.0, 0.0, 1.0)

    # Not dead black! Readable blued-slate steel so firelight & moonlight glint clearly in VR
    blued = np.array([0.16, 0.185, 0.215], dtype=np.float32)[None, None, :] * (0.82 + n_brush[..., None] * 0.35)
    bare_steel = np.array([0.48, 0.50, 0.53], dtype=np.float32)[None, None, :]
    wear = np.clip((n_macro - 0.62) * 2.8, 0.0, 0.55) + scratches * 0.65
    wear = np.clip(wear, 0.0, 0.85)
    albedo = blued * (1.0 - wear[..., None]) + bare_steel * wear[..., None]

    height = 0.55 + n_brush * 0.18 - scratches * 0.28 + n_macro * 0.10
    ao = np.clip(0.84 + n_brush * 0.16 - scratches * 0.20, 0.55, 1.0)
    # Oil sheen + bare worn steel has crisp roughness contrast (0.24..0.52)
    rough = np.clip(0.46 - wear * 0.22 + (n_macro - 0.5) * 0.16, 0.22, 0.64)
    metal = np.clip(0.76 + wear * 0.20, 0.72, 0.96)
    return albedo, height, ao, rough, metal


def make_walnut_wood(seed: int):
    """Oiled dark walnut pistol grip / rifle stock with fine grain & handling wear."""
    n_grain = gaussian_filter(tileable_fbm(SIZE, seed + 1, min_freq=6, octaves=6), sigma=(1.2, 18.0), mode="wrap")
    n_fine = tileable_fbm(SIZE, seed + 2, min_freq=20, octaves=5)
    y = np.arange(SIZE, dtype=np.float32)[:, None] / SIZE
    rings = 0.5 + 0.5 * np.sin((y * 28.0 + n_grain * 10.0) * np.pi)
    base = np.array([0.26, 0.14, 0.075], dtype=np.float32)[None, None, :]
    albedo = base * (0.72 + rings[..., None] * 0.42 + (n_fine[..., None] - 0.5) * 0.16)
    height = 0.5 + rings * 0.22 + n_fine * 0.18
    ao = np.clip(0.78 + rings * 0.22, 0.60, 1.0)
    rough = np.clip(0.56 - rings * 0.14 + (n_fine - 0.5) * 0.12, 0.34, 0.72)
    metal = np.zeros((SIZE, SIZE), dtype=np.float32)
    return albedo, height, ao, rough, metal


def make_decal_and_vfx_textures():
    """Generate clean 512x512 RGBA textures for contact AO, scorch, bullet pocks, smoke, godrays & muzzle."""
    s = 512
    yy, xx = np.mgrid[0:s, 0:s].astype(np.float32)
    nx = (xx / (s - 1)) * 2.0 - 1.0
    ny = (yy / (s - 1)) * 2.0 - 1.0
    r = np.sqrt(nx * nx + ny * ny)
    n_org = tileable_fbm(s, seed=777, min_freq=4, octaves=5)
    n_fine = tileable_fbm(s, seed=888, min_freq=10, octaves=5)

    # 1. Contact AO skirt: soft gradient dark strip (dark near v=0, fades smoothly to 0 at v=1 & edges)
    u = xx / (s - 1)
    v = yy / (s - 1)
    edge_x = np.maximum(0.0, np.sin(np.clip(u, 0.0, 1.0) * np.pi)) ** 0.35
    fall_y = np.power(np.clip(1.0 - v, 0.0, 1.0), 1.85)
    ao_alpha = np.clip(fall_y * edge_x * (0.82 + 0.18 * n_org), 0.0, 1.0)
    contact_ao = np.stack([
        np.full((s, s), 0.02, dtype=np.float32),
        np.full((s, s), 0.025, dtype=np.float32),
        np.full((s, s), 0.03, dtype=np.float32),
        ao_alpha,
    ], axis=2)
    save_rgba("decals/contact-ao.png", contact_ao)

    # 2. Wall / ground scorch mark (charcoal soot blast with ragged edges)
    r_warp = r + (n_org - 0.5) * 0.35 + (n_fine - 0.5) * 0.14
    scorch_a = np.clip(1.0 - np.power(np.clip(r_warp / 0.92, 0.0, 1.0), 1.8), 0.0, 1.0)
    scorch_a = gaussian_filter(scorch_a, sigma=2.0)
    scorch = np.stack([
        0.04 + 0.04 * n_fine,
        0.035 + 0.035 * n_fine,
        0.03 + 0.03 * n_fine,
        scorch_a * 0.92,
    ], axis=2)
    save_rgba("decals/scorch-mark.png", scorch)

    # 3. Bullet pock cluster (dark impact craters with pale dust rim)
    pock_a = np.zeros((s, s), dtype=np.float32)
    pock_col = np.full((s, s, 3), 0.06, dtype=np.float32)
    rng = np.random.default_rng(1937)
    for _ in range(9):
        cx = rng.uniform(-0.62, 0.62)
        cy = rng.uniform(-0.55, 0.55)
        rad = rng.uniform(0.06, 0.15)
        d = np.sqrt((nx - cx) ** 2 + (ny - cy) ** 2) + (n_fine - 0.5) * 0.03
        hole = np.clip(1.0 - (d / (rad * 0.6)) ** 2, 0.0, 1.0)
        rim = np.clip(1.0 - np.abs(d - rad * 0.72) / (rad * 0.38), 0.0, 1.0)
        pock_a = np.maximum(pock_a, np.maximum(hole * 0.95, rim * 0.55))
        pock_col = np.where((rim > hole)[..., None], np.array([0.36, 0.34, 0.31], dtype=np.float32), pock_col)
    save_rgba("decals/bullet-pock.png", np.concatenate([pock_col, pock_a[..., None]], axis=2))

    # 4. Volumetric billowing smoke plume (soft cloudy sprite for plumes & ground mist)
    smoke_r = r + (n_org - 0.5) * 0.42 + (n_fine - 0.5) * 0.16
    smoke_a = np.clip(1.0 - np.power(np.clip(smoke_r / 0.88, 0.0, 1.0), 1.9), 0.0, 1.0)
    smoke_a *= (0.45 + 0.55 * n_org)
    smoke_a = gaussian_filter(smoke_a, sigma=3.0)
    smoke_luma = 0.62 + 0.38 * (1.0 - v) * (0.6 + 0.4 * n_org)
    smoke = np.stack([smoke_luma, smoke_luma, smoke_luma, np.clip(smoke_a * 1.15, 0.0, 1.0)], axis=2)
    save_rgba("vfx/smoke-plume.png", smoke)

    # 5. Fake volumetric godray / light shaft (soft vertical & horizontal fade with dusty streaks)
    beam_x = np.power(np.clip(1.0 - np.abs(nx), 0.0, 1.0), 1.8)
    beam_y = np.clip(v / 0.18, 0.0, 1.0) * np.power(np.clip(1.0 - v, 0.0, 1.0), 1.45)
    dust = 0.75 + 0.25 * gaussian_filter(n_org, sigma=(8.0, 2.0), mode="wrap")
    beam_a = np.clip(beam_x * beam_y * dust, 0.0, 1.0)
    godray = np.stack([np.ones((s, s)), np.ones((s, s)), np.ones((s, s)), beam_a], axis=2)
    save_rgba("vfx/godray-beam.png", godray)

    # 6. Muzzle flash star (sharp fiery spikes + hot core)
    ang = np.arctan2(ny, nx)
    spikes = np.power(np.abs(np.cos(ang * 3.0)) * 0.65 + np.abs(np.sin(ang * 5.0 + 0.4)) * 0.35, 1.6)
    m_core = np.exp(-(r / 0.26) ** 2)
    m_rays = np.exp(-r / (0.28 + spikes * 0.48)) * (0.45 + 0.55 * n_fine)
    m_val = np.clip(m_core * 1.2 + m_rays * 0.85, 0.0, 1.0)
    m_val *= np.clip((0.95 - r) / 0.25, 0.0, 1.0)
    muzzle = np.stack([
        np.clip(m_val * 1.3, 0.0, 1.0),
        np.clip(np.power(m_val, 1.35) * 1.05, 0.0, 1.0),
        np.clip(np.power(m_val, 2.4) * 0.85, 0.0, 1.0),
        m_val,
    ], axis=2)
    save_rgba("vfx/muzzle-star.png", muzzle)

    # 7. Glowing fire ember / soft halo glow
    glow = np.exp(-(r / 0.42) ** 2) * np.clip((0.98 - r) / 0.20, 0.0, 1.0)
    ember = np.stack([
        np.ones((s, s)),
        np.clip(0.55 + 0.45 * glow, 0.0, 1.0),
        np.clip(0.18 + 0.50 * glow * glow, 0.0, 1.0),
        glow,
    ], axis=2)
    save_rgba("vfx/ember-glow.png", ember)


def main() -> None:
    save_pbr("environment/shanghai-grey-brick", *make_bricks(101, (0.28, 0.30, 0.32), (0.14, 0.145, 0.14), False), normal_strength=4.2)
    save_pbr("environment/shanghai-red-brick", *make_bricks(202, (0.31, 0.17, 0.13), (0.16, 0.15, 0.13), True), normal_strength=4.2)
    save_pbr("environment/aged-plaster", *make_aged_plaster(303), normal_strength=3.6)
    save_pbr("environment/wet-cobble", *make_wet_cobble(404), normal_strength=4.8)
    save_pbr("environment/stone-trim", *make_stone_trim(505), normal_strength=3.4)
    save_pbr("environment/wood-shutter", *make_weathered_wood(606, (0.20, 0.15, 0.11), planks=8, charred=0.38), normal_strength=3.6)
    save_pbr("environment/burlap", *make_burlap(707), normal_strength=2.8)
    save_pbr("props/crate-wood", *make_weathered_wood(808, (0.28, 0.21, 0.13), planks=6, charred=0.45), normal_strength=3.8)
    save_pbr("items/gun-steel", *make_gun_steel(909), normal_strength=2.2)
    save_pbr("items/walnut-wood", *make_walnut_wood(1010), normal_strength=2.0)
    make_decal_and_vfx_textures()


if __name__ == "__main__":
    main()
