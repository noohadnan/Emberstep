Shader "Emberstep/CourtyardToon"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.85, 0.85, 0.85, 1)
        [HideInInspector] _Fracture ("Impact position and damage", Vector) = (0,0,0,0)
        [HideInInspector] _Inward ("Impact direction", Vector) = (0,0,0,0)
        [MainTexture] _BaseMap ("Painted Texture", 2D) = "white" {}
        _ShadowTint ("Shadow Tint", Color) = (0.28, 0.20, 0.36, 1)
        _RimColor ("Rim Color", Color) = (1.0, 0.90, 0.82, 1)
        _SteelGlint ("Polished Steel", Range(0, 1)) = 0
        _RimStrength ("Rim Strength", Range(0, 1)) = 0.28
        _RimPower ("Rim Power", Range(1, 8)) = 3.5
        _RimTrueEdge ("Rim Only On Real Edges (moving cloth)", Range(0, 1)) = 0
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)

        [Header(Painterly)]
        _BandPaint ("Brushy Band Edge", Range(0, 1)) = 0
        _VertexTint ("Vertex Color Amount", Range(0, 1)) = 0
        _EmissionFromMap ("Emission Masked By Texture", Range(0, 1)) = 0

        _BandSoftness ("Band Softness", Range(0, 1)) = 0.55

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
            half  _SteelGlint;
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
            float4 _JointA;
            float4 _JointB;
            float _JointTwist;
            float4 _Fracture;
            float4 _Inward;
        CBUFFER_END

        // XYZ is the current centre of the flame. W is zero outside Sunfall.
        float4 _SunfallLight;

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
            // Localized buckling. All passes share this deformation, including depth and shadows.
            if (_Fracture.w > 0)
            {
                float3 delta = positionWS - _Fracture.xyz;
                float dent = saturate(1 - length(delta.xz) / (2.6 + 2.1 * _Fracture.w));
                float height = saturate(positionWS.y * .52);
                float load = dent * height * _Fracture.w;
                positionWS += _Inward.xyz * (.78 * load);
                positionWS.y -= load * (.42 + saturate(delta.y * .34) * 1.7);
            }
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
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                BendLimb(IN.positionOS.xyz, IN.normalOS);
                float3 positionWS = ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.a);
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

                half3 tint = _BaseColor.rgb * lerp(half3(1, 1, 1), IN.color.rgb, _VertexTint);
                half3 albedo = tex.rgb * tint;

                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                #ifdef _WEATHERED
                albedo = Weather(albedo, tint, IN, N);
                #endif

                if (_Fracture.w > 0)
                {
                    // Split plaster radiates from the collision point, with a chipped, dark centre.
                    float3 delta = IN.positionWS - _Fracture.xyz;
                    float2 plane = float2(dot(delta.xz,float2(_Inward.z,-_Inward.x)),delta.y);
                    float grit = SAMPLE_TEXTURE2D(_BreakupMap,sampler_BaseMap,plane*.49).r;
                    float r = length(delta) + (grit-.5)*.48;
                    float radius = 1.36 + 2.17 * _Fracture.w;
                    float a = atan2(plane.y,plane.x+.0001);
                    float vein = abs(sin(6*a + .86*sin(3*a) + .58*sin(7*r) + 2.1*grit));
                    float edge = 1-smoothstep(.023,.13,vein*max(.48,r));
                    float patch = 1-smoothstep(radius*.21,radius*.57,r+.28*sin(5*a));
                    float mask = 1-smoothstep(radius*.49,radius,r);
                    albedo *= 1 - mask * (.39+.24*grit);
                    albedo = lerp(albedo,half3(.098,.054,.039)*(.47+grit),patch);
                    albedo *= 1 - .94 * edge * mask;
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

                half3 shadowCol = albedo * _ShadowTint.rgb * contact;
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

                // Filter thin ink rims over the pixel footprint to reduce shimmer during fast turns.
                half edge = pow(1.0 - saturate(dot(N, V)), _RimPower);
                half aa = clamp(fwidth(edge) * 0.5, 0.05, 0.2);
                half fresnel = smoothstep(0.37 - aa, 0.37 + aa, edge);
                // Folded cloth can carry a normal that points away from the eye in the middle of a face: that is no edge
                half facing = abs(dot(normalize(cross(ddx(IN.positionWS), ddy(IN.positionWS))), V));
                fresnel *= 1.0 - _RimTrueEdge * smoothstep(0.30, 0.50, facing);
                color += _RimColor.rgb * fresnel * _RimStrength * saturate(bandMid * shadow + 0.35);

                // A narrow reflected sky band crosses polished faces as the wrist rolls.
                if (_SteelGlint > 0.0)
                {
                    float3 reflected = reflect(-V, N);
                    half stripe = abs(dot(reflected, float3(0.38, 0.89, -0.25)) - 0.52);
                    half width = min(0.07, fwidth(stripe));
                    half glint = 1.0 - smoothstep(0.025, 0.09 + width, stripe);
                    color += _SteelGlint * (0.45 + 0.55 * shadow) * glint * half3(0.85, 0.94, 1.0);
                }

                color += _EmissionColor.rgb * lerp(half3(1, 1, 1), tex.rgb * tex.rgb, _EmissionFromMap);

                color = MixFog(color, IN.uvFog.z);
                if (_SunfallLight.w > 0.001)
                {
                    float3 offset = _SunfallLight.xyz - IN.positionWS;
                    float d2 = dot(offset, offset);
                    float facingFire = saturate(dot(N, offset * rsqrt(d2 + 0.01)) * 0.75 + 0.25);
                    half amount = _SunfallLight.w;
                    color *= lerp(half3(1,1,1), half3(.32,.21,.34), amount);
                    half falloff = saturate(1 - d2 * .025) / (1 + .55 * d2);
                    color += (albedo * 1.6 + .14) * half3(2.6,.55,.055) * amount * falloff * facingFire;
                    color += half3(1,.25,.015) * amount * falloff * pow(1-saturate(dot(N,V)),3) * 1.5;
                }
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
                BendLimb(IN.positionOS.xyz, IN.normalOS);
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
                float3 unused = 0;
                BendLimb(IN.positionOS.xyz, unused);
                OUT.positionCS = TransformWorldToHClip(ApplyWind(TransformObjectToWorld(IN.positionOS.xyz), IN.color.a));
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 DepthFrag(Varyings IN) : SV_Target { ClipFoliage(IN.uv); return 0; }
            ENDHLSL
        }
    }
}
