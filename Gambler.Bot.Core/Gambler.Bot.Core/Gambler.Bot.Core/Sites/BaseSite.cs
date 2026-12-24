using Gambler.Bot.Common.Enums;
using Gambler.Bot.Common.Events;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Crash;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Handlers;
using Gambler.Bot.Common.Games.HiLo;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Plinko;
using Gambler.Bot.Common.Games.RangeDice;
using Gambler.Bot.Common.Games.Roulette;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Common.Interfaces;
using Gambler.Bot.Core.Events;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites.Classes;
using Gambler.Bot.Core.SiteClient;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Core.Sites
{
    public abstract class BaseSite: IProvablyFair
    {
        protected readonly ILogger _logger;

        public List<SiteAction> ActiveActions { get; set; } = new List<SiteAction>();


        public LoginParameter[] StaticLoginParams = new LoginParameter[] { new LoginParameter("Username", false, true, false, false), new LoginParameter("Password", true, true, false, true), new LoginParameter("Two Factor Code", false, false, true, true,true) };
        
        public LoginParameter[] LoginParams { get { return StaticLoginParams; } }
        public List<string> Mirrors { get; set; } = new List<string>();
        public List<string> GameModes { get; set; } = new List<string>() { "Normal" };
        string selectedGameMode = "Normal";
        public string SelectedGameMode
        {
            get { return selectedGameMode; }
            set
            {
                if (value != null && selectedGameMode != value)
                {
                    selectedGameMode = value;
                    GameModeChanged();
                    UpdateStats();
                }
            }
        }

        /// <summary>
        /// Called after SelectedGameMode changes, before stats are refreshed.
        /// </summary>
        protected virtual void GameModeChanged() { }
        public string AffiliateCode { get; set; }
        #region Properties
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// Specifies wether the user can register a new account on the website using the bot.
        /// </summary>
        public bool CanRegister { get; protected set; }

        /// <summary>
        /// Specifies wether the bot is able to withdraw from the specified site.
        /// </summary>
        public bool AutoWithdraw { get; protected set; }

        /// <summary>
        /// Specifies wether the bot is able to bank/vault on the specified site.
        /// </summary>
        public bool AutoBank { get; protected set; }

        /// <summary>
        /// Specifies whether the bot can invest coins into the site, if the site supports the feature.
        /// </summary>
        public bool AutoInvest { get; protected set; }

        /// <summary>
        /// Specifies whether the bot can reset the seed for the player.
        /// </summary>
        public bool CanChangeSeed { get; protected set; }

        /// <summary>
        /// Specifies Whether the bot can set the client seed for the current or next seed.
        /// </summary>
        public bool CanSetClientSeed { get; protected set; }

        /// <summary>
        /// Specifies whether the bot can send a tip to another player, if the site supports the feature.
        /// </summary>
        public bool CanTip { get; protected set; }

        /// <summary>
        /// Specify whether tipping on the site uses a username (true, string) or a userID (false, int)
        /// </summary>
        public bool TipUsingName { get; protected set; }

        /// <summary>
        /// Specify whether the bot can fetch the server seed for a specific bet
        /// </summary>
        public bool CanGetSeed { get; protected set; }

        /// <summary>
        /// True if the bot is busy getting the server seed for a specific bet
        /// </summary>
        public bool GettingSeed { get; protected set; }

        /// <summary>
        /// Specifies whether the roll verifier for the site is implemented and working.
        /// </summary>
        public bool CanVerify { get; protected set; }

        /// <summary>
        /// The Reflink URL of the site
        /// </summary>
        public string SiteURL { get; protected set; }

        /// <summary>
        /// The Name of the site
        /// </summary>
        public string SiteName { get; protected set; }

        /// <summary>
        /// The URL where more details for a bet can be seen, using string.format formatting, where {0} is the betID.
        /// </summary>
        public string DiceBetURL { get; protected set; }

        string currency = "";
        /// <summary>
        /// The name/abbreviation of the currency currently in use
        /// </summary>
        public string CurrentCurrency { get { return currency; }
            set 
            {
                if (currency != value)
                {
                    currency = value;
                    UpdateStats();
                }
            } 
        }/// <summary>
         /// Indicates whether the site supports logging in with login details
         /// </summary>
        public bool SupportsNormalLogin { get; set; } = true;
        /// <summary>
        /// Indicates whether the site supports logging in via a browser
        /// </summary>
        public bool SupportsBrowserLogin { get; set; } = false;

        /// <summary>
        /// Indicates whether the site is behind Cloudflare or similar, so that logging in raises
        /// <see cref="OnBrowserBypassRequired"/> and the site is best reached through a browser.
        /// </summary>
        public bool NeedsBrowserBypass { get; protected set; } = false;

        /// <summary>
        /// List of currencies supported by the site
        /// </summary>
        public string[] Currencies { get; protected set; }

        /// <summary>
        /// Indicates whether the bot can connect to and use the chat on the site
        /// </summary>
        public bool CanChat { get; protected set; }

        /// <summary>
        /// Site Statistics about the user 
        /// </summary>
        public Common.Helpers.SiteStats Stats { get; protected set; }

        /// <summary>
        /// Indicates whether the user is logged in to the site
        /// </summary>
        public bool LoggedIn { get; set; }

        SiteDetails siteDetails = null;

        /// <summary>
        /// Provides information to the user/implementer about the site, such as features available, edge, max roll etc.
        /// </summary>
        public SiteDetails SiteDetails {
            get
            {
                if (siteDetails==null)
                {
                    siteDetails = new SiteDetails {
                        caninvest = AutoInvest,
                        canresetseed = CanChangeSeed,
                        cantip = CanTip,
                        canwithdraw = AutoWithdraw,
                        /*edge=dicese.Edge,
                         maxroll=MaxRoll,*/
                        name = SiteName,
                        siteurl = SiteURL,
                        tipusingname = TipUsingName,
                        Currencies = CopyHelper.CreateCopy(Currencies.GetType(), Currencies) as string[],
                        Games = SupportedGames.Select(game => game.ToString()).ToArray(),
                        NonceBased = NonceBased,
                        GameSettings = new Dictionary<string, IGameConfig>(),
                        canbank =AutoBank
                    };
                    if (this is iDice dice)
                    {
                        SiteDetails.edge = dice.DiceSettings.Edge;
                        SiteDetails.maxroll = dice.DiceSettings.MaxRoll;
                        SiteDetails.GameSettings.Add("Dice", dice.DiceSettings);
                    }
                    if (this is iLimbo limbo)
                    {                        
                        SiteDetails.GameSettings.Add("Limbo", limbo.LimboSettings);
                    }
                    if (this is iTwist twist)
                    {
                        SiteDetails.GameSettings.Add("Twist", twist.TwistSettings);
                    }
                    if (this is iCrash crash)
                    {
                        SiteDetails.GameSettings.Add("Crash", crash.CrashSettings);
                    }
                    if (this is iHiLo hilo)
                    {
                        SiteDetails.GameSettings.Add("HiLo", hilo.HiLoSettings);
                    }
                    if (this is iRangeDice range)
                    {
                        SiteDetails.GameSettings.Add("RangeDice", range.RangeDiceSettings);
                    }
                }
                return siteDetails;
            }
        }

        /// <summary>
        /// Abbreviation for the site to be used for display purposes
        /// </summary>
        public string SiteAbbreviation { get; set; }

        /// <summary>
        /// Cryptographically secure random number generator with extension functions for random strings and numbers
        /// </summary>
        public GRandom Random { get; internal set; } = new GRandom();
        #endregion

        /// <summary>
        /// Forces the bot to update stats on the next timed updated
        /// </summary>
        public bool ForceUpdateStats { get; protected set; }

        /// <summary>
        /// The last time the site statistics were updated
        /// </summary>
        public DateTime LastStats { get; set; } = DateTime.Now;

        /// <summary>
        /// List of supported games for the site
        /// </summary>
        public Games[] SupportedGames { get; set; } = new Games[] { Games.Dice };

        protected BaseSite()
        {
            _logger = null; 
        }


        protected BaseSite(ILogger logger)
        {
            _logger = logger;
        }

        public string URLInUse { get; protected set; }

        /// <summary>
        /// The factory used to create the site's <see cref="ISiteClient"/>. Defaults to the
        /// direct <see cref="HttpClientSiteClientFactory"/>; hosts may replace it (e.g. with a
        /// browser-backed factory) before login.
        /// </summary>
        public ISiteClientFactory SiteClientFactory { get; set; } = new HttpClientSiteClientFactory();

        /// <summary>
        /// The transport client used by the site for HTTP requests and WebSockets. Owned by the
        /// base class; sites should assign it via <see cref="CreateClientAsync"/> rather than
        /// constructing an <c>HttpClient</c> directly.
        /// </summary>
        public ISiteClient Client { get; protected set; }

        /// <summary>
        /// Creates (or replaces) the site's <see cref="Client"/> using <see cref="SiteClientFactory"/>,
        /// disposing any existing client first. Returns the new client.
        /// </summary>
        protected async Task<ISiteClient> CreateClientAsync(SiteClientOptions options)
        {
            var newClient = await SiteClientFactory.CreateClientAsync(options);
            var previous = Client;
            Client = newClient;
            previous?.Dispose();
            return Client;
        }

        #region Required Methods

        /// <summary>
        /// Interface with site to handle login.
        /// </summary>
        /// <param name="LoginParams">The login details required for logging in. Typically username, passwordm, 2fa in that order, or API Key</param>
        protected abstract Task<bool> _Login(LoginParamValue[] LoginParams);

        /// <summary>
        /// Interface with site to handle login.
        /// </summary>
        /// <param name="LoginParams">The login details required for logging in. Typically username, passwordm, 2fa in that order, or API Key</param>
        protected abstract Task<bool> _BrowserLogin();

        /// <summary>
        /// Logs the user into the site if correct details were provided
        /// </summary>
        /// <param name="LoginParams">The login details required for logging in. Typically username, passwordm, 2fa in that order, or API Key</param>
        public async Task<bool> LogIn(string url, LoginParamValue[] LoginParams)
        {
            bool success = false;
            URLInUse = url;
            await Task.Run(async ()=> { success = await _Login(LoginParams); });
            if (success)
            {
                await UpdateStats();
            }
            return success;
            
        }

        // <summary>
        /// Logs the user into the site if correct details were provided
        /// </summary>
        /// <param name="LoginParams">The login details required for logging in. Typically username, passwordm, 2fa in that order, or API Key</param>
        public  async Task<bool> BrowserLogin(string url)
        {
            bool success = false;
            URLInUse = url;
            await Task.Run(async () => { success = await _BrowserLogin(); });
            if (success)
            {
                await UpdateStats();
            }
            return success;

        }


        /// <summary>
        /// Interface with site to disconnect and dispose of applicable objects
        /// </summary>
        protected abstract void _Disconnect();

        /// <summary>
        /// Disconnect from the site, if connected
        /// </summary>
        public void Disconnect()
        {
            LoggedIn = false;
            _Disconnect();
            Client?.Dispose();
            Client = null;
        }

        /// <summary>
        /// Set the proxy for the connection to the site
        /// </summary>
        /// <param name="ProxyInfo"></param>
        public abstract void SetProxy(ProxyDetails ProxyInfo);

        /// <summary>
        /// Update the site statistics for whatever reason.
        /// </summary>
        public async Task<SiteStats> UpdateStats()
        {
            ForceUpdateStats = false;
            SiteStats stats = null;
            if (LoggedIn)
                await Task.Run(async () => stats= await _UpdateStats());

            StatsUpdated?.Invoke(this, new StatsUpdatedEventArgs(this.Stats));
            return stats;
        }

        /// <summary>
        /// Interface with the site to get the latest user stats
        /// </summary>
        protected abstract Task<SiteStats> _UpdateStats();
        #endregion

        #region Betting methods
        public async Task <Bet> PlaceBet(PlaceBet BetDetails)
        {
            IGameHandler handler = BetDetails == null ? null : GameHandlers.TryGet(BetDetails.Game);
            if (handler == null || !handler.IsSupportedBy(this))
            {
                callError($"{BetDetails?.Game.ToString() ?? "This game"} is not supported by {GetType().Name}.", false, ErrorType.NotImplemented);
                return null;
            }
            if (handler.Validate(BetDetails) is (ErrorType type, string message))
            {
                callError(message, false, type);
                return null;
            }
            callNotify($"Placing {handler.Describe(BetDetails)}");
            return await Task.Run(() => handler.PlaceAsync(this, BetDetails));
        }
        
      
        #endregion

        #region Extention Methods
        public async Task<SeedDetails> ResetSeed(string ClientSeed = null)
        {
            SeedDetails seedDetails = null;
            if (CanChangeSeed)
            {try
                {
                    ActiveActions.Add(SiteAction.ResetSeed);
                    callNotify("Resetting seed.");
                    seedDetails = await _ResetSeed();
                    if (seedDetails == null )
                    {
                        callResetSeedFinished(false, "");
                        return null;
                    }
                    if (CanSetClientSeed && seedDetails != null)
                    {

                        string client = await SetClientSeed(ClientSeed);
                        if (!string.IsNullOrWhiteSpace(client))
                            seedDetails.ClientSeed = client;
                    }
                    callResetSeedFinished(true, "");
                    SeedReset?.Invoke(this, seedDetails);
                }
                catch (Exception e)
                {
                    callResetSeedFinished(false, "");
                }
            }
            else
                callError("Reset Seed not allowed!", false, ErrorType.NotImplemented);
            return seedDetails;
        }
        protected virtual async Task<SeedDetails> _ResetSeed() 
        {
            callError("Reset Seed not implemented", false, ErrorType.NotImplemented); 
            return null; 
        }

        public async Task<string> SetClientSeed(string ClientSeed)
        {
            string result = null;
            if (CanSetClientSeed)
            {                
                result = await _SetClientSeed(ClientSeed);                
            }
            else
                callError("Setting Client Seed not allowed!", false, ErrorType.NotImplemented);
            return result;
        }
        protected virtual async Task<string> _SetClientSeed(string ClientSeed) { return null; }

        public async Task<bool> Invest(decimal Amount)
        {
            bool success = false;
            if (AutoInvest)
            {
                ActiveActions.Add(SiteAction.Invest);
                callNotify($"Investing {Amount} {CurrentCurrency}");
                await Task.Run(async () =>
                {                    
                    success = await _Invest(Amount);
                });
                
                await UpdateStats();
            }
            else
                callError("Investing not allowed!", false, ErrorType.NotImplemented);
            return success;
        }
        protected virtual async Task<bool> _Invest(decimal Amount) { return false; }

        public async Task<bool> Donate(decimal Amount)
        {
            bool success = false;
            //ActiveActions.Add(TriggerAction.Donate);
            if (AutoWithdraw || CanTip)
            {
                await Task.Run(async () =>
                {
                    success = await _Donate(Amount);
                });

                callNotify($"Donating {Amount} {CurrentCurrency}");
                
                await UpdateStats();
            }
            else
                callError("Donations not Implemented!", false, ErrorType.NotImplemented);
            return success;
        }
        protected virtual async Task<bool> _Donate(decimal Amount) { return false; }

        public async Task<bool> Withdraw(string Address, decimal Amount)
        {
            bool success  = false;
            if (AutoWithdraw)
            {
                ActiveActions.Add(SiteAction.Withdraw);
                callNotify($"Withdrawing {Amount} {CurrentCurrency} to {Address}");
                await Task.Run(async () =>
                {
                    success = await _Withdraw(Address, Amount);
                });
                
                await UpdateStats();
            }
            else
                callError("Withdrawing not allowed!", false, ErrorType.NotImplemented);
            return success;
        }


        protected virtual async Task<bool> _Withdraw(string Address, decimal Amount) 
        { 
            callError("Withdrawing not implemented", false, ErrorType.Withdrawal);
            return false;
        }
        public async Task<bool> Bank(decimal Amount)
        {
            bool success = false;
            if (AutoBank)
            {
                ActiveActions.Add(SiteAction.Bank);
                callNotify($"Banking {Amount} {CurrentCurrency}");
                await Task.Run(async () =>
                {
                    success = await _Bank(Amount);
                });
                
                await UpdateStats();
            }
            else
                callError("Banking not supported!", false, ErrorType.NotImplemented);
            return success;
        }
        protected virtual async Task<bool> _Bank(decimal Amount)
        {
            callError("Withdrawing not implemented", false, ErrorType.Bank);
            return false;
        }

        public async Task<bool> Register(string Username, string Password)
        {
            bool Success = false;
            if (CanRegister)
            {

                await Task.Run(async () =>
                {
                    Success = await _Register(Username, Password);
                });
                
                await UpdateStats();
                RegisterFinished?.Invoke(this, new GenericEventArgs { Success = Success });

            }
            else
                callError("Registering not allowed!", false, ErrorType.NotImplemented);
            return Success;

        }
        protected virtual async Task<bool> _Register(string Username, string Password) { return false; }

        public IGameResult GetLucky(string ServerSeed, string ClientSeed, int Nonce, Games Game)
        {
            return _GetLucky(ServerSeed, ClientSeed, Nonce, Game);
        }
        protected abstract IGameResult _GetLucky(string ServerSeed, string ClientSeed, int Nonce, Games Game);

        protected static decimal defaultRNG(string ServerSeed, string ClientSeed, int Nonce, Games Game)
        {
            HMACSHA512 betgenerator = new HMACSHA512();

            int charstouse = 5;
            List<byte> serverb = new List<byte>();

            for (int i = 0; i < ServerSeed.Length; i++)
            {
                serverb.Add(Convert.ToByte(ServerSeed[i]));
            }

            betgenerator.Key = serverb.ToArray();

            List<byte> buffer = new List<byte>();
            string msg = /*nonce.ToString() + ":" + */ClientSeed + ":" + Nonce.ToString();
            foreach (char c in msg)
            {
                buffer.Add(Convert.ToByte(c));
            }

            byte[] hash = betgenerator.ComputeHash(buffer.ToArray());

            StringBuilder hex = new StringBuilder(hash.Length * 2);
            foreach (byte b in hash)
                hex.AppendFormat("{0:x2}", b);


            for (int i = 0; i < hex.Length; i += charstouse)
            {

                string s = hex.ToString().Substring(i, charstouse);

                decimal lucky = int.Parse(s, System.Globalization.NumberStyles.HexNumber);
                if (lucky < 1000000)
                    return (decimal)(lucky / 10000m);
            }
            return 0;
        }

        public virtual string GetHash(string ServerSeed)
        {
            return Hash.SHA256(ServerSeed);
        }
        public virtual string GenerateNewClientSeed()
        {
            string ClientSeed = Random.Next(0, int.MaxValue).ToString();
            return ClientSeed;
        }

        public async Task<string> GetSeed(string BetID)
        {
            string seed = null;
            if (CanGetSeed)
            {
               await Task.Run(async () =>
                {
                    seed = await _GetSeed(BetID);
                    callNotify($"Got seed for bet {BetID}");
                    //callGameMessage(seed);
                });
            }
            else
            {

                callError("Getting server seed not allowed!", false, ErrorType.NotImplemented);
                return "-1";
            }
            return seed;
        }
        protected virtual async Task<string> _GetSeed(string BetID) { return "-1"; }

        // set for one call chain only, so a bet placed at the same time still reports its errors
        readonly System.Threading.AsyncLocal<bool> quietErrors = new();

        /// <summary>
        /// Gets the server seed of a bet for a check in the background: returns null if the site does not
        /// give it (yet), without raising <see cref="Error"/>, which could stop the bot.
        /// </summary>
        public async Task<string> TryGetSeed(string BetID)
        {
            if (!CanGetSeed)
                return null;
            quietErrors.Value = true;
            try
            {
                string seed = await Task.Run(() => _GetSeed(BetID));
                return string.IsNullOrWhiteSpace(seed) || seed == "-1" ? null : seed;
            }
            catch (Exception e)
            {
                _logger?.LogInformation("No server seed for bet {Bet}: {Message}", BetID, e.Message);
                return null;
            }
        }

        public async Task<bool> SendTip(string Username, decimal Amount)
        {
            bool success = false;
            if (CanTip)
            {
                ActiveActions.Add(SiteAction.Tip);
                callNotify($"Tipping {Amount} {CurrentCurrency} to {Username}");
                await Task.Run(async () =>
                {
                    success = await _SendTip(Username, Amount);
                });
            }
            else
                callError("Tipping not allowed!", false, ErrorType.NotImplemented);
            return success;
        }
        protected virtual async Task<bool> _SendTip(string Username, decimal Amount) { return false; }

        public void SendChat(string Message)
        {
            if (CanChat)
            {
                _SendChat(Message);
            }
            else
                callError("Chatting not allowed!", false, ErrorType.NotImplemented);
        }
        protected virtual void _SendChat(string Message) { }

        public virtual int _TimeToBet(PlaceBet BetDetails)
        {
            return -1;
        }

        public int TimeToBet(PlaceBet BetDetails)
        {
            return _TimeToBet(BetDetails);
        }

        private bool nonceBased;

        public bool NonceBased
        {
            get { return nonceBased; }
            set { nonceBased = value; }
        }

        #endregion

        #region Events        
        public event EventHandler<StatsUpdatedEventArgs> StatsUpdated;
        public event EventHandler<BetFinisedEventArgs> BetFinished;
        public event EventHandler<LoginFinishedEventArgs> LoginFinished;
        public event EventHandler<GenericEventArgs> RegisterFinished;
        public event EventHandler<ErrorEventArgs> Error;
        public event EventHandler<GenericEventArgs> Notify;
        public event EventHandler<GenericEventArgs> Action;
        public event EventHandler<GenericEventArgs> ChatReceived;
        public event EventHandler<GenericEventArgs> OnWithdrawalFinished;
        public event EventHandler<GenericEventArgs> OnBankFinished;
        public event EventHandler<GenericEventArgs> OnTipFinished;
        public event EventHandler<GenericEventArgs> OnResetSeedFinished;
        /// <summary>The server seed was replaced. The details include the previous seed if the site revealed it.</summary>
        public event EventHandler<SeedDetails> SeedReset;
        public event EventHandler<GenericEventArgs> OnDonationFinished;
        public event EventHandler<GenericEventArgs> OnInvestFinished;
        public event EventHandler<GameMessageEventArgs> OnGameMessage;
        public Func<BypassRequiredArgs, Task<BrowserConfig>> OnBrowserBypassRequired;
        public Func<string,Task> OnCFCaptchaBypass;
        /// <summary>Shows a prompt and returns the code the user typed (2FA or emailed), or null if they cancelled.</summary>
        public Func<string, Task<string>> OnCodeRequired;

        protected void callStatsUpdated(SiteStats Stats)
        {
            if (StatsUpdated != null)
            {
                StatsUpdated(this, new StatsUpdatedEventArgs(Stats));
            }
        }
        protected void callBetFinished(Bet NewBet)
        {
            NewBet.Site = this.SiteName;
            NewBet.IsWin = NewBet.GetWin(this.SiteDetails.GameSettings[NewBet.Game.ToString()]);
            if (NewBet is DiceBet dicebet && this is iDice site)
            {
                dicebet.CalculateWinnableType(site.DiceSettings.MaxRoll);                
            }
            if (NewBet is TwistBet twistbet && this is iTwist tsite)
            {
                twistbet.CalculateWinnableType(tsite.TwistSettings.MaxRoll);
            }
            if (BetFinished != null)
            {
                BetFinished(this, new BetFinisedEventArgs(NewBet));
            }
        }
        /// <summary>Counts a finished bet in the site's stats. The balance is left to the site class.</summary>
        protected void AddToStats(Bet bet)
        {
            Stats.Bets++;
            if (bet.IsWin)
                Stats.Wins++;
            else
                Stats.Losses++;
            Stats.Wagered += bet.TotalAmount;
            Stats.Profit += bet.Profit;
        }

        /// <summary>
        /// Reports a bet the site took, or may have taken, whose result could not be read. The bet must
        /// not simply be placed again: the stake can already be gone and the round still open.
        /// </summary>
        protected void callResultUnknown(Games game, string reason)
            => callError($"{game} bet result unknown: {reason} The bet may still be open on {SiteName}, so check there before betting again.", false, ErrorType.Unknown);

        /// <summary>
        /// Runs a request that is safe to repeat, such as cashing out a round, trying again if it fails.
        /// </summary>
        protected static async Task<T> WithRetries<T>(Func<Task<T>> request, int attempts = 3)
        {
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    return await request();
                }
                catch when (attempt < attempts)
                {
                    await Task.Delay(300 * attempt);
                }
            }
        }
        protected void callLoginFinished(bool Success)
        {
            if (LoginFinished != null)
            {
                LoggedIn = Success;
                LoginFinished(this, new LoginFinishedEventArgs(Success, this.Stats));
            }
        }
        protected void callRegisterFinished(bool Success)
        {

            RegisterFinished?.Invoke(this, new GenericEventArgs { Success = Success });

        }
        protected void callError(string Message, bool Fatal, ErrorType type)
        {
            if (quietErrors.Value)
            {
                _logger?.LogInformation("{Site}: {Message}", SiteName, Message);
                return;
            }
            if (Error != null)
            {
                Error(this, new ErrorEventArgs { Message = Message, Fatal = Fatal, Type= type });
            }
        }
        protected void callNotify(string Message)
        {
            if (Notify != null)
            {
                Notify(this, new GenericEventArgs { Message = Message });
            }
        }
        protected void callGameMessage(IGameMessage message)
        {            
            OnGameMessage?.Invoke(this, new GameMessageEventArgs { Message = message });            
        }
        protected void callAction(string CurrentAction)
        {
            if (Action != null)
            {
                Action(this, new GenericEventArgs { Message = CurrentAction });
            }
        }
        protected void callChatReceived(string Message)
        {
            if (ChatReceived != null)
            {
                ChatReceived(this, new GenericEventArgs { Message = Message });
            }
        }
        protected void callBankFinished(bool Success, string Message)
        {
            if (ActiveActions.Contains(SiteAction.Bank))
                ActiveActions.Remove(SiteAction.Bank);
            ForceUpdateStats = true;
            OnBankFinished?.Invoke(this, new GenericEventArgs { Success = Success, Message = Message });
        }
        protected void callWithdrawalFinished(bool Success, string Message)
        {
            if (ActiveActions.Contains(SiteAction.Withdraw))
                ActiveActions.Remove(SiteAction.Withdraw);
            ForceUpdateStats = true;
            OnWithdrawalFinished?.Invoke(this, new GenericEventArgs { Success = Success, Message = Message });
        }
        protected void callTipFinished(bool Success, string Message)
        {
            if (ActiveActions.Contains(SiteAction.Tip))
                ActiveActions.Remove(SiteAction.Tip);
            ForceUpdateStats = true;
            OnTipFinished?.Invoke(this, new GenericEventArgs { Success = Success, Message = Message });
        }
        protected void callResetSeedFinished(bool Success, string Message)
        {
            if (ActiveActions.Contains(SiteAction.ResetSeed))
                ActiveActions.Remove(SiteAction.ResetSeed);
            OnResetSeedFinished?.Invoke(this, new GenericEventArgs { Success = Success, Message = Message });
        }
        protected void callDonationFinished(bool Success, string Message)
        {   
            OnWithdrawalFinished?.Invoke(this, new GenericEventArgs { Success = Success, Message = Message });
        }
        protected void callInvestFinished(bool Success, string Message)
        {
            if (ActiveActions.Contains(SiteAction.Invest))
                ActiveActions.Remove(SiteAction.Invest);
            ForceUpdateStats = true;
            OnInvestFinished?.Invoke(this, new GenericEventArgs { Success = Success, Message = Message });
        }
        protected async Task<BrowserConfig> CallBypassRequired(string URL, string[] RequiredCookies, bool withTimeout = true, string headersroute="api", string postNavScript = null, bool showDoneButton =false)
        {
            var args = new BypassRequiredArgs { URL = URL, RequiredCookies=RequiredCookies, HasTimeout=withTimeout, HeadersPath=headersroute , PostNavScript= postNavScript, showDoneButton=showDoneButton};
            return await OnBrowserBypassRequired?.Invoke(args);
            
        }

        /// <summary>Asks the user for a 2FA or emailed code. Null if they cancelled or nothing can ask them.</summary>
        protected async Task<string> CallCodeRequired(string prompt)
        {
            string code = OnCodeRequired == null ? null : await OnCodeRequired(prompt);
            return string.IsNullOrWhiteSpace(code) ? null : code.Trim();
        }

        /// <summary>
        /// Whether a failed reply is a Cloudflare challenge the user can solve in the browser. Anything else,
        /// such as refused login details, must not be passed to <see cref="CallCFCaptchaBypass"/>: it would
        /// be shown as a captcha that can never be completed.
        /// </summary>
        protected static bool IsCloudflareChallenge(HttpResponseMessage response, string body)
        {
            if (response.IsSuccessStatusCode)
                return false;
            if (response.Headers.TryGetValues("cf-mitigated", out var mitigated) && string.Join(",", mitigated).Contains("challenge"))
                return true;
            return body != null && (body.Contains("_cf_chl_opt") || body.Contains("<title>Just a moment"));
        }

        protected async Task CallCFCaptchaBypass(string script)
        {
            await OnCFCaptchaBypass?.Invoke(script);
        }
        public Func<string,Task<string?>> ExecJS { get; set; }
        public IGameConfig GetGameSettings(Games currentGame)
        {
            switch (currentGame)
            {
                case Games.Dice:
                    return (this as iDice).DiceSettings;
                case Games.Limbo:
                    return (this as iLimbo).LimboSettings;
                case Games.Twist:
                    return (this as iTwist).TwistSettings;
                case Games.RangeDice:
                    return (this as iRangeDice)?.RangeDiceSettings;
                case Games.Crash:
                    return (this as iCrash)?.CrashSettings;
                case Games.HiLo:
                    return (this as iHiLo)?.HiLoSettings;
                
                default:
                    return null;
            }
        }
        #endregion


    }
}
