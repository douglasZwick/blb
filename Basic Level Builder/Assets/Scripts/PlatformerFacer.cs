using UnityEngine;
using NewestFileData;


[RequireComponent(typeof(TileDirection))]
public class PlatformerFacer : MonoBehaviour
{
  TileDirection m_TileDirection;


  void Awake()
  {
    m_TileDirection = GetComponent<TileDirection>();
  }


  public void OnFacedLeft(FacingEventData eventData)
  {
    SetDirection(Direction.LEFT);
  }


  public void OnFacedRight(FacingEventData eventData)
  {
    SetDirection(Direction.RIGHT);
  }


  void SetDirection(Direction direction)
  {
    m_TileDirection.Set(direction);
  }
}
