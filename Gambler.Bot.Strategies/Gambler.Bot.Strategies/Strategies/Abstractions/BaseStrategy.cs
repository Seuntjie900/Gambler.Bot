using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Handlers;
using Microsoft.Extensions.Logging;
using System;
using System.Threading;
using System.Threading.Tasks;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Plinko;
using Gambler.Bot.Common.Games.Roulette;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;
using System.Text.Json.Serialization;

namespace Gambler.Bot.Strategies.Strategies.Abstractions
{
    public abstract class BaseStrategy
    {
        protected ILogger _Logger;

        protected BaseStrategy(ILogger logger)
        {
            _Logger = logger;
        }
        protected BaseStrategy()
        {

        }

        public void SetLogger(ILogger logger)
        {
            _Logger = logger;
        }

        private BaseStrategy WorkingSet = null;
        /// <summary>
        /// The strategies name
        /// </summary>
        public abstract string StrategyName { get; protected set; }

        public PlaceBet CalculateNextBet(Bet PreviousBet, bool Win)
        {
            if (WorkingSet != null)
                return WorkingSet.CalculateNextBet(PreviousBet, Win);
            else
            {
                return NextBet(PreviousBet, Win);
            }
            return null;
        }

        /// <summary>A blank bet of the game for scripts to fill in, or null if scripts cannot bet on it.</summary>
        protected PlaceBet CreateEmptyPlaceBet(Games game) => GameHandlers.TryGet(game)?.CreateEmpty();

        /// <summary>
        /// A bet of the game from the strategy's settings: amount, chance to win in percent and
        /// direction. Games paid by multiplier (limbo, crash) get the payout for that chance.
        /// </summary>
        /// <exception cref="NotSupportedException">The game cannot be bet on this way.</exception>
        protected PlaceBet CreateBet(Games game, decimal amount, decimal chance, bool high)
        {
            if (game != Games.RangeDice || StartRange == null)
                return GameHandlers.For(game).Create(amount, chance, high, Config);
            var bet = new PlaceRangeDiceBet(StartRange.Type, amount, StartRange.Min, StartRange.Max, StartRange.Min2, StartRange.Max2);
            if (RangeHigh is bool rangeHigh && rangeHigh != high)
                GameHandlers.For(game).SetDirection(bet, high);
            return bet;
        }

        /// <summary>
        /// The range to bet on in range dice, which a chance alone does not say. Its amount is not used.
        /// </summary>
        public PlaceRangeDiceBet StartRange { get; set; }

        /// <summary>
        /// The direction <see cref="StartRange"/> is entered for: betting the other way swaps inside and
        /// outside the range. Null if the strategy always starts with the range as entered.
        /// </summary>
        protected virtual bool? RangeHigh => null;

        /// <summary>The previous bet again (same chance or payout) with a new amount and direction.</summary>
        /// <exception cref="NotSupportedException">The game cannot be bet on this way.</exception>
        protected PlaceBet RepeatBet(Bet previous, decimal amount, bool high)
            => GameHandlers.For(previous).Repeat(previous, amount, high);

        // the chance and range as last used, to pick up changes made while betting
        LiveSetting<decimal> _chance;
        LiveSetting<PlaceRangeDiceBet> _range;

        /// <summary>For strategies that repeat the previous bet's chance: notes the chance of a reset bet.</summary>
        protected void UseChance(decimal chance)
        {
            _chance.Use(chance);
            _range.Use(StartRange);
        }

        /// <summary>True, once per change, when the chance or range setting was changed since the last bet.</summary>
        protected bool ChanceChanged(decimal chance)
        {
            bool chanceChanged = _chance.Changed(chance, out _);
            bool rangeChanged = _range.Changed(StartRange, out _);
            return chanceChanged || rangeChanged;
        }

        /// <summary>
        /// <see cref="RepeatBet"/>, unless the chance or range setting was changed since the last bet:
        /// then a bet with the new one, which the following bets repeat.
        /// </summary>
        protected PlaceBet RepeatOrChangedBet(Bet previous, decimal amount, decimal chance, bool high)
            => ChanceChanged(chance) ? CreateBet(previous.Game, amount, chance, high) : RepeatBet(previous, amount, high);

        protected abstract PlaceBet NextBet(Bet PreviousBet, bool Win);

        /// <summary>
        /// Sets the strategy's current high/low direction. Called when a "switch after" (zig zag) setting triggers,
        /// so subsequent bets keep the new direction instead of reverting to the strategy's own state.
        /// </summary>
        public virtual void SetHigh(bool high) { }

        /// <summary>
        /// Indicates to the strategy that automated betting is starting.
        /// </summary>
        /// <returns></returns>
        public virtual PlaceBet Start(Games game)
        {
            if (!(this is IProgrammerMode))
            {
                /*WorkingSet = CopyHelper.CreateCopy(this.GetType(), this) as BaseStrategy;
                WorkingSet.NeedBalance += WorkingSet_NeedBalance;
                WorkingSet.OnNeedStats += WorkingSet_OnNeedStats;
                WorkingSet.Stop += WorkingSet_Stop;*/
                return RunReset(game);
            }
            else
            {
                return RunReset(game);
            }
        }

        /// <summary>
        /// Reset the betting strategy
        /// </summary>
        /// <returns></returns>
        public abstract PlaceBet RunReset(Games game);

        /// <summary>
        /// Gets the users balance from the site
        /// </summary>
        protected decimal Balance { get { return GetBalance(); } }


        protected decimal GetBalance()
        {
            if (NeedBalance != null)
                return NeedBalance();
            else
                return 0;
        }

        public delegate decimal dNeedBalance();
        public event dNeedBalance NeedBalance;

        public delegate SessionStats dNeedStats(object sender, EventArgs e);
        public event dNeedStats OnNeedStats;
        [JsonIgnore]
        public IGameConfig Config { get; set; }

        public SessionStats Stats
        {
            get { return OnNeedStats?.Invoke(this, new EventArgs()); }

        }


        /// <summary>Why a strategy that bets from a list can't start without one.</summary>
        protected const string EmptyList = "The list is empty. Add at least one bet to it.";

        protected void CallStop(string Reason)
        {
            if (Stop != null)
                Stop(this, new StopEventArgs(Reason));
        }


        public delegate void dStop(object sender, StopEventArgs e);
        public event dStop Stop;

        public virtual void OnError(BotErrorEventArgs ErrorDetails)
        {
            ErrorDetails.Handled = false;

        }

        protected void  Sleep(int ms)
        {
            Thread.Sleep(ms);
        }

        /// <summary>
        /// Delays the next bet by BetDelay in milliseconds
        /// </summary>
        public int BetDelay { get; set; }
        
        /// <summary>
        /// When set to true, the bet delay value is persisted after each bet, when set to false, the first bet is delayed by BetDelay then BetDelay is set to 0.
        /// </summary>
        public bool MaintainBetDelay { get; set; }

        public int GetBetDelay()
        {
            int tmp = BetDelay;
            if (MaintainBetDelay)
                return tmp;
            BetDelay = 0;
            return tmp;
        }
    }
}
