using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using System.Text.Json;

namespace Gambler.Bot.Strategies.Tests.Strategies
{
    public class StartingBetDefaultsTests
    {
        public static TheoryData<BaseStrategy> New => new() { new Martingale(), new DAlembert(), new Fibonacci() };

        [Theory]
        [MemberData(nameof(New))]
        public void ANewStrategy_StartsWithABetThatCanWin(BaseStrategy strategy)
        {
            var bet = Assert.IsType<PlaceDiceBet>(strategy.RunReset(Games.Dice));

            Assert.True(bet.Amount > 0);
            Assert.Equal(49.5m, bet.Chance);
        }

        [Fact]
        public void ANewFibonacci_StopsAtTheNinthLossInARow()
        {
            var fibonacci = new Fibonacci();
            bool stopped = false;
            fibonacci.Stop += (_, _) => stopped = true;

            var bet = (PlaceDiceBet)fibonacci.RunReset(Games.Dice);
            decimal first = bet.Amount, largest = 0;
            int losses = 0;
            while (!stopped && losses < 50)
            {
                largest = Math.Max(largest, bet.Amount);
                losses++;
                var lost = new DiceBet { TotalAmount = bet.Amount, Chance = bet.Chance, High = bet.High };
                bet = (PlaceDiceBet)fibonacci.CalculateNextBet(lost, false);
            }

            Assert.Equal(9, losses);
            Assert.Equal(34 * first, largest);
        }

        [Fact]
        public void FibonacciLevel_StopsUnlessItResets()
        {
            var fibonacci = new Fibonacci();
            Assert.True(fibonacci.EnableFiboLevelStop);

            fibonacci.EnableFiboLevelReset = true;
            fibonacci.EnableFiboLevelStop = false; // the button that is no longer chosen
            Assert.True(fibonacci.EnableFiboLevelReset);
            Assert.False(fibonacci.EnableFiboLevelStop);

            fibonacci.EnableFiboLevelStop = true;
            Assert.False(fibonacci.EnableFiboLevelReset);
        }

        [Theory]
        [InlineData(false, false, false)] // saved before one of them was always chosen
        [InlineData(false, true, false)]
        [InlineData(true, false, true)]
        public void FibonacciLevel_SavedSettings_KeepTheirMeaning(bool reset, bool stop, bool resets)
        {
            string json = $"{{\"EnableFiboLevelReset\":{(reset ? "true" : "false")},\"EnableFiboLevelStop\":{(stop ? "true" : "false")}}}";
            var fibonacci = JsonSerializer.Deserialize<Fibonacci>(json)!;

            Assert.Equal(resets, fibonacci.EnableFiboLevelReset);
            Assert.Equal(!resets, fibonacci.EnableFiboLevelStop);
        }
    }
}
