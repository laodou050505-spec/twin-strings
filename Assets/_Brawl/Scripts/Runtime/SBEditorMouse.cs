#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StringBrawl
{
    /// <summary>只在 Unity 编辑器里有：运行时用鼠标在 Game 视图里点东西（12-09 用户：“让我在 Unity 里能用鼠标点到”）。
    /// - 指到木牌上 = 选中（和看着它一样会翘起来），左键单击 = 按下，按住不放 = 按住型木牌的进度条；
    /// - 没指到木牌时左键单击 = 在 Hierarchy 里选中鼠标下面那个物体（裁判桌上的每件道具都是单独物体），方便看、挪、调；
    /// 头显包里不编译这段。</summary>
    public static class SBEditorMouse
    {
        static int lastFrame = -1; static bool has; static Ray ray; static bool down, held;

        /// <summary>这一帧鼠标在 Game 视图里的射线；鼠标不在画面里 / 没有主相机时返回 false。</summary>
        public static bool Get(out Ray r, out bool click, out bool hold)
        {
            if (lastFrame != Time.frameCount)
            {
                lastFrame = Time.frameCount; has = false; down = held = false;
                var m = Mouse.current; var cam = Camera.main;
                if (m != null && cam && Application.isFocused)
                {
                    var p = m.position.ReadValue();
                    if (p.x >= 0 && p.y >= 0 && p.x <= Screen.width && p.y <= Screen.height)
                    {
                        ray = cam.ScreenPointToRay(p); has = true;
                        down = m.leftButton.wasPressedThisFrame; held = m.leftButton.isPressed;
                    }
                }
            }
            r = ray; click = has && down; hold = has && held; return has;
        }

        /// <summary>选中鼠标射线最先碰到的那个可见网格（逐三角形求交，不需要碰撞体）。</summary>
        public static void SelectUnderMouse(Ray r)
        {
            GameObject best = null; float bd = 50f;
            foreach (var mr in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                if (!mr.enabled) continue;
                if (!mr.bounds.IntersectRay(r, out float bdist) || bdist > bd) continue;
                Mesh mesh = null;
                if (mr is MeshRenderer) { var mf = mr.GetComponent<MeshFilter>(); if (mf) mesh = mf.sharedMesh; }
                else if (mr is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
                if (mr is SkinnedMeshRenderer || mesh == null) { if (mr is SkinnedMeshRenderer && bdist < bd) { bd = bdist; best = mr.gameObject; } continue; }
                float d = RayMesh(r, mr.transform, mesh);
                if (d < bd) { bd = d; best = mr.gameObject; }
            }
            if (!best) return;
            // 合成的大网格（整个场馆的砖墙、地面……）选中它没什么用，但仍然选中，Hierarchy 里能看到是哪一组
            UnityEditor.Selection.activeGameObject = best;
            UnityEditor.EditorGUIUtility.PingObject(best);
            Debug.Log($"[SB] 鼠标选中：{Path(best.transform)}（距离 {bd:0.00} 米）");
        }

        static readonly Dictionary<Mesh, (Vector3[] v, int[] t)> cache = new();
        static float RayMesh(Ray wr, Transform tr, Mesh mesh)
        {
            if (!cache.TryGetValue(mesh, out var md)) { md = (mesh.vertices, mesh.triangles); cache[mesh] = md; }
            var o = tr.InverseTransformPoint(wr.origin); var d = tr.InverseTransformDirection(wr.direction);
            float best = float.MaxValue; var v = md.v; var t = md.t;
            for (int i = 0; i + 2 < t.Length; i += 3)
            {
                var a = v[t[i]]; var e1 = v[t[i + 1]] - a; var e2 = v[t[i + 2]] - a;
                var p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p);
                if (Mathf.Abs(det) < 1e-9f) continue;
                float inv = 1f / det; var s = o - a; float u = Vector3.Dot(s, p) * inv; if (u < 0 || u > 1) continue;
                var q = Vector3.Cross(s, e1); float w = Vector3.Dot(d, q) * inv; if (w < 0 || u + w > 1) continue;
                float k = Vector3.Dot(e2, q) * inv; if (k > 1e-4f && k < best) best = k;
            }
            if (best == float.MaxValue) return float.MaxValue;
            return Vector3.Distance(wr.origin, tr.TransformPoint(o + d * best));
        }
        static string Path(Transform t) => t.parent ? Path(t.parent) + "/" + t.name : t.name;
    }
}
#endif
