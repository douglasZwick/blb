Shader "BLB/TileOutliner"
{
    // Applies a one-cell-aware outline to sprites. The tile grid texture supplies
    // geometry and type data; neighbouring cells extend or trim polygon edges.
    Properties
    {
        [PerRendererData] _MainTex("Sprite Texture", 2D) = "white" {}
        [PerRendererData] _AlphaTex("External Alpha", 2D) = "white" {}
        _Color("Tint", Color) = (1, 1, 1, 1)
        _TileGridTex("Tile Grid", 2D) = "black" {}
        _TileGridStartPosition("Tile Grid Start Position", Vector) = (0, 0, 0, 0)
        [PerRendererData] _TileWorldPositionOffset("Tile World Position Offset", Vector) = (0, 0, 0, 0)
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
            #define FLOAT_EQ(a, b) (abs((a) - (b)) < 1e-5)
            #define FLOAT_EQ_STEP(a, b) (1.0 - step(1e-5, abs((a) - (b))))

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float2 uv : TEXCOORD0;
                float4 vertex : SV_POSITION;
                float2 worldPosition : TEXCOORD1;
                fixed4 color : COLOR;
            };

            static const float MAX_DISTANCE = float(1e6);
            static const float BG_OUTLINE_ALPHA_CAP = 0.1;
            static const float SOLID_OUTLINE_ALPHA_CAP = 1.0;
            sampler2D _MainTex;
            sampler2D _AlphaTex;
            fixed4 _Color;
            // Tile data channels: R is shape type, G is path index, B is solid-vs-background depth.
            sampler2D _TileGridTex;
            float4 _TileGridTex_TexelSize;
            float2 _TileGridStartPosition;
            float2 _TileWorldPositionOffset;

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.worldPosition = mul(unity_ObjectToWorld, v.vertex).xy + _TileWorldPositionOffset;
                o.color = v.color;
                return o;
            }

            // Signed distance to a polygon whose points are supplied in local cell space.
            // The sign is negative inside, positive outside, and follows standard polygon winding.
            // Taken from https://iquilezles.org/articles/distfunctions2d/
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

                    // Crossing-test factors determine whether p is inside the polygon.
                    bool3 c = bool3(p.y >= v[i].y, p.y < v[j].y, e.x * w.y > e.y * w.x);
                    if (all(c) || all(!c)) s *= -1.0;
                }

                return s * sqrt(d);
            }

            // Fetch one tile using centered texel UVs; out-of-grid coordinates are transparent.
            float4 getTile(float2 cellcoord)
            {
                if (any(cellcoord < 0.0) || any(cellcoord >= _TileGridTex_TexelSize.zw)) {
                    return float4(0.0, 0.0, 0.0, 0.0);
                }

                float2 tileUv = (cellcoord + 0.5) * _TileGridTex_TexelSize.xy;
                return tex2D(_TileGridTex, tileUv);
            }

            // If tile is solid/slope/falseSolid. Ie not a bg tile
            bool isTileSolid(float2 cellcoord)
            {
                return getTile(cellcoord).b < 0.001;
            }

            // If the tiles path is the same as the one passed in.
            bool isTileValidPath(float4 tile, float pathIndex)
            {
                return FLOAT_EQ(tile.g, pathIndex);
            }

            bool isTileValidType(float4 tile, float typeValue)
            {
                return FLOAT_EQ(tile.r, typeValue);
            }

            // Append a pair of points for the straight portion or corner of a tile polygon.
            void appendPoly(inout int index, inout float2 polyPoints[POLYGON_MAX_POINTS], float2 a, float2 b)
            {
                polyPoints[index++] = a;
                polyPoints[index++] = b;
            }

            // Add a cell corner, extending it only when a compatible adjacent tile shares this outline.
            void appendCorner(float2 cellcoord, float4 currentTile, float2 direction,
                inout float2 polyPoints[POLYGON_MAX_POINTS], inout int index)
            {
                const float pathIndex = currentTile.g;
                const float isCenterBg = currentTile.b;
                float4 tile = getTile(cellcoord + direction);
                // Diagonal direction selects the neighboring slope type that can continue this corner.
                float slopeType = direction.y < 0.0
                    ? (direction.x < 0.0 ? 4.0 : 3.0)
                    : (direction.x > 0.0 ? 2.0 : 5.0);

                if (isTileValidPath(tile, pathIndex) &&
                    (isTileValidType(tile, 1.0) || isTileValidType(tile, slopeType)) && tile.b <= isCenterBg)
                {
                    float2 xEdge = float2(direction.x * 1.5, direction.y * 0.5);
                    float2 yEdge = float2(direction.x * 0.5, direction.y * 1.5);
                    if (direction.x * direction.y > 0.0)
                        appendPoly(index, polyPoints, xEdge, yEdge);
                    else
                        appendPoly(index, polyPoints, yEdge, xEdge);
                }
                else
                {
                    polyPoints[index++] = direction * 0.5;
                }
            }

            float2 rotateEdgePoint(float2 edgePoint, float2 direction)
            {
                float2 tangent = float2(-direction.y, direction.x);
                return tangent * edgePoint.x - direction * edgePoint.y;
            }

            // Append the two points for one side of the tile polygon.
            // The edge starts as the bottom edge of the current cell (-0.5, -0.5) to
            // (0.5, -0.5), then neighbor tile data moves the endpoints inward or outward.
            // Afterward, rotateEdgePoint transforms this bottom-edge frame into the requested
            // cardinal direction. Compatible neighbors share the current path and are not
            // background relative to the current tile, allowing their geometry to continue.
            void appendEdge(float2 cellcoord, float4 currentTile, float2 direction,
                inout float2 polyPoints[POLYGON_MAX_POINTS], inout int index)
            {
                const float pathIndex = currentTile.g;
                const float isCenterBg = currentTile.b;
                float4 tile = getTile(cellcoord + direction);
                float typeValue = tile.r;

                // Rotate the neighboring slope type into the bottom-edge frame before comparing it.
                if (direction.x > 0.0)
                {
                    if (isTileValidType(tile, 2.0)) typeValue = 3.0;
                    else if (isTileValidType(tile, 3.0)) typeValue = 4.0;
                    else if (isTileValidType(tile, 4.0)) typeValue = 0.0;
                }
                else if (direction.y > 0.0)
                {
                    if (isTileValidType(tile, 5.0)) typeValue = 3.0;
                    else if (isTileValidType(tile, 2.0)) typeValue = 4.0;
                    else if (isTileValidType(tile, 3.0) || isTileValidType(tile, 4.0)) typeValue = 0.0;
                }
                else if (direction.x < 0.0)
                {
                    if (isTileValidType(tile, 4.0)) typeValue = 3.0;
                    else if (isTileValidType(tile, 5.0)) typeValue = 4.0;
                    else if (isTileValidType(tile, 3.0)) typeValue = 0.0;
                }

                float2 a = float2(-0.5, -0.5);
                float2 b = float2(0.5, -0.5);
                if (isTileValidPath(tile, pathIndex) && tile.b <= isCenterBg)
                {
                    if (isTileValidType(tile, 1.0))
                    {
                        a = float2(-0.5, -1.5);
                        b = float2(0.5, -1.5);
                    }
                    else if (FLOAT_EQ(typeValue, 3.0))
                    {
                        a = float2(-0.5, -1.5);
                        b = float2(0.5, -0.5);
                    }
                    else if (FLOAT_EQ(typeValue, 4.0))
                    {
                        a = float2(-0.5, -0.5);
                        b = float2(0.5, -1.5);
                    }
                }

                appendPoly(index, polyPoints,
                    rotateEdgePoint(a, direction), rotateEdgePoint(b, direction));
            }

            // Build the outline polygon for one of the four diagonal slope orientations.
            void getSdfPolygonFromSlope(float4 currentTile, float2 cellcoord, inout float2 polyPoints[POLYGON_MAX_POINTS], inout int index)
            {
                index = 0;
                if (isTileValidType(currentTile, 2.0))
                {
                    appendCorner(cellcoord, currentTile, float2(-1.0, -1.0), polyPoints, index);
                    appendEdge(cellcoord, currentTile, float2(0.0, -1.0), polyPoints, index);
                    appendPoly(index, polyPoints, float2(0.5, -0.5), float2(-0.5, 0.5));
                    appendEdge(cellcoord, currentTile, float2(-1.0, 0.0), polyPoints, index);
                }
                else if (isTileValidType(currentTile, 3.0))
                {
                    appendCorner(cellcoord, currentTile, float2(-1.0, 1.0), polyPoints, index);
                    appendEdge(cellcoord, currentTile, float2(-1.0, 0.0), polyPoints, index);
                    appendPoly(index, polyPoints, float2(-0.5, -0.5), float2(0.5, 0.5));
                    appendEdge(cellcoord, currentTile, float2(0.0, 1.0), polyPoints, index);
                }
                else if (isTileValidType(currentTile, 4.0))
                {
                    appendCorner(cellcoord, currentTile, float2(1.0, 1.0), polyPoints, index);
                    appendEdge(cellcoord, currentTile, float2(0.0, 1.0), polyPoints, index);
                    appendPoly(index, polyPoints, float2(-0.5, 0.5), float2(0.5, -0.5));
                    appendEdge(cellcoord, currentTile, float2(1.0, 0.0), polyPoints, index);
                }
                else if (isTileValidType(currentTile, 5.0))
                {
                    appendCorner(cellcoord, currentTile, float2(1.0, -1.0), polyPoints, index);
                    appendEdge(cellcoord, currentTile, float2(1.0, 0.0), polyPoints, index);
                    appendPoly(index, polyPoints, float2(0.5, 0.5), float2(-0.5, -0.5));
                    appendEdge(cellcoord, currentTile, float2(0.0, -1.0), polyPoints, index);
                }
            }

            // Build the eight-segment outline polygon for a square/solid tile.
            void getSdfPolygonFromSquare(float4 currentTile, float2 cellcoord, inout float2 polyPoints[POLYGON_MAX_POINTS], inout int index)
            {
                index = 0;
                appendCorner(cellcoord, currentTile, float2(-1.0, -1.0), polyPoints, index);
                appendEdge(cellcoord, currentTile, float2(0.0, -1.0), polyPoints, index);
                appendCorner(cellcoord, currentTile, float2(1.0, -1.0), polyPoints, index);
                appendEdge(cellcoord, currentTile, float2(1.0, 0.0), polyPoints, index);
                appendCorner(cellcoord, currentTile, float2(1.0, 1.0), polyPoints, index);
                appendEdge(cellcoord, currentTile, float2(0.0, 1.0), polyPoints, index);
                appendCorner(cellcoord, currentTile, float2(-1.0, 1.0), polyPoints, index);
                appendEdge(cellcoord, currentTile, float2(-1.0, 0.0), polyPoints, index);
            }

            // R == 1 selects a square contour; all other non-empty types are slope contours.
            void getSdfPolygon(float4 currentTile, float2 cellcoord, out float2 polyPoints[POLYGON_MAX_POINTS], out int index)
            {
                index = 0;
                for (int i = 0; i < POLYGON_MAX_POINTS; i++)
                    polyPoints[i] = float2(0.0, 0.0);
                
                if (FLOAT_EQ(currentTile.r, 1.0))
                    getSdfPolygonFromSquare(currentTile, cellcoord, polyPoints, index);
                else
                    getSdfPolygonFromSlope(currentTile, cellcoord, polyPoints, index);
            }

            // Convert a world-space pixel position into tile data and a local signed distance.
            float sdAtWorldPosition(float2 worldPosition, out float outlineAlpha)
            {
                float2 gridPosition = worldPosition + 0.5 - _TileGridStartPosition;
                float2 cellCoord = floor(gridPosition);
                // SDF points are in cell-local range [-0.5, 0.5].
                float2 gridCellUv = gridPosition - cellCoord - 0.5;

                float4 currentTile = getTile(cellCoord);
                
                // R <= 0.01 means there is no drawable shape in this cell.
                if (currentTile.r <= 0.01)
                {
                    outlineAlpha = 0.0;
                    return MAX_DISTANCE;
                }
                
                // Get the alpha for the outline from the tile type. 1 = bg 0 = solid
                outlineAlpha = lerp(SOLID_OUTLINE_ALPHA_CAP, BG_OUTLINE_ALPHA_CAP, currentTile.b);
                
                float2 polyPoints[POLYGON_MAX_POINTS];
                int pointCount;
                getSdfPolygon(currentTile, cellCoord, polyPoints, pointCount);
                return sdPolygon(polyPoints, gridCellUv, pointCount);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float outlineAlpha = 1;
                float d = sdAtWorldPosition(i.worldPosition, outlineAlpha);
                // Fade the outside softly while still clipping fully beyond the 0.01-unit edge region.
                float alpha = smoothstep(-0.01, 0.00, -d);
                // Scale the inner fade to at least one screen pixel so thin outlines remain visible when zoomed out.
                float innerFadeWidth = max(0.05, fwidth(d));
                alpha = min(alpha, smoothstep(-0.06 - innerFadeWidth, -0.06, d));
                // Brighten the region nearest the contour, while retaining a subtle fill.
                float value = smoothstep(-0.01, 0.05, -d) + 0.7;
                fixed4 outline = fixed4(value, value, value, min(alpha, outlineAlpha));
                // Get the sprite plus its tint and vertex color
                fixed4 sprite = tex2D(_MainTex, i.uv) * i.color * _Color;
                fixed4 result;
                result.a = outline.a + sprite.a * (1.0 - outline.a);
                // Combine premultiplied colors using source-over compositing: the outline
                // contributes outline.rgb * outline.a, while the sprite contributes only
                // through the fraction not covered by the outline, sprite.a * (1 - outline.a).
                // Because both premultiplied contributions are being added, divide by the
                // resulting alpha to store normalized RGB. The small maximum keeps this
                // safe for fully transparent pixels where both source alphas are zero.
                result.rgb = (outline.rgb * outline.a + sprite.rgb * sprite.a * (1.0 - outline.a)) / max(result.a, 1e-5);
                return result;
            }
            ENDCG
        }
    }
}
