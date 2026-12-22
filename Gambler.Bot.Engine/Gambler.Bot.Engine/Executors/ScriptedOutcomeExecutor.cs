using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine.Executors
{
    /// <summary>Resolves each bet as the next win or loss from a fixed list (used by the streak table).</summary>
    public sealed class ScriptedOutcomeExecutor : OfflineExecutor
    {
        readonly IReadOnlyList<bool> _outcomes;
        int _next;

        public ScriptedOutcomeExecutor(IReadOnlyList<bool> outcomes, SiteDetails siteDetails, decimal startingBalance)
            : base(siteDetails, startingBalance)
        {
            _outcomes = outcomes ?? throw new ArgumentNullException(nameof(outcomes));
            AllowNegativeBalance = true;
        }

        /// <summary>How many outcomes have been used.</summary>
        public int Used => _next;

        protected override Bet Resolve(PlaceBet bet, IGameConfig config)
        {
            if (_next >= _outcomes.Count)
                throw new InvalidOperationException("No outcomes left.");
            return SimulatedBets.Forced(bet, _outcomes[_next++], config);
        }

        public override ValueTask<bool> ResetSeedAsync() => new ValueTask<bool>(true);
    }
}
