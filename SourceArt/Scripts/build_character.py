"""생성된 캐릭터와 모션 클립을 하나의 Unity용 FBX로 묶습니다.
usage: blender -b -P build_character.py -- <hero|enemy> <clips folder> <kit.blend> <out folder>
클립마다 (원본 프레임 → 게임 시각) 대응점을 두고 다시 표본화하므로, 타격 자세가 판정 시각과 정확히 겹칩니다."""
import bpy, sys, glob, math, os
import numpy as np
from mathutils import Matrix, Vector, Quaternion

kind, clip_dir, kit, out = sys.argv[-4:]
FPS = 60
# 이름: (원본, [(원본 프레임, 게임 시각)], 반복 여부)
HERO = {
    'A_Idle': ('Combat_Stance', [(0, 0), (40, 1.67)], True),
    'A_Run': ('RunFast', [(0, 0), (11, .47)], True),
    'A_Dash': ('RunFast', [(2, 0), (4, .08), (5, .3)], False),
    'A_Guard': ('Sword_Parry', [(0, 0), (44, 1.83)], True),
    'A_Attack1': ('Left_Slash', [(8, 0), (13, .06), (24, .16), (38, .42)], False),
    'A_Attack2': ('Right_Hand_Sword_Slash', [(5, 0), (9, .06), (16, .16), (28, .42)], False),
    'A_Attack3': ('Charged_Slash', [(17, 0), (23, .10), (31, .22), (47, .60)], False),
    'A_Stun': ('Hit_Reaction', [(4, 0), (39, 1.5)], True),
    'A_Death': ('Dead', [(14, 0), (71, 1.9)], False),
}
ENEMY = {
    'A_Idle': ('Idle', [(0, 0), (96, 4.0)], True),
    'A_Walk': ('Slow_Orc_Walk', [(0, 0), (132, 3.2)], True),
    'A_AttackMelee': ('Charged_Ground_Slam', [(5, 0), (20, .30), (34, .50), (41, .60), (54, .85), (72, 1.4)], False),
    'A_AttackRanged': ('Punch_Forward_with_Both_Fists', [(8, 0), (20, .28), (29, .50), (35, .60), (56, .95), (83, 1.4)], False),
    'A_Stagger': ('Hit_Reaction', [(2, 0), (39, 1.4)], True),
    'A_Death': ('Knock_Down', [(3, 0), (60, 1.9)], False),
}
CLIPS, NAME, TEX = (HERO, 'SK_Encore', 'T_Encore') if kind == 'hero' else (ENEMY, 'SK_BellSentinel', 'T_BellSentinel')

bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene
files = sorted(glob.glob(clip_dir + '/*.glb'))
bpy.ops.import_scene.gltf(filepath=files[0])
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
body = next(o for o in bpy.data.objects if o.type == 'MESH' and o.vertex_groups)
keep = {arm, body}
for o in [o for o in bpy.data.objects if o not in keep]: bpy.data.objects.remove(o)
for f in files[1:]:
    bpy.ops.import_scene.gltf(filepath=f)
    for o in [o for o in bpy.data.objects if o not in keep]: bpy.data.objects.remove(o)
src = {a.name.split('.')[0]: a for a in bpy.data.actions}
src_fps = sc.render.fps
ad = arm.animation_data
for t in list(ad.nla_tracks): ad.nla_tracks.remove(t)
arm.name = arm.data.name = 'Armature'; body.name = body.data.name = NAME

# --- 텍스처 -------------------------------------------------------------
mat = body.data.materials[0]
bsdf = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
def source_image(sock):
    todo = [l.from_node for l in bsdf.inputs[sock].links]
    while todo:
        n = todo.pop()
        if n.type == 'TEX_IMAGE': return n.image
        todo += [l.from_node for s in n.inputs for l in s.links]
def pixels(img):
    a = np.empty(img.size[0] * img.size[1] * 4, 'f'); img.pixels.foreach_get(a); return a.reshape(img.size[1], img.size[0], 4)
def save(name, arr, alpha):
    h, w = arr.shape[:2]; im = bpy.data.images.new(name, w, h, alpha=alpha); im.alpha_mode = 'CHANNEL_PACKED'
    im.pixels.foreach_set(arr.astype('f').ravel()); im.filepath_raw = f'{out}/{name}.png'; im.file_format = 'PNG'; im.save()
base, rough, normal = source_image('Base Color'), source_image('Roughness'), source_image('Normal')
print('CHAR images', base.name, tuple(base.size), rough and rough.name, normal and normal.name)
if base: save(TEX + '_D', np.dstack([pixels(base)[..., :3], np.ones(base.size[::-1])]), False)
if normal: save(TEX + '_N', np.dstack([pixels(normal)[..., :3], np.ones(normal.size[::-1])]), False)
if rough:
    p = pixels(rough); print('CHAR rough mean', p[..., 1].mean().round(3), 'metal mean', p[..., 2].mean().round(3))
    save(TEX + '_M', np.dstack([p[..., 2], p[..., 2], p[..., 2], 1 - p[..., 1]]), True)
for n in [n for n in mat.node_tree.nodes if n.type == 'TEX_IMAGE']:
    suffix = {base: '_D', rough: '_M', normal: '_N'}.get(n.image)
    if suffix: n.image = bpy.data.images.load(f'{out}/{TEX}{suffix}.png'); n.image.filepath = f'//{TEX}{suffix}.png'
mat.name = 'M_Encore' if kind == 'hero' else 'M_BellSentinel'

# --- 동작 표본화 ---------------------------------------------------------
bones = [b.name for b in arm.pose.bones]
def smooth_map(points, t):
    xs, ys = [p[1] for p in points], [p[0] for p in points]
    if t <= xs[0]: return ys[0]
    if t >= xs[-1]: return ys[-1]
    n = len(xs); d = [(ys[i + 1] - ys[i]) / (xs[i + 1] - xs[i]) for i in range(n - 1)]
    m = [d[0]] + [0 if d[i - 1] * d[i] <= 0 else 2 * d[i - 1] * d[i] / (d[i - 1] + d[i]) for i in range(1, n - 1)] + [d[-1]]
    i = max(k for k in range(n - 1) if xs[k] <= t); h = xs[i + 1] - xs[i]; s = (t - xs[i]) / h
    return (2*s**3-3*s**2+1)*ys[i] + (s**3-2*s**2+s)*h*m[i] + (-2*s**3+3*s**2)*ys[i+1] + (s**3-s**2)*h*m[i+1]
def use(action):
    ad.action = action
    if action.slots: ad.action_slot = action.slots[0]
sampled = {}
for name, (source, points, loop) in CLIPS.items():
    use(src[source]); n = round(points[-1][1] * FPS); poses = []
    for k in range(n + 1):
        f = smooth_map(points, k / FPS); sc.frame_set(int(math.floor(f)), subframe=f - math.floor(f))
        poses.append([arm.pose.bones[b].matrix_basis.decompose()[:2] for b in bones])
    hips = bones.index('Hips'); rest = arm.data.bones['Hips'].matrix_local.to_3x3()
    travel = rest @ (poses[-1][hips][0] - poses[0][hips][0])
    if name not in ('A_Death',):   # 이동은 게임 코드가 하므로 클립의 수평 이동을 뺀다
        for k, p in enumerate(poses):
            loc = p[hips][0] - rest.inverted() @ Vector((travel.x, travel.y, 0)) * (k / n); p[hips] = (loc, p[hips][1])
    if kind == 'enemy' and name == 'A_Death':   # 돌로 된 몸이 높이 튀어 오르지 않게 상승폭을 줄인다
        for p in poses:
            w = rest @ p[hips][0]; w.z = w.z * .22 if w.z > 0 else w.z; p[hips] = (rest.inverted() @ w, p[hips][1])
    if loop:                        # 끝 0.2초를 첫 자세로 이어 붙인다
        tail = min(12, n // 4)
        for i in range(tail + 1):
            w = i / tail; w = w * w * (3 - 2 * w); k = n - tail + i
            poses[k] = [(a[0].lerp(b[0], w), a[1].slerp(b[1], w)) for a, b in zip(poses[k], poses[0])]
    sampled[name] = poses
for a in list(bpy.data.actions): bpy.data.actions.remove(a)
sc.render.fps = FPS

# --- 검을 쥔 손 ----------------------------------------------------------
arm.data.pose_position = 'REST'; bpy.context.view_layer.update()
if kind == 'hero':
    vg = body.vertex_groups['RightHand'].index
    ids = [v.index for v in body.data.vertices if any(g.group == vg and g.weight > .5 for g in v.groups)]
    M = body.matrix_world; pts = np.array([(M @ body.data.vertices[i].co)[:] for i in ids])
    A = arm.matrix_world; wrist = A @ arm.data.bones['RightHand'].head_local; elbow = A @ arm.data.bones['RightForeArm'].head_local
    c = pts.mean(0); fingers = Vector(c - np.array(wrist[:])).normalized()
    q = pts - np.array(wrist[:]); along = q @ np.array(fingers[:]); flat = q - np.outer(along, fingers[:])
    ev, evec = np.linalg.eigh(np.cov(flat.T)); order = np.argsort(ev); palm = Vector(evec[:, order[1]]); width = Vector(evec[:, order[2]])
    # 엄지는 몸 앞쪽(-Y)에 있고, 손바닥은 몸 쪽(+X)을 본다
    if width.y > 0: width = -width
    if palm.x < 0: palm = -palm
    L = along.max(); knuckle = L * .52; print('CHAR hand length', round(float(L), 3), 'fingers', fingers[:], 'thumb', width[:], 'palm', palm[:], 'n', len(ids))
    inv = M.inverted(); R = L * .17
    for i, p, s in zip(ids, pts, along):                    # 손가락을 손바닥 쪽으로 말아 주먹을 만든다
        if s <= knuckle: continue
        side = (p - np.array(wrist[:])) @ np.array(width[:]); depth = (p - np.array(wrist[:])) @ np.array(palm[:])
        ang = min((s - knuckle) / R, math.radians(215)); r = R - depth
        base_pt = wrist + fingers * (knuckle + r * math.sin(ang)) + width * side + palm * (R - r * math.cos(ang))
        body.data.vertices[i].co = inv @ base_pt
    grip = wrist + fingers * (knuckle + R * .15) + palm * (R * .95)
    blade_dir = (width * .9 + fingers * .42).normalized(); edge = (fingers - blade_dir * fingers.dot(blade_dir)).normalized()
    socket = Matrix((edge.cross(blade_dir) * -1, edge, blade_dir)).transposed(); socket = Matrix((edge, blade_dir.cross(edge), blade_dir)).transposed().to_4x4(); socket.translation = grip
    with bpy.data.libraries.load(kit) as (s, d): d.objects = ['SM_EncoreBlade']
    blade = d.objects[0]; sc.collection.objects.link(blade); blade.parent = None; blade.matrix_world = Matrix.Identity(4)
    print('CHAR blade dims', [round(v, 2) for v in blade.dimensions], [m.name for m in blade.data.materials])
    scale = 1.35 / blade.dimensions.z; blade.data.transform(socket @ Matrix.Scale(scale, 4)); blade.matrix_world = Matrix.Identity(4)
    bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT'); eb = arm.data.edit_bones
    b = eb.new('WeaponSocket'); b.head = A.inverted() @ grip; b.tail = A.inverted() @ (grip + blade_dir * .2); b.parent = eb['RightHand']
    t = eb.new('WeaponTip'); t.head = A.inverted() @ (grip + blade_dir * 1.2); t.tail = A.inverted() @ (grip + blade_dir * 1.3); t.parent = b
    bpy.ops.object.mode_set(mode='OBJECT')
    g = blade.vertex_groups.new(name='WeaponSocket'); g.add(range(len(blade.data.vertices)), 1, 'REPLACE')
    uv0 = body.data.uv_layers[0].name
    for l in blade.data.uv_layers: l.name = uv0
    for a in list(blade.data.color_attributes): blade.data.color_attributes.remove(a)
    for m in blade.data.materials: m.name = {'M_steel': 'M_EncoreSteel', 'M_glow': 'M_EncoreEdge', 'M_gold': 'M_EncoreGold', 'M_leather': 'M_EncoreLeather'}.get(m.name.split('.')[0], m.name)
    with bpy.context.temp_override(active_object=body, object=body, selected_objects=[body, blade], selected_editable_objects=[body, blade]): bpy.ops.object.join()
arm.data.pose_position = 'POSE'

# --- 새 동작 -------------------------------------------------------------
for b in arm.pose.bones: b.rotation_mode = 'QUATERNION'
def lift_arms():
    """팔이 길어 주먹이 바닥을 뚫는 자세에서는 어깨부터 들어 올려 주먹이 바닥에 닿게 한다."""
    if kind != 'enemy': return
    for side in ('Left', 'Right'):
        bpy.context.view_layer.update(); up = arm.pose.bones[side + 'Arm']; W = arm.matrix_world
        a, h = W @ up.head, W @ arm.pose.bones[side + 'Hand_End'].head; v = h - a; floor = .12
        if h.z >= floor or v.length < .01: continue
        flat = Vector((v.x, v.y, 0)); flat = flat.normalized() if flat.length > .05 else Vector((0, -1, 0))
        dz = max(-v.length * .98, floor - a.z); want = flat * math.sqrt(max(0, v.length ** 2 - dz ** 2)) + Vector((0, 0, dz))
        q = v.rotation_difference(want); m = W @ up.matrix; m = Matrix.Translation(a) @ q.to_matrix().to_4x4() @ Matrix.Translation(-a) @ m; up.matrix = W.inverted() @ m
def lowest():
    ev = body.evaluated_get(bpy.context.evaluated_depsgraph_get()); me = ev.to_mesh(); co = np.empty(len(me.vertices) * 3, 'f'); me.vertices.foreach_get('co', co); ev.to_mesh_clear()
    w = np.array(body.matrix_world); return float(np.percentile(co.reshape(-1, 3) @ w[2, :3] + w[2, 3], .3))
low = {}
for name, poses in sampled.items():
    if name == 'A_Run':              # 발이 가장 낮은 순간에 바닥에 닿게 내린다
        ad.action = None; z = []
        for p in poses[::3]:
            for b, (loc, rot) in zip(bones, p): arm.pose.bones[b].rotation_quaternion = rot; arm.pose.bones[b].location = loc
            bpy.context.view_layer.update(); z.append(lowest())
        drop = arm.data.bones['Hips'].matrix_local.to_3x3().inverted() @ Vector((0, 0, -min(z))); i = bones.index('Hips'); print('CHAR run drop', round(min(z), 3))
        for p in poses: p[i] = (p[i][0] + drop, p[i][1])
    act = bpy.data.actions.new(name); act.use_fake_user = True; ad.action = act; prev = {}
    for k, p in enumerate(poses):
        for b, (loc, rot) in zip(bones, p):
            pb = arm.pose.bones[b]; pb.rotation_quaternion = rot
            if b == 'Hips': pb.location = loc
        lift_arms()
        for b, (loc, rot) in zip(bones, p):
            pb = arm.pose.bones[b]; rot = pb.rotation_quaternion.copy()
            if b in prev and prev[b].dot(rot) < 0: rot = -rot
            prev[b] = rot; pb.rotation_quaternion = rot; pb.keyframe_insert('rotation_quaternion', frame=k)
            if b == 'Hips': pb.location = loc; pb.keyframe_insert('location', frame=k)
    zs = []
    for k in range(0, len(poses), max(1, len(poses) // 6)):
        sc.frame_set(k); ev = body.evaluated_get(bpy.context.evaluated_depsgraph_get()); me = ev.to_mesh(); co = np.empty(len(me.vertices) * 3, 'f'); me.vertices.foreach_get('co', co)
        w = np.array(body.matrix_world); co = co.reshape(-1, 3) @ w[:3, :3].T + w[:3, 3]; zs.append(round(float(np.percentile(co[:, 2], .3)), 2)); ev.to_mesh_clear()
    print(f'CHAR clip {name} {len(poses)-1} frames {(len(poses)-1)/FPS:.2f}s lowZ {zs}')
sc.frame_start = 0; sc.frame_end = max(len(p) for p in sampled.values())
body.data.calc_loop_triangles(); print('CHAR final', len(body.data.loop_triangles), 'tris', [m.name for m in body.data.materials], 'bones', len(arm.data.bones))
bpy.data.orphans_purge(do_recursive=True)
bpy.ops.wm.save_as_mainfile(filepath=f'{out}/{NAME}.blend', compress=True)
bpy.ops.object.select_all(action='DESELECT'); arm.select_set(True); body.select_set(True); ad.action = bpy.data.actions['A_Idle']
bpy.ops.export_scene.fbx(filepath=f'{out}/{NAME}.fbx', use_selection=True, object_types={'ARMATURE', 'MESH'}, apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
    add_leaf_bones=False, bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True, bake_anim_simplify_factor=.3, mesh_smooth_type='OFF', path_mode='STRIP')
print('CHAR fbx', os.path.getsize(f'{out}/{NAME}.fbx') // 1024, 'KB')
