using System.Threading.Tasks;
using UnityEngine;

namespace StringBrawl
{
    /// <summary>背景音乐：全部用代码现场合成（原创，没有任何外部曲目 / 采样，可商用无版权风险）。
    /// - 菜单 / 练习：92 拍每分钟，16 小节（约 42 秒）一个循环：前 4 小节只有拨弦琶音 → 第 5 小节起加一条慢旋律 → 第 9~12 小节转到 F 大调色彩（大三和弦琶音）→ 回到开头收在 D 上；
    /// - 比赛：132 拍每分钟，32 小节（约 58 秒）一个循环：A 段 → A 段变奏（主旋律后面跟一个低八度的回声）→ B 段（底鼓减半、太鼓更密、新旋律、贝斯走五度）
    ///   → A 段再现（补十六分镲往前推），最后半小节太鼓滚奏接回开头的锣；
    /// - 紧张层：和比赛音乐一样长、同时播放的另一轨（十六分镲 + 反拍太鼓 + 低音十六分震音 + 高音拨弦震音），
    ///   决胜局（一比一）或任一方残血时淡入，两轨一起升高半音（越打越急）；
    /// 切换时交叉淡入淡出。合成放在后台线程，不卡开场。
    /// 以前这里还有一条一直响的观众人声底噪，12-08 PICO 反馈后去掉了：观众声现在只在打中 / 倒地 / KO 时由 SBFx.Crowd 起一波。</summary>
    public class SBMusic : MonoBehaviour
    {
        const int SR = 32000;
        AudioSource menuSrc, fightSrc, tenseSrc;
        Task<float[]> menuJob, fightJob, tenseJob;
        bool wantFight; float tenseWant, tense;
        public float volume = 0.32f;
        static readonly float Semi = Mathf.Pow(2f, 1f / 12f);

        void Start()
        {
            menuSrc = MakeSrc(); fightSrc = MakeSrc(); tenseSrc = MakeSrc();
            menuJob = Task.Run(() => Compose(0));
            fightJob = Task.Run(() => Compose(1));
            tenseJob = Task.Run(() => Compose(2));
        }

        AudioSource MakeSrc()
        {
            var a = gameObject.AddComponent<AudioSource>();
            a.loop = true; a.spatialBlend = 0; a.volume = 0; a.playOnAwake = false; a.priority = 0;
            return a;
        }

        public void Fight(bool on) => wantFight = on;
        /// <summary>紧张程度 0~1：决胜局 / 残血时给 1，平时给 0。</summary>
        public void Tension(float k) => tenseWant = Mathf.Clamp01(k);
        /// <summary>调试：各轨音量、音高、播放位置。</summary>
        public string DebugState() => $"menu {menuSrc.volume:0.00} fight {fightSrc.volume:0.00}@{(fightSrc.clip ? fightSrc.timeSamples / (float)SR : -1):0.0}s/{(fightSrc.clip ? fightSrc.clip.length : -1):0.0}s tense {tenseSrc.volume:0.00}@{(tenseSrc.clip ? tenseSrc.timeSamples / (float)SR : -1):0.0}s pitch {fightSrc.pitch:0.000} menuLen {(menuSrc.clip ? menuSrc.clip.length : -1):0.0}s";

        void Update()
        {
            Ready(ref menuJob, menuSrc, "menu");
            Ready(ref fightJob, fightSrc, "fight");
            Ready(ref tenseJob, tenseSrc, "tense");
            float dt = Time.unscaledDeltaTime;
            menuSrc.volume = Mathf.MoveTowards(menuSrc.volume, wantFight ? 0 : volume, dt * 0.5f);
            fightSrc.volume = Mathf.MoveTowards(fightSrc.volume, wantFight ? volume : 0, dt * 0.8f);
            // 比赛音乐每次进场从头（锣声）开始
            if (wantFight && fightSrc.clip && fightSrc.volume < 0.02f && !justStarted) { fightSrc.timeSamples = 0; justStarted = true; }
            if (!wantFight) justStarted = false;
            // 紧张层：2 秒淡入、3 秒淡出；比赛音乐和紧张层一起升半音（两轨音高始终一样，所以一直对得上拍）
            tense = Mathf.MoveTowards(tense, wantFight ? tenseWant : 0f, dt * (tenseWant > tense ? 0.5f : 0.33f));
            fightSrc.pitch = tenseSrc.pitch = Mathf.Lerp(1f, Semi, Mathf.SmoothStep(0f, 1f, tense));
            tenseSrc.volume = fightSrc.volume * tense * 0.9f;
            // 两轨一样长：紧张层还听不见的时候，把它的播放位置对齐到比赛音乐上（听得见时不动它，免得跳）
            if (tenseSrc.clip && fightSrc.clip && tenseSrc.isPlaying && fightSrc.isPlaying && tenseSrc.volume < 0.005f
                && tenseSrc.clip.samples == fightSrc.clip.samples && Mathf.Abs(tenseSrc.timeSamples - fightSrc.timeSamples) > SR / 200)
                tenseSrc.timeSamples = fightSrc.timeSamples;
        }
        bool justStarted;

        static void Ready(ref Task<float[]> job, AudioSource src, string name)
        {
            if (job == null || !job.IsCompleted) return;
            var data = job.Result; job = null;
            var c = AudioClip.Create("bgm_" + name, data.Length, 1, SR, false); c.SetData(data, 0);
            src.clip = c; src.Play();
        }

        // ───────────── 作曲 ─────────────
        static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

        // D 小调。A 段：Dm Dm B♭ C Dm Dm F A；B 段每个和弦停两小节：B♭ B♭ C C F F A A（更开阔）
        static readonly int[] RootsA = { 38, 38, 34, 36, 38, 38, 41, 33 };
        static readonly int[] RootsB = { 34, 34, 36, 36, 41, 41, 33, 33 };
        static int FightRoot(int bar) => (bar / 8) % 4 == 2 ? RootsB[bar % 8] : RootsA[bar % 8];

        /// <summary>kind：0 = 菜单，1 = 比赛，2 = 比赛的紧张层。</summary>
        static float[] Compose(int kind)
        {
            bool fight = kind >= 1;
            float bpm = fight ? 132f : 92f; int bars = fight ? 32 : 16;
            float step = 60f / bpm / 4f;                 // 十六分音符
            int len = Mathf.RoundToInt(bars * 16 * step * SR);
            var o = new float[len];
            var rnd = new System.Random(kind == 0 ? 7 : kind == 1 ? 11 : 13);
            float N() => (float)(rnd.NextDouble() * 2 - 1);
            int At(int bar, int s16) => Mathf.RoundToInt((bar * 16 + s16) * step * SR);

            if (kind == 2)
            {
                // 紧张层：和比赛音乐逐小节同一个根音，叠上去不打架
                for (int bar = 0; bar < bars; bar++)
                {
                    int root = FightRoot(bar);
                    for (int h = 0; h < 16; h++) Hat(o, At(bar, h), h % 4 == 2 ? 0.12f : 0.06f, N);                         // 十六分镲，反拍重
                    foreach (var s in new[] { 2, 6, 10, 14 }) Taiko(o, At(bar, s), 0.32f, N);                                // 反拍太鼓
                    Taiko(o, At(bar, 15), 0.22f, N);
                    for (int e = 0; e < 16; e++) Bass(o, At(bar, e), step * 0.8f, Hz(root + 12 + (e % 4 == 3 ? 7 : 0)), 0.1f);   // 低音十六分震音
                    for (int e = 0; e < 16; e += 2) Pluck(o, At(bar, e), Hz(root + 36 + (e % 4 == 2 ? 7 : 0)), 0.25f, 0.05f + 0.006f * e, N);   // 高音震音，越到小节末越响
                }
                return Finish(o, 0.6f);
            }

            // 五声音阶主题（十六分位置, MIDI）
            (int s, int n)[] motifA = { (0, 62), (3, 65), (6, 67), (8, 69), (10, 72), (12, 69), (14, 67) };
            (int s, int n)[] motifB = { (0, 74), (2, 72), (4, 69), (6, 67), (8, 65), (10, 67), (12, 62) };
            // B 段的新旋律：从高处往下走 / 从低处往上走，一问一答
            (int s, int n)[] motifC = { (0, 81), (3, 79), (6, 77), (8, 74), (11, 72), (14, 74) };
            (int s, int n)[] motifD = { (0, 72), (2, 74), (4, 77), (7, 79), (10, 77), (12, 74) };
            // 菜单：根音（16 小节）和第 5 小节起的慢旋律（每小节两三个长音）
            int[] mRoots = { 38, 34, 36, 33, 38, 34, 36, 33, 41, 36, 34, 33, 38, 34, 36, 33 };
            (int s, int n)[][] mel =
            {
                new[] { (0, 74), (8, 72) }, new[] { (0, 69), (6, 67), (12, 69) }, new[] { (0, 72), (8, 74) }, new[] { (0, 69), (8, 67) },
                new[] { (0, 77), (8, 72) }, new[] { (0, 79), (6, 74), (12, 72) }, new[] { (0, 74), (8, 77) }, new[] { (0, 69), (4, 72), (8, 74) },
                new[] { (0, 74), (8, 72) }, new[] { (0, 69), (6, 67), (12, 69) }, new[] { (0, 67), (8, 65) }, new[] { (0, 62) },
            };

            for (int bar = 0; bar < bars; bar++)
            {
                if (fight)
                {
                    int sec = bar / 8, b8 = bar % 8, root = FightRoot(bar);   // 段落：0 = A，1 = A 变奏，2 = B，3 = A 再现
                    bool half = sec == 2 && b8 < 4;                               // B 段前半：底鼓减半，留出空间
                    for (int b = 0; b < 4; b++) if (!half || b % 2 == 0) Kick(o, At(bar, b * 4), 0.55f);
                    Taiko(o, At(bar, 0), 0.6f, N); Taiko(o, At(bar, 6), 0.45f, N); if (bar % 2 == 1) Taiko(o, At(bar, 14), 0.4f, N);
                    if (sec == 2) { Taiko(o, At(bar, 10), 0.38f, N); Taiko(o, At(bar, 11), 0.3f, N); }
                    Clap(o, At(bar, 4), 0.32f, N); Clap(o, At(bar, 12), 0.32f, N);
                    for (int h = 0; h < 8; h++) Hat(o, At(bar, h * 2), h % 2 == 1 ? 0.13f : 0.07f, N);
                    if (sec == 3 || b8 == 7) for (int h = 0; h < 8; h++) Hat(o, At(bar, h * 2 + 1), 0.05f, N);   // 再现段和每段最后一小节补十六分，推着往前走
                    foreach (var s in new[] { 3, 7, 10, 14 }) Block(o, At(bar, s), 0.12f);
                    // 贝斯：八分音符走线（A 段根音 / 八度 / 五度；B 段一直在根音和五度之间晃）
                    int[] line = sec == 2 ? new[] { 0, 7, 12, 7, 0, 7, 10, 7 } : new[] { 0, 0, 12, 0, 7, 0, 10, 12 };
                    for (int e = 0; e < 8; e++) Bass(o, At(bar, e * 2), step * 2 * 0.9f, Hz(root + line[e]), 0.22f);
                    if (sec == 2)
                    {
                        var m = b8 % 2 == 0 ? motifC : motifD;
                        foreach (var (s, n) in m) Pluck(o, At(bar, s), Hz(n - (b8 >= 4 ? 0 : 12)), 0.9f, b8 >= 4 ? 0.28f : 0.24f, N);   // 前半低八度，后半回到原位
                    }
                    else
                    {
                        var m = (b8 / 2) % 2 == 0 ? motifA : motifB;
                        int up = b8 >= 4 && b8 < 6 ? 12 : 0;
                        if (b8 % 2 == 0 || b8 == 7)
                            foreach (var (s, n) in m) Pluck(o, At(bar, s), Hz(n + up), 0.9f, 0.3f, N);
                        else
                            foreach (var (s, n) in m) if (s % 4 == 0) Pluck(o, At(bar, s), Hz(n + up - 12), 0.7f, 0.18f, N);
                        if (sec == 1 && b8 % 2 == 0) foreach (var (s, n) in m) Pluck(o, At(bar, s + 1), Hz(n + up - 12), 0.5f, 0.1f, N);   // 变奏：低八度的回声，晚一个十六分
                    }
                    if (b8 == 7 && sec < 3) Taiko(o, At(bar, 15), 0.35f, N);                                             // 段落交界处补一下
                    if (bar == bars - 1) for (int r = 8; r < 16; r++) Taiko(o, At(bar, r), 0.22f + 0.03f * (r - 8), N);   // 最后半小节太鼓滚奏，接回开头的锣
                }
                else
                {
                    int root = mRoots[bar];
                    bool major = bar >= 8 && bar < 12;   // 第 9~12 小节：大三和弦琶音，亮一点
                    Taiko(o, At(bar, 0), 0.35f, N); if (bar % 2 == 1) Taiko(o, At(bar, 10), 0.25f, N);
                    foreach (var s in new[] { 4, 7, 12, 14 }) Block(o, At(bar, s), bar < 4 ? 0.07f : 0.09f);
                    Bass(o, At(bar, 0), step * 16 * 0.95f, Hz(root), 0.16f);
                    Bass(o, At(bar, 0), step * 16 * 0.95f, Hz(root + 7), 0.07f);
                    // 琶音：五声音阶上行再下行（有旋律时轻一点让出来）
                    int[] arp = major ? new[] { 0, 4, 7, 12, 16, 12, 7, 4 } : new[] { 0, 3, 5, 7, 10, 12, 10, 7 };
                    float av = bar >= 4 ? 0.75f : 1f;
                    for (int a = 0; a < 8; a++) Pluck(o, At(bar, a * 2), Hz(root + 24 + arp[a]), 1.4f, (a == 0 ? 0.28f : 0.18f) * av, N);
                    if (bar >= 4) foreach (var (s, n) in mel[bar - 4]) Pluck(o, At(bar, s), Hz(n), 2.2f, 0.17f, N);
                    if (bar == bars - 1) Pluck(o, At(bar, 14), Hz(root + 36), 1.6f, 0.15f, N);
                }
            }
            if (fight) Gong(o, 0, 0.25f);
            return Finish(o, 0.85f);
        }

        // 软削波 + 归一到给定峰值；首尾各 5 毫秒淡入淡出，防止循环点“咔”一声（Add 越界的部分已经绕回开头，循环本身无缝）
        static float[] Finish(float[] o, float target)
        {
            int len = o.Length; float peak = 0;
            for (int i = 0; i < len; i++) { o[i] = (float)System.Math.Tanh(o[i] * 1.3f); peak = Mathf.Max(peak, Mathf.Abs(o[i])); }
            float g = peak > 0 ? target / peak : 1f;
            for (int i = 0; i < len; i++) o[i] *= g;
            int f = SR / 200;
            for (int i = 0; i < f; i++) { float k = i / (float)f; o[i] *= k; o[len - 1 - i] *= k; }
            return o;
        }

        // 写入（越界的部分绕回开头，循环天然无缝）
        static void Add(float[] o, int at, float v) { int i = at % o.Length; if (i < 0) i += o.Length; o[i] += v; }

        static void Kick(float[] o, int at, float vol)
        {
            int n = (int)(0.28f * SR); float ph = 0;
            for (int i = 0; i < n; i++) { float t = i / (float)SR; float f = 45f + 110f * Mathf.Exp(-t * 30f); ph += f / SR; Add(o, at + i, Mathf.Sin(ph * 2 * Mathf.PI) * Mathf.Exp(-t * 9f) * vol); }
        }
        static void Taiko(float[] o, int at, float vol, System.Func<float> N)
        {
            int n = (int)(0.6f * SR); float ph = 0, lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR; float f = 62f + 40f * Mathf.Exp(-t * 18f); ph += f / SR; lp = Mathf.Lerp(lp, N(), 0.15f);
                Add(o, at + i, (Mathf.Sin(ph * 2 * Mathf.PI) * Mathf.Exp(-t * 5f) + lp * Mathf.Exp(-t * 40f) * 1.5f) * vol);
            }
        }
        static void Clap(float[] o, int at, float vol, System.Func<float> N)
        {
            int n = (int)(0.16f * SR); float lp = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR; float x = N(); lp = Mathf.Lerp(lp, x, 0.3f);
                float env = Mathf.Exp(-t * 22f) * (t < 0.02f ? (Mathf.Repeat(t, 0.007f) < 0.0035f ? 1f : 0.4f) : 1f);
                Add(o, at + i, (x - lp) * env * vol);
            }
        }
        static void Hat(float[] o, int at, float vol, System.Func<float> N)
        {
            int n = (int)(0.05f * SR); float lp = 0;
            for (int i = 0; i < n; i++) { float t = i / (float)SR; float x = N(); lp = Mathf.Lerp(lp, x, 0.6f); Add(o, at + i, (x - lp) * Mathf.Exp(-t * 70f) * vol); }
        }
        static void Block(float[] o, int at, float vol)
        {
            int n = (int)(0.07f * SR);
            for (int i = 0; i < n; i++) { float t = i / (float)SR; Add(o, at + i, (Mathf.Sin(t * 2 * Mathf.PI * 880f) + 0.5f * Mathf.Sin(t * 2 * Mathf.PI * 1420f)) * Mathf.Exp(-t * 60f) * vol); }
        }
        static void Bass(float[] o, int at, float dur, float f, float vol)
        {
            int n = (int)(dur * SR);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR; float p = t * f * 2 * Mathf.PI;
                float env = Mathf.Min(1f, t * 200f) * Mathf.Min(1f, (dur - t) * 60f) * (0.75f + 0.25f * Mathf.Exp(-t * 6f));
                Add(o, at + i, (Mathf.Sin(p) + 0.35f * Mathf.Sin(p * 2) + 0.15f * Mathf.Sin(p * 3)) * env * vol);
            }
        }
        // Karplus-Strong 拨弦：一小段噪声在延迟线里反复平均衰减，听起来就是“铮”的一声弦
        static void Pluck(float[] o, int at, float f, float dur, float vol, System.Func<float> N)
        {
            int p = Mathf.Max(2, Mathf.RoundToInt(SR / f)); var buf = new float[p];
            for (int i = 0; i < p; i++) buf[i] = N();
            // 拨的位置：去掉一点高频（不刺耳）
            for (int k = 0; k < 2; k++) for (int i = 0; i < p; i++) buf[i] = 0.5f * (buf[i] + buf[(i + 1) % p]);
            int n = (int)(dur * SR), j = 0; float decay = 0.996f;
            for (int i = 0; i < n; i++)
            {
                float v = buf[j]; int nx = (j + 1) % p;
                buf[j] = 0.5f * (buf[j] + buf[nx]) * decay; j = nx;
                float env = Mathf.Min(1f, (n - i) / (SR * 0.05f));
                Add(o, at + i, v * vol * env);
            }
        }
        static void Gong(float[] o, int at, float vol)
        {
            float[] fr = { 98f, 141f, 196.5f, 233f, 311f, 392.4f }; float[] am = { 1f, 0.6f, 0.5f, 0.35f, 0.25f, 0.18f };
            int n = (int)(3.2f * SR);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR, s = 0;
                for (int k = 0; k < fr.Length; k++) s += Mathf.Sin(t * 2 * Mathf.PI * fr[k] * (1f + 0.004f * Mathf.Sin(t * 3f + k))) * am[k] * Mathf.Exp(-t * (0.9f + k * 0.35f));
                Add(o, at + i, s * vol * Mathf.Min(1f, t * 80f));
            }
        }
    }
}
