using UnityEngine;

namespace StringBrawl
{
    /// <summary>难度测试台里的假玩家（只在编辑器的 bench 命令里用，真机不生效）。直接给木偶下指令，不走手势识别。
    /// mode 0「连打型」：贴上去左右拳一直按，不防、不躲——代表 PICO 反馈里“干脆一直连打”的玩家。
    /// mode 1「会应对型」：按真人的反应速度（看见对手发红后约 0.3 秒才动）看预警：拳套红就蹲、腿红就跳；
    ///   躲开后拳套发金光就马上反击；对手一直举防守就蓄一记重招；平时只试探一两下，不乱按。偶尔也会看错。</summary>
    public class SBBenchBot : MonoBehaviour
    {
        public SBPuppet self, foe;
        [System.NonSerialized] public System.Func<Vector3, Vector3> clamp;
        public int mode;
        public float react = 0.3f, miss = 0.1f;
        public int dodges, tries;   // 统计：躲开几次 / 尝试躲几次

        float next, actAt = -1f, counterAt = -1f, holdFrom = -1f, foeGuardFrom = -1f;
        SBGestures.Act seenAct; bool wasWind; int k; float lastReactT = -9f;

        Vector3 C(Vector3 p) => clamp != null ? clamp(p) : p;

        void Update()
        {
            if (!self || !foe || !self.Ready || !foe.Ready || self.KO || foe.KO) { if (self) self.guard = false; return; }
            float now = Time.time;
            var me = self.Root.position; var him = foe.Root.position;
            var away = me - him; away.y = 0; float d = away.magnitude; away = d < 1e-3f ? Vector3.forward : away / d;
            float reach = self.Reach; bool inRange = d < reach + self.H * 0.3f;
            self.guard = false;

            if (mode == 0)
            {
                self.target = C(him + away * reach * 0.8f);
                if (now >= next && inRange) { self.Do(k++ % 2 == 0 ? SBGestures.Act.JabL : SBGestures.Act.JabR); next = now + 0.3f; }
                return;
            }

            // ── 看预警：对手开始预备（或者假动作换了一招）→ 记下是哪一类招，过一个反应时间再躲 ──
            bool wind = foe.WindingUp; var fa = foe.ActiveAttack;
            // 真人的“心理不应期”：刚做完一个反应、紧接着又要反应时，第二下会慢 0.1–0.2 秒，也更容易错
            bool prp = now - lastReactT < 0.8f;
            if (wind && (!wasWind || fa != seenAct)) { seenAct = fa; actAt = now + react + Random.Range(-0.04f, 0.08f) + (prp ? Random.Range(0.1f, 0.2f) : 0f); }
            wasWind = wind;
            if (actAt > 0 && now >= actAt)
            {
                // 预备还很长：真人看着它一直发红，会等到快打出来再躲（蹲 / 跳只维持一小会儿）
                if (foe.WindingUp && foe.ActiveAttack == seenAct && foe.WindLeft > 0.42f) actAt = now + foe.WindLeft - 0.3f + Random.Range(-0.06f, 0.06f);
                else
                {
                    actAt = -1f;
                    if (foe.WindingUp && foe.ActiveAttack == seenAct)
                    {
                        tries++; bool kick = SBGestures.IsKick(seenAct); lastReactT = now;
                        if (Random.value < miss + (prp ? 0.12f : 0f)) { if (Random.value < 0.5f) self.Do(kick ? SBGestures.Act.Duck : SBGestures.Act.Jump); }   // 看错 / 慢了
                        else self.Do(kick ? SBGestures.Act.Jump : SBGestures.Act.Duck);
                    }
                }
            }

            // ── 躲开了（拳套发金光）：反应过来就反击 ──
            if (self.CounterReady && counterAt < 0) counterAt = now + react * 0.8f;
            if (!self.CounterReady) counterAt = -1f;
            if (counterAt > 0 && now >= counterAt)
            {
                self.target = C(him + away * reach * 0.75f);
                if (inRange && !self.Busy) { self.Do(Random.value < 0.5f ? SBGestures.Act.JabR : SBGestures.Act.JabL); counterAt = now + 9f; dodges++; next = now + 0.35f; }
                return;
            }

            // ── 对手一直举着防守：蓄一记重招（按住约 0.55 秒再松开）──
            if (foe.GuardUp) { if (foeGuardFrom < 0) foeGuardFrom = now; } else foeGuardFrom = -1f;
            if (holdFrom > 0)
            {
                self.charge = Mathf.Clamp01((now - holdFrom) / 0.9f);
                self.target = C(him + away * reach * 0.8f);
                if (now - holdFrom >= 0.55f) { self.Do(Random.value < 0.5f ? SBGestures.Act.Heavy : SBGestures.Act.HeavyL, -1f, self.charge); self.charge = 0f; holdFrom = -1f; next = now + Random.Range(0.9f, 1.4f); }
                return;
            }

            // ── 平时：站在对手够不着的边上；隔一会儿上去试探一两下（不乱按）──
            bool threat = foe.WindingUp || actAt > 0;
            bool go = !threat && now >= next;
            self.target = C(him + away * (go ? reach * 0.8f : Mathf.Max(foe.Reach * 1.1f, reach * 1.05f)));
            if (go && inRange && !self.Busy)
            {
                if (foeGuardFrom > 0 && now - foeGuardFrom > 0.5f) { holdFrom = now; return; }
                float r = Random.value;
                self.Do(r < 0.25f ? SBGestures.Act.Kick : r < 0.62f ? SBGestures.Act.JabL : SBGestures.Act.JabR);
                next = now + (Random.value < 0.35f ? 0.3f : Random.Range(0.9f, 1.5f));   // 有时连两下
            }
        }
    }
}
