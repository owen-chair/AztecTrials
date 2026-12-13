Shader "VRChat/Mobile/Standard Lite Custom Door Spill"
{
    Properties
    {
        _MainTex ("Albedo (RGB)", 2D) = "white" {}
        _Color ("Color", Color) = (1,1,1,1)
        [NoScaleOffset] _RoomLight ("Baked doorway light", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            sampler2D _MainTex, _RoomLight;
            float4 _MainTex_ST;
            half4 _Color;
            float4 _UdonTempleDoorPlaneOrigin, _UdonTempleDoorPlaneNormal;

            struct Input {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float2 room : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output {
                float4 pos : SV_POSITION;
                float4 uv : TEXCOORD0;
                float reveal : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Output,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv.xy = TRANSFORM_TEX(v.uv, _MainTex);
                // Same chart packing as AztecDoorLightBake. Preserve the FBX
                // and give the sunlit floor the largest part of the small map.
                float2 uv = v.room;
                o.uv.zw = uv.y < .8 ? uv * float2(1,.48) :
                    (uv.x < .217 ? (uv-float2(.022,.809))*3.36 + float2(.015,.393)
                                 : (uv-float2(.228,.809))*1.78 + float2(.655,.393));
                float3 p = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.reveal = -dot(p - _UdonTempleDoorPlaneOrigin.xyz, _UdonTempleDoorPlaneNormal.xyz)
                    * _UdonTempleDoorPlaneNormal.w;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                half3 light = tex2D(_RoomLight,i.uv.zw).rgb;
                light = light * light * smoothstep(-1.0,1.0,i.reveal);
                #ifdef UNITY_COLORSPACE_GAMMA
                    light = LinearToGammaSpace(light);
                #endif
                half4 result = half4(tex2D(_MainTex,i.uv.xy).rgb * _Color.rgb * light,1);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
}
