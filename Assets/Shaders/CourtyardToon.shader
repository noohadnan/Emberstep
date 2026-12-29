Shader "Emberstep/CourtyardToon"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.85, 0.85, 0.85, 1)
        _ShadowTint ("Shadow Tint", Color) = (0.28, 0.20, 0.36, 1)
        _RimColor ("Rim Color", Color) = (1.0, 0.90, 0.82, 1)
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.28
        _RimPower ("Rim Power", Range(1, 8)) = 3.5
        _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float  fogFactor   : TEXCOORD2;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _ShadowTint;
                half4 _RimColor;
                half  _RimStrength;
                half  _RimPower;
                half4 _EmissionColor;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = NormalizeNormalPerVertex(normInputs.normalWS);
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                float ndotl = dot(N, normalize(mainLight.direction));
                float litInput = ndotl * mainLight.shadowAttenuation;

                // Valorant-style crisp high-contrast 3-band stylized shading with clean rim highlight
                float bandMid = smoothstep(-0.04, 0.01, litInput);
                float bandHigh = smoothstep(0.42, 0.47, litInput);
                float toonFactor = bandMid * 0.58 + bandHigh * 0.42;

                // Cool vibrant indigo-plum shadow tint (never muddy gray)
                half3 shadowCol = _BaseColor.rgb * _ShadowTint.rgb;
                half3 litCol = _BaseColor.rgb * mainLight.color;
                half3 color = lerp(shadowCol, litCol, toonFactor);

                // Subtle sky/ground ambient bounce
                half3 ambient = SampleSH(N) * _BaseColor.rgb * 0.24;
                color += ambient;

                // Additional point lights (courtyard paper lanterns)
                #ifdef _ADDITIONAL_LIGHTS
                uint lightCount = GetAdditionalLightsCount();
                for (uint i = 0u; i < lightCount; ++i)
                {
                    Light addLight = GetAdditionalLight(i, IN.positionWS);
                    float addNdotL = saturate(dot(N, addLight.direction));
                    float addBand = smoothstep(0.06, 0.20, addNdotL * addLight.distanceAttenuation);
                    color += _BaseColor.rgb * addLight.color * addBand * 0.58;
                }
                #endif

                // Crisp Valorant-style stepped Fresnel rim highlight
                float fresnelRaw = pow(1.0 - saturate(dot(N, V)), _RimPower);
                float fresnelStep = smoothstep(0.32, 0.42, fresnelRaw);
                color += _RimColor.rgb * fresnelStep * _RimStrength * saturate(bandMid + 0.35);

                // Emissive accent (lanterns, glowing trim)
                color += _EmissionColor.rgb;

                color = MixFog(color, IN.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            float3 _LightDirection;

            Varyings ShadowPassVertex(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, normWS, _LightDirection));
                return OUT;
            }

            half4 ShadowPassFragment(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings DepthVert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 DepthFrag(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
