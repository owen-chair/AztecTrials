Shader "Aztec/Weathered Temple Sandstone"
{
    Properties {
        [NoScaleOffset] _MainTex ("Temple stone finishes", 2D) = "white" {}
        [NoScaleOffset] _Mineral ("Canyon mineral grain and growth", 2D) = "gray" {}
        [HideInInspector] _UdonTempleDoorInteriorVisibility ("Door visibility", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _TEMPLE_SLAB
            #pragma shader_feature_local _TEMPLE_REVEAL
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Mineral;
            float4 _UdonTempleDoorPlaneOrigin, _UdonTempleDoorPlaneNormal;
            half _UdonTempleDoorInteriorVisibility;
            struct Input {
                float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 finish : TEXCOORD2; fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolator {
                float4 pos : SV_POSITION; float4 uv : TEXCOORD0; half4 atlasRect : TEXCOORD1; half3 light : COLOR0;
                UNITY_FOG_COORDS(2)
                #ifdef _TEMPLE_REVEAL
                    float doorDistance : TEXCOORD3;
                #endif
                #if !defined(_TEMPLE_SLAB) && !defined(_TEMPLE_REVEAL)
                    float4 weather : TEXCOORD3;
                #endif
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Interpolator vert(Input v)
            {
                Interpolator o;UNITY_SETUP_INSTANCE_ID(v);UNITY_INITIALIZE_OUTPUT(Interpolator,o);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos=UnityObjectToClipPos(v.vertex);o.uv=float4(v.uv,v.finish.xy);
                // xy is the padded tile origin, z its vertical repeat size, w its loss of facing.
                // The exposed core and the loose stone grain share the bottom-right quadrant.
                float kind=v.finish.z;
                o.atlasRect=half4(float2(fmod(kind,2),1-floor(kind*.5))*.5+16.0/2048.0,992.0/2048.0,v.finish.w);
                if(kind>4.5)
                    o.atlasRect.xyz=float3(1040,1040,224)/2048.0;
                else if(kind>2.5)
                    o.atlasRect.xyz=(kind>3.5 ? float3(1040,16,352) : float3(1040,400,608))/2048.0;
                else if(kind>.5 && kind<1.5)
                    o.atlasRect.yz=float2(1296,736)/2048.0;
                o.light=v.color.rgb*v.color.rgb*2.5h;
                #ifdef _TEMPLE_REVEAL
                    float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                    o.doorDistance=-dot(world-_UdonTempleDoorPlaneOrigin.xyz,_UdonTempleDoorPlaneNormal.xyz)*_UdonTempleDoorPlaneNormal.w;
                #elif !defined(_TEMPLE_SLAB)
                    // Keep runoff on the walls. The horizontal paving needs an
                    // isotropic projection in the temple's own axes.
                    float3 p=mul(unity_ObjectToWorld,v.vertex).xyz-float3(16.9,133.6,1039.2);
                    float2 streaks=float2(dot(p,float3(.032,.053,.013)),p.z*.114+p.x*.009);
                    float2 paving=float2(-p.x-p.z,p.x-p.z)*.0903;
                    bool horizontal=kind==1.0;
                    o.weather=float4(horizontal ? paving : streaks,v.color.a,horizontal ? .50 : 1.0);
                #endif
                #ifdef UNITY_COLORSPACE_GAMMA
                    o.light=LinearToGammaSpace(o.light);
                #endif
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            fixed4 frag(Interpolator i) : SV_Target
            {
                #if defined(_TEMPLE_SLAB)
                half4 slab=half4(tex2D(_MainTex,i.uv.xy).rgb*i.light*_UdonTempleDoorInteriorVisibility,1);
                // The switch reuses the otherwise unused mineral slot for a
                // single-channel profile. Keep the halo in the opaque pass.
                half seal = tex2D(_Mineral, i.uv.xy).r;
                half3 glow = seal * (half3(.014h,.45h,.31h) + seal*seal*half3(.51h,1.18h,.90h));
                #ifdef UNITY_COLORSPACE_GAMMA
                    slab.rgb = LinearToGammaSpace(GammaToLinearSpace(slab.rgb) + glow);
                #else
                    slab.rgb += glow;
                #endif
                UNITY_APPLY_FOG(i.fogCoord,slab);return slab;
                #else
                // Take derivatives before wrapping or branching so all four repeating tiles filter cleanly.
                const float2 coreSize=float2(992.0,608.0)/2048.0;
                float2 tileSize=float2(992.0/2048.0,i.atlasRect.z);
                float4 dx=ddx(i.uv),dy=ddy(i.uv);
                float2 uv=i.atlasRect.xy+frac(i.uv.xy)*tileSize;
                half3 stone=tex2Dgrad(_MainTex,uv,dx.xy*tileSize,dy.xy*tileSize).rgb;
                UNITY_BRANCH if(i.atlasRect.w>.002h)
                {
                    float2 core=float2(1040.0,400.0)/2048.0+frac(i.uv.zw)*coreSize;
                    half3 rubble=tex2Dgrad(_MainTex,core,dx.zw*coreSize,dy.zw*coreSize).rgb;
                    half edge=saturate((i.atlasRect.w-.5h)*2.4h+.5h+(dot(rubble,half3(.24,.64,.12))-.27h)*.68h);
                    stone=lerp(stone,rubble,edge);
                }
                #if !defined(_TEMPLE_REVEAL)
                    half4 mineral=tex2D(_Mineral,i.weather.xy);
                    #ifdef UNITY_COLORSPACE_GAMMA
                        mineral.rgb=GammaToLinearSpace(mineral.rgb);
                    #endif
                    half damp=i.weather.z;
                    half stain=saturate((.36h-mineral.r)*2.85h)*i.weather.w;
                    half growth=smoothstep(.84h,1.20h,damp+.86h*(mineral.a-.46h)+.32h*stain);
                    half3 patina=1.08h+(.43h*mineral.r-.18h)*i.weather.w-stain*(.18h+.57h*damp);
                    patina*=lerp(half3(1,1,1),half3(.24h,.54h,.20h),growth);
                    #ifdef UNITY_COLORSPACE_GAMMA
                        patina=LinearToGammaSpace(patina);
                    #endif
                    stone*=patina;
                #endif
                half4 result=half4(stone*i.light,1);
                #ifdef _TEMPLE_REVEAL
                    result.rgb*=smoothstep(-1.0,1.0,i.doorDistance);
                #endif
                UNITY_APPLY_FOG(i.fogCoord,result);return result;
                #endif
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
    Fallback Off
}
