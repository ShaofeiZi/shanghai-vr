#!/usr/bin/env python3
"""
Generate P0 & P1 environment and prop GLB models for Shanghai 1937 VR,
and emit a complete, accurate assets/manifest.json.
"""
import json
import math
import os
from gltf_builder import GLBBuilder, MeshData

BASE = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TEX = os.path.join(BASE, "assets", "textures")
OUT = os.path.join(BASE, "assets", "models")


def pbr_paths(sub, name):
    return (
        os.path.join(TEX, sub, f"{name}_basecolor.png"),
        os.path.join(TEX, sub, f"{name}_normal.png"),
        os.path.join(TEX, sub, f"{name}_orm.png"),
    )


def build_wood_crate():
    """Player cover crate: exact 2.10 x 1.14 x 0.66 m bounding box, origin at bottom center.
    Detailed on all 6 faces including top surface and back face."""
    b = GLBBuilder()
    m_wood = b.add_pbr_material("CrateWood", *pbr_paths("props", "crate-wood"))
    m_iron = b.add_pbr_material("CrateIron", *pbr_paths("props", "cast-iron"))

    W, H, D = 2.10, 1.14, 0.66
    wood = MeshData()
    iron = MeshData()

    # Recessed core plank box
    wood.add_box(0, H * 0.5, 0, W - 0.08, H - 0.08, D - 0.08, uv_scale=1.1)
    # Thick outer perimeter timber rails on front & back
    rail = 0.085
    for sz in (-D * 0.5 + 0.025, D * 0.5 - 0.025):
        wood.add_box(0, rail * 0.5, sz, W, rail, 0.05, uv_scale=1.2)
        wood.add_box(0, H - rail * 0.5, sz, W, rail, 0.05, uv_scale=1.2)
        for sx in (-W * 0.5 + rail * 0.5, 0.0, W * 0.5 - rail * 0.5):
            wood.add_box(sx, H * 0.5, sz, rail, H - rail * 2, 0.05, uv_scale=1.2)
        # Diagonal cross-braces on left & right bays
        for sx, ang in [(-W * 0.25, 0.68), (W * 0.25, -0.68)]:
            wood.add_box(sx, H * 0.5, sz, 0.075, 1.24, 0.042, rz=ang, uv_scale=1.2)
    # Left & right end frames
    for sx in (-W * 0.5 + 0.025, W * 0.5 - 0.025):
        wood.add_box(sx, rail * 0.5, 0, 0.05, rail, D - 0.08, uv_scale=1.2)
        wood.add_box(sx, H - rail * 0.5, 0, 0.05, rail, D - 0.08, uv_scale=1.2)
        wood.add_box(sx, H * 0.5, 0, 0.042, 0.98, 0.075, rx=0.52, uv_scale=1.2)
    # Top lid planks with visible bevel gaps (player looks directly down at top surface!)
    num_top = 5
    pw = (D - 0.10) / num_top
    for i in range(num_top):
        pz = -D * 0.5 + 0.05 + (i + 0.5) * pw
        wood.add_box(0, H - 0.02, pz, W - 0.02, 0.04, pw - 0.012, uv_scale=1.1)
    # Top cross battens
    for sx in (-W * 0.44, 0.0, W * 0.44):
        wood.add_box(sx, H - 0.006, 0, 0.08, 0.014, D - 0.02, uv_scale=1.2)

    # Forged iron corner brackets & rivets on all 8 corners
    for sx in (-1, 1):
        for sy in (0.04, H - 0.04):
            for sz in (-1, 1):
                iron.add_box(sx * (W * 0.5 - 0.045), sy, sz * (D * 0.5 - 0.008), 0.11, 0.09, 0.018)
                iron.add_box(sx * (W * 0.5 - 0.008), sy, sz * (D * 0.5 - 0.045), 0.018, 0.09, 0.11)
                iron.add_sphere(sx * (W * 0.5 - 0.07), sy, sz * (D * 0.5 + 0.004), 0.010, 0.010, 0.008, segs=8, rings=6)

    m = b.add_mesh("WoodCrate", [(wood, m_wood), (iron, m_iron)])
    b.add_node("WoodCrate_Root", mesh=m, is_root=True)
    return b.save(os.path.join(OUT, "props", "wood-crate.glb"))


def build_car_1930():
    """1930s Shanghai vintage sedan (1934 Ford / Buick Sedan silhouette).
    ~1.72m wide, 1.58m tall, 4.10m long, origin at bottom center, facing +Z."""
    b = GLBBuilder()
    m_paint = b.add_pbr_material("CarPaint", *pbr_paths("props", "car-paint"))
    m_chrome = b.add_pbr_material("CarChrome", base_factor=(0.86, 0.87, 0.88, 1.0), metallic=0.94, roughness=0.18)
    m_rubber = b.add_pbr_material("TireRubber", base_factor=(0.09, 0.095, 0.10, 1.0), metallic=0.0, roughness=0.86)
    m_glass = b.add_pbr_material("CarGlass", base_factor=(0.14, 0.20, 0.22, 0.90), metallic=0.15, roughness=0.07)
    m_lamp = b.add_pbr_material("HeadlampGlass", base_factor=(0.95, 0.86, 0.65, 1.0), metallic=0.1, roughness=0.12, emissive=(0.45, 0.36, 0.18))
    m_dark = b.add_pbr_material("CarUnderbody", base_factor=(0.08, 0.08, 0.085, 1.0), metallic=0.4, roughness=0.72)

    paint = MeshData()
    chrome = MeshData()
    rubber = MeshData()
    glass = MeshData()
    lamp = MeshData()
    dark = MeshData()

    # Lower chassis & floorpan
    dark.add_box(0, 0.38, 0.0, 1.42, 0.14, 3.65)

    # Sculpted curved lower body + tapered engine hood (lofted front-to-back along Z)
    # Profile slices: (z, y_bot, y_top, half_w_bot, half_w_top)
    body_slices = [
        (1.88, 0.44, 0.92, 0.36, 0.28),   # radiator nose
        (1.65, 0.42, 1.00, 0.44, 0.36),   # front hood
        (0.95, 0.40, 1.06, 0.56, 0.50),   # cowl
        (0.55, 0.38, 1.08, 0.72, 0.68),   # front doors
        (-0.85, 0.38, 1.08, 0.74, 0.70),  # rear doors
        (-1.45, 0.40, 1.02, 0.70, 0.62),  # trunk slope
        (-1.90, 0.46, 0.74, 0.62, 0.54),  # rear tail
    ]
    rings = []
    for z, yb, yt, wb, wt in body_slices:
        ym = (yb + yt) * 0.52
        wm = max(wb, wt) * 1.04
        rings.append([
            (-wb, yb, z), (wb, yb, z), (wm, ym, z), (wt, yt - 0.06, z),
            (wt * 0.65, yt, z), (-wt * 0.65, yt, z), (-wt, yt - 0.06, z), (-wm, ym, z),
        ])
    paint.add_loft(rings, uv_scale=0.6)

    # Curved cabin greenhouse roof (lofted from windshield to rear window)
    cabin_slices = [
        (0.68, 1.04, 1.48, 0.64, 0.54),   # A-pillar / windshield
        (0.45, 1.06, 1.56, 0.66, 0.58),   # front roof crown
        (-0.35, 1.06, 1.58, 0.67, 0.59),  # mid roof
        (-0.98, 1.05, 1.54, 0.65, 0.56),  # C-pillar
        (-1.32, 1.00, 1.24, 0.60, 0.52),  # rear deck transition
    ]
    c_rings = []
    for z, yb, yt, wb, wt in cabin_slices:
        c_rings.append([
            (-wb, yb, z), (wb, yb, z), (wt, yt - 0.05, z),
            (wt * 0.55, yt, z), (-wt * 0.55, yt, z), (-wt, yt - 0.05, z),
        ])
    paint.add_loft(c_rings, uv_scale=0.6)

    # Recessed dark reflective windows (front windshield, rear glass, side windows)
    glass.add_box(0, 1.27, 0.61, 1.12, 0.38, 0.04, rx=-0.38)
    glass.add_box(0, 1.28, -1.16, 1.06, 0.34, 0.04, rx=0.45)
    for sx in (-1, 1):
        glass.add_box(sx * 0.625, 1.29, 0.14, 0.04, 0.34, 0.56)
        glass.add_box(sx * 0.635, 1.29, -0.54, 0.04, 0.34, 0.56)
        # Chrome window belt molding & door handles
        chrome.add_box(sx * 0.72, 1.06, -0.15, 0.025, 0.024, 1.45)
        chrome.add_box(sx * 0.75, 0.96, 0.02, 0.03, 0.022, 0.10)
        chrome.add_box(sx * 0.75, 0.96, -0.62, 0.03, 0.022, 0.10)

    # Iconic 1930s sweeping curved fenders (wheel arches) + running boards
    for sx in (-1, 1):
        # Running board between front and rear fenders
        dark.add_box(sx * 0.76, 0.34, 0.02, 0.28, 0.05, 1.38)
        chrome.add_box(sx * 0.90, 0.34, 0.02, 0.02, 0.04, 1.38)
        # Arched wheel fenders (front z=1.24, rear z=-1.18)
        for wz in (1.24, -1.18):
            seg = 12
            f_rings = []
            for k in range(seg + 1):
                ang = math.pi * k / seg  # 0 (front) to pi (back)
                r_arc = 0.45
                fz = wz + math.cos(ang) * r_arc
                fy = 0.38 + math.sin(ang) * r_arc
                w_in = 0.54
                w_out = 0.87
                t = 0.055
                f_rings.append([
                    (sx * w_in, fy - t, fz), (sx * w_out, fy - t, fz),
                    (sx * w_out, fy + t * 0.4, fz), (sx * (w_out - 0.04), fy + t, fz),
                    (sx * w_in, fy + t, fz),
                ])
            paint.add_loft(f_rings, uv_scale=0.8)

    # 4 Wheels (tires resting strictly at y = 0.0 + hubcaps & spokes)
    for sx in (-1, 1):
        for wz in (1.24, -1.18):
            wy = 0.37
            rubber.add_cylinder(sx * 0.76, wy, wz, 0.37, 0.37, 0.19, segs=24, rz=math.pi / 2)
            chrome.add_cylinder(sx * 0.79, wy, wz, 0.21, 0.21, 0.17, segs=20, rz=math.pi / 2)
            chrome.add_sphere(sx * 0.87, wy, wz, 0.045, 0.10, 0.10, segs=14, rings=8)

    # Vertical chrome radiator grille + hood ornament
    chrome.add_box(0, 0.69, 1.91, 0.58, 0.48, 0.06)
    for gx in range(-5, 6):
        dark.add_box(gx * 0.046, 0.69, 1.935, 0.014, 0.42, 0.025)
    chrome.add_sphere(0, 0.96, 1.86, 0.025, 0.035, 0.06, segs=10, rings=8)

    # Bullet headlamps mounted on fender stalks
    for sx in (-0.60, 0.60):
        chrome.add_cylinder(sx, 0.88, 1.66, 0.105, 0.085, 0.20, segs=18, rx=math.pi / 2)
        lamp.add_sphere(sx, 0.88, 1.76, 0.095, 0.095, 0.035, segs=16, rings=8)
        dark.add_cylinder(sx, 0.78, 1.64, 0.018, 0.018, 0.12, segs=8)

    # Front & rear chrome bumpers + spare wheel on trunk
    for bz in (2.02, -2.02):
        chrome.add_box(0, 0.36, bz, 1.66, 0.09, 0.07)
        for sx in (-0.42, 0.42):
            chrome.add_box(sx, 0.39, bz + (0.04 if bz > 0 else -0.04), 0.06, 0.18, 0.04)
    # Spare tire mounted on back
    rubber.add_cylinder(0, 0.76, -1.96, 0.34, 0.34, 0.14, segs=22, rx=math.pi / 2)
    paint.add_cylinder(0, 0.76, -1.98, 0.24, 0.24, 0.12, segs=18, rx=math.pi / 2)

    m = b.add_mesh(
        "Car1930",
        [(paint, m_paint), (chrome, m_chrome), (rubber, m_rubber), (glass, m_glass), (lamp, m_lamp), (dark, m_dark)],
    )
    b.add_node("Car1930_Root", mesh=m, is_root=True)
    return b.save(os.path.join(OUT, "props", "car-1930.glb"))


def build_shop_signs():
    """8 framed 3D vintage Shanghai shop signs with iron brackets, mapped to the 2048x1024 atlas."""
    b = GLBBuilder()
    m_atlas = b.add_pbr_material("ShopSignAtlas", *pbr_paths("props", "shop-signs"))
    m_wood = b.add_pbr_material("SignFrameWood", *pbr_paths("environment", "wood-shutter"))
    m_iron = b.add_pbr_material("SignBracketIron", *pbr_paths("props", "cast-iron"))

    children = []
    for idx in range(8):
        col = idx % 2
        row = idx // 2
        u0, u1 = col * 0.5 + 0.004, (col + 1) * 0.5 - 0.004
        v0, v1 = row * 0.25 + 0.004, (row + 1) * 0.25 - 0.004
        W, H, T = 3.10, 0.72, 0.09
        board = MeshData()
        frame = MeshData()
        iron = MeshData()
        board.add_uv_box(0, 0, 0, W - 0.10, H - 0.10, T * 0.7, u0, v0, u1, v1)
        # Carved wooden outer frame
        frame.add_box(0, H * 0.5 - 0.03, 0, W, 0.06, T)
        frame.add_box(0, -H * 0.5 + 0.03, 0, W, 0.06, T)
        frame.add_box(-W * 0.5 + 0.03, 0, 0, 0.06, H, T)
        frame.add_box(W * 0.5 - 0.03, 0, 0, 0.06, H, T)
        # Forged iron suspension brackets at top
        for sx in (-W * 0.36, W * 0.36):
            iron.add_box(sx, H * 0.5 + 0.14, -0.02, 0.04, 0.28, 0.04)
            iron.add_box(sx, H * 0.5 + 0.26, -0.18, 0.04, 0.04, 0.34)
        mesh_i = b.add_mesh(f"SignMesh_{idx}", [(board, m_atlas), (frame, m_wood), (iron, m_iron)])
        children.append(b.add_node(f"Sign_{idx}", mesh=mesh_i, is_root=False))

    b.add_node("ShopSigns_Root", children=children, is_root=True)
    return b.save(os.path.join(OUT, "props", "shop-signs.glb"))


def build_street_kit():
    """Modular 360-degree 1930s Shanghai Shikumen & commercial shophouse kit.
    Each module has real recessed openings, stone lintels, tiled sloped roofs, and full 4-sided volume."""
    b = GLBBuilder()
    m_gbrick = b.add_pbr_material("GreyBrick", *pbr_paths("environment", "shanghai-grey-brick"))
    m_rbrick = b.add_pbr_material("RedBrick", *pbr_paths("environment", "shanghai-red-brick"))
    m_plaster = b.add_pbr_material("AgedPlaster", *pbr_paths("environment", "aged-plaster"))
    m_stone = b.add_pbr_material("StoneTrim", *pbr_paths("environment", "stone-trim"))
    m_roof = b.add_pbr_material("RoofTile", *pbr_paths("environment", "roof-tile"))
    m_wood = b.add_pbr_material("WoodShutter", *pbr_paths("environment", "wood-shutter"))
    m_iron = b.add_pbr_material("WroughtIron", *pbr_paths("props", "cast-iron"))
    m_glass = b.add_pbr_material("WindowGlass", base_factor=(0.15, 0.21, 0.23, 1.0), metallic=0.15, roughness=0.09)
    m_warm_win = b.add_pbr_material(
        "WarmWindowGlass",
        base_factor=(0.82, 0.62, 0.34, 1.0),
        metallic=0.05,
        roughness=0.22,
        emissive=(0.48, 0.32, 0.12),
    )

    def add_window(wall_z_front, x, y, w, h, stone_md, wood_md, glass_md, warm_md, is_warm=False):
        """Recessed window opening with stone sill, lintel, wooden mullions, and glass."""
        # Recessed dark frame + glass
        (warm_md if is_warm else glass_md).add_box(x, y, wall_z_front - 0.14, w - 0.14, h - 0.14, 0.04)
        # Wood outer casing & mullions
        wood_md.add_box(x - w * 0.5 + 0.05, y, wall_z_front - 0.07, 0.10, h, 0.16)
        wood_md.add_box(x + w * 0.5 - 0.05, y, wall_z_front - 0.07, 0.10, h, 0.16)
        wood_md.add_box(x, y + h * 0.5 - 0.05, wall_z_front - 0.07, w, 0.10, 0.16)
        wood_md.add_box(x, y - h * 0.5 + 0.05, wall_z_front - 0.07, w, 0.10, 0.16)
        wood_md.add_box(x, y, wall_z_front - 0.09, 0.05, h - 0.14, 0.06)
        wood_md.add_box(x, y + 0.14, wall_z_front - 0.09, w - 0.14, 0.05, 0.06)
        # Side wooden shutters (partially open)
        for sx in (-1, 1):
            wood_md.add_box(x + sx * (w * 0.5 + 0.16), y, wall_z_front + 0.03, 0.28, h - 0.08, 0.04, uv_scale=1.2)
        # Projecting granite sill & carved lintel
        stone_md.add_box(x, y - h * 0.5 - 0.07, wall_z_front + 0.10, w + 0.28, 0.14, 0.34, uv_scale=0.6)
        stone_md.add_box(x, y + h * 0.5 + 0.10, wall_z_front + 0.06, w + 0.26, 0.20, 0.24, uv_scale=0.6)

    def make_building_bay(name, wall_mat, height=9.4, width=12.4, depth=6.2, has_shikumen=True, warm_slots=(1,)):
        """Build a 3D shophouse/Shikumen bay with front facing +Z (front facade at z = +depth/2)."""
        wall = MeshData()
        stone = MeshData()
        roof = MeshData()
        wood = MeshData()
        iron = MeshData()
        glass = MeshData()
        warm = MeshData()

        zf = depth * 0.5
        # Main masonry body (set slightly back from facade piers for depth)
        wall.add_box(0, height * 0.5, -0.15, width, height, depth - 0.30, uv_scale=0.38)
        # Granite plinth base on all 4 sides
        stone.add_box(0, 0.55, 0, width + 0.08, 1.10, depth + 0.08, uv_scale=0.4)
        # Stringcourse stone belts between floors
        for fy in [3.45, 6.45, height - 0.18]:
            if fy < height:
                stone.add_box(0, fy, 0.04, width + 0.18, 0.22, depth + 0.22, uv_scale=0.45)

        # Ground floor: 3 bays (center Shikumen stone gate or shopfront, flanking shopfronts)
        for idx, bx in enumerate([-4.1, 0.0, 4.1]):
            # Vertical masonry pilasters separating bays
            wall.add_box(bx - 2.02, 1.72, zf - 0.04, 0.46, 3.45, 0.36, uv_scale=0.4)
            if idx == 2:
                wall.add_box(bx + 2.02, 1.72, zf - 0.04, 0.46, 3.45, 0.36, uv_scale=0.4)
            if has_shikumen and idx == 1:
                # Classic Shanghai Shikumen carved granite gatehouse!
                stone.add_box(bx - 1.18, 1.48, zf + 0.04, 0.34, 2.96, 0.42, uv_scale=0.5)
                stone.add_box(bx + 1.18, 1.48, zf + 0.04, 0.34, 2.96, 0.42, uv_scale=0.5)
                stone.add_box(bx, 3.04, zf + 0.08, 2.86, 0.34, 0.48, uv_scale=0.5)
                # Baroque-Chinese curved pediment crown
                ped = [(-1.28, 0.0), (1.28, 0.0), (1.05, 0.32), (0.48, 0.56), (0.0, 0.64), (-0.48, 0.56), (-1.05, 0.32)]
                stone.add_extruded_poly(ped, -0.18, 0.22, cx=bx, cy=3.20, cz=zf + 0.08, uv_scale=0.5)
                # Recessed heavy black-lacquered double doors + brass knockers
                wood.add_box(bx - 0.50, 1.38, zf - 0.22, 0.96, 2.74, 0.12, uv_scale=0.8)
                wood.add_box(bx + 0.50, 1.38, zf - 0.22, 0.96, 2.74, 0.12, uv_scale=0.8)
                iron.add_cylinder(bx - 0.14, 1.36, zf - 0.14, 0.075, 0.075, 0.03, segs=14, rx=math.pi / 2)
                iron.add_cylinder(bx + 0.14, 1.36, zf - 0.14, 0.075, 0.075, 0.03, segs=14, rx=math.pi / 2)
                # Stone threshold step
                stone.add_box(bx, 0.10, zf + 0.12, 2.55, 0.20, 0.56, uv_scale=0.5)
            else:
                # Recessed 1930s Shanghai shopfront with wooden folding shutter boards
                wood.add_box(bx, 1.42, zf - 0.20, 2.65, 2.65, 0.10, uv_scale=0.7)
                # Upper transom glass
                (warm if (idx == 0 and 0 in warm_slots) else glass).add_box(bx, 2.82, zf - 0.16, 2.60, 0.42, 0.06)
                wood.add_box(bx, 2.60, zf - 0.08, 2.75, 0.12, 0.22)
                for sx in (-1.34, 1.34):
                    stone.add_box(bx + sx, 1.48, zf - 0.02, 0.22, 2.96, 0.30, uv_scale=0.5)

        # Upper floors recessed windows (front + side gables for 360-degree view!)
        floors = [4.90] + ([7.85] if height >= 9.0 else [])
        for fi, fy in enumerate(floors):
            for wi, wx in enumerate([-4.1, -1.35, 1.35, 4.1]):
                add_window(zf, wx, fy, 1.32, 1.82, stone, wood, glass, warm, is_warm=((fi * 4 + wi) in warm_slots))
            # Side-wall windows (so looking down side alleys shows real architecture)
            for side in (-1, 1):
                sw_x = side * (width * 0.5)
                glass.add_box(sw_x + side * 0.02, fy, 0.0, 0.05, 1.65, 1.25)
                stone.add_box(sw_x + side * 0.06, fy - 0.90, 0.0, 0.18, 0.14, 1.50, uv_scale=0.5)
                stone.add_box(sw_x + side * 0.06, fy + 0.90, 0.0, 0.18, 0.18, 1.48, uv_scale=0.5)

        # Pitched Chinese grey-tile roof + stepped gable parapet walls
        roof_h = 1.85
        roof.add_box(0, height + roof_h * 0.46, zf * 0.5 + 0.06, width + 0.36, 0.18, depth * 0.58, rx=0.46, uv_scale=0.55)
        roof.add_box(0, height + roof_h * 0.46, -zf * 0.5 - 0.06, width + 0.36, 0.18, depth * 0.58, rx=-0.46, uv_scale=0.55)
        stone.add_box(0, height + roof_h - 0.02, 0, width + 0.40, 0.26, 0.32, uv_scale=0.5)  # ridge cap
        # Left & right gable end triangles
        gable = [(-depth * 0.5, 0.0), (depth * 0.5, 0.0), (0.0, roof_h)]
        for side in (-1, 1):
            wall.add_extruded_poly(gable, -0.18, 0.18, cx=side * (width * 0.5 - 0.04), cy=height, cz=0.0, ry=math.pi * 0.5, uv_scale=0.38)

        m_idx = b.add_mesh(
            name,
            [
                (wall, wall_mat), (stone, m_stone), (roof, m_roof),
                (wood, m_wood), (iron, m_iron), (glass, m_glass), (warm, m_warm_win),
            ],
        )
        return b.add_node(name, mesh=m_idx, is_root=False)

    n_grey = make_building_bay("ShikumenBay_Grey", m_gbrick, height=9.4, width=12.4, depth=6.2, has_shikumen=True, warm_slots=(1, 5))
    n_red = make_building_bay("ShikumenBay_Red", m_rbrick, height=10.2, width=12.4, depth=6.2, has_shikumen=False, warm_slots=(0, 3))
    n_plaster = make_building_bay("ShikumenBay_Plaster", m_plaster, height=8.2, width=12.4, depth=6.2, has_shikumen=True, warm_slots=(2,))

    # 90-degree Corner Building (detailed on BOTH +Z and +X facades)
    c_wall, c_stone, c_roof, c_wood, c_glass, c_warm = MeshData(), MeshData(), MeshData(), MeshData(), MeshData(), MeshData()
    CH, CW = 10.6, 7.6
    c_wall.add_box(0, CH * 0.5, 0, CW, CH, CW, uv_scale=0.38)
    c_stone.add_box(0, 0.6, 0, CW + 0.14, 1.2, CW + 0.14, uv_scale=0.4)
    for fy in [3.6, 6.8, CH - 0.2]:
        c_stone.add_box(0, fy, 0, CW + 0.24, 0.24, CW + 0.24, uv_scale=0.45)
    # Chamfered corner entrance column
    c_stone.add_cylinder(CW * 0.48, CH * 0.5, CW * 0.48, 0.42, 0.42, CH, segs=12, uv_scale=0.5)
    for fy in [5.1, 8.3]:
        for offset in [-1.8, 1.6]:
            add_window(CW * 0.5, offset, fy, 1.35, 1.85, c_stone, c_wood, c_glass, c_warm, is_warm=(fy < 6 and offset > 0))
            # +X face windows
            c_glass.add_box(CW * 0.5 + 0.02, fy, offset, 0.05, 1.75, 1.25)
            c_stone.add_box(CW * 0.5 + 0.07, fy - 0.92, offset, 0.20, 0.14, 1.50, uv_scale=0.5)
            c_stone.add_box(CW * 0.5 + 0.07, fy + 0.92, offset, 0.20, 0.18, 1.48, uv_scale=0.5)
    c_roof.add_cylinder(0, CH + 1.15, 0, CW * 0.72, 0.4, 2.2, segs=4, ry=math.pi / 4, uv_scale=0.5)
    m_corner = b.add_mesh("CornerBuilding", [(c_wall, m_rbrick), (c_stone, m_stone), (c_roof, m_roof), (c_wood, m_wood), (c_glass, m_glass), (c_warm, m_warm_win)])
    n_corner = b.add_node("CornerBuilding", mesh=m_corner, is_root=False)

    # Alley Archway Gate ("永安里" / rear entrance landmark)
    a_stone, a_roof, a_brick = MeshData(), MeshData(), MeshData()
    for sx in (-5.25, 5.25):
        a_stone.add_box(sx, 0.45, 0, 0.88, 0.90, 0.92, uv_scale=0.5)
        a_brick.add_box(sx, 2.85, 0, 0.68, 4.10, 0.72, uv_scale=0.45)
        a_stone.add_box(sx, 5.05, 0, 0.86, 0.34, 0.88, uv_scale=0.5)
    a_stone.add_box(0, 5.38, 0, 11.4, 0.68, 0.82, uv_scale=0.45)
    a_brick.add_box(0, 6.02, 0, 4.6, 0.78, 0.68, uv_scale=0.45)
    a_roof.add_box(0, 6.52, 0.22, 5.1, 0.16, 0.68, rx=0.42, uv_scale=0.6)
    a_roof.add_box(0, 6.52, -0.22, 5.1, 0.16, 0.68, rx=-0.42, uv_scale=0.6)
    m_arch = b.add_mesh("Archway_Gate", [(a_stone, m_stone), (a_roof, m_roof), (a_brick, m_gbrick)])
    n_arch = b.add_node("Archway_Gate", mesh=m_arch, is_root=False)

    # Distant Bund/Nanjing-Road style Clock Tower Landmark (skyline silhouette depth)
    t_stone, t_brick, t_roof, t_warm = MeshData(), MeshData(), MeshData(), MeshData()
    t_stone.add_box(0, 7.5, 0, 11.0, 15.0, 8.0, uv_scale=0.3)
    t_brick.add_box(0, 17.5, 0, 6.2, 6.5, 6.2, uv_scale=0.35)
    t_stone.add_box(0, 21.0, 0, 6.7, 0.6, 6.7, uv_scale=0.4)
    t_roof.add_cylinder(0, 23.6, 0, 3.1, 0.15, 4.8, segs=8, uv_scale=0.4)
    # Illuminated clock face
    t_warm.add_cylinder(0, 18.2, 3.16, 1.35, 1.35, 0.12, segs=24, rx=math.pi / 2)
    m_tower = b.add_mesh("Landmark_ClockTower", [(t_stone, m_stone), (t_brick, m_gbrick), (t_roof, m_roof), (t_warm, m_warm_win)])
    n_tower = b.add_node("Landmark_ClockTower", mesh=m_tower, is_root=False)

    b.add_node("StreetKit_Root", children=[n_grey, n_red, n_plaster, n_corner, n_arch, n_tower], is_root=True)
    return b.save(os.path.join(OUT, "environment", "street-kit.glb"))


def build_street_surface():
    """16m modular rain-slicked granite cobble street with recessed steel tram rails,
    drain grates, granite curbs, and slab sidewalks."""
    b = GLBBuilder()
    m_road = b.add_pbr_material("WetCobbleRoad", *pbr_paths("environment", "wet-cobble"))
    m_side = b.add_pbr_material("SidewalkSlab", *pbr_paths("environment", "sidewalk-slab"))
    m_curb = b.add_pbr_material("GraniteCurb", *pbr_paths("environment", "stone-trim"))
    m_rail = b.add_pbr_material("TramSteelRail", *pbr_paths("items", "gun-steel"))

    L = 16.0
    road = MeshData()
    side = MeshData()
    curb = MeshData()
    rail = MeshData()

    # Slightly cambered road surface (y=0 at center, sloping gently to gutters at x=±5.4)
    road.add_box(0, -0.06, 0, 11.0, 0.12, L, uv_scale=0.28)
    # Embedded steel tram rails with channel grooves (sitting flush at y=0.008)
    for rx in (-0.76, 0.76):
        rail.add_box(rx, 0.006, 0, 0.068, 0.018, L, uv_scale=0.5)
        curb.add_box(rx - 0.07, 0.001, 0, 0.07, 0.012, L, uv_scale=0.4)
        curb.add_box(rx + 0.07, 0.001, 0, 0.07, 0.012, L, uv_scale=0.4)
    # Granite curbs, gutters, drain grates, and raised sidewalks on both sides
    for s in (-1, 1):
        curb.add_box(s * 5.52, 0.08, 0, 0.24, 0.18, L, uv_scale=0.4)
        side.add_box(s * 6.85, 0.075, 0, 2.45, 0.17, L, uv_scale=0.35)
        # Storm drain grates along curb
        for gz in (-4.0, 4.0):
            rail.add_box(s * 5.22, 0.004, gz, 0.34, 0.015, 0.58)

    m = b.add_mesh("StreetSurfaceSegment", [(road, m_road), (side, m_side), (curb, m_curb), (rail, m_rail)])
    b.add_node("StreetSurface_Root", mesh=m, is_root=True)
    return b.save(os.path.join(OUT, "environment", "street-surface.glb"))


def build_p1_props():
    """Generate all P1 prop GLBs: street-lamp, awning, lantern, street-clutter, utility-kit."""
    results = {}

    # 1. street-lamp.glb
    b = GLBBuilder()
    m_iron = b.add_pbr_material("LampCastIron", *pbr_paths("props", "cast-iron"))
    m_glow = b.add_pbr_material("LampWarmGlass", base_factor=(1.0, 0.85, 0.56, 0.92), metallic=0.0, roughness=0.2, emissive=(0.95, 0.68, 0.28))
    iron = MeshData()
    glow = MeshData()
    # Octagonal cast-iron base + tapered fluted pole + curved scroll arm + hexagonal lantern housing
    iron.add_cylinder(0, 0.26, 0, 0.21, 0.16, 0.52, segs=8)
    iron.add_cylinder(0, 0.64, 0, 0.15, 0.095, 0.26, segs=12)
    iron.add_cylinder(0, 2.65, 0, 0.075, 0.045, 3.85, segs=14)
    iron.add_cylinder(0, 4.62, 0, 0.08, 0.04, 0.18, segs=12)
    iron.add_box(0.34, 4.54, 0, 0.72, 0.06, 0.06)
    iron.add_box(0.24, 4.30, 0, 0.42, 0.035, 0.035, rz=0.78)  # scroll brace
    # Hexagonal lantern head
    iron.add_cylinder(0.68, 4.50, 0, 0.22, 0.04, 0.18, segs=6)
    glow.add_cylinder(0.68, 4.26, 0, 0.13, 0.17, 0.30, segs=6)
    iron.add_cylinder(0.68, 4.09, 0, 0.06, 0.13, 0.06, segs=6)
    m_lamp = b.add_mesh("StreetLamp", [(iron, m_iron), (glow, m_glow)])
    n_lp = b.add_node("LampLightPoint", translation=[0.68, 4.24, 0.0], is_root=False)
    n_body = b.add_node("StreetLampMesh", mesh=m_lamp, is_root=False)
    b.add_node("StreetLamp_Root", children=[n_body, n_lp], is_root=True)
    results["street-lamp"] = b.save(os.path.join(OUT, "props", "street-lamp.glb"))

    # 2. awning.glb
    b = GLBBuilder()
    m_canvas = b.add_pbr_material("AwningCanvas", base_factor=(0.42, 0.18, 0.14, 1.0), metallic=0.0, roughness=0.88, double_sided=True)
    m_trim = b.add_pbr_material("AwningTrim", base_factor=(0.76, 0.69, 0.56, 1.0), metallic=0.0, roughness=0.86)
    m_iron = b.add_pbr_material("AwningIron", *pbr_paths("props", "cast-iron"))
    canv, trim, iron = MeshData(), MeshData(), MeshData()
    W = 2.85
    canv.add_box(0, 0.18, 0.56, W, 0.05, 1.24, rx=0.30)
    trim.add_box(0, -0.06, 1.15, W, 0.22, 0.03)
    for sx in (-W * 0.46, W * 0.46):
        iron.add_cylinder(sx, -0.18, 0.54, 0.016, 0.016, 1.18, segs=8, rx=1.18)
    m_aw = b.add_mesh("ShopAwning", [(canv, m_canvas), (trim, m_trim), (iron, m_iron)])
    b.add_node("Awning_Root", mesh=m_aw, is_root=True)
    results["awning"] = b.save(os.path.join(OUT, "props", "awning.glb"))

    # 3. lantern.glb
    b = GLBBuilder()
    m_paper = b.add_pbr_material("LanternPaper", base_factor=(0.76, 0.20, 0.14, 1.0), metallic=0.0, roughness=0.72, emissive=(0.55, 0.16, 0.06))
    m_wood = b.add_pbr_material("LanternWood", *pbr_paths("environment", "wood-shutter"))
    m_gold = b.add_pbr_material("LanternGold", *pbr_paths("items", "aged-brass"))
    paper, wood, gold = MeshData(), MeshData(), MeshData()
    # Wall timber arm + cord + sculpted ribbed lantern globe + tassel
    wood.add_box(0, 0.58, 0.45, 0.065, 0.065, 0.95)
    wood.add_box(0, 0.36, 0.25, 0.05, 0.05, 0.58, rx=-0.75)
    gold.add_cylinder(0, 0.36, 0.85, 0.01, 0.01, 0.38, segs=8)
    prof = [(0.08, -0.22), (0.17, -0.15), (0.22, 0.0), (0.17, 0.15), (0.08, 0.22)]
    paper.add_lathe(prof, 0, 0.0, 0.85, segs=16)
    wood.add_cylinder(0, 0.22, 0.85, 0.09, 0.09, 0.04, segs=14)
    wood.add_cylinder(0, -0.22, 0.85, 0.09, 0.09, 0.04, segs=14)
    gold.add_cylinder(0, -0.34, 0.85, 0.025, 0.012, 0.22, segs=10)
    m_lan = b.add_mesh("RedLantern", [(paper, m_paper), (wood, m_wood), (gold, m_gold)])
    b.add_node("Lantern_Root", mesh=m_lan, is_root=True)
    results["lantern"] = b.save(os.path.join(OUT, "props", "lantern.glb"))

    # 4. street-clutter.glb (WoodBarrel, WoodBench, SackPile, SmallCrate)
    b = GLBBuilder()
    m_wood = b.add_pbr_material("ClutterWood", *pbr_paths("props", "crate-wood"))
    m_iron = b.add_pbr_material("ClutterIron", *pbr_paths("props", "cast-iron"))
    m_sack = b.add_pbr_material("BurlapSack", *pbr_paths("characters", "soldier-uniform"))
    # Barrel
    bw, bi = MeshData(), MeshData()
    bw.add_lathe([(0.24, 0.0), (0.29, 0.22), (0.31, 0.45), (0.29, 0.68), (0.24, 0.90)], 0, 0, 0, segs=18)
    for hy, hr in [(0.16, 0.285), (0.45, 0.315), (0.74, 0.285)]:
        bi.add_cylinder(0, hy, 0, hr, hr, 0.04, segs=18, caps=False)
    n_bar = b.add_node("WoodBarrel", mesh=b.add_mesh("WoodBarrel", [(bw, m_wood), (bi, m_iron)]), is_root=False)
    # Bench
    bn = MeshData()
    bn.add_box(0, 0.44, 0, 1.45, 0.06, 0.34)
    for sx in (-0.54, 0.54):
        bn.add_box(sx, 0.22, 0, 0.08, 0.44, 0.28)
    bn.add_box(0, 0.18, 0, 1.10, 0.06, 0.06)
    n_ben = b.add_node("WoodBench", mesh=b.add_mesh("WoodBench", [(bn, m_wood)]), is_root=False)
    # SackPile
    sk = MeshData()
    sk.add_sphere(-0.22, 0.16, 0.0, 0.34, 0.17, 0.24, segs=14, rings=8)
    sk.add_sphere(0.24, 0.16, 0.08, 0.32, 0.17, 0.24, segs=14, rings=8)
    sk.add_sphere(0.0, 0.38, 0.02, 0.33, 0.16, 0.23, segs=14, rings=8)
    n_sck = b.add_node("SackPile", mesh=b.add_mesh("SackPile", [(sk, m_sack)]), is_root=False)
    # SmallCrate
    sc = MeshData()
    sc.add_box(0, 0.36, 0, 0.78, 0.72, 0.74, uv_scale=1.2)
    sc.add_box(0, 0.36, 0.38, 0.76, 0.07, 0.03, rz=0.68)
    n_scr = b.add_node("SmallCrate", mesh=b.add_mesh("SmallCrate", [(sc, m_wood)]), is_root=False)
    b.add_node("StreetClutter_Root", children=[n_bar, n_ben, n_sck, n_scr], is_root=True)
    results["street-clutter"] = b.save(os.path.join(OUT, "props", "street-clutter.glb"))

    # 5. utility-kit.glb (DrainPipe, IronBalcony, BrickChimney, UtilityPole)
    b = GLBBuilder()
    m_iron = b.add_pbr_material("UtilityIron", *pbr_paths("props", "cast-iron"))
    m_brick = b.add_pbr_material("ChimneyBrick", *pbr_paths("environment", "shanghai-red-brick"))
    m_wood = b.add_pbr_material("PoleWood", *pbr_paths("environment", "wood-shutter"))

    dp = MeshData()
    dp.add_cylinder(0, 4.4, 0, 0.055, 0.055, 8.8, segs=12)
    for hy in [1.2, 3.6, 6.0, 8.2]:
        dp.add_cylinder(0, hy, 0, 0.075, 0.075, 0.08, segs=12)
    n_dp = b.add_node("DrainPipe", mesh=b.add_mesh("DrainPipe", [(dp, m_iron)]), is_root=False)

    bal = MeshData()
    bal.add_box(0, 0.04, 0.42, 3.2, 0.08, 0.85)
    bal.add_box(0, 0.96, 0.82, 3.2, 0.05, 0.05)
    for sx in (-1.58, 1.58):
        bal.add_box(sx, 0.96, 0.42, 0.05, 0.05, 0.85)
    for i in range(13):
        bx = -1.52 + i * (3.04 / 12)
        bal.add_cylinder(bx, 0.50, 0.82, 0.014, 0.014, 0.88, segs=6)
    n_bal = b.add_node("IronBalcony", mesh=b.add_mesh("IronBalcony", [(bal, m_iron)]), is_root=False)

    ch = MeshData()
    ch.add_box(0, 0.9, 0, 0.72, 1.8, 0.72, uv_scale=0.8)
    ch.add_box(0, 1.84, 0, 0.86, 0.14, 0.86, uv_scale=0.8)
    n_ch = b.add_node("BrickChimney", mesh=b.add_mesh("BrickChimney", [(ch, m_brick)]), is_root=False)

    pl_w, pl_i = MeshData(), MeshData()
    pl_w.add_cylinder(0, 4.1, 0, 0.13, 0.085, 8.2, segs=12)
    pl_w.add_box(0, 7.6, 0, 1.35, 0.09, 0.09)
    for ix in (-0.52, -0.18, 0.18, 0.52):
        pl_i.add_cylinder(ix, 7.72, 0, 0.035, 0.028, 0.14, segs=8)
    n_pl = b.add_node("UtilityPole", mesh=b.add_mesh("UtilityPole", [(pl_w, m_wood), (pl_i, m_iron)]), is_root=False)

    b.add_node("UtilityKit_Root", children=[n_dp, n_bal, n_ch, n_pl], is_root=True)
    results["utility-kit"] = b.save(os.path.join(OUT, "props", "utility-kit.glb"))
    return results


def write_manifest(all_meta):
    specs = [
        ("street-kit", "assets/models/environment/street-kit.glb", "environment", [12.4, 11.4, 6.2], "bottom-center", "+Z", "buildWorld()"),
        ("street-surface", "assets/models/environment/street-surface.glb", "environment", [16.2, 0.25, 16.0], "center-y0", "-Z", "buildWorld()"),
        ("soldier", "assets/models/characters/soldier.glb", "character", [0.58, 1.78, 0.36], "feet-center", "+Z", "createSoldier()"),
        ("officer", "assets/models/characters/officer.glb", "character", [0.58, 1.76, 0.36], "feet-center", "+Z", "createSoldier()"),
        ("player-hands", "assets/models/characters/player-hands.glb", "character", [0.22, 0.18, 0.24], "grip-origin", "-Z", "createHandheld()"),
        ("smg", "assets/models/items/smg.glb", "item", [0.16, 0.25, 0.92], "pistol-grip", "-Z", "createGun()"),
        ("folding-camera", "assets/models/items/folding-camera.glb", "item", [0.15, 0.11, 0.14], "hand-grip", "-Z", "createPhotoCamera()"),
        ("wood-crate", "assets/models/props/wood-crate.glb", "prop", [2.10, 1.14, 0.66], "bottom-center", "+Z", "buildWorld()"),
        ("car-1930", "assets/models/props/car-1930.glb", "prop", [1.74, 1.58, 4.10], "bottom-center", "+Z", "buildWorld()"),
        ("shop-signs", "assets/models/props/shop-signs.glb", "prop", [3.10, 0.96, 0.36], "center", "+Z", "buildWorld()"),
        ("street-lamp", "assets/models/props/street-lamp.glb", "prop", [0.95, 4.70, 0.45], "bottom-center", "+X", "buildWorld()"),
        ("awning", "assets/models/props/awning.glb", "prop", [2.85, 0.65, 1.24], "wall-mount", "+Z", "buildWorld()"),
        ("lantern", "assets/models/props/lantern.glb", "prop", [0.45, 1.05, 1.08], "wall-mount", "+Z", "buildWorld()"),
        ("street-clutter", "assets/models/props/street-clutter.glb", "prop", [1.45, 0.90, 0.74], "bottom-center", "+Z", "buildWorld()"),
        ("utility-kit", "assets/models/props/utility-kit.glb", "prop", [3.20, 8.80, 0.85], "bottom-center", "+Z", "buildWorld()"),
    ]
    entries = []
    for aid, rel_file, atype, dims, origin, fwd, ipoint in specs:
        m = all_meta[aid]
        entries.append({
            "id": aid,
            "file": rel_file,
            "type": atype,
            "status": "integrated",
            "dimensionsMeters": dims,
            "origin": origin,
            "forward": fwd,
            "nodeNames": m["nodeNames"],
            "clips": m["clips"],
            "lods": ["LOD0"],
            "triangles": m["triangles"],
            "materialCount": m["materialCount"],
            "textureSizes": "512x512 PBR (BaseColor/Normal/ORM) embedded; shop-signs 2048x1024",
            "sourceFiles": [
                "art-source/scripts/gen_textures.py",
                "art-source/scripts/gltf_builder.py",
                "art-source/scripts/gen_items_chars.py" if atype in ("item", "character") else "art-source/scripts/gen_env_props.py",
            ],
            "sourceUrl": "Original procedural generation (self-authored)",
            "license": "Project-owned / MIT compatible (fonts: Noto Serif CJK OFL-1.1)",
            "integrationPoint": ipoint,
        })
    entries.append({
        "id": "overcast-street-hdr",
        "file": "assets/lighting/overcast-street.hdr",
        "type": "lighting",
        "status": "integrated",
        "dimensionsMeters": [0, 0, 0],
        "origin": "equirectangular",
        "forward": "-Z",
        "nodeNames": [],
        "clips": [],
        "lods": [],
        "triangles": 0,
        "materialCount": 0,
        "textureSizes": "512x256 Radiance RGBE HDR",
        "sourceFiles": ["art-source/scripts/gen_textures.py"],
        "sourceUrl": "Original procedural generation (self-authored)",
        "license": "Project-owned / MIT compatible",
        "integrationPoint": "loadAssets() + buildWorld()",
    })
    manifest = {
        "schemaVersion": "1.0",
        "project": "shanghai-vr",
        "generatedAt": "2026-12-13",
        "assets": entries,
    }
    out_path = os.path.join(BASE, "assets", "manifest.json")
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
    print(f"Wrote {out_path} ({len(entries)} entries).")


def main():
    print("Building P0 & P1 environment and prop GLBs...")
    meta = {}
    with open(os.path.join(BASE, "art-source", "items_chars_meta.json")) as f:
        meta.update(json.load(f))
    meta["wood-crate"] = build_wood_crate()
    meta["car-1930"] = build_car_1930()
    meta["shop-signs"] = build_shop_signs()
    meta["street-kit"] = build_street_kit()
    meta["street-surface"] = build_street_surface()
    meta.update(build_p1_props())
    write_manifest(meta)
    print("All GLBs & manifest complete.")


if __name__ == "__main__":
    main()
