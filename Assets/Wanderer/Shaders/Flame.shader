Shader "Wanderer/Flame"
{
    Properties
    {
        _Core("Core colour", Color) = (2.2, 2.4, 3.2, 1)
        _Outer("Outer colour", Color) = (3.0, 1.1, 0.25, 1)
        _Intensity("Intensity", Float) = 1.6
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Flame"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Core;
            half4 _Outer;
            float _Intensity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float t : TEXCOORD0; float3 nWS : TEXCOORD1; float3 vWS : TEXCOORD2; float3 pOS : TEXCOORD3; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                float3 pWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(pWS);
                o.t = saturate(-i.positionOS.y);              // 0 at the nozzle, 1 at the tip
                o.nWS = TransformObjectToWorldNormal(i.normalOS);
                o.vWS = GetWorldSpaceViewDir(pWS);
                o.pOS = i.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float facing = abs(dot(normalize(i.nWS), normalize(i.vWS)));
                float soft = pow(facing, 1.5);                 // fade towards the silhouette
                float flick = 0.85 + 0.15 * sin(_Time.y * 45.0 + i.pOS.y * 18.0) * sin(_Time.y * 23.0 + i.pOS.x * 9.0);
                half3 c = lerp(_Core.rgb, _Outer.rgb, smoothstep(0.0, 0.45, i.t));
                float fade = pow(1.0 - i.t, 1.6);
                return half4(c * soft * fade * flick * _Intensity, 1.0);
            }
            ENDHLSL
        }
    }
}
