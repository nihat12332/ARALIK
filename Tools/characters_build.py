"""ARALIK karakter tarifleri: oyuncu ve yaratıklar."""
import math
import time
import traceback

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

import characters as c
from characters import *

SIDE = np.array([1.0, 0, 0])
REST_YZ = np.array([0, 1.0, 1.0])


# ------------------------------------------------------------------ iğneleme sınamaları

def above(z, value=1.0):
    return lambda co: (co[:, 2] > z) * value


def below(z, value=1.0):
    return lambda co: (co[:, 2] < z) * value


def waist(z, half=0.014, value=0.8):
    return lambda co: (np.abs(co[:, 2] - z) < half) * (np.abs(co[:, 0]) < 0.25) * value


def cuffs(body, low=0.88):
    a = body.joints["lowerarm_l"]
    b = body.joints["hand_l"]

    def test(co):
        side = np.abs(co) * SIDE + co * REST_YZ
        return ((limb(side, a, b) > low) & (np.abs(co[:, 0]) > 0.24)).astype(float)
    return test


def garment(body, name, mask, offset, material, pins, collider, smooth=12, sub=1, shrink=-0.08, frames=28, bending=0.6, sculpt=None, lip_depth=0.008, tension=18.0, minimum=0.006, prepare=None):
    obj = body.shell(name, mask, offset, smooth, minimum, material, sculpt)
    smooth_boundary(obj)
    if prepare:
        prepare(obj)
    if sub:
        subdivide(obj, sub)
    if frames:
        simulate(obj, collider, frames, ring_pin(obj, pins), shrink, tension, bending)
    if lip_depth:
        lip(obj, lip_depth)
    return obj


def share(matrix, *stems):
    columns = [i for i, n in enumerate(ORDER) if any(n == s or n.startswith(s + "_") for s in stems)]
    return matrix[:, columns].sum(1)


def skin_part(body, name, material, keep, level=1, sculpt=None):
    obj = detailed_body(body.key, name, level)
    co = coords(obj)
    matrix = weights(obj)
    if sculpt:
        co = sculpt(obj, co, matrix)
        set_coords(obj, co)
    keep_faces(obj, keep(co, matrix))
    obj.data.materials.clear()
    obj.data.materials.append(material)
    obj.data.polygons.foreach_set("material_index", [0] * len(obj.data.polygons))
    return obj


def head_and_hands(cut=1.36, wrist=0.35):
    def keep(co, matrix):
        hands = share(matrix, "hand", "index", "middle", "ring", "pinky", "thumb") > wrist
        return ((co[:, 2] > cut) & (np.abs(co[:, 0]) < 0.17)) | hands
    return keep


def hull2(points):
    """2B dışbükey kabuk (saat yönünün tersi)."""
    points = points[np.lexsort((points[:, 1], points[:, 0]))]

    def half(items):
        out = []
        for p in items:
            while len(out) >= 2:
                a = out[-1] - out[-2]
                b = p - out[-1]
                if a[0] * b[1] - a[1] * b[0] > 0:
                    break
                out.pop()
            out.append(p)
        return out
    return np.array(half(points)[:-1] + half(points[::-1])[:-1])


def outline(points, count, grow):
    """Kabuğu topuktan başlayarak eşit aralıklı örnekler ve dışa büyütür."""
    loop = hull2(points)
    loop = np.roll(loop, -int(np.argmax(loop[:, 1])), axis=0)
    closed = np.vstack([loop, loop[:1]])
    length = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(closed, axis=0), axis=1))])
    t = np.linspace(0, length[-1], count, endpoint=False)
    out = np.stack([np.interp(t, length, closed[:, k]) for k in range(2)], 1)
    for _ in range(8):
        out = out * 0.5 + (np.roll(out, 1, 0) + np.roll(out, -1, 0)) * 0.25
    tangent = np.roll(out, -1, 0) - np.roll(out, 1, 0)
    normal = np.stack([tangent[:, 1], -tangent[:, 0]], 1)
    normal /= np.linalg.norm(normal, axis=1, keepdims=True) + 1e-9
    return out + normal * grow


def boots(body, material, top=0.15, grow=0.007, smooth=40, count=56):
    """Ayak kesitlerinin dışbükey kabuğundan örülen ayakkabı: tabanlı, burunlu, parmaksız."""
    vertices = []
    faces = []
    legs = body.leg & (body.z < top + 0.08)
    for side in (-1, 1):
        chosen = legs & (np.sign(body.co[:, 0]) == side)
        co = body.co.copy()
        y = co[:, 1]
        co[:, 2] += 0.017 * smoothstep(-0.01, -0.09, y) * smoothstep(0.012, 0.034, co[:, 2])
        edges = body.edges[chosen[body.edges].all(1)]
        a = co[edges[:, 0]]
        b = co[edges[:, 1]]

        def cut(z):
            da = a[:, 2] - z
            db = b[:, 2] - z
            hit = da * db < 0
            t = da[hit] / (da[hit] - db[hit])
            return (a[hit] + (b[hit] - a[hit]) * t[:, None])[:, :2]

        levels = [(0.000, 0.018, grow + 0.004), (0.005, 0.018, grow + 0.010), (0.024, 0.020, grow + 0.010), (0.029, 0.024, grow + 0.003)]
        height = 0.034
        while height < top:
            roll = 0.005 * math.exp(-((height - top + 0.012) / 0.010) ** 2)
            levels.append((height, height, grow + roll))
            height += 0.0085
        rings = []
        for z, at, out in levels:
            rings.append(np.column_stack([outline(cut(at), count, out), np.full(count, z)]))
        rings = np.array(rings)
        for _ in range(4):
            soft = rings.copy()
            soft[5:-1] = rings[5:-1] * 0.5 + (rings[4:-2] + rings[6:]) * 0.25
            rings = soft
        first = len(vertices)
        vertices.extend(rings.reshape(-1, 3).tolist())
        for r in range(len(rings) - 1):
            for k in range(count):
                n = (k + 1) % count
                faces.append((first + r * count + k, first + r * count + n, first + (r + 1) * count + n, first + (r + 1) * count + k))
        faces.append(tuple(first + k for k in range(count))[::-1])
    data = bpy.data.meshes.new("part_bot")
    data.from_pydata(vertices, [], faces)
    obj = link(bpy.data.objects.new("part_bot", data))
    data.polygons.foreach_set("use_smooth", [True] * len(data.polygons))
    data.materials.append(material)
    unwrap(obj)
    nearest_weights(obj, body)
    lip(obj, 0.012)
    return obj


def leather(name, color, sole=(0.018, 0.017, 0.016), dirty=0.6, rough=0.55):
    g = Graph(name)
    dust = g.span(g.noise(12.0, 8, 0.7), 0.42, 0.72)
    low = g.span(g.axis("Z"), 0.16, 0.0)
    crease = g.math("MULTIPLY", g.voronoi(70.0, "DISTANCE_TO_EDGE"), 1.4, clamp=True)
    tone = g.mix(color, tuple(min(1, v * 1.8 + 0.03) for v in color), g.math("MULTIPLY", dust, 0.5))
    tone = g.mix(tone, (0.10, 0.085, 0.065), g.math("MULTIPLY", g.math("MULTIPLY", low, g.noise(24.0, 6, 0.7)), dirty * 1.3, clamp=True))
    edge = g.span(g.axis("Z"), 0.031, 0.026)
    tone = g.mix(tone, sole, edge)
    height = g.math("ADD", g.math("MULTIPLY", crease, 0.5), g.math("MULTIPLY", g.noise(140.0, 4, 0.6), 0.4))
    height = g.math("SUBTRACT", height, g.math("MULTIPLY", edge, 0.8))
    return g.finish(tone, g.math("ADD", rough, g.math("MULTIPLY", dust, 0.25), clamp=True), 0.0, height, 0.5, 0.0016)


def eye_material(name, center, iris=(0.10, 0.075, 0.05), white=(0.62, 0.58, 0.52), size=0.40, pupil=0.17, vein=0.4, glow=None):
    """Göz küresi: öne bakan iris + damarlı ak."""
    g = Graph(name)
    offset = g.node("ShaderNodeVectorMath", operation="SUBTRACT")
    g.plug(g.position, offset.inputs[0])
    offset.inputs[1].default_value = tuple(center)
    unit = g.node("ShaderNodeVectorMath", operation="NORMALIZE")
    g.plug(offset.outputs[0], unit.inputs[0])
    aim = g.node("ShaderNodeVectorMath", operation="DOT_PRODUCT")
    g.plug(unit.outputs[0], aim.inputs[0])
    aim.inputs[1].default_value = (0, -1, 0)
    angle = g.math("ARCCOSINE", aim.outputs["Value"])
    ball = g.mix(white, (0.42, 0.10, 0.07), g.math("MULTIPLY", g.span(g.voronoi(420.0, "DISTANCE_TO_EDGE"), 0.09, 0.0), vein))
    ring = g.mix(iris, tuple(v * 2.4 for v in iris), g.noise(500.0, 3, 0.7))
    ring = g.mix(ring, (0.01, 0.01, 0.01), g.span(angle, size * 0.8, size))
    tone = g.mix(ring, ball, g.span(angle, size, size + 0.05))
    tone = g.mix((0.004, 0.004, 0.004), tone, g.span(angle, pupil, pupil + 0.035))
    emission = None
    if glow:
        emission = g.mix(glow, (0, 0, 0), g.span(angle, pupil * 0.6, size * 1.2))
    return g.finish(tone, 0.08, 0.0, emission=emission)


def eyes(body, **options):
    parts = eyes_part(body.key)
    for part, side in zip(parts, "LR"):
        part.data.materials.append(eye_material(f"C_goz_{side}", coords(part).mean(0), **options))
    return parts


def lathe(name, profile, center, material, joint, sides=44, squash=(1, 1), shape=None, tilt=0.0):
    vertices = []
    faces = []
    for radius, z in profile:
        for s in range(sides):
            a = 2 * math.pi * s / sides
            point = [math.cos(a) * radius * squash[0], math.sin(a) * radius * squash[1], z]
            if shape:
                point = shape(point, radius, a)
            vertices.append(point)
    for i in range(len(profile) - 1):
        for s in range(sides):
            n = (s + 1) % sides
            faces.append((i * sides + s, i * sides + n, (i + 1) * sides + n, (i + 1) * sides + s))
    faces.append(tuple(range(sides))[::-1])
    faces.append(tuple(range((len(profile) - 1) * sides, len(profile) * sides)))
    turn = np.array(Matrix.Rotation(tilt, 3, "X"))
    co = np.array(vertices, float) @ turn.T + np.asarray(center, float)
    data = bpy.data.meshes.new(name)
    data.from_pydata(co.tolist(), [], faces)
    obj = link(bpy.data.objects.new(name, data))
    data.polygons.foreach_set("use_smooth", [True] * len(data.polygons))
    data.materials.append(material)
    unwrap(obj)
    bind(obj, joint)
    return obj


def surface_tree(obj):
    return BVHTree.FromObject(obj, bpy.context.evaluated_depsgraph_get())


def wrap(name, body, surface, start, end, turns, radius, lift, material, phase=0.0, reach=0.5, wobble=0.012, seed=3, steps=26):
    """Bir uzvun/gövdenin çevresine sarılan kablo."""
    tree = surface_tree(surface)
    rng = np.random.default_rng(seed)
    a = Vector(start)
    b = Vector(end)
    axis = (b - a).normalized()
    side = axis.orthogonal().normalized()
    other = axis.cross(side)
    count = max(8, int(abs(turns) * steps))
    points = []
    for i in range(count + 1):
        t = i / count
        angle = phase + t * turns * 2 * math.pi
        out = side * math.cos(angle) + other * math.sin(angle)
        middle = a.lerp(b, t) + axis * rng.normal(0, wobble)
        hit, normal, _, _ = tree.ray_cast(middle + out * reach, -out, reach)
        point = hit + normal * lift if hit else middle + out * 0.06
        points.append(point)
    smooth = np.array([tuple(p) for p in points])
    for _ in range(3):
        smooth[1:-1] = smooth[1:-1] * 0.5 + (smooth[:-2] + smooth[2:]) * 0.25
    obj = tube(name, [tuple(p) for p in smooth], radius, 7, material)
    nearest_weights(obj, body)
    return obj


def image_material(name, key, glow=(0.6, 0.5, 0.3), strength=1.0, floor=0.0):
    """Hazır modelin kendi dokusunu ışıyan hale getirir."""
    g = Graph(name)
    uv = g.node("ShaderNodeUVMap", uv_map="Src").outputs[0]
    folder = ART / "Props" / key
    color, _ = g.image(folder / f"{key}_B.png", uv)
    mask, _ = g.image(folder / f"{key}_M.png", uv, "Non-Color")
    bent_map, _ = g.image(folder / f"{key}_N.png", uv, "Non-Color")
    parts = g.node("ShaderNodeSeparateColor")
    g.plug(mask, parts.inputs[0])
    bent = g.node("ShaderNodeNormalMap", uv_map="Src")
    g.plug(bent_map, bent.inputs["Color"])
    level = g.node("ShaderNodeRGBToBW")
    g.plug(color, level.inputs[0])
    lit = g.math("MULTIPLY", g.span(level.outputs[0], floor, 0.75), strength)
    emission = g.mix((0, 0, 0), glow, lit)
    return g.finish(color, parts.outputs[1], parts.outputs[2], normal=bent.outputs[0], emission=emission)


def replace_material(obj, material):
    obj.data.materials.clear()
    obj.data.materials.append(material)
    obj.data.polygons.foreach_set("material_index", [0] * len(obj.data.polygons))


def long_body(arm=1.25, fore=1.35, thigh=1.12, calf=1.15, neck=1.35, finger=1.35, thin=0.92, limb_thin=0.9):
    scales = {}
    for side in ("l", "r"):
        scales[f"upperarm_{side}"] = (arm, limb_thin)
        scales[f"lowerarm_{side}"] = (fore, limb_thin)
        scales[f"hand_{side}"] = (1.12, 1.02)
        for stem in ("thumb", "index", "middle", "ring", "pinky"):
            for number in ("01", "02", "03"):
                scales[f"{stem}_{number}_{side}"] = (finger, 0.92)
        scales[f"thigh_{side}"] = (thigh, limb_thin)
        scales[f"calf_{side}"] = (calf, limb_thin)
    for name in ("spine_01", "spine_02", "spine_03"):
        scales[name] = (1.03, thin)
    scales["neck_01"] = (neck, 0.86)
    return scales


# ------------------------------------------------------------------ oyuncu

def build_oyuncu(size=2048):
    body = Body("male")
    collider = collider_for(body)
    cloth = fabric("C_tulum", (0.60, 0.59, 0.56), dirt=(0.12, 0.10, 0.075), dirty=0.42, front="oyuncu_on", back="oyuncu_arka", tintable=True, fade=0.12)
    dark = fabric("C_kumas_koyu", (0.055, 0.057, 0.060), dirt=(0.13, 0.11, 0.08), dirty=0.35)
    strap = fabric("C_kayis", (0.05, 0.052, 0.045), dirt=(0.14, 0.12, 0.09), dirty=0.3, weave=2.5)
    glove = rubber("C_eldiven", (0.030, 0.031, 0.033), 0.62, 0.3)
    boot = leather("C_bot", (0.050, 0.042, 0.034))
    steel = metal("C_celik", (0.42, 0.42, 0.40), 0.4, 0.35)
    suit = garment(
        body, "part_tulum", ~body.head & (body.z < 1.44) & ~body.hand & (body.z > 0.085), 0.013, cloth,
        [above(1.375), waist(1.0), cuffs(body, 0.90), below(0.125)], collider, shrink=-0.085, frames=30)
    hood_face = (body.co[:, 1] < -0.035) & (body.z > 1.475)
    hood = garment(
        body, "part_baslik", (body.z > 1.355) & ~body.arm & (np.abs(body.co[:, 0]) < 0.155) & ~hood_face, 0.024, cloth,
        [below(1.40), above(1.60, 0.5)], collider, smooth=22, shrink=-0.05, frames=18)
    mask = import_prop("maske")
    place(mask, (3.45, 3.0, 2.95), move=(0, -0.022, 1.705 - 0.28 * 2.95 / 2))
    co = coords(mask)
    follow = smoothstep(1.33, 1.44, co[:, 2])
    matrix = np.zeros((len(co), len(ORDER)))
    matrix[:, ORDER.index("head")] = follow
    matrix[:, ORDER.index("spine_03")] = 1 - follow
    set_weights(mask, matrix)
    gloves = body.shell("part_eldiven", body.hand | (body.arm & (body.fore > 0.86)), 0.0028, 3, 0.002, glove)
    subdivide(gloves, 1)
    lip(gloves, 0.006)
    shoes = boots(body, boot)
    pack = rounded_box("part_canta", (0.31, 0.135, 0.41), (0, 0.205, 1.19), dark, "spine_03", 0.035, bulge=0.018)
    pocket = rounded_box("part_cep", (0.23, 0.055, 0.18), (0, 0.285, 1.10), dark, "spine_03", 0.022, bulge=0.01)
    roll = tube("part_rulo", [(-0.165, 0.215, 1.425), (0, 0.215, 1.425), (0.165, 0.215, 1.425)], 0.052, 16, strap, "spine_03")
    parts = [suit, hood, mask, gloves, shoes, pack, pocket, roll]
    for side in (-1, 1):
        path = [(0.095 * side, 0.15, 1.38), (0.105 * side, 0.05, 1.425), (0.110 * side, -0.05, 1.39), (0.118 * side, -0.12, 1.27), (0.135 * side, -0.09, 1.13), (0.165 * side, 0.03, 1.05), (0.13 * side, 0.14, 1.03)]
        parts.append(ribbon("part_kayis", path, 0.036, 0.006, suit, strap, body, 0.003))
        parts.append(rounded_box("part_toka", (0.044, 0.012, 0.03), (0.118 * side, -0.148, 1.235), steel, "spine_03", 0.004))
    belt = [(math.sin(a) * 0.17, 0.012 - math.cos(a) * 0.13, 0.985) for a in np.linspace(0, 2 * math.pi, 17)]
    parts.append(ribbon("part_kemer", belt, 0.046, 0.006, suit, strap, body, 0.003))
    parts.append(rounded_box("part_kemer_toka", (0.06, 0.014, 0.05), (0, -0.135, 0.985), steel, "pelvis", 0.005))
    for x, wide in ((-0.125, 0.085), (0.13, 0.07)):
        parts.append(rounded_box("part_kese", (wide, 0.05, 0.10), (x, -0.105, 0.935), dark, "pelvis", 0.014, bulge=0.006))
    radio = import_prop("telsiz")
    place(radio, 0.85, (math.radians(-6), 0, 0), (-0.118, -0.158, 1.30), "spine_03")
    parts.append(radio)
    finalize("oyuncu", parts, body.joints, size=size, targets=(16000, 7600, 3200, 1300))


# ------------------------------------------------------------------ Dinleyen

def ear_face(zc, center_y, strength=1.0):
    """Yüzü siler, yerine dikey kulak kıvrımı oyar."""
    def sculpt(obj, co, matrix):
        head = share(matrix, "head") > 0.5
        front = smoothstep(0.03, -0.045, co[:, 1]) * smoothstep(1.415, 1.455, co[:, 2]) * head
        edges = adjacency(obj)
        out = relax(co, edges, front, 260)
        set_coords(obj, out)
        normal = normals_of(obj)
        normal = relax(normal, edges, 1.0, 12)
        normal /= np.linalg.norm(normal, axis=1, keepdims=True) + 1e-6
        x = out[:, 0] + 0.006 * np.sin((out[:, 2] - zc) * 30)
        z = out[:, 2] - zc
        ring = np.sqrt((x / 0.047) ** 2 + (z / 0.112) ** 2)
        inside = smoothstep(1.25, 0.9, ring) * front
        fold = np.cos(ring * 2 * math.pi * 1.55 + 0.35 * np.sin(np.arctan2(z, x * 2.4) * 2.0)) * 0.0062
        slit = -0.026 * np.exp(-(x / 0.0075) ** 2) * smoothstep(0.115, 0.07, np.abs(z))
        rim = 0.009 * np.exp(-((np.abs(x) - 0.017) / 0.007) ** 2) * smoothstep(0.12, 0.075, np.abs(z))
        return out + normal * ((fold + slit + rim) * inside * strength)[:, None]
    return sculpt


def paper_skin(name):
    """Ofisin duvar kâğıdından yapılmış, soyulan deri."""
    g = Graph(name)
    paper, _ = g.image(ART / "Surfaces/ofis_duvar_B.png", g.scaled(g.position, 1.25), projection="BOX")
    patches = g.noise(6.0, 8, 0.66, 0.7)
    peel_edge = g.math("ABSOLUTE", g.math("SUBTRACT", patches, 0.606))
    raw = g.mix((0.27, 0.13, 0.085), (0.13, 0.05, 0.035), g.noise(40.0, 6, 0.65))
    tone = g.tint(paper, (0.86, 0.80, 0.70))
    damp = g.span(g.noise(9.0, 6, 0.6), 0.45, 0.7)
    tone = g.mix(tone, (0.17, 0.12, 0.06), g.math("MULTIPLY", damp, 0.75))
    tone = g.mix(tone, raw, g.span(patches, 0.605, 0.630))
    tone = g.mix(tone, (0.62, 0.56, 0.44), g.span(peel_edge, 0.012, 0.0))
    hollow = g.math("SUBTRACT", 1.0, g.cavity(0.022))
    tone = g.mix(tone, (0.045, 0.012, 0.010), g.math("MULTIPLY", hollow, 1.5, clamp=True))
    height = g.math("ADD", g.math("MULTIPLY", g.noise(130.0, 4, 0.6), 0.35), g.span(patches, 0.64, 0.60))
    rough = g.math("SUBTRACT", 0.78, g.math("MULTIPLY", g.span(patches, 0.60, 0.64), 0.34))
    return g.finish(tone, rough, 0.0, height, 0.55, 0.0022)


def build_dinleyen(size=2048):
    body = Body("male")
    collider = collider_for(body)
    skin_mat = paper_skin("C_dinleyen_deri")
    shirt_mat = fabric("C_gomlek", (0.50, 0.46, 0.34), dirt=(0.16, 0.105, 0.045), dirty=0.75, front="memur_on", fade=0.1)
    trouser_mat = fabric("C_pantolon", (0.060, 0.050, 0.040), dirt=(0.12, 0.09, 0.05), dirty=0.5)
    shoe_mat = leather("C_ayakkabi", (0.030, 0.022, 0.017), dirty=0.5)
    flesh = skin_part(body, "part_deri", skin_mat, head_and_hands(1.34, 0.1), 2, ear_face(1.565, 0))
    trousers = garment(
        body, "part_pantolon", (body.z < 1.0) & (body.z > 0.065) & ~body.arm & ~body.hand, 0.014, trouser_mat,
        [above(0.955)], collider, shrink=-0.07, frames=30)
    shirt = garment(
        body, "part_gomlek", ~body.head & (body.z > 0.90) & (body.z < 1.425) & ~body.hand & ~(body.arm & (body.fore > 0.82)), 0.013, shirt_mat,
        [above(1.39), waist(0.925, 0.03, 1.0)], collider, shrink=-0.10, frames=30)
    shoes = boots(body, shoe_mat, 0.105, 0.006)
    scales = long_body(1.24, 1.42, 1.10, 1.16, 1.5, 1.45, 0.93)
    finalize("dinleyen", [flesh, trousers, shirt, shoes], body.joints, stretched(body.joints, scales), scales, size=size)


# ------------------------------------------------------------------ Sönük

def ember(name, base, glow, width=0.028, rough=0.8, scale=9.0, share_of=0.55):
    g = Graph(name)
    warp = g.noise(30.0, 5, 0.65)
    crack = g.math("ADD", g.voronoi(scale, "DISTANCE_TO_EDGE"), g.math("MULTIPLY", g.math("SUBTRACT", warp, 0.5), 0.10))
    line = g.span(crack, width, 0.0)
    where = g.span(g.noise(4.0, 5, 0.6), share_of, share_of + 0.13)
    hot = g.math("MULTIPLY", line, where)
    ash = g.span(g.noise(16.0, 9, 0.72, 0.4), 0.46, 0.74)
    tone = g.mix(base, tuple(min(1, v * 3.2 + 0.05) for v in base), g.math("MULTIPLY", ash, 0.55))
    tone = g.mix(tone, (0.008, 0.007, 0.007), line)
    height = g.math("ADD", g.math("MULTIPLY", g.noise(70.0, 6, 0.7), 0.6), g.math("MULTIPLY", g.span(crack, 0.0, 0.09), 0.8))
    emission = g.mix((0, 0, 0), glow, hot)
    return g.finish(tone, g.math("ADD", rough, g.math("MULTIPLY", ash, 0.15), clamp=True), 0.0, height, 0.7, 0.003, emission=emission)


def build_sonuk(size=2048):
    body = Body("male")
    coal = ember("C_komur", (0.016, 0.015, 0.016), (1.0, 0.42, 0.09), 0.034, scale=8.0)
    cable = rubber("C_kablo", (0.020, 0.020, 0.022), 0.5, 0.25)
    cable2 = rubber("C_kablo_kirmizi", (0.16, 0.022, 0.016), 0.5, 0.3)

    def melt(obj, co, matrix):
        edges = adjacency(obj)
        out = relax(co, edges, 1.0 - 0.8 * (share(matrix, "hand", "index", "middle", "ring", "pinky", "thumb") > 0.5), 34)
        rng = np.random.default_rng(8)
        wave = sum(np.sin(out @ rng.normal(0, 26, 3) + rng.uniform(0, 6)) for _ in range(6)) / 6
        set_coords(obj, out)
        return out + normals_of(obj) * (wave * 0.006)[:, None]

    flesh = skin_part(body, "part_govde", coal, lambda co, w: co[:, 2] < 1.475, 1, melt)
    surface = collider_for(body, 0.002, 6)
    j = body.joints
    lamp = import_prop("asma_lamba")
    place(lamp, 0.62, move=(0, -0.005, 1.44 + 1.355 * 0.62 / 2))
    replace_material(lamp, image_material("C_lamba", "asma_lamba", (1.0, 0.62, 0.22), 0.0))
    bulb = rubber("C_ampul", (0.8, 0.7, 0.5), 0.2, 0.0)
    g = Graph("C_ampul_isik")
    bulb = g.finish((0.9, 0.75, 0.5), 0.2, emission=(1.0, 0.60, 0.20))
    filament = lathe("part_ampul", [(0.012, 0.09), (0.030, 0.075), (0.042, 0.045), (0.038, 0.012), (0.018, -0.008), (0.002, -0.012)], (0, -0.005, 1.475), bulb, "head", 20)
    parts = [flesh, lamp, filament]
    parts.append(wrap("part_k1", body, surface, (0, 0.02, 0.92), (0, 0.02, 1.40), 4.5, 0.0075, 0.006, cable, 0.4))
    parts.append(wrap("part_k2", body, surface, (0, 0.02, 1.02), (0, 0.0, 1.50), 3.0, 0.0055, 0.010, cable2, 2.4, seed=5))
    for side, turn in (("l", 1), ("r", -1)):
        parts.append(wrap("part_kol", body, surface, j[f"upperarm_{side}"], j[f"hand_{side}"], 5.5 * turn, 0.005, 0.005, cable, 1.0, 0.16, 0.006))
        parts.append(wrap("part_bacak", body, surface, j[f"thigh_{side}"] * np.array([1, 1, 0.95]), j[f"foot_{side}"] + np.array([0, 0, 0.06]), 5.0 * turn, 0.0065, 0.005, cable, 0.3, 0.13, 0.01))
        a = j[f"hand_{side}"]
        hang = [a + np.array([0.0, 0.01, -0.02 - 0.05 * k]) + np.array([math.sin(k * 1.3) * 0.012, math.cos(k * 1.1) * 0.014, 0]) for k in range(9)]
        parts.append(tube("part_sarkan", hang, [0.005] * 9, 7, cable, f"hand_{side}"))
    scales = long_body(1.30, 1.45, 1.22, 1.28, 1.15, 1.6, 0.80, 0.74)
    new = stretched(body.joints, scales)
    finalize("sonuk", parts, body.joints, new, scales, size=size, glow=True)


# ------------------------------------------------------------------ Kurum

def build_kurum(size=2048):
    body = Body("male")
    collider = collider_for(body)
    burnt = ember("C_yanik", (0.030, 0.021, 0.018), (1.0, 0.25, 0.04), 0.026, 0.72, 13.0, 0.60)
    overall = fabric("C_is_tulumu", (0.055, 0.065, 0.075), dirt=(0.014, 0.012, 0.011), dirty=0.95, back=None)
    hose_mat = rubber("C_hortum", (0.028, 0.026, 0.025), 0.55, 0.5)
    brass = metal("C_pirinc", (0.45, 0.30, 0.12), 0.38, 0.55)
    shoe_mat = leather("C_postal", (0.022, 0.019, 0.017), dirty=0.8)

    def gaunt(obj, co, matrix):
        edges = adjacency(obj)
        head = share(matrix, "head") > 0.5
        out = relax(co, edges, smoothstep(0.02, -0.04, co[:, 1]) * head * (co[:, 2] > 1.44), 120)
        out[:, 1] = np.where(head, np.maximum(out[:, 1], -0.074), out[:, 1])
        return out

    def keep(co, matrix):
        arms = share(matrix, "upperarm", "lowerarm", "hand", "index", "middle", "ring", "pinky", "thumb") > 0.3
        return ((co[:, 2] > 1.33) & (np.abs(co[:, 0]) < 0.17)) | arms
    flesh = skin_part(body, "part_deri", burnt, keep, 1, gaunt)
    rng = np.random.default_rng(4)
    ragged = sum(np.sin(body.co @ rng.normal(0, 60, 3) + rng.uniform(0, 6)) for _ in range(5)) / 5
    suit = garment(
        body, "part_tulum", ~body.head & (body.z < 1.39 + ragged * 0.02) & ~body.hand & (body.z > 0.085) & ~(body.arm & (body.upper > 0.62 + ragged * 0.25)), 0.014, overall,
        [above(1.35), waist(1.0), below(0.12)], collider, shrink=-0.09, frames=30, lip_depth=0.004)
    shoes = boots(body, shoe_mat)
    dial = import_prop("gosterge")
    place(dial, (0.86, 0.86, 1.5), (math.radians(90), 0, 0), (0, -0.115, 1.565))
    replace_material(dial, image_material("C_kadran", "gosterge", (1.0, 0.55, 0.18), 0.85, 0.12))
    parts = [flesh, suit, shoes, dial]
    parts.append(lathe("part_flans", [(0.098, 0.0), (0.122, 0.004), (0.122, 0.030), (0.100, 0.036), (0.070, 0.07)], (0, -0.128, 1.565), brass, "head", 36, tilt=math.radians(-90)))
    for side in (-1, 1):
        path = []
        for t in np.linspace(0, 1, 18):
            a = t * math.pi * 0.86
            path.append((side * (0.055 + 0.125 * math.sin(a)), -0.12 + 0.30 * t, 1.47 - 0.13 * math.sin(a * 1.05) - 0.12 * t))
        radius = [0.017 + 0.0022 * (i % 2) for i in range(18)]
        hose = tube("part_hortum", path, radius, 10, hose_mat)
        nearest_weights(hose, body)
        parts.append(hose)
    tank = import_prop("tup")
    place(tank, (0.62, 0.62, 0.78), move=(0, 0.215, 1.15), joint="spine_03")
    parts.append(tank)
    belt = [(math.sin(a) * 0.17, 0.012 - math.cos(a) * 0.13, 0.985) for a in np.linspace(0, 2 * math.pi, 17)]
    parts.append(ribbon("part_kemer", belt, 0.05, 0.007, suit, shoe_mat, body, 0.003))
    scales = long_body(1.28, 1.50, 1.05, 1.08, 1.0, 1.55, 0.90, 0.86)
    finalize("kurum", parts, body.joints, stretched(body.joints, scales), scales, size=size, glow=True)


# ------------------------------------------------------------------ Durgun

def build_durgun(size=2048):
    body = Body("female")
    collider = collider_for(body)
    drowned = skin("C_bogulmus", (0.36, 0.40, 0.38), (0.17, 0.22, 0.21), (0.05, 0.10, 0.13), 0.75, 0.42, 1.0)
    gown = fabric("C_elbise", (0.34, 0.37, 0.33), dirt=(0.045, 0.060, 0.045), dirty=0.95, rough=0.55, fade=0.1)
    hair = hair_material("C_sac", (0.030, 0.026, 0.022), 0.24)
    flesh = skin_part(body, "part_deri", drowned, lambda co, w: (co[:, 2] > 1.24) | (share(w, "upperarm", "lowerarm", "hand", "index", "middle", "ring", "pinky", "thumb") > 0.2) | (co[:, 2] < 0.42), 1)
    top_mask = ~body.head & (body.z > 0.90) & (body.z < 1.365) & ~body.hand & ~(body.arm & (body.upper > 0.55))

    def hem(t, p, a):
        radius = math.hypot(p.x, p.y - 0.01)
        reach = radius + 0.13 * t ** 0.8 + 0.022 * min(1, t * 2) * math.sin(a * 11) + 0.008 * math.sin(a * 23 + 1)
        ragged = 0.03 * math.sin(a * 7) + 0.02 * math.sin(a * 17)
        return Vector((math.cos(a) * reach, 0.01 + math.sin(a) * reach, p.z + (0.17 + ragged * t - p.z) * t))

    def skirt(obj):
        extend(obj, lambda mean, n: mean[2] + abs(mean[0]) * 5, 26, hem)
        skirt_weights(obj, body, 0.90, 0.6)

    dress = garment(body, "part_elbise", top_mask, 0.010, gown, [above(1.33), waist(1.02, 0.012, 0.7)], collider, shrink=-0.05, frames=46, prepare=skirt, bending=0.25, lip_depth=0.005, sub=1)
    skirt_weights(dress, body, 0.90, 0.6)
    scalp = np.nonzero(body.head & (body.z > 1.575) & (body.co[:, 1] > -0.085))[0]
    rng = np.random.default_rng(2)
    chosen = rng.choice(scalp, min(230, len(scalp)), replace=False)
    roots = [(body.co[i], body.normal[i]) for i in chosen]
    front = [(body.co[i], body.normal[i]) for i in rng.choice(np.nonzero(body.head & (body.z > 1.60) & (body.co[:, 1] < -0.02))[0], 60)]
    skull = body.shell("part_sac_taban", body.head & (body.z > 1.565) & (body.co[:, 1] > -0.075) | (body.head & (body.co[:, 1] > 0.02) & (body.z > 1.46)), 0.006, 8, 0.003, hair)
    long = strands("part_sac", body, roots, 0.52, 0.017, hair, 3, 0.25, surface=collider, segments=15)
    veil = strands("part_sac_on", body, front, 0.44, 0.015, hair, 9, 0.35, surface=collider, segments=14, drift=(0, -0.55, 0))
    scales = long_body(1.10, 1.18, 1.0, 1.0, 1.15, 1.3, 0.95, 0.9)
    finalize("durgun", [flesh, dress, skull, long, veil], body.joints, stretched(body.joints, scales), scales, size=size, targets=(16000, 8000, 3400, 1400))


# ------------------------------------------------------------------ Konuk

def build_konuk(size=2048):
    body = Body("male")
    collider = collider_for(body)
    wool = fabric("C_takim", (0.030, 0.026, 0.030), dirt=(0.09, 0.075, 0.06), dirty=0.32, front="takim_on", rough=0.8, fade=0.1)
    trouser_mat = fabric("C_takim_alt", (0.030, 0.026, 0.030), dirt=(0.09, 0.075, 0.06), dirty=0.32, rough=0.8, fade=0.1)
    white = fabric("C_beyaz_eldiven", (0.62, 0.59, 0.53), dirt=(0.22, 0.15, 0.09), dirty=0.5, fade=0.05)
    shoe_mat = leather("C_rugan", (0.012, 0.011, 0.011), dirty=0.25, rough=0.22)
    neck_mat = skin("C_boyun", (0.30, 0.25, 0.21), (0.17, 0.12, 0.10), (0.10, 0.05, 0.05), 0.4, 0.6)
    neck = skin_part(body, "part_boyun", neck_mat, lambda co, w: (co[:, 2] > 1.34) & (co[:, 2] < 1.485) & (np.abs(co[:, 0]) < 0.13), 1)
    trousers = garment(body, "part_pantolon", (body.z < 1.0) & (body.z > 0.055) & ~body.arm & ~body.hand, 0.015, trouser_mat, [above(0.955)], collider, shrink=-0.05, frames=28)
    jacket = garment(
        body, "part_ceket", ~body.head & (body.z > 0.79) & (body.z < 1.435) & ~body.hand, 0.021, wool,
        [above(1.37), waist(1.03, 0.012, 0.5), cuffs(body, 0.93)], collider, shrink=-0.055, frames=26, bending=1.2, lip_depth=0.012)
    gloves = body.shell("part_eldiven", body.hand | (body.arm & (body.fore > 0.90)), 0.0024, 3, 0.002, white)
    subdivide(gloves, 1)
    shoes = boots(body, shoe_mat, 0.105, 0.006)
    frame = import_prop("cerceve1")
    place(frame, 0.60, (0, math.radians(90), 0), (0, -0.045, 1.745))
    g = Graph("C_portre")
    uv = g.node("ShaderNodeUVMap", uv_map="Src").outputs[0]
    painted, _ = g.image(W / "Tools/overlays/konuk_portre.png", uv)
    craze = g.voronoi(95.0, "DISTANCE_TO_EDGE")
    tone = g.mix(painted, (0.02, 0.012, 0.008), g.math("MULTIPLY", g.span(craze, 0.035, 0.0), 0.35))
    portrait_mat = g.finish(tone, 0.34, 0.0, g.math("ADD", g.math("MULTIPLY", g.span(craze, 0.0, 0.05), 0.4), g.math("MULTIPLY", g.noise(150.0, 4, 0.6), 0.4)), 0.35, 0.0012)
    data = bpy.data.meshes.new("part_portre")
    wide, tall = 0.187, 0.249
    data.from_pydata([(-wide, -0.0565, 1.745 - tall), (wide, -0.0565, 1.745 - tall), (wide, -0.0565, 1.745 + tall), (-wide, -0.0565, 1.745 + tall)], [], [(0, 1, 2, 3)])
    portrait = link(bpy.data.objects.new("part_portre", data))
    for layer in ("Src", "Atlas"):
        made = data.uv_layers.new(name=layer)
        for loop, value in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))):
            made.data[loop].uv = value if layer == "Src" else (value[0] * 0.75, value[1])
    data.materials.append(portrait_mat)
    subdivide(portrait, 3, True)
    bind(portrait, "head")
    back = rounded_box("part_arkalik", (0.44, 0.012, 0.58), (0, -0.030, 1.745), trouser_mat, "head", 0.003)
    scales = long_body(1.10, 1.14, 1.10, 1.12, 1.2, 1.15, 0.96, 0.95)
    finalize("konuk", [neck, trousers, jacket, gloves, shoes, frame, portrait, back], body.joints, stretched(body.joints, scales), scales, size=size)


# ------------------------------------------------------------------ Anonsçu

def seam_layer(obj, matrix, pairs):
    value = np.zeros(len(matrix))
    for first, second in pairs:
        a = share(matrix, first)
        b = share(matrix, second)
        value = np.maximum(value, np.clip(1 - np.abs(a - b) / 0.30, 0, 1) * ((a + b) > 0.85))
    layer = obj.data.attributes.new("seam", "FLOAT", "POINT")
    layer.data.foreach_set("value", value.astype(np.float32))


def plastic(name, base, seam=True):
    g = Graph(name)
    node = g.node("ShaderNodeAttribute", attribute_name="seam")
    line = g.span(node.outputs["Fac"], 0.35, 0.8)
    scratch = g.span(g.noise(3.0, 8, 0.75, 1.2, stretch=(9, 9, 1.4)), 0.60, 0.66)
    yellow = g.span(g.noise(5.0, 6, 0.6), 0.45, 0.7)
    chip = g.span(g.noise(17.0, 9, 0.7, 0.3), 0.655, 0.675)
    tone = g.mix(base, tuple(v * w for v, w in zip(base, (0.80, 0.68, 0.48))), g.math("MULTIPLY", yellow, 0.7))
    tone = g.mix(tone, (0.20, 0.15, 0.11), g.math("MULTIPLY", scratch, 0.5))
    tone = g.mix(tone, (0.42, 0.40, 0.36), chip)
    tone = g.mix(tone, (0.02, 0.017, 0.015), line)
    height = g.math("SUBTRACT", g.math("MULTIPLY", g.math("SUBTRACT", 1.0, chip), 0.5), line)
    return g.finish(tone, g.math("ADD", 0.27, g.math("MULTIPLY", g.math("ADD", scratch, chip), 0.4), clamp=True), 0.0, height, 0.7, 0.003)


def build_anonscu(size=2048):
    body = Body("male")
    collider = collider_for(body)
    shell_mat = plastic("C_manken", (0.60, 0.50, 0.41))
    vest_mat = fabric("C_yelek", (0.27, 0.018, 0.014), dirt=(0.07, 0.05, 0.035), dirty=0.5, front="market_on", rough=0.75, fade=0.1)
    trouser_mat = fabric("C_market_pantolon", (0.035, 0.036, 0.042), dirt=(0.10, 0.085, 0.06), dirty=0.4)
    shoe_mat = leather("C_market_ayakkabi", (0.025, 0.024, 0.024), dirty=0.4)
    pairs = [("upperarm", "lowerarm"), ("lowerarm", "hand"), ("clavicle", "upperarm"), ("spine_03", "neck_01"), ("hand", "index"), ("hand", "middle"), ("hand", "ring"), ("hand", "pinky"), ("hand", "thumb")]

    def smooth(obj, co, matrix):
        seam_layer(obj, matrix, pairs)
        return relax(co, adjacency(obj), 1.0, 10)
    flesh = skin_part(body, "part_manken", shell_mat, lambda co, w: (co[:, 2] < 1.445) & ((co[:, 2] > 0.9) | (share(w, "lowerarm", "hand", "index", "middle", "ring", "pinky", "thumb") > 0.3)), 1, smooth)
    trousers = garment(body, "part_pantolon", (body.z < 0.90) & (body.z > 0.06) & ~body.arm & ~body.hand, 0.009, trouser_mat, [above(0.855)], collider, shrink=-0.05, frames=28)
    vest = garment(
        body, "part_yelek", ~body.head & (body.z > 0.80) & (body.z < 1.40) & ~body.hand & ~(body.arm & (body.upper > 0.03)), 0.027, vest_mat,
        [above(1.345), waist(1.05, 0.012, 0.4)], collider, shrink=-0.05, frames=26, bending=1.0)
    shoes = boots(body, shoe_mat, 0.105, 0.006)
    speaker = import_prop("hoparlor")
    place(speaker, 0.98, (math.radians(52), 0, 0), (0, -0.035, 1.60))
    clamp_mat = metal("C_kelepce", (0.25, 0.25, 0.26), 0.4, 0.4)
    collar = lathe("part_kelepce", [(0.050, 0.0), (0.066, 0.004), (0.066, 0.045), (0.052, 0.05)], (0, 0.012, 1.435), clamp_mat, "head", 28)
    cable = rubber("C_anons_kablo", (0.02, 0.02, 0.02), 0.5, 0.2)
    cord = tube("part_kordon", [(0.02, 0.09, 1.60), (0.05, 0.15, 1.52), (0.06, 0.14, 1.42), (0.05, 0.135, 1.30), (0.06, 0.13, 1.16), (0.09, 0.12, 1.02), (0.12, 0.10, 0.92)], 0.006, 8, cable)
    nearest_weights(cord, body)
    scales = long_body(1.16, 1.22, 1.08, 1.10, 1.3, 1.15, 0.95, 0.94)
    finalize("anonscu", [flesh, trousers, vest, shoes, speaker, collar, cord], body.joints, stretched(body.joints, scales), scales, size=size)


# ------------------------------------------------------------------ Yolcu

def build_yolcu(size=2048):
    body = Body("male")
    collider = collider_for(body)
    coat_mat = fabric("C_palto", (0.040, 0.036, 0.032), dirt=(0.11, 0.095, 0.075), dirty=0.45, rough=0.9, fade=0.2)
    scarf_mat = fabric("C_atki", (0.12, 0.028, 0.022), dirt=(0.05, 0.04, 0.03), dirty=0.5)
    hat_mat = fabric("C_sapka", (0.026, 0.024, 0.023), dirt=(0.12, 0.10, 0.08), dirty=0.35, rough=0.92)
    band_mat = fabric("C_kurdele", (0.10, 0.022, 0.018), dirty=0.3)
    face_mat = skin("C_isli_yuz", (0.060, 0.056, 0.054), (0.020, 0.018, 0.018), (0.012, 0.010, 0.010), 0.6, 0.75)
    glove = rubber("C_deri_eldiven", (0.020, 0.018, 0.017), 0.5, 0.2)
    trouser_mat = fabric("C_yolcu_pantolon", (0.028, 0.027, 0.028), dirt=(0.10, 0.085, 0.07), dirty=0.5)
    shoe_mat = leather("C_yolcu_ayakkabi", (0.020, 0.017, 0.015), dirty=0.5)

    def blank(obj, co, matrix):
        head = share(matrix, "head") > 0.5
        front = smoothstep(0.03, -0.045, co[:, 1]) * smoothstep(1.41, 1.45, co[:, 2]) * head
        out = relax(co, adjacency(obj), front, 150)
        for side in (-1, 1):
            away = np.linalg.norm((out - np.array([0.034 * side, -0.085, 1.574])) * np.array([1, 0.5, 1]), axis=1)
            out[:, 1] += 0.014 * np.exp(-(away / 0.017) ** 2) * front
        return out
    flesh = skin_part(body, "part_yuz", face_mat, lambda co, w: (co[:, 2] > 1.34) & (np.abs(co[:, 0]) < 0.14), 1, blank)
    g = Graph("C_far")
    lamp_mat = g.finish((1.0, 0.92, 0.75), 0.2, emission=(1.0, 0.86, 0.60))
    parts = [flesh]
    for side in (-1, 1):
        parts.append(lathe("part_far", [(0.011, 0.0), (0.0105, 0.004), (0.006, 0.008), (0.001, 0.0095)], (0.034 * side, -0.083, 1.574), lamp_mat, "head", 16, tilt=math.radians(90)))
    trousers = garment(body, "part_pantolon", (body.z < 0.70) & (body.z > 0.055) & ~body.arm & ~body.hand, 0.012, trouser_mat, [above(0.66)], collider, shrink=-0.05, frames=22)

    def hem(t, p, a):
        radius = math.hypot(p.x, p.y - 0.01)
        reach = radius + 0.085 * t + 0.016 * min(1, t * 2) * math.sin(a * 7 + 0.5)
        return Vector((math.cos(a) * reach, 0.01 + math.sin(a) * reach, p.z + (0.30 - p.z) * t))

    def collar(t, p, a):
        grow = 1.0 + 0.28 * t
        return Vector((p.x * grow, 0.03 + (p.y - 0.03) * grow, p.z + 0.075 * t))

    def tails(obj):
        extend(obj, lambda mean, n: mean[2] + abs(mean[0]) * 5, 20, hem)
        extend(obj, lambda mean, n: -mean[2] + abs(mean[0]) * 5, 4, collar)
        matrix = weights(obj)
        co = coords(obj)
        lost = (matrix.sum(1) < 0.5) & (co[:, 2] > 1.2)
        matrix[lost] = 0
        matrix[lost, ORDER.index("spine_03")] = 1
        set_weights(obj, matrix)
        skirt_weights(obj, body, 0.86, 0.5)

    coat = garment(
        body, "part_palto", ~body.head & (body.z > 0.86) & (body.z < 1.415) & ~body.hand, 0.026, coat_mat,
        [above(1.36), waist(1.03, 0.012, 0.5), cuffs(body, 0.92)], collider, shrink=-0.045, frames=40, prepare=tails, bending=1.4, lip_depth=0.014)
    skirt_weights(coat, body, 0.86, 0.5)
    gloves = body.shell("part_eldiven", body.hand | (body.arm & (body.fore > 0.88)), 0.0024, 3, 0.002, glove)
    subdivide(gloves, 1)
    shoes = boots(body, shoe_mat, 0.105, 0.006)

    def felt(point, radius, a):
        x, y, z = point
        if radius > 0.10:
            z += 0.012 * abs(math.cos(a)) ** 2 - 0.010 * abs(math.sin(a)) ** 3
        elif z > 0.075:
            z -= 0.028 * math.exp(-(x / 0.024) ** 2)
            if y < 0:
                x *= 0.82
        return [x, y, z]
    hat = lathe("part_sapka", [(0.086, -0.004), (0.162, 0.000), (0.165, 0.004), (0.161, 0.008), (0.100, 0.008), (0.093, 0.014), (0.091, 0.045), (0.087, 0.080), (0.078, 0.108), (0.055, 0.118), (0.028, 0.119), (0.004, 0.118)], (0, 0.004, 1.612), hat_mat, "head", 52, (0.90, 1.12), felt, math.radians(5))
    ribbon_hat = lathe("part_kurdele", [(0.094, 0.010), (0.0955, 0.012), (0.0945, 0.036), (0.092, 0.038)], (0, 0.004, 1.612), band_mat, "head", 52, (0.90, 1.12), None, math.radians(5))
    loop = [(math.sin(a) * 0.082, 0.028 - math.cos(a) * 0.082, 1.425 + 0.012 * math.sin(a * 2)) for a in np.linspace(0, 2 * math.pi, 26)]
    scarf = tube("part_atki", loop, [0.026 + 0.004 * math.sin(i * 1.7) for i in range(26)], 12, scarf_mat, "spine_03")
    tail = tube("part_atki_uc", [(0.03, -0.075, 1.42), (0.045, -0.135, 1.37), (0.05, -0.155, 1.28), (0.055, -0.16, 1.18), (0.06, -0.155, 1.08)], [0.022, 0.026, 0.028, 0.030, 0.026], 10, scarf_mat, "spine_03")
    parts += [trousers, coat, gloves, shoes, hat, ribbon_hat, scarf, tail]
    scales = long_body(1.20, 1.28, 1.16, 1.20, 2.5, 1.3, 0.94, 0.92)
    finalize("yolcu", parts, body.joints, stretched(body.joints, scales), scales, size=size, glow=True)


# ------------------------------------------------------------------ Komşular

def porcelain(name, base, face, mouth):
    g = Graph(name)
    blush = g.span(g.noise(9.0, 4, 0.5), 0.45, 0.75)
    craze = g.math("ADD", g.voronoi(15.0, "DISTANCE_TO_EDGE"), g.math("MULTIPLY", g.math("SUBTRACT", g.noise(40.0, 4, 0.6), 0.5), 0.06))
    where = g.span(g.noise(3.5, 4, 0.5), 0.50, 0.62)
    line = g.math("MULTIPLY", g.span(craze, 0.016, 0.0), where)
    tone = g.mix(base, tuple(v * w for v, w in zip(base, (1.02, 0.80, 0.72))), g.math("MULTIPLY", blush, 0.5))
    height = g.math("MULTIPLY", g.noise(60.0, 3, 0.5), 0.12)
    tone, height, _ = overlay(g, tone, height, face, None, (-0.10, 0.10, mouth - 0.10, mouth + 0.14), 0.8)
    tone = g.mix(tone, (0.03, 0.018, 0.014), line)
    hollow = g.math("SUBTRACT", 1.0, g.cavity(0.016))
    tone = g.mix(tone, (0.16, 0.06, 0.045), g.math("MULTIPLY", hollow, 0.8, clamp=True))
    height = g.math("SUBTRACT", height, g.math("MULTIPLY", line, 0.8))
    return g.finish(tone, g.math("ADD", 0.22, g.math("MULTIPLY", g.noise(30.0, 4, 0.6), 0.1)), 0.0, height, 0.4, 0.0018)


def molded_hair(name, color, axis=(120.0, 16.0, 30.0)):
    g = Graph(name)
    strand = g.noise(1.0, 5, 0.6, 0.35, stretch=axis)
    tone = g.mix(tuple(v * 0.45 for v in color), tuple(min(1, v * 1.35) for v in color), g.span(strand, 0.3, 0.7))
    return g.finish(tone, g.math("ADD", 0.26, g.math("MULTIPLY", strand, 0.22)), 0.0, strand, 1.0, 0.0035)


def build_komsu_e(size=2048):
    body = Body("male")
    collider = collider_for(body)
    face = porcelain("C_porselen_e", (0.66, 0.50, 0.41), "yuz_e", 1.500)
    knit = fabric("C_suveter", (0.10, 0.17, 0.13), dirt=(0.12, 0.10, 0.075), dirty=0.18, front="komsu_e_on", weave=3.0, fade=0.1)
    slacks = fabric("C_kumas_pantolon", (0.24, 0.19, 0.13), dirt=(0.12, 0.09, 0.06), dirty=0.18, fade=0.1)
    shoe_mat = leather("C_komsu_ayakkabi", (0.10, 0.045, 0.022), dirty=0.15, rough=0.25)
    hair_mat = molded_hair("C_kalip_sac_e", (0.055, 0.032, 0.018))
    flesh = skin_part(body, "part_deri", face, head_and_hands(1.36, 0.1), 2)
    trousers = garment(body, "part_pantolon", (body.z < 1.0) & (body.z > 0.06) & ~body.arm & ~body.hand, 0.015, slacks, [above(0.955)], collider, shrink=-0.045, frames=28)
    top = garment(
        body, "part_suveter", ~body.head & (body.z > 0.885) & (body.z < 1.425) & ~body.hand, 0.015, knit,
        [above(1.385), below(0.92), cuffs(body, 0.92)], collider, shrink=-0.05, frames=26, bending=1.0)
    shoes = boots(body, shoe_mat, 0.105, 0.006)
    y = body.co[:, 1]
    z = body.z
    line = 1.605 - 0.15 * smoothstep(-0.055, 0.045, y)
    scalp = body.head & (z > line)

    def comb(out):
        up = smoothstep(1.60, 1.67, out[:, 2])
        part = np.exp(-((out[:, 0] - 0.045) / 0.010) ** 2) * up
        wave = 0.0035 * np.sin(out[:, 0] * 95 + out[:, 1] * 38)
        out[:, 2] += (0.016 * smoothstep(0.02, -0.08, out[:, 1]) + 0.006) * up - 0.009 * part
        out += body.normal * wave[:, None]
        return out
    hair = body.shell("part_sac", scalp, 0.011, 8, 0.006, hair_mat, comb)
    subdivide(hair, 1)
    lip(hair, 0.010)
    parts = [flesh, trousers, top, shoes, hair] + eyes(body, iris=(0.05, 0.12, 0.20), white=(0.74, 0.70, 0.64), size=0.34, pupil=0.10, vein=0.15)
    scales = long_body(1.0, 1.02, 1.02, 1.02, 1.12, 1.0, 1.0, 1.0)
    finalize("komsu_e", parts, body.joints, stretched(body.joints, scales), scales, size=size)


def build_komsu_k(size=2048):
    body = Body("female")
    collider = collider_for(body)
    face = porcelain("C_porselen_k", (0.70, 0.54, 0.46), "yuz_k", 1.462)
    dress_mat = fabric("C_puantiye", (0.36, 0.045, 0.040), dirt=(0.12, 0.09, 0.07), dirty=0.15, front="komsu_k_on", fade=0.1, rough=0.75)
    shoe_mat = leather("C_topuklu", (0.30, 0.030, 0.028), dirty=0.1, rough=0.2)
    hair_mat = molded_hair("C_kalip_sac_k", (0.30, 0.17, 0.060), (60.0, 60.0, 60.0))
    arms = lambda w: share(w, "upperarm", "lowerarm", "hand", "index", "middle", "ring", "pinky", "thumb") > 0.2
    flesh = skin_part(body, "part_deri", face, lambda co, w: ((co[:, 2] > 1.27) & (np.abs(co[:, 0]) < 0.19)) | arms(w) | (co[:, 2] < 0.55), 2)

    def hem(t, p, a):
        radius = math.hypot(p.x, p.y - 0.01)
        reach = radius + 0.20 * t ** 0.75 + 0.020 * min(1, t * 2) * math.sin(a * 12)
        return Vector((math.cos(a) * reach, 0.01 + math.sin(a) * reach, p.z + (0.44 - p.z) * t))

    def skirt(obj):
        extend(obj, lambda mean, n: mean[2] + abs(mean[0]) * 5, 18, hem)
        skirt_weights(obj, body, 0.95, 0.6)

    dress = garment(
        body, "part_elbise", ~body.head & (body.z > 0.95) & (body.z < 1.335) & ~body.hand & ~(body.arm & (body.upper > 0.40)), 0.011, dress_mat,
        [above(1.30), waist(1.03, 0.014, 1.0)], collider, shrink=-0.035, frames=36, prepare=skirt, bending=0.8, lip_depth=0.006)
    skirt_weights(dress, body, 0.95, 0.6)
    shoes = boots(body, shoe_mat, 0.058, 0.005)
    y = body.co[:, 1]
    z = body.z
    line = 1.575 - 0.175 * smoothstep(-0.055, 0.020, y)
    scalp = body.head & (z > line)

    def curls(out):
        side = smoothstep(0.03, 0.08, np.abs(out[:, 0]))
        back = smoothstep(-0.03, 0.05, out[:, 1])
        low = smoothstep(1.60, 1.47, out[:, 2])
        grow = 0.014 + 0.026 * low * np.maximum(side, back)
        roll = 0.006 * np.sin(out[:, 2] * 150) * np.maximum(low, 0.4) + 0.004 * np.sin(out[:, 0] * 110 + out[:, 1] * 60)
        return out + body.normal * (grow + roll)[:, None]
    hair = body.shell("part_sac", scalp, 0.010, 10, 0.006, hair_mat, curls)
    subdivide(hair, 1)
    lip(hair, 0.016)
    parts = [flesh, dress, shoes, hair] + eyes(body, iris=(0.06, 0.13, 0.07), white=(0.76, 0.72, 0.66), size=0.36, pupil=0.10, vein=0.1)
    scales = long_body(1.0, 1.02, 1.03, 1.03, 1.15, 1.0, 1.0, 1.0)
    finalize("komsu_k", parts, body.joints, stretched(body.joints, scales), scales, size=size)


RECIPES = {
    "oyuncu": build_oyuncu,
    "dinleyen": build_dinleyen,
    "sonuk": build_sonuk,
    "kurum": build_kurum,
    "durgun": build_durgun,
    "konuk": build_konuk,
    "anonscu": build_anonscu,
    "yolcu": build_yolcu,
    "komsu_e": build_komsu_e,
    "komsu_k": build_komsu_k,
}


def clean():
    keep = {"BODY_male", "BODY_female", "EYE_male_L", "EYE_male_R", "EYE_female_L", "EYE_female_R"}
    for obj in list(bpy.data.objects):
        if obj.name not in keep:
            bpy.data.objects.remove(obj, do_unlink=True)
    for _ in range(3):
        bpy.data.orphans_purge(do_recursive=True)


def build(key, size=2048):
    clean()
    try:
        RECIPES[key](size)
    finally:
        clean()


QUEUE = []
STATE = {"running": False}


def log(message):
    with open(W / "logs/characters.log", "a", encoding="utf-8") as handle:
        handle.write(f"{time.strftime('%H:%M:%S')} {message}\n")


def tick():
    if not QUEUE:
        STATE["running"] = False
        log("KUYRUK BITTI")
        return None
    key = QUEUE.pop(0)
    start = time.time()
    try:
        build(key)
        log(f"{key} tamam {time.time() - start:.0f} sn")
    except Exception:
        log(f"{key} HATA\n{traceback.format_exc()}")
    return 1.0


def start_queue(keys):
    QUEUE.extend(keys)
    if not STATE["running"]:
        STATE["running"] = True
        bpy.app.timers.register(tick, first_interval=1.0)
