using UnityEngine;
using SDD.Events;

public abstract class SingletonGameStateObserver<T> : Singleton<T>, IEventHandler where T : Component
{
    public virtual void SubscribeEvents()
    {
        if (EventManager.Instance == null) return;
        EventManager.Instance.AddListener<GameMainMenuEvent>(GameMainMenu);
        EventManager.Instance.AddListener<GameCreditsEvent>(GameCredits);
        EventManager.Instance.AddListener<GameCreateSessionEvent>(GameCreateSession);
        EventManager.Instance.AddListener<GameJoinSessionEvent>(GameJoinSession);
        EventManager.Instance.AddListener<GameResumeEvent>(GameResume);
        EventManager.Instance.AddListener<GamePausedEvent>(GamePaused);
        EventManager.Instance.AddListener<GameOverEvent>(GameOver);
        EventManager.Instance.AddListener<GameErrorEvent>(GameError);
        EventManager.Instance.AddListener<GameChangeMapEvent>(GameChangeMap);
        EventManager.Instance.AddListener<GameTimerChangedEvent>(GameTimerChanged);
        EventManager.Instance.AddListener<PlayerHealthChangedEvent>(PlayerHealthChanged);
        EventManager.Instance.AddListener<PlayerScoreChangedEvent>(PlayerScoreChanged);
        EventManager.Instance.AddListener<SessionIDChangedEvent>(SessionIDChanged);
        EventManager.Instance.AddListener<FpsChangedEvent>(FpsChanged);
        EventManager.Instance.AddListener<PlayerMagChangedEvent>(PlayerMagChanged);
        EventManager.Instance.AddListener<PlayerGrenadeChangedEvent>(PlayerGrenadeChanged);
        EventManager.Instance.AddListener<PlayerCrouchChangedEvent>(PlayerCrouchChanged);
        EventManager.Instance.AddListener<HitmarkerEvent>(Hitmarker);
        EventManager.Instance.AddListener<KillFeedEvent>(KillFeed);
        EventManager.Instance.AddListener<PlayerRespawnCountdownEvent>(PlayerRespawnCountdown);
        EventManager.Instance.AddListener<PlayerKillstreakStateEvent>(PlayerKillstreakState);
        EventManager.Instance.AddListener<KillstreakBannerEvent>(KillstreakBanner);
    }

    public virtual void UnsubscribeEvents()
    {
        if (EventManager.Instance == null) return;
        EventManager.Instance.RemoveListener<GameMainMenuEvent>(GameMainMenu);
        EventManager.Instance.RemoveListener<GameCreditsEvent>(GameCredits);
        EventManager.Instance.RemoveListener<GameCreateSessionEvent>(GameCreateSession);
        EventManager.Instance.RemoveListener<GameJoinSessionEvent>(GameJoinSession);
        EventManager.Instance.RemoveListener<GameResumeEvent>(GameResume);
        EventManager.Instance.RemoveListener<GamePausedEvent>(GamePaused);
        EventManager.Instance.RemoveListener<GameOverEvent>(GameOver);
        EventManager.Instance.RemoveListener<GameErrorEvent>(GameError);
        EventManager.Instance.RemoveListener<GameChangeMapEvent>(GameChangeMap);
        EventManager.Instance.RemoveListener<GameTimerChangedEvent>(GameTimerChanged);
        EventManager.Instance.RemoveListener<PlayerHealthChangedEvent>(PlayerHealthChanged);
        EventManager.Instance.RemoveListener<PlayerScoreChangedEvent>(PlayerScoreChanged);
        EventManager.Instance.RemoveListener<SessionIDChangedEvent>(SessionIDChanged);
        EventManager.Instance.RemoveListener<FpsChangedEvent>(FpsChanged);
        EventManager.Instance.RemoveListener<PlayerMagChangedEvent>(PlayerMagChanged);
        EventManager.Instance.RemoveListener<PlayerGrenadeChangedEvent>(PlayerGrenadeChanged);
        EventManager.Instance.RemoveListener<PlayerCrouchChangedEvent>(PlayerCrouchChanged);
        EventManager.Instance.RemoveListener<HitmarkerEvent>(Hitmarker);
        EventManager.Instance.RemoveListener<KillFeedEvent>(KillFeed);
        EventManager.Instance.RemoveListener<PlayerRespawnCountdownEvent>(PlayerRespawnCountdown);
        EventManager.Instance.RemoveListener<PlayerKillstreakStateEvent>(PlayerKillstreakState);
        EventManager.Instance.RemoveListener<KillstreakBannerEvent>(KillstreakBanner);
    }

    protected override void Awake() { base.Awake(); SubscribeEvents(); }
    public override void OnDestroy() { UnsubscribeEvents(); base.OnDestroy(); }

    protected virtual void GameMainMenu(GameMainMenuEvent e) { }
    protected virtual void GameCredits(GameCreditsEvent e) { }
    protected virtual void GameCreateSession(GameCreateSessionEvent e) { }
    protected virtual void GameJoinSession(GameJoinSessionEvent e) { }
    protected virtual void GameResume(GameResumeEvent e) { }
    protected virtual void GamePaused(GamePausedEvent e) { }
    protected virtual void GameOver(GameOverEvent e) { }
    protected virtual void GameChangeMap(GameChangeMapEvent e) { }
    protected virtual void GameError(GameErrorEvent e) { }
    protected virtual void GameTimerChanged(GameTimerChangedEvent e) { }
    protected virtual void PlayerHealthChanged(PlayerHealthChangedEvent e) { }
    protected virtual void PlayerScoreChanged(PlayerScoreChangedEvent e) { }
    protected virtual void SessionIDChanged(SessionIDChangedEvent e) { }
    protected virtual void FpsChanged(FpsChangedEvent e) { }
    protected virtual void PlayerMagChanged(PlayerMagChangedEvent e) { }
    protected virtual void PlayerGrenadeChanged(PlayerGrenadeChangedEvent e) { }
    protected virtual void PlayerCrouchChanged(PlayerCrouchChangedEvent e) { }
    protected virtual void Hitmarker(HitmarkerEvent e) { }
    protected virtual void KillFeed(KillFeedEvent e) { }
    protected virtual void PlayerRespawnCountdown(PlayerRespawnCountdownEvent e) { }
    protected virtual void PlayerKillstreakState(PlayerKillstreakStateEvent e) { }
    protected virtual void KillstreakBanner(KillstreakBannerEvent e) { }
}
