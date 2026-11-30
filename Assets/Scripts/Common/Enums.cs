public enum GameState
{
    Menu,
    Playing,
    Paused,
    GameOver
}

public enum MapState
{
    Test = 0,
    ESIEE_IT = 1,
    Yassine = 2,
    Clement = 3
}

public enum WeaponType
{
    M4 = 0,
    M19 = 1,
    MP5 = 2,
    FR_F2 = 3
}

public enum BotDifficulty
{
    Easy = 0,
    Normal = 1,
    Hard = 2,
    Veteran = 3
}

public enum ArenaLightingMode
{
    NeonSunset = 0,
    NeonNight = 1,
    TacticalDay = 2
}

public enum BindableAction
{
    MoveForward = 0,
    MoveBackward = 1,
    MoveLeft = 2,
    MoveRight = 3,
    Jump = 4,
    Sprint = 5,
    Crouch = 6,
    Reload = 7,
    Grenade = 8,
    Weapon1 = 9,
    Weapon2 = 10,
    Scoreboard = 11
}

public enum PlayerState
{
    Iddle,
    Walk,
    Run,
    ReverseWalk
}
