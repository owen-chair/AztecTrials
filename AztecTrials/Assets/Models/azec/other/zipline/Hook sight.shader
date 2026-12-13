Shader "Aztec/Zipline Hook Sight"
{
    Properties { _Color ("Sight green", Color) = (.64,.96,.22,1) }
    SubShader
    {
        Tags { "Queue"="Overlay+990" "RenderType"="Opaque" "IgnoreProjector"="True" "DisableBatching"="True" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off Blend Off
            CGPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct Vertex { float4 position:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varying { float4 position:SV_POSITION; half across:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            fixed4 _Color;
            Varying vert(Vertex v)
            {
                Varying o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Varying,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 eye=UnityObjectToViewPos(float3(0,0,0));
                float depth=max(0,-eye.z);
                float radius=min(max(.63,depth*.032),depth*.073);
                eye.xy+=v.position.xy*radius;
                o.position=mul(UNITY_MATRIX_P,float4(eye,1));
                o.across=v.uv.x;
                return o;
            }
            fixed4 frag(Varying i):SV_Target
            {
                half light=smoothstep(.10h,.25h,i.across)*(1-smoothstep(.77h,.93h,i.across));
                return fixed4(lerp(fixed3(.025,.057,.018),_Color.rgb,light),1);
            }
            ENDCG
        }
    }
    Fallback Off
}
