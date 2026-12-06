namespace FortniteHelper.Core;

public abstract record LogEvent;
public sealed record ServerJoinedEvent : LogEvent;
public sealed record LobbyLoadedEvent : LogEvent;
public sealed record MatchStateEvent(string Current) : LogEvent;
public sealed record GamePhaseEvent(string NewPhase) : LogEvent;
public sealed record AircraftEvent(bool Entered) : LogEvent;

public static class FortnitePaths
{
    public static string SavedDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FortniteGame", "Saved");

    public static string CurrentLog => Path.Combine(SavedDir, "Logs", "FortniteGame.log");
    public static string GameUserSettings => Path.Combine(SavedDir, "Config", "WindowsClient", "GameUserSettings.ini");
}

/// <summary>
/// Picks the few FortniteGame.log lines that tell where the player is (lobby / match). Everything else is skipped
/// after a couple of character comparisons, so tailing the log costs next to nothing.
/// </summary>
public static class LogParser
{
    static readonly ServerJoinedEvent Joined = new();
    static readonly LobbyLoadedEvent Lobby = new();
    static readonly AircraftEvent EnterBus = new(true), ExitBus = new(false);

    public static LogEvent? Parse(ReadOnlySpan<char> line)
    {
        // "[2026.11.11-21.25.12:839][673]LogNet: ..." - the category starts after the second ']'
        if (line.Length < 32 || line[0] != '[') return null;
        int b1 = line.IndexOf(']');
        if (b1 < 0) return null;
        int b2 = line[(b1 + 1)..].IndexOf(']');
        if (b2 < 0) return null;
        var body = line[(b1 + b2 + 2)..];
        if (body.Length < 8 || body[0] != 'L' || body[1] != 'o' || body[2] != 'g') return null;

        if (body.StartsWith("LogNet: Welcomed by server")) return Joined;
        if (body.StartsWith("LogLoad: LoadMap: /Game/Maps/Frontend")) return Lobby;

        if (body.StartsWith("LogBattleRoyaleGamePhaseLogic:"))
        {
            const string key = "NewPhase = EAthenaGamePhase::";
            int i = body.IndexOf(key);
            return i < 0 ? null : new GamePhaseEvent(Word(body[(i + key.Length)..]));
        }

        if (body.StartsWith("LogFort: "))
        {
            if (body.StartsWith("LogFort: MatchState changed"))
            {
                int i = body.IndexOf("current=");
                return i < 0 ? null : new MatchStateEvent(Word(body[(i + "current=".Length)..]));
            }
            if (body.StartsWith("LogFort: EnterAircraft:")) return EnterBus;
            if (body.StartsWith("LogFort: ExitAircraft:")) return ExitBus;
        }
        return null;
    }

    static string Word(ReadOnlySpan<char> s)
    {
        int i = 0;
        while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
        return s[..i].ToString();
    }
}
