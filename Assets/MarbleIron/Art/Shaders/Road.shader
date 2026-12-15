// Roads (D24) for the built-in render pipeline: packed earth in the building atlas's earth tones, drawn over the
// terrain on one ground-hugging quad per road tile (RoadsView). The road's shape is worked out per pixel from the
// tile's neighbour mask, so straights, curved corners, junctions, crossings and dead ends join up by themselves:
//  - TEXCOORD0 is the position inside the tile (0-1), TEXCOORD1.x the mask (RoadMap bits: 1 +X, 2 +Z, 4 -X, 8 -Z),
//    TEXCOORD1.y 1 on a ford.
//  - A corner (two neighbours at right angles) is a quarter circle round the tile corner between them, so a
//    road turns in a curve and a diagonal staircase of tiles reads as a winding lane. Otherwise the road is the
//    union of a line along X and one along Z, with a rounded fillet where they meet.
//  - The edge moves in and out by the road texture's alpha (edge noise), so the verge is ragged, with a darker
//    rim. Two cart ruts run along the road at a fixed distance from its centre line, round the curves too.
//  - On a ford the road is stepping stones (Road_Ford, alpha 0 between stones shows the water under it).
// The shape is snapped to the texture's texel grid (128 per tile), so edges are crisp pixel art like the ground
// textures. The vertex colour is the terrain's slope shading (x 0.8), so roads shade with the ground under them.
// Receives shadows like the terrain; casts none.
Shader "MarbleIron/Road"
{
    Properties
    {
        _Dirt ("Road surface (RGB, edge noise in A)", 2D) = "white" {}
        _Ford ("Ford stepping stones (RGB, stone mask in A)", 2D) = "white" {}
        _TilesPerTexture ("Tiles per texture repeat", Float) = 4
        _HalfWidth ("Half width (tiles)", Range(0.1, 0.45)) = 0.27
        _Jag ("Edge raggedness (tiles)", Range(0, 0.2)) = 0.12
        _Rim ("Dark rim width (tiles)", Range(0, 0.1)) = 0.03
        _RimDark ("Rim brightness", Range(0, 1)) = 0.82
        _Rut ("Rut distance from centre (tiles)", Range(0, 0.3)) = 0.11
        _RutWidth ("Rut half width (tiles)", Range(0, 0.06)) = 0.02
        _RutDark ("Rut brightness", Range(0, 1)) = 0.86
        _Fillet ("Junction rounding", Range(0.01, 0.3)) = 0.14
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            ZWrite On
            Cull Off
            Offset -1, -1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"

            sampler2D _Dirt, _Ford;
            float _TilesPerTexture, _HalfWidth, _Jag, _Rim, _RimDark, _Rut, _RutWidth, _RutDark, _Fillet;

            struct appdata
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 local : TEXCOORD0;   // position in the tile, 0-1
                float2 road : TEXCOORD1;    // x: neighbour mask 0-15, y: 1 on a ford
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float4 local : TEXCOORD0;   // xy: in the tile, zw: world xz
                float2 road : TEXCOORD1;
                SHADOW_COORDS(2)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
            #if !defined(UNITY_COLORSPACE_GAMMA)
                o.color.rgb = GammaToLinearSpace(o.color.rgb);   // colours are authored in sRGB
            #endif
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.local = float4(v.local, wp.x, wp.z);
                o.road = v.road;
                TRANSFER_SHADOW(o);
                return o;
            }

            float Bit(float mask, float bit) { return step(0.5, frac(floor(mask / bit + 0.01) * 0.5)); }

            /// Distance from p (in the tile) to the road's centre line.
            float RoadDistance(float2 p, float mask)
            {
                float e = Bit(mask, 1), n = Bit(mask, 2), w = Bit(mask, 4), s = Bit(mask, 8);
                float h = max(e, w), v = max(n, s);
                if (e + n + w + s == 2 && h * v > 0.5)
                {
                    // A corner: a quarter circle of radius 0.5 round the tile corner between the two neighbours.
                    return abs(length(p - float2(e, n)) - 0.5);
                }
                float2 hx = float2(lerp(0.5, 0.0, w), lerp(0.5, 1.0, e));
                float2 vz = float2(lerp(0.5, 0.0, s), lerp(0.5, 1.0, n));
                float dh = length(float2(p.x - clamp(p.x, hx.x, hx.y), p.y - 0.5));
                float dv = length(float2(p.x - 0.5, p.y - clamp(p.y, vz.x, vz.y)));
                if (h * v > 0.5)
                {
                    float k = _Fillet, f = max(k - abs(dh - dv), 0) / k;
                    return min(dh, dv) - f * f * k * 0.25;   // smooth minimum: a rounded junction
                }
                return v > 0.5 ? dv : dh;   // a lone tile (no neighbours) is a round patch
            }

            fixed4 frag(v2f i) : SV_Target
            {
                const float texels = 128.0;   // texels per tile at 4 tiles a repeat
                float2 p = (floor(saturate(i.local.xy) * 0.99999 * texels) + 0.5) / texels;
                float2 uv = i.local.zw / _TilesPerTexture;   // point sampled, like the ground textures
                float d = RoadDistance(p, i.road.x);
                fixed4 dirt = tex2D(_Dirt, uv);
                float edge = _HalfWidth + (dirt.a - 0.5) * _Jag;
                clip(edge - d);
                fixed3 albedo = dirt.rgb;
                if (i.road.y > 0.5)
                {
                    fixed4 ford = tex2D(_Ford, uv);
                    clip(ford.a - 0.5);
                    albedo = ford.rgb;
                }
                else if (abs(d - _Rut) < _RutWidth) albedo *= _RutDark;
                if (d > edge - _Rim) albedo *= _RimDark;
                fixed3 col = albedo * i.color.rgb * 1.25;   // vertex colour carries the slope shading x 0.8
                half shadow = SHADOW_ATTENUATION(i);
                return fixed4(col * lerp(0.62, 1.0, shadow), 1);
            }
            ENDCG
        }
    }
}
