// The atmosphere seen from space, drawn on a shell around the planet (unit sphere mesh, planet radius = _Inner).
// For each view ray it finds how close the ray passes to the planet: the glow is brightest just above the ground
// at the limb and fades smoothly to nothing at the top of the shell (no hard edge). Blue by day, orange at the
// terminator, and a bright ring when the sun is behind the planet.
Shader "Wanderer/PlanetAir"
{
    Properties
    {
        _Color("Day colour", Color) = (0.35, 0.6, 1, 1)
        _Sunset("Sunset colour", Color) = (1, 0.45, 0.2, 1)
        _Intensity("Intensity", Float) = 1.6
        _Inner("Planet radius / shell radius", Float) = 0.93
        _Falloff("Height falloff (fraction of the shell)", Float) = 0.22
        _Disk("Haze over the disk", Float) = 0.1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Pass
        {
            Name "Air"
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
            half4 _Color; half4 _Sunset; float _Intensity; float _Inner; float _Falloff; float _Disk;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posOS : TEXCOORD0; };
            Varyings vert(Attributes i)
            {
                Varyings o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.posOS = i.positionOS.xyz; return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float3 cam = TransformWorldToObject(_WorldSpaceCameraPos);
                float3 d = normalize(i.posOS - cam);
                float tc = -dot(cam, d);
                float3 closest = cam + d * tc;
                float b = length(closest);
                float H = _Falloff * (1 - _Inner);
                float g; float3 n;
                if (b >= _Inner)
                {
                    g = 0.6 * exp(-(b - _Inner) / H) * saturate((1 - b) / (1 - _Inner) * 4);     // limb glow, zero at the shell top
                    n = closest / max(b, 1e-4);
                }
                else
                {
                    float k = b / _Inner;
                    g = lerp(_Disk, 0.6, pow(k, 12));                                      // thin haze over the face, thicker at the edge
                    n = normalize(cam + d * (tc - sqrt(_Inner * _Inner - b * b)));       // the ground point under the ray
                }
                Light L = GetMainLight();
                float3 l = normalize(TransformWorldToObjectDir(L.direction));
                float ndl = dot(n, l);
                float day = smoothstep(-0.22, 0.12, ndl);
                float3 c = lerp(_Sunset.rgb, _Color.rgb, smoothstep(-0.12, 0.16, ndl));
                if (b < _Inner) { c = _Color.rgb; day = smoothstep(0.0, 0.3, ndl); }          // over the face: plain day haze, no sunset band
                float behind = pow(saturate(dot(d, l)), 10) * 0.8 * saturate(ndl + 0.35) * step(_Inner, b);   // backlit ring
                return half4(c * L.color * g * (day + behind) * _Intensity, 1);
            }
            ENDHLSL
        }
    }
}
