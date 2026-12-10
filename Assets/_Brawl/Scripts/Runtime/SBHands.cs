using UnityEngine;
#if ENABLE_PICO_XR_SDK
using ByteDance.PICO.XR;
#endif

namespace StringBrawl
{
    /// <summary>读 PICO 手部追踪 26 个关节，算出每根手指的弯曲程度（0 = 伸直，1 = 弯到底）、手掌位置和朝向。
    /// 弯曲 = 指根、中节、末节三个关节的弯折角之和 ÷ 该手指弯到底时的角度；
    /// 每个人手不一样，所以再按这只手出现过的最直 / 最弯自动校准（最直和最弯会慢慢回缩，换人玩也能适应）。
    /// 编辑器里没有真手，用键盘模拟（见 SBFingerTest）。</summary>
    [DefaultExecutionOrder(-50)]
    public class SBHands : MonoBehaviour
    {
        public Transform trackingOrigin;
        [System.NonSerialized] public Transform head;   // 头（相机）：眼动起不来时用头的朝向当视线

        /// <summary>视线（菜单的“看着 + 捏一下”）：眼动起得来就用眼，起不来就用头的朝向。读法照《鱼满堂》/《摘星》真机验证过的那套。</summary>
        public Ray Gaze { get; private set; }
        public bool EyeTracked { get; private set; }
        /// <summary>编辑器测试用：非零时当作眼动读到的视线方向（世界坐标）。</summary>
        [System.NonSerialized] public Vector3 simGaze;
        Vector3 gazeDir; float lastEyeOkT = -9f;

        public class Hand
        {
            public bool tracked;
            public Vector3 palm;                    // 手掌中心（世界坐标）
            public Quaternion palmRot = Quaternion.identity;   // 手掌朝向：+z 指向手指，+y 是手背（由关节位置算出，左右手同一约定）
            public Vector3 wrist;                   // 手腕（世界坐标）
            public float size = 0.095f;             // 手腕到中指根的距离（米）：木偶手按它放大
            public float thumbPress;                // 拇指尖离掌心有多近（0 = 张开，1 = 按到掌心上），和拇指弯折一起判断“按下”
            public float tLo = 9f, tHi = -9f;       // 拇指尖距离的自动校准范围（存的是 -距离/手长：越大越靠近掌心）
            public float age;                       // 这次连续追踪了多久（刚开始的几秒校准收得更快）
            public readonly float[] raw = new float[5];   // 原始弯折角（度）：拇指、食指、中指、无名指、小指
            public readonly float[] curl = new float[5];  // 校准后的弯曲 0..1
            public readonly Vector3[] tips = new Vector3[5];
            public Vector3 idxDistal;               // 食指远端关节（指甲根那一节的关节）：侧捏时拇指尖贴在这附近
            public readonly float[] lo = { 999, 999, 999, 999, 999 }, hi = { -999, -999, -999, -999, -999 };
            public float trackedTime, lostTime;     // 统计：追踪到 / 丢失的累计秒数
            public int lostEvents;
        }

        public Hand Left { get; } = new();
        public Hand Right { get; } = new();
        public Hand Get(bool right) => right ? Right : Left;

        /// <summary>编辑器 / 测试用：非空时代替真手的弯曲值（0..1）。</summary>
        [System.NonSerialized] public float[] simLeft, simRight;
        [System.NonSerialized] public Vector3 simPalmLeft = new(-0.12f, 1.0f, 0.35f), simPalmRight = new(0.12f, 1.0f, 0.35f);
        [System.NonSerialized] public Quaternion simRotLeft = Quaternion.identity, simRotRight = Quaternion.identity;   // 编辑器假手的手掌朝向（巡检用）

        // 每根手指弯到底的大概角度（度），用来把原始角度换成 0..1 的初值；之后按个人范围再校准
        static readonly float[] FullCurl = { 110f, 230f, 240f, 240f, 230f };
        const float MinSpan = 35f;      // 校准范围至少这么宽，避免刚开始一点点抖动就满格

#if ENABLE_PICO_XR_SDK
        HandJointLocations locs = new() { jointLocations = new HandJointLocation[(int)HandJoint.JointMax] };
#endif

        void Update()
        {
            ReadHand(false, Left, simLeft, simPalmLeft, simRotLeft);
            ReadHand(true, Right, simRight, simPalmRight, simRotRight);
            TickGaze();
        }

#if ENABLE_PICO_XR_SDK && !UNITY_EDITOR
        EyeTrackingData eye = new() { eyeDatas = new PerEyeData[(int)PerEyeUsage.EyeCount] };
        bool eyeStarted; float eyeNextTry;
#endif
        // 眼动：以相机中心为原点；眨眼（睁开度 < 0.22）和偏离头朝向 50° 以上的异常帧丢掉
        bool ReadEye(out Vector3 dir)
        {
            dir = default;
#if ENABLE_PICO_XR_SDK && !UNITY_EDITOR
            try
            {
                if (!eyeStarted)
                {
                    if (Time.unscaledTime < eyeNextTry) return false; eyeNextTry = Time.unscaledTime + 3f;
                    var start = new EyeTrackingStartInfo { needCalibration = 0, mode = EyeTrackingMode.PXR_ETM_BOTH };
                    eyeStarted = PXR_MotionTracking.StartEyeTracking(ref start) == 0; if (!eyeStarted) return false;
                }
                for (int i = 0; i < eye.eyeDatas.Length; i++) eye.eyeDatas[i].SetVersion(PXR_MotionTracking.PXR_EYE_TRACKING_API_VERSION);
                var info = new EyeTrackingDataGetInfo { displayTime = 0, flags = EyeTrackingDataGetFlags.PXR_EYE_POSITION | EyeTrackingDataGetFlags.PXR_EYE_ORIENTATION };
                if (PXR_MotionTracking.GetEyeTrackingData(ref info, ref eye) != 0 || eye.eyeDatas == null) return false;
                var cmb = eye.eyeDatas[(int)PerEyeUsage.Combined];
                if (cmb.isPoseValid == 0 || (cmb.isOpennessValid != 0 && cmb.openness < 0.22f)) return false;
                var qq = new Quaternion(cmb.pose.orientation.x, cmb.pose.orientation.y, -cmb.pose.orientation.z, -cmb.pose.orientation.w);
                dir = ((trackingOrigin ? trackingOrigin.rotation * qq : qq) * Vector3.forward).normalized;
                return dir.sqrMagnitude > 0.5f && Vector3.Angle(dir, head.forward) < 50f;
            }
            catch (System.Exception e) { if (!eyeErrSaid) { eyeErrSaid = true; Debug.LogWarning("[SB] 眼动读取失败，改用头朝向：" + e.Message); } eyeStarted = false; eyeNextTry = Time.unscaledTime + 10f; return false; }
#else
            if (simGaze.sqrMagnitude > 0.5f) { dir = simGaze.normalized; return true; }
            return false;
#endif
        }
        bool eyeErrSaid;
        void TickGaze()
        {
            if (!head) { if (Camera.main) head = Camera.main.transform; else return; }
            float now = Time.unscaledTime, udt = Time.unscaledDeltaTime;
            if (ReadEye(out var e))
            {
                lastEyeOkT = now; EyeTracked = true;
                // 小抖动多平滑一点、大跳（换着看另一块牌子）跟得快
                float ang = gazeDir == Vector3.zero ? 99 : Vector3.Angle(gazeDir, e);
                gazeDir = gazeDir == Vector3.zero ? e : Vector3.Slerp(gazeDir, e, 1 - Mathf.Exp(-udt / Mathf.Lerp(0.06f, 0.01f, Mathf.Clamp01(ang / 6f)))).normalized;
            }
            else if (now - lastEyeOkT < 0.22f && gazeDir != Vector3.zero) EyeTracked = true;   // 眨眼：保持上一帧
            else { EyeTracked = false; gazeDir = gazeDir == Vector3.zero ? head.forward : Vector3.Slerp(gazeDir, head.forward, 1 - Mathf.Exp(-udt / 0.08f)).normalized; }
            Gaze = new Ray(head.position, gazeDir);
        }

        void ReadHand(bool right, Hand h, float[] sim, Vector3 simPalm, Quaternion simRot)
        {
            bool was = h.tracked;
            if (sim != null)
            {
                h.tracked = true; h.palm = simPalm; h.palmRot = simRot; h.wrist = simPalm + simRot * new Vector3(0, 0, -0.07f); h.size = 0.095f; h.thumbPress = Mathf.Clamp01(sim[0]);
                // 假手：拇指离食指远一点，不会被当成捏合
                for (int i = 0; i < 5; i++) { h.curl[i] = Mathf.Clamp01(sim[i]); h.raw[i] = sim[i] * FullCurl[i]; h.tips[i] = simPalm + new Vector3((i - 2) * 0.03f + (i == 0 ? -0.03f : 0f), -0.01f, 0.08f); }
                h.idxDistal = h.tips[1] + new Vector3(0, 0, -0.022f);
            }
            else h.tracked = ReadPico(right, h);
            if (h.tracked) { h.trackedTime += Time.unscaledDeltaTime; h.age += Time.unscaledDeltaTime; } else { h.lostTime += Time.unscaledDeltaTime; h.age = 0f; }
            if (was && !h.tracked) h.lostEvents++;
        }

        bool ReadPico(bool right, Hand h)
        {
#if ENABLE_PICO_XR_SDK && !UNITY_EDITOR
            if (PXR_HandTracking.GetActiveInputDevice() != ActiveInputDevice.HandTrackingActive) return false;
            if (!PXR_HandTracking.GetJointLocations(right ? HandType.HandRight : HandType.HandLeft, ref locs) || locs.isActive == 0 || locs.jointLocations == null) return false;
            const ulong need = (ulong)HandLocationStatus.PositionValid;
            bool ok = true;
            Vector3 P(HandJoint jn)
            {
                var l = locs.jointLocations[(int)jn];
                if (((ulong)l.locationStatus & need) == 0) ok = false;
                var p = l.pose.Position.ToVector3();
                return trackingOrigin ? trackingOrigin.TransformPoint(p) : p;
            }
            h.palm = P(HandJoint.JointPalm);
            // 手掌朝向不用 SDK 给的四元数（各轴约定不好确认），直接用关节位置算：手腕 → 中指根 = 前；食指根 → 小指根 = 横；两者叉乘 = 手背
            h.wrist = P(HandJoint.JointWrist);
            var midK = P(HandJoint.JointMiddleProximal); var idxK = P(HandJoint.JointIndexProximal); var litK = P(HandJoint.JointLittleProximal);
            var fwd = midK - h.wrist; h.size = Mathf.Clamp(fwd.magnitude, 0.06f, 0.13f);
            var across = idxK - litK;
            var dorsal = right ? Vector3.Cross(across, fwd) : Vector3.Cross(fwd, across);
            if (fwd.sqrMagnitude > 1e-6f && dorsal.sqrMagnitude > 1e-8f) h.palmRot = Quaternion.LookRotation(fwd.normalized, dorsal.normalized);
            // 拇指：掌骨 → 近节 → 远节 → 指尖，两个关节
            h.raw[0] = Bend(P(HandJoint.JointThumbMetacarpal), P(HandJoint.JointThumbProximal), P(HandJoint.JointThumbDistal))
                     + Bend(P(HandJoint.JointThumbProximal), P(HandJoint.JointThumbDistal), P(HandJoint.JointThumbTip));
            h.tips[0] = P(HandJoint.JointThumbTip);
            // 拇指“往下按”主要是指根（腕掌关节）在动，上面两个指节的弯折量不出来：再量一下拇指尖离掌心（中指掌骨中点）有多近
            var palmMid = (P(HandJoint.JointMiddleMetacarpal) + midK) * 0.5f;
            float tp = -Vector3.Distance(h.tips[0], palmMid) / h.size;
            if (tp < h.tLo) h.tLo = tp; else h.tLo += Time.deltaTime * 0.02f;
            if (tp > h.tHi) h.tHi = tp; else h.tHi -= Time.deltaTime * 0.02f;
            float tLo = Mathf.Min(h.tLo, -0.75f), tHi = Mathf.Max(h.tHi, tLo + 0.3f);
            h.thumbPress = Mathf.Lerp(h.thumbPress, Mathf.InverseLerp(tLo + 0.04f, tHi - 0.04f, tp), 1f - Mathf.Exp(-Time.deltaTime * 25f));
            // 其余四指：掌骨 → 近节 → 中节 → 远节 → 指尖，三个关节
            int[] baseJ = { 0, (int)HandJoint.JointIndexMetacarpal, (int)HandJoint.JointMiddleMetacarpal, (int)HandJoint.JointRingMetacarpal, (int)HandJoint.JointLittleMetacarpal };
            for (int f = 1; f < 5; f++)
            {
                var m = P((HandJoint)baseJ[f]); var p = P((HandJoint)(baseJ[f] + 1)); var i = P((HandJoint)(baseJ[f] + 2));
                var d = P((HandJoint)(baseJ[f] + 3)); var t = P((HandJoint)(baseJ[f] + 4));
                h.raw[f] = Bend(m, p, i) + Bend(p, i, d) + Bend(i, d, t);
                h.tips[f] = t;
                if (f == 1) h.idxDistal = d;
            }
            if (!ok) return false;
            Calibrate(h);
            return true;
#else
            return false;
#endif
        }

        /// <summary>b 处的弯折角（度）：a→b 和 b→c 的夹角，伸直 = 0。</summary>
        static float Bend(Vector3 a, Vector3 b, Vector3 c) => Vector3.Angle(b - a, c - b);

        static void Calibrate(Hand h)
        {
            for (int f = 0; f < 5; f++)
            {
                float r = h.raw[f];
                // 记下出现过的最直 / 最弯，并以很慢的速度往中间回缩
                float shrink = h.age < 3f ? 8f : 2f;   // 刚追踪到手的头 3 秒：范围收得快一些，很快贴合这只手
                if (r < h.lo[f]) h.lo[f] = r; else h.lo[f] += Time.deltaTime * shrink;
                if (r > h.hi[f]) h.hi[f] = r; else h.hi[f] -= Time.deltaTime * shrink;
                float lo = Mathf.Min(h.lo[f], 25f), hi = Mathf.Max(h.hi[f], lo + MinSpan, FullCurl[f] * 0.45f);
                float c = Mathf.InverseLerp(lo + 6f, hi - 6f, r);
                // 平滑，压掉追踪抖动
                if (f == 0) c = Mathf.Max(c, h.thumbPress);   // 拇指：弯折和“按到掌心”两种量法取大的
                h.curl[f] = Mathf.Lerp(h.curl[f], c, 1f - Mathf.Exp(-Time.deltaTime * 25f));
            }
        }
    }
}
