// VR 夜场的真人大小剪影观众：所有人合成一张网格（一次绘制），贴图 alpha = 人形（alpha 裁剪）。
// 逆光：人形上沿 / 两侧边缘取样一圈，边上亮一道细边（舞台灯从人群后面打过来的感觉）；远处的人被雾吃掉，越远越灰。
// uv2.x = 随机相位、uv2.y = 摇摆方向；uv3.x = 离脚底的高度（以脚底为轴摇摆）。全局 _SB_Excite（0..1）越高跳得越高越频繁。
Shader "StringBrawl/HallSil"
{
    Properties
    {
        _MainTex ("剪影图集", 2D) = "white" {}
        _Color ("剪影颜色", Color) = (0.018, 0.015, 0.017, 1)
        _Rim ("逆光描边颜色", Color) = (0.7, 0.42, 0.36, 1)
        _RimPx ("描边最大宽度（贴图坐标）", Float) = 0.0035
        _Bob ("跳动高度（米）", Float) = 0.09
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial) float4 _MainTex_ST; half4 _Color; half4 _Rim; float _RimPx; float _Bob; CBUFFER_END
            float _SB_Excite;
            struct A { float4 pos : POSITION; half4 col : COLOR; float2 uv : TEXCOORD0; float2 seed : TEXCOORD1; float2 foot : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; half4 col : COLOR; float2 uv : TEXCOORD0; float fog : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A a)
            {
                V v; UNITY_SETUP_INSTANCE_ID(a); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(v);
                float t = _Time.y, ph = a.seed.x * 6.283;
                float ex = saturate(_SB_Excite);
                // 平时只是轻轻晃、偶尔踮一下；打中 / KO 时整片跳起来
                float jump = pow(max(0, sin(t * (3.2 + a.seed.x * 3.0) + ph)), 3) * (0.08 + ex * 1.0);
                float sway = sin(t * (0.9 + a.seed.x * 0.8) + ph) * (0.025 + ex * 0.05);
                float3 p = a.pos.xyz;
                p.xz += float2(cos(a.seed.y), sin(a.seed.y)) * a.foot.x * sway;
                p.y += jump * _Bob;
                v.pos = TransformObjectToHClip(p);
                v.uv = a.uv; v.col = a.col;
                v.fog = ComputeFogFactor(v.pos.z);
                return v;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half al = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a;
                clip(al - 0.5);
                // 逆光描边：宽度按屏幕像素算（远近都是细细一圈，约 2.5 像素），最多不超过 _RimPx；
                // 两层采样做出由亮到暗的渐变，头顶肩膀最亮、两侧弱一些，像台上的灯从人群背后打过来
                float o = min(_RimPx, max(fwidth(i.uv.x), fwidth(i.uv.y)) * 2.5);
                half up1 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(0, o * 0.5)).a;
                half up2 = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(0, o)).a;
                half lf = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(-o * 0.7, o * 0.3)).a;
                half rt = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + float2(o * 0.7, o * 0.3)).a;
                half rim = saturate((1 - up1) * 0.75 + (1 - up2) * 0.35 + ((1 - lf) + (1 - rt)) * 0.3);
                half3 c = _Color.rgb + _Rim.rgb * i.col.rgb * rim * i.col.a;
                c = MixFog(c, i.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
