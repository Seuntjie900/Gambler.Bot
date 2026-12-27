using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;

namespace Gambler.Bot.Strategies.Tests.Helpers
{
    public class TriggerTests
    {
        [Fact]
        public void GetValue_FixedAmount_NeedsNoStat()
        {
            var trigger = new Trigger { Action = TriggerAction.Withdraw, ValueType = CompareAgainst.Value, ValueValue = 0.5m };

            Assert.Equal(0.5m, trigger.GetValue(new SessionStats(), new SiteStats()));
        }

        [Fact]
        public void GetValue_PercentageOfAStat()
        {
            var trigger = new Trigger { ValueType = CompareAgainst.Percentage, ValueValue = 10m, ValueProperty = "SiteStats.Balance" };

            Assert.Equal(5m, trigger.GetValue(new SessionStats(), new SiteStats { Balance = 50m }));
        }

        [Fact]
        public void CheckNotification_StatsOfTheSameNameInSessionAndSite_KeepsWorking()
        {
            var trigger = new Trigger
            {
                TriggerProperty = "SiteStats.Profit", Comparison = TriggerComparison.LargerThan,
                TargetType = CompareAgainst.Property, Target = "SessionStats.Profit",
            };
            var session = new SessionStats { Profit = 1m };

            // it is checked after every bet
            for (int i = 0; i < 3; i++)
            {
                Assert.True(trigger.CheckNotification(session, new SiteStats { Profit = 2m }));
                Assert.False(trigger.CheckNotification(session, new SiteStats { Profit = 0m }));
            }
        }

        [Theory]
        [InlineData(TriggerComparison.LargerThan)]
        [InlineData(TriggerComparison.SmallerOrEqualTo)]
        public void CheckNotification_PercentageOfZero_IsNotMet(TriggerComparison comparison)
        {
            var trigger = new Trigger
            {
                TriggerProperty = "SessionStats.Profit", Comparison = comparison,
                TargetType = CompareAgainst.Percentage, Percentage = 50m, Target = "SessionStats.Wagered",
            };

            Assert.False(trigger.CheckNotification(new SessionStats { Profit = 1m }, new SiteStats()));
        }

        [Fact]
        public void CheckNotification_MultipleOfZero_IsNotMet()
        {
            var trigger = new Trigger
            {
                TriggerProperty = "SessionStats.Bets", Comparison = TriggerComparison.Modulus, TargetType = CompareAgainst.Value, Target = "0",
            };

            Assert.False(trigger.CheckNotification(new SessionStats { Bets = 10 }, new SiteStats()));
        }
    }
}
