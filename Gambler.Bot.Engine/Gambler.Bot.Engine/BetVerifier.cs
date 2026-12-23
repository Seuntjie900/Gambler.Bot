using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Core.Sites;
using System;

namespace Gambler.Bot.Engine
{
    /// <summary>What checking a bet against its seeds showed.</summary>
    public enum BetVerification
    {
        /// <summary>The bot cannot recalculate this site's or this game's results.</summary>
        NotSupported,
        /// <summary>The site did not give the seeds of this bet.</summary>
        NoSeeds,
        /// <summary>The server seed is not known yet. Sites reveal it once it is no longer in use.</summary>
        SeedHidden,
        /// <summary>The seeds give the result the site paid out on.</summary>
        Verified,
        /// <summary>The seeds give the result, but the server seed is not the one the site committed to beforehand.</summary>
        HashMismatch,
        /// <summary>The seeds give another result than the site paid out on.</summary>
        Failed,
    }

    /// <summary>The provably fair details of a bet.</summary>
    public readonly record struct BetSeeds(string? ServerHash, string? ServerSeed, string? ClientSeed, long Nonce);

    /// <summary>Recalculates a bet's result from its seeds and compares it to what the site reported.</summary>
    public static class BetVerifier
    {
        /// <summary>The bet's seeds, or null for a game whose results are not recalculated.</summary>
        public static BetSeeds? SeedsOf(Bet bet) => bet switch
        {
            DiceBet b => new BetSeeds(b.ServerHash, b.ServerSeed, b.ClientSeed, b.Nonce),
            TwistBet b => new BetSeeds(b.ServerHash, b.ServerSeed, b.ClientSeed, b.Nonce),
            LimboBet b => new BetSeeds(b.ServerHash, b.ServerSeed, b.ClientSeed, b.Nonce),
            _ => null,
        };

        /// <param name="revealedSeed">The server seed, if the site revealed it after the bet.</param>
        public static BetVerification Verify(BaseSite? site, Bet bet, string? revealedSeed = null)
        {
            if (site == null || !site.CanVerify || SeedsOf(bet) is not BetSeeds seeds)
                return BetVerification.NotSupported;
            string? server = string.IsNullOrEmpty(seeds.ServerSeed) ? revealedSeed : seeds.ServerSeed;
            if (string.IsNullOrEmpty(seeds.ClientSeed) || string.IsNullOrEmpty(server) && string.IsNullOrEmpty(seeds.ServerHash))
                return BetVerification.NoSeeds;
            if (string.IsNullOrEmpty(server))
                return BetVerification.SeedHidden;

            bool same;
            string? hash;
            try
            {
                Games game = bet is TwistBet ? Games.Twist : bet is LimboBet ? Games.Limbo : Games.Dice;
                switch (site.GetLucky(server, seeds.ClientSeed, (int)seeds.Nonce, game))
                {
                    case DiceResult result when bet is DiceBet dice: same = Same(result.Roll, dice.Roll, 0.00005m); break;
                    case TwistResult result when bet is TwistBet twist: same = Same(result.Roll, twist.Roll, 0.00005m); break;
                    // multipliers are cut off at two decimals
                    case LimboResult result when bet is LimboBet limbo: same = Same(result.Result, limbo.Result, 0.005m); break;
                    default: return BetVerification.NotSupported;
                }
                hash = site.GetHash(server);
            }
            catch (Exception)
            {
                // the site class has no calculation for it, or the seeds are not in a form it understands
                return BetVerification.NotSupported;
            }
            if (!same)
                return BetVerification.Failed;
            // a hash of another length was made in another way than the site class knows, which says nothing
            bool comparable = !string.IsNullOrEmpty(seeds.ServerHash) && hash?.Length == seeds.ServerHash.Length;
            return comparable && !string.Equals(hash, seeds.ServerHash, StringComparison.OrdinalIgnoreCase)
                ? BetVerification.HashMismatch
                : BetVerification.Verified;
        }

        // sites send results as floating point numbers, so they can be off by a hair
        static bool Same(decimal a, decimal b, decimal tolerance) => Math.Abs(a - b) < tolerance;
    }
}
