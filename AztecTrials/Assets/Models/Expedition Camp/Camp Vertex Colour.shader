Shader "Aztec/Camp Baked Vertex Colour"
{
    Properties
    {
        _MainTex ("Surface", 2D) = "white" {}
        _Gain ("LCD backlight", Float) = 1
        [Toggle(_CAMP_CUTOUT)] _Cutout ("Open weave", Float) = 0
        _Cutoff ("Weave alpha cutoff", Range(0,1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Cull [_Cull]
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local_fragment _CAMP_CUTOUT
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half _Gain;
            half _Cutoff;
            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct varyings
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 tint : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            varyings vert(appdata v)
            {
                varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(varyings, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.tint = v.color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.tint = GammaToLinearSpace(o.tint);
                #endif
                // Only LCD faces carry zero vertex alpha. Their white tint bypasses the baked tent lighting.
                o.tint *= lerp(_Gain, 1.0h, v.color.a);
                UNITY_TRANSFER_FOG(o,o.position);
                return o;
            }
            half4 frag(varyings i) : SV_Target
            {
                half4 surface = tex2D(_MainTex, i.uv);
                #ifdef _CAMP_CUTOUT
                    clip(surface.a - _Cutoff);
                #endif
                half4 result = half4(surface.rgb * i.tint, 1);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
}
