// 木偶手：金属度工作流的 PBR（主光 + 环境光 + 自带的摄影棚反射）。
// 为什么不用 URP Lit：场地把全局反射压得很低（MR 没有真实环境），清漆木和黄铜没东西可反就像哑光塑料 / 发黑；
// 用反射探针又会把护栏、木偶一起照亮。所以反射贴图 _StudioCube 跟着材质走，只影响手本身。
// 贴图：_BaseMap 颜色、_BumpMap 法线、_MetallicGlossMap（R 金属度、G 发光遮罩、A 光滑度）、_EmissionMap × _EmissionColor。双眼渲染。
Shader "StringBrawl/WoodHand"
{
    Properties
    {
        [MainTexture] _BaseMap ("颜色", 2D) = "white" {}
        [MainColor] _BaseColor ("颜色倍数", Color) = (1,1,1,1)
        [Normal] _BumpMap ("法线", 2D) = "bump" {}
        _BumpScale ("法线强度", Float) = 1
        _MetallicGlossMap ("R 金属度 / G 发光 / A 光滑度", 2D) = "white" {}
        _Smoothness ("光滑度倍数", Range(0, 1.5)) = 1
        _EmissionMap ("发光遮罩", 2D) = "black" {}
        [HDR] _EmissionColor ("发光颜色", Color) = (0,0,0,1)
        [NoScaleOffset] _StudioCube ("摄影棚反射", Cube) = "grey" {}
        _StudioIntensity ("反射强度", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
            TEXTURECUBE(_StudioCube); SAMPLER(sampler_StudioCube);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST; half4 _BaseColor; half _BumpScale; half _Smoothness; half4 _EmissionColor; half _StudioIntensity;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 n : NORMAL; float4 t : TANGENT; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V
            {
                float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; half3 n : TEXCOORD2; half4 t : TEXCOORD3; half fog : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            V vert(A a)
            {
                V v; UNITY_SETUP_INSTANCE_ID(a); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(v);
                VertexPositionInputs p = GetVertexPositionInputs(a.pos.xyz);
                VertexNormalInputs nn = GetVertexNormalInputs(a.n, a.t);
                v.pos = p.positionCS; v.wp = p.positionWS; v.uv = TRANSFORM_TEX(a.uv, _BaseMap);
                v.n = nn.normalWS; v.t = half4(nn.tangentWS, a.t.w * GetOddNegativeScale());   // 左手是 x 负缩放的镜像，副切线要跟着翻
                v.fog = ComputeFogFactor(p.positionCS.z);
                return v;
            }
            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half4 mg = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, i.uv);
                half3 tn = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                half3 n0 = normalize(i.n), t0 = normalize(i.t.xyz), b0 = cross(n0, t0) * i.t.w;
                half3 n = normalize(tn.x * t0 + tn.y * b0 + tn.z * n0);
                half3 vdir = GetWorldSpaceNormalizeViewDir(i.wp);
                half alpha = 1;
                BRDFData brdf; InitializeBRDFData(albedo, mg.r, half3(0, 0, 0), saturate(mg.a * _Smoothness), alpha, brdf);
                // 主光（直射高光 + 漫反射）
                half3 col = LightingPhysicallyBased(brdf, GetMainLight(), n, vdir);
                // 环境：漫反射用场景的球谐环境光；镜面反射用自带的摄影棚贴图（越粗糙取越模糊的那一级）
                // 场景的环境光地面偏蓝偏暗，手背光面会发灰发闷：一半换成摄影棚贴图最模糊那一级（暖色补光）
                half3 studioDiffuse = SAMPLE_TEXTURECUBE_LOD(_StudioCube, sampler_StudioCube, n, 6).rgb * _StudioIntensity;
                col += lerp(SampleSH(n), studioDiffuse, 0.55) * brdf.diffuse;
                half3 r = reflect(-vdir, n);
                half mip = PerceptualRoughnessToMipmapLevel(brdf.perceptualRoughness);
                half3 env = SAMPLE_TEXTURECUBE_LOD(_StudioCube, sampler_StudioCube, r, mip).rgb * _StudioIntensity;
                half fres = Pow4(1 - saturate(dot(n, vdir)));
                col += env * EnvironmentBRDFSpecular(brdf, fres);
                col += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, i.uv).rgb * _EmissionColor.rgb;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A a) { V v; UNITY_SETUP_INSTANCE_ID(a); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(v); v.pos = TransformObjectToHClip(a.pos.xyz); return v; }
            half frag(V i) : SV_Target { UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i); return 0; }
            ENDHLSL
        }
    }
}
