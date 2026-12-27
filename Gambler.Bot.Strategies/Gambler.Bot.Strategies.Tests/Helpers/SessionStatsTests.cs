using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Strategies.Helpers;

namespace Gambler.Bot.Strategies.Tests.Helpers
{
    public class SessionStatsTests
    {
        static void Bet(SessionStats stats, bool win, decimal? chance = null)
            => stats.UpdateStats(new DiceBet { TotalAmount = 1, Profit = win ? 1 : -1, IsWin = win }, win, trackBettingSpeed: false, chance: chance);

        [Fact]
        public void Luck_ComparesTheWinsWithTheChance()
        {
            var stats = new SessionStats();
            Assert.False(stats.HasLuck);

            Bet(stats, true, 50);
            Assert.Equal(200, stats.Luck);
            Bet(stats, false, 50);
            Assert.Equal(100, stats.Luck);
            Bet(stats, false, 50);
            Bet(stats, false, 50);
            Assert.Equal(50, stats.Luck);
            Assert.True(stats.HasLuck);
        }

        [Fact]
        public void Luck_LeavesOutBetsWithoutAKnownChance()
        {
            var stats = new SessionStats();
            Bet(stats, false);
            Bet(stats, false, 0);
            Assert.False(stats.HasLuck);

            Bet(stats, true, 50);
            Bet(stats, false);
            Assert.Equal(200, stats.Luck);
        }

        [Fact]
        public void TheStreakThatRuns_CountsStraightAway()
        {
            var stats = new SessionStats();
            Bet(stats, false);
            Bet(stats, false);
            Bet(stats, false);
            Assert.Equal(3, stats.WorstStreak);
            Assert.Equal(0, stats.WorstStreak2);

            Bet(stats, true);
            Assert.Equal(1, stats.BestStreak);
            Assert.Equal(3, stats.WorstStreak);
        }

        [Fact]
        public void TheLongestStreaks_AreTheThreeLongestSoFar_AfterEveryBet()
        {
            var random = new Random(7);
            var stats = new SessionStats();
            var wins = new List<long>();
            var losses = new List<long>();
            bool? last = null;
            for (int i = 0; i < 3000; i++)
            {
                bool win = random.Next(2) == 0;
                var streaks = win ? wins : losses;
                if (last == win)
                    streaks[^1]++;
                else
                    streaks.Add(1);
                last = win;

                Bet(stats, win);

                Assert.Equal(Longest(wins), new[] { stats.BestStreak, stats.BestStreak2, stats.BestStreak3 });
                Assert.Equal(Longest(losses), new[] { stats.WorstStreak, stats.WorstStreak2, stats.WorstStreak3 });
            }

            static long[] Longest(List<long> streaks) => streaks.OrderDescending().Concat(new long[3]).Take(3).ToArray();
        }

        [Fact]
        public void RunningTime_OnlyCountsWhileTheBotBets()
        {
            var stats = new SessionStats { StartTime = DateTime.Now.AddMinutes(-10) };
            Assert.Equal(TimeSpan.Zero, stats.RunningTimeSpan);

            stats.IsRunning = true;
            Assert.InRange(stats.RunningTimeSpan.TotalMinutes, 9.9, 10.5);

            stats.IsRunning = false;
            stats.RunningTime = 40L * 24 * 60 * 60 * 1000; // more milliseconds than an int holds
            Assert.Equal(TimeSpan.FromDays(40), stats.RunningTimeSpan);
        }
    }
}
