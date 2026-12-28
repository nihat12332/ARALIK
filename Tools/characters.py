
"""ARALIK karakter hattı: insan ağı -> iskelet -> giysi -> doku pişirme -> ikili dışa aktarım (Blender içinde çalışır)."""
import json
import math
import struct
import time
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

W = Path(__file__).resolve().parents[1]
ART = W / "Assets/Art"
OUT = W / "Assets/Resources/Characters"
TEX = ART / "Characters"
SHOTS = W / "shots/chars"

# erkek gövdenin A-poz eklem noktaları (Blender: x sol+, y arka+, z yukarı)
JOINTS = {
    "root": (0, 0, 0),
    "pelvis": (0, 0.030, 0.885),
    "spine_01": (0, 0.010, 0.975),
    "spine_02": (0, 0.012, 1.085),
    "spine_03": (0, 0.028, 1.205),
    "neck_01": (0, 0.035, 1.395),
    "head": (0, -0.018, 1.485),
    "head_leaf": (0, -0.022, 1.560),
    "clavicle_l": (0.020, 0.005, 1.365),
    "upperarm_l": (0.178, 0.022, 1.335),
    "lowerarm_l": (0.290, 0.004, 1.085),
    "hand_l": (0.374, -0.066, 0.868),
    "thumb_01_l": (0.374, -0.092, 0.846),
    "thumb_02_l": (0.366, -0.128, 0.830),
    "thumb_03_l": (0.366, -0.150, 0.818),
    "thumb_04_leaf_l": (0.368, -0.174, 0.806),
    "index_01_l": (0.402, -0.126, 0.800),
    "index_02_l": (0.414, -0.143, 0.775),
    "index_03_l": (0.420, -0.154, 0.760),
    "index_04_leaf_l": (0.421, -0.165, 0.746),
    "middle_01_l": (0.409, -0.107, 0.792),
    "middle_02_l": (0.424, -0.122, 0.762),
    "middle_03_l": (0.430, -0.132, 0.740),
    "middle_04_leaf_l": (0.430, -0.142, 0.718),
    "ring_01_l": (0.411, -0.087, 0.788),
    "ring_02_l": (0.426, -0.098, 0.758),
    "ring_03_l": (0.431, -0.105, 0.738),
    "ring_04_leaf_l": (0.430, -0.112, 0.717),
    "pinky_01_l": (0.409, -0.067, 0.790),
    "pinky_02_l": (0.424, -0.067, 0.763),
    "pinky_03_l": (0.430, -0.065, 0.744),
    "pinky_04_leaf_l": (0.432, -0.063, 0.724),
    "thigh_l": (0.092, 0.002, 0.862),
    "calf_l": (0.142, 0.006, 0.462),
    "foot_l": (0.176, 0.062, 0.078),
    "ball_l": (0.214, -0.068, 0.018),
    "ball_leaf_l": (0.238, -0.130, 0.012),
}
for _name in [n for n in JOINTS if n.endswith("_l")]:
    _x, _y, _z = JOINTS[_name]
    JOINTS[_name[:-2] + "_r"] = (-_x, _y, _z)

REST = json.loads((W / "dl/extra/human/rest.json").read_text())
ORDER = REST["order"]
PARENT = REST["parent"]
KEEP = {"root", "pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "head", "clavicle_l", "clavicle_r"}
AIM = {"hand_l": "middle_01_l", "hand_r": "middle_01_r"}


def child_of(name):
    if name in AIM:
        return AIM[name]
    for other in ORDER:
        if PARENT[other] == name:
            return other
    return None


def link(obj):
    bpy.context.scene.collection.objects.link(obj)
    return obj


def only(obj, *extra):
    if bpy.context.object and bpy.context.object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    bpy.ops.object.select_all(action="DESELECT")
    for other in extra:
        other.select_set(True)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def coords(obj):
    out = np.empty(len(obj.data.vertices) * 3, dtype=np.float32)
    obj.data.vertices.foreach_get("co", out)
    return out.reshape(-1, 3).astype(np.float64)


def set_coords(obj, co):
    obj.data.vertices.foreach_set("co", np.asarray(co, dtype=np.float32).ravel())
    obj.data.update()


def weights(obj, names=None):
    names = names or ORDER
    index = {g.index: names.index(g.name) for g in obj.vertex_groups if g.name in names}
    out = np.zeros((len(obj.data.vertices), len(names)))
    for vertex in obj.data.vertices:
        for item in vertex.groups:
            column = index.get(item.group)
            if column is not None:
                out[vertex.index, column] = item.weight
    total = out.sum(1, keepdims=True)
    total[total == 0] = 1
    return out / total


def set_weights(obj, matrix, names=None):
    names = names or ORDER
    obj.vertex_groups.clear()
    for column, name in enumerate(names):
        rows = np.nonzero(matrix[:, column] > 0.004)[0]
        if len(rows) == 0:
            continue
        group = obj.vertex_groups.new(name=name)
        values = np.round(matrix[rows, column] * 250) / 250
        for value in np.unique(values):
            group.add(rows[values == value].tolist(), float(value), "REPLACE")


def make_armature(name, joints):
    data = bpy.data.armatures.new(name)
    obj = link(bpy.data.objects.new(name, data))
    only(obj)
    bpy.ops.object.mode_set(mode="EDIT")
    for joint in ORDER:
        if joint.find("leaf") >= 0 or joint == "root":
            continue
        bone = data.edit_bones.new(joint)
        bone.head = joints[joint]
        child = child_of(joint)
        bone.tail = joints[child] if child else Vector(joints[joint]) + Vector((0, 0, 0.1))
    for joint in ORDER:
        parent = PARENT[joint]
        if joint in data.edit_bones and parent in data.edit_bones:
            data.edit_bones[joint].parent = data.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    return obj


def prepare_bodies():
    """İki gövdeyi merkeze alır, eklemleri uydurur, otomatik ağırlık hesaplar."""
    male = None
    report = {}
    for key in ("male", "female"):
        obj = bpy.data.objects.get(f"BODY_{key}") or bpy.data.objects[f"GEO-body_{key}_realistic"]
        eyes = [
            bpy.data.objects.get(f"EYE_{key}_{s}") or bpy.data.objects[f"GEO-body_{key}_realistic.eye.{s}"]
            for s in "LR"
        ]
        for item in [obj] + eyes:
            matrix = item.matrix_world.copy()
            item.parent = None
            item.matrix_world = matrix
        bpy.context.view_layer.update()
        for item in [obj] + eyes:
            only(item)
            if item.data.users > 1:
                item.data = item.data.copy()
        co = coords(obj) @ np.array(obj.matrix_world)[:3, :3].T + np.array(obj.matrix_world)[:3, 3]
        shift = (co[:, 0].min() + co[:, 0].max()) / 2
        for item in [obj] + eyes:
            item.matrix_world = Matrix.Translation((-shift, 0, 0)) @ item.matrix_world
        bpy.context.view_layer.update()
        for item in [obj] + eyes:
            only(item)
            bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        co = coords(obj)
        if key == "male":
            male = co
            joints = {k: np.array(v, float) for k, v in JOINTS.items()}
        else:
            joints = {}
            for name, value in JOINTS.items():
                if name == "root":
                    joints[name] = np.zeros(3)
                    continue
                distance = np.linalg.norm(male - np.array(value), axis=1)
                near = np.argsort(distance)[:40]
                factor = 1.0 / (distance[near] + 0.01)
                joints[name] = np.array(value) + ((co[near] - male[near]) * factor[:, None]).sum(0) / factor.sum()
        multires = [m for m in obj.modifiers if m.type == "MULTIRES"]
        report[key] = {"multires": multires[0].total_levels if multires else 0, "verts": len(co)}
        clean = obj.copy()
        clean.data = obj.data.copy()
        clean.modifiers.clear()
        link(clean)
        arm = make_armature(f"Fit_{key}", {k: tuple(v) for k, v in joints.items()})
        only(arm, clean)
        bpy.ops.object.parent_set(type="ARMATURE_AUTO")
        matrix = weights(clean)
        empty = int((matrix.sum(1) < 0.5).sum())
        report[key]["empty"] = empty
        set_weights(obj, matrix)
        np.savez(W / f"dl/extra/human/{key}_fit.npz", w=matrix, names=np.array(ORDER), joints=np.array([joints[n] for n in ORDER]))
        bpy.data.objects.remove(clean, do_unlink=True)
        bpy.data.objects.remove(arm, do_unlink=True)
        obj.name = f"BODY_{key}"
        for eye, side in zip(eyes, "LR"):
            eye.name = f"EYE_{key}_{side}"
        for item in [obj] + eyes:
            item.hide_viewport = False
            item.hide_render = True
    return report


# ------------------------------------------------------------------ yardımcı geometri

def adjacency(obj):
    edges = np.empty(len(obj.data.edges) * 2, dtype=np.int32)
    obj.data.edges.foreach_get("vertices", edges)
    return edges.reshape(-1, 2)


def relax(co, edges, amount, iterations):
    """amount: köşe başına 0..1 yumuşatma ağırlığı"""
    count = len(co)
    degree = np.bincount(edges.ravel(), minlength=count).astype(float)
    degree[degree == 0] = 1
    out = co.copy()
    weight = np.broadcast_to(np.asarray(amount, float).reshape(-1, 1), (count, 1))
    for _ in range(iterations):
        total = np.zeros_like(out)
        for axis in range(out.shape[1]):
            total[:, axis] = np.bincount(edges[:, 0], out[edges[:, 1], axis], count)
            total[:, axis] += np.bincount(edges[:, 1], out[edges[:, 0], axis], count)
        out = out + (total / degree[:, None] - out) * weight * 0.6
    return out


def normals_of(obj):
    out = np.empty(len(obj.data.vertices) * 3, dtype=np.float32)
    obj.data.vertex_normals.foreach_get("vector", out)
    return out.reshape(-1, 3).astype(np.float64)


def smoothstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def limb(co, a, b):
    a = np.asarray(a, float)
    b = np.asarray(b, float)
    axis = b - a
    return ((co - a) @ axis) / (axis @ axis)


def fit(key):
    data = np.load(W / f"dl/extra/human/{key}_fit.npz")
    return {n: data["joints"][i].copy() for i, n in enumerate([str(x) for x in data["names"]])}


def duplicate(obj, name):
    copy = obj.copy()
    copy.data = obj.data.copy()
    copy.name = name
    copy.animation_data_clear()
    copy.hide_viewport = False
    copy.hide_render = False
    copy.hide_set(False) if copy.name in bpy.context.view_layer.objects else None
    link(copy)
    return copy


def apply_modifiers(obj):
    only(obj)
    for modifier in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=modifier.name)


def base_body(key, name):
    obj = duplicate(bpy.data.objects[f"BODY_{key}"], name)
    obj.modifiers.clear()
    obj.data.materials.clear()
    obj.data.uv_layers[0].name = "Atlas"
    return obj


def detailed_body(key, name, level):
    obj = duplicate(bpy.data.objects[f"BODY_{key}"], name)
    obj.data.materials.clear()
    obj.data.uv_layers[0].name = "Atlas"
    for modifier in list(obj.modifiers):
        if modifier.type == "MULTIRES":
            modifier.levels = min(level, modifier.total_levels)
            modifier.sculpt_levels = modifier.levels
            modifier.render_levels = modifier.levels
        else:
            obj.modifiers.remove(modifier)
    apply_modifiers(obj)
    return obj


def eyes_part(key, scale=1.0, offset=(0, 0, 0)):
    parts = []
    for side in "LR":
        eye = duplicate(bpy.data.objects[f"EYE_{key}_{side}"], f"part_eye_{side}")
        eye.data.materials.clear()
        eye.data.uv_layers[0].name = "Atlas"
        co = coords(eye)
        center = co.mean(0)
        set_coords(eye, center + (co - center) * scale + np.array(offset))
        bind(eye, "head")
        parts.append(eye)
    return parts


def bind(obj, joint):
    obj.vertex_groups.clear()
    group = obj.vertex_groups.new(name=joint)
    group.add(range(len(obj.data.vertices)), 1.0, "REPLACE")


def keep_faces(obj, mask):
    """Tüm köşeleri maskede olan yüzleri bırakır."""
    mesh = bmesh.new()
    mesh.from_mesh(obj.data)
    mesh.verts.ensure_lookup_table()
    doomed = [face for face in mesh.faces if not all(mask[v.index] for v in face.verts)]
    bmesh.ops.delete(mesh, geom=doomed, context="FACES")
    loose = [v for v in mesh.verts if not v.link_faces]
    bmesh.ops.delete(mesh, geom=loose, context="VERTS")
    mesh.to_mesh(obj.data)
    mesh.free()
    obj.data.update()


def boundary_loops(mesh):
    edges = {e for e in mesh.edges if e.is_boundary}
    loops = []
    while edges:
        edge = edges.pop()
        chain = [edge.verts[0], edge.verts[1]]
        while True:
            step = next((e for e in chain[-1].link_edges if e in edges), None)
            if step is None:
                break
            edges.discard(step)
            chain.append(step.other_vert(chain[-1]))
        if chain[0] == chain[-1]:
            chain.pop()
        loops.append(chain)
    return loops


def smooth_boundary(obj, iterations=10):
    """Kesim kenarlarındaki tırtıkları giderir."""
    mesh = bmesh.new()
    mesh.from_mesh(obj.data)
    for loop in boundary_loops(mesh):
        count = len(loop)
        if count < 6:
            continue
        points = np.array([tuple(v.co) for v in loop])
        for _ in range(iterations):
            points += ((np.roll(points, 1, 0) + np.roll(points, -1, 0)) * 0.5 - points) * 0.6
        for vertex, point in zip(loop, points):
            vertex.co = point
    mesh.to_mesh(obj.data)
    mesh.free()
    obj.data.update()


def lip(obj, depth=0.010):
    """Açık kenarları içe katlar; giysi kalınlıklı görünür."""
    mesh = bmesh.new()
    mesh.from_mesh(obj.data)
    mesh.normal_update()
    for loop in boundary_loops(mesh):
        center = sum((v.co for v in loop), Vector()) / len(loop)
        edges = [e for e in mesh.edges if e.is_boundary and e.verts[0] in loop and e.verts[1] in loop]
        extruded = bmesh.ops.extrude_edge_only(mesh, edges=edges)
        for item in extruded["geom"]:
            if isinstance(item, bmesh.types.BMVert):
                inward = (center - item.co).normalized()
                item.co += inward * depth
    mesh.to_mesh(obj.data)
    mesh.free()
    obj.data.update()


def extend(obj, pick, rings, target):
    """Seçilen açık halkayı halkalar halinde uzatır. target(t, taban_nokta, açı) -> yeni nokta"""
    mesh = bmesh.new()
    mesh.from_mesh(obj.data)
    uv = mesh.loops.layers.uv.verify()
    loops = boundary_loops(mesh)
    loop = min(loops, key=lambda chain: pick(np.mean([v.co for v in chain], axis=0), len(chain)))
    base = [v.co.copy() for v in loop]
    center = sum(base, Vector()) / len(base)
    angles = [math.atan2(p.y - center.y, p.x - center.x) for p in base]
    turn = sum(
        (base[i] - center).to_2d().angle_signed((base[(i + 1) % len(base)] - center).to_2d(), 0)
        for i in range(len(base))
    )
    previous = loop
    length = 0.0
    arc = [0.0]
    for i in range(len(base)):
        arc.append(arc[-1] + (base[(i + 1) % len(base)] - base[i]).length * 1.4)
    for ring in range(1, rings + 1):
        t = ring / rings
        current = [mesh.verts.new(target(t, base[i], angles[i])) for i in range(len(base))]
        step = (current[0].co - previous[0].co).length
        for i in range(len(base)):
            j = (i + 1) % len(base)
            face = mesh.faces.new((previous[i], previous[j], current[j], current[i]))
            values = ((arc[i], length), (arc[i + 1], length), (arc[i + 1], length + step), (arc[i], length + step))
            for corner, value in zip(face.loops, values):
                corner[uv].uv = (20 + value[0], 20 - value[1])
            face.smooth = True
        length += step
        previous = current
    mesh.normal_update()
    bmesh.ops.recalc_face_normals(mesh, faces=mesh.faces[:])
    mesh.to_mesh(obj.data)
    mesh.free()
    obj.data.update()


def subdivide(obj, levels, simple=False):
    modifier = obj.modifiers.new("Sub", "SUBSURF")
    modifier.levels = levels
    modifier.render_levels = levels
    modifier.subdivision_type = "SIMPLE" if simple else "CATMULL_CLARK"
    modifier.uv_smooth = "NONE"
    apply_modifiers(obj)


def simulate(obj, collider, frames=36, pin=None, shrink=-0.08, tension=18.0, bending=0.6, mass=0.25, pressure=0.0):
    scene = bpy.context.scene
    bump = collider.modifiers.new("Carp", "COLLISION")
    collider.collision.thickness_outer = 0.004
    collider.collision.cloth_friction = 12
    modifier = obj.modifiers.new("Kumas", "CLOTH")
    settings = modifier.settings
    settings.quality = 7
    settings.mass = mass
    settings.tension_stiffness = tension
    settings.compression_stiffness = tension
    settings.shear_stiffness = tension * 0.4
    settings.bending_stiffness = bending
    settings.air_damping = 2.0
    settings.shrink_min = shrink
    if pressure:
        settings.use_pressure = True
        settings.uniform_pressure_force = pressure
    if pin is not None:
        group = obj.vertex_groups.new(name="__pin")
        for value in np.unique(np.round(pin, 2)):
            if value <= 0:
                continue
            rows = np.nonzero(np.abs(pin - value) < 0.006)[0]
            group.add(rows.tolist(), float(value), "REPLACE")
        settings.vertex_group_mass = "__pin"
        settings.pin_stiffness = 1.0
    modifier.collision_settings.collision_quality = 3
    modifier.collision_settings.distance_min = 0.004
    modifier.point_cache.frame_start = 1
    modifier.point_cache.frame_end = frames
    start = time.time()
    for frame in range(1, frames + 1):
        scene.frame_set(frame)
    depsgraph = bpy.context.evaluated_depsgraph_get()
    evaluated = obj.evaluated_get(depsgraph)
    out = np.empty(len(evaluated.data.vertices) * 3, dtype=np.float32)
    evaluated.data.vertices.foreach_get("co", out)
    obj.modifiers.remove(modifier)
    if "__pin" in obj.vertex_groups:
        obj.vertex_groups.remove(obj.vertex_groups["__pin"])
    collider.modifiers.remove(collider.modifiers["Carp"])
    scene.frame_set(1)
    co = out.reshape(-1, 3).astype(np.float64)
    if not np.isfinite(co).all():
        print("kumaş çözümü bozuldu, ham biçim korunuyor")
        return
    set_coords(obj, co)
    print("kumaş", obj.name, len(co), round(time.time() - start, 1), "sn")


def deform(obj, joints, scales, new_joints):
    """Eklem başına (boy, kalınlık) ölçekleriyle orantı değiştirir."""
    co = coords(obj)
    matrix = weights(obj)
    out = np.zeros_like(co)
    for column, name in enumerate(ORDER):
        rows = matrix[:, column] > 0
        if not rows.any():
            continue
        out[rows] += matrix[rows, column:column + 1] * ((co[rows] - joints[name]) @ scale_matrix(name, joints, scales).T + new_joints[name])
    lost = matrix.sum(1) < 0.5
    out[lost] = co[lost]
    set_coords(obj, out)


def scale_matrix(name, joints, scales):
    stretch, thick = scales.get(name, (1.0, 1.0))
    if name in ("pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "head"):
        axis = np.array([0, 0, 1.0])
    else:
        child = child_of(name)
        axis = joints[child] - joints[name] if child else np.array([0, 0, 1.0])
        axis = axis / (np.linalg.norm(axis) + 1e-9)
    return np.eye(3) * thick + np.outer(axis, axis) * (stretch - thick)


def stretched(joints, scales):
    out = {}
    for name in ORDER:
        parent = PARENT[name]
        if parent is None or parent not in out:
            out[name] = joints[name].copy()
            continue
        out[name] = out[parent] + scale_matrix(parent, joints, scales) @ (joints[name] - joints[parent])
    foot = min(out["ball_l"][2], out["ball_r"][2]) - joints["ball_l"][2]
    for name in ORDER:
        if name != "root":
            out[name] = out[name] - np.array([0, 0, foot])
    return out


def import_prop(key, lod=0):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=str(ART / f"Props/{key}/{key}.fbx"))
    fresh = [o for o in bpy.data.objects if o not in before]
    chosen = next(o for o in fresh if o.type == "MESH" and o.name.split(".")[0].endswith(f"LOD{lod}"))
    matrix = chosen.matrix_world.copy()
    chosen.parent = None
    chosen.matrix_world = matrix
    for obj in fresh:
        if obj is not chosen:
            bpy.data.objects.remove(obj, do_unlink=True)
    only(chosen)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    chosen.data.uv_layers[0].name = "Src"
    atlas = chosen.data.uv_layers.new(name="Atlas")
    flat = np.empty(len(chosen.data.loops) * 2, dtype=np.float32)
    chosen.data.uv_layers["Src"].data.foreach_get("uv", flat)
    chosen.data.uv_layers["Atlas"].data.foreach_set("uv", flat)
    chosen.data.materials.clear()
    chosen.data.materials.append(prop_material(key))
    chosen.name = f"part_{key}"
    return chosen


def place(obj, scale=1.0, rotate=(0, 0, 0), move=(0, 0, 0), joint="head", center=True):
    co = coords(obj)
    if center:
        co = co - (co.min(0) + co.max(0)) / 2
    matrix = Matrix.Rotation(rotate[2], 3, "Z") @ Matrix.Rotation(rotate[1], 3, "Y") @ Matrix.Rotation(rotate[0], 3, "X")
    co = (co * np.asarray(scale)) @ np.array(matrix).T + np.asarray(move, float)
    set_coords(obj, co)
    bind(obj, joint)


# ------------------------------------------------------------------ malzemeler

class Graph:
    def __init__(self, name):
        old = bpy.data.materials.get(name)
        if old:
            bpy.data.materials.remove(old)
        self.mat = bpy.data.materials.new(name)
        self.mat.use_nodes = True
        self.tree = self.mat.node_tree
        self.tree.nodes.clear()
        self.position = self.attribute("rest")

    def node(self, kind, **props):
        node = self.tree.nodes.new(kind)
        for key, value in props.items():
            setattr(node, key, value)
        return node

    def plug(self, value, socket):
        if value is None:
            return
        if hasattr(value, "node"):
            self.tree.links.new(value, socket)
        elif socket.type == "RGBA" and len(value) == 3:
            socket.default_value = (*value, 1)
        else:
            socket.default_value = value

    def attribute(self, name):
        node = self.node("ShaderNodeAttribute", attribute_name=name)
        return node.outputs["Vector"]

    def scaled(self, vector, scale):
        node = self.node("ShaderNodeVectorMath", operation="MULTIPLY")
        self.plug(vector, node.inputs[0])
        node.inputs[1].default_value = scale if hasattr(scale, "__len__") else (scale,) * 3
        return node.outputs[0]

    def noise(self, scale, detail=5, rough=0.55, distortion=0.0, vector=None, stretch=None):
        node = self.node("ShaderNodeTexNoise")
        self.plug(self.scaled(vector or self.position, stretch or 1.0), node.inputs["Vector"])
        node.inputs["Scale"].default_value = scale
        node.inputs["Detail"].default_value = detail
        node.inputs["Roughness"].default_value = rough
        node.inputs["Distortion"].default_value = distortion
        return node.outputs[0]

    def voronoi(self, scale, feature="F1", vector=None, stretch=None, randomness=1.0):
        node = self.node("ShaderNodeTexVoronoi", feature=feature)
        self.plug(self.scaled(vector or self.position, stretch or 1.0), node.inputs["Vector"])
        node.inputs["Scale"].default_value = scale
        node.inputs["Randomness"].default_value = randomness
        return node.outputs["Distance"]

    def math(self, operation, a, b=0.0, c=None, clamp=False):
        node = self.node("ShaderNodeMath", operation=operation, use_clamp=clamp)
        self.plug(a, node.inputs[0])
        self.plug(b, node.inputs[1])
        if c is not None:
            self.plug(c, node.inputs[2])
        return node.outputs[0]

    def span(self, value, low, high, start=0.0, end=1.0):
        node = self.node("ShaderNodeMapRange", interpolation_type="SMOOTHSTEP")
        self.plug(value, node.inputs[0])
        node.inputs[1].default_value = low
        node.inputs[2].default_value = high
        node.inputs[3].default_value = start
        node.inputs[4].default_value = end
        return node.outputs[0]

    def mix(self, a, b, factor):
        node = self.node("ShaderNodeMix", data_type="RGBA")
        self.plug(factor, node.inputs[0])
        self.plug(a, node.inputs[6])
        self.plug(b, node.inputs[7])
        return node.outputs[2]

    def tint(self, a, b, factor=1.0):
        node = self.node("ShaderNodeMix", data_type="RGBA", blend_type="MULTIPLY")
        self.plug(factor, node.inputs[0])
        self.plug(a, node.inputs[6])
        self.plug(b, node.inputs[7])
        return node.outputs[2]

    def axis(self, which):
        node = self.node("ShaderNodeSeparateXYZ")
        self.plug(self.position, node.inputs[0])
        return node.outputs["XYZ".index(which)]

    def image(self, path, vector=None, colorspace="sRGB", projection="FLAT", extension="REPEAT", blend=0.25):
        node = self.node("ShaderNodeTexImage", projection=projection, extension=extension)
        node.image = bpy.data.images.load(str(path), check_existing=True)
        node.image.colorspace_settings.name = colorspace
        if projection == "BOX":
            node.projection_blend = blend
        if vector is not None:
            self.plug(vector, node.inputs[0])
        return node.outputs["Color"], node.outputs["Alpha"]

    def sheet(self, name, box, colorspace="sRGB"):
        """Ön/arka düzlem izdüşümü: box = (x0, x1, z0, z1)."""
        separate = self.node("ShaderNodeSeparateXYZ")
        self.plug(self.position, separate.inputs[0])
        u = self.span_linear(separate.outputs[0], box[0], box[1])
        v = self.span_linear(separate.outputs[2], box[2], box[3])
        combine = self.node("ShaderNodeCombineXYZ")
        self.plug(u, combine.inputs[0])
        self.plug(v, combine.inputs[1])
        return self.image(W / "Tools/overlays" / f"{name}.png", combine.outputs[0], colorspace, extension="CLIP")

    def span_linear(self, value, low, high):
        node = self.node("ShaderNodeMapRange", clamp=False)
        self.plug(value, node.inputs[0])
        node.inputs[1].default_value = low
        node.inputs[2].default_value = high
        return node.outputs[0]

    def facing(self):
        """1: öne bakan yüzey"""
        node = self.node("ShaderNodeNewGeometry")
        separate = self.node("ShaderNodeSeparateXYZ")
        self.plug(node.outputs["Normal"], separate.inputs[0])
        return self.span(separate.outputs[1], -0.12, 0.12, 1.0, 0.0)

    def cavity(self, distance=0.05):
        node = self.node("ShaderNodeAmbientOcclusion", samples=12, only_local=True)
        node.inputs["Distance"].default_value = distance
        return node.outputs["AO"]

    def finish(self, color, rough, metal=0.0, height=None, bump=0.4, distance=0.004, emission=None, tint=None, normal=None):
        out = self.node("ShaderNodeOutputMaterial", name="Cikis")
        shade = self.node("ShaderNodeEmission", name="P_COLOR")
        self.plug(color, shade.inputs[0])
        pack = self.node("ShaderNodeCombineColor")
        self.plug(self.cavity(0.12), pack.inputs[0])
        self.plug(rough, pack.inputs[1])
        self.plug(metal, pack.inputs[2])
        mask = self.node("ShaderNodeEmission", name="P_MASK")
        self.plug(pack.outputs[0], mask.inputs[0])
        glow = self.node("ShaderNodeEmission", name="P_EMIT")
        self.plug(emission if emission is not None else (0, 0, 0), glow.inputs[0])
        marker = self.node("ShaderNodeEmission", name="P_TINT")
        if tint is None:
            self.plug((0, 0, 0), marker.inputs[0])
        else:
            single = self.node("ShaderNodeCombineColor")
            for channel in range(3):
                self.plug(tint, single.inputs[channel])
            self.plug(single.outputs[0], marker.inputs[0])
        surface = self.node("ShaderNodeBsdfDiffuse", name="P_NORMAL")
        if height is not None:
            node = self.node("ShaderNodeBump")
            node.inputs["Strength"].default_value = bump
            node.inputs["Distance"].default_value = distance
            self.plug(height, node.inputs["Height"])
            if normal is not None:
                self.plug(normal, node.inputs["Normal"])
            self.plug(node.outputs[0], surface.inputs["Normal"])
        elif normal is not None:
            self.plug(normal, surface.inputs["Normal"])
        self.tree.links.new(shade.outputs[0], out.inputs[0])
        return self.mat


def route(mat, name):
    tree = mat.node_tree
    out = tree.nodes["Cikis"]
    tree.links.new(tree.nodes[name].outputs[0], out.inputs[0])


def prop_material(key):
    name = f"CH_{key}"
    if name in bpy.data.materials:
        return bpy.data.materials[name]
    g = Graph(name)
    uv = g.node("ShaderNodeUVMap", uv_map="Src").outputs[0]
    folder = ART / "Props" / key
    color, alpha = g.image(folder / f"{key}_B.png", uv)
    mask, _ = g.image(folder / f"{key}_M.png", uv, "Non-Color")
    normal, _ = g.image(folder / f"{key}_N.png", uv, "Non-Color")
    parts = g.node("ShaderNodeSeparateColor")
    g.plug(mask, parts.inputs[0])
    bent = g.node("ShaderNodeNormalMap", uv_map="Src")
    g.plug(normal, bent.inputs["Color"])
    return g.finish(color, parts.outputs[1], parts.outputs[2], normal=bent.outputs[0])


# ------------------------------------------------------------------ ortak bileşen malzemeleri

def overlay(g, base, height, front, back=None, box=(-0.5, 0.5, 0.0, 1.75), relief=1.0):
    color, alpha = g.sheet(front, box)
    level, inside = g.sheet(front + "_h", box, "Non-Color")
    facing = g.facing()
    strength = g.math("MULTIPLY", alpha, facing)
    out = g.mix(base, color, strength)
    bw = g.math("MULTIPLY", g.math("SUBTRACT", level, 0.5), inside)
    lift = g.math("MULTIPLY", bw, g.math("MULTIPLY", facing, relief))
    cover = strength
    if back:
        color2, alpha2 = g.sheet(back, box)
        level2, inside2 = g.sheet(back + "_h", box, "Non-Color")
        behind = g.math("SUBTRACT", 1.0, facing)
        strength2 = g.math("MULTIPLY", alpha2, behind)
        out = g.mix(out, color2, strength2)
        lift = g.math("ADD", lift, g.math("MULTIPLY", g.math("MULTIPLY", g.math("SUBTRACT", level2, 0.5), inside2), g.math("MULTIPLY", behind, relief)))
        cover = g.math("ADD", cover, strength2)
    total = g.math("ADD", height, lift)
    return out, total, cover


def fabric(name, color, dirt=(0.05, 0.045, 0.035), dirty=0.5, rough=0.86, weave=1.0, front=None, back=None, box=None, tintable=False, fade=0.25):
    g = Graph(name)
    broad = g.noise(5.0, 6, 0.6)
    fine = g.noise(60.0, 4, 0.6)
    tone = g.mix(color, tuple(min(1.0, c * (1.0 + fade) + 0.012) for c in color), g.span(broad, 0.35, 0.7))
    thread = g.math("ADD", g.math("SINE", g.math("MULTIPLY", g.math("ADD", g.axis("X"), g.axis("Z")), 1700.0)), g.math("SINE", g.math("MULTIPLY", g.math("SUBTRACT", g.axis("Z"), g.axis("X")), 1700.0)))
    height = g.math("ADD", g.math("MULTIPLY", thread, 0.05 * weave), g.math("MULTIPLY", fine, 0.18))
    tint = None
    if front:
        tone, height, cover = overlay(g, tone, height, front, back, box or (-0.5, 0.5, 0.0, 1.75), 1.6)
        if tintable:
            tint = g.math("SUBTRACT", 1.0, cover, clamp=True)
    low = g.span(g.axis("Z"), 0.75, 0.02)
    grime = g.math("MULTIPLY", g.span(g.noise(7.0, 8, 0.7, 0.4), 0.42, 0.72), dirty, clamp=True)
    grime = g.math("ADD", grime, g.math("MULTIPLY", g.math("MULTIPLY", low, dirty), g.noise(22.0, 6, 0.7)), clamp=True)
    cavity = g.math("MULTIPLY", g.math("SUBTRACT", 1.0, g.cavity(0.03)), 0.8, clamp=True)
    tone = g.mix(tone, dirt, grime)
    tone = g.mix(tone, tuple(c * 0.35 for c in color), cavity)
    roughness = g.math("ADD", rough, g.math("MULTIPLY", g.math("SUBTRACT", broad, 0.5), 0.2), clamp=True)
    return g.finish(tone, roughness, 0.0, height, 0.35, 0.0016, tint=tint)


def skin(name, base, blotch, vein, amount=0.35, rough=0.55, wet=0.0, pores=1.0):
    g = Graph(name)
    patches = g.noise(7.0, 7, 0.62, 0.6)
    small = g.noise(38.0, 5, 0.6)
    edge = g.voronoi(11.0, "DISTANCE_TO_EDGE", g.position)
    warp = g.math("ADD", edge, g.math("MULTIPLY", g.math("SUBTRACT", small, 0.5), 0.12))
    line = g.span(warp, 0.05, 0.0)
    tone = g.mix(base, blotch, g.span(patches, 0.42, 0.68))
    tone = g.mix(tone, vein, g.math("MULTIPLY", line, amount))
    cavity = g.math("SUBTRACT", 1.0, g.cavity(0.02))
    tone = g.mix(tone, tuple(c * 0.25 for c in blotch), g.math("MULTIPLY", cavity, 0.9, clamp=True))
    height = g.math("ADD", g.math("MULTIPLY", g.noise(170.0, 3, 0.6), 0.5 * pores), g.math("MULTIPLY", line, 0.35))
    roughness = g.math("SUBTRACT", g.math("ADD", rough, g.math("MULTIPLY", small, 0.16)), wet * 0.3, clamp=True)
    return g.finish(tone, roughness, 0.0, height, 0.45, 0.0016)


def rubber(name, color, rough=0.6, dirty=0.35):
    g = Graph(name)
    dust = g.span(g.noise(14.0, 8, 0.7), 0.45, 0.75)
    tone = g.mix(color, tuple(min(1, c * 2.4 + 0.05) for c in color), g.math("MULTIPLY", dust, dirty))
    height = g.math("ADD", g.noise(120.0, 4, 0.6), g.math("MULTIPLY", g.voronoi(90.0), 0.4))
    return g.finish(tone, g.math("ADD", rough, g.math("MULTIPLY", dust, 0.2), clamp=True), 0.0, height, 0.35, 0.0014)


def metal(name, color, rough=0.45, rust=0.4):
    g = Graph(name)
    spot = g.math("MULTIPLY", g.span(g.noise(26.0, 9, 0.72, 0.5), 0.45, 0.68), rust, clamp=True)
    tone = g.mix(color, (0.16, 0.065, 0.025), spot)
    return g.finish(tone, g.math("ADD", rough, g.math("MULTIPLY", spot, 0.4), clamp=True), g.math("SUBTRACT", 0.85, g.math("MULTIPLY", spot, 0.8), clamp=True), g.noise(90.0, 5, 0.6), 0.3, 0.001)


def hair_material(name, color, rough=0.32):
    g = Graph(name)
    uv = g.node("ShaderNodeUVMap", uv_map="Src").outputs[0]
    strand = g.noise(1.0, 5, 0.7, 0.0, uv, (240.0, 5.0, 1.0))
    tone = g.mix(tuple(c * 0.35 for c in color), color, strand)
    return g.finish(tone, g.math("ADD", rough, g.math("MULTIPLY", strand, 0.25)), 0.0, strand, 0.9, 0.002)


# ------------------------------------------------------------------ giysi üretimi

class Body:
    def __init__(self, key):
        self.key = key
        self.joints = fit(key)
        self.source = bpy.data.objects[f"BODY_{key}"]
        self.co = coords(self.source)
        self.w = weights(self.source)
        self.edges = adjacency(self.source)
        self.normal = normals_of(self.source)
        j = self.joints
        side = np.abs(self.co) * np.array([1, 0, 0]) + self.co * np.array([0, 1, 1])
        self.arm = self.sum("upperarm", "lowerarm", "hand", "index", "middle", "ring", "pinky", "thumb") > 0.5
        self.hand = self.sum("hand", "index", "middle", "ring", "pinky", "thumb") > 0.5
        self.fore = limb(side, j["lowerarm_l"], j["hand_l"])
        self.upper = limb(side, j["upperarm_l"], j["lowerarm_l"])
        self.leg = self.sum("thigh", "calf", "foot", "ball") > 0.5
        self.foot = self.sum("foot", "ball") > 0.5
        self.head = self.sum("head") > 0.5
        self.z = self.co[:, 2]

    def sum(self, *stems):
        columns = [i for i, n in enumerate(ORDER) if any(n == s or n.startswith(s + "_") for s in stems)]
        return self.w[:, columns].sum(1)

    def shell(self, name, mask, offset, smooth=10, minimum=0.006, material=None, sculpt=None):
        obj = base_body(self.key, name)
        soft = relax(self.co, self.edges, 1.0, smooth)
        set_coords(obj, soft)
        direction = normals_of(obj)
        amount = offset if np.isscalar(offset) else np.asarray(offset).reshape(-1, 1)
        out = soft + direction * amount
        for _ in range(3):
            gap = ((out - self.co) * self.normal).sum(1, keepdims=True)
            out += self.normal * np.clip(minimum - gap, 0, 0.05)
        if sculpt:
            out = sculpt(out)
        set_coords(obj, out)
        keep_faces(obj, mask)
        if material:
            obj.data.materials.append(material)
        return obj


def ring_pin(obj, tests):
    """tests: (merkez, yarıçap, ağırlık) küreleri ya da co->ağırlık işlevleri"""
    co = coords(obj)
    pin = np.zeros(len(co))
    for test in tests:
        pin = np.maximum(pin, test(co))
    return pin


def collider_for(body, extra=0.0, smooth=4):
    obj = base_body(body.key, "carpisma")
    co = relax(body.co, body.edges, 1.0, smooth) if smooth else body.co
    set_coords(obj, co + body.normal * extra)
    return obj


def skirt_weights(obj, body, top, hem_share=0.55):
    """Etek/palto ucunu kalça ve bacaklara yumuşak dağıtır."""
    co = coords(obj)
    matrix = weights(obj)
    lost = np.nonzero(matrix.sum(1) < 0.5)[0]
    if len(lost) == 0:
        return
    point = co[lost]
    knee = body.joints["calf_l"][2]
    drop = smoothstep(top, 0.20, point[:, 2])
    side = smoothstep(-0.13, 0.13, point[:, 0])
    below = smoothstep(knee + 0.12, knee - 0.22, point[:, 2])
    share = drop * hem_share
    index = {n: i for i, n in enumerate(ORDER)}
    matrix[lost] = 0
    matrix[lost, index["pelvis"]] = 1 - share
    for name, amount in (("l", side), ("r", 1 - side)):
        matrix[lost, index[f"thigh_{name}"]] = share * amount * (1 - below * 0.7)
        matrix[lost, index[f"calf_{name}"]] = share * amount * below * 0.7
    set_weights(obj, matrix)


def tube(name, points, radius, sides=8, material=None, joint=None, caps=True):
    points = [Vector(p) for p in points]
    mesh = bpy.data.meshes.new(name)
    vertices = []
    faces = []
    previous = None
    normal = Vector((0, 0, 1))
    uvs = []
    length = 0
    for i, point in enumerate(points):
        ahead = points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]
        ahead.normalize()
        normal = (normal - ahead * normal.dot(ahead))
        if normal.length < 1e-4:
            normal = ahead.orthogonal()
        normal.normalize()
        across = ahead.cross(normal)
        r = radius[i] if hasattr(radius, "__len__") else radius
        if i:
            length += (point - points[i - 1]).length
        for s in range(sides):
            a = 2 * math.pi * s / sides
            vertices.append(point + normal * math.cos(a) * r + across * math.sin(a) * r)
    for i in range(len(points) - 1):
        for s in range(sides):
            a = i * sides + s
            b = i * sides + (s + 1) % sides
            faces.append((a, b, b + sides, a + sides))
    if caps:
        faces.append(tuple(range(sides))[::-1])
        faces.append(tuple(range((len(points) - 1) * sides, len(points) * sides)))
    mesh.from_pydata([tuple(v) for v in vertices], [], faces)
    obj = link(bpy.data.objects.new(name, mesh))
    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    unwrap(obj)
    if material:
        mesh.materials.append(material)
    if joint:
        bind(obj, joint)
    return obj


def unwrap(obj):
    if "Atlas" not in obj.data.uv_layers:
        obj.data.uv_layers.new(name="Atlas")
    only(obj)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=1.15, island_margin=0.01)
    bpy.ops.object.mode_set(mode="OBJECT")


def rounded_box(name, size, center, material, joint, bevel=0.03, rotate=0.0, bulge=0.0):
    mesh = bmesh.new()
    bmesh.ops.create_cube(mesh, size=1.0)
    for vertex in mesh.verts:
        vertex.co = Vector((vertex.co.x * size[0], vertex.co.y * size[1], vertex.co.z * size[2]))
    bmesh.ops.bevel(mesh, geom=mesh.edges[:], offset=bevel, segments=4, profile=0.6, affect="EDGES")
    if bulge:
        bmesh.ops.subdivide_edges(mesh, edges=mesh.edges[:], cuts=2, use_grid_fill=True)
        for vertex in mesh.verts:
            spread = (1 - abs(vertex.co.x) / size[0]) * (1 - abs(vertex.co.z) / size[2])
            vertex.co.y += math.copysign(bulge * spread, vertex.co.y)
    turn = Matrix.Rotation(rotate, 3, "X")
    for vertex in mesh.verts:
        vertex.co = turn @ vertex.co + Vector(center)
    data = bpy.data.meshes.new(name)
    mesh.to_mesh(data)
    mesh.free()
    obj = link(bpy.data.objects.new(name, data))
    data.polygons.foreach_set("use_smooth", [True] * len(data.polygons))
    data.materials.append(material)
    unwrap(obj)
    bind(obj, joint)
    return obj


def ribbon(name, path, width, thickness, surface, material, weight_from=None, lift=0.004):
    """Yüzeye yapışan kayış."""
    from mathutils.bvhtree import BVHTree
    tree = BVHTree.FromObject(surface, bpy.context.evaluated_depsgraph_get())
    dense = []
    for a, b in zip(path[:-1], path[1:]):
        a = Vector(a)
        b = Vector(b)
        steps = max(2, int((b - a).length / 0.02))
        for s in range(steps):
            dense.append(a.lerp(b, s / steps))
    dense.append(Vector(path[-1]))
    vertices = []
    faces = []
    for i, point in enumerate(dense):
        ahead = (dense[min(i + 1, len(dense) - 1)] - dense[max(i - 1, 0)]).normalized()
        location, normal, _, _ = tree.find_nearest(point)
        if normal.dot(point - location) < 0 and (point - location).length > 0.03:
            normal = -normal
        across = ahead.cross(normal).normalized()
        base = location + normal * lift
        for u, v in ((-0.5, 0), (-0.42, 1), (0.42, 1), (0.5, 0)):
            vertices.append(tuple(base + across * width * u + normal * thickness * v))
    for i in range(len(dense) - 1):
        for s in range(3):
            a = i * 4 + s
            faces.append((a, a + 1, a + 5, a + 4))
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices, [], faces)
    obj = link(bpy.data.objects.new(name, data))
    data.polygons.foreach_set("use_smooth", [True] * len(data.polygons))
    data.materials.append(material)
    unwrap(obj)
    if weight_from:
        nearest_weights(obj, weight_from)
    return obj


def nearest_weights(obj, body):
    from mathutils.kdtree import KDTree
    tree = KDTree(len(body.co))
    for i, point in enumerate(body.co):
        tree.insert(point, i)
    tree.balance()
    rows = []
    for point in coords(obj):
        found = tree.find_n(point, 6)
        factor = np.array([1.0 / (d + 0.002) for _, _, d in found])
        rows.append((body.w[[i for _, i, _ in found]] * factor[:, None]).sum(0) / factor.sum())
    set_weights(obj, np.array(rows))


def strands(name, body, roots, length, width, material, seed=1, push=0.35, clump=0.5, surface=None, segments=13, drift=(0, 0, 0)):
    """Islak saç tutamları: başı ve omuzları saran şeritler."""
    from mathutils.bvhtree import BVHTree
    tree = BVHTree.FromObject(surface, bpy.context.evaluated_depsgraph_get())
    rng = np.random.default_rng(seed)
    vertices = []
    faces = []
    uvs = []
    for number, (origin, normal) in enumerate(roots):
        point = Vector(origin) + Vector(normal) * 0.004
        total = length * rng.uniform(0.7, 1.05)
        heading = (Vector(normal) * push + Vector((rng.normal(0, 0.12), rng.normal(0, 0.12), -0.35)) + Vector(drift)).normalized()
        half = width * rng.uniform(0.7, 1.3)
        phase = rng.uniform(0, 6.28)
        start = len(vertices)
        for s in range(segments + 1):
            t = s / segments
            location, out, _, distance = tree.find_nearest(point)
            offset = point - location
            if offset.dot(out) < 0.006 + number * 0.00002:
                point = location + out * (0.006 + (number % 7) * 0.0012)
            across = heading.cross(out)
            if across.length < 1e-4:
                across = Vector((1, 0, 0))
            across.normalize()
            taper = (1 - t ** 2.2) * half + 0.0008
            sway = across * math.sin(phase + t * 5) * 0.004
            vertices.append(tuple(point + across * taper + sway))
            vertices.append(tuple(point + out * 0.0025 + sway))
            vertices.append(tuple(point - across * taper + sway))
            for u in (0.0, 0.5, 1.0):
                uvs.append((u + number * 1.37, t * total * 10 + phase))
            heading = (heading * 0.62 + Vector((0, 0, -1)) * 0.42 + Vector((rng.normal(0, 0.05), rng.normal(0, 0.05), 0))).normalized()
            point = point + heading * (total / segments)
        for s in range(segments):
            a = start + s * 3
            faces.append((a, a + 1, a + 4, a + 3))
            faces.append((a + 1, a + 2, a + 5, a + 4))
    data = bpy.data.meshes.new(name)
    data.from_pydata(vertices, [], faces)
    obj = link(bpy.data.objects.new(name, data))
    data.polygons.foreach_set("use_smooth", [True] * len(data.polygons))
    data.materials.append(material)
    src = data.uv_layers.new(name="Src")
    loops = np.empty(len(data.loops), dtype=np.int32)
    data.loops.foreach_get("vertex_index", loops)
    flat = np.array(uvs, dtype=np.float32)[loops]
    src.data.foreach_set("uv", flat.ravel())
    atlas = data.uv_layers.new(name="Atlas")
    data.uv_layers["Atlas"].data.foreach_set("uv", (flat * np.array([0.02, 0.10])).ravel())
    co = coords(obj)
    matrix = np.zeros((len(co), len(ORDER)))
    neck = body.joints["neck_01"][2]
    fall = smoothstep(neck + 0.03, neck - 0.20, co[:, 2]) * 0.75
    matrix[:, ORDER.index("head")] = 1 - fall
    matrix[:, ORDER.index("spine_03")] = fall
    set_weights(obj, matrix)
    return obj


# ------------------------------------------------------------------ son işlemler

def finalize(key, parts, joints, new_joints=None, scales=None, targets=(15000, 7500, 3200, 1300), size=2048, rigid=(), glow=False, sway=None):
    start = time.time()
    for part in parts:
        mesh = part.data
        if "rest" in mesh.attributes:
            mesh.attributes.remove(mesh.attributes["rest"])
        layer = mesh.attributes.new("rest", "FLOAT_VECTOR", "POINT")
        flat = np.empty(len(mesh.vertices) * 3, dtype=np.float32)
        mesh.vertices.foreach_get("co", flat)
        mesh.attributes["rest"].data.foreach_set("vector", flat)
        if "Src" not in mesh.uv_layers:
            mesh.uv_layers.new(name="Src")
        mesh.uv_layers.active = mesh.uv_layers["Atlas"]
        mesh.uv_layers["Atlas"].active_render = True
        if scales and part not in rigid:
            deform(part, joints, scales, new_joints)
    only(parts[0], *parts[1:])
    bpy.ops.object.join()
    high = bpy.context.object
    high.name = f"{key}_yuksek"
    high.parent = None
    mesh = high.data
    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    mesh.uv_layers.active = mesh.uv_layers["Atlas"]
    only(high)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, margin=0.0025, margin_method="FRACTION")
    bpy.ops.object.mode_set(mode="OBJECT")
    flat = np.empty(len(mesh.loops) * 2, dtype=np.float32)
    mesh.uv_layers["Atlas"].data.foreach_get("uv", flat)
    flat = flat.reshape(-1, 2)
    flat -= np.floor(flat.mean(0))
    low_corner = flat.min(0)
    span = max(1.0, float((flat.max(0) - low_corner).max()))
    if span > 1.0001 or low_corner.min() < -0.0001:
        flat = (flat - low_corner) / span
    mesh.uv_layers["Atlas"].data.foreach_set("uv", flat.ravel())
    print(key, "yüksek", len(mesh.polygons), "uv", flat.min(0).round(3), flat.max(0).round(3), round(time.time() - start, 1), "sn")

    lods = []
    source = high
    for level, target in enumerate(targets):
        low = duplicate(source, f"{key}_LOD{level}")
        count = sum(len(p.vertices) - 2 for p in low.data.polygons)
        if count > target:
            modifier = low.modifiers.new("Azalt", "DECIMATE")
            modifier.ratio = target / count
            modifier.use_collapse_triangulate = True
        else:
            low.modifiers.new("Ucgen", "TRIANGULATE")
        apply_modifiers(low)
        lods.append(low)
        source = low

    TEX.mkdir(parents=True, exist_ok=True)
    folder = TEX / key
    folder.mkdir(parents=True, exist_ok=True)
    target = lods[0]
    target.data.materials.clear()
    bake = bpy.data.materials.new(f"{key}_pisir")
    bake.use_nodes = True
    target.data.materials.append(bake)
    target.data.polygons.foreach_set("material_index", [0] * len(target.data.polygons))
    holder = bake.node_tree.nodes.new("ShaderNodeTexImage")
    bake.node_tree.nodes.active = holder
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    gpu()
    scene.cycles.use_denoising = False
    scene.render.bake.use_selected_to_active = True
    scene.render.bake.cage_extrusion = 0.008
    scene.render.bake.max_ray_distance = 0.03
    scene.render.bake.margin = 6
    scene.render.bake.use_clear = True
    results = {}
    passes = [("P_COLOR", "sRGB", 6), ("P_MASK", "Non-Color", 24), ("P_TINT", "Non-Color", 2), ("P_NORMAL", "Non-Color", 6)]
    if glow:
        passes.append(("P_EMIT", "sRGB", 6))
    for name, space, samples in passes:
        picture = bpy.data.images.new(f"{key}_{name}", size, size, alpha=False, float_buffer=False)
        picture.colorspace_settings.name = space
        holder.image = picture
        for material in high.data.materials:
            route(material, name)
        scene.cycles.samples = samples
        only(target, high)
        kind = "NORMAL" if name == "P_NORMAL" else "EMIT"
        bpy.ops.object.bake(type=kind, use_selected_to_active=True, cage_extrusion=0.008, max_ray_distance=0.03, margin=6)
        flat = np.empty(size * size * 4, dtype=np.float32)
        picture.pixels.foreach_get(flat)
        results[name] = flat.reshape(size, size, 4)
    color = results["P_COLOR"].copy()
    color[..., 3] = 1.0 - results["P_TINT"][..., 0]
    save_pixels(color, folder / f"{key}_B.png", "sRGB")
    save_pixels(results["P_MASK"], folder / f"{key}_M.png", "Non-Color")
    save_pixels(results["P_NORMAL"], folder / f"{key}_N.png", "Non-Color")
    if glow:
        save_pixels(results["P_EMIT"], folder / f"{key}_E.png", "sRGB")
    export_character(key, lods, new_joints or joints)
    preview(key, lods[0], folder, glow)
    print(key, "bitti", [sum(len(p.vertices) - 2 for p in l.data.polygons) for l in lods], round(time.time() - start, 1), "sn")
    for obj in lods + [high]:
        data = obj.data
        bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.meshes.remove(data)
    for picture in list(bpy.data.images):
        if picture.name.startswith(f"{key}_P_") or picture.name.startswith("gecici"):
            bpy.data.images.remove(picture)


def gpu():
    scene = bpy.context.scene
    preferences = bpy.context.preferences.addons["cycles"].preferences
    if preferences.compute_device_type not in ("OPTIX", "CUDA"):
        preferences.compute_device_type = "OPTIX"
        preferences.get_devices()
        for device in preferences.devices:
            device.use = device.type != "CPU"
    scene.cycles.device = "GPU"


def save_pixels(pixels, path, space):
    height, width = pixels.shape[:2]
    picture = bpy.data.images.new("gecici", width, height, alpha=True, float_buffer=False)
    picture.alpha_mode = "CHANNEL_PACKED"
    picture.colorspace_settings.name = space
    picture.pixels.foreach_set(np.clip(pixels, 0, 1).astype(np.float32).ravel())
    picture.filepath_raw = str(path)
    picture.file_format = "PNG"
    picture.save()
    bpy.data.images.remove(picture)


def to_unity(co):
    return np.stack([-co[:, 0], co[:, 2], -co[:, 1]], 1)


def minimal_rotation(a, b):
    a = a / np.linalg.norm(a)
    b = b / np.linalg.norm(b)
    cross = np.cross(a, b)
    cosine = float(a @ b)
    if cosine < -0.9999:
        return np.eye(3)
    skew = np.array([[0, -cross[2], cross[1]], [cross[2], 0, -cross[0]], [-cross[1], cross[0], 0]])
    return np.eye(3) + skew + skew @ skew / (1 + cosine)


def bind_pose(joints):
    """Birim: Unity uzayı. Eklem küresel dönüşleri ve konumları."""
    flip = np.diag([-1.0, 1.0, 1.0])
    rotation = {}
    position = {}
    for name in ORDER:
        x, y, z = joints[name]
        position[name] = np.array([-x, z, -y])
        rest = flip @ np.array(REST["rotation"][name]) @ flip
        child = child_of(name)
        if name in KEEP or child is None:
            rotation[name] = rest if name in KEEP or PARENT[name] is None else None
            continue
        a = flip @ (np.array(REST["position"][child]) - np.array(REST["position"][name]))
        cx, cy, cz = joints[child]
        b = np.array([-cx, cz, -cy]) - position[name]
        rotation[name] = minimal_rotation(a, b) @ rest
    for name in ORDER:
        if rotation[name] is None:
            parent = PARENT[name]
            relative = (flip @ np.array(REST["rotation"][parent]) @ flip).T @ (flip @ np.array(REST["rotation"][name]) @ flip)
            rotation[name] = rotation[parent] @ relative
    return rotation, position


def quaternion_of(matrix):
    q = Matrix(matrix.tolist()).to_quaternion()
    return (q.x, q.y, q.z, q.w)


def export_character(key, lods, joints):
    OUT.mkdir(parents=True, exist_ok=True)
    rotation, position = bind_pose(joints)
    blob = [b"ARKR", struct.pack("<i", 1), struct.pack("<i", len(ORDER))]
    for name in ORDER:
        parent = PARENT[name]
        if parent is None:
            local_position = position[name]
            local_rotation = rotation[name]
        else:
            local_position = rotation[parent].T @ (position[name] - position[parent])
            local_rotation = rotation[parent].T @ rotation[name]
        text = name.encode()
        blob.append(struct.pack("<B", len(text)) + text)
        blob.append(struct.pack("<h", ORDER.index(parent) if parent else -1))
        blob.append(struct.pack("<3f", *local_position))
        blob.append(struct.pack("<4f", *quaternion_of(local_rotation)))
    top = max(coords(lods[0])[:, 2])
    blob.append(struct.pack("<2f", float(top), float(position["pelvis"][1])))
    blob.append(struct.pack("<i", len(lods)))
    for obj in lods:
        mesh = obj.data
        mesh.uv_layers.active = mesh.uv_layers["Atlas"]
        mesh.calc_tangents(uvmap="Atlas")
        count = len(mesh.loops)
        index = np.empty(count, dtype=np.int32)
        mesh.loops.foreach_get("vertex_index", index)
        normal = np.empty(count * 3, dtype=np.float32)
        mesh.loops.foreach_get("normal", normal)
        tangent = np.empty(count * 3, dtype=np.float32)
        mesh.loops.foreach_get("tangent", tangent)
        sign = np.empty(count, dtype=np.float32)
        mesh.loops.foreach_get("bitangent_sign", sign)
        uv = np.empty(count * 2, dtype=np.float32)
        mesh.uv_layers["Atlas"].data.foreach_get("uv", uv)
        normal = normal.reshape(-1, 3)
        tangent = tangent.reshape(-1, 3)
        uv = uv.reshape(-1, 2)
        row = np.concatenate([index[:, None].astype(np.float64), np.round(normal, 2), np.round(uv, 5), sign[:, None]], 1)
        _, first, inverse = np.unique(row, axis=0, return_index=True, return_inverse=True)
        inverse = inverse.ravel()
        co = to_unity(coords(obj))[index[first]]
        n = to_unity(normal[first].astype(np.float64))
        t = to_unity(tangent[first].astype(np.float64))
        matrix = weights(obj)[index[first]]
        best = np.argsort(-matrix, axis=1)[:, :4]
        value = np.take_along_axis(matrix, best, 1)
        value[value.sum(1) < 1e-6] = np.array([1, 0, 0, 0])
        value = value / value.sum(1, keepdims=True)
        triangles = inverse.reshape(-1, 3)[:, ::-1].astype(np.uint16 if len(first) < 65535 else np.uint32)
        blob.append(struct.pack("<ii", len(first), triangles.size))
        blob.append(co.astype("<f4").tobytes())
        blob.append(n.astype("<f4").tobytes())
        blob.append(np.concatenate([t, -sign[first][:, None]], 1).astype("<f4").tobytes())
        blob.append(uv[first].astype("<f4").tobytes())
        blob.append(best.astype(np.uint8).tobytes())
        blob.append(value.astype("<f4").tobytes())
        blob.append(triangles.astype("<u2").tobytes())
    (OUT / f"{key}.bytes").write_bytes(b"".join(blob))


def preview(key, obj, folder, glow):
    SHOTS.mkdir(parents=True, exist_ok=True)
    scene = bpy.context.scene
    mat = bpy.data.materials.new(f"{key}_onizleme")
    mat.use_nodes = True
    tree = mat.node_tree
    principled = next(n for n in tree.nodes if n.type == "BSDF_PRINCIPLED")
    loaded = []

    def texture(suffix, space):
        node = tree.nodes.new("ShaderNodeTexImage")
        node.image = bpy.data.images.load(str(folder / f"{key}_{suffix}.png"))
        node.image.alpha_mode = "CHANNEL_PACKED"
        node.image.colorspace_settings.name = space
        loaded.append(node.image)
        return node.outputs["Color"]

    tree.links.new(texture("B", "sRGB"), principled.inputs["Base Color"])
    split = tree.nodes.new("ShaderNodeSeparateColor")
    tree.links.new(texture("M", "Non-Color"), split.inputs[0])
    tree.links.new(split.outputs[1], principled.inputs["Roughness"])
    tree.links.new(split.outputs[2], principled.inputs["Metallic"])
    bend = tree.nodes.new("ShaderNodeNormalMap")
    tree.links.new(texture("N", "Non-Color"), bend.inputs["Color"])
    tree.links.new(bend.outputs[0], principled.inputs["Normal"])
    if glow:
        tree.links.new(texture("E", "sRGB"), principled.inputs["Emission Color"])
        principled.inputs["Emission Strength"].default_value = 3.0
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    hidden = [o for o in scene.objects if o is not obj and not o.hide_render]
    for other in hidden:
        other.hide_render = True
    made = []
    for place_at, power, size, color in (((-2.2, -3.0, 2.8), 170, 1.4, (1, 0.93, 0.82)), ((2.6, 1.6, 2.4), 210, 1.0, (0.7, 0.85, 1.0)), ((2.0, -2.6, 0.6), 34, 2.0, (0.9, 0.95, 1.0))):
        light = bpy.data.lights.new("isik", "AREA")
        light.energy = power
        light.size = size
        light.color = color
        lamp = link(bpy.data.objects.new("isik", light))
        lamp.location = place_at
        lamp.rotation_euler = (Vector((0, 0, 1.0)) - Vector(place_at)).to_track_quat("-Z", "Y").to_euler()
        made.append(lamp)
    world = bpy.data.worlds.new("onizleme")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.05, 0.055, 0.06, 1)
    old_world = scene.world
    scene.world = world
    camera_data = bpy.data.cameras.new("kamera")
    camera = link(bpy.data.objects.new("kamera", camera_data))
    made.append(camera)
    scene.camera = camera
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 40
    scene.cycles.use_denoising = True
    scene.render.film_transparent = False
    top = max(coords(obj)[:, 2])
    views = [
        ("on", (0.0, -4.6, top * 0.52), (0, 0, top * 0.5), 84, (420, 840)),
        ("yan", (-3.4, -3.0, top * 0.6), (0, 0, top * 0.5), 84, (420, 840)),
        ("yuz", (-0.45, -1.25, top * 0.97), (0, -0.02, top * 0.89), 62, (560, 840)),
    ]
    for name, eye, look, lens, resolution in views:
        camera.location = eye
        camera.rotation_euler = (Vector(look) - Vector(eye)).to_track_quat("-Z", "Y").to_euler()
        camera_data.lens = lens
        scene.render.resolution_x, scene.render.resolution_y = resolution
        scene.render.resolution_percentage = 100
        scene.render.image_settings.file_format = "JPEG"
        scene.render.filepath = str(SHOTS / f"{key}_{name}.jpg")
        bpy.ops.render.render(write_still=True)
    scene.world = old_world
    bpy.data.worlds.remove(world)
    for item in made:
        bpy.data.objects.remove(item, do_unlink=True)
    for other in hidden:
        other.hide_render = False
    bpy.data.materials.remove(mat)
    for picture in loaded:
        bpy.data.images.remove(picture)
