"""木偶手的枫木贴图：用 Poly Haven「White Maple Veneer」（CC0，作者 Jenelle van Heerden）4K 扫描图加工。
原图 4096 像素 = 1 米实物；这里按真实尺寸截 25 厘米见方（1024 像素）一块，交叉混合做成上下左右无缝，
转 90° 让纹理顺着 v（手指长度方向），再把生木白调成上过琥珀清漆的蜂蜜枫木色。
输出到 Assets/_Brawl/Resources/Parts/woodhand_wood/：
  albedo.png  颜色（sRGB）
  nrm.png     法线（OpenGL 约定，和 Unity 一致；转 90° 时 R/G 分量跟着换）
  mask.png    R 金属度 0 / G 发光 0 / A 光滑度（清漆面亮、纹路处略哑）
用法：python3 Tools/woodhand_wood_tex.py <原图目录>（目录里放 white_maple_veneer_{diff,nor_gl,rough}_4k.png）
"""
import sys, pathlib
import numpy as np
from PIL import Image

SRC = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else '/tmp/sb_dl/maple')
OUT = pathlib.Path(__file__).resolve().parent.parent / 'Assets/_Brawl/Resources/Parts/woodhand_wood'
N, B = 1024, 200            # 成品边长；交叉混合带宽
X0, Y0 = 1400, 1700          # 截取位置（挑了一块带山纹的地方）


def load(name, mode):
    im = Image.open(SRC / f'white_maple_veneer_{name}_4k.png').convert(mode)
    a = np.asarray(im, dtype=np.float32) / 255.0
    return a[Y0:Y0 + N + B, X0:X0 + N + B]


def seamless(a):
    """把 (N+B)² 的块做成 N² 的无缝块：开头 B 像素和越过末尾的那 B 像素交叉混合。"""
    w = np.linspace(0, 1, B, dtype=np.float32); w = w * w * (3 - 2 * w)
    shape = (B,) + (1,) * (a.ndim - 1)
    a = a.copy()
    a[:B] = a[N:N + B] * (1 - w.reshape(shape)) + a[:B] * w.reshape(shape)
    a = a[:N]
    a[:, :B] = a[:, N:N + B] * (1 - w.reshape((1, B) + (1,) * (a.ndim - 2))) + a[:, :B] * w.reshape((1, B) + (1,) * (a.ndim - 2))
    return a[:, :N]


def main():
    diff, nor, rough = load('diff', 'RGB'), load('nor_gl', 'RGB'), load('rough', 'L')
    diff, nor, rough = seamless(diff), seamless(nor), seamless(rough)
    # 转置：原图纹理横走 → 改成竖走（v 方向）。新 u = -旧 v，新 v = -旧 u，所以法线 R' = -G，G' = -R
    diff = diff.transpose(1, 0, 2); rough = rough.T
    n = nor.transpose(1, 0, 2) * 2 - 1
    n = np.stack([-n[..., 1], -n[..., 0], n[..., 2]], axis=2)
    # 法线也顺纹理抹一遍（扫描噪点放大后像毛刷），只留顺纹的细沟
    fv = np.fft.fftfreq(N)[:, None]; fu = np.fft.fftfreq(N)[None, :]
    g = np.exp(-((2 * np.pi * fv * 7) ** 2 + (2 * np.pi * fu * 0.7) ** 2) / 2)
    for c in range(2): n[..., c] = np.real(np.fft.ifft2(np.fft.fft2(n[..., c]) * g))
    n /= np.linalg.norm(n, axis=2, keepdims=True) + 1e-6

    # 颜色：按原图亮度的相对深浅，映射到蜂蜜枫木的亮 / 暗两色（纹路处偏琥珀），保留原图一点点色差
    lum = diff @ np.array([0.299, 0.587, 0.114], np.float32)
    # 扫描图里有细小斑点，放大后像刷子痕：顺着纹理方向（竖向）抹 7 像素、横向几乎不抹，斑点连成真木头那种连续细纹线
    fv = np.fft.fftfreq(N)[:, None]; fu = np.fft.fftfreq(N)[None, :]
    lum = np.real(np.fft.ifft2(np.fft.fft2(lum) * np.exp(-((2 * np.pi * fv * 7) ** 2 + (2 * np.pi * fu * 0.7) ** 2) / 2))).astype(np.float32)
    z = (lum - lum.mean()) / (lum.std() + 1e-6)
    # 细纹线：亮度减去 12 像素（≈3 毫米）模糊后的高通部分，单独加深——大块色差保持柔和，细直纹看得清
    k = np.fft.fftfreq(N)[:, None] ** 2 + np.fft.fftfreq(N)[None, :] ** 2
    blur = np.real(np.fft.ifft2(np.fft.fft2(lum) * np.exp(-k * (2 * np.pi * 12) ** 2 / 2)))
    hp = (lum - blur) / ((lum - blur).std() + 1e-6)
    light = np.array([0.955, 0.835, 0.665], np.float32); dark = np.array([0.80, 0.585, 0.385], np.float32)   # 浅奶油桃色枫木（设计图 A）
    t = (0.20 + 0.10 * np.tanh(-z * 0.75) + 0.14 * np.tanh(-hp * 0.9))[..., None]   # 柔和底色 + 清楚的细纹线
    col = light * (1 - t) + dark * t
    # 清漆光滑度：整体亮（≈0.8），原图粗糙处、深色纹路处略哑
    r = (rough - rough.mean()) / (rough.std() + 1e-6)
    smooth = np.clip(0.80 - 0.04 * r - 0.04 * np.clip(-z, 0, 2), 0.66, 0.88)

    OUT.mkdir(parents=True, exist_ok=True)
    Image.fromarray((np.clip(col, 0, 1) * 255 + .5).astype(np.uint8)).save(OUT / 'albedo.png', optimize=True)
    Image.fromarray(((n * 0.5 + 0.5) * 255 + .5).astype(np.uint8)).save(OUT / 'nrm.png', optimize=True)
    m = np.zeros((N, N, 4), np.float32); m[..., 3] = smooth
    Image.fromarray((m * 255 + .5).astype(np.uint8)).save(OUT / 'mask.png', optimize=True)
    print('枫木贴图已写出：', OUT, '光滑度', float(smooth.min()), float(smooth.mean()), float(smooth.max()))


if __name__ == '__main__':
    main()
