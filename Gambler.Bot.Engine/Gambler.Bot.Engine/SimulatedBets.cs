using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Twist;
using System;

namespace Gambler.Bot.Engine
{
    /// <summary>Builds the bets the simulator and the streak table "place", for the games they support.</summary>
    public static class SimulatedBets
    {
        public static bool Supports(Games game) => game == Games.Dice || game == Games.Twist || game == Games.Limbo;

        /// <summary>A bet resolved from a provably fair result.</summary>
        public static Bet FromResult(PlaceBet placeBet, IGameResult result, IGameConfig config,
            string serverSeed, string serverSeedHash, string clientSeed, long nonce)
        {
            Bet bet;
            switch (placeBet)
            {
                case PlaceDiceBet pd when result is DiceResult dr:
                    bet = new DiceBet
                    {
                        TotalAmount = pd.Amount,
                        Chance = pd.Chance,
                        High = pd.High,
                        Roll = dr.Roll,
                        Nonce = nonce,
                    };
                    break;
                case PlaceTwistBet pt when result is TwistResult tr:
                    bet = new TwistBet
                    {
                        TotalAmount = pt.Amount,
                        Chance = pt.Chance,
                        High = pt.High,
                        Roll = tr.Roll,
                        Nonce = nonce,
                    };
                    break;
                case PlaceLimboBet pl when result is LimboResult lr:
                    bet = new LimboBet
                    {
                        TotalAmount = pl.Amount,
                        Payout = pl.Payout,
                        Result = lr.Result,
                        Nonce = nonce,
                    };
                    break;
                default:
                    throw new InvalidOperationException($"Simulation does not support game '{placeBet.Game}' for this strategy/site combination.");
            }
            SetSeeds(bet, serverSeed, serverSeedHash, clientSeed);
            bet.Currency = "simulation";
            bet.DateValue = DateTime.Now;
            bet.IsWin = bet.GetWin(config);
            bet.Profit = Profit(placeBet, bet.IsWin, config);
            return bet;
        }

        /// <summary>A bet with the given outcome, and a roll/result consistent with it.</summary>
        public static Bet Forced(PlaceBet placeBet, bool win, IGameConfig config)
        {
            Bet bet;
            switch (placeBet)
            {
                case PlaceDiceBet pd:
                    bet = new DiceBet
                    {
                        TotalAmount = pd.Amount,
                        Chance = pd.Chance,
                        High = pd.High,
                        Roll = ForcedRoll(((DiceConfig)config).MaxRoll, pd.Chance, pd.High, win),
                    };
                    break;
                case PlaceTwistBet pt:
                    bet = new TwistBet
                    {
                        TotalAmount = pt.Amount,
                        Chance = pt.Chance,
                        High = pt.High,
                        Roll = ForcedRoll(((TwistConfig)config).MaxRoll, pt.Chance, pt.High, win),
                    };
                    break;
                case PlaceLimboBet pl:
                    bet = new LimboBet
                    {
                        TotalAmount = pl.Amount,
                        Payout = pl.Payout,
                        Result = win ? pl.Payout : (pl.Payout > 1 ? 1m : 0m),
                    };
                    break;
                default:
                    throw new NotSupportedException($"{placeBet?.GetType().Name ?? "No bet"} is not supported by the streak table.");
            }
            bet.Currency = "simulation";
            bet.DateValue = DateTime.Now;
            bet.IsWin = win;
            bet.Profit = Profit(placeBet, win, config);
            return bet;
        }

        /// <summary>Profit of a bet (negative on a loss), after the house edge.</summary>
        public static decimal Profit(PlaceBet placeBet, bool win, IGameConfig config)
        {
            if (!win)
                return -placeBet.Amount;
            return placeBet switch
            {
                PlaceDiceBet pd => ((100m - ((DiceConfig)config).Edge) / pd.Chance * pd.Amount) - pd.Amount,
                PlaceTwistBet pt => ((100m - ((TwistConfig)config).Edge) / pt.Chance * pt.Amount) - pt.Amount,
                PlaceLimboBet pl => (pl.Payout * pl.Amount) - pl.Amount,
                _ => throw new NotSupportedException(placeBet.GetType().Name),
            };
        }

        static void SetSeeds(Bet bet, string serverSeed, string serverSeedHash, string clientSeed)
        {
            switch (bet)
            {
                case DiceBet d: d.ServerSeed = serverSeed; d.ServerHash = serverSeedHash; d.ClientSeed = clientSeed; break;
                case TwistBet t: t.ServerSeed = serverSeed; t.ServerHash = serverSeedHash; t.ClientSeed = clientSeed; break;
                case LimboBet l: l.ServerSeed = serverSeed; l.ServerHash = serverSeedHash; l.ClientSeed = clientSeed; break;
            }
        }

        /// <summary>The midpoint of the winning or losing range, so scripts reading the roll see a matching value.</summary>
        static decimal ForcedRoll(decimal maxRoll, decimal chance, bool high, bool win)
        {
            decimal lossSize = maxRoll - chance;
            if (high)
                return win ? maxRoll - chance / 2m : lossSize / 2m;
            return win ? chance / 2m : chance + lossSize / 2m;
        }
    }
}
