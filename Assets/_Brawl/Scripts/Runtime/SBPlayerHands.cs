using System.Collections.Generic;
using UnityEngine;

namespace StringBrawl
{
    /// <summary>玩家自己的两只木偶手（12-08：MR 和 VR 都用木偶手，手大一点，要精致，不能穿模）。
    /// 模型是程序建模的精致木手模（SBWoodHand：枫木 + 黄铜，Tools/woodhand_build.py），右手原样、左手沿 x 镜像。
    ///   · 跟手：位置跟真手的掌心，朝向用关节位置算出的手掌朝向（SBHands.palmRot），五根手指按识别用的弯曲度弯；
    ///     大小 = 真手手长 × Big（约 1.3 倍）——在 MR 里能整个盖住真手，不会看到真手和木手两层重影。
    ///   · 认到了什么直接显示在手上：某根手指被识别成“按下”时那根手指的铜环发亮，按住蓄力时变金。
    ///   · 不穿模：先算出“真手要它去的位置”（aim，戳木牌按这个算），再从上一帧的位置分小步挪过去，
    ///     每一小步都检查手上二十来个小胶囊有没有进到禁入区（SBHandBlock），进了就把整只手推回表面。
    ///     分小步走，所以薄的东西（笼网、木牌）也穿不过去；真手继续往里伸，木手停在表面；真手退出来，木手平滑跟回。
    ///   · 跟丢时：手在原地缩小淡出，不会突然消失或瞬移；重新追踪到时从真手的位置长出来。</summary>
    [DefaultExecutionOrder(-45)]
    public class SBPlayerHands : MonoBehaviour
    {
        public SBHands hands;
        /// <summary>木手比真手大多少。</summary>
        public static float Big = 1.3f;

        public class W
        {
            public bool right, init;
            public SBWoodHand model;
            public Vector3 pos; public Quaternion rot = Quaternion.identity; public float scale = 1f, shown, size = 0.095f;
            public readonly Vector3[] tip = new Vector3[5], aim = new Vector3[5];
            public readonly float[] glow = new float[5], curl = new float[5];   // curl：上一帧最终摆出来的手指弯曲（退回用）
            public int reverts;   // 统计：因为推不干净而整只手退回上一帧的次数
            public readonly List<(Transform t, Vector3 a, Vector3 b, float r)> caps = new();
            public bool Visible => model && model.gameObject.activeSelf && shown > 0.3f;
            public readonly float[] cmax = { 1, 1, 1, 1, 1 };       // 每根手指最多弯到多少（指尖不插进手掌）
        }
        public readonly W L = new() { right = false }, R = new() { right = true };
        public W Get(bool right) => right ? R : L;

        // 识别反馈（操纵木偶的那只手）：哪根手指正按着、蓄力到哪了
        bool[] pressed = new bool[3]; int chargeSide = -1; float charge; bool fbRight = true;
        CapsuleCollider probe;
        readonly Collider[] hits = new Collider[24];

        public static SBPlayerHands Build(Material lit, SBHands hands, Material handMat = null)
        {
            var go = new GameObject("玩家的木偶手");
            var me = go.AddComponent<SBPlayerHands>(); me.hands = hands;
            var pg = new GameObject("木手探针"); pg.layer = SBHandBlock.ProbeLayer; pg.transform.SetParent(go.transform, false);
            me.probe = pg.AddComponent<CapsuleCollider>(); me.probe.direction = 2; me.probe.center = Vector3.zero;
            foreach (var w in new[] { me.L, me.R })
            {
                var m = SBWoodHand.Build(go.transform, handMat ? handMat : lit, w.right ? "木偶手 右" : "木偶手 左");
                if (!m) { Debug.LogWarning("[SB] 木偶手数据不在 Resources/Parts/woodhand"); Destroy(go); return null; }
                w.model = m; w.caps.AddRange(m.caps);
                me.Limits(w);
                m.gameObject.SetActive(false);
            }
            return me;
        }

        /// <summary>握拳上限：每根手指从弯到底往回试，末节 / 中节的胶囊不碰到手掌的胶囊为止（不让手指插进掌块）。</summary>
        void Limits(W w)
        {
            var m = w.model; var root = m.transform; int pc = m.PalmCaps;
            for (int f = 0; f < 5; f++)
            {
                float best = 0.3f;
                for (float c = 1f; c >= 0.3f - 1e-4f; c -= 0.05f)
                {
                    m.Bend(f, c); bool hit = false;
                    foreach (var (ct, a, b, r) in w.caps)
                    {
                        if (ct != m.seg[f][2] && (f == 0 || ct != m.seg[f][1])) continue;   // 拇指只看末节（拇指根本来就贴着大鱼际）
                        var wa = root.InverseTransformPoint(ct.TransformPoint(a)); var wb = root.InverseTransformPoint(ct.TransformPoint(b));
                        for (int j = 0; j < pc && !hit; j++) { var p = w.caps[j]; if (SegDist(wa, wb, p.a, p.b) < r + p.r - 0.0015f) hit = true; }
                        if (hit) break;
                    }
                    if (!hit) { best = c; break; }
                }
                w.cmax[f] = best; m.Bend(f, 0f);
            }
        }

        /// <summary>操纵木偶的那只手此刻的识别状态（SBMatch 每帧在手势识别之后喂进来）。</summary>
        public void Feedback(bool right, SBGestures g, bool on)
        {
            fbRight = right;
            for (int c = 0; c < 3; c++) pressed[c] = on && g != null && g.Pressed(c);
            chargeSide = on && g != null && g.Charging ? g.ChargeSide : -1; charge = on && g != null ? g.Charge : 0f;
        }

        void Update() => Step();

        /// <summary>走一帧（编辑器巡检会在一条命令里连着调很多次，模拟手一路移动过去）。</summary>
        public void Step()
        {
            if (!hands) return;
            Physics.SyncTransforms();   // 木偶、木牌这一帧可能动过：查询前把碰撞的位置同步一下
            Do(L, hands.Left); Do(R, hands.Right);
        }

        /// <summary>编辑器巡检：这只手此刻还有多深陷在禁入区里（胶囊缩小 10% 再查，只算真正进去了的）。返回最深的那一处有多深（米），没有 = 0。</summary>
        public float Penetration(W w, out string what, float shrink = 0.9f, float scale = -1f)
        {
            what = null; float worst = 0f; float s = scale > 0f ? scale : w.scale;
            foreach (var (ct, la, lb, lr) in w.caps)
            {
                var a = ct.TransformPoint(la); var b = ct.TransformPoint(lb); float r = lr * s * shrink;
                int n = Physics.OverlapCapsuleNonAlloc(a, b, r, hits, SBHandBlock.Mask, QueryTriggerInteraction.Collide);
                if (n == 0) continue;
                var ax = b - a; float len = ax.magnitude;
                probe.radius = r; probe.height = len + 2f * r;
                var rot = len > 1e-5f ? Quaternion.LookRotation(ax) : Quaternion.identity;
                for (int k = 0; k < n; k++)
                    if (Physics.ComputePenetration(probe, (a + b) * 0.5f, rot, hits[k], hits[k].transform.position, hits[k].transform.rotation, out _, out var d) && d > worst)
                    { worst = d; what = hits[k].transform.parent ? hits[k].transform.parent.name : hits[k].name; }
            }
            return worst;
        }

        void Do(W w, SBHands.Hand h)
        {
            float dt = Time.unscaledDeltaTime;
            bool on = h != null && h.tracked;
            w.shown = Mathf.MoveTowards(w.shown, on ? 1f : 0f, dt * (on ? 7f : 5f));
            bool vis = w.shown > 0.001f;
            if (w.model.gameObject.activeSelf != vis) w.model.gameObject.SetActive(vis);
            if (!vis) { w.init = false; return; }
            if (on)
            {
                w.size = Mathf.Lerp(w.size, h.size, 1f - Mathf.Exp(-dt * 3f));
                float s = Big * w.size / w.model.ModelSize;
                // 上一帧的样子（已经确认过不穿模）：这一帧最后复查不过，就整只手退回去
                var lastPos = w.pos; var lastRot = w.rot; bool hadLast = w.init;
                for (int f = 0; f < 5; f++) BendF(w, f, h.curl[f]);
                // 1) 真手要它去的位置（不管挡不挡）：戳木牌、判断按没按到都按这个
                Apply(w, h.palm, h.palmRot, s);
                for (int f = 0; f < 5; f++) w.aim[f] = w.model.poke[f].position;
                // 2) 实际摆的位置：从上一帧挪过去，每一小步都推出禁入区
                float dist = w.init ? Vector3.Distance(w.pos, h.palm) : 999f;
                if (!w.init || dist > 0.25f)
                {   // 刚出现 / 追踪跳了一大截：直接从真手的位置开始
                    w.pos = h.palm; w.rot = h.palmRot; w.scale = s; w.init = true;
                    Apply(w, w.pos, w.rot, s); if (Near(w, s)) Depenetrate(w, s);
                }
                else
                {
                    // 从当前（可能被推过的）位置朝真手走，每一小步很短（约 4 毫米、转 1.5°：比最细的指尖胶囊还小，薄的东西也跨不过去）。
                    // 每步推出禁入区；推不干净（卡在两样东西的夹缝里）就退回上一步、这一帧不再往前——退回的位置是干净的，所以永远不会留下穿模
                    float ang = Quaternion.Angle(w.rot, h.palmRot);
                    const float stepLen = 0.008f, stepAng = 3f;   // 每一小步不超过最细胶囊的直径（手指约 2 厘米粗）：薄的东西跨不过去
                    int n = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(dist / stepLen, ang / stepAng)), 1, 16);
                    float step = dist / n; var q0 = w.rot;
                    for (int j = 1; j <= n; j++)
                    {
                        var sp = w.pos; var sr = w.rot;
                        w.pos = Vector3.MoveTowards(w.pos, h.palm, step + 1e-5f);
                        w.rot = Quaternion.Slerp(q0, h.palmRot, j / (float)n);
                        Apply(w, w.pos, w.rot, s);
                        if (!Near(w, s)) continue;
                        Depenetrate(w, s);
                        if (Penetration(w, out _, 0.95f, s) > 0.0008f) { w.pos = sp; w.rot = sr; Apply(w, w.pos, w.rot, s); Depenetrate(w, s); break; }
                    }
                }
                // 最后一道保险：整只手（含手指）复查一遍，还有一处陷进去（夹缝、薄片、木偶撞上来…）就整只手退回上一帧
                if (hadLast && Near(w, s) && Penetration(w, out _, 0.95f, s) > 0.0008f)
                {
                    w.reverts++;
                    for (int f = 0; f < 5; f++) BendF(w, f, w.curl[f]);
                    w.pos = lastPos; w.rot = lastRot; Apply(w, w.pos, w.rot, s);
                    if (Penetration(w, out _, 0.95f, s) > 0.0008f) Depenetrate(w, s);   // 上一帧的样子也被撞进来了（木偶走过来）：就地推开
                }
                else for (int f = 0; f < 5; f++) w.curl[f] = h.curl[f];
                w.scale = s;
            }
            // 显示大小：出现 / 跟丢时缩放淡入淡出（只改显示，不影响上面的判断）
            float e = w.shown * w.shown * (3f - 2f * w.shown);
            w.model.transform.localScale = new Vector3(w.right ? w.scale * e : -w.scale * e, w.scale * e, w.scale * e);
            for (int f = 0; f < 5; f++) w.tip[f] = w.model.tips[f].position;
            Glow(w, dt);
        }

        /// <summary>手附近有没有禁入区（手的最大伸展半径内）：没有就不用一节一节细查。</summary>
        static bool Near(W w, float s) => Physics.CheckSphere(w.model.transform.position, 0.15f * s, SBHandBlock.Mask, QueryTriggerInteraction.Collide);

        static void Apply(W w, Vector3 p, Quaternion q, float s)
        {
            var t = w.model.transform; t.SetPositionAndRotation(p, q);
            t.localScale = new Vector3(w.right ? s : -s, s, s);   // 模型是一只右手；左手沿横向镜像
        }

        static float SegDist(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2; float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= 1e-9f && e <= 1e-9f) return Vector3.Distance(p1, p2);
            if (a <= 1e-9f) { s = 0; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= 1e-9f) { t = 0; s = Mathf.Clamp01(-c / a); }
                else { float b = Vector3.Dot(d1, d2), den = a * e - b * b; s = den != 0 ? Mathf.Clamp01((b * f - c * e) / den) : 0; t = (b * s + f) / e; if (t < 0) { t = 0; s = Mathf.Clamp01(-c / a); } else if (t > 1) { t = 1; s = Mathf.Clamp01((b - c) / a); } }
            }
            return Vector3.Distance(p1 + d1 * s, p2 + d2 * t);
        }

        /// <summary>把整只手推出禁入区：每个胶囊查一下碰到了谁、该往哪推多少，推完再查，最多 5 轮。</summary>
        void Depenetrate(W w, float s)
        {
            var t = w.model.transform;
            for (int it = 0; it < 8; it++)
            {
                bool moved = false;
                foreach (var (ct, la, lb, lr) in w.caps)
                {
                    var a = ct.TransformPoint(la); var b = ct.TransformPoint(lb); float r = lr * s;
                    int n = Physics.OverlapCapsuleNonAlloc(a, b, r, hits, SBHandBlock.Mask, QueryTriggerInteraction.Collide);
                    if (n == 0) continue;
                    var ax = b - a; float len = ax.magnitude;
                    probe.radius = r; probe.height = len + 2f * r;
                    var mid = (a + b) * 0.5f; var rot = len > 1e-5f ? Quaternion.LookRotation(ax) : Quaternion.identity;
                    for (int k = 0; k < n; k++)
                    {
                        var c = hits[k];
                        if (Physics.ComputePenetration(probe, mid, rot, c, c.transform.position, c.transform.rotation, out var dir, out var d) && d > 0f)
                        {
                            var push = dir * (d + 0.0006f);
                            t.position += push; w.pos = t.position; mid += push; moved = true;
                        }
                    }
                }
                if (!moved) break;
            }
        }

        static void BendF(W w, int f, float c) => w.model.Bend(f, c, w.cmax[f]);

        void Glow(W w, float dt)
        {
            for (int f = 0; f < 5; f++)
            {
                int ch = f == 0 ? 0 : f == 1 ? 1 : 2;
                bool mine = w.right == fbRight;
                float want = mine && pressed[ch] ? 1f : 0f;
                w.glow[f] = Mathf.MoveTowards(w.glow[f], want, dt * (want > w.glow[f] ? 14f : 4f));
                float gk = mine && chargeSide == ch ? charge : 0f;
                // 这根手指上的黄铜（销钉帽、铜箍、系线环）发光：按下一闪暖白，蓄力越久越金
                var m = w.model.brass[f]; if (!m) continue;
                m.SetColor("_EmissionColor", new Color(1f, .78f, .42f) * (w.glow[f] * 1.4f) + new Color(1f, .62f, .12f) * (gk * 2.0f));
            }
        }
    }
}
