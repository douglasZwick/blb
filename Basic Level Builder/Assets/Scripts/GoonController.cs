using System.Collections.Generic;
using UnityEngine;
using NewestFileData;
using UnityEngine.InputSystem;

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

  public float m_WaitDuration = 0.1f;
  public float m_RampDuration = 0.5f;
  public float m_EdgeThreshold = 0.1f;
  public float m_RaycastReferenceHeight = 0.55f;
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
        CheckContacts();
        break;

      case State.Ramping:
        Ramp(dt);

        GatherInput();
        HandleMovement();
        CheckContacts();
        CheckEdge();
        break;

      default:
        Wait(dt);

        GatherInput();
        HandleMovement();
        break;
    }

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

    var edgeRayStartLocalX = 0.5f - m_EdgeThreshold;

    if (m_FacingDirection == Direction.LEFT)
      edgeRayStartLocalX = -edgeRayStartLocalX;

    var edgeRayStartLocal = Vector3.right * edgeRayStartLocalX;

    var edgeRayStart = m_Transform.TransformPoint(edgeRayStartLocal);
    var edgeRayLength = 1.1f;
    var layerMask = m_RaycastLayerMask;
    var raycastHits = Physics2D.RaycastAll(edgeRayStart, Vector2.down, edgeRayLength, layerMask);
    Debug.DrawLine(edgeRayStart, edgeRayStart + (Vector3)(Vector2.down * edgeRayLength), Color.yellow);

    if (Keyboard.current != null && Keyboard.current.mKey.isPressed)
    {
      Debug.Log(raycastHits);
    }

    var noHits = raycastHits.Length == 0;
    var deadly = false;
    foreach (var hit in raycastHits)
    {
      if (hit.collider.CompareTag("Deadly"))
        deadly = true;
    }

    // We should turn around if there are no raycast hits,
    //   or if there is a hit but it's too far down,
    //   or if there's a hit but it's deadly and we don't walk on deadly
    if (noHits || deadly && !m_WalksOnDeadly)
    {
      m_ShouldTurnAround = true;
    }

    // foreach (var hit in raycastHits)
    // {
    //   if (hit.distance > m_RaycastReferenceHeight)
    //   {
        
    //   }
    // }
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
