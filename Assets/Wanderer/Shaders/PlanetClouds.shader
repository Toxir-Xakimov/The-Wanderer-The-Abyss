// The cloud layer: white where the sun shines, warm at the terminator, dark on the night side; drifts slowly.
Shader "Wanderer/PlanetClouds"
{
    Properties
    {
        _CloudMap("Clouds (A)", 2D) = "black" {}
        _Opacity("Opacity", Float) = 0.95
        _CloudDrift("Cloud drift (u per second)", Float) = 0.0004
        _Sunset("Terminator colour", Color) = (1, 0.55, 0.3, 1)
        _Ambient("Ambient", Color) = (0.01, 0.011, 0.015, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-20" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Clouds"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_CloudMap); SAMPLER(sampler_CloudMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _CloudMap_ST; float _Opacity; float _CloudDrift; half4 _Sunset; half4 _Ambient;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 nWS : TEXCOORD1; float3 posWS : TEXCOORD2; };
            Varyings vert(Attributes i)
            {
                Varyings o; o.posWS = TransformObjectToWorld(i.positionOS.xyz); o.positionCS = TransformWorldToHClip(o.posWS);
                o.uv = i.uv; o.nWS = TransformObjectToWorldNormal(i.normalOS); return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float a = SAMPLE_TEXTURE2D(_CloudMap, sampler_CloudMap, i.uv + float2(_Time.y * _CloudDrift, 0)).a * _Opacity;
                Light L = GetMainLight();
                float3 n = normalize(i.nWS); float ndl = dot(n, L.direction);
                float3 v = normalize(GetWorldSpaceViewDir(i.posWS));
                float lit = smoothstep(-0.08, 0.18, ndl);
                float3 c = lerp(_Sunset.rgb, float3(1, 1, 1), smoothstep(-0.03, 0.1, ndl)) * L.color * lit * 0.9 + _Ambient.rgb;
                a *= lerp(0.6, 1, pow(1 - saturate(dot(n, v)), 0.5));                 // thinner face-on, denser at the limb
                return half4(c, a);
            }
            ENDHLSL
        }
    }
}
