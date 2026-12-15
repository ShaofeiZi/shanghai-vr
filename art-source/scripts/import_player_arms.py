#!/usr/bin/env python3
"""Bake native Sketchfab FP arms into four static, controller-local poses.

Only two player-hands.glbs and three ExtPlayerArms PNGs are written. GLB forward
is -Z; dimensions/anchors below were measured from the original player-hands.
Native left poses travel as sub-pixel child templates of RightHand_GunPose so
unchanged PlaceNode carries them into the scene. WeaponVisuals borrows them and
restores unit scale; Dispose returns them. No runtime GLB load or mirrored left.

Run normally to export; --verify-only validates; --preview emits a PNG to stdout.
"""
import argparse
import io
import json
import math
import os
import struct
import sys

sys.dont_write_bytecode = True
import numpy as np
from PIL import Image, ImageDraw
from gltf_builder import GLBBuilder, MeshData

BASE = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SOURCE = os.path.join(BASE, "art-source/external_chars/player_arms.glb")
OUTPUTS = [os.path.join(BASE, p) for p in (
    "assets/models/characters/player-hands.glb",
    "unity-project/Assets/ShanghaiVR/Models/characters/player-hands.glb")]
TEXTURES = os.path.join(BASE, "unity-project/Assets/ShanghaiVR/Textures/characters/ext")
POSES = ("RightHand_GunPose", "RightHand_CameraPose", "LeftHand_IdlePose", "LeftHand_GrenadePose")
OLD_BOUNDS = {
    POSES[0]: ((-.02732777, -.13800329, -.05995980), (.06997447, .00680512, .22432508)),
    POSES[1]: ((.04041488, -.07720850, -.05755676), (.13680290, .06943095, .14864993)),
}
PALMS = {POSES[0]: np.array([.015, -.047, .018]), POSES[1]: np.array([.072, .006, -.012])}
TEMPLATE_SCALE = 1e-6


def read_glb(path):
    with open(path, "rb") as file:
        data = file.read()
    magic, version, length = struct.unpack_from("<III", data)
    assert magic == 0x46546C67 and version == 2 and length == len(data)
    chunks, offset = {}, 12
    while offset < length:
        size, kind = struct.unpack_from("<II", data, offset)
        chunks[kind] = data[offset + 8:offset + 8 + size]
        offset += 8 + size
    assert offset == length
    return json.loads(chunks[0x4E4F534A]), chunks[0x004E4942]


def accessor(g, data, index):
    a = g["accessors"][index]
    assert "sparse" not in a, "Sparse source accessor needs explicit decoding."
    view = g["bufferViews"][a["bufferView"]]
    components = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}[a["type"]]
    dtype = np.dtype({5120: "i1", 5121: "u1", 5122: "<i2", 5123: "<u2", 5125: "<u4", 5126: "<f4"}[a["componentType"]])
    stride = view.get("byteStride", components * dtype.itemsize)
    offset = view.get("byteOffset", 0) + a.get("byteOffset", 0)
    assert a.get("byteOffset", 0) + (a["count"] - 1) * stride + components * dtype.itemsize <= view["byteLength"]
    result = np.ndarray((a["count"], components), dtype=dtype, buffer=data,
                        offset=offset, strides=(stride, dtype.itemsize)).copy()
    if a.get("normalized"):
        info = np.iinfo(dtype)
        result = result.astype(np.float64) / info.max
        if info.min < 0:
            result = np.maximum(result, -1)
    return result[:, 0] if components == 1 else result


def unit(v):
    v = np.asarray(v, dtype=np.float64)
    length = np.linalg.norm(v, axis=-1, keepdims=True)
    assert np.all(length > 1e-10), "Degenerate direction/normal."
    return v / length


def rotation(axis, degrees):
    x, y, z = unit(axis)
    a = math.radians(degrees)
    c, s, t = math.cos(a), math.sin(a), 1 - math.cos(a)
    return np.array([[t*x*x+c, t*x*y-s*z, t*x*z+s*y],
                     [t*x*y+s*z, t*y*y+c, t*y*z-s*x],
                     [t*x*z-s*y, t*y*z+s*x, t*z*z+c]])


def align(a, b):
    a, b = unit(a), unit(b)
    cross, dot = np.cross(a, b), float(np.clip(np.dot(a, b), -1, 1))
    if np.linalg.norm(cross) < 1e-9:
        if dot > 0:
            return np.eye(3)
        return rotation(np.cross(a, [1, 0, 0] if abs(a[0]) < .8 else [0, 1, 0]), 180)
    return rotation(cross, math.degrees(math.acos(dot)))


def local_matrix(node):
    if "matrix" in node:
        return np.array(node["matrix"]).reshape(4, 4).T
    x, y, z, w = node.get("rotation", [0, 0, 0, 1])
    r = np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)],
                  [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)],
                  [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]])
    result = np.eye(4)
    result[:3, :3] = r * np.array(node.get("scale", [1, 1, 1]))
    result[:3, 3] = node.get("translation", [0, 0, 0])
    return result


def hierarchy(g):
    parents = np.full(len(g["nodes"]), -1, dtype=int)
    for i, node in enumerate(g["nodes"]):
        for child in node.get("children", []):
            assert parents[child] == -1, "Multiple parents are not a glTF tree."
            parents[child] = i
    world, visiting = {}, set()

    def get(i):
        if i not in world:
            assert i not in visiting, "Cyclic hierarchy."
            visiting.add(i)
            m = local_matrix(g["nodes"][i])
            world[i] = m if parents[i] < 0 else get(int(parents[i])) @ m
            visiting.remove(i)
        return world[i]

    for i in range(len(parents)):
        get(i)
    return np.array([world[i] for i in range(len(parents))]), parents


def lbs(vertices, normals, joints, weights, matrices):
    """Blend P_j * inverseBind_j; inverse-transpose Jacobian for static normals."""
    blended = (matrices[joints] * weights[:, :, None, None]).sum(axis=1)
    points = np.einsum("nij,nj->ni", blended, np.column_stack([vertices, np.ones(len(vertices))]))[:, :3]
    jacobian = blended[:, :3, :3]
    assert np.all(np.abs(np.linalg.det(jacobian)) > 1e-7), "Singular skin blend."
    normals = np.einsum("nji,nj->ni", np.linalg.inv(jacobian), normals)
    return points, unit(normals)


def source_arm(g, data, side):
    world, parents = hierarchy(g)
    mesh_node = next(n for n in g["nodes"] if "mesh" in n and "skin" in n)
    skin = g["skins"][mesh_node["skin"]]
    primitive, = g["meshes"][mesh_node["mesh"]]["primitives"]
    assert primitive.get("mode", 4) == 4
    attrs = primitive["attributes"]
    vertices, normals = [accessor(g, data, attrs[k]).astype(np.float64) for k in ("POSITION", "NORMAL")]
    uv = accessor(g, data, attrs["TEXCOORD_0"])
    joints = accessor(g, data, attrs["JOINTS_0"]).astype(int)
    weights = accessor(g, data, attrs["WEIGHTS_0"]).astype(np.float64)
    assert np.max(joints) < len(skin["joints"])
    assert np.all(weights >= 0) and np.all(weights.sum(1) > .999)
    weights /= weights.sum(1, keepdims=True)
    names = [g["nodes"][i].get("name", "") for i in skin["joints"]]
    belonging = np.array([n.startswith(side + "_") for n in names])
    mask = (weights * belonging[joints]).sum(1) > .5
    # Native R is negative X. X is a cross-check, not a mirror operation.
    assert np.all(vertices[mask, 0] * (1 if side == "L" else -1) > 0)
    indices = accessor(g, data, primitive["indices"]).reshape(-1, 3)
    assert not np.any(mask[indices].any(1) & ~mask[indices].all(1)), "Cross-arm triangle."
    faces = indices[mask[indices].all(1)]
    used = np.unique(faces)
    remap = np.full(len(vertices), -1, dtype=int)
    remap[used] = np.arange(len(used))
    assert len(faces) == 3620 and len(used) == 2123
    inverse_bind = accessor(g, data, skin["inverseBindMatrices"]).reshape(-1, 4, 4).transpose(0, 2, 1)
    posed = world[skin["joints"]] @ inverse_bind
    # Current FBX joints are NOT the inverse-bind pose; first evaluate real LBS.
    vertices, normals = lbs(vertices[used], normals[used], joints[used], weights[used], posed)
    return dict(vertices=vertices, normals=normals, uv=uv[used], faces=remap[faces],
                joints=joints[used], weights=weights[used], world=world, parents=parents,
                skin=skin["joints"], names=names, side=side)


def bake_pose(arm, name, flex_override=None, grip_offset=None, fit_contact=True, index_lift=None):
    side, world = arm["side"], arm["world"]
    labels = dict(zip(arm["skin"], arm["names"]))

    def bone(stem):
        return next(i for i, label in labels.items() if label.startswith(side + "_" + stem + "_"))

    wrist, point, middle, pink = [bone(s) for s in ("wrist", "point1", "middle1", "pink1")]
    origin = world[wrist, :3, 3]
    long = unit((world[point, :3, 3] + world[middle, :3, 3] + world[pink, :3, 3]) / 3 - origin)
    wide = world[point, :3, 3] - world[pink, :3, 3]
    wide = unit(wide - long * np.dot(wide, long))
    depth = unit(np.cross(wide, long))
    conversion = np.diag([-1., 1., -1.]) @ np.column_stack([depth, wide, long]).T
    assert np.linalg.det(conversion) > .999  # Proper rotation for BOTH native arms.
    scale = .0065  # Centimetre FBX fitted to legacy close-up palm.
    neutral = world.copy()
    neutral[:, :3, :3] = conversion @ world[:, :3, :3]
    neutral[:, :3, 3] = (world[:, :3, 3] - origin) @ conversion.T * scale
    vertices = (arm["vertices"] - origin) @ conversion.T * scale
    normals = arm["normals"] @ conversion.T
    target = neutral.copy()
    flex = {
        POSES[0]: {"point": (-46.266, 25.008, 40.757), "middle": (28, 52, 32), "ring": (32, 52, 30),
                   "pink": (34, 45, 26), "thumb": (22, 18, 14)},
        POSES[1]: {"point": (12.885, -4.258, 81.259), "middle": (20, 35, 20), "ring": (24, 35, 20),
                   "pink": (28, 35, 18), "thumb": (18, 14, 12)},
        POSES[2]: {"point": (0, 3, 3), "middle": (2, 5, 3), "ring": (3, 5, 3),
                   "pink": (4, 6, 4), "thumb": (0, 3, 3)},
        POSES[3]: {"point": (41.201, 24.124, 20.623), "middle": (40.276, 13.177, 38.450),
                   "ring": (34.640, 4.156, 4.838), "pink": (28.183, -32.273, 42.116),
                   "thumb": (54.680, -35.255, -19.076)},
    }[name]
    if flex_override is not None:
        flex.update(flex_override)
    curl_axis = np.array([0., 1. if side == "R" else -1., 0.])
    # Parent indices are topological in this source; check rather than assume.
    assert all(p < i for i, p in enumerate(arm["parents"]) if p >= 0)
    for node in range(len(world)):
        parent = int(arm["parents"][node])
        if node == wrist:
            target[node] = neutral[node]
        elif labels.get(node, "").startswith(side + "_"):
            local = np.linalg.inv(neutral[parent]) @ neutral[node]
            label = labels[node].split("_")[1]
            if name in POSES[:2] and label in ("point1", "middle1", "palm"):
                # Fit the native long palm to the legacy wrist-to-knuckle spacing without
                # shortening phalanges or folding the trigger finger into an artificial hook.
                setback = .014 if name == POSES[0] else .020
                local[:3, 3] += neutral[parent, :3, :3].T @ [0., 0., setback]
            for finger, angles in flex.items():
                if label.startswith(finger) and label[-1] in "123":
                    local[:3, :3] = local[:3, :3] @ rotation(
                        neutral[node, :3, :3].T @ (curl_axis * (-1 if finger == "thumb" else 1)),
                        angles[int(label[-1]) - 1])
            if name in POSES[:2] and label == "point1":
                # Lift the shutter/trigger finger, rather than translating the grip palm.
                lift = index_lift if index_lift is not None else (95.950 if name == POSES[1] else 27.842)
                local[:3, :3] = local[:3, :3] @ rotation(neutral[node, :3, :3].T @ [1., 0., 0.], lift)
            target[node] = target[parent] @ local
    # Bend and shorten sleeves behind wrist, not across the player's sight line.
    elbow, upper = bone("elbow"), bone("arm")
    sign = 1 if side == "R" else -1
    target[elbow, :3, 3] = [sign * .004, -.028, .104]
    target[upper, :3, 3] = [sign * .010, -.046, .158]
    for node, child in ((elbow, wrist), (upper, elbow)):
        target[node, :3, :3] = align(neutral[child, :3, 3] - neutral[node, :3, 3],
            target[child, :3, 3] - target[node, :3, 3]) @ neutral[node, :3, :3]
    matrices = target[arm["skin"]] @ np.linalg.inv(neutral[arm["skin"]])
    vertices, normals = lbs(vertices, normals, arm["joints"], arm["weights"], matrices)
    # Register palm, not bounds centre or shoulder, to the original grip.
    palm_local = (neutral[middle, :3, 3] + neutral[wrist, :3, 3]) * .44
    pose_rotation = np.eye(3)
    if name == POSES[0]:
        offset = PALMS[name] - palm_local
    elif name == POSES[1]:
        pose_rotation = rotation([0, 0, 1], -8)
        offset = PALMS[name] - pose_rotation @ palm_local
    elif name == POSES[2]:
        pose_rotation = rotation([0, 0, 1], -12) @ rotation([1, 0, 0], -8)
        offset = np.array([-.022, -.100, .015]) - pose_rotation @ palm_local
    else:
        # glTFast X reflection + runtime yaw180 = (x,y,-z): this matches Unity
        # handle pitch -65 exactly, and does not pitch the grenade mesh twice.
        pose_rotation = rotation([1, 0, 0], -25)
        canonical_wrist = np.array([-.0368392, -.047, .0262570])
        if grip_offset is not None:
            canonical_wrist += grip_offset
        canonical_handle = np.array([0., -.047, -.026])
        offset = np.array([0., .027, -.038]) + pose_rotation @ (canonical_wrist - canonical_handle)
    vertices = vertices @ pose_rotation.T + offset
    normals = unit(normals @ pose_rotation.T)
    if name == POSES[3] and fit_contact:
        # Contact-fit the already-articulated LBS mesh by at most three millimetres.
        # The 18 mm handle stays outside the skin; sleeves and UV topology are untouched.
        axis = pose_rotation @ np.array([0., 1., 0.])
        q = vertices - [0., .027, -.038]
        along = q @ axis
        radial = q - np.outer(along, axis)
        radius = np.linalg.norm(radial, axis=1)
        contact = (radius < .0190) & (along > -.096) & (along < .148)
        if contact.any():
            assert np.max(.0190-radius[contact]) < .004, "Articulation must solve grip before contact fitting."
            direction = unit(radial[contact])
            vertices[contact] += direction * (.0190-radius[contact, None])
            # Jacobian of radial projection: retain a tiny radial derivative for stable normals.
            r = radius[contact]
            jac = (.0190/r)[:, None, None] * (np.eye(3)-np.outer(axis, axis)) + np.outer(axis, axis)
            jac += (.05-.0190/r)[:, None, None] * direction[:, :, None] * direction[:, None, :]
            normals[contact] = unit(np.einsum("nji,nj->ni", np.linalg.inv(jac), normals[contact]))
    return vertices, normals, arm["uv"], arm["faces"]


def tangents(vertices, normals, uv, faces):
    p, t = vertices[faces], uv[faces]
    e1, e2 = p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]
    d1, d2 = t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]
    det = d1[:, 0] * d2[:, 1] - d1[:, 1] * d2[:, 0]
    r = np.divide(1., det, out=np.zeros_like(det), where=np.abs(det) > 1e-10)
    s = (e1 * d2[:, 1, None] - e2 * d1[:, 1, None]) * r[:, None]
    b = (e2 * d1[:, 0, None] - e1 * d2[:, 0, None]) * r[:, None]
    ts, bs = np.zeros_like(vertices), np.zeros_like(vertices)
    for corner in range(3):
        np.add.at(ts, faces[:, corner], s)
        np.add.at(bs, faces[:, corner], b)
    ts -= normals * np.sum(ts * normals, axis=1, keepdims=True)
    bad = np.linalg.norm(ts, axis=1) < 1e-8
    ts[bad] = np.cross(normals[bad], np.eye(3)[np.argmin(np.abs(normals[bad]), axis=1)])
    ts = unit(ts)
    handed = np.where(np.sum(np.cross(normals, ts) * bs, axis=1) < 0, -1, 1)
    return np.column_stack([ts, handed]).astype(np.float32)


def textures(g, data, builder):
    source, = g["materials"]
    pbr = source["pbrMetallicRoughness"]
    refs = {"basecolor": pbr["baseColorTexture"]["index"], "normal": source["normalTexture"]["index"],
            "orm": pbr["metallicRoughnessTexture"]["index"]}
    assert source["occlusionTexture"]["index"] == refs["orm"], "Source AO is not packed ORM."
    os.makedirs(TEXTURES, exist_ok=True)
    embedded = {}
    for role, texture in refs.items():
        image = g["images"][g["textures"][texture]["source"]]
        view = g["bufferViews"][image["bufferView"]]
        raw = data[view.get("byteOffset", 0):view.get("byteOffset", 0) + view["byteLength"]]
        im = Image.open(io.BytesIO(raw)).convert("RGB").resize((1024, 1024), Image.Resampling.LANCZOS)
        if role == "normal":
            # Renormalize resized tangent-space vectors; never flip green.
            vectors = np.asarray(im, dtype=np.float64) / 127.5 - 1
            vectors /= np.maximum(np.linalg.norm(vectors, axis=2, keepdims=True), 1e-6)
            im = Image.fromarray(np.clip(np.rint((vectors + 1) * 127.5), 0, 255).astype(np.uint8))
        im.save(os.path.join(TEXTURES, "ExtPlayerArms_" + role + ".png"), optimize=True)
        preview = io.BytesIO()
        im.resize((256, 256), Image.Resampling.LANCZOS).save(preview, format="PNG", optimize=True)
        embedded[role] = builder.add_image_bytes(preview.getvalue())
    return builder.add_material_dict({"name": "ExtPlayerArms", "pbrMetallicRoughness": {
        "baseColorTexture": {"index": embedded["basecolor"]}, "baseColorFactor": pbr.get("baseColorFactor", [1, 1, 1, 1]),
        "metallicRoughnessTexture": {"index": embedded["orm"]}, "metallicFactor": pbr.get("metallicFactor", 0),
        "roughnessFactor": pbr.get("roughnessFactor", 1)},
        "normalTexture": {"index": embedded["normal"], "scale": source["normalTexture"].get("scale", 1)},
        "occlusionTexture": {"index": embedded["orm"], "strength": source["occlusionTexture"].get("strength", 1)}})


def verify():
    with open(OUTPUTS[0], "rb") as a, open(OUTPUTS[1], "rb") as b:
        assert a.read() == b.read()
    g, data = read_glb(OUTPUTS[0])
    assert len(g["meshes"]) == 4 and [m["name"] for m in g["materials"]] == ["ExtPlayerArms"]
    assert not g.get("skins") and not g.get("animations")
    total, result = 0, {}
    for name in POSES:
        node, = [n for n in g["nodes"] if n["name"] == name]
        primitive, = g["meshes"][node["mesh"]]["primitives"]
        arrays = {k: accessor(g, data, v) for k, v in primitive["attributes"].items()}
        v, n, uv, tan = [arrays[k] for k in ("POSITION", "NORMAL", "TEXCOORD_0", "TANGENT")]
        assert all(np.all(np.isfinite(a)) for a in arrays.values())
        assert len(v) == len(n) == len(uv) == len(tan) == 2123
        assert np.allclose(np.linalg.norm(n, axis=1), 1, atol=1e-5)
        assert np.allclose(np.linalg.norm(tan[:, :3], axis=1), 1, atol=1e-5)
        assert np.max(np.abs((n * tan[:, :3]).sum(1))) < 1e-5
        assert uv.min() >= 0 and uv.max() <= 1
        indices = accessor(g, data, primitive["indices"])
        assert indices.max() < len(v) and len(indices) == 10860
        faces = v[indices.reshape(-1, 3)]
        assert np.all(np.linalg.norm(np.cross(faces[:, 1]-faces[:, 0], faces[:, 2]-faces[:, 0]), axis=1) > 1e-12)
        lo, hi = v.min(0), v.max(0)
        assert np.all(hi-lo > .025) and np.max(hi-lo) < .38
        assert hi[2] > .12 and lo[2] < .025, "Forearm must extend back along +Z."
        if name in OLD_BOUNDS:
            old_lo, old_hi = np.array(OLD_BOUNDS[name])
            assert np.max(np.abs(lo-old_lo)) < .12 and np.max(np.abs(hi-old_hi)) < .12
        result[name] = dict(min=lo.tolist(), max=hi.tolist(), vertices=len(v), triangles=len(indices)//3)
        total += len(indices)//3
    right = next(n for n in g["nodes"] if n["name"] == POSES[0])
    assert {g["nodes"][i]["name"] for i in right["children"]} == set(POSES[2:])
    for name in POSES[2:]:
        assert next(n for n in g["nodes"] if n["name"] == name)["scale"] == [TEMPLATE_SCALE]*3
    pngs = {}
    for role in ("basecolor", "normal", "orm"):
        path = os.path.join(TEXTURES, "ExtPlayerArms_" + role + ".png")
        with Image.open(path) as im:
            im.verify()
        with Image.open(path) as im:
            assert im.size == (1024, 1024) and im.mode == "RGB"
        pngs[os.path.basename(path)] = os.path.getsize(path)
    assert total == 14480
    # Independent grip checks on re-read float32 output, not the in-memory mesh.
    source_g, source_data = read_glb(SOURCE)
    right_arm = source_arm(source_g, source_data, "R")
    point4 = next(i for i in right_arm["skin"] if source_g["nodes"][i]["name"].startswith("R_point4_"))
    finger_joints = np.array([label.startswith("R_point") for label in right_arm["names"]])
    finger_weight = (right_arm["weights"]*finger_joints[right_arm["joints"]]).sum(1)
    candidates = np.flatnonzero(finger_weight > .6)
    near_tip = candidates[np.argsort(np.linalg.norm(right_arm["vertices"][candidates] -
        right_arm["world"][point4, :3, 3], axis=1))[:8]]
    grip_checks = {}
    for name, target in zip(POSES[:2], ([.005, -.017, -.056], [.044, .064, -.024])):
        node = next(n for n in g["nodes"] if n["name"] == name)
        primitive = g["meshes"][node["mesh"]]["primitives"][0]
        v = accessor(g, data, primitive["attributes"]["POSITION"])
        tip = v[near_tip].mean(0)
        error = float(np.linalg.norm(tip-target))
        assert error < .0001, "Legacy trigger/shutter fingertip registration failed."
        grip_checks[name] = dict(index_tip=tip.tolist(), target=target, error_mm=error*1000)
    grenade = next(n for n in g["nodes"] if n["name"] == POSES[3])
    v = accessor(g, data, g["meshes"][grenade["mesh"]]["primitives"][0]["attributes"]["POSITION"])
    axis = rotation([1, 0, 0], -25) @ [0., 1., 0.]
    assert np.allclose(np.diag([1., 1., -1.]) @ axis, rotation([1, 0, 0], -65) @ [0., 0., 1.])
    q = v-[0., .027, -.038]
    along = q @ axis
    radius = np.linalg.norm(q-np.outer(along, axis), axis=1)
    grip = (along > -.09599) & (along < .14799)
    assert radius[grip].min() >= .01899, "Skin intersects the 18 mm grenade handle."
    # A vertex-only test misses the chord cutting across the cylindrical handle.
    # For triangles inside the handle's axial span, test the exact projected edge
    # minimum and whether the axis projects inside a face, not just sample points.
    indices = accessor(g, data, g["meshes"][grenade["mesh"]]["primitives"][0]["indices"]).reshape(-1, 3)
    in_span = ((along[indices] > -.096) & (along[indices] < .148)).all(1)
    plane = q @ np.column_stack([[1., 0., 0.], np.cross(axis, [1., 0., 0.])])
    triangles = plane[indices[in_span]]
    edges = np.roll(triangles, -1, axis=1)-triangles
    denominator = np.sum(edges*edges, axis=2)
    fraction = np.divide(-np.sum(triangles*edges, axis=2), denominator,
                        out=np.zeros_like(denominator), where=denominator > 1e-16).clip(0, 1)
    edge_radius = np.linalg.norm(triangles+fraction[:, :, None]*edges, axis=2).min(1)
    cross = edges[:, :, 1]*triangles[:, :, 0]-edges[:, :, 0]*triangles[:, :, 1]
    axis_inside = (cross >= 0).all(1) | (cross <= 0).all(1)
    assert not axis_inside.any() and edge_radius.min() >= .018, "A triangle cuts into the handle."
    grip_checks[POSES[3]] = dict(handle_pitch_unity=-65,
        minimum_skin_vertex_radius_mm=float(radius[grip].min()*1000),
        minimum_in_span_triangle_radius_mm=float(edge_radius.min()*1000))
    print(json.dumps(dict(poses=result, triangles=total, grip_checks=grip_checks,
        glb_bytes={os.path.relpath(p, BASE): os.path.getsize(p) for p in OUTPUTS}, png_bytes=pngs, old_bounds=OLD_BOUNDS), indent=2))


def preview(contacts=False):
    """Offline textured orthographic rasterizer, raw PNG stdout, no file writes."""
    g, data = read_glb(OUTPUTS[0])
    albedo = np.asarray(Image.open(os.path.join(TEXTURES, "ExtPlayerArms_basecolor.png")))
    size = 440
    sheet = Image.new("RGB", (size*4, size*2), (23, 29, 34))
    light = unit([.4, .8, .7])
    for column, name in enumerate(POSES):
        node = next(n for n in g["nodes"] if n["name"] == name)
        prim = g["meshes"][node["mesh"]]["primitives"][0]
        pos = accessor(g, data, prim["attributes"]["POSITION"])
        norm = accessor(g, data, prim["attributes"]["NORMAL"])
        uv = accessor(g, data, prim["attributes"]["TEXCOORD_0"])
        faces = accessor(g, data, prim["indices"]).reshape(-1, 3)
        arm_vertex_count = len(pos)
        if contacts and name != POSES[2]:
            contact = MeshData()
            if name == POSES[3]:
                axis = rotation([1, 0, 0], -25) @ np.array([0., 1., 0.])
                contact.add_cylinder(0, .026, 0, .018, .018, .244, segs=24)
                contact.add_cylinder(0, .210, 0, .043, .043, .090, segs=24)
                r = align([0, 1, 0], axis)
                contact_pos = np.array(contact.pos) @ r.T + [0., .027, -.038]
                contact_norm = np.array(contact.nrm) @ r.T
            else:
                if name == POSES[0]:
                    contact.add_box(0, -.045, .006, .038, .106, .048)
                    contact.add_box(0, .042, -.100, .046, .056, .24)
                else:
                    contact.add_box(0, .010, -.025, .148, .084, .040)
                contact_pos, contact_norm = np.array(contact.pos), np.array(contact.nrm)
            pos = np.vstack([pos, contact_pos])
            norm = np.vstack([norm, contact_norm])
            uv = np.vstack([uv, np.zeros((len(contact_pos), 2))])
            faces = np.vstack([faces, np.array(contact.idx).reshape(-1, 3)+arm_vertex_count])
        for row, camera in enumerate(([.8, .3, -.7], [-.8, .35, -.6])):
            back = unit(camera)
            right = unit(np.cross([0, 1, 0], back))
            up = unit(np.cross(back, right))
            projected = pos @ np.column_stack([right, up, back])
            scale = (size-65) / max(np.ptp(projected[:arm_vertex_count, :2], axis=0))
            projected[:, :2] = (projected[:, :2] - (projected[:arm_vertex_count, :2].min(0)+projected[:arm_vertex_count, :2].max(0))/2)*scale
            projected[:, 0] += size/2
            projected[:, 1] = size/2 - projected[:, 1]
            pixels = np.full((size, size, 3), [23, 29, 34], dtype=np.uint8)
            depth = np.full((size, size), -np.inf)
            for face in faces:
                p = projected[face]
                x0, y0 = np.maximum(np.floor(p[:, :2].min(0)).astype(int), 0)
                x1, y1 = np.minimum(np.ceil(p[:, :2].max(0)).astype(int), size-1)
                if x1 < x0 or y1 < y0:
                    continue
                xx, yy = np.meshgrid(np.arange(x0, x1+1)+.5, np.arange(y0, y1+1)+.5)
                denom = (p[1, 1]-p[2, 1])*(p[0, 0]-p[2, 0]) + (p[2, 0]-p[1, 0])*(p[0, 1]-p[2, 1])
                if abs(denom) < 1e-8:
                    continue
                a = ((p[1, 1]-p[2, 1])*(xx-p[2, 0])+(p[2, 0]-p[1, 0])*(yy-p[2, 1]))/denom
                b = ((p[2, 1]-p[0, 1])*(xx-p[2, 0])+(p[0, 0]-p[2, 0])*(yy-p[2, 1]))/denom
                bary = np.stack([a, b, 1-a-b], axis=-1)
                z = bary @ p[:, 2]
                current = depth[y0:y1+1, x0:x1+1]
                valid = (bary.min(2) >= 0) & (z > current)
                if not valid.any():
                    continue
                current[valid] = z[valid]
                tex = bary @ uv[face]
                # glTF UV origin is upper-left: keep native UVs/images unchanged.
                tx = np.clip((tex[:, :, 0]*albedo.shape[1]).astype(int), 0, albedo.shape[1]-1)
                ty = np.clip((tex[:, :, 1]*albedo.shape[0]).astype(int), 0, albedo.shape[0]-1)
                shade = .43 + .57*np.maximum(0, (bary @ norm[face]) @ light)
                rgb = albedo[ty, tx].astype(float) if face[0] < arm_vertex_count else np.array([138., 91., 46.])
                color = np.clip(rgb*shade[:, :, None], 0, 255).astype(np.uint8)
                pixels[y0:y1+1, x0:x1+1][valid] = color[valid]
            im = Image.fromarray(pixels)
            ImageDraw.Draw(im).text((12, 12), name + (" / back" if row == 0 else " / palm"), fill=(220, 225, 228))
            sheet.paste(im, (size*column, size*row))
    sheet.save(sys.stdout.buffer, format="PNG")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--verify-only", action="store_true")
    parser.add_argument("--preview", action="store_true")
    parser.add_argument("--preview-contact", action="store_true")
    args = parser.parse_args()
    if args.preview or args.preview_contact:
        preview(args.preview_contact)
        return
    if not args.verify_only:
        g, data = read_glb(SOURCE)
        builder = GLBBuilder()
        material = textures(g, data, builder)
        arms = {side: source_arm(g, data, side) for side in ("R", "L")}
        nodes = []
        for name in POSES:
            vertices, normals, uv, faces = bake_pose(arms["R" if name.startswith("Right") else "L"], name)
            mesh = MeshData()
            mesh.add_raw(vertices.tolist(), normals.tolist(), uv.tolist(), faces.ravel().tolist())
            mi = builder.add_mesh(name, [(mesh, material)])
            builder.meshes[mi]["primitives"][0]["attributes"]["TANGENT"] = builder._add_accessor(
                tangents(vertices, normals, uv, faces), 5126, "VEC4", target=34962)
            nodes.append(builder.add_node(name, mesh=mi, is_root=False,
                scale=[TEMPLATE_SCALE]*3 if name.startswith("Left") else None))
        builder.nodes[nodes[0]]["children"] = nodes[2:]
        builder.add_node("PlayerHands_Root", children=nodes[:2])
        for path in OUTPUTS:
            builder.save(path)
    verify()


if __name__ == "__main__":
    main()
