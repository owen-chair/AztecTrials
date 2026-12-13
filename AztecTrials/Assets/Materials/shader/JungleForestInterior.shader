Shader "Aztec/Forest Interior"
{
    Properties
    {
        _MainTex ("Grove and understory", 2D) = "white" {}
        _LightDir ("Forest sun direction (world)", Vector) = (-0.57939,0.80061,-0.15275,0)
        [NoScaleOffset] _EveningCanopy ("Outdoor canopy depths", 2D) = "black" {}
        [HideInInspector] _CanopyMapST ("Canopy registration", Vector) = (0,0,0,0)
        [HideInInspector] _CanopyHeight ("Canopy elevation and shear", Vector) = (0,1,0,0)
        _Cutoff ("Cutout", Range(0,1)) = .39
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
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _ FOREST_HORIZON
            #include "UnityCG.cginc"
            #include "EveningCanopy.cginc"

            sampler2D _MainTex;
            half4 _LightDir;
            half _Cutoff;
            struct Input {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 light : COLOR;
                half3 crownWeights : TEXCOORD2;
                float3 canopy : TEXCOORD3;
                UNITY_FOG_COORDS(1)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Input v) {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Varyings,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.canopy = CanopyCoordinates(mul(unity_ObjectToWorld,v.vertex).xyz);
                half3 n = UnityObjectToWorldNormal(v.normal);
                half sun = saturate(.28h + .80h * dot(n, _LightDir.xyz));
                #ifdef FOREST_HORIZON
                o.light = half4(lerp(.86h,1.07h,sun).xxx,1);
                o.crownWeights = 0;
                #else
                o.light = half4(v.color.rgb * lerp(half3(.53,.67,.65), half3(1.49,1.29,.94), sun), v.color.a);
                o.crownWeights = 0;
                if (v.color.a < .5h) {
                    // The captured tree faces into the clearing. Its texture carries
                    // three irradiances, blended by the sun's azimuth in that basis.
                    half2 facing = -n.xz;
                    half2 right = half2(n.z, -n.x);
                    half f = dot(_LightDir.xz, facing), r = dot(_LightDir.xz, right);
                    half3 w = max(0, half3(f, -.5h*f+.866h*r, -.5h*f-.866h*r));
                    o.crownWeights = w / max(.001h, w.x+w.y+w.z);
                    o.light.rgb = v.color.rgb * half3(.19h,.26h,.075h);
                }
                #endif
                UNITY_TRANSFER_FOG(o,o.vertex);
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target {
                half4 leaf = tex2D(_MainTex, i.uv);
                clip(leaf.a - _Cutoff);
                half3 pigment = lerp(dot(leaf.rgb, i.crownWeights), leaf.rgb, i.light.a);
                half4 c = half4(pigment * i.light.rgb, 1);
                c.rgb *= lerp(half3(.73h,.85h,.88h),half3(1.41h,1.22h,.96h),CanopySunlight(i.canopy));
                // Keep distant tree silhouettes in the low-sun forest palette.
                half4 haze = half4(lerp(unity_FogColor.rgb * half3(.27h,.34h,.22h), c.rgb, .34h), 1);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,c,haze);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}
