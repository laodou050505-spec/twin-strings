// VR 夜场的加色光效（不写深度、叠加混合）：
// _Kind = 0：霓虹灯管贴图（R = 灯管剖面，G = 外发光）→ 灯管中心发白、外圈是灯色、周围一圈光晕；
// _Kind = 1：聚光灯光柱（uv.y 0 = 灯口、1 = 末端）：沿光柱渐隐 + 视线擦边处变淡（软边，看不出圆锥的硬轮廓）。
// _Bright 由脚本控制（霓虹偶尔接触不良闪一下、光柱随气氛变亮）。被雾吃掉：越远越淡。
Shader "StringBrawl/HallFx"
{
    Properties
    {
        _MainTex ("霓虹贴图", 2D) = "black" {}
        _Color ("颜色", Color) = (1, 0.2, 0.4, 1)
        _Bright ("亮度", Float) = 1
        _Glow ("光晕强度", Float) = 0.55
        _Core ("灯管发白", Float) = 0.7
        _Kind ("0 霓虹 / 1 光柱", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+5" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite Off Cull Off Blend One One, Zero One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial) float4 _MainTex_ST; half4 _Color; half _Bright; half _Glow; half _Core; half _Kind; CBUFFER_END
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; half4 col : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; float3 nw : TEXCOORD1; float3 vw : TEXCOORD2; float fog : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A a)
            {
                V v; UNITY_SETUP_INSTANCE_ID(a); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(v);
                float3 wp = TransformObjectToWorld(a.pos.xyz);
                v.pos = TransformWorldToHClip(wp); v.uv = a.uv; v.col = a.col;
                v.nw = TransformObjectToWorldNormal(a.n); v.vw = GetWorldSpaceViewDir(wp);
                v.fog = ComputeFogFactor(v.pos.z);
                return v;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 c;
                if (_Kind < 0.5)
                {
                    half2 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rg;
                    half tube = t.r, core = tube * tube * tube;
                    c = _Color.rgb * (t.g * _Glow + tube) + (1 - _Color.rgb) * core * _Core;
                }
                else
                {
                    half along = saturate(i.uv.y);
                    half f = abs(dot(normalize(i.nw), normalize(i.vw)));
                    c = _Color.rgb * pow(1 - along, 1.6) * f * f * (0.35 + 0.65 * (1 - along));
                }
                c *= _Bright * i.col.rgb * i.col.a;
                c = MixFogColor(c, half3(0, 0, 0), i.fog);
                return half4(c, 0);
            }
            ENDHLSL
        }
    }
}
