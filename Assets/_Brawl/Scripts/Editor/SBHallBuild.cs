using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace StringBrawl
{
    /// <summary>VR 夜场（12-08 PICO 反馈后加的“开启虚拟场馆”选项）：地下拳赛夜场，真人大小，玩家站在场子中间、擂台放在一张铆钉钢台上。
    /// 整个场馆在编辑器里用程序建模（SBGeo），按材质合成几十张网格存成资源，生成光照贴图 UV，再用 Unity 渐进式烘焙器把灯光烘进光照贴图，
    /// 存成独立场景 VRHall.unity；游戏里打开虚拟场馆时叠加加载这个场景，跟着擂台摆好。动的东西（光柱、霓虹闪、剪影观众）在运行时由 SBHallScene 驱动。
    /// 坐标：原点 = 擂台正下方的地面，+z = 背对玩家（擂台对面），玩家站在 z ≈ -0.6。</summary>
    public static partial class SBHallBuild
    {
        public const string Dir = "Assets/_Brawl/Hall", ScenePath = Dir + "/VRHall.unity";
        public const int HallLayer = 10;
        const float X0 = -8f, X1 = 8f, Z0 = -6.5f, Z1 = 11.5f, CEIL = 5.2f, BAND = 4.6f, BASE = 0.35f;
        static readonly Vector3 UP = Vector3.up;

        class G { public SBGeo geo = new(); public string mat; public float tile; public float lm = 1f; public bool cast = true; }
        static Dictionary<string, G> groups;
        static Dictionary<string, Material> mats;
        static System.Random rng;
        static Transform root, fxRoot, lightRoot;
        static SBHallScene hs;
        static float Rn(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        static readonly string Log = "/tmp/sb_hall.txt";

        [MenuItem("StringBrawl/2 搭 VR 夜场（建模 + 烘焙）")]
        public static void MenuBuild() => Build(true);

        /// <summary>建场景；bake = 建完接着烘焙光照（异步，完成后写 /tmp/sb_hall.txt 并重新打开主场景）。</summary>
        public static string Build(bool bake)
        {
            File.WriteAllText(Log, System.DateTime.Now.ToString("HH:mm:ss") + " 开始建模\n");
            EnsureLayer();
            ImportTextures();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            rng = new System.Random(1208);
            groups = new Dictionary<string, G>();
            Mats();
            if (AssetDatabase.IsValidFolder(Dir + "/Meshes")) AssetDatabase.DeleteAsset(Dir + "/Meshes");
            AssetDatabase.CreateFolder(Dir, "Meshes");
            root = new GameObject("VR夜场").transform;
            hs = root.gameObject.AddComponent<SBHallScene>();
            hs.steelMat = mats["steel"]; hs.trimMat = mats["brass"]; hs.ropeMat = mats["rope"]; hs.rubberMat = mats["rubber"];
            var build = new GameObject("建筑").transform; build.SetParent(root, false);
            fxRoot = new GameObject("光效").transform; fxRoot.SetParent(root, false);
            lightRoot = new GameObject("灯").transform; lightRoot.SetParent(root, false);

            Room(); Ceiling(); Truss(); Chandelier(); Floor();
            Risers(); Barriers(); JudgeTables(); Bar(); Booths(); Stairs(); FrontWall();
            Puppets(); Posters(); Neons(); Uplights(); Crowd();

            // 合成网格：每组一张，按世界坐标投影贴图（tile > 0），生成光照贴图 UV，存成资源
            int tris = 0, verts = 0;
            foreach (var kv in groups)
            {
                var g = kv.Value; if (g.geo.Empty) continue;
                var mesh = g.geo.Mesh(); mesh.name = kv.Key;
                if (g.tile > 0) WorldUV(mesh, g.tile);
                UnwrapParam.SetDefaults(out var up); up.packMargin = 0.01f;
                Unwrapping.GenerateSecondaryUVSet(mesh, up);
                AssetDatabase.CreateAsset(mesh, $"{Dir}/Meshes/{kv.Key}.asset");
                var go = new GameObject(kv.Key); go.transform.SetParent(build, false); go.layer = HallLayer;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mats[g.mat];
                mr.shadowCastingMode = g.cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
                mr.receiveGI = ReceiveGI.Lightmaps; mr.scaleInLightmap = g.lm;
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.ReflectionProbeStatic);
                tris += mesh.triangles.Length / 3; verts += mesh.vertexCount;
            }
            foreach (Transform t in fxRoot) SetLayer(t);
            Probes();
            Lighting();
            // 材质建好后还改过属性（剪影贴图、霓虹贴图、光柱模式），全部标脏写盘；不写的话重开场景这些改动会丢（剪影变成黑方块）
            foreach (var m in mats.Values) if (m) EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuild();
            string msg = $"建模完成：{groups.Count} 组网格，{verts} 顶点 {tris} 三角形，灯 {lightRoot.childCount} 盏";
            File.AppendAllText(Log, msg + "\n"); Debug.Log("[SB] " + msg);
            if (bake)
            {
                Lightmapping.BakeAsync();
                EditorApplication.update -= WaitBake; EditorApplication.update += WaitBake;
                File.AppendAllText(Log, System.DateTime.Now.ToString("HH:mm:ss") + " 开始烘焙\n");
            }
            return msg;
        }

        static void WaitBake()
        {
            if (Lightmapping.isRunning) return;
            EditorApplication.update -= WaitBake;
            var sc = EditorSceneManager.GetActiveScene();
            EditorSceneManager.SaveScene(sc);
            int n = LightmapSettings.lightmaps.Length; string sz = n > 0 && LightmapSettings.lightmaps[0].lightmapColor ? LightmapSettings.lightmaps[0].lightmapColor.width + "" : "-";
            File.AppendAllText(Log, System.DateTime.Now.ToString("HH:mm:ss") + $" 烘焙完成：光照贴图 {n} 张（{sz}）\nDONE\n");
            Debug.Log("[SB] 夜场烘焙完成");
        }

        static void SetLayer(Transform t) { t.gameObject.layer = HallLayer; foreach (Transform c in t) SetLayer(c); }

        static void EnsureLayer()
        {
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            var p = layers.GetArrayElementAtIndex(HallLayer);
            if (p.stringValue != "Hall") { p.stringValue = "Hall"; tm.ApplyModifiedProperties(); }
        }

        static void AddToBuild()
        {
            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(s => s.path == ScenePath)) { list.Add(new EditorBuildSettingsScene(ScenePath, true)); EditorBuildSettings.scenes = list.ToArray(); }
        }

        // ───────── 贴图导入设置：法线图标成法线、遮罩线性、尺寸上限（地面 2K，其余 1K，控内存） ─────────
        static void ImportTextures()
        {
            foreach (var path in Directory.GetFiles(Dir + "/Textures", "*.png"))
                if (!path.EndsWith("crowd_sil.png")) Imp(path.Replace('\\', '/'), path.EndsWith("_N.png"), !path.EndsWith("_MS.png"), path.Contains("concrete_floor") ? 2048 : 1024, true, false);
            foreach (var path in Directory.GetFiles(Dir + "/Neon", "*.png"))
                Imp(path.Replace('\\', '/'), false, path.EndsWith("_bk.png") || path.EndsWith("exit.png"), 1024, true, true);
            Imp(Dir + "/Textures/crowd_sil.png", false, true, 2048, true, true);
            foreach (var path in Directory.GetFiles(Dir + "/Props", "*.png"))   // 裁判桌道具上的记分卡 / 酒标 / 秒表盘：近看的字，给 1024
                Imp(path.Replace('\\', '/'), false, true, 1024, true, true);
        }
        static void Imp(string path, bool normal, bool srgb, int max, bool mips, bool clamp)
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path); if (!ti) { AssetDatabase.ImportAsset(path); ti = (TextureImporter)AssetImporter.GetAtPath(path); }
            if (!ti) return;
            bool ch = false;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type) { ti.textureType = type; ch = true; }
            if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; ch = true; }
            if (ti.maxTextureSize != max) { ti.maxTextureSize = max; ch = true; }
            if (ti.mipmapEnabled != mips) { ti.mipmapEnabled = mips; ch = true; }
            var wm = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat; if (ti.wrapMode != wm) { ti.wrapMode = wm; ch = true; }
            bool alpha = path.EndsWith("_bk.png") || path.EndsWith("crowd_sil.png") || path.EndsWith("dial.png");
            if (ti.alphaIsTransparency != alpha) { ti.alphaIsTransparency = alpha; ch = true; }
            if (ti.anisoLevel != 4) { ti.anisoLevel = 4; ch = true; }
            if (ch) ti.SaveAndReimport();
        }
        static Texture2D Tex(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        // ───────── 材质 ─────────
        static Material NewLit(string name)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetFloat("_EnvironmentReflections", 1f);
            return m;
        }
        static Material Save(string key, Material m)
        {
            string p = $"{Dir}/Materials/{key}.mat";
            AssetDatabase.DeleteAsset(p); AssetDatabase.CreateAsset(m, p);
            mats[key] = m; return m;
        }
        /// <summary>带 PBR 贴图的材质（反照率 + 法线 + 金属度 / 光滑度）；smooth = 光滑度倍数。</summary>
        static Material T(string key, string tex, Color tint, float smooth, float bump = 1f)
        {
            var m = NewLit(key); string b = $"{Dir}/Textures/{tex}";
            m.SetTexture("_BaseMap", Tex(b + "_A.png")); m.SetColor("_BaseColor", tint);
            m.SetTexture("_BumpMap", Tex(b + "_N.png")); m.SetFloat("_BumpScale", bump); m.EnableKeyword("_NORMALMAP");
            m.SetTexture("_MetallicGlossMap", Tex(b + "_MS.png")); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", smooth);
            return Save(key, m);
        }
        static Material C(string key, Color c, float smooth, float metal = 0f)
        {
            var m = NewLit(key); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            return Save(key, m);
        }
        static Material E(string key, Color c, Color emis, Texture2D tex = null)
        {
            var m = NewLit(key); m.SetColor("_BaseColor", c);
            if (tex) { m.SetTexture("_BaseMap", tex); m.SetTexture("_EmissionMap", tex); }
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emis);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            m.SetFloat("_Smoothness", 0.6f);
            return Save(key, m);
        }
        static Material Cut(string key, Texture2D tex, Color tint, float smooth)
        {
            var m = NewLit(key); m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", tint); m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_AlphaClip", 1f); m.SetFloat("_Cutoff", 0.5f); m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout"); m.renderQueue = (int)RenderQueue.AlphaTest;
            return Save(key, m);
        }
        /// <summary>透明玻璃（威士忌杯、表镜）：URP Lit 的透明模式、标准混合、不写深度。</summary>
        static Material GlassMat(string key, Color c, float smooth)
        {
            var m = NewLit(key); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One); m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent"); m.renderQueue = (int)RenderQueue.Transparent;
            return Save(key, m);
        }
        static Material Tx(string key, Texture2D tex, Color tint, float smooth)
        {
            var m = NewLit(key); m.SetTexture("_BaseMap", tex); m.SetColor("_BaseColor", tint); m.SetFloat("_Smoothness", smooth);
            return Save(key, m);
        }

        static void Mats()
        {
            mats = new Dictionary<string, Material>();
            if (AssetDatabase.IsValidFolder(Dir + "/Materials")) AssetDatabase.DeleteAsset(Dir + "/Materials");
            AssetDatabase.CreateFolder(Dir, "Materials");
            T("brick", "red_brick_03", new Color(.8f, .74f, .72f), 0.55f);
            T("pil", "factory_brick", new Color(.72f, .68f, .66f), 0.5f);
            T("conc", "concrete_wall_003", new Color(.58f, .57f, .56f), 0.6f);
            T("ceil", "concrete_wall_003", new Color(.3f, .3f, .3f), 0.4f);
            T("floor", "concrete_floor_worn_001", new Color(.6f, .58f, .56f), 1.25f);
            T("steel", "metal_plate", new Color(.3f, .31f, .33f), 1f);
            T("galv", "metal_plate", new Color(.72f, .74f, .76f), 1.1f);
            T("rust", "rusty_metal_02", new Color(.75f, .72f, .7f), 0.8f);
            T("dwood", "dark_wood", new Color(.7f, .66f, .64f), 1.1f);
            T("twood", "wood_table_worn", new Color(.78f, .72f, .68f), 1.3f);
            T("leather", "leather_red_02", new Color(.9f, .82f, .82f), 1.1f);
            T("carpet", "dirty_carpet", new Color(.7f, .34f, .32f), 0.7f);
            T("deck", "wood_table_worn", new Color(.42f, .38f, .36f), 0.9f);
            C("black", new Color(.03f, .03f, .032f), .35f);
            C("rubber", new Color(.02f, .02f, .02f), .15f);
            C("alu", new Color(.56f, .57f, .6f), .55f, 1f);
            C("brass", new Color(.78f, .58f, .3f), .62f, 1f);
            C("velvet", new Color(.3f, .025f, .045f), .16f);
            C("rope", new Color(.62f, .55f, .42f), .1f);
            C("glassG", new Color(.05f, .14f, .07f), .93f);
            C("glassA", new Color(.3f, .13f, .03f), .93f);
            C("glassC", new Color(.42f, .44f, .43f), .95f);
            C("puddle", new Color(.012f, .012f, .014f), .97f);
            C("tape", new Color(.78f, .74f, .62f), .25f);
            C("grille", new Color(.025f, .025f, .028f), .08f);
            C("enamel", new Color(.07f, .2f, .11f), .6f);
            C("paint", new Color(.16f, .16f, .17f), .3f);      // 黑灰喷漆（门、配电箱）
            C("white", new Color(.75f, .74f, .7f), .3f);
            E("bulb", new Color(.14f, .09f, .05f), new Color(1f, .6f, .27f) * 0.95f);   // 底色压暗、发光不超过 1：灯泡是暖橙色的一团光，不是一块死白
            E("lens", new Color(.06f, .06f, .06f), new Color(1f, .74f, .42f) * 0.68f);   // 帕灯镜片正对着看是一块圆：压到暖琥珀色，读起来是一盏亮着的灯而不是一块白斑
            E("lensC", new Color(.06f, .06f, .06f), new Color(.9f, .84f, .8f) * 0.6f);
            // 裁判桌道具（SBHallTables）
            C("vinyl", new Color(.03f, .028f, .028f), .5f);          // 折叠椅软垫、台灯底下的毛毡
            C("enamelG", new Color(.04f, .22f, .12f), .88f);        // 银行家台灯的绿玻璃灯罩
            E("opal", new Color(.85f, .8f, .68f), new Color(1f, .85f, .6f) * 0.45f);   // 灯罩里面的乳白层，被灯泡照亮
            GlassMat("glassT", new Color(.8f, .85f, .85f, .22f), .96f);
            C("whisky", new Color(.32f, .13f, .025f), .95f);
            C("ice", new Color(.62f, .68f, .7f), .9f);
            C("pencil", new Color(.8f, .55f, .08f), .45f);
            C("pwood", new Color(.78f, .62f, .44f), .25f);
            C("graphite", new Color(.06f, .06f, .065f), .55f, .3f);
            C("eraser", new Color(.85f, .48f, .48f), .1f);
            C("cork", new Color(.58f, .42f, .27f), .15f);
            C("foil", new Color(.38f, .05f, .06f), .7f, .7f);
            Tx("score_a", Tex(Dir + "/Props/score_a.png"), new Color(.9f, .88f, .84f), .2f);
            Tx("score_b", Tex(Dir + "/Props/score_b.png"), new Color(.9f, .88f, .84f), .2f);
            Tx("label", Tex(Dir + "/Props/label_whisky.png"), new Color(.9f, .88f, .84f), .3f);
            Cut("dial", Tex(Dir + "/Props/dial.png"), new Color(.92f, .9f, .86f), .4f);
            E("exit", Color.white, Color.white * 1.3f, Tex(Dir + "/Neon/exit.png"));
            // 枫木（和玩家手上的提线木偶手同一种木头）
            var mp = NewLit("maple"); mp.SetTexture("_BaseMap", Resources.Load<Texture2D>("Parts/woodhand_wood/albedo"));
            mp.SetTexture("_BumpMap", Resources.Load<Texture2D>("Parts/woodhand_wood/nrm")); mp.EnableKeyword("_NORMALMAP");
            mp.SetColor("_BaseColor", new Color(.95f, .9f, .85f)); mp.SetFloat("_Smoothness", 0.45f); Save("maple", mp);
            // 墙上的格斗海报：六张角色卡 + 标题海报
            foreach (var id in new[] { "card_scarecrow", "card_weight", "card_kite", "card_bamboo", "card_iron", "card_tumbler" })
            {
                var t = Resources.Load<Texture2D>("UI/" + id);
                if (t) Tx(id, t, new Color(.92f, .9f, .86f), 0.18f);
            }
            var title = Resources.Load<Texture2D>("UI/title"); if (title) Tx("title", title, new Color(.92f, .9f, .86f), 0.18f);
        }

        /// <summary>按世界坐标投影贴图（看法线朝哪个轴：朝上下的面投到 xz、朝 x 的面投到 zy、朝 z 的面投到 xy），砖缝 / 地面纹理在相邻面之间连续。</summary>
        static void WorldUV(Mesh m, float tile)
        {
            var v = m.vertices; var n = m.normals; var uv = new Vector2[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                var a = n[i]; float ax = Mathf.Abs(a.x), ay = Mathf.Abs(a.y), az = Mathf.Abs(a.z);
                Vector2 p = ay >= ax && ay >= az ? new Vector2(v[i].x, v[i].z) : ax >= az ? new Vector2(v[i].z * Mathf.Sign(a.x), v[i].y) : new Vector2(-v[i].x * Mathf.Sign(a.z), v[i].y);
                uv[i] = p / tile;
            }
            m.uv = uv; m.RecalculateTangents();
        }

        static Mesh SaveMesh(Mesh m, string name)
        {
            m.name = name; AssetDatabase.CreateAsset(m, $"{Dir}/Meshes/{name}.asset"); return m;
        }
        /// <summary>不烘焙的动态物件（光柱、霓虹灯管、剪影观众）：挂在“光效”下面，材质另存一份。</summary>
        static GameObject Fx(string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name); go.transform.SetParent(fxRoot, false); go.layer = HallLayer;
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(mesh, "fx_" + name);
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false; mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return go;
        }
        /// <summary>特效材质：init 里设好贴图和参数，再写成资源（先建资源后改属性，重开场景时改动会丢）。</summary>
        static Material FxMat(string key, string shader, System.Action<Material> init = null)
        {
            var m = new Material(Shader.Find(shader)) { name = key };
            init?.Invoke(m);
            return Save(key, m);
        }

        static SBGeo Geo(string key, string mat, float tile = 0f, float lm = 1f, bool cast = true)
        {
            if (!groups.TryGetValue(key, out var g)) { g = new G { mat = mat, tile = tile, lm = lm, cast = cast }; groups[key] = g; }
            return g.geo;
        }
        static Matrix4x4 TR(Vector3 p, float yaw) => Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one);

        // ───────── 灯（全部烘焙） ─────────
        static Light AddLight(string name, LightType type, Vector3 pos, Vector3 dir, Color col, float intensity, float range, float angle = 30f, float soft = 0.05f)
        {
            var go = new GameObject(name); go.transform.SetParent(lightRoot, false);
            go.transform.localPosition = pos; if (dir.sqrMagnitude > 0) go.transform.localRotation = Quaternion.LookRotation(dir.normalized, Mathf.Abs(dir.normalized.y) > 0.95f ? Vector3.forward : Vector3.up);
            var l = go.AddComponent<Light>(); l.type = type; l.color = col; l.intensity = intensity; l.range = range;
            if (type == LightType.Spot) { l.spotAngle = angle; l.innerSpotAngle = angle * 0.55f; }
            l.lightmapBakeType = LightmapBakeType.Baked; l.shadows = LightShadows.Soft; l.shapeRadius = soft;
            return l;
        }
        static Light AreaLight(string name, Vector3 pos, Vector3 dir, Vector2 size, Color col, float intensity, float range)
        {
            var go = new GameObject(name); go.transform.SetParent(lightRoot, false);
            go.transform.localPosition = pos; go.transform.localRotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            var l = go.AddComponent<Light>(); l.type = LightType.Rectangle; l.areaSize = size; l.color = col; l.intensity = intensity; l.range = range;
            l.lightmapBakeType = LightmapBakeType.Baked; l.shadows = LightShadows.Soft;
            return l;
        }

        static void Probes()
        {
            foreach (var (name, c, s) in new[] { ("反射探针 中", new Vector3(0, 1.6f, 1f), new Vector3(16f, 5.2f, 12f)), ("反射探针 后", new Vector3(-1f, 1.6f, -4.5f), new Vector3(16f, 5.2f, 4f)), ("反射探针 前", new Vector3(0, 1.6f, 9.5f), new Vector3(16f, 5.2f, 4f)) })
            {
                var go = new GameObject(name); go.transform.SetParent(root, false); go.transform.localPosition = c;
                var rp = go.AddComponent<ReflectionProbe>(); rp.mode = ReflectionProbeMode.Baked; rp.size = s; rp.resolution = 128; rp.hdr = false;
                rp.boxProjection = false; rp.intensity = 1f; rp.cullingMask = 1 << HallLayer;
            }
        }

        static void Lighting()
        {
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.036f, .031f, .034f);
            RenderSettings.skybox = null; RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential; RenderSettings.fogDensity = SBHallScene.FogDensity; RenderSettings.fogColor = SBHallScene.FogColor;
            var ls = new LightingSettings
            {
                name = "VRHall 光照", bakedGI = true, realtimeGI = false,
                lightmapper = LightingSettings.Lightmapper.ProgressiveGPU,
                lightmapResolution = 20f,   // 5 厘米一个像素：一张 1024 左右就够，接触阴影不糊
                lightmapPadding = 3, lightmapMaxSize = 2048,
                directSampleCount = 32, indirectSampleCount = 384, environmentSampleCount = 64, maxBounces = 3, indirectScale = 2f,   // 夜场整体偏暗：反弹光放大一点，墙和地面在头显里看得出来
                ao = true, aoMaxDistance = 0.7f, aoExponentIndirect = 1f, aoExponentDirect = 0.6f,
                directionalityMode = LightmapsMode.NonDirectional, lightmapCompression = LightmapCompression.NormalQuality,
                filteringMode = LightingSettings.FilterMode.Advanced,
                denoiserTypeDirect = LightingSettings.DenoiserType.OpenImage, denoiserTypeIndirect = LightingSettings.DenoiserType.OpenImage, denoiserTypeAO = LightingSettings.DenoiserType.OpenImage,
            };
            string p = Dir + "/VRHall_Lighting.lighting"; AssetDatabase.DeleteAsset(p); AssetDatabase.CreateAsset(ls, p);
            Lightmapping.lightingSettings = ls;
        }
    }
}
