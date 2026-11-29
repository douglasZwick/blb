/***************************************************
Authors:        Brenden Epp
Last Updated:   11/15/2026

Copyright 2018-2026, DigiPen Institute of Technology
***************************************************/

using System;
using System.Collections.Generic;
using NewestFileData;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;

public class TileOutlineRenderer : MonoBehaviour
{
  static readonly int s_SdfPackedPointsId = Shader.PropertyToID("_SdfPackedPoints");
  static readonly int s_SdfPolygonMetadataId = Shader.PropertyToID("_SdfPolygonMetadata");
  static readonly int s_TileGridAnchorId = Shader.PropertyToID("_TileGridAnchor");
  static readonly int s_TileUsesGridAnchorId = Shader.PropertyToID("_TileUsesGridAnchor");
  static readonly int s_UseVertexSdfDataId = Shader.PropertyToID("_UseVertexSdfData");
  static readonly int s_MainTexId = Shader.PropertyToID("_MainTex");
  static readonly int s_AlphaTexId = Shader.PropertyToID("_AlphaTex");

  const int c_MaxPolygonPoints = 16;
  const int c_ChunkSize = 16;

  struct TileData
  {
    public int Type;
    public List<Vector2Int> Path;
    public bool IsBg;
  }

  struct PolygonBuilder
  {
    public ulong PackedPoints;
    public int PointCount;

    public void Add(Vector2 point)
    {
      var x = Mathf.RoundToInt(point.x + 1.5f);
      var y = Mathf.RoundToInt(point.y + 1.5f);
      var pointBits = x | (y << 2);
      PackedPoints |= (ulong)pointBits << (PointCount * 4);
      PointCount++;
    }

    public void Add(Vector2 a, Vector2 b)
    {
      Add(a);
      Add(b);
    }
  }

  struct PolygonData
  {
    public ulong PackedPoints;
    public int PointCount;
    public bool IsBg;

    public Vector4 PackedPointGroups => new(
      (float)(PackedPoints & 0xFFFF),
      (float)((PackedPoints >> 16) & 0xFFFF),
      (float)((PackedPoints >> 32) & 0xFFFF),
      (float)((PackedPoints >> 48) & 0xFFFF));

    public Vector4 Metadata => new(PointCount, IsBg ? 1 : 0, 0, 0);
  }

  struct RendererState
  {
    public Material Material;
    public MaterialPropertyBlock PropertyBlock;
    public bool Enabled;

    public RendererState(Material material, MaterialPropertyBlock propertyBlock, bool enabled)
    {
      Material = material;
      PropertyBlock = propertyBlock;
      Enabled = enabled;
    }
  }

  readonly struct TextureKey : IEquatable<TextureKey>
  {
    public readonly Texture2D Texture;
    public readonly Texture2D AlphaTexture;

    public TextureKey(Texture2D texture, Texture2D alphaTexture)
    {
      Texture = texture;
      AlphaTexture = alphaTexture;
    }

    public bool Equals(TextureKey other)
    {
      return Texture == other.Texture && AlphaTexture == other.AlphaTexture;
    }

    public override bool Equals(object obj)
    {
      return obj is TextureKey other && Equals(other);
    }

    public override int GetHashCode()
    {
      unchecked
      {
        return ((Texture != null ? Texture.GetHashCode() : 0) * 397) ^
          (AlphaTexture != null ? AlphaTexture.GetHashCode() : 0);
      }
    }
  }

  readonly struct ChunkRenderKey : IEquatable<ChunkRenderKey>
  {
    public readonly Vector2Int Coordinate;
    public readonly int SortingLayerId;
    public readonly int SortingOrder;

    public ChunkRenderKey(Vector2Int coordinate, int sortingLayerId, int sortingOrder)
    {
      Coordinate = coordinate;
      SortingLayerId = sortingLayerId;
      SortingOrder = sortingOrder;
    }

    public bool Equals(ChunkRenderKey other)
    {
      return Coordinate == other.Coordinate &&
        SortingLayerId == other.SortingLayerId &&
        SortingOrder == other.SortingOrder;
    }

    public override bool Equals(object obj)
    {
      return obj is ChunkRenderKey other && Equals(other);
    }

    public override int GetHashCode()
    {
      unchecked
      {
        var hash = Coordinate.GetHashCode();
        hash = (hash * 397) ^ SortingLayerId;
        return (hash * 397) ^ SortingOrder;
      }
    }
  }

  sealed class SpriteGeometry
  {
    public readonly Vector2[] Vertices;
    public readonly Vector2[] Uvs;
    public readonly ushort[] Triangles;

    public SpriteGeometry(Sprite sprite)
    {
      Vertices = sprite.vertices;
      Uvs = sprite.uv;
      Triangles = sprite.triangles;
    }
  }

  sealed class ChunkMeshBuilder
  {
    public readonly List<Vector3> Vertices = new();
    public readonly List<Vector2> Uvs = new();
    public readonly List<Vector4> PackedPoints = new();
    public readonly List<Vector4> Metadata = new();
    public readonly List<Color32> Colors = new();
    public readonly Dictionary<TextureKey, List<int>> Triangles = new();
  }

  sealed class ChunkRender
  {
    public GameObject GameObject;
    public Mesh Mesh;
  }

  [SerializeField] TileGrid m_TileGrid;
  [SerializeField] Shader m_TileOutlinerShader;

  Material m_Material;
  MaterialPropertyBlock m_PropertyBlock;
  Transform m_ChunkRoot;
  Transform m_ChunkBuildTransform;
  readonly Dictionary<Vector2Int, TileData> m_Tiles = new();
  readonly Dictionary<Vector2Int, PolygonData> m_Polygons = new();
  readonly Dictionary<Vector2Int, SpriteRenderer> m_RenderersByCell = new();
  readonly Dictionary<Vector2Int, HashSet<Vector2Int>> m_StaticCellsByChunk = new();
  readonly HashSet<Vector2Int> m_StaticCells = new();
  readonly Dictionary<SpriteRenderer, RendererState> m_OriginalRendererStates = new();
  readonly HashSet<SpriteRenderer> m_ActiveRenderers = new();
  readonly Dictionary<Sprite, SpriteGeometry> m_SpriteGeometry = new();
  readonly Dictionary<TextureKey, Material> m_TextureMaterials = new();
  readonly Dictionary<ChunkRenderKey, ChunkRender> m_ChunkRenders = new();
  readonly HashSet<Vector2Int> m_ChangedTiles = new();
  readonly HashSet<Vector2Int> m_DirtyPolygonTiles = new();
  readonly HashSet<Vector2Int> m_DirtyChunkCoordinates = new();
  readonly List<SpriteRenderer> m_RemovedRenderers = new();
  readonly List<ChunkRenderKey> m_RemovedChunkKeys = new();
  readonly List<Vector2Int> m_ChunkCoordinates = new();
  bool m_IsGridDirty;
  bool m_FullRebuildDirty = true;

  void Awake()
  {
    if (m_TileGrid == null)
      m_TileGrid = GetComponentInParent<TileGrid>();

    if (m_TileGrid == null)
    {
      Debug.LogError("TileOutlineRenderer requires a TileGrid in its parent hierarchy.", this);
      enabled = false;
      return;
    }

    if (m_TileOutlinerShader == null)
      m_TileOutlinerShader = Shader.Find("BLB/TileOutliner");

    if (m_TileOutlinerShader == null)
    {
      Debug.LogError("Could not find the BLB/TileOutliner shader.", this);
      enabled = false;
      return;
    }

    m_Material = new Material(m_TileOutlinerShader)
    {
      name = "Tile Outliner Dynamic Tiles",
    };
    m_Material.SetFloat(s_UseVertexSdfDataId, 0);
    m_PropertyBlock = new MaterialPropertyBlock();
  }

  void OnEnable()
  {
    if (m_TileGrid == null || m_Material == null)
      return;

    m_TileGrid.TileChanged += OnTileChanged;
    m_TileGrid.GridRebuilt += OnGridRebuilt;
    MarkGridDirty();
  }

  void OnDisable()
  {
    if (m_TileGrid != null)
    {
      m_TileGrid.TileChanged -= OnTileChanged;
      m_TileGrid.GridRebuilt -= OnGridRebuilt;
    }

    foreach (var entry in m_OriginalRendererStates)
      RestoreOriginalRenderer(entry.Key);
    m_OriginalRendererStates.Clear();
    m_RenderersByCell.Clear();
    m_StaticCells.Clear();
    m_StaticCellsByChunk.Clear();
    m_Tiles.Clear();
    m_Polygons.Clear();
    m_ChangedTiles.Clear();
    m_DirtyPolygonTiles.Clear();
    m_DirtyChunkCoordinates.Clear();
    DestroyChunkRenders();
  }

  void OnDestroy()
  {
    DestroyChunkRenders();
    foreach (var material in m_TextureMaterials.Values)
      Destroy(material);
    m_TextureMaterials.Clear();
    Destroy(m_Material);
  }

  void LateUpdate()
  {
    if (!m_IsGridDirty)
      return;

    if (m_FullRebuildDirty)
      RebuildAll();
    else
      RebuildChangedTiles();

    m_IsGridDirty = false;
    m_FullRebuildDirty = false;
  }

  void OnTileChanged(Vector2Int tileIndex)
  {
    m_ChangedTiles.Add(tileIndex);
    m_IsGridDirty = true;
  }

  void OnGridRebuilt()
  {
    MarkGridDirty();
  }

  void MarkGridDirty()
  {
    m_FullRebuildDirty = true;
    m_IsGridDirty = true;
  }

  static bool IsIncludedTileType(TileType tileType)
  {
    return tileType == TileType.SOLID ||
      tileType == TileType.SLOPE ||
      tileType == TileType.FALSE_SOLID ||
      tileType == TileType.BG ||
      tileType == TileType.BG_SLOPE;
  }

  static bool IsBgTileType(TileType tileType)
  {
    return tileType == TileType.BG || tileType == TileType.BG_SLOPE;
  }

  static bool HasPath(Element element)
  {
    return element.m_Path != null && element.m_Path.Count > 0;
  }

  static bool IsIncludedElement(Element element)
  {
    return element != null && IsIncludedTileType(element.m_Type);
  }

  static Vector2Int GetChunkCoordinate(Vector2Int tileIndex)
  {
    return new Vector2Int(
      Mathf.FloorToInt(tileIndex.x / (float)c_ChunkSize),
      Mathf.FloorToInt(tileIndex.y / (float)c_ChunkSize));
  }

  static TileData CreateTileData(Element element)
  {
    return new TileData
    {
      Type = element.m_Type == TileType.SLOPE || element.m_Type == TileType.BG_SLOPE
        ? 2 + (int)element.m_Direction
        : 1,
      Path = element.m_Path,
      IsBg = IsBgTileType(element.m_Type),
    };
  }

  void RebuildAll()
  {
    Profiler.BeginSample("TileOutlineRenderer.RebuildAll");
    try
    {
      m_Tiles.Clear();
      m_Polygons.Clear();
      m_RenderersByCell.Clear();
      m_StaticCells.Clear();
      m_StaticCellsByChunk.Clear();
      m_ActiveRenderers.Clear();

      foreach (var element in m_TileGrid.GetElements())
      {
        if (!IsIncludedElement(element))
          continue;
        m_Tiles[element.m_GridIndex] = CreateTileData(element);
      }

      foreach (var entry in m_Tiles)
        m_Polygons[entry.Key] = ComputeSdfPolygon(entry.Key);

      foreach (var element in m_TileGrid.GetElements())
      {
        if (!IsIncludedElement(element) || element.m_GameObject == null ||
            !element.m_GameObject.TryGetComponent<SpriteRenderer>(out var spriteRenderer))
          continue;

        m_ActiveRenderers.Add(spriteRenderer);
        m_RenderersByCell[element.m_GridIndex] = spriteRenderer;
        CaptureOriginalRenderer(spriteRenderer);
        ConfigureRenderer(element, spriteRenderer);
      }

      RestoreInactiveRenderers();
      DestroyChunkRenders();
      foreach (var coordinate in m_StaticCellsByChunk.Keys)
        m_ChunkCoordinates.Add(coordinate);
      foreach (var coordinate in m_ChunkCoordinates)
        RebuildChunk(coordinate);
      m_ChunkCoordinates.Clear();
      m_ChangedTiles.Clear();
    }
    finally
    {
      Profiler.EndSample();
    }
  }

  void RebuildChangedTiles()
  {
    Profiler.BeginSample("TileOutlineRenderer.RebuildChangedTiles");
    try
    {
      m_DirtyPolygonTiles.Clear();
      m_DirtyChunkCoordinates.Clear();

      foreach (var tileIndex in m_ChangedTiles)
      {
        UpdateTileData(tileIndex);
        UpdateRenderer(tileIndex);

        for (var y = -1; y <= 1; y++)
        {
          for (var x = -1; x <= 1; x++)
          {
            var affectedTile = tileIndex + new Vector2Int(x, y);
            m_DirtyPolygonTiles.Add(affectedTile);
            m_DirtyChunkCoordinates.Add(GetChunkCoordinate(affectedTile));
          }
        }
      }

      foreach (var tileIndex in m_DirtyPolygonTiles)
      {
        if (m_Tiles.ContainsKey(tileIndex))
          m_Polygons[tileIndex] = ComputeSdfPolygon(tileIndex);
        else
          m_Polygons.Remove(tileIndex);
      }

      foreach (var tileIndex in m_DirtyPolygonTiles)
      {
        if (m_RenderersByCell.TryGetValue(tileIndex, out var spriteRenderer) &&
            !m_StaticCells.Contains(tileIndex))
          SetDynamicRendererProperties(spriteRenderer, tileIndex);
      }

      foreach (var coordinate in m_DirtyChunkCoordinates)
        RebuildChunk(coordinate);

      m_ChangedTiles.Clear();
      m_DirtyPolygonTiles.Clear();
      m_DirtyChunkCoordinates.Clear();
    }
    finally
    {
      Profiler.EndSample();
    }
  }

  void UpdateTileData(Vector2Int tileIndex)
  {
    var element = m_TileGrid.Get(tileIndex);
    if (IsIncludedElement(element))
      m_Tiles[tileIndex] = CreateTileData(element);
    else
      m_Tiles.Remove(tileIndex);
  }

  void UpdateRenderer(Vector2Int tileIndex)
  {
    m_RenderersByCell.TryGetValue(tileIndex, out var previousRenderer);

    var element = m_TileGrid.Get(tileIndex);
    SpriteRenderer currentRenderer = null;
    if (IsIncludedElement(element) && element.m_GameObject != null)
      element.m_GameObject.TryGetComponent(out currentRenderer);

    if (previousRenderer != currentRenderer)
    {
      if (previousRenderer != null)
      {
        RestoreOriginalRenderer(previousRenderer);
        m_OriginalRendererStates.Remove(previousRenderer);
      }

      m_RenderersByCell.Remove(tileIndex);
    }

    RemoveStaticCell(tileIndex);
    if (currentRenderer == null)
      return;

    m_RenderersByCell[tileIndex] = currentRenderer;
    CaptureOriginalRenderer(currentRenderer);
    ConfigureRenderer(element, currentRenderer);
  }

  void ConfigureRenderer(Element element, SpriteRenderer spriteRenderer)
  {
    if (CanBatchStaticTile(element, spriteRenderer))
    {
      AddStaticCell(element.m_GridIndex);
      RestoreOriginalRenderer(spriteRenderer);
      spriteRenderer.enabled = false;
      return;
    }

    RestoreOriginalRendererBlock(spriteRenderer);
    spriteRenderer.enabled = GetOriginalEnabled(spriteRenderer);
    spriteRenderer.sharedMaterial = m_Material;
    SetDynamicRendererProperties(spriteRenderer, element.m_GridIndex);
  }

  bool CanBatchStaticTile(Element element, SpriteRenderer spriteRenderer)
  {
    if (element.m_GameObject == null || !element.m_GameObject.activeInHierarchy ||
        element.m_Type == TileType.FALSE_SOLID || HasPath(element) ||
        spriteRenderer.drawMode != SpriteDrawMode.Simple ||
        spriteRenderer.maskInteraction != SpriteMaskInteraction.None ||
        spriteRenderer.GetComponent<PathMover>() != null ||
        spriteRenderer.GetComponent<FalseSolidTileLogic>() != null ||
        spriteRenderer.GetComponent<Animator>() != null)
      return false;

    if (!m_OriginalRendererStates.TryGetValue(spriteRenderer, out var state) || !state.Enabled)
      return false;

    var sprite = spriteRenderer.sprite;
    return sprite != null && sprite.texture != null;
  }

  void CaptureOriginalRenderer(SpriteRenderer spriteRenderer)
  {
    if (m_OriginalRendererStates.ContainsKey(spriteRenderer))
      return;

    var propertyBlock = new MaterialPropertyBlock();
    spriteRenderer.GetPropertyBlock(propertyBlock);
    m_OriginalRendererStates.Add(spriteRenderer,
      new RendererState(spriteRenderer.sharedMaterial, propertyBlock, spriteRenderer.enabled));
  }

  bool GetOriginalEnabled(SpriteRenderer spriteRenderer)
  {
    return m_OriginalRendererStates.TryGetValue(spriteRenderer, out var state) && state.Enabled;
  }

  void RestoreOriginalRendererBlock(SpriteRenderer spriteRenderer)
  {
    if (m_OriginalRendererStates.TryGetValue(spriteRenderer, out var state))
      spriteRenderer.SetPropertyBlock(state.PropertyBlock);
  }

  void RestoreOriginalRenderer(SpriteRenderer spriteRenderer)
  {
    if (spriteRenderer == null || !m_OriginalRendererStates.TryGetValue(spriteRenderer, out var state))
      return;

    if (spriteRenderer.sharedMaterial == m_Material)
      spriteRenderer.sharedMaterial = state.Material;
    spriteRenderer.SetPropertyBlock(state.PropertyBlock);
    spriteRenderer.enabled = state.Enabled;
  }

  void RestoreInactiveRenderers()
  {
    m_RemovedRenderers.Clear();
    foreach (var entry in m_OriginalRendererStates)
    {
      if (m_ActiveRenderers.Contains(entry.Key))
        continue;

      RestoreOriginalRenderer(entry.Key);
      m_RemovedRenderers.Add(entry.Key);
    }

    foreach (var renderer in m_RemovedRenderers)
      m_OriginalRendererStates.Remove(renderer);
    m_RemovedRenderers.Clear();
  }

  void SetDynamicRendererProperties(SpriteRenderer spriteRenderer, Vector2Int tileIndex)
  {
    if (!m_OriginalRendererStates.TryGetValue(spriteRenderer, out var state))
      return;

    spriteRenderer.SetPropertyBlock(state.PropertyBlock);
    spriteRenderer.GetPropertyBlock(m_PropertyBlock);

    var hasGridAnchor = m_Tiles.TryGetValue(tileIndex, out var tileData) && tileData.Path != null &&
      tileData.Path.Count > 0;
    m_PropertyBlock.SetFloat(s_TileUsesGridAnchorId, hasGridAnchor ? 1 : 0);
    m_PropertyBlock.SetVector(s_TileGridAnchorId,
      hasGridAnchor ? new Vector2(tileIndex.x, tileIndex.y) : Vector2.zero);

    if (m_Polygons.TryGetValue(tileIndex, out var polygon))
    {
      m_PropertyBlock.SetVector(s_SdfPackedPointsId, polygon.PackedPointGroups);
      m_PropertyBlock.SetVector(s_SdfPolygonMetadataId, polygon.Metadata);
    }
    else
    {
      m_PropertyBlock.SetVector(s_SdfPackedPointsId, Vector4.zero);
      m_PropertyBlock.SetVector(s_SdfPolygonMetadataId, Vector4.zero);
    }

    spriteRenderer.SetPropertyBlock(m_PropertyBlock);
  }

  void AddStaticCell(Vector2Int tileIndex)
  {
    if (!m_StaticCells.Add(tileIndex))
      return;

    var chunkCoordinate = GetChunkCoordinate(tileIndex);
    if (!m_StaticCellsByChunk.TryGetValue(chunkCoordinate, out var chunkCells))
    {
      chunkCells = new HashSet<Vector2Int>();
      m_StaticCellsByChunk.Add(chunkCoordinate, chunkCells);
    }
    chunkCells.Add(tileIndex);
  }

  void RemoveStaticCell(Vector2Int tileIndex)
  {
    if (!m_StaticCells.Remove(tileIndex))
      return;

    var chunkCoordinate = GetChunkCoordinate(tileIndex);
    if (!m_StaticCellsByChunk.TryGetValue(chunkCoordinate, out var chunkCells))
      return;

    chunkCells.Remove(tileIndex);
    if (chunkCells.Count == 0)
      m_StaticCellsByChunk.Remove(chunkCoordinate);
  }

  PolygonData ComputeSdfPolygon(Vector2Int tileIndex)
  {
    if (!m_Tiles.TryGetValue(tileIndex, out var currentTile))
      return default;

    var builder = new PolygonBuilder();
    if (currentTile.Type == 1)
    {
      AppendCorner(tileIndex, currentTile, new Vector2Int(-1, -1), ref builder);
      AppendEdge(tileIndex, currentTile, new Vector2Int(0, -1), ref builder);
      AppendCorner(tileIndex, currentTile, new Vector2Int(1, -1), ref builder);
      AppendEdge(tileIndex, currentTile, new Vector2Int(1, 0), ref builder);
      AppendCorner(tileIndex, currentTile, new Vector2Int(1, 1), ref builder);
      AppendEdge(tileIndex, currentTile, new Vector2Int(0, 1), ref builder);
      AppendCorner(tileIndex, currentTile, new Vector2Int(-1, 1), ref builder);
      AppendEdge(tileIndex, currentTile, new Vector2Int(-1, 0), ref builder);
    }
    else
    {
      AppendSlopePolygon(tileIndex, currentTile, ref builder);
    }

    return new PolygonData
    {
      PackedPoints = builder.PackedPoints,
      PointCount = builder.PointCount,
      IsBg = currentTile.IsBg,
    };
  }

  void AppendCorner(Vector2Int tileIndex, TileData currentTile, Vector2Int direction, ref PolygonBuilder builder)
  {
    m_Tiles.TryGetValue(tileIndex + direction, out var tile);
    var slopeType = direction.y < 0
      ? (direction.x < 0 ? 4 : 3)
      : (direction.x > 0 ? 2 : 5);

    if (ListValueComparer<Vector2Int>.Default.Equals(tile.Path, currentTile.Path) &&
        (tile.Type == 1 || tile.Type == slopeType) &&
        Convert.ToInt32(tile.IsBg) <= Convert.ToInt32(currentTile.IsBg))
    {
      var xEdge = new Vector2(direction.x * 1.5f, direction.y * 0.5f);
      var yEdge = new Vector2(direction.x * 0.5f, direction.y * 1.5f);
      if (direction.x * direction.y > 0)
        builder.Add(xEdge, yEdge);
      else
        builder.Add(yEdge, xEdge);
    }
    else
    {
      builder.Add((Vector2)direction * 0.5f);
    }
  }

  void AppendEdge(Vector2Int tileIndex, TileData currentTile, Vector2Int direction, ref PolygonBuilder builder)
  {
    m_Tiles.TryGetValue(tileIndex + direction, out var tile);
    var type = tile.Type;

    if (direction.x > 0)
    {
      if (type == 2) type = 3;
      else if (type == 3) type = 4;
      else if (type == 4) type = 0;
    }
    else if (direction.y > 0)
    {
      if (type == 5) type = 3;
      else if (type == 2) type = 4;
      else if (type == 3 || type == 4) type = 0;
    }
    else if (direction.x < 0)
    {
      if (type == 4) type = 3;
      else if (type == 5) type = 4;
      else if (type == 3) type = 0;
    }

    var a = new Vector2(-0.5f, -0.5f);
    var b = new Vector2(0.5f, -0.5f);
    if (ListValueComparer<Vector2Int>.Default.Equals(tile.Path, currentTile.Path) &&
        Convert.ToInt32(tile.IsBg) <= Convert.ToInt32(currentTile.IsBg))
    {
      if (tile.Type == 1)
      {
        a = new Vector2(-0.5f, -1.5f);
        b = new Vector2(0.5f, -1.5f);
      }
      else if (type == 3)
      {
        a = new Vector2(-0.5f, -1.5f);
        b = new Vector2(0.5f, -0.5f);
      }
      else if (type == 4)
      {
        a = new Vector2(-0.5f, -0.5f);
        b = new Vector2(0.5f, -1.5f);
      }
    }

    builder.Add(RotateEdgePoint(a, direction), RotateEdgePoint(b, direction));
  }

  static Vector2 RotateEdgePoint(Vector2 edgePoint, Vector2Int direction)
  {
    var tangent = new Vector2(-direction.y, direction.x);
    return tangent * edgePoint.x - (Vector2)direction * edgePoint.y;
  }

  void AppendSlopePolygon(Vector2Int tileIndex, TileData currentTile, ref PolygonBuilder builder)
  {
    switch (currentTile.Type)
    {
      case 2:
        AppendCorner(tileIndex, currentTile, new Vector2Int(-1, -1), ref builder);
        AppendEdge(tileIndex, currentTile, new Vector2Int(0, -1), ref builder);
        builder.Add(new Vector2(0.5f, -0.5f), new Vector2(-0.5f, 0.5f));
        AppendEdge(tileIndex, currentTile, new Vector2Int(-1, 0), ref builder);
        break;
      case 3:
        AppendCorner(tileIndex, currentTile, new Vector2Int(-1, 1), ref builder);
        AppendEdge(tileIndex, currentTile, new Vector2Int(-1, 0), ref builder);
        builder.Add(new Vector2(-0.5f, -0.5f), new Vector2(0.5f, 0.5f));
        AppendEdge(tileIndex, currentTile, new Vector2Int(0, 1), ref builder);
        break;
      case 4:
        AppendCorner(tileIndex, currentTile, new Vector2Int(1, 1), ref builder);
        AppendEdge(tileIndex, currentTile, new Vector2Int(0, 1), ref builder);
        builder.Add(new Vector2(-0.5f, 0.5f), new Vector2(0.5f, -0.5f));
        AppendEdge(tileIndex, currentTile, new Vector2Int(1, 0), ref builder);
        break;
      case 5:
        AppendCorner(tileIndex, currentTile, new Vector2Int(1, -1), ref builder);
        AppendEdge(tileIndex, currentTile, new Vector2Int(1, 0), ref builder);
        builder.Add(new Vector2(0.5f, 0.5f), new Vector2(-0.5f, -0.5f));
        AppendEdge(tileIndex, currentTile, new Vector2Int(0, -1), ref builder);
        break;
    }
  }

  void RebuildChunk(Vector2Int coordinate)
  {
    Profiler.BeginSample("TileOutlineRenderer.RebuildChunk");
    try
    {
      RemoveChunkRenders(coordinate);
      if (!m_StaticCellsByChunk.TryGetValue(coordinate, out var tileCells))
        return;

      var builders = new Dictionary<ChunkRenderKey, ChunkMeshBuilder>();
      var chunkTransform = GetChunkBuildTransform(coordinate);
      foreach (var tileIndex in tileCells)
      {
        if (!m_RenderersByCell.TryGetValue(tileIndex, out var spriteRenderer) || spriteRenderer == null ||
            spriteRenderer.sprite == null || !m_Polygons.TryGetValue(tileIndex, out var polygon))
          continue;

        var key = new ChunkRenderKey(coordinate, spriteRenderer.sortingLayerID, spriteRenderer.sortingOrder);
        if (!builders.TryGetValue(key, out var builder))
        {
          builder = new ChunkMeshBuilder();
          builders.Add(key, builder);
        }
        AddSprite(builder, spriteRenderer, polygon, chunkTransform);
      }

      foreach (var entry in builders)
        CreateChunkRender(entry.Key, entry.Value);
    }
    finally
    {
      Profiler.EndSample();
    }
  }

  Transform GetChunkBuildTransform(Vector2Int coordinate)
  {
    EnsureChunkRoot();
    m_ChunkBuildTransform.position = new Vector3(
      coordinate.x * c_ChunkSize + c_ChunkSize * 0.5f,
      coordinate.y * c_ChunkSize + c_ChunkSize * 0.5f,
      0);
    m_ChunkBuildTransform.rotation = Quaternion.identity;
    m_ChunkBuildTransform.localScale = Vector3.one;
    return m_ChunkBuildTransform;
  }

  void AddSprite(ChunkMeshBuilder builder, SpriteRenderer spriteRenderer, PolygonData polygon, Transform chunkTransform)
  {
    var sprite = spriteRenderer.sprite;
    if (!m_SpriteGeometry.TryGetValue(sprite, out var geometry))
    {
      geometry = new SpriteGeometry(sprite);
      m_SpriteGeometry.Add(sprite, geometry);
    }

    var textureKey = new TextureKey(sprite.texture, sprite.associatedAlphaSplitTexture);
    if (!builder.Triangles.TryGetValue(textureKey, out var indices))
    {
      indices = new List<int>();
      builder.Triangles.Add(textureKey, indices);
    }

    var vertexStart = builder.Vertices.Count;
    var flipX = spriteRenderer.flipX ? -1 : 1;
    var flipY = spriteRenderer.flipY ? -1 : 1;
    var packedPoints = polygon.PackedPointGroups;
    var metadata = polygon.Metadata;
    var color = (Color32)spriteRenderer.color;
    for (var i = 0; i < geometry.Vertices.Length; i++)
    {
      var localVertex = new Vector3(geometry.Vertices[i].x * flipX, geometry.Vertices[i].y * flipY, 0);
      var worldVertex = spriteRenderer.transform.TransformPoint(localVertex);
      builder.Vertices.Add(chunkTransform.InverseTransformPoint(worldVertex));
      builder.Uvs.Add(geometry.Uvs[i]);
      builder.PackedPoints.Add(packedPoints);
      builder.Metadata.Add(metadata);
      builder.Colors.Add(color);
    }

    foreach (var triangle in geometry.Triangles)
      indices.Add(vertexStart + triangle);
  }

  void EnsureChunkRoot()
  {
    if (m_ChunkRoot != null)
      return;

    var root = new GameObject("Tile Outline Chunks");
    m_ChunkRoot = root.transform;
    m_ChunkRoot.SetParent(m_TileGrid.transform, false);

    var buildTransform = new GameObject("Chunk Build Transform").transform;
    m_ChunkBuildTransform = buildTransform;
    m_ChunkBuildTransform.SetParent(m_ChunkRoot, false);
  }

  void CreateChunkRender(ChunkRenderKey key, ChunkMeshBuilder builder)
  {
    if (builder.Vertices.Count == 0 || builder.Triangles.Count == 0)
      return;

    EnsureChunkRoot();
    var chunkObject = new GameObject($"Tile Outline Chunk {key.Coordinate.x},{key.Coordinate.y}");
    chunkObject.transform.SetParent(m_ChunkRoot, true);
    chunkObject.transform.position = new Vector3(
      key.Coordinate.x * c_ChunkSize + c_ChunkSize * 0.5f,
      key.Coordinate.y * c_ChunkSize + c_ChunkSize * 0.5f,
      0);
    chunkObject.transform.rotation = Quaternion.identity;
    chunkObject.transform.localScale = Vector3.one;

    var mesh = new Mesh
    {
      name = chunkObject.name,
      indexFormat = builder.Vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
    };
    mesh.SetVertices(builder.Vertices);
    mesh.SetUVs(0, builder.Uvs);
    mesh.SetUVs(1, builder.PackedPoints);
    mesh.SetUVs(2, builder.Metadata);
    mesh.SetColors(builder.Colors);
    mesh.subMeshCount = builder.Triangles.Count;

    var materials = new Material[builder.Triangles.Count];
    var subMeshIndex = 0;
    foreach (var entry in builder.Triangles)
    {
      mesh.SetTriangles(entry.Value, subMeshIndex, false);
      materials[subMeshIndex] = GetTextureMaterial(entry.Key);
      subMeshIndex++;
    }
    mesh.RecalculateBounds();

    var meshFilter = chunkObject.AddComponent<MeshFilter>();
    meshFilter.sharedMesh = mesh;
    var meshRenderer = chunkObject.AddComponent<MeshRenderer>();
    meshRenderer.sharedMaterials = materials;
    meshRenderer.sortingLayerID = key.SortingLayerId;
    meshRenderer.sortingOrder = key.SortingOrder;
    meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
    meshRenderer.receiveShadows = false;
    m_ChunkRenders[key] = new ChunkRender { GameObject = chunkObject, Mesh = mesh };
  }

  Material GetTextureMaterial(TextureKey textureKey)
  {
    if (m_TextureMaterials.TryGetValue(textureKey, out var material))
      return material;

    material = new Material(m_Material)
    {
      name = $"Tile Outliner {textureKey.Texture.name}",
    };
    material.SetTexture(s_MainTexId, textureKey.Texture);
    material.SetTexture(s_AlphaTexId,
      textureKey.AlphaTexture != null ? textureKey.AlphaTexture : Texture2D.whiteTexture);
    material.SetFloat(s_UseVertexSdfDataId, 1);
    material.SetFloat(s_TileUsesGridAnchorId, 0);
    if (textureKey.AlphaTexture != null)
      material.EnableKeyword("ETC1_EXTERNAL_ALPHA");
    else
      material.DisableKeyword("ETC1_EXTERNAL_ALPHA");
    m_TextureMaterials.Add(textureKey, material);
    return material;
  }

  void RemoveChunkRenders(Vector2Int coordinate)
  {
    m_RemovedChunkKeys.Clear();
    foreach (var entry in m_ChunkRenders)
    {
      if (entry.Key.Coordinate == coordinate)
        m_RemovedChunkKeys.Add(entry.Key);
    }

    foreach (var key in m_RemovedChunkKeys)
    {
      var chunk = m_ChunkRenders[key];
      if (chunk.GameObject != null)
      {
        chunk.GameObject.SetActive(false);
        Destroy(chunk.GameObject);
      }
      if (chunk.Mesh != null)
        Destroy(chunk.Mesh);
      m_ChunkRenders.Remove(key);
    }
    m_RemovedChunkKeys.Clear();
  }

  void DestroyChunkRenders()
  {
    foreach (var chunk in m_ChunkRenders.Values)
    {
      if (chunk.GameObject != null)
      {
        chunk.GameObject.SetActive(false);
        Destroy(chunk.GameObject);
      }
      if (chunk.Mesh != null)
        Destroy(chunk.Mesh);
    }
    m_ChunkRenders.Clear();

    if (m_ChunkRoot != null)
    {
      m_ChunkRoot.gameObject.SetActive(false);
      Destroy(m_ChunkRoot.gameObject);
      m_ChunkRoot = null;
      m_ChunkBuildTransform = null;
    }
  }
}
