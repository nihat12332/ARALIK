"""Purpose built models (runs inside Blender). Every builder returns scene objects that the prop pipeline bakes."""
import math
import random
from pathlib import Path

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

W = Path(__file__).resolve().parents[1]
SURF = W / "dl" / "surf"
LABELS = W / "Tools" / "labels"
OBJECTS = []
CACHE = {}
rnd = random.Random(1)


# ------------------------------------------------------------------ materials

def surface_file(key, kind):
    patterns = {
        "color": ["*_Color.jpg", "diffuse.jpg"],
        "rough": ["*_Roughness.jpg"],
        "arm": ["arm.jpg"],
        "disp": ["*_Displacement.jpg", "displacement.jpg"],
    }[kind]
    for pattern in patterns:
        found = list((SURF / key).glob(pattern))
        if found:
            return found[0]
    return None


def load(path, data=False):
    image = bpy.data.images.load(str(path), check_existing=True)
    if data:
        image.colorspace_settings.name = "Non-Color"
    return image


class Graph:
    def __init__(self, tree):
        self.tree = tree

    def node(self, kind, **settings):
        item = self.tree.nodes.new(kind)
        for name, value in settings.items():
            setattr(item, name, value)
        return item

    def link(self, a, b):
        self.tree.links.new(a, b)

    def math(self, operation, a, b=None, clamp=False):
        item = self.node("ShaderNodeMath", operation=operation, use_clamp=clamp)
        for index, value in enumerate((a, b)):
            if value is None:
                continue
            if isinstance(value, (int, float)):
                item.inputs[index].default_value = value
            else:
                self.link(value, item.inputs[index])
        return item.outputs[0]

    def remap(self, value, a, b, c=0.0, d=1.0):
        item = self.node("ShaderNodeMapRange", clamp=True)
        self.link(value, item.inputs[0])
        for index, number in enumerate((a, b, c, d), start=1):
            item.inputs[index].default_value = number
        return item.outputs[0]

    def mix(self, factor, a, b, blend="MIX"):
        item = self.node("ShaderNodeMix", data_type="RGBA", blend_type=blend)
        if isinstance(factor, (int, float)):
            item.inputs[0].default_value = factor
        else:
            self.link(factor, item.inputs[0])
        for index, value in ((6, a), (7, b)):
            if isinstance(value, tuple):
                item.inputs[index].default_value = (*value[:3], 1.0)
            else:
                self.link(value, item.inputs[index])
        return item.outputs[2]


def make(name, surface=None, scale=1.0, color=(0.5, 0.5, 0.5), tint=None, gray=0.0, rough=0.5, metal=0.0, bump=0.3, wear=0.0,
         wear_color=(0.5, 0.49, 0.47), wear_metal=1.0, wear_radius=0.006, dirt=0.35, dirt_color=(0.07, 0.055, 0.04), dirt_size=0.08,
         noise=0.1, emit=None, image=None, turn=(0, 0, 0), stretch=(1, 1, 1), glass=False):
    if name in CACHE:
        return CACHE[name]
    material = bpy.data.materials.new(name)
    material.use_nodes = True
    tree = material.node_tree
    g = Graph(tree)
    shader = next(n for n in tree.nodes if n.bl_idname == "ShaderNodeBsdfPrincipled")
    CACHE[name] = material
    if glass:
        shader.inputs["Base Color"].default_value = (*color, 1.0)
        shader.inputs["Transmission Weight"].default_value = 1.0
        shader.inputs["Roughness"].default_value = 0.05
        return material
    coordinates = g.node("ShaderNodeTexCoord")
    mapping = g.node("ShaderNodeMapping")
    mapping.inputs["Rotation"].default_value = tuple(math.radians(v) for v in turn)
    mapping.inputs["Scale"].default_value = tuple(scale * v for v in stretch)
    g.link(coordinates.outputs["Object"], mapping.inputs["Vector"])
    vector = mapping.outputs[0]
    grain = g.node("ShaderNodeTexNoise")
    grain.inputs["Scale"].default_value = 7.0
    grain.inputs["Detail"].default_value = 6.0
    g.link(coordinates.outputs["Object"], grain.inputs["Vector"])
    fine = g.node("ShaderNodeTexNoise")
    fine.inputs["Scale"].default_value = 45.0
    fine.inputs["Detail"].default_value = 5.0
    g.link(coordinates.outputs["Object"], fine.inputs["Vector"])

    def texture(path, data):
        item = g.node("ShaderNodeTexImage", projection="BOX", projection_blend=0.25)
        item.image = load(path, data)
        g.link(vector, item.inputs[0])
        return item.outputs[0]

    roughness = None
    if image:
        item = g.node("ShaderNodeTexImage")
        item.image = load(LABELS / f"{image}.png")
        base = item.outputs[0]
    elif surface:
        base = texture(surface_file(surface, "color"), False)
        if gray > 0:
            hue = g.node("ShaderNodeHueSaturation")
            hue.inputs["Saturation"].default_value = 1.0 - gray
            g.link(base, hue.inputs["Color"])
            base = hue.outputs[0]
        if tint:
            base = g.mix(1.0, base, tint, "MULTIPLY")
        path = surface_file(surface, "rough")
        if path:
            value = texture(path, True)
            split = g.node("ShaderNodeSeparateColor")
            g.link(value, split.inputs[0])
            roughness = split.outputs[0]
        else:
            path = surface_file(surface, "arm")
            if path:
                split = g.node("ShaderNodeSeparateColor")
                g.link(texture(path, True), split.inputs[0])
                roughness = split.outputs[1]
        path = surface_file(surface, "disp")
        if path and bump > 0:
            height = texture(path, True)
            relief = g.node("ShaderNodeBump")
            relief.inputs["Strength"].default_value = bump
            relief.inputs["Distance"].default_value = 0.004
            g.link(height, relief.inputs["Height"])
            g.link(relief.outputs[0], shader.inputs["Normal"])
    else:
        shade = g.remap(grain.outputs[0], 0.3, 0.7, 1.0 - noise, 1.0 + noise)
        combine = g.node("ShaderNodeCombineColor")
        for index in range(3):
            g.link(shade, combine.inputs[index])
        base = g.mix(1.0, color, combine.outputs[0], "MULTIPLY")
    if roughness is None:
        roughness = g.remap(fine.outputs[0], 0.3, 0.7, max(0.05, rough - 0.08), min(1.0, rough + 0.1))
    else:
        roughness = g.math("MULTIPLY", roughness, rough * 2.0, True)
    metallic = None
    if wear > 0:
        soft = g.node("ShaderNodeBevel", samples=4)
        soft.inputs["Radius"].default_value = wear_radius
        geometry = g.node("ShaderNodeNewGeometry")
        dot = g.node("ShaderNodeVectorMath", operation="DOT_PRODUCT")
        g.link(soft.outputs[0], dot.inputs[0])
        g.link(geometry.outputs["Normal"], dot.inputs[1])
        edge = g.remap(g.math("SUBTRACT", 1.0, dot.outputs["Value"]), 0.01, 0.12)
        rub = g.remap(g.math("ADD", fine.outputs[0], g.math("MULTIPLY", grain.outputs[0], 0.7)), 0.72, 0.98)
        spots = g.remap(g.math("ADD", fine.outputs[0], g.math("MULTIPLY", grain.outputs[0], 0.7)), 1.02, 1.08)
        amount = g.math("ADD", g.math("MULTIPLY", edge, rub), g.math("MULTIPLY", spots, 0.6), True)
        amount = g.math("MULTIPLY", amount, wear, True)
        base = g.mix(amount, base, wear_color)
        roughness = g.math("ADD", g.math("MULTIPLY", roughness, g.math("SUBTRACT", 1.0, amount)), g.math("MULTIPLY", amount, 0.38))
        metallic = g.math("ADD", g.math("MULTIPLY", amount, wear_metal), g.math("MULTIPLY", g.math("SUBTRACT", 1.0, amount), metal))
    if dirt > 0:
        occlusion = g.node("ShaderNodeAmbientOcclusion", samples=6)
        occlusion.inputs["Distance"].default_value = dirt_size
        shadow = g.remap(g.math("SUBTRACT", 1.0, occlusion.outputs["AO"]), 0.15, 0.75)
        patch = g.remap(grain.outputs[0], 0.35, 0.75, 0.25, 1.0)
        amount = g.math("ADD", g.math("MULTIPLY", shadow, patch), g.remap(grain.outputs[0], 0.55, 0.85, 0.0, 0.35), True)
        amount = g.math("MULTIPLY", amount, dirt, True)
        base = g.mix(amount, base, dirt_color)
        roughness = g.math("ADD", roughness, g.math("MULTIPLY", amount, 0.25), True)
        if metallic is not None or metal > 0:
            source = metallic if metallic is not None else metal
            metallic = g.math("MULTIPLY", source, g.math("SUBTRACT", 1.0, amount))
    g.link(base, shader.inputs["Base Color"])
    g.link(roughness, shader.inputs["Roughness"])
    if metallic is None:
        shader.inputs["Metallic"].default_value = metal
    else:
        g.link(metallic, shader.inputs["Metallic"])
    if emit:
        shader.inputs["Emission Color"].default_value = (*emit, 1.0)
        shader.inputs["Emission Strength"].default_value = 1.0
    return material


def mat(name):
    return {
        "shingle": lambda: make("shingle", "cati", 0.55, tint=(0.95, 0.95, 1.0), rough=0.85, bump=0.6, dirt=0.35),
        "siding": lambda: make("siding", "cephe", 0.5, rough=0.6, bump=0.4, dirt=0.3),
        "brick": lambda: make("brick", "tugla", 0.8, rough=0.8, bump=0.6, dirt=0.5),
        "concrete": lambda: make("concrete", "beton_duvar", 0.7, rough=0.8, bump=0.3, dirt=0.5),
        "terracotta": lambda: make("terracotta", color=(0.42, 0.18, 0.1), rough=0.8, dirt=0.6),
        "curtain": lambda: make("curtain", "kadife", 1.3, gray=0.55, tint=(1.5, 1.35, 1.1), rough=0.9, bump=0.2, dirt=0.35),
        "wood_dark": lambda: make("wood_dark", "koyu_ahsap", 1.1, tint=(1.5, 1.35, 1.25), turn=(0, 90, 0), rough=0.42, wear=0.5, wear_color=(0.23, 0.13, 0.07), wear_metal=0, dirt=0.5),
        "wood_office": lambda: make("wood_office", "parke_acik", 0.7, tint=(0.62, 0.52, 0.42), turn=(0, 90, 0), rough=0.4, bump=0.1, wear=0.35, wear_color=(0.42, 0.31, 0.2), wear_metal=0, dirt=0.55),
        "wood_board": lambda: make("wood_board", "parke_acik", 0.9, tint=(0.66, 0.56, 0.46), rough=0.5, bump=0.4, wear=0.4, wear_color=(0.5, 0.38, 0.25), wear_metal=0, dirt=0.7),
        "white_paint": lambda: make("white_paint", color=(0.66, 0.65, 0.6), rough=0.42, wear=0.35, wear_color=(0.36, 0.28, 0.2), wear_metal=0, dirt=0.5),
        "steel": lambda: make("steel", color=(0.52, 0.52, 0.51), rough=0.3, metal=1.0, dirt=0.3),
        "chrome": lambda: make("chrome", color=(0.72, 0.72, 0.71), rough=0.16, metal=1.0, dirt=0.22),
        "brass": lambda: make("brass", color=(0.62, 0.44, 0.19), rough=0.3, metal=1.0, dirt=0.45),
        "dark_metal": lambda: make("dark_metal", color=(0.05, 0.052, 0.055), rough=0.45, metal=0.3, wear=0.8, dirt=0.35),
        "cast_iron": lambda: make("cast_iron", "metal_eski", 1.6, tint=(0.62, 0.6, 0.6), gray=0.35, rough=0.5, metal=0.7, bump=0.4, dirt=0.5),
        "rust": lambda: make("rust", "metal_eski", 1.2, rough=0.6, metal=0.4, bump=0.6, dirt=0.5),
        "red_paint": lambda: make("red_paint", color=(0.36, 0.035, 0.025), rough=0.42, wear=1.0, dirt=0.5),
        "gray_paint": lambda: make("gray_paint", color=(0.24, 0.26, 0.265), rough=0.5, wear=0.85, dirt=0.5),
        "fire_paint": lambda: make("fire_paint", color=(0.27, 0.055, 0.04), rough=0.46, wear=0.8, dirt=0.55),
        "green_paint": lambda: make("green_paint", color=(0.095, 0.16, 0.13), rough=0.5, wear=1.0, dirt=0.6),
        "yellow_paint": lambda: make("yellow_paint", color=(0.62, 0.37, 0.03), rough=0.45, wear=0.9, dirt=0.5),
        "blue_paint": lambda: make("blue_paint", color=(0.06, 0.13, 0.2), rough=0.42, wear=0.6, dirt=0.5),
        "zinc": lambda: make("zinc", color=(0.42, 0.43, 0.43), rough=0.42, metal=0.85, wear=0.4, dirt=0.5),
        "enamel": lambda: make("enamel", color=(0.74, 0.74, 0.7), rough=0.34, wear=0.4, dirt=0.4),
        "plastic_black": lambda: make("plastic_black", color=(0.022, 0.022, 0.024), rough=0.5, dirt=0.25),
        "plastic_gray": lambda: make("plastic_gray", color=(0.32, 0.32, 0.31), rough=0.5, dirt=0.4),
        "plastic_white": lambda: make("plastic_white", color=(0.72, 0.71, 0.66), rough=0.45, dirt=0.4),
        "rubber": lambda: make("rubber", color=(0.03, 0.03, 0.03), rough=0.85, dirt=0.3),
        "ceramic": lambda: make("ceramic", color=(0.72, 0.68, 0.58), rough=0.25, dirt=0.5),
        "floor_sheet": lambda: make("floor_sheet", "baklava_sac", 1.0, gray=0.8, tint=(1.5, 1.5, 1.5), rough=0.5, metal=0.6, bump=0.7, dirt=0.4),
        "lino": lambda: make("lino", "garaj_zemin", 0.8, tint=(0.7, 0.6, 0.55), rough=0.42, bump=0.15, dirt=0.5),
        "laminate": lambda: make("laminate", "parke_acik", 0.5, tint=(0.52, 0.36, 0.26), turn=(0, 90, 0), rough=0.3, bump=0.0, dirt=0.35),
        "seat_red": lambda: make("seat_red", color=(0.34, 0.06, 0.035), rough=0.4, wear=0.4, wear_color=(0.5, 0.2, 0.14), wear_metal=0, dirt=0.55),
        "concrete": lambda: make("concrete", "beton_kirli", 0.8, rough=0.55, bump=0.5, dirt=0.5),
        "light": lambda: make("light", color=(0.9, 0.9, 0.86), rough=0.5, dirt=0, emit=(1.0, 0.98, 0.92)),
        "light_amber": lambda: make("light_amber", color=(0.7, 0.35, 0.06), rough=0.4, dirt=0, emit=(1.0, 0.45, 0.08)),
        "light_red": lambda: make("light_red", color=(0.6, 0.05, 0.03), rough=0.4, dirt=0, emit=(1.0, 0.08, 0.04)),
        "light_green": lambda: make("light_green", color=(0.1, 0.6, 0.15), rough=0.4, dirt=0, emit=(0.15, 1.0, 0.3)),
        "light_cyan": lambda: make("light_cyan", color=(0.3, 0.7, 0.7), rough=0.4, dirt=0, emit=(0.35, 0.95, 1.0)),
        "glass": lambda: make("glass", color=(0.75, 0.8, 0.8), glass=True),
        "glass_dark": lambda: make("glass_dark", color=(0.012, 0.014, 0.016), rough=0.1, dirt=0.25),
        "key_black": lambda: make("key_black", color=(0.07, 0.07, 0.07), rough=0.4, dirt=0.2),
        "carton": lambda: make("carton", color=(0.42, 0.3, 0.19), rough=0.8, dirt=0.35),
        "paper": lambda: make("paper", color=(0.62, 0.58, 0.48), rough=0.9, dirt=0.15),
        "copper": lambda: make("copper", color=(0.62, 0.3, 0.17), rough=0.34, metal=1.0, dirt=0.35),
        "leather": lambda: make("leather", "deri", 2.0, tint=(0.2, 0.11, 0.07), rough=0.5, dirt=0.4),
    }[name]() if name not in CACHE else CACHE[name]


def label_mat(image, rough=0.45, dirt=0.15, metal=0.0, emit=False):
    key = f"label_{image}_{int(emit)}"
    if key in CACHE:
        return CACHE[key]
    material = make(key, image=image, rough=rough, dirt=dirt, metal=metal)
    if emit:
        tree = material.node_tree
        shader = next(n for n in tree.nodes if n.bl_idname == "ShaderNodeBsdfPrincipled")
        picture = next(n for n in tree.nodes if n.bl_idname == "ShaderNodeTexImage")
        tree.links.new(picture.outputs[0], shader.inputs["Emission Color"])
        shader.inputs["Emission Strength"].default_value = 1.0
    return material


# ------------------------------------------------------------------ geometry helpers

def finish(name, bm, material, bevel=0.0, seg=2, matrix=None):
    mesh = bpy.data.meshes.new(name)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(mat(material) if isinstance(material, str) else material)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    if bevel > 0:
        modifier = obj.modifiers.new("bevel", "BEVEL")
        modifier.width = bevel
        modifier.segments = seg
        modifier.limit_method = "ANGLE"
        modifier.angle_limit = math.radians(35)
    if matrix is not None:
        obj.matrix_world = matrix
    OBJECTS.append(obj)
    return obj


def box(c, s, material, bevel=0.003, seg=2, rot=(0, 0, 0)):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(s), verts=bm.verts)
    matrix = Matrix.Translation(Vector(c)) @ Euler([math.radians(v) for v in rot]).to_matrix().to_4x4()
    return finish("box", bm, material, min(bevel, min(s) * 0.45), seg, matrix)


def span(a, b, material, bevel=0.003, seg=2):
    a = Vector(a)
    b = Vector(b)
    return box((a + b) / 2, [abs(v) for v in (b - a)], material, bevel, seg)


def align(p0, p1):
    d = Vector(p1) - Vector(p0)
    return Matrix.Translation((Vector(p0) + Vector(p1)) / 2) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4(), d.length


def cyl(p0, p1, r, material, sides=20, bevel=0.0015, r2=None):
    matrix, length = align(p0, p1)
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=sides, radius1=r, radius2=r if r2 is None else r2, depth=length)
    return finish("cyl", bm, material, min(bevel, r * 0.3), 2, matrix)


def lathe(profile, material, center=(0, 0, 0), sides=28, axis="Z", uv=False):
    bm = bmesh.new()
    layer = bm.loops.layers.uv.new("uv") if uv else None
    rings = []
    for r, z in profile:
        rings.append([bm.verts.new((math.cos(i * math.tau / sides) * max(r, 1e-5), math.sin(i * math.tau / sides) * max(r, 1e-5), z)) for i in range(sides)])
    for k in range(len(rings) - 1):
        for i in range(sides):
            j = (i + 1) % sides
            face = bm.faces.new((rings[k][i], rings[k][j], rings[k + 1][j], rings[k + 1][i]))
            if uv:
                z0, z1 = profile[0][1], profile[-1][1]
                for loop, (a, b) in zip(face.loops, ((i, k), (i + 1, k), (i + 1, k + 1), (i, k + 1))):
                    loop[layer].uv = (a / sides, (profile[b][1] - z0) / max(1e-6, z1 - z0))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    matrix = Matrix.Translation(Vector(center))
    if axis == "Y":
        matrix = matrix @ Matrix.Rotation(math.radians(90), 4, "X")
    elif axis == "X":
        matrix = matrix @ Matrix.Rotation(math.radians(90), 4, "Y")
    return finish("lathe", bm, material, 0, 2, matrix)


def torus(c, big, small, material, axis="Z", sides=36, minor=10, arc=math.tau):
    bm = bmesh.new()
    closed = arc >= math.tau - 1e-4
    count = sides if closed else sides + 1
    rings = []
    for i in range(count):
        a = arc * i / sides
        center = Vector((math.cos(a) * big, math.sin(a) * big, 0))
        out = Vector((math.cos(a), math.sin(a), 0))
        rings.append([bm.verts.new(center + out * math.cos(k * math.tau / minor) * small + Vector((0, 0, 1)) * math.sin(k * math.tau / minor) * small) for k in range(minor)])
    for i in range(count if closed else count - 1):
        a = rings[i]
        b = rings[(i + 1) % count]
        for k in range(minor):
            bm.faces.new((a[k], b[k], b[(k + 1) % minor], a[(k + 1) % minor]))
    matrix = Matrix.Translation(Vector(c))
    if axis == "Y":
        matrix = matrix @ Matrix.Rotation(math.radians(90), 4, "X")
    elif axis == "X":
        matrix = matrix @ Matrix.Rotation(math.radians(90), 4, "Y")
    return finish("torus", bm, material, 0, 2, matrix)


def fillet(points, radius, steps=5):
    points = [Vector(p) for p in points]
    result = [points[0]]
    for i in range(1, len(points) - 1):
        a, b, c = points[i - 1], points[i], points[i + 1]
        r = min(radius, (a - b).length * 0.45, (c - b).length * 0.45)
        p = b + (a - b).normalized() * r
        q = b + (c - b).normalized() * r
        for k in range(steps + 1):
            t = k / steps
            result.append(p.lerp(b, t).lerp(b.lerp(q, t), t))
    result.append(points[-1])
    return result


def tube(points, r, material, bend=0.05, resolution=3, steps=5):
    curve = bpy.data.curves.new("tube", "CURVE")
    curve.dimensions = "3D"
    curve.bevel_depth = r
    curve.bevel_resolution = resolution
    curve.use_fill_caps = True
    path = fillet(points, bend, steps) if len(points) > 2 else [Vector(p) for p in points]
    spline = curve.splines.new("POLY")
    spline.points.add(len(path) - 1)
    for point, p in zip(spline.points, path):
        point.co = (*p, 1.0)
    curve.materials.append(mat(material) if isinstance(material, str) else material)
    obj = bpy.data.objects.new("tube", curve)
    bpy.context.scene.collection.objects.link(obj)
    OBJECTS.append(obj)
    return obj


def prism(outline, depth, material, plane="XZ", at=(0, 0, 0), bevel=0.002, seg=2):
    """Extrude a 2D outline. plane names the axes of the outline, extrusion runs along the third one, centred."""
    bm = bmesh.new()
    axes = {"XZ": (Vector((1, 0, 0)), Vector((0, 0, 1)), Vector((0, 1, 0))),
            "YZ": (Vector((0, 1, 0)), Vector((0, 0, 1)), Vector((1, 0, 0))),
            "XY": (Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))}[plane]
    front = [bm.verts.new(axes[0] * a + axes[1] * b - axes[2] * depth / 2) for a, b in outline]
    back = [bm.verts.new(axes[0] * a + axes[1] * b + axes[2] * depth / 2) for a, b in outline]
    bm.faces.new(front)
    bm.faces.new(list(reversed(back)))
    n = len(outline)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((front[i], back[i], back[j], front[j]))
    return finish("prism", bm, material, bevel, seg, Matrix.Translation(Vector(at)))


def disk_label(c, radius, image, span, sides=56):
    """Yuvarlak baskı: görselin yalnız dairesel kısmı kullanılır."""
    bm = bmesh.new()
    layer = bm.loops.layers.uv.new("uv")
    ring = []
    for i in range(sides):
        a = 2 * math.pi * i / sides
        ring.append((math.cos(a) * radius, math.sin(a) * radius))
    verts = [bm.verts.new((c[0] + x, c[1], c[2] + z)) for x, z in ring]
    face = bm.faces.new(verts)
    for loop, (x, z) in zip(face.loops, ring):
        loop[layer].uv = (x / span + 0.5, z / span + 0.5)
    face.normal_update()
    if face.normal.y > 0:
        face.normal_flip()
    mesh = bpy.data.meshes.new("label")
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(label_mat(image))
    obj = bpy.data.objects.new("label", mesh)
    bpy.context.scene.collection.objects.link(obj)
    OBJECTS.append(obj)
    return obj


def label(c, size, image, normal=(0, -1, 0), up=(0, 0, 1), **settings):
    n = Vector(normal).normalized()
    v = Vector(up).normalized()
    u = v.cross(n).normalized()
    v = n.cross(u).normalized()
    c = Vector(c)
    bm = bmesh.new()
    layer = bm.loops.layers.uv.new("uv")
    corners = [(-0.5, -0.5), (0.5, -0.5), (0.5, 0.5), (-0.5, 0.5)]
    verts = [bm.verts.new(c + u * a * size[0] + v * b * size[1]) for a, b in corners]
    face = bm.faces.new(verts)
    for loop, (a, b) in zip(face.loops, corners):
        loop[layer].uv = (a + 0.5, b + 0.5)
    mesh = bpy.data.meshes.new("label")
    face.normal_update()
    if face.normal.dot(n) < 0:
        face.normal_flip()
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(label_mat(image, **settings) if isinstance(image, str) else image)
    obj = bpy.data.objects.new("label", mesh)
    bpy.context.scene.collection.objects.link(obj)
    OBJECTS.append(obj)
    return obj


def text(string, c, size, material, normal=(0, -1, 0), depth=0.0015):
    curve = bpy.data.curves.new("text", "FONT")
    curve.body = string
    curve.size = size
    curve.extrude = depth
    curve.align_x = "CENTER"
    curve.align_y = "CENTER"
    curve.materials.append(mat(material))
    obj = bpy.data.objects.new("text", curve)
    rotation = Matrix.Rotation(math.radians(90), 4, "X") if normal[1] < 0 else Matrix.Rotation(math.radians(180), 4, "Z") @ Matrix.Rotation(math.radians(90), 4, "X")
    obj.matrix_world = Matrix.Translation(Vector(c)) @ rotation
    bpy.context.scene.collection.objects.link(obj)
    OBJECTS.append(obj)
    return obj


def bolts(points, axis, material="zinc", r=0.009, h=0.006):
    for p in points:
        a = Vector(p)
        cyl(a, a + Vector(axis) * h, r, material, 6, 0.001)


# ------------------------------------------------------------------ doors (0.96 x 0.045 x 2.07, hinge at -x)

DW, DH, DT = 0.96, 2.07, 0.045


def lever(x, z, metal):
    for s in (-1, 1):
        y = s * DT / 2
        lathe([(0.0, 0), (0.026, 0), (0.026, 0.006), (0.02, 0.009), (0.0, 0.009)], metal, (x, y, z), 24, "Y").matrix_world = (
            Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(90 * -s * -1), 4, "X"))
        cyl((x, y, z), (x, y + s * 0.05, z), 0.009, metal, 14)
        tube([(x, y + s * 0.05, z), (x - 0.03, y + s * 0.056, z), (x - 0.125, y + s * 0.052, z - 0.002)], 0.0095, metal, 0.015)
        lathe([(0.0, 0), (0.017, 0), (0.017, 0.005), (0.0, 0.005)], metal, (x, y, z - 0.09), 20, "Y").matrix_world = (
            Matrix.Translation((x, y, z - 0.09)) @ Matrix.Rotation(math.radians(90 * s), 4, "X"))
        cyl((x, y + s * 0.004, z - 0.09), (x, y + s * 0.0065, z - 0.09), 0.006, "plastic_black", 10, 0.0)


def knob(x, z, metal):
    for s in (-1, 1):
        y = s * DT / 2
        prism([(-0.022, -0.09), (0.022, -0.09), (0.022, 0.07), (0.012, 0.09), (-0.012, 0.09), (-0.022, 0.07)], 0.006, metal, "XZ", (x, y + s * 0.003, z), 0.002)
        profile = [(0.009, 0), (0.009, 0.026), (0.016, 0.032), (0.027, 0.042), (0.029, 0.052), (0.022, 0.063), (0.0, 0.066)]
        item = lathe(profile, metal, (0, 0, 0), 24)
        item.matrix_world = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(90 if s < 0 else -90), 4, "X")
        cyl((x, y + s * 0.006, z - 0.055), (x, y + s * 0.0075, z - 0.055), 0.0055, "plastic_black", 10, 0)


def hinges(metal):
    for z in (0.22, 1.05, 1.86):
        cyl((-DW / 2 - 0.004, 0.024, z - 0.05), (-DW / 2 - 0.004, 0.024, z + 0.05), 0.008, metal, 12)


def panelled(material, rows, columns=2, stile=0.115, rail=0.12, relief=0.012):
    span((-DW / 2, -DT / 2, 0), (-DW / 2 + stile, DT / 2, DH), material, 0.003)
    span((DW / 2 - stile, -DT / 2, 0), (DW / 2, DT / 2, DH), material, 0.003)
    inner = DW - stile * 2
    edges = [0.0]
    for low, high in rows:
        span((-inner / 2, -DT / 2, edges[-1]), (inner / 2, DT / 2, low), material, 0.0015)
        width = (inner - rail * 0.8 * (columns - 1)) / columns
        for c in range(columns):
            x0 = -inner / 2 + c * (width + rail * 0.8)
            if c > 0:
                span((x0 - rail * 0.8, -DT / 2, low), (x0, DT / 2, high), material, 0.0015)
            span((x0, -DT / 2 + relief, low), (x0 + width, DT / 2 - relief, high), material, 0.0)
            for s in (-1, 1):
                y = s * (DT / 2 - relief)
                raised = box((x0 + width / 2, y, (low + high) / 2), (width - 0.05, relief * 1.5, high - low - 0.05), material, 0.0055, 2)
                m = 0.014
                for a, b in (((x0, low), (x0 + m, high)), ((x0 + width - m, low), (x0 + width, high)), ((x0, low), (x0 + width, low + m)), ((x0, high - m), (x0 + width, high))):
                    span((a[0], y - relief * 0.35, a[1]), (b[0], y + relief * 0.35, b[1]), material, 0.004)
        edges.append(high)
    span((-inner / 2, -DT / 2, edges[-1]), (inner / 2, DT / 2, DH), material, 0.0015)


def kapi_ofis():
    box((0, 0, DH / 2), (DW, DT, DH), "wood_office", 0.002)
    for s in (-1, 1):
        box((0, s * (DT / 2 + 0.001), 0.13), (DW - 0.05, 0.0025, 0.2), "steel", 0.001)
    lever(DW / 2 - 0.075, 1.0, "steel")
    hinges("steel")
    box((0.05, -DT / 2 - 0.004, 1.55), (0.24, 0.007, 0.07), "steel", 0.002)
    box((0.05, -DT / 2 - 0.0085, 1.55), (0.21, 0.002, 0.05), "paper", 0.0)
    box((-0.25, DT / 2 + 0.024, 2.0), (0.24, 0.045, 0.055), "steel", 0.006)
    tube([(-0.15, DT / 2 + 0.05, 2.0), (0.1, DT / 2 + 0.07, 2.0)], 0.007, "steel")


def kapi_otel():
    panelled("wood_dark", [(0.21, 0.78), (0.92, 1.5), (1.62, 1.95)])
    knob(DW / 2 - 0.058, 1.0, "brass")
    hinges("brass")
    for s in (-1, 1):
        item = lathe([(0, 0), (0.034, 0), (0.034, 0.003), (0.03, 0.005), (0, 0.005)], "brass", sides=32)
        item.matrix_world = Matrix.Translation((0, s * DT / 2, 1.56)) @ Matrix.Rotation(math.radians(90 if s < 0 else -90), 4, "X") @ Matrix.Diagonal((1.7, 1.0, 1.0, 1.0))
        cyl((0, s * DT / 2, 1.44), (0, s * (DT / 2 + 0.004), 1.44), 0.009, "brass", 14)


def kapi_ev():
    panelled("white_paint", [(0.22, 0.86), (1.02, 1.92)], 2, 0.12, 0.13)
    knob(DW / 2 - 0.06, 1.0, "brass")
    hinges("brass")
    box((0, -DT / 2 - 0.003, 0.94), (0.26, 0.006, 0.05), "brass", 0.002)


def kapi_yangin():
    box((0, 0, DH / 2), (DW, DT, DH), "fire_paint", 0.002)
    for s in (-1, 1):
        box((0, s * (DT / 2 + 0.001), 0.16), (DW - 0.04, 0.003, 0.28), "steel", 0.001)
        for x in (-0.42, 0.42):
            bolts([(x, s * (DT / 2 + 0.002), z) for z in (0.05, 0.27)], (0, s, 0), "zinc", 0.007, 0.003)
    y = -DT / 2
    for x in (-0.36, 0.36):
        box((x, y - 0.03, 1.02), (0.07, 0.06, 0.13), "gray_paint", 0.008)
    box((0, y - 0.052, 1.02), (0.68, 0.035, 0.055), "steel", 0.012, 3)
    y = DT / 2
    box((DW / 2 - 0.09, y + 0.004, 1.0), (0.06, 0.008, 0.2), "steel", 0.003)
    tube([(DW / 2 - 0.09, y + 0.005, 1.03), (DW / 2 - 0.09, y + 0.055, 1.03), (DW / 2 - 0.22, y + 0.055, 1.03)], 0.01, "steel", 0.02)
    hinges("steel")
    label((0, -DT / 2 - 0.002, 1.62), (0.2, 0.2), "elektrik")
    label((0, DT / 2 + 0.002, 1.62), (0.2, 0.2), "elektrik", (0, 1, 0))


def kapi_celik():
    box((0, 0, DH / 2), (DW, DT, DH), "green_paint", 0.003)
    for s in (-1, 1):
        y = s * DT / 2
        for a, b in (((-DW / 2, 0), (-DW / 2 + 0.07, DH)), ((DW / 2 - 0.07, 0), (DW / 2, DH)), ((-DW / 2, 0), (DW / 2, 0.07)), ((-DW / 2, DH - 0.07), (DW / 2, DH)), ((-DW / 2, 0.66), (DW / 2, 0.73)), ((-DW / 2, 1.36), (DW / 2, 1.43))):
            span((a[0], y, a[1]), (b[0], y + s * 0.008, b[1]), "green_paint", 0.002)
        points = [(x, y + s * 0.008, z) for x in (-DW / 2 + 0.035, DW / 2 - 0.035) for z in [0.1 + i * 0.208 for i in range(10)]]
        points += [(-0.3 + i * 0.15, y + s * 0.008, z) for i in range(5) for z in (0.695, 1.395)]
        for p in points:
            item = lathe([(0.011, 0), (0.009, 0.005), (0.004, 0.0075), (0, 0.008)], "green_paint", sides=10)
            item.matrix_world = Matrix.Translation(p) @ Matrix.Rotation(math.radians(90 if s < 0 else -90), 4, "X")
        cyl((0.05, y, 1.05), (0.05, y + s * 0.06, 1.05), 0.022, "cast_iron", 16)
        torus((0.05, y + s * 0.065, 1.05), 0.14, 0.011, "red_paint", "Y")
        for a in range(4):
            r = math.radians(a * 90 + 20)
            cyl((0.05, y + s * 0.06, 1.05), (0.05 + math.cos(r) * 0.14, y + s * 0.065, 1.05 + math.sin(r) * 0.14), 0.008, "red_paint", 10)
        label((0, y + s * 0.0015, 0.36), (0.78, 0.1), "serit", (0, s, 0))
    hinges("cast_iron")


# ------------------------------------------------------------------ lifts, shutters, controls

def asansor_kabin():
    w, d, h, t = 2.2, 2.0, 2.42, 0.03
    span((-w / 2, -d / 2, 0), (w / 2, d / 2, 0.03), "floor_sheet", 0)
    span((-w / 2, -d / 2, h - 0.03), (w / 2, d / 2, h), "gray_paint", 0)
    for x in (-w / 2 + t / 2, w / 2 - t / 2):
        span((x - t / 2, -d / 2, 0.03), (x + t / 2, d / 2, h - 0.03), "steel", 0)
    span((-w / 2, d / 2 - t, 0.03), (w / 2, d / 2, h - 0.03), "steel", 0)
    for s in (-1, 1):
        x = s * (w / 2 - t)
        for i in range(3):
            y = -d / 2 + 0.36 + i * 0.63
            for z0, z1, m in ((0.16, 0.92, "steel"), (1.02, 2.22, "laminate")):
                box((x - s * 0.008, y, (z0 + z1) / 2), (0.016, 0.59, z1 - z0), m, 0.005)
        tube([(x, -0.7, 0.97), (x - s * 0.06, -0.7, 0.97), (x - s * 0.06, 0.8, 0.97), (x, 0.8, 0.97)], 0.016, "chrome", 0.04)
        span((x, -d / 2, 0.03), (x - s * 0.014, d / 2, 0.14), "dark_metal", 0.003)
    for i in range(3):
        x = -w / 2 + 0.42 + i * 0.68
        for z0, z1, m in ((0.16, 0.92, "steel"), (1.02, 2.22, "laminate")):
            box((x, d / 2 - t - 0.008, (z0 + z1) / 2), (0.64, 0.016, z1 - z0), m, 0.005)
    tube([(-0.9, d / 2 - t, 0.97), (-0.9, d / 2 - t - 0.06, 0.97), (0.9, d / 2 - t - 0.06, 0.97), (0.9, d / 2 - t, 0.97)], 0.016, "chrome", 0.04)
    span((-w / 2, d / 2 - t, 0.03), (w / 2, d / 2 - t - 0.014, 0.14), "dark_metal", 0.003)
    for s in (-1, 1):
        span((s * 0.52, -d / 2, 0.03), (s * w / 2, -d / 2 + 0.05, h - 0.03), "steel", 0.003)
    span((-0.52, -d / 2, 2.12), (0.52, -d / 2 + 0.05, h - 0.03), "steel", 0.003)
    box((0.8, -d / 2 + 0.056, 1.2), (0.3, 0.014, 1.05), "steel", 0.004)
    label((0.8, -d / 2 + 0.0645, 1.2), (0.27, 0.945), "asansor_dugme", (0, 1, 0), metal=0.4)
    for x in (-0.5, 0.5):
        for y in (-0.42, 0.42):
            box((x, y, h - 0.034), (0.74, 0.6, 0.02), "enamel", 0.004)
            box((x, y, h - 0.047), (0.62, 0.48, 0.012), "light", 0.002)
    for y in (-0.08, 0.0, 0.08):
        box((0, y, h - 0.036), (0.5, 0.03, 0.014), "plastic_black", 0.002)


def asansor_kanat():
    box((0, 0, 1.06), (0.53, 0.035, 2.12), "steel", 0.003)
    for x in (-0.13, 0.0, 0.13):
        for s in (-1, 1):
            box((x, s * 0.0175, 1.06), (0.005, 0.003, 2.0), "dark_metal", 0)
    box((0.262, 0, 1.06), (0.012, 0.026, 2.1), "rubber", 0.002)


def asansor_panel():
    box((0, 0, 0.16), (0.12, 0.012, 0.32), "steel", 0.003)
    lathe([(0, 0), (0.027, 0), (0.027, 0.006), (0.022, 0.009), (0, 0.009)], "dark_metal", (0, -0.006, 0.12), 24, "Y")
    cyl((0, -0.006, 0.12), (0, -0.018, 0.12), 0.019, "light_amber", 24, 0.002)
    box((0, -0.006, 0.23), (0.085, 0.004, 0.07), "glass_dark", 0.002)
    prism([(-0.013, 0.0), (0.013, 0.0), (0, 0.022)], 0.002, "light_red", "XZ", (0, -0.0088, 0.22), 0)
    bolts([(x, -0.006, z) for x in (-0.048, 0.048) for z in (0.014, 0.306)], (0, -1, 0), "zinc", 0.004, 0.0015)


def kepenk_kanat():
    slat = 0.1
    outline = [(-0.004, 0.0), (-0.016, 0.02), (-0.02, 0.05), (-0.016, 0.08), (-0.004, 0.1), (0.004, 0.1), (-0.009, 0.08), (-0.013, 0.05), (-0.009, 0.02), (0.004, 0.0)]
    for i in range(26):
        prism([(a, b + 0.1 + i * slat) for a, b in outline], 1.0, "zinc", "YZ", (0, 0, 0), 0)
    span((-0.5, -0.022, 0), (0.5, 0.022, 0.1), "gray_paint", 0.004)
    span((-0.5, -0.012, -0.0), (0.5, 0.012, 0.012), "rubber", 0.002)


def tus_takimi():
    box((0, 0, 0.115), (0.145, 0.036, 0.23), "dark_metal", 0.007, 3)
    label((0, -0.0185, 0.115), (0.128, 0.2), "tus_takimi", dirt=0.1)
    box((-0.034, -0.0195, 0.198), (0.012, 0.004, 0.006), "light_red", 0.001)
    tube([(0, 0.008, 0.23), (0, 0.008, 0.42)], 0.007, "zinc")


def kart():
    box((0, 0, 0.0009), (0.0856, 0.054, 0.0018), "plastic_white", 0.0008)
    label((0, 0, 0.00195), (0.084, 0.0525), "kart", (0, 0, 1), (0, 1, 0), rough=0.3)
    tube([(-0.01, 0.027, 0.001), (-0.05, 0.09, 0.001), (0.02, 0.14, 0.001), (0.05, 0.08, 0.001), (0.008, 0.027, 0.001)], 0.0022, "blue_paint", 0.04)


def sigorta():
    cyl((-0.045, 0, 0.024), (0.045, 0, 0.024), 0.022, "ceramic", 28, 0.003)
    for s in (-1, 1):
        cyl((s * 0.044, 0, 0.024), (s * 0.066, 0, 0.024), 0.0238, "brass", 28, 0.003)
        box((s * 0.082, 0, 0.024), (0.036, 0.004, 0.026), "copper", 0.0015)
    cyl((-0.02, 0, 0.024), (0.02, 0, 0.024), 0.0224, "red_paint", 28, 0.0)


def vana_kolu():
    torus((0, 0, 0), 0.155, 0.0135, "red_paint", "Y", 44, 12)
    lathe([(0, -0.02), (0.03, -0.02), (0.034, 0.0), (0.03, 0.022), (0.014, 0.03), (0, 0.03)], "red_paint", (0, 0, 0), 20, "Y")
    for i in range(5):
        a = math.radians(i * 72 + 18)
        tube([(0, 0, 0), (math.cos(a) * 0.08, -0.012, math.sin(a) * 0.08), (math.cos(a) * 0.155, 0, math.sin(a) * 0.155)], 0.0095, "red_paint", 0.03)
    cyl((0, -0.03, 0), (0, -0.044, 0), 0.012, "zinc", 6)


def vana_govde():
    cyl((-0.42, 0, 0.2), (0.42, 0, 0.2), 0.08, "gray_paint", 28, 0.002)
    for x in (-0.4, -0.2, 0.2, 0.4):
        cyl((x - 0.014, 0, 0.2), (x + 0.014, 0, 0.2), 0.135, "gray_paint", 28, 0.003)
    for x in (-0.2, 0.2):
        for i in range(8):
            a = math.radians(i * 45 + 22)
            bolts([(x + math.copysign(0.014, x), math.cos(a) * 0.11, 0.2 + math.sin(a) * 0.11)], (math.copysign(1, x), 0, 0), "cast_iron", 0.013, 0.014)
    lathe([(0.0, -0.16), (0.075, -0.13), (0.125, -0.06), (0.13, 0.0), (0.125, 0.06), (0.075, 0.13), (0, 0.16)], "green_paint", (0, 0, 0.2), 28, "X")
    cyl((0, -0.06, 0.2), (0, -0.19, 0.2), 0.062, "green_paint", 24, 0.004)
    cyl((0, -0.15, 0.2), (0, -0.175, 0.2), 0.1, "green_paint", 24, 0.004)
    for i in range(6):
        a = math.radians(i * 60)
        bolts([(math.cos(a) * 0.08, -0.175, 0.2 + math.sin(a) * 0.08)], (0, -1, 0), "cast_iron", 0.011, 0.01)
    cyl((0, -0.175, 0.2), (0, -0.3, 0.2), 0.016, "steel", 16)
    cyl((0, -0.185, 0.2), (0, -0.215, 0.2), 0.03, "brass", 6, 0.003)


def cubuk():
    lathe([(0, 0), (0.0075, 0.002), (0.0088, 0.008), (0.0088, 0.128), (0.007, 0.136), (0, 0.139)], "light_green", (0, 0, 0), 18)
    lathe([(0.0, 0.126), (0.0102, 0.126), (0.0102, 0.142), (0.006, 0.146), (0, 0.146)], "plastic_black", (0, 0, 0), 18)
    torus((0, 0, 0.152), 0.006, 0.0014, "plastic_black", "Y", 16, 6)


def capa():
    cyl((0, 0, 0.0), (0, 0, 0.03), 0.17, "rubber", 32, 0.006)
    for i in range(3):
        a = math.radians(i * 120 + 90)
        d = Vector((math.cos(a), math.sin(a), 0))
        tube([d * 0.08 + Vector((0, 0, 0.26)), d * 0.2 + Vector((0, 0, 0.2)), d * 0.29 + Vector((0, 0, 0.02))], 0.013, "yellow_paint", 0.06)
        cyl(d * 0.29 + Vector((0, 0, 0)), d * 0.29 + Vector((0, 0, 0.022)), 0.04, "rubber", 20)
    lathe([(0.0, 0.03), (0.125, 0.03), (0.13, 0.05), (0.13, 0.25), (0.118, 0.28), (0.075, 0.3), (0, 0.3)], "dark_metal", sides=36)
    for i in range(9):
        torus((0, 0, 0.32 + i * 0.022), 0.066, 0.0095, "copper", "Z", 32, 8)
    cyl((0, 0, 0.3), (0, 0, 0.54), 0.055, "ceramic", 28)
    lathe([(0.0, 0.53), (0.1, 0.53), (0.106, 0.545), (0.1, 0.565), (0.05, 0.57), (0, 0.57)], "steel", sides=32)
    lathe([(0.0, 0.57), (0.03, 0.57), (0.036, 0.62), (0.036, 0.7), (0.03, 0.75), (0, 0.76)], "light_cyan", sides=20)
    for i in range(4):
        a = math.radians(i * 90 + 45)
        d = Vector((math.cos(a), math.sin(a), 0))
        tube([d * 0.085 + Vector((0, 0, 0.56)), d * 0.09 + Vector((0, 0, 0.79)), Vector((0, 0, 0.82))], 0.006, "steel", 0.05)
    lathe([(0, 0.8), (0.03, 0.8), (0.03, 0.83), (0.012, 0.84), (0.007, 0.96), (0, 0.965)], "steel", sides=16)
    label((0, -0.131, 0.155), (0.13, 0.1), "capa_panel")
    box((0, 0.13, 0.16), (0.12, 0.03, 0.13), "yellow_paint", 0.006)
    for i, m in enumerate(("light_red", "light_amber", "light_green")):
        cyl((-0.04 + i * 0.04, -0.118, 0.266), (-0.04 + i * 0.04, -0.128, 0.272), 0.008, m, 12)


def pompa_konsolu():
    outline = [(-0.3, 0.0), (0.3, 0.0), (0.3, 1.12), (0.16, 1.12), (-0.3, 0.86)]
    prism(outline, 1.5, "green_paint", "YZ", (0, 0, 0), 0.008, 3)
    span((-0.77, -0.27, 0.0), (0.77, 0.31, 0.08), "dark_metal", 0.006)
    slope = Vector((0, 0.46, 0.26)).normalized()
    normal = Vector((0, -slope.z, slope.y))
    middle = Vector((0, -0.07, 0.99)) + normal * 0.004
    label(middle, (1.36, 0.46), "pompa_panel", normal, slope)
    for i in range(3):
        base = middle + Vector((-0.402 + i * 0.401, 0, 0)) + slope * 0.066
        matrix = Matrix.Translation(base) @ normal.to_track_quat("Z", "Y").to_matrix().to_4x4()
        lathe([(0.0, 0), (0.094, 0), (0.1, 0.004), (0.1, 0.024), (0.092, 0.03), (0.086, 0.026), (0.086, 0.012), (0, 0.012)], "chrome", sides=36).matrix_world = matrix
        label(base + normal * 0.0135, (0.166, 0.166), "gosterge", normal, slope)
        button = middle + Vector((-0.402 + i * 0.401, 0, 0)) - slope * 0.115
        matrix = Matrix.Translation(button) @ normal.to_track_quat("Z", "Y").to_matrix().to_4x4()
        lathe([(0, 0), (0.038, 0), (0.038, 0.012), (0.03, 0.016), (0, 0.016)], "dark_metal", sides=28).matrix_world = matrix
        lathe([(0, 0.014), (0.028, 0.014), (0.028, 0.03), (0.022, 0.036), (0, 0.038)], ("light_cyan", "light_amber", "light_red")[i], sides=24).matrix_world = matrix
    for x in (-0.38, 0.38):
        box((x, -0.304, 0.48), (0.62, 0.012, 0.62), "green_paint", 0.004)
        box((x + 0.24, -0.314, 0.48), (0.03, 0.012, 0.1), "steel", 0.004)
        for i in range(6):
            box((x - 0.06, -0.3115, 0.28 + i * 0.022), (0.3, 0.004, 0.009), "plastic_black", 0)
    tube([(0.55, 0.2, 1.1), (0.55, 0.2, 1.32), (0.55, 0.32, 1.42)], 0.03, "gray_paint", 0.08)


# ------------------------------------------------------------------ lamps

def armatur():
    prism([(-0.075, 0.0), (0.075, 0.0), (0.095, 0.03), (0.06, 0.075), (-0.06, 0.075), (-0.095, 0.03)], 1.26, "enamel", "YZ", (0, 0, 0.02), 0.003)
    for y in (-0.045, 0.045):
        cyl((-0.6, y, 0.013), (0.6, y, 0.013), 0.013, "light", 14, 0)
        for s in (-1, 1):
            box((s * 0.612, y, 0.02), (0.022, 0.034, 0.04), "plastic_white", 0.003)
            cyl((s * 0.588, y, 0.013), (s * 0.603, y, 0.013), 0.0138, "steel", 14, 0)


def armatur_tek():
    box((0, 0, 0.055), (1.25, 0.06, 0.05), "enamel", 0.005)
    cyl((-0.6, 0, 0.013), (0.6, 0, 0.013), 0.013, "light", 14, 0)
    for s in (-1, 1):
        box((s * 0.612, 0, 0.022), (0.022, 0.032, 0.045), "plastic_white", 0.003)
        cyl((s * 0.35, 0, 0.08), (s * 0.35, 0, 0.12), 0.01, "zinc", 10)


def aplik():
    item = lathe([(0, 0), (0.1, 0), (0.108, 0.006), (0.108, 0.03), (0.098, 0.036), (0, 0.036)], "gray_paint", sides=32)
    item.matrix_world = Matrix.Translation((0, 0.065, 0.13)) @ Matrix.Rotation(math.radians(90), 4, "X") @ Matrix.Diagonal((0.78, 1.18, 1, 1))
    item = lathe([(0.082, 0.03), (0.08, 0.055), (0.066, 0.08), (0.036, 0.097), (0, 0.102)], "light", sides=28)
    item.matrix_world = Matrix.Translation((0, 0.065, 0.13)) @ Matrix.Rotation(math.radians(90), 4, "X") @ Matrix.Diagonal((0.78, 1.18, 1, 1))
    for x in (-0.036, 0.0, 0.036):
        tube([(x, 0.035, 0.03), (x, -0.03, 0.04), (x * 0.9, -0.048, 0.13), (x, -0.03, 0.22), (x, 0.035, 0.23)], 0.0036, "zinc", 0.05, 2)
    for z in (0.085, 0.175):
        tube([(-0.075, 0.03, z), (-0.055, -0.026, z), (0, -0.05, z), (0.055, -0.026, z), (0.075, 0.03, z)], 0.0036, "zinc", 0.04, 2)


def projektor_tek():
    for i in range(3):
        a = math.radians(i * 120 + 30)
        d = Vector((math.cos(a), math.sin(a), 0))
        tube([Vector((0, 0, 0.78)) + d * 0.03, d * 0.46 + Vector((0, 0, 0.02))], 0.014, "yellow_paint")
        cyl(d * 0.455 + Vector((0, 0, 0)), d * 0.465 + Vector((0, 0, 0.05)), 0.02, "rubber", 12)
        tube([Vector((0, 0, 0.42)), d * 0.24 + Vector((0, 0, 0.41))], 0.008, "yellow_paint")
    cyl((0, 0, 0.34), (0, 0, 1.52), 0.018, "yellow_paint", 16)
    cyl((0, 0, 0.74), (0, 0, 0.84), 0.034, "dark_metal", 16)
    tube([(-0.36, 0, 1.52), (0.36, 0, 1.52)], 0.015, "yellow_paint")
    for s in (-1, 1):
        x = s * 0.22
        box((x, 0.02, 1.66), (0.3, 0.09, 0.22), "dark_metal", 0.012, 3, (-12, 0, 0))
        box((x, -0.034, 1.648), (0.26, 0.01, 0.18), "light", 0.002, 2, (-12, 0, 0))
        for k in range(6):
            box((x - 0.12 + k * 0.048, 0.075, 1.67), (0.006, 0.04, 0.19), "dark_metal", 0.001, 1, (-12, 0, 0))
        tube([(x - 0.165, 0.02, 1.66), (x - 0.165, 0.02, 1.54), (x + 0.165, 0.02, 1.54), (x + 0.165, 0.02, 1.66)], 0.007, "yellow_paint", 0.02)
        for k in range(4):
            tube([(x - 0.13, -0.046, 1.59 + k * 0.04), (x + 0.13, -0.046, 1.59 + k * 0.04)], 0.0025, "zinc", 0.01, 2)
    tube([(0.0, 0.03, 1.5), (0.03, 0.06, 1.1), (0.02, 0.08, 0.5), (0.12, 0.2, 0.02), (0.42, 0.32, 0.012)], 0.006, "rubber", 0.1)


def cikis_kutusu():
    box((0, 0.02, 0.15), (0.62, 0.09, 0.27), "plastic_white", 0.006, 3)
    label((0, -0.0265, 0.15), (0.57, 0.234), "cikis_tr", emit=True, dirt=0.0)
    for x in (-0.2, 0.2):
        cyl((x, 0.02, 0.285), (x, 0.02, 0.34), 0.007, "steel", 10)


# ------------------------------------------------------------------ metro

def vagon():
    L, HW, F, IN, TOP = 7.0, 1.34, 1.1, 2.98, 3.42
    doors = (-4.6, 0.0, 4.6)
    half = 0.66
    span((-L, -HW, F - 0.12), (L, HW, F), "lino", 0)
    span((-L, -HW - 0.02, F - 0.42), (L, HW + 0.02, F - 0.1), "dark_metal", 0.01)
    roof = [(-HW - 0.03, IN - 0.02), (-HW - 0.03, IN + 0.1), (-HW + 0.14, IN + 0.3), (-HW + 0.5, TOP - 0.04), (0, TOP), (HW - 0.5, TOP - 0.04), (HW - 0.14, IN + 0.3), (HW + 0.03, IN + 0.1), (HW + 0.03, IN - 0.02)]
    prism(roof, L * 2, "zinc", "YZ", (0, 0, 0), 0.01)
    span((-L + 0.05, -HW + 0.1, IN - 0.035), (L - 0.05, HW - 0.1, IN - 0.01), "enamel", 0)
    for s in (-1, 1):
        prism([(s * (HW - 0.08), IN - 0.32), (s * (HW - 0.08), IN), (s * (HW - 0.5), IN), (s * (HW - 0.47), IN - 0.03)], L * 2 - 0.1, "enamel", "YZ", (0, 0, 0), 0.004)
        for i in range(7):
            x = -5.7 + i * 1.9
            box((x, s * 0.52, IN - 0.045), (1.5, 0.13, 0.03), "enamel", 0.004)
            box((x, s * 0.52, IN - 0.063), (1.42, 0.09, 0.012), "light", 0.002)
        y0, y1 = s * (HW - 0.085), s * HW
        spans = []
        edge = -L
        for d in doors:
            spans.append((edge, d - half))
            edge = d + half
        spans.append((edge, L))
        for a, b in spans:
            span((a, y0, F), (b, y1, F + 0.86), "blue_paint", 0.004)
            span((a, y1, F - 0.02), (b, y1 + s * 0.018, F + 0.2), "zinc", 0.004)
            span((a, y1, F + 0.5), (b, y1 + s * 0.012, F + 0.62), "seat_red", 0.003)
            span((a, y0 - s * 0.012, F), (b, y0, F + 0.86), "laminate", 0.003)
            width = b - a
            count = 2 if width > 2 else 1
            pane = (width - 0.12 * (count + 1)) / count
            for k in range(count + 1):
                x0 = a + k * (pane + 0.12)
                span((x0, y0, F + 0.86), (x0 + 0.12, y1, F + 1.66), "blue_paint", 0.004)
                span((x0, y0 - s * 0.008, F + 0.86), (x0 + 0.12, y0, F + 1.66), "enamel", 0.003)
            for k in range(count):
                x0 = a + 0.12 + k * (pane + 0.12)
                m = (y0 + y1) / 2
                span((x0, m - 0.004, F + 0.86), (x0 + pane, m + 0.004, F + 1.66), "glass", 0)
                for p, q in (((x0, F + 0.86), (x0 + pane, F + 0.89)), ((x0, F + 1.63), (x0 + pane, F + 1.66)), ((x0, F + 0.86), (x0 + 0.03, F + 1.66)), ((x0 + pane - 0.03, F + 0.86), (x0 + pane, F + 1.66)), ((x0, F + 1.38), (x0 + pane, F + 1.405))):
                    span((p[0], m - 0.02, p[1]), (q[0], m + 0.02, q[1]), "dark_metal", 0.004)
        span((-L, y0, F + 1.66), (L, y1, IN + 0.02), "blue_paint", 0.004)
        for d in doors:
            for e in (-half, half):
                span((d + e - 0.02, y0 - s * 0.02, F), (d + e + 0.02, y1 + s * 0.004, F + 1.98), "steel", 0.004)
            span((d - half, y0 - s * 0.012, F + 1.95), (d + half, y1, F + 2.0), "steel", 0.004)
            label((d, y0 - s * 0.003, F + 1.78 + 0.02), (0.001, 0.001), "metro_hat", (0, -s, 0))
            box((d, y0 - s * 0.03, F + 2.02 - 0.02 + 0.06), (1.7, 0.05, 0.1), "steel", 0.006)
            label((d, y0 - s * 0.0565, F + 2.06), (0.76, 0.092), "metro_hat", (0, -s, 0))
            for e in (-0.8, 0.8):
                cyl((d + e, s * 0.86, F), (d + e, s * 0.86, IN - 0.03), 0.017, "chrome", 14)
        for x, name in ((-2.3, "reklam1"), (2.3, "reklam2")):
            label((x, s * (HW - 0.2), IN - 0.17), (0.5, 0.25), name, (0, -s, -0.35), (0, 0, 1))
        for a, b in ((-3.7, -0.9), (0.9, 3.7)):
            tube([(a, s * 0.86, 2.95), (b, s * 0.86, 2.95)], 0.015, "chrome")
            for k in range(5):
                x = a + 0.35 + k * 0.52
                tube([(x, s * 0.86, 2.95), (x, s * 0.86, 2.78)], 0.007, "leather")
                torus((x, s * 0.86, 2.72), 0.055, 0.009, "plastic_white", "Y", 20, 8)
    for e in (-1, 1):
        x0, x1 = e * (L - 0.07), e * L
        for a, b, c, d in ((-HW, -0.42, F, IN), (0.42, HW, F, IN), (-0.42, 0.42, F + 1.95, IN)):
            low = F + 0.95
            if d - c > 1.5:
                span((x0, a, c), (x1, b, low), "blue_paint", 0.004)
                span((x0, a, low + 0.72), (x1, b, d), "blue_paint", 0.004)
                outer = a if abs(a) > abs(b) else b
                inner = b if outer == a else a
                span((x0, outer, low), (x1, outer - math.copysign(0.16, outer), low + 0.72), "blue_paint", 0.004)
                span((x0, inner, low), (x1, inner + math.copysign(0.1, outer), low + 0.72), "blue_paint", 0.004)
                m = (x0 + x1) / 2
                span((m - 0.004, inner + math.copysign(0.1, outer), low), (m + 0.004, outer - math.copysign(0.16, outer), low + 0.72), "glass", 0)
            else:
                span((x0, a, c), (x1, b, d), "blue_paint", 0.004)
        span((x0 - e * 0.004, -0.42, F), (x0 + e * 0.03, 0.42, F + 1.95), "gray_paint", 0.004)
        span((x0 - e * 0.012, -0.26, F + 1.0), (x0 + e * 0.038, 0.26, F + 1.7), "glass_dark", 0.004)
        box((x0 - e * 0.03, 0.34, F + 0.98), (0.03, 0.03, 0.16), "steel", 0.006)
        for y in (-0.95, 0.95):
            lathe([(0, 0), (0.1, 0), (0.105, 0.02), (0.085, 0.035), (0.08, 0.02), (0, 0.02)], "dark_metal", (x1, y, F + 0.3), 24, "X").scale = (e, 1, 1)
            cyl((x1 + e * 0.012, y, F + 0.3), (x1 + e * 0.026, y, F + 0.3), 0.076, "light" if e > 0 else "light_red", 24, 0)
        cyl((x1, 0, F - 0.25), (x1 + e * 0.22, 0, F - 0.25), 0.07, "cast_iron", 18)
        box((x1 + e * 0.27, 0, F - 0.25), (0.12, 0.26, 0.2), "cast_iron", 0.012)
        for wx in (-0.95, 0.95):
            x = e * 4.9 + wx
            cyl((x, -0.86, 0.43), (x, 0.86, 0.43), 0.06, "cast_iron", 16)
            for y in (-0.74, 0.74):
                cyl((x, y - 0.06, 0.43), (x, y + 0.06, 0.43), 0.43, "cast_iron", 32, 0.01)
                cyl((x, y - math.copysign(0.09, y) - 0.012, 0.43), (x, y - math.copysign(0.09, y) + 0.012, 0.43), 0.46, "cast_iron", 32, 0.004)
        for y in (-0.95, 0.95):
            prism([(e * 4.9 - 1.35, 0.4), (e * 4.9 - 0.5, 0.42), (e * 4.9 + 0.5, 0.42), (e * 4.9 + 1.35, 0.4), (e * 4.9 + 1.25, 0.66), (e * 4.9 - 1.25, 0.66)], 0.1, "cast_iron", "XZ", (0, y, 0), 0.01)
    for x, w in ((-1.7, 1.5), (0.3, 1.3), (2.0, 1.2)):
        box((x, 0.55, 0.52), (w, 0.9, 0.42), "dark_metal", 0.02)
        box((x, -0.55, 0.52), (w * 0.9, 0.8, 0.38), "dark_metal", 0.02)


def vagon_koltuk():
    count = 5
    width = 0.56
    for i in range(count):
        x = (i - (count - 1) / 2) * width
        outline = [(-0.02, 0.86), (0.03, 0.88), (0.0, 0.5), (-0.03, 0.43), (-0.42, 0.45), (-0.47, 0.43), (-0.45, 0.4), (-0.04, 0.385), (0.05, 0.45)]
        prism(outline, width - 0.035, "seat_red", "YZ", (x, 0.18, 0), 0.012, 3)
    span((-width * count / 2, 0.05, 0.02), (width * count / 2, 0.2, 0.38), "gray_paint", 0.006)
    span((-width * count / 2, -0.24, 0.35), (width * count / 2, 0.2, 0.385), "steel", 0.004)
    for s in (-1, 1):
        x = s * (width * count / 2 + 0.03)
        tube([(x, 0.24, 0.35), (x, -0.32, 0.35), (x, -0.32, 0.98), (x, 0.24, 0.98)], 0.017, "chrome", 0.08)
        box((x, -0.03, 0.66), (0.014, 0.5, 0.46), "laminate", 0.004)
        cyl((x, -0.24, 0), (x, -0.24, 0.35), 0.017, "steel", 12)


def vagon_kapi():
    for a, b in (((-0.325, 0), (0.325, 0.95)), ((-0.325, 1.72), (0.325, 1.96)), ((-0.325, 0.95), (-0.235, 1.72)), ((0.235, 0.95), (0.325, 1.72))):
        span((a[0], -0.02, a[1]), (b[0], 0.02, b[1]), "zinc", 0.004)
    span((-0.235, -0.004, 0.95), (0.235, 0.004, 1.72), "glass", 0)
    for a, b in (((-0.245, 0.94), (0.245, 0.965)), ((-0.245, 1.705), (0.245, 1.73)), ((-0.245, 0.94), (-0.22, 1.73)), ((0.22, 0.94), (0.245, 1.73))):
        span((a[0], -0.025, a[1]), (b[0], 0.025, b[1]), "rubber", 0.004)
    span((0.32, -0.016, 0.0), (0.342, 0.016, 1.96), "rubber", 0.004)
    label((0, -0.0212, 0.72), (0.12, 0.12), "elektrik")


def ray():
    for i in range(6):
        x = -2.0 + 0.333 + i * 0.6667
        box((x, 0, 0.05), (0.24, 2.5, 0.16), "concrete" if i % 1 == 0 else "wood_board", 0.012)
        for y in (-0.7535, 0.7535):
            box((x, y, 0.138), (0.2, 0.3, 0.018), "rust", 0.003)
            for s in (-1, 1):
                bolts([(x, y + s * 0.105, 0.145)], (0, 0, 1), "rust", 0.016, 0.02)
    profile = [(-0.07, 0.147), (0.07, 0.147), (0.07, 0.157), (0.012, 0.172), (0.01, 0.262), (0.036, 0.274), (0.036, 0.3), (0.028, 0.308), (-0.028, 0.308), (-0.036, 0.3), (-0.036, 0.274), (-0.01, 0.262), (-0.012, 0.172), (-0.07, 0.157)]
    for y in (-0.7535, 0.7535):
        prism(profile, 4.0, "rust", "YZ", (0, y, 0), 0.0)
        span((-2.0, y - 0.027, 0.3055), (2.0, y + 0.027, 0.3095), "steel", 0)


def ray_akim():
    for x in (-1.3, 0.0, 1.3):
        lathe([(0.08, 0), (0.08, 0.05), (0.05, 0.07), (0.065, 0.1), (0.045, 0.13), (0.06, 0.16), (0.04, 0.19), (0, 0.19)], "ceramic", (x, 0, 0), 20)
        tube([(x, 0.14, 0.02), (x, 0.14, 0.46), (x, -0.02, 0.46)], 0.018, "dark_metal", 0.05)
    prism([(-0.05, 0.19), (0.05, 0.19), (0.05, 0.21), (0.015, 0.23), (0.015, 0.28), (0.045, 0.3), (0.045, 0.33), (-0.045, 0.33), (-0.045, 0.3), (-0.015, 0.28), (-0.015, 0.23), (-0.05, 0.21)], 4.0, "rust", "YZ", (0, 0, 0), 0)
    span((-2.0, -0.12, 0.44), (2.0, 0.14, 0.47), "yellow_paint", 0.004)
    span((-2.0, 0.12, 0.3), (2.0, 0.145, 0.47), "yellow_paint", 0.004)


def makas_kolu():
    box((0, 0, 0.05), (0.5, 0.36, 0.1), "cast_iron", 0.012)
    prism([(-0.16, 0.1), (0.16, 0.1), (0.1, 0.42), (-0.1, 0.42)], 0.12, "green_paint", "XZ", (0, 0, 0), 0.01)
    cyl((0, -0.1, 0.36), (0, 0.1, 0.36), 0.045, "cast_iron", 20)
    tube([(0, -0.08, 0.36), (0.1, -0.09, 0.8), (0.16, -0.09, 1.12)], 0.016, "red_paint", 0.1)
    cyl((0.15, -0.09, 1.08), (0.185, -0.09, 1.25), 0.024, "rubber", 16, 0.004)
    lathe([(0, 0), (0.12, 0), (0.12, 0.01), (0, 0.01)], "yellow_paint", (-0.02, 0.06, 0.62), 24, "Y")
    cyl((-0.02, 0.055, 0.42), (-0.02, 0.055, 0.62), 0.012, "dark_metal", 12)


def jeton():
    lathe([(0, 0), (0.014, 0), (0.0155, 0.001), (0.0155, 0.0022), (0.0135, 0.0026), (0.0128, 0.0019), (0, 0.0019)], "brass", sides=32)
    torus((0, 0, 0.0019), 0.007, 0.0008, "brass", "Z", 24, 6)


# ------------------------------------------------------------------ market

def can(c, r, h, image, turn=0.0):
    cx, cy, cz = c
    item = lathe([(r, 0.006), (r, h - 0.006)], label_mat(image, 0.35, 0.08), (0, 0, 0), 26, uv=True)
    item.matrix_world = Matrix.Translation((cx, cy, cz)) @ Matrix.Rotation(turn, 4, "Z")
    lathe([(0, 0.002), (r - 0.003, 0.002), (r + 0.001, 0.0), (r + 0.0015, 0.004), (r, 0.0065)], "chrome", c, 26)
    lathe([(r, h - 0.0065), (r + 0.0015, h - 0.004), (r + 0.001, h), (r - 0.002, h), (r - 0.003, h - 0.003), (0, h - 0.003)], "chrome", c, 26)


def carton(c, s, image, turn=0.0, side="carton"):
    base = Matrix.Translation(Vector(c)) @ Matrix.Rotation(turn, 4, "Z")
    body = box((0, 0, 0), s, side, 0.0012, 1)
    body.matrix_world = base @ Matrix.Translation((0, 0, s[2] / 2))
    for sy in (-1, 1):
        item = label((0, sy * (s[1] / 2 + 0.0006), s[2] / 2), (s[0] - 0.002, s[2] - 0.002), image, (0, sy, 0), dirt=0.05)
        item.matrix_world = base


def bottle(c, r, h, image, cap="plastic_white", body="glass_blue"):
    lathe([(0, 0), (r * 0.9, 0), (r, h * 0.03), (r, h * 0.62), (r * 0.82, h * 0.74), (r * 0.36, h * 0.86), (r * 0.34, h * 0.92), (0, h * 0.92)], body, c, 22)
    lathe([(0, h * 0.9), (r * 0.42, h * 0.9), (r * 0.42, h * 0.99), (0, h)], cap, c, 18)
    lathe([(r * 1.012, h * 0.16), (r * 1.012, h * 0.54)], label_mat(image, 0.4, 0.05), c, 22, uv=True)


def mal_corba():
    can((0, 0, 0), 0.037, 0.11, "corba")


def mal_seftali():
    can((0, 0, 0), 0.05, 0.12, "seftali")


def mal_misir():
    can((0, 0, 0), 0.043, 0.08, "misir")


def mal_gevrek():
    carton((0, 0, 0), (0.19, 0.06, 0.28), "gevrek")


def mal_sut():
    carton((0, 0, 0), (0.09, 0.09, 0.2), "sut", 0, "plastic_white")
    prism([(-0.045, 0.2), (0.045, 0.2), (0.004, 0.245), (0.004, 0.27), (-0.004, 0.27), (-0.004, 0.245)], 0.09, "plastic_white", "YZ", (0, 0, 0), 0.001)


def mal_deterjan():
    carton((0, 0, 0), (0.17, 0.07, 0.22), "deterjan", 0, "blue_paint")


def mal_su():
    make("glass_blue", color=(0.2, 0.36, 0.44), rough=0.12, dirt=0.05)
    bottle((0, 0, 0), 0.034, 0.23, "su")


def mal_cips():
    rows = 9
    bm = bmesh.new()
    layer = bm.loops.layers.uv.new("uv")
    w, h = 0.19, 0.27
    grids = []
    for s in (-1, 1):
        grid = []
        for j in range(rows + 1):
            line = []
            for i in range(rows + 1):
                u, v = i / rows, j / rows
                bulge = (math.sin(u * math.pi) ** 0.6) * (math.sin(v * math.pi) ** 0.55) * 0.036
                crease = math.sin(u * 31 + v * 17) * 0.0012 * (1 - math.sin(u * math.pi) * 0.6)
                line.append(bm.verts.new(((u - 0.5) * w, s * (bulge + crease), v * h)))
            grid.append(line)
        grids.append(grid)
        for j in range(rows):
            for i in range(rows):
                face = bm.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
                for loop, (a, b) in zip(face.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))):
                    loop[layer].uv = (a / rows if s < 0 else 1 - a / rows, b / rows)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0025)
    finish("bag", bm, label_mat("cips", 0.28, 0.05))


def sira(kind, seed):
    local = random.Random(seed)
    make("glass_blue", color=(0.2, 0.36, 0.44), rough=0.12, dirt=0.05)
    x = -0.45
    while x < 0.42:
        if kind == "konserve":
            image = local.choice(["corba", "seftali", "misir"])
            r = {"corba": 0.037, "seftali": 0.05, "misir": 0.043}[image]
            h = {"corba": 0.11, "seftali": 0.12, "misir": 0.08}[image]
            if x + r * 2 > 0.46:
                break
            for row in range(local.choice([1, 2, 2, 3])):
                stack = local.choice([1, 1, 2])
                for k in range(stack):
                    can((x + r + local.uniform(-0.003, 0.003), -0.12 + row * (r * 2 + 0.006) + local.uniform(-0.004, 0.004), k * h), r, h, image, local.uniform(-0.9, 0.9) - 1.57)
            x += r * 2 + local.choice([0.006, 0.006, 0.02, 0.1])
        elif kind == "kutu":
            image, s = local.choice([("gevrek", (0.19, 0.06, 0.28)), ("deterjan", (0.17, 0.07, 0.22)), ("sut", (0.09, 0.09, 0.2))])
            if x + s[0] > 0.47:
                break
            for row in range(local.choice([1, 2, 3])):
                carton((x + s[0] / 2, -0.13 + row * (s[1] + 0.008), 0), s, image, local.uniform(-0.07, 0.07), "plastic_white" if image == "sut" else "carton")
            x += s[0] + local.choice([0.008, 0.012, 0.14])
        else:
            if x + 0.07 > 0.47:
                break
            for row in range(local.choice([1, 2, 3])):
                bottle((x + 0.036, -0.13 + row * 0.075, 0), 0.034, 0.23, "su")
            x += 0.072 + local.choice([0.004, 0.004, 0.09])


def sira_konserve():
    sira("konserve", 3)


def sira_kutu():
    sira("kutu", 5)


def sira_sise():
    sira("sise", 8)


def sogutucu():
    w, d, h = 2.0, 0.86, 2.0
    outline = [(-0.43, 0.0), (0.43, 0.0), (0.43, 2.0), (-0.2, 2.0), (-0.26, 1.92), (-0.26, 1.78), (0.34, 1.78), (0.34, 0.42), (-0.36, 0.42), (-0.36, 0.5), (-0.43, 0.5)]
    prism(outline, w - 0.08, "enamel", "YZ", (0, 0, 0), 0.006)
    side = [(-0.45, 0.0), (0.44, 0.0), (0.44, 2.01), (-0.24, 2.01), (-0.3, 1.9), (-0.22, 1.1), (-0.45, 0.62)]
    for s in (-1, 1):
        prism(side, 0.05, "plastic_gray", "YZ", (s * (w / 2 - 0.025), 0, 0), 0.008)
    for z, y in ((0.82, -0.16), (1.15, -0.1), (1.47, -0.06)):
        box((0, (y + 0.34) / 2, z), (w - 0.1, 0.34 - y, 0.018), "enamel", 0.004)
        box((0, y - 0.01, z), (w - 0.1, 0.012, 0.045), "plastic_white", 0.003)
        for i in range(5):
            box((-0.76 + i * 0.38, y - 0.0175, z), (0.09, 0.003, 0.032), "paper", 0)
    for i in range(24):
        box((-0.92 + i * 0.08, 0.334, 1.1), (0.05, 0.01, 1.2), "plastic_gray", 0.002)
    cyl((-0.9, -0.18, 1.77), (0.9, -0.18, 1.77), 0.014, "light", 12, 0)
    for i in range(14):
        box((0, -0.4315, 0.09 + i * 0.022), (1.7, 0.006, 0.011), "plastic_black", 0)
    span((-0.98, -0.32, 1.9), (0.98, -0.255, 1.97), "seat_red", 0.004)


def dondurucu():
    w, d, h = 1.8, 0.82, 0.88
    for a, b in (((-w / 2, -d / 2, 0.06), (w / 2, -d / 2 + 0.07, h)), ((-w / 2, d / 2 - 0.07, 0.06), (w / 2, d / 2, h)), ((-w / 2, -d / 2, 0.06), (-w / 2 + 0.07, d / 2, h)), ((w / 2 - 0.07, -d / 2, 0.06), (w / 2, d / 2, h)), ((-w / 2, -d / 2, 0.06), (w / 2, d / 2, 0.34))):
        span(a, b, "enamel", 0.012, 3)
    span((-w / 2 - 0.012, -d / 2 - 0.012, h - 0.05), (w / 2 + 0.012, -d / 2 + 0.05, h), "plastic_gray", 0.01, 3)
    span((-w / 2 - 0.012, d / 2 - 0.05, h - 0.05), (w / 2 + 0.012, d / 2 + 0.012, h), "plastic_gray", 0.01, 3)
    for s, z in ((-1, 0.0), (1, 0.012)):
        x0, x1 = (-w / 2 + 0.05, 0.05) if s < 0 else (-0.05, w / 2 - 0.05)
        span((x0, -d / 2 + 0.05, h - 0.008 + z), (x1, d / 2 - 0.05, h - 0.002 + z), "glass", 0)
        for a, b in (((x0, -d / 2 + 0.04), (x1, -d / 2 + 0.075)), ((x0, d / 2 - 0.075), (x1, d / 2 - 0.04)), ((x0, -d / 2 + 0.04), (x0 + 0.03, d / 2 - 0.04)), ((x1 - 0.03, -d / 2 + 0.04), (x1, d / 2 - 0.04))):
            span((a[0], a[1], h - 0.012 + z), (b[0], b[1], h + 0.004 + z), "steel", 0.003)
    for i in range(10):
        box((0.5, -d / 2 - 0.004, 0.12 + i * 0.018), (0.5, 0.006, 0.009), "plastic_black", 0)
    label((-0.3, -d / 2 - 0.0015, 0.52), (0.7, 0.35), "reklam1")
    local = random.Random(4)
    for i in range(10):
        carton((-0.7 + i * 0.155, local.uniform(-0.2, 0.15), 0.34), (0.13, 0.06, 0.2), local.choice(["deterjan", "gevrek", "sut"]), local.uniform(0, 3))


def mikrofon():
    box((0, 0, 0.022), (0.22, 0.16, 0.044), "dark_metal", 0.008, 3)
    tube([(0.07, 0.04, 0.04), (0.07, 0.05, 0.18), (0.02, -0.04, 0.34)], 0.0055, "chrome", 0.08)
    cyl((0.024, -0.033, 0.33), (0.006, -0.068, 0.365), 0.016, "plastic_black", 18, 0.004)
    for i, m in enumerate(("light_green", "light_amber", "light_red")):
        cyl((-0.075 + i * 0.04, -0.035, 0.044), (-0.075 + i * 0.04, -0.035, 0.054), 0.013, m, 18, 0.002)
    box((-0.03, 0.03, 0.046), (0.1, 0.05, 0.006), "steel", 0.002)


# ------------------------------------------------------------------ misc

def merdiven_celik():
    for s in (-1, 1):
        x = s * 0.26
        tube([(x, 0.42, 2.2), (x, 0.42, 2.95), (x, 0.05, 3.05), (x, -0.06, 2.6), (x, -0.06, 0.0)], 0.021, "chrome", 0.28, 4, 8)
        cyl((x, 0.42, 2.19), (x, 0.42, 2.215), 0.05, "chrome", 24, 0.004)
    for i in range(7):
        z = 0.25 + i * 0.29
        box((0, -0.06, z), (0.5, 0.085, 0.022), "chrome", 0.006, 3)
        for k in range(3):
            box((0, -0.085 + k * 0.025, z + 0.0115), (0.42, 0.006, 0.003), "rubber", 0)


def menfez():
    for a, b in (((-0.36, 0), (0.36, 0.05)), ((-0.36, 0.67), (0.36, 0.72)), ((-0.36, 0), (-0.31, 0.72)), ((0.31, 0), (0.36, 0.72))):
        span((a[0], -0.012, a[1]), (b[0], 0.012, b[1]), "zinc", 0.003)
    for i in range(12):
        box((0, 0.004, 0.08 + i * 0.05), (0.63, 0.003, 0.052), "zinc", 0.001, 1, (38, 0, 0))
    bolts([(x, -0.012, z) for x in (-0.335, 0.335) for z in (0.025, 0.36, 0.695)], (0, -1, 0), "cast_iron", 0.008, 0.004)


def barikat():
    local = random.Random(6)
    for z, a, l in ((0.32, 4, 1.34), (0.72, -7, 1.3), (1.12, 3, 1.38), (1.5, -4, 1.28), (1.86, 9, 1.3)):
        box((local.uniform(-0.03, 0.03), -0.02 - local.uniform(0, 0.02), z), (l, 0.024, 0.17), "wood_board", 0.003, 2, (0, a, 0))
        for s in (-1, 1):
            bolts([(s * 0.57, -0.05, z + s * math.sin(math.radians(-a)) * 0.57 + k) for k in (-0.03, 0.035)], (0, -1, 0), "rust", 0.006, 0.004)
    box((0.1, -0.055, 1.1), (0.15, 0.022, 1.75), "wood_board", 0.003, 2, (0, 28, 0))


def kagit():
    label((0, 0, 0.0008), (0.21, 0.297), "kagit1", (0, 0, 1), (0, 1, 0), rough=0.9)
    item = label((0, 0, 0), (0.21, 0.297), "kagit2", (0, 0, 1), (0, 1, 0), rough=0.9)
    item.matrix_world = Matrix.Translation((0.02, 0.012, 0.0004)) @ Matrix.Rotation(0.16, 4, "Z")
    item = label((0, 0, 0), (0.21, 0.297), "kagit3", (0, 0, 1), (0, 1, 0), rough=0.9)
    item.matrix_world = Matrix.Translation((-0.015, -0.01, 0.0)) @ Matrix.Rotation(-0.22, 4, "Z")


def defter():
    box((0, 0, 0.008), (0.52, 0.37, 0.012), "leather", 0.004)
    for s in (-1, 1):
        prism([(0, 0.012), (s * 0.02, 0.034), (s * 0.12, 0.036), (s * 0.245, 0.026), (s * 0.245, 0.012)], 0.345, "paper", "XZ", (0, 0, 0), 0.001)
    label((0, 0, 0.0375), (0.48, 0.34), "defter", (0, 0, 1), (0, 1, 0), rough=0.85)
    tube([(0.0, 0.17, 0.038), (0.012, -0.1, 0.04), (0.02, -0.22, 0.02)], 0.002, "red_paint")


def anahtarlik():
    span((-0.6, -0.012, 0), (0.6, 0.012, 0.8), "wood_dark", 0.004)
    for a, b in (((-0.63, -0.03), (-0.57, 0.83)), ((0.57, -0.03), (0.63, 0.83)), ((-0.63, -0.03), (0.63, 0.03)), ((-0.63, 0.77), (0.63, 0.83))):
        span((a[0], -0.025, a[1]), (b[0], 0.02, b[1]), "wood_dark", 0.006, 3)
    local = random.Random(12)
    for row in range(4):
        for col in range(8):
            x = -0.49 + col * 0.14
            z = 0.7 - row * 0.18
            tube([(x, -0.012, z), (x, -0.034, z), (x, -0.04, z + 0.012)], 0.0025, "brass", 0.008, 2)
            box((x, -0.014, z + 0.036), (0.05, 0.004, 0.022), "brass", 0.0015)
            if local.random() < 0.55:
                torus((x, -0.034, z - 0.012), 0.011, 0.0014, "steel", "Y", 14, 5)
                cyl((x, -0.03, z - 0.022), (x, -0.03, z - 0.07), 0.003, "brass", 8)
                box((x + 0.006, -0.03, z - 0.064), (0.012, 0.002, 0.012), "brass", 0)
                box((x, -0.036, z - 0.05), (0.024, 0.005, 0.045), "seat_red", 0.002)


def saat_govde():
    lathe([(0, 0.0), (0.165, 0.0), (0.175, 0.012), (0.175, 0.045), (0.166, 0.05), (0.158, 0.044), (0.156, 0.03), (0, 0.03)], "dark_metal", (0, 0.025, 0.175), 44, "Y")
    disk_label((0, -0.0062, 0.175), 0.157, "saat", 0.31)


def cekirdek():
    span((-2.0, -0.7, 0), (2.0, 0.7, 0.18), "gray_paint", 0.02, 3)
    label((0, -0.703, 0.09), (3.6, 0.13), "serit")
    torus((0, 0, 1.78), 1.45, 0.13, "dark_metal", "Y", 64, 16)
    torus((0, -0.05, 1.78), 1.28, 0.03, "light_cyan", "Y", 64, 8)
    torus((0, 0.05, 1.78), 1.28, 0.03, "light_cyan", "Y", 64, 8)
    for i in range(16):
        a = math.radians(i * 22.5 + 11)
        d = Vector((math.cos(a), 0, math.sin(a)))
        item = box((0, 0, 0), (0.34, 0.42, 0.2), "yellow_paint" if i % 4 == 0 else "zinc", 0.012, 3)
        item.matrix_world = Matrix.Translation(Vector((0, 0, 1.78)) + d * 1.5) @ Matrix.Rotation(-a, 4, "Y")
        for k in range(4):
            coil = torus((0, 0, 0), 0.165, 0.014, "copper", "Z", 20, 6)
            t = a + math.radians(-7.5 + k * 5 + 11)
            e = Vector((math.cos(t), 0, math.sin(t)))
            coil.matrix_world = Matrix.Translation(Vector((0, 0, 1.78)) + e * 1.45) @ Matrix.Rotation(-t, 4, "Y") @ Matrix.Rotation(math.radians(0), 4, "X")
    for s in (-1, 1):
        prism([(s * 0.7, 0.18), (s * 1.95, 0.18), (s * 1.95, 0.5), (s * 1.62, 1.3), (s * 1.42, 1.3), (s * 1.0, 0.62)], 0.5, "gray_paint", "XZ", (0, 0, 0), 0.015, 3)
        box((s * 1.72, -0.42, 0.62), (0.44, 0.3, 0.9), "dark_metal", 0.012, 3)
        label((s * 1.72, -0.573, 0.8), (0.4, 0.2), "capa_panel")
        tube([(s * 1.8, 0.3, 0.3), (s * 2.0, 0.5, 0.9), (s * 1.7, 0.42, 1.9), (s * 1.2, 0.2, 2.8)], 0.045, "rubber", 0.3)
        tube([(s * 1.6, 0.3, 0.3), (s * 1.85, 0.55, 0.8), (s * 1.6, 0.5, 1.7), (s * 1.3, 0.2, 2.5)], 0.03, "red_paint", 0.3)


def bant_yuvasi():
    outline = [(-0.3, 0.0), (0.3, 0.0), (0.3, 1.15), (0.1, 1.15), (-0.3, 0.95)]
    prism(outline, 1.9, "gray_paint", "YZ", (0, 0, 0), 0.01, 3)
    slope = Vector((0, 0.4, 0.2)).normalized()
    normal = Vector((0, -slope.z, slope.y))
    middle = Vector((0, -0.1, 1.05))
    for i in range(8):
        p = middle + Vector((-0.7 + (i % 4) * 0.467, 0, 0)) + slope * (0.1 if i < 4 else -0.1)
        matrix = Matrix.Translation(p) @ normal.to_track_quat("Z", "Y").to_matrix().to_4x4()
        item = box((0, 0, 0), (0.2, 0.14, 0.03), "dark_metal", 0.006, 3)
        item.matrix_world = matrix
        item = box((0, 0, 0), (0.13, 0.085, 0.034), "plastic_black", 0.003)
        item.matrix_world = matrix
        item = lathe([(0, 0.014), (0.007, 0.014), (0.007, 0.02), (0, 0.021)], "light_amber", sides=12)
        item.matrix_world = matrix @ Matrix.Translation((0.085, -0.05, 0))
    for x in (-0.48, 0.48):
        box((x, -0.304, 0.48), (0.86, 0.012, 0.72), "gray_paint", 0.004)
    label((0, -0.312, 0.72), (0.9, 0.2), "capa_panel")


# ------------------------------------------------------------------ later levels

def chain_run(points, material="zinc", pitch=0.052, wire=0.0062, size=(0.038, 0.021)):
    """Links along a polyline, every second one turned by a right angle."""
    points = [Vector(p) for p in points]
    lengths = [(points[i + 1] - points[i]).length for i in range(len(points) - 1)]
    total = sum(lengths)
    count = int(total / pitch)
    for i in range(count + 1):
        s = total * i / count
        k = 0
        while k < len(lengths) - 1 and s > lengths[k]:
            s -= lengths[k]
            k += 1
        a, b = points[k], points[k + 1]
        d = (b - a).normalized()
        p = a + d * s
        bm = bmesh.new()
        rings = []
        for step in range(12):
            t = math.tau * step / 12
            out = Vector((math.cos(t), math.sin(t), 0))
            center = Vector((math.cos(t) * size[0], math.sin(t) * size[1], 0))
            rings.append([bm.verts.new(center + out * math.cos(m * math.tau / 6) * wire + Vector((0, 0, math.sin(m * math.tau / 6) * wire))) for m in range(6)])
        for step in range(12):
            r0, r1 = rings[step], rings[(step + 1) % 12]
            for m in range(6):
                bm.faces.new((r0[m], r1[m], r1[(m + 1) % 6], r0[(m + 1) % 6]))
        turn = d.to_track_quat("X", "Z").to_matrix().to_4x4() @ Matrix.Rotation(math.radians(90 if i % 2 else 12), 4, "X")
        finish("link", bm, material, 0, 2, Matrix.Translation(p) @ turn)


def zincir():
    def strand(z0, z1, y):
        return [(-0.57 + 1.14 * t, y - 0.012 * math.sin(math.pi * t), z0 + (z1 - z0) * t - 0.055 * math.sin(math.pi * t)) for t in [i / 14 for i in range(15)]]
    chain_run(strand(0.40, 0.17, -0.018), "zinc")
    chain_run(strand(0.17, 0.40, -0.052), "zinc")
    # padlock where the chains cross
    box((0.02, -0.075, 0.13), (0.085, 0.034, 0.075), "brass", 0.007, 3)
    box((0.02, -0.0935, 0.125), (0.06, 0.004, 0.05), "steel", 0.002)
    cyl((0.02, -0.0955, 0.118), (0.02, -0.098, 0.118), 0.009, "dark_metal", 16)
    tube([(-0.005, -0.075, 0.165), (-0.005, -0.075, 0.215), (0.045, -0.075, 0.215), (0.045, -0.075, 0.165)], 0.0065, "chrome", 0.024)
    for x in (-0.575, 0.575):
        torus((x, -0.03, 0.29), 0.035, 0.008, "zinc", "X", 24, 8)
        box((x, -0.004, 0.29), (0.05, 0.008, 0.1), "cast_iron", 0.002)


def kapak_su():
    """Watertight round hatch in a steel plate."""
    box((0, 0.05, 1.05), (1.9, 0.05, 2.1), "gray_paint", 0.006, 2)
    for x in (-0.89, 0.89):
        for i in range(8):
            z = 0.09 + i * 0.274
            item = lathe([(0.02, 0), (0.017, 0.01), (0.008, 0.015), (0, 0.016)], "zinc", sides=12)
            item.matrix_world = Matrix.Translation((x, 0.025, z)) @ Matrix.Rotation(math.radians(90), 4, "X")
    for i in range(6):
        x = -0.63 + i * 0.252
        for z in (0.05, 2.05):
            item = lathe([(0.02, 0), (0.017, 0.01), (0.008, 0.015), (0, 0.016)], "zinc", sides=12)
            item.matrix_world = Matrix.Translation((x, 0.025, z)) @ Matrix.Rotation(math.radians(90), 4, "X")
    centre = (0, 0.02, 1.08)
    lathe([(0.70, -0.02), (0.80, -0.02), (0.83, 0.015), (0.83, 0.05), (0.79, 0.085), (0.72, 0.085), (0.70, 0.05)], "cast_iron", centre, 64, "Y")
    torus((0, -0.066, 1.08), 0.695, 0.018, "rubber", "Y", 64, 8)
    lathe([(0, 0.17), (0.22, 0.165), (0.45, 0.14), (0.62, 0.105), (0.67, 0.095), (0.69, 0.075), (0.69, 0.03)], "gray_paint", centre, 64, "Y")
    for i in range(8):
        a = math.radians(22.5 + i * 45)
        x, z = math.cos(a) * 0.72, 1.08 + math.sin(a) * 0.72
        d = Vector((math.cos(a), 0, math.sin(a)))
        item = box((0, 0, 0), (0.2, 0.05, 0.055), "yellow_paint", 0.008, 3)
        item.matrix_world = Matrix.Translation((x, -0.085, z)) @ Matrix.Rotation(-a, 4, "Y")
        cyl((x + d.x * 0.05, -0.06, z + d.z * 0.05), (x + d.x * 0.05, -0.13, z + d.z * 0.05), 0.016, "zinc", 12)
    cyl((0, -0.13, 1.08), (0, -0.26, 1.08), 0.035, "cast_iron", 20)
    torus((0, -0.25, 1.08), 0.24, 0.016, "red_paint", "Y", 48, 10)
    for a in range(5):
        r = math.radians(a * 72 + 18)
        cyl((0, -0.25, 1.08), (math.cos(r) * 0.24, -0.25, 1.08 + math.sin(r) * 0.24), 0.011, "red_paint", 10)
    for z in (0.86, 1.3):
        box((-0.84, -0.03, z), (0.2, 0.1, 0.09), "cast_iron", 0.01, 3)
        cyl((-0.9, -0.07, z - 0.08), (-0.9, -0.07, z + 0.08), 0.022, "zinc", 14)
    label((0, 0.0238, 2.0), (1.2, 0.1), "serit")
    label((0, 0.0238, 0.1), (1.2, 0.1), "serit")


def gable(y0, y1, z0, ridge, x, thickness, material):
    prism([(y0, z0), (y1, z0), (0, ridge)], thickness, material, "YZ", (x, 0, 0), 0.0)


def cati_ev():
    """Roof of the one house plan of the street, with gutters, corner boards and chimney. The walls below are part of the level."""
    eave, rise, half, deep, over = 2.95, 2.45, 6.0, 4.0, 0.55
    slope = Vector((0, deep + over, 0)).length
    angle = math.atan2(rise, deep + over)
    length = 2 * (half + 0.5)
    run = (deep + over) / math.cos(angle)
    for s in (-1, 1):
        middle = Vector((0, s * (deep + over) / 2, eave + rise / 2))
        item = box((0, 0, 0), (length, run + 0.04, 0.09), "shingle", 0.004)
        item.matrix_world = Matrix.Translation(middle + Vector((0, 0, 0.05))) @ Matrix.Rotation(-s * angle, 4, "X")
        # fascia, soffit and gutter
        box((0, s * (deep + over - 0.02), eave - 0.03), (length, 0.035, 0.2), "white_paint", 0.004)
        box((0, s * (deep + over / 2), eave - 0.115), (length - 0.05, over, 0.02), "white_paint", 0.002)
        y = s * (deep + over + 0.06)
        prism([(y - 0.065, eave - 0.10), (y + 0.065, eave - 0.10), (y + 0.075, eave + 0.02), (y + 0.06, eave + 0.02), (y + 0.052, eave - 0.085), (y - 0.052, eave - 0.085), (y - 0.06, eave + 0.02), (y - 0.075, eave + 0.02)],
              length, "white_paint", "YZ", (0, 0, 0), 0.0)
        for x in (-half - 0.02, half + 0.02):
            tube([(x + (0.1 if x > 0 else -0.1), y, eave - 0.1), (x + (0.1 if x > 0 else -0.1), y, eave - 0.24), (x + (0.07 if x > 0 else -0.07), s * (deep + 0.06), eave - 0.5), (x + (0.07 if x > 0 else -0.07), s * (deep + 0.06), 0.12), (x + (0.07 if x > 0 else -0.07), s * (deep + 0.22), 0.05)], 0.04, "white_paint", 0.09)
            box((x, s * deep, eave / 2), (0.15, 0.15, eave), "white_paint", 0.004)
        for x in (-length / 2, length / 2):
            item = box((0, 0, 0), (0.05, run + 0.06, 0.2), "white_paint", 0.004)
            item.matrix_world = Matrix.Translation(middle + Vector((x, 0, -0.03))) @ Matrix.Rotation(-s * angle, 4, "X")
    tube([(-length / 2, 0, eave + rise + 0.09), (length / 2, 0, eave + rise + 0.09)], 0.07, "shingle", 0, 2)
    for x in (-half, half):
        gable(-deep, deep, eave - 0.02, eave + rise * deep / (deep + over) - 0.02, x, 0.1, "siding")
        s = 1 if x > 0 else -1
        lathe([(0, 0), (0.3, 0), (0.34, 0.02), (0.34, 0.05), (0.3, 0.05)], "white_paint", (x + s * 0.03, 0, eave + 1.05), 32, "X")
        for k in range(6):
            box((x + s * 0.075, 0, eave + 0.86 + k * 0.075), (0.02, 0.5, 0.05), "white_paint", 0.002, 2, (0, 32 * s, 0))
    span((2.5, 0.7, eave + 1.2), (3.2, 1.6, eave + 3.35), "brick", 0.006)
    span((2.42, 0.62, eave + 3.35), (3.28, 1.68, eave + 3.5), "concrete", 0.01)
    for x in (2.7, 3.0):
        cyl((x, 1.15, eave + 3.5), (x, 1.15, eave + 3.78), 0.12, "terracotta", 20, 0.004)


def veranda():
    """Small porch in front of the door. Front looks to -Y."""
    span((-1.75, -1.7, 0), (1.75, 0.0, 0.05), "concrete", 0.006)
    for i in range(12):
        x = -1.66 + i * 0.302
        box((x, -0.85, 0.066), (0.29, 1.66, 0.03), "wood_board", 0.003)
    for x in (-1.6, 1.6):
        box((x, -1.55, 1.25), (0.12, 0.12, 2.4), "white_paint", 0.006)
        box((x, -1.55, 0.16), (0.17, 0.17, 0.16), "white_paint", 0.006)
        box((x, -1.55, 2.38), (0.17, 0.17, 0.1), "white_paint", 0.006)
        s = 1 if x > 0 else -1
        for z, h in ((0.95, 0.05), (0.2, 0.04)):
            box((x, -0.8, z), (0.05, 1.5, h), "white_paint", 0.004)
        for k in range(10):
            box((x, -1.4 + k * 0.145, 0.57), (0.028, 0.028, 0.72), "white_paint", 0.002)
    span((-1.75, -1.64, 2.44), (1.75, -1.46, 2.62), "white_paint", 0.005)
    for x in (-1.66, 1.66):
        span((x - 0.05, -1.6, 2.46), (x + 0.05, 0.0, 2.6), "white_paint", 0.004)
    angle = math.radians(13)
    item = box((0, 0, 0), (3.9, 2.05, 0.07), "shingle", 0.004)
    item.matrix_world = Matrix.Translation((0, -0.98, 2.86)) @ Matrix.Rotation(angle, 4, "X")
    box((0, -1.99, 2.62), (3.9, 0.03, 0.13), "white_paint", 0.003)
    box((0, -0.85, 2.61), (3.4, 1.6, 0.015), "white_paint", 0.0)
    for x in (-1.93, 1.93):
        prism([(-1.98, 2.56), (0.0, 2.56), (0.0, 3.06), (-1.98, 2.62)], 0.03, "white_paint", "YZ", (x, 0, 0), 0.002)


def perde():
    """A pair of curtains, not quite closed."""
    for s in (-1, 1):
        bm = bmesh.new()
        columns, rows = 44, 10
        grid = []
        for r in range(rows + 1):
            z = 2.2 * r / rows
            line = []
            for c in range(columns + 1):
                t = c / columns
                pinch = 1.0 - 0.06 * math.sin(math.pi * r / rows)
                x = s * (0.10 + 0.92 * t * pinch)
                y = -0.045 * math.sin(t * math.tau * 7 + 0.7 * math.sin(r * 0.6)) * (0.75 + 0.25 * math.cos(r * 0.9 + t * 5)) - 0.02
                line.append(bm.verts.new((x, y, z)))
            grid.append(line)
        for r in range(rows):
            for c in range(columns):
                bm.faces.new((grid[r][c], grid[r][c + 1], grid[r + 1][c + 1], grid[r + 1][c]))
        thick = bmesh.ops.extrude_face_region(bm, geom=list(bm.faces))
        for item in thick["geom"]:
            if isinstance(item, bmesh.types.BMVert):
                item.co.y += 0.006
        finish("cloth", bm, "curtain", 0, 2)
    cyl((-1.12, -0.02, 2.21), (1.12, -0.02, 2.21), 0.014, "brass", 14)
    for x in (-1.14, 1.14):
        lathe([(0, -0.03), (0.02, -0.022), (0.03, 0), (0.02, 0.022), (0, 0.03)], "brass", (x, -0.02, 2.21), 16, "X")


BUILDERS = {name: value for name, value in list(globals().items()) if callable(value) and value.__module__ == __name__}

# key: (triangle target, texture size, options)
CUSTOM = {
    "kapi_ofis": (4000, 1024, {}), "kapi_otel": (6000, 1024, {}), "kapi_ev": (6000, 1024, {}), "kapi_yangin": (4000, 1024, {}),
    "kapi_celik": (7000, 1024, {}), "asansor_kabin": (7000, 2048, {}), "asansor_kanat": (600, 512, {}), "asansor_panel": (1500, 512, {}),
    "kepenk_kanat": (2600, 1024, {}), "tus_takimi": (900, 1024, {}), "kart": (900, 512, {}), "sigorta": (1600, 512, {}),
    "vana_kolu": (3500, 512, {}), "vana_govde": (5000, 1024, {}), "cubuk": (900, 256, {}), "capa": (9000, 1024, {}),
    "pompa_konsolu": (6000, 2048, {}), "armatur": (900, 512, {}), "armatur_tek": (700, 512, {}), "aplik": (2600, 512, {}),
    "projektor_tek": (6000, 1024, {}), "cikis_kutusu": (500, 512, {}), "vagon": (16000, 4096, {"glass": "keep"}),
    "vagon_koltuk": (4000, 1024, {}), "vagon_kapi": (1500, 1024, {"glass": "keep"}), "ray": (3500, 1024, {}), "ray_akim": (1600, 512, {}),
    "makas_kolu": (2500, 512, {}), "jeton": (900, 256, {}), "mal_corba": (900, 512, {}), "mal_seftali": (900, 512, {}),
    "mal_misir": (900, 512, {}), "mal_gevrek": (200, 512, {}), "mal_sut": (300, 512, {}), "mal_deterjan": (200, 512, {}),
    "mal_su": (900, 512, {}), "mal_cips": (500, 512, {}), "sira_konserve": (6000, 1024, {}), "sira_kutu": (1500, 1024, {}),
    "sira_sise": (6000, 1024, {}), "sogutucu": (4000, 1024, {}), "dondurucu": (3500, 1024, {"glass": "keep"}), "mikrofon": (2500, 512, {}),
    "merdiven_celik": (3000, 512, {}), "menfez": (1600, 512, {}), "barikat": (1500, 1024, {}), "kagit": (20, 1024, {}),
    "defter": (900, 1024, {}), "anahtarlik": (7000, 1024, {}), "saat_govde": (1200, 1024, {}), "cekirdek": (16000, 2048, {}),
    "bant_yuvasi": (3500, 1024, {}),
    "zincir": (5200, 512, {}), "kapak_su": (7000, 1024, {}), "cati_ev": (3200, 2048, {}), "veranda": (3000, 1024, {}), "perde": (2600, 1024, {}),
}


def build(key):
    global rnd
    rnd = random.Random(sum(map(ord, key)))
    OBJECTS.clear()
    CACHE.clear()
    BUILDERS[key]()
    bpy.context.view_layer.update()
    return list(OBJECTS)
