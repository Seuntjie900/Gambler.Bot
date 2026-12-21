using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Handlers;
using System;

namespace Gambler.Bot.Engine
{
    /// <summary>
    /// Builds the bets the simulator and the streak table "place", through each game's
    /// <see cref="IGameHandler"/>.
    /// </summary>
    public static class SimulatedBets
    {
        public static bool Supports(Games game) => GameHandlers.TryGet(game)?.CanSimulate ?? false;

        /// <summary>A bet resolved from a provably fair result.</summary>
        public static Bet FromResult(PlaceBet placeBet, IGameResult result, IGameConfig config,
            string serverSeed, string serverSeedHash, string clientSeed, long nonce)
            => Simulatable(placeBet).FromResult(placeBet, result, config, serverSeed, serverSeedHash, clientSeed, nonce);

        /// <summary>A bet with the given outcome, and a roll/result consistent with it.</summary>
        public static Bet Forced(PlaceBet placeBet, bool win, IGameConfig config) => Simulatable(placeBet).Forced(placeBet, win, config);

        /// <summary>Profit of a bet (negative on a loss), after the house edge.</summary>
        public static decimal Profit(PlaceBet placeBet, bool win, IGameConfig config) => Simulatable(placeBet).Profit(placeBet, win, config);

        static IGameHandler Simulatable(PlaceBet placeBet)
        {
            if (placeBet == null)
                throw new ArgumentNullException(nameof(placeBet));
            IGameHandler? handler = GameHandlers.TryGet(placeBet.Game);
            if (handler == null || !handler.CanSimulate)
                throw new NotSupportedException($"{placeBet.Game} bets cannot be simulated.");
            return handler;
        }
    }
}
