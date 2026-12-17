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
    Each module uses segmented masonry walls with true recessed openings, chamfered stone surrounds,
    stepped gables, overhanging eaves, and full 4-sided light-tight volume."""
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

    def add_world_box(md, x0, x1, y0, y1, z0, z1, uv_scale=0.38):
        """Axis-aligned box with continuous world-space UVs so segmented brick courses align seamlessly."""
        if x1 <= x0 + 1e-5 or y1 <= y0 + 1e-5 or z1 <= z0 + 1e-5:
            return
        s = uv_scale
        faces = [
            # +Z
            ([(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
             (0.0, 0.0, 1.0),
             [(x0 * s, -y0 * s), (x1 * s, -y0 * s), (x1 * s, -y1 * s), (x0 * s, -y1 * s)]),
            # -Z
            ([(x1, y0, z0), (x0, y0, z0), (x0, y1, z0), (x1, y1, z0)],
             (0.0, 0.0, -1.0),
             [(-x1 * s, -y0 * s), (-x0 * s, -y0 * s), (-x0 * s, -y1 * s), (-x1 * s, -y1 * s)]),
            # +X
            ([(x1, y0, z1), (x1, y0, z0), (x1, y1, z0), (x1, y1, z1)],
             (1.0, 0.0, 0.0),
             [(-z1 * s, -y0 * s), (-z0 * s, -y0 * s), (-z0 * s, -y1 * s), (-z1 * s, -y1 * s)]),
            # -X
            ([(x0, y0, z0), (x0, y0, z1), (x0, y1, z1), (x0, y1, z0)],
             (-1.0, 0.0, 0.0),
             [(z0 * s, -y0 * s), (z1 * s, -y0 * s), (z1 * s, -y1 * s), (z0 * s, -y1 * s)]),
            # +Y
            ([(x0, y1, z1), (x1, y1, z1), (x1, y1, z0), (x0, y1, z0)],
             (0.0, 1.0, 0.0),
             [(x0 * s, z1 * s), (x1 * s, z1 * s), (x1 * s, z0 * s), (x0 * s, z0 * s)]),
            # -Y
            ([(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)],
             (0.0, -1.0, 0.0),
             [(x0 * s, -z0 * s), (x1 * s, -z0 * s), (x1 * s, -z1 * s), (x0 * s, -z1 * s)]),
        ]
        pos, nrm, uv, idx = [], [], [], []
        for verts, n, uvs in faces:
            base = len(pos)
            for v, uvc in zip(verts, uvs):
                pos.append(v)
                nrm.append(n)
                uv.append(uvc)
            idx.extend([base, base + 1, base + 2, base, base + 2, base + 3])
        md.add_raw(pos, nrm, uv, idx)

    def _dedupe_sorted(vals, lo, hi):
        clamped = sorted(max(lo, min(hi, v)) for v in vals)
        out = []
        for v in clamped:
            if not out or v - out[-1] > 1e-4:
                out.append(v)
        return out

    def add_segmented_wall_z(md, x_min, x_max, y_min, y_max, z0, z1, openings, uv_scale=0.38):
        """Build a Z-facing masonry wall slab subdivided around rectangular openings (ox0, ox1, oy0, oy1)."""
        xs = _dedupe_sorted([x_min, x_max] + [v for op in openings for v in (op[0], op[1])], x_min, x_max)
        ys = _dedupe_sorted([y_min, y_max] + [v for op in openings for v in (op[2], op[3])], y_min, y_max)
        for yi in range(len(ys) - 1):
            ya, yb = ys[yi], ys[yi + 1]
            ym = 0.5 * (ya + yb)
            run_x0 = None
            for xi in range(len(xs) - 1):
                xa, xb = xs[xi], xs[xi + 1]
                xm = 0.5 * (xa + xb)
                in_opening = any(op[0] < xm < op[1] and op[2] < ym < op[3] for op in openings)
                if not in_opening:
                    if run_x0 is None:
                        run_x0 = xa
                else:
                    if run_x0 is not None:
                        add_world_box(md, run_x0, xa, ya, yb, z0, z1, uv_scale)
                        run_x0 = None
            if run_x0 is not None:
                add_world_box(md, run_x0, xs[-1], ya, yb, z0, z1, uv_scale)

    def add_segmented_wall_x(md, x0, x1, y_min, y_max, z_min, z_max, openings_zy, uv_scale=0.38):
        """Build an X-facing masonry wall slab subdivided around rectangular openings (oz0, oz1, oy0, oy1)."""
        zs = _dedupe_sorted([z_min, z_max] + [v for op in openings_zy for v in (op[0], op[1])], z_min, z_max)
        ys = _dedupe_sorted([y_min, y_max] + [v for op in openings_zy for v in (op[2], op[3])], y_min, y_max)
        for yi in range(len(ys) - 1):
            ya, yb = ys[yi], ys[yi + 1]
            ym = 0.5 * (ya + yb)
            run_z0 = None
            for zi in range(len(zs) - 1):
                za, zb = zs[zi], zs[zi + 1]
                zm = 0.5 * (za + zb)
                in_opening = any(op[0] < zm < op[1] and op[2] < ym < op[3] for op in openings_zy)
                if not in_opening:
                    if run_z0 is None:
                        run_z0 = za
                else:
                    if run_z0 is not None:
                        add_world_box(md, x0, x1, ya, yb, run_z0, za, uv_scale)
                        run_z0 = None
            if run_z0 is not None:
                add_world_box(md, x0, x1, ya, yb, run_z0, zs[-1], uv_scale)

    def add_recessed_window_z(
        wall_z_front, x, y, w, h, stone_md, wood_md, iron_md, glass_md, warm_md,
        is_warm=False, has_shutters=True, has_balcony=False, has_keystone=True
    ):
        """Recessed window fitted inside a true masonry opening (glass set 0.22m behind facade)."""
        glass_z = wall_z_front - 0.22
        frame_z = wall_z_front - 0.17
        # Deeply recessed glass pane
        (warm_md if is_warm else glass_md).add_box(x, y, glass_z, w - 0.12, h - 0.12, 0.035)
        # Slim outer timber casing inside reveal
        ct = 0.062
        cd = 0.14
        wood_md.add_box(x - w * 0.5 + ct * 0.5, y, frame_z, ct, h, cd, uv_scale=1.1)
        wood_md.add_box(x + w * 0.5 - ct * 0.5, y, frame_z, ct, h, cd, uv_scale=1.1)
        wood_md.add_box(x, y + h * 0.5 - ct * 0.5, frame_z, w - ct * 2, ct, cd, uv_scale=1.1)
        wood_md.add_box(x, y - h * 0.5 + ct * 0.5, frame_z, w - ct * 2, ct, cd, uv_scale=1.1)
        # Slender mullions (center vertical + transom + lower cross bar)
        wood_md.add_box(x, y, glass_z + 0.025, 0.036, h - ct * 2, 0.042, uv_scale=1.2)
        wood_md.add_box(x, y + h * 0.16, glass_z + 0.025, w - ct * 2, 0.040, 0.045, uv_scale=1.2)
        wood_md.add_box(x, y - h * 0.18, glass_z + 0.025, w - ct * 2, 0.032, 0.038, uv_scale=1.2)
        # Chamfered/stepped granite sill with drip edge + slim reveal jamb trim
        stone_md.add_box(x, y - h * 0.5 - 0.045, wall_z_front - 0.02, w + 0.22, 0.09, 0.34, uv_scale=0.55)
        stone_md.add_box(x, y - h * 0.5 - 0.105, wall_z_front + 0.05, w + 0.14, 0.04, 0.14, uv_scale=0.55)
        # Stepped stone lintel + subtle keystone
        stone_md.add_box(x, y + h * 0.5 + 0.075, wall_z_front + 0.02, w + 0.22, 0.15, 0.22, uv_scale=0.55)
        stone_md.add_box(x, y + h * 0.5 + 0.165, wall_z_front + 0.05, w + 0.30, 0.055, 0.26, uv_scale=0.55)
        if has_keystone:
            stone_md.add_box(x, y + h * 0.5 + 0.105, wall_z_front + 0.07, 0.22, 0.22, 0.14, uv_scale=0.6)
        # Hinged wooden louver shutters (restrained thickness)
        if has_shutters:
            sw = 0.28
            for sx in (-1, 1):
                sh_x = x + sx * (w * 0.5 + sw * 0.5 + 0.03)
                wood_md.add_box(sh_x, y, wall_z_front + 0.025, sw, h - 0.06, 0.032, uv_scale=1.2)
                wood_md.add_box(sh_x, y + h * 0.36, wall_z_front + 0.042, sw - 0.05, 0.05, 0.016, uv_scale=1.2)
                wood_md.add_box(sh_x, y - h * 0.36, wall_z_front + 0.042, sw - 0.05, 0.05, 0.016, uv_scale=1.2)
        # Wrought-iron Juliet balcony guardrail (for commercial red-brick shophouse accent)
        if has_balcony:
            bh = 0.72
            by = y - h * 0.5 + bh * 0.5 + 0.03
            bz = wall_z_front + 0.14
            bw = w + 0.18
            iron_md.add_box(x, by + bh * 0.5, bz, bw, 0.036, 0.036)
            iron_md.add_box(x, by - bh * 0.5, bz, bw, 0.032, 0.032)
            for bx_off in (-bw * 0.48, -bw * 0.24, 0.0, bw * 0.24, bw * 0.48):
                iron_md.add_box(x + bx_off, by, bz, 0.024, bh, 0.024)
            for sx in (-1, 1):
                iron_md.add_box(x + sx * bw * 0.48, by + bh * 0.5, wall_z_front + 0.07, 0.032, 0.032, 0.14)
                iron_md.add_box(x + sx * bw * 0.48, by - bh * 0.5, wall_z_front + 0.07, 0.032, 0.032, 0.14)

    def add_recessed_window_x(side, wall_x_outer, y, z, w_z, h, stone_md, wood_md, glass_md, warm_md, is_warm=False):
        """Recessed window fitted inside an X-facing side-wall opening (side=+1 for +X, -1 for -X)."""
        glass_x = wall_x_outer - side * 0.22
        frame_x = wall_x_outer - side * 0.16
        (warm_md if is_warm else glass_md).add_box(glass_x, y, z, 0.035, h - 0.12, w_z - 0.12)
        ct = 0.06
        cd = 0.14
        wood_md.add_box(frame_x, y, z - w_z * 0.5 + ct * 0.5, cd, h, ct, uv_scale=1.1)
        wood_md.add_box(frame_x, y, z + w_z * 0.5 - ct * 0.5, cd, h, ct, uv_scale=1.1)
        wood_md.add_box(frame_x, y + h * 0.5 - ct * 0.5, z, cd, ct, w_z - ct * 2, uv_scale=1.1)
        wood_md.add_box(frame_x, y - h * 0.5 + ct * 0.5, z, cd, ct, w_z - ct * 2, uv_scale=1.1)
        wood_md.add_box(glass_x + side * 0.025, y, z, 0.04, h - ct * 2, 0.036, uv_scale=1.2)
        wood_md.add_box(glass_x + side * 0.025, y + h * 0.14, z, 0.04, 0.038, w_z - ct * 2, uv_scale=1.2)
        stone_md.add_box(wall_x_outer - side * 0.02, y - h * 0.5 - 0.045, z, 0.30, 0.09, w_z + 0.20, uv_scale=0.55)
        stone_md.add_box(wall_x_outer + side * 0.02, y + h * 0.5 + 0.075, z, 0.22, 0.15, w_z + 0.22, uv_scale=0.55)

    def make_building_bay(
        name, wall_mat, height=9.4, width=12.4, depth=6.2,
        has_shikumen=True, warm_slots=(1,), variant="grey"
    ):
        """Build a 3D shophouse/Shikumen bay with front facing +Z (front facade at z = +depth/2).
        Front and side walls are truly subdivided around every window, shopfront, and doorway opening."""
        wall = MeshData()
        stone = MeshData()
        roof = MeshData()
        wood = MeshData()
        iron = MeshData()
        glass = MeshData()
        warm = MeshData()

        hw = width * 0.5
        zf = depth * 0.5
        wall_t = 0.40
        z_front_in = zf - wall_t  # 2.70m

        # 1) Collect all front-facade openings (ox0, ox1, oy0, oy1)
        front_openings = []
        ground_intervals = []
        for idx, bx in enumerate([-4.1, 0.0, 4.1]):
            if has_shikumen and idx == 1:
                op = (bx - 1.06, bx + 1.06, 0.0, 2.86)
            else:
                op = (bx - 1.32, bx + 1.32, 0.0, 2.98)
            front_openings.append(op)
            ground_intervals.append((op[0], op[1]))

        floors = [4.90] + ([7.85] if height >= 9.0 else [])
        win_w, win_h = 1.34, 1.84
        for fy in floors:
            for wx in (-4.1, -1.35, 1.35, 4.1):
                front_openings.append((wx - win_w * 0.5, wx + win_w * 0.5, fy - win_h * 0.5, fy + win_h * 0.5))

        # 2) Build truly segmented front masonry wall + side walls with recessed openings + light-tight core
        add_segmented_wall_z(wall, -hw, hw, 0.0, height, z_front_in, zf, front_openings, uv_scale=0.38)
        # Rear solid wall + interior dark backing strictly at z <= 2.32 (< 2.40 probe plane)
        add_world_box(wall, -hw, hw, 0.0, height, -zf, -zf + wall_t, uv_scale=0.38)
        add_world_box(wall, -hw + wall_t, hw - wall_t, 0.0, height, 2.12, 2.32, uv_scale=0.38)
        add_world_box(wall, -hw + wall_t, hw - wall_t, height - 0.16, height, -zf + wall_t, 2.32, uv_scale=0.38)

        # Left & right side walls with 2 recessed side-alley windows per upper floor
        side_win_z = (-0.95, 1.05)
        side_win_w, side_win_h = 1.12, 1.66
        side_openings = [
            (sz - side_win_w * 0.5, sz + side_win_w * 0.5, fy - side_win_h * 0.5, fy + side_win_h * 0.5)
            for fy in floors for sz in side_win_z
        ]
        add_segmented_wall_x(wall, -hw, -hw + wall_t, 0.0, height, -zf + wall_t, z_front_in, side_openings, uv_scale=0.38)
        add_segmented_wall_x(wall, hw - wall_t, hw, 0.0, height, -zf + wall_t, z_front_in, side_openings, uv_scale=0.38)
        # Light-tight interior backing behind side windows
        add_world_box(wall, -hw + 0.68, -hw + 0.84, 0.0, height, -zf + wall_t, 2.12, uv_scale=0.38)
        add_world_box(wall, hw - 0.84, hw - 0.68, 0.0, height, -zf + wall_t, 2.12, uv_scale=0.38)

        # 3) Granite plinth base: segmented on front solid piers ONLY (never blocking doorway/shopfront!)
        plinth_h = 1.04
        pier_xs = []
        cur_x = -hw - 0.04
        for gx0, gx1 in sorted(ground_intervals):
            if gx0 > cur_x + 0.02:
                pier_xs.append((cur_x, gx0))
            cur_x = max(cur_x, gx1)
        if hw + 0.04 > cur_x + 0.02:
            pier_xs.append((cur_x, hw + 0.04))
        for px0, px1 in pier_xs:
            add_world_box(stone, px0, px1, 0.0, plinth_h, zf - 0.06, zf + 0.05, uv_scale=0.45)
            add_world_box(stone, px0, px1, plinth_h, plinth_h + 0.05, zf - 0.04, zf + 0.075, uv_scale=0.5)
        # Side & rear plinths (z <= z_front_in so front openings stay completely clear)
        add_world_box(stone, -hw - 0.04, -hw + 0.04, 0.0, plinth_h, -zf - 0.04, z_front_in + 0.04, uv_scale=0.45)
        add_world_box(stone, hw - 0.04, hw + 0.04, 0.0, plinth_h, -zf - 0.04, z_front_in + 0.04, uv_scale=0.45)
        add_world_box(stone, -hw - 0.04, hw + 0.04, 0.0, plinth_h, -zf - 0.04, -zf + 0.04, uv_scale=0.45)

        # 4) Stringcourse stone belts & stepped eaves cornice + corner pilasters
        for fy in [3.45, 6.45]:
            if fy < height - 0.6:
                stone.add_box(0.0, fy, 0.02, width + 0.16, 0.16, depth + 0.18, uv_scale=0.45)
                stone.add_box(0.0, fy + 0.095, 0.03, width + 0.22, 0.055, depth + 0.24, uv_scale=0.5)
        # Upper stepped eaves cornice + fascia under roof overhang
        stone.add_box(0.0, height - 0.22, 0.02, width + 0.20, 0.14, depth + 0.22, uv_scale=0.45)
        stone.add_box(0.0, height - 0.09, 0.03, width + 0.34, 0.11, depth + 0.36, uv_scale=0.48)
        # Corner vertical pilasters / quoins for clean street-row transitions
        for side in (-1, 1):
            px = side * (hw - 0.06)
            if variant == "plaster":
                for qy in range(0, int(height - 1.2)):
                    qw = 0.34 if (qy % 2 == 0) else 0.24
                    stone.add_box(side * (hw - qw * 0.5 + 0.03), 1.30 + qy * 0.72, zf + 0.015, qw, 0.34, 0.08, uv_scale=0.55)
            else:
                stone.add_box(px, height * 0.5, zf + 0.02, 0.24, height - 0.24, 0.12, uv_scale=0.48)
                stone.add_box(side * (hw + 0.02), height * 0.5, zf - 0.10, 0.08, height - 0.24, 0.24, uv_scale=0.48)
            # Side-alley rain downpipe (wrought iron) near rear corner
            iron.add_cylinder(side * (hw + 0.06), height * 0.5, -zf + 0.55, 0.042, 0.042, height - 0.3, segs=8)
            for cy_band in (2.2, 5.2, height - 1.2):
                if cy_band < height - 0.4:
                    iron.add_box(side * (hw + 0.04), cy_band, -zf + 0.55, 0.10, 0.06, 0.12)

        # 5) Ground floor architectural trim inside true openings
        for idx, bx in enumerate([-4.1, 0.0, 4.1]):
            if has_shikumen and idx == 1:
                # Classic Shanghai Shikumen carved granite gatehouse around [-1.06, +1.06] x [0, 2.86]
                for sx in (-1, 1):
                    jx = bx + sx * 1.18
                    stone.add_box(jx, 1.48, zf + 0.03, 0.28, 2.96, 0.36, uv_scale=0.5)
                    stone.add_box(jx, 0.28, zf + 0.07, 0.34, 0.56, 0.42, uv_scale=0.5)
                    stone.add_box(jx, 2.82, zf + 0.06, 0.34, 0.18, 0.42, uv_scale=0.5)
                stone.add_box(bx, 2.98, zf + 0.06, 2.74, 0.26, 0.42, uv_scale=0.5)
                # Refined Baroque-Chinese curved pediment crown
                ped = [(-1.24, 0.0), (1.24, 0.0), (1.02, 0.28), (0.46, 0.50), (0.0, 0.58), (-0.46, 0.50), (-1.02, 0.28)]
                stone.add_extruded_poly(ped, -0.14, 0.18, cx=bx, cy=3.11, cz=zf + 0.06, uv_scale=0.5)
                stone.add_box(bx, 3.28, zf + 0.17, 0.44, 0.26, 0.08, uv_scale=0.6)
                # Deeply recessed black-lacquered double doors (z = zf - 0.25) + raised panel stiles + knockers
                door_z = zf - 0.25
                for sx in (-1, 1):
                    dx = bx + sx * 0.50
                    wood.add_box(dx, 1.32, door_z, 0.96, 2.34, 0.09, uv_scale=0.8)
                    wood.add_box(dx, 1.88, door_z + 0.052, 0.72, 0.86, 0.024, uv_scale=0.9)
                    wood.add_box(dx, 0.78, door_z + 0.052, 0.72, 0.76, 0.024, uv_scale=0.9)
                wood.add_box(bx, 1.32, door_z + 0.055, 0.055, 2.34, 0.032, uv_scale=0.9)
                iron.add_cylinder(bx - 0.14, 1.34, door_z + 0.075, 0.068, 0.068, 0.026, segs=12, rx=math.pi / 2)
                iron.add_cylinder(bx + 0.14, 1.34, door_z + 0.075, 0.068, 0.068, 0.026, segs=12, rx=math.pi / 2)
                # Recessed transom fanlight + wrought-iron grille bars (y in [2.49, 2.86])
                wood.add_box(bx, 2.50, zf - 0.18, 2.12, 0.08, 0.18, uv_scale=0.9)
                (warm if 1 in warm_slots else glass).add_box(bx, 2.68, zf - 0.23, 2.04, 0.32, 0.035)
                for gx in (-0.72, -0.36, 0.0, 0.36, 0.72):
                    iron.add_box(bx + gx, 2.68, zf - 0.16, 0.024, 0.34, 0.024)
                # Low stepped granite threshold (y <= 0.15, well below y=0.55 doorway probe!)
                stone.add_box(bx, 0.075, zf + 0.06, 2.32, 0.15, 0.56, uv_scale=0.5)
            else:
                # Recessed 1930s Shanghai commercial shopfront inside [bx-1.32, bx+1.32] x [0, 2.98]
                shutter_z = zf - 0.24
                wood.add_box(bx, 1.26, shutter_z, 2.60, 2.36, 0.08, uv_scale=0.75)
                # Folding shutter vertical stiles + kickplate
                for sx_off in (-0.96, -0.32, 0.32, 0.96):
                    wood.add_box(bx + sx_off, 1.26, shutter_z + 0.048, 0.055, 2.32, 0.024, uv_scale=0.9)
                wood.add_box(bx, 0.22, shutter_z + 0.05, 2.60, 0.28, 0.028, uv_scale=0.9)
                # Recessed upper transom glass + mullions
                wood.add_box(bx, 2.48, zf - 0.14, 2.64, 0.10, 0.22, uv_scale=0.85)
                (warm if (idx == 0 and 0 in warm_slots) else glass).add_box(bx, 2.74, zf - 0.21, 2.56, 0.42, 0.035)
                for mx in (-0.64, 0.0, 0.64):
                    wood.add_box(bx + mx, 2.74, zf - 0.18, 0.036, 0.42, 0.045, uv_scale=1.1)
                # Slim dressed granite side piers & shopfront lintel
                for sx in (-1.38, 1.38):
                    stone.add_box(bx + sx, 1.49, zf - 0.01, 0.16, 2.98, 0.24, uv_scale=0.5)
                stone.add_box(bx, 3.05, zf + 0.02, 2.92, 0.14, 0.28, uv_scale=0.5)
                stone.add_box(bx, 0.04, zf - 0.02, 2.68, 0.08, 0.44, uv_scale=0.5)

        # 6) Upper-floor recessed windows (front + side elevations)
        for fi, fy in enumerate(floors):
            for wi, wx in enumerate([-4.1, -1.35, 1.35, 4.1]):
                use_balcony = (variant == "red" and fi == 0 and wi in (1, 2))
                use_shutters = not use_balcony
                add_recessed_window_z(
                    zf, wx, fy, win_w, win_h, stone, wood, iron, glass, warm,
                    is_warm=((fi * 4 + wi) in warm_slots),
                    has_shutters=use_shutters,
                    has_balcony=use_balcony,
                    has_keystone=(variant != "red" or wi in (1, 2)),
                )
            for side in (-1, 1):
                for sz in side_win_z:
                    add_recessed_window_x(side, side * hw, fy, sz, side_win_w, side_win_h, stone, wood, glass, warm, is_warm=False)

        # 7) Overhanging pitched Chinese grey-tile roof + ridge finials + stepped Shanghai gable parapets
        roof_h = 1.65 if variant == "plaster" else 1.92
        slope_run = zf + 0.38
        slope_len = math.hypot(slope_run, roof_h)
        slope_ang = math.atan2(roof_h, slope_run)
        roof_w = width + 0.44
        for sz_sign in (1, -1):
            roof.add_box(
                0.0,
                height + roof_h * 0.5,
                sz_sign * slope_run * 0.5,
                roof_w,
                0.15,
                slope_len,
                rx=sz_sign * slope_ang,
                uv_scale=0.55,
            )
            # Subtle eaves fascia board under overhang
            wood.add_box(0.0, height - 0.04, sz_sign * (zf + 0.34), roof_w + 0.02, 0.14, 0.05, uv_scale=0.8)
            # 3 low-poly standing-seam/tile ribs per slope for readable silhouette
            for rx_rib in (-4.1, 0.0, 4.1):
                roof.add_box(
                    rx_rib,
                    height + roof_h * 0.5 + 0.075,
                    sz_sign * slope_run * 0.5,
                    0.09,
                    0.055,
                    slope_len - 0.08,
                    rx=sz_sign * slope_ang,
                    uv_scale=0.6,
                )
        # Carved stone ridge beam + raised ridge-end finials
        stone.add_box(0.0, height + roof_h + 0.03, 0.0, roof_w + 0.06, 0.22, 0.26, uv_scale=0.5)
        for side in (-1, 1):
            stone.add_box(side * (hw + 0.12), height + roof_h + 0.18, 0.0, 0.24, 0.26, 0.30, uv_scale=0.55)

        # Left & right stepped fire-wall gable parapets (Shikumen Matouqiang silhouette, 3 convex world-UV tiers)
        g_half = zf + 0.12
        for side in (-1, 1):
            gx = side * (hw - 0.02)
            add_world_box(wall, gx - 0.16, gx + 0.16, height, height + 0.52, -g_half, g_half, uv_scale=0.38)
            add_world_box(wall, gx - 0.16, gx + 0.16, height + 0.52, height + roof_h * 0.64, -g_half * 0.62, g_half * 0.62, uv_scale=0.38)
            add_world_box(wall, gx - 0.16, gx + 0.16, height + roof_h * 0.64, height + roof_h + 0.28, -g_half * 0.26, g_half * 0.26, uv_scale=0.38)
            # Stone coping caps on the stepped gable shoulders and crown
            stone.add_box(gx, height + roof_h + 0.31, 0.0, 0.42, 0.08, g_half * 0.56, uv_scale=0.5)
            for sz_sign in (-1, 1):
                stone.add_box(gx, height + roof_h * 0.64 + 0.04, sz_sign * g_half * 0.44, 0.40, 0.08, g_half * 0.40, uv_scale=0.5)
                stone.add_box(gx, height + 0.55, sz_sign * g_half * 0.81, 0.40, 0.08, g_half * 0.42, uv_scale=0.5)

        m_idx = b.add_mesh(
            name,
            [
                (wall, wall_mat), (stone, m_stone), (roof, m_roof),
                (wood, m_wood), (iron, m_iron), (glass, m_glass), (warm, m_warm_win),
            ],
        )
        return b.add_node(name, mesh=m_idx, is_root=False)

    n_grey = make_building_bay("ShikumenBay_Grey", m_gbrick, height=9.4, width=12.4, depth=6.2, has_shikumen=True, warm_slots=(1, 5), variant="grey")
    n_red = make_building_bay("ShikumenBay_Red", m_rbrick, height=10.2, width=12.4, depth=6.2, has_shikumen=False, warm_slots=(0, 3), variant="red")
    n_plaster = make_building_bay("ShikumenBay_Plaster", m_plaster, height=8.2, width=12.4, depth=6.2, has_shikumen=True, warm_slots=(2,), variant="plaster")

    # 90-degree Corner Building (detailed with true recessed openings on BOTH +Z and +X facades)
    c_wall, c_stone, c_roof, c_wood, c_iron, c_glass, c_warm = (
        MeshData(), MeshData(), MeshData(), MeshData(), MeshData(), MeshData(), MeshData()
    )
    CH, CW = 10.6, 7.6
    ch = CW * 0.5
    c_wt = 0.40
    c_win_w, c_win_h = 1.32, 1.82
    c_open_z = [
        (-1.8 - 1.05, -1.8 + 1.05, 0.0, 2.90),
        (1.6 - 1.05, 1.6 + 1.05, 0.0, 2.90),
    ] + [(off - c_win_w * 0.5, off + c_win_w * 0.5, fy - c_win_h * 0.5, fy + c_win_h * 0.5)
         for fy in (5.1, 8.3) for off in (-1.8, 1.6)]
    c_open_x = [
        (-1.8 - 1.05, -1.8 + 1.05, 0.0, 2.90),
        (1.6 - 1.05, 1.6 + 1.05, 0.0, 2.90),
    ] + [(off - c_win_w * 0.5, off + c_win_w * 0.5, fy - c_win_h * 0.5, fy + c_win_h * 0.5)
         for fy in (5.1, 8.3) for off in (-1.8, 1.6)]
    # Segmented +Z and +X outer walls + solid -Z/-X rear walls + interior core
    add_segmented_wall_z(c_wall, -ch, ch, 0.0, CH, ch - c_wt, ch, c_open_z, uv_scale=0.38)
    add_segmented_wall_x(c_wall, ch - c_wt, ch, 0.0, CH, -ch, ch - c_wt, c_open_x, uv_scale=0.38)
    add_world_box(c_wall, -ch, ch - c_wt, 0.0, CH, -ch, -ch + c_wt, uv_scale=0.38)
    add_world_box(c_wall, -ch, -ch + c_wt, 0.0, CH, -ch + c_wt, ch - c_wt, uv_scale=0.38)
    add_world_box(c_wall, -ch + c_wt, ch - 0.68, 0.0, CH, -ch + c_wt, ch - 0.68, uv_scale=0.38)
    # Segmented plinth on non-opening corner piers + rear
    for seg0, seg1 in [(-ch - 0.05, -2.85), (-0.75, 0.55), (2.65, ch + 0.05)]:
        add_world_box(c_stone, seg0, seg1, 0.0, 1.12, ch - 0.06, ch + 0.06, uv_scale=0.42)
        add_world_box(c_stone, ch - 0.06, ch + 0.06, 0.0, 1.12, seg0, seg1, uv_scale=0.42)
    add_world_box(c_stone, -ch - 0.05, ch + 0.05, 0.0, 1.12, -ch - 0.05, -ch + 0.05, uv_scale=0.42)
    add_world_box(c_stone, -ch - 0.05, -ch + 0.05, 0.0, 1.12, -ch - 0.05, ch + 0.05, uv_scale=0.42)
    for fy in [3.55, 6.75, CH - 0.22]:
        c_stone.add_box(0.0, fy, 0.0, CW + 0.24, 0.20, CW + 0.24, uv_scale=0.45)
    c_stone.add_box(0.0, CH - 0.06, 0.0, CW + 0.42, 0.14, CW + 0.42, uv_scale=0.48)
    # Chamfered corner entrance column with capital & base
    c_stone.add_cylinder(ch - 0.14, CH * 0.5, ch - 0.14, 0.40, 0.36, CH - 0.2, segs=12, uv_scale=0.5)
    c_stone.add_cylinder(ch - 0.14, 0.55, ch - 0.14, 0.48, 0.44, 1.10, segs=12, uv_scale=0.5)
    c_stone.add_cylinder(ch - 0.14, CH - 0.22, ch - 0.14, 0.44, 0.50, 0.34, segs=12, uv_scale=0.5)
    # Ground-floor recessed shopfronts on +Z and +X
    for off in (-1.8, 1.6):
        c_wood.add_box(off, 1.24, ch - 0.24, 2.04, 2.34, 0.08, uv_scale=0.8)
        c_glass.add_box(off, 2.66, ch - 0.20, 2.00, 0.38, 0.04)
        c_stone.add_box(off, 2.98, ch + 0.02, 2.32, 0.16, 0.28, uv_scale=0.5)
        c_wood.add_box(ch - 0.24, 1.24, off, 0.08, 2.34, 2.04, uv_scale=0.8)
        c_glass.add_box(ch - 0.20, 2.66, off, 0.04, 0.38, 2.00)
        c_stone.add_box(ch + 0.02, 2.98, off, 0.28, 0.16, 2.32, uv_scale=0.5)
    for fy in (5.1, 8.3):
        for off in (-1.8, 1.6):
            add_recessed_window_z(
                ch, off, fy, c_win_w, c_win_h, c_stone, c_wood, c_iron, c_glass, c_warm,
                is_warm=(fy < 6.0 and off > 0.0), has_shutters=True, has_balcony=False, has_keystone=True
            )
            add_recessed_window_x(1, ch, fy, off, c_win_w, c_win_h, c_stone, c_wood, c_glass, c_warm, is_warm=False)
    # Hipped pavilion roof + stone crown cap & finial
    c_roof.add_cylinder(0.0, CH + 1.15, 0.0, CW * 0.74, 0.38, 2.25, segs=4, ry=math.pi / 4, uv_scale=0.5)
    c_stone.add_box(0.0, CH + 2.30, 0.0, 0.85, 0.18, 0.85, uv_scale=0.55)
    c_stone.add_cylinder(0.0, CH + 2.62, 0.0, 0.16, 0.05, 0.50, segs=8, uv_scale=0.6)
    m_corner = b.add_mesh(
        "CornerBuilding",
        [(c_wall, m_rbrick), (c_stone, m_stone), (c_roof, m_roof), (c_wood, m_wood), (c_iron, m_iron), (c_glass, m_glass), (c_warm, m_warm_win)],
    )
    n_corner = b.add_node("CornerBuilding", mesh=m_corner, is_root=False)

    # Alley Archway Gate ("永安里" / rear entrance landmark; exact clearance preserved)
    a_stone, a_roof, a_brick = MeshData(), MeshData(), MeshData()
    for sx in (-5.25, 5.25):
        a_stone.add_box(sx, 0.45, 0, 0.90, 0.90, 0.94, uv_scale=0.5)
        a_stone.add_box(sx, 0.96, 0, 0.80, 0.12, 0.84, uv_scale=0.5)
        a_brick.add_box(sx, 2.95, 0, 0.68, 3.88, 0.72, uv_scale=0.45)
        a_stone.add_box(sx, 5.02, 0, 0.88, 0.30, 0.90, uv_scale=0.5)
    a_stone.add_box(0, 5.38, 0, 11.4, 0.66, 0.82, uv_scale=0.45)
    a_stone.add_box(0, 5.74, 0, 11.6, 0.10, 0.92, uv_scale=0.5)
    a_brick.add_box(0, 6.08, 0, 4.6, 0.62, 0.66, uv_scale=0.45)
    a_stone.add_box(0, 6.08, 0.35, 3.6, 0.44, 0.06, uv_scale=0.55)
    a_roof.add_box(0, 6.56, 0.24, 5.2, 0.15, 0.74, rx=0.42, uv_scale=0.6)
    a_roof.add_box(0, 6.56, -0.24, 5.2, 0.15, 0.74, rx=-0.42, uv_scale=0.6)
    a_stone.add_box(0, 6.72, 0, 5.3, 0.16, 0.20, uv_scale=0.55)
    m_arch = b.add_mesh("Archway_Gate", [(a_stone, m_stone), (a_roof, m_roof), (a_brick, m_gbrick)])
    n_arch = b.add_node("Archway_Gate", mesh=m_arch, is_root=False)

    # Distant Bund/Nanjing-Road style Clock Tower Landmark (skyline silhouette depth)
    t_stone, t_brick, t_roof, t_warm = MeshData(), MeshData(), MeshData(), MeshData()
    t_stone.add_box(0, 7.5, 0, 11.0, 15.0, 8.0, uv_scale=0.3)
    t_stone.add_box(0, 14.9, 0, 11.4, 0.45, 8.4, uv_scale=0.38)
    t_brick.add_box(0, 17.5, 0, 6.2, 6.5, 6.2, uv_scale=0.35)
    t_stone.add_box(0, 20.95, 0, 6.8, 0.56, 6.8, uv_scale=0.4)
    t_roof.add_cylinder(0, 23.6, 0, 3.1, 0.15, 4.8, segs=8, uv_scale=0.4)
    # Illuminated clock face with stone bezel
    t_stone.add_cylinder(0, 18.2, 3.10, 1.52, 1.52, 0.16, segs=24, rx=math.pi / 2, uv_scale=0.5)
    t_warm.add_cylinder(0, 18.2, 3.18, 1.32, 1.32, 0.10, segs=24, rx=math.pi / 2)
    m_tower = b.add_mesh("Landmark_ClockTower", [(t_stone, m_stone), (t_brick, m_gbrick), (t_roof, m_roof), (t_warm, m_warm_win)])
    n_tower = b.add_node("Landmark_ClockTower", mesh=m_tower, is_root=False)

    # Reusable modular kit pieces for future Building() C# integration (not wired in C# yet):
    # 1) FacadeBay_WindowModule: 4.0m (X) x 3.2m (Y) x 0.40m (Z), front +Z at z=+0.20, origin bottom-center
    fm_wall, fm_stone, fm_wood, fm_iron, fm_glass, fm_warm = (
        MeshData(), MeshData(), MeshData(), MeshData(), MeshData(), MeshData()
    )
    add_segmented_wall_z(fm_wall, -2.0, 2.0, 0.0, 3.2, -0.20, 0.20, [(-0.68, 0.68, 0.62, 2.48)], uv_scale=0.38)
    add_recessed_window_z(0.20, 0.0, 1.55, 1.36, 1.86, fm_stone, fm_wood, fm_iron, fm_glass, fm_warm, is_warm=False, has_shutters=True, has_keystone=True)
    fm_stone.add_box(0.0, 3.10, 0.04, 4.08, 0.18, 0.50, uv_scale=0.45)
    m_facade_mod = b.add_mesh(
        "FacadeBay_WindowModule",
        [(fm_wall, m_gbrick), (fm_stone, m_stone), (fm_wood, m_wood), (fm_glass, m_glass)],
    )
    n_facade_mod = b.add_node("FacadeBay_WindowModule", mesh=m_facade_mod, is_root=False)

    # 2) CornerPilaster_Module: 0.80m (X) x 9.6m (Y) x 0.80m (Z), origin bottom-center
    cp_stone = MeshData()
    cp_stone.add_box(0.0, 0.55, 0.0, 0.80, 1.10, 0.80, uv_scale=0.45)
    cp_stone.add_box(0.0, 5.20, 0.0, 0.66, 8.20, 0.66, uv_scale=0.45)
    cp_stone.add_box(0.0, 9.45, 0.0, 0.86, 0.30, 0.86, uv_scale=0.48)
    m_corner_mod = b.add_mesh("CornerPilaster_Module", [(cp_stone, m_stone)])
    n_corner_mod = b.add_node("CornerPilaster_Module", mesh=m_corner_mod, is_root=False)

    b.add_node(
        "StreetKit_Root",
        children=[n_grey, n_red, n_plaster, n_corner, n_arch, n_tower, n_facade_mod, n_corner_mod],
        is_root=True,
    )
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
