Shader "Aztec/Vertex Baked Stone"
{
    Properties
    {
        _MainTex ("Surface", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [Toggle(_OCCLUSIONMAP)] _UseAO ("Surface AO", Float) = 0
        [NoScaleOffset] _OcclusionMap ("Occlusion (G)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion strength", Range(0,1)) = 1
        [HDR] _EmissionColor ("Self illumination", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #include "UnityCG.cginc"
            sampler2D _MainTex, _OcclusionMap;
            float4 _MainTex_ST;
            half4 _Color, _EmissionColor;
            half _OcclusionStrength;

            struct Input {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 baked : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 light : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Output,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = UnityObjectToClipPos(v.position);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                // Decode before interpolation. The square root encoding keeps
                // dark transitions in the shaft smooth with one Color32 per vertex.
                half3 light = v.baked.rgb * v.baked.rgb * 3.0h;
                #ifdef UNITY_COLORSPACE_GAMMA
                    light = LinearToGammaSpace(light);
                #endif
                o.light = light * _Color.rgb;
                UNITY_TRANSFER_FOG(o,o.position);
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                half3 rgb = tex2D(_MainTex,i.uv).rgb * i.light;
                #ifdef _OCCLUSIONMAP
                    rgb *= lerp(1.0h,tex2D(_OcclusionMap,i.uv).g,_OcclusionStrength);
                #endif
                half4 result = half4(rgb + _EmissionColor.rgb,1);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
}
