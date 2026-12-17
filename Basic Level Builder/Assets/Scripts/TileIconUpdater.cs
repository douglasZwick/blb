/***************************************************
Authors:        Douglas Zwick, Brenden Epp
Last Updated:   7/20/2026

Copyright 2018-2026, DigiPen Institute of Technology
***************************************************/

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using NewestFileData;

[Serializable]
public class TileSpriteRotations : RotationSprites
{
  public TileType m_tileType;
}

public class TileIconUpdater : MonoBehaviour
{
  [SerializeField]
  private Image m_PrimaryImage, m_SecondaryImage;
  private TileType m_PrimaryTileType = TileType.SOLID, m_SecondaryTileType = TileType.EMPTY;
  [SerializeField]
  private List<TileSpriteRotations> m_TileRotationSprites;
  [SerializeField]
  private GameObject m_RotateArrowLeft, m_RotateArrowRight;
  private TilesPalette m_TilesPalette;
  private Quaternion m_PrimaryBaseRotation, m_SecondaryBaseRotation;
  private ActionSequence m_PrimaryJiggleSequence, m_SecondaryJiggleSequence;

  private void Awake()
  {
    GlobalData.TileChanged += OnTileChanged;
    GlobalData.TileRotated += OnTileRotated;
    m_TilesPalette = FindAnyObjectByType<TilesPalette>();
    m_PrimaryBaseRotation = m_PrimaryImage.transform.localRotation;
    m_SecondaryBaseRotation = m_SecondaryImage.transform.localRotation;
  }

  private void Start()
  {
    ToggleRotateArrows();
  }

  public void JigglePreviewTile(int direction)
  {
    direction = Mathf.Clamp(direction, -1, 1);
    if (direction == 0)
      return;

    CancelPreviewTileJiggle();

    if (HasTileDirection(m_PrimaryTileType))
      m_PrimaryJiggleSequence = CreateJiggleSequence(m_PrimaryImage, m_PrimaryBaseRotation, direction);
    if (HasTileDirection(m_SecondaryTileType))
      m_SecondaryJiggleSequence = CreateJiggleSequence(m_SecondaryImage, m_SecondaryBaseRotation, direction);
  }

  public void CancelPreviewTileJiggle()
  {
    CancelJiggle(m_PrimaryJiggleSequence, m_PrimaryImage, m_PrimaryBaseRotation);
    m_PrimaryJiggleSequence = null;
    CancelJiggle(m_SecondaryJiggleSequence, m_SecondaryImage, m_SecondaryBaseRotation);
    m_SecondaryJiggleSequence = null;
  }

  private static ActionSequence CreateJiggleSequence(Image image, Quaternion baseRotation, int direction)
  {
    float baseAngle = baseRotation.eulerAngles.z;
    float offsetAngle = direction * 10.0f;
    ActionSequence sequence = ActionMaster.Actions.Sequence();
    Ease easeIn = new(Ease.Sin.In);
    Ease easeOut = new(Ease.Sin.Out);
    sequence.Rotate2D(image.gameObject, baseAngle + offsetAngle, 0.15f, easeIn);
    sequence.Rotate2D(image.gameObject, baseAngle, 0.15f, easeOut);
    sequence.Rotate2D(image.gameObject, baseAngle + offsetAngle, 0.15f, easeIn);
    sequence.Rotate2D(image.gameObject, baseAngle, 0.15f, easeOut);
    return sequence;
  }

  private static void CancelJiggle(ActionSequence sequence, Image image, Quaternion baseRotation)
  {
    sequence?.Cancel();
    if (sequence != null)
      image.transform.localRotation = baseRotation;
  }

  void OnTileRotated(bool secondary)
  {
    if (secondary)
      ApplyTileVisual(m_SecondaryTileType, m_SecondaryImage, GetTileDirection(m_SecondaryTileType, true), true);
    else
      ApplyTileVisual(m_PrimaryTileType, m_PrimaryImage, GetTileDirection(m_PrimaryTileType), true);
  }

  public void RotateTileLeft()
  {
    bool secondary = IsSecondaryModifierPressed();
    if (HasTileDirection(secondary ? m_SecondaryTileType : m_PrimaryTileType))
      GlobalData.RotateSelectedTileCounterClockwise(secondary);
  }

  public void RotateTileRight()
  {
    bool secondary = IsSecondaryModifierPressed();
    if (HasTileDirection(secondary ? m_SecondaryTileType : m_PrimaryTileType))
      GlobalData.RotateSelectedTileClockwise(secondary);
  }

  private static bool IsSecondaryModifierPressed()
  {
    return Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
  }

  private void ApplyTileVisual(TileType tileType, Image img, Direction direction, bool animateRotation = false)
  {
    var icon = TilePicker.s_Icons[tileType];
    img.color = icon.color;
    Quaternion targetRotation = Quaternion.identity;
    bool hasRotatedSprite = false;

    foreach (TileSpriteRotations tileSpriteRotations in m_TileRotationSprites)
    {
      if (tileSpriteRotations.m_tileType == tileType)
      {
        img.sprite = SetSpriteOnDirectionSet.GetSpriteFromDirection(direction, tileSpriteRotations);
        hasRotatedSprite = true;
        break;
      }
    }

    if (!hasRotatedSprite)
    {
      img.sprite = icon.sprite;

      int rotation = direction switch
      {
        Direction.LEFT => 180,
        Direction.UP => 90,
        Direction.DOWN => -90,
        _ => 0,
      };
      targetRotation = Quaternion.Euler(0, 0, rotation);
    }

    if (animateRotation)
    {
      ActionMaster.Actions.CancelAllInTreeRegarding(img.gameObject);
      ActionMaster.Actions.Rotate2D(img.gameObject, targetRotation.eulerAngles.z, 0.2f, new Ease(Ease.Back.Out));
      SetBaseRotation(img, targetRotation);
    }
    else
    {
      img.transform.localRotation = targetRotation;
      SetBaseRotation(img, img.transform.localRotation);
    }
  }

  private void SetBaseRotation(Image img, Quaternion rotation)
  {
    if (img == m_PrimaryImage)
      m_PrimaryBaseRotation = rotation;
    else if (img == m_SecondaryImage)
      m_SecondaryBaseRotation = rotation;
  }

  void OnTileChanged(TileType type, bool secondary)
  {
    if (secondary)
      m_SecondaryTileType = type;
    else
      m_PrimaryTileType = type;

    if (!HasTileDirection(type))
      GlobalData.SetSelectedTileRotation(Direction.RIGHT, secondary);

    if (secondary)
      ApplyTileVisual(type, m_SecondaryImage, GetTileDirection(type, true));
    else
      ApplyTileVisual(type, m_PrimaryImage, GetTileDirection(type));

    ToggleRotateArrows();
  }

  void ToggleRotateArrows()
  {
    bool hasRotatableTile = HasTileDirection(m_PrimaryTileType) || HasTileDirection(m_SecondaryTileType);
    m_RotateArrowLeft.SetActive(hasRotatableTile);
    m_RotateArrowRight.SetActive(hasRotatableTile);
  }
  private bool HasTileDirection(TileType type)
  {
    GameObject tilePrefab = m_TilesPalette.GetPrefabFromType(type);
    return tilePrefab != null && tilePrefab.TryGetComponent(out TileDirection _);
  }

  private Direction GetTileDirection(TileType type, bool secondary = false)
  {
    GameObject tilePrefab = m_TilesPalette.GetPrefabFromType(type);
    if (tilePrefab != null && tilePrefab.TryGetComponent(out TileDirection tileDirection))
    {
      return GlobalData.GetTileState(tileDirection.m_DirectionType, secondary).Direction;
    }

    // If the tile dosn't have a tileDirection then don't rotate the preview
    return Direction.RIGHT;
  }

  private void OnDestroy()
  {
    GlobalData.TileChanged -= OnTileChanged;
    GlobalData.TileRotated -= OnTileRotated;
  }
}
