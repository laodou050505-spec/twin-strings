"""精致木偶手（12-08 用户：Tripo 部件拼出来的手左右 / 手心手背对不上、关节穿模 → 直接程序建模，但要按真实木手模的结构做，不能是简单几何体拼）。
用 Blender 自带的 Python（只用 numpy）运行：
  /Applications/Blender.app/Contents/Resources/5.2/python/bin/python3.13 Tools/woodhand_build.py

结构（照设计图 A：浅色枫木 + 黄铜，像高档的木头手模）：
  · 手掌：一整块雕出来的枫木——手背饱满、四个指节骨微微鼓起；手心凹，拇指根（大鱼际）和小指侧（小鱼际）两块肉垫；前沿在指缝处略收；
  · 每根手指三节（拇指也是三节：掌骨 + 两节），每节 = 关节木球（属于这一节）+ 削出来的指身（略带棱、两头收、中间收腰）；
    关节球两侧各一颗黄铜销钉帽，指身靠近关节处一道黄铜箍；指尖节有指腹、雕出来的指甲，指腹下面一个系提线的小铜环；
  · 关节不穿模的做法：相邻两节在关节处共用一个球心——后一节的木球就以关节点为球心，前一节的指身末端整个缩在这颗球里面，
    所以无论弯多少度，关节外面看起来都是同一颗完整的球，不会露缝、不会有一节插进另一节的表面；
  · 腕部：枫木圆颈 → 深红漆木小臂 → 錾花黄铜腕箍（卷草纹，法线贴图），腕箍上缠两圈红丝绳、打一个结、两根绳头垂下来。
坐标直接按 Unity：x 右、y 上（手背）、z 前（手指方向）；这是一只右手，拇指在 -x（左手在 Unity 里沿 x 镜像）。
三角形朝向按 Unity（左手系）：Vector3.Cross(b - a, c - a) 指向外面。

输出：
  Assets/_Brawl/Resources/Parts/woodhand/mesh.bytes   各部件网格（按骨骼 + 材质分块）
  Assets/_Brawl/Resources/Parts/woodhand/rig.json     手指链（指根位置、朝向、每节长度、弯曲角度）、提线环 / 指尖位置、防穿模胶囊
  Assets/_Brawl/Resources/Parts/woodhand_wood/albedo.png + normal.png（枫木：顺着长度方向的木纹，normal 是高度图，导入时转法线）
  Assets/_Brawl/Resources/Parts/woodhand_cuff/normal.png（腕箍錾花）、woodhand_cord/normal.png（丝绳的捻纹）
"""
import json, math, os, pathlib, struct, zlib
import numpy as np

ROOT = pathlib.Path(__file__).resolve().parents[1]
OUT = ROOT / 'Assets' / '_Brawl' / 'Resources' / 'Parts'
UVS = 0.25          # 1 个 UV 单位 = 25 厘米 = 木纹贴图那块枫木的实物大小（Tools/woodhand_wood_tex.py 按真实尺寸截的，纹路粗细和真木手一样）
CUFF_UVS = 0.11     # 錾花腕箍的花纹按原来的 11 厘米排（一圈正好重复整数次）
MAT = {'wood': 0, 'nail': 1, 'brass': 2, 'lacquer': 3, 'cord': 4, 'cuff': 5}

# ───────────────────────── 网格工具 ─────────────────────────

class Mesh:
    def __init__(self):
        self.v = []; self.n = []; self.uv = []; self.t = []; self.cnt = 0

    def add(self, V, N, UV, T):
        self.v.append(V); self.n.append(N); self.uv.append(UV); self.t.append(T + self.cnt); self.cnt += len(V)

    def arrays(self):
        if not self.v: return None
        return np.concatenate(self.v), np.concatenate(self.n), np.concatenate(self.uv), np.concatenate(self.t)


def grid(P, UV, closed_hint, flip_check=None):
    """P: R×C×3 的闭合环网格（每一行首尾相接）。算平滑法线、处理 UV 接缝（多复制一列），返回 (V, N, UV, T)。
    closed_hint: R×3 每一行的轴心点（判断朝外用）。"""
    R, C, _ = P.shape
    idx = lambda i, j: i * C + (j % C)
    tris = []
    for i in range(R - 1):
        for j in range(C):
            a, b, c, d = idx(i, j), idx(i, j + 1), idx(i + 1, j), idx(i + 1, j + 1)
            tris.append((a, b, c)); tris.append((b, d, c))
    T = np.array(tris, np.int64)
    flat = P.reshape(-1, 3)
    fn = np.cross(flat[T[:, 1]] - flat[T[:, 0]], flat[T[:, 2]] - flat[T[:, 0]])
    cen = flat[T].mean(axis=1)
    axis = np.repeat(closed_hint, C, axis=0)[T[:, 0]]
    s = np.einsum('ij,ij->i', fn, cen - axis)
    if (s > 0).sum() < (s < 0).sum():
        T = T[:, [0, 2, 1]]; fn = -fn
    vn = np.zeros_like(flat)
    for k in range(3): np.add.at(vn, T[:, k], fn)
    ln = np.linalg.norm(vn, axis=1, keepdims=True); vn = vn / np.maximum(ln, 1e-12)
    # 极点（整行缩成一点）：法线用轴向
    for i in (0, R - 1):
        row = P[i]
        if np.ptp(row, axis=0).max() < 1e-7:
            nb = P[1] if i == 0 else P[R - 2]
            ax = row[0] - nb.mean(axis=0); ax /= max(np.linalg.norm(ax), 1e-12)
            vn[i * C:(i + 1) * C] = ax
    # 接缝：多复制一列（位置、法线相同，u 不同）
    V = np.concatenate([P, P[:, :1]], axis=1).reshape(-1, 3)
    N = np.concatenate([vn.reshape(R, C, 3), vn.reshape(R, C, 3)[:, :1]], axis=1).reshape(-1, 3)
    UVo = UV.reshape(-1, 2)
    T2 = []
    for a, b, c in T:
        def remap(x):
            i, j = divmod(int(x), C); return i * (C + 1) + j
        T2.append([remap(a), remap(b), remap(c)])
    T2 = np.array(T2, np.int64)
    # 一行里从最后一列跳回第 0 列的三角形：改用复制出来的那一列
    for t in T2:
        cols = [x % (C + 1) for x in t]
        if 0 in cols and (C - 1) in cols:
            for k in range(3):
                if t[k] % (C + 1) == 0: t[k] += C
    return V, N, UVo, T2


def ring_uv(P):
    """每一行沿环的弧长 → u；z（第三个坐标）→ v。"""
    R, C, _ = P.shape
    seg = np.linalg.norm(np.diff(np.concatenate([P, P[:, :1]], axis=1), axis=1), axis=2)
    u = np.concatenate([np.zeros((R, 1)), np.cumsum(seg, axis=1)], axis=1) / UVS
    v = np.repeat(P[:, :1, 2], C + 1, axis=1) / UVS
    return np.stack([u, v], axis=2)


def section(th, ax, yt, yb, n):
    c, s = np.cos(th), np.sin(th)
    x = ax * np.sign(c) * np.abs(c) ** (2.0 / n)
    y = np.where(s >= 0, yt, yb) * np.sign(s) * np.abs(s) ** (2.0 / n)
    return x, y


def tube(rows, C=32, deform=None):
    """沿 z 放样：rows = [(z, cx, cy, ax, yt, yb, n)]。deform(P) 可以再整体变形（P: R×C×3）。"""
    th = np.linspace(0, 2 * np.pi, C, endpoint=False)
    P = np.zeros((len(rows), C, 3))
    hint = np.zeros((len(rows), 3))
    for i, (z, cx, cy, ax, yt, yb, n) in enumerate(rows):
        x, y = section(th, ax, yt, yb, n)
        P[i, :, 0] = cx + x; P[i, :, 1] = cy + y; P[i, :, 2] = z
        hint[i] = (cx, cy, z)
    if deform is not None: P = deform(P)
    return grid(P, ring_uv(P), hint)


def round_rows(z0, z1, cx, cy, ax, yt, yb, n, nr, cap0=0.0, cap1=0.0, prof=None, steps=24):
    """一段两头圆的放样：z0..z1；cap0 / cap1 = 两头圆角的长度（四分之一圆收口）；prof(t) 额外的粗细系数。"""
    rows = []
    zs = []
    if cap0 > 0: zs += list(z0 + cap0 * (1 - np.cos(np.linspace(0, np.pi / 2, nr, endpoint=False))))
    zs += list(np.linspace(z0 + cap0, z1 - cap1, steps))
    if cap1 > 0: zs += list(z1 - cap1 + cap1 * np.sin(np.linspace(0, np.pi / 2, nr + 1))[1:])
    for z in zs:
        t = (z - z0) / max(z1 - z0, 1e-9)
        k = prof(t) if prof else 1.0
        if cap0 > 0 and z < z0 + cap0: k *= math.sqrt(max(0.0, 1 - ((z0 + cap0 - z) / cap0) ** 2))
        if cap1 > 0 and z > z1 - cap1: k *= math.sqrt(max(0.0, 1 - ((z - (z1 - cap1)) / cap1) ** 2))
        rows.append((z, cx, cy, ax * k, yt * k, yb * k, n))
    return rows


def xform(V, N, M, t):
    return V @ M.T + t, N @ M.T


def rot_to(axis):
    """把 +z 转到 axis 的旋转矩阵。"""
    a = np.array(axis, float); a /= np.linalg.norm(a)
    z = np.array([0, 0, 1.0])
    v = np.cross(z, a); c = float(np.dot(z, a))
    if np.linalg.norm(v) < 1e-9: return np.eye(3) if c > 0 else np.diag([1, -1, -1.0])
    vx = np.array([[0, -v[2], v[1]], [v[2], 0, -v[0]], [-v[1], v[0], 0]])
    return np.eye(3) + vx + vx @ vx * (1 / (1 + c))


def sphere(c, r, C=28, R=16):
    zs = np.linspace(-r, r, R)
    rows = [(z, 0, 0, math.sqrt(max(r * r - z * z, 0)), math.sqrt(max(r * r - z * z, 0)), math.sqrt(max(r * r - z * z, 0)), 2.0) for z in zs]
    V, N, UV, T = tube(rows, C)
    return V + np.array(c), N, UV, T


def lathe(axis, origin, prof, C=24):
    """绕 axis 旋转：prof = [(沿轴距离, 半径)]。"""
    rows = [(d, 0, 0, r, r, r, 2.0) for d, r in prof]
    V, N, UV, T = tube(rows, C)
    M = rot_to(axis)
    V, N = xform(V, N, M, np.array(origin, float))
    return V, N, UV, T


def torus(center, normal, R0, r, C=36, S=12):
    """圆环：环面法向 normal。"""
    th = np.linspace(0, 2 * np.pi, C, endpoint=False)
    ph = np.linspace(0, 2 * np.pi, S, endpoint=False)
    P = np.zeros((C, S, 3)); hint = np.zeros((C, 3))
    for i, a in enumerate(th):
        cen = np.array([R0 * math.cos(a), R0 * math.sin(a), 0.0]); rad = cen / R0
        P[i] = cen + np.outer(np.cos(ph), rad) * r + np.outer(np.sin(ph), [0, 0, 1.0]) * r
        hint[i] = cen
    # grid 要求“行是闭合环”：这里每一行 = 绕小圆一圈；行方向（大圆）也是闭合的 → 再接上第一行
    P2 = np.concatenate([P, P[:1]], axis=0); hint2 = np.concatenate([hint, hint[:1]], axis=0)
    UV = np.zeros((C + 1, S + 1, 2))
    UV[:, :, 0] = np.linspace(0, 2 * np.pi * r, S + 1)[None, :] / UVS
    UV[:, :, 1] = np.linspace(0, 2 * np.pi * R0, C + 1)[:, None] / UVS
    V, N, UVo, T = grid(P2, UV, hint2)
    M = rot_to(normal)
    return xform(V, N, M, np.array(center, float)) + (UVo, T)


def sweep(path, r, S=10):
    """沿折线扫一根圆管（平行移动标架）。path: K×3。两头收口。"""
    K = len(path)
    Tg = np.gradient(path, axis=0); Tg /= np.linalg.norm(Tg, axis=1, keepdims=True)
    ref = np.array([0, 1.0, 0]) if abs(Tg[0, 1]) < 0.9 else np.array([1.0, 0, 0])
    Nf = np.cross(Tg[0], ref); Nf /= np.linalg.norm(Nf)
    frames = []
    for k in range(K):
        if k > 0:
            Nf = Nf - Tg[k] * np.dot(Nf, Tg[k]); Nf /= np.linalg.norm(Nf)
        Bf = np.cross(Tg[k], Nf); frames.append((Nf.copy(), Bf))
    ph = np.linspace(0, 2 * np.pi, S, endpoint=False)
    rows = [path[0]]; P = [np.repeat(path[:1], S, axis=0)]
    for k in range(K):
        Nf, Bf = frames[k]
        rr = r * (0.55 if k in (0, K - 1) else 1.0)
        P.append(path[k] + np.outer(np.cos(ph), Nf) * rr + np.outer(np.sin(ph), Bf) * rr); rows.append(path[k])
    P.append(np.repeat(path[-1:], S, axis=0)); rows.append(path[-1])
    P = np.array(P); hint = np.array(rows)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))])
    L = np.concatenate([[0], L, [L[-1]]])
    UV = np.zeros((len(P), S + 1, 2))
    UV[:, :, 0] = np.linspace(0, 1, S + 1)[None, :]
    UV[:, :, 1] = (L / 0.004)[:, None]           # 丝绳的捻纹贴图：每 4 毫米重复一次
    return grid(P, UV, hint)


# ───────────────────────── 手的尺寸 ─────────────────────────
# 手指：指根关节中心（手的坐标）、向外撇的角度、三节长度（近节 / 中节 / 末节，末节含指尖）、关节球半径（近节根 / 中节根 / 末节根）、指尖半径
FINGERS = [
    dict(name='index',  base=(-0.0255, 0.0006, 0.0440), yaw=-4.0, L=(0.040, 0.024, 0.0215), R=(0.0094, 0.0086, 0.0079), tip=0.0071),
    dict(name='middle', base=(-0.0080, 0.0010, 0.0478), yaw=0.0,  L=(0.044, 0.028, 0.0230), R=(0.0098, 0.0089, 0.0081), tip=0.0073),
    dict(name='ring',   base=(0.0095, 0.0006, 0.0450), yaw=4.5,  L=(0.041, 0.026, 0.0220), R=(0.0092, 0.0084, 0.0077), tip=0.0069),
    dict(name='little', base=(0.0258, -0.0014, 0.0378), yaw=10.0, L=(0.032, 0.019, 0.0190), R=(0.0081, 0.0074, 0.0068), tip=0.0061),
]
THUMB = dict(name='thumb', base=(-0.0235, -0.0050, -0.0190), fwd=(-0.56, -0.14, 0.82), up=(-0.78, 0.62, 0.06),
             L=(0.038, 0.031, 0.0265), R=(0.0110, 0.0098, 0.0090), tip=0.0080)
# 弯到底时每一节转多少度（绕本节的 x 轴；拇指掌骨还要绕 y 往掌心收）
BEND_F = [[78, 0, 0], [98, 0, 0], [68, 0, 0]]
REST_F = [[5, 0, 0], [8, 0, 0], [5, 0, 0]]
BEND_T = [[22, 30, 0], [42, 0, 0], [58, 0, 0]]
REST_T = [[4, 0, 0], [8, 0, 0], [6, 0, 0]]
WRIST_Z = -0.050
MODEL_SIZE = float(np.linalg.norm(np.array(FINGERS[1]['base']) - np.array([0, 0, WRIST_Z])))

# ───────────────────────── 手指的一节 ─────────────────────────

def segment(L, r0, r1, distal, tipr, meshes, rings):
    """一节手指（本节坐标：原点 = 本节的根关节，+z 朝指尖，+y 朝手背）。
    r0 = 根关节木球半径；r1 = 下一节木球的半径（本节末端要整个缩在它里面）。"""
    wood, nail, brass = meshes['wood'], meshes['nail'], meshes['brass']
    # 1) 根关节木球（属于本节）
    wood.add(*sphere((0, 0, 0), r0))
    # 2) 两侧黄铜销钉帽：从球里面长出来，帽顶微鼓，边缘倒角
    for sx in (-1, 1):
        pr = r0 * 0.34
        prof = [(r0 * 0.70, 0.0), (r0 * 0.70, pr * 0.92), (r0 * 0.98, pr), (r0 * 1.06, pr), (r0 * 1.085, pr * 0.86), (r0 * 1.10, pr * 0.55), (r0 * 1.105, 0.0)]
        brass.add(*lathe((sx, 0, 0), (0, 0, 0), prof, C=20))
    # 3) 指身：略带棱的超椭圆截面；两头收进关节球（不露出端面），中间收腰；手背稍平、手心稍鼓
    zA = r0 * 0.15
    zB = (L - r1 * 0.12) if not distal else L
    body_r0 = r0 * 0.80
    body_r1 = (r1 * 0.80) if not distal else tipr
    def prof(t):
        base = body_r0 + (body_r1 - body_r0) * t
        waist = 1.0 - 0.07 * math.sin(math.pi * min(1.0, t / 0.85)) ** 2
        swell = 1.0 + 0.06 * math.exp(-((t - 0.18) / 0.12) ** 2)
        return base * waist * swell / body_r0
    if not distal:
        rows = round_rows(zA, zB, 0, 0, body_r0 * 1.06, body_r0 * 0.97, body_r0 * 0.99, 2.6, 4, cap0=body_r0 * 0.5, cap1=body_r1 * 0.6, prof=prof)
        wood.add(*tube(rows, 32))
    else:
        # 指尖节：指腹往下鼓一点，指尖收圆
        def dprof(t):
            return prof(t)
        rows = round_rows(zA, zB, 0, 0, body_r0 * 1.06, body_r0 * 0.95, body_r0 * 1.0, 2.5, 7, cap0=body_r0 * 0.5, cap1=tipr * 1.05, prof=dprof, steps=28)
        def pad(P):
            Q = P.copy()
            t = np.clip((Q[..., 2] - zA) / (zB - zA), 0, 1)
            under = np.clip(-Q[..., 1] / (body_r0 + 1e-9), 0, 1)
            Q[..., 1] -= tipr * 0.16 * np.exp(-((t - 0.72) / 0.16) ** 2) * under            # 指腹
            Q[..., 1] -= tipr * 0.10 * np.clip((t - 0.75) / 0.25, 0, 1) * np.clip(Q[..., 1] / (body_r0 + 1e-9), 0, 1) * 0  # 指尖上面不压
            return Q
        wood.add(*tube(rows, 34, pad))
        # 指甲：贴着指尖节手背那面的一片（略高出木面、四边倒圆、根部微微陷进去），比木头更光一点
        nz0, nz1 = L - tipr * 2.35, L - tipr * 0.42
        S = 20; Z = 16
        us = np.linspace(-1, 1, S); zs = np.linspace(0, 1, Z)
        P = np.zeros((Z, S, 3))
        for i, t in enumerate(zs):
            z = nz0 + (nz1 - nz0) * t
            tb = (z - zA) / (zB - zA)
            rr = prof(min(tb, 1.0)) * body_r0
            if z > L - tipr * 1.05: rr *= math.sqrt(max(0.0, 1 - ((z - (L - tipr * 1.05)) / (tipr * 1.05)) ** 2))
            wid = 0.62 * (1.0 - 0.15 * t)
            for j, u in enumerate(us):
                th = math.pi / 2 - u * wid
                x, y = section(np.array(th), rr * 1.06, rr * 0.95, rr, 2.5)
                edge = min(1.0, (1 - abs(u)) / 0.18) * min(1.0, t / 0.12, (1 - t) / 0.10)
                lift = 0.00022 + 0.00028 * math.sqrt(max(edge, 0))
                n2 = np.array([float(x), float(y)]); n2 /= max(np.linalg.norm(n2), 1e-9)
                P[i, j] = [float(x) + n2[0] * lift, float(y) + n2[1] * lift, z]
        nail.add(*patch(P))
    # 4) 黄铜箍：指身靠近根关节处一道扁铜套（2.8 毫米宽、嵌在木面里只微微凸起——细圆铜丝看着像铁丝，廉价）
    zc = r0 * 0.86 + 0.0008
    t = (zc - zA) / (zB - zA)
    rr = prof(t) * body_r0
    brass.add(*band(zc, rr * 1.015, rr * 0.955, rr * 0.965, 2.6, 0.0028, 0.00042))
    # 5) 指尖节：指腹下面一个系提线的小铜环（和木头之间一颗小铜钉连着）
    if distal:
        zr = L - tipr * 1.7
        tb = (zr - zA) / (zB - zA); rr = prof(tb) * body_r0
        ybot = -(rr * 1.0 + tipr * 0.16 * math.exp(-((tb - 0.72) / 0.16) ** 2))
        cy = ybot - 0.0028
        rings.append((0.0, cy, zr))
        brass.add(*torus((0.0, cy, zr), (1, 0, 0), 0.0021, 0.00058))
        brass.add(*lathe((0, 1, 0), (0.0, cy + 0.0018, zr), [(0.0, 0.0), (0.0, 0.00075), (-ybot - (-cy - 0.0018) + 0.0006, 0.00075), (-ybot - (-cy - 0.0018) + 0.0006, 0.0)], C=12))


def patch(P):
    """不闭合的面片（指甲）：上表面 + 四周往下的侧壁 + 底面，做成一个薄片实体。"""
    Z, S, _ = P.shape
    top = P
    # 往下 0.0007 的底面
    nrm = np.zeros_like(P)
    nrm[..., 0] = P[..., 0]; nrm[..., 1] = P[..., 1]
    nrm /= np.maximum(np.linalg.norm(nrm, axis=2, keepdims=True), 1e-9)
    bot = P - nrm * 0.0007
    # 把 top、bot 沿边界连成一个闭合环形“管”：每一行 = 一圈（top 一边走过去，bot 另一边走回来）
    rows = []; hint = []
    for i in range(Z):
        ring = np.concatenate([top[i], bot[i][::-1]], axis=0)
        rows.append(ring); hint.append(ring.mean(axis=0) - nrm[i].mean(axis=0) * 0.0)
    P2 = np.array(rows)
    # 两端（前后）封口：前后各加一行缩成中点
    c0 = P2[0].mean(axis=0); c1 = P2[-1].mean(axis=0)
    P2 = np.concatenate([np.repeat(c0[None, None], P2.shape[1], axis=1), P2, np.repeat(c1[None, None], P2.shape[1], axis=1)], axis=0)
    hint = np.concatenate([[c0], np.array([r.mean(axis=0) for r in rows]), [c1]])
    UV = ring_uv(P2)
    return grid(P2, UV, hint)


def band(z, ax, yt, yb, n, w, e, C=40, S=10):
    """沿指身截面绕一圈的黄铜箍：截面是扁圆（宽 w、厚 e），中心比木面略往里。"""
    th = np.linspace(0, 2 * np.pi, C, endpoint=False)
    x, y = section(th, ax, yt, yb, n)
    pts = np.stack([x, y], axis=1)
    tg = np.roll(pts, -1, axis=0) - np.roll(pts, 1, axis=0)
    n2 = np.stack([tg[:, 1], -tg[:, 0]], axis=1); n2 /= np.linalg.norm(n2, axis=1, keepdims=True)
    if np.mean(np.einsum('ij,ij->i', n2, pts)) < 0: n2 = -n2
    ph = np.linspace(0, 2 * np.pi, S, endpoint=False)
    P = np.zeros((C, S, 3)); hint = np.zeros((C, 3))
    for i in range(C):
        cen = np.array([pts[i, 0] + n2[i, 0] * e * 0.2, pts[i, 1] + n2[i, 1] * e * 0.2, z])
        nn = np.array([n2[i, 0], n2[i, 1], 0.0])
        P[i] = cen + np.outer(np.cos(ph), nn) * e + np.outer(np.sin(ph), [0, 0, 1.0]) * (w * 0.5)
        hint[i] = cen
    P = np.concatenate([P, P[:1]], axis=0); hint = np.concatenate([hint, hint[:1]], axis=0)
    UV = np.zeros((C + 1, S + 1, 2)); UV[:, :, 0] = np.linspace(0, 1, S + 1)[None, :]; UV[:, :, 1] = np.linspace(0, 1, C + 1)[:, None]
    return grid(P, UV, hint)


# ───────────────────────── 手掌 ─────────────────────────

KN = [f['base'] for f in FINGERS]

def palm(meshes):
    wood = meshes['wood']
    z0, z1 = WRIST_Z - 0.004, 0.051
    def width(z):  # 半宽
        t = (z - z0) / (z1 - z0)
        return 0.0195 + (0.0405 - 0.0195) * (1 - (1 - min(1.0, t / 0.62)) ** 2)
    def cxf(z):
        t = (z - z0) / (z1 - z0)
        return -0.0012 + 0.0018 * t
    def ytop(z):
        t = (z - z0) / (z1 - z0)
        return 0.0108 + 0.0036 * math.sin(math.pi * min(1.0, t * 1.1)) ** 0.8
    def ybot(z):
        t = (z - z0) / (z1 - z0)
        return 0.0095 + 0.0035 * math.sin(math.pi * min(1.0, t * 1.15)) ** 0.8
    rows = []
    zs = list(np.linspace(z0, 0.036, 30)) + list(0.036 + 0.015 * np.sin(np.linspace(0, np.pi / 2, 9)[1:]))
    for z in zs:
        k = 1.0
        if z > 0.036: k = math.sqrt(max(0.0, 1 - ((z - 0.036) / 0.015) ** 2))
        kx = 1.0 if z <= 0.036 else (1 - 0.22 * (1 - k))
        rows.append((z, cxf(z), 0.0006, width(z) * kx, ytop(z) * max(k, 0.0), ybot(z) * max(k, 0.0), 2.25))
    def shape(P):
        Q = P.copy()
        x, y, z = Q[..., 0], Q[..., 1], Q[..., 2]
        t = (z - z0) / (z1 - z0)
        top = np.clip(y / 0.012, 0, 1); bot = np.clip(-y / 0.012, 0, 1)
        w = np.maximum(np.abs(x) + 1e-6, 1e-6)
        # 手背：四个指节骨在前沿微微鼓起；掌骨之间有很浅的凹槽（顺着手指方向）
        kn = np.zeros_like(x)
        for (kx, ky, kz) in KN:
            kn += np.exp(-((x - kx) / 0.0068) ** 2) * np.exp(-((z - (kz - 0.007)) / 0.0085) ** 2)
        groove = np.zeros_like(x)
        for a, b in zip(KN[:-1], KN[1:]):
            mx = (a[0] + b[0]) * 0.5
            groove += np.exp(-((x - mx) / 0.0035) ** 2) * np.clip((z + 0.02) / 0.05, 0, 1)
        # 掌骨：从每个指节骨往手腕方向一道很缓的隆起（越往手腕越平）
        ridge = np.zeros_like(x)
        for (kx, ky, kz) in KN:
            ridge += np.exp(-((x - kx * (0.55 + 0.45 * np.clip(t, 0, 1))) / 0.0050) ** 2) * np.clip(t * 1.4, 0, 1)
        Q[..., 1] += top * (0.0032 * kn + 0.0009 * ridge - 0.0007 * groove)
        # 截面是透镜形：中间厚、两侧边缘薄（不像一块板子）
        xn = np.clip(np.abs(x - 0.0) / 0.042, 0, 1)
        Q[..., 1] *= 1.0 - 0.28 * xn ** 3
        # 手心：中间凹（掌心窝），拇指根大鱼际、小指侧小鱼际两块肉垫鼓出来
        hollow = np.exp(-((x + 0.002) / 0.020) ** 2) * np.exp(-((z - 0.008) / 0.022) ** 2)
        thenar = np.exp(-((x + 0.022) / 0.012) ** 2) * np.exp(-((z + 0.026) / 0.017) ** 2)
        hypo = np.exp(-((x - 0.024) / 0.010) ** 2) * np.exp(-((z + 0.012) / 0.024) ** 2)
        Q[..., 1] += bot * (0.0042 * hollow - 0.0046 * thenar - 0.0026 * hypo)
        # 前沿：指缝处往回收一点（像真手的指蹼），指根处往前一点
        fz = np.zeros_like(x)
        for (kx, ky, kz) in KN: fz += np.exp(-((x - kx) / 0.0062) ** 2)
        front = np.clip((z - 0.028) / 0.02, 0, 1)
        Q[..., 2] += front * (0.0035 * fz - 0.0028)
        # 小指那一侧整体往回斜（指根线不是平的）
        Q[..., 2] -= front * np.clip(x / 0.04, 0, 1) * 0.0045
        # 拇指那一侧：大鱼际往外鼓
        Q[..., 0] -= np.clip(-x / 0.03, 0, 1) * 0.0040 * np.exp(-((z + 0.024) / 0.02) ** 2)
        return Q
    wood.add(*tube(rows, 48, shape))


def disc(z, cy, ax, yt, yb, n, inset=0.0, C=44, R=8):
    """朝后（-z）的端面圆盘：中间略往里凹 inset。法线明确朝 -z（不靠自动判断）。"""
    th = np.linspace(0, 2 * np.pi, C, endpoint=False)
    x, y = section(th, ax, yt, yb, n)
    P = np.zeros((R, C, 3))
    for i, t in enumerate(np.linspace(0, 1, R)):
        P[i, :, 0] = x * t; P[i, :, 1] = cy + y * t; P[i, :, 2] = z + inset * (1 - t * t)
    V, N, UV, T = grid(P, ring_uv(P), np.array([[0, cy, z + 1.0]] * R))   # 轴心放在很靠前的地方：判断“朝外” = 朝 -z
    N = np.tile(np.array([0, 0, -1.0]), (len(V), 1))
    return V, N, UV, T


def wrist(meshes):
    wood, lac, cuff, cord = meshes['wood'], meshes['lacquer'], meshes['cuff'], meshes['cord']
    # 枫木圆颈：接住手掌后端
    rows = round_rows(-0.068, -0.040, 0.0, 0.0006, 0.0205, 0.0180, 0.0178, 2.2, 5, cap0=0.0, cap1=0.006, steps=10)
    wood.add(*tube(rows, 40))
    # 深红漆木小臂：前面圆角收进圆颈，往后略粗
    rows = round_rows(-0.112, -0.060, 0.0, 0.0004, 0.0250, 0.0216, 0.0214, 2.15, 6, cap0=0.0, cap1=0.008,
                      prof=lambda t: 1.10 - 0.12 * t, steps=14)
    lac.add(*tube(rows, 44))
    # 后端面：漆木盖板（略往里凹）
    lac.add(*disc(-0.1136, 0.0004, 0.0262, 0.0229, 0.0227, 2.15, inset=0.0012))
    # 錾花黄铜腕箍：箍身 + 两道凸起的边
    rows = [(-0.1135, 0, 0.0004, 0.0291, 0.0258, 0.0256, 2.15), (-0.0985, 0, 0.0004, 0.0285, 0.0252, 0.0250, 2.15)]
    rows = [(-0.1140, 0, 0.0004, 0.0250, 0.0218, 0.0216, 2.15)] + rows + [(-0.0980, 0, 0.0004, 0.0248, 0.0216, 0.0214, 2.15)]
    cuff.add(*tube(rows, 56))
    for z in (-0.1132, -0.0990):
        cuff.add(*band(z, 0.0290, 0.0257, 0.0255, 2.15, 0.0013, 0.00085, C=56))
    # 红丝绳：在箍上缠两圈，左下侧打一个结，两根绳头垂下来
    K = 160
    a = np.linspace(0, 4 * np.pi, K)
    zc = -0.1060 + 0.0032 * (a / (4 * np.pi) - 0.5)
    x, y = section(a, 0.0296, 0.0263, 0.0261, 2.15)
    path = np.stack([x, y + 0.0004, zc], axis=1)
    cord.add(*sweep(path, 0.0011, 10))
    knot_th = -2.2
    kx, ky = section(np.array(knot_th), 0.0300, 0.0267, 0.0265, 2.15); kx, ky = float(kx), float(ky)
    kd = np.array([kx, ky, 0.0]); kd /= np.linalg.norm(kd)
    kc = np.array([kx, ky + 0.0004, -0.1060]) + kd * 0.0016
    for i, (dz, ang) in enumerate(((-0.0012, 0.0), (0.0012, 1.0), (0.0, 2.0))):
        nrm = np.array([math.cos(ang) * 0.6, math.sin(ang) * 0.6, 1.0])
        cord.add(*torus(kc + np.array([0, 0, dz]) + kd * 0.0006 * i, nrm, 0.0021, 0.00105, C=24, S=8))
    for side in (-1, 1):
        pts = []
        for s in np.linspace(0, 1, 18):
            pts.append(kc + kd * (0.0018 + 0.004 * s) + np.array([side * 0.003 * s, -0.013 * s * s, side * 0.0015 + 0.004 * s]))
        cord.add(*sweep(np.array(pts), 0.00105, 8))


# ───────────────────────── 防穿模胶囊 ─────────────────────────

def palm_caps():
    caps = []
    for z in (-0.038, -0.022, -0.006, 0.010, 0.026, 0.038):
        t = (z - (WRIST_Z - 0.004)) / (0.051 - (WRIST_Z - 0.004))
        w = 0.0195 + (0.0405 - 0.0195) * (1 - (1 - min(1.0, t / 0.62)) ** 2)
        r = 0.0118 if z < 0.03 else 0.0105
        caps.append(dict(bone='root', a=[-w + r - 0.003, 0.0004, z], b=[w - r, 0.0004, z], r=r))
    caps.append(dict(bone='root', a=[-0.027, -0.004, -0.034], b=[-0.020, -0.004, -0.012], r=0.0115))   # 大鱼际
    return caps


# ───────────────────────── 贴图 ─────────────────────────

def spectral(size, power, aniso=(1.0, 1.0), seed=0):
    rng = np.random.default_rng(seed)
    f = np.fft.fftfreq(size)[:, None] * aniso[0], np.fft.fftfreq(size)[None, :] * aniso[1]
    k = np.sqrt(f[0] ** 2 + f[1] ** 2); k[0, 0] = 1
    spec = (rng.normal(size=(size, size)) + 1j * rng.normal(size=(size, size))) / k ** power
    spec[0, 0] = 0
    out = np.real(np.fft.ifft2(spec))
    return (out - out.mean()) / (out.std() + 1e-9)


def wood_tex(size=1024):
    """枫木（顺着 v 方向的直纹）：大块颜色起伏 + 年轮条纹 + 细纤维 + 稀疏的导管小黑点；高度图给法线用（纹理里的深色线略凹）。"""
    v_, u_ = np.meshgrid(np.arange(size) / size, np.arange(size) / size, indexing='ij')   # 行 = v（沿长度）
    warp = spectral(size, 1.8, (1.0, 0.35), 1) * 0.045 + spectral(size, 2.2, (1.0, 1.0), 2) * 0.012
    rings = 0.5 + 0.5 * np.sin(2 * np.pi * (u_ * 14 + warp * 9))
    rings = rings ** 3
    fiber = spectral(size, 1.6, (0.03, 1.0), 3)       # 沿长度拉长的细纹（很淡）
    blot = spectral(size, 2.6, (1.0, 1.0), 4)
    rng = np.random.default_rng(5)
    pores = np.zeros((size, size))
    for _ in range(260):
        i, j = rng.integers(0, size, 2); ln = rng.integers(6, 18)
        pores[(i + np.arange(ln)) % size, j] = 1.0
    pores = np.maximum(pores, np.roll(pores, 1, axis=1) * 0.5)
    base = np.array([0.905, 0.775, 0.600]); dark = np.array([0.74, 0.56, 0.38]); light = np.array([0.95, 0.85, 0.70])
    t = np.clip(0.22 * rings + 0.04 * fiber + 0.08 * blot + 0.30, 0, 1)[..., None]
    col = base * (1 - t) + dark * t
    col = col * (1 - 0.12 * np.clip(blot, 0, 2)[..., None]) + light * 0.12 * np.clip(blot, 0, 2)[..., None]
    col = col * (1 - 0.08 * pores[..., None])
    height = 0.55 - 0.10 * rings - 0.03 * fiber - 0.10 * pores + 0.04 * blot
    height = (height - height.min()) / (np.ptp(height) + 1e-9)
    return np.clip(col, 0, 1), height


def cuff_tex(w=1024, h=256):
    """腕箍錾花：卷草纹（波浪主藤 + 一圈圈卷须 + 叶片），凸起的部分高。横向一圈正好重复 6 次（首尾无缝）。"""
    x = np.linspace(0, 1, w, endpoint=False)[None, :] * np.ones((h, 1)); y = np.linspace(0, 1, h)[:, None] * np.ones((1, w))
    rep = 6
    vine = 0.5 + 0.22 * np.sin(2 * np.pi * x * rep)
    d = np.abs(y - vine)
    hgt = np.exp(-(d / 0.035) ** 2)
    for k in range(rep * 2):
        cx = (k + 0.25) / (rep * 2); up = 1 if k % 2 == 0 else -1
        cyc = 0.5 + 0.22 * math.sin(2 * math.pi * cx * rep) + up * 0.17
        dx = (x - cx + 0.5) % 1.0 - 0.5
        rr = np.sqrt((dx * w / h) ** 2 + (y - cyc) ** 2)
        ang = np.arctan2(y - cyc, dx * w / h)
        spiral = np.abs(((rr / 0.012) - (ang / (2 * np.pi)) * 1.0) % 1.0 - 0.5)
        hgt = np.maximum(hgt, np.exp(-(spiral / 0.18) ** 2) * (rr < 0.13))
        lx = (x - cx - 0.03 + 0.5) % 1.0 - 0.5
        leaf = ((lx * w / h / 0.05) ** 2 + ((y - (cyc + vine[0:1, 0:1] * 0)) / 0.06) ** 2) < 1
        hgt = np.maximum(hgt, leaf * 0.6 * 0)
    edge = np.exp(-((y - 0.06) / 0.025) ** 2) + np.exp(-((y - 0.94) / 0.025) ** 2)
    hgt = np.clip(np.maximum(hgt, edge * 0.8), 0, 1)
    return hgt


def cord_tex(size=256):
    x = np.linspace(0, 1, size, endpoint=False)[None, :]; y = np.linspace(0, 1, size, endpoint=False)[:, None]
    strands = 0.5 + 0.5 * np.sin(2 * np.pi * (x * 3 + y * 1))
    strands = strands ** 0.6
    fine = 0.5 + 0.5 * np.sin(2 * np.pi * (x * 24 - y * 9))
    return np.clip(0.8 * strands + 0.2 * fine, 0, 1)


def write_png(path, arr):
    arr = np.asarray(arr)
    if arr.ndim == 2: arr = np.stack([arr] * 3, axis=2)
    a8 = (np.clip(arr, 0, 1) * 255 + 0.5).astype(np.uint8)
    h, w, c = a8.shape
    raw = b''.join(b'\x00' + a8[i].tobytes() for i in range(h))
    def chunk(t, d): return struct.pack('>I', len(d)) + t + d + struct.pack('>I', zlib.crc32(t + d) & 0xffffffff)
    ct = {3: 2, 4: 6}[c]
    png = b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, ct, 0, 0, 0)) + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b'')
    pathlib.Path(path).parent.mkdir(parents=True, exist_ok=True); open(path, 'wb').write(png)


# ───────────────────────── 组装、导出 ─────────────────────────

def new_meshes(): return {k: Mesh() for k in MAT}


def main():
    pieces = {}   # bone → meshes
    rig = dict(modelSize=MODEL_SIZE, chains=[], caps=[], palmCaps=0)
    root = new_meshes(); palm(root); wrist(root); pieces['root'] = root
    pc = palm_caps(); rig['caps'] += pc; rig['palmCaps'] = len(pc)
    rig['caps'].append(dict(bone='root', a=[0, 0.0004, -0.104], b=[0, 0.0004, -0.072], r=0.0262))      # 小臂 + 腕箍
    rig['caps'].append(dict(bone='root', a=[0, 0.0005, -0.066], b=[0, 0.0005, -0.046], r=0.0195))      # 圆颈
    chains = [THUMB] + FINGERS
    for f, ch in enumerate(chains):
        if f == 0:
            fwd, up = np.array(ch['fwd'], float), np.array(ch['up'], float)
            bend, rest = BEND_T, REST_T
        else:
            yaw = math.radians(ch['yaw'])
            fwd, up = np.array([math.sin(yaw), 0, math.cos(yaw)]), np.array([0, 1.0, 0])
            bend, rest = BEND_F, REST_F
        fwd /= np.linalg.norm(fwd); up = up - fwd * np.dot(up, fwd); up /= np.linalg.norm(up)
        rig['chains'].append(dict(name=ch['name'], base=list(ch['base']), fwd=fwd.tolist(), up=up.tolist(), len=list(ch['L']), r=list(ch['R']),
                                  bend=[float(x) for row in bend for x in row], rest=[float(x) for row in rest for x in row], ring=[], poke=[]))
        rings = []
        for k in range(3):
            m = new_meshes()
            r0 = ch['R'][k]; r1 = ch['R'][k + 1] if k < 2 else ch['tip']
            segment(ch['L'][k], r0, r1, k == 2, ch['tip'], m, rings)
            bone = f'f{f}s{k}'; pieces[bone] = m
            if k < 2:
                rig['caps'].append(dict(bone=bone, a=[0, 0, 0], b=[0, 0, ch['L'][k]], r=r0 * 1.04))
            else:
                rig['caps'].append(dict(bone=bone, a=[0, 0, 0], b=[0, 0, ch['L'][k] - ch['tip']], r=max(r0, ch['tip'] * 1.12) * 1.04))
        rig['chains'][-1]['ring'] = [float(x) for x in rings[0]]
        rig['chains'][-1]['poke'] = [0.0, 0.0006, ch['L'][2] - ch['tip'] * 0.15]
        rig['caps'].append(dict(bone=f'f{f}s2', a=[float(x) for x in rings[0]], b=[float(x) for x in rings[0]], r=0.0029))
    # 网格写成二进制：每块 = 骨骼名、材质号、顶点（位置 3 + 法线 3 + UV 2）、三角形
    out = bytearray(b'WHND'); blocks = []
    nv = 0
    for bone, ms in pieces.items():
        for mname, m in ms.items():
            arr = m.arrays()
            if arr is None: continue
            blocks.append((bone, MAT[mname], arr)); nv += len(arr[0])
    out += struct.pack('<i', len(blocks))
    for bone, mid, (V, N, UV, T) in blocks:
        if bone == 'root' and mid == 0:   # 手掌 + 腕颈：平面投影（木纹是木料里的直线，不跟着手掌变宽而漂；按圈展开会斜着打旋像毛皮）
            UV = np.stack([V[:, 0], V[:, 2]], axis=1) / UVS
        if mid in (0, 1):   # 木头 / 指甲：每块骨骼的木纹错开位置，相邻两节不会是同一段纹路
            h = zlib.crc32(bone.encode()) ; UV = UV + np.array([(h % 997) / 997.0, (h // 997 % 991) / 991.0])
        elif mid == 5: UV = UV * (UVS / CUFF_UVS)
        bb = bone.encode('utf-8'); out += struct.pack('<i', len(bb)) + bb + struct.pack('<ii', mid, len(V))
        data = np.concatenate([V, N, UV], axis=1).astype('<f4'); out += data.tobytes()
        out += struct.pack('<i', len(T)) + T.astype('<i4').tobytes()
    d = OUT / 'woodhand'; d.mkdir(parents=True, exist_ok=True)
    (d / 'mesh.bytes').write_bytes(bytes(out))
    (d / 'rig.json').write_text(json.dumps(rig, indent=1, ensure_ascii=False))
    print(f'网格 {len(blocks)} 块，顶点 {nv}，三角形 {sum(len(b[2][3]) for b in blocks)}；手长（手腕→中指根）{MODEL_SIZE * 100:.1f} 厘米')
    # 枫木贴图（颜色 / 法线 / 光滑度）由 Tools/woodhand_wood_tex.py 用扫描图加工，这里不再程序生成
    write_png(OUT / 'woodhand_cuff' / 'normal.png', cuff_tex()); write_png(OUT / 'woodhand_cord' / 'normal.png', cord_tex())
    print('贴图已写出')


if __name__ == '__main__':
    main()
