using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Sites;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine
{
    /// <summary>
    /// Checks a site's bets as they come in: at once when the site gives the server seed with the bet,
    /// otherwise when the seed is replaced and the site reveals the old one.
    /// </summary>
    public sealed class LiveBetVerifier
    {
        /// <summary>Bets held until their seed is revealed. Later ones are only checked in the bet history.</summary>
        public const int MaxWaiting = 50_000;

        readonly BaseSite _site;
        readonly Action<SeedDetails> _seedRevealed;
        readonly Action<string> _report;
        readonly object _gate = new();
        Dictionary<string, List<Bet>> _waiting = new();
        int _waitingCount;
        bool _warned;

        /// <param name="seedRevealed">Gets every server seed the site reveals, with its hash, to store.</param>
        /// <param name="report">Gets the outcome, for the user.</param>
        public LiveBetVerifier(BaseSite site, Action<SeedDetails> seedRevealed, Action<string> report)
        {
            _site = site ?? throw new ArgumentNullException(nameof(site));
            _seedRevealed = seedRevealed ?? throw new ArgumentNullException(nameof(seedRevealed));
            _report = report ?? throw new ArgumentNullException(nameof(report));
        }

        public void Add(Bet bet)
        {
            switch (BetVerifier.Verify(_site, bet))
            {
                case BetVerification.Failed:
                case BetVerification.HashMismatch:
                    // once: with a seed per bet, a site that changed its calculation would fail every bet
                    if (!_warned)
                        _report($"Warning: bet {bet.BetID} does not match its seeds. Check it, and later bets, in the bet history.");
                    _warned = true;
                    break;
                case BetVerification.SeedHidden:
                    string hash = BetVerifier.SeedsOf(bet)!.Value.ServerHash!;
                    lock (_gate)
                    {
                        if (_waitingCount >= MaxWaiting)
                            break;
                        if (!_waiting.TryGetValue(hash, out var bets))
                            _waiting[hash] = bets = new List<Bet>();
                        bets.Add(bet);
                        _waitingCount++;
                    }
                    break;
            }
        }

        /// <summary>The site replaced the server seed: get the previous one and check the bets made with it.</summary>
        public async Task SeedResetAsync(SeedDetails seed)
        {
            Dictionary<string, List<Bet>> waiting;
            lock (_gate)
            {
                waiting = _waiting;
                _waiting = new();
                _waitingCount = 0;
            }

            bool revealed = !string.IsNullOrEmpty(seed.PreviousHash) && !string.IsNullOrEmpty(seed.PreviousServer);
            // also without bets waiting: the history can have bets from an earlier run
            if (revealed)
                _seedRevealed(new SeedDetails { ServerHash = seed.PreviousHash, ServerSeed = seed.PreviousServer, ClientSeed = seed.PreviousClient });

            foreach ((string hash, List<Bet> bets) in waiting)
            {
                string? server;
                if (revealed && hash == seed.PreviousHash)
                    server = seed.PreviousServer;
                else
                {
                    server = await _site.TryGetSeed(bets[^1].BetID).ConfigureAwait(false);
                    if (server == null)
                        continue; // the bet history tries again
                    _seedRevealed(new SeedDetails { ServerHash = hash, ServerSeed = server, ClientSeed = BetVerifier.SeedsOf(bets[^1])!.Value.ClientSeed });
                }
                int wrong = bets.Count(b => BetVerifier.Verify(_site, b, server) is BetVerification.Failed or BetVerification.HashMismatch);
                _report(wrong == 0
                    ? $"Checked {bets.Count} bets against the revealed server seed: all match."
                    : $"Warning: {wrong} of {bets.Count} bets do not match the revealed server seed. Check them in the bet history.");
            }
        }
    }
}
