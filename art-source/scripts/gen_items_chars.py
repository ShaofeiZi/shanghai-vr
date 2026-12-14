#!/usr/bin/env python3
"""
Generate P0 handheld items (smg.glb, folding-camera.glb), player-hands.glb,
and rigged/animated characters (soldier.glb, officer.glb) with 19 bones & 7 clips.
"""
import json
import math
import os
import numpy as np
from gltf_builder import GLBBuilder, MeshData, quat_from_euler_xyz

BASE = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TEX = os.path.join(BASE, "assets", "textures")
OUT = os.path.join(BASE, "assets", "models")


def pbr_paths(sub, name):
    return (
        os.path.join(TEX, sub, f"{name}_basecolor.png"),
        os.path.join(TEX, sub, f"{name}_normal.png"),
        os.path.join(TEX, sub, f"{name}_orm.png"),
    )


def build_smg():
    b = GLBBuilder()
    m_steel = b.add_pbr_material("GunSteel", *pbr_paths("items", "gun-steel"))
    m_walnut = b.add_pbr_material("WalnutWood", *pbr_paths("items", "walnut-wood"))
    m_brass = b.add_pbr_material("AgedBrass", *pbr_paths("items", "aged-brass"))
    m_dark = b.add_pbr_material("DarkMetal", base_factor=(0.12, 0.13, 0.14, 1.0), metallic=0.85, roughness=0.45)

    # Receiver & Barrel assembly (origin at pistol grip center, muzzle toward -Z)
    steel_md = MeshData()
    dark_md = MeshData()
    wood_md = MeshData()
    brass_md = MeshData()

    # Main receiver body (stepped & beveled silhouette)
    steel_md.add_box(0, 0.042, -0.14, 0.046, 0.056, 0.30, uv_scale=2.0)
    steel_md.add_box(0, 0.068, -0.13, 0.036, 0.014, 0.28, uv_scale=2.0)  # upper rib
    steel_md.add_box(0, 0.012, -0.10, 0.040, 0.024, 0.22, uv_scale=2.0)  # lower trigger frame
    # Ejection port recess on right side
    dark_md.add_box(0.022, 0.050, -0.14, 0.006, 0.018, 0.062)
    # Barrel + cooling fins (classic M1928)
    steel_md.add_cylinder(0, 0.046, -0.42, 0.013, 0.0115, 0.28, segs=18, rx=math.pi / 2, uv_scale=3.0)
    for k in range(14):
        fz = -0.305 - k * 0.0105
        steel_md.add_cylinder(0, 0.046, fz, 0.0185, 0.0185, 0.0045, segs=18, rx=math.pi / 2, uv_scale=3.0)
    # Cutts compensator at muzzle
    steel_md.add_cylinder(0, 0.046, -0.575, 0.0155, 0.0145, 0.055, segs=18, rx=math.pi / 2)
    dark_md.add_cylinder(0, 0.046, -0.603, 0.009, 0.009, 0.008, segs=14, rx=math.pi / 2)  # bore opening
    # Front sight blade & rear Lyman sight
    steel_md.add_box(0, 0.068, -0.575, 0.005, 0.022, 0.016)
    steel_md.add_box(0, 0.082, -0.02, 0.032, 0.020, 0.026)
    steel_md.add_box(-0.013, 0.088, -0.02, 0.005, 0.016, 0.022)
    steel_md.add_box(0.013, 0.088, -0.02, 0.005, 0.016, 0.022)
    # Trigger guard
    dark_md.add_box(0, -0.016, -0.052, 0.012, 0.005, 0.065)
    dark_md.add_box(0, -0.002, -0.082, 0.012, 0.030, 0.005)

    # Ergonomic walnut buttstock (lofted smooth curve from receiver to steel buttplate)
    stock_rings = []
    stock_specs = [
        (0.01, 0.036, 0.020, 0.024),
        (0.07, 0.024, 0.018, 0.028),
        (0.15, 0.006, 0.021, 0.042),
        (0.24, -0.015, 0.023, 0.058),
        (0.30, -0.026, 0.024, 0.066),
    ]
    for zc, yc, rx_s, ry_s in stock_specs:
        ring = []
        for s in range(14):
            a = 2.0 * math.pi * s / 14
            ring.append((math.cos(a) * rx_s, yc + math.sin(a) * ry_s, zc))
        stock_rings.append(ring)
    wood_md.add_loft(stock_rings, uv_scale=2.5)
    # Buttplate cap
    steel_md.add_box(0, -0.026, 0.304, 0.046, 0.130, 0.010, rx=0.14)
    # Pistol grip (contoured)
    wood_md.add_cylinder(0, -0.048, -0.008, 0.020, 0.018, 0.115, segs=14, rx=-0.34, uv_scale=3.0)
    # Horizontal ribbed foregrip (M1928A1 style)
    wood_md.add_box(0, 0.020, -0.35, 0.040, 0.036, 0.18, uv_scale=2.5)
    wood_md.add_cylinder(0, 0.008, -0.35, 0.020, 0.020, 0.175, segs=12, rx=math.pi / 2, uv_scale=2.5)
    # Brass sling swivels
    brass_md.add_cylinder(0, -0.088, 0.25, 0.006, 0.006, 0.016, segs=10, rz=math.pi / 2)
    brass_md.add_cylinder(0, 0.002, -0.43, 0.006, 0.006, 0.016, segs=10, rz=math.pi / 2)

    m_body = b.add_mesh("SMG_Body", [(steel_md, m_steel), (dark_md, m_dark), (wood_md, m_walnut), (brass_md, m_brass)])

    # Drum Magazine (separate movable node)
    mag_steel = MeshData()
    mag_brass = MeshData()
    mag_steel.add_cylinder(0, -0.068, -0.21, 0.082, 0.082, 0.048, segs=28, rx=math.pi / 2, uv_scale=2.5)
    mag_steel.add_cylinder(0, -0.068, -0.21, 0.064, 0.064, 0.056, segs=24, rx=math.pi / 2, uv_scale=2.5)
    mag_steel.add_box(0, -0.005, -0.21, 0.034, 0.048, 0.040)
    mag_brass.add_cylinder(0, -0.068, -0.180, 0.018, 0.018, 0.010, segs=16, rx=math.pi / 2)  # winding key
    mag_brass.add_box(0, -0.068, -0.175, 0.044, 0.009, 0.008)
    m_mag = b.add_mesh("DrumMagazine", [(mag_steel, m_steel), (mag_brass, m_brass)])

    # Bolt Handle (movable node)
    bolt_md = MeshData()
    bolt_md.add_cylinder(0, 0.080, -0.12, 0.008, 0.008, 0.022, segs=12)
    bolt_md.add_sphere(0, 0.094, -0.12, 0.011, 0.009, 0.011, segs=12, rings=8)
    m_bolt = b.add_mesh("BoltHandle", [(bolt_md, m_brass)])

    # Trigger (movable node)
    trig_md = MeshData()
    trig_md.add_box(0, -0.004, -0.052, 0.006, 0.024, 0.008, rx=0.25)
    m_trig = b.add_mesh("Trigger", [(trig_md, m_dark)])

    n_body = b.add_node("Receiver", mesh=m_body, is_root=False)
    n_mag = b.add_node("DrumMagazine", mesh=m_mag, is_root=False)
    n_bolt = b.add_node("BoltHandle", mesh=m_bolt, is_root=False)
    n_trig = b.add_node("Trigger", mesh=m_trig, is_root=False)
    n_muzzle = b.add_node("MuzzlePoint", translation=[0.0, 0.046, -0.615], is_root=False)
    b.add_node("SMG_Root", children=[n_body, n_mag, n_bolt, n_trig, n_muzzle], is_root=True)
    return b.save(os.path.join(OUT, "items", "smg.glb"))


def build_folding_camera():
    """Realistic 1930s Zeiss Ikon / Kodak Folding Pocket Camera.
    Compact true-to-life scale (~14cm wide, 9cm tall, 13cm deep) so it never blocks VR stereo view."""
    b = GLBBuilder()
    m_leather = b.add_pbr_material("CameraLeather", *pbr_paths("items", "camera-leather"))
    m_brass = b.add_pbr_material("AgedBrass", *pbr_paths("items", "aged-brass"))
    m_chrome = b.add_pbr_material("ChromeTrim", base_factor=(0.82, 0.83, 0.84, 1.0), metallic=0.92, roughness=0.22)
    m_bellows = b.add_pbr_material("BellowsLeather", base_factor=(0.07, 0.07, 0.08, 1.0), metallic=0.0, roughness=0.68)
    m_glass = b.add_pbr_material(
        "LensGlass",
        base_factor=(0.14, 0.36, 0.38, 0.92),
        metallic=0.1,
        roughness=0.05,
        emissive=(0.03, 0.09, 0.10),
    )

    body_l = MeshData()
    body_c = MeshData()
    body_b = MeshData()
    bellows_md = MeshData()
    glass_md = MeshData()

    # Main leatherette body with rounded side cylinders (origin at hand grip center, lens facing -Z)
    body_l.add_box(0, 0.01, -0.025, 0.108, 0.084, 0.040, uv_scale=4.0)
    for sx in (-0.054, 0.054):
        body_l.add_cylinder(sx, 0.01, -0.025, 0.020, 0.020, 0.084, segs=16, uv_scale=4.0)
    # Top and bottom chrome/brass edge rails
    for sy in (-0.034, 0.054):
        body_c.add_box(0, sy, -0.025, 0.110, 0.006, 0.042)
        for sx in (-0.054, 0.054):
            body_c.add_cylinder(sx, sy, -0.025, 0.021, 0.021, 0.006, segs=16)
    # Back door hinge & ruby film-counter window (facing player +Z)
    body_c.add_box(0, 0.01, -0.004, 0.092, 0.068, 0.003)
    body_l.add_box(0, 0.01, -0.002, 0.086, 0.062, 0.003, uv_scale=5.0)
    body_b.add_cylinder(0.024, 0.01, 0.001, 0.007, 0.007, 0.004, segs=14, rx=math.pi / 2)  # red film window bezel
    # Folding bed extending forward (-Z) + scissor struts
    body_l.add_box(0, -0.032, -0.085, 0.092, 0.007, 0.088, uv_scale=4.0)
    body_c.add_box(0, -0.028, -0.085, 0.084, 0.003, 0.082)
    for sx in (-0.042, 0.042):
        body_c.add_box(sx, -0.008, -0.072, 0.004, 0.006, 0.080, rx=0.58)
        body_c.add_box(sx, -0.008, -0.072, 0.004, 0.006, 0.080, rx=-0.58)
        body_c.add_box(sx, 0.010, -0.112, 0.006, 0.074, 0.006)  # front standard uprights

    # Multi-pleat tapered bellows (7 crisp accordion pleats)
    num_pleats = 7
    rings = []
    for k in range(num_pleats * 2 + 1):
        t = k / (num_pleats * 2)
        zc = -0.044 - t * 0.066
        ridge = 1.0 if (k % 2 == 0) else 0.84
        hw = (0.046 * (1.0 - t) + 0.027 * t) * ridge
        hh = (0.035 * (1.0 - t) + 0.027 * t) * ridge
        yc = 0.010
        # 8-point chamfered rectangle ring
        c = 0.004
        rings.append([
            (-hw + c, yc - hh, zc), (hw - c, yc - hh, zc),
            (hw, yc - hh + c, zc), (hw, yc + hh - c, zc),
            (hw - c, yc + hh, zc), (-hw + c, yc + hh, zc),
            (-hw, yc + hh - c, zc), (-hw, yc - hh + c, zc),
        ])
    bellows_md.add_loft(rings, uv_scale=3.0)

    # Compur-style front shutter & brass lens barrel
    body_c.add_cylinder(0, 0.010, -0.116, 0.030, 0.030, 0.012, segs=24, rx=math.pi / 2)
    body_b.add_cylinder(0, 0.010, -0.125, 0.025, 0.024, 0.014, segs=24, rx=math.pi / 2)
    body_c.add_cylinder(0, 0.010, -0.133, 0.021, 0.019, 0.008, segs=24, rx=math.pi / 2)
    # Recessed coated lens glass
    glass_md.add_sphere(0, 0.010, -0.132, 0.0165, 0.0165, 0.005, segs=20, rings=8)

    # Optical rangefinder / viewfinder on top
    body_c.add_box(0, 0.067, -0.025, 0.048, 0.022, 0.032)
    glass_md.add_box(0, 0.067, -0.0085, 0.022, 0.013, 0.003)  # rear eyepiece
    glass_md.add_box(0, 0.067, -0.0415, 0.026, 0.015, 0.003)  # front finder window
    # Film advance winding knob (left top)
    body_b.add_cylinder(-0.044, 0.064, -0.025, 0.012, 0.012, 0.014, segs=18)

    m_body = b.add_mesh(
        "CameraBody",
        [(body_l, m_leather), (body_c, m_chrome), (body_b, m_brass), (bellows_md, m_bellows), (glass_md, m_glass)],
    )
    # Movable ShutterButton
    shut_md = MeshData()
    shut_md.add_cylinder(0.042, 0.062, -0.024, 0.007, 0.006, 0.012, segs=14)
    m_shut = b.add_mesh("ShutterButton", [(shut_md, m_brass)])

    n_body = b.add_node("CameraBody", mesh=m_body, is_root=False)
    n_shut = b.add_node("ShutterButton", mesh=m_shut, is_root=False)
    n_lens = b.add_node("LensPoint", translation=[0.0, 0.010, -0.142], is_root=False)
    b.add_node("FoldingCamera_Root", children=[n_body, n_shut, n_lens], is_root=True)
    return b.save(os.path.join(OUT, "items", "folding-camera.glb"))


def build_player_hands():
    """Stylized-realistic gloved/bare first-person hands for holding SMG & Folding Camera."""
    b = GLBBuilder()
    m_skin = b.add_pbr_material("PlayerSkin", base_factor=(0.76, 0.59, 0.46, 1.0), metallic=0.0, roughness=0.68)
    m_cuff = b.add_pbr_material("CoatCuff", *pbr_paths("characters", "officer-uniform"))

    def make_hand(pose="gun"):
        skin_md = MeshData()
        cuff_md = MeshData()
        if pose == "gun":
            # Right hand gripping pistol grip at origin (0, -0.045, -0.008)
            cuff_md.add_cylinder(0.018, -0.065, 0.095, 0.036, 0.032, 0.11, segs=14, rx=math.pi / 2 + 0.15)
            skin_md.add_sphere(0.014, -0.048, 0.022, 0.018, 0.037, 0.034, segs=18, rings=12)  # palm
            skin_md.add_sphere(0.020, -0.031, 0.029, 0.016, 0.022, 0.028, segs=16, rings=10)  # knuckle pad
            # Curled fingers around grip
            for i, fy in enumerate([-0.030, -0.046, -0.062, -0.076]):
                if i == 0:
                    # Index finger reaching trigger
                    skin_md.add_cylinder(0.018, -0.016, -0.025, 0.008, 0.007, 0.048, segs=14, rx=math.pi / 2)
                    skin_md.add_sphere(0.018, -0.040, -0.025, 0.008, 0.008, 0.008, segs=12, rings=8)
                else:
                    skin_md.add_cylinder(0.002, fy, -0.018, 0.0085, 0.0075, 0.052, segs=14, rz=math.pi / 2)
                    skin_md.add_sphere(-0.023, fy, -0.018, 0.009, 0.0085, 0.0085, segs=12, rings=8)
                    skin_md.add_box(-0.030, fy + 0.002, -0.017, 0.0015, 0.009, 0.010)  # subtle nail plate
            # Thumb over top-left, with rounded joints instead of a blocky silhouette.
            skin_md.add_cylinder(-0.008, -0.014, 0.010, 0.0095, 0.008, 0.045, segs=14, rx=0.7, rz=0.5)
            skin_md.add_sphere(-0.019, 0.003, 0.013, 0.010, 0.011, 0.010, segs=14, rings=9)
            cuff_md.add_cylinder(0.018, -0.065, 0.068, 0.038, 0.037, 0.009, segs=18, rx=math.pi / 2 + 0.15)
        else:
            # Right hand cradling right side of folding camera
            cuff_md.add_cylinder(0.088, -0.025, 0.045, 0.035, 0.031, 0.10, segs=14, rx=math.pi / 2 + 0.2, ry=-0.25)
            skin_md.add_sphere(0.072, 0.006, -0.012, 0.015, 0.035, 0.031, segs=18, rings=12)
            skin_md.add_cylinder(0.052, 0.056, -0.022, 0.008, 0.007, 0.042, segs=10, rz=math.pi / 2 - 0.35)  # index on shutter
            for fy in [0.024, 0.006, -0.012]:
                skin_md.add_cylinder(0.058, fy, -0.044, 0.008, 0.007, 0.038, segs=10, rz=math.pi / 2)
        return b.add_mesh(f"RightHand_{pose}", [(skin_md, m_skin), (cuff_md, m_cuff)])

    m_hg = make_hand("gun")
    m_hc = make_hand("camera")
    n_hg = b.add_node("RightHand_GunPose", mesh=m_hg, is_root=False)
    n_hc = b.add_node("RightHand_CameraPose", mesh=m_hc, is_root=False)
    b.add_node("PlayerHands_Root", children=[n_hg, n_hc], is_root=True)
    return b.save(os.path.join(OUT, "characters", "player-hands.glb"))


def build_character(is_officer=False):
    """Build a 1.74m tall realistically proportioned 1930s soldier/officer with
    19-bone skeleton and 7 in-place AnimationClips (idle, walk, aim, fire, hit, death, capture)."""
    b = GLBBuilder()
    uniform_name = "officer-uniform" if is_officer else "soldier-uniform"
    m_cloth = b.add_pbr_material("UniformCloth", *pbr_paths("characters", uniform_name))
    m_leather = b.add_pbr_material("LeatherGear", *pbr_paths("characters", "leather-boots"))
    m_helmet = b.add_pbr_material("HelmetMetal", *pbr_paths("characters", "helmet-metal"))
    m_skin = b.add_pbr_material("FaceSkin", base_factor=(0.76, 0.59, 0.45, 1.0), metallic=0.0, roughness=0.72)
    m_brass = b.add_pbr_material("UniformBrass", *pbr_paths("items", "aged-brass"))
    m_gun = b.add_pbr_material("EnemyGunSteel", *pbr_paths("items", "gun-steel"))
    m_wood = b.add_pbr_material("EnemyGunWood", *pbr_paths("items", "walnut-wood"))

    # 19-bone skeleton in bind pose (feet at y=0, facing +Z)
    # Each entry: (name, parent_idx, bind_world_pos)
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

    # Create bone nodes (local translation = world - parent_world)
    joint_nodes = []
    ibms = []
    children_map = {i: [] for i in range(len(bone_defs))}
    for i, (_, p, _) in enumerate(bone_defs):
        if p >= 0:
            children_map[p].append(i)

    # Pre-allocate node indices for joints so we can attach anchors
    # First create mesh primitives (skinned)
    cloth_md = MeshData(skinned=True)
    leather_md = MeshData(skinned=True)
    helmet_md = MeshData(skinned=True)
    skin_md = MeshData(skinned=True)
    brass_md = MeshData(skinned=True)

    # Sculpted torso & coat skirt loft (blended across Hips=0, Spine=1, Chest=2)
    torso_specs = [
        # (y, rx, rz, z_off, j0, j1, w0, w1)
        (0.68 if is_officer else 0.78, 0.21 if is_officer else 0.19, 0.145, 0.0, 0, 0, 1.0, 0.0),
        (0.86, 0.185, 0.125, 0.0, 0, 0, 1.0, 0.0),
        (0.96, 0.172, 0.118, 0.004, 0, 1, 0.6, 0.4),
        (1.10, 0.168, 0.115, 0.008, 1, 1, 1.0, 0.0),
        (1.24, 0.195, 0.128, 0.010, 1, 2, 0.35, 0.65),
        (1.38, 0.218, 0.126, 0.006, 2, 2, 1.0, 0.0),
        (1.45, 0.175, 0.100, 0.005, 2, 3, 0.8, 0.2),
        (1.48, 0.078, 0.072, 0.008, 3, 3, 1.0, 0.0),
    ]
    torso_rings = []
    torso_j = []
    for y, rx, rz, zo, j0, j1, w0, w1 in torso_specs:
        ring = []
        for s in range(18):
            a = 2.0 * math.pi * s / 18
            # Slight chest & back anatomical shaping
            mod = 1.0 + 0.06 * math.cos(2 * a)
            ring.append((math.cos(a) * rx * mod, y, zo + math.sin(a) * rz))
        torso_rings.append(ring)
        torso_j.append((j0, j1, w0, w1))
    cloth_md.add_loft(torso_rings, uv_scale=2.2, joint_indices=torso_j)

    # Stand-up collar & breast pockets & brass buttons
    cloth_md.add_cylinder(0, 1.475, 0.01, 0.074, 0.070, 0.055, segs=16, joint_idx=3)
    for sx in (-0.095, 0.095):
        cloth_md.add_box(sx, 1.29, 0.128, 0.095, 0.105, 0.022, joint_idx=2)
        brass_md.add_sphere(sx, 1.32, 0.140, 0.008, 0.008, 0.005, segs=8, rings=6, joint_idx=2)
    for by in [1.38, 1.29, 1.20, 1.11, 1.02]:
        brass_md.add_sphere(0.0, by, 0.130, 0.009, 0.009, 0.006, segs=8, rings=6, joint_idx=2 if by > 1.15 else 1)

    # Waist leather belt + ammo pouches + officer Sam Browne diagonal strap
    leather_md.add_cylinder(0, 0.99, 0.005, 0.184, 0.182, 0.055, segs=20, joint_idx=0)
    brass_md.add_box(0, 0.99, 0.130, 0.052, 0.048, 0.018, joint_idx=0)  # belt buckle
    for sx in (-0.11, 0.11):
        leather_md.add_box(sx, 0.98, 0.132, 0.072, 0.088, 0.044, joint_idx=0)  # ammo pouch
    if is_officer:
        # Diagonal Sam Browne leather strap across chest + shoulder boards
        leather_md.add_box(0.0, 1.21, 0.128, 0.040, 0.44, 0.016, rz=0.58, joint_idx=2)
        for sx in (-0.16, 0.16):
            brass_md.add_box(sx, 1.445, 0.005, 0.095, 0.016, 0.045, rz=sx * -0.5, joint_idx=2)

    # Neck & realistically sculpted head (lofted oval cranium + jaw + nose bridge + ears)
    skin_md.add_cylinder(0, 1.51, 0.012, 0.056, 0.052, 0.09, segs=14, joint_idx=3)
    head_specs = [
        (1.50, 0.056, 0.068, 0.024),  # chin/jaw
        (1.54, 0.072, 0.085, 0.022),  # mouth
        (1.59, 0.079, 0.094, 0.020),  # cheekbones
        (1.64, 0.082, 0.098, 0.016),  # brow
        (1.69, 0.078, 0.095, 0.012),  # forehead
        (1.73, 0.055, 0.068, 0.010),  # crown
        (1.75, 0.010, 0.012, 0.010),  # top
    ]
    head_rings = []
    head_j = []
    for y, rx, rz, zo in head_specs:
        ring = []
        for s in range(16):
            a = 2.0 * math.pi * s / 16
            ring.append((math.cos(a) * rx, y, zo + math.sin(a) * rz))
        head_rings.append(ring)
        head_j.append((4, 4, 1.0, 0.0))
    skin_md.add_loft(head_rings, uv_scale=1.5, joint_indices=head_j)
    # Nose bridge & brow ridge & ears
    skin_md.add_box(0, 1.595, 0.114, 0.020, 0.038, 0.022, rx=-0.18, joint_idx=4)
    for sx in (-0.082, 0.082):
        skin_md.add_sphere(sx, 1.60, 0.015, 0.014, 0.026, 0.018, segs=8, rings=6, joint_idx=4)

    # Headgear: M35-style steel helmet for soldier; peaked officer visor cap for officer
    if not is_officer:
        h_prof = [
            (0.118, 1.625),
            (0.114, 1.645),
            (0.106, 1.675),
            (0.102, 1.715),
            (0.086, 1.750),
            (0.054, 1.774),
            (0.005, 1.784),
        ]
        helmet_md.add_lathe(h_prof, 0.0, 0.0, 0.008, segs=22, scale_xyz=(1.0, 1.0, 1.12), uv_scale=2.0, joint_idx=4)
        # Chin strap
        leather_md.add_box(0, 1.52, 0.068, 0.135, 0.012, 0.012, joint_idx=4)
    else:
        # Officer peaked cap
        cloth_md.add_cylinder(0, 1.69, 0.015, 0.092, 0.104, 0.065, segs=20, joint_idx=4)
        cloth_md.add_cylinder(0, 1.73, 0.015, 0.104, 0.112, 0.032, segs=20, joint_idx=4)
        leather_md.add_cylinder(0, 1.662, 0.018, 0.095, 0.095, 0.022, segs=20, joint_idx=4)  # cap band
        leather_md.add_box(0, 1.652, 0.108, 0.145, 0.012, 0.075, rx=0.28, joint_idx=4)       # visor peak
        brass_md.add_sphere(0, 1.705, 0.110, 0.016, 0.016, 0.008, segs=10, rings=8, joint_idx=4)  # cap badge

    # Arms (Left: 6,7,8; Right: 10,11,12)
    for side, j_sh, j_up, j_fa, j_hd in [(1, 5, 6, 7, 8), (-1, 9, 10, 11, 12)]:
        # Deltoid shoulder cap
        cloth_md.add_sphere(side * 0.215, 1.39, 0.0, 0.068, 0.068, 0.066, segs=12, rings=8, joint_idx=j_up)
        # Upper arm sleeve
        cloth_md.add_cylinder(side * 0.23, 1.265, 0.015, 0.052, 0.060, 0.27, segs=14, rx=-0.10, joint_idx=j_up)
        # Forearm sleeve
        cloth_md.add_cylinder(side * 0.23, 1.005, 0.050, 0.042, 0.050, 0.25, segs=14, rx=-0.15, joint_idx=j_fa)
        # Hand
        skin_md.add_sphere(side * 0.22, 0.865, 0.072, 0.032, 0.044, 0.026, segs=10, rings=8, joint_idx=j_hd)

    # Legs (Left: 13,14,15; Right: 16,17,18) — feet touch y = 0.0 exactly
    for side, j_th, j_sh, j_ft in [(1, 13, 14, 15), (-1, 16, 17, 18)]:
        # Thigh trousers
        cloth_md.add_cylinder(side * 0.105, 0.69, 0.005, 0.072, 0.090, 0.42, segs=14, joint_idx=j_th)
        # Knee + calf puttees/trousers
        cloth_md.add_cylinder(side * 0.105, 0.34, 0.008, 0.056, 0.068, 0.28, segs=14, joint_idx=j_sh)
        # Leather boot shaft
        leather_md.add_cylinder(side * 0.105, 0.145, 0.008, 0.054, 0.058, 0.19, segs=14, joint_idx=j_sh)
        # Boot foot & sole resting strictly at y = 0.0
        leather_md.add_box(side * 0.105, 0.048, 0.052, 0.102, 0.076, 0.235, joint_idx=j_ft)
        leather_md.add_box(side * 0.105, 0.012, 0.054, 0.108, 0.024, 0.245, joint_idx=j_ft)

    # Add character mesh
    m_char = b.add_mesh(
        "OfficerMesh" if is_officer else "SoldierMesh",
        [
            (cloth_md, m_cloth),
            (leather_md, m_leather),
            (helmet_md, m_helmet),
            (skin_md, m_skin),
            (brass_md, m_brass),
        ],
    )

    # Enemy rifle / submachine gun mesh attached to Hand_R bone (oriented to aim forward when arms raise)
    g_steel = MeshData()
    g_wood = MeshData()
    g_steel.add_box(0, 0.02, 0.18, 0.036, 0.044, 0.26)
    g_steel.add_cylinder(0, 0.025, 0.44, 0.012, 0.010, 0.30, segs=12, rx=math.pi / 2)
    g_steel.add_cylinder(0, -0.055, 0.24, 0.062, 0.062, 0.038, segs=16, rx=math.pi / 2)
    g_wood.add_box(0, -0.01, -0.06, 0.036, 0.076, 0.24)
    g_wood.add_box(0, 0.005, 0.35, 0.034, 0.030, 0.16)
    m_egun = b.add_mesh("EnemySMG", [(g_steel, m_gun), (g_wood, m_wood)])

    # Build bone hierarchy nodes bottom-up or patch children
    # Create nodes in order 0..18 first, then add anchors and wire children
    bone_node_indices = []
    for i, (name, p, wpos) in enumerate(bone_defs):
        if p < 0:
            lpos = wpos
        else:
            pw = bone_defs[p][2]
            lpos = (wpos[0] - pw[0], wpos[1] - pw[1], wpos[2] - pw[2])
        n_idx = b.add_node(name, translation=list(lpos), is_root=False)
        bone_node_indices.append(n_idx)
        ibm = np.eye(4, dtype=np.float32)
        ibm[0, 3] = -wpos[0]
        ibm[1, 3] = -wpos[1]
        ibm[2, 3] = -wpos[2]
        ibms.append(ibm)

    # Attach hit anchors & weapon mount directly to bones
    n_head_anchor = b.add_node("HeadHitAnchor", translation=[0.0, 0.07, 0.01], is_root=False)
    n_torso_anchor = b.add_node("TorsoHitAnchor", translation=[0.0, -0.06, 0.0], is_root=False)
    n_muzzle = b.add_node("MuzzlePoint", translation=[0.0, 0.025, 0.60], is_root=False)
    n_weapon = b.add_node(
        "WeaponMount",
        mesh=m_egun,
        translation=[0.04, 0.02, 0.04],
        rotation=quat_from_euler_xyz(0.0, 0.0, 0.0),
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
    root_name = "Officer_Root" if is_officer else "Soldier_Root"
    b.add_node(root_name, children=[bone_node_indices[0], n_mesh], is_root=True)

    # Helper to add rotation tracks cleanly
    bn = bone_node_indices

    def q(rx=0.0, ry=0.0, rz=0.0):
        return quat_from_euler_xyz(rx, ry, rz)

    # 1. idle (2.0s loop: subtle breathing & ready stance holding weapon)
    b.add_animation("idle", [
        (bn[1], "rotation", [0.0, 1.0, 2.0], [q(0.03), q(-0.02), q(0.03)]),
        (bn[4], "rotation", [0.0, 1.0, 2.0], [q(0.0, 0.05), q(0.0, -0.05), q(0.0, 0.05)]),
        (bn[6], "rotation", [0.0, 2.0], [q(-0.55, 0.0, -0.22), q(-0.55, 0.0, -0.22)]),
        (bn[7], "rotation", [0.0, 2.0], [q(-0.75, -0.45, 0.0), q(-0.75, -0.45, 0.0)]),
        (bn[10], "rotation", [0.0, 2.0], [q(-0.52, 0.0, 0.14), q(-0.52, 0.0, 0.14)]),
        (bn[11], "rotation", [0.0, 2.0], [q(-0.78, 0.18, 0.0), q(-0.78, 0.18, 0.0)]),
        (bn[12], "rotation", [0.0, 2.0], [q(1.25, 0.0, 0.0), q(1.25, 0.0, 0.0)]),
    ])

    # 2. walk (0.88s in-place stride cycle matching enemy.pace ~1.0-1.3 m/s)
    tw = [0.0, 0.22, 0.44, 0.66, 0.88]
    b.add_animation("walk", [
        (bn[0], "translation", tw, [[0, 0.94, 0], [0, 0.965, 0], [0, 0.94, 0], [0, 0.965, 0], [0, 0.94, 0]]),
        (bn[0], "rotation", tw, [q(0.04, -0.06), q(0.05, 0.0), q(0.04, 0.06), q(0.05, 0.0), q(0.04, -0.06)]),
        (bn[13], "rotation", tw, [q(-0.46), q(0.0), q(0.42), q(0.05), q(-0.46)]),
        (bn[14], "rotation", tw, [q(0.12), q(0.08), q(0.55), q(0.68), q(0.12)]),
        (bn[16], "rotation", tw, [q(0.42), q(0.05), q(-0.46), q(0.0), q(0.42)]),
        (bn[17], "rotation", tw, [q(0.55), q(0.68), q(0.12), q(0.08), q(0.55)]),
        # Keep arms carrying weapon at hip while walking
        (bn[6], "rotation", [0.0, 0.88], [q(-0.48, 0.0, -0.25), q(-0.48, 0.0, -0.25)]),
        (bn[7], "rotation", [0.0, 0.88], [q(-0.80, -0.50, 0.0), q(-0.80, -0.50, 0.0)]),
        (bn[10], "rotation", [0.0, 0.88], [q(-0.45, 0.0, 0.14), q(-0.45, 0.0, 0.14)]),
        (bn[11], "rotation", [0.0, 0.88], [q(-0.82, 0.15, 0.0), q(-0.82, 0.15, 0.0)]),
        (bn[12], "rotation", [0.0, 0.88], [q(1.22, 0.0, 0.0), q(1.22, 0.0, 0.0)]),
    ])

    # 3. aim (0.8s aiming stance — weapon shouldered & pointing directly +Z)
    ta = [0.0, 0.4, 0.8]
    b.add_animation("aim", [
        (bn[1], "rotation", ta, [q(0.06, -0.14), q(0.07, -0.14), q(0.06, -0.14)]),
        (bn[4], "rotation", ta, [q(0.0, 0.14), q(0.0, 0.14), q(0.0, 0.14)]),
        (bn[6], "rotation", ta, [q(-1.05, 0.0, -0.35), q(-1.05, 0.0, -0.35), q(-1.05, 0.0, -0.35)]),
        (bn[7], "rotation", ta, [q(-0.52, -0.62, 0.0), q(-0.52, -0.62, 0.0), q(-0.52, -0.62, 0.0)]),
        (bn[10], "rotation", ta, [q(-1.12, 0.0, 0.08), q(-1.12, 0.0, 0.08), q(-1.12, 0.0, 0.08)]),
        (bn[11], "rotation", ta, [q(-0.45, 0.12, 0.0), q(-0.45, 0.12, 0.0), q(-0.45, 0.12, 0.0)]),
        (bn[12], "rotation", ta, [q(1.52, 0.0, 0.0), q(1.52, 0.0, 0.0), q(1.52, 0.0, 0.0)]),
        (bn[13], "rotation", ta, [q(-0.14), q(-0.14), q(-0.14)]),
        (bn[16], "rotation", ta, [q(0.14), q(0.14), q(0.14)]),
    ])

    # 4. fire (0.28s recoil impulse)
    tf = [0.0, 0.07, 0.28]
    b.add_animation("fire", [
        (bn[2], "rotation", tf, [q(0.06, -0.14), q(-0.10, -0.14), q(0.06, -0.14)]),
        (bn[10], "rotation", tf, [q(-1.12, 0.0, 0.08), q(-1.26, 0.0, 0.08), q(-1.12, 0.0, 0.08)]),
        (bn[12], "rotation", tf, [q(1.52, 0.0, 0.0), q(1.42, 0.0, 0.0), q(1.52, 0.0, 0.0)]),
    ])

    # 5. hit (0.32s stagger back)
    th = [0.0, 0.10, 0.32]
    b.add_animation("hit", [
        (bn[1], "rotation", th, [q(0.0), q(-0.32, 0.18), q(0.02)]),
        (bn[4], "rotation", th, [q(0.0), q(-0.28, -0.15), q(0.0)]),
        (bn[6], "rotation", th, [q(-0.55), q(-0.95, 0.0, -0.45), q(-0.55)]),
        (bn[10], "rotation", th, [q(-0.55), q(-0.85, 0.0, 0.45), q(-0.55)]),
    ])

    # 6. death (0.68s collapse backward onto ground)
    td = [0.0, 0.22, 0.48, 0.68]
    b.add_animation("death", [
        (bn[0], "translation", td, [[0, 0.94, 0], [0, 0.72, -0.12], [0, 0.24, -0.36], [0, 0.13, -0.48]]),
        (bn[0], "rotation", td, [q(0.0), q(-0.45, 0.08), q(-1.25, 0.12), q(-1.52, 0.14)]),
        (bn[1], "rotation", td, [q(0.0), q(-0.25), q(-0.10), q(0.05)]),
        (bn[6], "rotation", td, [q(-0.5), q(-1.2, 0.0, -0.5), q(-0.3, 0.0, -0.8), q(-0.1, 0.0, -0.9)]),
        (bn[10], "rotation", td, [q(-0.5), q(-1.1, 0.0, 0.5), q(-0.2, 0.0, 0.8), q(-0.1, 0.0, 0.9)]),
        (bn[13], "rotation", td, [q(0.0), q(0.28), q(0.15), q(0.08)]),
        (bn[14], "rotation", td, [q(0.0), q(0.45), q(0.22), q(0.10)]),
        (bn[16], "rotation", td, [q(0.0), q(0.18), q(0.12), q(0.05)]),
    ])

    # 7. capture (0.55s brief freeze/pull-in for photo capture)
    tc = [0.0, 0.25, 0.55]
    b.add_animation("capture", [
        (bn[1], "rotation", tc, [q(0.0), q(-0.15, 0.10), q(-0.22, 0.14)]),
        (bn[4], "rotation", tc, [q(0.0), q(-0.12, -0.10), q(-0.15, -0.12)]),
    ])

    fname = "officer.glb" if is_officer else "soldier.glb"
    return b.save(os.path.join(OUT, "characters", fname))


def main():
    print("Building P0 items & rigged characters...")
    meta = {
        "smg": build_smg(),
        "folding-camera": build_folding_camera(),
        "player-hands": build_player_hands(),
        "soldier": build_character(is_officer=False),
        "officer": build_character(is_officer=True),
    }
    with open(os.path.join(BASE, "art-source", "items_chars_meta.json"), "w") as f:
        json.dump(meta, f, indent=2)
    print("Done items & characters.")


if __name__ == "__main__":
    main()
