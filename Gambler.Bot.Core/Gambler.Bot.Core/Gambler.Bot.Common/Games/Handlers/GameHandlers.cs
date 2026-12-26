using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Plinko;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Roulette;
using Gambler.Bot.Common.Games.Twist;

namespace Gambler.Bot.Common.Games.Handlers
{
    /// <summary>The handler for each game.</summary>
    public static class GameHandlers
    {
        static readonly Dictionary<Games, IGameHandler> _handlers = new IGameHandler[]
        {
            new DiceHandler(),
            new TwistHandler(),
            new LimboHandler(),
            new CrashHandler(),
            new HiLoHandler(),
            new RangeDiceHandler(),
            new PlinkoHandler(),
            new RouletteHandler(),
        }.ToDictionary(h => h.Game);

        public static IEnumerable<IGameHandler> All => _handlers.Values;

        /// <summary>The game's handler, or null if the bot does not handle the game.</summary>
        public static IGameHandler? TryGet(Games game) => _handlers.TryGetValue(game, out IGameHandler? handler) ? handler : null;

        /// <exception cref="NotSupportedException">The bot does not handle the game.</exception>
        public static IGameHandler For(Games game) => TryGet(game) ?? throw new NotSupportedException($"{game} is not supported.");

        public static IGameHandler For(PlaceBet bet) => For(bet.Game);

        public static IGameHandler For(Bet bet) => For(bet.Game);
    }

    /// <summary>Roll under (low) or over (high) a target; the chance sets the payout.</summary>
    public sealed class DiceHandler : GameHandler<PlaceDiceBet, DiceBet, iDice>
    {
        public override Games Game => Games.Dice;
        public override bool HasDirection => true;
        public override bool CanCreate => true;
        public override bool CanSimulate => true;

        public override PlaceBet Create(decimal amount, decimal chance, bool high, IGameConfig? config) => new PlaceDiceBet(amount, high, chance);
        protected override PlaceDiceBet Repeat(DiceBet previous, decimal amount, bool high) => new(amount, high, previous.Chance);
        public override PlaceBet? CreateEmpty() => new PlaceDiceBet(0, false, 0);
        protected override bool? GetHigh(DiceBet bet) => bet.High;
        public override bool CanTrackOpposite => true;
        protected override bool? OppositeWins(DiceBet bet, IGameConfig? config)
            => config is DiceConfig settings ? Rolls.Wins(settings.MaxRoll, bet.Chance, !bet.High, bet.Roll) : null;
        protected override void SetDirection(PlaceDiceBet bet, bool high) => bet.High = high;
        protected override decimal? ChanceToWin(DiceBet bet, IGameConfig config) => bet.Chance;
        protected override decimal? Payout(DiceBet bet, IGameConfig config) => bet.Chance > 0 ? PayoutForChance(bet.Chance, config) : null;
        protected override decimal WinProfit(PlaceDiceBet bet, IGameConfig config) => PayoutForChance(bet.Chance, config) * bet.Amount - bet.Amount;

        protected override DiceBet Resolve(PlaceDiceBet bet, IGameResult result, long nonce) => result is DiceResult roll
            ? new DiceBet { Chance = bet.Chance, High = bet.High, Roll = roll.Roll, Nonce = nonce }
            : throw new InvalidOperationException($"A dice bet needs a dice result, not {result?.GetType().Name ?? "nothing"}.");
        protected override void SetSeeds(DiceBet bet, string serverSeed, string serverSeedHash, string clientSeed)
        {
            bet.ServerSeed = serverSeed;
            bet.ServerHash = serverSeedHash;
            bet.ClientSeed = clientSeed;
        }
        protected override DiceBet Forced(PlaceDiceBet bet, bool win, IGameConfig config)
            => new() { Chance = bet.Chance, High = bet.High, Roll = Rolls.Forced(((DiceConfig)config).MaxRoll, bet.Chance, bet.High, win) };

        public override (ErrorType Type, string Message)? Validate(PlaceBet bet)
            => base.Validate(bet) ?? (((PlaceDiceBet)bet).Chance <= 0 ? (ErrorType.InvalidBet, "Chance to win must be > 0") : null);

        public override string Describe(PlaceBet bet)
        {
            var dice = (PlaceDiceBet)bet;
            return $"Dice bet: {dice.Amount:0.00######} at {dice.Chance:0.0000}% chance to win, {(dice.High ? "High" : "Low")}";
        }

        protected override Task<DiceBet> Place(iDice site, PlaceDiceBet bet) => site.PlaceDiceBet(bet);
    }

    /// <summary>Like dice: over or under a target, the chance sets the payout.</summary>
    public sealed class TwistHandler : GameHandler<PlaceTwistBet, TwistBet, iTwist>
    {
        public override Games Game => Games.Twist;
        public override bool HasDirection => true;
        public override bool CanCreate => true;
        public override bool CanSimulate => true;

        public override PlaceBet Create(decimal amount, decimal chance, bool high, IGameConfig? config) => new PlaceTwistBet(amount, high, chance);
        protected override PlaceTwistBet Repeat(TwistBet previous, decimal amount, bool high) => new(amount, high, previous.Chance);
        public override PlaceBet? CreateEmpty() => new PlaceTwistBet(0, false, 0);
        protected override bool? GetHigh(TwistBet bet) => bet.High;
        public override bool CanTrackOpposite => true;
        protected override bool? OppositeWins(TwistBet bet, IGameConfig? config)
            => config is TwistConfig settings ? Rolls.Wins(settings.MaxRoll, bet.Chance, !bet.High, bet.Roll) : null;
        protected override void SetDirection(PlaceTwistBet bet, bool high) => bet.High = high;
        protected override decimal? ChanceToWin(TwistBet bet, IGameConfig config) => bet.Chance;
        protected override decimal? Payout(TwistBet bet, IGameConfig config) => bet.Chance > 0 ? PayoutForChance(bet.Chance, config) : null;
        protected override decimal WinProfit(PlaceTwistBet bet, IGameConfig config) => PayoutForChance(bet.Chance, config) * bet.Amount - bet.Amount;

        protected override TwistBet Resolve(PlaceTwistBet bet, IGameResult result, long nonce) => result is TwistResult roll
            ? new TwistBet { Chance = bet.Chance, High = bet.High, Roll = roll.Roll, Nonce = nonce }
            : throw new InvalidOperationException($"A twist bet needs a twist result, not {result?.GetType().Name ?? "nothing"}.");
        protected override void SetSeeds(TwistBet bet, string serverSeed, string serverSeedHash, string clientSeed)
        {
            bet.ServerSeed = serverSeed;
            bet.ServerHash = serverSeedHash;
            bet.ClientSeed = clientSeed;
        }
        protected override TwistBet Forced(PlaceTwistBet bet, bool win, IGameConfig config)
            => new() { Chance = bet.Chance, High = bet.High, Roll = Rolls.Forced(((TwistConfig)config).MaxRoll, bet.Chance, bet.High, win) };

        public override (ErrorType Type, string Message)? Validate(PlaceBet bet)
            => base.Validate(bet) ?? (((PlaceTwistBet)bet).Chance <= 0 ? (ErrorType.InvalidBet, "Chance to win must be > 0") : null);

        public override string Describe(PlaceBet bet)
        {
            var twist = (PlaceTwistBet)bet;
            return $"Twist bet: {twist.Amount:0.00######} at {twist.Chance:0.0000}% chance to win, {(twist.High ? "High" : "Low")}";
        }

        protected override Task<TwistBet> Place(iTwist site, PlaceTwistBet bet) => site.PlaceTwistBet(bet);
    }

    /// <summary>Win when the result reaches the chosen payout.</summary>
    public sealed class LimboHandler : GameHandler<PlaceLimboBet, LimboBet, iLimbo>
    {
        public override Games Game => Games.Limbo;
        public override bool CanCreate => true;
        public override bool CanSimulate => true;

        public override PlaceBet Create(decimal amount, decimal chance, bool high, IGameConfig? config) => new PlaceLimboBet(amount, PayoutForChance(chance, config));
        protected override PlaceLimboBet Repeat(LimboBet previous, decimal amount, bool high) => new(amount, previous.Payout);
        public override PlaceBet? CreateEmpty() => new PlaceLimboBet(0, 0);
        protected override decimal? ChanceToWin(LimboBet bet, IGameConfig config) => bet.Payout > 0 ? ChanceForPayout(bet.Payout, config) : null;
        protected override decimal? Payout(LimboBet bet, IGameConfig config) => bet.Payout;
        protected override decimal WinProfit(PlaceLimboBet bet, IGameConfig config) => bet.Payout * bet.Amount - bet.Amount;

        protected override LimboBet Resolve(PlaceLimboBet bet, IGameResult result, long nonce) => result is LimboResult limbo
            ? new LimboBet { Payout = bet.Payout, Result = limbo.Result, Nonce = nonce }
            : throw new InvalidOperationException($"A limbo bet needs a limbo result, not {result?.GetType().Name ?? "nothing"}.");
        protected override void SetSeeds(LimboBet bet, string serverSeed, string serverSeedHash, string clientSeed)
        {
            bet.ServerSeed = serverSeed;
            bet.ServerHash = serverSeedHash;
            bet.ClientSeed = clientSeed;
        }
        protected override LimboBet Forced(PlaceLimboBet bet, bool win, IGameConfig config)
            => new() { Payout = bet.Payout, Result = win ? bet.Payout : (bet.Payout > 1 ? 1m : 0m) };

        public override string Describe(PlaceBet bet)
        {
            var limbo = (PlaceLimboBet)bet;
            return $"Limbo bet: {limbo.Amount:0.00######} with {limbo.Payout:0.0000} payout";
        }

        protected override Task<LimboBet> Place(iLimbo site, PlaceLimboBet bet) => site.PlaceLimboBet(bet);
    }

    /// <summary>Cash out at the chosen payout before the crash.</summary>
    public sealed class CrashHandler : GameHandler<PlaceCrashBet, CrashBet, iCrash>
    {
        public override Games Game => Games.Crash;
        public override bool CanCreate => true;

        public override PlaceBet Create(decimal amount, decimal chance, bool high, IGameConfig? config) => new PlaceCrashBet(PayoutForChance(chance, config), amount);
        protected override PlaceCrashBet Repeat(CrashBet previous, decimal amount, bool high) => new(previous.Payout, amount);
        public override PlaceBet? CreateEmpty() => new PlaceCrashBet(0, 0);
        protected override decimal? ChanceToWin(CrashBet bet, IGameConfig config) => bet.Payout > 0 ? ChanceForPayout(bet.Payout, config) : null;
        protected override decimal? Payout(CrashBet bet, IGameConfig config) => bet.Payout;
        protected override decimal WinProfit(PlaceCrashBet bet, IGameConfig config) => bet.Payout * bet.Amount - bet.Amount;

        public override (ErrorType Type, string Message)? Validate(PlaceBet bet)
            => base.Validate(bet) ?? (((PlaceCrashBet)bet).Payout <= 1 ? (ErrorType.InvalidBet, "Payout must be > 1") : null);

        public override string Describe(PlaceBet bet)
        {
            var crash = (PlaceCrashBet)bet;
            return $"Crash bet: {crash.Amount:0.00######} cashing out at {crash.Payout:0.00}x";
        }

        protected override Task<CrashBet> Place(iCrash site, PlaceCrashBet bet) => site.PlaceCrashBet(bet);
    }

    /// <summary>
    /// Guess whether the next card is higher or lower, once, and cash out. The chance picks the card
    /// to guess from, so it is always a number of winning ranks out of 13.
    /// </summary>
    public sealed class HiLoHandler : GameHandler<PlaceHiLoBet, HiLoBet, iHiLo>
    {
        public override Games Game => Games.HiLo;
        public override bool HasDirection => true;
        public override bool CanCreate => true;

        public override PlaceBet Create(decimal amount, decimal chance, bool high, IGameConfig? config) => new PlaceHiLoBet(amount, high, chance);
        protected override PlaceHiLoBet Repeat(HiLoBet previous, decimal amount, bool high) => new(amount, high, previous.Chance);
        public override PlaceBet? CreateEmpty() => new PlaceHiLoBet(0, false, 0);
        protected override bool? GetHigh(HiLoBet bet) => bet.High;
        public override bool CanTrackOpposite => true;
        // The other side at the same chance starts from the mirrored card (ace for king, and so on).
        protected override bool? OppositeWins(HiLoBet bet, IGameConfig? config)
            => config is HiLoConfig settings && bet.Card is >= 1 and <= HiLoCards.Ranks && bet.Result is >= 1 and <= HiLoCards.Ranks
                ? HiLoCards.Wins(HiLoCards.Ranks + 1 - bet.Card, bet.Result, !bet.High, settings.EqualLoses)
                : null;
        protected override void SetDirection(PlaceHiLoBet bet, bool high) => bet.High = high;
        protected override decimal? ChanceToWin(HiLoBet bet, IGameConfig config) => bet.Chance;
        protected override decimal? Payout(HiLoBet bet, IGameConfig config) => bet.Chance > 0 ? PayoutForChance(bet.Chance, config) : null;
        protected override decimal WinProfit(PlaceHiLoBet bet, IGameConfig config)
            => PayoutForChance(HiLoCards.Chance(bet.WinningRanks), config) * bet.Amount - bet.Amount;

        public override (ErrorType Type, string Message)? Validate(PlaceBet bet)
            => base.Validate(bet) ?? (((PlaceHiLoBet)bet).Chance is <= 0 or >= 100 ? (ErrorType.InvalidBet, "Chance to win must be between 0 and 100") : null);

        public override string Describe(PlaceBet bet)
        {
            var hilo = (PlaceHiLoBet)bet;
            return $"HiLo bet: {hilo.Amount:0.00######} at {HiLoCards.Chance(hilo.WinningRanks):0.0000}% chance to win, {(hilo.High ? "High" : "Low")}";
        }

        protected override Task<HiLoBet> Place(iHiLo site, PlaceHiLoBet bet) => site.PlaceHiLoBet(bet);
    }

    /// <summary>Roll inside or outside a range (or either of two ranges).</summary>
    public sealed class RangeDiceHandler : GameHandler<PlaceRangeDiceBet, RangeDiceBet, iRangeDice>
    {
        public override Games Game => Games.RangeDice;
        public override bool HasDirection => true;

        protected override decimal? ChanceToWin(RangeDiceBet bet, IGameConfig config)
        {
            decimal maxRoll = (config as RangeDiceConfig)?.MaxRoll is > 0 and var max ? max : 100m;
            // the ends of a range don't win inside it, and rolls have two decimals
            decimal wins = bet.Type switch
            {
                RangeDiceType.Out => maxRoll - bet.Max + bet.Min,
                RangeDiceType.Double => bet.Max - bet.Min - 0.01m + (bet.Max2 - bet.Min2 - 0.01m),
                _ => bet.Max - bet.Min - 0.01m,
            };
            return wins > 0 ? Math.Min(100m, wins / maxRoll * 100m) : null;
        }

        public override PlaceBet? CreateEmpty() => new PlaceRangeDiceBet(RangeDiceType.In, 0, 0, 0);

        // The previous bet's type already has any swap of direction in it.
        protected override PlaceRangeDiceBet Repeat(RangeDiceBet previous, decimal amount, bool high)
            => new(previous.Type, amount, previous.Min, previous.Max, previous.Min2, previous.Max2);

        protected override void SetDirection(PlaceRangeDiceBet bet, bool high)
        {
            // range dice has no high/low: switching direction swaps inside and outside the range
            if (bet.Type == RangeDiceType.Out)
                bet.Type = RangeDiceType.In;
            else if (bet.Type == RangeDiceType.In)
                bet.Type = RangeDiceType.Out;
        }

        public override string Describe(PlaceBet bet)
        {
            var range = (PlaceRangeDiceBet)bet;
            return $"Range dice bet: {range.Amount:0.00######} {range.Type} {range.Min} - {range.Max}";
        }

        protected override Task<RangeDiceBet> Place(iRangeDice site, PlaceRangeDiceBet bet) => site.PlaceRangeDiceBet(bet);
    }

    public sealed class PlinkoHandler : GameHandler<PlacePlinkoBet, PlinkoBet, iPlinko>
    {
        public override Games Game => Games.Plinko;
        protected override Task<PlinkoBet> Place(iPlinko site, PlacePlinkoBet bet) => site.PlacePlinkoBet(bet);
    }

    public sealed class RouletteHandler : GameHandler<PlaceRouletteBet, RouletteBet, iRoulette>
    {
        public override Games Game => Games.Roulette;
        protected override Task<RouletteBet> Place(iRoulette site, PlaceRouletteBet bet) => site.PlaceRouletteBet(bet);
    }

    static class Rolls
    {
        /// <summary>True if the roll wins at this chance on the given side.</summary>
        public static bool Wins(decimal maxRoll, decimal chance, bool high, decimal roll)
            => high ? roll > maxRoll - chance : roll < chance;

        /// <summary>The midpoint of the winning or losing range, so a script reading the roll sees a matching value.</summary>
        public static decimal Forced(decimal maxRoll, decimal chance, bool high, bool win)
        {
            decimal lossSize = maxRoll - chance;
            if (high)
                return win ? maxRoll - chance / 2m : lossSize / 2m;
            return win ? chance / 2m : chance + lossSize / 2m;
        }
    }
}
