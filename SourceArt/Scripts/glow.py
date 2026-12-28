"""콘셉트 그림의 초록 균열 빛을 적 모델에 투영해 UV에 굽습니다.
작업 폴더에는 concept/(SourceArt/Concept의 enemy_a, enemy_back과 각각의 _mask.png)와 결과를 넣을 tex/가 있어야 합니다.
usage: blender -b -P glow.py -- <작업 폴더> <적 모델.glb>"""
# Projects the green glow of the front/back concept pictures onto the sentinel and bakes it into its UVs.
import bpy, sys
from mathutils import Vector
import numpy as np
S, glb = sys.argv[-2:]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=glb); sc = bpy.context.scene
ob = next(o for o in bpy.data.objects if o.type == 'MESH' and o.vertex_groups)
for m in list(ob.modifiers): ob.modifiers.remove(m)
ob.parent = None
co = np.empty(len(ob.data.vertices) * 3, 'f'); ob.data.vertices.foreach_get('co', co); co = co.reshape(-1, 3) @ np.array(ob.matrix_world.to_3x3()).T
lo, hi = co.min(0), co.max(0); print('GLOW bounds', lo, hi)
def mask(path):
    im = bpy.data.images.load(path); w, h = im.size; a = np.empty(w * h * 4, 'f'); im.pixels.foreach_get(a); a = a.reshape(h, w, 4)[..., :3]
    bg = a[:20, :20].reshape(-1, 3).mean(0); fg = np.abs(a - bg).sum(2) > .16
    ys, xs = np.where(fg); x0, x1 = np.percentile(xs, .05), np.percentile(xs, 99.95); y0, y1 = np.percentile(ys, .05), np.percentile(ys, 99.95)
    g = a[:1, :1, 0]; o = bpy.data.images.load(path.replace('.png', '_mask.png')); o.colorspace_settings.name = 'Non-Color'
    print('GLOW mask', path[-14:], round(float(g.mean()), 4), x0 / w, x1 / w, y0 / h, y1 / h); return o, (x0 / w, x1 / w, y0 / h, y1 / h)
f, fb = mask(S + '/concept/enemy_a.png'); b, bb = mask(S + '/concept/enemy_back.png')
m = bpy.data.materials.new('bake'); m.use_nodes = True; N, L = m.node_tree.nodes, m.node_tree.links; N.clear()
geo = N.new('ShaderNodeNewGeometry'); sp = N.new('ShaderNodeSeparateXYZ'); L.new(geo.outputs['Position'], sp.inputs[0])
def lin(sock, a, b, c, d):
    r = N.new('ShaderNodeMapRange'); r.clamp = False
    for i, v in zip((1, 2, 3, 4), (a, b, c, d)): r.inputs[i].default_value = float(v)
    L.new(sock, r.inputs[0]); return r.outputs[0]
def proj(img, bd, flip):
    c = N.new('ShaderNodeCombineXYZ'); L.new(lin(sp.outputs[0], *((hi[0], lo[0]) if flip else (lo[0], hi[0])), bd[0], bd[1]), c.inputs[0]); L.new(lin(sp.outputs[2], lo[2], hi[2], bd[2], bd[3]), c.inputs[1])
    t = N.new('ShaderNodeTexImage'); t.image = img; t.extension = 'CLIP'; L.new(c.outputs[0], t.inputs[0]); return t.outputs[0]
sn = N.new('ShaderNodeSeparateXYZ'); L.new(geo.outputs['Normal'], sn.inputs[0]); side = lin(sn.outputs[1], -.02, .02, 0, 1)
mx = N.new('ShaderNodeMix'); mx.data_type = 'RGBA'; mx.clamp_factor = True; L.new(side, mx.inputs[0]); L.new(proj(f, fb, False), mx.inputs[6]); L.new(proj(b, bb, True), mx.inputs[7])
em = N.new('ShaderNodeEmission'); L.new(mx.outputs[2], em.inputs[0]); out = N.new('ShaderNodeOutputMaterial'); L.new(em.outputs[0], out.inputs[0])
img = bpy.data.images.new('T_BellSentinel_E', 1024, 1024); img.colorspace_settings.name = 'Non-Color'; ti = N.new('ShaderNodeTexImage'); ti.image = img; N.active = ti
ob.data.materials.clear(); ob.data.materials.append(m)
sc.render.engine = 'CYCLES'; sc.cycles.samples = 4; sc.cycles.device = 'CPU'; bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
sc.render.bake.margin = 4; bpy.ops.object.bake(type='EMIT'); img.filepath_raw = S + '/tex/T_BellSentinel_E.png'; img.file_format = 'PNG'; img.save()
a = np.empty(1024 * 1024 * 4, 'f'); img.pixels.foreach_get(a); print('GLOW coverage', float((a.reshape(-1, 4)[:, 0] > .3).mean()))
