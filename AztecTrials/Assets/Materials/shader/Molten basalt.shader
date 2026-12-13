Shader "Aztec/Molten basalt"
{
    Properties
    {
        [NoScaleOffset] _Basalt ("Folded basalt, heat and fissures", 2D) = "gray" {}
        [NoScaleOffset] _Current ("Current XZ, attached crust and bank distance", 2D) = "black" {}
        [NoScaleOffset] _StreamChart ("Stream coordinates", 2D) = "black" {}
        [HideInInspector] _Field ("World XZ origin and inverse extent", Vector) = (0,0,1,1)
        [HideInInspector] _ChartSize ("Stream chart extent in metres", Vector) = (1,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _Basalt;
            sampler2D_half _Current;
            sampler2D_float _StreamChart;
            float4 _Field, _ChartSize;

            struct Vertex
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Pixel
            {
                float4 position : SV_POSITION;
                float2 field : TEXCOORD0;
                UNITY_FOG_COORDS(1)
                float2 crustUV : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Pixel vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Pixel, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = UnityObjectToClipPos(v.vertex);
                float2 ground = mul(unity_ObjectToWorld, v.vertex).xz - _Field.xy;
                o.field = ground * _Field.zw;
                o.crustUV = float2(dot(ground,float2(.064,.036)),dot(ground,float2(-.041,.079)));
                UNITY_TRANSFER_FOG(o, o.position);
                return o;
            }
            float2 chart(float2 uv)
            {
                // Linear decoding commutes with bilinear filtering at byte boundaries.
                float4 data = tex2D(_StreamChart, uv);
                return (data.rb * (256.0 / 257.0) + data.ga * (1.0 / 257.0)) * _ChartSize.xy;
            }
            half3 radiance(half heat, half grain, half edge)
            {
                half3 c = lerp(half3(.060,.062,.076), half3(.34,.327,.35), saturate(grain));
                c *= .86h + .14h * edge;
                c = lerp(c, half3(.41,.106,.043), smoothstep(.095h,.34h,heat));
                c = lerp(c, half3(.93,.276,.043), smoothstep(.22h,.60h,heat));
                c = lerp(c, half3(1,.51,.075), smoothstep(.52h,.83h,heat));
                c = lerp(c, half3(1,.73,.23), smoothstep(.82h,1.27h,heat));
                return c * (1 - .049h * (1-grain) * smoothstep(.48h,1.12h,heat));
            }
            half2 surface(half4 skin, half4 broad, half speed, half margin, half openChannel)
            {
                half lane = smoothstep(.22h,.78h,broad.r + .49h*broad.a + .15h*speed) * margin * (.44h+.56h*speed);
                half heat = skin.r * (.40h + .58h*margin + .18h*speed);
                heat += (1-.68h*heat) * lane * (.44h + .34h*skin.a + .18h*skin.g);
                // Widen the hot shoulders of existing folds, leaving coherent rafts of solid basalt.
                half shoulder = smoothstep(.10h,.49h,skin.a + .38h*skin.r + .24h*broad.a);
                heat += openChannel * (1-.75h*heat) * shoulder * .34h;
                return half2(heat,skin.g);
            }
            half2 bankFolds(float2 fieldUV, float2 velocity, half speed, half margin, out float2 metres)
            {
                float phase = frac(_Time.y / 3.8);
                float stagger = frac(phase + .5);
                half weight = 1 - abs(2 * phase - 1);
                float2 travel = 3.8 * .83 * velocity * _Field.zw;
                float2 a = chart(fieldUV - (phase - .5) * travel);
                float2 b = chart(fieldUV - (stagger - .5) * travel);
                metres = lerp(b, a, weight);
                float2 tile = float2(1.0/22.0, 1.0/24.0);
                float2 drift = float2(frac(_Time.y / 74.0),0);
                half4 broad = tex2D(_Basalt, metres * tile * float2(.32,.42) + float2(.17,.48));
                float2 bend = .12 * sin(metres.yx * float2(.084,.094) + metres.xy * float2(.017,-.047))
                            + (broad.a - .24) * float2(.28,-.16);
                half4 skin = lerp(tex2D(_Basalt, b * tile + bend - drift), tex2D(_Basalt, a * tile + bend - drift), weight);
                return surface(skin,broad,speed,margin,0);
            }
            half2 channelFolds(float2 metres, half speed, half margin)
            {
                // U increases toward the outlet on both branches of the baked stream chart.
                // Carry the folds AND their broad heat pattern downstream on different periods.
                const float foldLength = 39.0;
                const float foldPeriod = 27.5;
                float2 broadUV = metres / float2(97.0,55.0) + float2(.17,.48);
                broadUV.x -= frac(_Time.y / 91.0);
                half4 broad = tex2D(_Basalt,broadUV);
                float2 waveNumber = float2(.019,.085);
                float2 wavePhase = 6.2831853 * frac(_Time.y * (foldLength / foldPeriod / 6.2831853) * waveNumber);
                float2 bend = .115 * sin(metres.x * waveNumber + metres.y * float2(.081,-.047) - wavePhase)
                            + (broad.a - .24) * float2(.28,-.16);
                float2 uv = metres / float2(foldLength,24.0) + bend;
                uv.x -= frac(_Time.y / foldPeriod);
                return surface(tex2D(_Basalt,uv),broad,speed,margin,1);
            }
            half4 frag(Pixel i) : SV_Target
            {
                float4 field = tex2D(_Current,i.field);
                float2 velocity = (field.rg * 255.0 - 128.0) / 127.0;
                half speed = saturate(length(velocity)), shore = field.a;
                half attached = field.b;
                half margin = smoothstep(.018h,.69h,shore);
                // Shore encodes 0–14 metres. Keep the original treatment within 3 m
                // of a bank and in arrested pools; crossfade across the moving margin.
                half channel = smoothstep(.22h,.48h,shore) * smoothstep(.13h,.25h,speed);
                float2 metres;
                half2 folds = 0;
                UNITY_BRANCH if (channel < 1)
                    folds = bankFolds(i.field,velocity,speed,margin,metres);
                else
                    metres = chart(i.field);
                UNITY_BRANCH if (channel > 0)
                    folds = lerp(folds,channelFolds(metres,speed,margin),channel);
                // Only sample the stationary skin at sheltered banks. Take gradients
                // outside the branch to keep the same mip at the mask boundary.
                float2 dx = ddx(i.crustUV), dy = ddy(i.crustUV);
                UNITY_BRANCH if (attached > 0.h)
                {
                    half4 still = tex2Dgrad(_Basalt,i.crustUV,dx,dy);
                    folds = lerp(folds, half2(still.r * (.34h+.28h*shore),still.g), attached);
                    half plates = smoothstep(.38h,.88h,attached) * smoothstep(.18h,.49h,still.a);
                    half fissure = smoothstep(.035h,.61h,still.b);
                    folds.x = lerp(folds.x, fissure * (.54h+.36h*still.a), plates);
                }
                half3 color = radiance(folds.x, folds.y, shore);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                half4 result = half4(color,1);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
    Fallback Off
}
