using UnityEngine;

namespace StringBrawl
{
    /// <summary>木偶手的“禁入区”（12-08：木手不能穿模）。
    /// 游戏里原本没有任何碰撞体（都删掉了），这里专门给“手碰得到的实体”加一层只给木手查询用的碰撞：
    ///   · 擂台上的实体网格（笼子、立柱、护栏、看台、座椅、旗杆、桁架、LED 屏……）各挂一个和模型同形的网格碰撞；
    ///     光束、光雾、光斑、灯带这类发光的东西不挡手；
    ///   · 内容会变的东西（吊挂的说明墙、记分屏）：一个盒子，每隔一会儿按里面东西的范围重新量；
    ///   · 木牌：贴着牌面的一块挡板（手指按在牌面上停住，“想往里伸”的那一下算按到）；
    ///   · 木偶：每只一个竖着的胶囊。
    /// 这些碰撞放在单独的层上，不参与任何物理模拟，也不会被摄像机画出来；挂在各自物体下面，物体隐藏时一起隐藏。</summary>
    public static class SBHandBlock
    {
        public const int Layer = 30, ProbeLayer = 31;
        public static int Mask => 1 << Layer;
        public const string Name = "手挡";

        static bool Solid(Renderer r)
        {
            if (!r) return false;
            var m = r.sharedMaterial; if (!m || !m.shader) return false;
            string sh = m.shader.name;
            if (sh.Contains("Glow") || sh.Contains("Shadow") || sh.Contains("Text") || sh.Contains("Outline")) return false;
            return (sh.Contains("Lit") && !sh.Contains("Unlit")) || sh.Contains("Led") || sh.Contains("Crowd") || sh.Contains("Paper");
        }

        static GameObject Child(Transform parent)
        {
            var g = new GameObject(Name); g.layer = Layer; g.transform.SetParent(parent, false);
            return g;
        }

        /// <summary>给一棵物体树里的实体网格各挂一个同形的网格碰撞（skip 里的子树不挂：它们单独处理）。返回挂了几个。</summary>
        public static int AddMeshes(Transform root, params Transform[] skip)
        {
            int n = 0;
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh; if (!mesh || mf.gameObject.layer == Layer) continue;
                if (!Solid(mf.GetComponent<Renderer>())) continue;
                bool sk = false; foreach (var k in skip) if (k && mf.transform.IsChildOf(k)) { sk = true; break; }
                if (sk || mf.transform.Find(Name)) continue;
                var g = Child(mf.transform);
                if (mesh.isReadable) g.AddComponent<MeshCollider>().sharedMesh = mesh;
                else { var b = g.AddComponent<BoxCollider>(); b.center = mesh.bounds.center; b.size = mesh.bounds.size; }
                n++;
            }
            return n;
        }

        /// <summary>木牌：贴着牌面的一块挡板（和牌子的木板一样大，再厚一点）。</summary>
        public static void AddCard(Transform card, float w)
        {
            if (!card || card.Find(Name)) return;
            var b = Child(card).AddComponent<BoxCollider>();
            b.center = new Vector3(0, 0, 0.004f); b.size = new Vector3(w + 0.006f, 0.048f, 0.008f);
        }

        /// <summary>木偶：一个竖着的胶囊（脚底到头顶、身子粗细）。</summary>
        public static void AddPuppet(Transform root, float height, float radius)
        {
            if (!root || root.Find(Name)) return;
            var c = Child(root).AddComponent<CapsuleCollider>();
            c.direction = 1; c.height = height; c.radius = radius; c.center = new Vector3(0, height * 0.5f, 0);
        }

        /// <summary>内容会变的一块地方（吊挂的说明墙、记分屏）：一个盒子，按里面实体的范围每 0.4 秒重新量一次。</summary>
        public static void AddBounder(Transform root, float pad = 0.004f)
        {
            if (!root || root.GetComponent<Bounder>()) return;
            var bd = root.gameObject.AddComponent<Bounder>(); bd.pad = pad;
        }

        public class Bounder : MonoBehaviour
        {
            public float pad;
            BoxCollider box; float wait;
            void Awake() { box = Child(transform).AddComponent<BoxCollider>(); box.enabled = false; }
            void LateUpdate()
            {
                wait -= Time.unscaledDeltaTime; if (wait > 0f) return; wait = 0.4f;
                bool any = false; var b = new Bounds();
                foreach (var r in GetComponentsInChildren<Renderer>())
                {
                    if (!r.enabled || !Solid(r) && !(r.sharedMaterial && r.sharedMaterial.shader && r.sharedMaterial.shader.name.Contains("Unlit"))) continue;
                    var lb = r.localBounds; var m = transform.worldToLocalMatrix * r.localToWorldMatrix;
                    for (int i = 0; i < 8; i++)
                    {
                        var c = m.MultiplyPoint3x4(lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1)));
                        if (!any) { b = new Bounds(c, Vector3.zero); any = true; } else b.Encapsulate(c);
                    }
                }
                box.enabled = any;
                if (any) { box.center = b.center; box.size = b.size + Vector3.one * pad * 2f; }
            }
        }
    }
}
