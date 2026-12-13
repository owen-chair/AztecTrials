Shader "Aztec/Jungle Tree Canopy"
{
    Properties
    {
        _MainTex ("Bark, shoots and baked crown views", 2D) = "white" {}
        [NoScaleOffset] _BarkDetail ("Bark grain (tree R, palm G)", 2D) = "gray" {}
        _BarkGrain ("Atlas tiling XY, grain strength RG", Vector) = (23.0371,18.1417,1.65,0)
        [NoScaleOffset] _CrownNormals ("Distant crown normals (object space)", 2D) = "gray" {}
        _Color ("Plant shade", Color) = (1,1,1,1)
        _LightDir ("Forest sun direction (world)", Vector) = (-0.5793889,0.8006101,-0.152748,0)
        _LightColor ("Forest sunlight", Color) = (1,0.95686275,0.7764706,1)
        _GroundColor ("Forest ground fill", Color) = (0.42767292,0.31386587,0.26763177,1)
        _SkyColor ("Forest sky fill", Color) = (1,1,1,1)
        _HemiStrength ("Hemisphere strength", Float) = 0.356
        _LightStrength ("Sun strength", Float) = 1.9
        _Cutoff ("Cutout", Range(0,1)) = 0.39
        [NoScaleOffset] _EveningCanopy ("Outdoor canopy depths", 2D) = "black" {}
        [HideInInspector] _CanopyMapST ("Canopy registration", Vector) = (0,0,0,0)
        [HideInInspector] _CanopyHeight ("Canopy elevation and shear", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" "DisableBatching"="True" }
        Cull Off
        ZWrite On
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma shader_feature_local_vertex _ PALM_CROWN_VIEWS
            #pragma shader_feature_local _ EVENING_CANOPY
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Assets/Materials/shader/EveningCanopy.cginc"

            sampler2D _MainTex;
            sampler2D _BarkDetail;
            float4 _BarkGrain;
            sampler2D _CrownNormals;
            half4 _Color;
            half4 _LightDir, _LightColor, _GroundColor, _SkyColor;
            half _HemiStrength, _LightStrength;
            half _Cutoff;

            struct Input
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                #if defined(PALM_CROWN_VIEWS)
                    float4 crownFrame : TEXCOORD1;
                #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 color : COLOR0;
                // Crown cards reuse lighting.xyz for the object-space sun.
                half4 lighting : TEXCOORD1;
                half3 upOS : TEXCOORD2;
                #ifdef EVENING_CANOPY
                float3 canopy : TEXCOORD3;
                #endif
                UNITY_FOG_COORDS(4)
                UNITY_VERTEX_OUTPUT_STEREO
            };
            float3 ViewFromCrown(float3 centre)
            {
                float3 eye = _WorldSpaceCameraPos;
                #if defined(USING_STEREO_MATRICES)
                    eye = (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]) * 0.5;
                #endif
                return mul(unity_WorldToObject, float4(eye, 1)).xyz - centre;
            }
            void ProjectCrown(inout float4 vertex, inout float2 uv)
            {
                // The two depth layers and the single distant card share the same captures.
                // Quantize using the centre eye so a sector boundary agrees in both eyes.
                const float3 centre = float3(-0.065, 0.92, -0.09);
                float3 view = ViewFromCrown(centre);
                float2 axis;
                float heading = CanopyView(view.xz,axis);
                float upper = step(0.354, view.y * rsqrt(max(0.0001, dot(view, view))));
                float sa = axis.x, ca = axis.y;
                // Bakes at -9 and +48 degrees keep the canopy readable from the canyon ledges.
                float ce = lerp(0.987688, 0.669131, upper);
                float se = lerp(-0.156434, 0.743145, upper);
                float3 right = float3(ca, 0, -sa);
                float3 front = float3(sa*ce, se, ca*ce);
                float3 up = cross(front, right);
                float layer = floor(uv.y * 0.5 + 0.001);
                float2 corner = float2(uv.x-2, uv.y-2*layer);
                float depth = layer == 1 ? 0.22 : 0;
                vertex.xyz = centre + front*depth + (right*(corner.x-0.5) + up*(corner.y-0.5))*2.48;

                float tile = heading + 8*(layer + 3*upper);
                float2 cell = tile < 16 ? float2(4+fmod(tile,4), floor(tile/4)) :
                                          float2(fmod(tile-16,8), 4+floor((tile-16)/8));
                uv = (float2(cell.x,7-cell.y) + corner)/8;
            }
            #if defined(PALM_CROWN_VIEWS)
            void ProjectPalmCrown(inout float4 vertex, inout float2 uv, float4 frame)
            {
                // A far palm keeps its real trunk. The camera-facing crown stays pinned to its socket.
                float3 view = ViewFromCrown(frame.xyz);
                float3 facing = view * rsqrt(max(1e-6, dot(view, view)));
                float2 unused;
                float heading = CanopyView(view.xz,unused);
                float upper = step(0.30, facing.y);
                float3 right = CanopyRight(view.xz);
                float3 up = cross(facing, right);
                float species = floor(uv.y * 0.5 + 0.001);
                float2 corner = float2(uv.x - 2, uv.y - 2 * species);
                vertex.xyz = frame.xyz + (right * (corner.x - 0.5) + up * (corner.y - 0.5) + facing * 0.05) * frame.w;
                uv = (float2(heading + 8 * upper, 4 - species) + corner) * float2(1.0/16, 1.0/8);
            }
            #endif
            half3 ForestLight(half towardSun, half upward)
            {
                half sky = saturate(upward * 0.35h + 0.65h);
                half3 fill = lerp(_GroundColor.rgb, _SkyColor.rgb, sky) * _HemiStrength;
                half direct = max(towardSun, -0.20h*towardSun) * _LightStrength;
                return fill * (0.50h + direct * _LightColor.rgb);
            }
            Varyings vert(Input v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Varyings, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                if (v.uv.x > 1.5)
                {
                    #if defined(PALM_CROWN_VIEWS)
                        ProjectPalmCrown(v.vertex, v.uv, v.crownFrame);
                    #else
                        ProjectCrown(v.vertex, v.uv);
                    #endif
                    o.lighting.w = 1;
                    o.lighting.xyz = normalize(mul((float3x3)unity_WorldToObject, _LightDir.xyz));
                    o.upOS = normalize(mul((float3x3)unity_WorldToObject, float3(0,1,0)));
                }
                else
                {
                    #if defined(PALM_CROWN_VIEWS)
                        bool bark = v.uv.x < .125 && v.uv.y > .625;
                    #else
                        bool bark = v.uv.x < .25 && v.uv.y > .75;
                    #endif
                    o.lighting.w = bark ? -1 : 0;
                    half3 normalWS = UnityObjectToWorldNormal(v.normal);
                    #ifdef EVENING_CANOPY
                    o.lighting.xy = half2(dot(normalWS, _LightDir.xyz), normalWS.y);
                    #else
                    o.lighting.rgb = ForestLight(dot(normalWS, _LightDir.xyz), normalWS.y);
                    #endif
                }
                #ifdef EVENING_CANOPY
                o.canopy = CanopyCoordinates(mul(unity_ObjectToWorld,v.vertex).xyz);
                #endif
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.color = GammaToLinearSpace(o.color);
                #endif
                o.color *= _Color.rgb;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                half4 sample = tex2D(_MainTex, i.uv);
                clip(sample.a - _Cutoff);
                half3 light = i.lighting.rgb;
                half2 angles = i.lighting.xy;
                UNITY_BRANCH if (i.lighting.w > 0.5h)
                {
                    half3 normalOS = normalize(tex2D(_CrownNormals,i.uv).rgb * 2.0h - 1.0h);
                    angles = half2(dot(normalOS,i.lighting.xyz), dot(normalOS,i.upOS));
                    #ifndef EVENING_CANOPY
                    light = ForestLight(angles.x, angles.y);
                    #endif
                }
                else if (i.lighting.w < -0.5h)
                {
                    float2 barkUV = i.uv * _BarkGrain.xy;
                    half2 grain = tex2D(_BarkDetail, barkUV).rg - 0.5h;
                    sample.rgb *= 1.0h + dot(grain, _BarkGrain.zw);
                }
                #ifdef EVENING_CANOPY
                light = EveningLeafLight(angles.x, angles.y, CanopySunlight(i.canopy));
                #endif
                half4 result = half4(sample.rgb*i.color*light, 1);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
    Fallback Off
}

