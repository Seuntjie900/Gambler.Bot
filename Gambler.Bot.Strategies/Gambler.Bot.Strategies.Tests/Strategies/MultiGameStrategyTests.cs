using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Strategies.Strategies.PresetListModels;
using Microsoft.Extensions.Logging;
using Moq;

namespace Gambler.Bot.Strategies.Tests.Strategies
{
    /// <summary>
    /// Every built-in strategy builds bets for every game that has a chance or payout,
    /// the same way: resets from its chance, next bets keep the game's chance or payout.
    /// </summary>
    public class MultiGameStrategyTests
    {
        public static TheoryData<string> Strategies => new() { "Martingale", "DAlembert", "Fibonacci", "Labouchere", "PresetList" };

        static BaseStrategy Create(string name)
        {
            ILogger logger = new Mock<ILogger>().Object;
            BaseStrategy strategy = name switch
            {
                "Martingale" => new Martingale(logger) { BaseChance = 33m, Chance = 33m },
                "DAlembert" => new DAlembert(logger) { Chance = 33m },
                "Fibonacci" => new Fibonacci(logger) { Chance = 33m },
                "Labouchere" => new Labouchere(logger) { Chance = 33m, BetList = new List<decimal> { 1m, 2m } },
                "PresetList" => new PresetList(logger) { Chance = 33m, PresetBets = new System.ComponentModel.BindingList<PresetDiceBet> { new PresetDiceBet { Amount = 1m }, new PresetDiceBet { Amount = 2m }, new PresetDiceBet { Amount = 3m } } },
                _ => throw new ArgumentOutOfRangeException(nameof(name)),
            };
            strategy.Config = new DiceConfig { Edge = 1m, MaxRoll = 99.99m };
            strategy.OnNeedStats += (_, _) => new SessionStats();
            strategy.NeedBalance += () => 1000m;
            return strategy;
        }

        [Theory]
        [MemberData(nameof(Strategies))]
        public void RunReset_Limbo_PaysOutForTheChance(string name)
        {
            var bet = Assert.IsType<PlaceLimboBet>(Create(name).RunReset(Games.Limbo));
            Assert.Equal(3m, bet.Payout);
        }

        [Theory]
        [MemberData(nameof(Strategies))]
        public void RunReset_Crash_PaysOutForTheChance(string name)
        {
            var bet = Assert.IsType<PlaceCrashBet>(Create(name).RunReset(Games.Crash));
            Assert.Equal(3m, bet.Payout);
        }

        [Theory]
        [MemberData(nameof(Strategies))]
        public void RunReset_DiceAndTwist_UseTheChance(string name)
        {
            Assert.Equal(33m, Assert.IsType<PlaceDiceBet>(Create(name).RunReset(Games.Dice)).Chance);
            Assert.Equal(33m, Assert.IsType<PlaceTwistBet>(Create(name).RunReset(Games.Twist)).Chance);
        }

        [Theory]
        [MemberData(nameof(Strategies))]
        public void RunReset_Boom_IsNotSupported(string name)
        {
            Assert.Throws<NotSupportedException>(() => Create(name).RunReset(Games.Boom));
        }

        [Theory]
        [MemberData(nameof(Strategies))]
        public void NextBet_StaysOnTheSameGame(string name)
        {
            var strategy = Create(name);
            strategy.RunReset(Games.Dice);

            Assert.IsType<PlaceLimboBet>(strategy.CalculateNextBet(new LimboBet { TotalAmount = 1m, Payout = 3m }, false));
            Assert.IsType<PlaceCrashBet>(strategy.CalculateNextBet(new CrashBet { TotalAmount = 1m, Payout = 3m }, false));
            Assert.IsType<PlaceTwistBet>(strategy.CalculateNextBet(new TwistBet { TotalAmount = 1m, Chance = 33m }, false));
            Assert.IsType<PlaceDiceBet>(strategy.CalculateNextBet(new DiceBet { TotalAmount = 1m, Chance = 33m }, false));
        }

        [Theory]
        [InlineData("DAlembert")]
        [InlineData("Fibonacci")]
        [InlineData("Labouchere")]
        public void NextCrashBet_KeepsThePayout_AndTheAmountIsTheAmount(string name)
        {
            var strategy = Create(name);
            strategy.RunReset(Games.Crash);

            var bet = Assert.IsType<PlaceCrashBet>(strategy.CalculateNextBet(new CrashBet { TotalAmount = 1m, Payout = 1.7m }, false));

            Assert.Equal(1.7m, bet.Payout);
            Assert.NotEqual(1.7m, bet.Amount);
        }
    }
}
