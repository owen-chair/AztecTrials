Shader "Aztec/Thunder Painted Metal"
{
    Properties { _MainTex ("Colour atlas", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Back
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 2.0
            // Unity gates the per-instance SH arrays on this variant. Keep
            // independently probed trucks and wheels in the same instanced draw.
            #pragma multi_compile _ LIGHTPROBE_SH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; fixed4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output
            {
                float4 pos:SV_POSITION;
                float2 uv:TEXCOORD0;
                half4 ambient:TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input v)
            {
                Output o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(Output,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                half3 normal=UnityObjectToWorldNormal(v.normal);
                half3 viewDir=normalize(UnityWorldSpaceViewDir(world));
                half cavity=lerp(.42h,1.0h,v.color.r);
                half3 sky=max(.0h,ShadeSH9(half4(normal,1)));
                // Painted metal, rubber and outward-only glass share one texture sample.
                // The fill follows surface orientation even in rooms with uniform probes.
                half up=normal.y*.5h+.5h;
                half ndv=saturate(dot(normal,viewDir));
                half grazing=1-ndv;grazing*=grazing;
                // The broad sky response rolls across the pressed sheet and recessed glass.
                // It uses the existing vertex lighting and does not sample a reflection probe.
                half reflectedUp=saturate((2*normal.y*ndv-viewDir.y)*.68h+.32h);
                half skyLevel=saturate(dot(sky,half3(.22h,.68h,.10h))*1.8h);
                o.ambient.rgb=sky*cavity*(.84h+.26h*up)+half3(.045h,.050h,.054h)*(.35h+.65h*up)*cavity;
                o.ambient.a=v.color.g*skyLevel*cavity*
                    (grazing*(.026h+.067h*v.color.b)+reflectedUp*reflectedUp*(.050h+.054h*v.color.b));
                o.uv=v.uv;o.pos=UnityObjectToClipPos(v.vertex);UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            fixed4 frag(Output i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half3 colour=tex2D(_MainTex,i.uv).rgb*i.ambient.rgb;
                colour+=half3(.82h,.89h,1.0h)*i.ambient.a;
                fixed4 result=fixed4(colour,1);UNITY_APPLY_FOG(i.fogCoord,result);return result;
            }
            ENDCG
        }
    }
    Fallback Off
}
