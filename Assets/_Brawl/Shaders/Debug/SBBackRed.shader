// 自查用：看得见的背面画成纯红（破面 / 法线反了一眼就能看出来），正面画成简单的灰度明暗。不进包（没有地方引用它）。
Shader "Hidden/SBBackRed"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex v
            #pragma fragment f
            #include "UnityCG.cginc"
            struct a { float4 p : POSITION; float3 n : NORMAL; };
            struct o { float4 p : SV_POSITION; float3 n : TEXCOORD0; };
            o v(a i) { o r; r.p = UnityObjectToClipPos(i.p); r.n = UnityObjectToWorldNormal(i.n); return r; }
            float4 f(o i, bool ff : SV_IsFrontFace) : SV_Target
            {
                if (!ff) return float4(1, 0, 0, 1);
                float l = saturate(dot(normalize(i.n), normalize(float3(0.4, 0.8, 0.3)))) * 0.65 + 0.3;
                return float4(l, l, l, 1);
            }
            ENDHLSL
        }
    }
}
