Shader "Emberstep/Sunfall"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+5" }
        Pass
        {
            Cull Off
            ZWrite Off
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Vertex { float4 pos : POSITION; float4 uv : TEXCOORD0; };
            struct Varying { float4 pos : SV_POSITION; float4 uv : TEXCOORD0; };
            Varying vert(Vertex v)
            {
                Varying o;
                o.pos = TransformObjectToHClip(v.pos.xyz);
                o.uv = v.uv;
                return o;
            }

            float hash(float2 p)
            {
                float3 v = frac(p.xyx * float3(.1031,.1030,.0973));
                v += dot(v, v.yzx + 33.33);
                return frac((v.x + v.y) * v.z);
            }

            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1,0)), f.x),
                            lerp(hash(i + float2(0,1)), hash(i+1), f.x), f.y);
            }

            half4 frag(Varying i) : SV_Target
            {
                float4 uv = i.uv;
                float alpha = saturate(uv.z);
                // Cool crust with winding, pulsing hot seams on the actual burn footprint.
                if (uv.w < -2.5)
                {
                    float r = saturate(uv.y*.5+.5);
                    float2 p = float2(uv.x,r*6);
                    float ash = noise(p*3.7)+noise(p*14)*.39;
                    float channel = abs(noise(p*1.7 + ash*.55)-.5);
                    float lava = 1-smoothstep(.015,.107,channel);
                    float flare = .5+.5*cos(r*12-_Time.y*11.42);
                    float a = alpha*(1-smoothstep(.8,1,r+.12*(ash-.61)));
                    half3 c = half3(.072,.022,.021)*ash+half3(1.22,.14,.008)*lava*(.32+.68*flare);
                    return half4(c*a,a);
                }
                // Narrow incandescent seam inside the flame, with an antialiased edge.
                if (uv.w < -1.5)
                {
                    float d = abs(uv.y);
                    float edge = max(.03, fwidth(d));
                    float core = 1 - smoothstep(.25 - edge, .25 + edge, d);
                    float halo = saturate(1 - d);
                    return half4((half3(1.55,.23,.01)*halo + half3(2.4,2,.94)*core) * alpha, core*alpha);
                }
                // Sparks have hard gold tips with soft, trailing halos.
                if (uv.w < 0)
                {
                    float r = abs(uv.y) + abs(uv.x * 2 - 1);
                    float core = 1 - smoothstep(.16,.39,r);
                    float halo = saturate(1 - r);
                    return half4((half3(1.25,.12,.006)*halo + half3(1.6,1.35,.24)*core) * alpha, core*alpha);
                }

                float t = _Time.y;
                float2 p = float2(uv.x - t * 3.8, uv.y * 2.8 + uv.w);
                float n = noise(p * .82);
                float detail = noise(p * float2(2.6,1.8) + n*2.6 - t*1.8);
                float flicker = noise(p * float2(6,3.9) + detail*1.7);
                float across = uv.y + (n-.5)*.30;
                float d = abs(across);
                float fire = .56 - d + (detail-.5)*.53 + (n-.5)*.42 + (flicker-.5)*.20;
                fire -= .42 * (1-alpha);
                float edge = max(.013, fwidth(fire)*.72);
                float mask = smoothstep(-edge,edge,fire);
                // Cel bands from dark carmine to a white-hot seam. Only the outer glow adds light.
                half3 color = lerp(half3(.58,.008,.002),half3(1.38,.056,.001),smoothstep(.026,.075,fire));
                color = lerp(color, half3(1.8,.35,.004), smoothstep(.16,.20,fire));
                color = lerp(color, half3(2.0,1.03,.06), smoothstep(.31,.36,fire));
                color = lerp(color, half3(2.3,1.9,.77), smoothstep(.48,.53,fire));
                float glow = pow(saturate(1-d),2);
                return half4((color * mask + half3(.68,.075,.002)*glow) * alpha, mask*alpha);
            }
            ENDHLSL
        }
    }
}
