Shader "Emberstep/SiegeFire"
{
    // Painted flames and smoke for burning houses. Each is one upright card that turns to the camera; the shapes are drawn here.
    Properties { _Smoke ("Smoke instead of flame", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Smoke;
            CBUFFER_END
            half _Night;

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 seedHeatFog : TEXCOORD1; };

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), f.x), f.y);
            }

            // The matrix holds the foot of the card, its width (x), height (y) and how strongly it burns (z)
            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                float4x4 m = UNITY_MATRIX_M;
                float3 foot = float3(m._m03, m._m13, m._m23);
                float2 to = normalize(_WorldSpaceCameraPos.xz - foot.xz + 1e-4);
                float3 at = foot + float3(to.y, 0, -to.x) * IN.positionOS.x * m._m00 + float3(0, 1, 0) * IN.positionOS.y * m._m11;
                at.xz += float2(0.22, 0.10) * _Smoke * IN.positionOS.y * m._m11; // the wind carries it one way
                OUT.positionCS = TransformWorldToHClip(at);
                OUT.uv = IN.uv;
                OUT.seedHeatFog = float3(frac(foot.x * 0.37 + foot.z * 0.71) * 50.0, m._m22, ComputeFogFactor(OUT.positionCS.z));
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float seed = IN.seedHeatFog.x, strength = IN.seedHeatFog.y, t = _Time.y, x = uv.x * 2.0 - 1.0;
                if (_Smoke > 0.5)
                {
                    float drift = (Noise(float2(uv.y * 2.2 - t * 0.12, seed)) - 0.5) * 0.7 * uv.y;
                    x += drift;
                    float2 p = float2((uv.x + drift * 0.5) * 3.2 + seed, uv.y * 4.6 - t * 0.20);
                    float n = Noise(p) * 0.55 + Noise(p * 2.1 + 7.0) * 0.30 + Noise(p * 4.3) * 0.15;
                    float body = 1.0 - smoothstep(0.02 + 0.10 * uv.y, 0.30 + 0.55 * uv.y, abs(x));
                    half a = smoothstep(0.24, 0.42, n * body) * smoothstep(0.0, 0.16, uv.y) * (1.0 - smoothstep(0.35, 1.0, uv.y)) * 0.80 * strength;
                    half3 c = lerp(half3(0.20, 0.18, 0.20), half3(0.030, 0.026, 0.036), _Night) * (0.75 + 0.6 * smoothstep(0.45, 0.65, n));
                    c += half3(0.75, 0.20, 0.03) * (1.0 - smoothstep(0.0, 0.32, uv.y)) * lerp(0.10, 0.55, _Night) * strength; // lit from below
                    return half4(MixFog(c, IN.seedHeatFog.z) * a, a);
                }
                // Several tongues side by side, each leaping to its own height, torn at the edges
                float bend = (Noise(float2(uv.y * 2.6 - t * 1.7, seed)) - 0.5) * 0.55 * uv.y;
                float at = x + bend;
                float tongues = Noise(float2(at * 2.6 + seed, t * 1.5)) * 0.65 + Noise(float2(at * 5.5 - seed, t * 2.6)) * 0.35;
                float top = (0.18 + 0.95 * tongues) * (1.0 - at * at);
                float torn = Noise(float2(at * 5.0 + seed, uv.y * 4.5 - t * 3.4)) - 0.5;
                float f = (top - uv.y) * 1.15 + torn * 0.42 * (0.3 + uv.y);
                f *= smoothstep(0.0, 0.10, uv.y);
                half edge = smoothstep(0.04, 0.09, f), mid = smoothstep(0.17, 0.23, f), core = smoothstep(0.36, 0.43, f);
                half3 c = lerp(lerp(half3(1.5, 0.22, 0.03), half3(2.6, 0.85, 0.12), mid), half3(3.2, 2.2, 0.75), core);
                // Sparks above the tip
                float2 cell = float2(uv.x * 9.0, uv.y * 12.0 - t * 5.0), id = floor(cell);
                half spark = step(0.965, Hash(id + seed)) * (1.0 - smoothstep(0.06, 0.16, length(frac(cell) - 0.5))) * (1.0 - uv.y) * smoothstep(0.25, 0.5, uv.y);
                half a = edge * 0.92 * strength;
                return half4(c * a + half3(3.0, 1.1, 0.2) * spark * strength, a);
            }
            ENDHLSL
        }
    }
}
