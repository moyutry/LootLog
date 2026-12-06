using FortniteHelper.Core;
using Xunit;

namespace FortniteHelper.Tests;

public class LogParserTests
{
    [Fact]
    public void ParsesTheLinesThatMatter()
    {
        Assert.IsType<ServerJoinedEvent>(LogParser.Parse("[2026.11.11-21.25.12:839][673]LogNet: Welcomed by server (Level: /Delilah/Maps/Delilah_Terrain?VerseURI=/Fortnite.com/GameFeatures/BRRoot)"));
        Assert.IsType<LobbyLoadedEvent>(LogParser.Parse("[2026.11.11-21.43.56:679][  1]LogLoad: LoadMap: /Game/Maps/Frontend?closed"));
        Assert.Equal("Aircraft", Assert.IsType<GamePhaseEvent>(LogParser.Parse("[2026.11.11-21.26.02:469][136]LogBattleRoyaleGamePhaseLogic: HandleGamePhaseChanged. OldPhase = EAthenaGamePhase::Warmup. NewPhase = EAthenaGamePhase::Aircraft")).NewPhase);
        Assert.Equal("InProgress", Assert.IsType<MatchStateEvent>(LogParser.Parse("[2026.11.11-21.25.18:452][723]LogFort: MatchState changed previous=WaitingToStart current=InProgress")).Current);
        Assert.True(Assert.IsType<AircraftEvent>(LogParser.Parse("[2026.11.11-21.26.02:459][136]LogFort: EnterAircraft: Athena_PlayerController_C_2147482646")).Entered);
        Assert.False(Assert.IsType<AircraftEvent>(LogParser.Parse("[2026.11.11-21.26.31:695][  5]LogFort: ExitAircraft: Athena_PlayerController_C_2147482646 (Pawn PlayerPawn_Athena_C_2147482630)")).Entered);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\tPlaylistName [NoPlaylist]]")]
    [InlineData("[2026.11.11-21.24.39:810][768]LogNet: Browse: /Game/Maps/Frontend?Name=Player")]
    [InlineData("[2026.11.11-21.24.39:810][768]LogGameFeatures: Loading 4156 BuiltIn GameFeaturePlugins.")]
    [InlineData("[2026.11.11-21.29.28:000][  5]LogBattleRoyaleGamePhaseLogic: UpdateGamePhaseStep. Phase = EAthenaGamePhase::SafeZones. PhaseStep = EAthenaGamePhaseStep::StormHolding")]
    public void IgnoresOtherLines(string line) => Assert.Null(LogParser.Parse(line));
}

public class MatchTrackerTests
{
    [Fact]
    public void CrosshairOnlyWhenYouCanShoot()
    {
        var t = new MatchTracker();
        Assert.False(t.CanShoot); // lobby
        t.Process(new ServerJoinedEvent());
        Assert.Equal(MatchPhase.Loading, t.Phase);
        Assert.False(t.CanShoot);
        t.Process(new MatchStateEvent("InProgress"));
        Assert.Equal(MatchPhase.Warmup, t.Phase);
        Assert.True(t.CanShoot);
        t.Process(new AircraftEvent(true));
        Assert.False(t.CanShoot); // on the bus
        t.Process(new AircraftEvent(false));
        Assert.True(t.CanShoot);
        t.Process(new GamePhaseEvent("EndGame"));
        Assert.False(t.CanShoot);
        t.Process(new LobbyLoadedEvent());
        Assert.Equal(MatchPhase.Lobby, t.Phase);
    }

    [Fact]
    public void LateEventsInTheLobbyAreIgnored()
    {
        var t = new MatchTracker();
        Assert.False(t.Process(new AircraftEvent(false)));
        Assert.False(t.Process(new MatchStateEvent("InProgress")));
        Assert.Equal(MatchPhase.Lobby, t.Phase);
    }

    [Fact]
    public void ModesWithoutABusStillCount()
    {
        var t = new MatchTracker();
        t.Process(new ServerJoinedEvent());
        t.Process(new MatchStateEvent("InProgress"));
        Assert.True(t.CanShoot);
        Assert.True(t.Process(new MatchStateEvent("WaitingPostMatch")));
        Assert.False(t.CanShoot);
    }
}
public class ValorantCodeTests
{
    [Fact]
    public void ParsesCommonProCode()
    {
        var p = ValorantCode.Parse("0;P;c;5;h;0;0l;4;0o;2;0a;1;0f;0;1b;0");
        Assert.Equal("#00FFFF", p.Color);
        Assert.False(p.Outlines);
        Assert.True(p.InnerLines);
        Assert.Equal(4, p.InnerLength);
        Assert.Equal(2, p.InnerOffset);
        Assert.Equal(1.0, p.InnerOpacity);
        Assert.Equal(2, p.InnerThickness); // default kept
        Assert.False(p.OuterLines);
    }

    [Fact]
    public void ParsesCustomColorAndStopsAtAdsSection()
    {
        var p = ValorantCode.Parse("0;s;1;P;c;8;u;FF8800FF;d;1;z;3;0b;0;1b;0;A;0l;20;0b;1");
        Assert.Equal("#FF8800", p.Color);
        Assert.True(p.CenterDot);
        Assert.Equal(3, p.DotThickness);
        Assert.False(p.InnerLines); // the ADS section must not override
        Assert.Equal(6, p.InnerLength);
    }

    [Fact]
    public void DefaultsMatchValorantWhenCodeIsMinimal()
    {
        var p = ValorantCode.Parse("0;P;c;1");
        Assert.True(p.Outlines);
        Assert.True(p.InnerLines);
        Assert.True(p.OuterLines);
        Assert.Equal(0.35, p.OuterOpacity);
    }

    [Fact]
    public void ExportRoundTrips()
    {
        var original = new CrosshairProfile { Color = "#12AB34", CenterDot = true, InnerLength = 9, InnerOffset = 5, OuterLines = false, OutlineOpacity = 1 };
        var back = ValorantCode.Parse(ValorantCode.Export(original));
        Assert.Equal(original.Color, back.Color);
        Assert.Equal(original.CenterDot, back.CenterDot);
        Assert.Equal(original.InnerLength, back.InnerLength);
        Assert.Equal(original.InnerOffset, back.InnerOffset);
        Assert.Equal(original.OuterLines, back.OuterLines);
        Assert.Equal(original.OutlineOpacity, back.OutlineOpacity);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello world")]
    public void RejectsGarbage(string code) => Assert.Throws<FormatException>(() => ValorantCode.Parse(code));
}
