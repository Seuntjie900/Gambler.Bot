using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Strategies.Strategies.ChainReactionModels;
using Microsoft.Extensions.Logging.Abstractions;

namespace Gambler.Bot.Strategies.Tests.Strategies
{
    /// <summary>The Lua made from a rule list places the same bets as the rules.</summary>
    public sealed class ChainReactionScriptTests : IDisposable
    {
        const decimal StartBalance = 1000;
        readonly string _file = Path.GetTempFileName();

        static readonly Dictionary<Games, IGameConfig> Configs = new()
        {
            [Games.Dice] = new DiceConfig { Edge = 1, MaxRoll = 99.99m },
            [Games.Limbo] = new LimboConfig { Edge = 1, MaxPayout = 1000 },
            [Games.RangeDice] = new RangeDiceConfig { Edge = 1, MaxRoll = 100, SupportsDouble = true },
        };

        public void Dispose() => File.Delete(_file);

        static ChainReaction Strategy(IEnumerable<ReactionRule> rules, PlaceRangeDiceBet? range = null)
            => new() { StartAmount = 0.00000100m, StartChance = 49.5m, Rules = rules.ToList(), StartRange = range! };

        static Bet Play(PlaceBet placed, bool win, decimal roll)
        {
            Bet bet = placed switch
            {
                PlaceDiceBet dice => new DiceBet { Chance = dice.Chance, High = dice.High, Roll = roll },
                PlaceLimboBet limbo => new LimboBet { Payout = limbo.Payout, Result = roll },
                PlaceRangeDiceBet range => new RangeDiceBet { Type = range.Type, Min = range.Min, Max = range.Max, Min2 = range.Min2, Max2 = range.Max2, Roll = roll },
                _ => throw new NotSupportedException()
            };
            bet.TotalAmount = placed.Amount;
            bet.Profit = win ? placed.Amount * 1.02m : -placed.Amount;
            bet.IsWin = win;
            return bet;
        }

        static string Describe(PlaceBet bet) => bet switch
        {
            PlaceDiceBet dice => $"{dice.Amount:0.0000000000} {dice.Chance:0.000000} {dice.High}",
            PlaceLimboBet limbo => $"{limbo.Amount:0.0000000000} {limbo.Payout:0.000000}",
            PlaceRangeDiceBet range => $"{range.Amount:0.0000000000} {range.Type} {range.Min:0.0000} {range.Max:0.0000} {range.Min2:0.0000} {range.Max2:0.0000}",
            _ => bet.ToString()!
        };

        /// <summary>The bets placed over a fixed row of results, ending where the strategy stops.</summary>
        List<string> Bets(BaseStrategy strategy, Games game, int count, SessionStats stats)
        {
            var bets = new List<string>();
            var random = new Random(7);
            bool stopped = false;
            strategy.Config = Configs[game];
            strategy.OnNeedStats += (_, _) => stats;
            strategy.NeedBalance += () => StartBalance + stats.Profit;
            strategy.Stop += (_, _) => stopped = true;
            var lua = strategy as ProgrammerLUA;
            if (lua != null)
            {
                lua.OnScriptError += (_, e) => Assert.Fail(e.Message);
                lua.CreateRuntime();
                lua.LoadScript();
                lua.UpdateSessionStats(CopyHelper.CreateCopy(stats));
                lua.UpdateSite(new SiteDetails { name = "site", Currencies = new[] { "btc" }, GameSettings = Configs.ToDictionary(c => c.Key.ToString(), c => c.Value) }, "btc");
            }
            PlaceBet next = strategy.Start(game);
            while (true)
            {
                bets.Add(Describe(next));
                if (stopped || bets.Count > count)
                    return bets;
                bool win = random.Next(100) < 48;
                Bet played = Play(next, win, random.Next(10000) / 100m);
                stats.UpdateStats(played, win, false);
                lua?.UpdateSessionStats(CopyHelper.CreateCopy(stats));
                next = strategy.CalculateNextBet(played, win);
            }
        }

        List<string> AssertSameBets(ChainReaction rules, Games game, int count = 200, Func<SessionStats>? stats = null)
        {
            stats ??= () => new SessionStats();
            File.WriteAllText(_file, ReactionScript.ToLua(rules));

            List<string> expected = Bets(rules, game, count, stats());
            List<string> actual = Bets(new ProgrammerLUA(NullLogger.Instance) { FileName = _file }, game, count, stats());

            Assert.Equal(expected, actual);
            return expected;
        }

        public static TheoryData<ReactionSample, Games> Samples
        {
            get
            {
                var data = new TheoryData<ReactionSample, Games>();
                foreach (ReactionSample sample in Enum.GetValues<ReactionSample>())
                {
                    data.Add(sample, Games.Dice);
                    data.Add(sample, Games.Limbo);
                }
                return data;
            }
        }

        [Theory]
        [MemberData(nameof(Samples))]
        public void EverySample(ReactionSample sample, Games game)
        {
            var bets = AssertSameBets(Strategy(ReactionSamples.Create(sample, 0.00000100m)), game);

            Assert.True(bets.Distinct().Count() > 2);
        }

        [Fact]
        public void EveryActionAndSubject()
        {
            var rules = new List<ReactionRule>();
            // changes a little of everything, now and then
            foreach (ReactionAction action in Enum.GetValues<ReactionAction>())
            {
                if (action != ReactionAction.Stop)
                    rules.Add(new ReactionRule(new(ReactionSubject.Bets, ReactionCondition.Every, 2 + rules.Count % 7), new ReactionStep(action, action.ToString().Contains("BetPercent") ? 3 : action.ToString().Contains("Bet") ? 0.00000013m : 1.7m) { Variable = "v" }));
            }
            foreach (ReactionSubject subject in Enum.GetValues<ReactionSubject>())
            {
                foreach (ReactionCondition condition in Enum.GetValues<ReactionCondition>().Where(c => ReactionRule.Fits(c, subject)))
                {
                    decimal threshold = subject switch
                    {
                        ReactionSubject.Balance => 1000,
                        ReactionSubject.Chance => 50,
                        ReactionSubject.LastRoll => 40,
                        ReactionSubject.Variable => 5,
                        _ => ReactionRule.IsCount(subject) ? 3 : 0.00000200m
                    };
                    var rule = new ReactionRule(new(subject, condition, threshold) { Variable = "v" }, new(ReactionAction.AddToBet, 0.00000001m * (rules.Count % 5)));
                    rule.Conditions.Add(new ReactionCheck(ReactionSubject.Bets, ReactionCondition.Every, 3));
                    rule.Match = rules.Count % 2 == 0 ? ReactionMatch.Any : ReactionMatch.All;
                    rule.SkipRest = rules.Count % 11 == 0;
                    rules.Add(rule);
                }
            }

            AssertSameBets(Strategy(rules), Games.Dice);
            AssertSameBets(Strategy(rules), Games.Limbo);
            AssertSameBets(Strategy(rules, new PlaceRangeDiceBet(RangeDiceType.In, 1, 25, 74.5m)), Games.RangeDice);
            AssertSameBets(Strategy(rules, new PlaceRangeDiceBet(RangeDiceType.Out, 1, 25, 74.5m)), Games.RangeDice);
            AssertSameBets(Strategy(rules, new PlaceRangeDiceBet(RangeDiceType.Double, 1, 10, 20, 30, 45)), Games.RangeDice);
        }

        [Fact]
        public void EarlierRuns_DoNotCount()
        {
            var rules = new[]
            {
                new ReactionRule(new(ReactionSubject.Losses, ReactionCondition.EveryStreakOf, 2), new(ReactionAction.IncreaseBetPercent, 10)),
                new ReactionRule(new(ReactionSubject.Bets, ReactionCondition.Every, 7), new(ReactionAction.ResetBet)),
                new ReactionRule(new(ReactionSubject.Loss, ReactionCondition.GreaterThan, 0.00000500m), new(ReactionAction.Stop)),
            };

            AssertSameBets(Strategy(rules), Games.Dice, 50, () => new SessionStats { Bets = 12, Wins = 5, Losses = 7, LossStreak = 3, Profit = -0.4m });
        }

        [Fact]
        public void NamesCannotBreakOutOfTheScript()
        {
            var rule = new ReactionRule(new(ReactionSubject.Losses, ReactionCondition.Every, 2),
                new(ReactionAction.SetVariable, 1) { Variable = "a\"] = 1\nerror('broken') -- \\" });
            var off = rule.Clone();
            off.Enabled = false;

            AssertSameBets(Strategy(new[] { rule, off, new ReactionRule { Conditions = new() } }), Games.Dice, 10);
        }
    }
}
