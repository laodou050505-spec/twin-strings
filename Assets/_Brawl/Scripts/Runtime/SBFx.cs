using System.Collections.Generic;
using UnityEngine;

namespace StringBrawl
{
    /// <summary>打击感：顿帧（时间几乎停一下）、木屑 / 稻草飞溅、程序合成的声音（不用素材文件，没有版权问题）。
    /// 声音全部现场合成：打中 = 低频“咚” + 一小段噪声；重击更低更长；挡住 = 清脆的木头“哒”；挥空 = 一阵风声；
    /// 掉下台 = 往下滑的哨音；回合钟 = 两个音叠在一起的“叮”；踢中 / 踢空有自己的声音（更闷、更长，和拳头分得开）。
    /// 观众声是例外：用的是真实录音（Gregor Quendel《Free Crowd Cheering Sounds》，CC BY 4.0，剪成短片段放在 Resources/Crowd，设置“更多”页有署名）。</summary>
    public class SBFx : MonoBehaviour
    {
        static SBFx I;
        public Material litTemplate;

        AudioClip hit, heavy, block, whoosh, fall, bell, warnHi, warnLo, kickHit, kickWhoosh;
        readonly List<Bit> bits = new();
        readonly Stack<Transform> pool = new();
        Material chipMat;
        float stopT;

        class Bit { public Transform t; public Vector3 v, w; public float life;  public float g = 3f; }

        void Awake()
        {
            I = this;
            hit = Make(0.16f, (t, n) => Mathf.Sin(t * 2 * Mathf.PI * (140f - 260f * t)) * Mathf.Exp(-t * 28f) * 0.9f + n * Mathf.Exp(-t * 60f) * 0.6f);
            heavy = Make(0.32f, (t, n) => Mathf.Sin(t * 2 * Mathf.PI * (90f - 120f * t)) * Mathf.Exp(-t * 12f) + n * Mathf.Exp(-t * 25f) * 0.7f);
            block = Make(0.12f, (t, n) => (Mathf.Sin(t * 2 * Mathf.PI * 1250f) * 0.6f + Mathf.Sin(t * 2 * Mathf.PI * 1870f) * 0.3f) * Mathf.Exp(-t * 45f) + n * Mathf.Exp(-t * 120f) * 0.3f);
            float lp = 0;
            whoosh = Make(0.2f, (t, n) => { lp = Mathf.Lerp(lp, n, 0.08f + t * 0.6f); return lp * Mathf.Sin(t / 0.2f * Mathf.PI) * 2.2f; });
            fall = Make(0.9f, (t, n) => Mathf.Sin(2 * Mathf.PI * (900f * t - 350f * t * t)) * 0.35f * (1f - t / 0.9f));
            bell = Make(1.4f, (t, n) => (Mathf.Sin(t * 2 * Mathf.PI * 880f) + 0.6f * Mathf.Sin(t * 2 * Mathf.PI * 1320f) + 0.3f * Mathf.Sin(t * 2 * Mathf.PI * 2210f)) * Mathf.Exp(-t * 3f) * 0.45f);
            // 踢中：比拳头更闷更沉的“嘭”（低频从 95 Hz 滑到 50 Hz）+ 木头腿撞上去的“咔”（两个木头共振音）+ 一小团闷住的噪声
            float kl = 0;
            kickHit = Make(0.3f, (t, n) => { kl = Mathf.Lerp(kl, n, 0.12f); return Mathf.Sin(2 * Mathf.PI * (95f * t - 75f * t * t)) * Mathf.Exp(-t * 13f) * 0.63f + (Mathf.Sin(t * 2 * Mathf.PI * 385f) + 0.6f * Mathf.Sin(t * 2 * Mathf.PI * 615f)) * Mathf.Exp(-t * 38f) * 0.26f + kl * Mathf.Exp(-t * 22f) * 0.92f; });   // 各部分加起来峰值约 0.95，不削波
            // 踢腿挥出去：腿比胳膊长、甩得慢，风声更低更长，里面带一点往上走的“呼”
            float kw = 0, kw2 = 0;
            kickWhoosh = Make(0.34f, (t, n) => { kw = Mathf.Lerp(kw, n, 0.03f + t * 0.35f); kw2 = Mathf.Lerp(kw2, kw, 0.5f); float e = Mathf.Pow(Mathf.Sin(t / 0.34f * Mathf.PI), 1.4f); return (kw2 * 2.2f + Mathf.Sin(t * 2 * Mathf.PI * (70f + 60f * t)) * 0.12f) * e; });
            LoadCrowd();
            // 预警：像敲木琴的一声。高音（D6）= 拳，打上面；低音（C4）= 腿，扫下面
            warnHi = Make(0.14f, (t, n) => (Mathf.Sin(t * 2 * Mathf.PI * 1175f) + 0.35f * Mathf.Sin(t * 2 * Mathf.PI * 2350f)) * Mathf.Exp(-t * 26f) * 0.55f);
            warnLo = Make(0.22f, (t, n) => (Mathf.Sin(t * 2 * Mathf.PI * 262f) + 0.5f * Mathf.Sin(t * 2 * Mathf.PI * 524f) + 0.2f * Mathf.Sin(t * 2 * Mathf.PI * 786f)) * Mathf.Exp(-t * 15f) * 0.7f);
            chipMat = new Material(litTemplate) { color = new Color(.85f, .72f, .45f) };
        }

        static AudioClip Make(float len, System.Func<float, float, float> f)
        {
            int sr = 44100, n = Mathf.CeilToInt(len * sr);
            var d = new float[n];
            var rnd = new System.Random(n);
            for (int i = 0; i < n; i++) d[i] = Mathf.Clamp(f(i / (float)sr, (float)(rnd.NextDouble() * 2 - 1)), -1f, 1f);
            var c = AudioClip.Create("fx", n, 1, sr, false); c.SetData(d, 0); return c;
        }

        static void Play(AudioClip c, Vector3 p, float vol, float pitch = 1f)
        {
            if (!I || c == null) return;
            var go = new GameObject("声");
            go.transform.position = p;
            var a = go.AddComponent<AudioSource>();
            a.clip = c; a.volume = vol; a.pitch = pitch * Random.Range(0.93f, 1.07f);
            a.spatialBlend = 1f; a.minDistance = 0.3f; a.maxDistance = 5f; a.dopplerLevel = 0;
            a.Play(); Destroy(go, c.length / Mathf.Max(0.1f, a.pitch) + 0.1f);
        }

        /// <summary>打中的声音和木屑。kick = 这一下是腿：换成踢中的“嘭”，被挡时木头声也低一些。</summary>
        public static void Hit(Vector3 p, Vector3 dir, float power, bool blocked, bool kick = false)
        {
            if (!I) return;
            if (blocked) { Play(I.block, p, 0.8f, kick ? 0.78f : 1f); if (kick) Play(I.kickHit, p, 0.3f, 1.3f); I.Burst(p, dir, 4, 0.5f, new Color(.6f, .75f, 1f)); I.Stop(0.04f); return; }
            if (kick) { Play(I.kickHit, p, Mathf.Clamp01(0.8f + power * 0.2f), 1.05f - power * 0.07f); if (power > 2f) Play(I.heavy, p, 0.45f, 0.8f); }
            else Play(power > 2f ? I.heavy : I.hit, p, Mathf.Clamp01(0.6f + power * 0.2f), 1.1f - power * 0.08f);
            I.Burst(p, dir, Mathf.RoundToInt(6 + power * 6), 0.6f + power * 0.25f, new Color(.88f, .75f, .45f));
            I.Stop(0.05f + power * 0.03f);
        }
        /// <summary>挥空的风声。kick = 踢腿：更低、更长的一声“呼”。</summary>
        public static void Whoosh(Vector3 p, float strength, bool kick = false)
        {
            if (!I) return;
            if (kick) Play(I.kickWhoosh, p, 0.3f * strength, 0.75f + strength * 0.3f);
            else Play(I.whoosh, p, 0.25f * strength, 0.8f + strength * 0.4f);
        }
        public static void Fall(Vector3 p) { if (I) { Play(I.fall, p, 0.7f); Crowd(p, 1); } }
        /// <summary>木偶说话：从木偶的位置发声。同一只木偶同时只有一句（新的一句开口，上一句就停）。
        /// 音源等“这句话真的播完了”才收掉（不按固定时长掐），优先级最高（场上再吵，台词也不会被别的音效挤掉）。</summary>
        static readonly Dictionary<int, SBVoiceOnce> speaking = new();
        public static void Voice(AudioClip c, Vector3 p, int who = 0)
        {
            if (!I || c == null) return;
            if (speaking.TryGetValue(who, out var old) && old) Destroy(old.gameObject);
            var go = new GameObject("台词音源"); go.transform.position = p;
            var a = go.AddComponent<AudioSource>();
            a.clip = c; a.volume = 1f; a.pitch = 1f; a.priority = 0; a.playOnAwake = false;
            a.spatialBlend = 0.6f; a.minDistance = 0.5f; a.maxDistance = 6f; a.dopplerLevel = 0;
            speaking[who] = go.AddComponent<SBVoiceOnce>();
        }
        public static void Bell(Vector3 p) { if (I) Play(I.bell, p, 0.8f); }
        /// <summary>对手出招的预警音：high = 拳（该蹲），否则 = 腿（该跳）。</summary>
        public static void Warn(Vector3 p, bool high) { if (I) Play(high ? I.warnHi : I.warnLo, p, high ? 0.32f : 0.5f); }
        /// <summary>界面音：手移到木牌上“哒”一声（小），选中“咚”一声（大）。</summary>
        public static void Ui(Vector3 p, bool big) { if (I) { if (big) { Play(I.heavy, p, 0.55f, 1.35f); Play(I.block, p, 0.4f, 0.8f); } else Play(I.block, p, 0.35f, 1.7f); } }

        // —— 必杀技效果 ——
        public Material glowMat;
        public static void Ult(Vector3 p, string kind)
        {
            if (!I) return;
            Play(I.bell, p, 0.5f, 1.6f); Crowd(p, 1);
            I.Burst(p, Vector3.up, 16, 0.5f, new Color(1f, .85f, .35f));
            Shockwave(p - Vector3.up * 0.08f, 0.06f, new Color(1f, .85f, .35f));
        }

        /// <summary>地面一圈往外扩的光环（千斤坠、开场）。</summary>
        public static void Shockwave(Vector3 p, float radius, Color c)
        {
            if (!I || !I.glowMat) return;
            var g = new GameObject("冲击波"); g.transform.SetParent(I.transform, false); g.transform.position = p + Vector3.up * 0.002f;
            g.AddComponent<MeshFilter>().sharedMesh = Ring(48);
            var m = new Material(I.glowMat); m.SetColor("_Color", c); m.SetFloat("_Fade", 0f);
            g.AddComponent<MeshRenderer>().material = m;
            I.rings.Add((g.transform, m, 0f, radius, c));
            Play(I.heavy, p, 1f, 0.6f);
        }

        /// <summary>残影拖尾（纸鸢、铁甲、不倒翁）：沿路留下一串慢慢消失的小光点。</summary>
        public static void Trail(Vector3 p, Color c)
        {
            if (!I || !I.glowMat || Time.frameCount % 2 != 0) return;
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(I.transform, false); q.transform.position = p; q.transform.localScale = Vector3.one * 0.02f;
            var m = new Material(I.glowMat); m.SetColor("_Color", c * 0.6f); m.SetFloat("_Fade", 0f);
            q.GetComponent<Renderer>().material = m;
            I.trails.Add((q.transform, m, 0.35f, c * 0.6f));
        }

        /// <summary>乌鸦群：一只只从 from 飞向对手，碰到就啄一下（回调）。</summary>
        public static void Crows(Vector3 from, SBPuppet target, int n, System.Action<SBPuppet, int> onPeck)
        {
            if (!I) return;
            var black = new Material(I.chipMat) { color = new Color(.06f, .06f, .07f) };
            for (int i = 0; i < n; i++)
            {
                var c = new GameObject("乌鸦").transform; c.SetParent(I.transform, false); c.position = from;
                var body = GameObject.CreatePrimitive(PrimitiveType.Sphere); Destroy(body.GetComponent<Collider>()); body.transform.SetParent(c, false); body.transform.localScale = new Vector3(0.012f, 0.01f, 0.02f); body.GetComponent<Renderer>().material = black;
                foreach (int sx in new[] { -1, 1 })
                {
                    var w = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(w.GetComponent<Collider>()); w.transform.SetParent(c, false);
                    w.transform.localPosition = new Vector3(sx * 0.012f, 0.002f, 0); w.transform.localScale = new Vector3(0.02f, 0.001f, 0.012f); w.GetComponent<Renderer>().material = black;
                }
                I.crows.Add(new Crow { t = c, target = target, delay = i * 0.15f, cb = onPeck, idx = i, ph = Random.value * 6f, off = Random.insideUnitSphere * 0.05f });
            }
            Play(I.whoosh, from, 0.6f, 0.6f);
        }

        class Crow { public Transform t; public SBPuppet target; public float delay, life, ph; public int idx; public bool done; public Vector3 off; public System.Action<SBPuppet, int> cb; }
        readonly List<Crow> crows = new();
        readonly List<(Transform t, Material m, float age, float r, Color c)> rings = new();
        readonly List<(Transform t, Material m, float life, Color c)> trails = new();

        static Mesh Ring(int seg)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var col = new List<Color>(); var t = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f; var d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                v.Add(d * 0.85f); v.Add(d); uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); col.Add(Color.white); col.Add(Color.white);
            }
            for (int i = 0; i < seg; i++) { int b = i * 2; t.Add(b); t.Add(b + 1); t.Add(b + 2); t.Add(b + 2); t.Add(b + 1); t.Add(b + 3); }
            var m = new Mesh(); m.SetVertices(v); m.SetUVs(0, uv); m.SetColors(col); m.SetTriangles(t, 0); m.RecalculateBounds(); return m;
        }

        void TickUlt(float dt)
        {
            for (int i = rings.Count - 1; i >= 0; i--)
            {
                var r = rings[i]; r.age += dt; rings[i] = r;
                float k = r.age / 0.5f;
                r.t.localScale = Vector3.one * r.r * Mathf.Lerp(0.1f, 1f, Mathf.Sqrt(Mathf.Clamp01(k)));
                r.m.SetColor("_Color", r.c * (1f - Mathf.Clamp01(k)) * 1.5f);
                if (k >= 1f) { Destroy(r.t.gameObject); rings.RemoveAt(i); }
            }
            for (int i = trails.Count - 1; i >= 0; i--)
            {
                var r = trails[i]; r.life -= dt; trails[i] = r;
                if (Camera.main) r.t.rotation = Quaternion.LookRotation(r.t.position - Camera.main.transform.position);
                r.m.SetColor("_Color", r.c * Mathf.Clamp01(r.life / 0.35f));
                if (r.life <= 0) { Destroy(r.t.gameObject); trails.RemoveAt(i); }
            }
            for (int i = crows.Count - 1; i >= 0; i--)
            {
                var c = crows[i];
                if (c.delay > 0) { c.delay -= dt; continue; }
                c.life += dt;
                if (!c.target || !c.target.Root) { Destroy(c.t.gameObject); crows.RemoveAt(i); continue; }
                var tp = c.target.Root.position + Vector3.up * c.target.H * 0.75f + c.off;
                var dir = tp - c.t.position;
                c.t.position += dir.normalized * Mathf.Min(dir.magnitude, dt * 0.55f) + Vector3.up * Mathf.Sin(c.life * 12f + c.ph) * 0.002f;
                if (dir.sqrMagnitude > 1e-6f) c.t.rotation = Quaternion.LookRotation(dir);
                foreach (Transform w in c.t) if (w.localScale.x > 0.015f) w.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(c.life * 40f) * 40f * Mathf.Sign(w.localPosition.x));
                if (!c.done && dir.magnitude < 0.015f) { c.done = true; c.cb?.Invoke(c.target, c.idx); Play(hit, c.t.position, 0.4f, 1.6f); Burst(c.t.position, dir, 4, 0.4f, new Color(.1f, .1f, .1f)); }
                if (c.done || c.life > 2.5f) { Destroy(c.t.gameObject); crows.RemoveAt(i); }
            }
        }
        public static void Cheer(Vector3 p) { Crowd(p, 2); }

        // —— 观众（真实录音）——
        // 0 = “噢”（干净地打中一下）；1 = “哇”（重击 / 反击 / 破防 / 撞网 / 必杀）；2 = 欢呼（KO、出场、赢了）。
        // 平时没有任何人群底噪（12-08 PICO 反馈“观众声一直响”）：只在这些时刻起一波，然后自己落下去
        static readonly string[] CrowdSet = { "crowd_oh_", "crowd_wow_", "crowd_roar_" };
        static readonly float[] CrowdVol = { 0.32f, 0.55f, 0.75f };
        readonly List<AudioClip>[] crowdClips = { new(), new(), new() };
        readonly AudioSource[] crowdSrc = new AudioSource[2]; readonly float[] crowdTo = new float[2];
        readonly int[] crowdLast = { -1, -1, -1 };
        int crowdCur, crowdLvl = -1; float crowdStart = -9f, crowdBusy = -9f, crowdWowT = -9f;

        void LoadCrowd()
        {
            foreach (var c in Resources.LoadAll<AudioClip>("Crowd"))
                for (int k = 0; k < 3; k++) if (c.name.StartsWith(CrowdSet[k])) crowdClips[k].Add(c);
            for (int k = 0; k < 3; k++) crowdClips[k].Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            // 两个音源轮流用：新的一波起来时，上一波在另一个音源上淡出，不会“咔”地断掉
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("观众声"); go.transform.SetParent(transform, false);
                var a = go.AddComponent<AudioSource>(); a.playOnAwake = false; a.loop = false; a.priority = 40;
                a.spatialBlend = 0.35f; a.minDistance = 1f; a.maxDistance = 8f; a.dopplerLevel = 0; a.volume = 0;
                crowdSrc[i] = a;
            }
        }
        /// <summary>观众起一波反应：level 0 = “噢”，1 = “哇”，2 = 欢呼。
        /// 更大的一波还在最响的那段时，小的不叠上去；同一档也不重新起头；“噢”“哇”都有最短间隔（连击时不会“噢噢噢”）；欢呼不限。</summary>
        public static void Crowd(Vector3 p, int level, float vol = 1f) { if (I) I.CrowdPlay(p, Mathf.Clamp(level, 0, 2), vol); }
        void CrowdPlay(Vector3 p, int level, float vol)
        {
            var set = crowdClips[level]; if (set.Count == 0) return;
            float now = Time.unscaledTime;
            if (now < crowdBusy && level <= crowdLvl) return;
            // 打得密的时候观众不能一直响（那就又成了底噪）：“噢”离上一波至少 2.2 秒、而且只有六成会出声；“哇”两次之间至少 1.8 秒
            if (level == 0 && (now - crowdStart < 2.2f || Random.value > 0.6f)) return;
            if (level == 1 && now - crowdWowT < 1.8f) return;
            if (level == 1) crowdWowT = now;
            crowdTo[crowdCur] = 0f;   /* 上一波淡出 */ crowdCur ^= 1;
            var a = crowdSrc[crowdCur];
            int k = Random.Range(0, set.Count);
            if (set.Count > 1 && k == crowdLast[level]) k = (k + 1 + Random.Range(0, set.Count - 1)) % set.Count;   // 不连着放同一段
            crowdLast[level] = k;
            a.Stop(); a.transform.position = p; a.clip = set[k]; a.pitch = Random.Range(0.96f, 1.04f);
            a.volume = crowdTo[crowdCur] = CrowdVol[level] * vol; a.Play();
            crowdLvl = level; crowdStart = now;
            crowdBusy = now + set[k].length * (level == 2 ? 0.5f : level == 1 ? 0.45f : 0.55f);
        }
        void TickCrowd(float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                var a = crowdSrc[i]; if (!a) continue;
                a.volume = Mathf.MoveTowards(a.volume, crowdTo[i], dt * (crowdLvl == 2 ? 1.4f : 2.5f));
                if (a.isPlaying && a.volume <= 0.001f && crowdTo[i] <= 0f) a.Stop();
            }
        }
        /// <summary>调试：观众声各档有几段、现在哪一档在响。</summary>
        public static string CrowdDebug() => I ? $"oh{I.crowdClips[0].Count} wow{I.crowdClips[1].Count} roar{I.crowdClips[2].Count} lvl{I.crowdLvl} src{(I.crowdSrc[0] && I.crowdSrc[0].isPlaying ? I.crowdSrc[0].clip.name : "-")}/{(I.crowdSrc[1] && I.crowdSrc[1].isPlaying ? I.crowdSrc[1].clip.name : "-")}" : "no fx";

        // 顿帧：时间流速降到 5%，用不受时间流速影响的计时恢复
        void Stop(float sec) { stopT = Mathf.Max(stopT, sec); Time.timeScale = 0.05f; }

        /// <summary>拳套被打穿：几团棉絮崩出来，轻飘飘地落下去。</summary>
        public static void Stuffing(Vector3 p, Vector3 dir)
        {
            if (!I) return;
            for (int i = 0; i < 7; i++)
            {
                Transform t;
                if (I.pool.Count > 0) t = I.pool.Pop();
                else { var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>()); g.GetComponent<Renderer>().material = I.chipMat; t = g.transform; t.SetParent(I.transform, false); }
                t.gameObject.SetActive(true);
                t.position = p + Random.insideUnitSphere * 0.006f; t.localScale = Vector3.one * Random.Range(0.006f, 0.011f); t.rotation = Random.rotation;
                var v = (dir.normalized * 0.5f + Random.insideUnitSphere + Vector3.up * 0.9f).normalized * Random.Range(0.18f, 0.42f);
                I.bits.Add(new Bit { t = t, v = v, w = Random.insideUnitSphere * 260f, life = Random.Range(0.9f, 1.4f), g = 0.9f });
                t.GetComponent<Renderer>().material.color = new Color(.97f, .94f, .86f);
            }
        }

        void Burst(Vector3 p, Vector3 dir, int n, float speed, Color c)
        {
            for (int i = 0; i < n; i++)
            {
                Transform t;
                if (pool.Count > 0) t = pool.Pop();
                else
                {
                    var g = GameObject.CreatePrimitive(PrimitiveType.Cube); Destroy(g.GetComponent<Collider>());
                    g.GetComponent<Renderer>().material = chipMat; t = g.transform; t.SetParent(transform, false);
                }
                t.gameObject.SetActive(true);
                t.position = p; t.localScale = new Vector3(0.004f, 0.002f, Random.Range(0.006f, 0.014f));
                t.rotation = Random.rotation;
                var v = (dir.normalized + Random.insideUnitSphere * 0.9f + Vector3.up * 0.6f).normalized * speed * Random.Range(0.4f, 1f);
                bits.Add(new Bit { t = t, v = v, w = Random.insideUnitSphere * 900f, life = Random.Range(0.4f, 0.8f), g = 3f });
                t.GetComponent<Renderer>().material.color = c;
            }
        }

        void Update()
        {
            if (stopT > 0) { stopT -= Time.unscaledDeltaTime; if (stopT <= 0) Time.timeScale = 1f; }
            TickUlt(Time.deltaTime);
            float dt = Time.unscaledDeltaTime;
            TickCrowd(dt);
            for (int i = bits.Count - 1; i >= 0; i--)
            {
                var b = bits[i];
                b.life -= dt; b.v += Vector3.down * b.g * dt; if (b.g < 2f) { b.v *= 1f - dt * 1.8f; b.t.localScale *= 1f - dt * 0.5f; }   // 棉絮：轻，飘着落，越飘越小
                b.t.position += b.v * dt; b.t.Rotate(b.w * dt);
                if (b.life <= 0) { b.t.gameObject.SetActive(false); pool.Push(b.t); bits.RemoveAt(i); }
            }
        }

        void OnDestroy() { Time.timeScale = 1f; }
    }

    /// <summary>一句台词的音源：等音频数据就绪再开口，播完了（不是到了某个时间）才销毁自己。用不受游戏慢动作影响的时间计时。</summary>
    public class SBVoiceOnce : MonoBehaviour
    {
        AudioSource a; bool started; float t0;
        void Awake() { a = GetComponent<AudioSource>(); t0 = Time.unscaledTime; }
        void Update()
        {
            if (!a || !a.clip) { Destroy(gameObject); return; }
            if (!started)
            {
                if (a.clip.loadState == AudioDataLoadState.Unloaded) a.clip.LoadAudioData();
                if (a.clip.loadState == AudioDataLoadState.Loaded) { a.Play(); started = true; t0 = Time.unscaledTime; }
                else if (a.clip.loadState == AudioDataLoadState.Failed || Time.unscaledTime - t0 > 3f) Destroy(gameObject);
                return;
            }
            if (!a.isPlaying && Time.unscaledTime - t0 > 0.25f) Destroy(gameObject);
        }
    }
}
