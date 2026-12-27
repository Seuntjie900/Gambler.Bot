using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;

namespace Gambler.Bot.Classes.BetsPanel
{
    /// <summary>What came of a bet placed by hand, to show under the button.</summary>
    public record ManualBetResult(string Title, string? Details, bool Won = false, bool Lost = false)
    {
        public static ManualBetResult Of(Bet bet)
        {
            var profit = $"{bet.Profit:+0.00000000;-0.00000000;0.00000000} {bet.Currency?.ToUpperInvariant()}".TrimEnd();
            string? result = bet switch
            {
                DiceBet dice => $"{dice.Roll:0.####}",
                TwistBet twist => $"{twist.Roll:0.####}",
                RangeDiceBet range => $"{range.Roll:0.####}",
                LimboBet limbo => $"{limbo.Result:0.00##}x",
                CrashBet crash => $"{crash.Crash:0.00##}x",
                HiLoBet hilo => $"{hilo.CardName} → {hilo.ResultName}",
                _ => null,
            };
            return new(Loc.Text(bet.IsWin ? "Manual.Won" : "Manual.Lost", profit), result == null ? null : Loc.Text("Manual.Result", result), bet.IsWin, !bet.IsWin);
        }

        /// <summary>The site gave no answer, or an error. It may have taken the bet even so.</summary>
        public static ManualBetResult Failed(string? error) => new(Loc.Text("Manual.Failed"), string.IsNullOrWhiteSpace(error) ? Loc.Text("Manual.SeeConsole") : error + "\n" + Loc.Text("Manual.SeeConsole"));
    }
}
