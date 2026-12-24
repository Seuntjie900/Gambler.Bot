using Gambler.Bot.Common.Enums;

namespace Gambler.Bot.Common.Games.Handlers
{
    /// <summary>
    /// Base for game handlers: type checks and site dispatch, with every optional operation
    /// unsupported until a game overrides it.
    /// </summary>
    /// <typeparam name="TPlace">The game's bet to place.</typeparam>
    /// <typeparam name="TBet">The game's placed bet.</typeparam>
    /// <typeparam name="TSite">The interface a site implements to offer the game.</typeparam>
    public abstract class GameHandler<TPlace, TBet, TSite> : IGameHandler
        where TPlace : PlaceBet
        where TBet : Bet
        where TSite : class
    {
        public abstract Games Game { get; }
        public virtual bool HasDirection => false;
        public virtual bool CanCreate => false;
        public virtual bool CanTrackOpposite => false;
        public virtual bool CanSimulate => false;

        public virtual PlaceBet Create(decimal amount, decimal chance, bool high, IGameConfig? config) => throw Unsupported("creating bets");
        public PlaceBet Repeat(Bet previous, decimal amount, bool high) => Repeat(As<TBet>(previous), amount, high);
        protected virtual TPlace Repeat(TBet previous, decimal amount, bool high) => throw Unsupported("repeating bets");
        public virtual PlaceBet? CreateEmpty() => null;

        public bool? GetHigh(Bet bet) => bet is TBet typed ? GetHigh(typed) : null;
        protected virtual bool? GetHigh(TBet bet) => null;

        public bool? OppositeWins(Bet bet, IGameConfig? config) => bet is TBet typed ? OppositeWins(typed, config) : null;
        protected virtual bool? OppositeWins(TBet bet, IGameConfig? config) => null;

        public void SetDirection(PlaceBet bet, bool high)
        {
            if (bet is TPlace typed)
                SetDirection(typed, high);
        }
        protected virtual void SetDirection(TPlace bet, bool high) { }

        public decimal? ChanceToWin(Bet bet, IGameConfig config) => bet is TBet typed ? ChanceToWin(typed, config) : null;
        protected virtual decimal? ChanceToWin(TBet bet, IGameConfig config) => null;

        public decimal? Payout(Bet bet, IGameConfig config) => bet is TBet typed ? Payout(typed, config) : null;
        protected virtual decimal? Payout(TBet bet, IGameConfig config) => null;

        public decimal Profit(PlaceBet bet, bool win, IGameConfig config) => win ? WinProfit(As<TPlace>(bet), config) : -bet.Amount;
        protected virtual decimal WinProfit(TPlace bet, IGameConfig config) => throw Unsupported("working out profit");

        public Bet FromResult(PlaceBet bet, IGameResult result, IGameConfig config, string serverSeed, string serverSeedHash, string clientSeed, long nonce)
        {
            TBet resolved = Resolve(As<TPlace>(bet), result, nonce);
            SetSeeds(resolved, serverSeed, serverSeedHash, clientSeed);
            return Finish(bet, resolved, resolved.GetWin(config), config);
        }
        protected virtual TBet Resolve(TPlace bet, IGameResult result, long nonce) => throw Unsupported("simulating bets");
        protected virtual void SetSeeds(TBet bet, string serverSeed, string serverSeedHash, string clientSeed) { }

        public Bet Forced(PlaceBet bet, bool win, IGameConfig config) => Finish(bet, Forced(As<TPlace>(bet), win, config), win, config);
        protected virtual TBet Forced(TPlace bet, bool win, IGameConfig config) => throw Unsupported("forcing results");

        public virtual (ErrorType Type, string Message)? Validate(PlaceBet bet)
            => bet.Amount < 0 ? (ErrorType.BetTooLow, "Bet cannot be < 0.") : null;

        public virtual string Describe(PlaceBet bet) => $"{Game} bet: {bet.Amount:0.00######}";

        public bool IsSupportedBy(object site) => site is TSite;

        public async Task<Bet?> PlaceAsync(object site, PlaceBet bet)
        {
            if (site is not TSite typedSite)
                throw new NotSupportedException($"The site does not offer {Game}.");
            return await Place(typedSite, As<TPlace>(bet));
        }
        protected abstract Task<TBet> Place(TSite site, TPlace bet);

        Bet Finish(PlaceBet placed, TBet bet, bool win, IGameConfig config)
        {
            bet.TotalAmount = placed.Amount;
            bet.Currency = "simulation";
            bet.DateValue = DateTime.Now;
            bet.IsWin = win;
            bet.Profit = Profit(placed, win, config);
            return bet;
        }

        protected NotSupportedException Unsupported(string what) => new($"{Game} does not support {what}.");

        T As<T>(object bet) where T : class
            => bet as T ?? throw new ArgumentException($"Expected a {typeof(T).Name} for {Game}, got {bet?.GetType().Name ?? "nothing"}.", nameof(bet));

        /// <summary>The payout a chance to win gives after the house edge.</summary>
        protected static decimal PayoutForChance(decimal chance, IGameConfig? config)
            => chance > 0 ? (100m - (config?.Edge ?? 0)) / chance : 0;

        /// <summary>The chance to win a payout gives after the house edge.</summary>
        protected static decimal ChanceForPayout(decimal payout, IGameConfig config)
            => payout > 0 ? (100m - config.Edge) / payout : 0;
    }
}
