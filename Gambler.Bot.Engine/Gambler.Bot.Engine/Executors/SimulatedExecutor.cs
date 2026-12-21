using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Common.Interfaces;
using System;
using System.Text;
using System.Threading.Tasks;

namespace Gambler.Bot.Engine.Executors
{
    /// <summary>Resolves bets with the site's own provably fair algorithm and locally generated seeds.</summary>
    public sealed class SimulatedExecutor : OfflineExecutor
    {
        const string SeedAlphabet = "1234567890QWERTYUIOPASDFGHJKLZXCVBNMqwertyuiopasdfghjklzxcvbnm";
        readonly IProvablyFair _luckyGenerator;

        public SimulatedExecutor(IProvablyFair luckyGenerator, SiteDetails siteDetails, decimal startingBalance)
            : base(siteDetails, startingBalance)
        {
            _luckyGenerator = luckyGenerator ?? throw new ArgumentNullException(nameof(luckyGenerator));
        }

        public string? ServerSeed { get; set; }
        public string? ServerSeedHash { get; private set; }
        public string? ClientSeed { get; set; }

        /// <summary>The nonce the next bet uses. Restarts at 0 whenever the seeds change.</summary>
        public long Nonce { get; private set; }

        /// <summary>Raised after every bet, with the bet's outcome.</summary>
        public event EventHandler<Bet>? BetResolved;

        public void GenerateSeeds()
        {
            ClientSeed = _luckyGenerator.GenerateNewClientSeed();
            var serverSeed = new StringBuilder(64);
            while (serverSeed.Length < 64)
                serverSeed.Append(SeedAlphabet[_luckyGenerator.Random.Next(0, SeedAlphabet.Length)]);
            ServerSeed = serverSeed.ToString();
            ServerSeedHash = _luckyGenerator.GetHash(ServerSeed);
            Nonce = 0;
        }

        protected override Bet Resolve(PlaceBet bet, IGameConfig config)
        {
            // sites that are not nonce based use a new seed pair for every bet
            if (!SiteDetails.NonceBased || string.IsNullOrEmpty(ServerSeed) || string.IsNullOrEmpty(ClientSeed))
                GenerateSeeds();
            if (ServerSeedHash == null)
                ServerSeedHash = _luckyGenerator.GetHash(ServerSeed!);

            IGameResult lucky = _luckyGenerator.GetLucky(ServerSeed!, ClientSeed!, (int)Nonce, bet.Game);
            Bet result = SimulatedBets.FromResult(bet, lucky, config, ServerSeed!, ServerSeedHash, ClientSeed!, Nonce);
            Nonce++;
            BetResolved?.Invoke(this, result);
            return result;
        }

        public override ValueTask<bool> ResetSeedAsync()
        {
            GenerateSeeds();
            return new ValueTask<bool>(true);
        }
    }
}
