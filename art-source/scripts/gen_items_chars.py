#!/usr/bin/env python3
"""
Generate high-detail handheld items (smg.glb, folding-camera.glb), anatomical gloved
first-person hands (player-hands.glb), and WW2-era rigged/animated characters
(soldier.glb, officer.glb) with 19 bones, Arisaka Type 38 bayonet rifles, tactical
field packs/puttees, and expressive Battlefield-1 style combat animations.
"""
import json
import math
import os
import shutil
import numpy as np
from gltf_builder import GLBBuilder, MeshData, quat_from_euler_xyz
from cc0_human_builder import (
    CC0,
    CC0HumanContext,
    MixamoMocapClip,
    export_cc0_asian_skin_textures,
    q_conj,
    q_from_axis_angle,
    q_mul,
    q_norm,
    q_slerp,
)

BASE = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TEX = os.path.join(BASE, "assets", "textures")
OUT = os.path.join(BASE, "assets", "models")
UNITY_OUT = os.path.join(BASE, "unity-project", "Assets", "ShanghaiVR", "Models")


def pbr_paths(sub, name):
    return (
        os.path.join(TEX, sub, f"{name}_basecolor.png"),
        os.path.join(TEX, sub, f"{name}_normal.png"),
        os.path.join(TEX, sub, f"{name}_orm.png"),
    )


def save_both(builder, rel_sub, filename):
    dst_web = os.path.join(OUT, rel_sub, filename)
    meta = builder.save(dst_web)
    dst_unity = os.path.join(UNITY_OUT, rel_sub, filename)
    os.makedirs(os.path.dirname(dst_unity), exist_ok=True)
    shutil.copy2(dst_web, dst_unity)
    return meta


def add_curved_tube(md, points, radii, segs=14, uv_scale=2.5, joint_idx=None):
    """Loft a smooth organic tube along a 3D polyline (for fingers, straps, rifle stocks, sword blades)."""
    rings = []
    j_list = []
    n = len(points)
    for idx in range(n):
        p = np.array(points[idx], dtype=np.float64)
        if idx == 0:
            tangent = np.array(points[1]) - p
        elif idx == n - 1:
            tangent = p - np.array(points[idx - 1])
        else:
            tangent = np.array(points[idx + 1]) - np.array(points[idx - 1])
        t_len = np.linalg.norm(tangent)
        tangent = tangent / max(t_len, 1e-6)
        ref = np.array([0.0, 1.0, 0.0]) if abs(tangent[1]) < 0.9 else np.array([1.0, 0.0, 0.0])
        side = np.cross(tangent, ref)
        side /= max(np.linalg.norm(side), 1e-6)
        up = np.cross(side, tangent)
        rx, ry = radii[idx] if isinstance(radii[idx], (tuple, list)) else (radii[idx], radii[idx])
        ring = []
        for s in range(segs):
            a = 2.0 * math.pi * s / segs
            v = p + side * (math.cos(a) * rx) + up * (math.sin(a) * ry)
            ring.append((float(v[0]), float(v[1]), float(v[2])))
        rings.append(ring)
        if joint_idx is not None:
            j_list.append((joint_idx, joint_idx, 1.0, 0.0))
    md.add_loft(rings, uv_scale=uv_scale, joint_indices=j_list if joint_idx is not None else None)


def build_smg():
    b = GLBBuilder()
    m_steel = b.add_pbr_material("GunSteel", *pbr_paths("items", "gun-steel"))
    m_walnut = b.add_pbr_material("WalnutWood", *pbr_paths("items", "walnut-wood"))
    m_brass = b.add_pbr_material("AgedBrass", *pbr_paths("items", "aged-brass"))
    m_dark = b.add_pbr_material("DarkMetal", base_factor=(0.14, 0.15, 0.16, 1.0), metallic=0.88, roughness=0.40)

    steel_md = MeshData()
    dark_md = MeshData()
    wood_md = MeshData()
    brass_md = MeshData()

    # Chamfered multi-step receiver body
    steel_md.add_box(0, 0.042, -0.14, 0.046, 0.056, 0.30, uv_scale=2.2)
    steel_md.add_box(0, 0.068, -0.13, 0.036, 0.015, 0.28, uv_scale=2.2)
    steel_md.add_box(0, 0.012, -0.10, 0.040, 0.024, 0.22, uv_scale=2.2)
    dark_md.add_box(0.022, 0.050, -0.14, 0.006, 0.019, 0.065)
    # Barrel + 18 crisp M1928 cooling fins + Cutts compensator
    steel_md.add_cylinder(0, 0.046, -0.42, 0.013, 0.0115, 0.29, segs=22, rx=math.pi / 2, uv_scale=3.0)
    for k in range(18):
        fz = -0.295 - k * 0.0092
        steel_md.add_cylinder(0, 0.046, fz, 0.019, 0.019, 0.0042, segs=20, rx=math.pi / 2, uv_scale=3.0)
    steel_md.add_cylinder(0, 0.046, -0.575, 0.016, 0.015, 0.058, segs=20, rx=math.pi / 2)
    for slot in range(4):
        dark_md.add_box(0, 0.060, -0.556 - slot * 0.011, 0.010, 0.006, 0.004)
    dark_md.add_cylinder(0, 0.046, -0.605, 0.009, 0.009, 0.008, segs=16, rx=math.pi / 2)
    # Sights & trigger guard
    steel_md.add_box(0, 0.068, -0.575, 0.005, 0.022, 0.016)
    steel_md.add_box(0, 0.082, -0.02, 0.032, 0.020, 0.026)
    steel_md.add_box(-0.013, 0.088, -0.02, 0.005, 0.016, 0.022)
    steel_md.add_box(0.013, 0.088, -0.02, 0.005, 0.016, 0.022)
    dark_md.add_box(0, -0.016, -0.052, 0.012, 0.005, 0.065)
    dark_md.add_box(0, -0.002, -0.082, 0.012, 0.030, 0.005)

    # Smooth ergonomic walnut buttstock
    stock_rings = []
    stock_specs = [
        (0.01, 0.036, 0.020, 0.024),
        (0.07, 0.024, 0.018, 0.028),
        (0.15, 0.006, 0.021, 0.042),
        (0.24, -0.015, 0.023, 0.058),
        (0.30, -0.026, 0.024, 0.066),
    ]
    for zc, yc, rx_s, ry_s in stock_specs:
        ring = [(math.cos(2 * math.pi * s / 18) * rx_s, yc + math.sin(2 * math.pi * s / 18) * ry_s, zc) for s in range(18)]
        stock_rings.append(ring)
    wood_md.add_loft(stock_rings, uv_scale=2.5)
    steel_md.add_box(0, -0.026, 0.304, 0.046, 0.130, 0.010, rx=0.14)
    # Contoured ergonomic pistol grip & ribbed foregrip
    add_curved_tube(wood_md, [(0, 0.004, -0.002), (0, -0.045, 0.006), (0, -0.098, 0.020)],
                    [(0.018, 0.022), (0.019, 0.024), (0.017, 0.020)], segs=16)
    wood_md.add_box(0, 0.020, -0.35, 0.040, 0.036, 0.185, uv_scale=2.5)
    wood_md.add_cylinder(0, 0.008, -0.35, 0.020, 0.020, 0.180, segs=16, rx=math.pi / 2, uv_scale=2.5)
    brass_md.add_cylinder(0, -0.088, 0.25, 0.006, 0.006, 0.016, segs=12, rz=math.pi / 2)
    brass_md.add_cylinder(0, 0.002, -0.43, 0.006, 0.006, 0.016, segs=12, rz=math.pi / 2)

    m_body = b.add_mesh("SMG_Body", [(steel_md, m_steel), (dark_md, m_dark), (wood_md, m_walnut), (brass_md, m_brass)])

    # Ribbed 50-round Drum Magazine
    mag_steel = MeshData()
    mag_brass = MeshData()
    mag_steel.add_cylinder(0, -0.068, -0.21, 0.084, 0.084, 0.048, segs=32, rx=math.pi / 2, uv_scale=2.5)
    mag_steel.add_cylinder(0, -0.068, -0.21, 0.064, 0.064, 0.056, segs=28, rx=math.pi / 2, uv_scale=2.5)
    mag_steel.add_box(0, -0.005, -0.21, 0.034, 0.048, 0.040)
    mag_brass.add_cylinder(0, -0.068, -0.180, 0.019, 0.019, 0.011, segs=18, rx=math.pi / 2)
    mag_brass.add_box(0, -0.068, -0.175, 0.046, 0.009, 0.008)
    m_mag = b.add_mesh("DrumMagazine", [(mag_steel, m_steel), (mag_brass, m_brass)])

    bolt_md = MeshData()
    bolt_md.add_cylinder(0, 0.080, -0.12, 0.008, 0.008, 0.022, segs=14)
    bolt_md.add_sphere(0, 0.094, -0.12, 0.011, 0.009, 0.011, segs=14, rings=8)
    m_bolt = b.add_mesh("BoltHandle", [(bolt_md, m_brass)])

    trig_md = MeshData()
    trig_md.add_box(0, -0.004, -0.052, 0.006, 0.024, 0.008, rx=0.25)
    m_trig = b.add_mesh("Trigger", [(trig_md, m_dark)])

    n_body = b.add_node("Receiver", mesh=m_body, is_root=False)
    n_mag = b.add_node("DrumMagazine", mesh=m_mag, is_root=False)
    n_bolt = b.add_node("BoltHandle", mesh=m_bolt, is_root=False)
    n_trig = b.add_node("Trigger", mesh=m_trig, is_root=False)
    n_muzzle = b.add_node("MuzzlePoint", translation=[0.0, 0.046, -0.615], is_root=False)
    b.add_node("SMG_Root", children=[n_body, n_mag, n_bolt, n_trig, n_muzzle], is_root=True)
    return save_both(b, "items", "smg.glb")


def build_folding_camera():
    """Realistic 1930s Zeiss Ikon / Kodak Folding Pocket Camera."""
    b = GLBBuilder()
    m_leather = b.add_pbr_material("CameraLeather", *pbr_paths("items", "camera-leather"))
    m_brass = b.add_pbr_material("AgedBrass", *pbr_paths("items", "aged-brass"))
    m_chrome = b.add_pbr_material("ChromeTrim", base_factor=(0.82, 0.83, 0.84, 1.0), metallic=0.92, roughness=0.22)
    m_bellows = b.add_pbr_material("BellowsLeather", base_factor=(0.07, 0.07, 0.08, 1.0), metallic=0.0, roughness=0.68)
    m_glass = b.add_pbr_material("LensGlass", base_factor=(0.14, 0.36, 0.38, 0.92), metallic=0.1, roughness=0.05, emissive=(0.03, 0.09, 0.10))

    body_l, body_c, body_b, bellows_md, glass_md = MeshData(), MeshData(), MeshData(), MeshData(), MeshData()
    body_l.add_box(0, 0.01, -0.025, 0.108, 0.084, 0.040, uv_scale=4.0)
    for sx in (-0.054, 0.054):
        body_l.add_cylinder(sx, 0.01, -0.025, 0.020, 0.020, 0.084, segs=18, uv_scale=4.0)
    for sy in (-0.034, 0.054):
        body_c.add_box(0, sy, -0.025, 0.110, 0.006, 0.042)
        for sx in (-0.054, 0.054):
            body_c.add_cylinder(sx, sy, -0.025, 0.021, 0.021, 0.006, segs=18)
    body_c.add_box(0, 0.01, -0.004, 0.092, 0.068, 0.003)
    body_l.add_box(0, 0.01, -0.002, 0.086, 0.062, 0.003, uv_scale=5.0)
    body_b.add_cylinder(0.024, 0.01, 0.001, 0.007, 0.007, 0.004, segs=14, rx=math.pi / 2)
    body_l.add_box(0, -0.032, -0.085, 0.092, 0.007, 0.088, uv_scale=4.0)
    body_c.add_box(0, -0.028, -0.085, 0.084, 0.003, 0.082)
    for sx in (-0.042, 0.042):
        body_c.add_box(sx, -0.008, -0.072, 0.004, 0.006, 0.080, rx=0.58)
        body_c.add_box(sx, -0.008, -0.072, 0.004, 0.006, 0.080, rx=-0.58)
        body_c.add_box(sx, 0.010, -0.112, 0.006, 0.074, 0.006)
    num_pleats = 7
    rings = []
    for k in range(num_pleats * 2 + 1):
        t = k / (num_pleats * 2)
        zc = -0.044 - t * 0.066
        ridge = 1.0 if (k % 2 == 0) else 0.84
        hw = (0.046 * (1.0 - t) + 0.027 * t) * ridge
        hh = (0.035 * (1.0 - t) + 0.027 * t) * ridge
        yc, c = 0.010, 0.004
        rings.append([(-hw + c, yc - hh, zc), (hw - c, yc - hh, zc), (hw, yc - hh + c, zc), (hw, yc + hh - c, zc),
                      (hw - c, yc + hh, zc), (-hw + c, yc + hh, zc), (-hw, yc + hh - c, zc), (-hw, yc - hh + c, zc)])
    bellows_md.add_loft(rings, uv_scale=3.0)
    body_c.add_cylinder(0, 0.010, -0.116, 0.030, 0.030, 0.012, segs=24, rx=math.pi / 2)
    body_b.add_cylinder(0, 0.010, -0.125, 0.025, 0.024, 0.014, segs=24, rx=math.pi / 2)
    body_c.add_cylinder(0, 0.010, -0.133, 0.021, 0.019, 0.008, segs=24, rx=math.pi / 2)
    glass_md.add_sphere(0, 0.010, -0.132, 0.0165, 0.0165, 0.005, segs=20, rings=8)
    body_c.add_box(0, 0.067, -0.025, 0.048, 0.022, 0.032)
    glass_md.add_box(0, 0.067, -0.0085, 0.022, 0.013, 0.003)
    glass_md.add_box(0, 0.067, -0.0415, 0.026, 0.015, 0.003)
    body_b.add_cylinder(-0.044, 0.064, -0.025, 0.012, 0.012, 0.014, segs=18)

    m_body = b.add_mesh("CameraBody", [(body_l, m_leather), (body_c, m_chrome), (body_b, m_brass), (bellows_md, m_bellows), (glass_md, m_glass)])
    shut_md = MeshData()
    shut_md.add_cylinder(0.042, 0.062, -0.024, 0.007, 0.006, 0.012, segs=14)
    m_shut = b.add_mesh("ShutterButton", [(shut_md, m_brass)])
    n_body = b.add_node("CameraBody", mesh=m_body, is_root=False)
    n_shut = b.add_node("ShutterButton", mesh=m_shut, is_root=False)
    n_lens = b.add_node("LensPoint", translation=[0.0, 0.010, -0.142], is_root=False)
    b.add_node("FoldingCamera_Root", children=[n_body, n_shut, n_lens], is_root=True)
    return save_both(b, "items", "folding-camera.glb")


def build_player_hands():
    """Battlefield-1 / Fenghuo-14 anatomical first-person hand:
    wool uniform cuff + cloth wrist bandage + stitched fingerless leather combat glove + articulated fingers.
    """
    b = GLBBuilder()
    m_skin = b.add_pbr_material("PlayerSkin", *pbr_paths("characters", "battle-skin"))
    m_glove = b.add_pbr_material("CombatGlove", *pbr_paths("characters", "combat-glove"))
    m_band = b.add_pbr_material("WristBandage", *pbr_paths("characters", "wrist-bandage"))
    m_cuff = b.add_pbr_material("CoatCuff", *pbr_paths("characters", "officer-uniform"))

    def make_hand(pose="gun"):
        skin_md, glove_md, band_md, cuff_md = MeshData(), MeshData(), MeshData(), MeshData()
        if pose == "gun":
            # Sculpted lofted wool uniform forearm sleeve with natural taper & cuff lip
            add_curved_tube(
                cuff_md,
                [(0.024, -0.095, 0.215), (0.022, -0.082, 0.155), (0.019, -0.070, 0.105), (0.017, -0.063, 0.074)],
                [(0.046, 0.044), (0.042, 0.040), (0.039, 0.036), (0.041, 0.038)],
                segs=20, uv_scale=3.0,
            )
            # Rolled dirty cloth wrist wrap / battle bandage emerging from uniform cuff
            add_curved_tube(
                band_md,
                [(0.017, -0.063, 0.076), (0.015, -0.056, 0.054), (0.014, -0.051, 0.038)],
                [(0.034, 0.030), (0.033, 0.029), (0.032, 0.027)],
                segs=18, uv_scale=4.0,
            )
            # Fingerless stitched leather combat glove covering palm, back of hand, & knuckle ridge
            add_curved_tube(
                glove_md,
                [(0.014, -0.051, 0.040), (0.015, -0.047, 0.018), (0.017, -0.043, -0.006)],
                [(0.022, 0.036), (0.021, 0.039), (0.019, 0.037)],
                segs=18, uv_scale=4.0,
            )
            # Knuckle leather reinforce strap across back of hand
            glove_md.add_sphere(0.022, -0.036, 0.006, 0.014, 0.034, 0.024, segs=16, rings=10)
            # Leather palm heel / thenar pad
            glove_md.add_sphere(0.004, -0.048, 0.020, 0.016, 0.024, 0.022, segs=14, rings=10)

            # Articulated 3-phalanx bare fingers emerging from fingerless glove cuffs
            # Index finger poised straight along trigger guard & trigger
            add_curved_tube(
                skin_md,
                [(0.021, -0.020, -0.002), (0.021, -0.017, -0.026), (0.015, -0.016, -0.046), (0.005, -0.017, -0.056)],
                [0.0086, 0.0078, 0.0068, 0.0056],
                segs=14, uv_scale=4.0,
            )
            # Middle, ring, pinky curled organically around walnut pistol grip
            for i, (fy, f_len, rad) in enumerate([(-0.036, 1.0, 0.0086), (-0.052, 0.94, 0.0080), (-0.067, 0.82, 0.0072)]):
                # Short leather glove finger cuff at knuckle base
                glove_md.add_sphere(0.017, fy, -0.006, rad * 1.15, rad * 1.15, rad * 1.15, segs=12, rings=8)
                add_curved_tube(
                    skin_md,
                    [(0.017, fy, -0.007), (0.014, fy, -0.024 * f_len), (-0.004, fy, -0.028 * f_len), (-0.020, fy + 0.001, -0.018 * f_len)],
                    [rad, rad * 0.92, rad * 0.84, rad * 0.72],
                    segs=12, uv_scale=4.0,
                )
            # Articulated thumb wrapping over top-left side of grip
            glove_md.add_sphere(-0.004, -0.026, 0.018, 0.013, 0.014, 0.015, segs=14, rings=8)
            add_curved_tube(
                skin_md,
                [(-0.006, -0.024, 0.014), (-0.015, -0.010, 0.006), (-0.020, 0.001, -0.006)],
                [0.0105, 0.0092, 0.0078],
                segs=14, uv_scale=4.0,
            )
        else:
            # Camera cradling pose with matching glove & wrist wrap
            add_curved_tube(
                cuff_md,
                [(0.095, -0.040, 0.140), (0.088, -0.025, 0.068)],
                [(0.042, 0.038), (0.037, 0.034)], segs=16, uv_scale=3.0,
            )
            add_curved_tube(
                band_md,
                [(0.086, -0.024, 0.068), (0.078, -0.010, 0.022)],
                [(0.032, 0.028), (0.029, 0.026)], segs=16, uv_scale=4.0,
            )
            glove_md.add_sphere(0.072, 0.006, -0.012, 0.016, 0.036, 0.032, segs=16, rings=10)
            add_curved_tube(skin_md, [(0.068, 0.036, -0.016), (0.056, 0.056, -0.022), (0.044, 0.064, -0.024)], [0.0085, 0.0075, 0.0065], segs=12)
            for fy in (0.024, 0.006, -0.012):
                add_curved_tube(skin_md, [(0.068, fy, -0.024), (0.060, fy, -0.044), (0.046, fy, -0.052)], [0.0082, 0.0074, 0.0064], segs=12)
        return b.add_mesh(f"RightHand_{pose}", [(skin_md, m_skin), (glove_md, m_glove), (band_md, m_band), (cuff_md, m_cuff)])

    m_hg = make_hand("gun")
    m_hc = make_hand("camera")
    n_hg = b.add_node("RightHand_GunPose", mesh=m_hg, is_root=False)
    n_hc = b.add_node("RightHand_CameraPose", mesh=m_hc, is_root=False)
    b.add_node("PlayerHands_Root", children=[n_hg, n_hc], is_root=True)
    return save_both(b, "characters", "player-hands.glb")


_CC0_CTX = None
_MOCAP_CACHE = None


def _get_cc0_and_mocap():
    global _CC0_CTX, _MOCAP_CACHE
    if _CC0_CTX is None:
        export_cc0_asian_skin_textures()
        _CC0_CTX = CC0HumanContext()
        dive = os.path.join(CC0, "mocap_dive_soldier.glb")
        three = os.path.join(CC0, "mocap_three_soldier.glb")
        _MOCAP_CACHE = {
            "idle": MixamoMocapClip(dive, "soldier_idle", "soldier_tpose").retarget(
                _CC0_CTX, num_samples=16, duration_override=2.0, loop=True
            ),
            "walk": MixamoMocapClip(dive, "soldier_forward", "soldier_tpose").retarget(
                _CC0_CTX, num_samples=16, duration_override=0.72, loop=True
            ),
            "civilian_walk": MixamoMocapClip(three, "Walk", "TPose").retarget(
                _CC0_CTX, num_samples=16, duration_override=0.96, loop=True
            ),
            "death": MixamoMocapClip(dive, "soldier_death1", "soldier_tpose").retarget(
                _CC0_CTX, num_samples=16, duration_override=0.92, loop=False, keep_root_xz=True, max_time=1.35
            ),
        }
    return _CC0_CTX, _MOCAP_CACHE


def build_character(is_officer=False):
    """Realistic CC0 MakeHuman sculpted 1937 WW2 soldier / officer with true 4-bone smooth
    anatomical skinning, real Asian face/skin PBR texture, tailored suit & boots, and real
    Mixamo motion-captured combat animations."""
    ctx, mocap = _get_cc0_and_mocap()
    b = GLBBuilder()
    uniform_name = "officer-uniform" if is_officer else "soldier-uniform"
    m_cloth = b.add_pbr_material("UniformCloth", *pbr_paths("characters", uniform_name))
    m_leather = b.add_pbr_material("LeatherGear", *pbr_paths("characters", "leather-boots"))
    m_helmet = b.add_pbr_material("HelmetMetal", *pbr_paths("characters", "helmet-metal"))
    m_skin = b.add_pbr_material("FaceSkin", *pbr_paths("characters", "battle-skin"))
    m_brass = b.add_pbr_material("UniformBrass", *pbr_paths("items", "aged-brass"))
    m_gun = b.add_pbr_material("EnemyGunSteel", *pbr_paths("items", "gun-steel"))
    m_wood = b.add_pbr_material("EnemyGunWood", *pbr_paths("items", "walnut-wood"))

    bone_defs = ctx.bone_defs
    children_map = {i: [] for i in range(len(bone_defs))}
    for i, (_, p, _) in enumerate(bone_defs):
        if p >= 0:
            children_map[p].append(i)

    cloth_md = MeshData(skinned=True)
    leather_md = MeshData(skinned=True)
    helmet_md = MeshData(skinned=True)
    skin_md = MeshData(skinned=True)
    brass_md = MeshData(skinned=True)

    # 1. Real CC0 MakeHuman sculpted Asian male head, neck, ears & 5-finger hands (exact MakeHuman UVs!)
    def keep_head_and_hands(c, v0, v1, v2):
        if c[1] > 1.43:
            return True
        if abs(c[0]) > 0.405 and c[1] > 0.90:
            return True
        return False

    ctx.add_cc0_asset(
        skin_md,
        "proxymeshes/male1591/male1591.obj",
        "proxymeshes/male1591/male1591.proxy",
        face_filter=keep_head_and_hands,
        uv_mode="native",
        curl_hands=True,
    )

    # 2. Real CC0 MakeHuman tailored jacket + trousers (smooth-skinned across shoulders/elbows/hips/knees!)
    suit_name = "male_casualsuit05" if is_officer else "male_casualsuit03"
    ctx.add_cc0_asset(
        cloth_md,
        f"clothes/{suit_name}/{suit_name}.obj",
        f"clothes/{suit_name}/{suit_name}.mhclo",
        uv_mode="cloth",
        uv_scale=2.2,
    )

    # 3. Real CC0 MakeHuman sculpted leather boots (shoes05)
    ctx.add_cc0_asset(
        leather_md,
        "clothes/shoes05/shoes05.obj",
        "clothes/shoes05/shoes05.mhclo",
        uv_mode="cloth",
        uv_scale=2.8,
    )

    # 4. Authentic 1937 WW2 field gear (belt, buckle, pouches, harness, pack) strictly below y=1.55m
    hx, hy, hz = bone_defs[4][2]
    cx, cy, cz = bone_defs[2][2]
    sx0, sy0, sz0 = bone_defs[1][2]

    leather_md.add_cylinder(0.0, sy0 + 0.04, sz0 + 0.005, 0.168, 0.166, 0.052, segs=22, joint_idx=1)
    brass_md.add_box(0.0, sy0 + 0.04, sz0 + 0.138, 0.052, 0.048, 0.018, joint_idx=1)
    for sx in (-0.11, 0.11):
        leather_md.add_box(sx, sy0 + 0.03, sz0 + 0.142, 0.078, 0.088, 0.045, joint_idx=1)
        leather_md.add_box(sx * 1.02, cy + 0.09, cz + 0.132, 0.026, 0.36, 0.014, joint_idx=2)
        leather_md.add_box(sx * 1.02, cy + 0.09, cz - 0.128, 0.026, 0.36, 0.014, joint_idx=2)

    if not is_officer:
        cloth_md.add_box(0.0, cy + 0.07, cz - 0.178, 0.25, 0.27, 0.105, joint_idx=2)
        leather_md.add_box(-0.075, cy + 0.07, cz - 0.232, 0.024, 0.25, 0.012, joint_idx=2)
        leather_md.add_box(0.075, cy + 0.07, cz - 0.232, 0.024, 0.25, 0.012, joint_idx=2)
        cloth_md.add_cylinder(0.0, cy + 0.225, cz - 0.178, 0.048, 0.048, 0.29, segs=12, rz=math.pi / 2, joint_idx=2)
        leather_md.add_sphere(-0.175, sy0 - 0.02, sz0 - 0.04, 0.046, 0.068, 0.034, segs=10, rings=8, joint_idx=0)
    else:
        leather_md.add_box(0.0, cy + 0.07, cz + 0.136, 0.040, 0.42, 0.016, rz=0.56, joint_idx=2)
        leather_md.add_box(0.175, sy0 - 0.02, sz0 - 0.03, 0.052, 0.17, 0.14, joint_idx=0)
        for sx in (-0.155, 0.155):
            brass_md.add_box(sx, cy + 0.275, cz + 0.005, 0.092, 0.016, 0.044, rz=sx * -0.45, joint_idx=2)

    # 5. Authentic Type 90 Steel Helmet (soldier) or Officer Peaked Cap (seated cleanly at brow line above eyes!)
    if not is_officer:
        h_prof = [
            (0.124, hy + 0.056),
            (0.120, hy + 0.076),
            (0.111, hy + 0.104),
            (0.103, hy + 0.144),
            (0.084, hy + 0.180),
            (0.052, hy + 0.203),
            (0.005, hy + 0.213),
        ]
        helmet_md.add_lathe(h_prof, 0.0, 0.0, hz + 0.006, segs=24, scale_xyz=(1.02, 1.0, 1.15), uv_scale=2.2, joint_idx=4)
        brass_md.add_sphere(0.0, hy + 0.120, hz + 0.123, 0.016, 0.016, 0.007, segs=10, rings=6, joint_idx=4)
    else:
        cloth_md.add_cylinder(0.0, hy + 0.127, hz + 0.012, 0.094, 0.108, 0.066, segs=22, joint_idx=4)
        cloth_md.add_cylinder(0.0, hy + 0.172, hz + 0.012, 0.108, 0.116, 0.032, segs=22, joint_idx=4)
        leather_md.add_cylinder(0.0, hy + 0.098, hz + 0.015, 0.097, 0.097, 0.024, segs=22, joint_idx=4)
        leather_md.add_box(0.0, hy + 0.088, hz + 0.112, 0.148, 0.012, 0.078, rx=0.28, joint_idx=4)
        brass_md.add_sphere(0.0, hy + 0.144, hz + 0.115, 0.017, 0.017, 0.008, segs=10, rings=8, joint_idx=4)

    m_char = b.add_mesh(
        "OfficerMesh" if is_officer else "SoldierMesh",
        [(cloth_md, m_cloth), (leather_md, m_leather), (helmet_md, m_helmet), (skin_md, m_skin), (brass_md, m_brass)],
    )

    # 6. Authentic WW2 Arisaka Type 38 Bolt-Action Rifle with fixed Type 30 bayonet
    g_steel, g_wood, g_brass = MeshData(), MeshData(), MeshData()
    add_curved_tube(
        g_wood,
        [(0, -0.045, -0.34), (0, -0.022, -0.18), (0, 0.0, 0.04), (0, 0.008, 0.36), (0, 0.012, 0.62)],
        [(0.020, 0.058), (0.019, 0.042), (0.022, 0.032), (0.020, 0.024), (0.017, 0.019)],
        segs=12,
    )
    g_steel.add_box(0, -0.045, -0.344, 0.042, 0.116, 0.009)
    g_steel.add_cylinder(0, 0.028, 0.06, 0.016, 0.016, 0.22, segs=14, rx=math.pi / 2)
    g_steel.add_box(0.026, 0.026, -0.01, 0.046, 0.009, 0.010)
    g_steel.add_sphere(0.052, 0.026, -0.01, 0.013, 0.013, 0.013, segs=10, rings=8)
    g_steel.add_box(0, 0.048, 0.22, 0.018, 0.016, 0.055)
    g_steel.add_cylinder(0, 0.028, 0.48, 0.011, 0.009, 0.66, segs=14, rx=math.pi / 2)
    g_steel.add_cylinder(0, 0.006, 0.56, 0.004, 0.004, 0.38, segs=8, rx=math.pi / 2)
    for bz in (0.36, 0.60):
        g_steel.add_box(0, 0.018, bz, 0.038, 0.048, 0.018)
    g_steel.add_box(0, 0.044, 0.78, 0.006, 0.020, 0.012)
    g_brass.add_box(0, -0.006, 0.72, 0.022, 0.046, 0.014)
    g_steel.add_box(0, -0.012, 0.90, 0.008, 0.024, 0.34)
    m_egun = b.add_mesh("EnemySMG", [(g_steel, m_gun), (g_wood, m_wood), (g_brass, m_brass)])

    bone_node_indices, ibms = [], []
    for i, (name, p, wpos) in enumerate(bone_defs):
        lpos = wpos if p < 0 else tuple(wpos[k] - bone_defs[p][2][k] for k in range(3))
        bone_node_indices.append(b.add_node(name, translation=list(lpos), is_root=False))
        ibm = np.eye(4, dtype=np.float32)
        ibm[0, 3], ibm[1, 3], ibm[2, 3] = -wpos[0], -wpos[1], -wpos[2]
        ibms.append(ibm)

    ts_i, hts_i, lrots_i = mocap["idle"]
    aim_rots_raw = {}
    for bi in range(19):
        qs = []
        for qv in lrots_i[bi]:
            q_cur = np.array(qv, dtype=np.float64)
            if bi == 2:
                # Raise chest & both shoulders together slightly for a crisp sight-line aim stance
                q_cur = q_norm(q_mul(q_cur, q_from_axis_angle([1.0, 0.0, 0.0], -0.06)))
            elif bi == 10:
                q_cur = q_norm(q_mul(q_from_axis_angle([1.0, 0.0, 0.0], -0.09), q_cur))
            elif bi == 6:
                q_cur = q_norm(q_mul(q_from_axis_angle([1.0, 0.0, 0.0], -0.09), q_cur))
            qs.append([float(x) for x in q_cur])
        aim_rots_raw[bi] = qs

    weapon_local_pos, weapon_local_rot, aligned_clips = MixamoMocapClip.align_weapon_mount(
        ctx,
        {"idle": mocap["idle"], "walk": mocap["walk"], "aim": (ts_i, hts_i, aim_rots_raw)},
    )

    n_head_anchor = b.add_node("HeadHitAnchor", translation=[0.0, 0.055, 0.015], is_root=False)
    n_torso_anchor = b.add_node("TorsoHitAnchor", translation=[0.0, 0.08, 0.0], is_root=False)
    n_muzzle = b.add_node("MuzzlePoint", translation=[0.0, 0.028, 0.82], is_root=False)
    n_weapon = b.add_node(
        "WeaponMount",
        mesh=m_egun,
        translation=weapon_local_pos,
        rotation=weapon_local_rot,
        children=[n_muzzle],
        is_root=False,
    )

    for i in range(len(bone_defs)):
        ch = [bone_node_indices[c] for c in children_map[i]]
        if i == 4:
            ch.append(n_head_anchor)
        elif i == 2:
            ch.append(n_torso_anchor)
        elif i == 12:
            ch.append(n_weapon)
        if ch:
            b.nodes[bone_node_indices[i]]["children"] = ch

    skin_idx = b.add_skin("CharacterRig", bone_node_indices, ibms)
    n_mesh = b.add_node("CharacterMesh", mesh=m_char, skin=skin_idx, is_root=False)
    b.add_node("Officer_Root" if is_officer else "Soldier_Root", children=[bone_node_indices[0], n_mesh], is_root=True)

    bn = bone_node_indices

    def add_mocap_clip(clip_name, data):
        ts, hts, lrots = data
        channels = [(bn[0], "translation", ts, hts)]
        for bi in range(19):
            channels.append((bn[bi], "rotation", ts, lrots[bi]))
        b.add_animation(clip_name, channels)

    add_mocap_clip("idle", aligned_clips["idle"])
    add_mocap_clip("walk", aligned_clips["walk"])
    add_mocap_clip("aim", aligned_clips["aim"])
    aim_rots = aligned_clips["aim"][2]

    def q_mul_base(bi, rx, ry, rz):
        base_q = np.array(aim_rots[bi][0], dtype=np.float64)
        dq = np.array(quat_from_euler_xyz(rx, ry, rz), dtype=np.float64)
        return [float(x) for x in q_norm(q_mul(base_q, dq))]

    tf = [0.0, 0.06, 0.14, 0.28]
    b.add_animation("fire", [
        (bn[2], "rotation", tf, [q_mul_base(2, 0.0, 0.0, 0.0), q_mul_base(2, -0.16, 0.0, 0.0), q_mul_base(2, -0.05, 0.0, 0.0), q_mul_base(2, 0.0, 0.0, 0.0)]),
        (bn[4], "rotation", tf, [q_mul_base(4, 0.0, 0.0, 0.0), q_mul_base(4, -0.08, 0.0, 0.0), q_mul_base(4, -0.02, 0.0, 0.0), q_mul_base(4, 0.0, 0.0, 0.0)]),
        (bn[10], "rotation", tf, [q_mul_base(10, 0.0, 0.0, 0.0), q_mul_base(10, -0.22, 0.0, 0.0), q_mul_base(10, -0.08, 0.0, 0.0), q_mul_base(10, 0.0, 0.0, 0.0)]),
    ])

    th = [0.0, 0.09, 0.20, 0.36]
    b.add_animation("hit", [
        (bn[1], "rotation", th, [q_mul_base(1, 0.0, 0.0, 0.0), q_mul_base(1, -0.34, 0.24, -0.12), q_mul_base(1, -0.16, 0.10, -0.05), q_mul_base(1, 0.0, 0.0, 0.0)]),
        (bn[4], "rotation", th, [q_mul_base(4, 0.0, 0.0, 0.0), q_mul_base(4, -0.30, -0.20, 0.0), q_mul_base(4, -0.12, -0.08, 0.0), q_mul_base(4, 0.0, 0.0, 0.0)]),
    ])

    add_mocap_clip("death", mocap["death"])

    tc = [0.0, 0.25, 0.55]
    b.add_animation("capture", [
        (bn[1], "rotation", tc, [q_mul_base(1, 0.0, 0.0, 0.0), q_mul_base(1, -0.18, 0.12, 0.0), q_mul_base(1, -0.24, 0.15, 0.0)]),
        (bn[4], "rotation", tc, [q_mul_base(4, 0.0, 0.0, 0.0), q_mul_base(4, -0.12, -0.10, 0.0), q_mul_base(4, -0.16, -0.12, 0.0)]),
    ])

    add_mocap_clip("civilian_walk", mocap["civilian_walk"])

    fname = "officer.glb" if is_officer else "soldier.glb"
    return save_both(b, "characters", fname)


def main():
    print("Building upgraded AAA-proportioned items, gloved hands & WW2 soldiers...")
    meta = {
        "smg": build_smg(),
        "folding-camera": build_folding_camera(),
        "player-hands": build_player_hands(),
        "soldier": build_character(is_officer=False),
        "officer": build_character(is_officer=True),
    }
    with open(os.path.join(BASE, "art-source", "items_chars_meta.json"), "w") as f:
        json.dump(meta, f, indent=2)
    print("DONE_UPGRADED_MODELS")


if __name__ == "__main__":
    main()
