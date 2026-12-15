#!/usr/bin/env python3
"""
Converts the downloaded high-detail Sketchfab external character GLBs in
art-source/external_chars/ into PICO 4 Ultra optimized, 19-bone-rigged,
Mixamo-animated character GLBs matching ShanghaiVR's exact runtime contracts:
  - soldier.glb      (from ija_shooter.glb — WW2 IJA Rifleman + Arisaka Type 38)
  - ija-mg.glb       (from ija_mg.glb — WW2 IJA Machine Gunner + Type 96 LMG)
  - officer.glb      (from ww2_officer.glb — localized 1937 Japanese Khaki Officer)
  - ronin.glb        (from ronin_samurai.glb — 3A Sculpted Ronin / SwordMaster)
  - boss-samurai.glb (from boss_samurai.glb — 3A Crimson O-Yoroi Oni Boss / Hattori)
  - ninja.glb        (from ninja.glb — 3A Rigged Shinobi)
  - bio-soldier.glb  (from bio_ozk.glb — 3A Military Gas-Mask NBC Bio-Soldier)
  - civilian.glb     (from civilian.glb — 1930s Coat Civilian / Hostage)
"""
import io
import json
import math
import os
import shutil
import struct
import numpy as np
from PIL import Image

from gltf_builder import GLBBuilder, MeshData, quat_from_euler_xyz
from cc0_human_builder import (
    BONE_NAMES,
    CC0,
    MixamoMocapClip,
    compute_smooth_normals,
    q_conj,
    q_from_axis_angle,
    q_mul,
    q_norm,
    q_rot_vec,
)
from gen_items_chars import add_curved_tube, pbr_paths

BASE = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
EXT_DIR = os.path.join(BASE, "art-source", "external_chars")
OUT_WEB = os.path.join(BASE, "assets", "models", "characters")
OUT_UNITY = os.path.join(BASE, "unity-project", "Assets", "ShanghaiVR", "Models", "characters")


# ---------------------------------------------------------------------------
# glTF 2.0 Reader Helpers
# ---------------------------------------------------------------------------
def read_glb(path):
    with open(path, "rb") as f:
        data = f.read()
    jlen = struct.unpack_from("<I", data, 12)[0]
    g = json.loads(data[20:20 + jlen])
    blen = struct.unpack_from("<I", data, 20 + jlen)[0]
    b = data[28 + jlen:28 + jlen + blen]
    return g, b


def read_accessor(g, b, idx):
    acc = g["accessors"][idx]
    bv = g["bufferViews"][acc["bufferView"]]
    off = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
    comps = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}[acc["type"]]
    dt = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}[acc["componentType"]]
    stride = bv.get("byteStride", 0)
    item_bytes = np.dtype(dt).itemsize * comps
    if stride and stride != item_bytes:
        raw = np.frombuffer(b, dtype=np.uint8, count=acc["count"] * stride, offset=off).reshape(acc["count"], stride)
        arr = np.frombuffer(np.ascontiguousarray(raw[:, :item_bytes]).tobytes(), dtype=dt)
        arr = arr.reshape(acc["count"], comps) if comps > 1 else arr
    else:
        arr = np.frombuffer(b, dtype=dt, count=acc["count"] * comps, offset=off)
        arr = arr.reshape(acc["count"], comps) if comps > 1 else arr
    if acc.get("normalized", False):
        if dt == np.uint8:
            arr = arr.astype(np.float32) / 255.0
        elif dt == np.uint16:
            arr = arr.astype(np.float32) / 65535.0
    return arr


def node_local_matrix(nd):
    if "matrix" in nd:
        return np.array(nd["matrix"], dtype=np.float64).reshape(4, 4).T
    M = np.eye(4, dtype=np.float64)
    t = nd.get("translation", [0.0, 0.0, 0.0])
    r = nd.get("rotation", [0.0, 0.0, 0.0, 1.0])
    s = nd.get("scale", [1.0, 1.0, 1.0])
    x, y, z, w = r
    R = np.array([
        [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
        [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
        [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)],
    ], dtype=np.float64)
    M[:3, :3] = R * np.array(s, dtype=np.float64)[None, :]
    M[:3, 3] = t
    return M


def compute_world_matrices(g):
    nodes = g.get("nodes", [])
    parent = [-1] * len(nodes)
    for i, nd in enumerate(nodes):
        for c in nd.get("children", []):
            parent[c] = i
    wm = [None] * len(nodes)

    def get(i):
        if wm[i] is None:
            M = node_local_matrix(nodes[i])
            wm[i] = M if parent[i] < 0 else get(parent[i]) @ M
        return wm[i]

    for i in range(len(nodes)):
        get(i)
    return wm, parent


# ---------------------------------------------------------------------------
# Texture & Material Conversion (PICO 4 Ultra VRAM Optimization)
# ---------------------------------------------------------------------------
def localize_officer_texture(im):
    """Erase WWII German armband & Iron Cross and shift grey wool into authentic 1937 Japanese Khaki Officer uniform."""
    arr = np.array(im.convert("RGB"), dtype=np.float32)
    h, w, _ = arr.shape
    sx, sy = w / 1024.0, h / 1024.0

    # 1. Replace red armband + emblem on left sleeve (x: 175..260, y: 655..910) with adjacent sleeve cloth
    x0, x1 = int(175 * sx), int(260 * sx)
    y0, y1 = int(655 * sy), int(910 * sy)
    src_x0 = int(90 * sx)
    arr[y0:y1, x0:x1] = arr[y0:y1, src_x0:src_x0 + (x1 - x0)]

    # 2. Replace Iron Cross collar patch (x: 668..805, y: 345..495) with khaki wool sample from top tunic
    ix0, ix1 = int(668 * sx), int(805 * sx)
    iy0, iy1 = int(345 * sy), int(495 * sy)
    arr[iy0:iy1, ix0:ix1] = arr[int(40 * sy):int(40 * sy) + (iy1 - iy0), int(200 * sx):int(200 * sx) + (ix1 - ix0)]

    # 3. Also clean tiny red ribbon at chest button (x: 512..540, y: 268..296)
    rx0, rx1 = int(512 * sx), int(542 * sx)
    ry0, ry1 = int(266 * sy), int(298 * sy)
    arr[ry0:ry1, rx0:rx1] = arr[ry0:ry1, rx0 - (rx1 - rx0):rx0]

    # 4. Warm-tint neutral grey uniform cloth to 1937 Japanese Officer Khaki-Olive (leave face/skin & brown leather intact)
    yy, xx = np.mgrid[0:h, 0:w]
    is_face = (xx > int(705 * sx)) & (yy > int(660 * sy))
    r, g, b = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2]
    sat = (np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)) / np.maximum(np.maximum(np.maximum(r, g), b), 1.0)
    is_cloth = (~is_face) & (sat < 0.24) & (r > 12)
    arr[is_cloth, 0] = np.clip(arr[is_cloth, 0] * 1.48 + 10.0, 0, 255)
    arr[is_cloth, 1] = np.clip(arr[is_cloth, 1] * 1.38 + 8.0, 0, 255)
    arr[is_cloth, 2] = np.clip(arr[is_cloth, 2] * 0.96, 0, 255)
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8))


OUT_EXT_TEX = os.path.join(BASE, "unity-project", "Assets", "ShanghaiVR", "Textures", "characters", "ext")


def copy_materials(src_g, src_b, builder, prefix, max_albedo=1024, max_aux=512, tex_hook=None):
    """Import all materials from src_g into builder AND export crisp resized external PNGs to
    unity-project/Assets/ShanghaiVR/Textures/characters/ext/ so Unity batchmode (-nographics)
    imports them cleanly with full sRGB/NormalMap/ASTC PICO 4 Ultra settings."""
    os.makedirs(OUT_EXT_TEX, exist_ok=True)
    tex_cache = {}

    def load_pil(src_tex_idx, role):
        src_tex = src_g["textures"][src_tex_idx]
        src_img = src_g["images"][src_tex["source"]]
        bv = src_g["bufferViews"][src_img["bufferView"]]
        raw = src_b[bv.get("byteOffset", 0):bv.get("byteOffset", 0) + bv["byteLength"]]
        im = Image.open(io.BytesIO(raw))
        has_alpha = im.mode in ("RGBA", "LA") and (role == "albedo")
        if has_alpha:
            a_ext = im.convert("RGBA").getchannel("A").getextrema()
            has_alpha = (a_ext[0] < 235)
        max_dim = max_albedo if role in ("albedo", "normal") else max_aux
        if max(im.size) > max_dim:
            scale = max_dim / max(im.size)
            im = im.resize((max(4, int(im.size[0] * scale)), max(4, int(im.size[1] * scale))), Image.LANCZOS)
        if tex_hook is not None and role == "albedo":
            im = tex_hook(im)
        return im, has_alpha

    def embed_small(src_tex_idx, role):
        key = (src_tex_idx, role)
        if key in tex_cache:
            return tex_cache[key]
        im, has_alpha = load_pil(src_tex_idx, role)
        # Keep embedded preview compact (256px) since Unity binds the full-res ASTC external PNGs
        if max(im.size) > 256:
            sc = 256.0 / max(im.size)
            im_s = im.resize((max(4, int(im.size[0] * sc)), max(4, int(im.size[1] * sc))), Image.LANCZOS)
        else:
            im_s = im
        buf = io.BytesIO()
        im_s.convert("RGBA" if has_alpha else "RGB").save(buf, format="PNG", optimize=True)
        dst_tex = builder.add_image_bytes(buf.getvalue(), "image/png")
        tex_cache[key] = (dst_tex, has_alpha)
        return dst_tex, has_alpha

    mat_map = {}
    for mi, m in enumerate(src_g.get("materials", [])):
        raw_nm = "".join(ch if ch.isalnum() or ch == "_" else "_" for ch in m.get("name", "Mat"))
        mname = f"{prefix}_{mi}_{raw_nm}"
        pbr_src = m.get("pbrMetallicRoughness", {})
        pbr_dst = {
            "baseColorFactor": list(pbr_src.get("baseColorFactor", [1.0, 1.0, 1.0, 1.0])),
            "metallicFactor": float(pbr_src.get("metallicFactor", 0.0 if "metallicRoughnessTexture" not in pbr_src else 1.0)),
            "roughnessFactor": float(pbr_src.get("roughnessFactor", 0.78 if "metallicRoughnessTexture" not in pbr_src else 1.0)),
        }
        has_real_alpha = False
        if "baseColorTexture" in pbr_src:
            t_idx = pbr_src["baseColorTexture"]["index"]
            dst_tex, has_real_alpha = embed_small(t_idx, "albedo")
            pbr_dst["baseColorTexture"] = {"index": dst_tex}
            im_full, ha = load_pil(t_idx, "albedo")
            im_full.convert("RGBA" if ha else "RGB").save(
                os.path.join(OUT_EXT_TEX, f"{mname}_basecolor.png"), optimize=True
            )
        if "metallicRoughnessTexture" in pbr_src:
            t_idx = pbr_src["metallicRoughnessTexture"]["index"]
            dst_tex, _ = embed_small(t_idx, "orm")
            pbr_dst["metallicRoughnessTexture"] = {"index": dst_tex}
            im_full, _ = load_pil(t_idx, "orm")
            im_full.convert("RGB").save(
                os.path.join(OUT_EXT_TEX, f"{mname}_orm.png"), optimize=True
            )
        dst = {"name": mname, "pbrMetallicRoughness": pbr_dst}
        if "normalTexture" in m:
            t_idx = m["normalTexture"]["index"]
            dst_tex, _ = embed_small(t_idx, "normal")
            nt = {"index": dst_tex}
            if "scale" in m["normalTexture"]:
                nt["scale"] = float(m["normalTexture"]["scale"])
            dst["normalTexture"] = nt
            im_full, _ = load_pil(t_idx, "normal")
            im_full.convert("RGB").save(
                os.path.join(OUT_EXT_TEX, f"{mname}_normal.png"), optimize=True
            )
        if "occlusionTexture" in m:
            t_idx = m["occlusionTexture"]["index"]
            dst_tex, _ = embed_small(t_idx, "orm")
            ot = {"index": dst_tex}
            if "strength" in m["occlusionTexture"]:
                ot["strength"] = float(m["occlusionTexture"]["strength"])
            dst["occlusionTexture"] = ot
            orm_path = os.path.join(OUT_EXT_TEX, f"{mname}_orm.png")
            if not os.path.exists(orm_path):
                im_full, _ = load_pil(t_idx, "orm")
                im_full.convert("RGB").save(orm_path, optimize=True)
        if m.get("doubleSided", False):
            dst["doubleSided"] = True
        if has_real_alpha and m.get("alphaMode") in ("MASK", "BLEND"):
            dst["alphaMode"] = "MASK"
            dst["alphaCutoff"] = 0.45
        mat_map[mi] = builder.add_material_dict(dst)
    return mat_map


# ---------------------------------------------------------------------------
# Skeleton, Auto-Skinning & Mixamo Retargeting Helpers
# ---------------------------------------------------------------------------
class SimpleRigContext:
    def __init__(self, bone_defs):
        self.bone_defs = bone_defs


def mat3_to_quat(R):
    tr = float(R[0, 0] + R[1, 1] + R[2, 2])
    if tr > 0.0:
        s = math.sqrt(tr + 1.0) * 2.0
        return q_norm(np.array([(R[2, 1] - R[1, 2]) / s, (R[0, 2] - R[2, 0]) / s, (R[1, 0] - R[0, 1]) / s, 0.25 * s]))
    if R[0, 0] > R[1, 1] and R[0, 0] > R[2, 2]:
        s = math.sqrt(1.0 + R[0, 0] - R[1, 1] - R[2, 2]) * 2.0
        return q_norm(np.array([0.25 * s, (R[0, 1] + R[1, 0]) / s, (R[0, 2] + R[2, 0]) / s, (R[2, 1] - R[1, 2]) / s]))
    if R[1, 1] > R[2, 2]:
        s = math.sqrt(1.0 + R[1, 1] - R[0, 0] - R[2, 2]) * 2.0
        return q_norm(np.array([(R[0, 1] + R[1, 0]) / s, 0.25 * s, (R[1, 2] + R[2, 1]) / s, (R[0, 2] - R[2, 0]) / s]))
    s = math.sqrt(1.0 + R[2, 2] - R[0, 0] - R[1, 1]) * 2.0
    return q_norm(np.array([(R[0, 2] + R[2, 0]) / s, (R[1, 2] + R[2, 1]) / s, 0.25 * s, (R[1, 0] - R[0, 1]) / s]))


def align_weapon_for_rig(ctx, clips_dict):
    """Compute exact palm-to-palm WeaponMount (pos, rot) in Hand_R local space and fine-tune Hand_R
    keyframes so the rifle stays cleanly inside BOTH hands on every frame of idle/walk/aim."""
    dir_r = np.array(ctx.bone_defs[12][2]) - np.array(ctx.bone_defs[11][2])
    dir_r /= max(np.linalg.norm(dir_r), 1e-6)
    dir_l = np.array(ctx.bone_defs[8][2]) - np.array(ctx.bone_defs[7][2])
    dir_l /= max(np.linalg.norm(dir_l), 1e-6)
    cgR_loc = dir_r * 0.062
    cgL_loc = dir_l * 0.062

    def eval_fk(hts, lrots, fi):
        wpos, wrot = [None] * 19, [None] * 19
        for bi, (_, parent, rp) in enumerate(ctx.bone_defs):
            q = np.array(lrots[bi][fi], dtype=np.float64)
            if parent < 0:
                wpos[bi] = np.array(hts[fi], dtype=np.float64)
                wrot[bi] = q
            else:
                lp = np.array(rp, dtype=np.float64) - np.array(ctx.bone_defs[parent][2], dtype=np.float64)
                wpos[bi] = wpos[parent] + q_rot_vec(wrot[parent], lp)
                wrot[bi] = q_norm(q_mul(wrot[parent], q))
        return wpos, wrot, wpos[12] + q_rot_vec(wrot[12], cgR_loc), wpos[8] + q_rot_vec(wrot[8], cgL_loc)

    dirs_local, ups_local = [], []
    for cname in ("idle", "walk"):
        _, hts, lrots = clips_dict[cname]
        for fi in range(len(hts)):
            _, wrot, pR, pL = eval_fk(hts, lrots, fi)
            d_w = pL - pR
            d_w /= max(np.linalg.norm(d_w), 1e-6)
            dirs_local.append(q_rot_vec(q_conj(wrot[12]), d_w))
            ups_local.append(q_rot_vec(q_conj(wrot[12]), np.array([0.0, 1.0, 0.0])))

    z_loc = np.mean(dirs_local, axis=0)
    z_loc /= max(np.linalg.norm(z_loc), 1e-6)
    y_loc = np.mean(ups_local, axis=0)
    y_loc -= np.dot(y_loc, z_loc) * z_loc
    y_loc /= max(np.linalg.norm(y_loc), 1e-6)
    x_loc = np.cross(y_loc, z_loc)
    x_loc /= max(np.linalg.norm(x_loc), 1e-6)
    q_wm = mat3_to_quat(np.column_stack([x_loc, y_loc, z_loc]))

    aligned = {}
    for cname, (ts, hts, lrots) in clips_dict.items():
        new_lrots = {bi: list(qs) for bi, qs in lrots.items()}
        new_hr = []
        for fi in range(len(hts)):
            wpos, wrot, _, pL = eval_fk(hts, new_lrots, fi)
            q_hr_w = wrot[12]
            for _ in range(2):
                pR_cur = wpos[12] + q_rot_vec(q_hr_w, cgR_loc)
                d_t = pL - pR_cur
                d_t /= max(np.linalg.norm(d_t), 1e-6)
                u_w = np.array([0.0, 1.0, 0.0])
                y_w = u_w - np.dot(u_w, d_t) * d_t
                y_w /= max(np.linalg.norm(y_w), 1e-6)
                x_w = np.cross(y_w, d_t)
                x_w /= max(np.linalg.norm(x_w), 1e-6)
                q_rifle = mat3_to_quat(np.column_stack([x_w, y_w, d_t]))
                q_hr_w = q_norm(q_mul(q_rifle, q_conj(q_wm)))
            q_hr_loc = q_norm(q_mul(q_conj(wrot[11]), q_hr_w))
            if new_hr and float(np.dot(new_hr[-1], q_hr_loc)) < 0.0:
                q_hr_loc = -q_hr_loc
            new_hr.append([float(x) for x in q_hr_loc])
        new_lrots[12] = new_hr
        aligned[cname] = (ts, hts, new_lrots)

    return [float(x) for x in cgR_loc], [float(x) for x in q_wm], aligned


def build_rifle_mesh(builder, is_lmg=False):
    """Build crisp WW2 Arisaka Type 38 rifle (or Type 96 LMG with top curved mag & bipod)."""
    m_gun = builder.add_pbr_material("EnemyGunSteel", *pbr_paths("items", "gun-steel"))
    m_wood = builder.add_pbr_material("EnemyGunWood", *pbr_paths("items", "walnut-wood"))
    m_brass = builder.add_pbr_material("UniformBrass", *pbr_paths("items", "aged-brass"))
    g_steel, g_wood, g_brass = MeshData(), MeshData(), MeshData()
    add_curved_tube(
        g_wood,
        [(0, -0.045, -0.34), (0, -0.022, -0.18), (0, 0.0, 0.04), (0, 0.008, 0.36), (0, 0.012, 0.58)],
        [(0.020, 0.056), (0.019, 0.040), (0.022, 0.032), (0.020, 0.024), (0.017, 0.019)],
        segs=12,
    )
    g_steel.add_box(0, -0.045, -0.344, 0.042, 0.114, 0.009)
    g_steel.add_cylinder(0, 0.028, 0.08, 0.017, 0.017, 0.24, segs=14, rx=math.pi / 2)
    g_steel.add_box(0.026, 0.026, -0.01, 0.044, 0.009, 0.010)
    g_steel.add_sphere(0.050, 0.026, -0.01, 0.012, 0.012, 0.012, segs=10, rings=8)
    g_steel.add_cylinder(0, 0.028, 0.48, 0.012 if is_lmg else 0.010, 0.010 if is_lmg else 0.009, 0.64, segs=14, rx=math.pi / 2)
    if is_lmg:
        # Japanese Type 96 LMG: finned cooling barrel, top curved box magazine, carry handle, folded bipod!
        for k in range(10):
            g_steel.add_cylinder(0, 0.028, 0.24 + k * 0.028, 0.018, 0.018, 0.010, segs=12, rx=math.pi / 2)
        g_steel.add_box(0, 0.115, 0.14, 0.028, 0.175, 0.072, rx=-0.16)
        g_steel.add_cylinder(0, 0.028, 0.78, 0.018, 0.012, 0.07, segs=12, rx=math.pi / 2)
        g_steel.add_box(0, -0.015, 0.56, 0.016, 0.016, 0.28)
        g_brass.add_box(0.022, 0.055, 0.08, 0.012, 0.024, 0.035)
    else:
        g_steel.add_box(0, 0.048, 0.22, 0.018, 0.016, 0.055)
        g_steel.add_cylinder(0, 0.006, 0.56, 0.004, 0.004, 0.38, segs=8, rx=math.pi / 2)
        for bz in (0.36, 0.58):
            g_steel.add_box(0, 0.018, bz, 0.038, 0.046, 0.018)
        g_steel.add_box(0, 0.044, 0.76, 0.006, 0.020, 0.012)
        g_brass.add_box(0, -0.006, 0.70, 0.022, 0.046, 0.014)
        g_steel.add_box(0, -0.012, 0.88, 0.008, 0.024, 0.34)
    return builder.add_mesh("EnemySMG", [(g_steel, m_gun), (g_wood, m_wood), (g_brass, m_brass)])


def compute_auto_skin_weights(verts, tris, bone_defs, allow_arms=True):
    """Smooth, region-gated anatomical 4-bone skinning for static standing WW2 character meshes."""
    n = len(verts)
    w19 = np.zeros((n, 19), dtype=np.float32)

    pts = [np.array(b[2], dtype=np.float64) for b in bone_defs]
    hips_y = pts[0][1]
    neck_y = pts[3][1]
    sh_x = abs(pts[6][0])  # UpperArm_L X

    def seg_dist_t(p_arr, a, b):
        ab = b - a
        ab2 = max(float(np.dot(ab, ab)), 1e-8)
        t = np.clip(np.sum((p_arr - a) * ab, axis=1) / ab2, 0.0, 1.0)
        proj = a + t[:, None] * ab
        d = np.linalg.norm(p_arr - proj, axis=1)
        return d, t

    head_top = pts[4] + np.array([0.0, 0.22, 0.0])
    hand_l_end = pts[8] + (pts[8] - pts[7]) * 0.45
    hand_r_end = pts[12] + (pts[12] - pts[11]) * 0.45
    foot_l_end = pts[15] + np.array([0.0, -0.08, 0.14])
    foot_r_end = pts[18] + np.array([0.0, -0.08, 0.14])

    x, y = verts[:, 0], verts[:, 1]
    if allow_arms:
        # Diagonal arm-separation envelope following the A-pose shoulder->wrist slope:
        # at shoulder y=1.35: |x| > 0.17; at waist y=0.95: |x| > 0.35 (never grabs hip holster/pouches!)
        arm_min_x = sh_x * 0.95 + np.maximum(0.0, 1.32 - y) * 0.46
        arm_l_mask = (x > arm_min_x) & (y > 0.88) & (y < neck_y + 0.08)
        arm_r_mask = (x < -arm_min_x) & (y > 0.88) & (y < neck_y + 0.08)
    else:
        arm_l_mask = np.zeros(n, dtype=bool)
        arm_r_mask = np.zeros(n, dtype=bool)
    leg_l_mask = (~arm_l_mask) & (~arm_r_mask) & (y < hips_y - 0.04) & (x >= 0.0)
    leg_r_mask = (~arm_l_mask) & (~arm_r_mask) & (y < hips_y - 0.04) & (x < 0.0)
    head_mask = (~arm_l_mask) & (~arm_r_mask) & (y > neck_y - 0.03)
    torso_mask = ~(arm_l_mask | arm_r_mask | leg_l_mask | leg_r_mask | head_mask)

    def assign_chain(mask, chain_segs, sigma=0.075):
        idx = np.nonzero(mask)[0]
        if len(idx) == 0:
            return
        pv = verts[idx]
        scores = np.zeros((len(idx), len(chain_segs)), dtype=np.float64)
        for ci, (a, b, bi) in enumerate(chain_segs):
            d, _ = seg_dist_t(pv, a, b)
            scores[:, ci] = np.exp(-((d / sigma) ** 2))
        ssum = scores.sum(axis=1, keepdims=True)
        scores = np.where(ssum > 1e-12, scores / np.maximum(ssum, 1e-12), 1.0 / len(chain_segs))
        for ci, (_, _, bi) in enumerate(chain_segs):
            w19[idx, bi] += scores[:, ci].astype(np.float32)

    assign_chain(arm_l_mask, [
        (pts[5], pts[6], 5),
        (pts[6], pts[7], 6),
        (pts[7], pts[8], 7),
        (pts[8], hand_l_end, 8),
    ], sigma=0.065)
    assign_chain(arm_r_mask, [
        (pts[9], pts[10], 9),
        (pts[10], pts[11], 10),
        (pts[11], pts[12], 11),
        (pts[12], hand_r_end, 12),
    ], sigma=0.065)
    assign_chain(leg_l_mask, [
        (pts[0], pts[13], 0),
        (pts[13], pts[14], 13),
        (pts[14], pts[15], 14),
        (pts[15], foot_l_end, 15),
    ], sigma=0.085)
    assign_chain(leg_r_mask, [
        (pts[0], pts[16], 0),
        (pts[16], pts[17], 16),
        (pts[17], pts[18], 17),
        (pts[18], foot_r_end, 18),
    ], sigma=0.085)
    assign_chain(head_mask, [
        (pts[2], pts[3], 2),
        (pts[3], pts[4], 3),
        (pts[4], head_top, 4),
    ], sigma=0.055)
    assign_chain(torso_mask, [
        (pts[0] - np.array([0, 0.08, 0]), pts[1], 0),
        (pts[1], pts[2], 1),
        (pts[2], pts[3], 2),
    ], sigma=0.11)

    # Topological edge-neighbor smoothing (3 passes) so joint transitions deform seamlessly
    if len(tris) > 0:
        adj = [[] for _ in range(n)]
        for a, b, c in tris:
            adj[a].append(b); adj[a].append(c)
            adj[b].append(a); adj[b].append(c)
            adj[c].append(a); adj[c].append(b)
        for _ in range(3):
            nw = w19.copy()
            for vi in range(n):
                nbrs = adj[vi]
                if nbrs:
                    nw[vi] = 0.55 * w19[vi] + 0.45 * w19[nbrs].mean(axis=0)
            w19 = nw

    top4_i = np.argsort(-w19, axis=1)[:, :4]
    top4_w = np.take_along_axis(w19, top4_i, axis=1)
    s = top4_w.sum(axis=1, keepdims=True)
    top4_w = np.where(s > 1e-6, top4_w / np.maximum(s, 1e-6), np.array([1.0, 0.0, 0.0, 0.0], dtype=np.float32))
    return [tuple(int(x) for x in r) for r in top4_i], [tuple(float(x) for x in r) for r in top4_w]


def load_mocap_sources():
    dive = os.path.join(CC0, "mocap_dive_soldier.glb")
    three = os.path.join(CC0, "mocap_three_soldier.glb")
    return {
        "idle": MixamoMocapClip(dive, "soldier_idle", "soldier_tpose"),
        "walk": MixamoMocapClip(dive, "soldier_forward", "soldier_tpose"),
        "civilian_walk": MixamoMocapClip(three, "Walk", "TPose"),
        "death": MixamoMocapClip(dive, "soldier_death1", "soldier_tpose"),
    }


def retarget_all_clips(ctx, mocap_src, has_gun=False):
    raw = {
        "idle": mocap_src["idle"].retarget(ctx, num_samples=16, duration_override=2.0, loop=True),
        "walk": mocap_src["walk"].retarget(ctx, num_samples=16, duration_override=0.72, loop=True),
        "civilian_walk": mocap_src["civilian_walk"].retarget(ctx, num_samples=16, duration_override=0.96, loop=True),
        "death": mocap_src["death"].retarget(ctx, num_samples=16, duration_override=0.92, loop=False, keep_root_xz=True, max_time=1.35),
    }
    ts_i, hts_i, lrots_i = raw["idle"]
    aim_rots = {}
    for bi in range(19):
        qs = []
        for qv in lrots_i[bi]:
            q_cur = np.array(qv, dtype=np.float64)
            if bi == 2:
                q_cur = q_norm(q_mul(q_cur, q_from_axis_angle([1.0, 0.0, 0.0], -0.05)))
            elif bi in (6, 10):
                q_cur = q_norm(q_mul(q_from_axis_angle([1.0, 0.0, 0.0], -0.08), q_cur))
            qs.append([float(x) for x in q_cur])
        aim_rots[bi] = qs

    if has_gun:
        wm_pos, wm_rot, aligned = align_weapon_for_rig(
            ctx, {"idle": raw["idle"], "walk": raw["walk"], "aim": (ts_i, hts_i, aim_rots)}
        )
        raw["idle"] = aligned["idle"]
        raw["walk"] = aligned["walk"]
        raw["aim"] = aligned["aim"]
    else:
        wm_pos = [0.0, 0.0, 0.0]
        wm_rot = [0.0, 0.0, 0.0, 1.0]
        raw["aim"] = (ts_i, hts_i, aim_rots)
    return raw, wm_pos, wm_rot


def assemble_character_glb(out_name, builder, mesh_prims, bone_defs, mocap_src, has_gun=False, is_lmg=False):
    ctx = SimpleRigContext(bone_defs)
    clips, wm_pos, wm_rot = retarget_all_clips(ctx, mocap_src, has_gun=has_gun)

    m_char = builder.add_mesh(os.path.splitext(out_name)[0] + "_Mesh", mesh_prims)
    children_map = {i: [] for i in range(len(bone_defs))}
    for i, (_, p, _) in enumerate(bone_defs):
        if p >= 0:
            children_map[p].append(i)

    bn, ibms = [], []
    for i, (name, p, wpos) in enumerate(bone_defs):
        lpos = wpos if p < 0 else tuple(wpos[k] - bone_defs[p][2][k] for k in range(3))
        bn.append(builder.add_node(name, translation=list(lpos), is_root=False))
        ibm = np.eye(4, dtype=np.float32)
        ibm[0, 3], ibm[1, 3], ibm[2, 3] = -wpos[0], -wpos[1], -wpos[2]
        ibms.append(ibm)

    n_head_anchor = builder.add_node("HeadHitAnchor", translation=[0.0, 0.08, 0.01], is_root=False)
    n_torso_anchor = builder.add_node("TorsoHitAnchor", translation=[0.0, 0.08, 0.0], is_root=False)
    n_muzzle = builder.add_node("MuzzlePoint", translation=[0.0, 0.028, 0.80 if has_gun else 0.18], is_root=False)
    m_gun = build_rifle_mesh(builder, is_lmg=is_lmg) if has_gun else None
    n_weapon = builder.add_node(
        "WeaponMount",
        mesh=m_gun,
        translation=wm_pos,
        rotation=wm_rot,
        children=[n_muzzle],
        is_root=False,
    )

    for i in range(len(bone_defs)):
        ch = [bn[c] for c in children_map[i]]
        if i == 4:
            ch.append(n_head_anchor)
        elif i == 2:
            ch.append(n_torso_anchor)
        elif i == 12:
            ch.append(n_weapon)
        if ch:
            builder.nodes[bn[i]]["children"] = ch

    skin_idx = builder.add_skin("CharacterRig", bn, ibms)
    n_mesh = builder.add_node("CharacterMesh", mesh=m_char, skin=skin_idx, is_root=False)
    root_name = os.path.splitext(out_name)[0].replace("-", "_").title() + "_Root"
    builder.add_node(root_name, children=[bn[0], n_mesh], is_root=True)

    def add_clip(cname, data):
        ts, hts, lrots = data
        chs = [(bn[0], "translation", ts, hts)]
        for bi in range(19):
            chs.append((bn[bi], "rotation", ts, lrots[bi]))
        builder.add_animation(cname, chs)

    add_clip("idle", clips["idle"])
    add_clip("walk", clips["walk"])
    add_clip("aim", clips["aim"])

    aim_rots = clips["aim"][2]

    def q_mul_base(bi, rx, ry, rz):
        base_q = np.array(aim_rots[bi][0], dtype=np.float64)
        dq = np.array(quat_from_euler_xyz(rx, ry, rz), dtype=np.float64)
        return [float(x) for x in q_norm(q_mul(base_q, dq))]

    tf = [0.0, 0.06, 0.14, 0.28]
    builder.add_animation("fire", [
        (bn[2], "rotation", tf, [q_mul_base(2, 0.0, 0.0, 0.0), q_mul_base(2, -0.15, 0.0, 0.0), q_mul_base(2, -0.05, 0.0, 0.0), q_mul_base(2, 0.0, 0.0, 0.0)]),
        (bn[4], "rotation", tf, [q_mul_base(4, 0.0, 0.0, 0.0), q_mul_base(4, -0.08, 0.0, 0.0), q_mul_base(4, -0.02, 0.0, 0.0), q_mul_base(4, 0.0, 0.0, 0.0)]),
        (bn[10], "rotation", tf, [q_mul_base(10, 0.0, 0.0, 0.0), q_mul_base(10, -0.20, 0.0, 0.0), q_mul_base(10, -0.07, 0.0, 0.0), q_mul_base(10, 0.0, 0.0, 0.0)]),
    ])
    th = [0.0, 0.09, 0.20, 0.36]
    builder.add_animation("hit", [
        (bn[1], "rotation", th, [q_mul_base(1, 0.0, 0.0, 0.0), q_mul_base(1, -0.32, 0.22, -0.10), q_mul_base(1, -0.14, 0.08, -0.04), q_mul_base(1, 0.0, 0.0, 0.0)]),
        (bn[4], "rotation", th, [q_mul_base(4, 0.0, 0.0, 0.0), q_mul_base(4, -0.28, -0.18, 0.0), q_mul_base(4, -0.10, -0.06, 0.0), q_mul_base(4, 0.0, 0.0, 0.0)]),
    ])
    add_clip("death", clips["death"])
    tc = [0.0, 0.25, 0.55]
    builder.add_animation("capture", [
        (bn[1], "rotation", tc, [q_mul_base(1, 0.0, 0.0, 0.0), q_mul_base(1, -0.18, 0.12, 0.0), q_mul_base(1, -0.24, 0.15, 0.0)]),
        (bn[4], "rotation", tc, [q_mul_base(4, 0.0, 0.0, 0.0), q_mul_base(4, -0.12, -0.10, 0.0), q_mul_base(4, -0.16, -0.12, 0.0)]),
    ])
    add_clip("civilian_walk", clips["civilian_walk"])

    dst_web = os.path.join(OUT_WEB, out_name)
    meta = builder.save(dst_web)
    dst_unity = os.path.join(OUT_UNITY, out_name)
    os.makedirs(os.path.dirname(dst_unity), exist_ok=True)
    shutil.copy2(dst_web, dst_unity)
    return meta


# ---------------------------------------------------------------------------
# Converter 1: Static WW2 External Models -> Auto-Skinned 19-Bone Rig
# ---------------------------------------------------------------------------
def convert_static_character(src_file, out_name, prefix, R_align, target_height, mocap_src,
                             has_gun=True, is_lmg=False, tex_hook=None):
    src_g, src_b = read_glb(os.path.join(EXT_DIR, src_file))
    wm, _ = compute_world_matrices(src_g)
    builder = GLBBuilder()
    mat_map = copy_materials(src_g, src_b, builder, prefix, max_albedo=1024, max_aux=512, tex_hook=tex_hook)

    # Collect all transformed primitives
    raw_prims = []
    all_pts = []
    for ni, nd in enumerate(src_g.get("nodes", [])):
        if "mesh" not in nd:
            continue
        M = wm[ni]
        R_nrm = np.linalg.inv(M[:3, :3]).T
        for p in src_g["meshes"][nd["mesh"]].get("primitives", []):
            pos = read_accessor(src_g, src_b, p["attributes"]["POSITION"]).astype(np.float64)
            wpos = (M[:3, :3] @ pos.T).T + M[:3, 3]
            wpos = (R_align @ wpos.T).T
            if "NORMAL" in p["attributes"]:
                nrm = read_accessor(src_g, src_b, p["attributes"]["NORMAL"]).astype(np.float64)
                wnrm = (R_nrm @ nrm.T).T
                wnrm = (R_align @ wnrm.T).T
                nl = np.linalg.norm(wnrm, axis=1, keepdims=True)
                wnrm = np.divide(wnrm, np.maximum(nl, 1e-6))
            else:
                wnrm = np.tile(np.array([[0.0, 1.0, 0.0]]), (len(pos), 1))
            if "TEXCOORD_0" in p["attributes"]:
                uv = read_accessor(src_g, src_b, p["attributes"]["TEXCOORD_0"]).astype(np.float32)
            else:
                uv = np.zeros((len(pos), 2), dtype=np.float32)
            if "indices" in p:
                idx = read_accessor(src_g, src_b, p["indices"]).astype(np.int32).ravel()
            else:
                idx = np.arange(len(pos), dtype=np.int32)
            all_pts.append(wpos)
            raw_prims.append((wpos, wnrm, uv, idx, mat_map.get(p.get("material", 0), 0)))

    cat = np.vstack(all_pts)
    y_min, y_max = float(cat[:, 1].min()), float(cat[:, 1].max())
    scale = target_height / max(y_max - y_min, 1e-4)
    # Center X & Z on torso core (y in 45%..75% of height, |x| < 20% height)
    core = cat[(cat[:, 1] > y_min + 0.45 * (y_max - y_min)) & (cat[:, 1] < y_min + 0.75 * (y_max - y_min))]
    cx = float(np.median(core[:, 0]))
    cz = float(np.median(core[:, 2]))

    def norm_pts(v):
        out = v.copy()
        out[:, 0] = (out[:, 0] - cx) * scale
        out[:, 1] = (out[:, 1] - y_min) * scale
        out[:, 2] = (out[:, 2] - cz) * scale
        return out

    norm_cat = norm_pts(cat)
    # Measure actual hand tips in normalized meters for exact A-pose arm vectors!
    l_ext = norm_cat[norm_cat[:, 0] > norm_cat[:, 0].max() - 0.07]
    r_ext = norm_cat[norm_cat[:, 0] < norm_cat[:, 0].min() + 0.07]
    l_tip = l_ext.mean(axis=0)
    r_tip = r_ext.mean(axis=0)
    # Wrist is ~0.07m inward from fingertip toward shoulder
    sh_y = target_height * 0.805
    sh_l = np.array([0.175, sh_y, 0.0])
    sh_r = np.array([-0.175, sh_y, 0.0])
    hand_l = sh_l + (l_tip - sh_l) * 0.84
    hand_r = sh_r + (r_tip - sh_r) * 0.84
    elbow_l = sh_l * 0.48 + hand_l * 0.52
    elbow_r = sh_r * 0.48 + hand_r * 0.52

    bone_positions = [
        (0.0, 0.940, 0.0),                         # 0 Hips
        (0.0, 1.020, 0.0),                         # 1 Spine
        (0.0, 1.210, 0.0),                         # 2 Chest
        (0.0, target_height * 0.845, 0.0),         # 3 Neck
        (0.0, target_height * 0.895, 0.0),         # 4 Head
        (0.055, sh_y, 0.01),                       # 5 Shoulder_L
        tuple(sh_l),                               # 6 UpperArm_L
        tuple(elbow_l),                            # 7 ForeArm_L
        tuple(hand_l),                             # 8 Hand_L
        (-0.055, sh_y, 0.01),                      # 9 Shoulder_R
        tuple(sh_r),                               # 10 UpperArm_R
        tuple(elbow_r),                            # 11 ForeArm_R
        tuple(hand_r),                             # 12 Hand_R
        (0.105, 0.915, 0.0),                       # 13 Thigh_L
        (0.115, 0.495, 0.015),                     # 14 Shin_L
        (0.120, 0.095, -0.015),                    # 15 Foot_L
        (-0.105, 0.915, 0.0),                      # 16 Thigh_R
        (-0.115, 0.495, 0.015),                    # 17 Shin_R
        (-0.120, 0.095, -0.015),                   # 18 Foot_R
    ]
    bone_defs = [(nm, p, bone_positions[i]) for i, (nm, p) in enumerate(BONE_NAMES)]

    # Group by material and compute smooth auto-skin weights per primitive.
    # Detached torso/waist equipment submeshes (pouches, canteen, backpack, helmet) never span out to hands (|x|<0.34),
    # so disable arm weights on them to prevent any stretched belt/pouch triangles during arm animation!
    mat_buckets = {}
    for wpos, wnrm, uv, idx, dst_mat in raw_prims:
        v_m = norm_pts(wpos)
        tris = idx.reshape(-1, 3)
        spans_arms = float(np.max(np.abs(v_m[:, 0]))) > 0.34
        joints, weights = compute_auto_skin_weights(v_m, tris, bone_defs, allow_arms=spans_arms)
        md = mat_buckets.setdefault(dst_mat, MeshData(skinned=True))
        md.add_raw_skinned(
            [(float(p[0]), float(p[1]), float(p[2])) for p in v_m],
            [(float(n[0]), float(n[1]), float(n[2])) for n in wnrm],
            [(float(u[0]), float(u[1])) for u in uv],
            [int(i) for i in idx],
            joints,
            weights,
        )

    mesh_prims = [(md, mi) for mi, md in mat_buckets.items()]
    return assemble_character_glb(out_name, builder, mesh_prims, bone_defs, mocap_src, has_gun=has_gun, is_lmg=is_lmg)


# ---------------------------------------------------------------------------
# Converter 2: Already-Rigged External Models -> Preserve Artist Skin Weights!
# ---------------------------------------------------------------------------
def convert_rigged_character(src_file, out_name, prefix, R_align, primary_bone_names, extra_rules,
                             skip_meshes, target_height, mocap_src, has_gun=False, max_albedo=1024):
    """Preserve 100% of the artist's original smooth skin weights by collapsing the source skeleton
    onto our 19 canonical bones via exact parent-chain inheritance."""
    src_g, src_b = read_glb(os.path.join(EXT_DIR, src_file))
    wm, parent = compute_world_matrices(src_g)
    skin = src_g["skins"][0]
    jids = skin["joints"]
    ibms = read_accessor(src_g, src_b, skin["inverseBindMatrices"]).reshape(-1, 4, 4)

    # Map node_idx -> joint_pos_in_skin
    node_to_jpos = {ni: ji for ji, ni in enumerate(jids)}
    node_names = {i: nd.get("name", "") for i, nd in enumerate(src_g["nodes"])}

    # Find primary 19 bone node indices
    primary_nodes = {}  # canon_bi -> node_idx
    node_to_canon = {}
    for bi, target_sub in primary_bone_names.items():
        found = None
        for ni in jids:
            nm = node_names[ni]
            if nm == target_sub or nm.endswith(":" + target_sub) or nm.startswith(target_sub):
                found = ni
                break
        if found is None:
            raise ValueError(f"{src_file}: primary joint {target_sub} for bone {bi} not found!")
        primary_nodes[bi] = found
        node_to_canon[found] = bi

    # Map every source joint to a canonical bone (explicit rules -> parent chain -> fallback Hips=0)
    jpos_to_canon = [0] * len(jids)
    for ji, ni in enumerate(jids):
        nm = node_names[ni]
        if ni in node_to_canon:
            jpos_to_canon[ji] = node_to_canon[ni]
            continue
        matched = None
        for pat, cbi in extra_rules:
            if pat in nm:
                matched = cbi
                break
        if matched is not None:
            jpos_to_canon[ji] = matched
            continue
        # Walk up parent chain to nearest primary bone
        cur = parent[ni]
        while cur >= 0:
            if cur in node_to_canon:
                matched = node_to_canon[cur]
                break
            cur = parent[cur]
        jpos_to_canon[ji] = matched if matched is not None else 0

    # Find reference mesh transform for bind pose computation
    skin_mesh_nodes = [i for i, nd in enumerate(src_g["nodes"]) if nd.get("skin") == 0 and "mesh" in nd]
    ref_M_mesh = wm[skin_mesh_nodes[0]]

    # Collect kept primitives in exact bind pose (transformed by M_mesh and R_align)
    builder = GLBBuilder()
    mat_map = copy_materials(src_g, src_b, builder, prefix, max_albedo=max_albedo, max_aux=512)

    raw_prims = []
    all_pts = []
    for ni in skin_mesh_nodes:
        mi = src_g["nodes"][ni]["mesh"]
        m = src_g["meshes"][mi]
        mname = m.get("name", "")
        if any(sk.lower() in mname.lower() for sk in skip_meshes):
            continue
        M = wm[ni]
        R_nrm = np.linalg.inv(M[:3, :3]).T
        for p in m.get("primitives", []):
            mat_i = p.get("material", 0)
            src_mat_name = src_g["materials"][mat_i].get("name", "") if mat_i < len(src_g.get("materials", [])) else ""
            if any(sk.lower() in src_mat_name.lower() for sk in skip_meshes):
                continue
            pos = read_accessor(src_g, src_b, p["attributes"]["POSITION"]).astype(np.float64)
            wpos = (M[:3, :3] @ pos.T).T + M[:3, 3]
            wpos = (R_align @ wpos.T).T
            if "NORMAL" in p["attributes"]:
                nrm = read_accessor(src_g, src_b, p["attributes"]["NORMAL"]).astype(np.float64)
                wnrm = (R_nrm @ nrm.T).T
                wnrm = (R_align @ wnrm.T).T
                nl = np.linalg.norm(wnrm, axis=1, keepdims=True)
                wnrm = np.divide(wnrm, np.maximum(nl, 1e-6))
            else:
                wnrm = np.tile(np.array([[0.0, 1.0, 0.0]]), (len(pos), 1))
            if "TEXCOORD_0" in p["attributes"]:
                uv = read_accessor(src_g, src_b, p["attributes"]["TEXCOORD_0"]).astype(np.float32)
            else:
                uv = np.zeros((len(pos), 2), dtype=np.float32)
            if "indices" in p:
                idx = read_accessor(src_g, src_b, p["indices"]).astype(np.int32).ravel()
            else:
                idx = np.arange(len(pos), dtype=np.int32)
            j_raw = read_accessor(src_g, src_b, p["attributes"]["JOINTS_0"]).astype(np.int32)
            w_raw = read_accessor(src_g, src_b, p["attributes"]["WEIGHTS_0"]).astype(np.float32)
            all_pts.append(wpos)
            raw_prims.append((wpos, wnrm, uv, idx, j_raw, w_raw, mat_map.get(mat_i, 0)))

    # Compute exact bind-pose positions of the 19 canonical bones in R_align space
    raw_bones = []
    for bi in range(19):
        ni = primary_nodes[bi]
        ji = node_to_jpos[ni]
        bind_M = ref_M_mesh @ np.linalg.inv(ibms[ji].T)
        p_b = R_align @ bind_M[:3, 3]
        raw_bones.append(p_b)

    cat = np.vstack(all_pts)
    y_min = float(np.percentile(cat[:, 1], 0.2))
    y_max = float(np.percentile(cat[:, 1], 99.8))
    # Scale directly to exact target_height so every character has consistent human proportions in VR!
    scale = target_height / max(y_max - y_min, 1e-4)

    cx = float(raw_bones[0][0])
    cz = float(raw_bones[0][2])

    def norm_v(v):
        out = v.copy()
        out[:, 0] = (out[:, 0] - cx) * scale
        out[:, 1] = (out[:, 1] - y_min) * scale
        out[:, 2] = (out[:, 2] - cz) * scale
        return out

    bone_defs = []
    for bi, (nm, p) in enumerate(BONE_NAMES):
        bp = raw_bones[bi]
        pos_m = (float((bp[0] - cx) * scale), float((bp[1] - y_min) * scale), float((bp[2] - cz) * scale))
        if bi == 0:
            pos_m = (0.0, pos_m[1], 0.0)
        bone_defs.append((nm, p, pos_m))

    # Collapse source 4-bone weights into our 19 canonical bones
    jmap_arr = np.array(jpos_to_canon, dtype=np.int32)
    mat_buckets = {}
    for wpos, wnrm, uv, idx, j_raw, w_raw, dst_mat in raw_prims:
        v_m = norm_v(wpos)
        n = len(v_m)
        w19 = np.zeros((n, 19), dtype=np.float32)
        c_j = jmap_arr[np.clip(j_raw, 0, len(jmap_arr) - 1)]
        rows = np.arange(n)
        for k in range(4):
            np.add.at(w19, (rows, c_j[:, k]), w_raw[:, k])
        top4_i = np.argsort(-w19, axis=1)[:, :4]
        top4_w = np.take_along_axis(w19, top4_i, axis=1)
        s = top4_w.sum(axis=1, keepdims=True)
        top4_w = np.where(s > 1e-6, top4_w / np.maximum(s, 1e-6), np.array([1.0, 0.0, 0.0, 0.0], dtype=np.float32))
        joints = [tuple(int(x) for x in r) for r in top4_i]
        weights = [tuple(float(x) for x in r) for r in top4_w]

        md = mat_buckets.setdefault(dst_mat, MeshData(skinned=True))
        md.add_raw_skinned(
            [(float(p[0]), float(p[1]), float(p[2])) for p in v_m],
            [(float(n_[0]), float(n_[1]), float(n_[2])) for n_ in wnrm],
            [(float(u[0]), float(u[1])) for u in uv],
            [int(i) for i in idx],
            joints,
            weights,
        )

    mesh_prims = [(md, mi) for mi, md in mat_buckets.items()]
    return assemble_character_glb(out_name, builder, mesh_prims, bone_defs, mocap_src, has_gun=has_gun)


def main():
    print("Converting 8 Sketchfab AAA character models to PICO 4 Ultra 19-bone Mixamo GLBs...")
    mocap_src = load_mocap_sources()
    I3 = np.eye(3, dtype=np.float64)
    # +90 deg around Y: (x, y, z) -> (-z, y, x) so +X forward becomes +Z forward, -Z left becomes +X left
    R_IJA = np.array([[0.0, 0.0, -1.0], [0.0, 1.0, 0.0], [1.0, 0.0, 0.0]], dtype=np.float64)
    # Bio OZK Blender Z-up (-Z is Up, +Y is Forward): (x, y, z) -> (x, -z, y)
    R_BIO = np.array([[1.0, 0.0, 0.0], [0.0, 0.0, -1.0], [0.0, 1.0, 0.0]], dtype=np.float64)

    meta = {}

    # 1. IJA Rifleman -> soldier.glb
    meta["soldier"] = convert_static_character(
        "ija_shooter.glb", "soldier.glb", "ExtIJA", R_IJA, 1.77, mocap_src, has_gun=True, is_lmg=False
    )

    # 2. IJA Heavy Machine Gunner -> ija-mg.glb
    meta["ija-mg"] = convert_static_character(
        "ija_mg.glb", "ija-mg.glb", "ExtIJAMG", R_IJA, 1.78, mocap_src, has_gun=True, is_lmg=True
    )

    # 3. Localized 1937 Japanese Khaki Officer -> officer.glb
    meta["officer"] = convert_static_character(
        "ww2_officer.glb", "officer.glb", "ExtOfficer", I3, 1.79, mocap_src,
        has_gun=True, is_lmg=False, tex_hook=localize_officer_texture
    )

    # 4. Sculpted 3A Ronin Samurai -> ronin.glb (strip floor & detached floating katanas!)
    meta["ronin"] = convert_rigged_character(
        "ronin_samurai.glb", "ronin.glb", "ExtRonin", I3,
        primary_bone_names={
            0: "CATRigHub001_01", 1: "CATRigSpine1_011", 2: "CATRigHub002_013",
            3: "CATRigSpine2_00", 4: "CATRigHub003_015",
            5: "CATRigLArmCollarbone_022", 6: "CATRigLArm1_023", 7: "CATRigLArm2_024", 8: "CATRigLArmPalm_025",
            9: "CATRigRArmCollarbone_042", 10: "CATRigRArm1_043", 11: "CATRigRArm2_044", 12: "CATRigRArmPalm_045",
            13: "CATRigLLeg1_02", 14: "CATRigLLeg2_03", 15: "CATRigLLegAnkle_04",
            16: "CATRigRLeg1_06", 17: "CATRigRLeg2_07", 18: "CATRigRLegAnkle_08",
        },
        extra_rules=[("Hair_", 4), ("Armor01", 6), ("Armor02", 6), ("Armor03", 10)],
        skip_meshes=["Floor", "Katana01", "Katana02"],
        target_height=1.80, mocap_src=mocap_src, has_gun=False, max_albedo=1024,
    )

    # 5. Crimson O-Yoroi Oni Samurai Boss / Hattori -> boss-samurai.glb (strip floor & detached swords!)
    meta["boss-samurai"] = convert_rigged_character(
        "boss_samurai.glb", "boss-samurai.glb", "ExtBossSamurai", I3,
        primary_bone_names={
            0: "HIP_01", 1: "spine_036", 2: "chest_037", 3: "neck_092", 4: "head_093",
            5: "L_shoulder_038", 6: "L_arm_043", 7: "L_forarm_044", 8: "L_hand_045",
            9: "R_shoulder_065", 10: "R_arm_070", 11: "R_forarm_071", 12: "R_hand_072",
            13: "L_leg_027", 14: "L_knee_028", 15: "L_ankle_00",
            16: "R_leg_031", 17: "R_knee_032", 18: "R_ankle_033",
        },
        extra_rules=[("L_armojian", 6), ("R_armojian", 10), ("L_hujia", 13), ("R_hujia", 16)],
        skip_meshes=["plane", "pCylinder21"],
        target_height=1.86, mocap_src=mocap_src, has_gun=False, max_albedo=1024,
    )

    # 6. Rigged Shinobi Ninja -> ninja.glb
    meta["ninja"] = convert_rigged_character(
        "ninja.glb", "ninja.glb", "ExtNinja", I3,
        primary_bone_names={
            0: "mixamorig:Hips", 1: "mixamorig:Spine_0", 2: "mixamorig:Spine2",
            3: "mixamorig:Neck", 4: "mixamorig:Head_0",
            5: "mixamorig:LeftShoulder", 6: "mixamorig:LeftArm", 7: "mixamorig:LeftForeArm", 8: "mixamorig:LeftHand_0",
            9: "mixamorig:RightShoulder", 10: "mixamorig:RightArm", 11: "mixamorig:RightForeArm", 12: "mixamorig:RightHand_0",
            13: "mixamorig:LeftUpLeg", 14: "mixamorig:LeftLeg", 15: "mixamorig:LeftFoot",
            16: "mixamorig:RightUpLeg", 17: "mixamorig:RightLeg", 18: "mixamorig:RightFoot",
        },
        extra_rules=[],
        skip_meshes=[],
        target_height=1.76, mocap_src=mocap_src, has_gun=False, max_albedo=1024,
    )

    # 7. Military Gas-Mask NBC Bio-Soldier -> bio-soldier.glb
    meta["bio-soldier"] = convert_rigged_character(
        "bio_ozk.glb", "bio-soldier.glb", "ExtBio", R_BIO,
        primary_bone_names={
            0: "Bone_026", 1: "spine1_027", 2: "spine2_028", 3: "neck_030", 4: "head_031",
            5: "arm1.L_032", 6: "arm2.L_033", 7: "arm3.L_034", 8: "wrist.L_04",
            9: "arm1.R_035", 10: "arm2.R_036", 11: "arm3.R_037", 12: "wrist.R_045",
            13: "leg1.L_038", 14: "leg2.L_039", 15: "leg3.L_024",
            16: "leg1.R_040", 17: "leg2.R_041", 18: "leg3.R_066",
        },
        extra_rules=[
            ("leg3.L", 15), ("leg4.L", 15), ("leg3.R", 18), ("leg4.R", 18),
            ("leg_ik.L", 15), ("leg2_ik.L", 14), ("leg_ik.R", 18), ("leg2_ik.R", 17),
            ("wrist_ik.L", 8), ("wrist_ik.R", 12), ("arm_ik.L", 7), ("arm_ik.R", 11),
        ],
        skip_meshes=[],
        target_height=1.78, mocap_src=mocap_src, has_gun=False, max_albedo=1024,
    )

    # 8. 1930s Coat Civilian / Hostage -> civilian.glb
    meta["civilian"] = convert_rigged_character(
        "civilian.glb", "civilian.glb", "ExtCivilian", I3,
        primary_bone_names={
            0: "mixamorig:Hips_94", 1: "mixamorig:Spine_83", 2: "mixamorig:Spine2_81",
            3: "mixamorig:Neck_2", 4: "mixamorig:Head_1",
            5: "mixamorig:LeftShoulder_41", 6: "mixamorig:LeftArm_40", 7: "mixamorig:LeftForeArm_39", 8: "mixamorig:LeftHand_38",
            9: "mixamorig:RightShoulder_80", 10: "mixamorig:RightArm_79", 11: "mixamorig:RightForeArm_78", 12: "mixamorig:RightHand_77",
            13: "mixamorig:LeftUpLeg_88", 14: "mixamorig:LeftLeg_87", 15: "mixamorig:LeftFoot_86",
            16: "mixamorig:RightUpLeg_93", 17: "mixamorig:RightLeg_92", 18: "mixamorig:RightFoot_91",
        },
        extra_rules=[],
        skip_meshes=[],
        target_height=1.76, mocap_src=mocap_src, has_gun=False, max_albedo=1024,
    )

    with open(os.path.join(BASE, "art-source", "external_chars_meta.json"), "w") as f:
        json.dump(meta, f, indent=2)
    print("DONE_EXTERNAL_CHARS")


if __name__ == "__main__":
    main()
