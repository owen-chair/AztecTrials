Shader "Buggy Pyramid/Sand rail finish"
{
    Properties { _MainTex ("Workshop atlas (RGB) and polish (A)", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ LIGHTPROBE_SH
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings {
                float4 pos:SV_POSITION; float2 uv:TEXCOORD0;
                half3 probe:TEXCOORD1; half glint:TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Input v)
            {
                Varyings o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(Varyings,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv;
                half3 n=UnityObjectToWorldNormal(v.normal);
                half3 eye=normalize(WorldSpaceViewDir(v.vertex));
                // Most of the temple is lit by bounced torchlight in baked probes.
                // Split its diffuse colour from the broader bounce reflected by polished metal.
                half3 average=max(half3(unity_SHAr.w,unity_SHAg.w,unity_SHAb.w),0);
                half3 directional=max(ShadeSH9(half4(n,1)),0);
                half strength=max(max(average.r,average.g),average.b);
                half hemi=.56h+.44h*n.y;
                half gain=max(1.h,rsqrt(max(.055h,strength)))*v.color.r;
                o.probe=(.73h*directional+.27h*average+strength*(.26h+.60h*hemi))*gain;
                // Broad reflected fill on the controls. Interpolate it across each
                // bevel so the two eyes only need the shared finish atlas per pixel.
                half facing=dot(n,eye);
                half reflectedY=2.h*facing*n.y-eye.y;
                half dome=saturate(.5h+.5h*reflectedY);
                half band=saturate(1.h-abs(reflectedY-.24h));
                band*=band;band*=band;band*=band;
                half grazing=1.h-saturate(facing);
                o.glint=strength*gain*(.14h+.72h*band+.40h*dome*dome)*(.19h+.80h*grazing*grazing);
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                half4 finish=tex2D(_MainTex,i.uv);
                return half4(finish.rgb*i.probe+finish.a*finish.a*i.glint,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
