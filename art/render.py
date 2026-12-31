# 把 rust_wall.blend 裡的每個集合算成一張像素圖。
# 用法：blender -b rust_wall.blend -P render.py [-- 素材名稱 ...]
# 一個集合是一張圖：8 格的動畫橫排，格與格之間空 2 像素。
# 顏色不是 Blender 直接給的：先算「哪個零件、多亮、多深」，再照材質的 7 階上色，
# 加上掉漆、鏽斑、刮痕、左上亮邊、右下暗邊和零件之間的線。雜點跟著零件走，每次算都一樣。
import bpy, json, math, os, sys, zlib
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.environ.get('OUT', os.path.join(HERE, '..', 'sprites'))
TMP = os.path.join(bpy.app.tempdir, 'cell')
LINE = (46, 32, 27)
RUST = ['#c98a5c', '#a7633a', '#8a4b28', '#70391f', '#582b19', '#432116', '#331b14']    # 鐵上面長的鏽
BARE = ['#b9b8ae', '#97998f', '#7d827b', '#666c67', '#535855', '#434644', '#353432']    # 漆掉了露出來的鐵
hexes = lambda a: np.array([[int(c[i:i + 2], 16) for i in (1, 3, 5)] for c in a], float)
RUST, BARE = hexes(RUST), hexes(BARE)

# ---- 雜點：上下左右都接得起來的亂數圖，值是 0 到 1 的名次，所以「> .9」就是一成的面積 ----
_fields = {}
def field(kind, P, Q):
    """kind：dot 一格一格、blot 小塊、patch 大塊、drip 直的、grain 橫的。P 寬、Q 高。"""
    if (kind, P, Q) not in _fields:
        sx, sz = {'dot': (0, 0), 'blot': (1.7, 1.5), 'patch': (4.5, 3.6), 'drip': (.55, 6), 'grain': (6, .5), 'wide': (22, 16)}[kind]
        r = np.random.default_rng(zlib.crc32(kind.encode())).random((Q, P))
        if sx:
            fx, fz = np.fft.fftfreq(P)[None], np.fft.fftfreq(Q)[:, None]
            r = np.fft.ifft2(np.fft.fft2(r) * np.exp(-2 * np.pi ** 2 * ((sx * fx) ** 2 + (sz * fz) ** 2))).real
        _fields[kind, P, Q] = r.ravel().argsort().argsort().reshape(Q, P) / (P * Q)
    return _fields[kind, P, Q]

def scratches(P, Q):
    """短短的斜刮痕。1 是亮的那一筆，-1 是下面的影子。"""
    if ('cut', P, Q) not in _fields:
        a, q = np.zeros((Q, P)), np.random.default_rng(7)
        for _ in range(P * Q // 190):
            x, z, n, s = q.integers(P), q.integers(Q), q.integers(2, 6), q.choice([-1, 1, 1, 0])
            for k in range(n): a[(z + k * s // (1 if s == 0 else 1)) % Q, (x + k) % P] = 1; a[(z + k * s + 1) % Q, (x + k) % P] = min(a[(z + k * s + 1) % Q, (x + k) % P], -1)
        _fields['cut', P, Q] = a
    return _fields['cut', P, Q]

def shoot(scene, raw):
    vl = bpy.context.view_layer
    vl.material_override = bpy.data.materials['編號'] if raw else None
    f = scene.render.image_settings
    f.file_format, f.color_depth = ('OPEN_EXR', '32') if raw else ('PNG', '8')
    scene.render.filepath = TMP + ('.exr' if raw else '.png')
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(scene.render.filepath)
    img.colorspace_settings.name = 'Non-Color'
    w, h = img.size
    a = np.empty(w * h * 4, np.float32); img.pixels.foreach_get(a)
    bpy.data.images.remove(img)
    return a.reshape(h, w, 4)[::-1]

def id_material():
    """紅是零件編號、綠是受光、藍是深度。"""
    m = bpy.data.materials['編號']
    if m.get('v') == 2: return
    m['v'] = 2; m.use_nodes = True; n, l = m.node_tree.nodes, m.node_tree.links; n.clear()
    oi, geo = n.new('ShaderNodeObjectInfo'), n.new('ShaderNodeNewGeometry')
    dot = n.new('ShaderNodeVectorMath'); dot.operation = 'DOT_PRODUCT'; dot.inputs[1].default_value = (-.4508, -.6211, .6412)
    add = n.new('ShaderNodeMath'); add.operation = 'ADD'; add.inputs[1].default_value = 1       # 光不能是負的，先加 1
    sep = n.new('ShaderNodeSeparateXYZ'); far = n.new('ShaderNodeMath'); far.operation = 'ADD'; far.inputs[1].default_value = 500
    mix = n.new('ShaderNodeCombineColor'); em = n.new('ShaderNodeEmission'); out = n.new('ShaderNodeOutputMaterial')
    l.new(geo.outputs['Normal'], dot.inputs[0]); l.new(dot.outputs['Value'], add.inputs[0]); l.new(geo.outputs['Position'], sep.inputs[0]); l.new(sep.outputs['Y'], far.inputs[0])
    l.new(oi.outputs['Object Index'], mix.inputs[0]); l.new(add.outputs[0], mix.inputs[1]); l.new(far.outputs[0], mix.inputs[2]); l.new(mix.outputs[0], em.inputs[0]); l.new(em.outputs[0], out.inputs[0])

def near(a, d, wrap=False):
    """隔壁那一格：0 上、1 下、2 左、3 右。到了圖的邊就當作還是自己；wrap 的左右接到另一邊。"""
    b = np.roll(a, 1 if d in (0, 2) else -1, 0 if d < 2 else 1)
    if d < 2: i = 0 if d == 0 else -1; b[i] = a[i]
    elif not wrap: i = 0 if d == 2 else -1; b[:, i] = a[:, i]
    return b

def ramp_of(m):
    """材質節點上的顏色，亮的在前。"""
    e = next(n for n in m.node_tree.nodes if n.type == 'VALTORGB').color_ramp.elements
    t = [[round(255 * (v * 12.92 if v <= .0031308 else 1.055 * v ** (1 / 2.4) - .055)) for v in x.color[:3]] for x in reversed(e)]
    return np.array(t[:1] if all(x == t[0] for x in t) else t, float)

class Part:
    """一個零件在這張圖裡的樣子：顏色、材質種類、亂數種子、開始時的角度。"""
    def __init__(p, o):
        m = o.data.materials[0] if o.data.materials else None
        p.o, p.layer, p.name = o, o.get('layer', 'body'), m.name if m else ''
        p.tones = ramp_of(m) if m and 'tones' in m else None
        p.kind = m.get('kind', 'plain') if m else 'plain'
        p.seed = o.get('seed', 0); p.turn0 = o.matrix_world.to_3x3().normalized().inverted()
        p.edge = o.get('edge', False); p.quiet = o.get('quiet', 0); p.lift = o.get('lift', 0); p.soft = o.get('soft', False)

STAIN = {  # 材質 → 小塊濃淡、鏽斑、流下來的鏽、刮痕、紋路
    'metal': (1.5, .13, .10, 1, None), 'iron': (1.7, .16, .10, 1, None), 'paint': (1.3, .12, .10, 1, None), 'wood': (1.0, .05, .06, .5, 'grain'),
    'cloth': (1.1, .07, 0, 0, None), 'lump': (2.0, 0, 0, 0, None), 'stone': (1.8, .06, .10, .6, None), 'wall': (.9, .05, .12, .4, None), 'paper': (.5, .015, 0, 0, None), 'glass': (.3, 0, 0, 0, None), 'plain': (0, 0, 0, 0, None)}

def paint(p, sel, light, depth, idx, c, wrap, box):
    """把一個零件的格子上色。sel 是它的格子 (y, x)。"""
    y, x = sel
    if p.kind == 'flat' or len(p.tones) == 1: return p.tones[min(1, len(p.tones) - 1)][None].repeat(len(y), 0)
    h, w = idx.shape
    x0, x1, z0, z1 = box
    wide, tall = max(1, x1 - x0), max(1, z1 - z0)
    k = float(np.clip((min(wide, tall) - 3) / 13, .12, 1)) * (.45 if min(c['w'], c['h']) < 22 else 1) * (1 - p.quiet)      # 小東西雜點要少
    X, Z = x + .5 - c['ox'], h - y - .5 - c['oy']
    # 雜點貼在零件上：跟著移動和旋轉
    static = c.get('period', 0)
    if static: P, Q, u, v = static, c.get('period_z', 512), x + 0, h - 1 - y
    else:
        P = Q = 128; M = p.o.matrix_world; D = M.to_3x3().normalized() @ p.turn0; a = math.atan2(D[2][0], D[0][0])
        dx, dz = X - M.translation.x, Z - M.translation.z
        u, v = np.floor(math.cos(a) * dx + math.sin(a) * dz + 1e-3).astype(int), np.floor(-math.sin(a) * dx + math.cos(a) * dz + 1e-3).astype(int)
    s = p.seed
    at = lambda kind, n=0: field(kind, P, Q)[(v + (s >> 3) + n * 37) % Q, (u + s + n * 61) % P]
    blot, rusty, drip, cuts, grain = STAIN[p.kind]
    dot = at('dot')
    # 亮度 → 0（最亮）到 6（最暗）
    lev = np.interp(light, [-.9, -.3, .1, .45, .62, .8, .95, 1], [6, 5, 4, 3, 2.3, 1.5, .7, .3])
    fx, fz = np.clip((X - x0) / wide, 0, 1), np.clip((z1 - Z) / tall, 0, 1)
    if static and wide >= static: fx = fx * 0 + .5      # 整條橫過去的，左右要接得起來
    lev += ((fx * .45 + fz * .55) - .45) * 2.2 * min(1, max(wide, tall) / 40) * (k > .12)
    lev += (at('blot') - .5) * blot * k + (at('patch', 1) - .5) * blot * .8 * k + (dot - .5) * (1.0 * k + .25) * (blot > 0)
    lev -= p.lift
    if p.kind == 'wall': lev += (at('wide', 5) - .5) * 2.6
    if grain: lev += (at('grain') - .5) * 2.4 * k
    # 左上亮邊、右下暗邊；被前面的東西蓋住的地方是陰影
    if min(wide, tall) > 2.5 and not p.soft:
        me = idx[y, x]
        for d, amt in ((0, -1.1), (2, -.8), (1, 1.2), (3, .9)):
            q, dep = near(idx, d, wrap)[y, x], near(depth, d, wrap)[y, x]
            other = q != me; front = other & (q > 0) & (dep < depth[y, x] - .3)
            lev += np.where(front, .9, np.where(other, amt * (.55 + .45 * k), 0))
    tone = p.tones
    out = None
    if cuts and k > .3:
        cut = scratches(P, Q)[(v + s) % Q, (u + (s >> 4)) % P]
        lev += np.where(cut > 0, -1.7, np.where(cut < 0, 1.0, 0)) * cuts * (at('patch', 2) > .45)
    n = len(tone) - 1
    out = tone[np.clip(np.rint(lev * n / 6), 0, n).astype(int)]
    if rusty and k > .2:
        r = at('patch', 3) + (dot - .5) * .22 + (at('blot', 2) - .5) * .3 + (fz - .5) * .1
        spot = r > 1.02 - rusty * (.6 + .6 * k)
        if drip and tall > 14:
            dr = at('drip', 1); spot |= (dr > 1 - drip * (1.25 - fz)) & (at('patch', 4) > .35) & (dot > .12)
        ring_ = (r > .97 - rusty * (.6 + .6 * k)) & ~spot
        two = BARE if p.kind == 'iron' else RUST
        if p.kind in ('stone', 'wall', 'cloth', 'paper', 'wood'): two = tone[np.clip(np.arange(7) + 2, 0, 6)] if len(tone) == 7 else tone     # 石頭、布、紙是髒，不是鏽
        g = np.clip(np.rint(lev + (-.4 if p.kind == 'iron' else .2)), 0, 6).astype(int)
        mixc = two[g]
        if c.get('dim'): mixc = mixc * .55 + out * .45      # 背景的鏽淡一點
        out = np.where(spot[:, None], mixc, out)
        if p.kind in ('paint', 'metal'): out = np.where(ring_[:, None], tone[np.clip(np.rint(lev * n / 6) + 1, 0, n).astype(int)], out)
    return out

def cell(scene, parts, c):
    wrap = bool(c.get('wrap'))
    raw = shoot(scene, True)
    pics = [i for i, p in enumerate(parts) if p.name == 'pixel' or p.name.startswith('pic_') or p.o.is_holdout]
    solid = raw[..., 3] > .5
    idx = np.where(solid, np.rint(raw[..., 0]), 0).astype(int); light = raw[..., 1] - 1; depth = np.where(solid, raw[..., 2] - 500, 900)
    h, w = idx.shape
    if any(parts[i].o.is_holdout for i in pics): solid &= shoot(scene, False)[..., 3] > .5; idx[~solid] = 0
    if wrap:                                 # 左右各補一份的零件，在接縫上要當成同一個
        first = {}; same = np.array([0] + [first.setdefault(p.seed if p.layer == 'under' else -i, i + 1) for i, p in enumerate(parts)])
    else: same = np.arange(len(parts) + 1)
    who = same[idx]
    color = np.zeros((h, w, 3))
    layer = np.array(['none'] + [p.layer for p in parts])
    body, under = np.isin(layer, ['body'])[idx], np.isin(layer, ['under'])[idx] & (idx > 0)
    here = np.unique(idx[idx > 0])
    big = np.zeros(len(parts) + 1, bool); force = np.zeros(len(parts) + 1, bool)
    for i in here:
        p = parts[i - 1]; o = p.o
        if p.tones is None: continue
        co = [o.matrix_world @ bpy_vec(b) for b in o.bound_box]; box = (min(v.x for v in co), max(v.x for v in co), min(v.z for v in co), max(v.z for v in co))
        sel = np.nonzero(idx == i)
        color[sel] = paint(p, sel, light[sel], depth, who, c, wrap, box)
        big[i] = p.kind != 'flat' and not p.soft and min(box[1] - box[0], box[3] - box[2]) >= 2.9 and len(sel[0]) >= 9; force[i] = p.edge
    if any(not parts[i].o.is_holdout for i in pics):
        flat = shoot(scene, False); mask = np.isin(idx, [i + 1 for i in pics]); color[mask] = np.rint(flat[mask][:, :3] * 255)
    for t in json.loads(c.get('stains', '[]')): stain(color, depth, idx > 0, c, *t)
    if c.get('mul'): color *= c['mul']
    # 零件之間的線：畫在後面那個零件身上；一樣深的，畫在右邊或下面那個
    ink = c.get('line'); ink = hexes([ink])[0] if ink else np.array(LINE, float)
    zone = body | (under & bool(c.get('line')))
    lines = np.zeros((h, w), bool)
    for d in range(4):
        q, dep = near(idx, d, wrap), near(depth, d, wrap)
        ok = zone & (q > 0) & (same[q] != who) & (np.isin(layer[q], ['body']) | (np.isin(layer[q], ['under']) & bool(c.get('line')))) & ((big[q] & big[idx]) | force[q])
        lines |= ok & ((depth > dep + .35) | ((abs(depth - dep) <= .35) & (d in (0, 2))))
    # 細長的零件不能整條都變成線
    thin = np.zeros_like(lines)
    for i in here:
        m = idx == i
        if lines[m].mean() > .62: thin |= m
    color[lines & ~thin] = ink
    color[lines & thin] = color[lines & thin] * .55 + ink * .45
    out = np.zeros((h, w, 4), np.int32); out[..., :3] = np.rint(color); out[..., 3] = np.where(idx > 0, 255, 0); out[idx == 0] = 0
    rim = body if not c.get('rim') else body | under
    edge = np.zeros((h, w), bool)
    for d in range(4): edge |= near(rim, d, wrap)
    edge &= idx == 0
    out[edge] = (*(int(v) for v in ink), 255)
    return out

def stain(color, depth, solid, c, x, z, w, l, tone, much=.8, y=-999):
    """從 (x, z) 往下流的鏽或水漬：上面寬、下面細，邊緣是散的。只染比 y 更後面的零件。"""
    h, W = depth.shape; X, Z = int(x + c['ox']), int(h - z - c['oy']); q = np.random.default_rng(zlib.crc32(f'{x} {z} {w}'.encode()))
    left, right = np.cumsum(q.choice([-.35, 0, 0, .35], l)), np.cumsum(q.choice([-.35, 0, 0, .35], l)); tone = hexes([tone])[0]
    cols = q.random(w * 3 + 8)                       # 每一直條流得有長有短
    for j in range(l):
        t = j / l; row = Z + j
        if not 0 <= row < h: continue
        a, b = -w / 2 * (1 - t * .75) + left[j], w / 2 * (1 - t * .75) + right[j]
        for i in range(math.floor(a), math.ceil(b) + 1):
            col = X + i
            if c.get('wrap'): col %= W
            if not 0 <= col < W or not solid[row, col] or depth[row, col] < y: continue
            long_ = cols[(i + w) % len(cols)]
            if t > .25 + long_ * .8: continue
            if q.random() < much * (1 - t * .55) * (.55 if i <= a + .5 or i >= b - .5 else 1): color[row, col] = color[row, col] * .5 + tone * .5

def bpy_vec(b):
    from mathutils import Vector
    return Vector(b)

def save(a, path):
    h, w = a.shape[:2]
    img = bpy.data.images.new('out', w, h, alpha=True)
    img.colorspace_settings.name = 'Non-Color'
    img.pixels.foreach_set((a[::-1] / 255).astype(np.float32).ravel())
    img.file_format = 'PNG'; img.filepath_raw = path; img.save()
    bpy.data.images.remove(img)

def render(c):
    s, cam = bpy.context.scene, bpy.context.scene.camera
    w, h, n = c['w'], c['h'], c['frames']
    s.render.resolution_x, s.render.resolution_y, s.render.resolution_percentage = w, h, 100
    cam.data.ortho_scale = max(w, h)
    cam.location = (w / 2 - c['ox'], -200, h / 2 - c['oy'])
    objs = [o for o in c.all_objects if o.type == 'MESH']
    for i, o in enumerate(objs): o.pass_index = i + 1
    s.frame_set(0); parts = [Part(o) for o in objs]
    sheet = np.zeros((h, w * n + 2 * (n - 1), 4), np.int32)
    for f in range(n):
        s.frame_set(f)
        sheet[:, f * (w + 2):f * (w + 2) + w] = cell(s, parts, c)
    save(sheet, os.path.join(OUT, c.name + '.png'))

def main(names):
    os.makedirs(OUT, exist_ok=True)
    id_material()
    all_ = [c for c in bpy.context.scene.collection.children if 'w' in c]
    # 遊戲要知道每張圖一格多大、原點在哪：[寬, 高, 格數, 原點 x, 原點離底邊多高]
    with open(os.path.join(OUT, 'sprites.json'), 'w') as f:
        json.dump({c.name: [c['w'], c['h'], c['frames'], c['ox'], c['oy']] for c in sorted(all_, key=lambda c: c.name)}, f, indent=0)
    # 一次只留一個集合在場景裡，Blender 才不用每格都整理全部
    lay = {l.name: l for l in bpy.context.view_layer.layer_collection.children}
    for c in all_: lay[c.name].exclude = True
    for c in all_:
        if names and c.name not in names: continue
        lay[c.name].exclude = False
        c.hide_render = c.hide_viewport = False
        render(c)
        lay[c.name].exclude = True
        print('算好', c.name, flush=True)

if __name__ == '__main__':
    main(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])
