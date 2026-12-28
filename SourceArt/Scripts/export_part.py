"""열어 둔 .blend에서 이름을 준 무대 부품만 Unity에 맞는 설정으로 내보냅니다.
usage: blender -b theatre_kit.blend -P export_part.py -- <FBX를 넣을 폴더> <부품 이름> [부품 이름 ...]"""
import os
import sys

import bpy

folder, *names = sys.argv[sys.argv.index('--') + 1:]
missing = [name for name in names if name not in bpy.data.objects]
if missing or not names:
    sys.exit(f"부품을 찾을 수 없습니다: {', '.join(missing) or '이름을 하나 이상 적어 주세요'}")

for name in names:
    part = bpy.data.objects[name]
    location = part.location.copy()
    part.location = (0, 0, 0)
    bpy.ops.object.select_all(action='DESELECT')
    part.hide_set(False)
    part.select_set(True)
    bpy.context.view_layer.objects.active = part
    path = os.path.join(os.path.abspath(folder), name + '.fbx')
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'MESH'},
        apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, axis_forward='-Z', axis_up='Y',
        use_triangles=True, mesh_smooth_type='OFF', use_tspace=False, colors_type='LINEAR',
        add_leaf_bones=False, bake_anim=False)
    part.location = location
    print('내보냄:', name)
