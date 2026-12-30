using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Strategies.Strategies.ChainReactionModels;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

namespace Gambler.Bot.Strategies.Strategies
{
    /// <summary>
    /// Bets by a list of rules ("every 3 losses, increase the bet by 100%"), like the advanced or
    /// expert auto bet of some sites. After every bet all rules are checked from top to bottom, and
    /// each one that matches changes the bet the rules before it left behind, unless a rule that
    /// matched says to skip the rest.
    /// </summary>
    /// <remarks>
    /// Wins, losses, bets and profit are counted from when betting was started, not from the last
    /// time the session stats were cleared. A reset only puts the bet back to its starting values:
    /// the counts and the user's variables go on.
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
            new ReactionRule(new ReactionCheck(ReactionSubject.Wins, ReactionCondition.Every, 1), new ReactionStep(ReactionAction.ResetBet)),
            new ReactionRule(new ReactionCheck(ReactionSubject.Losses, ReactionCondition.Every, 1), new ReactionStep(ReactionAction.IncreaseBetPercent, 100)),
        };

        /// <summary>
        /// What the rules change from bet to bet. The range is null while it is the starting one. Nothing in
        /// here may be changed in place: an earlier copy is used to undo what the rules did.
        /// </summary>
        record struct BetValues(decimal Amount, decimal Chance, bool High, RollRange? Range, ImmutableDictionary<string, decimal> Variables);

        static readonly ImmutableDictionary<string, decimal> NoVariables = ImmutableDictionary<string, decimal>.Empty;

        BetValues? _current;

        // the starting bet as last used, to pick up changes made while betting
        LiveSetting<decimal> _startAmount, _startChance;
        LiveSetting<bool> _startHigh;
        LiveSetting<PlaceRangeDiceBet> _startRange;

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

        BetValues StartValues => new BetValues(StartAmount, StartChance, StartHigh, null, _current?.Variables ?? NoVariables);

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
            _current = null; // and with it the variables of an earlier run
            return base.Start(game);
        }

        public override PlaceBet RunReset(Games game)
        {
            _lastBet = null;
            _current = StartValues;
            _startAmount.Use(StartAmount);
            _startChance.Use(StartChance);
            _startHigh.Use(StartHigh);
            _startRange.Use(StartRange);
            return CreateBet(game, StartAmount, StartChance, StartHigh);
        }

        PlaceBet CreateBet(Games game, BetValues values)
        {
            PlaceBet bet = CreateBet(game, values.Amount, values.Chance, values.High);
            if (bet is PlaceRangeDiceBet rangeBet)
                values.Range?.ApplyTo(rangeBet);
            return bet;
        }

        protected override PlaceBet NextBet(Bet PreviousBet, bool Win)
        {
            BetValues values = _current ?? StartValues;
            if (ReferenceEquals(PreviousBet, _lastBet))
            {
                // Asked again about the same bet: the bot was resumed, or the next bet failed. The
                // rules must not run twice for one bet, and one that stopped the bot must let it resume.
                if (Win == _lastWin)
                    return CreateBet(PreviousBet.Game, values);
                values = _beforeLastBet;
            }

            _lastBet = PreviousBet;
            _lastWin = Win;
            _beforeLastBet = values;

            // the amount that was really bet, which the bot's bet limits may have changed
            values.Amount = PreviousBet.TotalAmount;
            values = FollowStartValues(values);

            Tally tally = CountSinceStart(Win, PreviousBet);
            foreach (ReactionRule rule in Rules)
            {
                if (!rule.Enabled || !Matches(rule, tally, values))
                    continue;
                foreach (ReactionStep step in rule.Actions)
                    values = React(rule, step, values, tally);
                if (rule.SkipRest)
                    break;
            }
            _current = values;
            return CreateBet(PreviousBet.Game, values);
        }

        /// <summary>Takes over starting values the user changed since the last bet.</summary>
        BetValues FollowStartValues(BetValues values)
        {
            (decimal amount, decimal chance, bool high, RollRange? range, var variables) = values;
            _startAmount.Follow(StartAmount, ref amount);
            _startChance.Follow(StartChance, ref chance);
            if (_startHigh.Changed(StartHigh, out _))
                high = StartHigh;
            if (_startRange.Changed(StartRange, out _))
                range = null;
            return new BetValues(amount, chance, high, range, variables);
        }

        /// <summary>What a rule can look at besides the next bet itself.</summary>
        record struct Tally(Games Game, bool Win, long Wins, long Losses, long Bets, long WinStreak, long LossStreak,
            decimal Profit, decimal PartialProfit, decimal BetProfit, decimal? Roll);

        Tally CountSinceStart(bool win, Bet bet)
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
            return new Tally(bet.Game, win, wins, losses, stats.Bets - _startBets,
                Math.Min(stats.WinStreak, wins), Math.Min(stats.LossStreak, losses), stats.Profit - _startProfit,
                stats.PartialProfit, bet.Profit, RollOf(bet));
        }

        /// <summary>What came up: the roll, or the multiplier or card for games without one. Null if the game has neither.</summary>
        static decimal? RollOf(Bet bet) => bet switch
        {
            DiceBet dice => dice.Roll,
            TwistBet twist => twist.Roll,
            RangeDiceBet range => range.Roll,
            LimboBet limbo => limbo.Result,
            CrashBet crash => crash.Crash,
            HiLoBet hilo => hilo.Result,
            _ => null
        };

        bool Matches(ReactionRule rule, Tally tally, BetValues bet)
        {
            // a rule without conditions says nothing about when to react
            if (rule.Conditions.Count == 0)
                return false;
            return rule.Match == ReactionMatch.Any
                ? rule.Conditions.Any(check => Matches(check, tally, bet))
                : rule.Conditions.All(check => Matches(check, tally, bet));
        }

        bool Matches(ReactionCheck check, Tally tally, BetValues bet)
        {
            switch (check.Subject)
            {
                case ReactionSubject.Wins: return tally.Win && MatchesCount(check, tally.Wins, tally.WinStreak);
                case ReactionSubject.Losses: return !tally.Win && MatchesCount(check, tally.Losses, tally.LossStreak);
                case ReactionSubject.Bets: return MatchesCount(check, tally.Bets, tally.Bets);
                case ReactionSubject.Profit: return MatchesAmount(check, tally.Profit);
                case ReactionSubject.Loss: return MatchesAmount(check, -tally.Profit);
                case ReactionSubject.Balance: return MatchesAmount(check, Balance);
                case ReactionSubject.PartialProfit: return MatchesAmount(check, tally.PartialProfit);
                case ReactionSubject.BetAmount: return MatchesAmount(check, bet.Amount);
                case ReactionSubject.Chance: return MatchesAmount(check, ChanceOf(tally.Game, bet));
                case ReactionSubject.LastRoll: return tally.Roll is decimal roll && MatchesAmount(check, roll);
                case ReactionSubject.Variable: return MatchesAmount(check, bet.Variables.GetValueOrDefault(ReactionRule.VariableKey(check.Variable)));
                default: return false;
            }
        }

        decimal ChanceOf(Games game, BetValues bet)
            => game == Games.RangeDice && RangeOf(bet) is RollRange range ? range.Chance(MaxRoll, Outside(range, bet)) : bet.Chance;

        RollRange? RangeOf(BetValues bet) => bet.Range ?? (StartRange == null ? null : RollRange.Of(StartRange));

        decimal MaxRoll => Config is RangeDiceConfig { MaxRoll: > 0 } config ? config.MaxRoll : 100;

        /// <summary>The range wins when the roll is outside it; changing direction swaps that.</summary>
        bool Outside(RollRange range, BetValues bet) => range.Type != RangeDiceType.Double && range.Type == RangeDiceType.Out == (bet.High == StartHigh);

        static bool MatchesCount(ReactionCheck check, long count, long streak)
        {
            decimal threshold = decimal.Truncate(check.Threshold);
            switch (check.Condition)
            {
                case ReactionCondition.Every: return threshold >= 1 && count > 0 && count % threshold == 0;
                case ReactionCondition.EveryStreakOf: return threshold >= 1 && streak > 0 && streak % threshold == 0;
                case ReactionCondition.FirstStreakOf: return threshold >= 1 && streak == threshold;
                case ReactionCondition.StreakGreaterThan: return streak > threshold;
                case ReactionCondition.StreakLowerThan: return streak > 0 && streak < threshold;
                default: return false;
            }
        }

        static bool MatchesAmount(ReactionCheck check, decimal amount)
        {
            switch (check.Condition)
            {
                case ReactionCondition.GreaterThan: return amount > check.Threshold;
                case ReactionCondition.GreaterThanOrEqualTo: return amount >= check.Threshold;
                case ReactionCondition.LowerThan: return amount < check.Threshold;
                case ReactionCondition.LowerThanOrEqualTo: return amount <= check.Threshold;
                case ReactionCondition.EqualTo: return amount == check.Threshold;
                case ReactionCondition.NotEqualTo: return amount != check.Threshold;
                default: return false;
            }
        }

        BetValues React(ReactionRule rule, ReactionStep step, BetValues bet, Tally tally)
        {
            decimal value = step.Value;
            switch (step.Action)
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
                case ReactionAction.BetHigh: return bet with { High = true };
                case ReactionAction.BetLow: return bet with { High = false };

                case ReactionAction.SetVariable: return SetVariable(bet, step, _ => value);
                case ReactionAction.AddToVariable: return SetVariable(bet, step, old => old + value);
                case ReactionAction.AddProfitToVariable: return SetVariable(bet, step, old => old + tally.BetProfit);

                // these do nothing in other games
                case ReactionAction.MoveRange when tally.Game == Games.RangeDice: return bet with { Range = RangeOf(bet)?.Move(value, MaxRoll) };
                case ReactionAction.WidenRange when tally.Game == Games.RangeDice:
                    return bet with { Range = RangeOf(bet) is RollRange range ? range.Widen(value, MaxRoll, Config?.Edge ?? 0, Outside(range, bet)) : null };
                case ReactionAction.CentreRange when tally.Game == Games.RangeDice: return bet with { Range = RangeOf(bet)?.Centre(MaxRoll) };
                case ReactionAction.ResetRange: return bet with { Range = null };

                case ReactionAction.Stop:
                    CallStop($"Chain Reaction rule: {rule}");
                    return bet;
                default: return bet;
            }
        }

        static BetValues SetVariable(BetValues bet, ReactionStep step, Func<decimal, decimal> change)
        {
            string key = ReactionRule.VariableKey(step.Variable);
            return bet with { Variables = bet.Variables.SetItem(key, change(bet.Variables.GetValueOrDefault(key))) };
        }

        static decimal LimitAmount(decimal amount) => Math.Max(0, amount);

        /// <summary>Keeps the chance where a win still pays more than the bet.</summary>
        decimal LimitChance(decimal chance) => Math.Max(MinChance, Math.Min(chance, 99.99m - (Config?.Edge ?? 0)));
    }
}

namespace Gambler.Bot.Strategies.Strategies.ChainReactionModels
{
    using System.Globalization;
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
        /// <summary>The session's partial profit, which goes on over several runs until it is reset.</summary>
        PartialProfit,
        /// <summary>The next bet's amount, as the rules above left it.</summary>
        BetAmount,
        /// <summary>The next bet's chance, as the rules above left it.</summary>
        Chance,
        /// <summary>What came up last: the roll, or the multiplier or card for games without one.</summary>
        LastRoll,
        /// <summary>A number the user's rules keep. It is 0 until a rule sets it.</summary>
        Variable,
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
        EqualTo,
        NotEqualTo,
    }

    /// <summary>How the conditions of a rule work together.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public enum ReactionMatch
    {
        All,
        Any,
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
        BetHigh,
        BetLow,
        SetVariable,
        AddToVariable,
        /// <summary>Adds what the last bet won, or subtracts what it lost.</summary>
        AddProfitToVariable,
        /// <summary>Range dice: moves the range up, or down for a negative number.</summary>
        MoveRange,
        /// <summary>Range dice: makes the range wider, or narrower for a negative number.</summary>
        WidenRange,
        /// <summary>Range dice: puts the range in the middle of the dice.</summary>
        CentreRange,
        /// <summary>Range dice: goes back to the starting range.</summary>
        ResetRange,
    }

    /// <summary>One condition of a rule.</summary>
    public class ReactionCheck
    {
        public ReactionSubject Subject { get; set; }
        public ReactionCondition Condition { get; set; }

        /// <summary>The number of bets, wins or losses, or the amount, the condition compares with.</summary>
        public decimal Threshold { get; set; } = 1;

        /// <summary>The name of the variable, for <see cref="ReactionSubject.Variable"/>.</summary>
        public string Variable { get; set; } = "";

        public ReactionCheck()
        {
        }

        public ReactionCheck(ReactionSubject subject, ReactionCondition condition, decimal threshold)
        {
            Subject = subject;
            Condition = condition;
            Threshold = threshold;
        }

        public ReactionCheck Clone() => (ReactionCheck)MemberwiseClone();

        public override string ToString()
            => $"{Subject}{(Subject == ReactionSubject.Variable ? $" {Variable}" : "")} {Condition} {ReactionRule.Text(Threshold)}";
    }

    /// <summary>One action of a rule.</summary>
    public class ReactionStep
    {
        public ReactionAction Action { get; set; }

        /// <summary>The percentage, amount or chance for the action, if it needs one.</summary>
        public decimal Value { get; set; }

        /// <summary>The name of the variable, for the actions that change one.</summary>
        public string Variable { get; set; } = "";

        public ReactionStep()
        {
        }

        public ReactionStep(ReactionAction action, decimal value = 0)
        {
            Action = action;
            Value = value;
        }

        public ReactionStep Clone() => (ReactionStep)MemberwiseClone();

        public override string ToString()
            => $"{Action}{(ReactionRule.NeedsVariable(Action) ? $" {Variable}" : "")}{(ReactionRule.NeedsValue(Action) ? $" {ReactionRule.Text(Value)}" : "")}";
    }

    /// <summary>One rule: when its conditions are met, do its actions in order.</summary>
    /// <remarks>
    /// Rules used to have one condition and one action, saved as properties of the rule itself. Those are
    /// still read, into the first condition and action, but no longer written.
    /// </remarks>
    public class ReactionRule
    {
        List<ReactionCheck> _conditions = new() { new ReactionCheck() };
        List<ReactionStep> _actions = new() { new ReactionStep() };

        public bool Enabled { get; set; } = true;

        /// <summary>Whether all conditions must be met or one is enough.</summary>
        public ReactionMatch Match { get; set; }

        /// <summary>A rule without conditions never reacts.</summary>
        public List<ReactionCheck> Conditions { get => _conditions; set => _conditions = value ?? new(); }

        public List<ReactionStep> Actions { get => _actions; set => _actions = value ?? new(); }

        /// <summary>When this rule reacts, the rules below it are not looked at for that bet.</summary>
        public bool SkipRest { get; set; }

        public ReactionRule()
        {
        }

        public ReactionRule(ReactionCheck condition, ReactionStep action)
        {
            _conditions = new() { condition };
            _actions = new() { action };
        }

        [JsonInclude, JsonPropertyName("Subject")]
        private ReactionSubject SavedSubject { set => _conditions[0].Subject = value; }
        [JsonInclude, JsonPropertyName("Condition")]
        private ReactionCondition SavedCondition { set => _conditions[0].Condition = value; }
        [JsonInclude, JsonPropertyName("Threshold")]
        private decimal SavedThreshold { set => _conditions[0].Threshold = value; }
        [JsonInclude, JsonPropertyName("Action")]
        private ReactionAction SavedAction { set => _actions[0].Action = value; }
        [JsonInclude, JsonPropertyName("Value")]
        private decimal SavedValue { set => _actions[0].Value = value; }

        /// <summary>The subject is a number of bets rather than an amount, chance or other number.</summary>
        public static bool IsCount(ReactionSubject subject)
            => subject is ReactionSubject.Wins or ReactionSubject.Losses or ReactionSubject.Bets;

        /// <summary>The condition can be used with the subject.</summary>
        public static bool Fits(ReactionCondition condition, ReactionSubject subject)
            => IsCount(subject) == condition < ReactionCondition.GreaterThan;

        /// <summary>The action uses <see cref="ReactionStep.Value"/>.</summary>
        public static bool NeedsValue(ReactionAction action) => UnitOf(action) != "none";

        /// <summary>The action uses <see cref="ReactionStep.Variable"/>.</summary>
        public static bool NeedsVariable(ReactionAction action)
            => action is ReactionAction.SetVariable or ReactionAction.AddToVariable or ReactionAction.AddProfitToVariable;

        /// <summary>A value below 0 makes sense for the action.</summary>
        public static bool CanBeNegative(ReactionAction action)
            => action is ReactionAction.SetVariable or ReactionAction.AddToVariable or ReactionAction.MoveRange or ReactionAction.WidenRange;

        /// <summary>The actions measure <see cref="ReactionStep.Value"/> in the same unit, so it means the same for both.</summary>
        public static bool SameUnit(ReactionAction a, ReactionAction b) => UnitOf(a) == UnitOf(b);

        static string UnitOf(ReactionAction action) => action switch
        {
            ReactionAction.IncreaseBetPercent or ReactionAction.DecreaseBetPercent
                or ReactionAction.IncreaseChancePercent or ReactionAction.DecreaseChancePercent => "percent",
            ReactionAction.AddToBet or ReactionAction.SubtractFromBet or ReactionAction.SetBet => "amount",
            ReactionAction.AddToChance or ReactionAction.SubtractFromChance or ReactionAction.SetChance => "chance",
            ReactionAction.SetVariable or ReactionAction.AddToVariable => "variable",
            ReactionAction.MoveRange or ReactionAction.WidenRange => "range",
            _ => "none"
        };

        /// <summary>What a variable is stored under: upper and lower case and spaces around the name do not matter.</summary>
        internal static string VariableKey(string name) => name?.Trim().ToLowerInvariant() ?? "";

        internal static string Text(decimal number) => number.ToString("0.########", CultureInfo.CurrentCulture);

        /// <summary>A copy that does not change when this rule is edited.</summary>
        public ReactionRule Clone()
        {
            var copy = (ReactionRule)MemberwiseClone();
            copy._conditions = _conditions.Select(c => c.Clone()).ToList();
            copy._actions = _actions.Select(a => a.Clone()).ToList();
            return copy;
        }

        public override string ToString()
            => string.Join(Match == ReactionMatch.Any ? " or " : " and ", Conditions) + ", " + string.Join(", ", Actions) + (SkipRest ? ", skip the rest" : "");
    }
}
