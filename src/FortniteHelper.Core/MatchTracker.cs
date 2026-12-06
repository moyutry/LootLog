namespace FortniteHelper.Core;

public enum MatchPhase
{
    NotRunning,
    Lobby,
    Loading,
    Warmup,
    Bus,
    Playing,
    Ending,
}

/// <summary>
/// Tiny state machine fed by <see cref="LogParser"/> events: where is the player right now?
/// Lobby → Loading → Warmup → Bus → Playing → Ending → Lobby.
/// </summary>
public sealed class MatchTracker
{
    public MatchPhase Phase { get; private set; } = MatchPhase.Lobby;

    /// <summary>Holding a weapon in a match: warm-up island or after jumping from the bus.</summary>
    public bool CanShoot => Phase is MatchPhase.Warmup or MatchPhase.Playing;

    /// <summary>Returns true when the phase changed.</summary>
    public bool Process(LogEvent e)
    {
        var before = Phase;
        switch (e)
        {
            case ServerJoinedEvent:
                Phase = MatchPhase.Loading;
                break;

            case LobbyLoadedEvent:
                Phase = MatchPhase.Lobby;
                break;

            case MatchStateEvent ms when Phase != MatchPhase.Lobby:
                if (ms.Current == "InProgress" && Phase == MatchPhase.Loading) Phase = MatchPhase.Warmup;
                else if (ms.Current == "WaitingPostMatch") Phase = MatchPhase.Ending;
                break;

            case GamePhaseEvent gp when Phase != MatchPhase.Lobby:
                if (gp.NewPhase == "Warmup" && Phase == MatchPhase.Loading) Phase = MatchPhase.Warmup;
                else if (gp.NewPhase == "Aircraft" && Phase is MatchPhase.Loading or MatchPhase.Warmup) Phase = MatchPhase.Bus;
                else if (gp.NewPhase is "SafeZones" or "StormForming" && Phase is MatchPhase.Loading or MatchPhase.Warmup) Phase = MatchPhase.Playing;
                else if (gp.NewPhase == "EndGame") Phase = MatchPhase.Ending;
                break;

            case AircraftEvent a when Phase != MatchPhase.Lobby:
                Phase = a.Entered ? MatchPhase.Bus : MatchPhase.Playing;
                break;
        }
        return Phase != before;
    }

    public void Reset(MatchPhase phase = MatchPhase.Lobby) => Phase = phase;
}
