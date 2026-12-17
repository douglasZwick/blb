/***************************************************
File:           GlobalData.cs
Authors:        Christopher Onorati, Brenden Epp
Last Updated:   9/5/2026
Last Version:   2019.1.4

Description:
  Houses global data useful across many scripts and
  systems.

Copyright 2018-2026, DigiPen Institute of Technology
***************************************************/

using System.Collections.Generic;
using NewestFileData;

/**
* CLASS NAME  : GlobalData
* DESCRIPTION : Simple variable-storing class.
**/
public static class GlobalData
{
  // This is an abomination and it should never have existed

  /************************************************************************************/
  /************************************************************************************/
  /**********************************PLAY MODE STATUS**********************************/
  /************************************************************************************/
  /************************************************************************************/

  //Get the play mode status.
  static bool s_IsInPlayMode = false;
  static int s_NumOfUiPopups = 0;
  static bool s_Transitioning = false;
  static bool s_EffectsUnderway = false;

  //Event to register playmode switching.
  public delegate void ParameterlessEvent();
  public delegate void BooleanEvent(bool booleanParameter);
  public delegate void IntEvent(int intParameter);
  public delegate void ColorCodeEvent(TileColor tileColor);
  public delegate void PlayModeEvent(PlayModeEventData eventData);

  public static event ParameterlessEvent HeroDied;
  public static event ParameterlessEvent PreHeroReturn;
  public static event ParameterlessEvent HeroReturned;
  public static event ParameterlessEvent GhostModeEnabled;
  public static event ParameterlessEvent GhostModeDisabled;
  public static event ParameterlessEvent GhostCleanup;
  public static event ParameterlessEvent ColorblindModeEnabled;
  public static event ParameterlessEvent ColorblindModeDisabled;
  public static event ParameterlessEvent FpsCapSwitched;
  public static event ParameterlessEvent EditingEnabled;
  public static event ParameterlessEvent EditingDisabled;
  public static event ParameterlessEvent DoorSectionOpened;
  public static event ParameterlessEvent TileGridChanged;

  public static event PlayModeEvent PreToggleEffects;
  public static event PlayModeEvent PostToggleEffects;

  public static event BooleanEvent PlayModePreToggle;
  public static event BooleanEvent PlayModeToggled;
  public static event BooleanEvent ModeStarted;

  public static event IntEvent CoinCollected;

  public static event ColorCodeEvent KeyCollected;
  public static event ColorCodeEvent SwitchActivated;

  /**
  * FUNCTION NAME: IsInPlayMode
  * DESCRIPTION  : Getter to check the play mode status.
  * INPUTS       : None
  * OUTPUTS      : None
  **/
  public static bool IsInPlayMode()
  {
    return s_IsInPlayMode;
  }

  public static bool IsInUiPopup()
  {
    return s_NumOfUiPopups > 0;
  }


  public static bool IsTransitioning()
  {
    return s_Transitioning;
  }


  public static bool AreEffectsUnderway()
  {
    return s_EffectsUnderway;
  }


  public static void TogglePlayMode()
  {
    if (s_EffectsUnderway)
      return;

    var eventData = new PlayModeEventData()
    {
      m_IsInPlayMode = s_IsInPlayMode,
    };

    PreToggleEffects?.Invoke(eventData);

    if (eventData.m_Handled)
      s_EffectsUnderway = true;
    else
      ToggleHelper();
  }

  public static void PreToggleEffectsEnded()
  {
    s_EffectsUnderway = false;

    ToggleHelper();

    var eventData = new PlayModeEventData()
    {
      m_IsInPlayMode = s_IsInPlayMode,
    };

    PostToggleEffects?.Invoke(eventData);

    if (eventData.m_Handled)
      s_EffectsUnderway = true;
    else
      ModeStartedHelper();
  }


  public static void PostToggleEffectsEnded()
  {
    ModeStartedHelper();
  }


  static void ToggleHelper()
  {
    if (s_IsInPlayMode)
      DisablePlayMode();
    else
      EnablePlayMode();
  }


  static void ModeStartedHelper()
  {
    s_EffectsUnderway = false;

    ModeStarted?.Invoke(s_IsInPlayMode);
  }


  /**
  * FUNCTION NAME: EnablePlayMode
  * DESCRIPTION  : Set the game as in play mode.
  * INPUTS       : None
  * OUTPUTS      : bool - Informs the activator that the playmode was set.
  **/
  public static bool EnablePlayMode()
  {
    s_Transitioning = true;

    //Call the event if anything is attached.
    PlayModePreToggle?.Invoke(true);
    PlayModeToggled?.Invoke(true);

    s_IsInPlayMode = true;

    s_Transitioning = false;

    return true;
  }

  /**
  * FUNCTION NAME: DisablePlayMode
  * DESCRIPTION  : Set the game as no longer in play mode.
  * INPUTS       : None
  * OUTPUTS      : bool - Informs the activator that the playmode was deactivated.
  **/
  public static bool DisablePlayMode()
  {
    s_Transitioning = true;

    //Call the event if anything is attached.
    PlayModePreToggle?.Invoke(false);
    PlayModeToggled?.Invoke(false);

    s_IsInPlayMode = false;

    s_Transitioning = false;

    return false;
  }

  public static void IncrementUiPopup()
  {
    s_NumOfUiPopups++;
  }

  public static void DecrementUiPopup()
  {
    s_NumOfUiPopups--;
  }

  public static void DispatchHeroDied()
  {
    HeroDied?.Invoke();
  }

  public static void DispatchPreHeroReturn()
  {
    PreHeroReturn?.Invoke();
  }

  public static void DispatchHeroReturned()
  {
    HeroReturned?.Invoke();
  }

  public static void DispatchCoinCollected(int value)
  {
    CoinCollected?.Invoke(value);
  }

  public static void DispatchGhostModeEnabled()
  {
    GhostModeEnabled?.Invoke();
  }

  public static void DispatchGhostModeDisabled()
  {
    GhostModeDisabled?.Invoke();
  }

  public static void DispatchGhostCleanup()
  {
    GhostCleanup?.Invoke();
  }

  public static void DispatchColorblindModeEnabled()
  {
    ColorblindModeEnabled?.Invoke();
  }

  public static void DispatchColorblindModeDisabled()
  {
    ColorblindModeDisabled?.Invoke();
  }

  public static void DispatchFpsCapSwitched()
  {
    FpsCapSwitched?.Invoke();
  }

  public static void DispatchEditingEnabled()
  {
    EditingEnabled?.Invoke();
  }

  public static void DispatchEditingDisabled()
  {
    EditingDisabled?.Invoke();
  }

  public static void DispatchTileGridChanged()
  {
    TileGridChanged?.Invoke();
  }

  public static void DispatchKeyCollected(TileColor keyColor)
  {
    KeyCollected?.Invoke(keyColor);
  }

  public static void DispatchSwitchActivated(TileColor switchColor)
  {
    SwitchActivated?.Invoke(switchColor);
  }

  public static void DispatchDoorSectionOpened()
  {
    DoorSectionOpened?.Invoke();
  }

  /************************************************************************************/
  /************************************************************************************/
  /************************************CURRENT TILE************************************/
  /************************************************************************************/
  /************************************************************************************/

  //Currently selected primary (left mouse) tile.
  static TileType m_SelectedPrimaryTile = TileType.SOLID;

  //Currently selected secondary (right mouse) tile.
  static TileType m_SelectedSecondaryTile = TileType.EMPTY;

  static TileState m_PrimaryTileState = new();
  static TileState m_SecondaryTileState = new();

  public delegate void TileChangedEvent(TileType tileType, bool secondary);
  public static event TileChangedEvent TileChanged;

  public delegate void TileRotationEvent(bool secondary);
  public static event TileRotationEvent TileRotated;

  /**
  * FUNCTION NAME: GetSelectedPrimaryTile
  * DESCRIPTION  : Get the primary selected tile.
  * INPUTS       : None
  * OUTPUTS      : TileType - ID of the primary tile.
  **/
  public static TileType GetSelectedPrimaryTile()
  {
    return m_SelectedPrimaryTile;
  }

  /**
  * FUNCTION NAME: SetPrimarySelectedTile
  * DESCRIPTION  : Set the primary selected tile.
  * INPUTS       : _tileType - Tile to use for primary input.
  * OUTPUTS      : None
  **/
  public static void SetPrimarySelectedTile(TileType _tileType)
  {
    //Not a real update.
    if (_tileType == m_SelectedPrimaryTile)
      return;

    m_SelectedPrimaryTile = _tileType;

    //Call the event if anything is attached.
    TileChanged?.Invoke(m_SelectedPrimaryTile, false);
  }

  /**
  * FUNCTION NAME: GetSelectedSecondaryTile
  * DESCRIPTION  : Get the secondary selected tile.
  * INPUTS       : None
  * OUTPUTS      : TileType - ID of the secondary tile.
  **/
  public static TileType GetSelectedSecondaryTile()
  {
    return m_SelectedSecondaryTile;
  }

  /**
  * FUNCTION NAME: SetSecondarySelectedTile
  * DESCRIPTION  : Set the secondary selected tile.
  * INPUTS       : _tileType - Tile to use for secondary input.
  * OUTPUTS      : None
  **/
  public static void SetSecondarySelectedTile(TileType _tileType)
  {
    //Not a real update.
    if (_tileType == m_SelectedSecondaryTile)
      return;

    m_SelectedSecondaryTile = _tileType;

    //Call the event if anything is attached.
    TileChanged?.Invoke(m_SelectedSecondaryTile, true);
  }

  /**
  * FUNCTION NAME: GetTileState
  * DESCRIPTION  : Get the state of the selected tile.
  * INPUTS       : None
  * OUTPUTS      : TileState
  **/
  public static TileState GetTileState()
  {
    return GetTileState(false);
  }

  public static TileState GetTileState(bool secondary)
  {
    return secondary ? m_SecondaryTileState : m_PrimaryTileState;
  }

  /**
  * FUNCTION NAME: GetTileState
  * DESCRIPTION  : Get the state of the selected tile.
  * INPUTS       : directionType: the type of direction setting the tile has
  * OUTPUTS      : TileState
  **/
  public static TileState GetTileState(DirectionType directionType, bool secondary = false)
  {
    TileState state = GetTileState(secondary);
    if (directionType == DirectionType.ORTHOGONAL)
      return state;

    int dir = ((int)state.Direction).Mod(2) * 2;
    if (directionType == DirectionType.UP_DOWN)
      ++dir;
    state.Direction = (Direction)dir;

    return state;
  }

  /**
  * FUNCTION NAME: SetSelectedTileRotation
  * DESCRIPTION  : Set the selected tiles rotation
  * INPUTS       : _direction - The direction to rotate the tile to.
  * OUTPUTS      : None
  **/
  public static void SetSelectedTileRotation(Direction _direction, bool secondary = false)
  {
    TileState state = GetTileState(secondary);
    state.Direction = _direction;
    SetTileState(secondary, state);

    //Call the event if anything is attached.
    TileRotated?.Invoke(secondary);
  }

  public static void RotateSelectedTileClockwise(bool secondary = false)
  {
    TileState state = GetTileState(secondary);
    state.Direction = GetRotatedDirectionByAmount(state.Direction, 1);
    SetTileState(secondary, state);

    //Call the event if anything is attached.
    TileRotated?.Invoke(secondary);
  }

  public static void RotateSelectedTileCounterClockwise(bool secondary = false)
  {
    TileState state = GetTileState(secondary);
    state.Direction = GetRotatedDirectionByAmount(state.Direction, -1);
    SetTileState(secondary, state);

    //Call the event if anything is attached.
    TileRotated?.Invoke(secondary);
  }

  static void SetTileState(bool secondary, TileState state)
  {
    if (secondary)
      m_SecondaryTileState = state;
    else
      m_PrimaryTileState = state;
  }

  static Direction GetRotatedDirectionByAmount(Direction _direction, int amount)
  {
    return (Direction)((int)_direction + amount).Mod(4);
  }
}

public static class MathExtensions
{
  public static int Mod(this int x, int m)
  {
    return (x % m + m) % m;
  }
}

public class ListValueComparer<T> : IEqualityComparer<List<T>>
{
  private ListValueComparer() { }

  public static ListValueComparer<T> Default { get; } = new();

  public bool Equals(List<T> x, List<T> y)
  {
    if (ReferenceEquals(x, y)) return true;
    if (x is null && y is not null && y.Count == 0) return true;
    if (y is null && x is not null && x.Count == 0) return true;
    if (x is null || y is null || x.Count != y.Count) return false;

    var comparer = EqualityComparer<T>.Default;
    for (int i = 0; i < x.Count; i++)
    {
      if (!comparer.Equals(x[i], y[i])) return false;
    }
    return true;
  }

  public int GetHashCode(List<T> list)
  {
    if (list is null) return 0;

    unchecked
    {
      int hash = 17;
      var comparer = EqualityComparer<T>.Default;
      for (int i = 0; i < list.Count; i++)
      {
        // Multiply by a prime (e.g., 31) to preserve element order
        hash = hash * 31 + (list[i] == null ? 0 : comparer.GetHashCode(list[i]));
      }
      return hash;
    }
  }
}

public class PlayModeEventData
{
  public bool m_IsInPlayMode;
  public bool m_Handled = false;
}
