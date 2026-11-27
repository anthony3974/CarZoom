"""Tiny mesh container plus primitive builders shared by all car modules."""
import numpy as np


class Mesh:
    def __init__(self):
        self.verts = []   # list of (x, y, z)
        self.faces = []   # list of index tuples, counter-clockwise seen from outside
        self.mats = []    # material name per face
        self.creases = set()  # frozenset({a, b}) declared sharp edges
        self.uvs = None     # optional (u, v) per vertex, for screens and mirrors
        self.colors = None  # optional (r, g, b, a) per vertex, for baked interior light

    def add(self, verts, faces, mat, creases=()):
        base = len(self.verts)
        self.verts.extend(tuple(float(c) for c in v) for v in verts)
        for i, face in enumerate(faces):
            self.faces.append(tuple(base + k for k in face))
            self.mats.append(mat if isinstance(mat, str) else mat[i])
        self.creases.update(frozenset((base + a, base + b)) for a, b in creases)
        return self

    def extend(self, other):
        base = len(self.verts)
        self.verts.extend(other.verts)
        self.faces.extend(tuple(base + k for k in f) for f in other.faces)
        self.mats.extend(other.mats)
        self.creases.update(frozenset(base + k for k in e) for e in other.creases)
        return self

    def transformed(self, matrix=None, offset=(0, 0, 0)):
        out = Mesh()
        v = np.asarray(self.verts, dtype=float).reshape(-1, 3)
        if matrix is not None:
            matrix = np.asarray(matrix, dtype=float)
            v = v @ matrix.T
        v = v + np.asarray(offset, dtype=float)
        out.verts = [tuple(p) for p in v.tolist()]
        flip = matrix is not None and np.linalg.det(matrix) < 0
        out.faces = [tuple(reversed(f)) if flip else f for f in self.faces]
        out.mats = list(self.mats)
        out.creases = set(self.creases)
        out.uvs, out.colors = self.uvs, self.colors
        return out

    def mirrored_x(self):
        return self.transformed(np.diag([-1.0, 1.0, 1.0]))

    def mirrored_y(self):
        return self.transformed(np.diag([1.0, -1.0, 1.0]))

    def welded(self, tolerance=1e-4):
        """Merge coincident vertices and drop faces that collapse."""
        out = Mesh()
        lookup, remap = {}, []
        for v in self.verts:
            key = tuple(int(round(c / tolerance)) for c in v)
            index = lookup.get(key)
            if index is None:
                index = lookup[key] = len(out.verts)
                out.verts.append(v)
            remap.append(index)
        for face, mat in zip(self.faces, self.mats):
            loop = []
            for k in face:
                if not loop or loop[-1] != remap[k]:
                    loop.append(remap[k])
            if len(loop) > 1 and loop[0] == loop[-1]:
                loop.pop()
            if len(loop) < 3 or len(set(loop)) != len(loop):
                continue
            out.faces.append(tuple(loop))
            out.mats.append(mat)
        for edge in self.creases:
            mapped = frozenset(remap[k] for k in edge)
            if len(mapped) == 2:
                out.creases.add(mapped)
        return out

    def triangle_count(self):
        return sum(len(f) - 2 for f in self.faces)


def grid_faces(rows, cols, wrap_cols=False, flip=False):
    faces = []
    span = cols if wrap_cols else cols - 1
    for r in range(rows - 1):
        for c in range(span):
            n = (c + 1) % cols
            f = (r * cols + c, r * cols + n, (r + 1) * cols + n, (r + 1) * cols + c)
            faces.append(tuple(reversed(f)) if flip else f)
    return faces


def revolve_x(profile, segments, mat, crease_rings=()):
    """Revolve [(x, radius), ...] around the X axis. Normals face outward when the profile
    runs toward +x along an outer surface."""
    angles = np.linspace(0, 2 * np.pi, segments, endpoint=False)
    verts = [(x, r * np.cos(a), r * np.sin(a)) for x, r in profile for a in angles]
    creases = [(ring * segments + c, ring * segments + (c + 1) % segments)
               for ring in crease_rings for c in range(segments)]
    return Mesh().add(verts, grid_faces(len(profile), segments, wrap_cols=True), mat, creases)


def box(center, size, mat):
    cx, cy, cz = center
    hx, hy, hz = (s / 2 for s in size)
    verts = [(cx + sx * hx, cy + sy * hy, cz + sz * hz)
             for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    mesh = Mesh().add(verts, faces, mat)
    mesh.creases = {frozenset((f[i], f[(i + 1) % 4])) for f in faces for i in range(4)}
    return mesh


def superellipsoid(center, radii, exps=(0.6, 0.6), rows=14, cols=24, mat="Paint"):
    """Rounded blob used for mirrors."""
    def power(v, e):
        return np.sign(v) * np.abs(v) ** e

    verts = []
    for lat in np.linspace(-np.pi / 2, np.pi / 2, rows):
        for lon in np.linspace(-np.pi, np.pi, cols, endpoint=False):
            verts.append((center[0] + radii[0] * power(np.cos(lat), exps[0]) * power(np.cos(lon), exps[1]),
                          center[1] + radii[1] * power(np.cos(lat), exps[0]) * power(np.sin(lon), exps[1]),
                          center[2] + radii[2] * power(np.sin(lat), exps[0])))
    return Mesh().add(verts, grid_faces(rows, cols, wrap_cols=True), mat).welded(1e-5)
