Shader "Aztec/Exterior/Limestone Escarpment"
{
    Properties
    {
        _MainTex ("Limestone bedding and creeper mask", 2D) = "white" {}
        _Vines ("Cliff creepers", 2D) = "white" {}
        [NoScaleOffset] _EveningCanopy ("Outdoor canopy depths", 2D) = "black" {}
        [HideInInspector] _CanopyMapST ("Canopy registration", Vector) = (0,0,0,0)
        [HideInInspector] _CanopyHeight ("Canopy elevation and shear", Vector) = (0,1,0,0)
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
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Assets/Materials/shader/EveningCanopy.cginc"
            #include "../Canyon Rapids/Canyon Waterline.cginc"
            sampler2D _MainTex, _Vines;
            struct Attributes
            {
                float4 vertex : POSITION;
                half3 normal : NORMAL;
                float2 waterline : TEXCOORD2;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 pos : SV_POSITION;
                float3 stone : TEXCOORD0;
                half4 tint : COLOR;
                half4 normal : TEXCOORD1;
                UNITY_FOG_COORDS(2)
                float2 waterline : TEXCOORD3;
                float3 canopy : TEXCOORD4;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(Varyings,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 p = mul(unity_ObjectToWorld,v.vertex).xyz;
                o.canopy=CanopyCoordinates(p);
                float relief = .077*sin(p.x*.047+p.z*.037) + .031*sin(p.x*.12-p.z*.077+p.y*.038);
                o.stone = float3(p.x*.029,p.y*.038 + dot(p.xz,float2(.0013,-.0011)) + relief,p.z*.031);
                o.normal.xyz=UnityObjectToWorldNormal(v.normal);
                // Canopy shear is the XZ displacement per metre of sun elevation.
                half3 sunDir=normalize(half3(_CanopyHeight.z,1.0h,_CanopyHeight.w));
                o.normal.w=dot(o.normal.xyz,sunDir);
                o.waterline=v.waterline;
                o.tint = v.color;
                #ifndef UNITY_COLORSPACE_GAMMA
                    o.tint.rgb = GammaToLinearSpace(o.tint.rgb);
                #endif
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                // Interpolate the envelope normals before selecting weights. All three
                // projections agree across triangle and section edges, even at undercuts.
                float3 dx=ddx(i.stone),dy=ddy(i.stone);
                float3 face=abs(cross(dx,dy));
                face/=max(max(face.x,face.y),max(face.z,1e-12));
                half3 n=normalize(i.normal.xyz);
                half3 w=abs(n)*smoothstep(.025,.25,face);
                w+=.001h*face;
                w*=w; w*=w;
                w/=max(dot(w,half3(1,1,1)),.0001h);
                float2 a=i.stone.zy+float2(.27,0), b=i.stone.xz+float2(0,.41), c=i.stone.xy;
                half4 stone=tex2D(_MainTex,a)*w.x+tex2D(_MainTex,b)*w.y+tex2D(_MainTex,c)*w.z;
                half3 result=stone.rgb*i.tint.rgb;
                const float2 scale=float2(3.05,3.49);

                // Bare wall pixels use only the three limestone lookups. Explicit
                // gradients maintain consistent filtering at a rock-to-leaf boundary.
                UNITY_BRANCH if(i.tint.a>.07h)
                {
                    half3 leaves=tex2Dgrad(_Vines,a*scale,dx.zy*scale,dy.zy*scale).rgb*w.x
                               + tex2Dgrad(_Vines,b*scale,dx.xz*scale,dy.xz*scale).rgb*w.y
                               + tex2Dgrad(_Vines,c*scale,dx.xy*scale,dy.xy*scale).rgb*w.z;
                    half edge=saturate((leaves.g-.032h)*7)-.36h;
                    half cover=smoothstep(.41h,.57h,i.tint.a+(stone.a-.48h)*.90h+edge*.23h);
                    cover=saturate(cover+smoothstep(.96h,1.h,i.tint.a));
                    half sun=CanopySunlight(i.canopy);
                    // The vines see the same canopy gaps as the neighbouring
                    // fronds. Rock tint contains baked sunlight and mineral colour,
                    // so only carry its broad contact shading onto the leaves.
                    half3 light=EveningLeafLight(.17h+.55h*i.normal.w,.38h+.55h*n.y,sun);
                    half contact=.61h+.39h*saturate(i.tint.g*3.1h);
                    half3 green=leaves*half3(1.77h,1.72h,.88h);
                    result=lerp(result,green*light*contact,cover);
                }
                UNITY_BRANCH if(i.waterline.y>.5 && i.waterline.x<2.25)
                {
                    half grain=dot(stone.rgb,half3(.29h,.57h,.14h));
                    result=CanyonWetStone(result,grain,i.stone.xz*float2(1/.029,1/.031),
                                          i.waterline.x,saturate(i.waterline.y-1));
                }
                UNITY_APPLY_FOG(i.fogCoord,result);
                return fixed4(result,1);
            }
            ENDCG
        }
    }
    Fallback Off
}
