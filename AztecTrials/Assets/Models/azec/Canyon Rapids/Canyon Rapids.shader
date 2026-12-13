Shader "Aztec/Canyon Rapids"
{
    Properties
    {
        [NoScaleOffset] _RiverField ("Channel, cliff shadow and breakers", 2D) = "gray" {}
        [NoScaleOffset] _Detail ("Current and foam detail", 2D) = "gray" {}
        [NoScaleOffset] _Stone ("Shallow limestone bed", 2D) = "gray" {}
        _Speed ("Downstream speed (metres / second)", Range(1,10)) = 5.4
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Back
            ZWrite On
            Blend Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Canyon Waterline.cginc"

            sampler2D _RiverField, _Detail, _Stone;
            float _Speed;
            struct Attributes
            {
                float4 vertex : POSITION;
                float2 fieldUV : TEXCOORD0;
                float2 metres : TEXCOORD2;
                fixed4 shoreline : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float4 domain : TEXCOORD0;
                float4 eyeAndSun : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                float2 worldXZ : TEXCOORD3;
                half4 shore : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Varyings, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                half distanceToStone=6.0h-v.shoreline.r*7.2h;
                half impact=v.shoreline.g;
                half2 surge=CanyonSurge(world.xz,_Time.y);
                half raised=1-smoothstep(-.18h,2.3h+impact*.9h,distanceToStone);
                world.y+=raised*CanyonLapHeight(impact,surge);
                o.pos=UnityWorldToClipPos(world);
                o.eyeAndSun=float4(_WorldSpaceCameraPos-world,v.shoreline.a);
                o.worldXZ=world.xz;
                o.shore=half4(distanceToStone,impact,v.shoreline.b,surge.x*.67h+surge.y*.33h);
                o.domain=float4(v.fieldUV,v.metres);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                half4 field=tex2D(_RiverField,i.domain.xy);
                float lateral=i.domain.z+(field.r-.5)*28.0;
                float downstream=i.domain.w;
                float t=_Time.y*_Speed;
                // Each train travels a constant distance per second. Rock deflection is spatial:
                // differences in local speed never accumulate an ever-growing UV shear.
                float2 largeUV=float2(lateral*.033, (downstream-t*.80)*.023);
                half4 swell=tex2D(_Detail,largeUV);
                float2 rippleUV=float2(lateral*.081+(swell.a-.5)*.19,
                                        (downstream-t)*.059+(swell.a-.5)*.24);
                half4 ripple=tex2D(_Detail,rippleUV);
                float2 frothUV=float2(lateral*.156+(swell.a-.5)*.40,
                                       (downstream-t*1.12)*.038+(ripple.a-.5)*.29);
                half4 bubbles=tex2D(_Detail,frothUV);
                // The old bank mask describes reflected skylight. Vertex alpha
                // follows the same openings in the rim as the adjoining stone.
                // Vertex alpha follows the current cliff skyline and sky visibility.
                half light=saturate(.045h+i.eyeAndSun.w);
                half shoal=field.a;
                half breaker=field.b;
                half3 eye=normalize(i.eyeAndSun.xyz);
                half facing=saturate(1.0h-abs(eye.y));
                half slope=(ripple.r-.5h)*.78h+(swell.r-.5h)*.44h;
                half back=smoothstep(-.28h,.23h,slope);
                half sky=saturate(.22h+.43h*facing+.34h*light+.42h*slope);
                half3 deep=lerp(half3(.028h,.103h,.134h),half3(.092h,.325h,.29h),light);
                half3 reflection=lerp(half3(.19h,.33h,.41h),half3(.67h,.63h,.44h),light);
                half slick=smoothstep(.39h,.73h,bubbles.a*.72h+swell.a*.28h);
                half3 col=lerp(deep,reflection,sky*(.20h+.69h*back)*(1-.22h*slick));
                col+=half3(.024h,.045h,.042h)*slick*swell.r;
                half glancing=saturate(dot(eye,half3(.937h,.319h,.145h)));
                half gleam=smoothstep(.66h,.94h,ripple.r*.60h+swell.r*.40h);
                col+=gleam*lerp(half3(.05h,.09h,.12h),half3(.79h,.52h,.24h)*(.55h+.95h*glancing*glancing),light);
                // Air entrained under a standing wave is softer and darker than its lacy crest.
                half lace=saturate(bubbles.g*.74h+ripple.g*.46h);
                half curl=saturate(.59h*ripple.b+.33h*swell.b+.22h*bubbles.r);
                half body=saturate(breaker*(.72h+.69h*curl)+shoal*curl*.39h);
                col=lerp(col,lerp(half3(.225h,.356h,.405h),half3(.57h,.68h,.57h),light),body*.73h);
                half crest=smoothstep(.30h,.81h,breaker*(.52h+.39h*curl+.47h*lace)
                              +shoal*(.43h*curl+.22h*lace));
                half threads=smoothstep(.60h,.91h,lace)*saturate(breaker*.69h+shoal*.39h);
                half white=saturate(crest*.85h+threads*.43h);
                half3 froth=lerp(half3(.51h,.667h,.74h),half3(1.h,.94h,.74h),light);
                col=lerp(col,froth,white);
                // Only the contact area samples the stationary bed. Ripples refract the painted
                // limestone slightly while the bed and the rock stay fixed in stereo.
                float2 bedUV=i.worldXZ*.078;
                float2 bedDx=ddx(bedUV), bedDy=ddy(bedUV);
                UNITY_BRANCH if(i.shore.x<5.95h)
                {
                    half d=max(i.shore.x,0);
                    half impact=i.shore.y;
                    half shelf=i.shore.z;
                    half crestPhase=i.shore.w;
                    half contact=1-smoothstep(.0h,1.25h+2.85h*shelf,d);
                    half3 stone=tex2Dgrad(_Stone,bedUV+half2(slope,bubbles.a-.5h)*.029h,bedDx,bedDy).rgb;
                    #ifndef UNITY_COLORSPACE_GAMMA
                        stone=LinearToGammaSpace(stone);
                    #endif
                    half grit=dot(stone,half3(.29h,.57h,.14h));
                    half3 bed=lerp(half3(.120h,.162h,.137h),half3(.35h,.36h,.269h),saturate(grit*1.34h));
                    half3 shallow=lerp(bed,deep,.39h+.15h*(1-shelf))+
                                  half3(.026h,.040h,.040h)*(swell.r+.34h*slope);
                    col=lerp(col,shallow,contact*(.90h-.20h*impact));
                    // A low, clear cushion against the face, followed by a broken standing lip.
                    // The shoulders shed foam downstream, while a lee recess can stay dark.
                    half bow=.33h+impact*(.70h+.35h*crestPhase)+.25h*(ripple.a-.5h);
                    half width=.49h+.82h*impact;
                    half lip=1-smoothstep(.08h,width,abs(d-bow));
                    half mottled=smoothstep(.23h,.79h,.38h*ripple.b+.32h*swell.b+.45h*lace+.26h*crestPhase+.12h);
                    half rim=lip*(.10h+.88h*impact*impact)*mottled;
                    half apron=(1-smoothstep(.25h,2.2h+impact*2.25h,d))*
                                (.08h+.28h*impact)*smoothstep(.15h,.81h,lace+.17h*crestPhase);
                    col=lerp(col,froth,saturate(rim+.75h*apron));
                    half collar=1-smoothstep(.02h,.54h+.54h*shelf+.26h*impact,d);
                    half2 surge=CanyonSurge(i.worldXZ,_Time.y);
                    half air=CanyonAeration(i.worldXZ,surge,impact);
                    col=lerp(col,CanyonContactColor(air,surge),collar*(.38h+.20h*air));
                    half fizz=smoothstep(.36h,.78h,lace*.70h+ripple.b*.46h);
                    col=lerp(col,froth,collar*air*fizz*.45h);
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    col=GammaToLinearSpace(col);
                #endif
                UNITY_APPLY_FOG(i.fogCoord,col);
                return fixed4(col,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
