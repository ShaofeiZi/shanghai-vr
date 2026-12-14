#!/usr/bin/env python3
"""Generate war-torn 1937 Shanghai equirectangular HDR skyboxes for PICO 4 Ultra URP.

Outputs Radiance RGBE (.hdr) files consumed as specular-convolved cubemaps & skyboxes:
  - war-night-raid.hdr: Moody slate-navy wartime night clouds with distant burning horizon glow
    and subtle searchlight shafts (Stage 0 Huangpu Alley & night stages).
  - war-overcast-embers.hdr: Heavy leaden overcast storm clouds with smoky ember horizon break.
"""
from pathlib import Path
import numpy as np
from scipy.ndimage import gaussian_filter

ROOT = Path(__file__).resolve().parents[1]
OUT_DIR = ROOT / "unity-project" / "Assets" / "ShanghaiVR" / "Lighting"


def write_hdr(path: Path, rgb: np.ndarray) -> None:
    """Write float32 RGB image (H, W, 3) to uncompressed Radiance RGBE .hdr."""
    h, w, _ = rgb.shape
    rgb = np.maximum(rgb.astype(np.float32), 0.0)
    max_c = np.max(rgb, axis=2)
    rgbe = np.zeros((h, w, 4), dtype=np.uint8)
    mask = max_c > 1e-32
    mantissa, exp = np.frexp(max_c[mask])
    scale = (mantissa * 256.0) / max_c[mask]
    rgbe[mask, 0] = np.clip(rgb[mask, 0] * scale, 0, 255).astype(np.uint8)
    rgbe[mask, 1] = np.clip(rgb[mask, 1] * scale, 0, 255).astype(np.uint8)
    rgbe[mask, 2] = np.clip(rgb[mask, 2] * scale, 0, 255).astype(np.uint8)
    rgbe[mask, 3] = np.clip(exp + 128, 0, 255).astype(np.uint8)

    header = (
        f"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y {h} +X {w}\n"
    ).encode("ascii")
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(header + rgbe.tobytes())


def spherical_fbm(w: int, h: int, seed: int, octaves: int = 5) -> np.ndarray:
    """Tileable horizontally (azimuth), smooth vertically noise field."""
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), dtype=np.float32)
    amp = 0.55
    for octave in range(octaves):
        freq_y = max(2, int(4 * (2 ** octave)))
        freq_x = freq_y * 2
        grid = rng.random((freq_y, freq_x), dtype=np.float32)
        # Upsample cleanly via periodic interpolation in X and clamped in Y
        ys = np.linspace(0, freq_y - 1, h, dtype=np.float32)
        xs = np.linspace(0, freq_x, w, endpoint=False, dtype=np.float32)
        y0 = np.floor(ys).astype(int)
        y1 = np.minimum(y0 + 1, freq_y - 1)
        fy = (ys - y0)[:, None]
        fy = fy * fy * (3.0 - 2.0 * fy)
        x0 = np.floor(xs).astype(int) % freq_x
        x1 = (x0 + 1) % freq_x
        fx = (xs - np.floor(xs))[None, :]
        fx = fx * fx * (3.0 - 2.0 * fx)
        c00 = grid[y0[:, None], x0[None, :]]
        c10 = grid[y0[:, None], x1[None, :]]
        c01 = grid[y1[:, None], x0[None, :]]
        c11 = grid[y1[:, None], x1[None, :]]
        val = (c00 * (1 - fx) + c10 * fx) * (1 - fy) + (c01 * (1 - fx) + c11 * fx) * fy
        acc += val * amp
        amp *= 0.5
    acc = (acc - acc.min()) / max(1e-6, acc.max() - acc.min())
    return acc


def build_night_raid_sky(w: int = 1024, h: int = 512) -> np.ndarray:
    """1937 wartime Shanghai night: cold slate clouds, burning horizon glow, faint searchlights."""
    u = np.linspace(0.0, 1.0, w, endpoint=False, dtype=np.float32)[None, :]
    v = np.linspace(0.0, 1.0, h, dtype=np.float32)[:, None]
    # Elevation: +pi/2 at top (v=0), 0 at horizon (v=0.5), -pi/2 at nadir (v=1)
    elev = (0.5 - v) * np.pi
    sin_e = np.sin(elev)
    az = (u * 2.0 * np.pi) - np.pi  # -pi..pi

    clouds_lo = spherical_fbm(w, h, seed=1937, octaves=5)
    clouds_hi = spherical_fbm(w, h, seed=813, octaves=6)
    cloud_density = np.clip(clouds_lo * 0.65 + clouds_hi * 0.35, 0.0, 1.0)
    cloud_billow = np.power(cloud_density, 1.35)

    # Base night sky gradient: deep cold Prussian navy at zenith, smoky slate at horizon
    sky_mask = np.clip((sin_e + 0.05) / 0.12, 0.0, 1.0)
    up_t = np.clip(sin_e, 0.0, 1.0)
    zenith_col = np.array([0.045, 0.075, 0.125], dtype=np.float32)
    mid_col = np.array([0.11, 0.155, 0.215], dtype=np.float32)
    horizon_cold = np.array([0.19, 0.21, 0.24], dtype=np.float32)

    base = np.broadcast_to(
        horizon_cold * (1.0 - np.power(up_t, 0.45))[..., None]
        + mid_col * (np.power(up_t, 0.45) * (1.0 - up_t))[..., None] * 1.4
        + zenith_col * np.power(up_t, 0.85)[..., None],
        (h, w, 3),
    ).copy()

    # Moonlit silver-blue break through upper clouds (angled behind/side)
    moon_az = 0.72
    moon_el = 0.58
    d_az = np.arctan2(np.sin(az - moon_az), np.cos(az - moon_az))
    moon_dist = np.sqrt(d_az * d_az + (elev - moon_el) ** 2)
    moon_halo = np.exp(-moon_dist * 3.2) * (1.0 - cloud_billow * 0.65)
    moon_core = np.exp(-(moon_dist / 0.11) ** 2) * 1.8 * (1.0 - cloud_billow * 0.5)
    base += moon_halo[..., None] * np.array([0.32, 0.45, 0.62], dtype=np.float32)
    base += moon_core[..., None] * np.array([0.85, 0.94, 1.15], dtype=np.float32)

    # Distant burning city districts on the horizon (especially visible down the street!)
    # Multiple fire centers around azimuths so reflections & forward view have dramatic warm-cold contrast
    fire_glow = np.zeros((h, w), dtype=np.float32)
    fire_specs = [
        # (center_az, angular_width, vertical_reach, strength)
        (0.05, 0.55, 0.24, 1.55),   # Primary blaze down-alley (visible ahead in Stage 0)
        (-0.52, 0.42, 0.19, 1.05),  # Secondary Zhabei fire left-forward
        (0.75, 0.38, 0.16, 0.75),   # Right flank distant fire
        (-2.35, 0.65, 0.20, 0.85),  # Rear city glow for 360 turn-around & specular reflections
    ]
    for f_az, f_w, f_h, f_str in fire_specs:
        da = np.arctan2(np.sin(az - f_az), np.cos(az - f_az))
        horiz = np.exp(-0.5 * (da / f_w) ** 2)
        vert = np.exp(-np.maximum(0.0, elev - 0.01) / f_h) * np.clip((elev + 0.06) / 0.08, 0.0, 1.0)
        fire_glow += horiz * vert * f_str

    # Underside of clouds catches the orange-red fire glow!
    cloud_underside = np.clip(0.35 + cloud_billow * 0.95, 0.0, 1.3)
    ember_col = np.array([1.25, 0.36, 0.09], dtype=np.float32)
    smoke_warm = np.array([0.65, 0.24, 0.10], dtype=np.float32)
    fire_contrib = (
        np.power(fire_glow, 1.15)[..., None] * ember_col * cloud_underside[..., None]
        + (fire_glow * cloud_density)[..., None] * smoke_warm * 0.55
    )

    # Dark heavy smoke & cloud occlusion silhouettes near upper sky and over horizon
    cloud_dark = 1.0 - cloud_billow * 0.58 * np.clip(up_t * 2.2 + 0.2, 0.0, 1.0)
    sky = base * cloud_dark[..., None] + fire_contrib

    # Two subtle wartime anti-aircraft searchlight beams piercing the low clouds
    for s_az, tilt, width, power in [(-0.28, 0.36, 0.032, 0.38), (0.38, -0.28, 0.026, 0.26)]:
        beam_x = np.arctan2(np.sin(az - (s_az + elev * tilt)), np.cos(az - (s_az + elev * tilt)))
        beam = np.exp(-0.5 * (beam_x / (width + np.maximum(0.0, elev) * 0.045)) ** 2)
        beam *= np.clip((elev - 0.02) / 0.10, 0.0, 1.0) * np.exp(-np.maximum(0.0, elev - 0.15) * 2.2)
        beam *= (0.45 + 0.55 * cloud_density)
        sky += beam[..., None] * power * np.array([0.75, 0.86, 1.0], dtype=np.float32)

    # Distant ruined urban skyline silhouette along horizon (subtle dark band)
    skyline_noise = spherical_fbm(w, 16, seed=371, octaves=4)[8]
    skyline_h = 0.028 + np.power(skyline_noise, 1.5) * 0.048
    skyline_mask = np.clip((elev - skyline_h[None, :]) / 0.012, 0.0, 1.0)
    skyline_col = np.array([0.035, 0.038, 0.045], dtype=np.float32)
    sky = sky * skyline_mask[..., None] + skyline_col * (1.0 - skyline_mask[..., None])

    # Ground hemisphere: dark wet street bounce with subtle reflected fire glow
    ground_col = np.array([0.045, 0.048, 0.055], dtype=np.float32) + (
        np.clip(fire_glow, 0.0, 1.2)[..., None] * np.array([0.14, 0.05, 0.02], dtype=np.float32)
    )
    img = sky * sky_mask[..., None] + ground_col * (1.0 - sky_mask[..., None])
    # Gentle smoothing on horizon seam
    for c in range(3):
        img[:, :, c] = gaussian_filter(img[:, :, c], sigma=0.6)
    return img


def build_overcast_embers_sky(w: int = 1024, h: int = 512) -> np.ndarray:
    """Heavy leaden overcast war sky with muted smoky warm horizon break."""
    u = np.linspace(0.0, 1.0, w, endpoint=False, dtype=np.float32)[None, :]
    v = np.linspace(0.0, 1.0, h, dtype=np.float32)[:, None]
    elev = (0.5 - v) * np.pi
    sin_e = np.sin(elev)
    az = (u * 2.0 * np.pi) - np.pi

    clouds = spherical_fbm(w, h, seed=1945, octaves=6)
    up_t = np.clip(sin_e, 0.0, 1.0)
    sky_mask = np.clip((sin_e + 0.04) / 0.10, 0.0, 1.0)

    zenith = np.array([0.28, 0.34, 0.40], dtype=np.float32)
    horizon = np.array([0.46, 0.47, 0.48], dtype=np.float32)
    sky = np.broadcast_to(
        horizon * (1.0 - np.power(up_t, 0.55))[..., None] + zenith * np.power(up_t, 0.55)[..., None],
        (h, w, 3),
    ).copy()

    # Heavy dramatic cloud modulation
    sky *= (0.68 + 0.48 * (1.0 - np.power(clouds, 1.2)))[..., None]

    # Restrained smoky sun/ember break on one side
    da = np.arctan2(np.sin(az - (-0.5)), np.cos(az - (-0.5)))
    warm_break = np.exp(-0.5 * (da / 0.72) ** 2) * np.exp(-np.maximum(0.0, elev) / 0.30)
    sky += warm_break[..., None] * np.array([0.55, 0.34, 0.18], dtype=np.float32) * (0.4 + 0.6 * (1.0 - clouds))[..., None]

    ground = np.array([0.13, 0.14, 0.14], dtype=np.float32)
    img = sky * sky_mask[..., None] + ground * (1.0 - sky_mask[..., None])
    return img


def main() -> None:
    night = build_night_raid_sky()
    night_path = OUT_DIR / "war-night-raid.hdr"
    write_hdr(night_path, night)
    print(f"Wrote {night_path} ({night_path.stat().st_size} bytes)")

    day = build_overcast_embers_sky()
    day_path = OUT_DIR / "war-overcast-embers.hdr"
    write_hdr(day_path, day)
    print(f"Wrote {day_path} ({day_path.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
