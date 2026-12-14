#!/usr/bin/env python3
"""Fetch real photo-scanned CC0 PBR textures & studio HDRIs from Poly Haven (api.polyhaven.com).

Packs directly into ShanghaiVR's glTFast PBR contract:
  - *_basecolor.png : sRGB photographic albedo (with optional subtle period color grading)
  - *_normal.png    : OpenGL tangent-space normal map (nor_gl)
  - *_orm.png       : R = AO, G = Roughness, B = Metallic (matches Poly Haven ARM!)
"""
from io import BytesIO
from pathlib import Path
import json
import urllib.request
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
TEX_OUTS = (
    ROOT / "unity-project" / "Assets" / "ShanghaiVR" / "Textures",
    ROOT / "assets" / "textures",
)
HDRI_OUT = ROOT / "unity-project" / "Assets" / "ShanghaiVR" / "Lighting"
UA = {"User-Agent": "ShanghaiVR-AssetPipeline/1.0"}


def fetch_json(url: str) -> dict:
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=25) as resp:
        return json.loads(resp.read())


def fetch_bytes(url: str) -> bytes:
    req = urllib.request.Request(url, headers=UA)
    with urllib.request.urlopen(req, timeout=45) as resp:
        return resp.read()


def pick_url(files_dict: dict, map_key: str, res: str = "1k") -> str | None:
    node = files_dict.get(map_key)
    if not isinstance(node, dict):
        return None
    res_node = node.get(res) or node.get("1k") or node.get("2k")
    if not isinstance(res_node, dict):
        return None
    for fmt in ("png", "jpg"):
        if fmt in res_node and "url" in res_node[fmt]:
            return res_node[fmt]["url"]
    return None


def download_pbr(asset_id: str, target_prefix: str, tint=(1.0, 1.0, 1.0),
                 desat: float = 0.0, rough_scale: float = 1.0, metal_override: float | None = None):
    files = fetch_json(f"https://api.polyhaven.com/files/{asset_id}")
    diff_url = pick_url(files, "Diffuse") or pick_url(files, "col") or pick_url(files, "col_01") or pick_url(files, "diff")
    nor_url = pick_url(files, "nor_gl")
    arm_url = pick_url(files, "arm")
    rough_url = pick_url(files, "Rough")
    ao_url = pick_url(files, "AO")

    if not diff_url or not nor_url:
        raise RuntimeError(f"Poly Haven asset {asset_id} missing Diffuse/nor_gl: keys={list(files.keys())}")

    diff_img = Image.open(BytesIO(fetch_bytes(diff_url))).convert("RGB")
    if diff_img.size != (1024, 1024):
        diff_img = diff_img.resize((1024, 1024), Image.Resampling.LANCZOS)
    arr = np.asarray(diff_img, dtype=np.float32) / 255.0
    if desat > 0.0:
        luma = arr[:, :, 0] * 0.299 + arr[:, :, 1] * 0.587 + arr[:, :, 2] * 0.114
        arr = arr * (1.0 - desat) + luma[:, :, None] * desat
    arr = np.clip(arr * np.array(tint, dtype=np.float32)[None, None, :], 0.0, 1.0)
    diff_out = Image.fromarray((arr * 255.0).astype(np.uint8), mode="RGB")

    nor_img = Image.open(BytesIO(fetch_bytes(nor_url))).convert("RGB")
    if nor_img.size != (1024, 1024):
        nor_img = nor_img.resize((1024, 1024), Image.Resampling.LANCZOS)

    if arm_url:
        arm_img = Image.open(BytesIO(fetch_bytes(arm_url))).convert("RGB")
        if arm_img.size != (1024, 1024):
            arm_img = arm_img.resize((1024, 1024), Image.Resampling.LANCZOS)
        orm = np.asarray(arm_img, dtype=np.float32) / 255.0
    else:
        ao = np.full((1024, 1024), 0.88, dtype=np.float32)
        rough = np.full((1024, 1024), 0.78, dtype=np.float32)
        if ao_url:
            ao_i = Image.open(BytesIO(fetch_bytes(ao_url))).convert("L").resize((1024, 1024), Image.Resampling.LANCZOS)
            ao = np.asarray(ao_i, dtype=np.float32) / 255.0
        if rough_url:
            r_i = Image.open(BytesIO(fetch_bytes(rough_url))).convert("L").resize((1024, 1024), Image.Resampling.LANCZOS)
            rough = np.asarray(r_i, dtype=np.float32) / 255.0
        metal = np.zeros((1024, 1024), dtype=np.float32)
        orm = np.stack([ao, rough, metal], axis=2)

    if rough_scale != 1.0:
        orm[:, :, 1] = np.clip(orm[:, :, 1] * rough_scale, 0.08, 0.98)
    if metal_override is not None:
        orm[:, :, 2] = np.full((1024, 1024), metal_override, dtype=np.float32)
    orm_out = Image.fromarray((np.clip(orm, 0.0, 1.0) * 255.0).astype(np.uint8), mode="RGB")

    for root in TEX_OUTS:
        for suffix, img in (("_basecolor.png", diff_out), ("_normal.png", nor_img), ("_orm.png", orm_out)):
            out_path = root / (target_prefix + suffix)
            out_path.parent.mkdir(parents=True, exist_ok=True)
            img.save(out_path, optimize=True)
    print(f"OK PBR [{asset_id}] -> {target_prefix}")


def download_hdri(asset_id: str, out_name: str, res: str = "2k"):
    files = fetch_json(f"https://api.polyhaven.com/files/{asset_id}")
    hdri_node = files.get("hdri", {})
    url = None
    for r in (res, "1k", "2k"):
        if r in hdri_node and "hdr" in hdri_node[r]:
            url = hdri_node[r]["hdr"]["url"]
            break
    if not url:
        raise RuntimeError(f"HDRI {asset_id} missing .hdr url")
    data = fetch_bytes(url)
    HDRI_OUT.mkdir(parents=True, exist_ok=True)
    out_path = HDRI_OUT / out_name
    out_path.write_bytes(data)
    print(f"OK HDRI [{asset_id}] -> {out_path.name} ({len(data)//1024} KB)")


def main():
    import sys
    resume = "--resume" in sys.argv
    if not resume:
        # Real studio daytime / Battlefield-1 golden-haze HDRIs
        download_hdri("kloofendal_48d_partly_cloudy_puresky", "bf1-daylight-clouds.hdr", res="2k")
        download_hdri("industrial_sunset_02_puresky", "bf1-golden-smoke.hdr", res="2k")
        download_hdri("kloofendal_overcast_puresky", "bf1-overcast-rain.hdr", res="2k")
        download_hdri("industrial_sunset_02_puresky", "bf1-industrial-sunset.hdr", res="2k")

    # Real photo-scanned 1K CC0 PBR textures mapped into ShanghaiVR's material library
    jobs = [
        ("brick_4", "environment/shanghai-grey-brick", (0.76, 0.80, 0.84), 0.72, 1.0, 0.0),
        ("plaster_brick_01", "environment/shanghai-red-brick", (0.95, 0.78, 0.72), 0.12, 1.0, 0.0),
        ("damaged_plaster", "environment/aged-plaster", (0.94, 0.91, 0.85), 0.18, 1.0, 0.0),
        ("cobblestone_floor_04", "environment/wet-cobble", (0.86, 0.88, 0.90), 0.25, 0.72, 0.0),
        ("cobblestone_02", "environment/stone-trim", (0.90, 0.90, 0.88), 0.40, 0.92, 0.0),
        ("dark_wooden_planks", "environment/wood-shutter", (0.88, 0.82, 0.76), 0.15, 0.95, 0.0),
        ("medieval_wood", "props/crate-wood", (0.96, 0.88, 0.76), 0.10, 0.95, 0.0),
        ("fabric_pattern_05", "environment/burlap", (0.86, 0.80, 0.66), 0.35, 1.15, 0.0),
        ("metal_plate_02", "items/gun-steel", (0.72, 0.76, 0.82), 0.55, 0.78, 0.88),
        ("fine_grained_wood", "items/walnut-wood", (0.72, 0.52, 0.38), 0.05, 0.78, 0.0),
        ("rusty_metal_02", "props/cast-iron", (0.72, 0.70, 0.68), 0.40, 0.92, 0.72),
        ("denim_fabric", "characters/soldier-uniform", (0.78, 0.74, 0.56), 0.45, 1.12, 0.0),
        ("denim_fabric_03", "characters/officer-uniform", (0.64, 0.62, 0.48), 0.45, 1.10, 0.0),
        ("brown_leather", "characters/leather-boots", (0.78, 0.62, 0.48), 0.15, 0.82, 0.0),
        ("blue_metal_plate", "characters/helmet-metal", (0.58, 0.62, 0.50), 0.52, 0.85, 0.68),
        ("marble_01", "environment/bank-marble", (0.96, 0.94, 0.88), 0.08, 0.72, 0.0),
        ("dirty_tiles", "environment/laboratory-tiles", (0.82, 0.90, 0.86), 0.12, 0.84, 0.0),
        ("old_wood_floor", "environment/interior-wood", (0.88, 0.78, 0.66), 0.10, 0.86, 0.0),
        ("grass_path_2", "environment/courtyard-grass", (0.82, 0.88, 0.72), 0.12, 1.05, 0.0),
        ("grey_roof_tiles", "environment/ceramic-roof", (0.76, 0.80, 0.82), 0.28, 0.92, 0.0),
        ("tatami_mat", "environment/tatami-woven", (0.94, 0.90, 0.72), 0.06, 1.08, 0.0),
    ]
    start_idx = 7 if resume else 0
    for job in jobs[start_idx:]:
        download_pbr(*job)
    print("ALL_POLYHAVEN_ASSETS_READY")


if __name__ == "__main__":
    main()
