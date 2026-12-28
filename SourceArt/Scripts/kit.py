"""무대 부품과 검을 만들어 fbx/와 theatre_kit.blend로 내보냅니다.
usage: blender -b -P kit.py -- <작업 폴더 (sculta/*.glb와 tex/*.png가 있는 곳)>"""
import bpy, bmesh, math, random, sys, os
from mathutils import Vector, Matrix, noise
ART = sys.argv[sys.argv.index('--') + 1]
OUT = ART + '/fbx'
for folder in (OUT, ART + '/blender'): os.makedirs(folder, exist_ok=True)
R_STAGE = 11.5
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
MATS = {}
PREVIEW = {'stone': (.30, .33, .42, 0), 'wall': (.27, .30, .38, 0), 'bronze': (.45, .30, .14, 0), 'neon_blue': (.1, .6, 1, 6), 'neon_violet': (.6, .2, 1, 6),
           'drape': (.30, .03, .05, 0), 'steel': (.2, .18, .22, 0), 'gold': (.8, .5, .18, 0), 'leather': (.2, .03, .04, 0), 'glow': (1, .4, .1, 6), 'rock': (.16, .18, .24, 0)}

def mat(name):
    if name not in MATS:
        m = bpy.data.materials.new('M_' + name); m.use_nodes = True
        b = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        r, g, bl, e = PREVIEW[name]
        b.inputs['Base Color'].default_value = (r, g, bl, 1); b.inputs['Roughness'].default_value = .7
        if e: b.inputs['Emission Color'].default_value = (r, g, bl, 1); b.inputs['Emission Strength'].default_value = e
        else:
            c = m.node_tree.nodes.new('ShaderNodeVertexColor'); c.layer_name = 'Color'
            mix = m.node_tree.nodes.new('ShaderNodeVectorMath'); mix.operation = 'MULTIPLY'; mix.inputs[1].default_value = (r, g, bl)
            m.node_tree.links.new(c.outputs['Color'], mix.inputs[0]); m.node_tree.links.new(mix.outputs[0], b.inputs['Base Color'])
        MATS[name] = m
    return MATS[name]

class Builder:
    """Collects closed pieces; every piece keeps its own tint and UV offset."""
    def __init__(self): self.v, self.f, self.m, self.t, self.names = [], [], [], [], []
    def add(self, bm, material, tint=1.0):
        if material not in self.names: self.names.append(material)
        k = self.names.index(material); o = len(self.v); bm.verts.ensure_lookup_table(); bm.verts.index_update()
        self.v += [tuple(v.co) for v in bm.verts]
        off = (random.random(), random.random())
        for f in bm.faces:
            self.f.append([o + v.index for v in f.verts]); self.m.append(k); self.t.append((tint, off))
        bm.free()
    def build(self, name, uv=0.4, smooth=False):
        me = bpy.data.meshes.new(name); me.from_pydata(self.v, [], self.f)
        for n in self.names: me.materials.append(mat(n))
        me.polygons.foreach_set('material_index', self.m); me.update()
        ob = bpy.data.objects.new(name, me); scene.collection.objects.link(ob)
        finish(ob, self.t, uv, smooth); return ob

def finish(ob, tints, uv, smooth, angle=34):
    me = ob.data
    layer = me.uv_layers.new(name='UVMap').data
    col = me.color_attributes.new('Color', 'BYTE_COLOR', 'CORNER').data
    for p in me.polygons:
        n = p.normal; a = max(range(3), key=lambda i: abs(n[i])); t, off = tints[p.index] if tints else (1.0, (0, 0))
        for li in p.loop_indices:
            c = me.vertices[me.loops[li].vertex_index].co
            u = (c.y, c.z) if a == 0 else ((c.x, c.z) if a == 1 else (c.x, c.y))
            layer[li].uv = (u[0] * uv + off[0], u[1] * uv + off[1]); col[li].color = (t, t, t, 1)
    if smooth:
        me.shade_smooth(); me.set_sharp_from_angle(angle=math.radians(angle))
    else: me.shade_flat()

def bevel(bm, w, seg=1):
    es = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > .5]
    if es: bmesh.ops.bevel(bm, geom=es, offset=w, segments=seg, affect='EDGES', profile=.6, clamp_overlap=True)

def prism(pts, z0, z1):
    bm = bmesh.new(); lo = [bm.verts.new((x, y, z0)) for x, y in pts]; hi = [bm.verts.new((x, y, z1)) for x, y in pts]
    bm.faces.new(hi); bm.faces.new(lo[::-1]); n = len(pts)
    for i in range(n): bm.faces.new((lo[i], lo[(i + 1) % n], hi[(i + 1) % n], hi[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); return bm

def arc(r0, r1, a0, a1, gap):
    n = max(2, int((a1 - a0) * r1 / .7)); g0, g1 = gap / max(r0, .3), gap / r1
    out = [(math.cos(a0 + g1 + (a1 - a0 - 2 * g1) * i / n) * (r1 - gap), math.sin(a0 + g1 + (a1 - a0 - 2 * g1) * i / n) * (r1 - gap)) for i in range(n + 1)]
    inn = [(math.cos(a0 + g0 + (a1 - a0 - 2 * g0) * i / n) * (r0 + gap), math.sin(a0 + g0 + (a1 - a0 - 2 * g0) * i / n) * (r0 + gap)) for i in range(n + 1)]
    return out + inn[::-1]

def cut(bm, co, no):
    r = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=co, plane_no=no, clear_outer=True)
    es = [e for e in r['geom_cut'] if isinstance(e, bmesh.types.BMEdge)]
    if es: bmesh.ops.holes_fill(bm, edges=es)
    return bm

def chip(bm, center, count, size, rng):
    """Knock flat chips off random corners of a convex piece."""
    vs = [v.co.copy() for v in bm.verts]
    for _ in range(count):
        v = rng.choice(vs); d = (v - center); 
        if d.length < 1e-4: continue
        d.normalize(); d = (d + Vector((rng.uniform(-.5, .5), rng.uniform(-.5, .5), rng.uniform(-.2, .5)))).normalized()
        cut(bm, v - d * rng.uniform(.3, 1) * size, d)
    return bm

def stone(b, pts, z0, z1, rng, material='stone', crack=.25, chips=2, lift=.018, bev=.022):
    c = Vector((sum(p[0] for p in pts) / len(pts), sum(p[1] for p in pts) / len(pts), z1))
    parts = [prism(pts, z0, z1)]
    if rng.random() < crack:
        d = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-.15, .15))).normalized(); s = .012
        parts = [cut(prism(pts, z0, z1), c - d * s, d), cut(prism(pts, z0, z1), c + d * s, -d)]
    tint = rng.uniform(.72, 1.08)
    for bm in parts:
        if not bm.faces: bm.free(); continue
        chip(bm, c - Vector((0, 0, .3)), rng.randint(0, chips), .09, rng)
        m = Matrix.Translation(c + Vector((0, 0, rng.uniform(-lift, lift * .4)))) @ Matrix.Rotation(rng.uniform(-.008, .008), 4, 'X') @ Matrix.Rotation(rng.uniform(-.008, .008), 4, 'Y') @ Matrix.Translation(-c)
        bm.transform(m); bevel(bm, bev); b.add(bm, material, tint * rng.uniform(.93, 1.05))

def bar(x0, y0, x1, y1, w):
    d = Vector((x1 - x0, y1 - y0)).normalized() * w / 2; n = Vector((-d.y, d.x))
    return [(x0 - n.x, y0 - n.y), (x1 - n.x, y1 - n.y), (x1 + n.x, y1 + n.y), (x0 + n.x, y0 + n.y)]

NUM = ['XII', 'I', 'II', 'III', 'IV', 'V', 'VI', 'VII', 'VIII', 'IX', 'X', 'XI']
def numeral(txt, h=.86):
    W = {'I': .2, 'V': .56, 'X': .56}; tot = sum(W[c] for c in txt); x = -tot / 2; bars = []
    for c in txt:
        w = W[c]; l, r = x + .05, x + w - .05; m = (l + r) / 2
        if c == 'I': bars.append(bar(m, -h / 2, m, h / 2, .085))
        if c == 'V': bars += [bar(l + .02, h / 2, m, -h / 2, .085), bar(r - .02, h / 2, m, -h / 2, .05)]
        if c == 'X': bars += [bar(l + .02, h / 2, r - .02, -h / 2, .085), bar(r - .02, h / 2, l + .02, -h / 2, .05)]
        x += w
    bars += [bar(-tot / 2, h / 2, tot / 2, h / 2, .05), bar(-tot / 2, -h / 2, tot / 2, -h / 2, .05)]
    return bars

# ---------- stage
rng = random.Random(7); random.seed(7)
b = Builder(); D = -.55
RINGS = [(1.15, 2.55, 9), (2.55, 4.15, 14), (4.45, 6.35, 24), (6.65, 8.35, 28), (8.35, 9.95, 34), (9.95, R_STAGE, 38)]
for k, (r0, r1, n) in enumerate(RINGS):
    ph = rng.uniform(0, 1) if k != 2 else -.5
    for i in range(n):
        a0 = (i + ph) * 2 * math.pi / n; a1 = a0 + 2 * math.pi / n
        if k == 5 and rng.random() < .16: continue
        rr = r1 + (rng.uniform(-.55, .35) if k == 5 else 0)
        stone(b, arc(r0, rr, a0, a1, .022), D, 0, rng, crack=.12 if k == 2 else .3, chips=5 if k == 5 else 2)
for r0, r1 in ((4.15, 4.45), (6.35, 6.65)):   # sunken channels that hold the light rings
    for i in range(24): b.add(prism(arc(r0, r1, i * math.pi / 12, (i + 1) * math.pi / 12, .004), D, -.07), 'stone', .55)
stage = b.build('SM_Stage')
b = Builder()
for i in range(48): b.add(prism(arc(4.25, 4.33, i * math.pi / 24, (i + 1) * math.pi / 24, 0), -.075, -.035), 'neon_blue')
for i in range(48): b.add(prism(arc(6.46, 6.54, i * math.pi / 24, (i + 1) * math.pi / 24, 0), -.075, -.035), 'neon_violet')
rings = b.build('SM_StageRings')
numerals = []
for i, t in enumerate(NUM):
    b = Builder()
    for p in numeral(t): b.add(prism(p, .004, .022), 'neon_blue')
    ob = b.build(f'SM_Numeral_{i:02d}'); numerals.append(ob)

# ---------- floating rock under the stage
bm = bmesh.new(); seg, lay = 56, 11
grid = []
for j in range(lay + 1):
    t = j / lay; r = (R_STAGE - .35) * (1 - t ** 1.7) * (1 - .12 * math.sin(t * 9)) + .25; row = []
    for i in range(seg):
        a = i * 2 * math.pi / seg; p = Vector((math.cos(a) * r, math.sin(a) * r, -.35 - 7.5 * t))
        n = noise.noise(p * .55) * 1.25 + noise.noise(p * 1.7) * .4; k = 0 if j == 0 else 1
        row.append(bm.verts.new((p.x * (1 + n * .16 * k), p.y * (1 + n * .16 * k), p.z + n * .8 * k)))
    grid.append(row)
for j in range(lay):
    for i in range(seg): bm.faces.new((grid[j][i], grid[j + 1][i], grid[j + 1][(i + 1) % seg], grid[j][(i + 1) % seg]))
bm.faces.new(grid[0][::-1]); bm.faces.new(grid[-1]); bmesh.ops.triangulate(bm, faces=bm.faces); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
b = Builder(); b.add(bm, 'rock'); under = b.build('SM_StageRock', uv=.22)

# ---------- audience tiers (one 30 degree wedge, inner radius measured from the stage centre)
def tiers(name, seed):
    rng = random.Random(seed); b = Builder()
    for s in range(5):
        r0 = 12.5 + s * .95; n = 5 + s // 2
        for i in range(n):
            if rng.random() < .05 + .05 * s: continue
            a0 = math.radians(75 + 30 * i / n); a1 = math.radians(75 + 30 * (i + 1) / n)
            stone(b, arc(r0, r0 + 1.0, a0, a1, .018), -1.0 + s * .1, .42 + s * .48, rng, 'wall' if s % 2 else 'stone', crack=.3, chips=6, lift=.03, bev=.03)
    return b.build(name)
tier_a, tier_b = tiers('SM_Tier_A', 21), tiers('SM_Tier_B', 33)

# ---------- bell gate
rng = random.Random(5); b = Builder()
def block(x0, x1, y0, y1, z0, z1, m='wall', ch=4): stone(b, [(x0, y0), (x1, y0), (x1, y1), (x0, y1)], z0, z1, rng, m, crack=.2, chips=ch, lift=.0, bev=.035)
for sx in (-1, 1):
    x = sx * 2.55
    block(x - .95, x + .95, -.85, .85, 0, .45, 'stone')
    for k in range(6):
        w = .70 + rng.uniform(-.03, .03)
        if k % 2: block(x - w, x + w, -.62, .62, .45 + k * .62, .45 + (k + 1) * .62)
        else: block(x - w, x - .02, -.62, .62, .45 + k * .62, .45 + (k + 1) * .62); block(x + .02, x + w, -.62, .62, .45 + k * .62, .45 + (k + 1) * .62)
    block(x - .92, x + .92, -.8, .8, 4.17, 4.52, 'stone')
N = 13
for i in range(N):
    if i in (9,): continue
    a0, a1 = math.pi * i / N, math.pi * (i + 1) / N; key = i == N // 2; ro = 3.25 + (.28 if key else 0)
    bm = prism(arc(1.88, ro, a0, a1, .012), -.62 - (.1 if key else 0), .62 + (.1 if key else 0))
    c = Vector((math.cos((a0 + a1) / 2) * 2.55, math.sin((a0 + a1) / 2) * 2.55, 0)); chip(bm, c, rng.randint(0, 3), .12, rng)
    bm.transform(Matrix.Translation((0, 0, 4.52)) @ Matrix.Rotation(math.pi / 2, 4, 'X')); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bevel(bm, .035); b.add(bm, 'stone' if key else 'wall', rng.uniform(.75, 1.05))
gate = b.build('SM_BellGate')

# ---------- drapes
def drape(name, w, h, seed):
    rng = random.Random(seed); nx, nz = 26, 18; bm = bmesh.new(); g = []
    for j in range(nz + 1):
        t = j / nz; row = []
        for i in range(nx + 1):
            u = i / nx; pinch = 1 - .16 * math.sin(t * math.pi) - .10 * t; hem = (noise.noise(Vector((u * 7, seed, 0))) * .9 - .25) * t ** 4
            row.append(bm.verts.new(((u - .5) * w * pinch, math.sin(u * 21 + noise.noise(Vector((u * 3, t * 2, seed))) * 2) * (.05 + .10 * t) + .10 * noise.noise(Vector((u * 2, t * 3, seed + 9))), -h * t + hem)))
        g.append(row)
    for j in range(nz):
        for i in range(nx):
            if j > nz * .55 and noise.noise(Vector((i * .35, j * .22, seed * 3.1))) > .34: continue
            bm.faces.new((g[j][i], g[j + 1][i], g[j + 1][i + 1], g[j][i + 1]))
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
    b = Builder(); b.add(bm, 'drape'); ob = b.build(name, uv=.5, smooth=True); return ob
drape_a, drape_b = drape('SM_Drape_A', 1.9, 3.6, 2), drape('SM_Drape_B', 1.5, 2.7, 5)

# ---------- rocks and rubble
def rock(name, size, cuts, seed, material='rock', sq=(1, 1, .8)):
    rng = random.Random(seed); bm = bmesh.new(); bmesh.ops.create_icosphere(bm, subdivisions=2, radius=size)
    bmesh.ops.transform(bm, matrix=Matrix.Diagonal((*sq, 1)), verts=bm.verts)
    for _ in range(cuts):
        d = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))).normalized(); cut(bm, d * size * rng.uniform(.55, .82), d)
    bmesh.ops.dissolve_limit(bm, angle_limit=.09, verts=bm.verts, edges=bm.edges); bevel(bm, size * .035)
    b = Builder(); b.add(bm, material, rng.uniform(.8, 1.05)); return b.build(name)
rocks = [rock('SM_FloatRock_A', 1.1, 15, 1, sq=(1, .8, 1.25)), rock('SM_FloatRock_B', .75, 13, 2, sq=(1.2, .8, .8)), rock('SM_FloatRock_C', .42, 11, 3)]
rng = random.Random(77); b = Builder()
for _ in range(16):
    s = rng.uniform(.06, .24); a = rng.uniform(0, 6.283); r = rng.uniform(0, 1.0); bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1)
    bm.transform(Matrix.Diagonal((s * rng.uniform(.8, 1.7), s, s * rng.uniform(.6, 1), 1))); chip(bm, Vector((0, 0, 0)), 4, s * .4, rng)
    bm.transform(Matrix.Translation((math.cos(a) * r, math.sin(a) * r, s * .32)) @ Matrix.Rotation(rng.uniform(0, 6.28), 4, 'Z') @ Matrix.Rotation(rng.uniform(-.5, .5), 4, 'X')); bevel(bm, s * .06); b.add(bm, 'stone', rng.uniform(.75, 1.05))
rubble = b.build('SM_Rubble')

# ---------- Sculta props
def sculta(path, offsets, names, uv=.4, scale=None, smooth=True, angle=30):
    before = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=path); res = {}
    for ob in [o for o in bpy.data.objects if o not in before]:
        if ob.type != 'MESH': continue
        ob.data.transform(ob.matrix_world); ob.parent = None; ob.matrix_world = Matrix(); key = ob.name.split('.')[0]
        if key not in names: continue
        new, m = names[key]; ob.name = new; ob.data.name = new; ob.data.transform(Matrix.Translation((-offsets.get(key, 0), 0, 0)))
        if scale: ob.data.transform(Matrix.Diagonal((*scale, 1)))
        bm = bmesh.new(); bm.from_mesh(ob.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(ob.data); bm.free()
        while ob.data.uv_layers: ob.data.uv_layers.remove(ob.data.uv_layers[0])
        while ob.data.color_attributes: ob.data.color_attributes.remove(ob.data.color_attributes[0])
        ob.data.materials.clear(); ob.data.materials.append(mat(m)); finish(ob, None, uv, smooth, angle); res[new] = ob
    for o in [o for o in bpy.data.objects if o not in before and o.type != 'MESH']: bpy.data.objects.remove(o)
    return res
cols = sculta(ART + '/sculta/column.glb', {'column_b': 4, 'column_c': 8, 'drum': 12}, {'column_a': ('SM_Column_A', 'stone'), 'column_b': ('SM_Column_B', 'stone'), 'column_c': ('SM_Column_C', 'stone'), 'drum': ('SM_ColumnDrum', 'stone')})
br = sculta(ART + '/sculta/bronze.glb', {'bell': 3, 'hand_minute': 6, 'hand_hour': 8, 'hub': 10}, {'brazier': ('SM_Brazier', 'bronze'), 'bell': ('SM_Bell', 'bronze'), 'hand_minute': ('SM_ClockHand_Minute', 'bronze'), 'hand_hour': ('SM_ClockHand_Hour', 'bronze'), 'hub': ('SM_ClockHub', 'bronze')}, uv=.9)
bl = sculta(ART + '/sculta/blade.glb', {}, {'steel': ('b_steel', 'steel'), 'glow': ('b_glow', 'glow'), 'gold': ('b_gold', 'gold'), 'grip': ('b_grip', 'leather')}, uv=2, scale=(1.75, 1.7, 1.12), angle=40)
bpy.ops.object.select_all(action='DESELECT')
for o in bl.values(): o.select_set(True)
bpy.context.view_layer.objects.active = bl['b_steel']; bpy.ops.object.join(); blade = bpy.context.active_object; blade.name = blade.data.name = 'SM_EncoreBlade'

# ---------- bake ambient occlusion into the vertex tint
assets = [stage, rings, under, tier_a, tier_b, gate, drape_a, drape_b, rubble, *rocks, *numerals, *cols.values(), *br.values(), blade]
scene.render.engine = 'CYCLES'; scene.cycles.samples = 24; scene.cycles.device = 'CPU'
w = bpy.data.worlds.new('w'); scene.world = w; w.light_settings.distance = 1.2
scene.render.bake.target = 'VERTEX_COLORS'
import numpy as np
def ao(ob, extra=()):
    me = ob.data; n = len(me.loops); tint = np.empty(n * 4, 'f'); me.color_attributes['Color'].data.foreach_get('color', tint)
    a = me.color_attributes.new('AO', 'FLOAT_COLOR', 'CORNER'); me.color_attributes.active_color = a
    for o in assets: o.hide_render = o is not ob and o not in extra
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.bake(type='AO'); v = np.empty(n * 4, 'f'); me.color_attributes['AO'].data.foreach_get('color', v)
    g = np.clip(v.reshape(-1, 4)[:, :1], 0, 1); out = tint.reshape(-1, 4); out[:, :3] *= (.22 + .78 * g ** 1.2); out[:, :3] = np.clip(out[:, :3], 0, 1)
    me.color_attributes['Color'].data.foreach_set('color', out.ravel()); me.color_attributes.remove(me.color_attributes['AO']); me.color_attributes.active_color = me.color_attributes['Color']
for ob in assets:
    if ob.name.startswith(('SM_Numeral', 'SM_StageRings', 'SM_EncoreBlade', 'SM_Drape')): continue
    ao(ob)
for o in assets: o.hide_render = False
tot = 0
for ob in assets:
    bpy.ops.object.select_all(action='DESELECT'); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.export_scene.fbx(filepath=f'{OUT}/{ob.name}.fbx', use_selection=True, apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True, axis_forward='-Z', axis_up='Y',
        object_types={'MESH'}, use_triangles=True, mesh_smooth_type='OFF', use_tspace=False, colors_type='LINEAR', add_leaf_bones=False, bake_anim=False)
    ob.data.calc_loop_triangles(); t = len(ob.data.loop_triangles); tot += t
    print('KIT', ob.name, t, 'tris', [round(x, 2) for x in ob.dimensions], [m.name for m in ob.data.materials])
print('KIT total', tot)
bpy.ops.wm.save_as_mainfile(filepath=ART + '/blender/theatre_kit.blend')
