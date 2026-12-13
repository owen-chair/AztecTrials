Shader "Aztec/Cannon light" {
    SubShader {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off Blend SrcAlpha One ColorMask RGB
        Pass {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct Input { float4 vertex:POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 vertex:SV_POSITION; fixed4 color:COLOR; half2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Output vert(Input v) {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(Output,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex=UnityObjectToClipPos(v.vertex); o.uv=v.uv*2-1; o.color=v.color; return o;
            }
            fixed4 frag(Output i):SV_Target {
                half glow=saturate(1-dot(i.uv,i.uv));
                return fixed4(lerp(i.color.rgb,half3(1,.95,.78),glow*glow*.85),i.color.a*glow*glow);
            }
            ENDCG
        }
    }
}
