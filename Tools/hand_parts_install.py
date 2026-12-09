"""木偶手部件（hand_palm / hand_seg / hand_tip / hand_wrist）从 P2 流水线成品装进游戏：
  Blender -b -P Tools/hand_parts_install.py -- hand_palm [hand_seg ...]
对每个部件（必须已经 p2_finalize 通过，ArtSource/ModelsP2/<名>/final/report.json pass=true）：
  final/lod0.fbx → Resources/Parts/<名>/mesh0.fbx（近处）      final/lod1.fbx → mesh.fbx（远处）
  final/albedo.png → albedo.png
  normal.png：颜色的亮度图（Unity 导入时转法线，木纹、雕刻、錾花有一点真实的凹凸受光）
  mask.png：逐像素金属度 / 光滑度（URP Lit 的 _MetallicGlossMap：R = 金属度，A = 光滑度），从颜色里认材质：
     黄铜（饱和的金黄色）= 金属、很亮；枫木（浅、饱和度低）= 清漆柔光；红褐漆木（暗红）= 亮漆；红绳（鲜红）= 哑光。
  这样铜件是金属反光、木头是清漆的柔光，不会整只手一个塑料感（12-08 用户：木偶手要精致，不能廉价）。"""
import sys, os, json, shutil, pathlib
import bpy, numpy as np

ROOT = pathlib.Path(__file__).resolve().parents[1]
P2 = ROOT / 'ArtSource' / 'ModelsP2'
DST = ROOT / 'Assets' / '_Brawl' / 'Resources' / 'Parts'


def load(path):
    img = bpy.data.images.load(str(path))
    w, h = img.size
    a = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    bpy.data.images.remove(img)
    return a


def save(arr, path):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(pathlib.Path(path).stem, w, h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = 'Non-Color'
    img.pixels[:] = arr.astype(np.float32).ravel()
    img.filepath_raw = str(path); img.file_format = 'PNG'; img.save()
    bpy.data.images.remove(img)


def bleed(rgb):
    """出血：贴图里各块 UV 之间的纯黑空隙，用旁边那块的颜色填满（金字塔：逐级缩小时只平均有颜色的像素，再逐级放大回来填空）。
    不填的话：远处的多级缩小图会把黑边渗进木纹；用亮度做的法线贴图会在黑边上形成“悬崖”，光一照就是一道道黑刷痕。"""
    bg = rgb.sum(axis=-1) < 0.03
    w = (~bg).astype(np.float32)
    levels = [(rgb * w[..., None], w)]
    while min(levels[-1][1].shape) > 1:
        c, m = levels[-1]; h, wd = m.shape; h2, w2 = h // 2 * 2, wd // 2 * 2
        c = c[:h2, :w2]; m = m[:h2, :w2]
        c2 = c.reshape(h2 // 2, 2, w2 // 2, 2, 3).sum(axis=(1, 3)); m2 = m.reshape(h2 // 2, 2, w2 // 2, 2).sum(axis=(1, 3))
        levels.append((c2, m2))
    col = levels[-1][0] / np.maximum(levels[-1][1], 1e-6)[..., None]
    for c, m in reversed(levels[:-1]):
        h, wd = m.shape
        up = np.repeat(np.repeat(col, 2, axis=0), 2, axis=1)
        up = np.pad(up, ((0, max(0, h - up.shape[0])), (0, max(0, wd - up.shape[1])), (0, 0)), mode='edge')[:h, :wd]
        has = m > 0
        col = np.where(has[..., None], c / np.maximum(m, 1e-6)[..., None], up)
    out = np.where(bg[..., None], col, rgb)
    return out.astype(np.float32), float(bg.mean())


def hsv(rgb):
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    mx = np.max(rgb, axis=-1); mn = np.min(rgb, axis=-1); d = mx - mn + 1e-6
    hue = np.where(mx == r, ((g - b) / d) % 6, np.where(mx == g, (b - r) / d + 2, (r - g) / d + 4)) * 60.0
    sat = np.where(mx > 1e-4, (mx - mn) / (mx + 1e-6), 0)
    return hue, sat, mx


def install(name):
    fin = P2 / name / 'final'
    rep = json.loads((fin / 'report.json').read_text()) if (fin / 'report.json').exists() else {}
    if not rep.get('pass'):
        print(name, '没有通过收尾检查，不装'); return False
    out = DST / name; out.mkdir(parents=True, exist_ok=True)
    shutil.copy(fin / 'lod0.fbx', out / 'mesh0.fbx'); shutil.copy(fin / 'lod1.fbx', out / 'mesh.fbx')
    a = load(fin / 'albedo.png'); rgb, gap = bleed(a[..., :3])
    save(np.dstack([rgb, np.ones(rgb.shape[:2], np.float32)]), out / 'albedo.png')   # 出过血的颜色贴图
    lum = rgb @ np.array([0.299, 0.587, 0.114], dtype=np.float32)
    nrm = np.dstack([lum, lum, lum, np.ones_like(lum)]); save(nrm, out / 'normal.png')
    hue, sat, val = hsv(rgb)
    brass = (hue > 30) & (hue < 62) & (sat > 0.45) & (val > 0.35)
    lacquer = ((hue < 25) | (hue > 330)) & (val < 0.45) & (sat > 0.35)
    cord = ((hue < 15) | (hue > 340)) & (val >= 0.45) & (sat > 0.6)
    metal = np.where(brass, 0.9, 0.0)
    smooth = np.full(lum.shape, 0.42, np.float32)           # 枫木：手工擦的清漆，柔光
    smooth = np.where(lacquer, 0.72, smooth)                 # 红褐漆木：亮漆
    smooth = np.where(cord, 0.18, smooth)                    # 红丝绳：哑
    smooth = np.where(brass, 0.74, smooth)                   # 黄铜：抛光
    mask = np.dstack([metal, metal, metal, smooth]); save(mask, out / "mask.png")   # G、B 也写黄铜：当发光遮罩用（识别反馈时只亮铜件）
    tot = lum.size
    print(f'{name}: 装好  黑缝 {gap * 100:.1f}% 已填  黄铜 {brass.sum() / tot * 100:.1f}%  漆木 {lacquer.sum() / tot * 100:.1f}%  红绳 {cord.sum() / tot * 100:.1f}%  → {out}')
    return True


names = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
for n in names:
    install(n)
