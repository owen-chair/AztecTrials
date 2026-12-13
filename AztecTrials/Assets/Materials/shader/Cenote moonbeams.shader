Shader "Aztec/Cenote moonbeams"
{
    Properties
    {
        [NoScaleOffset] _DensityTex ("Steam and suspended particles", 2D) = "gray" {}
        [HideInInspector] _SkyRight ("Across the shafts",Vector) = (1,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One One ColorMask RGB
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _DensityTex;
            float3 _SkyRight;
            struct Vertex
            {
                float4 pos : POSITION;
                float2 uv : TEXCOORD0;
                float4 section : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Pixel
            {
                float4 pos : SV_POSITION;
                half4 beam : TEXCOORD0;
                float4 flow : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Pixel vert(Vertex v)
            {
                Pixel o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Pixel,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 eye=_WorldSpaceCameraPos;
                #if defined(USING_STEREO_MATRICES)
                    eye=.5*(unity_StereoWorldSpaceCameraPos[0]+unity_StereoWorldSpaceCameraPos[1]);
                #endif
                float3 localEye=mul(unity_WorldToObject,float4(eye,1)).xyz;
                if(any(abs(localEye.xz)>float2(155,115)) || localEye.y>12 || localEye.y< -65)
                {
                    o.pos=float4(2,2,2,1);
                    return o;
                }
                float3 centre=mul(unity_ObjectToWorld,v.pos).xyz;
                float steamTime = _Time.y * 2.5;
                if(v.section.w>0)
                {
                    float rise=frac(steamTime*v.section.y+v.section.w);
                    float angle=6.28318*(rise+v.section.w);
                    centre+=float3(.14*sin(angle),2.8*(rise-.5),.11*cos(angle));
                    float3 view=normalize(eye-centre);
                    float3 right=cross(float3(0,1,0),view);
                    right=dot(right,right)>.001?normalize(right):_SkyRight;
                    float3 up=cross(view,right);
                    o.pos=UnityWorldToClipPos(centre+(right*v.uv.x+up*v.uv.y)*v.section.x);
                    o.beam=half4(v.uv,4*rise*(1-rise)*v.section.z,1);
                    return o;
                }
                o.pos=UnityWorldToClipPos(centre);
                // Both eyes see the same world-space vapour moving upwards through the
                // angled moonlight. Two drifting scales prevent a sliding-sheet effect.
                float3 p=v.pos.xyz;
                o.flow=float4(.033*p.x+.018*p.z+.014*p.y,-.014*p.x+.036*p.z+.061*p.y,
                    -.073*p.x+.043*p.z+.031*p.y,.045*p.x+.066*p.z+.109*p.y)
                    +frac(steamTime*float4(-.003,-.014,-.0055,-.025));
                o.beam=half4(0,0,v.section.z,0);
                return o;
            }
            half4 frag(Pixel i) : SV_Target
            {
                if(i.beam.w>.5h)
                {
                    half speck=saturate(1-dot(i.beam.xy,i.beam.xy));
                    return half4(half3(.10h,.145h,.19h)*(speck*speck*i.beam.z),0);
                }
                half large=tex2D(_DensityTex,i.flow.xy).r;
                half2 fine=tex2D(_DensityTex,i.flow.zw).rg;
                half steam=smoothstep(.28h,.74h,large*.70h+fine.r*.30h);
                half amount=i.beam.z*(.06h+steam*(.29h+.65h*steam)+.10h*fine.g*steam);
                return half4(half3(.031h,.048h,.070h)*amount,0);
            }
            ENDCG
        }
    }
    Fallback Off
}

