// Opaque terrain for the built-in render pipeline. Land is textured with four tiling pixel-art ground textures
// (grass, meadow, stony ground, mountain rock) painted to match the building atlas. The mesh carries each
// corner's material weights in TEXCOORD2; the shader picks the texture per pixel by weight plus the texture's
// height (alpha), which gives crisp, uneven borders between materials instead of tile squares. The vertex colour
// is slope shading (and mountain paleness) scaled by 0.8 so it can brighten as well as darken.
// Meshes without TEXCOORD2 (water tiles, the footprint, brush and zone outlines) draw their plain vertex colour.
// TEXCOORD3.x is the tile's forest density: the forest is tinted only when the trees are hidden at far zoom
// (TreesView sets _MI_ForestTint). Receives real-time shadows from buildings and hills (D21); the ShadowCaster
// pass also puts the terrain in the depth texture that screen-space shadows need.
Shader "MarbleIron/TerrainVertexColor"
{
    Properties
    {
        _Grass ("Grass (RGB, height in A)", 2D) = "white" {}
        _Meadow ("Meadow (RGB, height in A)", 2D) = "white" {}
        _Stony ("Stony ground (RGB, height in A)", 2D) = "white" {}
        _Rock ("Mountain rock (RGB, height in A)", 2D) = "white" {}
        _TilesPerTexture ("Tiles per texture repeat", Float) = 4
        _HeightBlend ("Height blend", Range(0, 0.5)) = 0.18
        _ForestColor ("Far-zoom forest tint", Color) = (0.149, 0.322, 0.173, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            ZWrite On
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"

            sampler2D _Grass, _Meadow, _Stony, _Rock;
            float _TilesPerTexture, _HeightBlend;
            fixed4 _ForestColor;
            float _MI_ForestTint;   // global, 0 while trees are drawn

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float4 weights : TEXCOORD2;   // grass, meadow, stony, rock; all 0 = untextured
                float2 extra : TEXCOORD3;     // x: forest density 0-1
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float4 weights : TEXCOORD0;
                float3 world : TEXCOORD1;     // xz: texture coordinates, z: forest density
                SHADOW_COORDS(2)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
            #if !defined(UNITY_COLORSPACE_GAMMA)
                o.color.rgb = GammaToLinearSpace(o.color.rgb); // colours are authored in sRGB
            #endif
                o.weights = v.weights;
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.world = float3(wp.x, wp.z, v.extra.x);
                TRANSFER_SHADOW(o);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed3 col = i.color.rgb;
                float total = dot(i.weights, 1);
                if (total > 0.001)
                {
                    float2 uv = i.world.xy / _TilesPerTexture;
                    fixed4 g = tex2D(_Grass, uv), m = tex2D(_Meadow, uv), s = tex2D(_Stony, uv), r = tex2D(_Rock, uv);
                    float4 present = step(0.02, i.weights);
                    float4 score = i.weights + float4(g.a, m.a, s.a, r.a) * _HeightBlend * present;
                    float best = max(max(score.x, score.y), max(score.z, score.w));
                    float4 bw = saturate((score - best + 0.04) / 0.04) * present;
                    bw /= max(dot(bw, 1), 1e-4);
                    fixed3 albedo = g.rgb * bw.x + m.rgb * bw.y + s.rgb * bw.z + r.rgb * bw.w;
                    col = albedo * col * 1.25;   // vertex colour carries shading x 0.8
                    col = lerp(col, _ForestColor.rgb, saturate(_MI_ForestTint) * saturate(i.world.z * 2.5) * 0.85);
                }
                // Shadow only darkens: the baked slope shading already accounts for the sun.
                half shadow = SHADOW_ATTENUATION(i);
                return fixed4(col * lerp(0.62, 1.0, shadow), 1);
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
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { V2F_SHADOW_CASTER; };
            v2f vert(appdata v) { v2f o; TRANSFER_SHADOW_CASTER_NORMALOFFSET(o) return o; }
            float4 frag(v2f i) : SV_Target { SHADOW_CASTER_FRAGMENT(i) }
            ENDCG
        }
    }
}
