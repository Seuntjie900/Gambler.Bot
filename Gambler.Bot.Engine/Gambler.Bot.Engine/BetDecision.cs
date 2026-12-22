using Gambler.Bot.Common.Games;
using System.Collections.Generic;

namespace Gambler.Bot.Engine
{
    public enum BetActionType { Withdraw, Bank, Invest, Tip, ResetSeed, Reset }

    /// <summary>An action the pipeline carried out (or asked the strategy for) after a bet.</summary>
    public sealed record BetAction(BetActionType Type, decimal Amount = 0, string? Destination = null, bool Succeeded = true);

    /// <summary>The outcome of processing one finished bet.</summary>
    public sealed class BetDecision
    {
        /// <summary>The bet to place next. Null when betting must stop.</summary>
        public PlaceBet? NextBet { get; internal set; }

        /// <summary>Why betting must stop, or null to carry on.</summary>
        public string? StopReason { get; internal set; }

        /// <summary>True when the stop is a failure (e.g. the strategy returned no bet), not a stop condition.</summary>
        public bool StopIsError { get; internal set; }

        public bool Stop => StopReason != null;

        /// <summary>True when <see cref="NextBet"/> came from resetting the strategy.</summary>
        public bool WasReset { get; internal set; }

        /// <summary>Actions carried out while processing the bet, in order.</summary>
        public List<BetAction> Actions { get; } = new List<BetAction>();
    }
}
