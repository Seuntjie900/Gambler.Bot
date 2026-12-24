using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;

namespace Gambler.Bot.Strategies.Tests.Strategies
{
    /// <summary>What scripts can rely on in every programmer mode language.</summary>
    public sealed class ProgrammerModeTests : IDisposable
    {
        readonly string file = Path.GetTempFileName();
        readonly List<string> scriptErrors = new();
        readonly List<string> currencies = new();
        readonly SessionStats stats = new();
        readonly SiteDetails site = new()
        {
            name = "site",
            Currencies = new[] { "btc", "eth" },
            GameSettings = new()
            {
                ["Dice"] = new DiceConfig { Edge = 1, MaxRoll = 100 },
                ["Limbo"] = new LimboConfig { Edge = 4 },
            },
        };

        public void Dispose() => File.Delete(file);

        BaseStrategy Load(string language, string script)
        {
            File.WriteAllText(file, script);
            BaseStrategy strategy = language switch
            {
                "lua" => new ProgrammerLUA(),
                "js" => new ProgrammerJS(),
                "py" => new ProgrammerPython(),
                _ => new ProgrammerCS(),
            };
            var programmer = (IProgrammerMode)strategy;
            programmer.FileName = file;
            programmer.OnScriptError += (_, e) => scriptErrors.Add(e.Message);
            programmer.OnSetCurrency += (_, e) => currencies.Add(e.Message);
            strategy.OnNeedStats += (_, _) => stats;
            strategy.NeedBalance += () => 1m;
            strategy.Config = site.GameSettings["Dice"];
            programmer.CreateRuntime();
            programmer.LoadScript();
            Sync(strategy);
            return strategy;
        }

        // the betting session does this after loading the script and after every bet
        void Sync(BaseStrategy strategy)
        {
            var programmer = (IProgrammerMode)strategy;
            programmer.UpdateSessionStats(stats);
            programmer.UpdateSiteStats(new SiteStats { Balance = 1m });
            programmer.UpdateSite(site, "btc");
        }

        static DiceBet LostDice(decimal amount) => new() { TotalAmount = amount, Chance = 49.5m, High = true, Profit = -amount };

        static BotErrorEventArgs Error() => new(new Common.Events.ErrorEventArgs { Type = ErrorType.BetTooLow, Message = "too low" });

        const string LuaBet = "function Reset() NextBet.Amount=1 NextBet.Chance=49.5 end\nfunction CalculateBet() end\n";
        const string JsBet = "function Reset() { NextBet.Amount=1; NextBet.Chance=49.5; }\nfunction CalculateBet() { }\n";
        const string PyBet = "def Reset():\n    NextBet.Amount=1\n    NextBet.Chance=49.5\ndef CalculateBet():\n    pass\n";
        const string CsBet = "void Reset() { NextBet.Amount=1m; NextBet.Chance=49.5m; }\nvoid CalculateBet() { }\n";

        [Theory]
        [InlineData("lua", "LUATemplate.lua")]
        [InlineData("js", "JSTemplate.js")]
        [InlineData("py", "PYTemplate.py")]
        [InlineData("cs", "CSTemplate.cs")]
        public void DefaultScriptBets(string language, string template)
        {
            using var stream = typeof(BaseStrategy).Assembly.GetManifestResourceStream("Gambler.Bot.Strategies.Samples." + template)!;
            var strategy = Load(language, new StreamReader(stream).ReadToEnd());

            var first = Assert.IsType<PlaceDiceBet>(strategy.RunReset(Games.Dice));
            var next = Assert.IsType<PlaceDiceBet>(strategy.CalculateNextBet(LostDice(first.Amount), false));

            Assert.Empty(scriptErrors);
            Assert.Equal((0.00000001m, 49.5m), (first.Amount, first.Chance));
            Assert.Equal(0.00000002m, next.Amount);
        }

        [Theory]
        [InlineData("lua", LuaBet)]
        [InlineData("js", JsBet)]
        [InlineData("py", PyBet)]
        [InlineData("cs", CsBet)]
        public void OnErrorIsOptional(string language, string script)
        {
            var strategy = Load(language, script);
            strategy.RunReset(Games.Dice);
            var error = Error();

            strategy.OnError(error);

            Assert.Empty(scriptErrors);
            Assert.False(error.Handled);
        }

        [Theory]
        [InlineData("lua", LuaBet + "luanet.load_assembly('Gambler.Bot.Strategies')\nlocal A=luanet.import_type('Gambler.Bot.Helpers.ErrorActions')\nfunction OnError(e) e.Action=A.Stop e.Handled=true end")]
        [InlineData("js", JsBet + "function OnError(e) { e.Action=3; e.Handled=true; }")]
        [InlineData("py", PyBet + "def OnError(e):\n    e.Action=type(e.Action).Stop\n    e.Handled=True\n")]
        [InlineData("cs", CsBet + "void OnError(dynamic e) { e.Action=Gambler.Bot.Helpers.ErrorActions.Stop; e.Handled=true; }")]
        [InlineData("cs", CsBet + "object OnError(dynamic e) { e.Action=Gambler.Bot.Helpers.ErrorActions.Stop; e.Handled=true; return null; }")]
        public void OnErrorDecidesTheAction(string language, string script)
        {
            var strategy = Load(language, script);
            strategy.RunReset(Games.Dice);
            var error = Error();

            strategy.OnError(error);

            Assert.Empty(scriptErrors);
            Assert.Equal((true, ErrorActions.Stop), (error.Handled, error.Action));
        }

        [Theory]
        [InlineData("lua", LuaBet + "function OnError(e) nope() end")]
        [InlineData("js", JsBet + "function OnError(e) { nope(); }")]
        [InlineData("py", PyBet + "def OnError(e):\n    nope()\n")]
        [InlineData("cs", CsBet + "void OnError(dynamic e) { throw new Exception(\"nope\"); }")]
        public void AnErrorInOnErrorIsReported(string language, string script)
        {
            var strategy = Load(language, script);

            strategy.OnError(Error());

            Assert.Contains("nope", Assert.Single(scriptErrors));
        }

        [Theory]
        [InlineData("lua", "function Go() ChangeGame('Limbo') NextBet.Amount=2 NextBet.Payout=3 end\nfunction Reset() Go() end\nfunction CalculateBet() Go() end")]
        [InlineData("js", "function Go() { ChangeGame('Limbo'); NextBet.Amount=2; NextBet.Payout=3; }\nfunction Reset() { Go(); }\nfunction CalculateBet() { Go(); }")]
        [InlineData("py", "def Go():\n    ChangeGame('Limbo')\n    NextBet.Amount=2\n    NextBet.Payout=3\ndef Reset():\n    Go()\ndef CalculateBet():\n    Go()\n")]
        [InlineData("cs", "void Go() { ChangeGame(\"Limbo\"); NextBet.Amount=2m; NextBet.Payout=3m; }\nvoid Reset() { Go(); }\nvoid CalculateBet() { Go(); }")]
        public void ChangeGameWorksInResetAndCalculateBet(string language, string script)
        {
            var strategy = Load(language, script);

            var first = Assert.IsType<PlaceLimboBet>(strategy.RunReset(Games.Dice));
            var next = Assert.IsType<PlaceLimboBet>(strategy.CalculateNextBet(LostDice(1), false));

            Assert.Empty(scriptErrors);
            Assert.Equal((2m, 3m), (first.Amount, first.Payout));
            Assert.Equal((2m, 3m), (next.Amount, next.Payout));
        }

        [Theory]
        [InlineData("lua", "function Reset() SetCurrency('eth') end")]
        [InlineData("js", "function Reset() { SetCurrency('eth'); }")]
        [InlineData("py", "def Reset():\n    SetCurrency('eth')\n")]
        [InlineData("cs", "void Reset() { SetCurrency(\"eth\"); }")]
        public void SetCurrencyAsksForTheCurrency(string language, string script)
        {
            Load(language, script).RunReset(Games.Dice);

            Assert.Empty(scriptErrors);
            Assert.Equal("eth", Assert.Single(currencies));
        }

        [Fact]
        public void LuaBetsOnLimbo()
        {
            var lua = Load("lua", "function Reset() NextBet.Amount=1 NextBet.Payout=2 end\nfunction CalculateBet() NextBet.Amount=PreviousBet.TotalAmount*2 end");

            var first = Assert.IsType<PlaceLimboBet>(lua.RunReset(Games.Limbo));
            var next = Assert.IsType<PlaceLimboBet>(lua.CalculateNextBet(new LimboBet { TotalAmount = 1, Payout = 2 }, false));

            Assert.Empty(scriptErrors);
            Assert.Equal((1m, 2m), (first.Amount, first.Payout));
            Assert.Equal((2m, 2m), (next.Amount, next.Payout));
        }

        const string Legacy = "chance=48\nnextbet=0.5\nbethigh=true\nfunction dobet() nextbet=previousbet*2 chance=24 bethigh=false end";

        [Fact]
        public void LegacyLuaStartsAndResetsWithTheScriptsOwnValues()
        {
            var lua = Load("lua", Legacy);

            var first = Assert.IsType<PlaceDiceBet>(lua.RunReset(Games.Dice));
            Sync(lua);
            var next = Assert.IsType<PlaceDiceBet>(lua.CalculateNextBet(LostDice(0.5m), false));
            Sync(lua);
            var reset = Assert.IsType<PlaceDiceBet>(lua.RunReset(Games.Dice));

            Assert.Empty(scriptErrors);
            Assert.Equal((0.5m, 48m, true), (first.Amount, first.Chance, first.High));
            Assert.Equal((1m, 24m, false), (next.Amount, next.Chance, next.High));
            Assert.Equal((0.5m, 48m, true), (reset.Amount, reset.Chance, reset.High));
        }

        [Fact]
        public void LegacyLuaBetsOnLimboByChance()
        {
            var lua = Load("lua", Legacy);

            var first = Assert.IsType<PlaceLimboBet>(lua.RunReset(Games.Limbo));
            var next = Assert.IsType<PlaceLimboBet>(lua.CalculateNextBet(new LimboBet { TotalAmount = 0.5m, Payout = 2 }, false));

            Assert.Empty(scriptErrors);
            // (100 - 4) / chance
            Assert.Equal((0.5m, 2m), (first.Amount, first.Payout));
            Assert.Equal((1m, 4m), (next.Amount, next.Payout));
        }

        static string InReset(string language, string body) => language switch
        {
            "lua" => $"function Reset() {body} end",
            "js" => $"function Reset() {{ {body} }}",
            "py" => $"def Reset():\n    {body}\n",
            _ => $"void Reset() {{ {body} }}",
        };

        public static TheoryData<string> Languages => new() { "lua", "js", "py", "cs" };

        [Theory, MemberData(nameof(Languages))]
        public void FunctionsReachTheBot(string language)
        {
            string dec = language == "cs" ? "m" : "", yes = language == "py" ? "True" : "true";
            string body = $"Withdraw(\"addr\", 0.1{dec}); Tip(\"bob\", 0.2{dec}); Bank(0.3{dec}); Invest(0.4{dec}); ResetSeed(); ResetStats(); Alarm(); Ching(); "
                + $"Print(\"hi\"); RunSim(5{dec}, 100, {yes}); ExportSim(\"f.csv\"); SetBotSpeed({yes}, 2.5{dec}); Read(\"q\", 2); Readadv(\"r\", 3, \"i\", \"c\", \"o\"); Sleep(1); Stop()"
                + (language is "js" or "cs" ? ";" : "");
            var strategy = Load(language, InReset(language, body));
            var programmer = (IProgrammerMode)strategy;
            var calls = new List<string>();
            programmer.OnWithdraw += (_, e) => calls.Add(FormattableString.Invariant($"withdraw {e.Address} {e.Amount}"));
            programmer.OnTip += (_, e) => calls.Add(FormattableString.Invariant($"tip {e.Receiver} {e.Amount}"));
            programmer.OnBank += (_, e) => calls.Add(FormattableString.Invariant($"bank {e.Amount}"));
            programmer.OnInvest += (_, e) => calls.Add(FormattableString.Invariant($"invest {e.Amount}"));
            programmer.OnResetSeed += (_, _) => calls.Add("seed");
            programmer.OnResetStats += (_, _) => calls.Add("stats");
            programmer.OnAlarm += (_, _) => calls.Add("alarm");
            programmer.OnChing += (_, _) => calls.Add("ching");
            programmer.OnPrint += (_, e) => calls.Add("print " + e.Message);
            programmer.OnRunSim += (_, e) => calls.Add(FormattableString.Invariant($"sim {e.Balance:0} {e.Bets} {e.WriteLog}"));
            programmer.OnExportSim += (_, e) => calls.Add("export " + e.FileName);
            programmer.OnSetBotSpeed += (_, e) => calls.Add(FormattableString.Invariant($"speed {e.Enabled} {e.BetsPerSecond}"));
            programmer.OnRead += (_, e) => calls.Add($"read {e.Prompt} {e.DataType}");
            programmer.OnReadAdv += (_, e) => calls.Add($"readadv {e.Prompt} {e.DataType} {e.userinputext} {e.btncanceltext} {e.btnoktext}");
            strategy.Stop += (_, _) => calls.Add("stop");

            strategy.RunReset(Games.Dice);

            Assert.Empty(scriptErrors);
            Assert.Equal(new[] { "withdraw addr 0.1", "tip bob 0.2", "bank 0.3", "invest 0.4", "seed", "stats", "alarm", "ching", "print hi",
                "sim 5 100 True", "export f.csv", "speed True 2.5", "read q 2", "readadv r 3 i c o", "stop" }, calls);
        }

        [Theory]
        [InlineData("lua", "NextBet.Amount=Balance+SiteStats.Balance+Stats.Bets+SiteDetails.GameSettings['Limbo'].Edge+Read('q',2) if Currency=='btc' and SiteDetails.Name=='site' and InSimulation then NextBet.High=true end")]
        [InlineData("js", "NextBet.Amount=Balance+SiteStats.Balance+Stats.Bets+SiteDetails.GameSettings['Limbo'].Edge+Read('q',2); NextBet.High=Currency=='btc' && SiteDetails.Name=='site' && InSimulation;")]
        [InlineData("py", "NextBet.Amount=Balance+SiteStats.Balance+Stats.Bets+SiteDetails.GameSettings['Limbo'].Edge+Read('q',2); NextBet.High=Currency=='btc' and SiteDetails.Name=='site' and InSimulation")]
        [InlineData("cs", "NextBet.Amount=Balance+SiteStats.Balance+Stats.Bets+SiteDetails.GameSettings[\"Limbo\"].Edge+(decimal)Read(\"q\",2); NextBet.High=Currency==\"btc\" && SiteDetails.Name==\"site\" && InSimulation;")]
        public void VariablesAreAvailableInReset(string language, string body)
        {
            var strategy = Load(language, InReset(language, body));
            ((IProgrammerMode)strategy).SetSimulation(true);
            ((IProgrammerMode)strategy).OnRead += (_, e) => e.Result = 10m;

            var bet = Assert.IsType<PlaceDiceBet>(strategy.RunReset(Games.Dice));

            Assert.Empty(scriptErrors);
            // balance 1 + site balance 1 + no bets + limbo edge 4 + answer 10
            Assert.Equal((16m, true), (bet.Amount, bet.High));
        }

        [Theory]
        [InlineData("lua", "Dice", "NextBet.Chance=40")]
        [InlineData("lua", "Twist", "NextBet.Chance=40")]
        [InlineData("lua", "HiLo", "NextBet.Chance=40")]
        [InlineData("lua", "Limbo", "NextBet.Payout=3")]
        [InlineData("lua", "Crash", "NextBet.Payout=3")]
        [InlineData("lua", "RangeDice", "NextBet.Min=20 NextBet.Max=70")]
        [InlineData("js", "Dice", "NextBet.Chance=40")]
        [InlineData("js", "Twist", "NextBet.Chance=40")]
        [InlineData("js", "HiLo", "NextBet.Chance=40")]
        [InlineData("js", "Limbo", "NextBet.Payout=3")]
        [InlineData("js", "Crash", "NextBet.Payout=3")]
        [InlineData("js", "RangeDice", "NextBet.Min=20; NextBet.Max=70")]
        [InlineData("py", "Dice", "NextBet.Chance=40")]
        [InlineData("py", "Twist", "NextBet.Chance=40")]
        [InlineData("py", "HiLo", "NextBet.Chance=40")]
        [InlineData("py", "Limbo", "NextBet.Payout=3")]
        [InlineData("py", "Crash", "NextBet.Payout=3")]
        [InlineData("py", "RangeDice", "NextBet.Min=20; NextBet.Max=70")]
        [InlineData("cs", "Dice", "NextBet.Chance=40m;")]
        [InlineData("cs", "Twist", "NextBet.Chance=40m;")]
        [InlineData("cs", "HiLo", "NextBet.Chance=40m;")]
        [InlineData("cs", "Limbo", "NextBet.Payout=3m;")]
        [InlineData("cs", "Crash", "NextBet.Payout=3m;")]
        [InlineData("cs", "RangeDice", "NextBet.Min=20m; NextBet.Max=70m;")]
        public void EveryGameCanBeBetOnAndRepeated(string language, string game, string body)
        {
            string calculate = language switch
            {
                "lua" => "\nfunction CalculateBet() end",
                "js" => "\nfunction CalculateBet() { }",
                "py" => "\ndef CalculateBet():\n    pass\n",
                _ => "\nvoid CalculateBet() { }",
            };
            var strategy = Load(language, InReset(language, "NextBet.Amount=2; " + body) + calculate);
            var wanted = Enum.Parse<Games>(game);

            PlaceBet first = strategy.RunReset(wanted);
            Assert.Empty(scriptErrors);
            Bet result = first switch
            {
                PlaceDiceBet b => new DiceBet { TotalAmount = b.Amount, Chance = b.Chance },
                Common.Games.Twist.PlaceTwistBet b => new Common.Games.Twist.TwistBet { TotalAmount = b.Amount, Chance = b.Chance },
                Common.Games.HiLo.PlaceHiLoBet b => new Common.Games.HiLo.HiLoBet { TotalAmount = b.Amount, Chance = b.Chance },
                PlaceLimboBet b => new LimboBet { TotalAmount = b.Amount, Payout = b.Payout },
                Common.Games.Crash.PlaceCrashBet b => new Common.Games.Crash.CrashBet { TotalAmount = b.Amount, Payout = b.Payout },
                Common.Games.RangeDice.PlaceRangeDiceBet b => new Common.Games.RangeDice.RangeDiceBet { TotalAmount = b.Amount, Min = b.Min, Max = b.Max },
                _ => throw new InvalidOperationException(first?.ToString()),
            };
            PlaceBet next = strategy.CalculateNextBet(result, false);

            Assert.Empty(scriptErrors);
            Assert.Equal((wanted, 2m), (first.Game, first.Amount));
            Assert.Equal(Describe(first), Describe(next));
        }

        static string Describe(PlaceBet bet) => string.Join(", ", bet.GetType().GetProperties()
            .Where(p => p.Name != nameof(PlaceBet.GUID)).OrderBy(p => p.Name).Select(p => FormattableString.Invariant($"{p.Name}={p.GetValue(bet)}")));

        [Theory]
        [InlineData("lua", "Print(base) base=2", "Print(base)")]
        [InlineData("js", "Print(base); base=2;", "Print(base);")]
        [InlineData("cs", "Print(baseBet.ToString()); baseBet=2;", "Print(baseBet.ToString());")]
        public void ConsoleReachesTheScriptsVariables(string language, string change, string show)
        {
            var strategy = Load(language, language switch
            {
                "lua" => "base=1\n" + LuaBet,
                "js" => "var base=1;\n" + JsBet,
                _ => "int baseBet=1;\n" + CsBet,
            });
            var programmer = (IProgrammerMode)strategy;
            var printed = new List<string>();
            programmer.OnPrint += (_, e) => printed.Add(e.Message);

            programmer.ExecuteCommand(change);
            programmer.ExecuteCommand(show);

            Assert.Empty(scriptErrors);
            Assert.Equal(new[] { "1", "2" }, printed);
        }

        [Theory]
        [InlineData("lua", "nope()")]
        [InlineData("js", "nope();")]
        [InlineData("py", "nope()")]
        [InlineData("cs", "throw new Exception(\"nope\");")]
        public void AnErrorInTheScriptIsReportedAndGivesNoBet(string language, string body)
        {
            var strategy = Load(language, InReset(language, body));

            Assert.Null(strategy.RunReset(Games.Dice));
            Assert.Contains("nope", Assert.Single(scriptErrors));
        }
    }
}
