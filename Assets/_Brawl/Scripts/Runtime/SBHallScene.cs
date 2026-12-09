using System.Collections.Generic;
using UnityEngine;

namespace StringBrawl
{
    /// <summary>VR 夜场场景里的运行时部分（挂在 VRHall 场景的根物体上，引用由编辑器建场景时填好）：
    /// - Align：整个场馆跟着擂台摆（原点 = 擂台正下方的地面，朝向 = 擂台朝向），并按擂台高度重新搭下面那张铆钉钢台 + 吊灯垂下来的四根提线；
    /// - 光柱：打观众的彩色光柱慢慢摇，观众越激动（全局 _SB_Excite）越亮；
    /// - 霓虹：正常时有一点点电流起伏，“FIGHT NIGHT”那块偶尔接触不良闪两下（只变暗不熄灭，不刺眼）。</summary>
    public class SBHallScene : MonoBehaviour
    {
        public const float FogDensity = 0.032f;
        public static readonly Color FogColor = new Color(.05f, .04f, .046f);

        public List<Transform> beams = new(); public List<Renderer> beamR = new(); public List<bool> beamCrowd = new();
        public List<Renderer> neonR = new(); public List<float> neonBase = new(); public int flickerIdx = -1;
        public Material steelMat, trimMat, ropeMat, rubberMat;
        public List<Vector3> hooks = new();   // 吊灯木架上挂提线的四个点（场馆坐标）

        readonly List<Quaternion> beamRot0 = new(); readonly List<Material> beamMats = new(), neons = new();
        float nextFlicker = 8f, flickerEnd; Transform table; float tableH = -1f;
        static readonly int ExciteId = Shader.PropertyToID("_SB_Excite"), BrightId = Shader.PropertyToID("_Bright");

        void Awake()
        {
            foreach (var b in beams) beamRot0.Add(b ? b.localRotation : Quaternion.identity);
            foreach (var r in beamR) beamMats.Add(r ? r.material : null);   // 复制一份再改亮度（不动材质资源本身）
            foreach (var r in neonR) neons.Add(r ? r.material : null);
            // 性能：场馆里的阴影全烘进光照贴图了，运行时这些网格不再画进实时阴影图（主光的阴影只留给擂台、钢台和木偶）
            int off = 0;
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
                if (r.lightmapIndex >= 0 && r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; off++; }
            Debug.Log($"[SB] 夜场：{off} 个烘焙网格关掉实时投影");
#if !UNITY_EDITOR
            // 头显包里：裁判桌道具按材质静态合批（同材质连续画成一次）；编辑器里不合，保持每件能单独点选
            var props = transform.Find("道具（可单独点选）"); if (props) StaticBatchingUtility.Combine(props.gameObject);
#endif
        }

        /// <summary>场馆跟着擂台摆：floorY = 真实地面高度（追踪原点），tableTop = 擂台底座下沿的高度（钢台台面顶到这里）。</summary>
        public void Align(Vector3 arenaPos, Quaternion arenaRot, float floorY, float tableTop)
        {
            var f = arenaRot * Vector3.forward; f.y = 0; if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            transform.SetPositionAndRotation(new Vector3(arenaPos.x, floorY, arenaPos.z), Quaternion.LookRotation(f.normalized, Vector3.up));
            float h = Mathf.Max(0.4f, tableTop - floorY);
            if (!table || Mathf.Abs(h - tableH) > 0.002f) BuildTable(h);
        }

        /// <summary>擂台下面的铆钉钢台：八角台面（比擂台底座宽一圈）+ 铆钉围边 + 方钢立柱（带法兰和三角筋板）+ 十字底脚和调平脚；
        /// 吊灯木架垂下来四根提线拴在台面的四个角上（整张台子像一只被提着的木偶）。高度跟着擂台变，每次重搭（一张网格，很快）。</summary>
        void BuildTable(float h)
        {
            tableH = h;
            if (table) Destroy(table.gameObject);
            table = new GameObject("擂台钢台").transform; table.SetParent(transform, false);
            var g = new SBGeo(); var tr = new SBGeo(); var rb = new SBGeo(); var rp = new SBGeo();
            const float R = 0.33f, plate = 0.03f, skirt = 0.11f; 
            // 台面：八角钢板，角朝 22.5°（和擂台的八角对齐）
            g.Lathe(Vector3.zero, new[] { new Vector2(R, h - plate), new Vector2(R, h) }, 8, Mathf.PI / 8f);
            tr.OctRing(R + 0.004f, 0.008f, h - 0.012f, h + 0.002f, 0, 8, 0.05f);                  // 台面边上一圈黄铜压条
            g.OctRing(R - 0.01f, 0.012f, h - plate - skirt, h - plate, 0, 8, 0.2f, true, true, false, true);   // 围边
            // 围边上的铆钉：每条边一排
            for (int i = 0; i < 8; i++)
            {
                float a0 = (i + 0.5f) * Mathf.PI / 4f, a1 = (i + 1.5f) * Mathf.PI / 4f, am = (i + 1f) * Mathf.PI / 4f;
                var d0 = new Vector3(Mathf.Sin(a0), 0, Mathf.Cos(a0)) * (R - 0.0035f); var d1 = new Vector3(Mathf.Sin(a1), 0, Mathf.Cos(a1)) * (R - 0.0035f);
                var nm = new Vector3(Mathf.Sin(am), 0, Mathf.Cos(am));
                for (int k = 1; k < 6; k++)
                    foreach (float y in new[] { h - plate - 0.022f, h - plate - skirt + 0.02f })
                    {
                        var p = Vector3.Lerp(d0, d1, k / 6f) + Vector3.up * y;
                        var save = g.M; g.M = Matrix4x4.TRS(p, Quaternion.FromToRotation(Vector3.up, nm), Vector3.one);
                        g.Lathe(Vector3.zero, new[] { new Vector2(0.0065f, 0f), new Vector2(0.006f, 0.002f), new Vector2(0.004f, 0.0035f), new Vector2(0.0001f, 0.0042f) }, 8, 0, false, false);
                        g.M = save;
                    }
            }
            // 立柱：方钢管 + 上下法兰 + 三角筋板
            float top = h - plate - skirt, bot = 0.075f, cw = 0.15f;
            g.Box(new Vector3(0, (top + bot) / 2f, 0), new Vector3(cw, top - bot, cw), Quaternion.identity);
            foreach (var (y, s) in new[] { (top - 0.01f, 1f), (bot + 0.01f, -1f) })
            {
                g.Box(new Vector3(0, y, 0), new Vector3(0.28f, 0.02f, 0.28f), Quaternion.identity);
                for (int k = 0; k < 4; k++)
                {
                    var q = Quaternion.Euler(0, k * 90f, 0);
                    // 三角筋板：8 毫米厚的直角三角钢板，一条直角边焊在立柱上、一条焊在法兰上
                    {
                        float y0 = y - s * 0.01f, t = 0.004f;
                        Vector3 A = new Vector3(0, y0, cw / 2f), B = new Vector3(0, y0, cw / 2f + 0.065f), C = new Vector3(0, y0 - s * 0.075f, cw / 2f);
                        Vector3 X = Vector3.right * t;
                        Vector3 P(Vector3 v) => q * v;
                        g.Tri(P(A + X), P(B + X), P(C + X), q * Vector3.right); g.Tri(P(A - X), P(C - X), P(B - X), q * Vector3.left);
                        var hyp = Vector3.Cross(Vector3.right, (C - B)).normalized; if (Vector3.Dot(hyp, (B + C) / 2f - A) < 0) hyp = -hyp;
                        g.Quad(P(B - X), P(B + X), P(C + X), P(C - X), q * hyp);
                    }
                    for (int j = -1; j <= 1; j += 2)   // 法兰上的螺栓
                        rb.Cyl(q * new Vector3(j * 0.1f, y, 0.1f) - Vector3.up * 0.016f * s, q * new Vector3(j * 0.1f, y, 0.1f) + Vector3.up * 0.016f * s, 0.008f, 6);
                }
            }
            // 十字底脚 + 调平脚（橡胶垫）
            for (int k = 0; k < 2; k++)
            {
                var q = Quaternion.Euler(0, 45f + k * 90f, 0);
                g.Box(new Vector3(0, 0.045f, 0), new Vector3(0.1f, 0.07f, 0.9f), q);
                for (int j = -1; j <= 1; j += 2)
                {
                    var e = q * new Vector3(0, 0, j * 0.43f);
                    tr.Cyl(e + Vector3.up * 0.01f, e + Vector3.up * 0.1f, 0.009f, 8);
                    rb.Lathe(e, new[] { new Vector2(0.035f, 0f), new Vector2(0.035f, 0.012f), new Vector2(0.02f, 0.018f) }, 12);
                }
            }
            g.Make(table, "钢台", steelMat); rb.Make(table, "螺栓与脚垫", rubberMat);
            // 提线：吊灯木架三个挂钩 → 台面边上（落点一个铜环）
            for (int i = 0; i < hooks.Count && i < 4; i++)
            {
                // 落点：台面上朝这个挂钩的水平方向、边心距往里 2 厘米（提线从台边笔直拉向挂钩，不斜穿台面）
                var dir = new Vector3(hooks[i].x, 0, hooks[i].z); dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
                var corner = dir * (R * Mathf.Cos(Mathf.PI / 8f) - 0.02f) + Vector3.up * (h + 0.006f);
                rp.Cyl(corner, hooks[i], 0.0028f, 5);
                tr.Tube(Ring(corner, 0.012f), 0.0025f, 5, true);
            }
            if (!rp.Empty) rp.Make(table, "提线", ropeMat);
            tr.Make(table, "铜压条", trimMat);
            foreach (Transform c in table) { var r = c.GetComponent<MeshRenderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; }
            SBHandBlock.AddMeshes(table, table.Find("提线"));   // 木偶手不穿进钢台（提线不挡）
        }
        static List<Vector3> Ring(Vector3 c, float r)
        {
            var l = new List<Vector3>();
            for (int i = 0; i < 10; i++) { float a = i * Mathf.PI * 2f / 10f; l.Add(c + new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r + r, 0)); }
            return l;
        }

        void Update()
        {
            float t = Time.time, ex = Mathf.Clamp01(Shader.GetGlobalFloat(ExciteId));
            for (int i = 0; i < beams.Count; i++)
            {
                if (!beams[i] || !beamCrowd[i]) continue;
                float ph = i * 1.7f;
                beams[i].localRotation = beamRot0[i] * Quaternion.Euler(Mathf.Sin(t * 0.31f + ph) * 7f, 0, Mathf.Sin(t * 0.23f + ph * 1.3f) * 9f);
                if (i < beamMats.Count && beamMats[i]) beamMats[i].SetFloat(BrightId, 0.55f + 0.45f * ex);
            }
            // 霓虹：一点点电流起伏；“FIGHT NIGHT”偶尔接触不良，快速暗两下（最低到 40%）
            if (t > nextFlicker) { flickerEnd = t + 0.45f; nextFlicker = t + Random.Range(7f, 15f); }
            for (int i = 0; i < neons.Count; i++)
            {
                if (!neons[i]) continue;
                float k = 1f + 0.025f * Mathf.Sin(t * 50f + i * 2f) * Mathf.Sin(t * 1.3f + i);
                if (i == flickerIdx && t < flickerEnd) k *= Mathf.Sin(t * 70f) > 0.1f ? 1f : 0.4f;
                neons[i].SetFloat(BrightId, neonBase[i] * k);
            }
        }
    }
}
