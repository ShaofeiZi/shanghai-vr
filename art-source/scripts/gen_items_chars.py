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


def build_character(is_officer=False):
    """Build a detailed 1.75m WW2 1937 infantry soldier / officer with:
    - Sculpted anatomical tunic, folds, haversack backpack, rolled blanket, canteen, pouches, leg puttees
    - Type 90 steel helmet (soldier) or peaked visor cap + Sam Browne belt + scabbard (officer)
    - Textured sculpted face (no crude C# box overlays)
    - Detailed Arisaka Type 38 bolt-action rifle with fixed bayonet
    - 19-bone skeleton & 7 expressive Battlefield-1 style combat animations
    """
    b = GLBBuilder()
    uniform_name = "officer-uniform" if is_officer else "soldier-uniform"
    m_cloth = b.add_pbr_material("UniformCloth", *pbr_paths("characters", uniform_name))
    m_leather = b.add_pbr_material("LeatherGear", *pbr_paths("characters", "leather-boots"))
    m_helmet = b.add_pbr_material("HelmetMetal", *pbr_paths("characters", "helmet-metal"))
    m_skin = b.add_pbr_material("FaceSkin", *pbr_paths("characters", "battle-skin"))
    m_brass = b.add_pbr_material("UniformBrass", *pbr_paths("items", "aged-brass"))
    m_gun = b.add_pbr_material("EnemyGunSteel", *pbr_paths("items", "gun-steel"))
    m_wood = b.add_pbr_material("EnemyGunWood", *pbr_paths("items", "walnut-wood"))

    bone_defs = [
        ("Hips", -1, (0.0, 0.94, 0.0)),           # 0
        ("Spine", 0, (0.0, 1.10, 0.0)),           # 1
        ("Chest", 1, (0.0, 1.32, 0.0)),           # 2
        ("Neck", 2, (0.0, 1.47, 0.01)),           # 3
        ("Head", 3, (0.0, 1.56, 0.015)),          # 4
        ("Shoulder_L", 2, (0.14, 1.42, 0.0)),     # 5
        ("UpperArm_L", 5, (0.22, 1.40, 0.0)),     # 6
        ("ForeArm_L", 6, (0.24, 1.13, 0.03)),     # 7
        ("Hand_L", 7, (0.22, 0.88, 0.07)),        # 8
        ("Shoulder_R", 2, (-0.14, 1.42, 0.0)),    # 9
        ("UpperArm_R", 9, (-0.22, 1.40, 0.0)),    # 10
        ("ForeArm_R", 10, (-0.24, 1.13, 0.03)),   # 11
        ("Hand_R", 11, (-0.22, 0.88, 0.07)),      # 12
        ("Thigh_L", 0, (0.105, 0.90, 0.0)),       # 13
        ("Shin_L", 13, (0.105, 0.48, 0.01)),      # 14
        ("Foot_L", 14, (0.105, 0.09, 0.0)),       # 15
        ("Thigh_R", 0, (-0.105, 0.90, 0.0)),      # 16
        ("Shin_R", 16, (-0.105, 0.48, 0.01)),     # 17
        ("Foot_R", 17, (-0.105, 0.09, 0.0)),      # 18
    ]

    children_map = {i: [] for i in range(len(bone_defs))}
    for i, (_, p, _) in enumerate(bone_defs):
        if p >= 0:
            children_map[p].append(i)

    cloth_md = MeshData(skinned=True)
    leather_md = MeshData(skinned=True)
    helmet_md = MeshData(skinned=True)
    skin_md = MeshData(skinned=True)
    brass_md = MeshData(skinned=True)

    # 10-ring sculpted anatomical field tunic with cloth pleats & waist cinch
    torso_specs = [
        (0.65 if is_officer else 0.75, 0.225 if is_officer else 0.205, 0.155, -0.005, 0, 0, 1.0, 0.0),
        (0.82, 0.195, 0.135, 0.0, 0, 0, 1.0, 0.0),
        (0.95, 0.168, 0.118, 0.004, 0, 1, 0.65, 0.35),   # belt cinch
        (1.04, 0.172, 0.120, 0.006, 1, 1, 1.0, 0.0),
        (1.16, 0.186, 0.128, 0.010, 1, 2, 0.45, 0.55),
        (1.28, 0.212, 0.138, 0.012, 2, 2, 1.0, 0.0),     # broad chest
        (1.39, 0.226, 0.130, 0.006, 2, 2, 1.0, 0.0),     # shoulders
        (1.45, 0.178, 0.102, 0.006, 2, 3, 0.78, 0.22),
        (1.485, 0.082, 0.076, 0.009, 3, 3, 1.0, 0.0),
    ]
    torso_rings, torso_j = [], []
    for idx, (y, rx, rz, zo, j0, j1, w0, w1) in enumerate(torso_specs):
        ring = []
        for s in range(22):
            a = 2.0 * math.pi * s / 22
            # Natural cloth pleating on tunic skirt & muscular chest contour
            pleat = 0.025 * math.sin(a * 6.0) if idx <= 1 else 0.0
            chest_shape = 1.0 + 0.07 * math.cos(2 * a) + pleat
            ring.append((math.cos(a) * rx * chest_shape, y, zo + math.sin(a) * rz * (1.0 + pleat)))
        torso_rings.append(ring)
        torso_j.append((j0, j1, w0, w1))
    cloth_md.add_loft(torso_rings, uv_scale=2.4, joint_indices=torso_j)

    # Stand-up military collar + folded collar tabs + 4 tunic pockets + front placket + brass buttons
    cloth_md.add_cylinder(0, 1.48, 0.01, 0.078, 0.074, 0.058, segs=18, joint_idx=3)
    cloth_md.add_box(0, 1.22, 0.136, 0.032, 0.46, 0.014, joint_idx=2)
    for sx in (-0.095, 0.095):
        cloth_md.add_box(sx, 1.30, 0.136, 0.095, 0.108, 0.024, joint_idx=2)      # breast pocket
        cloth_md.add_box(sx, 1.35, 0.146, 0.100, 0.030, 0.012, joint_idx=2)      # pocket flap
        cloth_md.add_box(sx * 1.15, 0.87, 0.135, 0.105, 0.115, 0.024, joint_idx=0)  # hip pocket
        brass_md.add_sphere(sx, 1.335, 0.152, 0.008, 0.008, 0.005, segs=8, rings=6, joint_idx=2)
        brass_md.add_box(sx * 0.52, 1.475, 0.076, 0.034, 0.016, 0.008, joint_idx=3)  # collar rank tab
    for by in (1.39, 1.30, 1.21, 1.12, 1.03):
        brass_md.add_sphere(0.0, by, 0.144, 0.0085, 0.0085, 0.005, segs=8, rings=6, joint_idx=2 if by > 1.15 else 1)

    # WW2 Field Belt + Triple Leather Cartridge Boxes + Shoulder Y-Straps + Backpack + Rolled Greatcoat + Canteen!
    leather_md.add_cylinder(0, 0.985, 0.005, 0.184, 0.182, 0.056, segs=22, joint_idx=0)
    brass_md.add_box(0, 0.985, 0.138, 0.054, 0.050, 0.018, joint_idx=0)
    for sx in (-0.115, 0.115):
        leather_md.add_box(sx, 0.975, 0.142, 0.082, 0.092, 0.048, joint_idx=0)
        leather_md.add_box(sx, 1.015, 0.158, 0.086, 0.032, 0.022, joint_idx=0)
        # Shoulder harness straps
        leather_md.add_box(sx * 1.05, 1.24, 0.134, 0.028, 0.42, 0.014, joint_idx=2)
        leather_md.add_box(sx * 1.05, 1.24, -0.132, 0.028, 0.42, 0.014, joint_idx=2)
    # Field haversack backpack & rolled horseshoe wool overcoat on back (iconic WW2 infantry silhouette)
    if not is_officer:
        cloth_md.add_box(0.0, 1.21, -0.185, 0.28, 0.30, 0.115, joint_idx=2)
        leather_md.add_box(-0.08, 1.21, -0.244, 0.026, 0.28, 0.014, joint_idx=2)
        leather_md.add_box(0.08, 1.21, -0.244, 0.026, 0.28, 0.014, joint_idx=2)
        # Rolled blanket arch over top & sides of pack
        cloth_md.add_cylinder(0.0, 1.385, -0.185, 0.052, 0.052, 0.33, segs=14, rz=math.pi / 2, joint_idx=2)
        # Hip canteen & bayonet scabbard
        helmet_md.add_sphere(-0.185, 0.91, -0.05, 0.048, 0.072, 0.036, segs=12, rings=8, joint_idx=0)
        leather_md.add_cylinder(0.185, 0.78, -0.03, 0.018, 0.014, 0.38, segs=10, rx=0.28, joint_idx=0)
    else:
        # Officer Sam Browne diagonal cross-strap + shoulder boards + map case + Guntō scabbard
        leather_md.add_box(0.0, 1.21, 0.140, 0.042, 0.46, 0.016, rz=0.58, joint_idx=2)
        leather_md.add_box(0.18, 0.92, -0.04, 0.055, 0.18, 0.15, joint_idx=0)  # leather map case
        for sx in (-0.165, 0.165):
            brass_md.add_box(sx, 1.448, 0.005, 0.098, 0.018, 0.048, rz=sx * -0.5, joint_idx=2)
        helmet_md.add_cylinder(0.19, 0.68, -0.10, 0.018, 0.015, 0.76, segs=12, rx=0.45, joint_idx=0)  # officer scabbard

    # Anatomical neck & sculpted head (chin, jaw, cheekbones, brow ridge, nose, ears)
    skin_md.add_cylinder(0, 1.515, 0.012, 0.055, 0.052, 0.092, segs=16, joint_idx=3)
    head_specs = [
        (1.495, 0.050, 0.064, 0.028),  # chin
        (1.535, 0.068, 0.084, 0.025),  # jaw/mouth
        (1.585, 0.080, 0.096, 0.022),  # cheekbones
        (1.630, 0.082, 0.100, 0.018),  # brow ridge
        (1.685, 0.078, 0.096, 0.012),  # forehead
        (1.730, 0.054, 0.068, 0.010),  # crown
        (1.750, 0.010, 0.012, 0.010),  # top
    ]
    head_rings, head_j = [], []
    for y, rx, rz, zo in head_specs:
        ring = [(math.cos(2 * math.pi * s / 20) * rx, y, zo + math.sin(2 * math.pi * s / 20) * rz) for s in range(20)]
        head_rings.append(ring)
        head_j.append((4, 4, 1.0, 0.0))
    skin_md.add_loft(head_rings, uv_scale=1.6, joint_indices=head_j)
    # Sculpted nose, eyes, brow shadow, mouth & ears directly in the head mesh
    skin_md.add_box(0, 1.592, 0.118, 0.020, 0.036, 0.024, rx=-0.20, joint_idx=4)
    leather_md.add_box(0, 1.630, 0.112, 0.112, 0.011, 0.015, joint_idx=4)   # stern brow ridge
    for sx in (-0.031, 0.031):
        leather_md.add_sphere(sx, 1.613, 0.106, 0.014, 0.009, 0.010, segs=8, rings=6, joint_idx=4)  # eye socket shadow
    leather_md.add_box(0, 1.552, 0.102, 0.044, 0.008, 0.010, joint_idx=4)   # mouth crease
    for sx in (-0.083, 0.083):
        skin_md.add_sphere(sx, 1.60, 0.015, 0.015, 0.028, 0.018, segs=10, rings=6, joint_idx=4)

    # Authentic Type 90 Steel Helmet (soldier) or Officer Peaked Cap
    if not is_officer:
        h_prof = [
            (0.126, 1.615),
            (0.122, 1.635),
            (0.112, 1.665),
            (0.106, 1.710),
            (0.088, 1.752),
            (0.056, 1.778),
            (0.005, 1.788),
        ]
        helmet_md.add_lathe(h_prof, 0.0, 0.0, 0.006, segs=26, scale_xyz=(1.02, 1.0, 1.15), uv_scale=2.2, joint_idx=4)
        brass_md.add_sphere(0.0, 1.685, 0.124, 0.016, 0.016, 0.007, segs=10, rings=6, joint_idx=4)  # front helmet star
        leather_md.add_box(0, 1.515, 0.072, 0.140, 0.013, 0.013, joint_idx=4)  # chin strap
    else:
        cloth_md.add_cylinder(0, 1.69, 0.015, 0.094, 0.108, 0.068, segs=24, joint_idx=4)
        cloth_md.add_cylinder(0, 1.735, 0.015, 0.108, 0.116, 0.032, segs=24, joint_idx=4)
        leather_md.add_cylinder(0, 1.662, 0.018, 0.097, 0.097, 0.024, segs=24, joint_idx=4)
        leather_md.add_box(0, 1.652, 0.112, 0.150, 0.012, 0.078, rx=0.28, joint_idx=4)
        brass_md.add_sphere(0, 1.708, 0.115, 0.017, 0.017, 0.008, segs=12, rings=8, joint_idx=4)

    # Sculpted sleeves with deltoid shoulders, elbow folds & articulated cuffs/hands
    for side, j_sh, j_up, j_fa, j_hd in [(1, 5, 6, 7, 8), (-1, 9, 10, 11, 12)]:
        cloth_md.add_sphere(side * 0.22, 1.39, 0.0, 0.072, 0.072, 0.070, segs=14, rings=10, joint_idx=j_up)
        cloth_md.add_cylinder(side * 0.23, 1.265, 0.015, 0.056, 0.064, 0.27, segs=16, rx=-0.10, joint_idx=j_up)
        cloth_md.add_sphere(side * 0.235, 1.13, 0.030, 0.052, 0.052, 0.052, segs=12, rings=8, joint_idx=j_fa)  # elbow crease
        cloth_md.add_cylinder(side * 0.23, 1.005, 0.050, 0.045, 0.054, 0.25, segs=16, rx=-0.15, joint_idx=j_fa)
        skin_md.add_sphere(side * 0.22, 0.865, 0.072, 0.034, 0.046, 0.028, segs=12, rings=8, joint_idx=j_hd)

    # Bloused military trousers + wrapped canvas leg puttees (绑腿) + hobnail leather boots
    for side, j_th, j_sh, j_ft in [(1, 13, 14, 15), (-1, 16, 17, 18)]:
        cloth_md.add_cylinder(side * 0.105, 0.69, 0.005, 0.078, 0.096, 0.43, segs=16, joint_idx=j_th)
        cloth_md.add_sphere(side * 0.105, 0.49, 0.015, 0.068, 0.066, 0.068, segs=12, rings=8, joint_idx=j_sh)  # bloused knee
        # Wrapped puttee ridges along calf
        for wrap in range(4):
            wy = 0.24 + wrap * 0.056
            wr = 0.055 + wrap * 0.003
            cloth_md.add_cylinder(side * 0.105, wy, 0.008, wr, wr + 0.003, 0.054, segs=16, joint_idx=j_sh)
        leather_md.add_cylinder(side * 0.105, 0.145, 0.008, 0.056, 0.060, 0.19, segs=16, joint_idx=j_sh)
        leather_md.add_box(side * 0.105, 0.048, 0.054, 0.104, 0.076, 0.240, joint_idx=j_ft)
        leather_md.add_box(side * 0.105, 0.012, 0.056, 0.110, 0.024, 0.250, joint_idx=j_ft)

    m_char = b.add_mesh(
        "OfficerMesh" if is_officer else "SoldierMesh",
        [(cloth_md, m_cloth), (leather_md, m_leather), (helmet_md, m_helmet), (skin_md, m_skin), (brass_md, m_brass)],
    )

    # Authentic WW2 Arisaka Type 38 Bolt-Action Rifle with fixed bayonet (replaces stubby boxy toy SMG!)
    g_steel, g_wood, g_brass = MeshData(), MeshData(), MeshData()
    # Full-length sculpted walnut rifle stock & shoulder butt
    add_curved_tube(g_wood, [(0, -0.045, -0.34), (0, -0.022, -0.18), (0, 0.0, 0.04), (0, 0.008, 0.36), (0, 0.012, 0.62)],
                    [(0.020, 0.058), (0.019, 0.042), (0.022, 0.032), (0.020, 0.024), (0.017, 0.019)], segs=12)
    g_steel.add_box(0, -0.045, -0.344, 0.042, 0.116, 0.009)  # steel buttplate
    # Receiver, bolt cylinder, bolt lever + ball knob, tangent rear sight
    g_steel.add_cylinder(0, 0.028, 0.06, 0.016, 0.016, 0.22, segs=14, rx=math.pi / 2)
    g_steel.add_box(0.026, 0.026, -0.01, 0.046, 0.009, 0.010)
    g_steel.add_sphere(0.052, 0.026, -0.01, 0.013, 0.013, 0.013, segs=10, rings=8)  # bolt knob
    g_steel.add_box(0, 0.048, 0.22, 0.018, 0.016, 0.055)  # rear sight ladder
    # Long steel barrel + barrel bands + cleaning rod + fixed Type 30 bayonet!
    g_steel.add_cylinder(0, 0.028, 0.48, 0.011, 0.009, 0.66, segs=14, rx=math.pi / 2)
    g_steel.add_cylinder(0, 0.006, 0.56, 0.004, 0.004, 0.38, segs=8, rx=math.pi / 2)  # cleaning rod
    for bz in (0.36, 0.60):
        g_steel.add_box(0, 0.018, bz, 0.038, 0.048, 0.018)
    g_steel.add_box(0, 0.044, 0.78, 0.006, 0.020, 0.012)  # front sight
    # Fixed Type 30 bayonet (gleaming tapered blade below muzzle)
    g_brass.add_box(0, -0.006, 0.72, 0.022, 0.046, 0.014)  # bayonet crossguard
    g_steel.add_box(0, -0.012, 0.90, 0.008, 0.024, 0.34)   # bayonet blade
    m_egun = b.add_mesh("EnemySMG", [(g_steel, m_gun), (g_wood, m_wood), (g_brass, m_brass)])

    bone_node_indices, ibms = [], []
    for i, (name, p, wpos) in enumerate(bone_defs):
        lpos = wpos if p < 0 else tuple(wpos[k] - bone_defs[p][2][k] for k in range(3))
        bone_node_indices.append(b.add_node(name, translation=list(lpos), is_root=False))
        ibm = np.eye(4, dtype=np.float32)
        ibm[0, 3], ibm[1, 3], ibm[2, 3] = -wpos[0], -wpos[1], -wpos[2]
        ibms.append(ibm)

    n_head_anchor = b.add_node("HeadHitAnchor", translation=[0.0, 0.07, 0.01], is_root=False)
    n_torso_anchor = b.add_node("TorsoHitAnchor", translation=[0.0, -0.06, 0.0], is_root=False)
    n_muzzle = b.add_node("MuzzlePoint", translation=[0.0, 0.028, 0.82], is_root=False)
    n_weapon = b.add_node("WeaponMount", mesh=m_egun, translation=[0.04, 0.02, 0.04],
                          rotation=quat_from_euler_xyz(0.0, 0.0, 0.0), children=[n_muzzle], is_root=False)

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
    def q(rx=0.0, ry=0.0, rz=0.0): return quat_from_euler_xyz(rx, ry, rz)

    # 1. idle (2.0s lively combat-ready breathing & scanning; keeps hips near 0.94m for accurate crouch headshot clearance)
    ti = [0.0, 0.5, 1.0, 1.5, 2.0]
    b.add_animation("idle", [
        (bn[0], "translation", ti, [[0, 0.94, 0], [0, 0.955, 0], [0, 0.94, 0], [0, 0.952, 0], [0, 0.94, 0]]),
        (bn[1], "rotation", ti, [q(0.05, -0.08), q(0.02, 0.0), q(0.05, 0.08), q(0.03, 0.0), q(0.05, -0.08)]),
        (bn[4], "rotation", ti, [q(-0.02, 0.14), q(0.0, 0.02), q(-0.02, -0.14), q(0.0, -0.02), q(-0.02, 0.14)]),
        (bn[6], "rotation", ti, [q(-0.62, 0.0, -0.24), q(-0.56, 0.0, -0.22), q(-0.62, 0.0, -0.24), q(-0.56, 0.0, -0.22), q(-0.62, 0.0, -0.24)]),
        (bn[7], "rotation", [0.0, 2.0], [q(-0.78, -0.48, 0.0), q(-0.78, -0.48, 0.0)]),
        (bn[10], "rotation", ti, [q(-0.56, 0.0, 0.14), q(-0.50, 0.0, 0.12), q(-0.56, 0.0, 0.14), q(-0.50, 0.0, 0.12), q(-0.56, 0.0, 0.14)]),
        (bn[11], "rotation", [0.0, 2.0], [q(-0.82, 0.18, 0.0), q(-0.82, 0.18, 0.0)]),
        (bn[12], "rotation", [0.0, 2.0], [q(1.28, 0.0, 0.0), q(1.28, 0.0, 0.0)]),
        (bn[13], "rotation", [0.0, 2.0], [q(-0.14), q(-0.14)]),
        (bn[14], "rotation", [0.0, 2.0], [q(0.24), q(0.24)]),
        (bn[16], "rotation", [0.0, 2.0], [q(0.12), q(0.12)]),
        (bn[17], "rotation", [0.0, 2.0], [q(0.18), q(0.18)]),
    ])

    # 2. walk (0.68s aggressive Battlefield-1 combat jog with strong stride, hip twist & arm pump)
    tw = [0.0, 0.17, 0.34, 0.51, 0.68]
    b.add_animation("walk", [
        (bn[0], "translation", tw, [[0, 0.94, 0], [0, 0.975, 0], [0, 0.94, 0], [0, 0.975, 0], [0, 0.94, 0]]),
        (bn[0], "rotation", tw, [q(0.06, -0.14, 0.04), q(0.08, 0.0, 0.0), q(0.06, 0.14, -0.04), q(0.08, 0.0, 0.0), q(0.06, -0.14, 0.04)]),
        (bn[1], "rotation", tw, [q(0.05, 0.12), q(0.03, 0.0), q(0.05, -0.12), q(0.03, 0.0), q(0.05, 0.12)]),
        (bn[4], "rotation", tw, [q(-0.08, -0.06), q(-0.06, 0.0), q(-0.08, 0.06), q(-0.06, 0.0), q(-0.08, -0.06)]),
        # Vigorous knee drive & leg push-off
        (bn[13], "rotation", tw, [q(-0.72), q(-0.06), q(0.55), q(-0.22), q(-0.72)]),
        (bn[14], "rotation", tw, [q(0.22), q(0.12), q(0.84), q(0.98), q(0.22)]),
        (bn[16], "rotation", tw, [q(0.55), q(-0.22), q(-0.72), q(-0.06), q(0.55)]),
        (bn[17], "rotation", tw, [q(0.84), q(0.98), q(0.22), q(0.12), q(0.84)]),
        # Rifle pumped dynamically across chest while sprinting!
        (bn[6], "rotation", tw, [q(-0.62, 0.10, -0.26), q(-0.46, 0.0, -0.24), q(-0.34, -0.10, -0.22), q(-0.48, 0.0, -0.24), q(-0.62, 0.10, -0.26)]),
        (bn[7], "rotation", tw, [q(-0.92, -0.58, 0.0), q(-0.82, -0.52, 0.0), q(-0.75, -0.46, 0.0), q(-0.84, -0.52, 0.0), q(-0.92, -0.58, 0.0)]),
        (bn[10], "rotation", tw, [q(-0.32, -0.08, 0.16), q(-0.48, 0.0, 0.14), q(-0.64, 0.08, 0.12), q(-0.48, 0.0, 0.14), q(-0.32, -0.08, 0.16)]),
        (bn[11], "rotation", tw, [q(-0.86, 0.22, 0.0), q(-0.82, 0.18, 0.0), q(-0.90, 0.14, 0.0), q(-0.82, 0.18, 0.0), q(-0.86, 0.22, 0.0)]),
        (bn[12], "rotation", tw, [q(1.22, 0.0, 0.0), q(1.18, 0.0, 0.0), q(1.25, 0.0, 0.0), q(1.18, 0.0, 0.0), q(1.22, 0.0, 0.0)]),
    ])

    # 3. aim (1.3s shouldered combat stance with live breathing & sight sway)
    ta = [0.0, 0.35, 0.70, 1.00, 1.30]
    b.add_animation("aim", [
        (bn[0], "translation", ta, [[0, 0.94, 0], [0, 0.952, 0], [0, 0.94, 0], [0, 0.950, 0], [0, 0.94, 0]]),
        (bn[1], "rotation", ta, [q(0.06, -0.18), q(0.04, -0.14), q(0.06, -0.20), q(0.05, -0.15), q(0.06, -0.18)]),
        (bn[4], "rotation", ta, [q(-0.02, 0.18, 0.05), q(0.0, 0.15, 0.04), q(-0.02, 0.20, 0.05), q(-0.01, 0.16, 0.04), q(-0.02, 0.18, 0.05)]),
        (bn[6], "rotation", ta, [q(-1.08, 0.0, -0.36), q(-1.03, 0.03, -0.35), q(-1.09, -0.02, -0.36), q(-1.04, 0.02, -0.35), q(-1.08, 0.0, -0.36)]),
        (bn[7], "rotation", ta, [q(-0.54, -0.64, 0.0), q(-0.52, -0.62, 0.0), q(-0.55, -0.65, 0.0), q(-0.52, -0.62, 0.0), q(-0.54, -0.64, 0.0)]),
        (bn[10], "rotation", ta, [q(-1.14, 0.0, 0.08), q(-1.10, 0.02, 0.08), q(-1.16, -0.02, 0.08), q(-1.11, 0.02, 0.08), q(-1.14, 0.0, 0.08)]),
        (bn[11], "rotation", ta, [q(-0.46, 0.12, 0.0), q(-0.44, 0.12, 0.0), q(-0.47, 0.12, 0.0), q(-0.45, 0.12, 0.0), q(-0.46, 0.12, 0.0)]),
        (bn[12], "rotation", ta, [q(1.52, 0.0, 0.0), q(1.50, 0.0, 0.0), q(1.53, 0.0, 0.0), q(1.50, 0.0, 0.0), q(1.52, 0.0, 0.0)]),
        (bn[13], "rotation", [0.0, 1.3], [q(-0.18), q(-0.18)]),
        (bn[14], "rotation", [0.0, 1.3], [q(0.28), q(0.28)]),
        (bn[16], "rotation", [0.0, 1.3], [q(0.16), q(0.16)]),
        (bn[17], "rotation", [0.0, 1.3], [q(0.22), q(0.22)]),
    ])

    # 4. fire (0.30s sharp shoulder recoil impulse)
    tf = [0.0, 0.06, 0.14, 0.30]
    b.add_animation("fire", [
        (bn[2], "rotation", tf, [q(0.10, -0.20), q(-0.18, -0.22), q(-0.04, -0.20), q(0.10, -0.20)]),
        (bn[4], "rotation", tf, [q(-0.04, 0.20), q(-0.14, 0.20), q(-0.06, 0.20), q(-0.04, 0.20)]),
        (bn[10], "rotation", tf, [q(-1.14, 0.0, 0.08), q(-1.42, 0.0, 0.10), q(-1.22, 0.0, 0.08), q(-1.14, 0.0, 0.08)]),
        (bn[12], "rotation", tf, [q(1.52, 0.0, 0.0), q(1.36, 0.0, 0.0), q(1.48, 0.0, 0.0), q(1.52, 0.0, 0.0)]),
    ])

    # 5. hit (0.36s visceral bullet-impact stagger)
    th = [0.0, 0.09, 0.20, 0.36]
    b.add_animation("hit", [
        (bn[1], "rotation", th, [q(0.06), q(-0.44, 0.28, -0.14), q(-0.22, 0.12, -0.06), q(0.06)]),
        (bn[4], "rotation", th, [q(0.0), q(-0.42, -0.22), q(-0.18, -0.08), q(0.0)]),
        (bn[6], "rotation", th, [q(-0.60), q(-1.15, 0.0, -0.62), q(-0.85, 0.0, -0.38), q(-0.60)]),
        (bn[10], "rotation", th, [q(-0.60), q(-1.05, 0.0, 0.58), q(-0.78, 0.0, 0.32), q(-0.60)]),
    ])

    # 6. death (0.76s dramatic knee-buckle & twisted ragdoll fall)
    td = [0.0, 0.18, 0.44, 0.76]
    b.add_animation("death", [
        (bn[0], "translation", td, [[0, 0.92, 0], [0, 0.64, -0.14], [0, 0.22, -0.44], [0, 0.12, -0.62]]),
        (bn[0], "rotation", td, [q(0.0), q(-0.55, 0.22, 0.12), q(-1.32, 0.35, 0.18), q(-1.55, 0.42, 0.16)]),
        (bn[1], "rotation", td, [q(0.0), q(-0.38, -0.16), q(-0.14, -0.10), q(0.06, 0.0)]),
        (bn[4], "rotation", td, [q(0.0), q(-0.35, 0.22), q(0.18, 0.30), q(0.22, 0.35)]),
        (bn[6], "rotation", td, [q(-0.55), q(-1.35, 0.0, -0.65), q(-0.35, 0.0, -1.05), q(-0.12, 0.0, -1.25)]),
        (bn[10], "rotation", td, [q(-0.55), q(-1.20, 0.0, 0.60), q(-0.28, 0.0, 0.95), q(-0.10, 0.0, 1.12)]),
        (bn[13], "rotation", td, [q(0.0), q(-0.42), q(0.26, 0.0, -0.14), q(0.12, 0.0, -0.18)]),
        (bn[14], "rotation", td, [q(0.0), q(0.95), q(0.42), q(0.18)]),
        (bn[16], "rotation", td, [q(0.0), q(0.28), q(0.18, 0.0, 0.16), q(0.08, 0.0, 0.22)]),
        (bn[17], "rotation", td, [q(0.0), q(0.55), q(0.28), q(0.12)]),
    ])

    # 7. capture (0.55s brief flinch/pull-in)
    tc = [0.0, 0.25, 0.55]
    b.add_animation("capture", [
        (bn[1], "rotation", tc, [q(0.0), q(-0.18, 0.12), q(-0.26, 0.16)]),
        (bn[4], "rotation", tc, [q(0.0), q(-0.14, -0.12), q(-0.18, -0.14)]),
    ])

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
