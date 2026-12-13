Shader "Aztec/Truck Sight"
{
    Properties
    {
        _Color ("Stroke color", Color) = (.40,.91,.11,1)
    }
    SubShader
    {
        Tags { "Queue"="Overlay+1000" "RenderType"="Opaque" "IgnoreProjector"="True" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Blend Off
            Cull Off
            CGPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct Vertex
            {
                float4 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 position : SV_POSITION;
                half strokeSide : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            fixed4 _Color;
            Varyings vert(Vertex input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                // Each of the four quads runs along local X or Y. Keep its length and
                // open centre, but give the narrow dimension a readable stereo footprint.
                bool vertical = abs(input.position.y) > abs(input.position.x);
                output.strokeSide = sign(vertical ? input.position.x : input.position.y);
                input.position.xy *= vertical ? float2(2.8, 1) : float2(1, 2.8);
                output.position = UnityObjectToClipPos(input.position);
                return output;
            }
            fixed4 frag(Varyings input) : SV_Target
            {
                fixed shade = 1.0 - 0.88 * step(0.68, abs(input.strokeSide));
                return fixed4(_Color.rgb * shade, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}

