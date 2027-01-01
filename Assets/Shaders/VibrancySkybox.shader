Shader "Emberstep/VibrancySkybox"
{
    Properties
    {
        _ZenithColor ("Zenith Color", Color) = (0.55, 0.57, 0.86, 1)
        _MidSkyColor ("Mid Sky Color", Color) = (0.72, 0.69, 0.93, 1)
        _HorizonColor ("Horizon Color", Color) = (0.95, 0.83, 0.91, 1)
        _GroundColor ("Ground Bounce", Color) = (0.24, 0.18, 0.31, 1)
        _SunColor ("Sun Glow Color", Color) = (1.0, 0.94, 0.88, 1)
        _SunDir ("Sun Direction", Vector) = (0.45, 0.58, 0.68, 0)
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _MidSkyColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half4 _SunColor;
                float4 _SunDir;
            CBUFFER_END

            // Set for the whole scene by NightSky; zero by day
            half _Night;
            float4 _MoonDir;

            float3 Hash3(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }

            // One layer of stars: a point somewhere in some of the cells the sky passes through
            half3 Stars(float3 d, float scale, float share, float size)
            {
                float3 p = d * scale, cell = floor(p), h = Hash3(cell + 71.0);
                if (h.x > share) return 0;
                float3 at = normalize(cell + 0.25 + 0.5 * Hash3(cell + 13.0));
                float away = length(d - at) * scale, soft = max(size, fwidth(p.x) + fwidth(p.y) + fwidth(p.z));
                half twinkle = 0.75 + 0.25 * sin(_Time.y * (1.0 + 2.0 * h.y) + h.z * 40.0);
                half3 tone = lerp(half3(0.70, 0.80, 1.0), half3(1.0, 0.88, 0.72), h.z);
                return tone * (smoothstep(soft, 0.0, away) * twinkle * (0.35 + 0.65 * h.y));
            }

            half3 Moon(float3 d, half3 sky)
            {
                float3 m = normalize(_MoonDir.xyz), right = normalize(cross(float3(0, 1, 0), m)), up = cross(m, right);
                float2 q = float2(dot(d, right), dot(d, up)) / 0.062;
                float r = dot(d, m) > 0.0 ? length(q) : 9.0;
                half disc = 1.0 - smoothstep(0.96, 1.0, r);
                // Painted seas, darker than the bright ground around them
                half seas = smoothstep(0.42, 0.34, length(q - float2(-0.28, 0.26))) + smoothstep(0.30, 0.22, length(q - float2(0.22, 0.40)))
                          + smoothstep(0.34, 0.25, length(q - float2(0.30, -0.12))) + smoothstep(0.20, 0.13, length(q - float2(-0.22, -0.42)));
                half3 face = half3(0.98, 0.95, 0.86) * (1.0 - 0.20 * saturate(seas)) * (1.0 - 0.16 * r * r);
                half halo = exp(-max(r - 1.0, 0.0) * 0.9) * 0.16 + exp(-max(r - 1.0, 0.0) * 0.22) * 0.05;
                return lerp(sky + half3(0.55, 0.66, 1.0) * halo, face, disc);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dir = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 d = normalize(IN.dir);
                float y = d.y;

                half3 col;
                if (y >= 0.0)
                {
                    float t1 = smoothstep(0.0, 0.28, y);
                    float t2 = smoothstep(0.24, 0.78, y);
                    col = lerp(_HorizonColor.rgb, _MidSkyColor.rgb, t1);
                    col = lerp(col, _ZenithColor.rgb, t2);
                }
                else
                {
                    col = lerp(_HorizonColor.rgb, _GroundColor.rgb, smoothstep(0.0, -0.25, y));
                }

                // Soft warm sunlit bloom disc
                float sunDot = saturate(dot(d, normalize(_SunDir.xyz)));
                col += _SunColor.rgb * pow(sunDot, 24.0) * 0.35;
                col += _SunColor.rgb * smoothstep(0.996, 0.999, sunDot) * 0.45;

                if (_Night > 0.001)
                {
                    half high = smoothstep(0.02, 0.22, y) * smoothstep(0.55, 1.0, _Night);
                    half3 stars = Stars(d, 38.0, 0.028, 0.085) * 1.5 + Stars(d, 80.0, 0.045, 0.13) * 0.8 + Stars(d, 150.0, 0.05, 0.20) * 0.35;
                    col = lerp(col, Moon(d, col + stars * high), smoothstep(0.55, 1.0, _Night));
                }

                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
