using Gambler.Bot.Classes;
using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Events;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Events;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Core.Sites.Classes;
using Gambler.Bot.Core.SiteClient;
using Gambler.Bot.Storage;
using Gambler.Bot.Engine;
using Gambler.Bot.Engine.Executors;
using Gambler.Bot.Helpers;
using Gambler.Bot.Interfaces;
using Gambler.Bot.Notifications;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.ViewModels;
using Gambler.Bot.Views;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Scripting.Utils;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Policy;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using static Gambler.Bot.Classes.PersonalSettings;
using ErrorEventArgs = Gambler.Bot.Common.Events.ErrorEventArgs;

namespace Gambler.Bot.Classes
{
    public class AutoBet: INotifyPropertyChanged
    {
        #region Internal Variables
        private Task RunningTask;
        // a bet placed by hand that has not come back yet
        private Task ManualBet = Task.CompletedTask;
        // stores that were replaced and are still writing what they had queued
        private Task ClosingStores = Task.CompletedTask;
        // held while queueing to, or replacing, the store, so nothing goes to a store that just closed
        private readonly object StoreGate = new object();
        volatile BettingSession ActiveSession;
        private readonly ILogger _Logger;
        List<Common.Events.ErrorEventArgs> ActiveErrors = new List<ErrorEventArgs>();
        //PwDatabase Passdb = new PwDatabase();
        

        public bool KeepassOpen
        {
            get { return false;// Passdb.IsOpen;
                               }            
        }


        /// <summary>The database settings in use, or null when bets are not stored.</summary>
        public StorageSettings Storage { get; private set; }

        /// <summary>Reads stored bets, or null when bets are not stored.</summary>
        public BetHistory History { get; private set; }

        /// <summary>Where bets and stats are saved. Never blocks betting.</summary>
        public IBetStore BetStore { get; private set; } = NullBetStore.Instance;

        // the details of every site found, for the database's Sites table
        static readonly List<SiteDetails> siteDetails = new List<SiteDetails>();

        string LastCountedBetGuid = null;

        /// <summary>
        /// Indicates that the bot is currently running placing bets
        /// </summary>
        public bool Running { get; private set; }      

        public bool RunningSimulation { get; private set; }
        private long totalRuntime = new long();

        public long TotalRuntime
        {
            get { return totalRuntime ; }
            set { totalRuntime = value; }
        }

        public bool LoggedIn { get; set; }
        public SessionStats Stats 
        { 
            get; 
            set; 
        }

        public ExportBetSettings StoredBetSettings { get; set; } = new ExportBetSettings { BetSettings = new InternalBetSettings() };

        public InternalBetSettings BetSettings 
        { 
            get => StoredBetSettings.BetSettings; 
            set => StoredBetSettings.BetSettings=value; 
        }

        public PersonalSettings PersonalSettings { get; set; } = new PersonalSettings();
        public IEmailProvider EmailProvider { get; set; }
        public Bet MostRecentBet { get; private set; } = null;
        bool stopOnWin;
        /// <summary>Stop at the next win. Can be taken back until then; off again once the bot stops.</summary>
        public bool StopOnWin { get => stopOnWin; set { stopOnWin = value; RaisePropertyChanged(); } }
        bool stopOnLoss;
        /// <summary>Stop at the next loss. Can be taken back until then; off again once the bot stops.</summary>
        public bool StopOnLoss { get => stopOnLoss; set { stopOnLoss = value; RaisePropertyChanged(); } }

        //internal variables
        #endregion

        string VersionStr = "";


        public AutoBet(ILogger logger)
        {
            _Logger = logger;
            _Logger.LogDebug("AutoBet instance creating");
            VersionStr = App.GetVersion();
            Stats = new SessionStats();
            Running = false;
            CurrentGame = Games.Dice;
            Notifier = new NotificationDispatcher(ReportNotificationFailure);
            // SmtpClient has no timeout of its own for sending in the background
            EmailNotifier = new NotificationDispatcher(ReportNotificationFailure, sendTimeout: TimeSpan.FromMinutes(1));
            _Logger.LogDebug("AutoBet instance created");
        }

        

        public static List<SitesList> Sites = new List<SitesList>();
        public SitesList[] CompileSites()
        {
            
            if (Sites?.Count == 0)
            {
                _Logger?.LogInformation("Compiling Sites");
                List<string> Files = new List<string>();

                Sites = new List<SitesList>();
                if (Directory.Exists("Sites"))
                {
                    _Logger?.LogDebug("Sites dir found, searching for files");
                    string Sites = "";
                    foreach (string s in Directory.GetFiles("Sites"))
                    {
                        _Logger?.LogDebug("Sites dir found, searching for files. Found {Description}", s);
                        string outs = File.ReadAllText(s);
                        Sites += outs;
                        Files.Add(outs);
                    }

                    //Compile site fies

                }
                //else
                {
                    _Logger?.LogDebug("Site dir not found, Stepping Through Types");
                    Assembly SiteAss = Assembly.GetAssembly(typeof(BaseSite));
                    Type[] tps = SiteAss.GetTypes();

                    List<string> sites = new List<string>();
                    foreach (Type x in tps)
                    {
                        _Logger?.LogDebug("Stepping Through Types - {Description}", x.Name);
                        if (x.IsSubclassOf(typeof(Gambler.Bot.Core.Sites.BaseSite)))
                        {
                            _Logger?.LogDebug("Found Type - " + x.Name, 6);
                            //sites.Add(x.Name);
                            string[] currenices = new string[] { "btc" };
                            string url = "";
                            Games[] games = new Games[] { Games.Dice };
                            try
                            {
                                _Logger?.LogDebug("Fetching currencies for - {Description}",x.Name);
                                BaseSite SiteInst = Activator.CreateInstance(x, _Logger) as BaseSite;
                                if (!SiteInst.IsEnabled)
                                    continue;
                                sites.Add(SiteInst.SiteName);
                                currenices = (SiteInst).Currencies;
                                games = (Activator.CreateInstance(x, _Logger) as BaseSite).SupportedGames;
                                url = SiteInst.SiteURL;
                                Sites.Add(new SitesList { Name = SiteInst.SiteName, Currencies = currenices, SupportedGames = games, URL = url }.SetType(x));

                                siteDetails.Add(SiteInst.SiteDetails);
                            }
                            catch (Exception e)
                            {
                                _Logger?.LogError(e.ToString());
                            }
                            
                            
                        }
                    }
                }
                _Logger?.LogInformation("Populated Sites");

                RegisterSites();
            }
            return Sites.ToArray();  
        }
        Dictionary<string, Type> strategies;
        public Dictionary<string, Type> Strategies { get => strategies; set { strategies = value; RaisePropertyChanged(); } }
        public Dictionary<string, Type> GetStrats()
        {
            var tmpStrategies = new Dictionary<string, Type>();
            Type[] tps = Assembly.GetAssembly(typeof(BaseStrategy)).GetTypes();
            List<string> sites = new List<string>();

            Type BaseTyope = typeof(Gambler.Bot.Strategies.Strategies.Abstractions.BaseStrategy);
            foreach (Type x in tps)
            { 
                if (x.IsSubclassOf(BaseTyope))
                {
                    tmpStrategies.Add((Activator.CreateInstance(x,_Logger) as BaseStrategy).StrategyName, x);
                }
            }
            Strategies = tmpStrategies;
            return Strategies;
        }

        #region Site Stuff
        private BaseSite baseSite;

        public BaseSite CurrentSite
        {
            get { return baseSite; }
            protected set
            {
                loginWatched = false;
                if (baseSite!=null)
                {
                    baseSite.Action -= BaseSite_Action;
                    baseSite.ChatReceived -= BaseSite_ChatReceived;
                    baseSite.Error -= BaseSite_Error;
                    baseSite.LoginFinished -= BaseSite_LoginFinished;
                    baseSite.Notify -= BaseSite_Notify;
                    baseSite.RegisterFinished -= BaseSite_RegisterFinished;
                    baseSite.StatsUpdated -= BaseSite_StatsUpdated;
                    baseSite.SeedReset -= BaseSite_SeedReset;
                    baseSite.OnWithdrawalFinished -= BaseSite_OnWithdrawalFinished;
                    baseSite.OnTipFinished -= BaseSite_OnTipFinished;
                    baseSite.OnInvestFinished -= BaseSite_OnInvestFinished;
                    baseSite.OnBankFinished -= BaseSite_OnBankFinished;
                    baseSite.OnBrowserBypassRequired = null;
                    baseSite.OnCFCaptchaBypass = null;
                    baseSite.OnCodeRequired = null;
                    baseSite.ExecJS = null;
                    baseSite.Disconnect();                    
                }
                baseSite = value;
                if (baseSite != null)
                {
                    baseSite.Action += BaseSite_Action;
                    baseSite.ChatReceived += BaseSite_ChatReceived;
                    baseSite.Error += BaseSite_Error;
                    baseSite.LoginFinished += BaseSite_LoginFinished;
                    baseSite.Notify += BaseSite_Notify;
                    baseSite.RegisterFinished += BaseSite_RegisterFinished;
                    baseSite.StatsUpdated += BaseSite_StatsUpdated;
                    baseSite.SeedReset += BaseSite_SeedReset;
                    baseSite.OnWithdrawalFinished += BaseSite_OnWithdrawalFinished;
                    baseSite.OnTipFinished += BaseSite_OnTipFinished;
                    baseSite.OnInvestFinished += BaseSite_OnInvestFinished;
                    baseSite.OnBankFinished += BaseSite_OnBankFinished;
                    BetVerifier = new LiveBetVerifier(baseSite, SaveSeed, message => OnSiteNotify?.Invoke(this, new GenericEventArgs { Message = message }));
                    baseSite.ExecJS = BaseSite_ExecJS;
                    baseSite.OnBrowserBypassRequired = BaseSite_OnBrowserBypassRequired;
                    baseSite.OnCFCaptchaBypass = OnCFCaptchaBypass;
                    baseSite.OnCodeRequired = BaseSite_OnCodeRequired;
                    if (SiteClientFactory != null)
                        baseSite.SiteClientFactory = SiteClientFactory;
                    int tmpcurrency = baseSite.Currencies.FindIndex(x=>x.ToLower() == CurrentCurrency.ToLower());
                    if (tmpcurrency < 0)
                    {
                        CurrentCurrency = baseSite.Currencies.First();
                    }
                    else
                    {
                        CurrentCurrency = baseSite.Currencies[tmpcurrency];
                    }
                    if (!new List<Games>(baseSite.SupportedGames).Contains(CurrentGame))
                    {
                        CurrentGame = baseSite.SupportedGames[0];
                    }
                    if (Strategy != null)
                    {
                        Strategy.Config = CurrentSite?.GetGameSettings(CurrentGame);

                    }
                }
                if (Strategy is IProgrammerMode prog)
                {
                    prog.UpdateSite(baseSite.SiteDetails, baseSite.CurrentCurrency);//CopyHelper.CreateCopy<SiteDetails>(baseSite.SiteDetails));
                }
                this.RaisePropertyChanged(nameof(SupportsBrowserLogin));
                this.RaisePropertyChanged(nameof(SupportsNormalLogin));
            }
        }

        
        private async Task BaseSite_OnCFCaptchaBypass( string e)
        {
            await OnCFCaptchaBypass?.Invoke(e);
        }
        private async Task<BrowserConfig> BaseSite_OnBrowserBypassRequired(BypassRequiredArgs e)
        {
            return await onBrowserBypassRequired?.Invoke(e);
        }
        private async Task<string?> BaseSite_OnCodeRequired(string prompt)
        {
            return OnCodeRequired == null ? null : await OnCodeRequired(prompt);
        }
        private async Task<string> BaseSite_ExecJS(string e)
        {
            return await ExecJS?.Invoke(e);
        }

        private Games currentGame;

        public Games CurrentGame
        {
            get { return currentGame; }
            set { currentGame = value; OnGameChanged?.Invoke(this, new EventArgs()); this.RaisePropertyChanged(); if (this.Strategy!=null)this.Strategy.Config = CurrentSite?.GetGameSettings(CurrentGame); }
        }


        public event EventHandler<StatsUpdatedEventArgs > OnSiteStatsUpdated;
        public event EventHandler OnSessionStatsUpdated;
        public event EventHandler<GenericEventArgs> OnSiteAction;
        public event EventHandler<GenericEventArgs> OnSiteChat;
        public event EventHandler<BetFinisedEventArgs> OnSiteBetFinished;
        public event EventHandler<ErrorEventArgs> OnSiteError;
        public event EventHandler<LoginFinishedEventArgs> OnSiteLoginFinished;
        public event EventHandler<GenericEventArgs> OnSiteNotify;
        public event EventHandler<GenericEventArgs> OnSiteRegisterFinished;
        public event EventHandler OnGameChanged;
        public event EventHandler OnStrategyChanged;
        public event EventHandler<NotificationEventArgs> OnNotification;
        public event EventHandler<GetConstringPWEventArgs> NeedKeepassPassword;
        public event EventHandler OnStarted;
        public event EventHandler<GenericEventArgs> OnStopped;
        /// <summary>A withdrawal, tip, investment or deposit in the bank succeeded or failed.</summary>
        public event EventHandler<GenericEventArgs> OnTransferFinished;
        private Func<BypassRequiredArgs, Task<BrowserConfig>> onBrowserBypassRequired;
        public Func<BypassRequiredArgs, Task<BrowserConfig>> OnBrowserBypassRequired 
        { 
            get=>onBrowserBypassRequired;
            set 
            { 
                onBrowserBypassRequired = value;
                if (this.CurrentSite != null)
                {
                    this.CurrentSite.OnBrowserBypassRequired = onBrowserBypassRequired;
                }
            }
        }
        public  Func<string,Task> OnCFCaptchaBypass;

        /// <summary>Asks the user for a 2FA or emailed code a site needs. Returns null if they cancel.</summary>
        public Func<string, Task<string?>>? OnCodeRequired;

        /// <summary>
        /// Executes a script in the instance's built-in browser and returns the result.
        /// Assigned by the host (e.g. InstanceViewModel wires it to its SiteBrowser) so
        /// sites that fall back to <see cref="BaseSite.ExecJS"/> work in browser mode.
        /// </summary>
        public Func<string, Task<string?>> ExecJS;

        private ISiteClientFactory siteClientFactory;

        /// <summary>
        /// The transport factory to use for the bot's site when <see cref="UseBrowserTransport"/>
        /// is enabled (e.g. a browser-backed <see cref="ISiteClientFactory"/>). When null, the
        /// direct <see cref="HttpClientSiteClientFactory"/> is always used.
        /// </summary>
        public ISiteClientFactory SiteClientFactory
        {
            get { return siteClientFactory; }
            set
            {
                siteClientFactory = value;
                if (CurrentSite != null)
                {
                    CurrentSite.SiteClientFactory = value;
                }
            }
        }

        private bool useBrowserTransport;

        /// <summary>
        /// When true, logins route the site's HTTP/WebSocket traffic through the host-provided
        /// <see cref="SiteClientFactory"/> (built-in browser); otherwise the direct
        /// <see cref="HttpClientSiteClientFactory"/> is used.
        /// </summary>
        public bool UseBrowserTransport
        {
            get { return useBrowserTransport; }
            set { useBrowserTransport = value; this.RaisePropertyChanged(); }
        }

        /// <summary>Applies the selected transport to <see cref="CurrentSite"/> before a login.</summary>
        private void ApplySiteClientFactory()
        {
            if (CurrentSite == null)
                return;
            CurrentSite.SiteClientFactory =
                (UseBrowserTransport && SiteClientFactory != null) ? SiteClientFactory : new HttpClientSiteClientFactory();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void BaseSite_StatsUpdated(object sender, StatsUpdatedEventArgs e)
        {
            OnSiteStatsUpdated?.Invoke(sender, e);
            if (Strategy is IProgrammerMode)
            {
                (Strategy as IProgrammerMode).UpdateSiteStats(CopyHelper.CreateCopy<SiteStats>(e.NewStats));
            }
        }

        private void BaseSite_OnWithdrawalFinished(object sender, GenericEventArgs e) => TransferFinished("Withdrawal", e);
        private void BaseSite_OnTipFinished(object sender, GenericEventArgs e) => TransferFinished("Tip", e);
        private void BaseSite_OnInvestFinished(object sender, GenericEventArgs e) => TransferFinished("Investment", e);
        private void BaseSite_OnBankFinished(object sender, GenericEventArgs e) => TransferFinished("Transfer to the bank", e);

        void TransferFinished(string what, GenericEventArgs e)
        {
            string message = $"{what} {(e.Success ? "finished" : "failed")}.";
            if (!string.IsNullOrWhiteSpace(e.Message))
                message += " " + e.Message;
            OnTransferFinished?.Invoke(this, new GenericEventArgs { Success = e.Success, Message = message });
        }

        /// <summary>Checks the current site's bets against their seeds.</summary>
        LiveBetVerifier BetVerifier;

        private void BaseSite_SeedReset(object sender, SeedDetails seed)
        {
            LiveBetVerifier verifier = BetVerifier;
            // in the background: betting must not wait for it
            Task.Run(async () =>
            {
                try
                {
                    await verifier.SeedResetAsync(seed);
                }
                catch (Exception e)
                {
                    _Logger?.LogError(e, "Checking bets against their seeds failed");
                }
            });
        }

        void SaveSeed(SeedDetails seed)
        {
            try
            {
                History?.SaveSeed(seed);
            }
            catch (Exception e)
            {
                _Logger?.LogError(e, "Saving a server seed failed");
            }
        }

        private void BaseSite_RegisterFinished(object sender, GenericEventArgs e)
        {
            OnSiteRegisterFinished?.Invoke(sender, e);
        }

        private void BaseSite_Notify(object sender, GenericEventArgs e)
        {
            OnSiteNotify?.Invoke(sender, e);
        }

        private void BaseSite_LoginFinished(object sender, LoginFinishedEventArgs e)
        {
            LoggedIn = e.Success;
            if (e.Success)
                loginWatched = true;
            else
                LoginLost();
            OnSiteLoginFinished?.Invoke(sender, e);
        }
        /// <summary>
        /// How the live bot handles errors: the strategy's own error handling first, then the
        /// user's per-error settings, with the user's retry limits for failed bets.
        /// </summary>
        ErrorPolicy CreateErrorPolicy() => new ErrorPolicy(type => PersonalSettings.GetErrorSetting(type)?.Action)
        {
            MaxRetries = PersonalSettings.RetryAttempts,
            RetryDelay = TimeSpan.FromSeconds(Math.Max(1, PersonalSettings.RetryDelay)),
        };

        private void BaseSite_Error(object sender, ErrorEventArgs ea)
        {
            // a failed bet is handled by the betting session when the bet comes back; errors from
            // site actions (withdraw, tip, seed reset, ...) can stop the bot or reset the strategy
            if (Running && Strategy != null && !ErrorPolicy.IsBettingError(ea.Type))
            {
                lock (ActiveErrors)
                    ActiveErrors.Add(ea);
                try
                {
                    switch (CreateErrorPolicy().ResolveSiteActionError(Strategy, new BetFailure(ea.Type, ea.Message)))
                    {
                        case ErrorActions.Stop:
                            StopStrategy(Loc.Text("Stop.Error", ea.Type));
                            break;
                        case ErrorActions.Reset:
                            ActiveSession?.RequestReset();
                            break;
                        case ErrorActions.Resume:
                            // carry on betting: the error is reported below and nothing else changes
                            break;
                    }
                }
                finally
                {
                    lock (ActiveErrors)
                        ActiveErrors.Remove(ea);
                }
            }
            OnSiteError?.Invoke(sender, new BotErrorEventArgs(ea));
            if (PersonalSettings.NotifyOnError)
                Notify("error", limited: true, "Error", () => $"{ea.Type}: {ea.Message}");
        }

        /// <summary>
        /// The pipeline context for the live bot: the current site, strategy, settings and stats,
        /// with bets counted through <see cref="CountBet"/> so none is counted twice.
        /// </summary>
        BettingContext CreateBettingContext()
        {
            return new BettingContext(new LiveSiteExecutor(CurrentSite, () => { lock (ActiveErrors) return ActiveErrors.Count > 0; }), Strategy, BetSettings, Stats, CurrentGame)
            {
                StopOnWin = StopOnWin,
                StopOnLoss = StopOnLoss,
                CountBet = (bet, win) => CountBet(bet),
                NotificationTriggers = PersonalSettings.Notifications,
                OnNotification = RaiseNotification,
            };
        }

        // runs on the betting thread for every notification trigger that fires, so nothing here may wait
        Task RaiseNotification(Trigger trigger)
        {
            switch (trigger.Action)
            {
                case TriggerAction.Alarm:
                case TriggerAction.Chime:
                case TriggerAction.Popup:
                    OnNotification?.Invoke(this, new NotificationEventArgs { NotificationTrigger = trigger });
                    break;
                case TriggerAction.Email:
                    EmailNotifier.Send(trigger.ToString(), limited: true, () => ("Gambler.Bot - " + trigger,
                        $"Gambler.Bot has triggered a notification\n\nTrigger: {trigger}\n\n{trigger.PrintResults(CurrentSite.Stats, Stats)}"));
                    break;
                case TriggerAction.Notify:
                    if (Notifier.HasProviders)
                        Notify(trigger.ToString(), limited: true, "Trigger", () => $"{trigger}\n{trigger.PrintResults(CurrentSite.Stats, Stats)}");
                    else if (!warnedNoServices)
                    {
                        warnedNoServices = true;
                        OnSiteNotify?.Invoke(this, new GenericEventArgs { Message = "A trigger asked for a notification, but no notification service is enabled in the settings." });
                    }
                    break;
            }
            return Task.CompletedTask;
        }

        #region Notifications outside the bot

        /// <summary>Sends to the notification services in the settings.</summary>
        readonly NotificationDispatcher Notifier;
        /// <summary>Sends the emails that triggers ask for.</summary>
        readonly NotificationDispatcher EmailNotifier;
        static readonly System.Net.Http.HttpClient NotificationHttp = HttpNotificationProvider.CreateClient();
        bool warnedNoServices;
        // true from a successful login until it is lost, or the user logs out or in again
        volatile bool loginWatched;

        void Notify(string about, bool limited, string what, Func<string> message)
            => Notifier.Send(about, limited, () => ($"Gambler.Bot - {SiteName}: {what}", message()));

        /// <summary>Tells the user, once, that the site ended the login. Does nothing if the user did.</summary>
        void LoginLost()
        {
            if (!loginWatched)
                return;
            loginWatched = false;
            if (PersonalSettings.NotifyOnLoginLost)
                Notify("login", limited: false, "Login lost", () => $"The bot is no longer logged in to {SiteName}.");
        }

        void ReportNotificationFailure(NotificationFailure failure)
        {
            _Logger?.LogWarning("{Provider} notification failed: {Message}", failure.Provider, failure.Message);
            if (!failure.Repeated)
                OnSiteNotify?.Invoke(this, new GenericEventArgs { Message = $"{failure.Provider} notification failed: {failure.Message}" });
        }

        /// <summary>Starts using the notification services and email settings in the personal settings.</summary>
        void LoadNotificationServices(string settingsFolder)
        {
            warnedNoServices = false;
            Notifier.MinInterval = EmailNotifier.MinInterval = TimeSpan.FromSeconds(Math.Max(10, PersonalSettings.NotificationInterval));
            EmailNotifier.SetProviders(EmailProvider == null ? Array.Empty<INotificationProvider>() : new[] { new EmailNotificationProvider(EmailProvider) });
            Notifier.SetProviders(NotificationServices.CreateEnabled(PersonalSettings.NotificationServices, SecretProtector.Create(settingsFolder), NotificationHttp, problem =>
            {
                _Logger?.LogWarning("{Problem}", problem);
                OnSiteNotify?.Invoke(this, new GenericEventArgs { Message = problem });
            }));
        }

        /// <summary>Gives notifications that are still queued, such as that betting stopped, a moment to be sent.</summary>
        public Task CloseNotificationsAsync(TimeSpan limit) => Task.WhenAll(Notifier.CloseAsync(limit), EmailNotifier.CloseAsync(limit));

        #endregion

        private void BaseSite_ChatReceived(object sender, GenericEventArgs e)
        {
            OnSiteChat?.Invoke(sender, e);
        }

        private void BaseSite_Action(object sender, GenericEventArgs e)
        {
            OnSiteAction?.Invoke(sender, e);
        }

        public async Task<bool> Login(string url, LoginParamValue[] LoginParams)
        {
            if (CurrentSite==null)
            {
                throw new Exception("Cannot login without a site. Assign a value to CurrentSite, then log in.");
            }
            ApplySiteClientFactory();
            loginWatched = false;
            LoggedIn = await CurrentSite.LogIn(url,LoginParams);
            return LoggedIn;
        }
        public async Task<bool> BrowserLogin(string url)
        {
            if (CurrentSite == null)
            {
                throw new Exception("Cannot login without a site. Assign a value to CurrentSite, then log in.");
            }
            ApplySiteClientFactory();
            loginWatched = false;
            LoggedIn = await CurrentSite.BrowserLogin(url);
            return LoggedIn;
        }


        //Site Stuff
        #endregion

        private BaseStrategy strategy;

        public BaseStrategy Strategy
        {
            get { return strategy; }
            set
            {
                if (strategy != null)
                {
                    strategy.NeedBalance -= Strategy_NeedBalance;
                    strategy.Stop -= Strategy_Stop;
                    strategy.OnNeedStats -= Strategy_OnNeedStats;
                    if (strategy is IProgrammerMode progs)
                    {
                        progs.OnInvest -= Autobet_OnInvest;
                        progs.OnResetSeed -= Autobet_OnResetSeed;
                        progs.OnResetStats -= Autobet_OnResetStats;
                        progs.OnTip -= Autobet_OnTip;
                        progs.OnWithdraw -= Autobet_OnWithdraw;
                        progs.OnScriptError -= Autobet_OnScriptError;
                        progs.OnSetCurrency -= Autobet_OnSetCurrency;
                        progs.OnBank -= Prog_OnBank;
                        progs.OnResetProfit -= Prog_OnResetProfit;
                        progs.OnResetPartialProfit -= Prog_OnResetPartialProfit;
                        progs.OnSetBotSpeed -= ProgsOnOnSetBotSpeed;
                    }
                }
                strategy = value;
                IdentifyScript((value as IProgrammerMode)?.FileName);
                if (strategy != null)
                {
                    Strategy.Config = CurrentSite?.GetGameSettings(CurrentGame);
                    strategy.NeedBalance += Strategy_NeedBalance;
                    strategy.Stop += Strategy_Stop;
                    strategy.OnNeedStats += Strategy_OnNeedStats;
                    if (strategy is IProgrammerMode prog)
                    {
                        prog.CreateRuntime();
                        if (CurrentSite != null)
                        {
                            prog.UpdateSite(CurrentSite.SiteDetails, baseSite.CurrentCurrency);
                            prog.UpdateSessionStats(CopyHelper.CreateCopy<SessionStats>(Stats));
                            prog.UpdateSiteStats(CopyHelper.CreateCopy<SiteStats>(CurrentSite.Stats));
                        }
                        prog.OnInvest += Autobet_OnInvest;
                        prog.OnResetSeed += Autobet_OnResetSeed;
                        prog.OnResetStats += Autobet_OnResetStats;
                        prog.OnResetProfit += Prog_OnResetProfit;
                        prog.OnResetPartialProfit += Prog_OnResetPartialProfit;

                        prog.OnTip += Autobet_OnTip;
                        prog.OnWithdraw += Autobet_OnWithdraw;
                        prog.OnScriptError += Autobet_OnScriptError;
                        prog.OnSetCurrency += Autobet_OnSetCurrency;
                        prog.OnBank += Prog_OnBank;
                        prog.OnSetBotSpeed += ProgsOnOnSetBotSpeed;
                    }
                }
                StoredBetSettings.SetStrategy(value);
                OnStrategyChanged?.Invoke(this, new EventArgs());
                
            }
        }

        private void ProgsOnOnSetBotSpeed(object? sender, SetBotSpeedEventArgs e)
        {
            this.BetSettings.EnableBotSpeed = e.Enabled;
            this.BetSettings.BotSpeed = e.BetsPerSecond;
        }

        private void Prog_OnResetPartialProfit(object? sender, EventArgs e)
        {
            
            Stats.PartialProfit = 0;
            
        }

        private void Prog_OnResetProfit(object? sender, EventArgs e)
        {
            Stats.Profit = 0;
            Stats.PartialProfit = 0;
            Stats.ProfitSinceLastReset = 0;
            Stats.StreakProfitSinceLastReset = 0;
            Stats.StreakLossSinceLastReset = 0;
            this.RaisePropertyChanged(nameof(Stats));
        }

        public string SiteName { get => CurrentSite?.SiteName; }
        public SiteStats SiteStats { get => CurrentSite?.Stats; }
        public string[] Currencies { get => CurrentSite?.Currencies; }
        public string CurrentCurrency 
        { 
            get => CurrentSite?.CurrentCurrency;  
            set 
            { 
                if (CurrentSite != null)
                    CurrentSite.CurrentCurrency = value;
                this.RaisePropertyChanged(nameof(CurrentCurrency));
            } 
        }

       
        public Games[] SiteGames { get => CurrentSite?.SupportedGames; }
        public bool SupportsBrowserLogin { get => CurrentSite?.SupportsBrowserLogin??false; }
        public bool SupportsNormalLogin { get => CurrentSite?.SupportsNormalLogin ?? true; }
        private void Autobet_OnSetCurrency(object sender, PrintEventArgs e)
        {
            if (CurrentSite != null)
            {
                if (ScriptCurrency.IsOffered(this.CurrentSite.Currencies, e.Message))
                {
                    CurrentCurrency = e.Message;
                    
                }
            }
        }

        private void Autobet_OnScriptError(object sender, PrintEventArgs e)
        {
            StopStrategy(Loc.Text("Stop.ProgrammerError"));
        }

        /// <summary>The script that was loaded last, if it is from the script library. Not the strategy's file: that can change while the script runs.</summary>
        ScriptLibrary.DownloadedScript libraryScript;
        bool scriptOriginUnknown;
        bool toldMoneyIsBlocked;

        void IdentifyScript(string file)
        {
            libraryScript = null;
            scriptOriginUnknown = false;
            toldMoneyIsBlocked = false;
            try
            {
                libraryScript = ViewModels.Common.ScriptLibraryViewModel.Downloaded.Identify(file);
            }
            catch (Exception e)
            {
                _Logger?.LogError(e, "Could not tell whether the script is from the library");
                scriptOriginUnknown = true;
            }
        }

        /// <summary>Scripts from the library are written by others, and only withdraw or tip when the user allowed it for that script.</summary>
        bool ScriptMayMoveMoney()
        {
            bool allowed = false;
            try
            {
                allowed = !scriptOriginUnknown && (libraryScript == null || ViewModels.Common.ScriptLibraryViewModel.Downloaded.MayMoveMoney(libraryScript));
            }
            catch (Exception e)
            {
                _Logger?.LogError(e, "Could not tell whether the script may withdraw and tip");
            }
            // once: a script can try it on every bet
            if (!allowed && !toldMoneyIsBlocked)
            {
                toldMoneyIsBlocked = true;
                OnSiteNotify?.Invoke(this, new GenericEventArgs { Message = libraryScript == null
                    ? "A withdrawal or tip by the script was blocked: the list of scripts from the script library cannot be read. See the log."
                    : $"A withdrawal or tip by the script \"{libraryScript.Name}\" was blocked, because it is from the script library. You can allow it above the script in programmer mode." });
            }
            return allowed;
        }

        private void Autobet_OnWithdraw(object sender, WithdrawEventArgs e)
        {
            if (CurrentSite.AutoWithdraw && ScriptMayMoveMoney())
                CurrentSite.Withdraw(e.Address, e.Amount);
        }

        private void Autobet_OnTip(object sender, TipEventArgs e)
        {
            if (CurrentSite.CanTip && ScriptMayMoveMoney())
                CurrentSite.SendTip(e.Receiver, e.Amount);
        }

        private void Autobet_OnStop(object sender, EventArgs e)
        {
            StopStrategy(Loc.Text("Stop.ProgrammerStop"));
        }

        private void Autobet_OnResetStats(object sender, EventArgs e)
        {
            ResetStats();
        }
        

        private void Autobet_OnResetSeed(object sender, EventArgs e)
        {
            if (CurrentSite.CanChangeSeed)
                CurrentSite.ResetSeed(CurrentSite.GenerateNewClientSeed().ToString());
        }

        private void Autobet_OnResetBuiltIn(object sender, EventArgs e)
        {
            Strategy.RunReset(CurrentGame);
        }
        private void Prog_OnBank(object? sender, InvestEventArgs e)
        {
            if (CurrentSite.AutoBank)
                CurrentSite.Bank(e.Amount);
        }
        private void Autobet_OnInvest(object sender, InvestEventArgs e)
        {
            if (CurrentSite.AutoInvest)
                CurrentSite.Invest(e.Amount);
        }

        private SessionStats Strategy_OnNeedStats(object sender, EventArgs e)
        {
            return CopyHelper.CreateCopy<SessionStats>(Stats);
        }

        private void Strategy_Stop(object sender, StopEventArgs e)
        {
            StopStrategy(e.Reason);
        }

        private decimal Strategy_NeedBalance()
        {
            if (CurrentSite == null)
                return 0;
            else if (CurrentSite.Stats == null)
                return 0;
            else
                return CurrentSite.Stats.Balance;
        }
       
        public void Start() => StartSession(resume: false);

        /// <summary>Carries on from the most recent bet instead of starting the strategy afresh.</summary>
        public void Resume() => StartSession(resume: true);

        void StartSession(bool resume)
        {
            if (Running)
                throw new Exception("Cannot start bot while it's running");
            if (RunningSimulation)
                throw new Exception("Cannot start bot while it's running a simulation");

            StopOnWin = false;
            StopOnLoss = false;
            CurrentSite.ActiveActions.Clear();
            lock (ActiveErrors)
                ActiveErrors.Clear();
            if (Stats == null)
                Stats = new SessionStats();
            Running = true;

            var session = new BettingSession(CreateBettingContext(), new BettingSessionOptions
            {
                ApplyBetDelays = true,
                ErrorPolicy = CreateErrorPolicy(),
            });
            session.BetPlaced += Session_BetPlaced;
            session.BetFailed += Session_BetFailed;
            ActiveSession = session;
            Bet resumeFrom = resume ? MostRecentBet : null;
            RunningTask = Task.Run(() => RunSession(session, resumeFrom));
        }

        async Task RunSession(BettingSession session, Bet resumeFrom)
        {
            string reason;
            try
            {
                if (Strategy is IProgrammerMode prog)
                {
                    prog.SetSimulation(false);
                    IdentifyScript(prog.FileName);
                    prog.LoadScript();
                }
                Stats.StartTime = DateTime.Now;
                Stats.IsRunning = true;
                OnStarted?.Invoke(this, EventArgs.Empty);

                SessionResult result = await session.RunAsync(0, CancellationToken.None, resumeFrom);
                reason = result.Message ?? "Stopped";
            }
            catch (Exception e)
            {
                _Logger?.LogError(e.ToString());
                reason = $"Betting stopped: {e.Message}";
            }
            finally
            {
                session.BetPlaced -= Session_BetPlaced;
                session.BetFailed -= Session_BetFailed;
                ActiveSession = null;
            }
            // the session processes every bet it places; this only matters if processing threw
            CountMostRecentBet();
            FinishRun(reason);
        }

        void Session_BetPlaced(object sender, BetPlacedEventArgs e)
        {
            // pick up anything the user changed while the bot runs
            BettingContext context = ((BettingSession)sender).Context;
            context.Stats = Stats;
            context.BetSettings = BetSettings;
            context.StopOnWin = StopOnWin;
            context.StopOnLoss = StopOnLoss;
            RecordBet(e.Bet);
        }

        void Session_BetFailed(object sender, BetFailedEventArgs e)
        {
            _Logger?.LogWarning("Bet failed ({Type}: {Message}), attempt {Retry}: {Action}", e.Failure.Type, e.Failure.Message, e.Retry, e.Action);
        }

        /// <summary>
        /// Counts the most recent bet into the session stats exactly once (guarded by bet GUID)
        /// and raises <see cref="OnSessionStatsUpdated"/>. Returns true if a bet was counted.
        /// </summary>
        bool CountMostRecentBet() => CountBet(MostRecentBet);

        bool CountBet(Bet bet, bool trackBettingSpeed = true)
        {
            if (bet == null || Stats == null)
                return false;
            if (bet.Guid == LastCountedBetGuid)
                return false;
            LastCountedBetGuid = bet.Guid;
            lock (StoreGate)
                Stats.UpdateStats(bet, bet.IsWin, trackBettingSpeed,
                    BettingPipeline.OppositeWins(bet, CurrentSite?.SiteDetails),
                    BettingPipeline.ChanceToWin(bet, CurrentSite?.SiteDetails));
            OnSessionStatsUpdated?.Invoke(this, EventArgs.Empty);
            return true;
        }

        /// <summary>
        /// Persists the current session stats to the database.
        /// </summary>
        void SaveStats()
        {
            lock (StoreGate)
            {
                if (Stats != null)
                    BetStore.Save(Stats);
            }
        }

        /// <summary>
        /// Stops the bot. While a session runs it finishes the bet in flight first; the bot reports
        /// that it stopped (<see cref="OnStopped"/>) once it has.
        /// </summary>
        public void StopStrategy(string Reason)
        {
            BettingSession session = ActiveSession;
            if (session != null)
            {
                session.RequestStop(Reason);
                return;
            }
            FinishRun(Reason);
        }

        void FinishRun(string Reason)
        {
            bool wasrunning = Running;
            try
            {
                Running = false;
                StopOnWin = false;
                StopOnLoss = false;
                if (Stats != null)
                {
                    Stats.EndTime = DateTime.Now;
                    Stats.IsRunning = false;
                    //only account for the run once, so repeated stops (double clicks) don't double count
                    if (wasrunning)
                    {
                        Stats.RunningTime += (long)(Stats.EndTime - Stats.StartTime).TotalMilliseconds;
                        SaveStats();
                    }
                }
            }
            catch (Exception ex)
            {
                _Logger.LogError(ex.ToString());
            }
            //TotalRuntime +=Stats.EndTime - Stats.StartTime;
            _Logger?.LogInformation(Reason);
            if (wasrunning)
            {
                // some sites only show a lost login by no longer being logged in
                if (CurrentSite?.LoggedIn == false)
                    LoginLost();
                if (PersonalSettings.NotifyOnStop)
                    Notify("stopped", limited: false, "Betting stopped", () => $"{Reason}\nBets: {Stats?.Bets}\nProfit: {Stats?.Profit:0.########} {CurrentCurrency}");
            }
            OnStopped?.Invoke(this, new GenericEventArgs { Message = Reason });
        }

        public void ResetStats()
        {
            if (Running)
            {
                Stats.EndTime = DateTime.Now;
                Stats.RunningTime += (long)(Stats.EndTime - Stats.StartTime).TotalMilliseconds;
            }
            TotalRuntime += Stats.RunningTime;
            SaveStats();

            Stats = new SessionStats { IsRunning = Running };
        }

        /// <summary>Places a single bet by hand. Ignored while the bot is betting.</summary>
        public async Task<Bet> PlaceBet(PlaceBet bet)
        {
            if (bet == null)
                throw new ArgumentNullException(nameof(bet));
            if (Running)
            {
                _Logger?.LogWarning("Manual bet ignored: the bot is betting.");
                return null;
            }
            Task<Bet> placing = PlaceManualBet(bet);
            ManualBet = placing;
            return await placing;
        }

        async Task<Bet> PlaceManualBet(PlaceBet bet)
        {
            bet.GUID = Guid.NewGuid().ToString();
            Bet result = await CurrentSite.PlaceBet(bet);
            if (result == null)
            {
                _Logger?.LogWarning("The site did not accept the bet.");
                return null;
            }
            // part of the session like any other bet, but the time between them says nothing about the bot's speed
            CountBet(result, trackBettingSpeed: false);
            RecordBet(result);
            return result;
        }

        /// <summary>Saves a placed bet, makes it the most recent bet and tells the UI.</summary>
        void RecordBet(Bet bet)
        {
            // queued: the store writes in the background, so the database never holds up betting
            lock (StoreGate)
                BetStore.Save(bet);
            BetVerifier?.Add(bet);
            MostRecentBet = bet;
            OnSiteBetFinished?.Invoke(CurrentSite, new BetFinisedEventArgs(bet));
        }

        public class ExportBetSettings
        {
            public string Strategy { get; set; }
            public InternalBetSettings BetSettings { get; set; }
            public DAlembert dAlembert { get; set; }
            public Fibonacci Fibonacci { get; set; }
            public Labouchere Labouchere { get; set; }
            public PresetList PresetList { get; set; }
            public ChainReaction ChainReaction { get; set; }
            public Martingale Martingale { get; set; }
            public ProgrammerCS ProgrammerCS { get; set; }
            public ProgrammerJS ProgrammerJS { get; set; }
            public ProgrammerLUA ProgrammerLUA { get; set; }
            public ProgrammerPython ProgrammerPython { get; set; }
            //public Strategies.Dice.Programmer Programmer { get; set; }
            public BaseStrategy GetStrat()
            {
                switch (Strategy)
                {
                    case "DAlembert": return dAlembert; 
                    case "PresetList": return PresetList; 
                    case "ChainReaction": return ChainReaction;
                    case "Labouchere": return Labouchere; 
                    case "Fibonacci": return Fibonacci; 
                    case "Martingale": return Martingale; 
                    case "ProgrammerCS": return ProgrammerCS; 
                    case "ProgrammerJS": return ProgrammerJS; 
                    case "ProgrammerLUA": return ProgrammerLUA; 
                    case "ProgrammerPython": return ProgrammerPython; 
                    default: return new Martingale(null); 
                }               
            }
            public void SetStrategy(BaseStrategy Strat)
            {
                /*dAlembert = null;
                Fibonacci = null;
                Labouchere = null;
                PresetList = null;
                Martingale = null;
                ProgrammerCS = null;
                ProgrammerJS = null;
                ProgrammerLUA = null;*/
                //ProgrammerPython = null;
                if (Strat is DAlembert)
                {
                    dAlembert = Strat as DAlembert;
                    Strategy = "DAlembert";
                }
                if (Strat is Fibonacci)
                {                    
                    Fibonacci = Strat as Fibonacci;
                    Strategy = "Fibonacci";
                }
                if (Strat is Labouchere)
                {                    
                    Labouchere = Strat as Labouchere;
                    Strategy = "Labouchere";
                }
                if (Strat is PresetList)
                {                   
                    PresetList = Strat as PresetList;
                    Strategy = "PresetList";
                }
                if (Strat is ChainReaction)
                {
                    ChainReaction = Strat as ChainReaction;
                    Strategy = "ChainReaction";
                }
                if (Strat is Martingale)                
                {                    
                    Martingale = Strat as Martingale;
                    Strategy = "Martingale";

                }
                if (Strat is ProgrammerCS)
                {
                    ProgrammerCS = Strat as ProgrammerCS;
                    Strategy = "ProgrammerCS";
                }
                if (Strat is ProgrammerJS)
                {
                    ProgrammerJS = Strat as ProgrammerJS;
                    Strategy = "ProgrammerJS";

                }
                if (Strat is ProgrammerLUA)
                {
                    ProgrammerLUA = Strat as ProgrammerLUA;

                    Strategy = "ProgrammerLUA";
                }
               if (Strat is ProgrammerPython)
                {
                    ProgrammerPython = Strat as ProgrammerPython;
                        Strategy = "ProgrammerPython";
                }
            }
        }

        public void SavePersonalSettings(string FileLocation)
        {
            if (Path.GetDirectoryName(FileLocation)!= string.Empty && !Directory.Exists(Path.GetDirectoryName(FileLocation)))
                Directory.CreateDirectory(Path.GetDirectoryName(FileLocation));
            string Settings = JsonSerializer.Serialize(PersonalSettings);
            using (StreamWriter sw = new StreamWriter(FileLocation, false))
            {
                sw.Write(Settings);
            }
            //incl proxy settings without password - prompt password on startup.

        }
        
        public void SaveBetSettings(string FileLocation)
        {
            /*ExportBetSettings tmp = new ExportBetSettings()
            {
                BetSettings = this.BetSettings
            };
            tmp.SetStrategy(Strategy);*/
            StoredBetSettings.SetStrategy(strategy);
            string Settings = JsonSerializer.Serialize(this.StoredBetSettings);
            if (Path.GetDirectoryName(FileLocation)!= string.Empty && !Directory.Exists(Path.GetDirectoryName(FileLocation)))
                Directory.CreateDirectory(Path.GetDirectoryName(FileLocation));
            using (StreamWriter sw = new StreamWriter(FileLocation, false)) 
            {
                sw.Write(Settings);
            }
            
        }

        public void LoadPersonalSettings(string FileLocation)
        {
            string Settings = "";
            //var files = System.IO.Directory.GetFiles(Path.GetDirectoryName(FileLocation));
            
            using (StreamReader sr = new StreamReader(FileLocation))
            {
                Settings = sr.ReadToEnd();
            }
            _Logger?.LogInformation("Loaded Personal Settings File");
            PersonalSettings tmp = JsonSerializer.Deserialize<PersonalSettings>(Settings);
            tmp.EnsureErrorSettings();
            _Logger?.LogInformation("Parsed Personal Settings File");
            this.PersonalSettings = tmp;
            if (!string.IsNullOrWhiteSpace(tmp.KeepassDatabase))
            {
                try
                {
                    GetConstringPWEventArgs tmpArgs = new GetConstringPWEventArgs();
                    NeedKeepassPassword?.Invoke(this, tmpArgs);
                   /* var ioConnInfo = new IOConnectionInfo { Path = tmp.KeepassDatabase };
                    var compKey = new CompositeKey();
                    compKey.AddUserKey(new KcpPassword(tmpArgs.Password));
                    Passdb.Open(ioConnInfo, compKey, null);*/
                }
                catch (Exception exc)
                {
                    OnSiteNotify?.Invoke(this, new GenericEventArgs { Message=Loc.Text("Storage.KeePassFailed") });
                }
            }
            OpenSavedStorage();
            LoadEmailProvider(InstanceViewModel.SettingsDirectory);
            LoadNotificationServices(InstanceViewModel.SettingsDirectory);
        }

        /// <summary>The password the saved connection string is encrypted with, once the user has given it. Never saved.</summary>
        public string StoragePassword { get; set; }

        /// <summary>
        /// True when the saved connection string is encrypted and the password is missing or wrong.
        /// Set <see cref="StoragePassword"/> and call <see cref="OpenSavedStorage"/> to try again.
        /// </summary>
        public bool StorageLocked { get; private set; }

        /// <summary>Opens the database in the personal settings.</summary>
        public void OpenSavedStorage()
        {
            PersonalSettings saved = PersonalSettings;
            StorageLocked = false;
            if (!StorageSettings.IsSupported(saved.Provider))
            {
                string file = PersonalSettings.DefaultSqlitePath();
                _Logger?.LogWarning("Bet storage type {DBProvider} is not supported; using SQLite", saved.Provider);
                OnSiteNotify?.Invoke(this, new GenericEventArgs { Message = Loc.Text("Storage.NotSupported", saved.Provider, file) });
                OpenStorage(StorageSettings.From("SQLite", $"Data Source={file};"));
                return;
            }
            string connection = saved.EncrConnectionString;
            if (saved.EncryptConstring)
            {
                try
                {
                    connection = string.IsNullOrEmpty(StoragePassword) ? null : saved.GetConnectionString(StoragePassword);
                }
                catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or FormatException)
                {
                    _Logger?.LogWarning("The bet storage connection string could not be decrypted: {Error}", e.Message);
                    connection = null;
                }
                if (connection == null)
                {
                    StoragePassword = null;
                    StorageLocked = true;
                    OnSiteNotify?.Invoke(this, new GenericEventArgs { Message = Loc.Text("Storage.NeedsPassword") });
                    OpenStorage(StorageSettings.From("None", null));
                    return;
                }
            }
            OpenStorage(StorageSettings.From(saved.Provider, connection));
        }

        /// <summary>
        /// Switches to the given database: sets it up, starts a writer for it and registers the
        /// known sites. Until it is ready bets keep going to the previous one, which then writes
        /// what it still has queued. With storage off, or if the database cannot be opened, nothing
        /// is saved. Does nothing if that database is already open.
        /// </summary>
        void OpenStorage(StorageSettings settings)
        {
            if (Storage != null && Storage == settings)
                return;
            BetWriter writer = null;
            if (!settings.Enabled)
                _Logger?.LogInformation("Bet storage is off");
            else
            {
                try
                {
                    _Logger?.LogInformation("Opening bet storage: {DBProvider}", settings.Provider);
                    settings.Initialise();
                    writer = new BetWriter(settings, _Logger);
                    writer.Error += (s, e) => OnSiteNotify?.Invoke(this, new GenericEventArgs { Message = e.Message });
                }
                catch (Exception e)
                {
                    _Logger?.LogError(e, "Could not open bet storage; bets will not be saved.");
                    OnSiteNotify?.Invoke(this, new GenericEventArgs { Message = Loc.Text("Storage.OpenFailed", e.Message) });
                }
            }

            Storage = writer == null ? null : settings;
            History = writer == null ? null : new BetHistory(settings);
            lock (StoreGate)
            {
                IBetStore previous = BetStore;
                BetStore = writer ?? (IBetStore)NullBetStore.Instance;
                // the session's row id belongs to the previous database: in the new one it could be another
                // session's. A copy, because the previous writer may still set the id on the original.
                if (Stats != null)
                {
                    Stats = Stats.Snapshot();
                    Stats.SessionStatsId = 0;
                }
                ClosingStores = Task.WhenAll(ClosingStores, CloseStoreAsync(previous));
            }
            if (writer != null)
            {
                RegisterSites();
                _Logger?.LogInformation("Bet storage open: {DBProvider}", settings.Provider);
            }
        }

        async Task CloseStoreAsync(IBetStore store)
        {
            try
            {
                await store.DisposeAsync();
            }
            catch (Exception e)
            {
                _Logger?.LogError(e, "Closing bet storage failed");
            }
        }

        /// <summary>
        /// Waits for betting to end, then writes everything still queued and closes the database. Call
        /// when the app closes, after <see cref="StopStrategy"/>. A bet in flight gets
        /// <paramref name="grace"/> to finish; after that the site is disconnected, so that the session
        /// ends and its final stats are saved before the database closes. The result of a bet given up
        /// that way is not known, so it cannot be saved.
        /// </summary>
        public async Task CloseStorageAsync(TimeSpan grace, TimeSpan disconnectLimit)
        {
            StorageShutdownResult result = await StorageShutdown.RunAsync(
                Task.WhenAll(RunningTask ?? Task.CompletedTask, ManualBet),
                Disconnect,
                SaveStats,
                CloseAllStoresAsync,
                grace,
                disconnectLimit,
                closeLimit: TimeSpan.FromSeconds(15)).ConfigureAwait(false);
            if (result != StorageShutdownResult.Clean)
                _Logger?.LogWarning("Bet storage closed: {Result}", result);
        }

        Task CloseAllStoresAsync()
        {
            lock (StoreGate)
            {
                IBetStore store = BetStore;
                BetStore = NullBetStore.Instance;
                return Task.WhenAll(ClosingStores, CloseStoreAsync(store));
            }
        }

        /// <summary>Adds the sites the bot knows to the database, if missing.</summary>
        void RegisterSites()
        {
            if (History == null || siteDetails.Count == 0)
                return;
            try
            {
                int added = History.RegisterSites(siteDetails);
                _Logger?.LogInformation("Registered {Count} new sites in storage", added);
            }
            catch (Exception e)
            {
                _Logger?.LogError(e, "Registering sites in storage failed");
            }
        }

        void LoadEmailProvider(string SettingsFolder)
        {
            EmailProvider = null;
            //load email provider
            try
            {
                
                if (!string.IsNullOrWhiteSpace( PersonalSettings.EmailProviderType) )
                {
                    string settingsFile = Path.Combine(SettingsFolder, PersonalSettings.EmailProviderType + ".json");
                    if (File.Exists(settingsFile))
                    {
                        //use reflection to find a clas that implements IEmailProvider with the provider name
                        //if found,

                        Type tProvider = IEmailProvider.GetTypeFromName(PersonalSettings.EmailProviderType);
                        if (tProvider !=null)
                        {
                            IEmailProvider prov = JsonSerializer.Deserialize(File.ReadAllText(settingsFile), tProvider) as IEmailProvider;
                            prov?.LoadSettings(SettingsFolder, null);
                            EmailProvider = prov;
                        }
                    }

                }
            }
            catch (Exception ex)
            {
                // the type only: a message about the file could repeat part of it, such as the password
                _Logger?.LogError("Could not load the email settings: {Error}", ex.GetType().Name);
                OnSiteNotify?.Invoke(this, new GenericEventArgs { Message = "Could not load the email settings. Check them on the Emails page of the settings." });
            }
        }

        public ExportBetSettings LoadBetSettings(string FileLocation, bool ApplySettings = true)
        {
            List<Trigger> trig = JsonSerializer.Deserialize<List<Trigger>>(@"[{""Action"":4,""Enabled"":true,""TriggerProperty"":""Wins"",""TargetType"":1,""Target"":""Wins"",""Comparison"":3,""Percentage"":50,""ValueType"":0,""ValueProperty"":null,""ValueValue"":0,""Destination"":null}]");
            string Settings = "";
            try
            {
                using (StreamReader sr = new StreamReader(FileLocation))
                {
                    Settings = sr.ReadToEnd();
                }
                var tmp = JsonSerializer.Deserialize<ExportBetSettings>(Settings);

                if (string.IsNullOrWhiteSpace(tmp.Strategy))
                {
                    throw new Exception("Invalid settings file");
                }

                this.StoredBetSettings = JsonSerializer.Deserialize<ExportBetSettings>(Settings);
                if (StoredBetSettings?.BetSettings != null && ApplySettings)
                    this.BetSettings = StoredBetSettings.BetSettings;
                else
                    this.BetSettings = new InternalBetSettings();
                var tmpStrat = StoredBetSettings?.GetStrat();
                if (tmpStrat==null)
                {
                    throw new Exception("Invalid settings file");
                }
                this.Strategy = tmpStrat;
                this.Strategy.SetLogger(_Logger);
                return StoredBetSettings;
                
            }
            catch (Exception ex)
            {
                _Logger?.LogError(ex.ToString());
                throw;
            }
        }
        public void RaisePropertyChanged([CallerMemberName] string propertyName = null)
        {

            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));

        }
        #region Accounts
        public KPHelper[] GetAccounts()
        {
            //var Entries = Passdb.RootGroup.GetEntries(true);
            List<KPHelper> tmpHelpers = new List<KPHelper>();
            /*int i = 0;
            foreach (var x in Entries)
            {
                tmpHelpers.Add(new KPHelper {
                    Index = i++,
                    Title = x.Strings.ReadSafe("Title"),
                    Username = x.Strings.ReadSafe("Username"),
                    URL = x.Strings.ReadSafe("URL"),
                    Id = x.Uuid.UuidBytes
                });
            }*/
            //Passdb.RootGroup.FindEntry(new PwUuid(tmpHelpers[0].Id),true);
            return tmpHelpers.ToArray();
        }

        public string GetPw(KPHelper Helper, out string Note)
        {
            /*PwEntry pwEntry = Passdb.RootGroup.FindEntry(new PwUuid(Helper.Id), true);
            Note = pwEntry.Strings.ReadSafe("Note");
            return pwEntry.Strings.ReadSafe("Password");*/
            throw new NotImplementedException();
        }

        internal void Disconnect()
        {
            loginWatched = false;
            CurrentSite?.Disconnect();
            LoggedIn = CurrentSite?.LoggedIn??false;
        }

        internal void SetSite(SitesList newSite)
        {            
            CurrentSite = Activator.CreateInstance(newSite.SiteType(), this._Logger) as Gambler.Bot.Core.Sites.BaseSite;
        }
        Simulation CurrentSimulation;
        internal Simulation InitializeSim(decimal StartingBalance, long NumberOfBets,string File, bool Log)
        {
            CurrentSimulation = new Gambler.Bot.Engine.Simulation(_Logger);
            CurrentSimulation.Initialize(StartingBalance, NumberOfBets, CurrentSite, CurrentSite.SiteDetails, Strategy, BetSettings, File, Log);
            CurrentSimulation.OnSimulationComplete += CurrentSimulation_OnSimulationComplete;
            return CurrentSimulation;
        }

        private void CurrentSimulation_OnSimulationComplete(object? sender, EventArgs e)
        {
            RunningSimulation = false;
        }

        internal List<LoginParamValue> GetLoginParams()
        {
            return CurrentSite.LoginParams.Select(x => new LoginParamValue { Param = x }).ToList();
        }

        internal BaseSite GetCurrentSite()
        {
            return CurrentSite;
        }
        #endregion

    }
}
