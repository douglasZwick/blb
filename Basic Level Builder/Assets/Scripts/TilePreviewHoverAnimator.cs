using UnityEngine;
using UnityEngine.EventSystems;

public class TilePreviewHoverAnimator : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
  [SerializeField]
  private TileIconUpdater m_TileIconUpdater;
  [SerializeField]
  private bool m_Clockwise;

  public void OnPointerEnter(PointerEventData eventData)
  {
    m_TileIconUpdater.JigglePreviewTile(m_Clockwise ? -1 : 1);
  }

  public void OnPointerExit(PointerEventData eventData)
  {
    m_TileIconUpdater.CancelPreviewTileJiggle();
  }

  private void OnDisable()
  {
    if (m_TileIconUpdater != null)
      m_TileIconUpdater.CancelPreviewTileJiggle();
  }
}