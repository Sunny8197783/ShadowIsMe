"""무대를 조립해 게임 시점과 먼 시점으로 렌더합니다.
usage: blender -b theatre_kit.blend -P preview.py -- <작업 폴더>"""
import bpy, math, sys
from mathutils import Euler, Vector, Matrix
ART = sys.argv[-1]; sc = bpy.context.scene; O = bpy.data.objects
def put(n, x, y, z=0, rz=0, s=1):
    o = O[n].copy(); sc.collection.objects.link(o); o.matrix_world = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(rz), 4, 'Z') @ Matrix.Scale(s, 4); return o
base = [o for o in O if o.type == 'MESH']
keep = {'SM_Stage', 'SM_StageRings', 'SM_StageRock'}
for i in range(12):
    a = math.radians(90 - 30 * i + 0); put(f'SM_Numeral_{i:02d}', math.cos(a) * 5.4, math.sin(a) * 5.4, 0, math.degrees(a) - 90)
put('SM_ClockHub', 0, 0); put('SM_ClockHand_Minute', 0, 0, .06, -40); put('SM_ClockHand_Hour', 0, 0, .03, 60)
for k, d in enumerate((-60, -30, 0, 30, 60)): put('SM_Tier_A' if k % 2 else 'SM_Tier_B', 0, 0, 0, d)
put('SM_BellGate', 0, 10.4); put('SM_Bell', 0, 10.4, 4.0, 20)
for n, a in (('SM_Column_A', 128), ('SM_Column_B', 150), ('SM_Column_A', 52), ('SM_Column_C', 28), ('SM_Column_B', 5), ('SM_Column_C', 178)): put(n, math.cos(math.radians(a)) * 10.3, math.sin(math.radians(a)) * 10.3, 0, a)
put('SM_ColumnDrum', -7.6, 4.2, 0, 30); put('SM_Rubble', 7.2, 3.6); put('SM_Rubble', -4, 8.6); put('SM_Brazier', 3.9, 8.6); put('SM_Brazier', -3.9, 8.6)
put('SM_Drape_A', -4.9, 9.4, 4.6, 20); put('SM_FloatRock_A', 13.5, 3, 1); put('SM_FloatRock_B', -13.5, 1, 2.2); put('SM_EncoreBlade', 1.5, -3, 1, 0, 1.6)
for o in base:
    if o.name not in keep: o.hide_render = True
sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x, sc.render.resolution_y = 1280, 720
w = sc.world; w.use_nodes = True; bg = next(n for n in w.node_tree.nodes if n.type == 'BACKGROUND'); bg.inputs[0].default_value = (.10, .13, .22, 1); bg.inputs[1].default_value = .8
l = bpy.data.lights.new('sun', 'SUN'); l.energy = 3.2; l.color = (.75, .83, 1); l.angle = .02; lo = O.new('sun', l); lo.rotation_euler = Euler((math.radians(42), 0, math.radians(-40))); sc.collection.objects.link(lo)
c = bpy.data.cameras.new('c'); co = O.new('c', c); sc.collection.objects.link(co); sc.camera = co; c.lens_unit = 'FOV'
def shot(name, target, dist, pitch, yaw, fov):
    d = Vector((math.sin(math.radians(yaw)) * math.cos(math.radians(pitch)), math.cos(math.radians(yaw)) * math.cos(math.radians(pitch)), -math.sin(math.radians(pitch))))
    co.location = Vector(target) - d * dist; co.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler(); c.angle = math.radians(fov); sc.render.filepath = f'{ART}/blender/{name}.png'; bpy.ops.render.render(write_still=True)
shot('pv_game', (0, 1, 0), 17, 50, 0, 55); shot('pv_far', (0, 2, 0), 40, 34, 25, 45)
