using UnityEngine;

#region GameManager Events
public class GameMainMenuEvent : SDD.Events.Event { }
public class GameCreditsEvent : SDD.Events.Event { }
public class GameCreateSessionEvent : SDD.Events.Event { }
public class GameJoinSessionEvent : SDD.Events.Event { }
public class GameResumeEvent : SDD.Events.Event { }
public class GamePausedEvent : SDD.Events.Event { }
public class GameOverEvent : SDD.Events.Event
{
    public string eWinnerName { get; set; }
    public int eWinnerKills { get; set; }
    public int eWinnerScore { get; set; }
}
public class GameChangeMapEvent : SDD.Events.Event { }
public class GameErrorEvent : SDD.Events.Event
{
    public string eErrorTitle { get; set; }
    public string eErrorDescription { get; set; }
}

public class GameTimerChangedEvent : SDD.Events.Event
{
    public float eTimer { get; set; }
}
public class PlayerHealthChangedEvent : SDD.Events.Event
{
    public int eHealth { get; set; }
    public int eMaxHealth { get; set; } = 100;
    public bool eTookDamage { get; set; }
}
public class PlayerScoreChangedEvent : SDD.Events.Event
{
    public int eScore { get; set; }
    public int eKills { get; set; }
    public int eDeaths { get; set; }
}
public class SessionIDChangedEvent : SDD.Events.Event
{
    public string eSessionID { get; set; }
}
public class FpsChangedEvent : SDD.Events.Event
{
    public int eFps { get; set; }
}
public class PlayerMagChangedEvent : SDD.Events.Event
{
    public int eMag { get; set; }
    public int eReserveAmmo { get; set; } = -1;
    public WeaponType eWeaponType { get; set; } = WeaponType.M4;
    public string eWeaponName { get; set; }
    public bool eIsReloading { get; set; }
}
public class PlayerGrenadeChangedEvent : SDD.Events.Event
{
    public int eGrenades { get; set; }
}
public class PlayerCrouchChangedEvent : SDD.Events.Event
{
    public bool eIsCrouching { get; set; }
}
public class HitmarkerEvent : SDD.Events.Event
{
    public bool eIsKill { get; set; }
    public bool eIsHeadshot { get; set; }
}
public class KillFeedEvent : SDD.Events.Event
{
    public string eKiller { get; set; }
    public string eVictim { get; set; }
    public string eWeapon { get; set; }
    public bool eIsHeadshot { get; set; }
}
public class PlayerRespawnCountdownEvent : SDD.Events.Event
{
    public float eRemainingSeconds { get; set; }
    public string eKillerName { get; set; }
}

public class PlayerKillstreakStateEvent : SDD.Events.Event
{
    public int eCurrentStreak { get; set; }
    public int eAvailableMask { get; set; }
}

public class KillstreakBannerEvent : SDD.Events.Event
{
    public string eTitle { get; set; }
    public string eSubtitle { get; set; }
    public bool eIsAlert { get; set; }
    public KillstreakType eStreakType { get; set; } = KillstreakType.None;
}
#endregion

#region MenuManager Events
public class MainMenuButtonClickedEvent : SDD.Events.Event { }
public class CreditsButtonClickedEvent : SDD.Events.Event { }
public class CreateSessionButtonClickedEvent : SDD.Events.Event
{
    public bool eUseLocalOffline { get; set; }
}
public class JoinSessionButtonClickedEvent : SDD.Events.Event
{
    public bool eUseLocalOffline { get; set; }
}
public class ResumeButtonClickedEvent : SDD.Events.Event { }
public class EscapeButtonClickedEvent : SDD.Events.Event { }
public class QuitButtonClickedEvent : SDD.Events.Event { }
#endregion

#region GameEvent
public class EnemyHasBeenHitEvent : SDD.Events.Event
{
    public GameObject eEnemyGO;
}
#endregion
