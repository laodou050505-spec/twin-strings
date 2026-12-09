using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace StringBrawl
{
    // VR 夜场的建筑和道具（全部按真实构造拆零件建：砖墙带壁柱和圈梁、工字钢梁带加劲板、方形桁架带腹杆、脚手架看台带立杆横杆斜撑扣件……）
    public static partial class SBHallBuild
    {
        static Quaternion Face(Vector3 n) => Quaternion.LookRotation(n, UP);

        // ───────── 墙：砖墙面 + 水泥勒脚 + 顶部圈梁 + 砖壁柱（柱脚、柱帽） ─────────
        static void Room()
        {
            Wall(new Vector3(X0, 0, Z0), new Vector3(X0, 0, Z1), Vector3.right, "L", new[] { -3.5f, 0f, 3.5f, 7.5f });
            Wall(new Vector3(X1, 0, Z0), new Vector3(X1, 0, Z1), Vector3.left, "R", new[] { -3.5f, 0f, 3.5f, 7.5f });
            Wall(new Vector3(X0, 0, Z0), new Vector3(X1, 0, Z0), Vector3.forward, "B", new[] { 2.2f, 5.2f });
            Wall(new Vector3(X0, 0, Z1), new Vector3(X1, 0, Z1), Vector3.back, "F", new[] { -6.25f, -3.25f, 3.25f, 6.25f });
        }
        static void Wall(Vector3 a, Vector3 b, Vector3 n, string z, float[] pils)
        {
            var w = Geo("wall" + z, "brick", 1.5f);
            w.Quad(a + UP * BASE, b + UP * BASE, b + UP * BAND, a + UP * BAND, n);
            var c = Geo("band" + z, "conc", 2.5f, 0.6f);
            var rot = Face(n); float L = (b - a).magnitude; var mid = (a + b) / 2f;
            c.Box(mid + n * 0.03f + UP * (BASE / 2f), new Vector3(L, BASE, 0.06f), rot);
            c.Box(mid + n * 0.06f + UP * ((BAND + CEIL) / 2f), new Vector3(L, CEIL - BAND, 0.12f), rot);
            var along = (b - a).normalized; float a0 = Vector3.Dot(a, along);
            var p = Geo("pil" + z, "pil", 1.5f);
            foreach (var s in pils)
            {
                var q = a + along * (s - a0);
                p.Box(q + n * 0.1f + UP * ((BASE + BAND) / 2f), new Vector3(0.56f, BAND - BASE, 0.2f), rot);
                c.Box(q + n * 0.13f + UP * ((BASE + 0.08f) / 2f), new Vector3(0.66f, BASE + 0.08f, 0.26f), rot);
                c.Box(q + n * 0.13f + UP * (BAND - 0.09f), new Vector3(0.66f, 0.18f, 0.26f), rot);
            }
        }

        // ───────── 顶：混凝土楼板 + 工字钢梁 + 螺旋风管 / 矩形风管 + 电缆桥架 ─────────
        static void Ceiling()
        {
            var c = Geo("ceil", "ceil", 3f, 0.4f);
            c.Quad(new Vector3(X0, CEIL, Z0), new Vector3(X1, CEIL, Z0), new Vector3(X1, CEIL, Z1), new Vector3(X0, CEIL, Z1), Vector3.down);
            var st = Geo("beams", "steel", 1.2f, 0.5f);
            foreach (float z in new[] { -5f, -2f, 1f, 4f, 7f, 10f })
            {
                IBeam(st, new Vector3(X0 + 0.12f, CEIL - 0.225f, z), new Vector3(X1 - 0.12f, CEIL - 0.225f, z), 0.45f, 0.2f, 0.018f, 0.011f);
                foreach (float x in new[] { X0 + 0.07f, X1 - 0.07f }) st.Box(new Vector3(x, CEIL - 0.47f, z), new Vector3(0.14f, 0.04f, 0.3f), Quaternion.identity);   // 梁头支座钢板
            }
            // 螺旋风管（镀锌，直径 0.6）：沿 z 走，接缝每 1.5 米一圈，吊杆 + 抱箍挂在钢梁下
            var du = Geo("duct", "galv", 1.2f, 0.5f); float dx = -4.6f, dy = 4.28f, dr = 0.3f;
            du.Cyl(new Vector3(dx, dy, Z0 + 0.15f), new Vector3(dx, dy, Z1 - 0.15f), dr, 24, true);
            for (float z = Z0 + 0.9f; z < Z1 - 0.4f; z += 1.5f) du.Cyl(new Vector3(dx, dy, z - 0.035f), new Vector3(dx, dy, z + 0.035f), dr + 0.01f, 24, false);
            var rod = Geo("rods", "steel", 0.5f, 0.2f);
            foreach (float z in new[] { -5f, -2f, 1f, 4f, 7f, 10f })
            {
                foreach (int s in new[] { -1, 1 }) rod.Cyl(new Vector3(dx + s * (dr + 0.015f), CEIL - 0.45f, z), new Vector3(dx + s * (dr + 0.015f), dy, z), 0.006f, 6);
                var strap = new List<Vector3>();
                for (int k = 0; k <= 12; k++) { float an = Mathf.PI * k / 12f; strap.Add(new Vector3(dx + Mathf.Cos(an) * (dr + 0.012f), dy - Mathf.Sin(an) * (dr + 0.012f), z)); }
                rod.Tube(strap, 0.008f, 4);
            }
            // 矩形风管（0.9 × 0.5）：法兰每 1.2 米一圈，吊架是两根吊杆 + 底下一根角钢
            float rx = 4.8f, ry = 4.3f;
            du.Box(new Vector3(rx, ry, (Z0 + Z1) / 2f), new Vector3(0.9f, 0.5f, Z1 - Z0 - 0.3f), Quaternion.identity);
            for (float z = Z0 + 0.8f; z < Z1 - 0.4f; z += 1.2f)
            {
                du.Box(new Vector3(rx, ry + 0.265f, z), new Vector3(0.96f, 0.03f, 0.04f), Quaternion.identity);
                du.Box(new Vector3(rx, ry - 0.265f, z), new Vector3(0.96f, 0.03f, 0.04f), Quaternion.identity);
                du.Box(new Vector3(rx - 0.465f, ry, z), new Vector3(0.03f, 0.56f, 0.04f), Quaternion.identity);
                du.Box(new Vector3(rx + 0.465f, ry, z), new Vector3(0.03f, 0.56f, 0.04f), Quaternion.identity);
            }
            foreach (float z in new[] { -5f, -2f, 1f, 4f, 7f, 10f })
            {
                foreach (int s in new[] { -1, 1 }) rod.Cyl(new Vector3(rx + s * 0.55f, CEIL - 0.45f, z + 0.3f), new Vector3(rx + s * 0.55f, ry - 0.3f, z + 0.3f), 0.006f, 6);
                rod.Box(new Vector3(rx, ry - 0.29f, z + 0.3f), new Vector3(1.2f, 0.04f, 0.04f), Quaternion.identity);
            }
            // 电缆桥架：两侧墙上 4.05 米高，梯形桥架（两根边梁 + 横档），里面放几根电缆，托臂伸出墙
            var tray = Geo("tray", "galv", 0.8f, 0.3f); var cab = Geo("cables", "rubber", 0f, 0.2f);
            foreach (float wx in new[] { X0, X1 })
            {
                float sx = Mathf.Sign(-wx), cx = wx + sx * 0.38f, ty = 4.02f;
                foreach (int e in new[] { -1, 1 }) tray.Box(new Vector3(cx + e * 0.15f, ty, (Z0 + Z1) / 2f), new Vector3(0.012f, 0.08f, Z1 - Z0 - 0.3f), Quaternion.identity);
                for (float z = Z0 + 0.3f; z < Z1 - 0.2f; z += 0.3f) tray.Box(new Vector3(cx, ty - 0.03f, z), new Vector3(0.3f, 0.015f, 0.03f), Quaternion.identity);
                for (float z = Z0 + 0.8f; z < Z1 - 0.2f; z += 1.5f) tray.Box(new Vector3(wx + sx * 0.22f, ty - 0.05f, z), new Vector3(0.44f, 0.03f, 0.04f), Quaternion.identity);   // 托臂
                for (int k = 0; k < 4; k++)
                {
                    var pts = new List<Vector3>(); float off = -0.1f + k * 0.065f;
                    for (float z = Z0 + 0.2f; z < Z1 - 0.1f; z += 0.6f) pts.Add(new Vector3(cx + off + Mathf.Sin(z * 1.7f + k) * 0.01f, ty - 0.005f + k % 2 * 0.012f, z));
                    cab.Tube(pts, 0.011f + k % 2 * 0.004f, 6);
                }
            }
        }
        static void IBeam(SBGeo g, Vector3 a, Vector3 b, float h, float w, float tf, float tw)
        {
            var d = b - a; float L = d.magnitude; var rot = Quaternion.LookRotation(d / L, UP); var c = (a + b) / 2f;
            g.Box(c + UP * (h / 2f - tf / 2f), new Vector3(w, tf, L), rot);
            g.Box(c - UP * (h / 2f - tf / 2f), new Vector3(w, tf, L), rot);
            g.Box(c, new Vector3(tw, h - 2f * tf, L), rot);
            for (float s = 0.75f; s < L - 0.4f; s += 1.5f)
            {
                var p = a + d / L * s;
                foreach (int sg in new[] { -1, 1 }) g.Box(p + rot * new Vector3(sg * (w / 4f + tw / 4f), 0, 0), new Vector3(w / 2f - tw / 2f - 0.004f, h - 2f * tf, 0.01f), rot);
            }
        }

        // ───────── 方形桁架（6.4 米见方，下弦 4.0 米高）+ 电动葫芦 + 帕灯（打擂台的暖白光 + 打观众的彩色光） ─────────
        static void Truss()
        {
            var al = Geo("truss", "alu", 0f, 0.3f); var bk = Geo("hoist", "black", 0f, 0.3f);
            float y = 4.0f, hs = 3.2f, s = 0.29f;
            var cs = new[] { new Vector3(-hs, y, -hs), new Vector3(hs, y, -hs), new Vector3(hs, y, hs), new Vector3(-hs, y, hs) };
            for (int i = 0; i < 4; i++)
            {
                var a = cs[i]; var b = cs[(i + 1) % 4]; var d = (b - a).normalized;
                TrussSeg(al, a + d * (s / 2f + 0.02f), b - d * (s / 2f + 0.02f), s);
                al.Box(a + UP * (s / 2f), new Vector3(s + 0.04f, s + 0.04f, s + 0.04f), Quaternion.identity);   // 转角盒
                // 电动葫芦：楼板上的吊点钢板 → 链条 → 葫芦机身 → 吊钩挂桁架
                var hp = a + UP * (s + 0.02f);
                bk.Box(new Vector3(a.x, CEIL - 0.01f, a.z), new Vector3(0.3f, 0.02f, 0.3f), Quaternion.identity);
                Chain(bk, new Vector3(a.x, CEIL - 0.02f, a.z), new Vector3(a.x, 4.72f, a.z), 0.045f);
                bk.Box(new Vector3(a.x, 4.6f, a.z), new Vector3(0.22f, 0.24f, 0.32f), Quaternion.identity);
                bk.Lathe(new Vector3(a.x, 4.48f, a.z), new[] { new Vector2(0.06f, 0f), new Vector2(0.06f, 0.05f) }, 12);
                Chain(bk, new Vector3(a.x, 4.48f, a.z), hp + UP * 0.05f, 0.04f);
                bk.Tube(HookPts(hp + UP * 0.05f), 0.012f, 6);
            }
            // 帕灯：每条边中间一盏打擂台（暖白），两边各一盏打观众（左品红、右冰蓝、前琥珀、后暖橙）
            var tgt = new Vector3(0, 1.15f, 0);
            var side = new[] { (new Vector3(0, 0, -hs), new Color(1f, .6f, .3f), new Vector3(0, 1.6f, -5.0f)), (new Vector3(hs, 0, 0), new Color(.3f, .55f, 1f), new Vector3(5.0f, 1.8f, 0f)),
                               (new Vector3(0, 0, hs), new Color(1f, .5f, .18f), new Vector3(0, 1.6f, 5.2f)), (new Vector3(-hs, 0, 0), new Color(1f, .2f, .55f), new Vector3(-5.0f, 1.8f, 0f)) };
            int n = 0;
            foreach (var (mid, col, crowd) in side)
            {
                var along = Vector3.Cross(UP, mid.normalized);
                var p0 = mid + UP * (y - 0.26f);
                Par(p0, (tgt - p0).normalized, "lens", new Color(1f, .92f, .8f), 26f, 26f, false, n++);
                foreach (int k in new[] { -1, 1 })
                {
                    var p = p0 + along * k * 1.7f; var t = crowd + along * k * 2.2f;
                    Par(p, (t - p).normalized, "lensC", col, 22f, 34f, true, n++);
                }
            }
        }
        static void TrussSeg(SBGeo g, Vector3 a, Vector3 b, float s)
        {
            var d = (b - a).normalized; float L = (b - a).magnitude; var sd = Vector3.Cross(UP, d);
            Vector3 Ch(int k) => sd * ((k & 1) == 0 ? -s / 2f : s / 2f) + UP * ((k & 2) == 0 ? 0f : s);
            for (int k = 0; k < 4; k++) g.Cyl(a + Ch(k), b + Ch(k), 0.024f, 10, true);
            int seg = Mathf.Max(1, Mathf.RoundToInt(L / s)); int[,] faces = { { 0, 1 }, { 2, 3 }, { 0, 2 }, { 1, 3 } };
            for (int f = 0; f < 4; f++)
                for (int q = 0; q < seg; q++)
                {
                    int ka = faces[f, q % 2], kb = faces[f, (q + 1) % 2];
                    g.Cyl(a + d * (L * q / seg) + Ch(ka), a + d * (L * (q + 1) / seg) + Ch(kb), 0.009f, 6, false);
                }
        }
        /// <summary>链条：一节横一节竖的椭圆环。</summary>
        static void Chain(SBGeo g, Vector3 a, Vector3 b, float link)
        {
            var d = b - a; float L = d.magnitude; int n = Mathf.Max(1, Mathf.FloorToInt(L / (link * 0.75f)));
            var rot = Quaternion.FromToRotation(UP, d / L);
            for (int i = 0; i < n; i++)
            {
                var c = a + d * ((i + 0.5f) / n); var q = rot * Quaternion.Euler(0, i % 2 * 90f, 0);
                var pts = new List<Vector3>();
                for (int k = 0; k < 10; k++) { float an = k * Mathf.PI * 2f / 10f; pts.Add(c + q * new Vector3(Mathf.Cos(an) * link * 0.32f, Mathf.Sin(an) * link * 0.55f, 0)); }
                g.Tube(pts, link * 0.09f, 4, true);
            }
        }
        static List<Vector3> HookPts(Vector3 top)
        {
            var l = new List<Vector3> { top + UP * 0.05f, top };
            for (int k = 0; k <= 8; k++) { float an = Mathf.PI * k / 8f; l.Add(top + new Vector3(0, -0.04f - Mathf.Sin(an) * 0.04f, 0) + new Vector3(Mathf.Cos(an) * 0.04f - 0.04f, 0, 0)); }
            return l;
        }
        /// <summary>帕灯：桁架上的卡扣 + U 形吊架 + 灯筒（后盖、散热筋、前圈）+ 镜片；加一盏烘焙聚光灯和一根光柱。</summary>
        static void Par(Vector3 pos, Vector3 aim, string lens, Color col, float intensity, float angle, bool crowd, int idx)
        {
            var bk = Geo("fixtures", "black", 0f, 0.3f); var ln = Geo("lens_" + lens, lens, 0f, 0.2f, false);
            var rh = Vector3.Cross(UP, new Vector3(aim.x, 0, aim.z).sqrMagnitude > 1e-4f ? new Vector3(aim.x, 0, aim.z).normalized : Vector3.forward).normalized;
            var rotH = Quaternion.LookRotation(Vector3.Cross(rh, UP), UP);
            bk.Box(pos + UP * 0.235f, new Vector3(0.06f, 0.07f, 0.09f), rotH);   // 卡扣
            bk.Cyl(pos + UP * 0.2f, pos + UP * 0.16f, 0.012f, 8);
            bk.Box(pos + UP * 0.15f, new Vector3(0.3f, 0.02f, 0.04f), rotH);
            foreach (int s in new[] { -1, 1 }) { bk.Box(pos + rh * s * 0.14f + UP * 0.07f, new Vector3(0.02f, 0.18f, 0.04f), rotH); bk.Cyl(pos + rh * s * 0.15f, pos + rh * s * 0.11f, 0.02f, 10); }
            var save = bk.M; bk.M = Matrix4x4.TRS(pos - aim * 0.16f, Quaternion.FromToRotation(UP, aim), Vector3.one);
            bk.Lathe(Vector3.zero, new[] { new Vector2(0.02f, 0f), new Vector2(0.07f, 0.02f), new Vector2(0.1f, 0.06f), new Vector2(0.105f, 0.08f), new Vector2(0.105f, 0.3f), new Vector2(0.118f, 0.3f), new Vector2(0.118f, 0.33f), new Vector2(0.1f, 0.335f) }, 20, 0, false, true);
            for (float r = 0.09f; r < 0.17f; r += 0.022f) bk.Lathe(Vector3.zero, new[] { new Vector2(0.105f, r), new Vector2(0.112f, r + 0.006f), new Vector2(0.105f, r + 0.012f) }, 20, 0, false, false);   // 散热筋
            // 灯口：镜片上三圈螺纹棱（菲涅尔透镜的样子）+ 一副十字防护网，正对着看是一盏灯，不是一块光秃秃的白圆片
            foreach (float r in new[] { 0.034f, 0.06f, 0.085f }) bk.Lathe(Vector3.zero, new[] { new Vector2(r - 0.0035f, 0.3235f), new Vector2(r, 0.327f), new Vector2(r + 0.0035f, 0.3235f) }, 20, 0, false, false);
            bk.Cyl(new Vector3(-0.112f, 0.336f, 0), new Vector3(0.112f, 0.336f, 0), 0.003f, 6); bk.Cyl(new Vector3(0, 0.336f, -0.112f), new Vector3(0, 0.336f, 0.112f), 0.003f, 6);
            bk.M = save;
            var lsave = ln.M; ln.M = Matrix4x4.TRS(pos - aim * 0.16f, Quaternion.FromToRotation(UP, aim), Vector3.one);
            ln.Lathe(Vector3.zero, new[] { new Vector2(0.1f, 0.315f), new Vector2(0.1f, 0.322f) }, 20, 0, true, false);
            ln.M = lsave;
            AddLight("帕灯 " + idx, LightType.Spot, pos + aim * 0.2f, aim, crowd ? col : new Color(1f, .93f, .82f), intensity, 14f, angle, 0.08f);
            // 打台面的四盏主光不画光柱：玩家就站在这几道光的路径上，抬头会顺着光柱往里看，几层叠在一起成了一块白斑
            if (!crowd) return;
            // 光柱：圆台网格（不封口），沿光柱渐隐 + 软边
            float L = crowd ? 6.5f : 3.6f, r0 = 0.1f, r1 = r0 + L * Mathf.Tan(angle * 0.5f * Mathf.Deg2Rad) * 0.85f;
            var cg = new SBGeo(); cg.Lathe(Vector3.zero, new[] { new Vector2(r0, 0f), new Vector2(r1, L) }, 24, 0, false, false);
            var key = crowd ? "beam_" + ColorUtility.ToHtmlStringRGB(col) : "beam_white";
            if (!mats.TryGetValue(key, out var bm))
            {
                bm = FxMat(key, "StringBrawl/HallFx", m => { m.SetFloat("_Kind", 1f); m.SetColor("_Color", (crowd ? col : new Color(1f, .9f, .75f)) * (crowd ? 0.16f : 0.1f)); m.SetFloat("_Bright", 1f); });
            }
            var go = Fx("光柱 " + idx, cg.Mesh(), bm);
            go.transform.localPosition = pos + aim * 0.18f; go.transform.localRotation = Quaternion.FromToRotation(UP, aim);
            hs.beams.Add(go.transform); hs.beamR.Add(go.GetComponent<Renderer>()); hs.beamCrowd.Add(crowd);
        }

        // ───────── 吊灯：一副巨大的提线木偶十字木架（主杆 + 横杆 + 车削木球头），用链条吊在楼板上，杆头垂下爱迪生灯泡；运行时从这里垂提线到擂台钢台 ─────────
        static void Chandelier()
        {
            float y = 3.25f;
            var wd = Geo("chand", "dwood", 0.6f, 0.5f); var br = Geo("chandBrass", "brass", 0f, 0.2f); var bk = Geo("hoist", "black", 0f, 0.3f);
            var cord = Geo("cords", "rubber", 0f, 0.1f); var bulb = Geo("bulbs", "bulb", 0f, 0.15f, false);
            wd.Box(new Vector3(0, y, 0), new Vector3(1.9f, 0.12f, 0.12f), Quaternion.identity);             // 主杆（左右）
            wd.Box(new Vector3(0, y + 0.12f, 0.1f), new Vector3(0.12f, 0.12f, 1.4f), Quaternion.identity);   // 横杆（前后）
            wd.Box(new Vector3(0, y - 0.42f, -0.55f), new Vector3(0.9f, 0.08f, 0.08f), Quaternion.identity); // 前面吊着的小头杆
            foreach (var (p, ax) in new[] { (new Vector3(-0.95f, y, 0), Vector3.left), (new Vector3(0.95f, y, 0), Vector3.right), (new Vector3(0, y + 0.12f, 0.8f), Vector3.forward), (new Vector3(0, y + 0.12f, -0.6f), Vector3.back) })
            {
                var save = wd.M; wd.M = Matrix4x4.TRS(p, Quaternion.FromToRotation(UP, ax), Vector3.one);
                wd.Lathe(Vector3.zero, new[] { new Vector2(0.055f, 0f), new Vector2(0.05f, 0.03f), new Vector2(0.035f, 0.05f), new Vector2(0.075f, 0.11f), new Vector2(0.08f, 0.15f), new Vector2(0.06f, 0.2f), new Vector2(0.001f, 0.225f) }, 18);
                wd.M = save;
            }
            br.Cyl(new Vector3(0, y - 0.07f, 0.1f), new Vector3(0, y + 0.19f, 0.1f), 0.025f, 12);   // 交叉处的铜螺栓
            br.Tube(Circle(new Vector3(0, y + 0.22f, 0.1f), 0.05f, true), 0.012f, 6, true);       // 顶上的吊环
            Chain(bk, new Vector3(0, CEIL - 0.02f, 0.1f), new Vector3(0, y + 0.27f, 0.1f), 0.06f);
            bk.Box(new Vector3(0, CEIL - 0.012f, 0.1f), new Vector3(0.25f, 0.024f, 0.25f), Quaternion.identity);
            // 小头杆用两根线吊在横杆前端
            foreach (int s in new[] { -1, 1 }) Geo("pstr", "rope", 0f, 0.1f).Cyl(new Vector3(s * 0.35f, y - 0.38f, -0.55f), new Vector3(s * 0.04f, y + 0.06f, -0.5f), 0.004f, 5);
            // 爱迪生灯泡：布线 + 铜灯座 + 灯泡（发光，烘焙暖光）
            var bulbs = new[] { new Vector3(-0.82f, y - 0.06f, 0.07f), new Vector3(0.82f, y - 0.06f, 0.07f), new Vector3(0.07f, y + 0.06f, 0.72f), new Vector3(-0.42f, y - 0.46f, -0.55f), new Vector3(0.42f, y - 0.46f, -0.55f), new Vector3(-0.07f, y + 0.06f, -0.5f) };
            int i = 0;
            foreach (var b in bulbs)
            {
                float len = 0.32f + (i % 3) * 0.12f; var bp = b + Vector3.down * len;
                cord.Cyl(b, bp + UP * 0.07f, 0.0045f, 6);
                br.Lathe(bp + UP * 0.03f, new[] { new Vector2(0.018f, 0f), new Vector2(0.022f, 0.01f), new Vector2(0.022f, 0.035f), new Vector2(0.01f, 0.045f) }, 12);
                bulb.Lathe(bp - UP * 0.1f, new[] { new Vector2(0.001f, 0f), new Vector2(0.022f, 0.012f), new Vector2(0.034f, 0.045f), new Vector2(0.034f, 0.07f), new Vector2(0.02f, 0.11f), new Vector2(0.014f, 0.13f) }, 14);
                AddLight("吊灯灯泡 " + i, LightType.Point, bp - UP * 0.05f, Vector3.zero, new Color(1f, .62f, .32f), 1.1f, 6f, 0, 0.03f);
                i++;
            }
            // 运行时垂到擂台钢台的三根提线（左、右、后；正对玩家那边不挂，免得线挡在脸前）
            hs.hooks.Clear();
            hs.hooks.Add(new Vector3(-0.9f, y - 0.07f, 0)); hs.hooks.Add(new Vector3(0.9f, y - 0.07f, 0)); hs.hooks.Add(new Vector3(0, y + 0.05f, 0.76f));
            foreach (var h in hs.hooks) br.Tube(Circle(h - UP * 0.015f, 0.015f, true), 0.003f, 5, true);
        }
        static List<Vector3> Circle(Vector3 c, float r, bool vertical)
        {
            var l = new List<Vector3>();
            for (int k = 0; k < 12; k++) { float an = k * Mathf.PI * 2f / 12f; l.Add(c + (vertical ? new Vector3(Mathf.Cos(an) * r, Mathf.Sin(an) * r, 0) : new Vector3(Mathf.Cos(an) * r, 0, Mathf.Sin(an) * r))); }
            return l;
        }

        // ───────── 地面：水泥地 + 积水（高光滑度，映出灯）+ 排水篦子 ─────────
        static void Floor()
        {
            var f = Geo("floor", "floor", 2.4f, 1.4f);
            f.Quad(new Vector3(X0, 0, Z0), new Vector3(X1, 0, Z0), new Vector3(X1, 0, Z1), new Vector3(X0, 0, Z1), UP);
            var pd = Geo("puddles", "puddle", 0f, 0.4f, false);
            foreach (var (x, z, r) in new[] { (-1.6f, 2.5f, 0.55f), (1.9f, -1.7f, 0.42f), (-2.1f, -2.7f, 0.7f), (0.9f, 3.1f, 0.38f), (2.2f, 2.1f, 0.6f), (-0.9f, -3.7f, 0.5f), (4.2f, -3.2f, 0.65f) })
            {
                float ph = Rn(0, 6.28f), ax = Rn(0.75f, 1.3f);
                pd.Surface((u, v) =>
                {
                    float th = v * Mathf.PI * 2f, rr = r * u * (1f + 0.22f * Mathf.Sin(3f * th + ph) + 0.1f * Mathf.Sin(5f * th + ph * 2f));
                    return new Vector3(x + Mathf.Cos(th) * rr * ax, 0.0025f, z + Mathf.Sin(th) * rr / ax);
                }, 4, 32);
            }
            var gr = Geo("grates", "steel", 0.4f, 0.3f);
            foreach (var (x, z) in new[] { (0f, 3.4f), (-2.0f, -3.0f), (3.0f, -0.5f) })
            {
                gr.Box(new Vector3(x, 0.004f, z), new Vector3(0.46f, 0.008f, 0.46f), Quaternion.identity);
                for (int k = 0; k < 9; k++) gr.Box(new Vector3(x - 0.18f + k * 0.045f, 0.011f, z), new Vector3(0.012f, 0.008f, 0.4f), Quaternion.identity);
            }
        }

        // ───────── 看台：钢管脚手架（立杆、横杆、斜撑、扣件、底座）+ 木踏板 + 黑色踢脚板 + 后护栏 ─────────
        static void Risers()
        {
            Riser(new Vector3(-3.4f, 0, -2.0f), Vector3.forward, Vector3.left, 10.5f, 3);
            Riser(new Vector3(3.4f, 0, -2.0f), Vector3.forward, Vector3.right, 10.5f, 3);
            Riser(new Vector3(-3.0f, 0, 4.8f), Vector3.right, Vector3.forward, 2.1f, 1);
            Riser(new Vector3(0.9f, 0, 4.8f), Vector3.right, Vector3.forward, 2.1f, 1);
        }
        static void Riser(Vector3 o, Vector3 al, Vector3 ou, float len, int tiers, float dep = 0.9f, float rise = 0.45f)
        {
            var tb = Geo("scaff", "galv", 0.8f, 0.4f); var dk = Geo("deck", "deck", 1.2f, 0.7f); var sk = Geo("skirt", "black", 0f, 0.5f);
            var rot = Quaternion.LookRotation(ou, UP);
            int nb = Mathf.Max(1, Mathf.RoundToInt(len / 2.1f));
            float Top(int k) => k < tiers ? (k + 1) * rise : tiers * rise + 1.0f;
            for (int i = 0; i <= nb; i++)
            {
                var a = o + al * (len * i / nb);
                for (int k = 0; k <= tiers; k++)
                {
                    var b = a + ou * (k * dep - (k == 0 ? -0.06f : 0f) - (k == tiers ? 0.04f : 0f));
                    tb.Cyl(b + UP * 0.012f, b + UP * Top(k), 0.024f, 8);
                    tb.Box(b + UP * 0.006f, new Vector3(0.15f, 0.012f, 0.15f), rot);   // 底座
                    tb.Box(b + UP * (Top(k) - (k < tiers ? 0.06f : 0.5f)), new Vector3(0.075f, 0.07f, 0.075f), rot);   // 扣件
                }
                // 横向的横杆（托踏板）：每层一根
                for (int t = 1; t <= tiers; t++) tb.Cyl(a + ou * ((t - 1) * dep + 0.06f) + UP * (t * rise - 0.06f), a + ou * (t * dep - 0.04f) + UP * (t * rise - 0.06f), 0.022f, 8);
            }
            // 纵向横杆：每排立杆在踏板下和一半高度各一根
            for (int k = 0; k <= tiers; k++)
            {
                var b0 = o + ou * (k * dep - (k == 0 ? -0.06f : 0f) - (k == tiers ? 0.04f : 0f));
                float hTop = Top(k) - (k < tiers ? 0.06f : 0.5f);
                tb.Cyl(b0 + UP * hTop, b0 + al * len + UP * hTop, 0.022f, 8);
                tb.Cyl(b0 + UP * (hTop * 0.45f), b0 + al * len + UP * (hTop * 0.45f), 0.022f, 8);
                if (k == tiers) tb.Cyl(b0 + UP * (tiers * rise + 0.98f), b0 + al * len + UP * (tiers * rise + 0.98f), 0.024f, 8);   // 后护栏扶手
            }
            // 背面斜撑（之字形）
            var bb = o + ou * (tiers * dep - 0.04f);
            for (int i = 0; i < nb; i++)
            {
                var p0 = bb + al * (len * i / nb) + UP * 0.15f; var p1 = bb + al * (len * (i + 1) / nb) + UP * (tiers * rise - 0.1f);
                if (i % 2 == 1) (p0, p1) = (p0 + UP * (tiers * rise - 0.25f), p1 - UP * (tiers * rise - 0.25f));
                tb.Cyl(p0 - ou * 0.04f, p1 - ou * 0.04f, 0.02f, 8);
            }
            // 踏板 + 踢脚板
            for (int t = 1; t <= tiers; t++)
            {
                var c = o + al * (len / 2f) + ou * ((t - 0.5f) * dep) + UP * (t * rise - 0.02f);
                dk.Box(c, new Vector3(len + 0.1f, 0.04f, dep), rot);
                sk.Box(o + al * (len / 2f) + ou * ((t - 1) * dep + 0.01f) + UP * ((t - 0.5f) * rise - 0.02f), new Vector3(len + 0.1f, rise - 0.04f, 0.02f), rot);
            }
        }

        // ───────── 铁马护栏（镀锌钢管：上下横管、两头立管、竖栅、平板底脚、连接挂钩） ─────────
        static void Barriers()
        {
            BarrierRun(new Vector3(-2.6f, 0, -1.6f), new Vector3(-2.6f, 0, 4.0f));
            BarrierRun(new Vector3(2.6f, 0, -1.6f), new Vector3(2.6f, 0, 4.0f));
            BarrierRun(new Vector3(-2.6f, 0, 4.0f), new Vector3(-0.85f, 0, 4.0f));
            BarrierRun(new Vector3(0.85f, 0, 4.0f), new Vector3(2.6f, 0, 4.0f));
        }
        static void BarrierRun(Vector3 a, Vector3 b)
        {
            var g = Geo("barrier", "galv", 0.6f, 0.3f);
            float L = (b - a).magnitude; int n = Mathf.Max(1, Mathf.CeilToInt(L / 2.0f)); var d = (b - a) / L; var pp = Vector3.Cross(UP, d);
            for (int i = 0; i < n; i++)
            {
                var p0 = a + d * (L * i / n + 0.04f); var p1 = a + d * (L * (i + 1) / n - 0.04f); float l = (p1 - p0).magnitude;
                g.Cyl(p0 + UP * 1.08f, p1 + UP * 1.08f, 0.019f, 8); g.Cyl(p0 + UP * 0.22f, p1 + UP * 0.22f, 0.019f, 8);
                foreach (var e in new[] { p0, p1 })
                {
                    g.Cyl(e + UP * 0.03f, e + UP * 1.1f, 0.019f, 8);
                    g.Box(e + UP * 0.012f, new Vector3(0.05f, 0.024f, 0.62f), Quaternion.LookRotation(pp, UP));   // 平板底脚
                    foreach (int s in new[] { -1, 1 }) g.Cyl(e + UP * 0.2f, e + pp * s * 0.25f + UP * 0.025f, 0.012f, 6);   // 斜撑脚
                }
                int bars = Mathf.FloorToInt(l / 0.12f);
                for (int k = 1; k < bars; k++) { var q = p0 + d * (l * k / bars); g.Cyl(q + UP * 0.22f, q + UP * 1.08f, 0.009f, 6, false); }
                var hc = p1 + d * 0.04f + UP * 0.9f; var hook = new List<Vector3>();
                for (int k = 0; k < 10; k++) { float an = k * Mathf.PI * 2f / 10f; hook.Add(hc + d * (Mathf.Cos(an) * 0.03f) + UP * (Mathf.Sin(an) * 0.03f)); }
                g.Tube(hook, 0.006f, 4, true);   // 连接挂钩
            }
        }

        // ───────── 场边的裁判桌（两张）：圆木桌、折叠钢椅、黄铜台灯、记分卡、拳赛铜铃 ─────────
        static void VipTables()
        {
            foreach (int s in new[] { -1, 1 })
            {
                var c = new Vector3(s * 1.75f, 0, 0.6f);
                var tw = Geo("vipTop", "twood", 0.9f, 0.4f); var bk = Geo("furnMetal", "black", 0f, 0.3f); var br = Geo("brassProps", "brass", 0f, 0.2f);
                tw.Lathe(c + UP * 0.74f, new[] { new Vector2(0.44f, 0f), new Vector2(0.45f, 0.012f), new Vector2(0.45f, 0.028f), new Vector2(0.44f, 0.036f) }, 32);
                bk.Lathe(c, new[] { new Vector2(0.24f, 0f), new Vector2(0.24f, 0.02f), new Vector2(0.05f, 0.05f), new Vector2(0.035f, 0.1f), new Vector2(0.035f, 0.7f), new Vector2(0.12f, 0.725f), new Vector2(0.12f, 0.74f) }, 20);
                Chair(c + new Vector3(s * 0.62f, 0, -0.15f), s > 0 ? -90f : 90f);
                Chair(c + new Vector3(s * 0.55f, 0, 0.45f), s > 0 ? -120f : 120f);
                // 台灯（银行家灯：黄铜底座 + 立杆 + 绿色搪瓷灯罩，下面一颗灯泡）
                var lp = c + new Vector3(s * 0.18f, 0.776f, 0.2f);
                br.Lathe(lp, new[] { new Vector2(0.075f, 0f), new Vector2(0.075f, 0.015f), new Vector2(0.03f, 0.03f), new Vector2(0.012f, 0.04f) }, 16);
                br.Cyl(lp + UP * 0.03f, lp + UP * 0.34f, 0.009f, 8);
                Geo("vipShade", "enamel", 0f, 0.2f).Blob(lp + UP * 0.36f + Vector3.left * s * 0.02f, new Vector3(0.14f, 0.045f, 0.075f), Quaternion.Euler(0, 0, s * 8f), 2.6f, 10, 16);
                Geo("bulbs", "bulb", 0f, 0.15f, false).Blob(lp + UP * 0.33f, new Vector3(0.1f, 0.012f, 0.05f), Quaternion.identity, 2.4f, 6, 12);
                AddLight("裁判桌台灯 " + s, LightType.Point, lp + UP * 0.28f, Vector3.zero, new Color(1f, .72f, .42f), 0.55f, 3f, 0, 0.03f);
                // 记分卡、杯子、酒瓶
                var wt = Geo("paper", "white", 0f, 1.2f);   // 纸片薄，光照贴图精度给高一点，不然和桌面贴在一起的底面把它染黑
                for (int k = 0; k < 3; k++) wt.Box(c + new Vector3(-s * 0.1f + k * 0.02f, 0.777f + k * 0.002f, -0.1f - k * 0.03f), new Vector3(0.21f, 0.002f, 0.29f), Quaternion.Euler(0, Rn(-20, 20), 0));
                Glass(c + new Vector3(-s * 0.2f, 0.776f, 0.22f)); Glass(c + new Vector3(s * 0.05f, 0.776f, -0.28f));
                Bottle(c + new Vector3(-s * 0.05f, 0.776f, 0.28f), 1);
                if (s > 0) Bell(c + new Vector3(-0.12f, 0.776f, 0.05f));
            }
        }
        /// <summary>拳赛铜铃：木底座 + 铜铃（车削）+ 小锤。</summary>
        static void Bell(Vector3 p)
        {
            Geo("vipTop", "twood", 0.9f, 0.4f).Box(p + UP * 0.02f, new Vector3(0.22f, 0.04f, 0.16f), Quaternion.Euler(0, 15f, 0));
            var br = Geo("brassProps", "brass", 0f, 0.2f);
            br.Cyl(p + UP * 0.04f, p + UP * 0.12f, 0.008f, 8);
            br.Lathe(p + UP * 0.1f, new[] { new Vector2(0.11f, 0f), new Vector2(0.105f, 0.01f), new Vector2(0.08f, 0.035f), new Vector2(0.04f, 0.06f), new Vector2(0.012f, 0.065f) }, 28);
            Geo("vipTop", "twood", 0.9f, 0.4f).Cyl(p + new Vector3(0.06f, 0.045f, -0.06f), p + new Vector3(0.2f, 0.045f, -0.1f), 0.008f, 8);
            br.Lathe(p + new Vector3(0.06f, 0.035f, -0.06f), new[] { new Vector2(0.018f, 0f), new Vector2(0.018f, 0.022f) }, 10);
        }
        /// <summary>折叠钢椅：后腿、交叉的前腿、座板、靠背板、横撑。</summary>
        static void Chair(Vector3 p, float yaw)
        {
            var g = Geo("furnMetal", "black", 0f, 0.3f); var save = g.M; g.M = TR(p, yaw);
            foreach (int s in new[] { -1, 1 })
            {
                g.Cyl(new Vector3(s * 0.2f, 0, -0.2f), new Vector3(s * 0.2f, 0.86f, -0.17f), 0.011f, 8);
                g.Cyl(new Vector3(s * 0.19f, 0, 0.22f), new Vector3(s * 0.19f, 0.46f, -0.12f), 0.011f, 8);
                g.Cyl(new Vector3(s * 0.2f, 0.45f, -0.18f), new Vector3(s * 0.2f, 0.45f, 0.18f), 0.01f, 8);
            }
            g.Cyl(new Vector3(-0.2f, 0.12f, -0.19f), new Vector3(0.2f, 0.12f, -0.19f), 0.008f, 6);
            g.Cyl(new Vector3(-0.19f, 0.06f, 0.18f), new Vector3(0.19f, 0.06f, 0.18f), 0.008f, 6);
            g.Box(new Vector3(0, 0.465f, 0), new Vector3(0.42f, 0.025f, 0.4f), Quaternion.identity);
            g.Box(new Vector3(0, 0.74f, -0.175f), new Vector3(0.4f, 0.16f, 0.02f), Quaternion.Euler(-4f, 0, 0));
            foreach (int s in new[] { -1, 1 }) foreach (float z in new[] { -0.2f, 0.22f }) Geo("rubberFeet", "rubber", 0f, 0.1f).Box(new Vector3(s * 0.2f, 0.008f, z), new Vector3(0.03f, 0.016f, 0.04f), Quaternion.identity);
            g.M = save;
        }
        static void Glass(Vector3 p)
        {
            Geo("glass", "glassC", 0f, 0.1f, false).Lathe(p, new[] { new Vector2(0.03f, 0f), new Vector2(0.032f, 0.005f), new Vector2(0.038f, 0.1f), new Vector2(0.035f, 0.1f), new Vector2(0.03f, 0.008f), new Vector2(0.001f, 0.008f) }, 14, 0, false, true);
        }
        /// <summary>酒瓶：0 = 红酒瓶、1 = 威士忌方肩、2 = 啤酒瓶；随机颜色，一部分贴标签。</summary>
        static void Bottle(Vector3 p, int kind)
        {
            string m = kind == 2 ? "glassA" : rng.NextDouble() < 0.45 ? "glassG" : rng.NextDouble() < 0.6 ? "glassA" : "glassC";
            var g = Geo("bottles_" + m, m, 0f, 0.15f, false);
            Vector2[] pr = kind switch
            {
                0 => new[] { new Vector2(0.036f, 0f), new Vector2(0.037f, 0.2f), new Vector2(0.03f, 0.24f), new Vector2(0.013f, 0.27f), new Vector2(0.013f, 0.31f), new Vector2(0.015f, 0.315f), new Vector2(0.015f, 0.325f) },
                1 => new[] { new Vector2(0.042f, 0f), new Vector2(0.043f, 0.17f), new Vector2(0.038f, 0.19f), new Vector2(0.014f, 0.205f), new Vector2(0.014f, 0.25f), new Vector2(0.017f, 0.255f), new Vector2(0.017f, 0.275f) },
                _ => new[] { new Vector2(0.03f, 0f), new Vector2(0.031f, 0.12f), new Vector2(0.024f, 0.16f), new Vector2(0.012f, 0.19f), new Vector2(0.012f, 0.22f), new Vector2(0.014f, 0.225f) },
            };
            g.Lathe(p, pr, kind == 1 ? 8 : 14, kind == 1 ? Mathf.PI / 8f : 0f);
            if (rng.NextDouble() < 0.7)
            {
                float y0 = pr[1].y * Rn(0.3f, 0.45f), y1 = y0 + pr[1].y * Rn(0.25f, 0.4f), r = pr[0].x + 0.0015f;
                Geo("labels", rng.NextDouble() < 0.5 ? "white" : "tape", 0f, 0.1f, false).Lathe(p, new[] { new Vector2(r, y0), new Vector2(r, y1) }, kind == 1 ? 8 : 14, kind == 1 ? Mathf.PI / 8f : 0f, false, false);
            }
        }

        // ───────── 吧台（背后墙边）：实木柜台（框板门板）+ 台面 + 黄铜踏脚杆 + 酒头 + 吧凳；后面酒柜 + 三层酒架 + 灯带；三盏吊灯 ─────────
        static void Bar()
        {
            float x0 = -5.6f, x1 = 1.0f, zf = -4.9f, L = x1 - x0, cx = (x0 + x1) / 2f, h = 1.08f;
            var dw = Geo("barWood", "dwood", 0.8f, 0.6f); var tw = Geo("barTop", "twood", 1.0f, 0.5f); var br = Geo("brassProps", "brass", 0f, 0.2f); var bk = Geo("furnMetal", "black", 0f, 0.3f);
            dw.Box(new Vector3(cx, (h - 0.05f + 0.12f) / 2f, zf - 0.32f), new Vector3(L, h - 0.05f - 0.12f, 0.6f), Quaternion.identity);
            bk.Box(new Vector3(cx, 0.06f, zf - 0.36f), new Vector3(L, 0.12f, 0.52f), Quaternion.identity);   // 踢脚（往里缩）
            // 前面的框板：竖梃 + 上下横档 + 中间凸起的门板
            int panels = 8; float pw = L / panels;
            for (int i = 0; i <= panels; i++) dw.Box(new Vector3(x0 + i * pw, 0.6f, zf + 0.0f), new Vector3(0.07f, 0.94f, 0.03f), Quaternion.identity);
            dw.Box(new Vector3(cx, 1.0f, zf), new Vector3(L, 0.08f, 0.03f), Quaternion.identity); dw.Box(new Vector3(cx, 0.17f, zf), new Vector3(L, 0.08f, 0.03f), Quaternion.identity);
            for (int i = 0; i < panels; i++) dw.Box(new Vector3(x0 + (i + 0.5f) * pw, 0.585f, zf - 0.005f), new Vector3(pw - 0.16f, 0.66f, 0.02f), Quaternion.identity);
            tw.Box(new Vector3(cx, h - 0.025f, zf - 0.27f), new Vector3(L + 0.12f, 0.05f, 0.8f), Quaternion.identity);
            tw.Cyl(new Vector3(x0 - 0.06f, h - 0.03f, zf + 0.13f), new Vector3(x1 + 0.06f, h - 0.03f, zf + 0.13f), 0.03f, 12, true);   // 台面前沿的圆边
            dw.Box(new Vector3(x1 + 0.02f, 0.53f, zf - 0.32f), new Vector3(0.04f, 1.02f, 0.62f), Quaternion.identity);   // 端板
            br.Cyl(new Vector3(x0 + 0.1f, 0.22f, zf + 0.17f), new Vector3(x1 - 0.1f, 0.22f, zf + 0.17f), 0.025f, 14, true);
            for (float x = x0 + 0.4f; x < x1 - 0.2f; x += 1.1f) { br.Cyl(new Vector3(x, 0.22f, zf), new Vector3(x, 0.22f, zf + 0.17f), 0.012f, 8); br.Lathe(new Vector3(x, 0.22f, zf + 0.002f), new[] { new Vector2(0.035f, 0f), new Vector2(0.035f, 0.004f) }, 12); }
            // 酒头：三座铜塔
            foreach (float x in new[] { -3.6f, -2.3f, -1.0f })
            {
                var p = new Vector3(x, h, zf - 0.45f);
                br.Lathe(p, new[] { new Vector2(0.05f, 0f), new Vector2(0.05f, 0.01f), new Vector2(0.035f, 0.03f), new Vector2(0.03f, 0.3f), new Vector2(0.045f, 0.32f), new Vector2(0.045f, 0.36f), new Vector2(0.001f, 0.37f) }, 16);
                for (int k = -1; k <= 1; k += 2)
                {
                    var sp = p + new Vector3(k * 0.06f, 0.27f, 0);
                    br.Cyl(new Vector3(p.x, sp.y, p.z), sp + new Vector3(0, 0, 0.08f), 0.01f, 8);
                    br.Cyl(sp + new Vector3(0, 0, 0.08f), sp + new Vector3(0, -0.06f, 0.08f), 0.008f, 8);
                    bk.Cyl(sp + new Vector3(0, 0.01f, 0.08f), sp + new Vector3(0, 0.13f, 0.07f), 0.012f, 8);
                }
            }
            for (int i = 0; i < 6; i++) Glass(new Vector3(Rn(x0 + 0.3f, x1 - 0.3f), h, zf - Rn(0.05f, 0.3f)));
            // 后面酒柜（下柜 + 台面）
            dw.Box(new Vector3(cx, 0.45f, Z0 + 0.27f), new Vector3(L, 0.9f, 0.5f), Quaternion.identity);
            for (int i = 0; i < 10; i++) dw.Box(new Vector3(x0 + (i + 0.5f) * L / 10f, 0.45f, Z0 + 0.525f), new Vector3(L / 10f - 0.04f, 0.78f, 0.015f), Quaternion.identity);   // 柜门
            tw.Box(new Vector3(cx, 0.92f, Z0 + 0.27f), new Vector3(L + 0.05f, 0.04f, 0.54f), Quaternion.identity);
            // 酒架三层 + 三角托架 + 灯带
            var lens = Geo("barStrip", "lens", 0f, 0.2f, false);
            foreach (float sy in new[] { 1.35f, 1.75f, 2.15f })
            {
                tw.Box(new Vector3(cx, sy, Z0 + 0.15f), new Vector3(L - 0.3f, 0.035f, 0.28f), Quaternion.identity);
                for (float x = x0 + 0.4f; x < x1 - 0.2f; x += 1.2f) bk.Box(new Vector3(x, sy - 0.08f, Z0 + 0.12f), new Vector3(0.02f, 0.14f, 0.2f), Quaternion.identity);
                lens.Box(new Vector3(cx, sy - 0.022f, Z0 + 0.27f), new Vector3(L - 0.4f, 0.008f, 0.015f), Quaternion.identity);
                AreaLight("酒架灯带 " + sy, new Vector3(cx, sy - 0.03f, Z0 + 0.2f), new Vector3(0, -1f, 0.15f), new Vector2(L - 0.4f, 0.04f), new Color(1f, .74f, .45f), 1.4f, 3f);
            }
            foreach (float sy in new[] { 0.94f, 1.37f, 1.77f, 2.17f })
                for (float x = x0 + 0.25f; x < x1 - 0.2f; x += Rn(0.085f, 0.13f))
                {
                    if (rng.NextDouble() < 0.12) { x += 0.1f; continue; }
                    Bottle(new Vector3(x, sy, Z0 + (sy < 1f ? 0.32f : 0.15f) + Rn(-0.04f, 0.04f)), rng.Next(3));
                }
            // 吊灯三盏（绿色搪瓷灯罩）
            foreach (float x in new[] { -4.4f, -2.3f, -0.2f })
            {
                var p = new Vector3(x, 2.55f, zf - 0.3f);
                Geo("cords", "rubber", 0f, 0.1f).Cyl(p + UP * 0.2f, new Vector3(x, CEIL, p.z), 0.005f, 6);
                Geo("vipShade", "enamel", 0f, 0.2f).Lathe(p, new[] { new Vector2(0.2f, 0f), new Vector2(0.19f, 0.03f), new Vector2(0.12f, 0.12f), new Vector2(0.04f, 0.18f), new Vector2(0.03f, 0.22f) }, 20, 0, true, false);
                Geo("bulbs", "bulb", 0f, 0.15f, false).Lathe(p + UP * 0.02f, new[] { new Vector2(0.001f, 0f), new Vector2(0.03f, 0.02f), new Vector2(0.04f, 0.06f), new Vector2(0.02f, 0.11f) }, 12);
                AddLight("吧台吊灯 " + x, LightType.Spot, p, Vector3.down, new Color(1f, .7f, .4f), 3f, 4f, 110f, 0.03f);
            }
            // 吧凳
            for (int i = 0; i < 7; i++)
            {
                var p = new Vector3(x0 + 0.4f + i * (L - 0.8f) / 6f, 0, zf + 0.55f);
                bk.Lathe(p, new[] { new Vector2(0.21f, 0f), new Vector2(0.21f, 0.015f), new Vector2(0.06f, 0.04f), new Vector2(0.025f, 0.06f) }, 20);
                Geo("alu", "alu", 0f, 0.2f).Cyl(p + UP * 0.05f, p + UP * 0.72f, 0.024f, 10);
                br.Tube(Circle(p + UP * 0.3f, 0.17f, false), 0.01f, 6, true);
                for (int k = 0; k < 3; k++) { float an = k * Mathf.PI * 2f / 3f; br.Cyl(p + UP * 0.3f, p + UP * 0.3f + new Vector3(Mathf.Cos(an), 0, Mathf.Sin(an)) * 0.17f, 0.007f, 6); }
                Geo("stoolSeat", "leather", 0f, 0.15f).Lathe(p + UP * 0.71f, new[] { new Vector2(0.03f, 0f), new Vector2(0.17f, 0.005f), new Vector2(0.19f, 0.03f), new Vector2(0.185f, 0.06f), new Vector2(0.15f, 0.075f), new Vector2(0.001f, 0.08f) }, 24);
            }
        }

        // ───────── 卡座（左后角）：红皮卡座两排（软垫、靠背、木框）+ 中间一张桌 + 墙上壁灯 + 一摞啤酒箱 ─────────
        static void Booths()
        {
            var dw = Geo("boothWood", "dwood", 0.8f, 0.5f); var lt = Geo("boothCushion", "leather", 0f, 0.4f);
            float xa = X0 + 0.05f, xb = -6.45f, cx = (xa + xb) / 2f, L = xb - xa;
            foreach (var (zf, dir) in new[] { (Z0 + 0.6f, 1f), (-4.35f, -1f) })
            {
                float zb = zf - dir * 0.55f;   // 靠背那边
                dw.Box(new Vector3(cx, 0.2f, (zf + zb) / 2f), new Vector3(L, 0.4f, 0.55f), Quaternion.identity);
                dw.Box(new Vector3(cx, 0.65f, zb - dir * 0.03f), new Vector3(L, 1.3f, 0.06f), Quaternion.identity);
                lt.Blob(new Vector3(cx, 0.46f, (zf + zb) / 2f + dir * 0.02f), new Vector3(L / 2f - 0.02f, 0.06f, 0.26f), Quaternion.identity, 3.2f, 10, 20);
                for (int k = 0; k < 3; k++) lt.Blob(new Vector3(xa + (k + 0.5f) * L / 3f, 0.82f, zb + dir * 0.06f), new Vector3(L / 6f - 0.015f, 0.26f, 0.06f), Quaternion.Euler(dir * -8f, 0, 0), 3.0f, 10, 16);   // 竖条靠垫
            }
            var tw = Geo("vipTop", "twood", 0.9f, 0.4f);
            tw.Box(new Vector3(cx + 0.05f, 0.75f, -5.4f), new Vector3(L - 0.1f, 0.04f, 0.7f), Quaternion.identity);
            Geo("furnMetal", "black", 0f, 0.3f).Lathe(new Vector3(cx + 0.05f, 0, -5.4f), new[] { new Vector2(0.25f, 0f), new Vector2(0.25f, 0.02f), new Vector2(0.04f, 0.05f), new Vector2(0.04f, 0.73f), new Vector2(0.15f, 0.73f) }, 16);
            Glass(new Vector3(cx - 0.2f, 0.77f, -5.3f)); Glass(new Vector3(cx + 0.3f, 0.77f, -5.55f)); Bottle(new Vector3(cx + 0.05f, 0.77f, -5.35f), 2);
            // 壁灯（墙上铜臂 + 小灯罩）
            var br = Geo("brassProps", "brass", 0f, 0.2f); var wl = new Vector3(X0, 1.75f, -5.4f);
            br.Box(wl + new Vector3(0.01f, 0, 0), new Vector3(0.02f, 0.16f, 0.1f), Quaternion.identity);
            br.Cyl(wl + new Vector3(0.02f, 0, 0), wl + new Vector3(0.2f, 0.12f, 0), 0.01f, 8);
            Geo("vipShade", "enamel", 0f, 0.2f).Lathe(wl + new Vector3(0.2f, 0.06f, 0), new[] { new Vector2(0.1f, 0f), new Vector2(0.06f, 0.1f), new Vector2(0.02f, 0.12f) }, 16, 0, true, false);
            Geo("bulbs", "bulb", 0f, 0.15f, false).Lathe(wl + new Vector3(0.2f, 0.06f, 0), new[] { new Vector2(0.001f, 0f), new Vector2(0.03f, 0.03f), new Vector2(0.015f, 0.07f) }, 10);
            AddLight("卡座壁灯", LightType.Point, wl + new Vector3(0.22f, 0.02f, 0), Vector3.zero, new Color(1f, .58f, .3f), 0.8f, 3.5f, 0, 0.03f);
            // 啤酒箱（塑料周转箱叠三层）
            var cr = Geo("crates", "enamel", 0f, 0.3f);
            for (int k = 0; k < 3; k++) for (int j = 0; j < 2; j++)
                {
                    var p = new Vector3(-7.55f + j * 0.42f, k * 0.28f + 0.14f, -2.9f + Rn(-0.03f, 0.03f));
                    cr.Box(p, new Vector3(0.4f, 0.27f, 0.3f), Quaternion.Euler(0, Rn(-4, 4), 0));
                }
        }

        // ───────── 右后角：钢楼梯（槽钢斜梁、花纹钢板踏步、扶手）+ 平台 + 铁门 + 安全出口灯箱 ─────────
        static void Stairs()
        {
            var st = Geo("stair", "steel", 0.6f, 0.4f); var rl = Geo("rail", "black", 0f, 0.3f);
            float xa = 6.9f, xb = 7.9f, zTop = -5.3f, top = 1.8f; int n = 11; float rh = top / n, run = 0.31f, zBot = zTop + (n - 1) * run;
            foreach (float x in new[] { xa - 0.01f, xb + 0.01f })
            {
                var a = new Vector3(x, 0.05f, zBot + 0.15f); var b = new Vector3(x, top - 0.05f, zTop - 0.1f);
                st.Box((a + b) / 2f, new Vector3(0.02f, 0.25f, (b - a).magnitude), Quaternion.LookRotation(b - a, UP));
            }
            for (int i = 1; i < n; i++)
            {
                float y = i * rh, z = zBot - (i - 1) * run;
                st.Box(new Vector3((xa + xb) / 2f, y - 0.015f, z), new Vector3(xb - xa, 0.03f, run + 0.02f), Quaternion.identity);
                st.Box(new Vector3((xa + xb) / 2f, y - 0.04f, z + run / 2f), new Vector3(xb - xa, 0.05f, 0.012f), Quaternion.identity);   // 踏步前沿的折边
            }
            // 平台：花纹钢板 + 框 + 四根立柱
            st.Box(new Vector3(7.2f, top - 0.02f, (Z0 + zTop) / 2f), new Vector3(1.6f, 0.04f, zTop - Z0 + 0.1f), Quaternion.identity);
            foreach (var (x, z) in new[] { (6.45f, zTop + 0.02f), (6.45f, Z0 + 0.08f), (7.95f, zTop + 0.02f) }) st.Box(new Vector3(x, top / 2f, z), new Vector3(0.08f, top, 0.08f), Quaternion.identity);
            // 扶手：楼梯外侧斜扶手 + 立柱，平台外侧护栏
            var r0 = new Vector3(xa - 0.04f, 0.95f, zBot + 0.1f); var r1 = new Vector3(xa - 0.04f, top + 0.95f, zTop);
            rl.Cyl(r0, r1, 0.022f, 10); rl.Cyl(r0 - UP * 0.45f, r1 - UP * 0.45f, 0.014f, 8);
            for (int i = 0; i <= 3; i++) { var p = Vector3.Lerp(r0, r1, i / 3f); rl.Cyl(p - UP * 0.95f, p, 0.02f, 8); }
            rl.Cyl(r1, new Vector3(6.45f, top + 0.95f, zTop), 0.022f, 10); rl.Cyl(new Vector3(6.45f, top + 0.95f, zTop), new Vector3(6.45f, top + 0.95f, Z0 + 0.05f), 0.022f, 10);
            rl.Cyl(new Vector3(6.45f, top + 0.5f, zTop), new Vector3(6.45f, top + 0.5f, Z0 + 0.05f), 0.014f, 8);
            rl.Cyl(new Vector3(6.45f, top, zTop), new Vector3(6.45f, top + 0.95f, zTop), 0.02f, 8); rl.Cyl(new Vector3(6.45f, top, Z0 + 0.08f), new Vector3(6.45f, top + 0.95f, Z0 + 0.08f), 0.02f, 8);
            // 铁门：门框 + 门板 + 推杠 + 踢板 + 小窗
            var dp = Geo("door", "paint", 0f, 0.3f); float dx = 7.25f, dy = top;
            dp.Box(new Vector3(dx, dy + 1.05f, Z0 + 0.03f), new Vector3(0.95f, 2.1f, 0.05f), Quaternion.identity);
            foreach (int s in new[] { -1, 1 }) st.Box(new Vector3(dx + s * 0.51f, dy + 1.08f, Z0 + 0.04f), new Vector3(0.07f, 2.16f, 0.08f), Quaternion.identity);
            st.Box(new Vector3(dx, dy + 2.17f, Z0 + 0.04f), new Vector3(1.09f, 0.07f, 0.08f), Quaternion.identity);
            Geo("alu", "alu", 0f, 0.2f).Cyl(new Vector3(dx - 0.4f, dy + 1.0f, Z0 + 0.12f), new Vector3(dx + 0.4f, dy + 1.0f, Z0 + 0.12f), 0.018f, 10, true);
            foreach (int s in new[] { -1, 1 }) Geo("alu", "alu", 0f, 0.2f).Box(new Vector3(dx + s * 0.4f, dy + 1.0f, Z0 + 0.085f), new Vector3(0.05f, 0.08f, 0.06f), Quaternion.identity);
            Geo("alu", "alu", 0f, 0.2f).Box(new Vector3(dx, dy + 0.13f, Z0 + 0.058f), new Vector3(0.9f, 0.25f, 0.004f), Quaternion.identity);
            Geo("glass", "glassC", 0f, 0.1f, false).Box(new Vector3(dx + 0.18f, dy + 1.55f, Z0 + 0.058f), new Vector3(0.2f, 0.35f, 0.006f), Quaternion.identity);
            // 安全出口灯箱
            var eb = new Vector3(dx, dy + 2.45f, Z0 + 0.05f);
            Geo("white", "white", 0f, 0.2f).Box(eb, new Vector3(0.48f, 0.2f, 0.09f), Quaternion.identity);
            Geo("exitFace", "exit", 0f, 0.15f, false).Quad(eb + new Vector3(-0.22f, -0.085f, 0.0455f), eb + new Vector3(0.22f, -0.085f, 0.0455f), eb + new Vector3(0.22f, 0.085f, 0.0455f), eb + new Vector3(-0.22f, 0.085f, 0.0455f), Vector3.forward, Vector2.zero, Vector2.one);
            AddLight("安全出口", LightType.Point, eb + new Vector3(0, -0.05f, 0.3f), Vector3.zero, new Color(.3f, 1f, .5f), 0.35f, 2.5f, 0, 0.05f);
            AddLight("门口灯", LightType.Spot, new Vector3(dx, dy + 2.7f, Z0 + 0.45f), new Vector3(0, -1f, 0.35f), new Color(1f, .75f, .5f), 2.2f, 5f, 100f, 0.05f);
        }

        // ───────── 正面墙：选手出场的幕布门洞（钢门框 + 天鹅绒幕布 + 铜幕杆）+ 红地毯通道 + 两组音箱 ─────────
        static void FrontWall()
        {
            var st = Geo("stair", "steel", 0.6f, 0.4f); float z = Z1;
            foreach (int s in new[] { -1, 1 }) st.Box(new Vector3(s * 1.22f, 1.4f, z - 0.12f), new Vector3(0.22f, 2.8f, 0.22f), Quaternion.identity);
            st.Box(new Vector3(0, 2.88f, z - 0.12f), new Vector3(2.66f, 0.24f, 0.24f), Quaternion.identity);
            Geo("recess", "black", 0f, 0.3f).Quad(new Vector3(-1.12f, 0, z - 0.005f), new Vector3(1.12f, 0, z - 0.005f), new Vector3(1.12f, 2.77f, z - 0.005f), new Vector3(-1.12f, 2.77f, z - 0.005f), Vector3.back);
            var cv = Geo("curtain", "velvet", 0f, 0.6f);
            foreach (int s in new[] { -1, 1 })
            {
                float xa = s < 0 ? -1.1f : 0.03f, xb = s < 0 ? -0.03f : 1.1f;
                cv.Surface((u, v) =>
                {
                    float x = Mathf.Lerp(xa, xb, u), y = 2.7f * v - 0.0f;
                    float fold = Mathf.Sin(u * Mathf.PI * 2f * 6f + s) * (0.035f + 0.025f * (1f - v));
                    float gather = s < 0 ? (1f - u) : u;   // 外侧往外拢一点
                    return new Vector3(x - s * gather * (1f - v) * 0.0f, y + (v < 0.02f ? 0 : 0), z - 0.2f + fold);
                }, 48, 12);
            }
            Geo("brassProps", "brass", 0f, 0.2f).Cyl(new Vector3(-1.15f, 2.72f, z - 0.2f), new Vector3(1.15f, 2.72f, z - 0.2f), 0.02f, 12, true);
            Geo("aisle", "carpet", 1.0f, 0.6f).Box(new Vector3(0, 0.005f, (4.1f + z - 0.25f) / 2f), new Vector3(1.3f, 0.01f, z - 0.25f - 4.1f), Quaternion.identity);
            // 音箱：低音箱 + 两只全频箱（黑色喷漆木箱 + 黑网罩 + 把手），左右各一组
            foreach (int s in new[] { -1, 1 })
            {
                var p = new Vector3(s * 4.75f, 0, 10.6f); var cab = Geo("speakers", "black", 0f, 0.4f); var gr = Geo("grilles", "grille", 0f, 0.3f);
                var q = Quaternion.Euler(0, s * -12f, 0); var fwd = q * Vector3.back;
                cab.Box(p + UP * 0.32f, new Vector3(0.9f, 0.62f, 0.7f), q); gr.Box(p + UP * 0.32f + fwd * 0.352f, new Vector3(0.84f, 0.56f, 0.01f), q);
                for (int k = 0; k < 2; k++)
                {
                    var c = p + UP * (0.92f + k * 0.56f) + q * new Vector3(0, 0, 0.05f);
                    cab.Box(c, new Vector3(0.6f, 0.54f, 0.55f), q); gr.Box(c + fwd * 0.277f, new Vector3(0.55f, 0.49f, 0.01f), q);
                    foreach (int e in new[] { -1, 1 }) cab.Box(c + q * new Vector3(e * 0.31f, 0.1f, 0), new Vector3(0.02f, 0.04f, 0.18f), q);
                }
            }
        }

        // ───────── 名人堂：墙上吊着真人大小的枫木提线木偶（戴红拳套），每只用墙上的铁托架挂一副十字木架 ─────────
        static void Puppets()
        {
            foreach (var (x, z, yaw) in new[] { (X0 + 0.55f, 1.75f, 90f), (X0 + 0.55f, 9.5f, 90f), (X1 - 0.55f, 1.75f, -90f), (X1 - 0.55f, 9.5f, -90f) })
                Puppet(new Vector3(x, 2.42f, z), yaw + Rn(-10f, 10f), Rn(0f, 1f));
        }
        static void Puppet(Vector3 o, float yaw, float pose)
        {
            var w = Geo("puppets", "maple", 0f, 0.5f); var gl = Geo("gloves", "leather", 0f, 0.3f); var br = Geo("brassProps", "brass", 0f, 0.2f);
            var rp = Geo("pstr", "rope", 0f, 0.1f); var bk = Geo("furnMetal", "black", 0f, 0.3f); var wh = Geo("white", "white", 0f, 0.2f);
            var M = TR(o, yaw); var sw = w.M; var sg = gl.M; var sb = br.M; var sr = rp.M; var sk = bk.M; var swh = wh.M;
            w.M = gl.M = br.M = rp.M = bk.M = wh.M = M;
            float lean = Mathf.Lerp(-6f, 6f, pose);
            // 躯干、骨盆、腰部球关节、脖子、头（低着头）
            w.Blob(new Vector3(0, 0.86f, 0), new Vector3(0.15f, 0.09f, 0.1f), Quaternion.identity, 2.6f, 12, 18);
            w.Blob(new Vector3(0, 0.97f, 0), new Vector3(0.055f, 0.055f, 0.055f), Quaternion.identity, 2f, 8, 12);
            w.Blob(new Vector3(0, 1.15f, 0.005f), new Vector3(0.17f, 0.2f, 0.105f), Quaternion.Euler(4f, 0, lean * 0.3f), 2.5f, 14, 20);
            w.Cyl(new Vector3(0, 1.33f, 0), new Vector3(0, 1.42f, 0.015f), 0.033f, 12);
            w.Blob(new Vector3(0, 1.52f, 0.05f), new Vector3(0.1f, 0.125f, 0.11f), Quaternion.Euler(22f, 0, lean), 2.2f, 14, 20);
            br.Tube(Circle(new Vector3(0, 1.655f, 0.03f), 0.012f, true), 0.003f, 5, true);   // 头顶羊眼螺丝
            // 手臂：肩、上臂、肘、前臂、拳套（拳套口一圈白色绑带）
            foreach (int s in new[] { -1, 1 })
            {
                var sh = new Vector3(s * 0.2f, 1.3f, 0); var el = new Vector3(s * 0.235f, 1.01f, 0.05f + pose * 0.04f); var wr = new Vector3(s * 0.24f, 0.76f, 0.13f + pose * 0.05f);
                w.Blob(sh, Vector3.one * 0.05f, Quaternion.identity, 2f, 8, 12);
                Limb(w, sh, el, 0.042f, 0.034f); w.Blob(el, Vector3.one * 0.037f, Quaternion.identity, 2f, 8, 12); Limb(w, el, wr, 0.034f, 0.028f);
                var gp = wr + (wr - el).normalized * 0.085f;
                gl.Blob(gp, new Vector3(0.068f, 0.09f, 0.078f), Quaternion.LookRotation(Vector3.forward, (wr - el).normalized * -1f), 2.3f, 12, 16);
                gl.Blob(gp + new Vector3(-s * 0.05f, 0.01f, 0.03f), new Vector3(0.025f, 0.05f, 0.03f), Quaternion.Euler(0, 0, s * 20f), 2.2f, 8, 10);   // 拇指
                wh.Lathe(wr - (wr - el).normalized * 0.01f, new[] { new Vector2(0.05f, 0f), new Vector2(0.05f, 0.03f) }, 14, 0, false, false);
                br.Tube(Circle(gp + new Vector3(0, 0.03f, -0.075f), 0.01f, true), 0.0025f, 5, true);
                // 腿：髋、大腿、膝、小腿、脚
                var hip = new Vector3(s * 0.085f, 0.79f, 0); var kn = new Vector3(s * 0.1f, 0.42f, 0.07f + pose * 0.03f); var an = new Vector3(s * 0.1f, 0.08f, 0.0f);
                w.Blob(hip, Vector3.one * 0.055f, Quaternion.identity, 2f, 8, 12);
                Limb(w, hip, kn, 0.06f, 0.046f); w.Blob(kn, Vector3.one * 0.045f, Quaternion.identity, 2f, 8, 12); Limb(w, kn, an, 0.044f, 0.032f);
                w.Blob(an + new Vector3(0, -0.035f, 0.05f), new Vector3(0.05f, 0.035f, 0.11f), Quaternion.Euler(18f, 0, 0), 2.4f, 8, 12);
                br.Tube(Circle(kn + new Vector3(0, 0.02f, 0.045f), 0.009f, true), 0.0025f, 5, true);
                // 线：横杆两头 → 拳套；前端 → 膝盖；十字两侧 → 头两侧
                rp.Cyl(new Vector3(s * 0.26f, 1.98f, 0), gp + new Vector3(0, 0.03f, -0.07f), 0.0018f, 4);
                rp.Cyl(new Vector3(0, 1.98f, 0.17f), kn + new Vector3(0, 0.03f, 0.05f), 0.0018f, 4);
                rp.Cyl(new Vector3(s * 0.11f, 1.98f, 0.0f), new Vector3(s * 0.09f, 1.55f, 0.06f), 0.0018f, 4);
            }
            // 十字木架 + 吊绳 + 墙上的铁托架（横臂 + 斜撑 + 墙板）
            w.Box(new Vector3(0, 2.0f, 0), new Vector3(0.56f, 0.035f, 0.045f), Quaternion.identity);
            w.Box(new Vector3(0, 2.03f, 0.02f), new Vector3(0.045f, 0.035f, 0.4f), Quaternion.identity);
            rp.Cyl(new Vector3(0, 2.05f, 0.02f), new Vector3(0, 2.13f, 0.0f), 0.004f, 5);
            bk.Box(new Vector3(0, 2.15f, -0.27f), new Vector3(0.05f, 0.05f, 0.6f), Quaternion.identity);
            bk.Cyl(new Vector3(0, 1.82f, -0.54f), new Vector3(0, 2.13f, -0.12f), 0.015f, 8);
            bk.Box(new Vector3(0, 2.0f, -0.545f), new Vector3(0.16f, 0.4f, 0.015f), Quaternion.identity);
            bk.Tube(HookPts(new Vector3(0, 2.13f, 0f)), 0.006f, 5);
            w.M = sw; gl.M = sg; br.M = sb; rp.M = sr; bk.M = sk; wh.M = swh;
        }
        static void Limb(SBGeo g, Vector3 a, Vector3 b, float r0, float r1)
        {
            var d = b - a; float L = d.magnitude; var save = g.M;
            g.M = save * Matrix4x4.TRS(a, Quaternion.FromToRotation(UP, d / L), Vector3.one);
            g.Lathe(Vector3.zero, new[] { new Vector2(r0 * 0.8f, 0f), new Vector2(r0, L * 0.1f), new Vector2(Mathf.Lerp(r0, r1, 0.5f) * 1.03f, L * 0.5f), new Vector2(r1, L * 0.9f), new Vector2(r1 * 0.8f, L) }, 14);
            g.M = save;
        }

        // ───────── 海报：六张角色卡 + 标题海报，贴在墙上（纸有一点起伏，四角胶带） ─────────
        static void Posters()
        {
            var ids = new[] { "card_scarecrow", "card_weight", "card_kite", "card_bamboo", "card_iron", "card_tumbler" };
            var list = new List<(Vector3 c, Vector3 n, float w, string id, float rot)>
            {
                (new Vector3(X0, 3.3f, -2.15f), Vector3.right, 0.6f, ids[0], -3f), (new Vector3(X0, 3.25f, -1.35f), Vector3.right, 0.6f, ids[1], 2f),
                (new Vector3(X1, 3.3f, -1.35f), Vector3.left, 0.6f, ids[2], 3f), (new Vector3(X1, 3.25f, -2.15f), Vector3.left, 0.6f, ids[3], -2f),
                (new Vector3(-7.45f, 1.85f, Z0), Vector3.forward, 0.55f, ids[4], -4f), (new Vector3(-6.85f, 1.9f, Z0), Vector3.forward, 0.55f, ids[5], 3f),
                (new Vector3(-1.95f, 1.6f, Z1), Vector3.back, 0.55f, ids[0], 2f), (new Vector3(1.95f, 1.62f, Z1), Vector3.back, 0.55f, ids[2], -3f),
                (new Vector3(3.7f, 1.7f, Z0), Vector3.forward, 0.85f, "title", -1.5f), (new Vector3(4.45f, 1.55f, Z0), Vector3.forward, 0.55f, ids[1], 4f),
                (new Vector3(X0, 3.3f, 11.0f - 0.5f), Vector3.right, 0.6f, ids[3], 2f), (new Vector3(X1, 3.3f, 10.5f), Vector3.left, 0.6f, ids[4], -2f),
            };
            int i = 0;
            foreach (var (c, n, w, id, rot) in list)
            {
                if (!mats.ContainsKey(id)) continue;
                float h = w * (id == "title" ? 1372f / 1024f : 1144f / 768f);
                var q = Quaternion.AngleAxis(rot, n); var right = q * Vector3.Cross(n, UP).normalized; var up = q * UP;
                float ph = Rn(0, 6f), dz = 0.012f + (i % 3) * 0.002f;
                Geo("poster_" + id, id, 0f, 0.4f).Surface((u, v) => c + right * ((u - 0.5f) * w) + up * ((v - 0.5f) * h) + n * (dz + 0.004f * Mathf.Sin(u * 7f + ph) * Mathf.Sin(v * 5f + ph) + 0.006f * (1f - Mathf.Sin(u * Mathf.PI) * Mathf.Sin(v * Mathf.PI))), 8, 10);
                var tp = Geo("tape", "tape", 0f, 0.1f);
                foreach (var (su, sv) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                    tp.Box(c + right * (su * w * 0.48f) + up * (sv * h * 0.48f) + n * (dz + 0.008f), new Vector3(0.07f, 0.025f, 0.002f), Quaternion.LookRotation(n, up) * Quaternion.Euler(0, 0, su * sv * 40f));
                i++;
            }
        }

        // ───────── 霓虹招牌：黑色背板（按字形切）+ 灯管（加色发光，运行时会闪）+ 变压器盒和穿线管 + 一盏烘焙面光（墙面、观众被染上灯色） ─────────
        static void Neons()
        {
            // 片名挂在正对墙右边那一跨（和左边的十字木架拳套图标对称）：不放正中，正中是擂台上方教学卡 / 记分牌的背景，亮字会和界面抢
            Neon("title", new Vector3(4.75f, 3.6f, Z1), Vector3.back, new Vector2(2.9f, 1.09f), new Color(1f, .12f, .38f), 1f, 0.0f, true);
            Neon("title_en", new Vector3(4.75f, 3.6f, Z1), Vector3.back, new Vector2(2.9f, 1.09f), new Color(.2f, .85f, 1f), 1f, 0.001f, false);
            Neon("icon", new Vector3(-4.75f, 3.62f, Z1), Vector3.back, new Vector2(1.45f, 1.45f), new Color(1f, .12f, .38f), 1f, 0.0f, true);
            Neon("arena", new Vector3(X0, 3.35f, 5.5f), Vector3.right, new Vector2(0.6f, 2.4f), new Color(1f, .5f, .1f), 1f, 0.0f, true);
            Neon("fight", new Vector3(X1, 3.6f, 5.5f), Vector3.left, new Vector2(2.4f, 1.2f), new Color(1f, .09f, .06f), 1f, 0.0f, true);
            hs.flickerIdx = hs.neonR.Count - 1;
            Neon("bar", new Vector3(-2.3f, 3.1f, Z0), Vector3.forward, new Vector2(1.6f, 0.8f), new Color(1f, .72f, .42f), 0.9f, 0.0f, true);
        }
        static void Neon(string id, Vector3 c, Vector3 n, Vector2 size, Color col, float bright, float extra, bool light)
        {
            var right = Vector3.Cross(n, UP).normalized; float w = size.x, h = size.y;
            Vector3 P(float u, float v, float d) => c + right * ((u - 0.5f) * w) + UP * ((v - 0.5f) * h) + n * d;
            var bkTex = Tex($"{Dir}/Neon/neon_{id}_bk.png"); var tubeTex = Tex($"{Dir}/Neon/neon_{id}.png");
            var bm = Cut("neonBacker_" + id, bkTex, Color.white, 0.4f);
            Geo("neonBk_" + id, "neonBacker_" + id, 0f, 0.3f).Quad(P(0, 0, 0.05f + extra), P(1, 0, 0.05f + extra), P(1, 1, 0.05f + extra), P(0, 1, 0.05f + extra), n, Vector2.zero, Vector2.one);
            var tm = FxMat("neonTube_" + id, "StringBrawl/HallFx", m => { m.SetTexture("_MainTex", tubeTex); m.SetColor("_Color", col); m.SetFloat("_Bright", bright); m.SetFloat("_Glow", 0.6f); m.SetFloat("_Core", 0.65f); m.SetFloat("_Kind", 0f); });
            var q = new SBGeo(); q.Quad(P(0, 0, 0.065f + extra), P(1, 0, 0.065f + extra), P(1, 1, 0.065f + extra), P(0, 1, 0.065f + extra), n, Vector2.zero, Vector2.one);
            var go = Fx("霓虹 " + id, q.Mesh(), tm);
            hs.neonR.Add(go.GetComponent<Renderer>()); hs.neonBase.Add(bright);
            if (!light) return;
            // 变压器盒 + 穿线管（从招牌下角接到顶上圈梁）
            var bx = c - UP * (h * 0.5f - 0.1f) + right * (w * 0.5f + 0.25f) + n * 0.06f;
            Geo("paintBoxes", "paint", 0f, 0.2f).Box(bx, new Vector3(0.22f, 0.16f, 0.1f), Quaternion.LookRotation(n, UP));
            Geo("conduit", "galv", 0.5f, 0.2f).Cyl(bx + UP * 0.08f + n * -0.02f, new Vector3(bx.x, BAND, bx.z) + n * -0.02f, 0.012f, 8);
            AreaLight("霓虹光 " + id, c + n * 0.3f, n, new Vector2(w * 0.8f, h * 0.6f), col, 1.6f, 6f);
        }

        // ───────── 墙脚洗墙灯（打亮观众身后的砖墙，剪影才显得出来）+ 壁柱上的防爆壁灯（弱补光） ─────────
        static void Uplights()
        {
            var list = new List<(Vector3 p, Vector3 n, Color c)>();
            foreach (float z in new[] { -1.75f, 1.75f, 5.5f, 9.5f }) { list.Add((new Vector3(X0 + 0.35f, 0, z), Vector3.right, new Color(1f, .25f, .4f))); list.Add((new Vector3(X1 - 0.35f, 0, z), Vector3.left, new Color(.3f, .45f, 1f))); }
            foreach (float x in new[] { -6.6f, -2.85f, 2.85f, 6.6f }) list.Add((new Vector3(x, 0, Z1 - 0.35f), Vector3.back, new Color(1f, .38f, .2f)));
            list.Add((new Vector3(3.7f, 0, Z0 + 0.35f), Vector3.forward, new Color(1f, .55f, .3f)));
            int i = 0; var bk = Geo("fixtures", "black", 0f, 0.3f); var ln = Geo("lens_lensC", "lensC", 0f, 0.2f, false);
            foreach (var (p, n, c) in list)
            {
                var aim = (UP * 1f - n * 0.3f).normalized;
                var save = bk.M; bk.M = Matrix4x4.TRS(p + UP * 0.08f, Quaternion.FromToRotation(UP, aim), Vector3.one);
                bk.Lathe(Vector3.zero, new[] { new Vector2(0.06f, -0.08f), new Vector2(0.08f, -0.06f), new Vector2(0.08f, 0.1f), new Vector2(0.088f, 0.1f), new Vector2(0.088f, 0.115f) }, 16, 0, false, true);
                bk.M = save; ln.M = Matrix4x4.TRS(p + UP * 0.08f, Quaternion.FromToRotation(UP, aim), Vector3.one);
                ln.Lathe(Vector3.zero, new[] { new Vector2(0.078f, 0.1f), new Vector2(0.078f, 0.108f) }, 16, 0, true, false); ln.M = Matrix4x4.identity;
                bk.Box(p + UP * 0.01f, new Vector3(0.2f, 0.02f, 0.14f), Quaternion.LookRotation(n, UP));
                AddLight("洗墙灯 " + i++, LightType.Spot, p + UP * 0.25f, aim, c, 16f, 8f, 70f, 0.08f);
            }
            // 防爆壁灯：壁柱正面 3 米高
            var wl = new List<(Vector3 p, Vector3 n)>();
            foreach (float z in new[] { -3.5f, 0f, 3.5f, 7.5f }) { wl.Add((new Vector3(X0 + 0.2f, 3.0f, z), Vector3.right)); wl.Add((new Vector3(X1 - 0.2f, 3.0f, z), Vector3.left)); }
            foreach (float x in new[] { -6.25f, 6.25f }) wl.Add((new Vector3(x, 3.0f, Z1 - 0.2f), Vector3.back));
            foreach (float x in new[] { 2.2f, 5.2f }) wl.Add((new Vector3(x, 3.0f, Z0 + 0.2f), Vector3.forward));
            var cage = Geo("cages", "black", 0f, 0.2f); var gs = Geo("bulkGlass", "bulb", 0f, 0.15f, false);
            i = 0;
            foreach (var (p, n) in wl)
            {
                var q = Quaternion.LookRotation(n, UP);
                cage.Box(p + n * 0.02f, new Vector3(0.2f, 0.28f, 0.04f), q);
                gs.Blob(p + n * 0.07f, new Vector3(0.07f, 0.11f, 0.05f), q, 2.2f, 8, 12);
                for (int k = -1; k <= 1; k++) cage.Box(p + n * 0.125f + q * new Vector3(k * 0.045f, 0, 0), new Vector3(0.008f, 0.24f, 0.008f), q);
                cage.Box(p + n * 0.125f, new Vector3(0.16f, 0.008f, 0.008f), q);
                AddLight("壁灯 " + i++, LightType.Point, p + n * 0.2f, Vector3.zero, new Color(1f, .62f, .35f), 0.7f, 4.5f, 0, 0.05f);
            }
        }

        // ───────── 剪影观众：真人大小，站在看台和地面上，面朝擂台；一张网格一次绘制 ─────────
        static void Crowd()
        {
            var V = new List<Vector3>(); var Cl = new List<Color>(); var U0 = new List<Vector2>(); var U1 = new List<Vector2>(); var U2 = new List<Vector2>(); var T = new List<int>();
            var focus = new Vector3(0, 0, 0.6f);
            void Person(Vector3 foot, Color rim)
            {
                float H = Rn(1.62f, 1.88f), hc = H / 0.85f, w = hc * (2048f / 6f) / 512f;
                var d = focus - foot; d.y = 0; d.Normalize(); var right = Vector3.Cross(UP, d);
                int idx = rng.Next(11); if (idx >= 9) idx++;   // 第 9 格（手抱头）原图手臂和头连成一片，像戴了顶飞碟帽，不用
                int col = idx % 6, row = idx / 6; bool flip = rng.NextDouble() < 0.5;
                float u0 = col / 6f + 0.002f, u1 = (col + 1) / 6f - 0.002f, v0 = 1f - (row + 1) * 0.5f + 0.002f, v1 = 1f - row * 0.5f - 0.002f;
                if (flip) (u0, u1) = (u1, u0);
                int b = V.Count; float seed = (float)rng.NextDouble(), ang = Rn(0, 6.28f);
                var rc = rim * Rn(0.75f, 1.05f); rc.a = Rn(0.7f, 1f);
                V.Add(foot - right * (w / 2f)); V.Add(foot + right * (w / 2f)); V.Add(foot + right * (w / 2f) + UP * hc); V.Add(foot - right * (w / 2f) + UP * hc);
                U0.Add(new Vector2(u1, v0)); U0.Add(new Vector2(u0, v0)); U0.Add(new Vector2(u0, v1)); U0.Add(new Vector2(u1, v1));
                for (int k = 0; k < 4; k++) { Cl.Add(rc); U1.Add(new Vector2(seed, ang)); U2.Add(new Vector2(k < 2 ? 0f : hc, 0)); }
                T.Add(b); T.Add(b + 2); T.Add(b + 1); T.Add(b); T.Add(b + 3); T.Add(b + 2);
            }
            Color cl = new Color(1f, .35f, .55f), cr = new Color(.35f, .6f, 1f), cf = new Color(1f, .55f, .3f);
            foreach (int s in new[] { -1, 1 })
            {
                var rim = s < 0 ? cl : cr;
                for (float z = -1.3f; z < 8.3f; z += Rn(0.5f, 0.75f)) Person(new Vector3(s * Rn(2.85f, 3.2f), 0, z), rim);
                for (int t = 1; t <= 3; t++)
                    for (float z = -1.8f; z < 8.3f; z += Rn(0.48f, 0.68f)) Person(new Vector3(s * (3.4f + (t - 0.5f) * 0.9f + Rn(-0.15f, 0.15f)), t * 0.45f, z), rim);
            }
            foreach (int s in new[] { -1, 1 })
            {
                for (float x = 1.0f; x < 3.0f; x += Rn(0.5f, 0.7f)) Person(new Vector3(s * x, 0, Rn(4.25f, 4.5f)), cf);
                for (float x = 1.05f; x < 3.0f; x += Rn(0.48f, 0.65f)) Person(new Vector3(s * x, 0.45f, Rn(5.15f, 5.4f)), cf);
            }
            foreach (float x in new[] { -4.6f, -3.1f, -0.9f }) Person(new Vector3(x + Rn(-0.2f, 0.2f), 0, -4.2f + Rn(-0.1f, 0.1f)), new Color(1f, .6f, .35f) * 0.6f);   // 吧台边站着的几个人
            var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(V); m.SetColors(Cl); m.SetUVs(0, U0); m.SetUVs(1, U1); m.SetUVs(2, U2); m.SetTriangles(T, 0);
            var nn = new Vector3[V.Count]; for (int i = 0; i < nn.Length; i++) nn[i] = UP; m.normals = nn;
            m.RecalculateBounds(); var bd = m.bounds; bd.Expand(0.6f); m.bounds = bd;
            var silTex = Tex(Dir + "/Textures/crowd_sil.png");
            if (!silTex) File.AppendAllText(Log, "！剪影贴图读不到\n");
            var sm = FxMat("hallSil", "StringBrawl/HallSil", mt => { mt.SetTexture("_MainTex", silTex); mt.SetColor("_Rim", new Color(.7f, .42f, .36f)); mt.SetFloat("_RimPx", 0.0035f); });
            Fx("剪影观众", m, sm);
            File.AppendAllText(Log, $"剪影观众 {V.Count / 4} 人\n");
        }
    }
}
