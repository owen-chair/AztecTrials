Shader "Aztec/Cenote night sky"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Night sky", 2D) = "black" {}
        [HideInInspector] _SkyRight ("Sky right", Vector) = (1,0,0,0)
        [HideInInspector] _SkyHorizon ("Lunar azimuth and projected elevation", Vector) = (0,0,1,.5)
    }
    SubShader
    {
        // Render after opaque rock and cutout leaves, before the world's ordinary skybox.
        Tags { "Queue"="Geometry+490" "RenderType"="Opaque" "DisableBatching"="True" }
        Pass
        {
            Cull Back ZWrite On ZTest LEqual
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float3 _SkyRight;
            float4 _SkyHorizon;
            struct Vertex { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Pixel { float4 pos : SV_POSITION; float3 ray : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Pixel vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Pixel,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.pos);
                // Only colour background pixels. The shell can cross the unseen back of
                // an overhang, and its physical depth must never cover cave rock or foliage.
                #if defined(UNITY_REVERSED_Z)
                    o.pos.z=.00003*o.pos.w;
                #else
                    o.pos.z=.99994*o.pos.w;
                #endif
                float3 eye=_WorldSpaceCameraPos;
                float3 ray=mul(unity_ObjectToWorld,v.pos).xyz-eye;
                o.ray=float3(dot(ray,_SkyRight),ray.y,dot(ray,_SkyHorizon.xyz));
                // Keep exterior cameras on the evening sky even when the cavern is forced visible.
                float3 localEye=mul(unity_WorldToObject,float4(eye,1)).xyz;
                if (any(abs(localEye.xz)>float2(155,115)) || localEye.y>12 || localEye.y< -65)
                    o.pos=float4(2,2,2,1);
                return o;
            }
            fixed4 frag(Pixel i) : SV_Target
            {
                // Direction only: the moon stays at infinity for both eyes as the truck moves.
                // A zenith-centred stereographic chart has no seam across the visible
                // hemisphere. Recenter on the moon and compress the distant cloud margins.
                float2 p=i.ray.xz/max(.00001,length(i.ray)+i.ray.y);
                p.y=_SkyHorizon.w-p.y;
                float2 uv=.5+.83*p/(1+abs(p)*float2(.82,1.06));
                half halo=.46h+.54h*saturate(1-.72*dot(p,p));
                return fixed4(tex2D(_MainTex,uv).rgb*halo,1);
            }
            ENDCG
        }
    }
    Fallback Off
}

