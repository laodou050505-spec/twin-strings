using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace StringBrawl.EditorTools
{
    /// <summary>必杀手势测试台（编辑器里跑，不进包）：按 72 帧 / 秒喂“假手”轨迹（关节加 PICO 那种抖动、可以短暂跟丢），
    /// 同一批数据同时跑旧规则和新规则（SBGestures），统计每种动作被认成必杀的比例。
    /// 正例要认出来，反例（张手蹲、握拳防守蹲、捏着慢慢垂下手、拇指刺拳接蹲……）一个都不能认成必杀。</summary>
    public static class SBGestureBench
    {
        enum Pose { Open, Pinch, Side, Fist, Thumb }
        struct F { public float y; public Pose pose; public float gap; public bool lost; }
        delegate F Track(float t);

        static float Smooth(float a, float b, float t) => Mathf.Clamp01((t - a) / (b - a)) is float k ? k * k * (3 - 2 * k) : 0;
        static float Yank(float t, float t0, float dur, float cm) => -cm * 0.01f * Smooth(t0, t0 + dur, t);

        public static string Run(int seeds = 30)
        {
            var cases = new List<(string name, bool shouldUlt, float len, Track tr)>
            {
                ("捏住停 1.2 秒再拽 7cm（0.18 秒）", true, 2.2f, t => new F { y = Yank(t, 1.5f, 0.18f, 7), pose = t > 0.3f ? Pose.Pinch : Pose.Open, gap = 0.012f }),
                ("边捏边拽 6cm（0.15 秒）", true, 1.6f, t => new F { y = Yank(t, 0.55f, 0.15f, 6), pose = t > 0.5f ? Pose.Pinch : Pose.Open, gap = 0.012f }),
                ("慢慢拽 5cm（0.45 秒）", true, 2.0f, t => new F { y = Yank(t, 0.8f, 0.45f, 5), pose = t > 0.4f ? Pose.Pinch : Pose.Open, gap = 0.014f }),
                ("指尖没贴紧（相距 2.6cm）拽 6cm", true, 2.0f, t => new F { y = Yank(t, 1.0f, 0.2f, 6), pose = t > 0.4f ? Pose.Pinch : Pose.Open, gap = 0.026f }),
                ("侧捏（拇指压食指侧面）停 0.8 秒拽 6cm", true, 2.0f, t => new F { y = Yank(t, 1.2f, 0.2f, 6), pose = t > 0.4f ? Pose.Side : Pose.Open }),
                ("拽的时候捏合一松一紧（1.8~4.6cm）", true, 2.0f, t => new F { y = Yank(t, 1.0f, 0.18f, 7), pose = t > 0.4f ? Pose.Pinch : Pose.Open, gap = t > 1.0f && t < 1.25f ? (Mathf.Sin(t * 90f) > 0 ? 0.046f : 0.018f) : 0.014f }),
                ("拽到一半跟丢 0.12 秒", true, 2.0f, t => new F { y = Yank(t, 1.0f, 0.2f, 7), pose = t > 0.4f ? Pose.Pinch : Pose.Open, gap = 0.014f, lost = t > 1.06f && t < 1.18f }),
                ("拽完马上松手（拽 5cm 同时张开）", true, 2.0f, t => new F { y = Yank(t, 1.0f, 0.15f, 5), pose = t > 0.4f && t < 1.08f ? Pose.Pinch : Pose.Open, gap = 0.014f }),
                ("（反例）张开手往下一沉 7cm = 蹲", false, 1.6f, t => new F { y = Yank(t, 0.6f, 0.15f, 7), pose = Pose.Open }),
                ("（反例）握拳防守再往下沉 7cm", false, 1.6f, t => new F { y = Yank(t, 0.6f, 0.15f, 7), pose = t > 0.2f ? Pose.Fist : Pose.Open }),
                ("（反例）捏着、3 秒里手慢慢垂下 5cm", false, 3.5f, t => new F { y = Yank(t, 0.4f, 3f, 5) * 1f, pose = t > 0.3f ? Pose.Pinch : Pose.Open, gap = 0.012f }),
                ("（反例）拇指刺拳接着蹲 7cm", false, 1.6f, t => new F { y = Yank(t, 0.72f, 0.15f, 7), pose = t > 0.5f && t < 0.68f ? Pose.Thumb : Pose.Open }),
                ("（反例）捏着只往下 3cm", false, 2.0f, t => new F { y = Yank(t, 1.0f, 0.2f, 3), pose = t > 0.4f ? Pose.Pinch : Pose.Open, gap = 0.012f }),
            };
            var sb = new StringBuilder("必杀手势测试台（每种 " + seeds + " 次，带追踪抖动）：旧规则 → 新规则 认成必杀的比例；新规则下“张手蹲”是否仍认成蹲\n");
            bool allOk = true;
            foreach (var c in cases)
            {
                int oldHit = 0, newHit = 0, duck = 0;
                for (int s = 0; s < seeds; s++)
                {
                    var (o, n, d) = Sim(c.tr, c.len, 1000 + s * 17);
                    if (o) oldHit++; if (n) newHit++; if (d) duck++;
                }
                bool ok = c.shouldUlt ? newHit >= seeds * 0.95f : newHit == 0;
                allOk &= ok;
                sb.Append($"{(ok ? "通过" : "不过")}  {c.name}：旧 {oldHit * 100 / seeds}% → 新 {newHit * 100 / seeds}%" + (c.shouldUlt ? "" : $"（认成蹲 {duck * 100 / seeds}%）") + "\n");
            }
            sb.Append(allOk ? "全部通过" : "有不通过的项");
            return sb.ToString();
        }

        static (bool oldUlt, bool newUlt, bool duck) Sim(Track tr, float len, int seed)
        {
            var rng = new System.Random(seed);
            float G() { double u1 = 1.0 - rng.NextDouble(), u2 = rng.NextDouble(); return (float)(System.Math.Sqrt(-2 * System.Math.Log(u1)) * System.Math.Cos(2 * System.Math.PI * u2)); }
            var g = new SBGestures { UltArmed = true };
            var h = new SBHands.Hand { tracked = true, size = 0.095f };
            const float dt = 1f / 72f; var basePos = new Vector3(0, 1.0f, 0.4f);
            bool oldUlt = false, newUlt = false, duck = false;
            // 旧规则（12-09 之前）
            bool oP = false, oWas = false, oYank = false; float oY0 = 0, oT0 = 0;
            for (float t = 0; t < len; t += dt)
            {
                var f = tr(t);
                h.tracked = !f.lost;
                Vector3 J(float sigma) => new Vector3(G(), G(), G()) * sigma;
                var P = basePos + new Vector3(0, f.y, 0) + J(0.002f);
                h.palm = P;
                // 手心朝下、手指朝 +z，拇指在 -x 一侧
                switch (f.pose)
                {
                    case Pose.Open:
                        Set(h, 0.08f, 0.08f, 0.08f);
                        h.tips[0] = P + new Vector3(-0.06f, -0.01f, 0.05f); h.tips[1] = P + new Vector3(-0.02f, 0f, 0.095f); h.idxDistal = P + new Vector3(-0.02f, 0f, 0.072f); break;
                    case Pose.Thumb:
                        Set(h, 0.7f, 0.08f, 0.08f);
                        h.tips[0] = P + new Vector3(-0.01f, -0.025f, 0.03f); h.tips[1] = P + new Vector3(-0.02f, 0f, 0.095f); h.idxDistal = P + new Vector3(-0.02f, 0f, 0.072f); break;
                    case Pose.Pinch:
                        Set(h, 0.4f, 0.5f, 0.35f);
                        { var c0 = P + new Vector3(-0.035f, -0.025f, 0.065f); h.tips[1] = c0 + new Vector3(f.gap * 0.5f, 0, 0); h.tips[0] = c0 - new Vector3(f.gap * 0.5f, 0, 0); h.idxDistal = c0 + new Vector3(0.004f, 0.012f, -0.016f); }
                        break;
                    case Pose.Side:
                        Set(h, 0.35f, 0.65f, 0.6f);
                        h.tips[1] = P + new Vector3(-0.012f, -0.035f, 0.06f); h.idxDistal = P + new Vector3(-0.026f, -0.02f, 0.064f); h.tips[0] = h.idxDistal + new Vector3(-0.013f, -0.004f, 0.002f); break;
                    case Pose.Fist:
                        Set(h, 0.6f, 0.92f, 0.92f);
                        h.tips[1] = P + new Vector3(-0.012f, -0.035f, 0.018f); h.idxDistal = P + new Vector3(-0.018f, -0.042f, 0.04f); h.tips[0] = P + new Vector3(0.005f, -0.045f, 0.04f); break;
                }
                // 关节抖动（PICO 指尖约 3 毫秒级抖动）
                h.tips[0] += J(0.003f); h.tips[1] += J(0.003f); h.idxDistal += J(0.003f);
                var a = g.Update(h, t, dt);
                if (a == SBGestures.Act.Ult) newUlt = true;
                if (a == SBGestures.Act.Duck) duck = true;
                // 旧规则
                if (!h.tracked) { oP = oWas = false; continue; }
                float d = Vector3.Distance(h.tips[0], h.tips[1]);
                oP = oP ? d < 0.04f : d < 0.022f;
                if (oP && !oWas) { oY0 = h.palm.y; oT0 = t; oYank = false; }
                if (oP && !oYank && t - oT0 < 0.6f && oY0 - h.palm.y > 0.05f) { oUlt(); }
                oWas = oP;
                void oUlt() { oldUlt = true; oYank = true; }
            }
            return (oldUlt, newUlt, duck);
        }
        static void Set(SBHands.Hand h, float t, float ix, float r) { h.curl[0] = t; h.curl[1] = ix; h.curl[2] = h.curl[3] = h.curl[4] = r; }
    }
}
