Shader "Aztec/Jungle Road Ground"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        [KeywordEnum(Splat, Apron, Mud, Forest, Plateau)] _Road ("Ground surface", Float) = 0
        [NoScaleOffset] _EveningCanopy ("Outdoor canopy depths", 2D) = "black" {}
        [HideInInspector] _CanopyMapST ("Canopy registration", Vector) = (0,0,0,0)
        [HideInInspector] _CanopyHeight ("Canopy elevation and shear", Vector) = (0,1,0,0)
        [NoScaleOffset] _RoadCanopy ("Canopy sunlight", 2D) = "white" {}
        [NoScaleOffset] _LeafPenumbra ("Fine leaf shadows", 2D) = "gray" {}
        _RoadMapST ("World XZ to canopy UV", Vector) = (1,1,0,0)
        _RoadSun ("Direction toward the forest sun", Vector) = (-.57939,.80061,-.15275,0)
        _MainTex ("Hill mud", 2D) = "white" {}
        _SplatMap ("Ground coverage", 2D) = "white" {}
        _TexR ("Mud", 2D) = "white" {}
        _TexG ("Litter", 2D) = "white" {}
        _TexB ("Stones", 2D) = "white" {}
        [NoScaleOffset] _RootsTex ("Roots", 2D) = "white" {}
        _RootsTriplanarTiling ("Roots tiling", Float) = .15
        _TriplanarBlendSharpness ("Roots blend", Float) = 16
        _RootStartAngle ("Roots start", Float) = 0
        _RootFullAngle ("Roots full", Float) = 36.1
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
            #pragma shader_feature_local _ROAD_SPLAT _ROAD_APRON _ROAD_MUD _ROAD_FOREST _ROAD_PLATEAU
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "EveningCanopy.cginc"

            sampler2D _RoadCanopy, _LeafPenumbra, _MainTex, _SplatMap, _TexR, _TexG, _TexB, _RootsTex;
            float4 _MainTex_ST, _SplatMap_ST, _TexR_ST, _TexG_ST, _TexB_ST, _RoadMapST;
            half4 _Color, _RoadSun;
            float _RootsTriplanarTiling, _TriplanarBlendSharpness, _RootStartAngle, _RootFullAngle;

            struct InputVertex
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                #if defined(_ROAD_PLATEAU)
                    float2 soilUV : TEXCOORD1;
                #elif defined(_ROAD_APRON)
                    float4 apronUV : TEXCOORD2;
                    float3 apronBlend : TEXCOORD3;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolators
            {
                float4 position : SV_POSITION;
                float4 groundUV : TEXCOORD0;
                float3 world : TEXCOORD1;
                half3 normal : TEXCOORD2;
                float2 leafUV : TEXCOORD5;
                fixed3 tint : COLOR;
                #if defined(_ROAD_APRON)
                    half3 apron : TEXCOORD3;
                #endif
                UNITY_FOG_COORDS(4)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Interpolators vert(InputVertex v)
            {
                Interpolators o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Interpolators, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.position = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                float2 lightPlane = o.world.xz - o.world.y * _RoadSun.xz / max(.05h, _RoadSun.y);
                // A tile spans about five metres. Individual blades are 8–25 cm;
                // the registered canopy map supplies the larger crown shadows.
                o.leafUV = float2(dot(lightPlane,float2(.172,.074)),dot(lightPlane,float2(-.086,.207)));
                o.normal = UnityObjectToWorldNormal(v.normal);
                #if defined(_ROAD_PLATEAU)
                    o.groundUV.xy = TRANSFORM_TEX(o.world.xz, _SplatMap);
                    o.groundUV.zw = v.soilUV;
                    // Contact shading, moisture and exposed bank respectively.
                    o.tint = v.color.rgb;
                #else
                    o.groundUV.xy = v.uv;
                    o.tint = _Color.rgb;
                    #if !defined(_ROAD_MUD)
                        o.tint *= v.color.rgb;
                    #endif
                #endif
                #if defined(_ROAD_APRON)
                    o.groundUV.zw = v.apronUV.xy;
                    o.apron = half3(v.apronBlend.z, v.apronUV.zw);
                #endif
                UNITY_TRANSFER_FOG(o, o.position);
                return o;
            }

            half3 Ground(float2 uv)
            {
                half3 cover = saturate(tex2D(_SplatMap, uv).rgb);
                return tex2D(_TexR, TRANSFORM_TEX(uv, _TexR)).rgb * cover.r
                     + tex2D(_TexG, TRANSFORM_TEX(uv, _TexG)).rgb * cover.g
                     + tex2D(_TexB, TRANSFORM_TEX(uv, _TexB)).rgb * cover.b;
            }

            half3 Roots(float3 p, half3 normal, half sharpness)
            {
                half3 w = pow(abs(normal), sharpness);
                w /= max(dot(w, half3(1,1,1)), .0001h);
                return tex2D(_RootsTex, p.zy).rgb * w.x + tex2D(_RootsTex, p.xz).rgb * w.y
                     + tex2D(_RootsTex, p.xy).rgb * w.z;
            }

            half3 ForestSoil(float3 world, half3 n, half variation)
            {
                half3 roots = abs(n.y) < .92h ? Roots(world*.16,n,4) : tex2D(_RootsTex,world.xz*.16).rgb;
                half sun = CanopySunlight(CanopyCoordinates(world)) * saturate(dot(n,_RoadSun.xyz));
                // The root photograph is already dark. The vertex stream describes
                // variation in the litter, rather than a second baked shadow.
                half3 soil = (roots*1.23h + half3(.031h,.023h,.014h)) * lerp(.76h,1.26h,variation);
                return soil * (half3(.49h,.54h,.58h) + half3(1.04h,.75h,.43h)*sun);
            }

            #if defined(_ROAD_PLATEAU)
            half3 PlateauSoil(Interpolators i, half3 n, half weather)
            {
                // UV1 follows the cut banks in metres. Vary the grain direction
                // so the compacted clay and loose stones don't tile together.
                float2 p = i.groundUV.zw;
                half3 loam = tex2D(_TexR, p*.136).rgb;
                float2 skew = float2(dot(p, float2(.638,.77)), dot(p,float2(-.77,.638)));
                half3 clay = tex2D(_TexG, skew*.305).rgb;
                half3 gravel = tex2D(_TexB, p*.43).rgb;

                // Dark soil collects at roots and cliff seams. Use the texture
                // grain to break up the boundaries of the damp patches.
                half wet = saturate(weather*1.23h + .47h*i.tint.g + .26h - .95h*clay.g - 4.0h*loam.g);
                half bank = saturate(1.38h*(1-n.y) + i.tint.b);
                half grit = saturate(.07h + .45h*bank - .27h*weather + 2.1h*(loam.r-.051h)
                                   + 1.38h*(gravel.r-.29h) - .75h*(clay.g-.28h));
                half3 earth = loam*half3(1.91h,1.23h,.86h) + clay*half3(.088h,.035h,.016h);
                earth *= lerp(half3(1.23h,1.06h,.98h), half3(.276h,.568h,.412h),wet);
                half3 gravelTint = lerp(half3(.45h,.38h,.34h),half3(.19h,.259h,.18h),wet);
                return lerp(earth,gravel*gravelTint,grit)*i.tint.r;
            }
            #endif

            half3 LitDirt(Interpolators i, half3 n)
            {
                #if defined(_ROAD_PLATEAU)
                    // Packed plateau bake. R is sky access, G is near-field
                    // sunlight, B is organic cover from roots and surface paint.
                    half3 localLight = tex2D(_SplatMap, i.groundUV.xy).rgb;
                    half3 ground = PlateauSoil(i,n,localLight.b);
                #elif defined(_ROAD_MUD)
                    half3 ground = tex2D(_MainTex, TRANSFORM_TEX(i.groundUV.xy,_MainTex)).rgb;
                #else
                    #if defined(_ROAD_APRON)
                        half3 ground = 0;
                        UNITY_BRANCH if (i.apron.x < 1)
                            ground = (1-i.apron.x)*Ground(i.groundUV.xy);
                        UNITY_BRANCH if (i.apron.x > 0)
                            ground += i.apron.x*Ground(i.groundUV.zw);
                    #else
                        half3 ground = Ground(i.groundUV.xy);
                    #endif
                    half slope = smoothstep(1-cos(radians(_RootStartAngle)), 1-cos(radians(_RootFullAngle)), 1-abs(n.y));
                    UNITY_BRANCH if (slope > .001h)
                        ground = lerp(ground, Roots(i.world*_RootsTriplanarTiling,n,_TriplanarBlendSharpness), slope);
                #endif
                half2 canopy = tex2D(_RoadCanopy, i.world.xz * _RoadMapST.xy + _RoadMapST.zw).rg;
                half fine = tex2D(_LeafPenumbra,i.leafUV).r - .5h;
                half sunlight = saturate(canopy.r + fine * canopy.g * (.22h + .89h*smoothstep(.035h,.48h,canopy.r)));
                half sky = .66h + .34h * saturate(n.y);
                half facing = min(1.65h, max(0, dot(n, _RoadSun.xyz)) / max(.2h, _RoadSun.y));
                #if defined(_ROAD_PLATEAU)
                    sky *= localLight.r;
                    sunlight *= localLight.g;
                #endif
                half3 irradiance = half3(.30h,.37h,.46h)*sky + half3(1.14h,.92h,.70h)*sunlight*facing;
                #if defined(_ROAD_PLATEAU)
                    half3 soil = ground * _Color.rgb;
                #else
                    half3 soil = ground * i.tint;
                #endif
                #if defined(UNITY_COLORSPACE_GAMMA)
                    return LinearToGammaSpace(GammaToLinearSpace(soil) * irradiance);
                #else
                    return soil * irradiance;
                #endif
            }

            half4 frag(Interpolators i) : SV_Target
            {
                half3 n = normalize(i.normal);
                #if defined(_ROAD_FOREST)
                    half3 soil = ForestSoil(i.world,n,saturate((i.tint.r-.14h)/.18h));
                #elif defined(_ROAD_APRON)
                    half3 soil = 0;
                    UNITY_BRANCH if (i.apron.y < .9999h)
                        soil = LitDirt(i,n);
                    // The outermost strip meets the vertex-coloured forest floor.
                    UNITY_BRANCH if (i.apron.y > 0)
                    {
                        soil = lerp(soil, ForestSoil(i.world,n,i.apron.z), i.apron.y);
                    }
                #else
                    half3 soil = LitDirt(i,n);
                #endif
                half4 result = half4(soil,1);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
    FallBack Off
}
