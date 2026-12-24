using Gambler.Bot.Common.Games;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Strategies.Strategies.ChainReactionModels;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;

namespace Gambler.Bot.Strategies.Strategies
{
    /// <summary>
    /// Bets by a list of rules ("every 3 losses, increase the bet by 100%"), like the advanced or
    /// expert auto bet of some sites. After every bet all rules are checked from top to bottom, and
    /// each one that matches changes the bet the rules before it left behind.
    /// </summary>
    /// <remarks>
    /// Wins, losses, bets and profit are counted from when betting was started, not from the last
    /// time the session stats were cleared. A reset only puts the bet back to its starting values.
    /// </remarks>
    public class ChainReaction : BaseStrategy
    {
        const decimal MinChance = 0.0001m;

        public override string StrategyName { get; protected set; } = "Chain Reaction";

        public decimal StartAmount { get; set; } = 0.00000100m;
        public decimal StartChance { get; set; } = 49.5m;
        public bool StartHigh { get; set; } = true;

        /// <summary>
        /// The rules, in the order they are applied. To change the list or a rule in it while the
        /// bot may be betting, assign a new list with copies of the rules instead of editing them.
        /// </summary>
        public List<ReactionRule> Rules { get; set; } = new List<ReactionRule>
        {
            new ReactionRule { Subject = ReactionSubject.Wins, Condition = ReactionCondition.Every, Threshold = 1, Action = ReactionAction.ResetBet },
            new ReactionRule { Subject = ReactionSubject.Losses, Condition = ReactionCondition.Every, Threshold = 1, Action = ReactionAction.IncreaseBetPercent, Value = 100 },
        };

        /// <summary>What the rules change from bet to bet.</summary>
        record struct BetValues(decimal Amount, decimal Chance, bool High);

        BetValues? _current;

        // the starting bet as last used, to pick up changes made while betting
        LiveSetting<decimal> _startAmount, _startChance;
        LiveSetting<bool> _startHigh;

        // the last bet the rules ran for, and the values from before they did
        Bet _lastBet;
        bool _lastWin;
        BetValues _beforeLastBet;

        // the session stats when betting started; clearing them while betting replaces the object
        SessionStats _startStats;
        long _startWins, _startLosses, _startBets;
        decimal _startProfit;

        public ChainReaction(ILogger logger) : base(logger)
        {
        }

        public ChainReaction()
        {
        }

        BetValues StartValues => new BetValues(StartAmount, StartChance, StartHigh);

        protected override bool? RangeHigh => StartHigh;

        public override void SetHigh(bool high)
        {
            _current = (_current ?? StartValues) with { High = high };
        }

        public override PlaceBet Start(Games game)
        {
            SessionStats stats = Stats;
            _startStats = stats;
            _startWins = stats?.Wins ?? 0;
            _startLosses = stats?.Losses ?? 0;
            _startBets = stats?.Bets ?? 0;
            _startProfit = stats?.Profit ?? 0;
            return base.Start(game);
        }

        public override PlaceBet RunReset(Games game)
        {
            _lastBet = null;
            _current = StartValues;
            _startAmount.Use(StartAmount);
            _startChance.Use(StartChance);
            _startHigh.Use(StartHigh);
            return CreateBet(game, StartAmount, StartChance, StartHigh);
        }

        protected override PlaceBet NextBet(Bet PreviousBet, bool Win)
        {
            BetValues values = _current ?? StartValues;
            if (ReferenceEquals(PreviousBet, _lastBet))
            {
                // Asked again about the same bet: the bot was resumed, or the next bet failed. The
                // rules must not run twice for one bet, and one that stopped the bot must let it resume.
                if (Win == _lastWin)
                    return CreateBet(PreviousBet.Game, values.Amount, values.Chance, values.High);
                values = _beforeLastBet;
            }

            _lastBet = PreviousBet;
            _lastWin = Win;
            _beforeLastBet = values;

            // the amount that was really bet, which the bot's bet limits may have changed
            values.Amount = PreviousBet.TotalAmount;
            values = FollowStartValues(values);

            Tally tally = CountSinceStart(Win);
            foreach (ReactionRule rule in Rules)
            {
                if (rule.Enabled && Matches(rule, tally))
                    values = React(rule, values);
            }
            _current = values;
            return CreateBet(PreviousBet.Game, values.Amount, values.Chance, values.High);
        }

        /// <summary>Takes over starting values the user changed since the last bet.</summary>
        BetValues FollowStartValues(BetValues values)
        {
            (decimal amount, decimal chance, bool high) = values;
            _startAmount.Follow(StartAmount, ref amount);
            _startChance.Follow(StartChance, ref chance);
            if (_startHigh.Changed(StartHigh, out _))
                high = StartHigh;
            return new BetValues(amount, chance, high);
        }

        record struct Tally(bool Win, long Wins, long Losses, long Bets, long WinStreak, long LossStreak, decimal Profit);

        Tally CountSinceStart(bool win)
        {
            SessionStats stats = Stats ?? new SessionStats();
            // not by the number of bets: the new stats may already have as many as there were at the start
            if (!ReferenceEquals(stats, _startStats))
            {
                // the stats were cleared while betting
                _startStats = stats;
                _startWins = _startLosses = _startBets = 0;
                _startProfit = 0;
            }
            long wins = stats.Wins - _startWins;
            long losses = stats.Losses - _startLosses;
            // a streak from an earlier run does not carry over
            return new Tally(win, wins, losses, stats.Bets - _startBets,
                Math.Min(stats.WinStreak, wins), Math.Min(stats.LossStreak, losses), stats.Profit - _startProfit);
        }

        bool Matches(ReactionRule rule, Tally tally)
        {
            switch (rule.Subject)
            {
                case ReactionSubject.Wins: return tally.Win && MatchesCount(rule, tally.Wins, tally.WinStreak);
                case ReactionSubject.Losses: return !tally.Win && MatchesCount(rule, tally.Losses, tally.LossStreak);
                case ReactionSubject.Bets: return MatchesCount(rule, tally.Bets, tally.Bets);
                case ReactionSubject.Profit: return MatchesAmount(rule, tally.Profit);
                case ReactionSubject.Loss: return MatchesAmount(rule, -tally.Profit);
                case ReactionSubject.Balance: return MatchesAmount(rule, Balance);
                default: return false;
            }
        }

        static bool MatchesCount(ReactionRule rule, long count, long streak)
        {
            decimal threshold = decimal.Truncate(rule.Threshold);
            switch (rule.Condition)
            {
                case ReactionCondition.Every: return threshold >= 1 && count > 0 && count % threshold == 0;
                case ReactionCondition.EveryStreakOf: return threshold >= 1 && streak > 0 && streak % threshold == 0;
                case ReactionCondition.FirstStreakOf: return threshold >= 1 && streak == threshold;
                case ReactionCondition.StreakGreaterThan: return streak > threshold;
                case ReactionCondition.StreakLowerThan: return streak > 0 && streak < threshold;
                default: return false;
            }
        }

        static bool MatchesAmount(ReactionRule rule, decimal amount)
        {
            switch (rule.Condition)
            {
                case ReactionCondition.GreaterThan: return amount > rule.Threshold;
                case ReactionCondition.GreaterThanOrEqualTo: return amount >= rule.Threshold;
                case ReactionCondition.LowerThan: return amount < rule.Threshold;
                case ReactionCondition.LowerThanOrEqualTo: return amount <= rule.Threshold;
                default: return false;
            }
        }

        BetValues React(ReactionRule rule, BetValues bet)
        {
            decimal value = rule.Value;
            switch (rule.Action)
            {
                case ReactionAction.IncreaseBetPercent: return bet with { Amount = LimitAmount(bet.Amount * (1 + value / 100m)) };
                case ReactionAction.DecreaseBetPercent: return bet with { Amount = LimitAmount(bet.Amount * (1 - value / 100m)) };
                case ReactionAction.AddToBet: return bet with { Amount = LimitAmount(bet.Amount + value) };
                case ReactionAction.SubtractFromBet: return bet with { Amount = LimitAmount(bet.Amount - value) };
                case ReactionAction.SetBet: return bet with { Amount = LimitAmount(value) };
                case ReactionAction.ResetBet: return bet with { Amount = StartAmount };

                case ReactionAction.IncreaseChancePercent: return bet with { Chance = LimitChance(bet.Chance * (1 + value / 100m)) };
                case ReactionAction.DecreaseChancePercent: return bet with { Chance = LimitChance(bet.Chance * (1 - value / 100m)) };
                case ReactionAction.AddToChance: return bet with { Chance = LimitChance(bet.Chance + value) };
                case ReactionAction.SubtractFromChance: return bet with { Chance = LimitChance(bet.Chance - value) };
                case ReactionAction.SetChance: return bet with { Chance = LimitChance(value) };
                case ReactionAction.ResetChance: return bet with { Chance = StartChance };

                case ReactionAction.SwitchHighLow: return bet with { High = !bet.High };
                case ReactionAction.Stop:
                    CallStop($"Chain Reaction rule: {rule}");
                    return bet;
                default: return bet;
            }
        }

        static decimal LimitAmount(decimal amount) => Math.Max(0, amount);

        /// <summary>Keeps the chance where a win still pays more than the bet.</summary>
        decimal LimitChance(decimal chance) => Math.Max(MinChance, Math.Min(chance, 99.99m - (Config?.Edge ?? 0)));
    }
}

namespace Gambler.Bot.Strategies.Strategies.ChainReactionModels
{
    using System.Text.Json.Serialization;

    /// <summary>What a rule looks at.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ReactionSubject
    {
        Wins,
        Losses,
        Bets,
        /// <summary>Profit since betting started; negative when losing.</summary>
        Profit,
        /// <summary>The amount lost since betting started; negative when winning.</summary>
        Loss,
        Balance,
    }

    /// <summary>When a rule reacts. The first five are for counts, the others for amounts.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ReactionCondition
    {
        /// <summary>Every so many, in a row or not.</summary>
        Every,
        /// <summary>Each time the streak reaches a multiple of the number.</summary>
        EveryStreakOf,
        /// <summary>Once per streak, when it reaches the number.</summary>
        FirstStreakOf,
        StreakGreaterThan,
        StreakLowerThan,
        GreaterThan,
        GreaterThanOrEqualTo,
        LowerThan,
        LowerThanOrEqualTo,
    }

    /// <summary>What a rule does to the next bet.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ReactionAction
    {
        IncreaseBetPercent,
        DecreaseBetPercent,
        AddToBet,
        SubtractFromBet,
        SetBet,
        ResetBet,
        IncreaseChancePercent,
        DecreaseChancePercent,
        AddToChance,
        SubtractFromChance,
        SetChance,
        ResetChance,
        SwitchHighLow,
        Stop,
    }

    /// <summary>One rule: when the subject meets the condition, do the action.</summary>
    public class ReactionRule
    {
        public bool Enabled { get; set; } = true;
        public ReactionSubject Subject { get; set; }
        public ReactionCondition Condition { get; set; }

        /// <summary>The number of bets, wins or losses, or the amount, the condition compares with.</summary>
        public decimal Threshold { get; set; } = 1;

        public ReactionAction Action { get; set; }

        /// <summary>The percentage, amount or chance for the action, if it needs one.</summary>
        public decimal Value { get; set; }

        /// <summary>The subject is an amount of money rather than a number of bets.</summary>
        public static bool IsAmount(ReactionSubject subject)
            => subject is ReactionSubject.Profit or ReactionSubject.Loss or ReactionSubject.Balance;

        /// <summary>The condition can be used with the subject.</summary>
        public static bool Fits(ReactionCondition condition, ReactionSubject subject)
            => IsAmount(subject) == condition >= ReactionCondition.GreaterThan;

        /// <summary>The action uses <see cref="Value"/>.</summary>
        public static bool NeedsValue(ReactionAction action)
            => action is not (ReactionAction.ResetBet or ReactionAction.ResetChance or ReactionAction.SwitchHighLow or ReactionAction.Stop);

        /// <summary>The actions measure <see cref="Value"/> in the same unit, so it means the same for both.</summary>
        public static bool SameUnit(ReactionAction a, ReactionAction b) => UnitOf(a) == UnitOf(b);

        static string UnitOf(ReactionAction action) => action switch
        {
            ReactionAction.IncreaseBetPercent or ReactionAction.DecreaseBetPercent
                or ReactionAction.IncreaseChancePercent or ReactionAction.DecreaseChancePercent => "percent",
            ReactionAction.AddToBet or ReactionAction.SubtractFromBet or ReactionAction.SetBet => "amount",
            ReactionAction.AddToChance or ReactionAction.SubtractFromChance or ReactionAction.SetChance => "chance",
            _ => "none"
        };

        /// <summary>A copy that does not change when this rule is edited.</summary>
        public ReactionRule Clone() => (ReactionRule)MemberwiseClone();

        public override string ToString()
            => $"{Subject} {Condition} {Threshold:0.########}, {Action}{(NeedsValue(Action) ? $" {Value:0.########}" : "")}";
    }
}
