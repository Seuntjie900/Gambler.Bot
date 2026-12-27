using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Handlers;
using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Gambler.Bot.Strategies.Helpers
{
     
    public class SessionStats
    {
        public bool Simulation { get; set; }
        public SessionStats()
        {
            StartTime = DateTime.Now;
            EndTime = DateTime.Now;
            RunningTime = 0;
            Simulation = false;
        }
        public SessionStats(bool Simulation)
        {
            StartTime = DateTime.Now;
            EndTime = DateTime.Now;
            RunningTime = 0;
            this.Simulation = Simulation;
        }
        /// <summary>
        /// A copy of the stats as they are now, for saving while the bot keeps updating the original.
        /// Collections are shared with the original, so read only the copy's plain values.
        /// </summary>
        public SessionStats Snapshot() => (SessionStats)MemberwiseClone();

        [Key]
        public int SessionStatsId { get; set; }

        public long RunningTime { get; set; }

        [NotMapped]
        public TimeSpan RunningTimeSpan 
        {  
            get 
            {
                TimeSpan earlier = TimeSpan.FromMilliseconds(RunningTime);
                return IsRunning ? earlier + (DateTime.Now - StartTime) : earlier;
            } 
        }

        /// <summary>Whether the bot is betting now, so the time since <see cref="StartTime"/> counts as running time.</summary>
        [NotMapped]
        public bool IsRunning { get; set; }
        public long Losses { get; set; }
        public long Wins { get; set; }
        public long Bets { get; set; }
        public long LossStreak { get; set; }
        public long WinStreak { get; set; }
        public decimal Profit { get; set; }
        public decimal TotalProfit { get; set; }
        public decimal PartialProfit { get; set; }
        public decimal Wagered { get; set; }
        public long WorstStreak { get; set; }
        public long WorstStreak3 { get; set; }
        public long WorstStreak2 { get; set; }
        public long BestStreak { get; set; }
        public long BestStreak3 { get; set; }
        public long BestStreak2 { get; set; }
        public DateTime StartTime { get; set; }
        public DateTime EndTime { get; set; }
        public long laststreaklose { get; set; }
        public long laststreakwin { get; set; }
        public decimal LargestBet { get; set; }
        public decimal LargestLoss { get; set; }
        public decimal LargestWin { get; set; }
        /// <summary>
        /// The average result of the bets with a known chance, as a percentage of what was to be expected:
        /// 100 is as expected, more is lucky. Means nothing until <see cref="HasLuck"/>.
        /// </summary>
        public decimal Luck { get; set; }

        /// <summary>Whether a bet with a known chance was counted into <see cref="Luck"/>.</summary>
        [NotMapped]
        public bool HasLuck { get; set; }
        long _luckBets;
        public decimal AvgWin { get; set; }        
        public decimal AvgLoss { get; set; }
        public decimal AvgStreak { get; set; }
        public decimal CurrentProfit { get; set; }
        public decimal StreakProfitSinceLastReset { get; set; }
        public decimal StreakLossSinceLastReset { get; set; }
        public decimal ProfitSinceLastReset { get; set; }
        public long winsAtLastReset { get; set; }
        public long NumLossStreaks { get; set; }
        public long NumWinStreaks { get; set; }
        public long NumStreaks { get; set; }
        public decimal PorfitSinceLimitAction { get; set; }
        public decimal ProfitPerHour { get; set; }
        public decimal ProfitPer24Hour { get; set; }
        public decimal ProfitPerBet { get; set; }
        public long CurrentStreak { get { return WinStreak > LossStreak ? WinStreak : -LossStreak; } }
        public decimal MaxProfit { get; set; } = 0;
        public decimal MinProfit { get; set; } = 0;
        public decimal MaxProfitSinceReset { get; set; } = 0;
        public decimal MinProfitSinceReset { get; set; } = 0;
        public decimal BettingSpeed { get; set; } = 0;
        public decimal AvgBettingSpeed { get; set; } = 0;

        /// <summary>
        /// How often the other side (low for high) would have won during the current losing streak.
        /// Starts again after a win or a change of side. Null when the last bet's game cannot tell.
        /// </summary>
        [NotMapped]
        public long? MissedOppositeHits { get; set; }

        /// <summary>
        /// How often the other side would have won, whether the bet itself won or not. Null when the
        /// last bet's game cannot tell; counting starts again when betting returns to one that can.
        /// </summary>
        [NotMapped]
        public long? OppositeWins { get; set; }

        /// <summary>
        /// Profit (or loss, below 0) since the seed was last reset for reaching a profit or loss.
        /// Stays 0 while no such rule is on.
        /// </summary>
        [NotMapped]
        public decimal ProfitSinceSeedReset { get; set; }

        // whether the streak that runs now has a place in the best or worst three already
        bool _streakRanked;

        // the game and side MissedOppositeHits is counting for
        (Games Game, bool? High)? _oppositeOf;

        [NotMapped]
        public Dictionary<long, long> Streaks { get; set; } = new Dictionary<long, long>();
        Queue<DateTime> dateTimes = new Queue<DateTime>();
        /// <param name="trackBettingSpeed">
        /// False skips the time-based stats (betting speed, profit per hour/day), for callers whose
        /// bets take no real time, where the speed division can throw.
        /// </param>
        /// <param name="oppositeWin">Whether the other side would have won, or null if that is not known.</param>
        /// <param name="chance">The bet's chance to win in percent, or null if that is not known.</param>
        public void UpdateStats(Bet newBet, bool Win, bool trackBettingSpeed = true, bool? oppositeWin = null, decimal? chance = null)
        {
            CountLuck(Win, chance);
            CountOpposite(newBet, Win, oppositeWin);
            //RunningTime = (long)(DateTime.Now - StartTime).TotalMilliseconds;
            Bets++;
            Profit += (decimal)newBet.Profit;
            PartialProfit += (decimal)newBet.Profit;
            TotalProfit += (decimal)newBet.Profit;
            if (Profit > MaxProfit)
                MaxProfit = Profit;
            if (Profit < MinProfit)
                MinProfit = Profit;
            if (Profit > MaxProfitSinceReset)
                MaxProfitSinceReset = Profit;
            if (Profit < MinProfitSinceReset)
                MinProfitSinceReset = Profit;

            Wagered += (decimal)newBet.TotalAmount;
            PorfitSinceLimitAction += (decimal)newBet.Profit;
            ProfitSinceSeedReset += newBet.Profit;
            if (Win)
            {
                if (LargestWin < (decimal) newBet.Profit)
                    LargestWin = (decimal)newBet.Profit;
            }
            else
            {
                if (LargestLoss < (decimal)-newBet.Profit)
                    LargestLoss = (decimal)-newBet.Profit;
            }

            if (LargestBet < (decimal)newBet.TotalAmount)
                LargestBet = (decimal)newBet.TotalAmount;
            if (Win)
            {
                if (WinStreak == 0)
                {
                    CurrentProfit = 0;
                    StreakProfitSinceLastReset = 0;
                    StreakLossSinceLastReset = 0;
                }
                CurrentProfit += newBet.Profit;
                ProfitSinceLastReset += newBet.Profit;
                StreakProfitSinceLastReset += newBet.Profit;
                Wins++;
                WinStreak++;
                (BestStreak, BestStreak2, BestStreak3) = Rank(WinStreak, BestStreak, BestStreak2, BestStreak3);
                if (LossStreak != 0)
                {
                    decimal avglosecalc = AvgLoss * NumLossStreaks;
                    avglosecalc += LossStreak;
                    avglosecalc /= ++NumLossStreaks;
                    AvgLoss = avglosecalc;
                    decimal avgbetcalc = AvgStreak * NumStreaks;
                    avgbetcalc -= LossStreak;
                    avgbetcalc /= ++NumStreaks;
                    AvgStreak = avgbetcalc;
                    if (Streaks.ContainsKey(-LossStreak))
                    {
                        Streaks[-LossStreak]++;
                    }
                    else
                    {
                        Streaks.Add(-LossStreak, 1);

                    }
                }
                LossStreak = 0;
            }
            else if (!Win)
            {
                if (LossStreak == 0)
                {
                    CurrentProfit = 0;
                    StreakProfitSinceLastReset = 0;
                    StreakLossSinceLastReset = 0;
                }
                
                CurrentProfit += (decimal)newBet.Profit;
                ProfitSinceLastReset += (decimal)newBet.Profit;

                StreakLossSinceLastReset -= (decimal)newBet.TotalAmount;
                Losses++;
                LossStreak++;
                (WorstStreak, WorstStreak2, WorstStreak3) = Rank(LossStreak, WorstStreak, WorstStreak2, WorstStreak3);

                if (WinStreak != 0)
                {
                    decimal avgwincalc = AvgWin * NumWinStreaks;
                    avgwincalc += WinStreak;
                    avgwincalc /= ++NumWinStreaks;
                    AvgWin = avgwincalc;
                    decimal avgbetcalc = AvgStreak * NumStreaks;
                    avgbetcalc += WinStreak;
                    avgbetcalc /= ++NumStreaks;
                    AvgStreak = avgbetcalc;
                    if (Streaks.ContainsKey(WinStreak))
                    {
                        Streaks[WinStreak]++;
                    }
                    else
                    {
                        Streaks.Add(WinStreak, 1);
                    }
                }
                //reset win streak
                WinStreak = 0;                
            }
            ProfitPerBet = Profit / Bets;
            if (!trackBettingSpeed)
                return;
            // no time may have passed yet (e.g. simulated bets in the first millisecond)
            long elapsedMs = RunningTime + (long)(DateTime.Now - StartTime).TotalMilliseconds;
            if (elapsedMs > 0)
            {
                AvgBettingSpeed = Bets / (elapsedMs / 1000m);
                ProfitPerHour = ProfitPerBet * (AvgBettingSpeed * 60m * 60m);
                ProfitPer24Hour = ProfitPerHour * 24m;
            }

            DateTime start = DateTime.Now;
            DateTime end = start;
            dateTimes.Enqueue(start);
            if (dateTimes.Count > 100)
            {
                while (dateTimes.Count > 100)
                {
                    start = dateTimes.Dequeue();
                }
            }
            else if (dateTimes.Count>1)
            {
                start = dateTimes.Peek();               
            }
            decimal totalseconds = (decimal) (end - start).TotalSeconds;
            if (totalseconds > 1)
            {
                BettingSpeed = (decimal)(dateTimes.Count / totalseconds);
            }
        }

        void CountOpposite(Bet bet, bool win, bool? oppositeWin)
        {
            if (oppositeWin == null)
            {
                // no old count may stay behind for triggers to keep firing on
                MissedOppositeHits = null;
                OppositeWins = null;
                _oppositeOf = null;
                return;
            }
            var side = (bet.Game, GameHandlers.TryGet(bet.Game)?.GetHigh(bet));
            if (win || MissedOppositeHits == null || _oppositeOf != side)
                MissedOppositeHits = 0;
            _oppositeOf = side;
            OppositeWins ??= 0;
            if (oppositeWin.Value)
            {
                OppositeWins++;
                if (!win)
                    MissedOppositeHits++;
            }
        }

        /// <summary>The three longest streaks, with the one that runs now counted as long as it is so far.</summary>
        (long First, long Second, long Third) Rank(long streak, long first, long second, long third)
        {
            if (streak == 1)
                _streakRanked = false;
            if (!_streakRanked)
            {
                if (streak <= third)
                    return (first, second, third);
                third = streak;
                _streakRanked = true;
            }
            // it has a place, from when it was one shorter
            else if (first == streak - 1)
                first = streak;
            else if (second == streak - 1)
                second = streak;
            else
                third = streak;
            if (third > second)
                (second, third) = (third, second);
            if (second > first)
                (first, second) = (second, first);
            return (first, second, third);
        }

        void CountLuck(bool win, decimal? chance)
        {
            if (chance is not > 0)
                return;
            decimal total = Luck * _luckBets;
            if (win)
                total += 100m / chance.Value * 100m;
            Luck = total / ++_luckBets;
            HasLuck = true;
        }

    }
}
