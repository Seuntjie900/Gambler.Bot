using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gambler.Bot.Strategies.Tests.Strategies
{
    /// <summary>Lua scripts using the chance, nextbet and bethigh variables bet on crash and high/low.</summary>
    public sealed class ProgrammerLuaGameTests : IDisposable
    {
        readonly string file = Path.GetTempFileName();
        readonly List<string> scriptErrors = new();

        ProgrammerLUA Create(IGameConfig config, string script)
        {
            File.WriteAllText(file, script);
            var lua = new ProgrammerLUA(NullLogger.Instance) { FileName = file, Config = config };
            lua.OnScriptError += (_, e) => scriptErrors.Add(e.Message);
            lua.CreateRuntime();
            lua.UpdateSite(new SiteDetails { name = "site", Currencies = new[] { "btc" } }, "btc");
            lua.LoadScript();
            return lua;
        }

        public void Dispose() => File.Delete(file);

        const string Script = "chance = 33\nnextbet = 2\nbethigh = true\nfunction dobet()\n nextbet = previousbet * 2\nend";

        [Fact]
        public void Crash()
        {
            var lua = Create(new CrashConfig { Edge = 1 }, Script);

            var first = Assert.IsType<PlaceCrashBet>(lua.RunReset(Games.Crash));
            var next = Assert.IsType<PlaceCrashBet>(lua.CalculateNextBet(new CrashBet { TotalAmount = 2, Payout = 3 }, false));

            Assert.Empty(scriptErrors);
            Assert.Equal((2m, 3m), (first.Amount, first.Payout));
            Assert.Equal((4m, 3m), (next.Amount, next.Payout));
        }

        [Fact]
        public void HiLo()
        {
            var lua = Create(new HiLoConfig { Edge = 1 }, Script);

            var first = Assert.IsType<PlaceHiLoBet>(lua.RunReset(Games.HiLo));
            var next = Assert.IsType<PlaceHiLoBet>(lua.CalculateNextBet(new HiLoBet { TotalAmount = 2, Chance = 33, High = true }, false));

            Assert.Empty(scriptErrors);
            Assert.Equal((2m, 33m, true), (first.Amount, first.Chance, first.High));
            Assert.Equal((4m, 33m, true), (next.Amount, next.Chance, next.High));
        }
    }
}
