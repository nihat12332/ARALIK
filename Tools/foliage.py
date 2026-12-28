"""Hedge and tree built from textured twigs (runs inside Blender). Atlas: bark, dense leaves, two twigs."""
import math
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

import props_pipeline as pipeline

BARK = (0.0, 0.5)
DENSE = (0.5, 0.5)
TWIGS = ((0.0, 0.0), (0.5, 0.0))


class Builder:
    def __init__(self):
        self.vertices = []
        self.faces = []
        self.uvs = []
        self.normals = []

    def quad(self, points, uvs, normals):
        start = len(self.vertices)
        self.vertices.extend(points)
        self.normals.extend(normals)
        self.faces.append(tuple(range(start, start + len(points))))
        self.uvs.append(uvs)

    def twig(self, root, direction, up, size, atlas, normal, bend=0.18):
        """Two quads folded along the stem direction."""
        d = direction.normalized()
        side = d.cross(up)
        if side.length < 1e-3:
            side = d.cross(Vector((1, 0, 0)))
        side.normalize()
        flat = side.cross(d).normalized()
        ox, oy = atlas
        lower = [root - side * size * 0.5, root + side * size * 0.5]
        mid = root + d * size * 0.5 + flat * size * bend * 0.4
        middle = [mid + side * size * 0.5, mid - side * size * 0.5]
        end = root + d * size * 0.96 - flat * size * bend
        upper = [end + side * size * 0.5, end - side * size * 0.5]
        n = [normal] * 4
        m = 0.004
        self.quad([lower[0], lower[1], middle[0], middle[1]],
                  [(ox + m, oy + m), (ox + 0.5 - m, oy + m), (ox + 0.5 - m, oy + 0.25), (ox + m, oy + 0.25)], n)
        self.quad([middle[1], middle[0], upper[0], upper[1]],
                  [(ox + m, oy + 0.25), (ox + 0.5 - m, oy + 0.25), (ox + 0.5 - m, oy + 0.5 - m), (ox + m, oy + 0.5 - m)], n)

    def limb(self, path, radii, sides):
        """Tapered tube with bark."""
        rings = []
        previous = Vector((1, 0, 0))
        travelled = 0.0
        for index, point in enumerate(path):
            ahead = path[min(index + 1, len(path) - 1)] - path[max(index - 1, 0)]
            d = ahead.normalized()
            u = (previous - d * previous.dot(d)).normalized()
            v = d.cross(u)
            previous = u
            if index:
                travelled += (point - path[index - 1]).length
            ring = []
            for k in range(sides + 1):
                a = math.tau * k / sides
                out = u * math.cos(a) + v * math.sin(a)
                t = travelled * 0.55
                wave = abs((t % 2.0) - 1.0)
                ring.append((point + out * radii[index], out, (BARK[0] + 0.004 + 0.492 * k / sides, BARK[1] + 0.004 + 0.492 * wave)))
            rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            for k in range(sides):
                corner = (a[k], a[k + 1], b[k + 1], b[k])
                self.quad([c[0] for c in corner], [c[2] for c in corner], [c[1] for c in corner])

    def mesh(self, name):
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([tuple(v) for v in self.vertices], [], self.faces)
        layer = mesh.uv_layers.new(name="UVMap")
        at = 0
        for uvs in self.uvs:
            for uv in uvs:
                layer.data[at].uv = uv
                at += 1
        for polygon in mesh.polygons:
            polygon.use_smooth = True
        mesh.update()
        mesh.normals_split_custom_set_from_vertices([tuple(n.normalized()) for n in self.normals])
        obj = bpy.data.objects.new(name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        return obj


def hedge(level):
    rng = random.Random(4)
    build = Builder()
    half = Vector((1.02, 0.34, 0.56))
    core = Vector((0.93, 0.25, 0.49))
    centre = Vector((0, 0, 0.56))
    for axis in range(3):
        for sign in (-1, 1):
            if axis == 2 and sign < 0:
                continue
            n = Vector((0, 0, 0))
            n[axis] = sign
            u = Vector((1, 0, 0)) if axis != 0 else Vector((0, 1, 0))
            v = Vector((0, 0, 1)) if axis != 2 else Vector((0, 1, 0))
            if u.cross(v).dot(n) < 0:
                u = -u
            au = abs(u.dot(core))
            av = abs(v.dot(core))
            m = centre + n * core[axis]
            su, sv = min(1.0, au), min(1.0, av)
            corner = [m - u * au - v * av, m + u * au - v * av, m + u * au + v * av, m - u * au + v * av]
            build.quad(corner, [(DENSE[0] + 0.01, DENSE[1] + 0.01), (DENSE[0] + 0.01 + 0.48 * su, DENSE[1] + 0.01), (DENSE[0] + 0.01 + 0.48 * su, DENSE[1] + 0.01 + 0.48 * sv), (DENSE[0] + 0.01, DENSE[1] + 0.01 + 0.48 * sv)], [n] * 4)
    count, size = ((900, 0.27), (360, 0.40), (130, 0.60), (40, 0.95))[level]
    areas = [half.y * half.z * 2, half.x * half.z * 2, half.x * half.y]
    for _ in range(count):
        axis = rng.choices((0, 1, 2), weights=areas)[0]
        sign = 1 if axis == 2 or rng.random() < 0.5 else -1
        p = Vector((rng.uniform(-1, 1) * core.x, rng.uniform(-1, 1) * core.y, rng.uniform(-0.96, 1) * core.z))
        p[axis] = sign * core[axis]
        n = Vector((0, 0, 0))
        n[axis] = sign
        d = (n * rng.uniform(0.35, 0.9) + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.1, 1.0)))).normalized()
        soft = (n * 1.2 + Vector((p.x / half.x, p.y / half.y, p.z / half.z + 0.35)) * 0.6).normalized()
        build.twig(centre + p - n * size * 0.30, d, n, size * rng.uniform(0.75, 1.2), rng.choice(TWIGS), soft)
    return build.mesh("calilik_LOD%d" % level)


def tree(level):
    rng = random.Random(12)
    build = Builder()
    tips = []

    def grow(start, direction, length, radius, depth):
        steps = 4 if depth else 6
        path = [start]
        radii = [radius]
        d = direction.normalized()
        for i in range(steps):
            d = (d + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.25, 0.7))) * (0.16 if depth else 0.07)).normalized()
            path.append(path[-1] + d * length / steps)
            radii.append(radius * (1 - 0.62 * (i + 1) / steps))
        if depth <= (3, 2, 1, 0)[level]:
            build.limb(path, radii, max(3, (8, 6, 5, 4)[level] - depth))
        if depth >= 3:
            tips.append(path[-1])
            tips.append(path[-2])
            return
        children = (4, 3, 3)[depth]
        for i in range(children):
            at = 1.0 if i == 0 else rng.uniform(0.45, 0.95)
            index = min(steps - 1, int(at * steps))
            point = path[index].lerp(path[index + 1], at * steps - index) if at < 1 else path[-1]
            swing = rng.uniform(0, math.tau)
            out = Vector((math.cos(swing), math.sin(swing), rng.uniform(0.35, 0.9)))
            grow(point, d * 0.55 + out * (0.45 if i == 0 else 0.95), length * rng.uniform(0.55, 0.72), radii[index] * 0.66, depth + 1)

    grow(Vector((0, 0, -0.1)), Vector((0.03, 0.02, 1)), 2.7, 0.17, 0)
    crown = sum(tips, Vector()) / len(tips)
    count, size = ((620, 0.80), (270, 1.12), (100, 1.7), (34, 2.7))[level]
    for _ in range(count):
        p = rng.choice(tips) + Vector((rng.gauss(0, 0.30), rng.gauss(0, 0.30), rng.gauss(0, 0.24)))
        out = (p - crown)
        d = (out.normalized() * 0.8 + Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.9, 0.5)))).normalized()
        build.twig(p - d * size * 0.35, d, Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), 1.2)), size * rng.uniform(0.7, 1.15), rng.choice(TWIGS),
                   (out.normalized() + Vector((0, 0, 0.45))).normalized(), 0.24)
    return build.mesh("agac_LOD%d" % level)


def run():
    report = []
    for key, make in (("calilik", hedge), ("agac", tree)):
        pipeline.wipe()
        bpy.context.view_layer.update()
        lods = [make(level) for level in range(4)]
        material = bpy.data.materials.new(key)
        for obj in lods:
            obj.data.materials.append(material)
        bounds = [Vector(corner) for corner in lods[0].bound_box]
        report.append((key, [len(o.data.polygons) * 2 for o in lods], [round(max(b[i] for b in bounds) - min(b[i] for b in bounds), 2) for i in range(3)]))
        bpy.context.view_layer.update()
        pipeline.export(lods, pipeline.OUT / key / (key + ".fbx"))
    pipeline.wipe()
    return report
