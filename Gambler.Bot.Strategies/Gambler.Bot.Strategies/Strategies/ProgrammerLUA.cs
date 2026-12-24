using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Microsoft.Extensions.Logging;
using NLua;
using System;
using System.Text;

namespace Gambler.Bot.Strategies.Strategies
{
    public class ProgrammerLUA : BaseStrategy, IProgrammerMode
    {
        public override string StrategyName { get; protected set; } = "ProgrammerLUA";
        public string FileName { get; set; }
        public bool High { get ; set ; }
        public decimal Amount { get ; set ; }
        public decimal Chance { get ; set ; }
        public decimal StartChance { get ; set ; }
        SiteDetails currentSite = null;
        string currentCurrency = default;
        Lua CurrentRuntime = null;

        public event EventHandler<WithdrawEventArgs> OnWithdraw;
        public event EventHandler<InvestEventArgs> OnInvest;
        public event EventHandler<TipEventArgs> OnTip;
        public event EventHandler<EventArgs> OnResetSeed;
        public event EventHandler<PrintEventArgs> OnPrint;
        public event EventHandler<RunSimEventArgs> OnRunSim;
        public event EventHandler<EventArgs> OnResetStats;
        public event EventHandler<EventArgs> OnResetProfit;
        public event EventHandler<EventArgs> OnResetPartialProfit;
        public event EventHandler<ReadEventArgs> OnRead;
        public event EventHandler<ReadEventArgs> OnReadAdv;
        public event EventHandler<EventArgs> OnAlarm;
        public event EventHandler<EventArgs> OnChing;
        public event EventHandler<EventArgs> OnResetBuiltIn;
        public event EventHandler<ExportSimEventArgs> OnExportSim;
        public event EventHandler<PrintEventArgs> OnScriptError;
        public event EventHandler<PrintEventArgs> OnSetCurrency;
        public event EventHandler<InvestEventArgs> OnBank;
        public event EventHandler<SetBotSpeedEventArgs> OnSetBotSpeed;

        public ProgrammerLUA(ILogger logger) : base(logger)
        {

        }
        public ProgrammerLUA()
        {
            
        }

        public override void SetHigh(bool high)
        {
            High = high;
        }

        protected override PlaceBet NextBet(Bet PreviousBet, bool Win)
        {
            try
            {
                CurrentRuntime["BetDelay"] = BetDelay;
                CurrentRuntime["MaintainBetDelay"] =MaintainBetDelay;
                PlaceBet NextBet = PreviousBet.CreateRetry();

                SetVars(PreviousBet, NextBet, Win);
                
                LuaFunction DoDiceBet = CurrentRuntime["CalculateBet"] as LuaFunction;
                if (DoDiceBet != null )
                {
                    object[] Result = DoDiceBet.Call();
                    NextBet = CurrentRuntime["NextBet"] as PlaceBet;
                    if (NextBet == null)
                        OnScriptError(this, new PrintEventArgs() { Message = "an unknown script error has occured" });
                }
                else
                {
                    
                    DoDiceBet = CurrentRuntime["dobet"] as LuaFunction;
                    if (DoDiceBet != null )
                    {
                       
                        
                        object[] Result = DoDiceBet.Call();
                        string game = (string)CurrentRuntime["game"];
                        if (game != NextBet.Game.ToString())
                            NextBet = ChangeGame(game);
                        string currency = (string)CurrentRuntime["currency"];
                        if (currency != this.currentCurrency)
                            SetCurrency(currency);
                        SetBetParams(NextBet);

                    }
                }
                BetDelay = (int)(double)CurrentRuntime["BetDelay"];
                MaintainBetDelay = (bool)CurrentRuntime["MaintainBetDelay"];
                return ScriptBet.Clean(NextBet);
            }
            //catch (InternalErrorException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message=e.DecoratedMessage });
            //    //throw e;
            //}
            //catch (SyntaxErrorException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //    //throw e;
            //}
            //catch (ScriptRuntimeException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //   // throw e;
            //}
            catch (Exception e)
            {
                OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.ToString() });
               // throw e;
            }
            return null;
        }

        /// <summary>The game's house edge at the site. Config can still be another game's right after ChangeGame.</summary>
        decimal EdgeOf(Games game)
        {
            IGameConfig config = null;
            currentSite?.GameSettings?.TryGetValue(game.ToString(), out config);
            return (config ?? Config)?.Edge ?? 0;
        }

        // what a dobet script bets with, and the values its file gave them, for starting and resetting
        static readonly string[] LegacyBetVariables = { "nextbet", "chance", "bethigh" };
        readonly object[] legacyStart = new object[LegacyBetVariables.Length];

        void SetBetParams(PlaceBet NextBet)
        {
            if (NextBet is PlaceDiceBet dce)
            {
                dce.Chance = DoubleDecimal.FromDouble((double)CurrentRuntime["chance"]);
                dce.Amount = DoubleDecimal.FromDouble((double)CurrentRuntime["nextbet"]);
                dce.High = (bool)CurrentRuntime["bethigh"];

            }
            else if (NextBet is PlaceLimboBet lmb)
            {
                decimal chance = DoubleDecimal.FromDouble((double)CurrentRuntime["chance"]);

                lmb.Payout = (100 - EdgeOf(Games.Limbo)) / (chance <= 0 ? 49.5m : chance);
                lmb.Amount = DoubleDecimal.FromDouble((double)CurrentRuntime["nextbet"]);

            }
            else if (NextBet is PlaceCrashBet crash)
            {
                decimal chance = DoubleDecimal.FromDouble((double)CurrentRuntime["chance"]);

                crash.Payout = (100 - EdgeOf(Games.Crash)) / (chance <= 0 ? 49.5m : chance);
                crash.Amount = DoubleDecimal.FromDouble((double)CurrentRuntime["nextbet"]);
            }
            else if (NextBet is PlaceHiLoBet hilo)
            {
                hilo.Chance = DoubleDecimal.FromDouble((double)CurrentRuntime["chance"]);
                hilo.Amount = DoubleDecimal.FromDouble((double)CurrentRuntime["nextbet"]);
                hilo.High = (bool)CurrentRuntime["bethigh"];
            }
            else if (NextBet is PlaceTwistBet twst)
            {
                twst.Chance = DoubleDecimal.FromDouble((double)CurrentRuntime["chance"]);
                twst.Amount = DoubleDecimal.FromDouble((double)CurrentRuntime["nextbet"]);
                twst.High = (bool)CurrentRuntime["bethigh"];

            }
            else if (NextBet is PlaceRangeDiceBet range)
            {
                range.Amount = DoubleDecimal.FromDouble((double)CurrentRuntime["nextbet"]);
                range.Type = Enum.Parse<RangeDiceType>( (string)CurrentRuntime["rangeType"]);
                range.Min = DoubleDecimal.FromDouble((double)CurrentRuntime["min"]);
                range.Max = DoubleDecimal.FromDouble((double)CurrentRuntime["max"]);
                range.Min2 = DoubleDecimal.FromDouble((double)CurrentRuntime["min2"]);
                range.Max2 = DoubleDecimal.FromDouble((double)CurrentRuntime["max2"]);
            }
        }

        private void SetVars(Bet PreviousBet, PlaceBet nxt, bool win)
        {
            if (PreviousBet != null)
            {
                CurrentRuntime["previousbet"] = PreviousBet.TotalAmount;
                CurrentRuntime["nextbet"] = PreviousBet.TotalAmount;
                CurrentRuntime["win"] = win;
                CurrentRuntime["Win"] = win;
                CurrentRuntime["currentprofit"] = ((decimal)(PreviousBet.Profit * 100000000m)) / 100000000.0m;
                CurrentRuntime["lastBet"] = PreviousBet;
                CurrentRuntime["PreviousBet"] = PreviousBet;
            }
            if (nxt is PlaceDiceBet dce)
            {
                CurrentRuntime["bethigh"] = dce.High;
                CurrentRuntime["chance"] = dce.Chance;
            }
            else if (nxt is PlaceCrashBet crsh)
            {   
                CurrentRuntime["payout"] = crsh.Payout;
                if (crsh.Payout > 0)
                    CurrentRuntime["chance"] = (100 - EdgeOf(Games.Crash)) / crsh.Payout;
            }
            else if (nxt is PlaceHiLoBet hilo)
            {
                CurrentRuntime["bethigh"] = hilo.High;
                CurrentRuntime["chance"] = hilo.Chance;
            }
            else if (nxt is PlaceLimboBet lmb)
            {
                CurrentRuntime["payout"] = lmb.Payout;
                if (lmb.Payout > 0)
                    CurrentRuntime["chance"] = (100 - EdgeOf(Games.Limbo)) / lmb.Payout;
            }
            else if (nxt is PlaceTwistBet tws)
            {
                CurrentRuntime["bethigh"] = tws.High;
                CurrentRuntime["chance"] = tws.Chance;
            }
            else if (nxt is PlaceRangeDiceBet range)
            {
                CurrentRuntime["rangeType"] = range.Type;
                CurrentRuntime["min"] = range.Min;
                CurrentRuntime["max"] = range.Max;
                CurrentRuntime["min2"] = range.Min2;
                CurrentRuntime["max2"] = range.Max2;
            }
            
            CurrentRuntime["Game"] = nxt.Game.ToString();
            CurrentRuntime["game"] = nxt.Game.ToString();
            CurrentRuntime["NextBet"] = nxt;
            CurrentRuntime["BetDelay"] = BetDelay;
            CurrentRuntime["MaintainBetDelay"] =MaintainBetDelay;
        }

        public override void OnError(BotErrorEventArgs ErrorDetails)
        {
            try
            {
                // optional: without it the user's error settings apply
                LuaFunction CallError = CurrentRuntime["OnError"] as LuaFunction;
                CallError?.Call(ErrorDetails);
            }
            catch (Exception e)
            {
                OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.ToString() });
            }
        }

        //public override PlaceCrashBet CalculateNextCrashBet(CrashBet PreviousBet, bool Win)
        //{
        //    PlaceCrashBet NextBet = new PlaceCrashBet();
        //    object[] DoDiceBet = CurrentRuntime.GetFunction("DoCrashBet");
        //    if (DoDiceBet != null)
        //    {
        //        object[] Result = CurrentRuntime.Call(DoDiceBet, PreviousBet, Win, NextBet);
        //    }
        //    return NextBet;
        //}

        //public override PlacePlinkoBet CalculateNextPlinkoBet(PlinkoBet PreviousBet, bool Win)
        //{
        //    PlacePlinkoBet NextBet = new PlacePlinkoBet();
        //    object[] DoDiceBet = CurrentRuntime.GetFunction("DoPlinkoBet");
        //    if (DoDiceBet != null)
        //    {
        //        object[] Result = CurrentRuntime.Call(DoDiceBet, PreviousBet, Win, NextBet);
        //    }
        //    return NextBet;
        //}

        //public override PlaceRouletteBet CalculateNextRouletteBet(RouletteBet PreviousBet, bool Win)
        //{
        //    PlaceRouletteBet NextBet = new PlaceRouletteBet();
        //    object[] DoDiceBet = CurrentRuntime.GetFunction("DoRouletteBet");
        //    if (DoDiceBet != null)
        //    {
        //        object[] Result = CurrentRuntime.Call(DoDiceBet, PreviousBet, Win, NextBet);
        //    }
        //    return NextBet;
        //}
       

        public void CreateRuntime()
        {
            CurrentRuntime = new Lua();
            CurrentRuntime.State.Encoding = Encoding.UTF8;
            //UserData.RegisterAssembly();
            /*UserData.RegisterType<SessionStats>();
            UserData.RegisterType < PlaceDiceBet>();
            UserData.RegisterType < DiceBet>();
            UserData.RegisterType < SiteDetails>();
            UserData.RegisterType < SiteStats>();
            UserData.RegisterType < CrashBet>();
            UserData.RegisterType < PlaceCrashBet>();
            UserData.RegisterType < PlinkoBet>();
            UserData.RegisterType < PlacePlinkoBet>();
            UserData.RegisterType < PlaceRouletteBet>();
            UserData.RegisterType < RouletteBet>();*/
            CurrentRuntime["Withdraw"] = (Action<string,decimal>)Withdraw;
            CurrentRuntime["Bank"] = (Action<decimal>)Bank;
            CurrentRuntime["Invest"] = (Action< decimal>)Invest;
            CurrentRuntime["Tip"] = (Action<string, decimal>)Tip;
            CurrentRuntime["ResetSeed"] = (Action)ResetSeed;
            CurrentRuntime["Print"] = (Action<object>)Print;
            CurrentRuntime["RunSim"] = (Action < decimal, long, bool>)RunSim;
            CurrentRuntime["ResetStats"] = (Action)ResetStats;
            CurrentRuntime["Read"] = (Func<string, int, object>)Read;
            CurrentRuntime["Readadv"] = (Func<string, int,string,string,string, object> )Readadv;
            CurrentRuntime["Alarm"] = (Action)Alarm;
            CurrentRuntime["Ching"] = (Action)Ching;
            CurrentRuntime["ResetBuiltIn"] = (Action)ResetBuiltIn;
            CurrentRuntime["ExportSim"] = (Action<string>)ExportSim;
            CurrentRuntime["Stop"] = (Action)_Stop;
            CurrentRuntime["SetCurrency"] = (Action<string>)SetCurrency;
            CurrentRuntime["ChangeGame"] = (Func< string, PlaceBet>)ChangeGame;
            
            CurrentRuntime["Sleep"] = (Action< int>)Sleep;
            CurrentRuntime["SetBotSpeed"] = (Action<bool, decimal>)SetBotSpeed;

            //legacy support
            CurrentRuntime["withdraw"] = (Action<string, decimal>)Withdraw; ;
            CurrentRuntime["invest"] = (Action<decimal>)Invest; ;
            CurrentRuntime["tip"] = (Action<string, decimal>)Tip; ;
            CurrentRuntime["stop"] = (Action)_Stop; 
            CurrentRuntime["resetseed"] = (Action)ResetSeed; ;
            CurrentRuntime["print"] = (Action<string>)Print; ;
            /*CurrentRuntime["getHistory"] = luagethistory;
            CurrentRuntime["getHistoryByDate"] = luagethistory;
            CurrentRuntime["getHistoryByQuery"] = QueryHistory;*/
            /*CurrentRuntime["runsim"] = runsim;
            CurrentRuntime["martingale"] = LuaMartingale;
            CurrentRuntime["labouchere"] = LuaLabouchere;
            CurrentRuntime["fibonacci"] = LuaFibonacci;
            CurrentRuntime["dalembert"] = LuaDAlember;
            CurrentRuntime["presetlist"] = LuaPreset;*/
            CurrentRuntime["resetstats"] = (Action)ResetStats;

            CurrentRuntime["resetprofit"]  = (Action)ResetProfit;
            CurrentRuntime["resetpartialprofit"] = (Action)ResetPartialProfit;
            /*CurrentRuntime["setvalueint"] = LuaSetValue;
            CurrentRuntime["setvaluestring"] = LuaSetValue;
            CurrentRuntime["setvaluedecimal"] = LuaSetValue;
            CurrentRuntime["setvaluebool"] = LuaSetValue;
            CurrentRuntime["getvalue"] = LuaGetValue;
            CurrentRuntime["loadstrategy"] = LuaLoadStrat;*/
            CurrentRuntime["read"] = (Func<string, int, object>)Read; ;
            CurrentRuntime["readadv"] = (Func<string, int, string, string, string, object>)Readadv; ;
            CurrentRuntime["alarm"] = (Action)Alarm; ;
            CurrentRuntime["ching"] = (Action)Ching; ;
            CurrentRuntime["resetbuiltin"] =(Action)NoAction;
            CurrentRuntime["exportsim"] = (Action<string>)ExportSim;
            CurrentRuntime["vault"] = (Action<decimal>)Bank;
            CurrentRuntime["BetDelay"] = BetDelay;
            CurrentRuntime["MaintainBetDelay"] =MaintainBetDelay;

            CurrentRuntime["previousbet"] = 0m;
            CurrentRuntime["nextbet"] = 0m;
            CurrentRuntime["chance"] = 0m;
            CurrentRuntime["bethigh"] = false;
        }

        private void NoAction()
        {

        }

        public void LoadScript()
        {

            try
            {
                CurrentRuntime["Stats"] = Stats;
                CurrentRuntime["Balance"] = this.Balance;
                CurrentRuntime.DoFile(FileName);
                for (int i = 0; i < LegacyBetVariables.Length; i++)
                    legacyStart[i] = CurrentRuntime[LegacyBetVariables[i]];
            }
            //catch (InternalErrorException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //    //throw e;
            //}
            //catch (SyntaxErrorException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //    //throw e;
            //}
            //catch (ScriptRuntimeException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //    //throw e;
            //}
            catch (Exception e)
            {
                OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.ToString() });
                //throw e;
            }
        }

        public override PlaceBet RunReset(Games Game)
        {
            try
            {
                LuaFunction reset = CurrentRuntime["Reset"] as LuaFunction;
                if (reset != null )
                {
                    PlaceBet NextBet = CreateEmptyPlaceBet(Game);
                    SetVars(null, NextBet, false);
                    object[] Result = reset.Call();
                    // ChangeGame replaces the bet the script started with
                    NextBet = CurrentRuntime["NextBet"] as PlaceBet
                        ?? throw new InvalidOperationException("NextBet is not a bet.");
                    BetDelay = (int)(double)CurrentRuntime["BetDelay"];
                    MaintainBetDelay = (bool)CurrentRuntime["MaintainBetDelay"];
                    return ScriptBet.Clean(NextBet);
                }
                else
                {
                    PlaceBet nextbet = CreateEmptyPlaceBet(Game);
                    if (currentCurrency != (string)CurrentRuntime["currency"])
                    {
                        SetCurrency((string)CurrentRuntime["currency"]);
                    }
                    for (int i = 0; i < LegacyBetVariables.Length; i++)
                        CurrentRuntime[LegacyBetVariables[i]] = legacyStart[i];
                    SetBetParams(nextbet);
                    BetDelay = (int)(double)CurrentRuntime["BetDelay"];
                    MaintainBetDelay = (bool)CurrentRuntime["MaintainBetDelay"];
                    return ScriptBet.Clean(nextbet);
                }
            }
            //catch (InternalErrorException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //    //throw e;
            //}
            //catch (SyntaxErrorException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //    //throw e;
            //}
            //catch (ScriptRuntimeException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //    //throw e;
            //}
            catch (Exception e)
            {
                OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.ToString() });
                //throw e;
            }
            return null;
        }

        public void UpdateSessionStats(SessionStats Stats)
        {
            CurrentRuntime["Stats"] = Stats;
            CurrentRuntime["Balance"] = this.Balance;
            SetLegacyVars();
        }

        public void UpdateSite(SiteDetails Details, string currency)
        {
            currentSite = Details;
            CurrentRuntime["SiteDetails"] = Details;
            CurrentRuntime["site"] = Details;
            CurrentRuntime["currencies"] = Details.Currencies;
            CurrentRuntime["Currency"] = currency;
            CurrentRuntime["currency"] = currency;
            currentCurrency = currency;

        }

        public void UpdateSiteStats(SiteStats Stats)
        {
            CurrentRuntime["SiteStats"] = Stats;
        }

        public void SetSimulation(bool IsSimulation)
        {
            CurrentRuntime["InSimulation"] = IsSimulation;
        }

        void Withdraw(string Address, decimal Amount)
        {
            OnWithdraw?.Invoke(this, new WithdrawEventArgs { Address=Address, Amount=Amount });            
        }

        void Bank(decimal Amount)
        {
            OnBank?.Invoke(this, new InvestEventArgs { Amount = Amount });
        }
        void Invest(decimal Amount)
        {
            OnInvest?.Invoke(this, new InvestEventArgs { Amount=Amount });
        }
        void Tip(string Receiver, decimal Amount)
        {
            OnTip?.Invoke(this, new TipEventArgs { Receiver=Receiver, Amount=Amount });
        }        
        void ResetSeed()
        {
            OnResetSeed?.Invoke(this, new EventArgs());
        }
        void Print(object PrintValue)
        {
            OnPrint?.Invoke(this, new PrintEventArgs { Message = PrintValue?.ToString() });
        }
        void RunSim(decimal Balance, long Bets, bool log)
        {
            OnRunSim?.Invoke(this, new RunSimEventArgs { Balance=Balance, Bets=Bets, WriteLog=log });
        }
        void ResetStats()
        {
            OnResetStats?.Invoke(this, new EventArgs());
        }
        void ResetProfit()
        {
            OnResetProfit?.Invoke(this, new EventArgs());
        }
        void ResetPartialProfit()
        {
            OnResetPartialProfit?.Invoke(this, new EventArgs());
        }
        void _Stop()
        {
            CallStop("Stop function used in programmer mode");
        }
        object Read(string prompt, int DataType)
        {
            ReadEventArgs tmpArgs = new ReadEventArgs { Prompt= prompt, DataType= DataType };
            OnRead?.Invoke(this, tmpArgs);
            return tmpArgs.Result;
        }
        object Readadv(string prompt, int DataType, string userinputext, string btncanceltext, string btnoktext)
        {
            ReadEventArgs tmpArgs = new ReadEventArgs { Prompt = prompt, DataType = DataType, userinputext=userinputext, btncanceltext=btncanceltext, btnoktext=btnoktext };
            OnReadAdv?.Invoke(this, tmpArgs);
            return tmpArgs.Result;
        }
        void Alarm()
        {
            OnAlarm?.Invoke(this, new EventArgs());
        }
        void Ching()
        {
            OnChing?.Invoke(this, new EventArgs());
        }
        void ResetBuiltIn()
        {
            OnResetBuiltIn?.Invoke(this, new EventArgs());
        }
        void ExportSim(string FileName)
        {
            OnExportSim?.Invoke(this, new ExportSimEventArgs { FileName = FileName});
        }

        public void ExecuteCommand(string Command)
        {
            try
            {
                CurrentRuntime.DoString(Command);
            }
            //catch (InternalErrorException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //    //throw e;
            //}
            //catch (SyntaxErrorException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //    //throw e;
            //}
            //catch (ScriptRuntimeException e)
            //{
            //    OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.DecoratedMessage });
            //    //throw e;
            //}
            catch (Exception e)
            {
                OnScriptError?.Invoke(this, new PrintEventArgs { Message = e.ToString() });
                //throw e;
            }
        }
        public void SetCurrency(string newCurrency)
        {               
            OnSetCurrency?.Invoke(this, new PrintEventArgs { Message = newCurrency });
        }
        public PlaceBet ChangeGame(string Game)
        {
            var tmp = CreateEmptyPlaceBet(Enum.Parse<Games>(Game));
            var nextbet = CurrentRuntime["NextBet"] as PlaceBet;
            tmp.Amount = nextbet?.Amount ?? 0;
            CurrentRuntime["NextBet"]=tmp;
            CurrentRuntime["game"] = Game;
            CurrentRuntime["Game"] = Game;
            return tmp;
        }

        void SetLegacyVars()
        {
            try
            {
                
                //Lua.clear();
                CurrentRuntime["balance"] = this.Balance;
                CurrentRuntime["profit"] = this.Stats.Profit;
                CurrentRuntime["currentstreak"] = (this.Stats.WinStreak > 0) ? this.Stats.WinStreak : -this.Stats.LossStreak;
                CurrentRuntime["bets"] = this.Stats.Wins + this.Stats.Losses;
                CurrentRuntime["wins"] = this.Stats.Wins;
                CurrentRuntime["losses"] = this.Stats.Losses;
                CurrentRuntime["wagered"] = Stats.Wagered;
                CurrentRuntime["partialprofit"] = this.Stats.PartialProfit;
                


            }
            catch (Exception e)
            {
                _Logger?.LogError(e.Message, 1);
                _Logger?.LogError(e.StackTrace, 2);
                CallStop("LUA ERROR!!");
                Print("LUA ERROR!!");
                Print(e.Message);
            }
        }

        public void SetBotSpeed(bool Enabled, decimal BetsPerSecond)
        {
            this.OnSetBotSpeed?.Invoke(this, new SetBotSpeedEventArgs(Enabled, BetsPerSecond));
        }
    }
}
