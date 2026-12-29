Shader "Emberstep/CourtyardToon"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.85, 0.85, 0.85, 1)
        [MainTexture] _BaseMap ("Painted Texture", 2D) = "white" {}
        _ShadowTint ("Shadow Tint", Color) = (0.28, 0.20, 0.36, 1)
        _RimColor ("Rim Color", Color) = (1.0, 0.90, 0.82, 1)
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.28
        _RimPower ("Rim Power", Range(1, 8)) = 3.5
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)

        [Header(Painterly)]
        _BandPaint ("Brushy Band Edge", Range(0, 1)) = 0
        _VertexTint ("Vertex Color Amount", Range(0, 1)) = 0
        _EmissionFromMap ("Emission Masked By Texture", Range(0, 1)) = 0

        [Header(Foliage and Cloth)]
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.45
        _Translucency ("Translucency", Range(0, 1)) = 0
        _WindStrength ("Wind Strength (vertex alpha masks)", Range(0, 0.5)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadowTint;
            half4 _RimColor;
            half4 _EmissionColor;
            half  _RimStrength;
            half  _RimPower;
            half  _BandPaint;
            half  _VertexTint;
            half  _EmissionFromMap;
            half  _AlphaClip;
            half  _Cutoff;
            half  _Translucency;
            half  _WindStrength;
            half  _Cull;
        CBUFFER_END

        // Shared by every pass so shadows and depth sway with the visible surface.
        float3 ApplyWind(float3 positionWS, half mask)
        {
            float phase = dot(positionWS, float3(0.55, 0.35, 0.45));
            float gust = sin(_Time.y * 0.9 + phase * 0.35) * 0.6 + 0.4;
            float3 sway = float3(sin(_Time.y * 1.7 + phase), 0.35 * sin(_Time.y * 2.3 + phase * 1.6), cos(_Time.y * 1.4 + phase * 1.2));
            return positionWS + sway * gust * _WindStrength * mask;
        }

        void ClipFoliage(float2 uv)
        {
            #ifdef _ALPHATEST_ON
            clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a * _BaseColor.a - _Cutoff);
            #endif
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float3 uvFog       : TEXCOORD2;
                half4  color       : COLOR;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 positionWS = ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.a);
                OUT.positionHCS = TransformWorldToHClip(positionWS);
                OUT.positionWS = positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uvFog = float3(TRANSFORM_TEX(IN.uv, _BaseMap), ComputeFogFactor(OUT.positionHCS.z));
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uvFog.xy);
                #ifdef _ALPHATEST_ON
                clip(tex.a * _BaseColor.a - _Cutoff);
                #endif

                half3 albedo = tex.rgb * _BaseColor.rgb * lerp(half3(1, 1, 1), IN.color.rgb, _VertexTint);

                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));

                // The texture's own values push the band edge around, so it breaks up like a brush stroke.
                half paint = (sqrt(Luminance(tex.rgb)) - 0.7) * _BandPaint;
                half ndotl = dot(N, mainLight.direction) + paint;

                // Three crisp bands; cast shadows get a single clean edge.
                half bandMid = smoothstep(-0.04, 0.01, ndotl);
                half bandHigh = smoothstep(0.42, 0.47, ndotl);
                bandMid = max(bandMid, _Translucency);
                half shadow = smoothstep(0.30, 0.62, mainLight.shadowAttenuation);
                half toonFactor = (bandMid * 0.58 + bandHigh * 0.42) * shadow;

                half3 shadowCol = albedo * _ShadowTint.rgb;
                half3 litCol = albedo * mainLight.color;
                half3 color = lerp(shadowCol, litCol, toonFactor);

                // Sky/ground ambient bounce
                color += SampleSH(N) * albedo * 0.24;

                // Lanterns: two stepped pools of light instead of one hard disc
                #ifdef _ADDITIONAL_LIGHTS
                uint lightCount = GetAdditionalLightsCount();
                for (uint i = 0u; i < lightCount; ++i)
                {
                    Light addLight = GetAdditionalLight(i, IN.positionWS);
                    half a = saturate(dot(N, addLight.direction) * 0.7 + 0.3) * addLight.distanceAttenuation + paint * 0.05;
                    half pool = smoothstep(0.03, 0.09, a) * 0.35 + smoothstep(0.14, 0.24, a) * 0.65;
                    color += albedo * addLight.color * pool * 0.3;
                }
                #endif

                half fresnel = smoothstep(0.32, 0.42, pow(1.0 - saturate(dot(N, V)), _RimPower));
                color += _RimColor.rgb * fresnel * _RimStrength * saturate(bandMid * shadow + 0.35);

                color += _EmissionColor.rgb * lerp(half3(1, 1, 1), tex.rgb * tex.rgb, _EmissionFromMap);

                color = MixFog(color, IN.uvFog.z);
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
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            float3 _LightDirection;

            Varyings ShadowPassVertex(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.a);
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(posWS, normWS, _LightDirection)));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 ShadowPassFragment(Varyings IN) : SV_Target { ClipFoliage(IN.uv); return 0; }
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
            #pragma shader_feature_local_fragment _ALPHATEST_ON

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings DepthVert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformWorldToHClip(ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.a));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 DepthFrag(Varyings IN) : SV_Target { ClipFoliage(IN.uv); return 0; }
            ENDHLSL
        }
    }
}
