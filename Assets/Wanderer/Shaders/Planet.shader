// A planet seen from space: colour map (alpha = water), relief normal map, city lights / lava that glow on the
// night side, cloud shadows, sun glint on the sea, a soft terminator and blue haze towards the limb.
Shader "Wanderer/Planet"
{
    Properties
    {
        _BaseMap("Albedo (A = water)", 2D) = "white" {}
        _Tint("Tint", Color) = (1, 1, 1, 1)
        [Normal] _NormalMap("Relief", 2D) = "bump" {}
        _NormalStrength("Relief strength", Float) = 1
        _NightMap("Night lights / lava", 2D) = "black" {}
        [HDR] _NightColor("Night strength", Color) = (2, 2, 2, 1)
        _NightOnlyDark("Glow only on the night side (1) or always (0)", Float) = 1
        _CloudMap("Clouds (A)", 2D) = "black" {}
        _CloudShadow("Cloud shadow", Float) = 0.45
        _CloudDrift("Cloud drift (u per second)", Float) = 0.0004
        _Spec("Sea glint", Float) = 1.2
        _SpecPower("Sea glint sharpness", Float) = 90
        _AirColor("Haze colour", Color) = (0.35, 0.55, 1, 1)
        _AirRim("Haze at the limb", Float) = 0.6
        _Ambient("Ambient", Color) = (0.012, 0.013, 0.018, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Planet"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);
            TEXTURE2D(_NightMap); SAMPLER(sampler_NightMap);
            TEXTURE2D(_CloudMap); SAMPLER(sampler_CloudMap);
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST; half4 _Tint; float _NormalStrength; half4 _NightColor; float _NightOnlyDark;
            float _CloudShadow; float _CloudDrift; float _Spec; float _SpecPower; half4 _AirColor; float _AirRim; half4 _Ambient;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 posWS : TEXCOORD1; float3 nWS : TEXCOORD2; float4 tWS : TEXCOORD3; };

            Varyings vert(Attributes i)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(i.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.uv = i.uv;
                VertexNormalInputs n = GetVertexNormalInputs(i.normalOS, i.tangentOS);
                o.nWS = n.normalWS; o.tWS = float4(n.tangentWS, i.tangentOS.w * GetOddNegativeScale());
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 alb = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                float3 albedo = alb.rgb * _Tint.rgb;
                float water = alb.a;
                float3 ng = normalize(i.nWS);
                float3 t = normalize(i.tWS.xyz); float3 b = cross(ng, t) * i.tWS.w;
                float3 nts = UnpackNormalScale(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uv), _NormalStrength);
                float3 n = normalize(nts.x * t + nts.y * b + nts.z * ng);

                Light L = GetMainLight();
                float3 l = L.direction; float3 lc = L.color;
                float3 v = normalize(GetWorldSpaceViewDir(i.posWS));
                float ndlg = dot(ng, l);
                float terminator = smoothstep(-0.06, 0.14, ndlg);                     // sunlight through the air softens the edge
                float diff = saturate(dot(n, l) * 0.9 + 0.1 * ndlg) * terminator;

                float cloud = SAMPLE_TEXTURE2D(_CloudMap, sampler_CloudMap, i.uv + float2(_Time.y * _CloudDrift, 0)).a;
                float shade = 1 - cloud * _CloudShadow;

                float3 col = albedo * (lc * diff * shade + _Ambient.rgb);
                // the sun's reflection on the sea, brighter at grazing angles
                float3 h = normalize(l + v);
                float fres = 0.25 + 0.75 * pow(1 - saturate(dot(ng, v)), 5);
                col += lc * pow(saturate(dot(ng, h)), _SpecPower) * water * _Spec * fres * terminator * shade;
                // night side glow (cities) or always-on glow (lava, fungus)
                float night = lerp(1, smoothstep(0.04, -0.18, ndlg), _NightOnlyDark);
                col += SAMPLE_TEXTURE2D(_NightMap, sampler_NightMap, i.uv).rgb * _NightColor.rgb * night * (1 - cloud * 0.6);
                // haze: the air scatters blue light over the day side, strongest towards the limb
                float rim = pow(1 - saturate(dot(ng, v)), 3.5);
                float hazeLit = smoothstep(-0.15, 0.35, ndlg);
                col = lerp(col, _AirColor.rgb * lc * 0.3, saturate(rim * _AirRim) * hazeLit);
                col += _AirColor.rgb * lc * 0.025 * terminator * _AirRim;
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
