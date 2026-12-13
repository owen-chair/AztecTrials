Shader "Aztec/Lava cave stone"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Basalt surfaces", 2DArray) = "" {}
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma require 2darray
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            UNITY_DECLARE_TEX2DARRAY(_MainTex);

            struct RockVertex
            {
                float4 position : POSITION;
                float3 uv : TEXCOORD0;
                fixed4 light : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct RockPixel
            {
                float4 position : SV_POSITION;
                float3 uv : TEXCOORD0;
                half3 irradiance : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            RockPixel vert(RockVertex v)
            {
                RockPixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(RockPixel,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position=UnityObjectToClipPos(v.position);
                o.uv=v.uv;
                // Alpha stores the exposure multiplier for this vertex. Decode before
                // interpolation so a hot underside can meet a dark top on the same mesh.
                half range=2.0h+6.0h*(1.0h-v.light.a);
                o.irradiance=v.light.rgb*v.light.rgb*range;
                #ifdef UNITY_COLORSPACE_GAMMA
                    o.irradiance=LinearToGammaSpace(o.irradiance);
                #endif
                UNITY_TRANSFER_FOG(o,o.position);
                return o;
            }
            half4 frag(RockPixel i) : SV_Target
            {
                half4 col=half4(UNITY_SAMPLE_TEX2DARRAY(_MainTex,i.uv).rgb*i.irradiance,1);
                UNITY_APPLY_FOG(i.fogCoord,col);
                return col;
            }
            ENDCG
        }
    }
    Fallback Off
}

