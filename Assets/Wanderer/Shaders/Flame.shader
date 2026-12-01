Shader "Wanderer/Flame"
{
    // A steady engine flame: a hot core fading to a softer outer colour, with a thin defined edge (outline)
    // so it reads as a shape instead of a blown-out glow. No flicker.
    Properties
    {
        _Core("Core colour", Color) = (1.15, 1.3, 1.7, 1)
        _Outer("Outer colour", Color) = (1.2, 0.5, 0.14, 1)
        _Edge("Outline colour", Color) = (1.0, 0.65, 0.3, 1)
        _Intensity("Intensity", Float) = 0.75
        _EdgeWidth("Outline width", Range(0.02, 0.5)) = 0.18
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Flame"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Core;
            half4 _Outer;
            half4 _Edge;
            float _Intensity;
            float _EdgeWidth;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float t : TEXCOORD0; float3 nWS : TEXCOORD1; float3 vWS : TEXCOORD2; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 pWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(pWS);
                o.t = saturate(-i.positionOS.y);              // 0 at the nozzle, 1 at the tip
                o.nWS = TransformObjectToWorldNormal(i.normalOS);
                o.vWS = GetWorldSpaceViewDir(pWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float facing = abs(dot(normalize(i.nWS), normalize(i.vWS)));   // 1 facing us, 0 at the silhouette
                float body = smoothstep(_EdgeWidth * 0.5, _EdgeWidth + 0.25, facing);
                // a thin rim just inside the silhouette: the outline
                float rim = smoothstep(0.0, _EdgeWidth * 0.5, facing) * (1.0 - smoothstep(_EdgeWidth * 0.6, _EdgeWidth, facing));
                float along = smoothstep(0.0, 0.5, i.t);
                half3 c = lerp(_Core.rgb, _Outer.rgb, along);
                float fade = pow(1.0 - i.t, 1.3);                               // shorter, rounder tail
                half3 col = (c * body + _Edge.rgb * rim * 0.9) * fade * _Intensity;
                float a = saturate((body * 0.55 + rim * 0.8) * fade);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
