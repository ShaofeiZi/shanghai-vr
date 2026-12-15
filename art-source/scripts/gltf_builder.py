#!/usr/bin/env python3
"""
Clean, self-contained glTF 2.0 (.glb) binary builder with full PBR embedded PNGs,
procedural high-detail mesh primitives (beveled boxes, lathes, lofts, extruded profiles,
arched geometry), hierarchy nodes, and full skeletal skinning + keyframe animations.
"""
import io
import json
import math
import os
import struct
import numpy as np
from PIL import Image


def quat_from_euler_xyz(rx, ry, rz):
    """Return [x, y, z, w] quaternion from XYZ Euler radians."""
    cx, sx = math.cos(rx * 0.5), math.sin(rx * 0.5)
    cy, sy = math.cos(ry * 0.5), math.sin(ry * 0.5)
    cz, sz = math.cos(rz * 0.5), math.sin(rz * 0.5)
    return [
        sx * cy * cz + cx * sy * sz,
        cx * sy * cz - sx * cy * sz,
        cx * cy * sz + sx * sy * cz,
        cx * cy * cz - sx * sy * sz,
    ]


class MeshData:
    """Accumulates vertices, normals, UVs, optional skinning weights, and triangle indices."""

    def __init__(self, skinned=False):
        self.pos = []
        self.nrm = []
        self.uv = []
        self.idx = []
        self.skinned = skinned
        self.joints = []
        self.weights = []

    def add_raw(self, pos, nrm, uv, idx, joint_idx=0):
        base = len(self.pos)
        self.pos.extend(pos)
        self.nrm.extend(nrm)
        self.uv.extend(uv)
        self.idx.extend([i + base for i in idx])
        if self.skinned:
            for _ in range(len(pos)):
                self.joints.append((joint_idx, 0, 0, 0))
                self.weights.append((1.0, 0.0, 0.0, 0.0))

    def add_raw_skinned(self, pos, nrm, uv, idx, joints, weights):
        base = len(self.pos)
        self.pos.extend(pos)
        self.nrm.extend(nrm)
        self.uv.extend(uv)
        self.idx.extend([i + base for i in idx])
        self.joints.extend(joints)
        self.weights.extend(weights)

    def add_box(self, cx, cy, cz, sx, sy, sz, rx=0.0, ry=0.0, rz=0.0, uv_scale=1.0, joint_idx=0):
        hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
        faces = [
            # +Z
            ([(-hx, -hy, hz), (hx, -hy, hz), (hx, hy, hz), (-hx, hy, hz)], (0, 0, 1), sx, sy),
            # -Z
            ([(hx, -hy, -hz), (-hx, -hy, -hz), (-hx, hy, -hz), (hx, hy, -hz)], (0, 0, -1), sx, sy),
            # +X
            ([(hx, -hy, hz), (hx, -hy, -hz), (hx, hy, -hz), (hx, hy, hz)], (1, 0, 0), sz, sy),
            # -X
            ([(-hx, -hy, -hz), (-hx, -hy, hz), (-hx, hy, hz), (-hx, hy, -hz)], (-1, 0, 0), sz, sy),
            # +Y
            ([(-hx, hy, hz), (hx, hy, hz), (hx, hy, -hz), (-hx, hy, -hz)], (0, 1, 0), sx, sz),
            # -Y
            ([(-hx, -hy, -hz), (hx, -hy, -hz), (hx, -hy, hz), (-hx, -hy, hz)], (0, -1, 0), sx, sz),
        ]
        R = euler_matrix(rx, ry, rz)
        pos, nrm, uv, idx = [], [], [], []
        for verts, n, uw, vh in faces:
            b = len(pos)
            rn = R @ np.array(n, dtype=np.float64)
            u_coords = [(0, vh * uv_scale), (uw * uv_scale, vh * uv_scale), (uw * uv_scale, 0), (0, 0)]
            for v, uvc in zip(verts, u_coords):
                rv = R @ np.array(v, dtype=np.float64)
                pos.append((rv[0] + cx, rv[1] + cy, rv[2] + cz))
                nrm.append((rn[0], rn[1], rn[2]))
                uv.append(uvc)
            idx.extend([b, b + 1, b + 2, b, b + 2, b + 3])
        self.add_raw(pos, nrm, uv, idx, joint_idx=joint_idx)

    def add_uv_box(self, cx, cy, cz, sx, sy, sz, u0, v0, u1, v1, rx=0.0, ry=0.0, rz=0.0, joint_idx=0):
        """Box where front (+Z) and back (-Z) map to explicit UV rect [u0,v0]-[u1,v1]."""
        hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
        faces = [
            ([(-hx, -hy, hz), (hx, -hy, hz), (hx, hy, hz), (-hx, hy, hz)], (0, 0, 1), [(u0, v1), (u1, v1), (u1, v0), (u0, v0)]),
            ([(hx, -hy, -hz), (-hx, -hy, -hz), (-hx, hy, -hz), (hx, hy, -hz)], (0, 0, -1), [(u0, v1), (u1, v1), (u1, v0), (u0, v0)]),
            ([(hx, -hy, hz), (hx, -hy, -hz), (hx, hy, -hz), (hx, hy, hz)], (1, 0, 0), [(u0, v1), (u0, v1), (u0, v0), (u0, v0)]),
            ([(-hx, -hy, -hz), (-hx, -hy, hz), (-hx, hy, hz), (-hx, hy, -hz)], (-1, 0, 0), [(u0, v1), (u0, v1), (u0, v0), (u0, v0)]),
            ([(-hx, hy, hz), (hx, hy, hz), (hx, hy, -hz), (-hx, hy, -hz)], (0, 1, 0), [(u0, v0), (u1, v0), (u1, v0), (u0, v0)]),
            ([(-hx, -hy, -hz), (hx, -hy, -hz), (hx, -hy, hz), (-hx, -hy, hz)], (0, -1, 0), [(u0, v1), (u1, v1), (u1, v1), (u0, v1)]),
        ]
        R = euler_matrix(rx, ry, rz)
        pos, nrm, uv, idx = [], [], [], []
        for verts, n, uvs in faces:
            b = len(pos)
            rn = R @ np.array(n, dtype=np.float64)
            for v, uvc in zip(verts, uvs):
                rv = R @ np.array(v, dtype=np.float64)
                pos.append((rv[0] + cx, rv[1] + cy, rv[2] + cz))
                nrm.append((rn[0], rn[1], rn[2]))
                uv.append(uvc)
            idx.extend([b, b + 1, b + 2, b, b + 2, b + 3])
        self.add_raw(pos, nrm, uv, idx, joint_idx=joint_idx)

    def add_cylinder(self, cx, cy, cz, r_bot, r_top, height, segs=16, rx=0.0, ry=0.0, rz=0.0, caps=True, uv_scale=1.0, joint_idx=0):
        R = euler_matrix(rx, ry, rz)
        pos, nrm, uv, idx = [], [], [], []
        hy = height * 0.5
        slope = (r_bot - r_top) / max(height, 1e-6)
        # Side
        b = len(pos)
        for i in range(segs + 1):
            a = 2.0 * math.pi * i / segs
            ca, sa = math.cos(a), math.sin(a)
            nl = math.sqrt(1.0 + slope * slope)
            ln = np.array([ca / nl, slope / nl, sa / nl])
            rn = R @ ln
            u = (i / segs) * 2.0 * math.pi * max(r_bot, r_top) * uv_scale
            for y, r, v in [(-hy, r_bot, height * uv_scale), (hy, r_top, 0.0)]:
                rv = R @ np.array([ca * r, y, sa * r])
                pos.append((rv[0] + cx, rv[1] + cy, rv[2] + cz))
                nrm.append((rn[0], rn[1], rn[2]))
                uv.append((u, v))
        for i in range(segs):
            i0 = b + i * 2
            idx.extend([i0, i0 + 1, i0 + 3, i0, i0 + 3, i0 + 2])
        if caps:
            for sign, y, r in [(1, hy, r_top), (-1, -hy, r_bot)]:
                if r < 1e-5:
                    continue
                cb = len(pos)
                rn = R @ np.array([0.0, float(sign), 0.0])
                cv = R @ np.array([0.0, y, 0.0])
                pos.append((cv[0] + cx, cv[1] + cy, cv[2] + cz))
                nrm.append((rn[0], rn[1], rn[2]))
                uv.append((0.5, 0.5))
                for i in range(segs + 1):
                    a = 2.0 * math.pi * i / segs
                    ca, sa = math.cos(a), math.sin(a)
                    rv = R @ np.array([ca * r, y, sa * r])
                    pos.append((rv[0] + cx, rv[1] + cy, rv[2] + cz))
                    nrm.append((rn[0], rn[1], rn[2]))
                    uv.append((0.5 + 0.5 * ca, 0.5 + 0.5 * sa))
                for i in range(segs):
                    if sign > 0:
                        idx.extend([cb, cb + 1 + i + 1, cb + 1 + i])
                    else:
                        idx.extend([cb, cb + 1 + i, cb + 1 + i + 1])
        self.add_raw(pos, nrm, uv, idx, joint_idx=joint_idx)

    def add_lathe(self, profile_ry, cx=0.0, cy=0.0, cz=0.0, segs=20, rx=0.0, ry=0.0, rz=0.0, scale_xyz=(1.0, 1.0, 1.0), uv_scale=1.0, joint_idx=0):
        """Revolve list of (radius, y) points around Y axis. Non-uniform scale_xyz allows elliptical cross-sections!"""
        R = euler_matrix(rx, ry, rz)
        sx, sy, sz = scale_xyz
        n_pts = len(profile_ry)
        pos, nrm, uv, idx = [], [], [], []
        # Compute 2D profile normals
        prof_n = []
        for k in range(n_pts):
            r0, y0 = profile_ry[max(0, k - 1)]
            r1, y1 = profile_ry[min(n_pts - 1, k + 1)]
            dr, dy = r1 - r0, y1 - y0
            ln = math.hypot(dr, dy) + 1e-6
            prof_n.append((dy / ln, -dr / ln))
        v_acc = [0.0]
        for k in range(1, n_pts):
            dr = profile_ry[k][0] - profile_ry[k - 1][0]
            dy = profile_ry[k][1] - profile_ry[k - 1][1]
            v_acc.append(v_acc[-1] + math.hypot(dr, dy))
        for k, (r, y) in enumerate(profile_ry):
            nr, ny = prof_n[k]
            for i in range(segs + 1):
                a = 2.0 * math.pi * i / segs
                ca, sa = math.cos(a), math.sin(a)
                vx, vy, vz = ca * r * sx, y * sy, sa * r * sz
                nx, ny_, nz = ca * nr / max(sx, 1e-4), ny / max(sy, 1e-4), sa * nr / max(sz, 1e-4)
                nl = math.sqrt(nx * nx + ny_ * ny_ + nz * nz) + 1e-6
                rv = R @ np.array([vx, vy, vz])
                rn = R @ np.array([nx / nl, ny_ / nl, nz / nl])
                pos.append((rv[0] + cx, rv[1] + cy, rv[2] + cz))
                nrm.append((rn[0], rn[1], rn[2]))
                uv.append(((i / segs) * uv_scale, v_acc[k] * uv_scale))
        stride = segs + 1
        for k in range(n_pts - 1):
            for i in range(segs):
                a = k * stride + i
                b = a + 1
                c = (k + 1) * stride + i
                d = c + 1
                idx.extend([a, c, d, a, d, b])
        self.add_raw(pos, nrm, uv, idx, joint_idx=joint_idx)

    def add_sphere(self, cx, cy, cz, rx_s, ry_s, rz_s, segs=16, rings=10, joint_idx=0):
        prof = []
        for k in range(rings + 1):
            t = math.pi * k / rings - math.pi * 0.5
            prof.append((math.cos(t), math.sin(t)))
        self.add_lathe(prof, cx, cy, cz, segs=segs, scale_xyz=(rx_s, ry_s, rz_s), joint_idx=joint_idx)

    def add_extruded_poly(self, pts_xy, z0, z1, cx=0.0, cy=0.0, cz=0.0, rx=0.0, ry=0.0, rz=0.0, uv_scale=1.0, joint_idx=0):
        """Extrude a convex/star-shaped 2D polygon [(x,y),...] in CCW order from z0 to z1."""
        R = euler_matrix(rx, ry, rz)
        n = len(pts_xy)
        pos, nrm, uv, idx = [], [], [], []
        # Front cap (+Z at z1) & Back cap (-Z at z0)
        mx = sum(p[0] for p in pts_xy) / n
        my = sum(p[1] for p in pts_xy) / n
        for sign, z in [(1, z1), (-1, z0)]:
            cb = len(pos)
            rn = R @ np.array([0.0, 0.0, float(sign)])
            cv = R @ np.array([mx, my, z])
            pos.append((cv[0] + cx, cv[1] + cy, cv[2] + cz))
            nrm.append((rn[0], rn[1], rn[2]))
            uv.append((mx * uv_scale, my * uv_scale))
            for x, y in pts_xy:
                rv = R @ np.array([x, y, z])
                pos.append((rv[0] + cx, rv[1] + cy, rv[2] + cz))
                nrm.append((rn[0], rn[1], rn[2]))
                uv.append((x * uv_scale, y * uv_scale))
            for i in range(n):
                j = (i + 1) % n
                if sign > 0:
                    idx.extend([cb, cb + 1 + i, cb + 1 + j])
                else:
                    idx.extend([cb, cb + 1 + j, cb + 1 + i])
        # Side quads
        perim = 0.0
        for i in range(n):
            x0, y0 = pts_xy[i]
            x1, y1 = pts_xy[(i + 1) % n]
            ex, ey = x1 - x0, y1 - y0
            el = math.hypot(ex, ey) + 1e-6
            ln = np.array([ey / el, -ex / el, 0.0])
            rn = R @ ln
            b = len(pos)
            quad = [(x0, y0, z0, perim, 0.0), (x1, y1, z0, perim + el, 0.0),
                    (x1, y1, z1, perim + el, z1 - z0), (x0, y0, z1, perim, z1 - z0)]
            for x, y, z, u, v in quad:
                rv = R @ np.array([x, y, z])
                pos.append((rv[0] + cx, rv[1] + cy, rv[2] + cz))
                nrm.append((rn[0], rn[1], rn[2]))
                uv.append((u * uv_scale, v * uv_scale))
            idx.extend([b, b + 1, b + 2, b, b + 2, b + 3])
            perim += el
        self.add_raw(pos, nrm, uv, idx, joint_idx=joint_idx)

    def add_loft(self, rings_xyz, close_u=True, cap_bot=True, cap_top=True, uv_scale=1.0, joint_indices=None):
        """Loft through a list of rings, each ring having the same number of (x,y,z) points.
        joint_indices: optional list of (j0, j1, w0, w1) per ring for smooth skeletal blending."""
        num_r = len(rings_xyz)
        num_s = len(rings_xyz[0])
        pos, nrm, uv, idx = [], [], [], []
        joints, weights = [], []
        # Compute normals via central differences
        arr = np.array(rings_xyz, dtype=np.float64)  # (R, S, 3)
        for r in range(num_r):
            r_prev = max(0, r - 1)
            r_next = min(num_r - 1, r + 1)
            for s in range(num_s + (1 if close_u else 0)):
                si = s % num_s
                sp = (si - 1) % num_s if close_u else max(0, si - 1)
                sn = (si + 1) % num_s if close_u else min(num_s - 1, si + 1)
                tu = arr[r, sn] - arr[r, sp]
                tv = arr[r_next, si] - arr[r_prev, si]
                n = np.cross(tv, tu)
                nl = np.linalg.norm(n) + 1e-8
                n /= nl
                p = arr[r, si]
                pos.append((p[0], p[1], p[2]))
                nrm.append((n[0], n[1], n[2]))
                uv.append(((s / num_s) * uv_scale, (r / max(1, num_r - 1)) * uv_scale))
                if self.skinned:
                    if joint_indices is not None:
                        j0, j1, w0, w1 = joint_indices[r]
                        joints.append((j0, j1, 0, 0))
                        weights.append((w0, w1, 0.0, 0.0))
                    else:
                        joints.append((0, 0, 0, 0))
                        weights.append((1.0, 0.0, 0.0, 0.0))
        stride = num_s + (1 if close_u else 0)
        for r in range(num_r - 1):
            for s in range(num_s if close_u else num_s - 1):
                a = r * stride + s
                b = a + 1
                c = (r + 1) * stride + s
                d = c + 1
                idx.extend([a, c, d, a, d, b])
        if self.skinned:
            self.add_raw_skinned(pos, nrm, uv, idx, joints, weights)
        else:
            self.add_raw(pos, nrm, uv, idx)


def euler_matrix(rx, ry, rz):
    cx, sx = math.cos(rx), math.sin(rx)
    cy, sy = math.cos(ry), math.sin(ry)
    cz, sz = math.cos(rz), math.sin(rz)
    Rx = np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]])
    Ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    Rz = np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
    return Rz @ Ry @ Rx


class GLBBuilder:
    """Assembles meshes, PBR materials (with embedded PNGs), nodes, skins, and animations into a .glb."""

    def __init__(self):
        self.bin_chunks = bytearray()
        self.buffer_views = []
        self.accessors = []
        self.images = []
        self.textures = []
        self.samplers = [{"magFilter": 9729, "minFilter": 9987, "wrapS": 10497, "wrapT": 10497}]
        self.materials = []
        self.meshes = []
        self.nodes = []
        self.skins = []
        self.animations = []
        self.root_nodes = []
        self._img_cache = {}
        self.total_triangles = 0

    def _pad4(self):
        rem = len(self.bin_chunks) % 4
        if rem:
            self.bin_chunks.extend(b"\x00" * (4 - rem))

    def _add_buffer_view(self, data_bytes, target=None):
        self._pad4()
        offset = len(self.bin_chunks)
        self.bin_chunks.extend(data_bytes)
        bv = {"buffer": 0, "byteOffset": offset, "byteLength": len(data_bytes)}
        if target is not None:
            bv["target"] = target
        idx = len(self.buffer_views)
        self.buffer_views.append(bv)
        return idx

    def _add_accessor(self, arr, comp_type, acc_type, target=None, include_minmax=False):
        raw = arr.tobytes()
        bv = self._add_buffer_view(raw, target=target)
        acc = {
            "bufferView": bv,
            "componentType": comp_type,
            "count": int(arr.shape[0]),
            "type": acc_type,
        }
        if include_minmax and arr.shape[0] > 0:
            acc["min"] = [float(x) for x in np.min(arr, axis=0).ravel()]
            acc["max"] = [float(x) for x in np.max(arr, axis=0).ravel()]
        idx = len(self.accessors)
        self.accessors.append(acc)
        return idx

    def add_image_file(self, path):
        if path in self._img_cache:
            return self._img_cache[path]
        with open(path, "rb") as f:
            raw = f.read()
        tex_idx = self.add_image_bytes(raw, "image/png")
        self._img_cache[path] = tex_idx
        return tex_idx

    def add_image_bytes(self, raw_bytes, mime_type="image/png"):
        bv = self._add_buffer_view(raw_bytes)
        img_idx = len(self.images)
        self.images.append({"bufferView": bv, "mimeType": mime_type})
        tex_idx = len(self.textures)
        self.textures.append({"sampler": 0, "source": img_idx})
        return tex_idx

    def add_material_dict(self, mat_dict):
        idx = len(self.materials)
        self.materials.append(mat_dict)
        return idx

    def add_pbr_material(self, name, basecolor_path=None, normal_path=None, orm_path=None,
                         base_factor=(1.0, 1.0, 1.0, 1.0), metallic=1.0, roughness=1.0,
                         emissive=None, double_sided=False, alpha_mode=None):
        pbr = {"baseColorFactor": list(base_factor)}
        if basecolor_path:
            pbr["baseColorTexture"] = {"index": self.add_image_file(basecolor_path)}
        if orm_path:
            orm_tex = self.add_image_file(orm_path)
            pbr["metallicRoughnessTexture"] = {"index": orm_tex}
            pbr["metallicFactor"] = float(metallic)
            pbr["roughnessFactor"] = float(roughness)
        else:
            pbr["metallicFactor"] = float(metallic)
            pbr["roughnessFactor"] = float(roughness)
        mat = {"name": name, "pbrMetallicRoughness": pbr}
        if normal_path:
            mat["normalTexture"] = {"index": self.add_image_file(normal_path), "scale": 1.0}
        if orm_path:
            mat["occlusionTexture"] = {"index": orm_tex, "strength": 0.75}
        if emissive is not None:
            mat["emissiveFactor"] = list(emissive)
        if double_sided:
            mat["doubleSided"] = True
        if alpha_mode:
            mat["alphaMode"] = alpha_mode
        idx = len(self.materials)
        self.materials.append(mat)
        return idx

    def add_mesh(self, name, primitives_list):
        """primitives_list: list of (MeshData, material_idx)"""
        prims = []
        for md, mat_idx in primitives_list:
            if not md.idx:
                continue
            pos = np.array(md.pos, dtype=np.float32)
            nrm = np.array(md.nrm, dtype=np.float32)
            # Normalize normals safely
            nl = np.linalg.norm(nrm, axis=1, keepdims=True)
            nrm = np.where(nl > 1e-6, nrm / np.maximum(nl, 1e-6), np.array([0, 1, 0], dtype=np.float32))
            uv = np.array(md.uv, dtype=np.float32)
            indices = np.array(md.idx, dtype=np.uint32)
            self.total_triangles += len(md.idx) // 3
            attrs = {
                "POSITION": self._add_accessor(pos, 5126, "VEC3", target=34962, include_minmax=True),
                "NORMAL": self._add_accessor(nrm, 5126, "VEC3", target=34962),
                "TEXCOORD_0": self._add_accessor(uv, 5126, "VEC2", target=34962),
            }
            if md.skinned:
                j_arr = np.array(md.joints, dtype=np.uint16)
                w_arr = np.array(md.weights, dtype=np.float32)
                attrs["JOINTS_0"] = self._add_accessor(j_arr, 5123, "VEC4", target=34962)
                attrs["WEIGHTS_0"] = self._add_accessor(w_arr, 5126, "VEC4", target=34962)
            idx_acc = self._add_accessor(indices, 5125, "SCALAR", target=34963)
            prims.append({"attributes": attrs, "indices": idx_acc, "material": mat_idx})
        m_idx = len(self.meshes)
        self.meshes.append({"name": name, "primitives": prims})
        return m_idx

    def add_node(self, name, mesh=None, skin=None, translation=None, rotation=None, scale=None, children=None, is_root=True):
        node = {"name": name}
        if mesh is not None:
            node["mesh"] = mesh
        if skin is not None:
            node["skin"] = skin
        if translation is not None:
            node["translation"] = [float(x) for x in translation]
        if rotation is not None:
            node["rotation"] = [float(x) for x in rotation]
        if scale is not None:
            node["scale"] = [float(x) for x in scale]
        if children:
            node["children"] = list(children)
        idx = len(self.nodes)
        self.nodes.append(node)
        if is_root:
            self.root_nodes.append(idx)
        return idx

    def add_skin(self, name, joint_node_indices, inverse_bind_matrices_4x4):
        """inverse_bind_matrices_4x4: list of (4,4) numpy arrays in column-major glTF order."""
        ibm = np.array([m.T for m in inverse_bind_matrices_4x4], dtype=np.float32)  # transpose for glTF column-major
        ibm_acc = self._add_accessor(ibm.reshape(-1, 16), 5126, "MAT4")
        idx = len(self.skins)
        self.skins.append({"name": name, "joints": list(joint_node_indices), "inverseBindMatrices": ibm_acc})
        return idx

    def add_animation(self, name, tracks):
        """tracks: list of (node_idx, path ['rotation'|'translation'], times_list, values_list)"""
        channels = []
        samplers = []
        for node_idx, path, times, values in tracks:
            t_arr = np.array(times, dtype=np.float32)
            v_arr = np.array(values, dtype=np.float32)
            t_acc = self._add_accessor(t_arr, 5126, "SCALAR", include_minmax=True)
            acc_type = "VEC4" if path == "rotation" else "VEC3"
            v_acc = self._add_accessor(v_arr, 5126, acc_type)
            s_idx = len(samplers)
            samplers.append({"input": t_acc, "output": v_acc, "interpolation": "LINEAR"})
            channels.append({"sampler": s_idx, "target": {"node": node_idx, "path": path}})
        self.animations.append({"name": name, "channels": channels, "samplers": samplers})

    def save(self, out_path):
        os.makedirs(os.path.dirname(out_path), exist_ok=True)
        self._pad4()
        gltf = {
            "asset": {"version": "2.0", "generator": "Shanghai-VR Procedural GLB Builder"},
            "scene": 0,
            "scenes": [{"nodes": self.root_nodes}],
            "nodes": self.nodes,
            "meshes": self.meshes,
            "materials": self.materials,
            "accessors": self.accessors,
            "bufferViews": self.buffer_views,
            "buffers": [{"byteLength": len(self.bin_chunks)}],
        }
        if self.images:
            gltf["images"] = self.images
            gltf["textures"] = self.textures
            gltf["samplers"] = self.samplers
        if self.skins:
            gltf["skins"] = self.skins
        if self.animations:
            gltf["animations"] = self.animations

        json_bytes = json.dumps(gltf, separators=(",", ":")).encode("utf-8")
        while len(json_bytes) % 4:
            json_bytes += b" "
        total_len = 12 + 8 + len(json_bytes) + 8 + len(self.bin_chunks)
        with open(out_path, "wb") as f:
            f.write(struct.pack("<III", 0x46546C67, 2, total_len))
            f.write(struct.pack("<II", len(json_bytes), 0x4E4F534A))
            f.write(json_bytes)
            f.write(struct.pack("<II", len(self.bin_chunks), 0x004E4942))
            f.write(self.bin_chunks)
        size_kb = os.path.getsize(out_path) // 1024
        print(f"  [GLB] {os.path.basename(out_path):24s} | {self.total_triangles:6d} tris | {len(self.materials):2d} mats | {size_kb:4d} KB")
        return {
            "triangles": self.total_triangles,
            "materialCount": len(self.materials),
            "sizeBytes": os.path.getsize(out_path),
            "nodeNames": [n["name"] for n in self.nodes],
            "clips": [a["name"] for a in self.animations],
        }
