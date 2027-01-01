Shader "Emberstep/SwordMarkDecal"
{
    Properties
    {
        _MarkParams ("Mark Params (age, life, heavy, seed)", Vector) = (0, 12.5, 0, 1)
        _MarkStyle ("Mark Style (curve, widthScale, unused, unused)", Vector) = (0.12, 1, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-50"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SwordMarkDecal"
            Cull Front
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/GlobalSamplers.hlsl"

            TEXTURE2D_X_FLOAT(_SwordMarkDepthTex);
            float _Night;

            CBUFFER_START(UnityPerMaterial)
                float4 _MarkParams;
                float4 _MarkStyle;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 projDirWS   : TEXCOORD1;
            };

            float Hash11(float p)
            {
                p = frac(p * 0.1031);
                p *= p + 33.33;
                p *= p + p;
                return frac(p);
            }

            float Noise1D(float x, float seed)
            {
                float i = floor(x);
                float f = frac(x);
                float u = f * f * (3.0 - 2.0 * f);
                return lerp(Hash11(i + seed * 17.3), Hash11(i + 1.0 + seed * 17.3), u);
            }

            float CrackMask(float2 uv, float2 origin, float angle, float len, float width, float seed)
            {
                float s, c;
                sincos(angle, s, c);
                float2 d = uv - origin;
                float along = d.x * c + d.y * s;
                float across = -d.x * s + d.y * c;
                if (along < 0.0 || along > len) return 0.0;
                float t = along / max(len, 0.001);
                float jag = (Noise1D(t * 9.0, seed) - 0.5) * width * 1.4;
                float w = width * (1.0 - t * 0.85);
                return 1.0 - smoothstep(w * 0.45, w, abs(across + jag));
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 worldPos = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(worldPos);
                OUT.positionWS = worldPos;
                OUT.projDirWS = normalize(TransformObjectToWorldDir(float3(0.0, 0.0, 1.0)));
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                float rawDepth = SAMPLE_TEXTURE2D_X(_SwordMarkDepthTex, sampler_PointClamp, screenUV).r;

                #if UNITY_REVERSED_Z
                if (rawDepth <= 0.00001) discard;
                #else
                if (rawDepth >= 0.99999) discard;
                #endif

                // Reconstruct world position along the camera ray using LinearEyeDepth (safe across Metal/RT/GameView).
                float sceneEyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float3 rayWS = IN.positionWS - GetCameraPositionWS();
                // UNITY_MATRIX_V[2].xyz points backward from camera, so -UNITY_MATRIX_V[2].xyz is camera forward.
                float camForwardDot = max(dot(rayWS, -UNITY_MATRIX_V[2].xyz), 0.0001);
                float3 worldPos = GetCameraPositionWS() + rayWS * (sceneEyeDepth / camForwardDot);
                float3 localPos = TransformWorldToObject(worldPos);

                if (abs(localPos.x) > 0.5 || abs(localPos.y) > 0.5 || abs(localPos.z) > 0.5) discard;

                // Reject surfaces nearly perpendicular to the projection axis so cuts don't smear around corners.
                float3 surfNormal = normalize(cross(ddy(worldPos), ddx(worldPos)));
                float faceDot = abs(dot(surfNormal, IN.projDirWS));
                if (faceDot < 0.42) discard;

                float age = _MarkParams.x;
                float lifetime = max(_MarkParams.y, 0.01);
                float heavy = _MarkParams.z;
                float seed = _MarkParams.w;
                float curve = _MarkStyle.x;
                float widthScale = max(_MarkStyle.y, 0.2);

                float2 uv = localPos.xy * 2.0; // [-1, 1]
                float u = uv.x;
                float v = uv.y;

                // Slight curved sweep, sharper taper toward both ends.
                float bend = curve * (u * u - 0.30);
                float taper = pow(saturate(1.0 - abs(u) * 1.04), 0.70);
                float jag = (Noise1D(u * 14.0 + 3.0, seed) - 0.5) * 0.14;
                float roughEdge = (Noise1D(u * 31.0 + 9.0, seed + 5.1) - 0.5) * 0.09;

                float halfWidth = lerp(0.10, 0.155, heavy) * widthScale * taper;
                float dist = abs(v - bend - jag * 0.65);

                float core = 1.0 - smoothstep(halfWidth * 0.28, max(halfWidth * 0.85, 0.004), dist + roughEdge * 0.22);
                float splinterRim = (1.0 - smoothstep(halfWidth * 0.65, halfWidth * 1.95 + 0.035, dist + roughEdge * 0.65)) * (1.0 - core * 0.85);
                float outerChar = (1.0 - smoothstep(halfWidth * 1.1, halfWidth * 3.1 + 0.06, dist)) * 0.38;

                // Heavy cuts split short jagged cracks away from the main gash.
                float cracks = 0.0;
                if (heavy > 0.5)
                {
                    float c1 = CrackMask(uv, float2(-0.32, bend + 0.02), 0.55 + Hash11(seed + 1.1) * 0.35, 0.34, 0.032, seed + 2.0);
                    float c2 = CrackMask(uv, float2(0.08, bend - 0.02), -0.72 - Hash11(seed + 2.3) * 0.32, 0.38, 0.034, seed + 4.7);
                    float c3 = CrackMask(uv, float2(0.36, bend + 0.01), 0.68 + Hash11(seed + 3.7) * 0.25, 0.28, 0.028, seed + 6.9);
                    float c4 = CrackMask(uv, float2(-0.12, bend - 0.01), -2.35 + Hash11(seed + 4.9) * 0.35, 0.30, 0.028, seed + 8.3);
                    cracks = max(max(c1, c2), max(c3, c4));
                }

                float cutShape = saturate(max(core, cracks * 0.92));
                float alphaMask = saturate(max(max(cutShape, splinterRim * 0.95), outerChar));
                if (alphaMask < 0.02) discard;

                // Hot orange glow cools quickly into a dark cut; fade out near the end of its life.
                float coolDur = lerp(0.95, 1.30, heavy);
                float heat = pow(saturate(1.0 - age / coolDur), 1.65);
                float fadeOut = 1.0 - smoothstep(lifetime - 2.6, lifetime, age);
                float night = saturate(_Night);

                half3 dayCore = half3(0.045, 0.035, 0.032);
                half3 dayRim = half3(0.56, 0.44, 0.32);
                half3 charCol = half3(0.11, 0.08, 0.06);

                // At night, keep the cut readable with a cool moonlit splinter rim and a faint ember bed.
                half3 nightCore = half3(0.09, 0.045, 0.028);
                half3 nightRim = half3(0.68, 0.56, 0.44);
                half3 hotColor = lerp(half3(1.0, 0.28, 0.02), half3(1.0, 0.68, 0.16), saturate(core * 0.75 + heat * 0.25));

                half3 baseCore = lerp(dayCore, nightCore, night);
                half3 baseRim = lerp(dayRim, nightRim, night);

                half3 col = lerp(charCol, baseRim, saturate(splinterRim * 1.1));
                col = lerp(col, baseCore, cutShape);

                float emberLine = saturate(core * 1.2 + cracks * 0.7 + splinterRim * 0.35);
                float lingeringEmber = night * 0.32 * core;
                col = lerp(col, hotColor * 1.65, saturate(heat * emberLine));
                col += hotColor * (heat * 0.55 * core + lingeringEmber);

                float edgeSoft = smoothstep(0.42, 0.62, faceDot);
                float depthEdge = 1.0 - smoothstep(0.38, 0.5, abs(localPos.z));
                float alpha = alphaMask * fadeOut * edgeSoft * saturate(depthEdge * 1.4);

                // Smooth gash alpha — keep the cut crisp and readable at any camera distance.
                half4 colOut = half4(col, alpha);
                return colOut;
            }
            ENDHLSL
        }
    }
}
