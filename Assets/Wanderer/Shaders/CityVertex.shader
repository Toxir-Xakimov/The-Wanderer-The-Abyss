// Wanderer: the owner's 2303 city (Resources/City2303.bytes). Colour comes from the mesh's vertex colours (sRGB).
// Glass (the light blue/cyan bands) is glossy and lights up window by window at night. _Ruin = 1 is the same city
// a century and more after the people went: grime, rain streaks, dead dark glass, moss and creepers climbing the walls.
Shader "Wanderer/CityVertex"
{
    Properties
    {
        _Smooth("Smoothness", Range(0, 1)) = 0.3
        _GlassSmooth("Glass smoothness", Range(0, 1)) = 0.82
        _Ruin("Ruin", Range(0, 1)) = 0
        _Moss("Moss colour", Color) = (0.18, 0.26, 0.08, 1)
        _Grime("Grime colour", Color) = (0.22, 0.21, 0.18, 1)
        _WindowGlow("Window light colour", Color) = (1.0, 0.82, 0.55, 1)
        _NightBoost("Window light strength", Float) = 1.3
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _Moss, _Grime, _WindowGlow;
            float _Smooth, _GlassSmooth, _Ruin, _NightBoost;
        CBUFFER_END
        float _CityNight;            // 0 by day, 1 at night (set by City2303 from the sun)

        float Hash3(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
        float Noise3(float3 x)
        {
            float3 i = floor(x), f = frac(x); f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash3(i), Hash3(i + float3(1, 0, 0)), f.x), lerp(Hash3(i + float3(0, 1, 0)), Hash3(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(Hash3(i + float3(0, 0, 1)), Hash3(i + float3(1, 0, 1)), f.x), lerp(Hash3(i + float3(0, 1, 1)), Hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }
        float Fbm(float3 p) { return Noise3(p) * 0.55 + Noise3(p * 2.03 + 7.1) * 0.28 + Noise3(p * 4.1 + 3.3) * 0.17; }
        float Glass(half3 c) { return saturate((c.b - max(c.r, c.g * 0.85) - 0.06) * 6.0) * saturate((c.b - 0.45) * 4.0); }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct A { float4 pos : POSITION; float3 nrm : NORMAL; half4 col : COLOR; };
            struct V { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; float3 n : TEXCOORD1; half4 col : COLOR; float fog : TEXCOORD2; float oy : TEXCOORD3; };

            V vert(A i)
            {
                V o; o.ws = TransformObjectToWorld(i.pos.xyz); o.cs = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(i.nrm); o.col = i.col; o.fog = ComputeFogFactor(o.cs.z); o.oy = i.pos.y;
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float3 n = normalize(i.n);
                half3 c = i.col.rgb;
                float glass = Glass(c);
                half3 alb = SRGBToLinear(c);
                float smooth = lerp(_Smooth, _GlassSmooth, glass);
                float metal = glass * 0.1;
                half3 emit = 0;

                // a lived-in city: faint weathering so the big flat faces aren't plastic
                float w = Fbm(i.ws * float3(0.08, 0.02, 0.08));
                alb *= lerp(0.9, 1.04, w);

                // round 10: facade detail so the big faces read as buildings - on walls, a window grid on the glass
                // (dark mullions every 1.6 m, a slab band at each 3.4 m storey, panes catching the sky differently),
                // panel seams on the solid walls, shopfronts of dark glass along the street (0.4 - 4 m), and grime and
                // shade low down where the street is
                float wall = saturate((0.35 - abs(n.y)) * 6.0);
                float along = dot(i.ws.xz, normalize(float2(-n.z, n.x) + 1e-5));
                float fx = frac(along / 1.6), fy = frac(i.oy / 3.4);
                float mull = (1.0 - smoothstep(0.0, 0.05, fx) * (1.0 - smoothstep(0.95, 1.0, fx)));
                float slab = 1.0 - smoothstep(0.0, 0.03, fy) * (1.0 - smoothstep(0.86, 0.9, fy));
                float3 pc = floor(float3(along / 1.6, i.oy / 3.4, 0) + n * 0.5);
                float pane = Hash3(pc + 5.1);
                float hi = step(4.0, i.oy);
                // fade the fine lines out where a pixel covers more than ~0.3 m (no shimmer far away)
                float px = max(fwidth(along), fwidth(i.oy));
                float near = saturate(1.6 - px / 0.25);
                mull *= near; slab *= near;
                alb = lerp(alb, alb * lerp(0.75, 1.15, pane), glass * wall * hi * saturate(1.6 - px / 0.9));
                alb = lerp(alb, half3(0.05, 0.055, 0.065), saturate(max(mull, slab)) * glass * wall * hi * 0.85);
                float seam = 1.0 - smoothstep(0.0, 0.02, frac(i.oy / 3.4)) * (1.0 - smoothstep(0.0, 0.012, frac(along / 4.8)));
                alb *= lerp(1.0, 0.72, seam * wall * (1.0 - glass) * hi * near);
                float shop = wall * step(0.4, i.oy) * step(i.oy, 4.0) * step(0.25, (1.0 - glass));
                float sx = frac(along / 3.2);
                float shopFrame = 1.0 - smoothstep(0.0, 0.04, sx) * (1.0 - smoothstep(0.96, 1.0, sx));
                half3 shopCol = lerp(half3(0.03, 0.035, 0.04), half3(0.12, 0.12, 0.13), shopFrame);
                alb = lerp(alb, shopCol, shop * (1.0 - _Ruin * 0.5));
                smooth = lerp(smooth, 0.85, shop * (1.0 - shopFrame) * (1.0 - _Ruin));
                float shopLit = shop * (1.0 - shopFrame) * step(0.35, Hash3(floor(float3(along / 3.2, 0, 0) + n * 0.5) + 2.2)) * (1.0 - _Ruin);
                emit += lerp(half3(1.0, 0.72, 0.45), half3(0.75, 0.85, 1.0), Hash3(floor(float3(along / 3.2, 1, 0) + n * 0.5) + 9.1)) * shopLit * lerp(0.03, 0.55, _CityNight) * (0.6 + 0.4 * smoothstep(0.4, 2.6, i.oy));
                alb *= lerp(0.62, 1.0, saturate(i.oy / 7.0)) * lerp(1.0, 0.85, wall * (1.0 - glass) * Fbm(i.ws * float3(0.3, 0.06, 0.3)));

                // night: some windows lit, others dark (one random value per window cell on each glass face)
                // windows ~1.6 m wide, one per 3.4 m storey; the crowds down in the street don't light up
                float3 cell = floor(float3(i.ws.x / 1.6, i.oy / 3.4, i.ws.z / 1.6) + n * 0.5);
                float on = step(0.7, Hash3(cell + 11.3)) * glass * step(5.0, i.oy);
                emit += _WindowGlow.rgb * on * _CityNight * _NightBoost * (1.0 - _Ruin) * lerp(0.6, 1.2, Hash3(cell + 3.7));
                emit += alb * glass * _CityNight * 0.05 * (1.0 - _Ruin) * step(5.0, i.oy);

                if (_Ruin > 0.001)
                {
                    float big = Fbm(i.ws * 0.035);
                    float fine = Fbm(i.ws * float3(0.6, 0.15, 0.6));
                    // rain streaks running down the walls and soot
                    float streak = Noise3(float3(i.ws.x * 1.7 + i.ws.z * 1.7, i.ws.y * 0.05, 0)) * (1.0 - abs(n.y));
                    half3 old = lerp(alb * 0.55, _Grime.rgb, 0.45 + 0.25 * big);
                    old *= lerp(0.65, 1.0, fine) * lerp(1.0, 0.6, streak);
                    // the glass is dead and dark, much of it broken
                    old = lerp(old, half3(0.035, 0.04, 0.04) + 0.05 * fine, glass * 0.85);
                    // moss on everything that faces up, creepers climbing the walls from the ground (thinner higher up)
                    float up = saturate(n.y * 1.4 - 0.2);
                    float climb = saturate(1.0 - i.ws.y / (25.0 + 60.0 * big)) * (1.0 - up);
                    float moss = saturate((big * 0.8 + fine * 0.5 - 0.55) * 4.0) * saturate(up + climb * 1.2);
                    moss = max(moss, up * saturate((fine - 0.3) * 3.0));
                    old = lerp(old, _Moss.rgb * lerp(0.6, 1.2, fine), moss * 0.9);
                    alb = lerp(alb, old, _Ruin);
                    smooth = lerp(smooth, 0.06 + glass * 0.25, _Ruin);
                    metal *= 1.0 - _Ruin;
                }

                InputData d = (InputData)0;
                d.positionWS = i.ws; d.normalWS = n; d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.ws);
                d.shadowCoord = TransformWorldToShadowCoord(i.ws); d.fogCoord = i.fog;
                d.bakedGI = SampleSH(n); d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.cs); d.shadowMask = half4(1, 1, 1, 1);
                SurfaceData s = (SurfaceData)0;
                s.albedo = alb; s.metallic = metal; s.smoothness = smooth; s.occlusion = 1; s.emission = emit; s.alpha = 1; s.normalTS = half3(0, 0, 1);
                half4 col = UniversalFragmentPBR(d, s);
                col.rgb = MixFog(col.rgb, i.fog);
                return half4(col.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; };
            struct V { float4 cs : SV_POSITION; };
            V vert(A i)
            {
                V o; float3 ws = TransformObjectToWorld(i.pos.xyz); float3 nw = TransformObjectToWorldNormal(i.nrm);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 ld = normalize(_LightPosition - ws);
                #else
                    float3 ld = _LightDirection;
                #endif
                o.cs = TransformWorldToHClip(ApplyShadowBias(ws, nw, ld));
                #if UNITY_REVERSED_Z
                    o.cs.z = min(o.cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.cs.z = max(o.cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return o;
            }
            half4 frag(V i) : SV_Target { return 0; }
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
            struct A { float4 pos : POSITION; };
            struct V { float4 cs : SV_POSITION; };
            V vert(A i) { V o; o.cs = TransformObjectToHClip(i.pos.xyz); return o; }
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
            struct A { float4 pos : POSITION; float3 nrm : NORMAL; };
            struct V { float4 cs : SV_POSITION; float3 n : TEXCOORD0; };
            V vert(A i) { V o; o.cs = TransformObjectToHClip(i.pos.xyz); o.n = TransformObjectToWorldNormal(i.nrm); return o; }
            half4 frag(V i) : SV_Target { return half4(normalize(i.n), 0); }
            ENDHLSL
        }
    }
}
