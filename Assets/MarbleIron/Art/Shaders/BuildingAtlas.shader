// Buildings, fields and trees for the built-in render pipeline. Every model shares one material and one
// atlas (D21), so the whole town can batch. Each vertex carries the atlas slot of its texture in TEXCOORD1;
// TEXCOORD0 is the original tiling UV, repeated inside the slot with frac() so the pixel-art textures look
// exactly as authored. Slots have wrapped margins, so point sampling with mipmaps has no seams.
// Lit by the main directional light with real-time shadows, plus flat ambient. Faces are lit from the side
// the camera sees (the source models are double-sided), so culling is off.
Shader "MarbleIron/BuildingAtlas"
{
    Properties
    {
        _MainTex ("Atlas", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float4 slot : TEXCOORD1;   // atlas rect: x, y, width, height (0-1, origin bottom left)
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 slot : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float3 worldPos : TEXCOORD3;
                fixed4 color : COLOR;
                SHADOW_COORDS(4)
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.slot = v.slot;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.color = v.color;
            #if !defined(UNITY_COLORSPACE_GAMMA)
                o.color.rgb = GammaToLinearSpace(o.color.rgb);   // vertex colours are authored in sRGB
            #endif
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Repeat the texture inside its slot. Gradients come from the unwrapped coordinate, so
                // the frac() seam doesn't pick a tiny mip level.
                float2 local = i.uv * i.slot.zw;
                float2 atlasUv = i.slot.xy + frac(i.uv) * i.slot.zw;
                fixed3 albedo = tex2Dgrad(_MainTex, atlasUv, ddx(local), ddy(local)).rgb * i.color.rgb;

                float3 n = normalize(i.normal);
                float3 toCamera = UnityWorldSpaceViewDir(i.worldPos);
                if (unity_OrthoParams.w > 0.5) toCamera = UNITY_MATRIX_V[2].xyz;    // orthographic: the view matrix's z row points back at the camera
                n = dot(n, toCamera) < 0 ? -n : n;

                half shadow = SHADOW_ATTENUATION(i);
                half ndl = saturate(dot(n, _WorldSpaceLightPos0.xyz));
                half3 light = _LightColor0.rgb * ndl * shadow + ShadeSH9(half4(n, 1));
                return fixed4(albedo * light, 1);
            }
            ENDCG
        }

        Pass
        {
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f { V2F_SHADOW_CASTER; };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
                return o;
            }
            float4 frag(v2f i) : SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
}
