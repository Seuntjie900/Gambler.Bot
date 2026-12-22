using System;

namespace Gambler.Bot.Engine
{
    /// <summary>How long to wait before the next bet may be placed.</summary>
    public static class BetTiming
    {
        /// <summary>
        /// The delay in milliseconds before the next bet: the longest of the site's own minimum
        /// time to the next bet, the bet's delay, the strategy's delay and the bot speed limit.
        /// The bet, strategy and bot speed delays count from the previous bet, so time already
        /// passed is taken off them. Never negative.
        /// </summary>
        /// <param name="siteTimeToBet">Milliseconds the site still needs before it accepts a bet.</param>
        /// <param name="betDelay">The next bet's own delay in milliseconds.</param>
        /// <param name="strategyDelay">The strategy's delay in milliseconds.</param>
        /// <param name="botSpeed">Maximum bets per second, or 0 or less for no limit.</param>
        /// <param name="msSinceLastBet">Milliseconds since the previous bet was placed.</param>
        public static decimal DelayBeforeNextBet(decimal siteTimeToBet, decimal betDelay, decimal strategyDelay, decimal botSpeed, decimal msSinceLastBet)
        {
            decimal delay = Math.Max(siteTimeToBet, betDelay - msSinceLastBet);
            delay = Math.Max(delay, strategyDelay - msSinceLastBet);
            if (botSpeed > 0)
                delay = Math.Max(delay, 1000m / botSpeed - msSinceLastBet);
            return Math.Max(0, delay);
        }
    }
}
