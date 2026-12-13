Shader "Aztec/Cannon magazine" {
    Properties { _MainTex ("Instrument pages", 2D) = "white" {} _UdonCannonPage ("Page", Float) = 4 }
    SubShader {
        Tags { "RenderType"="Opaque" }
        Pass {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex; float _UdonCannonPage;
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Output vert(Input v) {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(Output,o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex=UnityObjectToClipPos(v.vertex);
                float page=clamp(floor(_UdonCannonPage+.5),0,7);
                o.uv=(lerp(.005,.995,v.uv)+float2(fmod(page,2),3-floor(page*.5)))*float2(.5,.25);
                return o;
            }
            fixed4 frag(Output i):SV_Target { return tex2D(_MainTex,i.uv); }
            ENDCG
        }
    }
}
