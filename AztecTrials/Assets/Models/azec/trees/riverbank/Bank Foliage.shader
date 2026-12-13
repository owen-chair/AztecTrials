Shader "Aztec/Riverbank Foliage"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Fronds and cutout views", 2D) = "white" {}
        [NoScaleOffset] _CrownNormals ("Distant leaf directions", 2D) = "gray" {}
        _Color ("Plant shade", Color) = (1,1,1,1)
        _LightDir ("Evening sun direction (world)", Vector) = (-0.5793889,0.8006101,-0.152748,0)
        _LightColor ("Sunlight", Color) = (1,.95686,.77647,1)
        _SkyColor ("Sky fill", Color) = (1,1,1,1)
        _GroundColor ("Ground fill", Color) = (.42767,.31387,.26763,1)
        _Cutoff ("Cutout", Range(0,1)) = .39
        [NoScaleOffset] _EveningCanopy ("Outdoor canopy depths", 2D) = "black" {}
        [HideInInspector] _CanopyMapST ("Canopy registration", Vector) = (0,0,0,0)
        [HideInInspector] _CanopyHeight ("Canopy elevation and shear", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        Cull Off
        ZWrite On
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local __ BANK_PATCH BANK_SINGLE
            #pragma shader_feature_local _ EVENING_CANOPY
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Assets/Materials/shader/EveningCanopy.cginc"
            sampler2D _MainTex, _CrownNormals;
            half4 _Color, _LightColor, _SkyColor, _GroundColor;
            float4 _LightDir;
            half _Cutoff;
            struct Input
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 frame : TEXCOORD1;
                #if defined(BANK_PATCH)
                float3 across : TEXCOORD2;
                float3 up : TEXCOORD3;
                float3 front : TEXCOORD4;
                #endif
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                #if defined(BANK_PATCH) || defined(BANK_SINGLE)
                half3 sunOS : TEXCOORD1;
                half3 upOS : TEXCOORD2;
                #else
                half3 light : TEXCOORD1;
                #endif
                fixed3 tint : COLOR;
                #ifdef EVENING_CANOPY
                float3 canopy : TEXCOORD3;
                #endif
                UNITY_FOG_COORDS(4)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            float3 Upright(float3 fbx) { return float3(fbx.x,fbx.z,-fbx.y); }
            float3 Imported(float3 p) { return float3(p.x,-p.z,p.y); }
            half3 BankLight(half sun, half up)
            {
                half3 fill = lerp(_GroundColor.rgb,_SkyColor.rgb,saturate(.65h+.35h*up));
                return .37h*fill*(half3(.56h,.66h,.66h)+_LightColor.rgb*(1.94h*max(sun,-.25h*sun)));
            }
            Output vert(Input v)
            {
                Output o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Output,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.uv=v.uv;
                #if defined(BANK_PATCH) || defined(BANK_SINGLE)
                {
                    float3 eye=_WorldSpaceCameraPos;
                    #if defined(USING_STEREO_MATRICES)
                        eye=(unity_StereoWorldSpaceCameraPos[0]+unity_StereoWorldSpaceCameraPos[1])*.5;
                    #endif
                    #if defined(BANK_PATCH)
                    float vcoord=v.uv.y-2*floor(v.uv.y*.5+.001);
                    float3 centre=mul(unity_ObjectToWorld,v.vertex).xyz-v.across*(v.uv.x-2.5)-v.up*(vcoord-.5);
                    float3 delta=eye-centre;
                    // Reciprocal basis keeps the atlas aligned on sloping, stretched and mirrored banks.
                    float3x3 dual=float3x3(cross(v.up,v.front),cross(v.front,v.across),cross(v.across,v.up));
                    dual*=sign(dot(v.across,dual[0]));
                    float3 view=mul(dual,delta);
                    #else
                    float3 view=Upright(mul(unity_WorldToObject,float4(eye,1)).xyz-v.frame.xyz);
                    #endif
                    float3 facing=view*rsqrt(max(1e-8,dot(view,view)));
                    float2 unused;
                    float heading=CanopyView(view.xz,unused);
                    float band=step(-.326,facing.y)+step(.326,facing.y);
                    float species=floor(v.uv.y*.5+.001);
                    float2 corner=float2(v.uv.x-2,v.uv.y-2*species);
                    // The leaf and bough artwork occupies the upper 1208 pixels.
                    // Each species has its own row of 24 close-fitting distance views.
                    float2 origin=float2((band*8+heading)*84,2048-1208-(species+1)*84);
                    o.uv=(origin+corner*84)/2048;
                    float3 right=CanopyRight(view.xz);
                    float3 lift=cross(facing,right);
                    float3 offset=right*(corner.x-.5)+lift*(corner.y-.5);
                    #if defined(BANK_PATCH)
                    float3 world=centre+v.across*offset.x+v.up*offset.y+v.front*offset.z;
                    o.vertex=UnityWorldToClipPos(world);
                    #ifdef EVENING_CANOPY
                    o.canopy=CanopyCoordinates(world);
                    #endif
                    o.sunOS=normalize(mul(dual,_LightDir.xyz));
                    o.upOS=normalize(mul(dual,float3(0,1,0)));
                    #else
                    v.vertex.xyz=v.frame.xyz+Imported(offset*v.frame.w);
                    o.sunOS=normalize(Upright(mul((float3x3)unity_WorldToObject,_LightDir.xyz)));
                    o.upOS=normalize(Upright(mul((float3x3)unity_WorldToObject,float3(0,1,0))));
                    #endif
                }
                #else
                {
                    half3 normal=UnityObjectToWorldNormal(v.normal);
                    #ifdef EVENING_CANOPY
                    o.light.xy=half2(dot(normal,_LightDir.xyz),normal.y);
                    #else
                    o.light.rgb=BankLight(dot(normal,_LightDir.xyz),normal.y);
                    #endif
                }
                #endif
                #if !defined(BANK_PATCH)
                o.vertex=UnityObjectToClipPos(v.vertex);
                #ifdef EVENING_CANOPY
                o.canopy=CanopyCoordinates(mul(unity_ObjectToWorld,v.vertex).xyz);
                #endif
                #endif
                o.tint=v.color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.tint=GammaToLinearSpace(o.tint);
                #endif
                o.tint*=_Color.rgb;
                UNITY_TRANSFER_FOG(o,o.vertex);
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                half4 s=tex2D(_MainTex,i.uv);
                clip(s.a-_Cutoff);
                #if defined(BANK_PATCH) || defined(BANK_SINGLE)
                half3 n=normalize(tex2D(_CrownNormals,i.uv).rgb*2-1);
                half2 angles=half2(dot(n,i.sunOS),dot(n,i.upOS));
                #ifdef EVENING_CANOPY
                half3 light=EveningLeafLight(angles.x,angles.y,CanopySunlight(i.canopy));
                #else
                half3 light=BankLight(angles.x,angles.y);
                #endif
                #else
                #ifdef EVENING_CANOPY
                half3 light=EveningLeafLight(i.light.x,i.light.y,CanopySunlight(i.canopy));
                #else
                half3 light=i.light;
                #endif
                #endif
                half4 col=half4(s.rgb*i.tint*light,1);
                UNITY_APPLY_FOG(i.fogCoord,col);
                return col;
            }
            ENDCG
        }
    }
    Fallback Off
}

