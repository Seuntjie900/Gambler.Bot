using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Handlers;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Plinko;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Roulette;
using Gambler.Bot.Common.Games.Twist;
using Xunit;

namespace Gambler.Bot.Engine.Tests
{
    public class GameHandlerRegistryTests
    {
        [Theory]
        [DecimalData(Games.Dice, typeof(DiceHandler))]
        [DecimalData(Games.Twist, typeof(TwistHandler))]
        [DecimalData(Games.Limbo, typeof(LimboHandler))]
        [DecimalData(Games.Crash, typeof(CrashHandler))]
        [DecimalData(Games.HiLo, typeof(HiLoHandler))]
        [DecimalData(Games.RangeDice, typeof(RangeDiceHandler))]
        [DecimalData(Games.Plinko, typeof(PlinkoHandler))]
        [DecimalData(Games.Roulette, typeof(RouletteHandler))]
        public void For_ReturnsTheGamesHandler(Games game, Type expected)
        {
            IGameHandler handler = GameHandlers.For(game);

            Assert.IsType(expected, handler);
            Assert.Equal(game, handler.Game);
        }

        [Theory]
        [DecimalData(Games.Boom)]
        [DecimalData((Games)999)]
        public void UnhandledGame_TryGetIsNull_ForThrows(Games game)
        {
            Assert.Null(GameHandlers.TryGet(game));
            Assert.Throws<NotSupportedException>(() => GameHandlers.For(game));
        }

        [Fact]
        public void All_HasOneHandlerPerGame()
        {
            var games = GameHandlers.All.Select(h => h.Game).ToList();
            Assert.Equal(games.Distinct().Count(), games.Count);
            Assert.Equal(8, games.Count);
        }

        [Fact]
        public void For_BetOrPlaceBet_UsesItsGame()
        {
            Assert.IsType<LimboHandler>(GameHandlers.For(new LimboBet()));
            Assert.IsType<TwistHandler>(GameHandlers.For(new PlaceTwistBet(1, true, 50)));
        }

        [Theory]
        [DecimalData(Games.Dice, true, true, true)]
        [DecimalData(Games.Twist, true, true, true)]
        [DecimalData(Games.Limbo, false, true, true)]
        [DecimalData(Games.Crash, false, true, false)]
        [DecimalData(Games.HiLo, true, true, false)]
        [DecimalData(Games.RangeDice, true, false, false)]
        [DecimalData(Games.Plinko, false, false, false)]
        [DecimalData(Games.Roulette, false, false, false)]
        public void Capabilities(Games game, bool direction, bool create, bool simulate)
        {
            IGameHandler handler = GameHandlers.For(game);

            Assert.Equal(direction, handler.HasDirection);
            Assert.Equal(create, handler.CanCreate);
            Assert.Equal(simulate, handler.CanSimulate);
        }

        [Theory]
        [DecimalData(Games.Plinko)]
        [DecimalData(Games.Roulette)]
        [DecimalData(Games.RangeDice)]
        public void GamesWithoutChanceBets_RefuseCreateAndSimulation(Games game)
        {
            IGameHandler handler = GameHandlers.For(game);

            Assert.Throws<NotSupportedException>(() => handler.Create(1, 50, true, null));
            Assert.Throws<NotSupportedException>(() => handler.Profit(handler.CreateEmpty() ?? EmptyBet(game), true, new DiceConfig()));
        }

        [Fact]
        public void PlaceBetsKnowTheirGame()
        {
            Assert.Equal(Games.Plinko, new PlacePlinkoBet().Game);
            Assert.Equal(Games.Roulette, new PlaceRouletteBet().Game);
            Assert.Equal(Games.RangeDice, new PlaceRangeDiceBet().Game);
        }

        static PlaceBet EmptyBet(Games game) => game switch
        {
            Games.Plinko => new PlacePlinkoBet(),
            Games.Roulette => new PlaceRouletteBet(),
            _ => throw new ArgumentOutOfRangeException(nameof(game)),
        };
    }

    public class DiceAndTwistHandlerTests
    {
        static readonly DiceConfig Dice = new() { Edge = 1, MaxRoll = 99.99m };
        static readonly TwistConfig Twist = new() { Edge = 1, MaxRoll = 99.99m };

        [Fact]
        public void Dice_Create_KeepsAmountChanceAndDirection()
        {
            var bet = Assert.IsType<PlaceDiceBet>(GameHandlers.For(Games.Dice).Create(2m, 33m, true, Dice));

            Assert.Equal(2m, bet.Amount);
            Assert.Equal(33m, bet.Chance);
            Assert.True(bet.High);
        }

        [Fact]
        public void Dice_Repeat_KeepsPreviousChance_TakesNewAmountAndDirection()
        {
            var bet = Assert.IsType<PlaceDiceBet>(GameHandlers.For(Games.Dice).Repeat(new DiceBet { Chance = 12m, High = true }, 5m, false));

            Assert.Equal(5m, bet.Amount);
            Assert.Equal(12m, bet.Chance);
            Assert.False(bet.High);
        }

        [Fact]
        public void Twist_CreateAndRepeat()
        {
            IGameHandler handler = GameHandlers.For(Games.Twist);

            var created = Assert.IsType<PlaceTwistBet>(handler.Create(1m, 20m, false, Twist));
            var repeated = Assert.IsType<PlaceTwistBet>(handler.Repeat(new TwistBet { Chance = 70m }, 3m, true));

            Assert.Equal((1m, 20m, false), (created.Amount, created.Chance, created.High));
            Assert.Equal((3m, 70m, true), (repeated.Amount, repeated.Chance, repeated.High));
        }

        [Fact]
        public void Repeat_WithAnotherGamesBet_Throws()
        {
            Assert.Throws<ArgumentException>(() => GameHandlers.For(Games.Dice).Repeat(new LimboBet(), 1m, true));
        }

        [Fact]
        public void Direction_ReadAndSet()
        {
            IGameHandler dice = GameHandlers.For(Games.Dice);
            var bet = new PlaceDiceBet(1, false, 50);

            dice.SetDirection(bet, true);

            Assert.True(bet.High);
            Assert.True(dice.GetHigh(new DiceBet { High = true }));
            Assert.False(GameHandlers.For(Games.Twist).GetHigh(new TwistBet { High = false }));
        }

        [Fact]
        public void Direction_IgnoresOtherGamesBets()
        {
            var limbo = new PlaceLimboBet(1, 2);

            GameHandlers.For(Games.Dice).SetDirection(limbo, true);

            Assert.Null(GameHandlers.For(Games.Dice).GetHigh(new LimboBet()));
        }

        [Fact]
        public void ChanceAndPayout()
        {
            IGameHandler dice = GameHandlers.For(Games.Dice);
            var bet = new DiceBet { Chance = 49.5m };

            Assert.Equal(49.5m, dice.ChanceToWin(bet, Dice));
            Assert.Equal(2m, dice.Payout(bet, Dice));
            Assert.Null(dice.Payout(new DiceBet { Chance = 0 }, Dice));
        }

        [Theory]
        [DecimalData(true, 1)]
        [DecimalData(false, -1)]
        public void Profit_AtEvenMoney(bool win, decimal expected)
        {
            Assert.Equal(expected, GameHandlers.For(Games.Dice).Profit(new PlaceDiceBet(1, true, 49.5m), win, Dice));
            Assert.Equal(expected, GameHandlers.For(Games.Twist).Profit(new PlaceTwistBet(1, true, 49.5m), win, Twist));
        }

        [Theory]
        [DecimalData(true, true)]
        [DecimalData(true, false)]
        [DecimalData(false, true)]
        [DecimalData(false, false)]
        public void Forced_RollMatchesTheOutcome(bool high, bool win)
        {
            var place = new PlaceDiceBet(1, high, 25m);

            var bet = Assert.IsType<DiceBet>(GameHandlers.For(Games.Dice).Forced(place, win, Dice));

            Assert.Equal(win, bet.IsWin);
            Assert.Equal(win, bet.GetWin(Dice));
            Assert.Equal(win ? 2.96m : -1m, bet.Profit);
            Assert.Equal(1m, bet.TotalAmount);
        }

        [Fact]
        public void Twist_Forced_RollMatchesTheOutcome()
        {
            var bet = Assert.IsType<TwistBet>(GameHandlers.For(Games.Twist).Forced(new PlaceTwistBet(1, false, 10m), true, Twist));

            Assert.True(bet.GetWin(Twist));
            Assert.True(bet.IsWin);
        }

        [Fact]
        public void FromResult_UsesTheRollAndSeeds()
        {
            var bet = Assert.IsType<DiceBet>(GameHandlers.For(Games.Dice).FromResult(
                new PlaceDiceBet(1, true, 49.5m), new DiceResult { Roll = 80m }, Dice, "server", "hash", "client", 7));

            Assert.Equal(80m, bet.Roll);
            Assert.True(bet.IsWin);
            Assert.Equal(("server", "hash", "client", 7L), (bet.ServerSeed, bet.ServerHash, bet.ClientSeed, bet.Nonce));
        }

        [Fact]
        public void FromResult_WithAnotherGamesResult_Throws()
        {
            Assert.Throws<InvalidOperationException>(() => GameHandlers.For(Games.Dice).FromResult(
                new PlaceDiceBet(1, true, 49.5m), new LimboResult { Result = 2 }, Dice, "", "", "", 0));
        }

        [Theory]
        [DecimalData(-1, 50, ErrorType.BetTooLow)]
        [DecimalData(1, 0, ErrorType.InvalidBet)]
        [DecimalData(1, -5, ErrorType.InvalidBet)]
        public void Validate_RejectsBadBets(decimal amount, decimal chance, ErrorType expected)
        {
            Assert.Equal(expected, GameHandlers.For(Games.Dice).Validate(new PlaceDiceBet(amount, true, chance))?.Type);
            Assert.Equal(expected, GameHandlers.For(Games.Twist).Validate(new PlaceTwistBet(amount, true, chance))?.Type);
        }

        [Fact]
        public void Validate_AcceptsAGoodBet()
        {
            Assert.Null(GameHandlers.For(Games.Dice).Validate(new PlaceDiceBet(0, true, 49.5m)));
        }

        [Fact]
        public void Describe()
        {
            Assert.Equal("Dice bet: 0.001 at 49.5000% chance to win, High", GameHandlers.For(Games.Dice).Describe(new PlaceDiceBet(0.001m, true, 49.5m)));
        }
    }

    public class LimboAndCrashHandlerTests
    {
        static readonly LimboConfig Limbo = new() { Edge = 1 };
        static readonly CrashConfig Crash = new() { Edge = 1 };

        [Fact]
        public void Limbo_Create_TurnsChanceIntoPayoutAfterEdge()
        {
            var bet = Assert.IsType<PlaceLimboBet>(GameHandlers.For(Games.Limbo).Create(2m, 49.5m, true, Limbo));

            Assert.Equal(2m, bet.Amount);
            Assert.Equal(2m, bet.Payout);
        }

        [Fact]
        public void Limbo_Repeat_KeepsPayout()
        {
            var bet = Assert.IsType<PlaceLimboBet>(GameHandlers.For(Games.Limbo).Repeat(new LimboBet { Payout = 7m }, 3m, true));

            Assert.Equal((3m, 7m), (bet.Amount, bet.Payout));
        }

        [Fact]
        public void Crash_Create_PutsAmountAndPayoutInTheRightPlaces()
        {
            var bet = Assert.IsType<PlaceCrashBet>(GameHandlers.For(Games.Crash).Create(5m, 33m, false, Crash));

            Assert.Equal(5m, bet.Amount);
            Assert.Equal(3m, bet.Payout);
        }

        [Fact]
        public void Crash_Repeat_KeepsPayout()
        {
            var bet = Assert.IsType<PlaceCrashBet>(GameHandlers.For(Games.Crash).Repeat(new CrashBet { Payout = 1.5m }, 8m, true));

            Assert.Equal((8m, 1.5m), (bet.Amount, bet.Payout));
        }

        [Fact]
        public void Create_WithZeroChance_GivesZeroPayout_AndNoConfigMeansNoEdge()
        {
            Assert.Equal(0m, ((PlaceLimboBet)GameHandlers.For(Games.Limbo).Create(1, 0, true, Limbo)).Payout);
            Assert.Equal(2m, ((PlaceLimboBet)GameHandlers.For(Games.Limbo).Create(1, 50, true, null)).Payout);
        }

        [Fact]
        public void NoDirection()
        {
            IGameHandler limbo = GameHandlers.For(Games.Limbo);

            Assert.Null(limbo.GetHigh(new LimboBet()));
            limbo.SetDirection(new PlaceLimboBet(1, 2), true); // does nothing, does not throw
        }

        [Fact]
        public void ChanceAndPayout()
        {
            Assert.Equal(49.5m, GameHandlers.For(Games.Limbo).ChanceToWin(new LimboBet { Payout = 2m }, Limbo));
            Assert.Equal(2m, GameHandlers.For(Games.Limbo).Payout(new LimboBet { Payout = 2m }, Limbo));
            Assert.Null(GameHandlers.For(Games.Limbo).ChanceToWin(new LimboBet { Payout = 0 }, Limbo));
            Assert.Equal(33m, GameHandlers.For(Games.Crash).ChanceToWin(new CrashBet { Payout = 3m }, Crash));
        }

        [Fact]
        public void Profit()
        {
            Assert.Equal(4m, GameHandlers.For(Games.Limbo).Profit(new PlaceLimboBet(2, 3), true, Limbo));
            Assert.Equal(-2m, GameHandlers.For(Games.Limbo).Profit(new PlaceLimboBet(2, 3), false, Limbo));
            Assert.Equal(1m, GameHandlers.For(Games.Crash).Profit(new PlaceCrashBet(1.5m, 2), true, Crash));
        }

        [Theory]
        [DecimalData(true)]
        [DecimalData(false)]
        public void Limbo_Forced_ResultMatchesTheOutcome(bool win)
        {
            var bet = Assert.IsType<LimboBet>(GameHandlers.For(Games.Limbo).Forced(new PlaceLimboBet(1, 3), win, Limbo));

            Assert.Equal(win, bet.GetWin(Limbo));
            Assert.Equal(win ? 2m : -1m, bet.Profit);
        }

        [Fact]
        public void Limbo_FromResult()
        {
            var bet = Assert.IsType<LimboBet>(GameHandlers.For(Games.Limbo).FromResult(
                new PlaceLimboBet(1, 2), new LimboResult { Result = 1.5m }, Limbo, "s", "h", "c", 3));

            Assert.False(bet.IsWin);
            Assert.Equal(1.5m, bet.Result);
            Assert.Equal(3, bet.Nonce);
        }

        [Fact]
        public void Crash_CannotBeSimulated()
        {
            Assert.Throws<NotSupportedException>(() => GameHandlers.For(Games.Crash).Forced(new PlaceCrashBet(2, 1), true, Crash));
        }
    }

    public class CrashBetTests
    {
        static readonly CrashConfig Crash = new() { Edge = 1 };

        [Theory]
        [DecimalData(1.99, false)]
        [DecimalData(2, true)]
        [DecimalData(7.5, true)]
        public void Wins_WhenTheRoundReachesThePayout(decimal crash, bool win)
            => Assert.Equal(win, new CrashBet { Payout = 2, Crash = crash }.GetWin(Crash));

        [Fact]
        public void Retry_BetsTheSameAgain()
        {
            var retry = Assert.IsType<PlaceCrashBet>(new CrashBet { TotalAmount = 3, Payout = 1.5m }.CreateRetry());

            Assert.Equal((3m, 1.5m), (retry.Amount, retry.Payout));
        }

        [Fact]
        public void Csv_HasTheResult()
            => Assert.Equal("4,1.2,2,N/A,lose,1,-1,9,-1", new CrashBet { Payout = 2, Crash = 1.2m, TotalAmount = 1, Profit = -1 }.ToCSV(Crash, 4, 9));

        [Theory]
        [DecimalData(0, false)]
        [DecimalData(1, false)]
        [DecimalData(1.01, true)]
        public void Validate_NeedsAPayoutAboveOne(decimal payout, bool valid)
            => Assert.Equal(valid, GameHandlers.For(Games.Crash).Validate(new PlaceCrashBet(payout, 1)) == null);
    }

    public class HiLoHandlerTests
    {
        static readonly HiLoConfig HiLo = new() { Edge = 1 };
        static readonly HiLoConfig Strict = new() { Edge = 1, EqualLoses = true };
        static IGameHandler Handler => GameHandlers.For(Games.HiLo);

        [Theory]
        [DecimalData(0.1, 1)]
        [DecimalData(33, 4)]
        [DecimalData(49.5, 6)]
        [DecimalData(50.1, 7)]
        [DecimalData(99, 12)]
        public void Chance_GoesToTheClosestNumberOfRanks(decimal chance, int ranks)
            => Assert.Equal(ranks, new PlaceHiLoBet(1, true, chance).WinningRanks);

        [Theory]
        [DecimalData(true, false)]
        [DecimalData(false, false)]
        [DecimalData(true, true)]
        [DecimalData(false, true)]
        public void StartCard_HasTheWinningRanksAskedFor(bool high, bool equalLoses)
        {
            for (int ranks = 1; ranks <= HiLoCards.MaxWinningRanks; ranks++)
            {
                int card = HiLoCards.StartCard(ranks, high, equalLoses);

                Assert.InRange(card, 1, 13);
                Assert.Equal(ranks, HiLoCards.WinningRanks(card, high, equalLoses));
                Assert.Equal(ranks, Enumerable.Range(1, 13).Count(drawn => HiLoCards.Wins(card, drawn, high, equalLoses)));
            }
        }

        [Fact]
        public void TheSameRank_DependsOnTheSite()
        {
            var bet = new HiLoBet { High = true, Card = 7, Result = 7 };

            Assert.True(bet.GetWin(HiLo));
            Assert.False(bet.GetWin(Strict));
        }

        [Fact]
        public void Names()
        {
            Assert.Equal(("A", "10", "K"), (HiLoCards.Name(1), HiLoCards.Name(10), HiLoCards.Name(13)));
            Assert.Equal((1, 10, 13, 0), (HiLoCards.Rank("A"), HiLoCards.Rank("10"), HiLoCards.Rank("k"), HiLoCards.Rank("x")));
            Assert.Equal(0, HiLoCards.Rank(null));
        }

        [Fact]
        public void Profit_UsesTheChanceTheCardsGive_NotTheOneAskedFor()
        {
            // 49.5% is played as 6 ranks out of 13, which pays 0.99 * 13 / 6
            Assert.Equal(1.145m, Handler.Profit(new PlaceHiLoBet(1, true, 49.5m), true, HiLo), 10);
            Assert.Equal(-1m, Handler.Profit(new PlaceHiLoBet(1, true, 49.5m), false, HiLo));
        }

        [Fact]
        public void Repeat_KeepsTheChance()
        {
            var bet = Assert.IsType<PlaceHiLoBet>(Handler.Repeat(new HiLoBet { Chance = HiLoCards.Chance(4), High = true }, 5m, false));

            Assert.Equal((5m, false, 4), (bet.Amount, bet.High, bet.WinningRanks));
        }

        [Theory]
        [DecimalData(0, false)]
        [DecimalData(50, true)]
        [DecimalData(100, false)]
        public void Validate_NeedsAChance(decimal chance, bool valid)
            => Assert.Equal(valid, Handler.Validate(new PlaceHiLoBet(1, true, chance)) == null);
    }

    public class RangeDiceHandlerTests
    {
        [Theory]
        [DecimalData(RangeDiceType.In, 49.99)]
        [DecimalData(RangeDiceType.Out, 50.0)]
        [DecimalData(RangeDiceType.Double, 59.98)]
        public void ChanceToWin_IsThePartOfTheRollsThatWins(RangeDiceType type, decimal chance)
        {
            var bet = new RangeDiceBet { Type = type, Min = 25, Max = 75, Min2 = 80, Max2 = 90 };

            Assert.Equal(chance, GameHandlers.For(Games.RangeDice).ChanceToWin(bet, new RangeDiceConfig { MaxRoll = 100 }));
        }

        [Theory]
        [DecimalData(RangeDiceType.In, RangeDiceType.Out)]
        [DecimalData(RangeDiceType.Out, RangeDiceType.In)]
        public void SetDirection_FlipsInsideAndOutside(RangeDiceType from, RangeDiceType to)
        {
            var bet = new PlaceRangeDiceBet(from, 1, 10, 20);

            GameHandlers.For(Games.RangeDice).SetDirection(bet, true);

            Assert.Equal(to, bet.Type);
        }

        [Fact]
        public void HasNoHighLowToRead()
        {
            Assert.Null(GameHandlers.For(Games.RangeDice).GetHigh(new RangeDiceBet()));
        }

        [Fact]
        public void CreateEmpty_IsARangeDiceBet()
        {
            Assert.IsType<PlaceRangeDiceBet>(GameHandlers.For(Games.RangeDice).CreateEmpty());
        }
    }

    public class GameHandlerSiteTests
    {
        [Fact]
        public void IsSupportedBy_ChecksTheSitesGameInterface()
        {
            var site = new FakeSite();

            Assert.True(GameHandlers.For(Games.Dice).IsSupportedBy(site));
            Assert.False(GameHandlers.For(Games.Limbo).IsSupportedBy(site));
        }

        [Fact]
        public async Task PlaceAsync_SendsTheBetToTheSite()
        {
            var site = new FakeSite();

            Bet? bet = await GameHandlers.For(Games.Dice).PlaceAsync(site, new PlaceDiceBet(1, true, 49.5m));

            Assert.IsType<DiceBet>(bet);
        }

        [Fact]
        public async Task PlaceAsync_SiteWithoutTheGame_Throws()
        {
            await Assert.ThrowsAsync<NotSupportedException>(() => GameHandlers.For(Games.Limbo).PlaceAsync(new FakeSite(), new PlaceLimboBet(1, 2)));
        }

        [Fact]
        public async Task SitePlaceBet_UnsupportedGame_RaisesErrorAndReturnsNull()
        {
            var site = new FakeSite();
            var errors = new List<ErrorType>();
            site.Error += (s, e) => errors.Add(e.Type);

            Bet bet = await site.PlaceBet(new PlaceLimboBet(1, 2));

            Assert.Null(bet);
            Assert.Equal(new[] { ErrorType.NotImplemented }, errors);
        }

        [Fact]
        public async Task SitePlaceBet_InvalidBet_RaisesErrorAndReturnsNull()
        {
            var site = new FakeSite();
            var errors = new List<ErrorType>();
            site.Error += (s, e) => errors.Add(e.Type);

            Bet bet = await site.PlaceBet(new PlaceDiceBet(1, true, 0));

            Assert.Null(bet);
            Assert.Equal(new[] { ErrorType.InvalidBet }, errors);
        }
    }
}
