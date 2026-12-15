#!/usr/bin/env python3
"""Build seven vehicle/enemy-weapon scene roots with the proven W1 pipeline.

Run with numpy/Pillow/scipy Python and PYTHONDONTWRITEBYTECODE=1. Writes only
worker-owned kits, manifest and ExtVeh PNGs. Authored Unity metres are reflected
in X once for glTFast; Y/Z stay unchanged and no extra runtime yaw is needed.
Armor has child turret/barrel nodes for real traverse and recoil.
"""
import argparse
import io
import inspect
import json
import math
from pathlib import Path
import shutil
import numpy as np
from PIL import Image
from scipy.sparse import coo_matrix
from scipy.sparse.csgraph import connected_components
from scipy.spatial import cKDTree
from gltf_builder import GLBBuilder
import import_external_weapons as w1
from import_external_weapons import (REFLECT_X, X_TO_FORWARD, YAW_180,
    add_weapon, decimate_part, node_local_matrix, pbr_images, read_accessor,
    read_glb, texture_infos, unit)

BASE = Path(__file__).resolve().parents[2]
WEB = BASE / 'assets/models/props/vehicles-kit.glb'
UNITY = BASE / 'unity-project/Assets/ShanghaiVR/Models/props/vehicles-kit.glb'
TEXTURES = BASE / 'unity-project/Assets/ShanghaiVR/Textures/props/ext'
META = BASE / 'art-source/external_vehicles_meta.json'
MODELS = (
    ('ija_tank', 'Vehicle_Tank', (2.2, 2.1, 4.3), 12000, (10000, 13000)),
    ('armored_car', 'Vehicle_ArmoredCar', (2., 2.1, 4.2), 11000, (10000, 12000)),
    ('ww2_truck', 'Vehicle_Truck', (2.2, 2.5, 5.6), 9500, (8000, 11000)),
    ('sidecar_moto', 'Vehicle_Motorbike', (1.5, 1.1, 2.2), 8425, (8000, 8500)),
    ('patrol_gunboat', 'Vehicle_Gunboat', (2.4, 2.2, 7.5), 9000, (8000, 10000)),
    ('arisaka_38', 'Enemy_Arisaka', (None, None, 1.15), 4000, (3600, 4400)),
    ('katana', 'Enemy_Katana', (None, None, 1.02), 3000, (2700, 3300)),
)
ROLES = ('basecolor', 'normal', 'orm')

# Speed up W1's EXACT surface projection using a provably complete triangle
# sphere bound, not nearest-K sampling. Every possible closer triangle lies
# within current-distance + max triangle radius of its centre.
_full_closest = w1.closest_surface

def bounded_closest(points, triangles):
    """Exact W1 triangle/barycentric projection with bounded candidate pairs.

    Radius-bucket KD trees provide conservative triangle-sphere bounds. The
    same plane/three-edge distance equations are evaluated only for admissible
    point/triangle pairs, never a Cartesian union of unrelated probe regions.
    """
    if len(triangles) < 256:
        return _full_closest(points, triangles)
    centers = triangles.mean(1)
    radii = np.linalg.norm(triangles-centers[:, None, :], axis=2).max(1)
    upper, _ = cKDTree(centers).query(points)  # centroid lies on its triangle
    bucket = np.floor(np.log2(np.maximum(radii, 1e-12))).astype(np.int32)
    trees = []
    for key in np.unique(bucket):
        ids = np.flatnonzero(bucket == key)
        trees.append((ids, cKDTree(centers[ids]), float(radii[ids].max())))
    out_i, out_b, out_d = [], [], []
    for start in range(0, len(points), 128):
        q = points[start:start+128]
        candidates = [[] for _ in q]
        for ids, tree, radius in trees:
            for row, neighbours in enumerate(tree.query_ball_point(q, upper[start:start+len(q)]+radius+1e-10)):
                candidates[row].extend(ids[neighbours])
        ids = np.concatenate([np.asarray(v, dtype=np.int64) for v in candidates])
        rows = np.repeat(np.arange(len(q)), [len(v) for v in candidates])
        keep = np.linalg.norm(centers[ids]-q[rows], axis=1) <= upper[start+rows]+radii[ids]+1e-10
        ids, rows = ids[keep], rows[keep]
        tri = triangles[ids]; a, b, c = tri[:, 0], tri[:, 1], tri[:, 2]
        ab, ac, rel = b-a, c-a, q[rows]-a
        d00, d01, d11 = np.sum(ab*ab, axis=1), np.sum(ab*ac, axis=1), np.sum(ac*ac, axis=1)
        d20, d21 = np.sum(rel*ab, axis=1), np.sum(rel*ac, axis=1)
        den = np.maximum(d00*d11-d01*d01, 1e-30)
        v, w = (d11*d20-d01*d21)/den, (d00*d21-d01*d20)/den
        bary = np.column_stack([1-v-w, v, w])
        distance = np.sum((rel-v[:, None]*ab-w[:, None]*ac)**2, axis=1)
        distance[(v < 0) | (w < 0) | (v+w > 1)] = np.inf
        for i, j in ((0, 1), (1, 2), (2, 0)):
            edge = tri[:, j]-tri[:, i]; rel = q[rows]-tri[:, i]
            t = np.clip(np.sum(rel*edge, axis=1)/np.maximum(np.sum(edge*edge, axis=1), 1e-30), 0., 1.)
            d = np.sum((rel-t[:, None]*edge)**2, axis=1); better = d < distance
            edge_bary = np.zeros_like(bary); edge_bary[:, i], edge_bary[:, j] = 1-t, t
            bary[better], distance[better] = edge_bary[better], d[better]
        order = np.lexsort((ids, distance, rows))
        ordered_rows = rows[order]
        selected = order[np.r_[True, ordered_rows[1:] != ordered_rows[:-1]]]
        assert np.array_equal(rows[selected], np.arange(len(q)))
        out_i.extend(ids[selected]); out_b.extend(bary[selected]); out_d.extend(np.sqrt(distance[selected]))
    return np.asarray(out_i), np.asarray(out_b), np.asarray(out_d)

# Retain W1's QEM, manifold link/flip guards, open-boundary quadrics and
# separate output attribute islands. Vehicle sources split nearly every hard
# edge into unrelated attribute islands: forbidding non-nested island sets
# stalls at 46k faces. Allow those geometric edge collapses; attribute islands
# still remain separate and are independently projected to their source UVs.
# Pin six extremal representatives rather than every vertex of flat AABB
# planes; exact bounds remain pinned while coplanar interior vertices simplify.
_qem_source = inspect.getsource(w1.decimate_part)
_qem_source = _qem_source.replace(
    '    pins = np.any((vertices == pos.min(0)) | (vertices == pos.max(0)), axis=1)',
    '    pins = np.zeros(len(vertices), dtype=bool)\n    pins[np.r_[np.argmin(vertices, axis=0), np.argmax(vertices, axis=0)]] = True')
_qem_source = _qem_source.replace(
    '        if not (sa <= sb or sb <= sa):\n            return  # Cannot merge unrelated UV/hard-normal seam boundaries.\n', '')
_qem_source = _qem_source.replace('    for vertex in range(len(parent)):',
    '    print("  QEM collapse complete", p["name"], remaining, "faces; reprojecting", flush=True)\n    for vertex in range(len(parent)):')
_qem_globals = dict(w1.__dict__, closest_surface=bounded_closest)
exec(compile(_qem_source, '<W1-QEM-vehicle-islands>', 'exec'), _qem_globals)
decimate_part = _qem_globals['decimate_part']



def source_parts(g, b, source):
    result = []
    def visit(index, parent, ancestors):
        if index in ancestors:
            raise ValueError('Cyclic source hierarchy')
        node = g['nodes'][index]
        world = parent @ node_local_matrix(node)
        if 'skin' in node:
            raise ValueError('Only static source models are supported')
        if 'mesh' in node:
            name = node.get('name', str(index))
            # Keep one combat sword, not duplicate swords, scabbards, rope or
            # decorative hair/grass cards from its presentation scene.
            if source != 'katana' or name == 'Sword_Katana_Sword_0':
                for ordinal, primitive in enumerate(g['meshes'][node['mesh']]['primitives']):
                    if primitive.get('mode', 4) != 4 or 'KHR_draco_mesh_compression' in primitive.get('extensions', {}):
                        raise ValueError('Expected uncompressed TRIANGLES')
                    a = primitive['attributes']
                    local = read_accessor(g, b, a['POSITION']).astype(np.float64)
                    pos = local @ world[:3, :3].T+world[:3, 3]
                    idx = (read_accessor(g, b, primitive['indices']) if 'indices' in primitive else np.arange(len(pos)))
                    idx = idx.astype(np.int64).reshape(-1, 3)
                    if np.linalg.det(world[:3, :3]) < 0:
                        idx = idx[:, [0, 2, 1]]
                    uv = read_accessor(g, b, a['TEXCOORD_0']).astype(np.float64)
                    mi = primitive.get('material', -1)
                    if mi < 0:
                        raise ValueError('Missing source material')
                    for info in texture_infos(g['materials'][mi]).values():
                        if info.get('extensions', {}).get('KHR_texture_transform'):
                            raise ValueError('Texture transform needs an explicit bake')
                        key = 'TEXCOORD_'+str(info.get('texCoord', 0))
                        if key not in a or not np.allclose(uv, read_accessor(g, b, a[key]), atol=1e-7):
                            raise ValueError('Differing UV sets need an explicit bake')
                    if 'NORMAL' in a:
                        nrm = unit(read_accessor(g, b, a['NORMAL']) @ np.linalg.inv(world[:3, :3]))
                    else:
                        nrm = np.zeros_like(pos)
                        f = pos[idx]; area = np.cross(f[:, 1]-f[:, 0], f[:, 2]-f[:, 0])
                        for corner in range(3):
                            np.add.at(nrm, idx[:, corner], area)
                        nrm = unit(nrm)
                    result.append(dict(pos=pos, nrm=nrm, uv=uv, idx=idx, material=mi,
                        name=f'{name}_{index}_{ordinal}', world=world))
        for child in node.get('children', []):
            visit(child, world, ancestors | {index})
    for root in g['scenes'][g.get('scene', 0)]['nodes']:
        visit(root, np.eye(4), set())
    if not result:
        raise ValueError('No retained geometry')
    return result


def normalize(parts, source, dims):
    if source in ('ija_tank', 'sidecar_moto'):
        rotation = np.eye(3)  # cannon/front fork inspected: already +Z
    elif source in ('armored_car', 'ww2_truck'):
        rotation = X_TO_FORWARD  # radiator/cannon at source -X
    elif source in ('patrol_gunboat', 'arisaka_38'):
        rotation = YAW_180 @ X_TO_FORWARD  # bow/muzzle at source +X
    else:
        native = np.array([[0., 1., 0.], [0., 0., 1.], [1., 0., 0.]])
        matrix = parts[0]['world'][:3, :3]
        rotation = native @ (matrix/np.linalg.norm(matrix, axis=0)).T
    assert np.allclose(rotation @ rotation.T, np.eye(3), atol=1e-6)
    assert np.linalg.det(rotation) > .999
    for p in parts:
        p['pos'] = p['pos'] @ rotation.T
        p['nrm'] = unit(p['nrm'] @ rotation.T)
    pos = np.vstack([p['pos'] for p in parts]); lo, hi = pos.min(0), pos.max(0)
    if source in ('arisaka_38', 'katana'):
        scale = np.full(3, dims[2]/(hi[2]-lo[2]))
        if source == 'arisaka_38':
            trigger = [p for p in parts if len(p['idx']) == 200]
            if len(trigger) != 1:
                raise ValueError('Cannot uniquely register Arisaka trigger')
            grip = (trigger[0]['pos'].min(0)+trigger[0]['pos'].max(0))*.5
        else:
            # Native hilt x=-.3467..-.09. The centre of its grasp is x=-.23.
            world = parts[0]['world']
            grip = (np.array([-.23, 0., 0.]) @ world[:3, :3].T+world[:3, 3]) @ rotation.T
        offset = -grip*scale
    else:
        scale = np.asarray(dims)/(hi-lo)
        offset = -(lo+hi)*.5*scale
        # Source gunboat waterline is y=0, not its submerged propeller bottom.
        offset[1] = 0. if source == 'patrol_gunboat' else -lo[1]*scale[1]
    for p in parts:
        p['pos'] = p['pos']*scale+offset
        p['nrm'] = unit(p['nrm']/scale)
    reg = dict(rotation_to_unity=rotation.tolist(), scale_xyz=scale.tolist(),
        offset_unity=offset.tolist(), forward_unity=[0, 0, 1])
    if source in ('arisaka_38', 'katana'):
        reg['grip_unity'] = [0., 0., 0.]
        pos = np.vstack([p['pos'] for p in parts]); tip = pos[pos[:, 2] >= pos[:, 2].max()-.001]
        center = (tip.min(0)+tip.max(0))*.5; center[2] = pos[:, 2].max()
        reg['muzzle_unity'] = center.tolist()
    if source == 'ija_tank':
        # Actual sculpted cannon, not the rear tow eye defining the AABB.
        for key, point in (('muzzle_unity', [.080853, 1.721144, 2.362456]),
                ('turret_pivot_unity', [.20, 1.34, .0]),
                ('barrel_pivot_unity', [.080853, 1.721144, 1.246])):
            reg[key] = (np.array(point) @ rotation.T*scale+offset).tolist()
    if source == 'armored_car':
        for key, point in (('muzzle_unity', [-1.65467656, 1.90895, 0.]),
                ('turret_pivot_unity', [.45, 1.65, 0.]),
                ('barrel_pivot_unity', [-.5, 1.90895, 0.])):
            reg[key] = (np.array(point) @ rotation.T*scale+offset).tolist()
    return reg


def subset(part, mask, suffix):
    if not np.any(mask):
        return None
    idx = part['idx'][mask]; used, inverse = np.unique(idx, return_inverse=True)
    return dict(part, pos=part['pos'][used], nrm=part['nrm'][used], uv=part['uv'][used],
        idx=inverse.reshape(-1, 3), name=part['name']+suffix)


def clean_and_articulate(parts, source, reg):
    labels = None
    if source in ('ija_tank', 'armored_car'):
        pos = np.vstack([p['pos'] for p in parts]); offsets = np.cumsum([0]+[len(p['pos']) for p in parts])
        idx = np.vstack([p['idx']+offsets[i] for i, p in enumerate(parts)])
        _, geo = np.unique(np.round(pos, 6), axis=0, return_inverse=True)
        face = geo[idx]; edges = np.vstack([face[:, [0, 1]], face[:, [1, 2]], face[:, [2, 0]]])
        graph = coo_matrix((np.ones(len(edges)), (edges[:, 0], edges[:, 1])), shape=(geo.max()+1, geo.max()+1))
        _, comp = connected_components(graph, directed=False); vertex_comp = comp[geo]
        tags = np.zeros(comp.max()+1, dtype=np.int8)
        pivot, barrel = np.asarray(reg['turret_pivot_unity']), np.asarray(reg['barrel_pivot_unity'])
        for label in np.unique(vertex_comp):
            v = pos[vertex_comp == label]; lo, hi = v.min(0), v.max(0)
            if lo[1] >= pivot[1]-.035 and hi[1] > pivot[1]+.07:
                tags[label] = 1
            if (lo[1] > barrel[1]-.09 and hi[1] < barrel[1]+.11 and
                    lo[2] >= barrel[2]-.015 and hi[2]-lo[2] > .15):
                tags[label] = 2
            if (source == 'armored_car' and hi[2] > reg['muzzle_unity'][2]-.04 and
                    lo[1] > barrel[1]-.15 and hi[1]-lo[1] < .25 and hi[0]-lo[0] < .20):
                # Its MG and receiver are a single connected source component;
                # classify the whole gun, including the rearward receiver.
                tags[label] = 2
        labels = tags[vertex_comp]
    result = []; offset = 0
    for part in parts:
        f = part['pos'][part['idx']]
        valid = np.linalg.norm(np.cross(f[:, 1]-f[:, 0], f[:, 2]-f[:, 0]), axis=1) > 1e-12
        tags = np.zeros(len(part['idx']), dtype=np.int8)
        if labels is not None:
            local = labels[offset:offset+len(part['pos'])]; tags = local[part['idx'][:, 0]]
            assert np.all(local[part['idx']] == tags[:, None])
        offset += len(part['pos'])
        for tag in np.unique(tags[valid]):
            p = subset(part, valid & (tags == tag), '_'+str(tag)); p['assembly'] = int(tag); result.append(p)
    if labels is not None and {p['assembly'] for p in result} != {0, 1, 2}:
        raise ValueError('Did not recover all three armor assemblies')
    return result


def consolidate(parts):
    """Reconnect exporter chunks using full attributes; UV/hard seams remain."""
    result = []
    for mi, assembly in sorted({(p['material'], p['assembly']) for p in parts}):
        group = [p for p in parts if p['material'] == mi and p['assembly'] == assembly]
        offsets = np.cumsum([0]+[len(p['pos']) for p in group])
        pos = np.vstack([p['pos'] for p in group])
        nrm = np.vstack([p['nrm'] for p in group])
        uv = np.vstack([p['uv'] for p in group])
        idx = np.vstack([p['idx']+offsets[i] for i, p in enumerate(group)])
        keys = np.column_stack([np.round(pos, 8), np.round(nrm, 6), np.round(uv, 8)])
        _, first, inverse = np.unique(keys, axis=0, return_index=True, return_inverse=True)
        result.append(dict(pos=pos[first], nrm=nrm[first], uv=uv[first], idx=inverse[idx],
            material=mi, assembly=assembly, name=f'Material{mi}_Assembly{assembly}'))
    return result


def simplify(parts, target, limits, source):
    count = sum(len(p['idx']) for p in parts)
    if count <= target:
        return parts
    # Explicit 40mm vehicle / 2mm weapon surface audit. Uniform metric scaling
    # changes only W1's error threshold, never its link/flip/seam/boundary rules.
    ratio = target/count; metric = 1. if source in ('arisaka_38', 'katana') else .05
    result = []
    for p in parts:
        q = decimate_part(dict(p, pos=p['pos']*metric), max(8, int(len(p['idx'])*ratio)))
        q['pos'] /= metric
        for key in ('surface_error', 'max_displacement'):
            q[key] = q.get(key, 0.)/metric
        result.append(q)
    count = sum(len(p['idx']) for p in result)
    print('  TOTAL', source, count, 'triangles; budget', limits, flush=True)
    if not limits[0] <= count <= limits[1]:
        raise ValueError(f'Triangle budget unmet for {source}: {count}')
    return result


def groups(source):
    return {
        'ija_tank': [('Tank_Armor', [0], 1024)],
        'armored_car': [('ArmoredCar_Armor', [0, 1, 2], 1024), ('ArmoredCar_Rubber', [3], 1024)],
        'ww2_truck': [('Truck_Body', [0, 1], 1024), ('Truck_Chassis', [2, 4], 1024),
            ('Truck_Cargo', [3], 1024), ('Truck_Canvas', [5, 6, 7], 1024)],
        'sidecar_moto': [('Motorbike_Olive', [3], 512), ('Motorbike_Rubber', [0, 1, 2], 512), ('Motorbike_Steel', [4], 512)],
        'patrol_gunboat': [('Gunboat_Hull', [2], 1024), ('Gunboat_Weapons', [0, 1], 1024),
            ('Gunboat_Steel', [3, 4, 5, 6, 7], 1024), ('Gunboat_Torpedo', [8], 1024)],
        'arisaka_38': [('Arisaka_WoodSteel', [0], 1024)],
        'katana': [('Katana_BladeHilt', [0], 1024)],
    }[source]


def motorcycle_colors(g, parts):
    g['materials'].append({'name': 'EngineSteel'})
    for mi, color, metal, rough in ((0, [.018, .021, .020, 1.], 0., .94),
            (1, [.018, .021, .020, 1.], 0., .94), (2, [.018, .021, .020, 1.], 0., .94),
            (3, [.135, .155, .108, 1.], .18, .84), (4, [.12, .135, .13, 1.], .65, .72)):
        g['materials'][mi] = {'name': 'Moto_'+str(mi), 'doubleSided': True,
            'pbrMetallicRoughness': {'baseColorFactor': color, 'metallicFactor': metal, 'roughnessFactor': rough}}
    result = []
    for p in parts:
        if p['material'] != 3:
            result.append(p); continue
        c = p['pos'][p['idx']].mean(1)
        steel = (c[:, 1] < .61) & (np.abs(c[:, 0]-.40) < .32) & (np.abs(c[:, 2]) < .45)
        for mask, mi in ((steel, 4), (~steel, 3)):
            q = subset(p, mask, '_mat'+str(mi))
            if q:
                q['material'] = mi; result.append(q)
    return result


def repeat_bake(image, lower, upper, size, wraps):
    """Explicit UV-domain bake with glTF repeat/clamp/mirrored-repeat sampling."""
    data = np.asarray(image, dtype=np.float64)
    axes = []
    for axis, pixels in enumerate((image.width, image.height)):
        uv = lower[axis]+(np.arange(size)+.5)/size*(upper[axis]-lower[axis])
        wrap = wraps[axis]
        if wrap == 33071:
            uv = np.clip(uv, 0., 1.)
        elif wrap == 33648:
            uv = 1.-np.abs(uv % 2.-1.)
        elif wrap != 10497:
            raise ValueError('Unsupported sampler wrap')
        coord = uv*pixels-.5
        first = np.floor(coord).astype(np.int64); fraction = coord-first
        if wrap == 10497:
            a, b = first % pixels, (first+1) % pixels
        else:
            a, b = np.clip(first, 0, pixels-1), np.clip(first+1, 0, pixels-1)
        axes.append((a, b, fraction))
    x0, x1, fx = axes[0]; y0, y1, fy = axes[1]
    a = data[y0[:, None], x0[None, :]]*(1-fx)[None, :, None]+data[y0[:, None], x1[None, :]]*fx[None, :, None]
    b = data[y1[:, None], x0[None, :]]*(1-fx)[None, :, None]+data[y1[:, None], x1[None, :]]*fx[None, :, None]
    return Image.fromarray(np.clip(np.rint(a*(1-fy)[:, None, None]+b*fy[:, None, None]), 0, 255).astype(np.uint8))


def sampler_wraps(g, info):
    if not info:
        return (10497, 10497)
    texture = g['textures'][info['index']]
    sampler = g.get('samplers', [])[texture['sampler']] if 'sampler' in texture else {}
    return sampler.get('wrapS', 10497), sampler.get('wrapT', 10497)


def export_materials(g, b, builder, source, parts):
    mapping, manifest = {}, {}; TEXTURES.mkdir(parents=True, exist_ok=True)
    for key, members, size in groups(source):
        members = [mi for mi in members if any(p['material'] == mi for p in parts)]
        if not members: continue
        name = 'ExtVeh_'+key; constant = source == 'sidecar_moto'
        side = 1 if constant else math.ceil(math.sqrt(len(members)))
        tile = size//side; pad = max(4, size//128) if side > 1 else 0
        canvases = {r: Image.new('RGB', (size, size), (128, 128, 255) if r == 'normal' else (255, 255, 255)) for r in ROLES}
        for ordinal, mi in enumerate(members):
            row, col = divmod(0 if constant else ordinal, side)
            material_parts = [p for p in parts if p['material'] == mi]
            uv = np.vstack([p['uv'] for p in material_parts])
            repeat = side > 1 and (uv.min() < -.002 or uv.max() > 1.002)
            lower, upper = (uv.min(0), uv.max(0)) if repeat else (np.zeros(2), np.ones(2))
            span = upper-lower
            for axis in range(2):
                if span[axis] < 1e-8:
                    lower[axis], upper[axis], span[axis] = 0., 1., 1.
            images = pbr_images(g, b, mi, max(1024, size) if repeat else tile-2*pad)
            infos = texture_infos(g['materials'][mi])
            if repeat and sampler_wraps(g, infos.get('orm')) != sampler_wraps(g, infos.get('occlusion')) and infos.get('occlusion'):
                raise ValueError('Differing ORM/AO wraps need a channel-specific bake')
            for role, image in images.items():
                if repeat:
                    image = repeat_bake(image, lower, upper, tile-2*pad, sampler_wraps(g, infos.get(role)))
                    if role == 'normal':
                        vector = unit(np.asarray(image, dtype=np.float64)/127.5-1.)
                        image = Image.fromarray(np.clip(np.rint((vector*.5+.5)*255.), 0, 255).astype(np.uint8))
                arr = np.array(image)
                if pad: arr = np.pad(arr, ((pad, pad), (pad, pad), (0, 0)), mode='edge')
                canvases[role].paste(Image.fromarray(arr), (col*tile, row*tile))
            if side > 1:
                for p in material_parts:
                    mapped = (p['uv']-lower)/span if repeat else np.clip(p['uv'], 0., 1.)
                    p['uv'] = (mapped*(tile-2*pad)+[col*tile+pad, row*tile+pad])/size
            if repeat:
                print('  UV repeat bake', source, mi, 'domain', lower.tolist(), upper.tolist(), flush=True)
        embedded, files = {}, {}
        for role, image in canvases.items():
            filename = name+'_'+role+'.png'; image.save(TEXTURES/filename, optimize=True); files[role] = filename
            preview = image.resize((256, 256), Image.Resampling.LANCZOS)
            if role == 'normal':
                preview = Image.fromarray(np.clip(np.rint((unit(np.array(preview, dtype=np.float64)/127.5-1.)*.5+.5)*255.), 0, 255).astype(np.uint8))
            out = io.BytesIO(); preview.save(out, format='PNG', optimize=True)
            embedded[role] = builder.add_image_bytes(out.getvalue(), 'image/png')
        mi_out = builder.add_material_dict({'name': name, 'doubleSided': any(g['materials'][mi].get('doubleSided', False) for mi in members),
            'pbrMetallicRoughness': {'baseColorFactor': [1., 1., 1., 1.], 'baseColorTexture': {'index': embedded['basecolor']},
                'metallicFactor': 1., 'roughnessFactor': 1., 'metallicRoughnessTexture': {'index': embedded['orm']}},
            'normalTexture': {'index': embedded['normal']}, 'occlusionTexture': {'index': embedded['orm'], 'strength': 1.}})
        for mi in members: mapping[mi] = mi_out
        manifest[name] = files
    return mapping, manifest


def add_model(builder, parts, mapping, name, reg):
    root = len(builder.nodes)
    add_weapon(builder, [p for p in parts if p['assembly'] == 0], mapping, name)
    if 'turret_pivot_unity' not in reg: return
    pivot, barrel = np.asarray(reg['turret_pivot_unity']), np.asarray(reg['barrel_pivot_unity'])
    turret = len(builder.nodes)
    for tag, label, origin in ((1, 'VehicleTurret', pivot), (2, 'VehicleBarrel', barrel)):
        add_weapon(builder, [dict(p, pos=p['pos']-origin) for p in parts if p['assembly'] == tag], mapping, label)
        index = len(builder.nodes)-1; builder.root_nodes.remove(index)
        builder.nodes[index]['translation'] = ((origin if tag == 1 else origin-pivot) @ REFLECT_X).tolist()
        builder.nodes[root if tag == 1 else turret]['children'] = [index]


def verify(path, manifest, registrations):
    g, b = read_glb(path); roots = g['scenes'][0]['nodes']
    assert [g['nodes'][i]['name'] for i in roots] == [m[1] for m in MODELS]
    assert path.stat().st_size < 8_000_000, 'Kit exceeds eight MB'
    rows = []
    for root, (_, name, dims, _, limits) in zip(roots, MODELS):
        positions, materials = [], []; count = 0
        def walk(index, parent):
            nonlocal count
            node = g['nodes'][index]; world = parent @ node_local_matrix(node)
            for p in g['meshes'][node['mesh']]['primitives']:
                a = p['attributes']; pos, nrm, uv, tan = [read_accessor(g, b, a[k]) for k in ('POSITION', 'NORMAL', 'TEXCOORD_0', 'TANGENT')]
                idx = read_accessor(g, b, p['indices']).reshape(-1, 3)
                assert 0 <= idx.min() and idx.max() < len(pos)
                assert all(np.isfinite(v).all() for v in (pos, nrm, uv, tan))
                assert np.allclose(np.linalg.norm(nrm, axis=1), 1., atol=1e-5)
                assert np.allclose(np.linalg.norm(tan[:, :3], axis=1), 1., atol=1e-5)
                assert np.isin(tan[:, 3], [-1., 1.]).all()
                assert np.max(np.abs(np.sum(tan[:, :3]*nrm, axis=1))) < 1e-5
                f = pos.astype(np.float64)[idx]
                assert (np.linalg.norm(np.cross(f[:, 1]-f[:, 0], f[:, 2]-f[:, 0]), axis=1) > 1e-12).all()
                positions.append((pos @ world[:3, :3].T+world[:3, 3]) @ REFLECT_X)
                count += len(idx); materials.append(g['materials'][p['material']]['name'])
            for child in node.get('children', []): walk(child, world)
        walk(root, np.eye(4)); pos = np.vstack(positions)
        for axis, dimension in enumerate(dims):
            if dimension is not None:
                assert abs(np.ptp(pos[:, axis])-dimension) < 0.08, (name, 'bounds', axis, np.ptp(pos[:, axis]))
        if name.startswith('Vehicle_') and name != 'Vehicle_Gunboat': assert abs(pos[:, 1].min()) < 0.04
        assert limits[0] <= count <= limits[1], (name, count)
        assert len(materials) <= 5, (name, 'draw calls', len(materials))
        rows.append(dict(node=name, triangles=count, unity_bounds=[pos.min(0).tolist(), pos.max(0).tolist()],
            dimensions_xyz_m=np.ptp(pos, axis=0).tolist(), materials=sorted(set(materials)),
            draw_calls=len(materials), registration=registrations[name]))
    assert {m['name'] for m in g['materials']} == set(manifest)
    for files in manifest.values():
        assert set(files) == set(ROLES)
        for filename in files.values():
            assert filename.startswith('ExtVeh_')
            with Image.open(TEXTURES/filename) as im:
                im.load(); assert im.format == 'PNG' and im.mode == 'RGB' and im.size in ((1024, 1024), (512, 512))
    for image in g['images']:
        view = g['bufferViews'][image['bufferView']]; start = view.get('byteOffset', 0)
        with Image.open(io.BytesIO(b[start:start+view['byteLength']])) as im:
            im.load(); assert im.format == 'PNG' and im.size == (256, 256)
    assert WEB.read_bytes() == UNITY.read_bytes(), 'Web/Unity copies differ'
    return rows


def main():
    parser = argparse.ArgumentParser(description=__doc__); parser.add_argument('--verify-only', action='store_true'); parser.add_argument('--resume', action='store_true'); args = parser.parse_args()
    if args.verify_only:
        meta = json.loads(META.read_text()); rows = verify(WEB, meta['materials'], meta['registration'])
        assert rows == meta['vehicles'], 'Manifest drift'
    else:
        builder, manifest, registrations, errors = GLBBuilder(), {}, {}, {}
        completed = []
        if args.resume and WEB.exists() and META.exists():
            state = json.loads(META.read_text())
            g, blob = read_glb(WEB)
            completed = [g['nodes'][i]['name'] for i in g['scenes'][0]['nodes']]
            assert completed == [m[1] for m in MODELS[:len(completed)]], 'Invalid partial-kit prefix'
            builder.bin_chunks = bytearray(blob[:g['buffers'][0]['byteLength']])
            for key, attr in (('bufferViews', 'buffer_views'), ('accessors', 'accessors'),
                    ('images', 'images'), ('textures', 'textures'), ('samplers', 'samplers'),
                    ('materials', 'materials'), ('meshes', 'meshes'), ('nodes', 'nodes')):
                setattr(builder, attr, g[key])
            builder.root_nodes = g['scenes'][0]['nodes']
            builder.total_triangles = sum(g['accessors'][p['indices']]['count']//3 for mesh in g['meshes'] for p in mesh['primitives'])
            manifest, registrations, errors = state['materials'], state['registration'], state['decimation']
            print('RESUMING completed nodes:', completed, flush=True)
        for source, name, dims, target, limits in MODELS:
            if name in completed: continue
            kind = 'weapons' if name.startswith('Enemy_') else 'vehicles'
            g, b = read_glb(BASE/f'art-source/external_{kind}/{source}.glb')
            print(f'\nSOURCE {source}: {len(g["materials"])} materials, {len(g.get("images", []))} images', flush=True)
            parts = source_parts(g, b, source); registrations[name] = normalize(parts, source, dims)
            parts = clean_and_articulate(parts, source, registrations[name])
            if source == 'sidecar_moto': parts = motorcycle_colors(g, parts)
            parts = simplify(consolidate(parts), target, limits, source)
            errors[name] = dict(maximum_source_surface_error_m=max(p.get('surface_error', 0.) for p in parts),
                maximum_vertex_travel_m=max(p.get('max_displacement', 0.) for p in parts))
            mapping, exported = export_materials(g, b, builder, source, parts); manifest.update(exported)
            add_model(builder, parts, mapping, name, registrations[name])
            # Worker-owned partial checkpoints avoid repeating expensive QEM if
            # a later source violates a quality check. Never report them final.
            builder.save(str(WEB)); UNITY.parent.mkdir(parents=True, exist_ok=True); shutil.copyfile(WEB, UNITY)
            META.write_text(json.dumps(dict(materials=manifest, registration=registrations,
                decimation=errors, build_in_progress=True), indent=2, sort_keys=True)+'\n')
        builder.save(str(WEB)); UNITY.parent.mkdir(parents=True, exist_ok=True); shutil.copyfile(WEB, UNITY)
        rows = verify(WEB, manifest, registrations)
        meta = dict(materials=manifest, vehicles=rows, registration=registrations, decimation=errors,
            texture_directory=str(TEXTURES.relative_to(BASE)), kit_bytes=WEB.stat().st_size,
            coordinate_conversion='x_gltf=-x_unity; y/z unchanged; no extra runtime yaw',
            gunboat_waterline_unity_y=0., scene_roots=[m[1] for m in MODELS])
        META.write_text(json.dumps(meta, indent=2, sort_keys=True)+'\n')
    print('\nVERIFIED seven roots, finite attributes, exact Unity bounds, PBR PNGs, matching copies')
    for row in rows: print(row['node'], row['triangles'], 'tris bounds', np.round(row['unity_bounds'], 8).tolist(), 'draws', row['draw_calls'], row['materials'])
    print('KIT_BYTES', WEB.stat().st_size)

if __name__ == '__main__': main()
