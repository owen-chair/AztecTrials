Shader "Aztec/River Limestone and Foliage"
{
    Properties
    {
        [NoScaleOffset] _Leaves ("Leaf specimen", 2D)="white" {}
        [NoScaleOffset] _Stone ("Limestone bedding", 2D)="white" {}
        [NoScaleOffset] _EveningCanopy ("Outdoor canopy depths", 2D) = "black" {}
        [HideInInspector] _CanopyMapST ("Canopy registration", Vector) = (0,0,0,0)
        [HideInInspector] _CanopyHeight ("Canopy elevation and shear", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            // Leaf ribbons have a resolved geometric silhouette on both sides.
            Cull Off
            ZWrite On
            Blend Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Assets/Materials/shader/EveningCanopy.cginc"
            #include "Canyon Waterline.cginc"
            sampler2D _Stone, _Leaves;
            struct Attributes
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float2 height : TEXCOORD2;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float4 surface : TEXCOORD0;
                half4 tint : COLOR;
                UNITY_FOG_COORDS(1)
                float2 worldXZ : TEXCOORD2;
                float3 canopy : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Varyings,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);
                o.tint=v.color;
                o.surface=float4(v.uv,v.height);
                float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.worldXZ=world.xz;
                o.canopy=CanopyCoordinates(world);
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.tint.rgb=GammaToLinearSpace(o.tint.rgb);
                #endif
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                half3 col=i.tint.rgb;
                UNITY_BRANCH if(i.tint.a>.5h)
                {
                    half4 sampleRock=tex2D(_Stone,i.surface.xy);
                    half3 tex=sampleRock.rgb;
                    half grain=dot(tex,half3(.29h,.57h,.14h));
                    half dry=smoothstep(.20h,1.53h,i.surface.z+(grain-.30h)*.9h);
                    #ifdef UNITY_COLORSPACE_GAMMA
                        col*=.57h+.91h*grain;
                    #else
                        col*=.44h+1.69h*grain;
                    #endif
                    UNITY_BRANCH if(i.surface.z<2.25h)
                        col=CanyonWetStone(col,grain,i.worldXZ,i.surface.z,saturate((i.tint.a*255-128)/127));
                    half moss=smoothstep(.56h,.90h,i.surface.w+.36h*(sampleRock.a-.47h)+.39h*(grain-.28h))*dry;
                    #ifdef UNITY_COLORSPACE_GAMMA
                        col=lerp(col,col*half3(.63h,.86h,.44h),moss*.85h);
                    #else
                        col=lerp(col,col*half3(.38h,.75h,.19h),moss*.85h);
                    #endif
                }
                else
                {
                    half luma=dot(tex2D(_Leaves,i.surface.xy).rgb,half3(.28h,.59h,.13h));
                    col*=lerp(half3(.75h,.86h,.91h),half3(1.46h,1.24h,.96h),CanopySunlight(i.canopy));
                    #ifdef UNITY_COLORSPACE_GAMMA
                        col*=clamp(.16h+2.65h*luma,.50h,1.35h);
                    #else
                        col*=clamp(.12h+12.0h*luma,.35h,1.63h);
                    #endif
                }
                UNITY_APPLY_FOG(i.fogCoord,col);
                return fixed4(col,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
