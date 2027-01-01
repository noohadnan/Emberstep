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
        _RimTrueEdge ("Rim Only On Real Edges (moving cloth)", Range(0, 1)) = 0
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)

        [Header(Painterly)]
        _BandPaint ("Brushy Band Edge", Range(0, 1)) = 0
        _VertexTint ("Vertex Color Amount", Range(0, 1)) = 0
        _EmissionFromMap ("Emission Masked By Texture", Range(0, 1)) = 0

        _BandSoftness ("Band Softness", Range(0, 1)) = 0.55

        _BurnAway ("Burns (0 never, 1 plaster, more is faster)", Range(0, 2)) = 0

        [Header(Weathering)]
        [Toggle(_WEATHERED)] _Weathered ("Weathered", Float) = 0
        [NoScaleOffset] _BreakupMap ("Breakup (R blotch, G wear, B drips)", 2D) = "gray" {}
        _BreakupScale ("Breakup Scale", Float) = 0.33
        _GroundGrime ("Dirt Near Ground", Range(0, 1)) = 0
        _Drips ("Drips Below Ledges", Range(0, 1)) = 0
        _TopMoss ("Moss On Top Faces", Range(0, 1)) = 0
        _EdgeWear ("Edge Wear", Range(0, 1)) = 0
        _MossColor ("Moss Color", Color) = (0.44, 0.47, 0.27, 1)
        [NoScaleOffset] _LayerMap ("Second Layer", 2D) = "white" {}
        _LayerScale ("Layer Tiling", Float) = 1
        _LayerAmount ("Layer Coverage", Range(0, 1)) = 0
        _LayerVertex ("Layer Vertex Alpha Boost", Range(0, 1)) = 0

        [Header(Foliage and Cloth)]
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.45
        _Translucency ("Translucency", Range(0, 1)) = 0
        _WindStrength ("Wind Strength (vertex alpha masks)", Range(0, 0.5)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2

        // Set per renderer by HeroPose: x = height, y = depth, z = angle (radians), w = blend half-width.
        [HideInInspector] _JointA ("Elbow or Knee", Vector) = (0, 0, 0, 0.05)
        [HideInInspector] _JointB ("Wrist or Ankle", Vector) = (0, 0, 0, 0.03)
        [HideInInspector] _JointTwist ("Forearm Twist", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BreakupMap);
        TEXTURE2D(_LayerMap);
        SAMPLER(sampler_LayerMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadowTint;
            half4 _RimColor;
            half4 _EmissionColor;
            half4 _MossColor;
            half  _BandSoftness;
            half  _Weathered;
            float _BreakupScale;
            half  _GroundGrime;
            half  _Drips;
            half  _TopMoss;
            half  _EdgeWear;
            float _LayerScale;
            half  _LayerAmount;
            half  _LayerVertex;
            half  _RimStrength;
            half  _RimPower;
            half  _RimTrueEdge;
            half  _BandPaint;
            half  _VertexTint;
            half  _EmissionFromMap;
            half  _AlphaClip;
            half  _Cutoff;
            half  _Translucency;
            half  _WindStrength;
            half  _Cull;
            half  _BurnAway;
            float4 _JointA;
            float4 _JointB;
            float _JointTwist;
        CBUFFER_END

        // Set for the whole scene by NightSky and TownGlow. All zero by day, which leaves the painted daylight untouched.
        half _Night;
        float _NightLightsSpan;
        TEXTURE2D(_NightLights);
        SAMPLER(sampler_NightLights);

        // The burning town, set by TownRuin: a map of it from above. R how ruined and B how hot the thing standing at that spot is,
        // G soot on the ground around it, A the light its fire throws. Only materials with _BurnAway above zero can be ruined.
        half _RuinOn;
        TEXTURE2D(_TownRuin);
        SAMPLER(sampler_TownRuin);

        half4 RuinAt(float2 xz) { return SAMPLE_TEXTURE2D_LOD(_TownRuin, sampler_TownRuin, xz / 200.0 + 0.5, 0); }

        float Hash3(float3 p) { p = frac(p * 0.3183099 + 0.1); p *= 17.0; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }
        float Noise3(float3 p)
        {
            float3 i = floor(p), f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(lerp(Hash3(i), Hash3(i + float3(1, 0, 0)), f.x), lerp(Hash3(i + float3(0, 1, 0)), Hash3(i + float3(1, 1, 0)), f.x), f.y),
                        lerp(lerp(Hash3(i + float3(0, 0, 1)), Hash3(i + float3(1, 0, 1)), f.x), lerp(Hash3(i + float3(0, 1, 1)), Hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
        }

        // Lets a ruined building sag and fall in. Gives back x = how ruined, y = how hot, for the whole object.
        half2 Collapse(inout float3 positionWS)
        {
            if (_RuinOn < 0.5 || _BurnAway <= 0.0) return 0;
            half4 here = RuinAt(UNITY_MATRIX_M._m03_m23);
            half ruin = max(here.r, here.g * 0.9);
            float fall = smoothstep(0.55, 1.0, here.r), up = max(0.0, positionWS.y - 1.1);
            if (fall > 0.0 && up > 0.0)
            {
                float a = Noise3(float3(positionWS.x * 0.24, 3.7, positionWS.z * 0.24)), b = Noise3(float3(positionWS.z * 0.2, 9.1, positionWS.x * 0.2));
                positionWS.y -= up * fall * (0.26 + 0.44 * a);
                positionWS.xz += (float2(a, b) - 0.5) * up * fall * 0.34;
            }
            return half2(ruin, here.b);
        }

        // Cuts away what the fire has eaten. Gives back how far this point is from the edge of a hole.
        half BurnThrough(float3 was, half ruin)
        {
            float n = Noise3(was * 0.85) * 0.62 + Noise3(was * 2.7) * 0.27 + Noise3(was * 8.0) * 0.11;
            half eaten = smoothstep(0.12, 1.0, ruin) * 0.62 * _BurnAway * lerp(0.35, 1.0, saturate((was.y - 0.2) / 4.0));
            clip(n - eaten);
            return n - eaten;
        }

        float2 Turn(float2 v, float angle) { float s, c; sincos(angle, s, c); return float2(c * v.x + s * v.y, c * v.y - s * v.x); }

        // Bends a limb that hangs down -Y at two joints. HeroPose.cs mirrors this maths, so keep them in step.
        void BendLimb(inout float3 p, inout float3 n)
        {
            if (_JointA.z == 0.0 && _JointB.z == 0.0 && _JointTwist == 0.0) return;
            float a = smoothstep(0.0, 1.0, saturate((_JointA.x + _JointA.w - p.y) / (2.0 * _JointA.w)));
            float b = smoothstep(0.0, 1.0, saturate((_JointB.x + _JointB.w - p.y) / (2.0 * _JointB.w)));
            float t = saturate((_JointA.x - p.y) / max(_JointA.x - _JointB.x, 1e-4));
            p.yz = _JointB.xy + Turn(p.yz - _JointB.xy, _JointB.z * b);
            n.yz = Turn(n.yz, _JointB.z * b);
            float axis = lerp(_JointA.y, _JointB.y, t);
            float2 q = Turn(float2(p.x, p.z - axis), _JointTwist * t);
            p.xz = float2(q.x, q.y + axis);
            n.xz = Turn(n.xz, _JointTwist * t);
            p.yz = _JointA.xy + Turn(p.yz - _JointA.xy, _JointA.z * a);
            n.yz = Turn(n.yz, _JointA.z * a);
        }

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
            #pragma shader_feature_local_fragment _WEATHERED
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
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
                float2 uvRaw       : TEXCOORD3;
                half4  color       : COLOR;
                float3 unburnt     : TEXCOORD4; // where this was before the house fell in
                half2  ruin        : TEXCOORD5;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                BendLimb(IN.positionOS.xyz, IN.normalOS);
                float3 positionWS = ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.a);
                OUT.unburnt = positionWS;
                OUT.ruin = Collapse(positionWS);
                OUT.positionHCS = TransformWorldToHClip(positionWS);
                OUT.positionWS = positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uvFog = float3(TRANSFORM_TEX(IN.uv, _BaseMap), ComputeFogFactor(OUT.positionHCS.z));
                OUT.uvRaw = IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            #ifdef _WEATHERED
            // One set of ageing rules for the whole environment: this is what ties unrelated props together.
            half3 Weather(half3 albedo, half3 tint, Varyings IN, float3 N)
            {
                half3 fine = SAMPLE_TEXTURE2D(_BreakupMap, sampler_LayerMap, IN.uvRaw * _BreakupScale).rgb;
                half big = SAMPLE_TEXTURE2D(_BreakupMap, sampler_LayerMap, IN.positionWS.xz * 0.055 + IN.positionWS.y * 0.041).r;
                half blotch = fine.r * 0.55 + big * 0.45;

                // Second material showing through (brick under plaster, turf over paving) with a small lip.
                if (_LayerAmount > 0.001)
                {
                    half k = blotch + IN.color.a * _LayerVertex - (1.0 - _LayerAmount);
                    half3 layer = SAMPLE_TEXTURE2D(_LayerMap, sampler_LayerMap, IN.uvRaw * _LayerScale).rgb * tint;
                    k += (Luminance(layer) - 0.3) * 0.12;
                    k += clamp(0.27 - Luminance(albedo), -0.05, 0.14) * _LayerVertex; // turf takes hold in the dark joints first
                    albedo *= 1.0 - 0.28 * smoothstep(-0.05, 0.0, k) * (1.0 - smoothstep(0.0, 0.025, k));
                    albedo = lerp(albedo, layer, smoothstep(0.0, 0.025, k));
                }

                albedo *= lerp(0.90, 1.06, big);

                // Rounded edges rub back to a paler tone.
                half curvature = length(fwidth(N)) / max(length(fwidth(IN.positionWS)), 1e-5);
                half worn = smoothstep(9.0, 24.0, curvature) * smoothstep(0.25, 0.6, fine.g) * _EdgeWear;
                albedo = lerp(albedo, albedo * 1.25 + 0.07, worn);

                // Rain drips start under ledges, where the vertex shade is darkest.
                half ledge = saturate((1.0 - IN.color.g) * 1.8);
                albedo *= 1.0 - _Drips * 0.42 * ledge * smoothstep(0.42, 0.72, fine.b);

                // Splashed dirt and damp climbing from the ground.
                half low = saturate(1.0 - IN.positionWS.y / 0.95) * (1.0 - 0.7 * saturate(N.y));
                half dirt = smoothstep(0.42, 0.78, low * 0.75 + blotch * 0.42) * _GroundGrime;
                albedo = lerp(albedo, albedo * half3(0.60, 0.56, 0.42), dirt);

                half moss = smoothstep(0.45, 0.8, N.y) * smoothstep(1.0 - _TopMoss, 1.0 - _TopMoss + 0.08, blotch);
                return lerp(albedo, _MossColor.rgb * (0.75 + 0.5 * fine.g), moss * 0.85);
            }
            #endif

            half4 frag(Varyings IN) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uvFog.xy);
                #ifdef _ALPHATEST_ON
                clip(tex.a * _BaseColor.a - _Cutoff);
                #endif
                half burnEdge = 1.0;
                if (IN.ruin.x > 0.01) burnEdge = BurnThrough(IN.unburnt, IN.ruin.x);

                half3 tint = _BaseColor.rgb * lerp(half3(1, 1, 1), IN.color.rgb, _VertexTint);
                half3 albedo = tex.rgb * tint;

                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                #ifdef _WEATHERED
                albedo = Weather(albedo, tint, IN, N);
                #endif

                half4 around = 0;
                if (_RuinOn > 0.5)
                {
                    around = RuinAt(IN.positionWS.xz);
                    if (_BurnAway > 0.0)
                    {
                        half soot = around.g * (1.0 - smoothstep(0.4, 3.5, IN.positionWS.y)) * (0.55 + 0.45 * Noise3(IN.positionWS * 1.1));
                        half charred = saturate(max(IN.ruin.x * (0.55 + 0.75 * (1.0 - smoothstep(0.0, 0.32, burnEdge))), soot * 0.85));
                        albedo = lerp(albedo, albedo * half3(0.13, 0.11, 0.115) + 0.006, charred);
                    }
                }

                Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));

                // The texture's own values push the band edge around, so it breaks up like a brush stroke.
                half paint = (sqrt(Luminance(tex.rgb)) - 0.7) * _BandPaint;
                half ndotl = dot(N, mainLight.direction) + paint;

                // Three painted bands; softness blends them the way a brush would without losing the steps.
                half soft = _BandSoftness * 0.16;
                half bandMid = smoothstep(-0.04 - soft, 0.01 + soft, ndotl);
                half bandHigh = smoothstep(0.42 - soft * 1.4, 0.47 + soft * 1.4, ndotl);
                bandMid = max(bandMid, _Translucency);
                half shadow = smoothstep(0.12, 0.88, mainLight.shadowAttenuation);
                half toonFactor = (bandMid * 0.58 + bandHigh * 0.42) * shadow;

                // Contact shading, tinted warm so corners look painted rather than dirty.
                half ao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(IN.positionHCS)).indirectAmbientOcclusion;
                half3 contact = lerp(half3(0.42, 0.36, 0.36), half3(1, 1, 1), ao);

                half3 shadowCol = albedo * _ShadowTint.rgb * contact * (1.0 - 0.95 * _Night);
                half3 litCol = albedo * mainLight.color * lerp(contact, half3(1, 1, 1), 0.35);
                half3 color = lerp(shadowCol, litCol, toonFactor);

                // Sky/ground ambient bounce
                color += SampleSH(N) * albedo * 0.24 * contact;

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

                // At night the houses light the streets: pools near the ground, fading out below the roofs
                if (_Night > 0.001)
                {
                    half3 spill = SAMPLE_TEXTURE2D_LOD(_NightLights, sampler_NightLights, IN.positionWS.xz / _NightLightsSpan + 0.5, 0).rgb * (1.0 - 0.9 * around.g); // no lamps burn in a ruin
                    half height = 1.0 - smoothstep(1.6, 5.2, IN.positionWS.y);
                    color += albedo * spill * contact * (height * (0.72 + 0.28 * abs(N.y)) * _Night);
                }

                if (around.a > 0.004)
                {
                    half flicker = 0.84 + 0.10 * sin(_Time.y * 11.0 + IN.positionWS.x * 0.35) + 0.06 * sin(_Time.y * 23.0 + IN.positionWS.z * 0.5);
                    color += albedo * half3(1.0, 0.36, 0.09) * contact * (around.a * flicker * (1.0 - smoothstep(3.0, 12.0, IN.positionWS.y)) * lerp(0.25, 1.5, _Night));
                }

                half fresnel = smoothstep(0.32, 0.42, pow(1.0 - saturate(dot(N, V)), _RimPower));
                // Folded cloth can carry a normal that points away from the eye in the middle of a face: that is no edge
                half facing = abs(dot(normalize(cross(ddx(IN.positionWS), ddy(IN.positionWS))), V));
                fresnel *= 1.0 - _RimTrueEdge * smoothstep(0.30, 0.50, facing);
                color += _RimColor.rgb * fresnel * _RimStrength * saturate(bandMid * shadow + 0.35) * (1.0 - 0.75 * _Night);

                color += _EmissionColor.rgb * lerp(half3(1, 1, 1), tex.rgb * tex.rgb, _EmissionFromMap) * (1.0 + 2.2 * _Night * _EmissionFromMap) * (1.0 - smoothstep(0.10, 0.30, IN.ruin.x)); // windows and lanterns burn brighter
                if (IN.ruin.y > 0.01)
                {
                    half hot = IN.ruin.y * IN.ruin.y;
                    half lick = 0.7 + 0.3 * sin(_Time.y * 6.0 + IN.unburnt.x * 2.0 + IN.unburnt.y * 3.0);
                    color += half3(3.2, 0.75, 0.10) * (hot * lick * (1.0 - smoothstep(0.0, 0.055, burnEdge)));
                    color += half3(0.55, 0.10, 0.01) * (hot * (1.0 - smoothstep(0.03, 0.22, burnEdge)));
                }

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
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 unburnt : TEXCOORD1; half ruin : TEXCOORD2; };

            float3 _LightDirection;

            Varyings ShadowPassVertex(Attributes IN)
            {
                Varyings OUT;
                BendLimb(IN.positionOS.xyz, IN.normalOS);
                float3 posWS = ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.a);
                OUT.unburnt = posWS;
                OUT.ruin = Collapse(posWS).x;
                float3 normWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(posWS, normWS, _LightDirection)));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 ShadowPassFragment(Varyings IN) : SV_Target { ClipFoliage(IN.uv); if (IN.ruin > 0.01) BurnThrough(IN.unburnt, IN.ruin); return 0; }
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
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 unburnt : TEXCOORD1; half ruin : TEXCOORD2; };

            Varyings DepthVert(Attributes IN)
            {
                Varyings OUT;
                float3 unused = 0;
                BendLimb(IN.positionOS.xyz, unused);
                float3 posWS = ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.a);
                OUT.unburnt = posWS;
                OUT.ruin = Collapse(posWS).x;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 DepthFrag(Varyings IN) : SV_Target { ClipFoliage(IN.uv); if (IN.ruin > 0.01) BurnThrough(IN.unburnt, IN.ruin); return 0; }
            ENDHLSL
        }
    }
}
