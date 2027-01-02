Shader "Emberstep/ElementVeil"
{
    Properties { _WriteDepth ("Write Depth", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+7" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite [_WriteDepth]
            Blend One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Vertex { float4 position : POSITION; float4 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varying { float4 pos : SV_POSITION; float4 uv : TEXCOORD0; float4 color : COLOR; float3 world : TEXCOORD1; };
            Varying vert(Vertex v)
            {
                Varying o;
                o.world = TransformObjectToWorld(v.position.xyz);
                o.pos = TransformWorldToHClip(o.world);
                o.uv = v.uv;
                o.color = v.color;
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
                float2 cell = floor(p), f = frac(p);
                f = f*f*(3-2*f);
                return lerp(lerp(hash(cell),hash(cell+float2(1,0)),f.x),
                    lerp(hash(cell+float2(0,1)),hash(cell+1),f.x),f.y);
            }
            half4 frag(Varying i) : SV_Target
            {
                float d = abs(i.uv.y), mode = i.uv.z, opacity = saturate(i.color.a);
                float t = _Time.y;
                if (mode < .5)
                {
                    // Energy rolls off rapidly outside the ionised core, with a wider coloured halo.
                    float pixel = max(.015, min(.35, fwidth(d)));
                    float core = 1-smoothstep(.036, .063+pixel, d);
                    float glow = exp2(-d*6.8) * (1-d);
                    return half4((i.color.rgb * glow * 1.8 + half3(1.6,1.8,2.0) * core)*opacity, core*opacity);
                }
                if (mode > 5.5)
                {
                    float cloud = noise(i.uv.xy*3 + i.uv.w - t*.9);
                    float a = saturate(1.15-d+cloud*.6-i.uv.x)*opacity*(1-d*d);
                    return half4(float3(.43,.36,.27)*(.56+.77*cloud)*a,a);
                }
                if (mode > 4.5)
                {
                    // Cool sediment, chips on the exposed edges and a darker underside.
                    float3 n = normalize(cross(ddx(i.world), ddy(i.world)));
                    float2 plane = float2(i.world.x + i.world.z*.63, i.world.y*2.3 + i.world.z*.28);
                    float grain = noise(plane*3+i.uv.w) + noise(plane*14)*.38 + noise(plane*42)*.19;
                    float light = .32 + .68 * saturate(dot(n,normalize(float3(-.55,.88,.31))));
                    float bevel = smoothstep(.90,1,d)*.18 + smoothstep(.94,1,i.uv.x)*.22;
                    float3 col = i.color.rgb * (.52+grain*.57) * (light+bevel);
                    return half4(col*opacity, opacity);
                }
                if (mode > 3.5)
                {
                    float3 n = normalize(cross(ddx(i.world), ddy(i.world)));
                    float3 view = normalize(_WorldSpaceCameraPos - i.world);
                    float rim = pow(1-saturate(abs(dot(view,n))), 2);
                    float shine = pow(abs(dot(n,normalize(view+float3(.45,.84,-.29)))), 21);
                    float frost = noise(i.uv.xy*float2(6,2)+i.uv.w);
                    float seam = smoothstep(.88,1,d) + smoothstep(.82,1,i.uv.x);
                    float3 ice = lerp(float3(.014,.14,.36),float3(.20,.89,1.24),
                        saturate(.13+.28*n.y+.54*i.uv.x+frost*.27+rim));
                    ice += float3(.68,.92,1.02) * (seam*.57 + shine*1.55 + .13*frost);
                    return half4(ice*opacity,opacity);
                }
                if (mode > 2.5)
                {
                    float2 stone = float2(i.uv.y*.45+i.uv.w*8, i.uv.x*4);
                    float grain = noise(stone*3.4) + noise(stone*15)*.29;
                    float strata = stone.y + noise(stone*1.35)*.26 + .13*grain;
                    float fault = abs(frac(strata)-.5);
                    float3 rock = i.color.rgb*(.51+.58*grain+.19*frac(strata));
                    rock *= .46+.54*smoothstep(.012,.060,fault);
                    float seam = pow(saturate(d),19)*.09;
                    float vein = max(0,1-fault*43)*smoothstep(.53,.86,noise(stone*.57));
                    return half4((rock+float3(.99,.39,.042)*(seam+vein))*opacity,opacity);
                }
                float2 p = float2(i.uv.x-t*3.7, i.uv.y*3+i.uv.w);
                float large = noise(p*.82);
                float lines = noise(p*float2(2,4)+large*3-t*1.9);
                float grain = noise(p*float2(5,8)+lines*2);
                if (mode < 1.5)
                {
                    float ripple = abs(i.uv.y+.18*(large-.5));
                    float foam = smoothstep(.68,.89,ripple+lines*.32+grain*.09);
                    float sheen = smoothstep(.83,.98,lines+.12*grain);
                    float a = (.62+.36*foam)*opacity*(1-smoothstep(.79,1,ripple));
                    float3 col = lerp(float3(.008,.085,.36),float3(.01,.77,1.25),saturate(.26+large*.75+i.uv.y*.26));
                    col = lerp(col,float3(.82,1.28,1.55),saturate(foam+sheen));
                    return half4(col*a,a);
                }
                float heat = .73-d+(large-.5)*.50+(lines-.5)*.47+(grain-.5)*.18;
                float a = smoothstep(-.12,.14,heat)*opacity;
                float3 col = lerp(float3(.37,.005,.001),float3(1.72,.13,.005),smoothstep(0,.36,heat));
                col = lerp(col,float3(2.2,1.14,.14),smoothstep(.35,.69,heat));
                col = lerp(col,float3(2.45,2.05,1.1),smoothstep(.71,.91,heat));
                return half4(col*a+float3(.3,.041,.002)*opacity*(1-d),a);
            }
            ENDHLSL
        }
    }
}
