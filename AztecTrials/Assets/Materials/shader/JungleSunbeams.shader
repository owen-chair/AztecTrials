Shader "Aztec/Jungle Sunbeams"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Canopy openings", 2D) = "black" {}
        _Sun ("Direction towards sun", Vector) = (-.93661,.31896,-.145,0)
        _Light ("Scattered sunlight", Color) = (1,.815,.47,1)
        _Intensity ("Intensity", Range(0,.15)) = .099
    }
    SubShader
    {
        Tags { "Queue"="Transparent-30" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ZWrite Off
            ZTest LEqual
            Cull Off
            Blend One One

            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float3 _Sun;
            half3 _Light;
            half _Intensity;

            struct Input
            {
                float4 vertex : POSITION;
                float4 strip : TEXCOORD0;     // side, end, length, profile
                float3 opening : TEXCOORD1;   // two radii normal to sunlight, transmission
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 light : COLOR0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Output, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 eye = _WorldSpaceCameraPos;
                #if defined(USING_STEREO_MATRICES)
                    eye = .5 * (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]);
                #endif
                // Both eyes see the same sun-aligned ribbon. Its apparent width is
                // the projection of the opening on the plane facing the player.
                float3 anchor = mul(unity_ObjectToWorld, v.vertex).xyz;
                float3 view = eye - anchor;
                float along = dot(view, _Sun);
                float3 transverse = cross(view, _Sun);
                float widthSq = dot(transverse, transverse);
                float3 side = transverse * rsqrt(max(1e-6, widthSq));
                float across = side.y * side.y / max(.01, 1 - _Sun.y * _Sun.y);
                float radius = sqrt(lerp(v.opening.x * v.opening.x, v.opening.y * v.opening.y, saturate(across)));

                // Use distance to the closest point on the whole shaft, including
                // its ends. Collapse fully faded strips before rasterization.
                float length = v.strip.z;
                float3 closest = view - _Sun * clamp(along, 0, length);
                float distanceToRay = sqrt(dot(closest, closest));
                float nearFade = smoothstep(6 + 3.6 * radius, 14 + 5.75 * radius, distanceToRay);
                float farFade = 1 - smoothstep(41, 64, distanceToRay);
                float axialFade = smoothstep(.02, .20, widthSq / max(1, dot(view,view)));
                float fade = nearFade * farFade * axialFade;
                float3 centre = anchor + _Sun * (length * v.strip.y);
                float3 offset = side * (v.strip.x * radius * saturate(fade * 1.25));
                o.position = UnityWorldToClipPos(centre + offset);
                o.uv = float2(v.strip.x * .5 + .5, (v.strip.w + v.strip.y) * .125);
                o.light = _Light * (_Intensity * v.opening.z * fade);
                return o;
            }

            half4 frag(Output i) : SV_Target
            {
                return half4(i.light * tex2D(_MainTex, i.uv).r, 0);
            }
            ENDCG
        }
    }
    Fallback Off
}
