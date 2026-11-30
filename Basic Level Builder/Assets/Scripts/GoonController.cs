using System.Collections.Generic;
using UnityEngine;
using NewestFileData;
using UnityEngine.InputSystem;
using System.Linq;

[RequireComponent(typeof(PlatformerMover))]
[RequireComponent(typeof(TileDirection))]
public class GoonController : MonoBehaviour
{
  [System.Serializable]
  public class Events
  {
    public FacingEvent FacedRight;
    public FacingEvent FacedLeft;
  }

  enum State
  {
    Moving,
    Waiting,
    Ramping,
  }

  public enum EdgeBehavior
  {
    None,
    Turn,
    Jump,
  }

  static readonly private bool s_DebugDrawEdgeDetectionRays = true;

  public float m_WaitDuration = 0.1f;
  public float m_RampDuration = 0.5f;
  public float m_EdgeThreshold = 0.1f;
  public float m_RaycastReferenceDistance = 0.55f;
  public EdgeBehavior m_EdgeBehavior = EdgeBehavior.None;
  public bool m_WalksOnDeadly = true;
  public Events m_Events;

  Transform m_Transform;
  PlatformerMover m_Mover;
  TileDirection m_TileDirection;
  LayerMask m_RaycastLayerMask;
  float m_InputAxis = 0;
  Direction m_FacingDirection = Direction.RIGHT;
  State m_State = State.Moving;
  float m_Timer;
  bool m_ShouldTurnAround = false;
  bool m_AtEdge = false;


  private void Awake()
  {
    m_Transform = transform;
    m_Mover = GetComponent<PlatformerMover>();
    m_TileDirection = GetComponent<TileDirection>();

    m_RaycastLayerMask = m_WalksOnDeadly ?
      LayerMask.GetMask("Default", "Deadly") : LayerMask.GetMask("Default");

    BeginRamping();
  }


  private void Update()
  {
    var dt = Time.deltaTime;

    switch (m_State)
    {
      case State.Moving:
        GatherInput();
        HandleMovement();
        CheckEdge();
        HandleEdge();
        CheckContacts();
        break;

      case State.Ramping:
        Ramp(dt);

        GatherInput();
        HandleMovement();
        CheckEdge();
        HandleEdge();
        CheckContacts();
        break;

      default:  // State.Waiting
        Wait(dt);

        GatherInput();
        HandleMovement();
        break;
    }

    m_AtEdge = false;
    m_ShouldTurnAround = false;
  }


  private void OnCollisionEnter2D(Collision2D collision)
  {
    var contacts = new List<ContactPoint2D>();
    collision.GetContacts(contacts);

    foreach (var contact in contacts)
    {
      var normal = contact.normal;

      if (normal.y > 0)
        continue;

      if (m_FacingDirection == Direction.RIGHT && normal.x <= 0 ||
          m_FacingDirection == Direction.LEFT && normal.x >= 0)
        m_ShouldTurnAround = true;
    }
  }


  void GatherInput()
  {
    var input = m_FacingDirection == Direction.RIGHT ? 1.0f : -1.0f;

    if (m_State == State.Moving)
      m_InputAxis = input;
    else if (m_State == State.Ramping)
      m_InputAxis = input * m_Timer / m_RampDuration;
    else //  m_State == State.Waiting
      m_InputAxis = 0;
  }


  void HandleMovement()
  {
    m_Mover.Move(m_InputAxis);
  }


  void CheckContacts()
  {
    if (m_ShouldTurnAround)
      BeginWaiting();
  }


  void CheckEdge()
  {
    // Don't check for an edge if the EdgeBehavior doesn't require it
    if (m_EdgeBehavior == EdgeBehavior.None) return;
    // Don't check for an edge if we're airborne
    if (!m_Mover.Grounded) return;

    // Otherwise, start by assuming we ARE at an edge. This facilitates early returning.
    m_AtEdge = true;

    var (frontHit, backHit) = GetFloorHits();

    // We really are at an edge if ANY of these is true:
    //   - there are no front raycast hits
    //   - there is a hit, but it's deadly and we don't walk on deadly
    //   - there is a hit, but it's out of range
    //   - there is a hit in range, but the slope faces the wrong way

    // If there are no front hits, we're at an edge
    if (frontHit.collider == null)
      return;

    // If we hit a deadly surface AND we don't walk on deadly, we're at an edge
    if (!m_WalksOnDeadly && frontHit.collider.CompareTag("Deadly")) return;

    var facing = m_FacingDirection == Direction.RIGHT ? 1.0 : -1.0;
    // "Normal dot facing" is a slope's alignment with our facing direction.
    //   If it's positive, then the normal is aligned (i.e. it's sloping down away from us)
    //   If it's negative, then the normal is unaligned (i.e. it's sloping up away from us)
    //   (If it's zero, then there's no slope at all)
    var frontNormalDotFacing = frontHit.normal.x * facing;

    // If we are on a solid block (By checking the distance our back ray gets if it is close enoough to not be a slope),
    // and the slope next to us is facing the wrong way, we're at an edge
    // But if the slope is in front, and not below in front us, it is not an edge
    if (backHit.collider && backHit.distance < m_RaycastReferenceDistance && frontNormalDotFacing < 0
      && frontHit.distance >= m_RaycastReferenceDistance)
      return;

    // Finally, at this point, we know we're not at an edge, so we clear the flag
    m_AtEdge = false;
  }


  (RaycastHit2D, RaycastHit2D) GetFloorHits()
  {
    // How long the edge detection segment should be. We make it long enough to reach the furthest
    //   necessary thing, then we do some distance-based filtering a bit later. It may be a
    //   possible micro-optimization to shrink the segment up front so that things are filtered
    //   from the start
    float segmentLength = 1.5f;

    float frontSegmentLocalX = 0.5f - m_EdgeThreshold;
    if (m_FacingDirection == Direction.LEFT)
      frontSegmentLocalX = -frontSegmentLocalX;

    float backSegmentLocalX = -frontSegmentLocalX;
    Vector3 right = m_Transform.right;

    Vector3 frontSegmentLocal = right * frontSegmentLocalX;
    Vector3 backSegmentLocal = right * backSegmentLocalX;

    Vector3 frontSegmentStart = m_Transform.TransformPoint(frontSegmentLocal);
    Vector3 backSegmentStart = m_Transform.TransformPoint(backSegmentLocal);
    LayerMask layerMask = m_RaycastLayerMask;
    Vector3 direction = -m_Transform.up;
    RaycastHit2D[] frontHits = Physics2D.RaycastAll(frontSegmentStart, direction, segmentLength, layerMask);
    RaycastHit2D[] backHits = Physics2D.RaycastAll(backSegmentStart, direction, segmentLength, layerMask);

    if (s_DebugDrawEdgeDetectionRays)
    {
      Vector3 frontSegmentEnd = frontSegmentStart + direction * segmentLength;
      Vector3 backSegmentEnd = backSegmentStart + direction * segmentLength;
      Debug.DrawLine(frontSegmentStart, frontSegmentEnd, Color.yellow);
      Debug.DrawLine(backSegmentStart, backSegmentEnd, Color.lightBlue);
    }

    // Returns the closest hit from each raycast, or (if no hits) a default RaycastHit2D struct where .collider is null
    return (frontHits.FirstOrDefault(), backHits.FirstOrDefault());
  }


  void HandleEdge()
  {
    if (!m_AtEdge) return;

    if (m_EdgeBehavior == EdgeBehavior.Turn)
    {
      m_ShouldTurnAround = true;
    }
    else if (m_EdgeBehavior == EdgeBehavior.Jump)
    {
      m_Mover.AttemptJump();
    }
  }


  void BeginWaiting()
  {
    m_State = State.Waiting;
    m_Timer = 0;
  }


  void Wait(float dt)
  {
    m_Timer += dt;

    if (m_Timer >= m_WaitDuration)
      EndWaiting();
  }


  void EndWaiting()
  {
    TurnAround();
    BeginRamping();
  }


  void BeginRamping()
  {
    m_State = State.Ramping;
    m_Timer = 0;
  }


  void Ramp(float dt)
  {
    m_Timer += dt;

    if (m_Timer >= m_RampDuration)
      EndRamping();
  }


  void EndRamping()
  {
    BeginMoving();
  }


  void BeginMoving()
  {
    m_State = State.Moving;
  }


  void TurnAround()
  {
    if (m_FacingDirection == Direction.RIGHT)
      FaceLeft();
    else
      FaceRight();
  }


  void FaceLeft()
  {
    m_FacingDirection = Direction.LEFT;

    m_Events.FacedLeft.Invoke(new FacingEventData());
    m_TileDirection.Set(m_FacingDirection);
  }


  void FaceRight()
  {
    m_FacingDirection = Direction.RIGHT;

    m_Events.FacedRight.Invoke(new FacingEventData());
    m_TileDirection.Set(m_FacingDirection);
  }


  public void OnDirectionInitialized(TileDirectionEventData eventData)
  {
    m_FacingDirection = eventData.m_Direction;
  }


  public void OnDied(HealthEventData eventData)
  {
    enabled = false;
  }
}
