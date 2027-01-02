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
            float4 _SunfallLight;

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

                col *= lerp(half3(1,1,1), half3(.23,.16,.32), _SunfallLight.w);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
