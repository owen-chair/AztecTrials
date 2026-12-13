Shader "Buggy Pyramid/Khepri instruments"
{
    Properties
    {
        _MainTex ("Printed face and phosphor ink", 2D) = "white" {}
        _UdonKhepriLevels ("Tachometer, fuel and hull", Vector) = (0,1,1,0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry+1" "RenderType"="Opaque" "DisableBatching"="False" }
        Pass
        {
            Cull Back ZWrite On
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half4 _UdonKhepriLevels;
            float4 _UdonKhepriDigits[5];
            struct Input
            {
                float4 position : POSITION;
                float2 uv : TEXCOORD0;
                float2 threshold : TEXCOORD1;
                float3 segment : TEXCOORD2;
                fixed4 bar : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half brightness : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                // The print has slot zero. Each other triangle belongs to one
                // or more characters. Collapse hidden segments before rasterization.
                if (v.segment.x > 0.5)
                {
                    int slot = (int)v.segment.x - 1;
                    int patterns = (int)v.segment.y + ((int)v.segment.z << 8);
                    int selected = (int)_UdonKhepriDigits[slot >> 2][slot & 3];
                    if (slot >= 1 && slot <= 3) v.position.x += _UdonKhepriDigits[4].z;
                    if ((selected & patterns) == 0) v.position.xyz = 0;
                }
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv;
                // Every vertex of a cell has the same channel and switch point.
                // Labels and solid glyphs bypass the level test.
                half lit = step(v.threshold.x, dot(v.bar.rgb, _UdonKhepriLevels.rgb));
                #ifdef UNITY_COLORSPACE_GAMMA
                    half off = .19h;
                #else
                    half off = .034h;
                #endif
                o.brightness = lerp(1.h, lerp(off, 1.h, lit), v.bar.a);
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                return fixed4(tex2D(_MainTex, i.uv).rgb * i.brightness, 1);
            }
            ENDCG
        }
    }
}
