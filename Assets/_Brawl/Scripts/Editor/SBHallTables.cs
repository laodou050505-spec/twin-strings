using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace StringBrawl
{
    // 场边两张裁判桌（12-09 用户：“旁边两张桌子上的模型要精细一点，并且能在 Unity 里用鼠标点到”）。
    // 和场馆其余部分不同：这里每件道具是一个单独的物体（一张网格、按材质分子网格），在 Unity 里点哪件就选中哪件，可以单独挪、单独看；
    // 其余建筑仍按材质合成大网格（省绘制次数）。道具都按真实构造拆零件：铸铁四爪桌脚、折叠椅的铰链和软垫、银行家台灯的半圆灯罩、
    // 记分夹板的弹簧夹、六棱铅笔、厚底威士忌杯里的酒和冰块、计时员的铜铃和小锤、秒表。
    public static partial class SBHallBuild
    {
        class Prop { public string id; public Transform go; public float lm = 1f; public readonly Dictionary<string, (SBGeo g, float tile)> parts = new(); }
        static Transform propRoot; static int propTris, propCount;

        static Prop NewProp(string id, string name, Transform parent, Vector3 pos, float yaw, float lm = 1f)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false);
            t.localPosition = pos; t.localRotation = Quaternion.Euler(0, yaw, 0);
            return new Prop { id = id, go = t, lm = lm };
        }
        static SBGeo PG(Prop p, string mat, float tile = 0f)
        {
            if (!p.parts.TryGetValue(mat, out var e)) { e = (new SBGeo(), tile); p.parts[mat] = e; }
            return e.g;
        }
        /// <summary>把一件道具的各材质零件合成一张网格（每种材质一个子网格），生成光照贴图 UV，存成资源，挂到它自己的物体上。</summary>
        static void Finish(Prop p, bool cast = true)
        {
            var ci = new List<CombineInstance>(); var ms = new List<Material>();
            foreach (var kv in p.parts)
            {
                if (kv.Value.g.Empty) continue;
                var m = kv.Value.g.Mesh(); if (kv.Value.tile > 0) WorldUV(m, kv.Value.tile);
                foreach (var vv in m.vertices)   // 有非法顶点（NaN）就直接报错，别让展 UV 卡死
                    if (float.IsNaN(vv.x + vv.y + vv.z) || float.IsInfinity(vv.x + vv.y + vv.z)) throw new System.Exception($"道具 {p.id} 的 {kv.Key} 零件有非法顶点");
                ci.Add(new CombineInstance { mesh = m, transform = Matrix4x4.identity }); ms.Add(mats[kv.Key]);
            }
            if (ci.Count == 0) return;
            var mesh = new Mesh { name = "prop_" + p.id, indexFormat = IndexFormat.UInt32 };
            mesh.CombineMeshes(ci.ToArray(), false, false);
            mesh.RecalculateBounds(); mesh.RecalculateTangents();
            UnwrapParam.SetDefaults(out var up); up.packMargin = 0.02f;
            Unwrapping.GenerateSecondaryUVSet(mesh, up);
            AssetDatabase.CreateAsset(mesh, $"{Dir}/Meshes/prop_{p.id}.asset");
            var go = p.go.gameObject; go.layer = HallLayer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = ms.ToArray();
            mr.shadowCastingMode = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
            mr.receiveGI = ReceiveGI.Lightmaps; mr.scaleInLightmap = p.lm;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
            propTris += mesh.triangles.Length / 3; propCount++;
        }
        static float YawTo(Vector3 from, Vector3 to) { var d = to - from; return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; }

        // ───────── 两张裁判桌：左 = 裁判（记分卡、威士忌、两只杯子），右 = 计时员（记分卡、铜铃 + 小锤、秒表、一只杯子） ─────────
        static void JudgeTables()
        {
            propRoot = new GameObject("道具（可单独点选）").transform; propRoot.SetParent(root, false);
            propTris = 0; propCount = 0;
            const float top = 0.777f;
            foreach (int s in new[] { -1, 1 })
            {
                var c = new Vector3(s * 1.75f, 0, 0.6f);
                var grp = new GameObject(s < 0 ? "裁判桌 左（裁判）" : "裁判桌 右（计时员）").transform; grp.SetParent(propRoot, false); grp.localPosition = c;
                string k = s < 0 ? "L" : "R";
                BistroTable(NewProp("table" + k, "圆桌", grp, Vector3.zero, s * 20f, 1.2f));
                var seat = new Vector3(s * 0.62f, 0, -0.15f);
                FoldingChair(NewProp("chairA" + k, "折叠椅（裁判座）", grp, seat, s > 0 ? -90f : 90f, 1.2f));
                FoldingChair(NewProp("chairB" + k, "折叠椅", grp, new Vector3(s * 0.55f, 0, 0.45f), s > 0 ? -120f : 120f, 1.2f));
                // 台灯：灯罩正面朝桌子中间
                var lp = new Vector3(s * 0.2f, top, 0.2f);
                float ly = YawTo(lp, new Vector3(0, top, -0.05f));
                BankerLamp(NewProp("lamp" + k, "银行家台灯", grp, lp, ly, 2.5f));
                AddLight("裁判桌台灯 " + s, LightType.Point, c + lp + Quaternion.Euler(0, ly, 0) * new Vector3(0, 0.3f, 0.062f), Vector3.zero, new Color(1f, .72f, .42f), 0.4f, 3f, 0, 0.03f);
                // 记分夹板：纸的下边朝着裁判座（字正着给坐着的人看），歪一点
                var cb = new Vector3(s * 0.15f, top, -0.12f);
                float cy = YawTo(seat, cb) + (s < 0 ? 7f : -9f);
                ScoreBoard(NewProp("score" + k, "记分夹板", grp, cb, cy, 3f), s < 0 ? "score_a" : "score_b");
                Pencil(NewProp("pencil" + k, "铅笔", grp, cb + Quaternion.Euler(0, cy, 0) * new Vector3(0.06f, 0.0105f, -0.05f), cy + 62f, 4f));
                if (s < 0)
                {
                    WhiskyBottle(NewProp("bottleL", "威士忌", grp, new Vector3(0.12f, top, 0.2f), 200f, 3f));
                    Tumbler(NewProp("glassL1", "威士忌杯", grp, new Vector3(0.25f, top, 0.03f), 0f, 4f), 0.62f, 2);
                    Tumbler(NewProp("glassL2", "威士忌杯", grp, new Vector3(0.0f, top, 0.31f), 40f, 4f), 0.25f, 1);
                }
                else
                {
                    TimekeeperBell(NewProp("bellR", "计时铜铃", grp, new Vector3(-0.15f, top, 0.15f), -25f, 2.5f));
                    BellHammer(NewProp("hammerR", "铃锤", grp, new Vector3(-0.13f, top, -0.03f), 8f, 4f));
                    Stopwatch(NewProp("watchR", "秒表", grp, new Vector3(-0.04f, top, -0.27f), 200f, 6f));   // 桌子前沿，玩家这边看得到
                    Tumbler(NewProp("glassR1", "威士忌杯", grp, new Vector3(-0.27f, top, -0.15f), 0f, 4f), 0.45f, 2);
                }
            }
            File.AppendAllText(Log, $"裁判桌道具：{propCount} 件，{propTris} 三角形\n");
        }

        // ── 圆桌：72 段车削桌面（下沿倒角）+ 黄铜包边 + 十字铸铁支架（带螺丝）+ 车削立柱（两道箍）+ 四只铸铁弯爪 + 调平脚 ──
        static void BistroTable(Prop p)
        {
            var tw = PG(p, "twood", 0.9f); var ir = PG(p, "black"); var br = PG(p, "brass"); var rb = PG(p, "rubber");
            tw.Lathe(Vector3.zero, new[] { new Vector2(0.43f, 0.741f), new Vector2(0.446f, 0.744f), new Vector2(0.449f, 0.749f), new Vector2(0.449f, 0.768f), new Vector2(0.446f, 0.774f), new Vector2(0.44f, 0.777f) }, 72);
            br.Lathe(Vector3.zero, new[] { new Vector2(0.4492f, 0.7485f), new Vector2(0.4512f, 0.749f), new Vector2(0.4512f, 0.7675f), new Vector2(0.4492f, 0.768f) }, 72, 0, false, false);
            // 十字支架：中心毂 + 四根扁钢臂，臂头螺丝拧进桌面
            ir.Lathe(Vector3.zero, new[] { new Vector2(0.068f, 0.718f), new Vector2(0.068f, 0.741f) }, 24);
            for (int k = 0; k < 4; k++)
            {
                var q = Quaternion.Euler(0, 45f + k * 90f, 0);
                ir.Box(q * new Vector3(0, 0.731f, 0.2f), new Vector3(0.026f, 0.02f, 0.30f), q);
                foreach (float r in new[] { 0.12f, 0.33f })
                    br.Lathe(q * new Vector3(0, 0.721f, r), new[] { new Vector2(0.0005f, -0.0035f), new Vector2(0.005f, -0.003f), new Vector2(0.0072f, -0.0012f), new Vector2(0.0072f, 0f) }, 10, 0, false, false);
            }
            // 车削立柱：底部大圆座 → 细柱身 → 两道箍 → 顶部喇叭口托住支架毂
            ir.Lathe(Vector3.zero, new[] { new Vector2(0.075f, 0.03f), new Vector2(0.075f, 0.062f), new Vector2(0.066f, 0.07f) }, 32);
            ir.Lathe(Vector3.zero, new[] {
                new Vector2(0.062f, 0.06f), new Vector2(0.062f, 0.09f), new Vector2(0.047f, 0.1f), new Vector2(0.037f, 0.115f), new Vector2(0.032f, 0.13f),
                new Vector2(0.032f, 0.3f), new Vector2(0.041f, 0.305f), new Vector2(0.041f, 0.316f), new Vector2(0.032f, 0.321f),
                new Vector2(0.031f, 0.62f), new Vector2(0.041f, 0.625f), new Vector2(0.041f, 0.636f), new Vector2(0.034f, 0.641f),
                new Vector2(0.036f, 0.66f), new Vector2(0.05f, 0.69f), new Vector2(0.056f, 0.712f), new Vector2(0.056f, 0.718f) }, 32);
            // 四只铸铁弯爪：截面是圆角方（越往外越细），从柱座里伸出来，先微微拱起再落到调平脚上；端头封口
            for (int k = 0; k < 4; k++)
            {
                float a = (45f + k * 90f) * Mathf.Deg2Rad; var d = new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a));
                var B = Vector3.Cross(Vector3.up, d).normalized;
                Vector3 C(float t) { float sm = t * t * (3f - 2f * t); return d * (0.05f + 0.28f * t) + Vector3.up * (0.068f - 0.038f * sm + 0.012f * Mathf.Sin(Mathf.PI * t)); }
                Vector3 Tn(float t) => (C(Mathf.Min(1f, t + 0.01f)) - C(Mathf.Max(0f, t - 0.01f))).normalized;
                float Sq(float x) => Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x), 0.45f);
                Vector3 Pt(float t, float ph)
                {
                    var T = Tn(t); var N = Vector3.Cross(T, B).normalized;
                    float w = Mathf.Lerp(0.05f, 0.032f, t), h = Mathf.Lerp(0.046f, 0.024f, t);
                    return C(t) + B * (Sq(Mathf.Cos(ph)) * w * 0.5f) + N * (Sq(Mathf.Sin(ph)) * h * 0.5f);
                }
                ir.Surface((u, v) => Pt(u, v * Mathf.PI * 2f), 18, 20);
                var cE = C(1f); var tE = Tn(1f);
                for (int j = 0; j < 20; j++) ir.Tri(cE, Pt(1f, j / 20f * Mathf.PI * 2f), Pt(1f, (j + 1) / 20f * Mathf.PI * 2f), tE);
                // 调平脚：螺杆 + 橡胶垫
                var fp = d * 0.31f;
                ir.Cyl(fp + Vector3.up * 0.008f, fp + Vector3.up * 0.022f, 0.004f, 8);
                rb.Lathe(fp, new[] { new Vector2(0.019f, 0f), new Vector2(0.019f, 0.006f), new Vector2(0.015f, 0.01f), new Vector2(0.006f, 0.011f) }, 16);
            }
            Finish(p);
        }

        // ── 折叠钢椅：圆管靠背腿（顶上塑料堵头）+ 前腿斜撑到座框 + 座框横管 + 前后拉杆 + 铰链铆钉 + 钢座盆 + 软座垫 + 弯靠背（卷边 + 软垫） + 橡胶脚套 ──
        static void FoldingChair(Prop p)
        {
            var fr = PG(p, "black"); var pad = PG(p, "vinyl"); var rb = PG(p, "rubber"); var al = PG(p, "alu");
            foreach (int s in new[] { -1, 1 })
            {
                float x = s * 0.2f, xf = s * 0.183f;
                fr.Tube(new[] { new Vector3(x, 0.012f, -0.215f), new Vector3(x, 0.3f, -0.205f), new Vector3(x, 0.6f, -0.19f), new Vector3(x, 0.8f, -0.176f), new Vector3(x, 0.86f, -0.168f) }, 0.0105f, 12);
                rb.Blob(new Vector3(x, 0.862f, -0.168f), new Vector3(0.0118f, 0.012f, 0.0118f), Quaternion.identity, 2.2f, 6, 10);
                fr.Tube(new[] { new Vector3(xf, 0.012f, 0.215f), new Vector3(xf, 0.2f, 0.1f), new Vector3(xf, 0.45f, -0.06f) }, 0.0095f, 12);
                fr.Tube(new[] { new Vector3(x, 0.452f, -0.2f), new Vector3(x, 0.455f, 0.0f), new Vector3(x, 0.452f, 0.19f) }, 0.009f, 10);   // 座框侧管（两头插进靠背腿和前横管里）
                // 铰链：前腿和座框、座框和靠背腿交接处的铆钉（外侧一颗圆头）
                foreach (var hp in new[] { new Vector3(s * 0.212f, 0.452f, -0.06f), new Vector3(s * 0.212f, 0.452f, -0.195f) })
                {
                    var save = al.M; al.M = Matrix4x4.TRS(hp, Quaternion.Euler(0, 0, s > 0 ? -90f : 90f), Vector3.one);
                    al.Lathe(Vector3.zero, new[] { new Vector2(0.0075f, 0f), new Vector2(0.0075f, 0.002f), new Vector2(0.005f, 0.0045f), new Vector2(0.0005f, 0.0055f) }, 12, 0, false, true);
                    al.M = save;
                }
                foreach (var f in new[] { new Vector3(x, 0, -0.215f), new Vector3(xf, 0, 0.215f) })
                    rb.Lathe(f, new[] { new Vector2(0.0125f, 0f), new Vector2(0.0135f, 0.004f), new Vector2(0.0128f, 0.026f), new Vector2(0.0108f, 0.028f) }, 12);
            }
            fr.Cyl(new Vector3(-0.2f, 0.1f, -0.2125f), new Vector3(0.2f, 0.1f, -0.2125f), 0.007f, 8);
            fr.Cyl(new Vector3(-0.183f, 0.08f, 0.173f), new Vector3(0.183f, 0.08f, 0.173f), 0.007f, 8);
            fr.Cyl(new Vector3(-0.21f, 0.452f, 0.19f), new Vector3(0.21f, 0.452f, 0.19f), 0.0095f, 10);
            // 座盆 + 软垫（鼓起来的超椭球，边缘收圆）
            fr.Box(new Vector3(0, 0.466f, 0.0f), new Vector3(0.41f, 0.01f, 0.39f), Quaternion.identity);
            pad.Blob(new Vector3(0, 0.483f, 0.003f), new Vector3(0.198f, 0.019f, 0.188f), Quaternion.identity, 4.5f, 12, 28);
            // 靠背：向后弯的钢壳（前后两面 + 卷边），前面一块软垫
            const float bx = 0.193f, y0 = 0.655f, y1 = 0.83f;
            float Zb(float u) => -0.17f - 0.026f * (1f - (2f * u - 1f) * (2f * u - 1f));
            fr.Surface((u, v) => new Vector3(Mathf.Lerp(-bx, bx, u), Mathf.Lerp(y0, y1, v), Zb(u) - 0.004f), 16, 4);              // 背面（法线朝后）
            fr.Surface((u, v) => new Vector3(Mathf.Lerp(bx, -bx, u), Mathf.Lerp(y0, y1, v), Zb(1f - u) + 0.002f), 16, 4);          // 正面
            var rim = new List<Vector3>();
            for (int i = 0; i <= 16; i++) rim.Add(new Vector3(Mathf.Lerp(-bx, bx, i / 16f), y0, Zb(i / 16f) - 0.001f));
            for (int i = 16; i >= 0; i--) rim.Add(new Vector3(Mathf.Lerp(-bx, bx, i / 16f), y1, Zb(i / 16f) - 0.001f));
            fr.Tube(rim, 0.0042f, 8, true);
            pad.Surface((u, v) =>
            {
                float uu = Mathf.Lerp(0.03f, 0.97f, u), b = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * u) * Mathf.Sin(Mathf.PI * v)), 0.35f);
                return new Vector3(Mathf.Lerp(bx, -bx, uu), Mathf.Lerp(y0 + 0.008f, y1 - 0.008f, v), Zb(1f - uu) + 0.003f + 0.013f * b);
            }, 18, 8);
            Finish(p);
        }

        // ── 银行家台灯：车削黄铜底座 + 立杆 + 弯臂 + 半圆绿色玻璃灯罩（外绿内乳白、两端封板、黄铜包边）+ 管形灯泡 + 拉链珠 ──
        static void BankerLamp(Prop p)
        {
            var br = PG(p, "brass"); var gr = PG(p, "enamelG"); var op = PG(p, "opal"); var bl = PG(p, "bulb"); var fe = PG(p, "vinyl");
            fe.Lathe(Vector3.zero, new[] { new Vector2(0.077f, 0f), new Vector2(0.077f, 0.002f) }, 32, 0, true, false);   // 底下一层毛毡
            br.Lathe(Vector3.zero, new[] { new Vector2(0.08f, 0.002f), new Vector2(0.08f, 0.008f), new Vector2(0.076f, 0.013f), new Vector2(0.062f, 0.018f), new Vector2(0.05f, 0.026f), new Vector2(0.03f, 0.033f), new Vector2(0.015f, 0.039f), new Vector2(0.012f, 0.043f) }, 40);
            br.Lathe(Vector3.zero, new[] { new Vector2(0.0085f, 0.043f), new Vector2(0.0085f, 0.255f), new Vector2(0.011f, 0.258f), new Vector2(0.011f, 0.267f), new Vector2(0.0075f, 0.27f), new Vector2(0.0075f, 0.29f) }, 16);
            br.Lathe(new Vector3(0.018f, 0.06f, 0), new[] { new Vector2(0.006f, 0f), new Vector2(0.006f, 0.008f), new Vector2(0.004f, 0.011f) }, 12);   // 旋钮开关
            var arm = new List<Vector3>();
            for (int i = 0; i <= 10; i++) { float t = i / 10f * Mathf.PI * 0.5f; arm.Add(new Vector3(0, 0.29f + Mathf.Sin(t) * 0.032f, (1f - Mathf.Cos(t)) * 0.06f)); }
            br.Tube(arm, 0.0052f, 10);
            var sc = new Vector3(0, 0.31f, 0.062f); const float L = 0.118f, R = 0.05f, Rz = 0.06f, th = 104f * Mathf.Deg2Rad;
            br.Box(sc + new Vector3(0, R + 0.004f, 0), new Vector3(0.05f, 0.007f, 0.018f), Quaternion.identity);   // 灯罩夹
            Vector3 Arch(float x, float a, float k) => sc + new Vector3(x, R * k * Mathf.Cos(a), Rz * k * Mathf.Sin(a));
            gr.Surface((u, v) => Arch(Mathf.Lerp(-L, L, u), Mathf.Lerp(-th, th, v), 1f), 10, 20);
            op.Surface((u, v) => Arch(Mathf.Lerp(L, -L, u), Mathf.Lerp(-th, th, v), 0.95f), 10, 20);
            var chord = sc + new Vector3(0, R * Mathf.Cos(th), 0);
            foreach (int e in new[] { -1, 1 })
            {
                var cc = chord + Vector3.right * (e * L);
                for (int j = 0; j < 20; j++)
                {
                    float a0 = Mathf.Lerp(-th, th, j / 20f), a1 = Mathf.Lerp(-th, th, (j + 1) / 20f);
                    gr.Tri(cc + Vector3.right * (e * 0.0012f), Arch(e * (L + 0.0012f), a0, 1f), Arch(e * (L + 0.0012f), a1, 1f), Vector3.right * e);
                    op.Tri(cc - Vector3.right * (e * 0.0012f), Arch(e * (L - 0.0012f), a0, 0.95f), Arch(e * (L - 0.0012f), a1, 0.95f), -Vector3.right * e);
                }
                var ring = new List<Vector3>(); for (int j = 0; j <= 20; j++) ring.Add(Arch(e * L, Mathf.Lerp(-th, th, j / 20f), 1.01f));
                br.Tube(ring, 0.0022f, 6);
            }
            foreach (float a in new[] { -th, th }) br.Tube(new[] { Arch(-L, a, 1.01f), Arch(L, a, 1.01f) }, 0.0022f, 6);
            // 管形灯泡（两头黄铜灯座）
            var bc = sc + new Vector3(0, 0.006f, 0);
            bl.Cyl(bc + Vector3.left * 0.072f, bc + Vector3.right * 0.072f, 0.0105f, 14);
            foreach (int e in new[] { -1, 1 }) br.Cyl(bc + Vector3.right * (e * 0.072f), bc + Vector3.right * (e * 0.09f), 0.012f, 12);
            // 拉链：一串小铜珠，末端一个水滴坠
            var cs = Arch(0.075f, th * 0.92f, 0.9f);
            for (int i = 0; i < 10; i++) br.Blob(cs + Vector3.down * (0.0072f * i), Vector3.one * 0.0022f, Quaternion.identity, 2f, 5, 8);
            br.Lathe(cs + Vector3.down * 0.084f, new[] { new Vector2(0.0005f, 0f), new Vector2(0.0045f, 0.004f), new Vector2(0.004f, 0.009f), new Vector2(0.0012f, 0.013f) }, 12);
            Finish(p);
        }

        // ── 记分夹板：硬木夹板 + 铝弹簧夹（底板 + 弹簧卷 + 压杆 + 铆钉）+ 底下一张白纸 + 上面一张印好的记分卡（右下角微微翘起） ──
        static void ScoreBoard(Prop p, string card)
        {
            var dw = PG(p, "dwood"); var al = PG(p, "alu"); var wt = PG(p, "white"); var sc = PG(p, card);
            dw.Box(new Vector3(0, 0.003f, 0), new Vector3(0.235f, 0.006f, 0.33f), Quaternion.identity);
            var save = wt.M; wt.M = Matrix4x4.TRS(new Vector3(0.004f, 0.0062f, -0.006f), Quaternion.Euler(0, -3f, 0), Vector3.one);
            wt.Surface((u, v) => new Vector3((u - 0.5f) * 0.21f, 0, (v - 0.5f) * 0.297f), 2, 2);
            wt.M = save;
            sc.Surface((u, v) =>
            {
                float lift = Mathf.Pow(Mathf.Max(0f, u - 0.62f) / 0.38f, 2f) * Mathf.Pow(Mathf.Max(0f, 0.3f - v) / 0.3f, 2f);
                return new Vector3((u - 0.5f) * 0.21f, 0.0068f + 0.007f * lift, (v - 0.5f) * 0.297f - 0.004f);
            }, 14, 18);
            // 弹簧夹
            al.Box(new Vector3(0, 0.0075f, 0.148f), new Vector3(0.1f, 0.0022f, 0.03f), Quaternion.identity);
            al.Cyl(new Vector3(-0.045f, 0.0135f, 0.156f), new Vector3(0.045f, 0.0135f, 0.156f), 0.0058f, 14);
            al.Box(new Vector3(0, 0.0118f, 0.137f), new Vector3(0.082f, 0.0022f, 0.03f), Quaternion.Euler(14f, 0, 0));
            al.Box(new Vector3(0, 0.017f, 0.171f), new Vector3(0.07f, 0.0022f, 0.022f), Quaternion.Euler(-28f, 0, 0));
            foreach (float x in new[] { -0.035f, 0.035f }) al.Lathe(new Vector3(x, 0.0086f, 0.152f), new[] { new Vector2(0.0035f, 0f), new Vector2(0.0025f, 0.0012f), new Vector2(0.0005f, 0.0016f) }, 8, 0, false, false);
            Finish(p);
        }

        // ── 六棱铅笔：漆面笔杆 + 削出来的木锥 + 铅芯 + 铝箍 + 橡皮 ──
        static void Pencil(Prop p)
        {
            var pc = PG(p, "pencil"); var pw = PG(p, "pwood"); var gp = PG(p, "graphite"); var al = PG(p, "alu"); var er = PG(p, "eraser");
            var M = Matrix4x4.TRS(new Vector3(-0.088f, 0.0037f, 0), Quaternion.Euler(0, 0, -90f), Vector3.one);   // 沿 +x 躺在纸上
            foreach (var g in new[] { pc, pw, gp, al, er }) g.M = M;
            er.Lathe(Vector3.zero, new[] { new Vector2(0.0001f, 0f), new Vector2(0.0028f, 0.0006f), new Vector2(0.0035f, 0.002f), new Vector2(0.0035f, 0.009f) }, 12, 0, false, false);
            al.Lathe(Vector3.zero, new[] { new Vector2(0.0038f, 0.008f), new Vector2(0.0039f, 0.0095f), new Vector2(0.0037f, 0.011f), new Vector2(0.0039f, 0.0125f), new Vector2(0.0039f, 0.018f) }, 14, 0, false, false);
            pc.Lathe(Vector3.zero, new[] { new Vector2(0.0042f, 0.018f), new Vector2(0.0042f, 0.155f) }, 6, Mathf.PI / 6f, false, false);
            pw.Lathe(Vector3.zero, new[] { new Vector2(0.0042f, 0.155f), new Vector2(0.0016f, 0.172f) }, 6, Mathf.PI / 6f, false, false);
            gp.Lathe(Vector3.zero, new[] { new Vector2(0.0016f, 0.172f), new Vector2(0.0002f, 0.1765f) }, 10, 0, false, false);
            Finish(p);
        }

        // ── 威士忌杯：厚底直身（内外两层壁 + 杯口圆边）+ 杯里的酒 + 冰块 ──
        static void Tumbler(Prop p, float fill, int ice)
        {
            var gl = PG(p, "glassT"); var wh = PG(p, "whisky"); var ic = PG(p, "ice");
            gl.Lathe(Vector3.zero, new[] {
                new Vector2(0.033f, 0f), new Vector2(0.0355f, 0.003f), new Vector2(0.0378f, 0.086f), new Vector2(0.0376f, 0.0888f), new Vector2(0.0362f, 0.0892f),
                new Vector2(0.0352f, 0.087f), new Vector2(0.0338f, 0.022f), new Vector2(0.03f, 0.019f), new Vector2(0.0005f, 0.018f) }, 36, 0, false, true);
            float lv = Mathf.Lerp(0.024f, 0.07f, fill);
            float rAt(float y) => Mathf.Lerp(0.0337f, 0.0351f, (y - 0.022f) / 0.065f);
            wh.Lathe(Vector3.zero, new[] { new Vector2(0.0005f, 0.0185f), new Vector2(0.03f, 0.0195f), new Vector2(0.0336f, 0.0225f), new Vector2(rAt(lv) - 0.0003f, lv) }, 36);
            for (int i = 0; i < ice; i++)
            {
                var q = Quaternion.Euler(17f + i * 31f, 25f + i * 67f, 9f - i * 23f);
                ic.Blob(new Vector3(i == 0 ? -0.008f : 0.01f, lv - 0.002f + i * 0.004f, i == 0 ? 0.006f : -0.009f), new Vector3(0.0125f, 0.0115f, 0.012f), q, 5f, 8, 14);
            }
            Finish(p, false);
        }

        // ── 威士忌：圆身琥珀玻璃瓶 + 软木塞（木头塞帽）+ 封口锡箔 + 正面一段弧形酒标 ──
        static void WhiskyBottle(Prop p)
        {
            var gb = PG(p, "glassA"); var ck = PG(p, "cork"); var dw = PG(p, "dwood"); var fo = PG(p, "foil"); var lb = PG(p, "label");
            gb.Lathe(Vector3.zero, new[] {
                new Vector2(0.036f, 0f), new Vector2(0.041f, 0.003f), new Vector2(0.042f, 0.012f), new Vector2(0.042f, 0.168f), new Vector2(0.04f, 0.182f),
                new Vector2(0.029f, 0.198f), new Vector2(0.0165f, 0.212f), new Vector2(0.0145f, 0.226f), new Vector2(0.0145f, 0.236f) }, 40, 0, false, true);
            fo.Lathe(Vector3.zero, new[] { new Vector2(0.0152f, 0.222f), new Vector2(0.0158f, 0.224f), new Vector2(0.0158f, 0.24f), new Vector2(0.0128f, 0.2415f) }, 24, 0, true, false);
            ck.Lathe(Vector3.zero, new[] { new Vector2(0.012f, 0.2415f), new Vector2(0.012f, 0.246f) }, 16, 0, false, false);
            dw.Lathe(Vector3.zero, new[] { new Vector2(0.0195f, 0.246f), new Vector2(0.0205f, 0.249f), new Vector2(0.0205f, 0.263f), new Vector2(0.0185f, 0.267f), new Vector2(0.008f, 0.269f) }, 24);
            const float r = 0.0428f, span = 1.5f;
            lb.Surface((u, v) => { float a = (0.5f - u) * span; return new Vector3(Mathf.Sin(a) * r, Mathf.Lerp(0.058f, 0.133f, v), Mathf.Cos(a) * r); }, 16, 1);
            Finish(p);
        }

        // ── 计时铜铃：倒角硬木底座（铜铭牌 + 两颗螺丝 + 毡脚）+ 车削铜柱 + 铜铃（外壁 + 内壁 + 唇口）+ 顶部六角螺母 ──
        static void TimekeeperBell(Prop p)
        {
            var dw = PG(p, "dwood"); var br = PG(p, "brass"); var fe = PG(p, "vinyl");
            var save = dw.M; dw.M = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(1f, 1f, 0.7f));
            dw.Lathe(Vector3.zero, new[] { new Vector2(0.1414f, 0.004f), new Vector2(0.1414f, 0.03f), new Vector2(0.1301f, 0.038f) }, 4, Mathf.PI / 4f);
            dw.M = save;
            foreach (var f in new[] { new Vector3(-0.08f, 0, -0.05f), new Vector3(0.08f, 0, -0.05f), new Vector3(-0.08f, 0, 0.05f), new Vector3(0.08f, 0, 0.05f) })
                fe.Lathe(f, new[] { new Vector2(0.012f, 0f), new Vector2(0.012f, 0.004f) }, 12);
            br.Box(new Vector3(0, 0.017f, -0.0705f), new Vector3(0.09f, 0.018f, 0.0016f), Quaternion.identity);
            foreach (float x in new[] { -0.038f, 0.038f }) { var sv = br.M; br.M = Matrix4x4.TRS(new Vector3(x, 0.017f, -0.0713f), Quaternion.Euler(-90f, 0, 0), Vector3.one); br.Lathe(Vector3.zero, new[] { new Vector2(0.0025f, 0f), new Vector2(0.0018f, 0.0009f), new Vector2(0.0004f, 0.0012f) }, 8, 0, false, false); br.M = sv; }
            br.Lathe(new Vector3(0, 0.038f, 0), new[] { new Vector2(0.018f, 0f), new Vector2(0.018f, 0.004f), new Vector2(0.012f, 0.01f), new Vector2(0.009f, 0.02f), new Vector2(0.009f, 0.064f), new Vector2(0.012f, 0.07f), new Vector2(0.007f, 0.078f) }, 20);
            // 铃身：按圆弧算的半球（外壁从唇口往上、内壁从顶往下，法线各朝外 / 朝里），唇口外翻一圈加厚
            var bc = new Vector3(0, 0.106f, 0);
            var outer = new List<Vector2> { new Vector2(0.0795f, 0f), new Vector2(0.0815f, 0.0025f), new Vector2(0.081f, 0.0065f) };
            for (int i = 0; i <= 16; i++) { float a = Mathf.Lerp(82f, 0f, i / 16f) * Mathf.Deg2Rad; outer.Add(new Vector2(Mathf.Max(0.0004f, 0.0785f * Mathf.Sin(a)), 0.0075f + 0.07f * Mathf.Cos(a))); }
            br.Lathe(bc, outer, 56, 0, false, false);
            var inner = new List<Vector2>();
            for (int i = 0; i <= 14; i++) { float a = Mathf.Lerp(0f, 84f, i / 14f) * Mathf.Deg2Rad; inner.Add(new Vector2(Mathf.Max(0.0004f, 0.0745f * Mathf.Sin(a)), 0.006f + 0.064f * Mathf.Cos(a))); }
            inner.Add(new Vector2(0.0795f, 0f));
            br.Lathe(bc, inner, 56, 0, false, false);
            br.Lathe(bc + Vector3.up * 0.0772f, new[] { new Vector2(0.011f, 0f), new Vector2(0.011f, 0.007f), new Vector2(0.008f, 0.009f) }, 6);
            br.Lathe(bc + Vector3.up * 0.0862f, new[] { new Vector2(0.004f, 0f), new Vector2(0.004f, 0.006f), new Vector2(0.002f, 0.0075f) }, 10);
            Finish(p);
        }

        // ── 铃锤：车削木柄（握手处略粗）+ 铜箍 + 两头圆的铜锤头 ──
        static void BellHammer(Prop p)
        {
            var tw = PG(p, "pwood"); var br = PG(p, "brass");
            var M = Matrix4x4.TRS(new Vector3(-0.09f, 0.0072f, 0), Quaternion.Euler(0, 0, -88f), Vector3.one);
            tw.M = M; br.M = M;
            tw.Lathe(Vector3.zero, new[] { new Vector2(0.0001f, 0f), new Vector2(0.0058f, 0.002f), new Vector2(0.0072f, 0.02f), new Vector2(0.0068f, 0.1f), new Vector2(0.0052f, 0.152f) }, 16, 0, false, false);
            br.Lathe(Vector3.zero, new[] { new Vector2(0.0058f, 0.15f), new Vector2(0.0062f, 0.152f), new Vector2(0.0062f, 0.16f), new Vector2(0.0058f, 0.162f) }, 16, 0, false, false);
            var hc = new Vector3(0, 0.172f, 0);
            br.Cyl(hc + new Vector3(0, 0, -0.022f), hc + new Vector3(0, 0, 0.022f), 0.0115f, 18, false);
            foreach (int e in new[] { -1, 1 }) br.Blob(hc + new Vector3(0, 0, e * 0.022f), new Vector3(0.0115f, 0.0115f, 0.006f), Quaternion.identity, 2.2f, 8, 16);
            Finish(p);
        }

        // ── 秒表：镀铬表壳 + 印好的表盘 + 玻璃表镜 + 表冠（滚花）+ 吊环 + 两个按钮 ──
        static void Stopwatch(Prop p)
        {
            var al = PG(p, "alu"); var dl = PG(p, "dial"); var gl = PG(p, "glassT");
            al.Lathe(Vector3.zero, new[] { new Vector2(0.0242f, 0f), new Vector2(0.0275f, 0.002f), new Vector2(0.0285f, 0.006f), new Vector2(0.0283f, 0.0105f), new Vector2(0.0268f, 0.0128f), new Vector2(0.0252f, 0.0131f) }, 40, 0, false, true);
            dl.Surface((u, v) => new Vector3((u - 0.5f) * 0.0506f, 0.0122f, (v - 0.5f) * 0.0506f), 1, 1);
            gl.Lathe(Vector3.zero, new[] { new Vector2(0.0254f, 0.013f), new Vector2(0.022f, 0.0165f), new Vector2(0.012f, 0.0185f), new Vector2(0.0005f, 0.019f) }, 32, 0, false, false);
            var cz = new Vector3(0, 0.0065f, 0.0283f);
            al.Cyl(cz, cz + new Vector3(0, 0, 0.007f), 0.0026f, 10);
            var sv = al.M; al.M = Matrix4x4.TRS(cz + new Vector3(0, 0, 0.007f), Quaternion.Euler(90f, 0, 0), Vector3.one);
            al.Lathe(Vector3.zero, new[] { new Vector2(0.0048f, 0f), new Vector2(0.0052f, 0.001f), new Vector2(0.0052f, 0.006f), new Vector2(0.0045f, 0.007f) }, 18);
            al.M = sv;
            var ring = new List<Vector3>(); for (int i = 0; i < 20; i++) { float a = i / 20f * Mathf.PI * 2f; ring.Add(cz + new Vector3(Mathf.Sin(a) * 0.0095f, 0, 0.0215f + Mathf.Cos(a) * 0.0095f)); }
            al.Tube(ring, 0.0017f, 6, true);
            foreach (float a in new[] { -32f, 32f })
            {
                var d = Quaternion.Euler(0, a, 0) * Vector3.forward; var b0 = new Vector3(0, 0.0065f, 0) + d * 0.0282f;
                al.Cyl(b0, b0 + d * 0.0055f, 0.0022f, 8);
            }
            Finish(p, false);
        }
    }
}
