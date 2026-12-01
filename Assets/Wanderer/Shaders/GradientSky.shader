Shader "Wanderer/GradientSky"
{
    // The original game's sky: a zenith colour, a horizon colour, the ground colour below the horizon,
    // a sun disc with a soft glow, and a warm band along the horizon at sunrise and sunset.
    Properties
    {
        _Zenith("Zenith", Color) = (0.2, 0.35, 0.7, 1)
        _Horizon("Horizon", Color) = (0.7, 0.8, 0.9, 1)
        _Ground("Ground", Color) = (0.3, 0.3, 0.3, 1)
        _SunColor("Sun", Color) = (1, 0.95, 0.85, 1)
        _SunDir("Direction to the sun", Vector) = (0, 0.5, 0.86, 0)
        _SunSize("Sun size", Range(0.0005, 0.05)) = 0.0045
        _SunGlow("Sun glow", Range(0, 2)) = 0.6
        _Sunset("Sunset colour", Color) = (1, 0.45, 0.2, 1)
        _SunsetK("Sunset amount", Range(0, 1)) = 0
        _Exposure("Exposure", Range(0, 2)) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
            half4 _Zenith, _Horizon, _Ground, _SunColor, _Sunset;
            float4 _SunDir;
            float _SunSize, _SunGlow, _SunsetK, _Exposure;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.dir = i.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float3 s = normalize(_SunDir.xyz);
                float y = d.y;
                half3 c;
                if (y >= 0.0)
                    c = lerp(_Horizon.rgb, _Zenith.rgb, pow(saturate(y), 0.45));
                else
                    c = lerp(_Horizon.rgb, _Ground.rgb, saturate(-y * 6.0));

                // warm band near the horizon, strongest on the sun's side
                float toward = saturate(dot(normalize(float3(d.x, 0, d.z)), normalize(float3(s.x, 0, s.z))) * 0.5 + 0.5);
                float band = exp(-abs(y) * 9.0) * (0.35 + 0.65 * toward * toward);
                c = lerp(c, _Sunset.rgb, saturate(band * _SunsetK * 1.2));

                // the sun: disc + glow (hidden below the horizon)
                float cosA = dot(d, s);
                float ang = acos(clamp(cosA, -1.0, 1.0));
                float disc = smoothstep(_SunSize * 1.15, _SunSize * 0.85, ang);
                float glow = pow(saturate(cosA), 220.0) * 1.2 + pow(saturate(cosA), 18.0) * 0.25;
                float above = smoothstep(-0.02, 0.02, y);
                c += _SunColor.rgb * (disc * 18.0 + glow * _SunGlow) * above;

                return half4(c * _Exposure, 1.0);
            }
            ENDHLSL
        }
    }
}
