Shader "Wanderer/Atmosphere"
{
    Properties
    {
        _Color("Colour", Color) = (0.9, 0.6, 0.4, 1)
        _Intensity("Intensity", Float) = 2.2
        _Power("Rim power", Float) = 3.0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Atmosphere"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Intensity;
            float _Power;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 nWS : TEXCOORD0; float3 vWS : TEXCOORD1; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 p = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(p);
                o.nWS = TransformObjectToWorldNormal(i.normalOS);
                o.vWS = GetWorldSpaceViewDir(p);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.nWS), v = normalize(i.vWS);
                float rim = pow(1.0 - saturate(dot(n, v)), _Power);
                float3 L = _MainLightPosition.xyz;
                float lit = saturate(dot(n, L) * 0.8 + 0.3);
                return half4(_Color.rgb * rim * lit * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
}
