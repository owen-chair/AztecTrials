Shader "Aztec/Tunnel vertex-lit sandstone"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Temple stonework", 2D) = "white" {}
        [Toggle(_DIRECT_UV)] _DirectUV ("Use original mesh UVs", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local_vertex _DIRECT_UV
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;

            struct Attributes
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 light : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolators
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 irradiance : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Interpolators vert(Attributes input)
            {
                Interpolators output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_OUTPUT(Interpolators, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.position = UnityObjectToClipPos(input.position);
                output.uv = input.uv;
                // Retain the original mesh UVs. The carved wall strip occupies
                // the top of the smaller atlas, with worn stone beneath it.
                #ifndef _DIRECT_UV
                output.uv.y = input.uv.y < 0 ? -input.uv.y : input.uv.y >= .77
                    ? 2.0 * input.uv.y - 1.0 : .267 + 1.16 * abs(input.uv.y - .476);
                #endif
                output.irradiance = 2.0h * input.light.rgb * input.light.rgb;
                #ifdef UNITY_COLORSPACE_GAMMA
                    output.irradiance = LinearToGammaSpace(output.irradiance);
                #endif
                UNITY_TRANSFER_FOG(output, output.position);
                return output;
            }
            half4 frag(Interpolators input) : SV_Target
            {
                half4 colour = half4(tex2D(_MainTex, input.uv).rgb * input.irradiance, 1);
                UNITY_APPLY_FOG(input.fogCoord, colour);
                return colour;
            }
            ENDCG
        }
    }
    Fallback Off
}
