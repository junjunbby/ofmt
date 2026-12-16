import json
import os
import sys
import traceback

import bpy
from mathutils import Vector


def world_bounds(objects):
    xs = []
    ys = []
    zs = []
    for obj in objects:
        for corner in obj.bound_box:
            point = obj.matrix_world @ Vector(corner)
            xs.append(point.x)
            ys.append(point.y)
            zs.append(point.z)
    if not xs:
        return {"min": [0.0, 0.0, 0.0], "max": [0.0, 0.0, 0.0]}
    return {"min": [min(xs), min(ys), min(zs)], "max": [max(xs), max(ys), max(zs)]}


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    if len(argv) < 3:
        raise RuntimeError("Expected source, output and scale arguments.")

    source, output, scale_text = argv[0], argv[1], argv[2]
    scale = float(scale_text)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    extension = os.path.splitext(source)[1].lower()
    if extension == ".obj":
        print("ONYXSTUDIO_STAGE importing OBJ", flush=True)
        bpy.ops.wm.obj_import(
            filepath=source,
            forward_axis="NEGATIVE_Z",
            up_axis="Y",
        )
    elif extension == ".fbx":
        print("ONYXSTUDIO_STAGE importing FBX", flush=True)
        bpy.ops.import_scene.fbx(filepath=source)
    else:
        raise RuntimeError("Unsupported Blender import format: " + extension)

    meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    if not meshes:
        raise RuntimeError("Blender imported no mesh objects.")

    for obj in bpy.context.selected_objects:
        obj.select_set(False)
    for obj in meshes:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]

    triangle_count = 0
    for obj in meshes:
        obj.data.calc_loop_triangles()
        triangle_count += len(obj.data.loop_triangles)

    before = world_bounds(meshes)
    print("ONYXSTUDIO_STAGE exporting FBX", flush=True)
    bpy.ops.export_scene.fbx(
        filepath=output,
        use_selection=True,
        object_types={"MESH"},
        use_mesh_modifiers=True,
        global_scale=scale,
        apply_scale_options="FBX_SCALE_NONE",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
    )

    if not os.path.isfile(output) or os.path.getsize(output) == 0:
        raise RuntimeError("FBX output file is missing or empty.")

    print("ONYXSTUDIO_EXPORT_OK " + json.dumps({
        "objectCount": len(meshes),
        "triangleCount": triangle_count,
        "boundsBefore": before,
        "outputBytes": os.path.getsize(output),
    }), flush=True)


try:
    main()
except Exception:
    traceback.print_exc()
    sys.exit(1)
