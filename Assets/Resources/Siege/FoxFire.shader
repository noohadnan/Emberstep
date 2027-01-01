Shader "Emberstep/FoxFire"
{
    // The fox-dragon's fire: beams, warnings on the ground, burning ground, shock rings, flames and the columns that show the way.
    Properties { _Kind ("0 beam, 1 warning, 2 burning ground, 3 ring, 4 flame, 5 column", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+10" "RenderPipeline" = "UniversalPipeline" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Offset -1, -1

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Kind;
                half4 _Core, _Edge;   // how the middle and the rim are coloured; brighter than 1 to glow
                float _Amount, _Fill, _Length;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 viewWS : TEXCOORD2; float seed : TEXCOORD3; };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float4x4 m = UNITY_MATRIX_M;
                float3 foot = float3(m._m03, m._m13, m._m23), at = TransformObjectToWorld(IN.positionOS.xyz);
                if (_Kind > 3.5 && _Kind < 4.5) // a flame is a card that turns to the camera
                {
                    float2 to = normalize(_WorldSpaceCameraPos.xz - foot.xz + 1e-4);
                    at = foot + float3(to.y, 0, -to.x) * IN.positionOS.x * m._m00 + float3(0, 1, 0) * (IN.positionOS.z + 0.5) * m._m11;
                }
                OUT.positionCS = TransformWorldToHClip(at);
                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewWS = _WorldSpaceCameraPos - at;
                OUT.seed = frac(foot.x * 0.37 + foot.z * 0.71) * 50.0;
                return OUT;
            }

            half4 Painted(half3 c, half a) { return half4(c * a, a); }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float2 p = IN.uv * 2.0 - 1.0;
                if (_Kind < 0.5 || _Kind > 4.5)
                {
                    float face = abs(dot(normalize(IN.normalWS), normalize(IN.viewWS)));
                    if (_Kind > 4.5)
                    {
                        half rise = 1.0 - IN.uv.y;
                        return Painted(_Edge.rgb, smoothstep(0.1, 1.0, face) * rise * rise * 0.55 * _Amount);
                    }
                    float along = IN.uv.y * _Length, around = IN.uv.x * 6.2832;
                    float n = Noise(float2(sin(around) * 1.6 + 3.0, along * 0.55 - t * 16.0)) * 0.6 + Noise(float2(cos(around) * 3.0 + 9.0, along * 1.4 - t * 27.0)) * 0.4;
                    float heat = face + (n - 0.5) * 0.55;
                    half edge = smoothstep(0.10, 0.18, heat), core = smoothstep(0.52, 0.60, heat);
                    return Painted(lerp(_Edge.rgb, _Core.rgb, core), edge * lerp(0.80, 1.0, core) * _Amount);
                }
                float r = length(p), a = atan2(p.y, p.x);
                if (_Kind < 1.5) // it fills as the blow comes nearer
                {
                    half rim = smoothstep(0.90, 0.92, r) * (1.0 - smoothstep(0.97, 0.99, r));
                    half fill = (1.0 - smoothstep(_Fill - 0.03, _Fill, r)) * 0.42;
                    half ticks = smoothstep(0.80, 0.82, r) * (1.0 - smoothstep(0.88, 0.90, r)) * step(0.55, frac(a * 1.9099 + t * 0.4)) * 0.7;
                    return Painted(_Edge.rgb, max(rim, max(fill, ticks)) * _Amount);
                }
                if (_Kind < 2.5)
                {
                    float n = Noise(p * 3.2 + IN.seed + float2(0, t * 0.9)) * 0.6 + Noise(p * 7.0 - IN.seed - float2(t * 1.3, 0)) * 0.4;
                    float heat = (1.0 - r) * 1.5 + (n - 0.5) * 0.9;
                    half edge = smoothstep(0.16, 0.22, heat), core = smoothstep(1.00, 1.10, heat * (0.75 + 0.5 * n));
                    return Painted(lerp(_Edge.rgb, _Core.rgb, core), edge * 0.85 * _Amount * (1.0 - smoothstep(0.92, 1.0, r)));
                }
                if (_Kind < 3.5)
                {
                    float n = Noise(float2(a * 4.0, t * 6.0));
                    half band = smoothstep(0.80 + 0.08 * n, 0.95, r) * (1.0 - smoothstep(0.97, 1.0, r));
                    return Painted(lerp(_Edge.rgb, _Core.rgb, smoothstep(0.55, 0.9, band)), band * _Amount);
                }
                // Flame: tongues side by side, torn at the edges
                float bend = (Noise(float2(IN.uv.y * 2.6 - t * 1.7, IN.seed)) - 0.5) * 0.55 * IN.uv.y, x = p.x + bend;
                float tongues = Noise(float2(x * 2.6 + IN.seed, t * 1.8)) * 0.65 + Noise(float2(x * 5.5 - IN.seed, t * 3.0)) * 0.35;
                float f = ((0.18 + 0.95 * tongues) * (1.0 - x * x) - IN.uv.y) * 1.15 + (Noise(float2(x * 5.0 + IN.seed, IN.uv.y * 4.5 - t * 3.8)) - 0.5) * 0.42 * (0.3 + IN.uv.y);
                f *= smoothstep(0.0, 0.10, IN.uv.y);
                return Painted(lerp(_Edge.rgb, _Core.rgb, smoothstep(0.50, 0.58, f)), smoothstep(0.04, 0.09, f) * 0.92 * _Amount);
            }
            ENDHLSL
        }
    }
}
