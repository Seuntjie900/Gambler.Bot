using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Common.Helpers;
using System;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games;

namespace Gambler.Bot.Strategies.Strategies.Abstractions
{
    public interface IProgrammerMode
    {
        void CreateRuntime();
        void UpdateSessionStats(SessionStats Stats);
        void UpdateSiteStats(SiteStats Stats);
        void UpdateSite(SiteDetails Stats, string currency);
        void SetSimulation(bool IsSimulation);
        void LoadScript();
        void ExecuteCommand(string Command);

        event EventHandler<InvestEventArgs> OnBank;
        event EventHandler<WithdrawEventArgs> OnWithdraw;
        event EventHandler<InvestEventArgs> OnInvest;
        event EventHandler<TipEventArgs> OnTip;
        event EventHandler<EventArgs> OnResetSeed;
        event EventHandler<PrintEventArgs> OnPrint;
        event EventHandler<RunSimEventArgs> OnRunSim;
        event EventHandler<EventArgs> OnResetStats;
        event EventHandler<ReadEventArgs> OnRead;
        event EventHandler<ReadEventArgs> OnReadAdv;
        event EventHandler<EventArgs> OnAlarm;
        event EventHandler<EventArgs> OnChing;
        event EventHandler<ExportSimEventArgs> OnExportSim;
        event EventHandler<PrintEventArgs> OnScriptError;
        event EventHandler<PrintEventArgs> OnSetCurrency;
        event EventHandler<EventArgs> OnResetProfit;
        event EventHandler<EventArgs> OnResetPartialProfit;
        
        event EventHandler<SetBotSpeedEventArgs> OnSetBotSpeed;
        
        public string FileName { get; set; }
    }

    static class ScriptBet
    {
        /// <summary>The bet a script made, with the numbers the script set as the script wrote them (see <see cref="DoubleDecimal"/>).</summary>
        public static PlaceBet Clean(PlaceBet bet)
        {
            if (bet == null)
                return null;
            foreach (var property in bet.GetType().GetProperties())
            {
                if (property.PropertyType != typeof(decimal) || !property.CanRead || property.GetSetMethod() == null)
                    continue;
                var value = (decimal)property.GetValue(bet);
                decimal clean = DoubleDecimal.Clean(value);
                if (clean != value)
                    property.SetValue(bet, clean);
            }
            return bet;
        }
    }

    // scripts supply the amounts in these, so the setters clean them as well
    public class WithdrawEventArgs : EventArgs
    {
        public string Address { get; set; }
        decimal amount;
        public decimal Amount { get => amount; set => amount = DoubleDecimal.Clean(value); }
    }
    public class InvestEventArgs : EventArgs
    {
        decimal amount;
        public decimal Amount { get => amount; set => amount = DoubleDecimal.Clean(value); }
    }
    public class TipEventArgs : EventArgs
    {
        public string Receiver { get; set; }
        decimal amount;
        public decimal Amount { get => amount; set => amount = DoubleDecimal.Clean(value); }
    }
    public class PrintEventArgs : EventArgs
    {
        public string Message { get; set; }
    }
    public class GameChangedArgs : EventArgs
    {
        public Games Game { get; set; }
    }
    public class RunSimEventArgs : EventArgs
    {
        decimal balance;
        public decimal Balance { get => balance; set => balance = DoubleDecimal.Clean(value); }
        public long Bets { get; set; }
        public bool WriteLog { get; set; }
    }
    public class ReadEventArgs : EventArgs
    {
        public string Prompt { get; set; }
        public int DataType { get; set; }
        public string userinputext { get; set; }
        public string btncanceltext { get; set; }
        public string btnoktext { get; set; }
        public object Result { get; set; }
    }
    public class ExportSimEventArgs : EventArgs
    {
        public string FileName { get; set; }
    }
    public class ResetBuiltInEventArgs : EventArgs
    {
        public PlaceDiceBet NewBet { get; set; }
    }
    public class SetBotSpeedEventArgs : EventArgs
    {
        public SetBotSpeedEventArgs(bool Enabled, decimal BetsPerSecond)
        {
            this.Enabled = Enabled;
            this.BetsPerSecond = DoubleDecimal.Clean(BetsPerSecond);
        }
        public decimal BetsPerSecond { get; set; }
        public bool Enabled { get; set; }
        
    }
}
