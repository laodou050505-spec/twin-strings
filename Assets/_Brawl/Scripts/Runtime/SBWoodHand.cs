using System.Collections.Generic;
using UnityEngine;

namespace StringBrawl
{
    /// <summary>精致木偶手（Tools/woodhand_build.py 程序建模：按真实木手模的结构——雕出来的手掌、每节手指 = 关节木球 + 削出来的指身、
    /// 黄铜销钉帽和铜箍、雕出来的指甲、系提线的铜环、漆木小臂和錾花铜腕箍上缠的红绳）。
    /// 数据：Resources/Parts/woodhand/mesh.bytes（各块网格，按骨骼 + 材质分）+ rig.json（手指链、防穿模胶囊）。
    /// 坐标：x 右、y 手背、z 手指方向；模型是一只右手（拇指在 -x），左手由外面沿 x 镜像。
    /// 关节不穿模：相邻两节共用关节球心——后一节的木球以关节点为球心，前一节的指身末端整个缩在这颗球里，怎么弯外面都是一颗完整的球。</summary>
    public class SBWoodHand : MonoBehaviour
    {
        [System.Serializable] class Chain { public string name; public float[] @base, fwd, up, len, r, bend, rest, ring, poke; }
        [System.Serializable] class Cap { public string bone; public float[] a, b; public float r; }
        [System.Serializable] class Rig { public float modelSize; public Chain[] chains; public Cap[] caps; public int palmCaps; }

        static Rig rig; static List<(string bone, int mat, Mesh mesh)> meshes;
        static Texture2D woodTex, woodNrm, woodMask, cuffNrm, cordNrm;
        static Cubemap studio;

        public float ModelSize => rig.modelSize;
        public int PalmCaps => rig.palmCaps;
        /// <summary>每根手指（0 拇指，1 食指 … 4 小指）的三节骨骼。</summary>
        public readonly Transform[][] seg = new Transform[5][];
        /// <summary>提线拴的铜环（指尖节下面）、戳木牌的指尖端点。</summary>
        public readonly Transform[] tips = new Transform[5], poke = new Transform[5];
        /// <summary>每根手指上的黄铜材质（识别反馈：发光）。</summary>
        public readonly Material[] brass = new Material[5];
        readonly Quaternion[] chainRot = new Quaternion[5];
        public readonly List<(Transform t, Vector3 a, Vector3 b, float r)> caps = new();

        public static bool Available => Load();
        /// <summary>重新读数据（编辑器里重新生成了 mesh.bytes / rig.json 之后用）。</summary>
        public static void Reload() { rig = null; meshes = null; }

        static bool Load()
        {
            if (rig != null) return meshes != null && meshes.Count > 0;
            var js = Resources.Load<TextAsset>("Parts/woodhand/rig"); var bin = Resources.Load<TextAsset>("Parts/woodhand/mesh");
            if (!js || !bin) { rig = new Rig(); meshes = new(); return false; }
            rig = JsonUtility.FromJson<Rig>(js.text); meshes = new();
            var d = bin.bytes; int p = 4;
            int I() { int v = System.BitConverter.ToInt32(d, p); p += 4; return v; }
            float F() { float v = System.BitConverter.ToSingle(d, p); p += 4; return v; }
            int nb = I();
            for (int b = 0; b < nb; b++)
            {
                int ln = I(); string bone = System.Text.Encoding.UTF8.GetString(d, p, ln); p += ln;
                int mat = I(), nv = I();
                var v = new Vector3[nv]; var n = new Vector3[nv]; var uv = new Vector2[nv];
                for (int i = 0; i < nv; i++) { v[i] = new Vector3(F(), F(), F()); n[i] = new Vector3(F(), F(), F()); uv[i] = new Vector2(F(), F()); }
                int nt = I(); var t = new int[nt * 3]; for (int i = 0; i < t.Length; i++) t[i] = I();
                var m = new Mesh { name = "木偶手 " + bone + " " + mat, indexFormat = nv > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                m.vertices = v; m.normals = n; m.uv = uv; m.triangles = t; m.RecalculateTangents(); m.RecalculateBounds();
                meshes.Add((bone, mat, m));
            }
            woodTex = Resources.Load<Texture2D>("Parts/woodhand_wood/albedo"); woodNrm = Resources.Load<Texture2D>("Parts/woodhand_wood/nrm");
            woodMask = Resources.Load<Texture2D>("Parts/woodhand_wood/mask");
            cuffNrm = Resources.Load<Texture2D>("Parts/woodhand_cuff/normal"); cordNrm = Resources.Load<Texture2D>("Parts/woodhand_cord/normal");
            return meshes.Count > 0;
        }

        static Texture2D Mask(float metal, float glow, float smooth)
        {   // 逐像素金属度（R）/ 发光遮罩（G 当 _EmissionMap 用）/ 光滑度（A）：这里是整块同一个值的小图
            var t = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
            var c = new Color(metal, glow, glow, smooth); var px = new Color[16]; for (int i = 0; i < 16; i++) px[i] = c;
            t.SetPixels(px); t.Apply(false, true); return t;
        }

        static Material Mat(Material template, Color col, Texture2D albedo, Texture2D nrm, float bump, float metal, float smooth, bool glow, Texture2D mask = null)
        {
            var m = new Material(template) { color = col };
            m.mainTexture = albedo; m.mainTextureScale = Vector2.one;
            if (nrm) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP"); } else m.SetTexture("_BumpMap", null);
            // mask：木头用扫描图做的逐像素光滑度（清漆面亮、纹路处略哑），smooth 当倍数；其余整块同一个值
            m.SetTexture("_MetallicGlossMap", mask ? mask : Mask(metal, glow ? 1f : 0f, smooth)); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", mask ? smooth : 1f);
            m.SetTexture("_EmissionMap", m.GetTexture("_MetallicGlossMap")); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", Color.black);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            // 手自己的反射（着色器 StringBrawl/WoodHand）：场地把全局反射压得很低，清漆木和黄铜没东西可反就像哑光塑料 / 发黑；
            // 反射探针又会把护栏、木偶一起照亮，所以反射贴图跟着材质走，只照手本身
            m.SetTexture("_StudioCube", Studio()); m.SetFloat("_StudioIntensity", 1f);
            return m;
        }

        public static SBWoodHand Build(Transform parent, Material template, string name)
        {
            if (!Load() || !template) return null;
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            var h = go.AddComponent<SBWoodHand>(); var root = go.transform;
            var bones = new Dictionary<string, Transform> { ["root"] = root };
            for (int f = 0; f < 5; f++)
            {
                var ch = rig.chains[f];
                var baseT = new GameObject("指根 " + ch.name).transform; baseT.SetParent(root, false);
                baseT.localPosition = V(ch.@base);
                h.chainRot[f] = Quaternion.LookRotation(V(ch.fwd), V(ch.up)); baseT.localRotation = h.chainRot[f];
                h.seg[f] = new Transform[3]; Transform par = baseT;
                for (int k = 0; k < 3; k++)
                {
                    var s = new GameObject(k == 0 ? "近节" : k == 1 ? "中节" : "末节").transform; s.SetParent(par, false);
                    s.localPosition = k == 0 ? Vector3.zero : new Vector3(0, 0, ch.len[k - 1]);
                    h.seg[f][k] = s; bones[$"f{f}s{k}"] = s; par = s;
                }
                var ring = new GameObject("系线环").transform; ring.SetParent(h.seg[f][2], false); ring.localPosition = V(ch.ring); h.tips[f] = ring;
                var pk = new GameObject("指尖").transform; pk.SetParent(h.seg[f][2], false); pk.localPosition = V(ch.poke); h.poke[f] = pk;
            }
            // 材质：枫木（清漆柔光）、指甲（更亮）、黄铜（每根手指一份，识别时发光）、漆木、红丝绳、錾花铜腕箍
            var wood = Mat(template, Color.white, woodTex, woodNrm, 0.3f, 0f, 1f, false, woodMask);
            var nail = Mat(template, new Color(1.03f, 1.0f, 0.96f), woodTex, woodNrm, 0.2f, 0f, 1.1f, false, woodMask);
            var brassCol = new Color(0.96f, 0.74f, 0.40f);
            var brassRoot = Mat(template, brassCol, null, null, 0f, 1f, 0.82f, true);
            for (int f = 0; f < 5; f++) h.brass[f] = Mat(template, brassCol, null, null, 0f, 1f, 0.82f, true);
            var lac = Mat(template, new Color(0.26f, 0.06f, 0.04f), null, null, 0f, 0f, 0.86f, false);
            var cord = Mat(template, new Color(0.66f, 0.07f, 0.055f), null, cordNrm, 0.9f, 0f, 0.24f, false);
            var cuff = Mat(template, brassCol, null, cuffNrm, 0.9f, 0.92f, 0.70f, false);
            cuff.SetTextureScale("_BumpMap", new Vector2(1f, 1f));
            foreach (var (bone, mat, mesh) in meshes)
            {
                if (!bones.TryGetValue(bone, out var bt)) continue;
                int f = bone.StartsWith("f") ? bone[1] - '0' : -1;
                var m = mat switch { 0 => wood, 1 => nail, 2 => f >= 0 ? h.brass[f] : brassRoot, 3 => lac, 4 => cord, _ => cuff };
                var g = new GameObject(mesh.name); g.transform.SetParent(bt, false);
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            foreach (var c in rig.caps) if (bones.TryGetValue(c.bone, out var bt)) h.caps.Add((bt, V(c.a), V(c.b), c.r));
            return h;
        }

        static Vector3 V(float[] a) => new(a[0], a[1], a[2]);

        /// <summary>暖色摄影棚环境（世界方向）：地面暖灰、地平线亮、头顶前方一块大柔光箱、右侧一条竖灯带、左后方一圈轮廓光。</summary>
        public static Color StudioLight(Vector3 d)
        {
            d.Normalize();
            float y = d.y;
            // 地面也要是亮一点的暖灰（像摄影棚的地台反光）：手指两侧的销钉帽从玩家眼睛看过去反的是前下方，地面黑了黄铜就发黑
            Color c = y > 0 ? Color.Lerp(new Color(.58f, .52f, .45f), new Color(.80f, .76f, .70f), y) : Color.Lerp(new Color(.58f, .52f, .45f), new Color(.30f, .26f, .22f), Mathf.Sqrt(-y));
            float Soft(Vector3 dir, float cosIn, float cosOut) { float k = Vector3.Dot(d, dir.normalized); return Mathf.Clamp01((k - cosOut) / (cosIn - cosOut)); }
            c += new Color(1f, .93f, .82f) * 2.6f * Soft(new Vector3(-.35f, .85f, -.40f), .93f, .86f);          // 柔光箱
            var strip = new Vector3(.95f, 0f, .30f).normalized; float across = Vector3.Dot(d, Vector3.Cross(strip, Vector3.up).normalized);
            if (Vector3.Dot(d, strip) > 0 && Mathf.Abs(d.y) < .75f) c += new Color(1f, .96f, .9f) * 1.6f * Mathf.Clamp01(1f - Mathf.Abs(across) / .14f);   // 竖灯带
            c += new Color(1f, .85f, .65f) * 1.1f * Soft(new Vector3(-.6f, .35f, .75f), .95f, .80f);            // 轮廓光
            return c;
        }

        static Cubemap Studio()
        {
            if (studio) return studio;
            const int S = 64;
            studio = new Cubemap(S, TextureFormat.RGBAHalf, true) { name = "木偶手摄影棚", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color[S * S];
            for (int f = 0; f < 6; f++)
            {
                for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
                {
                    float sc = (x + .5f) / S * 2 - 1, tc = (y + .5f) / S * 2 - 1;
                    Vector3 d = f switch
                    {
                        0 => new Vector3(1, -tc, -sc), 1 => new Vector3(-1, -tc, sc), 2 => new Vector3(sc, 1, tc),
                        3 => new Vector3(sc, -1, -tc), 4 => new Vector3(sc, -tc, 1), _ => new Vector3(-sc, -tc, -1)
                    };
                    px[y * S + x] = StudioLight(d);
                }
                studio.SetPixels(px, (CubemapFace)f);
            }
            studio.Apply(true, true);
            return studio;
        }

        /// <summary>第 f 根手指弯到 c（0 伸直 … 1 弯到底；max = 这根手指最多弯到多少，不让指尖插进手掌）。</summary>
        public void Bend(int f, float c, float max = 1f)
        {
            var ch = rig.chains[f]; c = Mathf.Clamp(c, 0f, max);
            for (int k = 0; k < 3; k++)
                seg[f][k].localRotation = Quaternion.Euler(ch.rest[k * 3] + ch.bend[k * 3] * c, ch.rest[k * 3 + 1] + ch.bend[k * 3 + 1] * c, ch.rest[k * 3 + 2] + ch.bend[k * 3 + 2] * c);
        }
    }
}
