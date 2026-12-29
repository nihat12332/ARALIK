"""Hazır yaratık modellerini oyunun iskeletine aktarır (Blender içinde çalışır)."""
import math
import re

import bpy
import numpy as np
from mathutils import Matrix, Vector

import characters as c
from characters import ORDER, PARENT, JOINTS, child_of, coords, finalize, link, minimal_rotation, only, set_coords, set_weights, weights

FINGERS = ("thumb", "index", "middle", "ring", "pinky")
FACE = ("head", "jaw", "eye", "lip", "tong", "teeth", "nose", "brow", "cheek", "chin", "ear", "lid", "forehead", "temple", "face", "skull", "mouth")


def side_of(name):
    found = re.search(r"[._]([lr])(?:$|[._])", name.lower())
    return found.group(1) if found else None


def target_joint(name):
    """Kaynak kemik adını oyunun eklem adına çevirir (Auto-Rig Pro ve Rigify)."""
    n = name.lower()
    side = side_of(n)
    for finger in FINGERS:
        if finger in n and side:
            if "base" in n or "metacarpal" in n:
                return f"hand_{side}"
            digit = re.search(finger + r"[._]?0?(\d)", n) or re.search(r"\.0*(\d)$", n)
            step = min(3, max(1, int(digit.group(1)) if digit else 1))
            return f"{finger}_0{step}_{side}"
    if side:
        for keys, joint in (
            (("shoulder", "clavicle"), "clavicle"), (("forearm", "lowerarm"), "lowerarm"), (("upper_arm", "upperarm", "arm"), "upperarm"),
            (("palm", "hand"), "hand"), (("thigh", "upleg"), "thigh"), (("shin", "leg", "calf"), "calf"), (("toe", "ball"), "ball"),
            (("foot", "heel"), "foot"),
        ):
            if any(k in n for k in keys):
                return f"{joint}_{side}"
        if "breast" in n:
            return "spine_03"
        if "pelvis" in n or "bot_bend" in n or "butt" in n:
            return "pelvis"
        if any(k in n for k in FACE):
            return "head"
    if n.startswith("def-spine"):
        number = re.search(r"\.(\d+)$", n)
        return ["pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "neck_01", "head"][min(6, int(number.group(1)) if number else 0)]
    if "neck" in n:
        return "neck_01"
    spine = re.search(r"spine_0?(\d)", n)
    if spine:
        return f"spine_0{min(3, int(spine.group(1)))}"
    if "root" in n or "pelvis" in n or "hips" in n or "tail" in n:
        return "pelvis"
    if any(k in n for k in FACE):
        return "head"
    return None


def armature_of(obj):
    for modifier in obj.modifiers:
        if modifier.type == "ARMATURE" and modifier.object:
            return modifier.object
    return None


def world_matrix(obj):
    return np.array(obj.matrix_world)


def bring(source, name):
    """Kaynak ağın düz kopyası: dünya uzayında, iskeletsiz, eklem adlı ağırlıklarla."""
    rig = armature_of(source)
    copy = source.copy()
    copy.data = source.data.copy()
    copy.name = name
    copy.animation_data_clear()
    if copy.data.shape_keys:
        copy.shape_key_clear()
    bpy.context.scene.collection.objects.link(copy)
    copy.hide_viewport = copy.hide_render = False
    copy.hide_set(False)
    copy.parent = None
    copy.matrix_world = source.matrix_world.copy()
    for modifier in list(copy.modifiers):
        if modifier.type == "ARMATURE":
            copy.modifiers.remove(modifier)
    c.apply_modifiers(copy)
    names = {g.index: target_joint(g.name) for g in copy.vertex_groups}
    if rig is not None:
        deforming = {b.name for b in rig.data.bones if b.use_deform}
        names = {g.index: (target_joint(g.name) if g.name in deforming else None) for g in copy.vertex_groups}
    matrix = np.zeros((len(copy.data.vertices), len(ORDER)))
    for vertex in copy.data.vertices:
        for item in vertex.groups:
            joint = names.get(item.group)
            if joint:
                matrix[vertex.index, ORDER.index(joint)] += item.weight
    if copy.parent_bone or (matrix.sum(1) < 0.01).any():
        bone = target_joint(source.parent_bone) if source.parent_bone else None
        column = ORDER.index(bone or "head")
        lost = matrix.sum(1) < 0.01
        matrix[lost, column] = 1.0
    matrix /= matrix.sum(1, keepdims=True)
    m = world_matrix(copy)
    co = coords(copy) @ m[:3, :3].T + m[:3, 3]
    copy.matrix_world = Matrix.Identity(4)
    set_coords(copy, co)
    if np.linalg.det(m[:3, :3]) < 0:
        copy.data.flip_normals()
    set_weights(copy, matrix)
    layers = copy.data.uv_layers
    keep = next((l for l in layers if l.active_render), None) or layers.active or (layers[0] if len(layers) else layers.new(name="Src"))
    keep_name = keep.name
    for layer in [l for l in layers if l.name != keep_name]:
        layers.remove(layers[layer.name])
    layers[0].name = "Src"
    flat = np.empty(len(copy.data.loops) * 2, dtype=np.float32)
    layers["Src"].data.foreach_get("uv", flat)
    layers.new(name="Atlas")
    layers["Atlas"].data.foreach_set("uv", flat)
    return copy


def joints_from(rig):
    """Eklem yerlerini kaynak kemiklerin başlarından okur, eksikleri tahmin eder."""
    m = world_matrix(rig)
    heads = {}
    for bone in rig.data.bones:
        if not bone.use_deform:
            continue
        joint = target_joint(bone.name)
        if joint is None:
            continue
        head = np.array(bone.head_local) @ m[:3, :3].T + m[:3, 3]
        tail = np.array(bone.tail_local) @ m[:3, :3].T + m[:3, 3]
        heads.setdefault(joint, []).append((head, tail, bone.name))
    out = {"root": np.zeros(3)}
    for joint in ORDER:
        if joint == "root":
            continue
        parent = PARENT[joint]
        if joint in heads:
            anchor = out.get(parent, np.zeros(3))
            options = heads[joint]
            if joint == "pelvis":
                out[joint] = max(options, key=lambda o: o[0][2])[0]
            else:
                out[joint] = min(options, key=lambda o: np.linalg.norm(o[0] - anchor))[0]
    return complete(out)


def complete(out):
    base = {k: np.array(v, float) for k, v in JOINTS.items()}
    for joint in ORDER:
        if joint in out:
            continue
        parent = PARENT[joint]
        grand = PARENT.get(parent)
        if joint == "head_leaf":
            out[joint] = out["head"] + np.array([0, 0, 0.1])
        elif "leaf" in joint and grand in out and np.linalg.norm(out[parent] - out[grand]) > 1e-4:
            out[joint] = out[parent] + (out[parent] - out[grand]) * 0.75
        else:
            out[joint] = out[parent] + (base[joint] - base[parent])
    return out


def fit(parts, joints, height, turn=0.0):
    """Ayak yerde, gövde ortada, istenen boyda."""
    every = np.vstack([coords(p) for p in parts])
    low, high = every.min(0), every.max(0)
    scale = height / (high[2] - low[2])
    middle = np.array([joints["pelvis"][0], 0.0, low[2]])
    spin = np.array([[math.cos(turn), -math.sin(turn), 0], [math.sin(turn), math.cos(turn), 0], [0, 0, 1]])
    for part in parts:
        set_coords(part, (coords(part) - middle) @ spin.T * scale)
    out = {k: ((v - middle) @ spin.T) * scale for k, v in joints.items()}
    out["root"] = np.zeros(3)
    return out


def repose(obj, before, after):
    """Ağı bir dinlenme duruşundan diğerine taşır."""
    co = coords(obj)
    matrix = weights(obj)
    out = np.zeros_like(co)
    for column, joint in enumerate(ORDER):
        rows = matrix[:, column] > 0
        if not rows.any():
            continue
        child = child_of(joint)
        turn = np.eye(3)
        if child:
            turn = minimal_rotation(before[child] - before[joint], after[child] - after[joint])
        out[rows] += matrix[rows, column:column + 1] * ((co[rows] - before[joint]) @ turn.T + after[joint])
    set_coords(obj, out)


def source_of(socket):
    return socket.links[0].from_socket if socket.is_linked else None


def dress(material, name, tint=(1, 1, 1), gamma=1.0, saturation=1.0, rough=None, rough_add=0.0, emission=None, grime=None, grime_amount=0.6):
    """Kaynak malzemeyi hattın beklediği pişirme düğümleriyle donatır."""
    copy = material.copy()
    copy.name = name
    copy.use_nodes = True
    tree = copy.node_tree
    nodes, links = tree.nodes, tree.links
    uv = nodes.new("ShaderNodeUVMap")
    uv.uv_map = "Src"
    for node in list(nodes):
        if node.type == "TEX_COORD":
            for item in list(node.outputs["UV"].links):
                links.new(uv.outputs[0], item.to_socket)
        elif node.type == "UVMAP" and node is not uv:
            node.uv_map = "Src"
        elif node.type == "TEX_IMAGE" and not node.inputs["Vector"].is_linked:
            links.new(uv.outputs[0], node.inputs["Vector"])
    shader = next((n for n in nodes if n.type == "BSDF_PRINCIPLED"), None)
    for node in [n for n in nodes if n.type == "OUTPUT_MATERIAL"]:
        nodes.remove(node)
    out = nodes.new("ShaderNodeOutputMaterial")
    out.name = "Cikis"

    def take(socket_name, target):
        socket = shader.inputs.get(socket_name) if shader else None
        if socket is None:
            return
        origin = source_of(socket)
        if origin is not None:
            links.new(origin, target)
        elif target.type == "RGBA" and socket.type == "RGBA":
            target.default_value = socket.default_value
        elif target.type == "VALUE" and socket.type == "VALUE":
            target.default_value = socket.default_value

    hue = nodes.new("ShaderNodeHueSaturation")
    hue.inputs["Saturation"].default_value = saturation
    curve = nodes.new("ShaderNodeGamma")
    curve.inputs["Gamma"].default_value = gamma
    colour = nodes.new("ShaderNodeMix")
    colour.data_type = "RGBA"
    colour.blend_type = "MULTIPLY"
    colour.inputs[0].default_value = 1.0
    colour.inputs[7].default_value = (*tint, 1)
    take("Base Color", hue.inputs["Color"])
    links.new(hue.outputs[0], curve.inputs["Color"])
    links.new(curve.outputs[0], colour.inputs[6])
    shade = nodes.new("ShaderNodeEmission")
    shade.name = "P_COLOR"
    final = colour.outputs[2]
    if grime is not None:
        place = nodes.new("ShaderNodeAttribute")
        place.attribute_name = "rest"
        cloud = nodes.new("ShaderNodeTexNoise")
        cloud.inputs["Scale"].default_value = 5.5
        cloud.inputs["Detail"].default_value = 9.0
        cloud.inputs["Roughness"].default_value = 0.68
        links.new(place.outputs["Vector"], cloud.inputs["Vector"])
        hollow = nodes.new("ShaderNodeAmbientOcclusion")
        hollow.samples = 12
        hollow.only_local = True
        hollow.inputs["Distance"].default_value = 0.05
        level = nodes.new("ShaderNodeMapRange")
        level.inputs[1].default_value = 0.40
        level.inputs[2].default_value = 0.66
        links.new(cloud.outputs[0], level.inputs[0])
        inverse = nodes.new("ShaderNodeMath")
        inverse.operation = "SUBTRACT"
        inverse.inputs[0].default_value = 1.0
        links.new(hollow.outputs["AO"], inverse.inputs[1])
        both = nodes.new("ShaderNodeMath")
        both.operation = "ADD"
        both.use_clamp = True
        links.new(level.outputs[0], both.inputs[0])
        links.new(inverse.outputs[0], both.inputs[1])
        strength = nodes.new("ShaderNodeMath")
        strength.operation = "MULTIPLY"
        strength.inputs[1].default_value = grime_amount
        links.new(both.outputs[0], strength.inputs[0])
        smear = nodes.new("ShaderNodeMix")
        smear.data_type = "RGBA"
        links.new(strength.outputs[0], smear.inputs[0])
        links.new(final, smear.inputs[6])
        smear.inputs[7].default_value = (*grime, 1)
        final = smear.outputs[2]
    links.new(final, shade.inputs[0])
    pack = nodes.new("ShaderNodeCombineColor")
    cavity = nodes.new("ShaderNodeAmbientOcclusion")
    cavity.samples = 12
    cavity.only_local = True
    cavity.inputs["Distance"].default_value = 0.12
    links.new(cavity.outputs["AO"], pack.inputs[0])
    if rough is None:
        add = nodes.new("ShaderNodeMath")
        add.operation = "ADD"
        add.use_clamp = True
        add.inputs[1].default_value = rough_add
        take("Roughness", add.inputs[0])
        links.new(add.outputs[0], pack.inputs[1])
    else:
        pack.inputs[1].default_value = rough
    take("Metallic", pack.inputs[2])
    mask = nodes.new("ShaderNodeEmission")
    mask.name = "P_MASK"
    links.new(pack.outputs[0], mask.inputs[0])
    glow = nodes.new("ShaderNodeEmission")
    glow.name = "P_EMIT"
    glow.inputs[0].default_value = (*(emission or (0, 0, 0)), 1)
    marker = nodes.new("ShaderNodeEmission")
    marker.name = "P_TINT"
    marker.inputs[0].default_value = (0, 0, 0, 1)
    surface = nodes.new("ShaderNodeBsdfDiffuse")
    surface.name = "P_NORMAL"
    take("Normal", surface.inputs["Normal"])
    links.new(shade.outputs[0], out.inputs[0])
    return copy


def dress_all(parts, key, **options):
    made = {}
    for part in parts:
        for slot, material in enumerate(part.data.materials):
            if material is None:
                continue
            if material.name not in made:
                made[material.name] = dress(material, f"{key}_{len(made)}", **options)
            part.data.materials[slot] = made[material.name]
