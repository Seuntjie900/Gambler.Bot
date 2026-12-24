using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using static Gambler.Bot.Engine.Tests.Fixtures;

namespace Gambler.Bot.Engine.Tests;

/// <summary>Scripts in every language, run by a whole betting session or simulation.</summary>
public sealed class ProgrammerSessionTests : IDisposable
{
    readonly string _file = Path.GetTempFileName();
    readonly List<string> _scriptErrors = new();

    public void Dispose() => File.Delete(_file);

    BaseStrategy Create(string language, string script)
    {
        File.WriteAllText(_file, script);
        BaseStrategy strategy = language switch
        {
            "lua" => new ProgrammerLUA(),
            "js" => new ProgrammerJS(),
            "py" => new ProgrammerPython(),
            _ => new ProgrammerCS(),
        };
        var programmer = (IProgrammerMode)strategy;
        programmer.FileName = _file;
        programmer.OnScriptError += (_, e) => _scriptErrors.Add(e.Message);
        strategy.Config = Dice;
        programmer.CreateRuntime();
        return strategy;
    }

    async Task<SessionResult> Run(BaseStrategy strategy, FakeExecutor executor, long bets = 0, ErrorPolicy? errors = null,
        InternalBetSettings? settings = null, FakeClock? clock = null, Bet? resumeFrom = null)
    {
        // as the bot does on Start
        ((IProgrammerMode)strategy).LoadScript();
        var context = new BettingContext(executor, strategy, settings ?? new InternalBetSettings(), new SessionStats(true), Games.Dice);
        var session = new BettingSession(context, new BettingSessionOptions { ErrorPolicy = errors, Clock = clock ?? new FakeClock(), ApplyBetDelays = clock != null });
        return await session.RunAsync(bets, resumeFrom: resumeFrom);
    }

    static decimal[] Amounts(FakeExecutor executor) => executor.Placed.Select(b => b.Amount).ToArray();

    // doubles after a loss, back to 1 after a win, stops at a profit of 2
    static string Martingale(string language) => language switch
    {
        "lua" => """
            function Reset() NextBet.Amount=1 NextBet.Chance=49.5 NextBet.High=true end
            function CalculateBet()
              if Stats.Profit >= 2 then Stop() return end
              if Win then NextBet.Amount=1 else NextBet.Amount=PreviousBet.TotalAmount*2 end
            end
            """,
        "js" => """
            function Reset() { NextBet.Amount=1; NextBet.Chance=49.5; NextBet.High=true; }
            function CalculateBet() {
              if (Stats.Profit >= 2) { Stop(); return; }
              NextBet.Amount = Win ? 1 : PreviousBet.TotalAmount*2;
            }
            """,
        "py" => """
            def Reset():
                NextBet.Amount=1
                NextBet.Chance=49.5
                NextBet.High=True
            def CalculateBet():
                if Stats.Profit >= 2:
                    Stop()
                    return
                NextBet.Amount = 1 if Win else PreviousBet.TotalAmount*2
            """,
        _ => """
            void Reset() { NextBet.Amount=1m; NextBet.Chance=49.5m; NextBet.High=true; }
            void CalculateBet() {
              if (Stats.Profit >= 2) { Stop(); return; }
              NextBet.Amount = Win ? 1m : PreviousBet.TotalAmount*2;
            }
            """,
    };

    static string OnErrorReset(string language) => language switch
    {
        "lua" => "\nluanet.load_assembly('Gambler.Bot.Strategies')\nlocal A=luanet.import_type('Gambler.Bot.Helpers.ErrorActions')\nfunction OnError(e) e.Action=A.Reset e.Handled=true end",
        "js" => "\nfunction OnError(e) { e.Action='Reset'; e.Handled=true; }",
        "py" => "\ndef OnError(e):\n    e.Action=type(e.Action).Reset\n    e.Handled=True\n",
        _ => "\nvoid OnError(dynamic e) { e.Action=Gambler.Bot.Helpers.ErrorActions.Reset; e.Handled=true; }",
    };

    [Theory]
    [InlineData("lua")]
    [InlineData("js")]
    [InlineData("py")]
    [InlineData("cs")]
    public async Task BetsUntilTheScriptStops(string language)
    {
        var executor = new FakeExecutor(false, false, true, true, true);

        SessionResult result = await Run(Create(language, Martingale(language)), executor);

        Assert.Empty(_scriptErrors);
        Assert.Equal(SessionEndReason.Stopped, result.Reason);
        Assert.Equal(new[] { 1m, 2m, 4m, 1m }, Amounts(executor));
        Assert.All(executor.Placed, b => Assert.Equal((49.5m, true), (((PlaceDiceBet)b).Chance, ((PlaceDiceBet)b).High)));
    }

    [Theory]
    [InlineData("lua")]
    [InlineData("js")]
    [InlineData("py")]
    [InlineData("cs")]
    public async Task ResumesFromTheLastBet(string language)
    {
        var executor = new FakeExecutor(true);

        await Run(Create(language, Martingale(language)), executor, bets: 1, resumeFrom: DiceBet(win: false, amount: 8m));

        Assert.Empty(_scriptErrors);
        Assert.Equal(new[] { 16m }, Amounts(executor));
    }

    [Theory]
    [InlineData("lua")]
    [InlineData("js")]
    [InlineData("py")]
    [InlineData("cs")]
    public async Task FailedBet_WithoutOnError_UsesTheUsersSetting(string language)
    {
        var executor = new FakeExecutor(false, null, false);

        SessionResult result = await Run(Create(language, Martingale(language)), executor, bets: 2,
            errors: new ErrorPolicy(_ => ErrorActions.Retry) { MaxRetries = 1 });

        Assert.Empty(_scriptErrors);
        Assert.Equal(SessionEndReason.BetLimitReached, result.Reason);
        Assert.Equal(new[] { 1m, 2m, 2m }, Amounts(executor));
    }

    [Theory]
    [InlineData("lua")]
    [InlineData("js")]
    [InlineData("py")]
    [InlineData("cs")]
    public async Task FailedBet_OnErrorOverridesTheUsersSetting(string language)
    {
        var executor = new FakeExecutor(false, null, false);

        SessionResult result = await Run(Create(language, Martingale(language) + OnErrorReset(language)), executor, bets: 2,
            errors: new ErrorPolicy(_ => ErrorActions.Stop) { MaxRetries = 1 });

        Assert.Empty(_scriptErrors);
        Assert.Equal(SessionEndReason.BetLimitReached, result.Reason);
        Assert.Equal(new[] { 1m, 2m, 1m }, Amounts(executor));
    }

    // dice, then limbo after the first bet, then dice again after the second
    [Theory]
    [InlineData("lua", "function D() NextBet.Amount=1 NextBet.Chance=49.5 end\nfunction Reset() D() end\nfunction CalculateBet() if Stats.Bets==1 then ChangeGame('Limbo') NextBet.Payout=3 elseif Stats.Bets==3 then ChangeGame('Dice') D() end end")]
    [InlineData("js", "function D() { NextBet.Amount=1; NextBet.Chance=49.5; }\nfunction Reset() { D(); }\nfunction CalculateBet() { if (Stats.Bets==1) { ChangeGame('Limbo'); NextBet.Payout=3; } else if (Stats.Bets==3) { ChangeGame('Dice'); D(); } }")]
    [InlineData("py", "def D():\n    NextBet.Amount=1\n    NextBet.Chance=49.5\ndef Reset():\n    D()\ndef CalculateBet():\n    if Stats.Bets==1:\n        ChangeGame('Limbo')\n        NextBet.Payout=3\n    elif Stats.Bets==3:\n        ChangeGame('Dice')\n        D()\n")]
    [InlineData("cs", "void D() { NextBet.Amount=1m; NextBet.Chance=49.5m; }\nvoid Reset() { D(); }\nvoid CalculateBet() { if (Stats.Bets==1) { ChangeGame(\"Limbo\"); NextBet.Payout=3m; } else if (Stats.Bets==3) { ChangeGame(\"Dice\"); D(); } }")]
    public async Task SwitchesGamesWhileBetting(string language, string script)
    {
        var executor = new FakeExecutor(true, true, true, true);

        await Run(Create(language, script), executor, bets: 4);

        Assert.Empty(_scriptErrors);
        Assert.Equal(new[] { Games.Dice, Games.Limbo, Games.Limbo, Games.Dice }, executor.Placed.Select(b => b.Game));
        Assert.Equal(new[] { 1m, 1m, 1m, 1m }, Amounts(executor));
        // not setting anything repeats the limbo bet
        Assert.Equal(new[] { 3m, 3m }, executor.Placed.OfType<PlaceLimboBet>().Select(b => b.Payout));
    }

    [Theory]
    [InlineData("lua", "function CalculateBet() if Stats.Bets==1 then BetDelay=2000 end end\nfunction Reset() NextBet.Amount=1 NextBet.Chance=50 end")]
    [InlineData("js", "function CalculateBet() { if (Stats.Bets==1) BetDelay=2000; }\nfunction Reset() { NextBet.Amount=1; NextBet.Chance=50; }")]
    [InlineData("py", "def CalculateBet():\n    global BetDelay\n    if Stats.Bets==1: BetDelay=2000\ndef Reset():\n    NextBet.Amount=1\n    NextBet.Chance=50\n")]
    [InlineData("cs", "void CalculateBet() { if (Stats.Bets==1) BetDelay=2000; }\nvoid Reset() { NextBet.Amount=1m; NextBet.Chance=50m; }")]
    public async Task BetDelayWaitsOnce(string language, string script)
    {
        var clock = new FakeClock();

        await Run(Create(language, script), new FakeExecutor(true, true, true), bets: 3, clock: clock);

        Assert.Empty(_scriptErrors);
        Assert.Equal(TimeSpan.FromSeconds(2), Assert.Single(clock.Delays));
    }

    [Fact]
    public async Task LegacyScript_StartsAndResetsWithItsOwnValues()
    {
        var settings = new InternalBetSettings();
        settings.Triggers.Add(AtBets(TriggerAction.Reset, 2));
        var executor = new FakeExecutor(false, false, false);

        await Run(Create("lua", "nextbet=0.5\nchance=48\nbethigh=true\nfunction dobet() nextbet=previousbet*2 bethigh=not bethigh end"), executor, bets: 3, settings: settings);

        Assert.Empty(_scriptErrors);
        Assert.Equal(new[] { (0.5m, 48m, true), (1m, 48m, false), (0.5m, 48m, true) },
            executor.Placed.Cast<PlaceDiceBet>().Select(b => (b.Amount, b.Chance, b.High)));
    }

    [Theory]
    [InlineData("lua", "LUATemplate.lua")]
    [InlineData("js", "JSTemplate.js")]
    [InlineData("py", "PYTemplate.py")]
    [InlineData("cs", "CSTemplate.cs")]
    public void DefaultScriptRunsInTheSimulator(string language, string template)
    {
        using Stream stream = typeof(BaseStrategy).Assembly.GetManifestResourceStream("Gambler.Bot.Strategies.Samples." + template)!;
        BaseStrategy strategy = Create(language, new StreamReader(stream).ReadToEnd());
        var simulation = new Simulation(null);
        using var done = new ManualResetEventSlim();
        simulation.OnSimulationComplete += (_, _) => done.Set();

        simulation.Initialize(1m, 50, new FakeProvablyFair(), Site(), strategy, new InternalBetSettings(), "tmp", false);
        simulation.Start(Games.Dice);

        Assert.True(done.Wait(TimeSpan.FromSeconds(30)), "the simulation did not finish");
        Assert.Null(simulation.Error);
        // the balance can run out first
        Assert.True(simulation.TotalBetsPlaced == 50 || simulation.EndReason == "Balance too low for the next bet.", simulation.EndReason);
        Assert.True(simulation.Stats!.Wagered > 0);
    }
}
