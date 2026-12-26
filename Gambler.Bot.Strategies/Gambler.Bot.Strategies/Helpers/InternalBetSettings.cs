using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Handlers;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Gambler.Bot.Strategies.Helpers
{
    public class InternalBetSettings: INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public void RaisePropertyChanged([CallerMemberName] string propertyName = null)
        {

            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));

        }
        /*
         * reset seed settings
         * reset settings
         * withdraw/bank/tip amount and conditions
         * stop settings
         * bank settings
         * high/low settings
         * 
         */
        public bool EnableStopAfterBets { get; set; } = false;
        public int StopAfterBets { get; set; }
        public bool EnableResetAfterBets { get; set; }
        public int ResetAfterBets { get; set; }
        public bool EnableStopAfterTime { get; set; }
        public long StopAfterTime { get; set; }
        public bool EnableResetAfterLoseStreak { get; set; }
        public int ResetAfterLoseStreak { get; set; }
        public bool EnableStopAfterLoseStreak { get; set; }
        public int StopAfterLoseStreak { get; set; }
        public bool EnableStopAfterBtcLoseStreak { get; set; }
        public decimal StopAfterBtcLoseStreak { get; set; }
        public bool EnableStopAfterBtcLoss { get; set; }
        public decimal StopAfterBtcLoss { get; set; }
        public bool EnableResetAfterBtcStreakLoss { get; set; }
        public decimal ResetAfterBtcStreakLoss { get; set; }
        public bool EnableResetAfterBtcLoss { get; set; }
        public decimal ResetAfterBtcLoss { get; set; }
        public bool EnableStopAfterLosses { get; set; }
        public int StopAfterLosses { get; set; }
        public bool EnableResetAfterLosses { get; set; }
        public int ResetAfterLosses { get; set; }

        public bool EnableResetAfterWinStreak { get; set; } = false;
        public int ResetAfterWinStreak { get; set; }
        public bool EnableStopAfterWinStreak { get; set; } = false;
        public int StopAfterWinStreak { get; set; }
        public bool EnableStopAfterBtcWinStreak { get; set; } = false;
        public decimal StopAfterBtcWinStreak { get; set; }
        public bool EnableStopAfterBtcWin { get; set; } = false;
        public decimal StopAfterBtcWin { get; set; }
        public bool EnableResetAfterBtcStreakWin { get; set; } = false;
        public decimal ResetAfterBtcStreakWin { get; set; }
        public bool EnableResetAfterBtcWin { get; set; } = false;
        public decimal ResetAfterBtcWin { get; set; }
        public bool EnableStopAfterWins { get; set; } = false;
        public int StopAfterWins { get; set; }
        public bool EnableResetAfterWins { get; set; } = false;
        public int ResetAfterWins { get; set; }

        public enum LimitAction { Stop, Withdraw, Tip, Reset, Invest, Bank }

        public bool EnableUpperLimit { get; set; } = false;
        public decimal UpperLimit { get; set; }        
        public LimitAction UpperLimitAction { get; set; }
        public string UpperLimitCompare { get; set; }
        public decimal UpperLimitActionAmount { get; set; }
        public string UpperLimitAddress { get; set; }

        public bool EnableLowerLimit { get; set; } = false;
        public decimal LowerLimit { get; set; }
        public LimitAction LowerLimitAction { get; set; }
        public string LowerLimitCompare { get; set; }
        public decimal LowerLimitActionAmount { get; set; }
        public string LowerLimitAddress { get; set; }



        public bool EnableMaxBet { get; set; } = false;
        public bool EnableMinBet { get; set; } = false;
        public decimal MaxBet { get; set; }
        public decimal MinBet { get; set; }
        private bool _enableBotSpeed = false;
        public bool EnableBotSpeed
        {
            get { return _enableBotSpeed;}
            set { _enableBotSpeed = value; this.RaisePropertyChanged(nameof(EnableBotSpeed)); }
        }

        private decimal _botSpeed;
        public decimal BotSpeed
        {
            get { return _botSpeed;}
            set { _botSpeed = value; this.RaisePropertyChanged(nameof(BotSpeed)); }
        }

        public bool EnableResetSeedBets { get; set; } = false;
        public int ResetSeedBets { get; set; }
        public bool EnableResetSeedWins { get; set; } = false;
        public int ResetSeedWins { get; set; }
        public bool EnableResetSeedLosses { get; set; } = false;
        public int ResetSeedLosses { get; set; }
        public bool EnableResetSeedWinStreak { get; set; } = false;
        public int ResetSeedWinStreak { get; set; }
        public bool EnableResetSeedLossStreak { get; set; } = false;
        public int ResetSeedLossStreak { get; set; }
        public bool EnableResetSeedProfit { get; set; } = false;
        public decimal ResetSeedProfit { get; set; }
        public bool EnableResetSeedLoss { get; set; } = false;
        public decimal ResetSeedLoss { get; set; }

        public bool EnableSwitchWins { get; set; } = false;
        public int SwitchWins { get; set; }
        public bool EnableSwitchWinStreak { get; set; } = false;
        public int SwitchWinStreak { get; set; }
        public bool EnableSwitchLosses { get; set; } = false;
        public int SwitchLosses { get; set; }
        public bool EnableSwitchLossStreak { get; set; } = false;
        public int SwitchLossStreak { get; set; }
        public bool EnableSwitchBets { get; set; } = false;
        public int SwitchBets { get; set; }
        /// <summary>Switch once the other side would have won <see cref="SwitchOppositeHits"/> times in a losing streak.</summary>
        public bool EnableSwitchOppositeHits { get; set; } = false;
        public int SwitchOppositeHits { get; set; }

        public bool EnableResetLossFromMaxProfit { get; set; }
        public bool EnableResetWinFromMinProfit { get; set; }
        public decimal ResetLossFromMaxProfit { get; set; }
        public decimal ResetWinFromMinProfit { get; set; }

        public bool EnableStopLossFromMaxProfit { get; set; }
        public bool EnableStopWinFromMinProfit { get; set; }
        public decimal StopLossFromMaxProfit { get; set; }
        public decimal StopWinFromMinProfit { get; set; }


        public ObservableCollection<Trigger> Triggers { get; set; } = new ObservableCollection<Trigger>();

        #region Process Bet

        /// <summary>
        /// What the lower limit is compared to. Settings saved without a choice keep following the
        /// upper limit's, as they did when the lower limit's own choice was ignored.
        /// </summary>
        string LowerCompare => string.IsNullOrEmpty(LowerLimitCompare) ? UpperLimitCompare : LowerLimitCompare;


        public bool CheckResetPreStats(Bet NewBet, bool win, SessionStats Stats, SiteStats siteStats)
        {
            return false;
        }
        public bool CheckResetPostStats(Bet NewBet, bool win, SessionStats Statsn, SiteStats siteStats)
        {
            bool reset = false;

            if (EnableResetAfterBets  && Statsn.Bets % ResetAfterBets==0)
            {
                reset = true;
            }
            if (EnableUpperLimit && UpperLimitCompare == "Balance" && UpperLimitAction == LimitAction.Reset)
            {
                
                reset = reset || (siteStats.Balance >= UpperLimit);
                
            }
            if (EnableLowerLimit && LowerCompare == "Balance" && LowerLimitAction == LimitAction.Reset)
            {
                reset = reset || (siteStats.Balance <= LowerLimit);
            }
            if (EnableUpperLimit && UpperLimitCompare == "Profit" && UpperLimitAction == LimitAction.Reset)
            {
                if (Statsn.PorfitSinceLimitAction>= UpperLimit)
                {
                    reset = true;
                    Statsn.PorfitSinceLimitAction = 0;
                }
            }
            if (EnableLowerLimit && LowerCompare == "Profit" && LowerLimitAction == LimitAction.Reset)
            {
                if (Statsn.PorfitSinceLimitAction <= LowerLimit)
                {
                    reset = true;
                    Statsn.PorfitSinceLimitAction = 0;
                }
            }
            if (win)
            {
                if (EnableResetAfterWinStreak && Statsn.WinStreak % ResetAfterWinStreak == 0)
                {
                    reset = true;
                }
                if (EnableResetAfterBtcStreakWin && Statsn.StreakProfitSinceLastReset >= ResetAfterBtcStreakWin)
                {
                    reset = true;
                    Statsn.StreakProfitSinceLastReset = 0;
                }
                if (EnableResetAfterBtcWin && Statsn.ProfitSinceLastReset >= ResetAfterBtcWin)
                {
                    reset = true;
                    Statsn.ProfitSinceLastReset = 0;
                }
                if (EnableResetAfterWins && Statsn.Wins % ResetAfterWins == 0)
                {
                    reset = true;
                }
                if (EnableResetWinFromMinProfit && Statsn.Profit-Statsn.MinProfitSinceReset >= ResetWinFromMinProfit )
                {
                    Statsn.MinProfitSinceReset = Statsn.Profit;
                    reset = true;
                }
            }
            else
            {
                if (EnableResetAfterLoseStreak && Statsn.LossStreak % ResetAfterLoseStreak==0 )
                {
                    reset = true;
                }
                if (EnableResetAfterBtcStreakLoss && Statsn.StreakLossSinceLastReset <= -ResetAfterBtcStreakLoss)
                {
                    reset = true;
                    Statsn.StreakLossSinceLastReset = 0;
                }
                if (EnableResetAfterBtcLoss && Statsn.ProfitSinceLastReset<= -ResetAfterBtcLoss)
                {
                    reset = true;
                    Statsn.ProfitSinceLastReset = 0;
                }
                if (EnableResetAfterLosses && Statsn.Losses%ResetAfterLosses==0)
                {
                    reset = true;
                }
                if (EnableResetLossFromMaxProfit && Statsn.MaxProfitSinceReset- Statsn.Profit >= ResetLossFromMaxProfit)
                {
                    Statsn.MaxProfitSinceReset = Statsn.Profit;
                    reset = true;
                }
            }
            return reset;
        }

        public bool CheckStopPreStats(Bet NewBet, bool win, SessionStats Stats, out string reason, SiteStats siteStats)
        {
            reason = "";
            return false;
        }

        static string FormatRunTime(long milliseconds)
        {
            TimeSpan time = TimeSpan.FromMilliseconds(milliseconds);
            return $"{(long)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}";
        }

        /// <param name="applyRunTime">False when bets take no real time (simulations), where stopping after a run time means nothing.</param>
        public bool CheckStopPOstStats(Bet NewBet, bool win, SessionStats Stats, out string reason, SiteStats siteStats, bool applyRunTime = true)
        {
            
            if (EnableUpperLimit && UpperLimitCompare == "Balance" && UpperLimitAction == LimitAction.Stop)
            {
                if (siteStats.Balance>=UpperLimit)
                {
                    reason = "Upper balance limit reached.";
                    return true;
                }
            }
            if (EnableLowerLimit && LowerCompare == "Balance" && LowerLimitAction == LimitAction.Stop)
            {
                if (siteStats.Balance <= LowerLimit)
                {
                    reason = "lower balance limit reached.";
                    return true;
                }                
            }
            if (EnableUpperLimit && UpperLimitCompare == "Profit" && UpperLimitAction == LimitAction.Stop)
            {
                if (Stats.Profit>=UpperLimit)
                {
                    reason = "Upper profit limit reached. Stopping.";
                    return true;
                }
            }
            if (EnableLowerLimit && LowerCompare == "Profit" && LowerLimitAction == LimitAction.Stop)
            {
                if (Stats.Profit <= LowerLimit)
                {
                    reason = "Lower profit limit reached. Stopping.";
                    return true;
                }
            }
            if (EnableStopAfterBets && Stats.Bets>= StopAfterBets)
            {
                reason = "Stop after "+StopAfterBets+" bets condition triggered with "+Stats.Bets+" bets, Stopping.";
                return true;
            }
            if (EnableStopAfterTime && applyRunTime)
            {
                // RunningTime holds the session's earlier runs; the current one began at StartTime
                long runTime = Stats.RunningTime + (long)(DateTime.Now - Stats.StartTime).TotalMilliseconds;
                if (runTime >= StopAfterTime)
                {
                    reason = "Stop after " + FormatRunTime(StopAfterTime) + " run time condition triggered with " + FormatRunTime(runTime) + " running time, Stopping.";
                    return true;
                }
            }
            if (win)
            {
                if (EnableStopAfterWinStreak && Stats.WinStreak >= StopAfterWinStreak)
                {
                    reason = string.Format("Stop after {0} {1} conditino triggered with {2} {1}, Stopping", StopAfterWinStreak, "Wines in a row", Stats.WinStreak);
                    return true;
                }
                if (EnableStopAfterBtcWin && Stats.Profit >= StopAfterBtcWin)
                {
                    reason = string.Format("Stop after {0} {1} conditino triggered with {2} {1}, Stopping", StopAfterBtcWin, "Currency Win", Stats.Profit);
                    return true;
                }
                if (EnableStopAfterBtcWinStreak && Stats.CurrentProfit >= StopAfterBtcWinStreak)
                {
                    reason = string.Format("Stop after {0} {1} conditino triggered with {2} {1}, Stopping", StopAfterBtcWinStreak, "Currency Streak Win", Stats.CurrentProfit);
                    return true;
                }
                if (EnableStopAfterWins && Stats.Wins % StopAfterWins == 0)
                {
                    reason = string.Format("Stop after {0} {1} conditino triggered with {2} {1}, Stopping", StopAfterWins, "Wins", Stats.Wins);
                    return true;
                }
                if (EnableStopWinFromMinProfit && Stats.Profit-Stats.MinProfit >= StopWinFromMinProfit)
                {
                    reason = string.Format("Stop after {0} {1} conditino triggered with {2} {1}, Stopping", StopWinFromMinProfit, "profit since min profit", Stats.Profit - Stats.MinProfit);
                    return true;
                }
            }
            else
            {
                if (EnableStopAfterLoseStreak && Stats.LossStreak>= StopAfterLoseStreak)
                {
                    reason = string.Format("Stop after {0} {1} conditino triggered with {2} {1}, Stopping", StopAfterLoseStreak, "Losses in a row", Stats.LossStreak);
                    return true;
                }
                if (EnableStopAfterBtcLoss && -Stats.Profit >= StopAfterBtcLoss)
                {
                    reason = string.Format("Stop after {0} {1} conditino triggered with {2} {1}, Stopping", StopAfterBtcLoss, "Currency Loss", Stats.Profit);
                    return true;
                }
                if (EnableStopAfterBtcLoseStreak && Stats.CurrentProfit<= -StopAfterBtcLoseStreak)
                {
                    reason = string.Format("Stop after {0} {1} conditino triggered with {2} {1}, Stopping", StopAfterBtcLoseStreak, "Currency Streak Loss", Stats.CurrentProfit);
                    return true;
                }
                if (EnableStopAfterLosses && Stats.Losses % StopAfterLosses ==0)
                {
                    reason = string.Format("Stop after {0} {1} conditino triggered with {2} {1}, Stopping", StopAfterLosses, "Losses", Stats.Losses);
                    return true;
                }
                if (EnableStopLossFromMaxProfit && Stats.MaxProfit- Stats.Profit  >= StopLossFromMaxProfit)
                {
                    reason = string.Format("Stop after {0} {1} conditino triggered with {2} {1}, Stopping", StopLossFromMaxProfit, "loss since max profit", Stats.MaxProfit - Stats.Profit);
                    return true;
                }
            }
            reason = "";
            return false;
        }

        public bool CheckWithdraw(Bet NewBet, bool win, SessionStats Stats,  out decimal Amount, SiteStats siteStats, out string address)
        {
            
            Amount = 0;
            if (EnableUpperLimit && UpperLimitCompare == "Balance" && UpperLimitAction == LimitAction.Withdraw)
            {
                if (siteStats.Balance >= UpperLimit)
                {
                    Amount = UpperLimitActionAmount;
                    address = UpperLimitAddress;
                    return true;
                }
            }
            if (EnableLowerLimit && LowerCompare == "Balance" && LowerLimitAction == LimitAction.Withdraw)
            {
                if (siteStats.Balance <= LowerLimit)
                {
                    Amount = LowerLimitActionAmount;
                    address = LowerLimitAddress;
                    return true;
                }
                
            }
            if (EnableUpperLimit && UpperLimitCompare == "Profit" && UpperLimitAction == LimitAction.Withdraw)
            {
                if (Stats.Profit >= UpperLimit)
                {
                    Amount = UpperLimitActionAmount;
                    address = UpperLimitAddress;
                    return true;
                }
            }
            if (EnableLowerLimit && LowerCompare == "Profit" && LowerLimitAction == LimitAction.Withdraw)
            {
                if (Stats.Profit <= LowerLimit)
                {
                    Amount = LowerLimitActionAmount;
                    address = LowerLimitAddress;
                    return true;
                }
            }
            address = null;
            return false;
        }

        public bool CheckTips(Bet NewBet, bool win, SessionStats Stats, out decimal Amount, SiteStats siteStats, out string address)
        {
           Amount = 0;
            
            if (EnableUpperLimit && UpperLimitCompare == "Balance" && UpperLimitAction == LimitAction.Tip)
            {
                if (siteStats.Balance >= UpperLimit)
                {
                    Amount = UpperLimitActionAmount;
                    address = UpperLimitAddress;
                    return true;
                }
            }
            if (EnableLowerLimit && LowerCompare == "Balance" && LowerLimitAction == LimitAction.Tip)
            {
                if (siteStats.Balance <= LowerLimit)
                {
                    Amount = LowerLimitActionAmount;
                    address = LowerLimitAddress;
                    return true;
                }
                
            }
            if (EnableUpperLimit && UpperLimitCompare == "Profit" && UpperLimitAction == LimitAction.Tip)
            {
                if (Stats.Profit >= UpperLimit)
                {
                    Amount = UpperLimitActionAmount;
                    address = UpperLimitAddress;
                    return true;
                }
            }
            if (EnableLowerLimit && LowerCompare == "Profit" && LowerLimitAction == LimitAction.Tip)
            {
                if (Stats.Profit <= LowerLimit)
                {
                    Amount = LowerLimitActionAmount;
                    address = LowerLimitAddress;
                    return true;
                }
            }
            address = null;
            return false;
        }

        public bool CheckHighLow(Bet NewBet, bool win, SessionStats Stats, out bool NewHigh, SiteStats siteStats)
        {
            NewHigh = false;
            // only games with a high/low direction can switch it
            bool? currentHigh = GameHandlers.TryGet(NewBet.Game)?.GetHigh(NewBet);
            if (currentHigh == null)
                return false;
            bool High = currentHigh.Value;

            if (EnableSwitchWins && SwitchWins > 0 && Stats.Wins % SwitchWins == 0 && win)
            {
                NewHigh = !High;
                return true;
            }
            if (EnableSwitchWinStreak && SwitchWinStreak > 0 && Stats.WinStreak % SwitchWinStreak == 0 && win)
            {
                NewHigh = !High;
                return true;
            }
            if (EnableSwitchLosses && SwitchLosses > 0 && Stats.Losses % SwitchLosses == 0 && !win)
            {
                NewHigh = !High;
                return true;
            }
            if (EnableSwitchLossStreak && SwitchLossStreak > 0 && Stats.LossStreak % SwitchLossStreak == 0 && !win)
            {
                NewHigh = !High;
                return true;
            }
            if (EnableSwitchBets && SwitchBets > 0 && Stats.Bets % SwitchBets == 0)
            {
                NewHigh = !High;
                return true;
            }
            // false when the count is null (not tracked)
            if (EnableSwitchOppositeHits && SwitchOppositeHits > 0 && Stats.MissedOppositeHits >= SwitchOppositeHits && !win)
            {
                NewHigh = !High;
                return true;
            }
            return false;
        }



        public bool CheckBank(Bet NewBet, bool win, SessionStats Stats, out decimal Amount, SiteStats siteStats)
        {
            Amount = 0;
            if (EnableUpperLimit && UpperLimitCompare == "Balance" && UpperLimitAction == LimitAction.Bank)
            {
                if (siteStats.Balance >= UpperLimit)
                {
                    Amount = UpperLimitActionAmount;
                    return true;
                }
            }
            if (EnableLowerLimit && LowerCompare == "Balance" && LowerLimitAction == LimitAction.Bank)
            {
                if (siteStats.Balance <= LowerLimit)
                {
                    Amount = LowerLimitActionAmount;
                    return true;
                }
            }
            if (EnableUpperLimit && UpperLimitCompare == "Profit" && UpperLimitAction == LimitAction.Bank)
            {
                if (Stats.Profit >= UpperLimit)
                {
                    Amount = UpperLimitActionAmount;
                    return true;
                }
            }
            if (EnableLowerLimit && LowerCompare == "Profit" && LowerLimitAction == LimitAction.Bank)
            {
                if (Stats.Profit <= LowerLimit)
                {
                    Amount = LowerLimitActionAmount;
                    return true;
                }
            }
            return false;
        }

        public bool CheckResetSeed(Bet NewBet, bool win, SessionStats Stats, SiteStats siteStats)
        {
            // first, so that it starts counting again even if another rule resets the seed for the same bet
            if (CheckResetSeedProfit(Stats))
            {
                return true;
            }
            if (EnableResetSeedBets && Stats.Bets%ResetSeedBets==0)
            {
                return true;
            }
            if (EnableResetSeedWins && Stats.Wins % ResetSeedWins == 0)
            {
                return true;
            }
            if (EnableResetSeedLosses && Stats.Losses % ResetSeedLosses == 0)
            {
                return true;
            }
            if (EnableResetSeedWinStreak && Stats.WinStreak % ResetSeedWinStreak == 0 && win)
            {
                return true;
            }
            if (EnableResetSeedLossStreak && Stats.LossStreak % ResetSeedLossStreak == 0 && !win)
            {
                return true;
            }
            return false;
        }

        /// <summary>Whether the profit or loss since the last time this was true has reached its amount.</summary>
        bool CheckResetSeedProfit(SessionStats Stats)
        {
            if (!EnableResetSeedProfit && !EnableResetSeedLoss)
            {
                // a rule switched on later counts from then
                Stats.ProfitSinceSeedReset = 0;
                return false;
            }
            bool reached = (EnableResetSeedProfit && ResetSeedProfit > 0 && Stats.ProfitSinceSeedReset >= ResetSeedProfit)
                || (EnableResetSeedLoss && ResetSeedLoss > 0 && Stats.ProfitSinceSeedReset <= -ResetSeedLoss);
            if (reached)
                Stats.ProfitSinceSeedReset = 0;
            return reached;
        }

        //Process Bet
        #endregion
    }
}
