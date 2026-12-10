using UnityEngine;

namespace StringBrawl
{
    /// <summary>把一只手的手指 / 手掌数据翻译成木偶动作。按真机测试结论只用三路手指：拇指、食指、后三指（中指无名指小指一起）。
    /// 手势和动作对得上（拉线的动作就是出招的动作）：
    ///   一条规则管三根手指：按一下 = 快招，按住不放 = 蓄力，松开 = 重招。
    ///   拇指 = 左拳 / 左重拳（勾拳）；食指 = 右拳 / 右重拳（直拳）；后三指 = 踢 / 回旋踢；
    ///   五指握拳不放 = 抱头防守；怒气满时拇指食指捏住、往下一拽 = 必杀（同一只手）；
    ///   手往下一沉 = 蹲；手往上一提 = 跳；手掌平移 = 走（按相对位移放大，手放哪都行）。
    /// “按一下”在松开时才算（0.35 秒内弯下又伸开），这样握拳、捏合时顺带弯了的手指不会误出拳。</summary>
    public class SBGestures
    {
        public enum Act { None, JabL, JabR, Heavy, Kick, Jump, Duck, HeavyL, HeavyKick, Ult }
        public static bool IsKick(Act a) => a == Act.Kick || a == Act.HeavyKick;
        public static bool IsHeavy(Act a) => a == Act.Heavy || a == Act.HeavyL || a == Act.HeavyKick;
        public static int Arm(Act a) => a == Act.JabL || a == Act.HeavyL ? 0 : 1;

        // 弯曲阈值（带滞后，压掉追踪抖动）
        const float Down = 0.55f, Up = 0.35f, TapMax = 0.38f, ChargeAfter = 0.38f;
        // 拇指单独放宽（真机上拇指“按一下”的幅度小、也慢一点；12-08 PICO 反馈拇指刺拳不稳）
        const float ThumbDown = 0.42f, ThumbUp = 0.26f, ThumbTapMax = 0.45f;

        class Ch { public bool down; public float t0; public bool spoiled; public float after = ChargeAfter; }   // after：按住多久之后算“蓄力”（之前松开 = 快招）
        readonly Ch thumb = new() { after = ThumbTapMax }, index = new(), rear = new();

        public bool Guard { get; private set; }       // 五指握拳
        public bool Pinch { get; private set; }       // 拇指食指捏住
        public float Charge { get; private set; }     // 蓄力 0..1（正在按住的那根手指）
        public int ChargeSide { get; private set; }   // 0 = 左拳（拇指）1 = 右拳（食指）2 = 腿（后三指）
        public float Released { get; private set; }   // 刚松开的那一下蓄了多少（0..1），重招的力度按它加
        static bool Holding(Ch c, float now) => c.down && !c.spoiled && now - c.t0 > c.after;
        /// <summary>第 ch 路手指此刻是不是“按着”（0 = 拇指，1 = 食指，2 = 后三指）：木偶手上那根手指的铜环跟着亮。</summary>
        public bool Pressed(int ch) { var c = ch == 0 ? thumb : ch == 1 ? index : rear; return c.down && !c.spoiled; }
        public bool Charging => Holding(thumb, Time.unscaledTime) || Holding(index, Time.unscaledTime) || Holding(rear, Time.unscaledTime);
        bool pinchWas; float guardSince = -9f;
        public string Last { get; private set; } = "";
        float lastY, vy; bool hasY; float vertCool;
        readonly (float t, float y)[] yHist = new (float, float)[48]; int yHead, yCount;
        void ClearY() { yCount = 0; yHead = 0; }

        // ───── 必杀的“抓住提线往下拽” ─────
        // 12-10 同事真机反馈“捏住往下拽识别不到”。原来的判定太死：
        //   ① 只认捏上之后 0.6 秒内拽下去——照提示“捏住，往下一拽”先捏住、停一下再拽，永远超时；
        //   ② 捏合只认两个指尖相距 2.2 厘米以内——很多人捏线是拇指压在食指侧面，指尖相距 3~4 厘米；
        //   ③ 拽得快时追踪会抖，捏合一断就从头算，这一下还被当成“蹲”。
        // 现在（只在怒气满、UltArmed 时生效，平时的蹲 / 捏合规则不变）：
        //   · 捏住多久都行，只看最近 0.5 秒里手从最高点落下多少：≥ 4 厘米且还在往下走，或 ≥ 5 厘米（慢慢拽也算；
        //     捏着手慢慢垂下去——几秒钟掉几厘米——不算）；
        //   · 捏合认两种：指尖相距 ≤ 约 2.8 厘米（原来 2.2）；或拇指尖贴着食指远端关节（侧捏）。
        //     都要求食指尖离掌心够远——握拳时食指尖缩在掌心里，这样握拳防守再往下沉不会被当成必杀；
        //   · 捏合断开、手短暂跟丢，0.25 秒内都还算“捏着”；捏着（含宽限）往下走不算蹲。
        public bool UltArmed;                          // 怒气满了（SBMatch 每帧设）
        public bool Gripping { get; private set; }     // 此刻算“抓住了提线”（含宽限）
        public bool GripStarted { get; private set; }  // 这一帧刚抓住
        const float GripGrace = 0.25f, YankWin = 0.5f;
        float gripLast = -9f, gripStart = -9f, ultFired = -9f, gripMaxDrop, gripMaxV, gripMinGap = 9f;
        float gy, missGap = 9f, missGapSide = 9f, lastMissLog = -9f;
        readonly (float t, float y)[] gHist = new (float, float)[96]; int gHead, gCount;
        float HistPeak(float from, float now, float y) { float m = y; for (int k = 0; k < gCount; k++) { var e = gHist[k]; if (e.t >= from && e.t <= now) m = Mathf.Max(m, e.y); } return m; }
        float HistAt(float t0, out float tAt) { float best = 9f, yy = 0f; tAt = -9f; for (int k = 0; k < gCount; k++) { var e = gHist[k]; float d = Mathf.Abs(e.t - t0); if (d < best) { best = d; yy = e.y; tAt = e.t; } } return yy; }

        public Act Update(SBHands.Hand h) => Update(h, Time.unscaledTime, Time.unscaledDeltaTime);

        /// <summary>now / dt 可由外部给（编辑器里的手势测试台按固定帧率喂假数据）。</summary>
        public Act Update(SBHands.Hand h, float now, float udt)
        {
            if (h == null || !h.tracked) { Reset(); if (now - gripLast > GripGrace) Gripping = false; GripStarted = false; return Act.None; }
            float t = h.curl[0], ix = h.curl[1], r = (h.curl[2] + h.curl[3] + h.curl[4]) / 3f;
            float pinchD = Vector3.Distance(h.tips[0], h.tips[1]);
            Pinch = Pinch ? pinchD < 0.04f : pinchD < 0.022f;
            // 握拳 = 防守。真机上握拳时拇指常常量不出多少弯曲（它是搭在别的手指外面的），所以：
            //   进入：食指和后三指都握紧，拇指只要稍微收一点；或者三路都中等程度握住。
            //   保持：食指和后三指还握着就算（拇指不管），并且至少保持 0.15 秒，不会一抖就掉。
            bool enter = (ix > 0.5f && r > 0.5f && t > 0.18f) || (t > 0.42f && ix > 0.42f && r > 0.42f);
            bool stay = (ix > 0.3f && r > 0.3f) || now - guardSince < 0.15f;
            bool g2 = Guard ? stay : enter;
            if (g2 && !Guard) guardSince = now;
            Guard = g2;
            // 握拳 / 捏合期间按下的手指都作废（松开时不出招）
            if (Guard || Pinch) { thumb.spoiled |= thumb.down; index.spoiled |= index.down; rear.spoiled |= rear.down; }

            var act = Act.None;
            act = Pick(act, Step(thumb, t, now, Act.JabL, Act.HeavyL, down: ThumbDown, up: ThumbUp));
            act = Pick(act, Step(index, ix, now, Act.JabR, Act.Heavy));
            act = Pick(act, Step(rear, r, now, Act.Kick, Act.HeavyKick, needOthersOpen: true, others: Mathf.Max(t, ix)));
            Charge = 0f;
            var chs = new[] { thumb, index, rear };
            for (int i = 0; i < 3; i++)
                if (Holding(chs[i], now)) { float c = Mathf.Clamp01((now - chs[i].t0 - chs[i].after) / 0.6f); if (c >= Charge) { Charge = c; ChargeSide = i; } }

            // 必杀：同一只手抓住提线（捏住）往下一拽
            pinchWas = Pinch;
            // 手掌高度先轻微平滑（约 2 帧）：追踪抖动不会把“只往下 3 厘米”量成 4 厘米
            gy = gCount == 0 || now - gHist[(gHead + gHist.Length - 1) % gHist.Length].t > 0.1f ? h.palm.y : Mathf.Lerp(gy, h.palm.y, 0.5f);
            gHist[gHead] = (now, gy); gHead = (gHead + 1) % gHist.Length; if (gCount < gHist.Length) gCount++;
            {
                float side = Vector3.Distance(h.tips[0], h.idxDistal);
                bool held = now - gripLast <= GripGrace;
                // 食指尖离掌心够远、食指没握死 = 不是握拳（开始抓要求严一点，抓住之后放宽，免得拽的时候抖掉）
                bool idxOut = Vector3.Distance(h.tips[1], h.palm) > (held ? 0.5f : 0.62f) * h.size && (held || ix < 0.8f);
                float k = Mathf.Clamp(h.size * 0.29f, 0.024f, 0.03f);
                bool grip = idxOut && (pinchD < (held ? k + 0.014f : k) || side < (held ? 0.034f : 0.022f));
                GripStarted = grip && !held;
                if (GripStarted) { gripStart = now; gripMaxDrop = 0f; gripMaxV = 0f; gripMinGap = 9f; }
                if (grip) { gripLast = now; gripMinGap = Mathf.Min(gripMinGap, Mathf.Min(pinchD, side)); }
                bool wasGripping = Gripping;
                Gripping = now - gripLast <= GripGrace;
                if (UltArmed && Gripping)
                {
                    float y0 = gy;
                    float peak = HistPeak(Mathf.Max(gripStart - 0.12f, now - YankWin), now, y0);   // 抓的同时已经在拽也算：往前多看 0.12 秒
                    float drop = peak - y0;
                    float yb = HistAt(now - 0.12f, out float tb); float vdown = tb > -9f && now - tb > 0.02f ? (yb - y0) / (now - tb) : 0f;
                    gripMaxDrop = Mathf.Max(gripMaxDrop, drop); gripMaxV = Mathf.Max(gripMaxV, vdown);
                    if (act == Act.None && now - ultFired > 0.8f && ((drop > 0.04f && vdown > 0.12f) || drop > 0.05f))
                    { act = Act.Ult; ultFired = now; vertCool = 0.5f; ClearY(); Debug.Log($"[SB] 必杀识别：下落 {drop * 100f:0.0}cm，速度 {vdown:0.00}m/s，捏住 {now - gripStart:0.00}s，指距最近 {gripMinGap * 100f:0.0}cm"); }
                }
                // 真机诊断：怒气满时没成的尝试写进日志（同事看 logcat 就知道差在哪）
                if (UltArmed && wasGripping && !Gripping && now - ultFired > 1f && gripMaxDrop > 0.015f)
                    Debug.Log($"[SB] 必杀未成：捏了 {gripLast - gripStart:0.00}s，最大下落 {gripMaxDrop * 100f:0.0}cm（要 4~5），最快 {gripMaxV:0.00}m/s，指距最近 {gripMinGap * 100f:0.0}cm");
                if (UltArmed && !Gripping) { missGap = Mathf.Min(missGap, pinchD); missGapSide = Mathf.Min(missGapSide, side); }
                if (!UltArmed || Gripping) { missGap = missGapSide = 9f; }
            }

            // 手掌上下 = 跳 / 蹲。12-08 PICO 反馈“跳与下蹲有时不生效”（坐着、手累的时候动作小、慢）：
            //   速度够快（0.65 米/秒）就算；或者 0.3 秒内往上 / 往下移动了 4 厘米以上、而且还在往那边走（≥ 0.3 米/秒）也算
            //   冷却 0.45 秒，免得一次动作算两次
            float y = h.palm.y;
            if (hasY) vy = Mathf.Lerp(vy, (y - lastY) / Mathf.Max(udt, 1e-3f), 0.5f);
            lastY = y; hasY = true;
            yHist[yHead] = (now, y); yHead = (yHead + 1) % yHist.Length; if (yCount < yHist.Length) yCount++;
            float yMin = y, yMax = y;
            for (int k = 0; k < yCount; k++) { var e = yHist[k]; if (now - e.t > 0.3f) continue; yMin = Mathf.Min(yMin, e.y); yMax = Mathf.Max(yMax, e.y); }
            vertCool -= udt;
            if (vertCool <= 0 && act == Act.None && !Pinch && !(UltArmed && Gripping))
            {
                if (vy > 0.65f || (y - yMin > 0.04f && vy > 0.3f)) { act = Act.Jump; vertCool = 0.45f; ClearY(); }
                else if (vy < -0.6f || (yMax - y > 0.04f && vy < -0.3f))
                {
                    act = Act.Duck; vertCool = 0.45f; ClearY();
                    if (UltArmed && now - lastMissLog > 2f && missGap < 0.06f) { lastMissLog = now; Debug.Log($"[SB] 必杀未成：往下拽了，但没认出捏合（期间指尖最近 {missGap * 100f:0.0}cm，拇指到食指侧面最近 {missGapSide * 100f:0.0}cm）"); }
                    missGap = missGapSide = 9f;
                }
            }
            if (act != Act.None) Last = act.ToString();
            return act;
        }

        static Act Pick(Act a, Act b) => a != Act.None ? a : b;

        Act Step(Ch c, float v, float now, Act tap, Act heavy, bool needOthersOpen = false, float others = 0f, float down = Down, float up = Up)
        {
            if (!c.down && v > down) { c.down = true; c.t0 = now; c.spoiled = Guard || Pinch || (needOthersOpen && others > 0.45f); return Act.None; }
            if (c.down && v < up)
            {
                c.down = false;
                if (c.spoiled) return Act.None;
                float held = now - c.t0;
                if (held <= c.after) return tap;
                Released = Mathf.Clamp01((held - c.after) / 0.6f); return heavy;
            }
            return Act.None;
        }

        void Reset()
        {
            thumb.down = index.down = rear.down = false;
            Guard = Pinch = pinchWas = false; Charge = 0; hasY = false; vy = 0; ClearY();
        }
    }
}
