using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Strategies.Strategies.PresetListModels;
using System.ComponentModel;

namespace Gambler.Bot.Strategies.Tests.Strategies
{
    public class ListStrategyTests
    {
        static PresetList Rows(int count)
        {
            var bets = new BindingList<PresetDiceBet>();
            for (int i = 1; i <= count; i++)
                bets.Add(new PresetDiceBet { Amount = i, Chance = 49.5m, High = true });
            return new PresetList { PresetBets = bets, EndAction = "Step" };
        }

        static decimal Lose(PresetList list, decimal amount)
            => ((PlaceDiceBet)list.CalculateNextBet(new DiceBet { TotalAmount = amount, Chance = 49.5m, High = true, Profit = -amount, IsWin = false }, false)).Amount;

        [Theory]
        [InlineData(1, 1, 4)]  // back to the last row
        [InlineData(3, 1, 2)]
        [InlineData(-1, 1, 4)] // the old default, which went on forever
        [InlineData(0, 1, 4)]
        [InlineData(2, 3, 3)]  // from two rows past the end
        [InlineData(100, 1, 1)]
        public void StepAtTheEnd_GoesBackIntoTheList(int endStep, int lossStep, decimal next)
        {
            var list = Rows(4);
            list.EndStep = endStep;
            list.LossStep = lossStep;
            decimal amount = ((PlaceDiceBet)list.RunReset(Games.Dice)).Amount;
            for (int i = 0; i < (lossStep == 1 ? 3 : 1); i++)
                amount = Lose(list, amount);
            Assert.Equal(4, amount);

            Assert.Equal(next, Lose(list, amount));
        }

        [Theory]
        [InlineData("Stop", "1,2,3,stop")]
        [InlineData("Reset", "1,2,3,1,2,3,1")]
        [InlineData("Step", "1,2,3,3,3,3,3")]
        public void TheLastRow_IsBet_BeforeTheEndAction(string endAction, string expected)
        {
            var list = Rows(3);
            list.EndAction = endAction;
            var reasons = new List<string>();
            list.Stop += (_, e) => reasons.Add(e.Reason);

            decimal amount = ((PlaceDiceBet)list.RunReset(Games.Dice)).Amount;
            var bets = new List<string> { $"{amount}" };
            while (bets.Count < 7 && reasons.Count == 0)
            {
                amount = Lose(list, amount);
                bets.Add(reasons.Count == 0 ? $"{amount}" : "stop");
            }

            Assert.Equal(expected, string.Join(",", bets));
            Assert.Equal(endAction == "Stop" ? new[] { "End of preset list reached" } : Array.Empty<string>(), reasons);
        }

        [Fact]
        public void AListOfOneRow_GoesOnAfterAWin_AndStopsAfterALoss()
        {
            var list = Rows(1);
            list.EndAction = "Stop";
            bool stopped = false;
            list.Stop += (_, _) => stopped = true;
            list.RunReset(Games.Dice);

            list.CalculateNextBet(new DiceBet { TotalAmount = 1, Chance = 49.5m, Profit = 1, IsWin = true }, true);
            Assert.False(stopped);

            Lose(list, 1);
            Assert.True(stopped);
        }

        [Fact]
        public void ANewList_StepsBackOneRowAtTheEnd() => Assert.Equal(1, new PresetList().EndStep);

        public static TheoryData<BaseStrategy> Empty => new() { new PresetList(), new PresetList { EndAction = "Step" }, new Labouchere(), new Labouchere { rdbLabStop = true } };

        [Theory]
        [MemberData(nameof(Empty))]
        public void AnEmptyList_StopsAndSaysWhy(BaseStrategy strategy)
        {
            string? reason = null;
            strategy.Stop += (_, e) => reason = e.Reason;

            Assert.NotNull(strategy.RunReset(Games.Dice));

            Assert.Contains("list is empty", reason);
        }

        [Fact]
        public void ANewMartingale_ChangesTheBetToAnAmountNotAChance()
        {
            var martingale = new Martingale();

            Assert.Equal(0.00000100m, martingale.ChangeWinStreakTo);
            Assert.Equal(0.00000100m, martingale.ChangeLoseStreakTo);
        }
    }
}
