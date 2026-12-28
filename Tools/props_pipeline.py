"""ARALIK asset pipeline (runs inside Blender): source model -> real size -> LOD0-3 -> baked PBR atlas -> FBX."""
import json
import math
import time
import traceback
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector

W = Path(__file__).resolve().parents[1]
OUT = W / "Assets" / "Art" / "Props"
PREVIEW = W / "shots" / "props"
LOG = W / "logs" / "props.log"
DONE = W / "dl" / "props_done.json"
PROPS = json.loads((W / "dl" / "props.json").read_text(encoding="utf-8"))

# rot: degrees about Z applied before normalising, glass: remove | opaque | keep, axis: which dimension 'size' refers to
OVERRIDE = {
    "sedan": {"glass": "opaque"},
    "minibus": {"glass": "opaque"},
    "ortulu_araba": {"glass": "opaque"},
    "su_sebili": {"glass": "keep"},
    "otomat": {"glass": "keep"},
    "sivi_tanki": {"glass": "keep"},
    "hap": {"glass": "opaque"},
    "termos": {"glass": "opaque"},
    "televizyon": {"glass": "opaque"},
    "ocak": {"glass": "opaque"},
    "bilgisayar": {"glass": "opaque"},
    "avize": {"glass": "keep"},
    "avize2": {"glass": "keep"},
    "gosterge_paneli": {"glass": "opaque"},
    "ankesor": {"glass": "opaque"},
    "calar_saat": {"glass": "remove"},
    "floresan": {"glass": "opaque", "pick": 0, "size": 1.2},
    "samdan": {"glass": "opaque", "pick": 0, "size": 0.34},
    "sprey": {"glass": "opaque", "pick": 0, "size": 0.2},
    "yangin_muslugu": {"glass": "opaque", "pick": 0, "size": 0.8},
    "kafes_aplik": {"glass": "opaque", "pick": 0, "size": 0.3},
}
import custom_models
for custom_key, (custom_tris, custom_tex, custom_options) in custom_models.CUSTOM.items():
    PROPS[custom_key] = ["custom", custom_key, None, custom_tris, custom_tex]
    OVERRIDE[custom_key] = {"glass": "opaque", **custom_options}
FOLIAGE = {"agac", "cali", "saksi"}
KITS = {"borular", "kanal_kare"}


def log(*parts):
    with open(LOG, "a", encoding="utf-8") as handle:
        handle.write(" ".join(str(p) for p in parts) + "\n")


def context_override(**extra):
    window = bpy.context.window_manager.windows[0]
    area = next((a for a in window.screen.areas if a.type == "VIEW_3D"), None)
    if area is None:
        area = max(window.screen.areas, key=lambda a: a.width * a.height)
        area.type = "VIEW_3D"
    region = next(r for r in area.regions if r.type == "WINDOW")
    return bpy.context.temp_override(window=window, area=area, region=region, **extra)


def wipe():
    if bpy.context.view_layer.objects.active and bpy.context.view_layer.objects.active.mode != "OBJECT":
        with context_override():
            bpy.ops.object.mode_set(mode="OBJECT")
    data = bpy.data
    for block in (data.objects, data.collections, data.meshes, data.curves, data.materials, data.images, data.node_groups,
                  data.textures, data.armatures, data.actions, data.lights, data.cameras, data.particles, data.worlds):
        for item in list(block):
            block.remove(item)
    data.orphans_purge(do_local_ids=True, do_linked_ids=True, do_recursive=True)


def load_source(key):
    source, ident, *_ = PROPS[key]
    if source == "custom":
        return custom_models.build(ident)
    folder = W / "dl" / "models" / key
    scene = bpy.context.scene
    before = set(bpy.data.objects)
    if source == "ph":
        with context_override():
            bpy.ops.import_scene.gltf(filepath=str(folder / f"{ident}.gltf"), merge_vertices=True)
        return [o for o in bpy.data.objects if o not in before]
    path = next(folder.glob("*.blend"))
    with bpy.data.libraries.load(str(path), link=False) as (data_from, data_to):
        data_to.objects = list(data_from.objects)
    objects = [o for o in data_to.objects if o is not None]
    for obj in objects:
        if obj.name not in scene.collection.objects:
            scene.collection.objects.link(obj)
    return objects


def rename_uv(mesh, materials):
    layers = mesh.uv_layers
    if not layers:
        layers.new(name="SrcUV")
        return
    render = next((l for l in layers if l.active_render), layers[0])
    old = render.name
    if old != "SrcUV":
        render.name = "SrcUV"
        for material in materials:
            if material and material.node_tree:
                for node in material.node_tree.nodes:
                    if node.bl_idname in ("ShaderNodeUVMap", "ShaderNodeNormalMap") and getattr(node, "uv_map", "") == old:
                        node.uv_map = "SrcUV"
    render.active_render = True


def gather(objects, budget):
    """Evaluate every visible geometry object to real meshes in world space."""
    scene = bpy.context.scene
    cage = sum(len(o.data.polygons) * 2 for o in objects if o.type == "MESH")
    limit = 2 if cage * 16 < budget * 5 else 1 if cage < budget * 2.5 else 0
    for obj in objects:
        for modifier in obj.modifiers:
            if modifier.type == "SUBSURF":
                modifier.levels = min(modifier.levels, limit)
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    wanted = {o.name for o in objects}
    parts = []
    for instance in depsgraph.object_instances:
        obj = instance.object
        original = obj.original
        if obj.type not in {"MESH", "CURVE", "SURFACE", "FONT", "META"}:
            continue
        if not instance.is_instance and original.name not in wanted:
            continue
        if original.hide_render or original.display_type in {"WIRE", "BOUNDS"}:
            continue
        mesh = bpy.data.meshes.new_from_object(obj, preserve_all_data_layers=True, depsgraph=depsgraph)
        if mesh is None or len(mesh.polygons) == 0:
            continue
        matrix = instance.matrix_world.copy()
        mesh.transform(matrix)
        if matrix.determinant() < 0:
            mesh.flip_normals()
        parts.append((original.name, mesh))
    results = []
    for name, mesh in parts:
        rename_uv(mesh, mesh.materials)
        part = bpy.data.objects.new("part_" + name, mesh)
        scene.collection.objects.link(part)
        results.append(part)
    for obj in objects:
        bpy.data.objects.remove(obj, do_unlink=True)
    return results


def join(parts, name):
    if len(parts) > 1:
        bpy.context.view_layer.update()
        with context_override(active_object=parts[0], object=parts[0], selected_objects=parts, selected_editable_objects=parts):
            bpy.ops.object.join()
    result = parts[0]
    result.name = name
    return result


def pick_cluster(parts, rank, margin=0.02):
    """Keep one item of a set: parts whose boxes touch belong together, clusters are ranked by volume."""
    import bmesh
    if len(parts) == 1:
        source = parts[0]
        work = bmesh.new()
        work.from_mesh(source.data)
        work.faces.ensure_lookup_table()
        island = {}
        for face in work.faces:
            if face.index in island:
                continue
            stack = [face]
            island[face.index] = face.index
            while stack:
                item = stack.pop()
                for edge in item.edges:
                    for other in edge.link_faces:
                        if other.index not in island:
                            island[other.index] = face.index
                            stack.append(other)
        groups = {}
        for index, root in island.items():
            groups.setdefault(root, []).append(index)
        boxes = []
        for root, faces in groups.items():
            co = np.array([v.co[:] for f in faces for v in work.faces[f].verts])
            boxes.append((co.min(axis=0), co.max(axis=0), faces))
    else:
        source = None
        boxes = []
        for part in parts:
            low, high = bounds(part.data)
            boxes.append((low, high, part))
    low = np.min([b[0] for b in boxes], axis=0)
    high = np.max([b[1] for b in boxes], axis=0)
    grow = margin * float(max(high - low))
    parent = list(range(len(boxes)))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for i in range(len(boxes)):
        for j in range(i + 1, len(boxes)):
            if np.all(boxes[i][0] - grow <= boxes[j][1]) and np.all(boxes[j][0] - grow <= boxes[i][1]):
                parent[find(i)] = find(j)
    clusters = {}
    for i in range(len(boxes)):
        clusters.setdefault(find(i), []).append(i)

    def volume(members):
        a = np.min([boxes[i][0] for i in members], axis=0)
        b = np.max([boxes[i][1] for i in members], axis=0)
        return float(np.prod(np.maximum(b - a, 1e-4)))

    ranked = sorted(clusters.values(), key=volume, reverse=True)
    chosen = set(ranked[min(rank, len(ranked) - 1)])
    log("PICK", len(parts), "parts", len(ranked), "clusters")
    if source is not None:
        keep = {f for i in chosen for f in boxes[i][2]}
        bmesh.ops.delete(work, geom=[f for f in work.faces if f.index not in keep], context="FACES")
        work.to_mesh(source.data)
        work.free()
        return parts
    for i, item in enumerate(boxes):
        if i not in chosen:
            bpy.data.objects.remove(item[2], do_unlink=True)
    return [boxes[i][2] for i in sorted(chosen)]


def bounds(mesh):
    count = len(mesh.vertices)
    co = np.empty(count * 3, dtype=np.float32)
    mesh.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    return co.min(axis=0), co.max(axis=0)


def triangles(mesh):
    mesh.calc_loop_triangles()
    return len(mesh.loop_triangles)


def normalise(obj, key):
    _, _, size, *_ = PROPS[key]
    settings = OVERRIDE.get(key, {})
    size = settings.get("size", size)
    mesh = obj.data
    if settings.get("rotx"):
        mesh.transform(Matrix.Rotation(math.radians(settings["rotx"]), 4, "X"))
    if settings.get("rot"):
        mesh.transform(Matrix.Rotation(math.radians(settings["rot"]), 4, "Z"))
    low, high = bounds(mesh)
    dims = high - low
    longest = float(max(dims))
    scale = 1.0
    if isinstance(size, (int, float)):
        scale = size / longest
    elif settings.get("scale"):
        scale = settings["scale"]
    center = Vector(((low[0] + high[0]) / 2, (low[1] + high[1]) / 2, low[2]))
    mesh.transform(Matrix.Scale(scale, 4) @ Matrix.Translation(-center))
    mesh.update()
    return [float(d * scale) for d in dims], longest


def decimated(obj, ratio, name):
    modifier = None
    if ratio < 0.999:
        modifier = obj.modifiers.new("dec", "DECIMATE")
        modifier.ratio = max(ratio, 0.002)
        modifier.use_collapse_triangulate = True
    bpy.context.view_layer.update()
    depsgraph = bpy.context.evaluated_depsgraph_get()
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph), preserve_all_data_layers=True, depsgraph=depsgraph)
    if modifier:
        obj.modifiers.remove(modifier)
    mesh.name = name
    copy = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(copy)
    return copy


def smooth(obj, angle=38):
    mesh = obj.data
    if mesh.has_custom_normals:
        with context_override(active_object=obj, object=obj, selected_objects=[obj], selected_editable_objects=[obj]):
            bpy.ops.mesh.customdata_custom_splitnormals_clear()
    mesh.polygons.foreach_set("use_smooth", np.ones(len(mesh.polygons), dtype=bool))
    mesh.set_sharp_from_angle(angle=math.radians(angle))
    mesh.update()


# ---------------------------------------------------------------- material resolving

def is_glass(material):
    if material is None or material.node_tree is None:
        return False
    output = material.node_tree.get_output_node("CYCLES") or material.node_tree.get_output_node("ALL")
    if output is None or not output.inputs["Surface"].is_linked:
        return False
    node = output.inputs["Surface"].links[0].from_node
    if node.bl_idname in ("ShaderNodeBsdfGlass", "ShaderNodeBsdfRefraction", "ShaderNodeBsdfTransparent"):
        return True
    if node.bl_idname == "ShaderNodeBsdfPrincipled":
        weight = node.inputs["Transmission Weight"]
        alpha = node.inputs["Alpha"]
        if not weight.is_linked and weight.default_value > 0.5:
            return True
        if not alpha.is_linked and alpha.default_value < 0.5:
            return True
    if node.bl_idname in ("ShaderNodeMixShader", "ShaderNodeAddShader"):
        kinds = {l.from_node.bl_idname for s in node.inputs for l in s.links}
        if kinds & {"ShaderNodeBsdfGlass", "ShaderNodeBsdfRefraction"} and not kinds & {"ShaderNodeBsdfPrincipled"}:
            return True
    return False


def constant(tree, value):
    if isinstance(value, (int, float)):
        node = tree.nodes.new("ShaderNodeValue")
        node.outputs[0].default_value = float(value)
    else:
        node = tree.nodes.new("ShaderNodeRGB")
        color = list(value)[:3] + [1.0]
        node.outputs[0].default_value = color
    return node.outputs[0]


def feed(tree, socket):
    if socket.is_linked:
        return socket.links[0].from_socket
    value = socket.default_value
    return constant(tree, value if isinstance(value, (int, float)) else tuple(value))


def multiply(tree, a, b):
    node = tree.nodes.new("ShaderNodeVectorMath")
    node.operation = "MULTIPLY"
    tree.links.new(a, node.inputs[0])
    tree.links.new(b, node.inputs[1])
    return node.outputs[0]


def mix(tree, factor, a, b):
    node = tree.nodes.new("ShaderNodeMix")
    node.data_type = "RGBA"
    tree.links.new(factor, node.inputs[0])
    tree.links.new(a, node.inputs[6])
    tree.links.new(b, node.inputs[7])
    return node.outputs[2]


def resolve(tree, node, channel, glass_dark):
    kind = node.bl_idname
    if kind == "NodeReroute":
        if node.inputs[0].is_linked:
            return resolve(tree, node.inputs[0].links[0].from_node, channel, glass_dark)
        kind = "NONE"
    if kind == "ShaderNodeBsdfPrincipled":
        if channel == "base":
            weight = node.inputs["Transmission Weight"]
            if not weight.is_linked and weight.default_value > 0.5 and glass_dark:
                return multiply(tree, feed(tree, node.inputs["Base Color"]), constant(tree, (0.10, 0.11, 0.12)))
            return feed(tree, node.inputs["Base Color"])
        if channel == "rough":
            return feed(tree, node.inputs["Roughness"])
        if channel == "metal":
            return feed(tree, node.inputs["Metallic"])
        if channel == "alpha":
            return feed(tree, node.inputs["Alpha"])
        if channel == "emit":
            strength = node.inputs["Emission Strength"]
            if not strength.is_linked and strength.default_value <= 0.001:
                return constant(tree, (0, 0, 0))
            amount = 1.0 if strength.is_linked else min(1.0, strength.default_value)
            return multiply(tree, feed(tree, node.inputs["Emission Color"]), constant(tree, (amount, amount, amount)))
    if kind in ("ShaderNodeMixShader", "ShaderNodeAddShader"):
        first, second = (1, 2) if kind == "ShaderNodeMixShader" else (0, 1)
        nodes = []
        for index in (first, second):
            socket = node.inputs[index]
            nodes.append(socket.links[0].from_node if socket.is_linked else None)
        nodes = [n if n is not None else None for n in nodes]
        present = [n for n in nodes if n is not None]
        if not present:
            return constant(tree, 0.0)
        if kind == "ShaderNodeAddShader":
            solid = [n for n in present if n.bl_idname != "ShaderNodeEmission"] or present
            if channel == "emit":
                glow = [n for n in present if n.bl_idname == "ShaderNodeEmission"] or present
                return resolve(tree, glow[0], channel, glass_dark)
            return resolve(tree, solid[0], channel, glass_dark)
        if channel in ("base", "rough", "metal", "emit"):
            clear = [n for n in present if n.bl_idname in ("ShaderNodeBsdfTransparent", "ShaderNodeBsdfTranslucent")]
            solid = [n for n in present if n not in clear]
            if clear and solid:
                return resolve(tree, solid[0], channel, glass_dark)
        if len(present) == 1:
            return resolve(tree, present[0], channel, glass_dark)
        factor = feed(tree, node.inputs[0])
        return mix(tree, factor, resolve(tree, nodes[0], channel, glass_dark), resolve(tree, nodes[1], channel, glass_dark))
    if kind == "ShaderNodeGroup" and node.node_tree:
        inner = node.node_tree
        if inner.users > 1:
            inner = inner.copy()
            node.node_tree = inner
        output = next((n for n in inner.nodes if n.bl_idname == "NodeGroupOutput" and n.is_active_output), None)
        if output:
            shader = next((s for s in output.inputs if s.type == "SHADER" and s.is_linked), None)
            if shader:
                found = resolve(inner, shader.links[0].from_node, channel, glass_dark)
                name = f"bake_{channel}"
                inner.interface.new_socket(name=name, in_out="OUTPUT", socket_type="NodeSocketColor")
                target = output.inputs[name]
                inner.links.new(found, target)
                return node.outputs[name]
    defaults = {"base": (0.35, 0.35, 0.35), "rough": 0.6, "metal": 0.0, "alpha": 1.0, "emit": (0.0, 0.0, 0.0)}
    if kind in ("ShaderNodeBsdfDiffuse", "ShaderNodeBsdfTranslucent", "ShaderNodeSubsurfaceScattering", "ShaderNodeBsdfSheen"):
        if channel == "base":
            return feed(tree, node.inputs["Color"])
        if channel == "rough":
            return constant(tree, 0.85)
    if kind in ("ShaderNodeBsdfAnisotropic", "ShaderNodeBsdfGlossy", "ShaderNodeBsdfMetallic"):
        if channel == "base":
            socket = node.inputs.get("Color") or node.inputs.get("Base Color")
            return feed(tree, socket) if socket else constant(tree, (0.6, 0.6, 0.6))
        if channel == "rough":
            return feed(tree, node.inputs["Roughness"])
        if channel == "metal":
            return constant(tree, 1.0)
    if kind in ("ShaderNodeBsdfGlass", "ShaderNodeBsdfRefraction"):
        if channel == "base":
            return multiply(tree, feed(tree, node.inputs["Color"]), constant(tree, (0.10, 0.11, 0.12)))
        if channel == "rough":
            return constant(tree, 0.08)
    if kind == "ShaderNodeBsdfTransparent" and channel == "alpha":
        return constant(tree, 0.0)
    if kind == "ShaderNodeEmission":
        if channel in ("base", "emit"):
            return feed(tree, node.inputs["Color"])
    return constant(tree, defaults[channel])


def surface_node(material):
    if material.node_tree is None:
        material.use_nodes = True
    tree = material.node_tree
    output = tree.get_output_node("CYCLES") or tree.get_output_node("ALL")
    if output is None:
        output = tree.nodes.new("ShaderNodeOutputMaterial")
    if output.inputs["Surface"].is_linked:
        return tree, output, output.inputs["Surface"].links[0].from_node
    shader = tree.nodes.new("ShaderNodeBsdfPrincipled")
    tree.links.new(shader.outputs[0], output.inputs["Surface"])
    return tree, output, shader


def has_channel(material, channel):
    """Does any shader in the material use alpha / emission?"""
    if material.node_tree is None:
        return False
    stack = [material.node_tree]
    while stack:
        tree = stack.pop()
        for node in tree.nodes:
            if node.bl_idname == "ShaderNodeGroup" and node.node_tree:
                stack.append(node.node_tree)
            if channel == "alpha":
                if node.bl_idname == "ShaderNodeBsdfPrincipled":
                    socket = node.inputs["Alpha"]
                    if socket.is_linked:
                        return True
                if node.bl_idname == "ShaderNodeBsdfTransparent":
                    return True
            else:
                if node.bl_idname == "ShaderNodeEmission":
                    return True
                if node.bl_idname == "ShaderNodeBsdfPrincipled":
                    strength = node.inputs["Emission Strength"]
                    color = node.inputs["Emission Color"]
                    lit = strength.is_linked or strength.default_value > 0.01
                    dark = not color.is_linked and max(color.default_value[:3]) < 0.01
                    if lit and not dark:
                        return True
    return False


# ---------------------------------------------------------------- baking

def bake_setup():
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.render.threads_mode = "FIXED"
    scene.render.threads = 11
    scene.cycles.use_denoising = False
    scene.cycles.use_adaptive_sampling = False
    scene.cycles.max_bounces = 1
    scene.render.bake.margin = 6
    scene.render.bake.margin_type = "EXTEND"
    scene.render.bake.use_clear = True


def bake(obj, image, kind, samples, high=None, reach=0.0):
    scene = bpy.context.scene
    scene.cycles.samples = samples
    for slot in obj.material_slots:
        tree = slot.material.node_tree
        node = tree.nodes.get("BAKE_TARGET")
        if node is None:
            node = tree.nodes.new("ShaderNodeTexImage")
            node.name = "BAKE_TARGET"
        node.image = image
        for other in tree.nodes:
            other.select = False
        node.select = True
        tree.nodes.active = node
    for other in bpy.context.view_layer.objects:
        other.select_set(False)
    obj.select_set(True)
    if high is not None:
        high.select_set(True)
    bpy.context.view_layer.objects.active = obj
    settings = scene.render.bake
    settings.use_selected_to_active = high is not None
    settings.cage_extrusion = reach
    settings.max_ray_distance = reach * 2.2
    settings.target = "IMAGE_TEXTURES"
    with context_override():
        bpy.ops.object.bake(type=kind)


def new_image(name, size, data):
    image = bpy.data.images.new(name, size, size, alpha=False, float_buffer=False, is_data=data)
    if data:
        image.colorspace_settings.name = "Non-Color"
    return image


def pixels(image):
    buffer = np.empty(image.size[0] * image.size[1] * 4, dtype=np.float32)
    image.pixels.foreach_get(buffer)
    return buffer.reshape(image.size[1], image.size[0], 4)


def save_image(image, path, fmt="PNG"):
    image.filepath_raw = str(path)
    image.file_format = fmt
    image.save()


def compact_materials(obj):
    """Drop unused slots and merge duplicates that carry the same settings."""
    mesh = obj.data
    index = np.empty(len(mesh.polygons), dtype=np.int32)
    mesh.polygons.foreach_get("material_index", index)
    slots = [s.material for s in obj.material_slots]
    if not slots:
        material = bpy.data.materials.new("plain")
        material.use_nodes = True
        mesh.materials.append(material)
        return
    index = np.clip(index, 0, len(slots) - 1)
    signatures = {}
    target = {}
    keep = []
    for slot in sorted(set(index.tolist())):
        material = slots[slot]
        if material is None:
            material = bpy.data.materials.new("plain")
            material.use_nodes = True
        signature = material.name
        tree = material.node_tree
        if tree and len(tree.links) <= 1:
            shader = next((n for n in tree.nodes if n.bl_idname == "ShaderNodeBsdfPrincipled"), None)
            if shader:
                values = []
                for name in ("Base Color", "Roughness", "Metallic", "Alpha", "Transmission Weight", "Emission Strength"):
                    value = shader.inputs[name].default_value
                    values.append(tuple(round(v, 2) for v in value) if hasattr(value, "__len__") else round(value, 2))
                signature = str(values)
        if signature not in signatures:
            signatures[signature] = len(keep)
            keep.append(material)
        target[slot] = signatures[signature]
    index = np.array([target[i] for i in index.tolist()], dtype=np.int32)
    mesh.materials.clear()
    for material in keep:
        mesh.materials.append(material)
    mesh.polygons.foreach_set("material_index", index)
    mesh.update()


def delete_faces(obj, slot_indices):
    import bmesh
    mesh = obj.data
    work = bmesh.new()
    work.from_mesh(mesh)
    doomed = [f for f in work.faces if f.material_index in slot_indices]
    if len(doomed) == len(work.faces):
        work.free()
        return False
    bmesh.ops.delete(work, geom=doomed, context="FACES")
    work.to_mesh(mesh)
    work.free()
    return True


def unwrap(obj):
    mesh = obj.data
    layer = mesh.uv_layers.new(name="BakeUV")
    mesh.uv_layers.active = layer
    for other in bpy.context.view_layer.objects:
        other.select_set(False)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    with context_override():
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(62), island_margin=0.0, area_weight=0.2, correct_aspect=True, scale_to_bounds=False)
        bpy.ops.uv.select_all(action="SELECT")
        bpy.ops.uv.average_islands_scale()
        bpy.ops.uv.pack_islands(rotate=True, margin_method="FRACTION", margin=0.0035, shape_method="AABB")
        bpy.ops.object.mode_set(mode="OBJECT")


def finish_material(obj, key, glass_slots):
    """Replace all sources with one atlas slot (plus an optional glass slot)."""
    mesh = obj.data
    index = np.empty(len(mesh.polygons), dtype=np.int32)
    mesh.polygons.foreach_get("material_index", index)
    flags = np.isin(index, list(glass_slots)).astype(np.int32) if glass_slots else np.zeros_like(index)
    mesh.materials.clear()
    main = bpy.data.materials.get("M_" + key) or bpy.data.materials.new("M_" + key)
    mesh.materials.append(main)
    if glass_slots:
        glass = bpy.data.materials.get("M_Cam") or bpy.data.materials.new("M_Cam")
        mesh.materials.append(glass)
    mesh.polygons.foreach_set("material_index", flags)
    mesh.update()


def copy_ph_textures(key, folder, size):
    """Poly Haven single-material model: reuse the authored maps (already AO/Rough/Metal packed)."""
    ident = PROPS[key][1]
    source_folder = W / "dl" / "models" / key
    document = json.loads((source_folder / f"{ident}.gltf").read_text(encoding="utf-8"))
    material = document["materials"][0]
    pbr = material.get("pbrMetallicRoughness", {})

    def uri(info):
        if not info:
            return None
        texture = document["textures"][info["index"]]
        return source_folder / document["images"][texture["source"]]["uri"]

    base = uri(pbr.get("baseColorTexture"))
    arm = uri(pbr.get("metallicRoughnessTexture"))
    normal = uri(material.get("normalTexture"))
    occlusion = uri(material.get("occlusionTexture"))
    if base is None:
        return None
    info = {"alpha": material.get("alphaMode", "OPAQUE") != "OPAQUE", "emission": False}
    image = bpy.data.images.load(str(base))
    if image.size[0] > size:
        image.scale(size, int(size * image.size[1] / image.size[0]))
    save_image(image, folder / f"{key}_B.png")
    if arm:
        packed = bpy.data.images.load(str(arm))
        packed.colorspace_settings.name = "Non-Color"
        if packed.size[0] > size:
            packed.scale(size, int(size * packed.size[1] / packed.size[0]))
        if occlusion is None or occlusion != arm:
            values = pixels(packed)
            values[..., 0] = 1.0
            packed.pixels.foreach_set(values.ravel())
        save_image(packed, folder / f"{key}_M.png")
    if normal:
        bump = bpy.data.images.load(str(normal))
        bump.colorspace_settings.name = "Non-Color"
        if bump.size[0] > size:
            bump.scale(size, int(size * bump.size[1] / bump.size[0]))
        save_image(bump, folder / f"{key}_N.png")
    return info


def export(objects, path):
    for other in bpy.context.view_layer.objects:
        other.select_set(False)
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    with context_override():
        bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, object_types={"MESH"}, axis_forward="-Z", axis_up="Y",
                                 apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True, use_mesh_modifiers=False,
                                 mesh_smooth_type="OFF", add_leaf_bones=False, bake_anim=False, path_mode="STRIP")


# ---------------------------------------------------------------- preview

def preview(objects, key, folder, dims, emission):
    scene = bpy.context.scene
    material = bpy.data.materials.new("preview")
    material.use_nodes = True
    tree = material.node_tree
    shader = next(n for n in tree.nodes if n.bl_idname == "ShaderNodeBsdfPrincipled")

    def tex(suffix, data):
        path = folder / f"{key}_{suffix}.png"
        if not path.exists():
            return None
        node = tree.nodes.new("ShaderNodeTexImage")
        node.image = bpy.data.images.load(str(path))
        if data:
            node.image.colorspace_settings.name = "Non-Color"
        return node

    base = tex("B", False)
    if base:
        tree.links.new(base.outputs[0], shader.inputs["Base Color"])
        tree.links.new(base.outputs[1], shader.inputs["Alpha"])
    mask = tex("M", True)
    if mask:
        split = tree.nodes.new("ShaderNodeSeparateColor")
        tree.links.new(mask.outputs[0], split.inputs[0])
        tree.links.new(split.outputs[1], shader.inputs["Roughness"])
        tree.links.new(split.outputs[2], shader.inputs["Metallic"])
    bump = tex("N", True)
    if bump:
        convert = tree.nodes.new("ShaderNodeNormalMap")
        tree.links.new(bump.outputs[0], convert.inputs["Color"])
        tree.links.new(convert.outputs[0], shader.inputs["Normal"])
    glow = tex("E", False) if emission else None
    if glow:
        tree.links.new(glow.outputs[0], shader.inputs["Emission Color"])
        shader.inputs["Emission Strength"].default_value = 1.5
    main = objects[0]
    originals = [s.material for s in main.material_slots]
    main.material_slots[0].material = material
    for obj in bpy.context.view_layer.objects:
        obj.hide_render = obj is not main
    size = max(dims)
    camera_data = bpy.data.cameras.new("cam")
    camera = bpy.data.objects.new("cam", camera_data)
    scene.collection.objects.link(camera)
    center = Vector((0, 0, dims[2] / 2))
    direction = Vector((0.55, -1.0, 0.42)).normalized()
    radius = Vector(dims).length / 2
    camera_data.lens = 60
    camera_data.clip_start = 0.001
    camera.location = center + direction * radius * 2.9
    camera.rotation_euler = (center - camera.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = camera
    lights = []
    for offset, energy in ((Vector((1.4, -1.6, 2.0)), 1.0), (Vector((-1.8, -0.8, 1.0)), 0.45), (Vector((0.4, 1.8, 1.6)), 0.6)):
        data = bpy.data.lights.new("key", "AREA")
        data.energy = energy * 90 * size * size
        data.size = size * 1.4
        light = bpy.data.objects.new("key", data)
        light.location = center + offset * size
        light.rotation_euler = (center - light.location).to_track_quat("-Z", "Y").to_euler()
        scene.collection.objects.link(light)
        lights.append(light)
    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    background = next(n for n in world.node_tree.nodes if n.bl_idname == "ShaderNodeBackground")
    background.inputs[0].default_value = (0.32, 0.34, 0.36, 1)
    background.inputs[1].default_value = 0.6
    scene.world = world
    scene.render.engine = "BLENDER_EEVEE"
    scene.eevee.taa_render_samples = 8
    scene.render.resolution_x = 300
    scene.render.resolution_y = 300
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"
    scene.render.image_settings.file_format = "JPEG"
    scene.render.filepath = str(PREVIEW / f"{key}.jpg")
    with context_override():
        bpy.ops.render.render(write_still=True)
    for slot, material_old in zip(main.material_slots, originals):
        slot.material = material_old
    for obj in [camera] + lights:
        bpy.data.objects.remove(obj, do_unlink=True)


# ---------------------------------------------------------------- one prop

def process(key):
    begin = time.time()
    source, ident, size, target, tex = PROPS[key]
    settings = OVERRIDE.get(key, {})
    folder = OUT / key
    folder.mkdir(parents=True, exist_ok=True)
    PREVIEW.mkdir(parents=True, exist_ok=True)
    wipe()
    objects = load_source(key)
    parts = gather(objects, target)
    if not parts:
        raise RuntimeError("no geometry")
    if "pick" in settings:
        parts = pick_cluster(parts, settings["pick"])
    source_obj = join(parts, key + "_src")
    compact_materials(source_obj)
    glass_mode = settings.get("glass", "remove")
    glass = [i for i, s in enumerate(source_obj.material_slots) if is_glass(s.material)]
    glass_slots = set()
    if glass and glass_mode == "remove":
        if delete_faces(source_obj, set(glass)):
            compact_materials(source_obj)
    elif glass and glass_mode == "keep":
        glass_slots = set(glass)
    dims, raw = normalise(source_obj, key)
    high_count = triangles(source_obj.data)
    ratio = min(1.0, target / high_count)
    low = decimated(source_obj, ratio, key + "_LOD0")
    materials = [s.material for s in low.material_slots]
    info = None
    textured = source == "ph" and len(materials) == 1
    if textured:
        info = copy_ph_textures(key, folder, tex)
        if info:
            low.data.uv_layers["SrcUV"].name = "UVMap"
            for layer in [l.name for l in low.data.uv_layers if l.name != "UVMap"]:
                low.data.uv_layers.remove(low.data.uv_layers[layer])
            smooth(low, 45)
    if info is None:
        smooth(low)
        unwrap(low)
        bake_setup()
        alpha = any(has_channel(m, "alpha") for i, m in enumerate(materials) if i not in glass_slots)
        emission = any(has_channel(m, "emit") for m in materials)
        bump = new_image(key + "_N", tex, True)
        detail = ratio < 0.5
        for material in materials:
            surface_node(material)
        bake(low, bump, "NORMAL", 4, high=source_obj if detail else None, reach=0.006 * max(dims))
        save_image(bump, folder / f"{key}_N.png")
        source_obj.hide_render = True
        plans = [("base", 6)] + ([("alpha", 4)] if alpha else []) + ([("emit", 4)] if emission else []) + [("mask", 10)]
        images = {}
        sockets = {}
        for material in materials:
            tree, output, shader = surface_node(material)
            channels = {name: resolve(tree, shader, name, True) for name in ("base", "rough", "metal", "alpha", "emit")}
            occlusion = tree.nodes.new("ShaderNodeAmbientOcclusion")
            occlusion.samples = 6
            occlusion.only_local = True
            occlusion.inputs["Distance"].default_value = 0.22 * max(dims)
            combine = tree.nodes.new("ShaderNodeCombineColor")
            tree.links.new(occlusion.outputs["AO"], combine.inputs[0])
            tree.links.new(channels["rough"], combine.inputs[1])
            tree.links.new(channels["metal"], combine.inputs[2])
            channels["mask"] = combine.outputs[0]
            glow = tree.nodes.new("ShaderNodeEmission")
            tree.links.new(glow.outputs[0], output.inputs["Surface"])
            sockets[material.name] = (tree, glow, channels)
        for name, samples in plans:
            for tree, glow, channels in sockets.values():
                tree.links.new(channels[name], glow.inputs["Color"])
            image = new_image(f"{key}_{name}", tex, name in ("mask", "alpha"))
            bake(low, image, "EMIT", samples)
            images[name] = image
        clip = False
        if alpha:
            values = pixels(images["base"])
            cover = pixels(images["alpha"])[..., 0]
            clip = float((cover < 0.4).mean()) > 0.01
            if clip:
                merged = bpy.data.images.new(key + "_BA", tex, tex, alpha=True)
                values[..., 3] = cover
                merged.pixels.foreach_set(values.ravel())
                merged.alpha_mode = "CHANNEL_PACKED"
                images["base"] = merged
        glowing = False
        if emission:
            glowing = float(pixels(images["emit"])[..., :3].max()) > 0.05
            if glowing:
                save_image(images["emit"], folder / f"{key}_E.png")
        save_image(images["base"], folder / f"{key}_B.png")
        save_image(images["mask"], folder / f"{key}_M.png")
        info = {"alpha": clip, "emission": glowing}
        for layer in [l.name for l in low.data.uv_layers if l.name != "BakeUV"]:
            low.data.uv_layers.remove(low.data.uv_layers[layer])
        low.data.uv_layers["BakeUV"].name = "UVMap"
    finish_material(low, key, glass_slots)
    for attribute in [a.name for a in low.data.color_attributes]:
        low.data.color_attributes.remove(low.data.color_attributes[attribute])
    bpy.data.objects.remove(source_obj, do_unlink=True)
    lods = [low]
    base_count = triangles(low.data)
    for level, share in enumerate((0.45, 0.18, 0.06), start=1):
        wanted = max(int(base_count * share), 24)
        if base_count < 260 and level > 1:
            break
        if wanted >= triangles(lods[-1].data) * 0.93:
            break
        lod = decimated(low, wanted / base_count, f"{key}_LOD{level}")
        smooth(lod, 55)
        lods.append(lod)
    export(lods, folder / f"{key}.fbx")
    preview(lods, key, folder, dims, info["emission"])
    record = {"key": key, "dims": [round(d, 3) for d in dims], "tris": [triangles(l.data) for l in lods], "src": high_count, "raw": round(raw, 3),
              "alpha": info["alpha"], "emission": info["emission"], "glass": bool(glass_slots), "baked": not textured or len(materials) > 1,
              "mats": len(materials), "sec": round(time.time() - begin, 1)}
    done = json.loads(DONE.read_text(encoding="utf-8")) if DONE.exists() else {}
    done[key] = record
    DONE.write_text(json.dumps(done, ensure_ascii=False, indent=1), encoding="utf-8")
    log("OK", json.dumps(record, ensure_ascii=False))


QUEUE = []


def step():
    if not QUEUE:
        log("FINISHED")
        wipe()
        return None
    key = QUEUE.pop(0)
    try:
        process(key)
    except Exception as error:
        log("FAIL", key, repr(error)[:300])
        log(traceback.format_exc()[-900:])
    return 0.05


def start(keys):
    QUEUE.clear()
    QUEUE.extend(keys)
    if not bpy.app.timers.is_registered(step):
        bpy.app.timers.register(step, first_interval=0.2)
    return len(QUEUE)
