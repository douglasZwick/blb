/***************************************************
Authors:        Brenden Epp
Last Updated:   11/15/2026

Copyright 2018-2026, DigiPen Institute of Technology
***************************************************/

using UnityEngine;
using System.Collections.Generic;
using NewestFileData;

public class TileOutlineRenderer : MonoBehaviour
{
  // Cache shader property IDs once instead of resolving them by name for every update.
  static readonly int s_TileGridTextureId = Shader.PropertyToID("_TileGridTex");
  static readonly int s_TileGridStartPositionId = Shader.PropertyToID("_TileGridStartPosition");
  static readonly int s_TileWorldPositionOffsetId = Shader.PropertyToID("_TileWorldPositionOffset");

  [SerializeField] TileGrid m_TileGrid;
  [SerializeField] Shader m_TileOutlinerShader;

  // The shared material of the outline shader used for each tile.
  Material m_Material;
  MaterialPropertyBlock m_PropertyBlock;
  // A tile map texture with data that contains all the relevant information of all the elements on the grid.
  Texture2D m_TileMapTexture;

  // Track all moving tiles that need to have their shader offsets updated each frame.
  readonly Dictionary<Vector2Int, SpriteRenderer> m_MovingTiles = new();

  // If the grid has changes, we only do expensive texture rebuilding then.
  bool m_IsTileGridDirty = false;

  void Awake()
  {
    if (m_TileGrid == null)
    {
      Debug.LogError("TileOutlineRenderer requires a TileGrid reference to be assigned in the inspector.", this);
      enabled = false;
      return;
    }

    if (m_TileOutlinerShader == null)
    {
      Debug.LogError("TileOutlineRenderer requires a Shader reference to be assigned in the inspector.", this);
      enabled = false;
      return;
    }

    // Create dedicated GPU state objects that are shared by all outlinable SpriteRenderers.
    m_Material = new Material(m_TileOutlinerShader);
    m_PropertyBlock = new MaterialPropertyBlock();
  }

  void OnEnable()
  {
    // Rebuild texture and references when tile data changes.
    GlobalData.TileGridChanged += OnTileGridChanged;
    // Clear tile offsets when exiting playmode.
    GlobalData.PlayModeToggled += OnPlayModeToggled;
    // Force rebuild texture so we get our first copy to use.
    OnTileGridChanged();
  }

  void OnDisable()
  {
    // Unsubscribe from global state.
    GlobalData.TileGridChanged -= OnTileGridChanged;
    GlobalData.PlayModeToggled -= OnPlayModeToggled;

    m_MovingTiles.Clear();
  }

  void OnPlayModeToggled(bool isInPlayMode)
  {
    // Moving tiles need offsets only during play mode; clear those offsets when returning to edit mode.
    if (isInPlayMode)
      return;

    // Preserve zero-position offsets for all known moving renderers until the next grid rebuild.
    foreach (var tileProperties in m_MovingTiles)
    {
      if (tileProperties.Value == null)
        continue;

      SetTileOffset(tileProperties.Value, Vector2.zero);
    }
  }

  void OnDestroy()
  {
    // Release Unity-generated texture and material resources owned by this renderer.
    Destroy(m_TileMapTexture);
    Destroy(m_Material);
  }

  void LateUpdate()
  {
    // Genertate tile map texture and store references after all gameplay updates have had a chance to modify the grid.
    if (m_IsTileGridDirty)
    {
      ProcessGridChanges();
      m_IsTileGridDirty = false;
    }

    // During play mode, each moving tile needs a shader offset that follows its logical grid position.
    if (!GlobalData.IsInPlayMode())
      return;

    foreach (var tileProperties in m_MovingTiles)
      UpdateRendererOffset(tileProperties);
  }

  // Update property-block state instead of changing or allocating a separate material per renderer.
  void SetTileOffset(SpriteRenderer renderer, Vector2 offset)
  {
    renderer.GetPropertyBlock(m_PropertyBlock);
    m_PropertyBlock.SetVector(s_TileWorldPositionOffsetId, offset);
    renderer.SetPropertyBlock(m_PropertyBlock);
  }

  void UpdateRendererOffset(KeyValuePair<Vector2Int, SpriteRenderer> tileProperties)
  {
    // Ignore stale or destroyed renderers that may remain in a collection briefly.
    if (tileProperties.Value == null)
      return;

    // Convert the difference between logical grid space and current world space into a shader offset.
    var currentPosition = tileProperties.Value.transform.position;
    var offset = new Vector2(
      tileProperties.Key.x - currentPosition.x,
      tileProperties.Key.y - currentPosition.y);

    SetTileOffset(tileProperties.Value, offset);
  }

  // Creates the grid texture buffer and store references for all moving tiles
  void ProcessGridChanges()
  {
    // Recreate resources only when the grid has marked a change.
    Destroy(m_TileMapTexture);
    m_TileMapTexture = m_TileGrid.GenerateTextureBufferFromGrid();
    m_MovingTiles.Clear();

    // Give the shader a valid lower-bound start position for mapping texture cells to world cells.
    var minBounds = m_TileGrid.m_MinBounds;
    var maxBounds = m_TileGrid.m_MaxBounds;
    var startPosition = minBounds.x <= maxBounds.x && minBounds.y <= maxBounds.y
      ? new Vector4(minBounds.x, minBounds.y, 0, 0)
      : Vector4.zero;

    // Fall back to a solid black texture if the grid has no initialized tile map.
    m_Material.SetTexture(s_TileGridTextureId, m_TileMapTexture != null ? m_TileMapTexture : Texture2D.blackTexture);
    m_Material.SetVector(s_TileGridStartPositionId, startPosition);

    foreach (var element in m_TileGrid.GetElements())
    {
      // Ignore unsupported tile types and grid entries that have no usable renderer.
      if (!IsOutlinableTile(element.m_Type) || element.m_GameObject == null)
        continue;

      if (!element.m_GameObject.TryGetComponent<SpriteRenderer>(out var spriteRenderer))
        continue;

      spriteRenderer.sharedMaterial = m_Material;

      // Skip grid elements that have no path data, since they are not moving tiles and don't need to be tracked.
      if (element.m_Path == null || element.m_Path.Count <= 0)
        continue;

      m_MovingTiles.Add(element.m_GridIndex, spriteRenderer);
    }
  }

  void OnTileGridChanged()
  {
    // Defer the rebuild so multiple grid notifications in one frame perform only one refresh.
    m_IsTileGridDirty = true;
  }

  static bool IsOutlinableTile(TileType tileType)
  {
    // These tile categories should participate in the outline and tile-map texture rendering.
    return tileType == TileType.SOLID ||
      tileType == TileType.SLOPE ||
      tileType == TileType.FALSE_SOLID ||
      tileType == TileType.BG ||
      tileType == TileType.BG_SLOPE;
  }
}
