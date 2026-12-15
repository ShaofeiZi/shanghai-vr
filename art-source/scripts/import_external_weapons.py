#!/usr/bin/env python3
"""Import six static weapon GLBs, using the project's GLBBuilder conventions.

Run with the project's numpy/Pillow/scipy Python (PYTHONDONTWRITEBYTECODE=1).
Only the two weapons-kit.glb files and ExtWep_*.png textures are written. The
coordinator-owned external_weapons_meta.json manifest is printed as JSON instead
of written: its path is deliberately outside this worker's file ownership.

Positions are authored in controller-local Unity metres, then X-reflected for
glTFast 6.8.0. Z is NOT negated and no extra 180-degree runtime yaw is required.
"""
import argparse
import heapq
import io
import json
import math
from pathlib import Path
import shutil
import struct

import numpy as np
from PIL import Image
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components

from gltf_builder import GLBBuilder, MeshData


BASE = Path(__file__).resolve().parents[2]
SOURCE = BASE / "art-source/external_weapons"
WEB = BASE / "assets/models/items/weapons-kit.glb"
UNITY = BASE / "unity-project/Assets/ShanghaiVR/Models/items/weapons-kit.glb"
TEXTURES = BASE / "unity-project/Assets/ShanghaiVR/Textures/items/ext"
REFLECT_X = np.diag([-1., 1., 1.])
YAW_180 = np.diag([-1., 1., -1.])
X_TO_FORWARD = np.array([[0., 0., 1.], [0., 1., 0.], [-1., 0., 0.]])
WEAPONS = (
    ("mauser_c96", "Pistol", .31, (0., .052, .275)),
    ("kar98k", "Rifle", 1.10, (0., .045, .77)),
    ("lmg_topmag", "MachineGun", 1.13, (0., .055, .83)),
    ("bazooka", "Rocket", 1.30, (0., .07, .86)),
    ("maxim_hmg", "HeavyGun", 1.05, (0., .06, .85)),
    ("m24_grenade", "Grenade", .37, (0., .03, .26)),
)


def read_glb(path):
    """Same JSON/BIN convention as import_external_chars, with header checks."""
    data = Path(path).read_bytes()
    magic, version, length = struct.unpack_from("<III", data)
    if (magic, version, length) != (0x46546C67, 2, len(data)):
        raise ValueError(f"Invalid GLB header: {path}")
    chunks = {}
    cursor = 12
    while cursor < len(data):
        size, kind = struct.unpack_from("<II", data, cursor)
        cursor += 8
        if size % 4 or cursor + size > len(data) or kind in chunks:
            raise ValueError(f"Invalid GLB chunk: {path}")
        chunks[kind] = data[cursor:cursor + size]
        cursor += size
    g = json.loads(chunks[0x4E4F534A])
    b = chunks.get(0x004E4942, b"")
    if len(g.get("buffers", [])) != 1 or g["buffers"][0]["byteLength"] > len(b):
        raise ValueError("Expected one embedded GLB buffer")
    return g, b


def read_accessor(g, b, index):
    acc = g["accessors"][index]
    count = acc["count"]
    comps = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}[acc["type"]]
    dtype = np.dtype({5120: "i1", 5121: "u1", 5122: "<i2", 5123: "<u2",
                      5125: "<u4", 5126: "<f4"}[acc["componentType"]])
    arr = np.zeros((count, comps), dtype=dtype)
    if "bufferView" in acc:
        bv = g["bufferViews"][acc["bufferView"]]
        offset = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
        stride = bv.get("byteStride", dtype.itemsize * comps)
        if offset + max(0, count - 1) * stride + dtype.itemsize * comps > bv.get("byteOffset", 0) + bv["byteLength"]:
            raise ValueError("Accessor exceeds its buffer view")
        arr = np.ndarray((count, comps), dtype=dtype, buffer=b, offset=offset,
                         strides=(stride, dtype.itemsize)).copy()
    if "sparse" in acc:
        sparse = acc["sparse"]
        si = sparse["indices"]
        view = g["bufferViews"][si["bufferView"]]
        sd = {5121: "u1", 5123: "<u2", 5125: "<u4"}[si["componentType"]]
        ids = np.frombuffer(b, dtype=sd, count=sparse["count"],
                            offset=view.get("byteOffset", 0) + si.get("byteOffset", 0))
        sv = sparse["values"]
        view = g["bufferViews"][sv["bufferView"]]
        values = np.frombuffer(b, dtype=dtype, count=sparse["count"] * comps,
                               offset=view.get("byteOffset", 0) + sv.get("byteOffset", 0))
        arr[ids] = values.reshape(-1, comps)
    if acc.get("normalized") and dtype.kind in "iu":
        arr = arr.astype(np.float64) / np.iinfo(dtype).max
        if dtype.kind == "i":
            arr = np.maximum(arr, -1.)
    return arr[:, 0] if comps == 1 else arr


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-15)


def node_local_matrix(node):
    # glTF matrices are column-major, exactly as in import_external_chars.py.
    if "matrix" in node:
        return np.array(node["matrix"], dtype=np.float64).reshape(4, 4).T
    x, y, z, w = node.get("rotation", [0., 0., 0., 1.])
    r = np.array([[1-2*(y*y+z*z), 2*(x*y-z*w), 2*(x*z+y*w)],
                  [2*(x*y+z*w), 1-2*(x*x+z*z), 2*(y*z-x*w)],
                  [2*(x*z-y*w), 2*(y*z+x*w), 1-2*(x*x+y*y)]])
    m = np.eye(4)
    m[:3, :3] = r * np.array(node.get("scale", [1., 1., 1.]))[None, :]
    m[:3, 3] = node.get("translation", [0., 0., 0.])
    return m


def primitives(g, b):
    result = []
    roots = g["scenes"][g.get("scene", 0)]["nodes"]

    def visit(index, parent, chain):
        if index in chain:
            raise ValueError("Cyclic glTF hierarchy")
        node = g["nodes"][index]
        world = parent @ node_local_matrix(node)
        if "skin" in node:
            raise ValueError("Static weapon import does not support skins")
        if "mesh" in node:
            print(f"  node {node.get('name', index)} world={np.round(world, 5).tolist()}")
            for p in g["meshes"][node["mesh"]]["primitives"]:
                mi = p.get("material", -1)
                if g.get("materials", [])[mi].get("name", "").lower() == "holster":
                    print("    FILTER Holster (including bullets, cover and planks)")
                    continue
                material = g["materials"][mi]
                if material.get("alphaMode") == "BLEND" and material.get("pbrMetallicRoughness", {}).get("baseColorFactor", [1., 1., 1., 1.])[3] == 0:
                    print("    FILTER fully invisible zero-alpha spare geometry")
                    continue
                if p.get("mode", 4) != 4 or "KHR_draco_mesh_compression" in p.get("extensions", {}):
                    raise ValueError("Expected uncompressed triangle primitives")
                a = p["attributes"]
                pos = read_accessor(g, b, a["POSITION"]).astype(np.float64)
                pos = pos @ world[:3, :3].T + world[:3, 3]
                idx = (read_accessor(g, b, p["indices"]) if "indices" in p else np.arange(len(pos)))
                idx = idx.astype(np.int64).reshape(-1, 3)
                if np.linalg.det(world[:3, :3]) < 0:
                    idx = idx[:, [0, 2, 1]]
                if "NORMAL" in a:
                    nrm = unit(read_accessor(g, b, a["NORMAL"]) @ np.linalg.inv(world[:3, :3]))
                else:
                    nrm = np.zeros_like(pos)
                    f = pos[idx]
                    area = np.cross(f[:, 1]-f[:, 0], f[:, 2]-f[:, 0])
                    for corner in range(3):
                        np.add.at(nrm, idx[:, corner], area)
                    nrm = unit(nrm)
                uv = read_accessor(g, b, a["TEXCOORD_0"]).astype(np.float64)
                for role, info in texture_infos(g["materials"][mi]).items():
                    transform = info.get("extensions", {}).get("KHR_texture_transform", {})
                    if info.get("texCoord", 0) != 0 or transform:
                        raise ValueError(f"Unsupported differing UV set/transform: {role}")
                print(f"    material {mi} {g['materials'][mi].get('name')} tris={len(idx)} "
                      f"bounds={np.round([pos.min(0), pos.max(0)], 6).tolist()}")
                result.append({"pos": pos, "nrm": nrm, "uv": uv, "idx": idx,
                               "material": mi, "name": node.get("name", "Part"), "world": world})
        for child in node.get("children", []):
            visit(child, world, chain | {index})

    for root in roots:
        visit(root, np.eye(4), set())
    return result


def texture_infos(material):
    pbr = material.get("pbrMetallicRoughness", {})
    return {role: info for role, info in (
        ("basecolor", pbr.get("baseColorTexture")), ("normal", material.get("normalTexture")),
        ("orm", pbr.get("metallicRoughnessTexture")), ("occlusion", material.get("occlusionTexture"))) if info}


def load_texture(g, b, info, size, default):
    if not info:
        return np.broadcast_to(np.array(default, dtype=np.float64), (size, size, 3)).copy()
    tex = g["textures"][info["index"]]
    image = g["images"][tex["source"]]
    if "bufferView" not in image:
        raise ValueError("Expected embedded source image")
    view = g["bufferViews"][image["bufferView"]]
    offset = view.get("byteOffset", 0)
    with Image.open(io.BytesIO(b[offset:offset + view["byteLength"]])) as im:
        return np.asarray(im.convert("RGB").resize((size, size), Image.Resampling.LANCZOS),
                          dtype=np.float64) / 255.


def srgb_to_linear(c):
    return np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)


def linear_to_srgb(c):
    return np.where(c <= .0031308, c * 12.92, 1.055 * np.maximum(c, 0.) ** (1 / 2.4) - .055)


def pbr_images(g, b, mi, size):
    m = g["materials"][mi]
    pbr = m.get("pbrMetallicRoughness", {})
    # Visible weapons are opaque; zero-alpha spare geometry was filtered above.
    # Kar98k's emissive=1 authoring artifact must not make the weapon glow.
    base = load_texture(g, b, pbr.get("baseColorTexture"), size, (1., 1., 1.))
    factor = np.array(pbr.get("baseColorFactor", [1., 1., 1., 1.]))[:3]
    base = linear_to_srgb(srgb_to_linear(base) * factor)
    normal = load_texture(g, b, m.get("normalTexture"), size, (.5, .5, 1.))
    vector = normal * 2. - 1.
    vector[:, :, :2] *= m.get("normalTexture", {}).get("scale", 1.)
    normal = unit(vector) * .5 + .5
    orm = load_texture(g, b, pbr.get("metallicRoughnessTexture"), size, (1., 1., 1.))
    orm[:, :, 1] *= pbr.get("roughnessFactor", 1.)
    orm[:, :, 2] *= pbr.get("metallicFactor", 1.)
    ao = load_texture(g, b, m.get("occlusionTexture"), size, (1., 1., 1.))[:, :, 0]
    strength = m.get("occlusionTexture", {}).get("strength", 1.)
    orm[:, :, 0] = 1. - strength * (1. - ao)
    return {role: Image.fromarray(np.clip(np.rint(a * 255.), 0, 255).astype(np.uint8))
            for role, a in (("basecolor", base), ("normal", normal), ("orm", orm))}


def export_materials(g, b, builder, source_name, parts):
    if source_name == "kar98k":
        groups = [("Kar98k_Walnut", [1], 1024), ("Kar98k_Steel", [0, 2, 3, 4], 1024)]
    else:
        key = {"mauser_c96": "C96_Frame", "lmg_topmag": "TopMagLMG",
               "bazooka": "Bazooka", "maxim_hmg": "Maxim", "m24_grenade": "M24"}[source_name]
        groups = [(key, sorted({p["material"] for p in parts}), 1024)]
    mapping, manifest = {}, {}
    TEXTURES.mkdir(parents=True, exist_ok=True)
    for key, members, size in groups:
        name = "ExtWep_" + key
        side = math.ceil(math.sqrt(len(members)))
        tile = size // side
        # 4px at runtime and >=1px at 256px preview, with edge-replicated gutters.
        pad = max(4, size // 128) if side > 1 else 0
        canvases = {role: Image.new("RGB", (size, size)) for role in ("basecolor", "normal", "orm")}
        for ordinal, mi in enumerate(members):
            row, col = divmod(ordinal, side)
            images = pbr_images(g, b, mi, tile - pad * 2)
            for role, image in images.items():
                array = np.array(image)
                if pad:
                    array = np.pad(array, ((pad, pad), (pad, pad), (0, 0)), mode="edge")
                canvases[role].paste(Image.fromarray(array), (col * tile, row * tile))
            for p in parts:
                if p["material"] != mi:
                    continue
                if side > 1:
                    if p["uv"].min() < -.002 or p["uv"].max() > 1.002:
                        raise ValueError("Tiled UVs require an explicit atlas bake")
                    # GLBBuilder preserves glTF UVs; images and V both start at top.
                    p["uv"] = (np.clip(p["uv"], 0., 1.) * (tile - 2 * pad)
                               + np.array([col * tile + pad, row * tile + pad])) / size
        embedded = {}
        files = {}
        for role, image in canvases.items():
            filename = name + "_" + role + ".png"
            image.save(TEXTURES / filename, optimize=True)
            files[role] = filename
            preview = image.resize((256, 256), Image.Resampling.LANCZOS)
            if role == "normal":
                preview = Image.fromarray(np.rint((unit(np.array(preview, dtype=np.float64) / 127.5 - 1.)
                                                   * .5 + .5) * 255.).astype(np.uint8))
            buf = io.BytesIO()
            preview.save(buf, format="PNG", optimize=True)
            embedded[role] = builder.add_image_bytes(buf.getvalue(), "image/png")
        material = {"name": name, "doubleSided": any(g["materials"][mi].get("doubleSided", False) for mi in members),
            "pbrMetallicRoughness": {
            "baseColorFactor": [1., 1., 1., 1.], "baseColorTexture": {"index": embedded["basecolor"]},
            "metallicFactor": 1., "roughnessFactor": 1.,
            "metallicRoughnessTexture": {"index": embedded["orm"]}},
            "normalTexture": {"index": embedded["normal"]},
            "occlusionTexture": {"index": embedded["orm"], "strength": 1.}}
        out_mi = builder.add_material_dict(material)
        for mi in members:
            mapping[mi] = out_mi
        manifest[name] = files
    return mapping, manifest


def orient(parts, source_name, length, muzzle):
    if source_name == "maxim_hmg":
        # Undo the source's ~3.6-degree yaw / 1.9-degree roll, not just its bounds.
        source_rotation = parts[0]["world"][:3, :3]
        source_rotation = source_rotation / np.linalg.norm(source_rotation, axis=0)
        native_to_unity = np.array([[-1., 0., 0.], [0., 0., 1.], [0., 1., 0.]])
        rotation = native_to_unity @ source_rotation.T
    elif source_name == "kar98k":
        rotation = X_TO_FORWARD
    elif source_name == "bazooka":
        # Source +X is the open firing muzzle; -X is the flared rear backblast
        # vent beside the shoulder rest. Longest-axis PCA cannot distinguish it.
        rotation = YAW_180 @ X_TO_FORWARD
    else:
        rotation = YAW_180
    assert np.allclose(rotation @ rotation.T, np.eye(3), atol=1e-6)
    assert np.linalg.det(rotation) > .999
    for p in parts:
        p["pos"] = p["pos"] @ rotation.T
        p["nrm"] = unit(p["nrm"] @ rotation.T)
    all_pos = np.vstack([p["pos"] for p in parts])
    scale = length / np.ptp(all_pos[:, 2])
    # Register the physical muzzle's radial centre, never the overall bounds
    # centre (which is biased by stocks, sights, top magazines and pistol grips).
    if source_name == "maxim_hmg":
        tip_pos = np.vstack([p["pos"] for p in parts if p["name"].startswith("muzzle__")])
        tip = tip_pos[tip_pos[:, 2] >= tip_pos[:, 2].max() - .02]
    else:
        tip = all_pos[all_pos[:, 2] >= all_pos[:, 2].max() - np.ptp(all_pos[:, 2]) * .002]
    tip_center = (tip.min(0) + tip.max(0)) * .5
    tip_center[2] = all_pos[:, 2].max()
    if source_name == "m24_grenade":
        # Symmetric stick axis y=.03, z=-.11..+.26. Runtime applies -65 once.
        tip_center[:2] = (all_pos.min(0)[:2] + all_pos.max(0)[:2]) * .5
    offset = np.array(muzzle) - tip_center * scale
    for p in parts:
        p["pos"] = p["pos"] * scale + offset
    registration = {"rotation_to_unity": np.round(rotation, 9).tolist(), "scale": scale,
                    "offset_unity": offset.tolist(), "barrel_forward_unity": [0, 0, 1]}
    if source_name == "bazooka":
        registration["controller_grip_fit"] = register_rocket_grip(parts)
    return registration


def register_rocket_grip(parts):
    """Rigidly seat separate grip/trigger pieces on the straight launcher tube.

    The source's grip is 34cm ahead of our fixed palm anchor after muzzle/length
    registration. Move the existing sculpted components, not the barrel or UVs;
    move the separate shoulder rest behind the new grip to preserve ergonomics.
    """
    if len(parts) != 1:
        raise ValueError("Unexpected launcher primitive layout")
    p = parts[0]
    _, geo = np.unique(np.round(p["pos"], 7), axis=0, return_inverse=True)
    indices = geo[p["idx"]]
    edges = np.vstack([indices[:, [0, 1]], indices[:, [1, 2]], indices[:, [2, 0]]])
    graph = coo_matrix((np.ones(len(edges)), (edges[:, 0], edges[:, 1])),
                       shape=(geo.max()+1, geo.max()+1))
    _, component = connected_components(graph, directed=False)
    labels = component[geo]
    bounds = {label: (p["pos"][labels == label].min(0), p["pos"][labels == label].max(0))
              for label in np.unique(labels)}
    grips = [(label, lo, hi) for label, (lo, hi) in bounds.items()
             if lo[1]<-.045 and hi[1]>.02 and hi[2]-lo[2]<.10 and lo[2]>.20]
    if len(grips) != 1:
        raise ValueError("Cannot uniquely locate launcher pistol grip")
    grip, lo, hi = grips[0]
    delta = -.01-(lo[2]+hi[2])*.5
    moved = []
    for label, (low, high) in bounds.items():
        if high[1]<.05 and high[2]>.28 and low[1]<.04:
            p["pos"][labels == label, 2] += delta
            moved.append(int(label))
        elif low[1]<-.07 and high[2]<lo[2] and high[2]-low[2]>.1:
            p["pos"][labels == label, 2] += -.20-(low[2]+high[2])*.5
    assert grip in moved
    print(f"  Launcher sculpted grip/trigger components moved {delta:.6f}m along tube; palm z=-.01")
    return {"grip_trigger_translation_z": delta, "palm_unity": [0., -.04, -.01],
            "shoulder_rest_center_z": -.20}


def closest_surface(points, triangles):
    """Exact nearest triangle/barycentrics, bounded-memory chunks (no KD approximation)."""
    a, b, c = triangles[:, 0], triangles[:, 1], triangles[:, 2]
    ab, ac = b-a, c-a
    d00, d01, d11 = np.sum(ab*ab, axis=1), np.sum(ab*ac, axis=1), np.sum(ac*ac, axis=1)
    denominator = d00*d11-d01*d01
    denominator = np.maximum(denominator, 1e-30)
    out_ids, out_bary, out_distance = [], [], []
    for start in range(0, len(points), 32):
        q = points[start:start+32, None, :]-a
        d20, d21 = np.sum(q*ab, axis=2), np.sum(q*ac, axis=2)
        v = (d11*d20-d01*d21)/denominator
        w = (d00*d21-d01*d20)/denominator
        bary = np.stack([1-v-w, v, w], axis=2)
        delta = q-v[:, :, None]*ab-w[:, :, None]*ac
        distance = np.sum(delta*delta, axis=2)
        distance[(v<0) | (w<0) | (v+w>1)] = np.inf
        for i, j in ((0, 1), (1, 2), (2, 0)):
            edge = triangles[:, j]-triangles[:, i]
            rel = points[start:start+32, None, :]-triangles[:, i]
            t = np.clip(np.sum(rel*edge, axis=2)/np.maximum(np.sum(edge*edge, axis=1), 1e-30), 0., 1.)
            edge_distance = np.sum((rel-t[:, :, None]*edge)**2, axis=2)
            better = edge_distance<distance
            distance[better] = edge_distance[better]
            edge_bary = np.zeros_like(bary)
            edge_bary[:, :, i], edge_bary[:, :, j] = 1-t, t
            bary[better] = edge_bary[better]
        ids = np.argmin(distance, axis=1)
        rows = np.arange(len(ids))
        out_ids.extend(ids)
        out_bary.extend(bary[rows, ids])
        out_distance.extend(np.sqrt(distance[rows, ids]))
    return np.array(out_ids), np.array(out_bary), np.array(out_distance)


def decimate_part(p, target):
    """Deterministic quadric-error edge collapse with manifold link/flip checks.

    Position seams weld only for topology. Attribute islands stay separate, so
    UV seams and hard normals survive. Original extremal vertices are pinned.
    Only the one/two faces incident to a collapsed edge disappear, not arbitrary
    surface triangles. Existing open boundaries are constrained with quadrics.
    """
    pos, idx = p["pos"], p["idx"]
    if len(idx) <= target:
        return p
    _, first, geo = np.unique(np.round(pos, 8), axis=0, return_index=True, return_inverse=True)
    vertices = pos[first].copy()
    original_edges = np.vstack([idx[:, [0, 1]], idx[:, [1, 2]], idx[:, [2, 0]]])
    graph = coo_matrix((np.ones(len(original_edges)), (original_edges[:, 0], original_edges[:, 1])),
                       shape=(len(pos), len(pos)))
    _, island = connected_components(graph, directed=False)
    seams = [set() for _ in vertices]
    for vertex, label in zip(geo, island):
        seams[vertex].add(int(label))
    faces = geo[idx].copy()
    live = np.ones(len(faces), dtype=bool)
    adjacent = [set() for _ in vertices]
    for fi, face in enumerate(faces):
        for vertex in face:
            adjacent[vertex].add(fi)
    initial = vertices[faces]
    normals = unit(np.cross(initial[:, 1]-initial[:, 0], initial[:, 2]-initial[:, 0]))
    planes = np.column_stack([normals, -np.sum(normals*initial[:, 0], axis=1)])
    quadrics = np.zeros((len(vertices), 4, 4))
    fq = planes[:, :, None]*planes[:, None, :]
    for corner in range(3):
        np.add.at(quadrics, faces[:, corner], fq)
    pins = np.any((vertices == pos.min(0)) | (vertices == pos.max(0)), axis=1)
    edges = np.vstack([faces[:, [0, 1]], faces[:, [1, 2]], faces[:, [2, 0]]])
    edges, counts = np.unique(np.sort(edges, axis=1), axis=0, return_counts=True)
    for (a, b), count in zip(edges, counts):
        if count != 1:
            continue
        fi = next(iter(adjacent[a] & adjacent[b]))
        perpendicular = unit(np.cross(vertices[b]-vertices[a], normals[fi]))
        plane = np.r_[perpendicular, -np.dot(perpendicular, vertices[a])]
        q = np.outer(plane, plane)*100.
        quadrics[a] += q
        quadrics[b] += q
    versions = np.zeros(len(vertices), dtype=np.int64)
    parent = np.arange(len(vertices))
    heap = []

    def neighbours(vertex):
        return {int(v) for fi in adjacent[vertex] for v in faces[fi] if v != vertex}

    def schedule(a, b):
        if a > b:
            a, b = b, a
        if not adjacent[a] or not adjacent[b] or (pins[a] and pins[b]):
            return
        sa, sb = seams[a], seams[b]
        if not (sa <= sb or sb <= sa):
            return  # Cannot merge unrelated UV/hard-normal seam boundaries.
        q = quadrics[a]+quadrics[b]
        candidates = [vertices[a], vertices[b], (vertices[a]+vertices[b])*.5]
        if pins[a] or sa > sb:
            candidates = [vertices[a]]
        elif pins[b] or sb > sa:
            candidates = [vertices[b]]
        else:
            # Solve QEM ON the original edge, not an unconstrained point which
            # can overshoot thin parts and stretch across unrelated UV islands.
            delta = np.r_[vertices[b]-vertices[a], 0.]
            denominator = float(delta @ q @ delta)
            if denominator > 1e-20:
                t = np.clip(-float(delta @ q @ np.r_[vertices[a], 1.])/denominator, 0., 1.)
                candidates.append(vertices[a]+t*(vertices[b]-vertices[a]))
        costs = [float(np.r_[v, 1.] @ q @ np.r_[v, 1.]) for v in candidates]
        k = int(np.argmin(costs))
        heapq.heappush(heap, (max(0., costs[k]), a, b, int(versions[a]), int(versions[b]), tuple(candidates[k])))

    for a, b in edges:
        schedule(int(a), int(b))
    remaining = len(faces)
    while heap and remaining > target:
        _, a, b, va, vb, point = heapq.heappop(heap)
        if va != versions[a] or vb != versions[b] or not adjacent[a] or not adjacent[b]:
            continue
        edge_faces = adjacent[a] & adjacent[b]
        if len(edge_faces) not in (1, 2):
            continue
        na, nb = neighbours(a), neighbours(b)
        opposite = {int(v) for fi in edge_faces for v in faces[fi] if v not in (a, b)}
        if (na & nb) != opposite:
            continue  # Link condition: no non-manifold handles or new holes.
        affected = adjacent[a] | adjacent[b]
        surviving = sorted(affected-edge_faces)
        new_position = np.asarray(point)
        if surviving:
            original = vertices[faces[surviving]]
            proposed = original.copy()
            proposed[np.isin(faces[surviving], [a, b])] = new_position
            old = np.cross(original[:, 1]-original[:, 0], original[:, 2]-original[:, 0])
            new = np.cross(proposed[:, 1]-proposed[:, 0], proposed[:, 2]-proposed[:, 0])
            magnitude = np.linalg.norm(old, axis=1)*np.linalg.norm(new, axis=1)
            if (np.linalg.norm(new, axis=1)<1e-12).any() or (np.sum(old*new, axis=1)<magnitude*.25).any():
                continue
        changed = na | nb | {a, b}
        for fi in affected:
            for vertex in faces[fi]:
                adjacent[vertex].discard(fi)
        for fi in edge_faces:
            live[fi] = False
        remaining -= len(edge_faces)
        faces[surviving] = np.where(faces[surviving] == b, a, faces[surviving])
        for fi in surviving:
            for vertex in faces[fi]:
                adjacent[vertex].add(fi)
        vertices[a] = new_position
        quadrics[a] += quadrics[b]
        pins[a] |= pins[b]
        seams[a] |= seams[b]
        parent[b] = a
        for vertex in changed:
            versions[vertex] += 1
        # Neighbour topology changed: reschedule all its current edges, not
        # only edges touching a (previously invalid link conditions may clear).
        for vertex in sorted(changed):
            for other in sorted(neighbours(vertex)):
                if vertex < other or other not in changed:
                    schedule(vertex, other)
    for vertex in range(len(parent)):
        root = vertex
        while root != parent[root]:
            root = parent[root]
        parent[vertex] = root
    mapped_geo = parent[geo]
    # UV/hard-normal connected components refer to ORIGINAL attribute indices.
    keys, attributes = np.unique(np.column_stack([mapped_geo, island]), axis=0, return_inverse=True)
    nrm, uv = np.zeros((len(keys), 3)), np.zeros((len(keys), 2))
    out_pos = np.zeros((len(keys), 3))
    out_pos[attributes] = vertices[mapped_geo]
    out_idx = attributes[idx[live]]
    used, inverse = np.unique(out_idx, return_inverse=True)
    max_island_error = 0.
    island_distance = np.zeros(len(keys))
    # Project attributes back to their original surface/UV island. Averaging UVs
    # is WRONG for large coplanar QEM collapses: it stretches detailed markings.
    for label in np.unique(keys[used, 1]):
        out_vertices = used[keys[used, 1] == label]
        source_faces = idx[island[idx[:, 0]] == label]
        triangle, bary, distance = closest_surface(out_pos[out_vertices], pos[source_faces])
        corners = source_faces[triangle]
        uv[out_vertices] = np.sum(p["uv"][corners]*bary[:, :, None], axis=1)
        nrm[out_vertices] = np.sum(p["nrm"][corners]*bary[:, :, None], axis=1)
        island_distance[out_vertices] = distance
        max_island_error = max(max_island_error, float(distance.max()))
    triangle, bary, distance = closest_surface(out_pos[used], pos[idx])
    max_surface_error = float(distance.max())
    if max_surface_error > .002:
        raise ValueError(f"QEM source-surface deviation exceeds 2mm: {p['name']}")
    # Flat subdivided faces may collapse beyond a tiny original attribute
    # island without changing the surface. Re-project those vertices onto the
    # actual source face there instead of clamping UVs to an unrelated island.
    corners = idx[triangle]
    source_uv = np.sum(p["uv"][corners]*bary[:, :, None], axis=1)
    source_nrm = np.sum(p["nrm"][corners]*bary[:, :, None], axis=1)
    if max_island_error > .002:
        changed = island_distance[used] > np.maximum(.002, distance*4+1e-7)
        uv[used[changed]] = source_uv[changed]
        nrm[used[changed]] = source_nrm[changed]
    result = dict(p, pos=out_pos[used], nrm=unit(nrm[used]), uv=uv[used],
                  idx=inverse.reshape(-1, 3))
    result["max_displacement"] = float(np.linalg.norm(vertices[mapped_geo]-pos, axis=1).max())
    result["surface_error"] = max_surface_error
    print(f"  QEM {p['name']:24s} {len(idx):5d} -> {len(result['idx']):5d} triangles, "
          f"vertex travel={result['max_displacement']*1000:.3f}mm, "
          f"nearest-source-surface error={max_surface_error*1000:.3f}mm")
    return result


def simplify_maxim(parts):
    fixed = sum(len(p["idx"]) for p in parts if len(p["idx"])<500)
    large = sum(len(p["idx"]) for p in parts if len(p["idx"])>=500)
    ratio = (10000-fixed)/large
    result = [decimate_part(p, max(32, int(len(p["idx"])*ratio))) if len(p["idx"])>=500 else p
              for p in parts]
    count = sum(len(p["idx"]) for p in result)
    if not 8000 <= count <= 12000:
        raise ValueError(f"Maxim budget unmet ({count}); do not silently publish")
    print(f"  Maxim selected {count} triangles; max displacement "
          f"{max(p.get('max_displacement', 0.) for p in result)*1000:.3f}mm; nearest-source-surface error "
          f"{max(p.get('surface_error', 0.) for p in result)*1000:.3f}mm")
    return result


def tangents(pos, nrm, uv, idx):
    f, tex = pos[idx], uv[idx]
    e1, e2 = f[:, 1]-f[:, 0], f[:, 2]-f[:, 0]
    d1, d2 = tex[:, 1]-tex[:, 0], tex[:, 2]-tex[:, 0]
    determinant = d1[:, 0]*d2[:, 1]-d1[:, 1]*d2[:, 0]
    reciprocal = np.divide(1., determinant, out=np.zeros_like(determinant), where=np.abs(determinant)>1e-12)
    t = (e1*d2[:, 1, None]-e2*d1[:, 1, None])*reciprocal[:, None]
    b = (e2*d1[:, 0, None]-e1*d2[:, 0, None])*reciprocal[:, None]
    ts, bs = np.zeros_like(pos), np.zeros_like(pos)
    for corner in range(3):
        np.add.at(ts, idx[:, corner], t)
        np.add.at(bs, idx[:, corner], b)
    ts -= nrm * np.sum(ts*nrm, axis=1, keepdims=True)
    bad = np.linalg.norm(ts, axis=1) < 1e-10
    ts[bad] = np.cross(nrm[bad], np.eye(3)[np.argmin(np.abs(nrm[bad]), axis=1)])
    ts = unit(ts)
    handed = np.where(np.sum(np.cross(nrm, ts)*bs, axis=1)<0, -1., 1.)
    return np.column_stack([ts, handed]).astype(np.float32)


def add_weapon(builder, parts, mapping, name):
    grouped = {}
    for p in parts:
        material = mapping[p["material"]]
        md = grouped.setdefault(material, MeshData())
        nrm = p["nrm"].copy()
        nrm[np.linalg.norm(nrm, axis=1)<1e-8] = [0., 1., 0.]
        # Reflection changes winding; invert once here, glTFast inverts on import.
        md.add_raw(p["pos"] @ REFLECT_X, unit(nrm) @ REFLECT_X, p["uv"],
                   p["idx"][:, [0, 2, 1]].ravel())
    mesh = builder.add_mesh(name, [(md, material) for material, md in grouped.items()])
    for primitive in builder.meshes[mesh]["primitives"]:
        material = primitive["material"]
        md = grouped[material]
        tan = tangents(np.asarray(md.pos), unit(np.asarray(md.nrm)), np.asarray(md.uv),
                       np.asarray(md.idx).reshape(-1, 3))
        primitive["attributes"]["TANGENT"] = builder._add_accessor(tan, 5126, "VEC4", target=34962)
    builder.add_node(name, mesh=mesh)


def verify(path, manifest):
    g, b = read_glb(path)
    assert len(g["nodes"]) == len(WEAPONS)
    assert g["scenes"][0]["nodes"] == list(range(len(WEAPONS)))
    assert path.stat().st_size < 6_000_000, "Kit exceeds six MB"
    rows = []
    for node, (_, suffix, length, muzzle) in zip(g["nodes"], WEAPONS):
        assert node["name"] == "Weapon_"+suffix
        assert not any(key in node for key in ("matrix", "translation", "rotation", "scale"))
        positions, count = [], 0
        for p in g["meshes"][node["mesh"]]["primitives"]:
            a = p["attributes"]
            pos = read_accessor(g, b, a["POSITION"])
            nrm = read_accessor(g, b, a["NORMAL"])
            uv = read_accessor(g, b, a["TEXCOORD_0"])
            tan = read_accessor(g, b, a["TANGENT"])
            idx = read_accessor(g, b, p["indices"]).reshape(-1, 3)
            assert idx.min() >= 0 and idx.max() < len(pos)
            assert all(np.isfinite(v).all() for v in (pos, nrm, uv, tan))
            assert np.allclose(np.linalg.norm(nrm, axis=1), 1., atol=1e-5)
            assert np.allclose(np.linalg.norm(tan[:, :3], axis=1), 1., atol=1e-5)
            assert np.max(np.abs(np.sum(nrm*tan[:, :3], axis=1))) < 1e-5
            faces = pos.astype(np.float64)[idx]
            assert (np.linalg.norm(np.cross(faces[:, 1]-faces[:, 0], faces[:, 2]-faces[:, 0]), axis=1)>1e-12).all()
            positions.append(pos @ REFLECT_X)
            count += len(idx)
        pos = np.vstack(positions)
        bounds = [pos.min(0).tolist(), pos.max(0).tolist()]
        assert abs(np.ptp(pos[:, 2])-length)<1e-6
        assert abs(pos[:, 2].max()-muzzle[2])<1e-6
        if suffix == "HeavyGun":
            assert 8000 <= count <= 12000
        rows.append({"node": node["name"], "triangles": count, "unity_bounds": bounds,
                     "muzzle_unity": list(muzzle), "length_m": length})
    assert {m["name"] for m in g["materials"]} == set(manifest)
    for m in g["materials"]:
        assert "Holster" not in m["name"]
        for role, filename in manifest[m["name"]].items():
            with Image.open(TEXTURES/filename) as image:
                image.load()
                assert image.format == "PNG" and image.size in ((1024, 1024), (512, 512))
                assert image.mode == "RGB"
    for image in g["images"]:
        view = g["bufferViews"][image["bufferView"]]
        offset = view.get("byteOffset", 0)
        with Image.open(io.BytesIO(b[offset:offset+view["byteLength"]])) as im:
            im.load()
            assert im.size == (256, 256) and im.format == "PNG"
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--verify-only", action="store_true")
    args = parser.parse_args()
    builder, manifest, registrations = GLBBuilder(), {}, {}
    if args.verify_only:
        g, _ = read_glb(WEB)
        manifest = {m["name"]: {r: m["name"]+"_"+r+".png" for r in ("basecolor", "normal", "orm")}
                    for m in g["materials"]}
    else:
        for source_name, suffix, length, muzzle in WEAPONS:
            g, b = read_glb(SOURCE/(source_name+".glb"))
            print(f"\nSOURCE {source_name}: {len(g.get('materials', []))} materials, {len(g.get('images', []))} images")
            for m in g["materials"]:
                print("  PBR", m.get("name"), json.dumps(m, sort_keys=True))
            parts = primitives(g, b)
            registrations["Weapon_"+suffix] = orient(parts, source_name, length, muzzle)
            if suffix == "HeavyGun":
                parts = simplify_maxim(parts)
            mapping, exported = export_materials(g, b, builder, source_name, parts)
            manifest.update(exported)
            add_weapon(builder, parts, mapping, "Weapon_"+suffix)
        builder.save(str(WEB))
        UNITY.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(WEB, UNITY)
    rows = verify(WEB, manifest)
    assert WEB.read_bytes() == UNITY.read_bytes(), "Web/Unity kits differ"
    print("\nVERIFIED UNITY CONTROLLER-LOCAL BOUNDS (metres, +Z barrel, +Y sights)")
    for row in rows:
        print(f"{row['node']:20s} {row['triangles']:6d} tris  "
              f"min={np.round(row['unity_bounds'][0], 9).tolist()} "
              f"max={np.round(row['unity_bounds'][1], 9).tolist()}")
    print(f"\nKIT {WEB.stat().st_size:,} bytes; external PNGs:")
    for files in manifest.values():
        for filename in files.values():
            print(filename)
    print("\nMANIFEST_JSON (coordinator may save to art-source/external_weapons_meta.json)")
    print(json.dumps({"materials": manifest, "weapons": rows, "registration": registrations,
                      "texture_directory": str(TEXTURES.relative_to(BASE)),
                      "kit_bytes": WEB.stat().st_size, "coordinate_conversion": "x_gltf=-x_unity; y/z unchanged"},
                     indent=2, sort_keys=True))


if __name__ == "__main__":
    main()
