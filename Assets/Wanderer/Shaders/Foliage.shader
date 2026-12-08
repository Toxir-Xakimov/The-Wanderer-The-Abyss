// Wanderer: grass clumps and small plants drawn by FoliageField (GPU instanced).
// Colour comes from the mesh's vertex colours (sRGB), times a tint. The blades sway in the wind (more at the tips),
// bend away from the player walking through them, are lit from both sides and receive the sun's shadows.
Shader "Wanderer/Foliage"
{
    Properties
    {
        _Tint("Tint", Color) = (1, 1, 1, 1)
        _Wind("Wind strength", Float) = 0.12
        _WindSpeed("Wind speed", Float) = 1.3
        _Height("Plant height (m)", Float) = 0.6
        _Translucency("Light through the blades", Range(0, 1)) = 0.45
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float _Wind, _WindSpeed, _Height, _Translucency;
        CBUFFER_END
        float4 _FoliagePush;     // xyz: the player's feet, w: radius (set by FoliageField)

        // world position after wind and push: the base of the plant stays put, the tips move most
        float3 Bend(float3 posOS, out float h01)
        {
            float3 ws = TransformObjectToWorld(posOS);
            float3 root = TransformObjectToWorld(float3(0, 0, 0));
            float h = max(0.0, ws.y - root.y);
            h01 = saturate(h / max(0.05, _Height));
            float k = h01 * h01;
            float t = _Time.y * _WindSpeed;
            float ph = dot(root.xz, float2(0.37, 0.21));
            float gust = 0.6 + 0.4 * sin(t * 0.31 + root.x * 0.013 + root.z * 0.011);
            float2 sway = float2(sin(t + ph) + 0.35 * sin(t * 2.3 + ph * 1.7), 0.5 * cos(t * 0.8 + ph * 1.3));
            ws.xz += sway * _Wind * gust * k;
            // pushed aside by the walker
            float2 d = ws.xz - _FoliagePush.xz;
            float dist = length(d);
            float push = saturate(1.0 - dist / max(0.01, _FoliagePush.w)) * step(abs(ws.y - _FoliagePush.y), 1.5);
            ws.xz += (dist > 1e-4 ? d / dist : float2(0, 0)) * push * 0.35 * k;
            ws.y -= push * 0.25 * k * h;
            return ws;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct A { float4 pos : POSITION; float3 nrm : NORMAL; half4 col : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V
            {
                float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; half4 col : COLOR;
                float h : TEXCOORD2; float fog : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO
            };

            V vert(A i)
            {
                V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float h; float3 ws = Bend(i.pos.xyz, h);
                o.ws = ws; o.cs = TransformWorldToHClip(ws);
                // soft, mostly upward normals: a clump reads as one mass, not as hard-lit flat blades
                o.n = normalize(lerp(TransformObjectToWorldNormal(i.nrm), float3(0, 1, 0), 0.55));
                o.col = i.col; o.h = h; o.fog = ComputeFogFactor(o.cs.z);
                return o;
            }

            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                half3 alb = SRGBToLinear(i.col.rgb) * _Tint.rgb;
                alb *= lerp(0.84, 1.0, i.h);                                    // a little darker down in the clump (softer than before)
                float3 n = normalize(i.n); if (!front) n.xz = -n.xz;
                Light L = GetMainLight(TransformWorldToShadowCoord(i.ws));
                float nl = dot(n, L.direction);
                float diff = saturate(nl) * 0.8 + 0.2;
                float back = saturate(-nl) * _Translucency;                    // the sun through the blades
                half3 lit = alb * L.color * (diff + back) * L.shadowAttenuation;
                lit += alb * SampleSH(n) * lerp(0.6, 1.0, i.h);
                // the flashlight, lamps and other lights (lit from both sides too)
                #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
                InputData inputData = (InputData)0;
                inputData.positionWS = i.ws;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.cs);
                uint addCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(addCount)
                    Light al = GetAdditionalLight(lightIndex, i.ws, half4(1, 1, 1, 1));
                    float anl = dot(n, al.direction);
                    lit += alb * al.color * (al.distanceAttenuation * al.shadowAttenuation) * (saturate(anl) * 0.75 + 0.25 + saturate(-anl) * _Translucency);
                LIGHT_LOOP_END
                #endif
                lit = MixFog(lit, i.fog);
                return half4(lit, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); float h; o.cs = TransformWorldToHClip(Bend(i.pos.xyz, h)); return o; }
            half frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; float3 n : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            V vert(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); float h; o.cs = TransformWorldToHClip(Bend(i.pos.xyz, h)); o.n = normalize(lerp(TransformObjectToWorldNormal(i.nrm), float3(0, 1, 0), 0.55)); return o; }
            half4 frag(V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
