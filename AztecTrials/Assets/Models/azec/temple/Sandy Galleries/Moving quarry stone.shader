Shader "Aztec/Moving quarry stone"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Quarried sandstone", 2D) = "gray" {}
        [HideInInspector] _Rest ("Resting pivot", Vector) = (0,0,0,0)
        [HideInInspector] _Projection ("Stroke direction / length", Vector) = (0,0,0,0)
        [HideInInspector] _Ambient ("Passage shadow", Vector) = (.016,.014,.0115,0)
        [HideInInspector] _Torch ("Torchlight", Vector) = (.80,.535,.31,0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Rest, _Projection;
            half4 _Ambient, _Torch;
            struct Attributes
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                half2 start : TEXCOORD1;
                half2 lights12 : TEXCOORD2;
                half2 lights34 : TEXCOORD3;
                fixed4 stone : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 uv : TEXCOORD0;
                half3 light : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 pivot=mul(unity_ObjectToWorld,float4(0,0,0,1)).xyz;
                half phase=4.0h*saturate(dot(pivot-_Rest.xyz,_Projection.xyz));
                half4 samples=half4(v.lights12,v.lights34);
                half4 changes=samples-half4(v.start.y,samples.xyz);
                half energy=v.start.y+dot(changes,saturate(phase-half4(0,1,2,3)));
                o.light=sqrt(_Ambient.rgb*v.stone.r+_Torch.rgb*max(0,energy))*(v.stone.g*(1.79h/.83h));
                o.uv=float3(v.uv,v.start.x*.5h);
                o.position=UnityObjectToClipPos(v.position);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // Plain sandstone and its distant carved seal share a single sampler and draw.
                const float2 scale=float2(.4921875,.984375);
                float2 uv=float2(i.uv.z+.00390625,.0078125)+frac(i.uv.xy)*scale;
                half3 grain=tex2Dgrad(_MainTex,uv,ddx(i.uv.xy)*scale,ddy(i.uv.xy)*scale).rgb;
                half3 color=saturate(i.light*grain);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color=GammaToLinearSpace(color);
                #endif
                return half4(color,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
