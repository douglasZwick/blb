Shader "BLB/TileOutliner"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        [PerRendererData] _AlphaTex("External Alpha", 2D) = "white" {}
        _Color("Tint", Color) = (1, 1, 1, 1)
        [PerRendererData] _SdfPackedPoints("Packed SDF Points", Vector) = (0, 0, 0, 0)
        [PerRendererData] _SdfPolygonMetadata("SDF Polygon Metadata", Vector) = (0, 0, 0, 0)
        [PerRendererData] _TileGridAnchor("Tile Grid Anchor", Vector) = (0, 0, 0, 0)
        [PerRendererData] _TileUsesGridAnchor("Use Tile Grid Anchor", Float) = 0
        _UseVertexSdfData("Use Vertex SDF Data", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "CanUseSpriteAtlas" = "True" }

        Cull Off
        ZWrite Off
        ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA

            #include "UnityCG.cginc"

            #define POLYGON_MAX_POINTS 16

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 sdfPackedPoints : TEXCOORD1;
                float4 sdfPolygonMetadata : TEXCOORD2;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 vertex : SV_POSITION;
                float2 worldPosition : TEXCOORD1;
                float4 sdfPackedPoints : TEXCOORD2;
                float4 sdfPolygonMetadata : TEXCOORD3;
                fixed4 color : COLOR;
            };

            static const float MAX_DISTANCE = float(1e6);
            static const float BG_OUTLINE_ALPHA_CAP = 0.1;
            static const float SOLID_OUTLINE_ALPHA_CAP = 1.0;
            sampler2D _MainTex;
            sampler2D _AlphaTex;
            fixed4 _Color;
            float4 _SdfPackedPoints;
            float4 _SdfPolygonMetadata;
            float2 _TileGridAnchor;
            float _TileUsesGridAnchor;
            float _UseVertexSdfData;

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                float2 worldVertexOffset = mul((float3x3)unity_ObjectToWorld, v.vertex.xyz).xy;
                o.worldPosition = _TileUsesGridAnchor > 0.5
                    ? worldVertexOffset + _TileGridAnchor
                    : mul(unity_ObjectToWorld, v.vertex).xy;
                o.sdfPackedPoints = v.sdfPackedPoints;
                o.sdfPolygonMetadata = v.sdfPolygonMetadata;
                o.color = v.color;
                return o;
            }

            float sdPolygon(float2 v[POLYGON_MAX_POINTS], float2 p, int count)
            {
                float d = dot(p - v[0], p - v[0]);
                float s = 1.0;

                for (int i = 0, j = count - 1; i < count; j = i, i++)
                {
                    float2 e = v[j] - v[i];
                    float2 w = p - v[i];
                    float2 b = w - e * clamp(dot(w, e) / max(dot(e, e), 0.0001), 0.0, 1.0);
                    d = min(d, dot(b, b));

                    bool3 c = bool3(p.y >= v[i].y, p.y < v[j].y, e.x * w.y > e.y * w.x);
                    if (all(c) || all(!c)) s *= -1.0;
                }

                return s * sqrt(d);
            }

            float sdAtWorldPosition(float2 worldPosition, float4 vertexPackedPoints,
                float4 vertexPolygonMetadata, out float outlineAlpha)
            {
                float2 cellCoord = floor(worldPosition + 0.5);
                float2 gridCellUv = worldPosition - cellCoord;
                float4 packedPoints = _UseVertexSdfData > 0.5
                    ? vertexPackedPoints
                    : _SdfPackedPoints;
                float4 metadata = _UseVertexSdfData > 0.5
                    ? vertexPolygonMetadata
                    : _SdfPolygonMetadata;
                int pointCount = (int)metadata.r;
                if (pointCount <= 0)
                {
                    outlineAlpha = 0.0;
                    return MAX_DISTANCE;
                }

                outlineAlpha = lerp(SOLID_OUTLINE_ALPHA_CAP, BG_OUTLINE_ALPHA_CAP, metadata.g);
                float2 polyPoints[POLYGON_MAX_POINTS];
                for (int pointIndex = 0; pointIndex < pointCount; pointIndex++)
                {
                    int groupIndex = pointIndex / 4;
                    int withinGroupIndex = pointIndex % 4;
                    float packedGroup = groupIndex == 0 ? packedPoints.r :
                        (groupIndex == 1 ? packedPoints.g :
                        (groupIndex == 2 ? packedPoints.b : packedPoints.a));
                    float pointBits = fmod(floor(packedGroup / exp2(withinGroupIndex * 4)), 16.0);
                    float x = fmod(pointBits, 4.0);
                    float y = floor(pointBits / 4.0);
                    polyPoints[pointIndex] = float2(x, y) - 1.5;
                }
                return sdPolygon(polyPoints, gridCellUv, pointCount);
            }

            fixed4 sampleSprite(float2 uv)
            {
                fixed4 sprite = tex2D(_MainTex, uv);
                #if ETC1_EXTERNAL_ALPHA
                sprite.a = tex2D(_AlphaTex, uv).r;
                #endif
                return sprite;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float outlineAlpha = 1;
                float d = sdAtWorldPosition(i.worldPosition, i.sdfPackedPoints, i.sdfPolygonMetadata, outlineAlpha);
                float pixelWidth = max(fwidth(d), 1e-5);
                float outlineWidth = max(0.11, pixelWidth * 1.5);
                float alpha = min(
                    1.0 - smoothstep(-pixelWidth * 0.5, pixelWidth * 0.5, d),
                    smoothstep(-outlineWidth - pixelWidth * 0.5, -outlineWidth + pixelWidth * 0.5, d));
                float value = smoothstep(-0.01, 0.05, -d) + 0.7;
                fixed4 outline = fixed4(value, value, value, min(alpha, outlineAlpha));
                fixed4 sprite = sampleSprite(i.uv) * i.color * _Color;
                fixed4 result;
                result.a = outline.a + sprite.a * (1.0 - outline.a);
                result.rgb = (outline.rgb * outline.a + sprite.rgb * sprite.a * (1.0 - outline.a)) / max(result.a, 1e-5);
                return result;
            }
            ENDCG
        }
    }
}
