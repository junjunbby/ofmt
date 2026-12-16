import json
import os
import sys
import traceback

import bpy
from mathutils import Vector


def bounds_for(objects):
    points = []
    for obj in objects:
        for corner in obj.bound_box:
            points.append(obj.matrix_world @ Vector(corner))
    if not points:
        return {"min": [0.0, 0.0, 0.0], "max": [0.0, 0.0, 0.0]}
    return {
        "min": [min(p.x for p in points), min(p.y for p in points), min(p.z for p in points)],
        "max": [max(p.x for p in points), max(p.y for p in points), max(p.z for p in points)],
    }


def main():
    argv = sys.argv[sys.argv.index("--") + 1:]
    if len(argv) < 2:
        raise RuntimeError("Expected FBX path and JSON output path.")

    fbx_path, output_path = argv[0], argv[1]
    if not os.path.isfile(fbx_path):
        raise RuntimeError("FBX file does not exist: " + fbx_path)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=fbx_path)

    meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    vertex_count = 0
    triangle_count = 0
    materials = set()
    for obj in meshes:
        obj.data.calc_loop_triangles()
        vertex_count += len(obj.data.vertices)
        triangle_count += len(obj.data.loop_triangles)
        for material in obj.data.materials:
            if material is not None:
                materials.add(material.name)

    warnings = []
    if not meshes:
        warnings.append("No mesh objects were found after re-import.")
    if triangle_count == 0:
        warnings.append("No triangles were found after re-import.")
    if not materials:
        warnings.append("No materials were found after re-import.")

    result = {
        "objectCount": len(bpy.context.scene.objects),
        "meshCount": len(meshes),
        "vertexCount": vertex_count,
        "triangleCount": triangle_count,
        "materialCount": len(materials),
        "bounds": bounds_for(meshes),
        "materialNames": sorted(materials),
        "warnings": warnings,
    }

    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    with open(output_path, "w", encoding="utf-8") as handle:
        json.dump(result, handle, indent=2)
    print("ONYXSTUDIO_INSPECT_OK", flush=True)


try:
    main()
except Exception:
    traceback.print_exc()
    sys.exit(1)
