"""Hazır modellerden oyun yaratıkları: hangi parça, hangi boy, hangi renk (Blender içinde çalışır)."""
import time
import traceback

import bmesh
import bpy
import numpy as np

import characters as c
import creature_import as ci
from characters import ORDER, Graph, coords, finalize, make_armature, only, set_weights, smoothstep, weights

TARGETS = (15000, 7000, 3000, 1200)


def source(name):
    return [o for o in bpy.data.collections["SRC_" + name].objects
            if o.type == "MESH" and len(o.data.polygons) >= 20 and not o.name.startswith(("WGT", "cs_", "Icosphere"))]


def take(name, wanted=None, without=()):
    chosen = [o for o in source(name) if (wanted is None or o.name.strip() in wanted) and o.name.strip() not in without]
    rig = next(ci.armature_of(o) for o in chosen if ci.armature_of(o))
    parts = [ci.bring(o, f"part_{name}_{i}") for i, o in enumerate(chosen)]
    return parts, ci.joints_from(rig)


def flesh(name, base, dark, spots, rough=0.55, scale=1.0, bump=0.5):
    """Islak, damarlı deri; Gözcü gibi dokusuz gelen ağlar için."""
    g = Graph(name)
    large = g.noise(3.2 * scale, 6, 0.62, 0.6)
    fine = g.noise(34 * scale, 5, 0.6, 0.3)
    strings = g.noise(9 * scale, 4, 0.5, 1.4, stretch=(3.4, 3.4, 0.7))
    colour = g.mix(dark, base, g.span(large, 0.36, 0.66))
    colour = g.mix(colour, spots, g.math("MULTIPLY", g.span(strings, 0.56, 0.72), 0.65))
    colour = g.tint(colour, g.mix((0.35, 0.35, 0.36), (1, 1, 1), g.span(fine, 0.30, 0.62)))
    height = g.math("ADD", g.math("MULTIPLY", strings, 0.9), g.math("MULTIPLY", fine, 0.35))
    shine = g.math("ADD", rough - 0.18, g.math("MULTIPLY", fine, 0.36))
    return g.finish(colour, shine, height=height, bump=bump, distance=0.012)


def plain(name, colour, rough, emission=None, dirt=None):
    g = Graph(name)
    if dirt:
        colour = g.mix(dirt, colour, g.span(g.noise(26, 5, 0.6), 0.34, 0.60))
    return g.finish(colour, rough, emission=emission)


def wobbly_skirt(parts, joints, names, amount=0.55):
    """Etek uçlarını bacaklara dağıtır; yürürken kumaş canlı kalır."""
    for part in parts:
        if part.name not in names:
            continue
        co = coords(part)
        matrix = weights(part)
        t = smoothstep(joints["pelvis"][2], 0.25, co[:, 2]) * amount
        left = smoothstep(-0.14, 0.14, co[:, 0])
        column = {n: ORDER.index(n) for n in ("pelvis", "thigh_l", "thigh_r", "calf_l", "calf_r")}
        give = matrix[:, column["pelvis"]] * t
        low = smoothstep(joints["calf_l"][2] + 0.15, joints["calf_l"][2] - 0.2, co[:, 2])
        matrix[:, column["pelvis"]] -= give
        matrix[:, column["thigh_l"]] += give * left * (1 - low)
        matrix[:, column["thigh_r"]] += give * (1 - left) * (1 - low)
        matrix[:, column["calf_l"]] += give * left * low
        matrix[:, column["calf_r"]] += give * (1 - left) * low
        set_weights(part, matrix)


def build_dinleyen(size=2048):
    """Kör Avcı: sıska gövde, gözleri yok, ofis duvarı gibi sararmış deri."""
    parts, joints = take("iskelet", without=("Eyes_low.001",))
    joints = ci.fit(parts, joints, 2.06)
    ci.dress_all(parts, "C_dinleyen", tint=(1.00, 0.86, 0.60), gamma=1.12, saturation=0.9, rough_add=-0.10)
    finalize("dinleyen", parts, joints, size=size, targets=TARGETS)


def build_bekci(size=2048):
    """Kapı Bekçisi: başı çuvallı, boyunduruklu, zincirli."""
    parts, joints = take("bekci", without=("Eyes_low",))
    joints = ci.fit(parts, joints, 2.34)
    ci.dress_all(parts, "C_bekci", tint=(0.80, 0.77, 0.74), gamma=1.10, saturation=0.92)
    finalize("bekci", parts, joints, size=size, targets=(17000, 8000, 3400, 1300))


def build_kurum(size=2048):
    """Sürüngen: derisi yanmış, borularda sürünür."""
    parts, joints = take("zombi_et", wanted=("Zombie_Body_1", "T_Up", "T_DW", "Gums", "Eye_Right", "Eye_Left"))
    joints = ci.fit(parts, joints, 1.82)
    ci.dress_all(parts, "C_kurum", tint=(0.46, 0.36, 0.33), gamma=1.35, saturation=0.75, rough_add=-0.12)
    scales = {}
    for side in "lr":
        scales[f"upperarm_{side}"] = (1.16, 0.90)
        scales[f"lowerarm_{side}"] = (1.28, 0.86)
        scales[f"hand_{side}"] = (1.2, 1.0)
        for finger in ("index", "middle", "ring", "pinky", "thumb"):
            for i in (1, 2, 3):
                scales[f"{finger}_0{i}_{side}"] = (1.3, 0.9)
        scales[f"thigh_{side}"] = (1.04, 0.88)
        scales[f"calf_{side}"] = (1.10, 0.86)
    scales["neck_01"] = (1.25, 0.9)
    finalize("kurum", parts, joints, c.stretched(joints, scales), scales, size=size, targets=TARGETS)


def build_sonuk(size=2048):
    """Gölge: kukuletanın içinde yüz yerine karanlık, ayaksız."""
    parts, joints = take("yuzsuz", without=("knife_low",))
    joints = ci.fit(parts, joints, 2.22)
    ci.dress_all(parts, "C_sonuk", tint=(0.20, 0.19, 0.21), gamma=1.25, saturation=0.35, rough_add=0.05)
    robe = [p.name for p in parts if coords(p)[:, 2].min() < 0.75]
    wobbly_skirt(parts, joints, robe)
    finalize("sonuk", parts, joints, size=size, targets=TARGETS)


GOZCU = {
    "pelvis": (0, 0.0, 1.160), "spine_01": (0, 0.0, 1.225), "spine_02": (0, 0.004, 1.315), "spine_03": (0, 0.0, 1.425),
    "neck_01": (0, 0.022, 1.615), "head": (0, -0.030, 1.705), "head_leaf": (0, -0.060, 1.900),
    "clavicle_l": (0.020, 0.010, 1.560), "upperarm_l": (0.165, 0.025, 1.555), "lowerarm_l": (0.222, 0.072, 1.100), "hand_l": (0.222, -0.052, 0.715),
    "thumb_01_l": (0.198, -0.090, 0.645), "thumb_02_l": (0.166, -0.148, 0.580), "thumb_03_l": (0.168, -0.178, 0.525), "thumb_04_leaf_l": (0.172, -0.200, 0.470),
    "index_01_l": (0.212, -0.100, 0.620), "index_02_l": (0.196, -0.168, 0.545), "index_03_l": (0.191, -0.196, 0.490), "index_04_leaf_l": (0.188, -0.200, 0.430),
    "middle_01_l": (0.235, -0.088, 0.615), "middle_02_l": (0.246, -0.084, 0.510), "middle_03_l": (0.246, -0.080, 0.430), "middle_04_leaf_l": (0.246, -0.078, 0.370),
    "ring_01_l": (0.250, -0.070, 0.610), "ring_02_l": (0.264, -0.058, 0.510), "ring_03_l": (0.270, -0.050, 0.435), "ring_04_leaf_l": (0.272, -0.045, 0.375),
    "pinky_01_l": (0.262, -0.048, 0.625), "pinky_02_l": (0.278, -0.030, 0.535), "pinky_03_l": (0.284, -0.020, 0.470), "pinky_04_leaf_l": (0.286, -0.014, 0.410),
    "thigh_l": (0.058, -0.004, 1.105), "calf_l": (0.079, 0.034, 0.700), "foot_l": (0.074, 0.170, 0.170), "ball_l": (0.060, 0.132, 0.045), "ball_leaf_l": (0.056, 0.120, 0.000),
}


def build_gozcu(size=2048):
    """Gözcü: karanlık koridorun ucunda duran şey. Kaynakta iskelet yoktu, burada takılıyor."""
    original = bpy.data.collections["SRC_gozcu"].objects["SCARY"]
    part = ci.bring(original, "part_gozcu")
    joints = {"root": np.zeros(3)}
    for name, (x, y, z) in GOZCU.items():
        joints[name] = np.array((x, y, z), float)
        if name.endswith("_l"):
            joints[name[:-2] + "_r"] = np.array((-x, y, z), float)
    rig = make_armature("gozcu_rig", joints)
    part.vertex_groups.clear()
    only(rig, part)
    bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    part.parent = None
    part.modifiers.clear()
    co = coords(part)
    matrix = weights(part)
    # dirsek dikenleri ön kola, yüz bütünüyle başa bağlıdır
    for side, sign in (("l", 1), ("r", -1)):
        spike = (co[:, 0] * sign > 0.20) & (co[:, 1] > 0.085) & (co[:, 2] < 1.12) & (co[:, 2] > 0.28)
        matrix[spike] = 0
        matrix[spike, ORDER.index(f"lowerarm_{side}")] = 1
        for joint in range(len(ORDER)):
            if ORDER[joint].startswith(("thigh", "calf", "foot", "ball")) and ORDER[joint].endswith("_r" if side == "l" else "_l"):
                matrix[co[:, 0] * sign > 0.012, joint] = 0
    face = co[:, 2] > 1.70
    matrix[face] = 0
    matrix[face, ORDER.index("head")] = 1
    empty = matrix.sum(1) < 1e-4
    matrix[empty, ORDER.index("pelvis")] = 1
    set_weights(part, matrix / matrix.sum(1, keepdims=True))
    bpy.data.objects.remove(rig, do_unlink=True)
    skin = flesh("C_gozcu", (0.050, 0.046, 0.045), (0.012, 0.011, 0.012), (0.105, 0.070, 0.062), 0.52, 1.0, 0.65)
    eyes = plain("C_gozcu_goz", (0.80, 0.78, 0.70), 0.22, emission=(0.50, 0.48, 0.40))
    teeth = plain("C_gozcu_dis", (0.52, 0.46, 0.33), 0.35, dirt=(0.10, 0.055, 0.035))
    part.data.materials[0], part.data.materials[1], part.data.materials[2] = skin, eyes, teeth
    joints = ci.fit([part], joints, 2.62)
    finalize("gozcu", [part], joints, size=size, targets=(12000, 6000, 2600, 1100), glow=True)


def build_kuklaci(size=2048):
    """Kuklacı: silindir şapkalı, fraklı iskelet."""
    parts, joints = take("kuklaci")
    joints = ci.fit(parts, joints, 2.42)
    ci.dress_all(parts, "C_kuklaci", tint=(0.86, 0.80, 0.72), gamma=1.12, saturation=0.85)
    scales = {}
    for side in "lr":
        scales[f"upperarm_{side}"] = (1.10, 1.0)
        scales[f"lowerarm_{side}"] = (1.18, 1.0)
        for finger in ("index", "middle", "ring", "pinky", "thumb"):
            for i in (1, 2, 3):
                scales[f"{finger}_0{i}_{side}"] = (1.5, 1.0)
    finalize("kuklaci", parts, joints, c.stretched(joints, scales), scales, size=size, targets=(16000, 7500, 3200, 1300))


def build_kukla(size=1024):
    """Ahşap manken; ipleri görünmez."""
    parts, joints = take("manken_ahsap")
    joints = ci.fit(parts, joints, 1.80)
    ci.dress_all(parts, "C_kukla", tint=(0.50, 0.45, 0.40), gamma=1.25, saturation=0.55, rough_add=0.10, grime=(0.030, 0.022, 0.016), grime_amount=0.82)
    finalize("kukla", parts, joints, size=size, targets=(7000, 3600, 1600, 700))


def build_anonscu(size=2048):
    """Kasap: kukuletalı, önlüğü kanlı. Beden 'zombi', giysiler 'cellat'; ikisi aynı sanatçının aynı bedeni."""
    flesh_parts, joints = take("zombi", wanted=("Body.001",))
    clothes = [ci.bring(o, f"part_cellat_{i}") for i, o in enumerate(source("cellat"))]
    body = flesh_parts[0]
    matrix = weights(body)
    co = coords(body)
    hands = matrix[:, [i for i, n in enumerate(ORDER) if n.startswith(("hand", "thumb", "index", "middle", "ring", "pinky"))]].sum(1)
    c.keep_faces(body, (hands > 0.15) | (co[:, 2] < 0.62) | ((co[:, 2] > 1.70) & (np.abs(co[:, 0]) < 0.13)))
    parts = [body] + clothes
    joints = ci.fit(parts, joints, 2.10)
    ci.dress_all(parts, "C_kasap", tint=(0.80, 0.70, 0.65), gamma=1.12, saturation=0.95, grime=(0.040, 0.010, 0.008), grime_amount=0.45)
    finalize("anonscu", parts, joints, size=size, targets=(16000, 7500, 3200, 1300))


RECIPES = {"kuklaci": build_kuklaci, "kukla": build_kukla, "anonscu": build_anonscu, "dinleyen": build_dinleyen, "bekci": build_bekci, "kurum": build_kurum, "sonuk": build_sonuk, "gozcu": build_gozcu}


def tidy():
    for obj in list(bpy.data.objects):
        if obj.name.startswith("part_") or "_LOD" in obj.name or obj.name.endswith("_yuksek"):
            bpy.data.objects.remove(obj, do_unlink=True)


def build(key, size=2048):
    start = time.time()
    tidy()
    try:
        RECIPES[key](size)
        return f"{key} tamam {time.time() - start:.0f} sn"
    except Exception:
        return f"{key} HATA {traceback.format_exc()}"
    finally:
        tidy()
