Shader "Buggy Pyramid/Hewn sandstone"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Surface grain", 2D) = "gray" {}
        [KeywordEnum(Masonry, Sand, Brand)] _Surface ("Surface", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _SURFACE_MASONRY _SURFACE_SAND _SURFACE_BRAND
            #pragma shader_feature_local _ GALLERY_DISTANCE GALLERY_ENCLOSURE
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            struct Input
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float2 dressing : TEXCOORD1;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Interpolators
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                #if defined(_SURFACE_SAND)
                    half3 rake : TEXCOORD1;
                #elif !defined(_SURFACE_BRAND) && !defined(GALLERY_ENCLOSURE)
                    half3 stoneTile : TEXCOORD1;
                #endif
                half3 light : COLOR0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Interpolators vert(Input v)
            {
                Interpolators o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                #if defined(_SURFACE_BRAND)
                // Sanctuary fittings mark only the tongues with UV2.y = 2.
                if (v.dressing.y > 1.5)
                {
                    float h = v.uv.x;
                    float3 w = sin(6.2831853 * (frac(_Time.y * .25) * float3(3,7,11)
                               + v.uv.y * float3(1,2,3) - h * float3(.7,1.3,1.9)));
                    float bend = h * saturate(h * 5.0);
                    v.vertex.xz += bend * float2(.17*w.x + .053*w.y, .105*w.y - .085*w.z);
                    v.vertex.y += h * (.066*w.z + .036*w.x);
                    v.color.g *= 1.0 + (.036*w.y + .018*w.z) * saturate(h * 4.0);
                }
                #endif
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                #if defined(_SURFACE_SAND)
                    // Fold the signed normal decode and rake strength into the
                    // interpolation. Sand then needs just one dot and an offset.
                    half2 rake = v.dressing * (.0145h + .1305h * saturate((34.0 - o.vertex.w) / 25.0));
                    o.rake = half3(2.0h * rake, .70h - rake.x - rake.y);
                #elif !defined(_SURFACE_BRAND) && !defined(GALLERY_ENCLOSURE)
                    // The tile index and honed finish are constant across each masonry triangle.
                    half tile = v.dressing.x * .5h;
                    o.stoneTile = half3(frac(tile), floor(tile) * .5h, saturate(v.dressing.y - 3.0h));
                #endif
                o.light = v.color.rgb;
                #if defined(GALLERY_DISTANCE)
                    o.light *= 1.0h - smoothstep(82.0, 300.0, o.vertex.w);
                #elif defined(GALLERY_ENCLOSURE)
                    // The FastRoom is longer than a player camera's far plane.
                    // Keep its black interior behind the road even on short-clip cameras.
                    #if defined(UNITY_REVERSED_Z)
                        o.vertex.z = max(o.vertex.z, o.vertex.w * .000001);
                    #else
                        o.vertex.z = min(o.vertex.z, o.vertex.w * .999999);
                    #endif
                #endif
                return o;
            }
            half4 frag(Interpolators i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                #if defined(GALLERY_ENCLOSURE)
                    return half4(0, 0, 0, 1);
                #endif
                half3 color = i.light;
                #if defined(_SURFACE_SAND)
                    half3 grain = tex2D(_MainTex, i.uv).rgb;
                    color *= dot(grain,half3(i.rake.xy,.54h)) + i.rake.z;
                #elif !defined(_SURFACE_BRAND) && !defined(GALLERY_ENCLOSURE)
                    // The four islands share one draw and one filtered texture read.
                    float2 uv = i.stoneTile.xy + .00390625 + frac(i.uv) * .4921875;
                    half3 stone = tex2Dgrad(_MainTex, uv, ddx(i.uv)*.4921875, ddy(i.uv)*.4921875).rgb * 1.79h;
                    // Gallery floors and plates use the plain grain island with a honed finish.
                    // UV2.y is 4 on these faces and 0 on the surrounding masonry.
                    half3 limestone = half3(1.022h, 1.043h, 1.055h) * (.50h + .51h * stone.g);
                    color *= lerp(stone, limestone, i.stoneTile.z);
                #endif
                color = saturate(color);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return half4(color, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
