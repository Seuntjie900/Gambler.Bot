using ActiproSoftware.UI.Avalonia.Themes;
using Avalonia.Controls.Notifications;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Gambler.Bot.Classes;
using Gambler.Bot.Classes.BetsPanel;
using Gambler.Bot.Classes.SiteBrowser;
using Gambler.Bot.Classes.SiteClient;
using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.Common.Events;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Core.Events;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.ViewModels.AppSettings;
using Gambler.Bot.ViewModels.Common;
using Gambler.Bot.ViewModels.Games;
using Gambler.Bot.ViewModels.Games.Dice;
using Gambler.Bot.ViewModels.Games.Crash;
using Gambler.Bot.ViewModels.Games.HiLo;
using Gambler.Bot.ViewModels.Games.Limbo;
using Gambler.Bot.ViewModels.Games.RangeDice;
using Gambler.Bot.ViewModels.Games.Twist;
using Gambler.Bot.ViewModels.Strategies;
using Gambler.Bot.Views;
using Microsoft.CodeAnalysis;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels
{
    public class InstanceViewModel : ViewModelBase
    {
        /// <summary>The strategy view models in this app, found once.</summary>
        static readonly StrategyEditors StrategyEditors = StrategyEditors.Discover(typeof(InstanceViewModel).Assembly);

        private readonly INotificationManager _notificationManager;
        iLiveBet _liveBets;

        iPlaceBet _placeBetVM = null;// = new DicePlaceBetViewModel();

        private string _status;
        private IStrategy _strategyVM;
        string BetSettingsFile = string.Empty;
        string InstanceSettingsFile = string.Empty;
        private Classes.AutoBet botIns;
        private bool canResume;

        private bool canStart;

        private string lastAction;
        string PersonalSettingsFile = string.Empty;
        private BrowserSiteClientFactory siteClientFactory;
        private bool showChart = true;

        private bool showLiveBets = true;
        private bool showSites = false;
        private bool showStats = true;
        

        private string title;
        private DispatcherTimer tmrStats = new DispatcherTimer();
        private AlertSound? _chime;
        private AlertSound? _alarm;
        private bool _soundsReleased;

        public InstanceViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            _logger.LogDebug("Instance viewmodel creating");
            GetLanguages();
            tmrStats.Interval = TimeSpan.FromSeconds(1);
            tmrStats.Tick += TmrStats_Tick;

            AdvancedSettingsVM = ViewModelFactory.Current.Create<AdvancedViewModel>();
            ConsoleVM = ViewModelFactory.Current.Create<ConsoleViewModel>();
            ResetSettingsVM = ViewModelFactory.Current.Create<ResetSettingsViewModel>();
            ChartData = ViewModelFactory.Current.Create<LiveChartsViewModel>();
            SiteStatsData = ViewModelFactory.Current.Create<SiteStatsViewModel>();
            SessionStatsData = ViewModelFactory.Current.Create<SessionStatsViewModel>();
            TriggersVM = ViewModelFactory.Current.Create<TriggersViewModel>();

            SessionStatsData.OnResetStats += SessionStatsData_OnResetStats;

            StartCommand = ReactiveCommand.Create(Start);
            StopCommand = ReactiveCommand.Create(Stop);
            ResumeCommand = ReactiveCommand.Create(Resume);
            BrowserCancelCommand = ReactiveCommand.Create(() => BypassSession.Cancel());
            BrowserDoneCommand = ReactiveCommand.Create(() => BypassSession.Finish());

            LogOutCommand = ReactiveCommand.Create(LogOut);
            ChangeSiteCommand = ReactiveCommand.Create(ChangeSite);
            SimulateCommand = ReactiveCommand.Create(Simulate);
            StreakTableCommand = ReactiveCommand.Create(StreakTable);
            ScriptLibraryCommand = ReactiveCommand.CreateFromTask(() => ScriptLibrary());
            HistoricChartsCommand = ReactiveCommand.CreateFromTask(HistoricCharts);

            ExitCommand = ReactiveCommand.Create(Exit);
            OpenCommand = ReactiveCommand.Create(Open);
            RefreshStrategyFilesCommand = ReactiveCommand.Create(RefreshStrategyFiles);
            ChooseStrategyFolderCommand = ReactiveCommand.CreateFromTask(ChooseStrategyFolder);
            SaveCommand = ReactiveCommand.Create(Save);

            ManualBetCommand = ReactiveCommand.Create(ManualBet);
            PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(LoggedIn) or nameof(Running) or nameof(PlacingBet) or nameof(PlaceBetVM))
                    this.RaisePropertyChanged(nameof(CanPlaceBet));
            };

            var tmp = ViewModelFactory.Current.Create<Classes.AutoBet>();
            SelectSite = ViewModelFactory.Current.Create<SelectSiteViewModel>();
            SelectSite.SelectedSiteChanged += SelectSite_SelectedSiteChanged;
            IsSelectSiteViewVisible = true;
            ShowAbout = new Interaction<AboutViewModel, Unit?>();
            ShowSimulation = new Interaction<SimulationViewModel, SimulationViewModel?>();
            ShowStreakTable = new Interaction<StreakTableViewModel, Unit?>();
            ShowScriptLibrary = new Interaction<ScriptLibraryViewModel, Unit?>();
            ShowHistoricCharts = new Interaction<HistoricChartsViewModel, Unit?>();
            ShowRollVerifier = new Interaction<RollVerifierViewModel, Unit?>();
            ExitInteraction = new Interaction<Unit?, Unit?>();
            ShowSettings = new Interaction<GlobalSettingsViewModel, Unit?>();
            ShowBetHistory = new Interaction<BetHistoryViewModel, Unit?>();
            ShowNotification = new Interaction<INotification, Unit?>();
            ShowUserInput = new Interaction<UserInputViewModel, Unit?>();
            saveFile = new Interaction<FilePickerSaveOptions, string>();
            openFile = new Interaction<FilePickerOpenOptions, string>();
            SiteBrowser = new SiteBrowser(_logger);
            BypassSession = new BypassSession(SiteBrowser, _logger);
            BypassSession.Started += BypassSession_Started;
            BypassSession.Finished += BypassSession_Finished;
            SiteBrowser.CaptchaStarting += SiteBrowser_CaptchaStarting;
            SiteBrowser.CaptchaFinished += SiteBrowser_CaptchaFinished;
            tmp.ExecJS = SiteBrowser.ExecuteScriptAsync;
            if (!OperatingSystem.IsLinux())
            {
                // Browser transport is unsupported on Linux (dialog-only flow); logins there
                // always fall back to the direct factory.
                siteClientFactory = new BrowserSiteClientFactory(SiteBrowser, _logger);
                tmp.SiteClientFactory = siteClientFactory;
            }

            tmp.Strategy = new Martingale(_logger);
            LoginVM = ViewModelFactory.Current.Create<LoginViewModel>();
            LoginVM.Site = tmp;
            LoginVM.LoginFinished = LoginFinished;
            LoginVM.ChangeSite += LoginVM_ChangeSite;
            tmp.OnGameChanged += BotIns_OnGameChanged;
            tmp.OnNotification += BotIns_OnNotification;
            tmp.OnSiteAction += BotIns_OnSiteAction;
            tmp.OnSiteBetFinished += BotIns_OnSiteBetFinished;
            tmp.OnStarted += BotIns_OnStarted;
            tmp.OnStopped += BotIns_OnStopped;
            tmp.OnStrategyChanged += BotIns_OnStrategyChanged;
            tmp.OnSiteLoginFinished += BotIns_OnSiteLoginFinished;
            tmp.OnBrowserBypassRequired = Tmp_OnBypassRequired;
            tmp.OnCFCaptchaBypass = Tmp_OnCFCaptchaBypass;
            tmp.OnCodeRequired = Tmp_OnCodeRequired;
            tmp.OnSiteNotify += Tmp_OnSiteNotify;
            tmp.OnSiteError += Tmp_OnSiteError;
            tmp.PropertyChanged += Tmp_PropertyChanged;
            tmp.OnSiteStatsUpdated += Tmp_OnSiteStatsUpdated;
            tmp.OnSessionStatsUpdated += Tmp_OnSessionStatsUpdated;
            tmp.GetStrats();
            BotInstance = tmp;
            botIns.CurrentGame = Bot.Common.Games.Games.Dice;
            _logger.LogDebug("Instance viewmodel created");
            genLiveBetView = ViewModelFactory.Current.Create<GenericLiveBetViewModel>();
        }

        public static string SettingsDirectory { get => UISettings.Portable ? "" : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gambler.Bot"); }

        private void Tmp_OnSiteStatsUpdated(object? sender, StatsUpdatedEventArgs e)
        {
            SiteStatsData.StatsUpdated(botIns.SiteStats);
        }

        private void Tmp_OnSessionStatsUpdated(object? sender, EventArgs e)
        {
            SessionStatsData.StatsUpdated(botIns.Stats);
        }

        private Task<string?> Tmp_OnCodeRequired(string prompt) => Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var question = new ReadEventArgs { Prompt = prompt, DataType = 3, btnoktext = Loc.Text("Common.Ok"), btncanceltext = Loc.Text("Common.Canel") };
            await Read(question);
            return question.Result as string;
        });

        private async Task Tmp_OnCFCaptchaBypass(string e)
        {
            await SiteBrowser.LoadCaptchaPageAsync(e);
        }

       
        private void Tmp_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            // StopOnWin and StopOnLoss have the same names here
            this.RaisePropertyChanged(e.PropertyName);
        }

        private async void LoadAlertSounds()
        {
            _logger.LogDebug("Loading the alert sounds");
            try
            {
                Use(ref _chime, await LoadAlert(UISettings.Settings.ChimeSound, "chime.wav"));
                Use(ref _alarm, await LoadAlert(UISettings.Settings.AlarmSound, "alarm.wav"));
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Could not load the alert sounds");
                // Linux has no VLC package to ship with the app
                if (OperatingSystem.IsLinux() && (e is LibVLCSharp.Shared.VLCException or DllNotFoundException))
                    ConsoleVM.AddLine(Loc.Text("InstanceView.VlcMissing"));
            }
        }

        /// <summary>Puts a loaded sound to use in place of the last one.</summary>
        private void Use(ref AlertSound? current, AlertSound loaded)
        {
            // the bot can close while a sound is loading
            if (_soundsReleased)
            {
                loaded.Dispose();
                return;
            }
            var old = current;
            current = loaded;
            old?.Dispose();
        }

        private async void UiSettings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            try
            {
                if (e.PropertyName == nameof(UISettings.ChimeSound))
                    Use(ref _chime, await LoadAlert(UISettings.Settings.ChimeSound, "chime.wav"));
                else if (e.PropertyName == nameof(UISettings.AlarmSound))
                    Use(ref _alarm, await LoadAlert(UISettings.Settings.AlarmSound, "alarm.wav"));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not change an alert sound");
            }
        }

        /// <summary>Loads the user's own sound, or the app's if there is none or it cannot be played.</summary>
        private async Task<AlertSound> LoadAlert(string? custom, string standard)
        {
            if (!string.IsNullOrWhiteSpace(custom))
            {
                try
                {
                    return await LoadSound(custom);
                }
                catch (Exception e)
                {
                    _logger.LogError(e, "Could not load the alert sound {File}", custom);
                    ConsoleVM.AddLine(Loc.Text("InstanceView.SoundFailed", custom, e.Message));
                }
            }
            // the app's own folder need not be the current directory
            return await LoadSound(Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds", standard));
        }

        private Task<AlertSound> LoadSound(string file) =>
            AlertSound.LoadAsync(file, error => _logger.LogError("Alert sound {File}: {Error}", file, error));

        private void ReleaseAlertSounds()
        {
            _soundsReleased = true;
            _chime?.Dispose();
            _alarm?.Dispose();
            _chime = null;
            _alarm = null;
        }

        private void LoginVM_ChangeSite(object? sender, EventArgs e)
        {
            ChangeSite();
        }

        public List<string> Languages { get; set; }

        void GetLanguages()
        {
            _logger.LogDebug("Getting languages");
            Languages = new List<string>();
            Languages.Add("en-US");
            Languages.Add("af-ZA");
            Languages.Add("nl-NL");
            Languages.Add("zh-CN");
            Languages.Add("hi-IN");
            Languages.Add("es-ES");
            Languages.Add("ar-SA");
            Languages.Add("fr-FR");
            Languages.Add("bn-BD");
            Languages.Add("pt-BR");
            Languages.Add("ru-RU");
            Languages.Add("id-ID");
            Languages.Add("ur-PK");
            Languages.Add("de-DE");
            Languages.Add("ja-JP");
            Languages.Add("mr-IN");
            Languages.Add("vi-VN");
            Languages.Add("te-IN");
            Languages.Add("ha-NG");
            Languages.Add("tr-TR");
            Languages.Add("sw-KE");
            Languages.Add("fil-PH");
            Languages.Add("ta-IN");
            Languages.Add("fa-IR");
            /*var langs = App.Current.Resources.MergedDictionaries;
var langs2 = langs.Where(x => x.Source?.OriginalString?.Contains("/Lang/") ?? false).ToList();*/
        }

        public void SetLanguage(string newLanguage)
        {
            Loc.Use(App.Current, newLanguage);
            // the texts that are put together in code
            SiteStatsData.RaisePropertyChanged(nameof(SiteStatsData.TabName));
        }

        private void TmrStats_Tick(object? sender, EventArgs e)
        {
            if (botIns.Running)
            {
                SessionStatsData.StatsUpdated(botIns.Stats);
                SiteStatsData.StatsUpdated(botIns.SiteStats);
            }
        }

        private void SetGameVM(Bot.Common.Games.Games? game, bool force =false)
        {
            iLiveBet tmpLive = null;
            if (game == null )
                LiveBets = genLiveBetView;

            if (LivebetVMs.ContainsKey(game?? Bot.Common.Games.Games.Dice))
                tmpLive = LivebetVMs[botIns.CurrentGame];

            if (tmpLive == null)
            {
                switch (game)
                {
                    case Bot.Common.Games.Games.Roulette:
                    case Bot.Common.Games.Games.Plinko:
                        break;
                    case
                        Bot.Common.Games.Games.Dice:
                        {
                            LivebetVMs[game??default] = ViewModelFactory.Current.Create<DiceLiveBetViewModel>();
                            tmpLive = LivebetVMs[game ?? default];
                            break;
                        }
                    case
                    Bot.Common.Games.Games.Twist:
                        {
                            LivebetVMs[game ?? default] = ViewModelFactory.Current.Create<TwistLiveBetViewModel>();
                            tmpLive = LivebetVMs[game ?? default];

                            break;
                        }
                    case
                        Bot.Common.Games.Games.Limbo:
                        LivebetVMs[game ?? default] = ViewModelFactory.Current.Create<LimboLiveBetViewModel>();
                        tmpLive = LivebetVMs[game ?? default];

                        break;
                    case Bot.Common.Games.Games.Crash:
                        LivebetVMs[game ?? default] = ViewModelFactory.Current.Create<CrashLiveBetViewModel>();
                        tmpLive = LivebetVMs[game ?? default];
                        break;
                    case Bot.Common.Games.Games.HiLo:
                        LivebetVMs[game ?? default] = ViewModelFactory.Current.Create<HiLoLiveBetViewModel>();
                        tmpLive = LivebetVMs[game ?? default];
                        break;
                    case Bot.Common.Games.Games.RangeDice:
                             LivebetVMs[game ?? default] = ViewModelFactory.Current.Create<RangeDiceLiveBetViewModel>();
                        tmpLive = LivebetVMs[game ?? default];

                        break;

                }
            }
            if (SelectedView != null && (SelectedView!= game || force))
            {
                _selectedView = game;
                LiveBets = tmpLive;
            }
            else if (LiveBets == null)
                LiveBets = genLiveBetView;
        }

        // The manual bet panels by game, kept so that switching games does not lose what was entered.
        readonly Dictionary<Bot.Common.Games.Games, iPlaceBet> manualBetPanels = new();

        /// <summary>Shows the current game's manual bet panel, with the current site's settings.</summary>
        private void ShowManualBetPanel()
        {
            var game = botIns.CurrentGame;
            if (!manualBetPanels.TryGetValue(game, out iPlaceBet panel))
            {
                manualBetPanels[game] = panel = iPlaceBet.GetFromGame(game, _logger);
                if (panel != null)
                    panel.PlaceBet += PlaceBetVM_PlaceBet;
            }
            if (panel != null)
                panel.GameSettings = botIns.GetCurrentSite()?.GetGameSettings(game);
            LastManualBet = null; // it was about another game or site
            if (PlaceBetVM != panel)
                PlaceBetVM = panel;
        }

        private void BotIns_OnGameChanged(object? sender, EventArgs e)
        {
            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Invoke(() => BotIns_OnGameChanged(sender, e));
                return;
            }
            ShowManualBetPanel();
            SetGameVM(botIns.CurrentGame);
            AdvancedSettingsVM.GameChanged(botIns.CurrentGame);
            if (StrategyVM != null)
                StrategyVM.GameChanged(botIns.CurrentGame, botIns?.GetCurrentSite()?.GetGameSettings(botIns.CurrentGame));
            setTitle();
            this.RaisePropertyChanged(nameof(CurrentGame));
        }

        private void BotIns_OnNotification(object? sender, NotificationEventArgs e)
        {
            switch (e.NotificationTrigger.Action)
            {
                case TriggerAction.Alarm:
                    PlaySound(_alarm);
                    break;
                case TriggerAction.Chime:
                    PlaySound(_chime);
                    break;
                case TriggerAction.Email:
                    break;
                case TriggerAction.Popup:
                    Avalonia.Controls.Notifications.Notification notification = new Avalonia.Controls.Notifications.Notification(
                        TriggerTexts.Describe(e.NotificationTrigger),
                        TriggerTexts.Describe(e.NotificationTrigger),
                        NotificationType.Information);

                    NotificationAsync(notification);
                    break;
            }
        }


        async Task NotificationAsync(INotification notification) { await ShowNotification.Handle(notification); }

        private void BotIns_OnSiteAction(object sender, GenericEventArgs e)
        {
            LastAction = e.Message;
            ConsoleVM.AddLine(e.Message);
        }

        private void BotIns_OnSiteBetFinished(object sender, BetFinisedEventArgs e)
        {
            if (e.NewBet == null)
                return;
            try
            {
                // copied here, on the betting thread, while they match this bet; shown later, never waited on
                SiteStatsData.StatsUpdated(botIns.SiteStats);
                SessionStatsData.StatsUpdated(botIns.Stats);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "BetFinished stats update failed");
            }
            decimal? maxRoll = (botIns?.GetCurrentSite() as iDice)?.DiceSettings?.MaxRoll;
            ShowBet(e.NewBet, maxRoll);
        }

        /// <summary>The chart and bet lists: one trip to the UI thread per bet.</summary>
        void ShowBet(Bot.Common.Games.Bet bet, decimal? maxRoll)
        {
            if (UiThread.Redirect(() => ShowBet(bet, maxRoll)))
                return;
            try
            {
                ChartData.AddBet(bet, maxRoll);
                genLiveBetView.AddBet(bet);
                if (LivebetVMs.TryGetValue(bet.Game, out var liveBetVM))
                    liveBetVM.AddBet(bet);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "BetFinished handler failed");
            }
        }

        private void BotIns_OnSiteLoginFinished(object sender, LoginFinishedEventArgs e)
        {
            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Post(() => BotIns_OnSiteLoginFinished(sender, e));
                return;
            }
            SiteStatsData.Stats = e.Stats;
            SiteStatsData.RaisePropertyChanged(nameof(SiteStatsData.Stats));
            this.RaisePropertyChanged(nameof(LoggedIn));
            this.RaisePropertyChanged(nameof(NotLoggedIn));
            // Sites can add game modes during login (e.g. DuckDice bonuses/TLEs), so refresh the dropdown.
            RefreshGameModes();
            setCanResume();
            setCanStart();
            setTitle();
        }

        void RefreshGameModes()
        {
            ShowGameMode = botIns.GetCurrentSite()?.GameModes.Count > 1;
            this.RaisePropertyChanged(nameof(GameModes));
            this.RaisePropertyChanged(nameof(SelectedGameMode));
            this.RaisePropertyChanged(nameof(CurrentCurrency));
        }

        void PlaySound(AlertSound? sound)
        {
            if (sound != null)
                sound.Play();
            else
                _logger.LogWarning("Attempted to play a sound that is not loaded.");
        }

        private void BotIns_OnStarted(object? sender, EventArgs e)
        {
            SessionStatsData.Stats = botIns.Stats;
            SessionStatsData.RaisePropertyChanged(nameof(SessionStatsData.Stats));
            this.RaisePropertyChanged(nameof(Running));
            this.RaisePropertyChanged(nameof(Stopped));
            setCanResume();
            setCanStart();
            setTitle();
            tmrStats.Start();
        }

        private void BotIns_OnStopped(object? sender, GenericEventArgs e)
        {
            //if (!Dispatcher.CheckAccess())
            //    Dispatcher.Invoke(new Action<object, Gambler.Bot.Core.Sites.GenericEventArgs>(BotIns_OnStopped), sender, e);
            //else
            //{
            //    bbtnSimulator.IsEnabled = true;
            //    StatusBar.Content = $"Stopping: {e.Message}";
            //    btcStart.IsEnabled = true;
            //    btnResume.IsEnabled = true;

            //}
            StatusMessage = Loc.Text("InstanceView.StoppedBecause", Loc.Message(e.Message));
            SiteStatsData.StatsUpdated(botIns.SiteStats);
            SessionStatsData.StatsUpdated(botIns.Stats);
            this.RaisePropertyChanged(nameof(Running));
            this.RaisePropertyChanged(nameof(Stopped));
            setCanResume();
            setCanStart();
            setTitle();
            tmrStats.Stop();
        }

        private void BotIns_OnStrategyChanged(object? sender, EventArgs e)
        {
            AdvancedSettingsVM.BetSettings = botIns.BetSettings;
            ResetSettingsVM.BetSettings = botIns.BetSettings;
            TriggersVM.SetTriggers(botIns.BetSettings?.Triggers);
            // the view model marked [EditsStrategy] for the strategy's type, if there is one
            IStrategy tmpStrat = BotInstance.Strategy == null ? null
                : StrategyEditors.EditorFor(BotInstance.Strategy.GetType()) is Type editor ? ViewModelFactory.Current.Create(editor) as IStrategy : null;
            if (tmpStrat is ChainReactionViewModel chainReaction)
                chainReaction.IsBetting = () => botIns.Running;
            if (tmpStrat is ProgrammerModeViewModel programmer)
                programmer.OpenLibrary = () => ScriptLibrary(programmer.FileExtension);
            if (tmpStrat != null)
            {
                tmpStrat.SetStrategy(BotInstance.Strategy);
                tmpStrat.GameChanged(BotInstance.CurrentGame, botIns?.GetCurrentSite()?.GetGameSettings(BotInstance.CurrentGame));
            }
            if (BotInstance.Strategy is IProgrammerMode prog)
            {
                ConsoleVM.Strategy = prog;
                prog.OnAlarm -= Prog_OnAlarm;
                prog.OnAlarm += Prog_OnAlarm;
                prog.OnChing -= Prog_OnChing;
                prog.OnChing += Prog_OnChing;
                prog.OnExportSim -= Prog_OnExportSim;
                prog.OnExportSim += Prog_OnExportSim;
                prog.OnPrint -= Prog_OnPrint;
                prog.OnPrint += Prog_OnPrint;
                prog.OnRead -= Prog_OnRead;
                prog.OnRead += Prog_OnRead;
                prog.OnReadAdv -= Prog_OnReadAdv;
                prog.OnReadAdv += Prog_OnReadAdv;
                prog.OnRunSim -= Prog_OnRunSim;
                prog.OnRunSim += Prog_OnRunSim;
                prog.OnScriptError -= Prog_OnScriptError;
                prog.OnScriptError += Prog_OnScriptError;
            }
            else
            {
                ConsoleVM.Strategy = null;
            }
            StrategyVM?.Dispose();
            StrategyVM = tmpStrat;
            this.RaisePropertyChanged(nameof(SelectedStrategy));
            setTitle();
        }

        private void Prog_OnScriptError(object? sender, PrintEventArgs e) { ConsoleVM.AddLine(e.Message); }

        private void Prog_OnRunSim(object? sender, RunSimEventArgs e)
        {
            if (simControl?.Running ?? false)
            {
                ConsoleVM.AddLine(Loc.Text("Common.Simulation.AlreadyRunning"));
            }
            else
            {
                simControl = simControl ?? ViewModelFactory.Current.Create<SimulationViewModel>();
                simControl.Bot = BotInstance;
                simControl.CanStart += SimControl_CanStart;
                simControl.NumberOfBets = e.Bets;
                simControl.StartingBalance = e.Balance;
                simControl.Log = e.WriteLog;
                simControl.StartCommand.Execute(null);
            }
        }

        private void Prog_OnReadAdv(object? sender, ReadEventArgs e)
        {
            if (!Dispatcher.UIThread.CheckAccess())
            {
                Dispatcher.UIThread.Invoke(() => Prog_OnReadAdv(sender, e));
                return;
            }
            using (var source = new CancellationTokenSource())
            {
                Read(e).ContinueWith(t => source.Cancel(), TaskScheduler.FromCurrentSynchronizationContext());
                Dispatcher.UIThread.MainLoop(source.Token);
            }
        }

        bool WaitForInput = false;

        private void Prog_OnRead(object? sender, ReadEventArgs e)
        {
            if (!Dispatcher.UIThread.CheckAccess() )
            {
                Dispatcher.UIThread.Invoke(() => Prog_OnRead(sender,e));
                return;
            }
            if (e.DataType == 0)
            {
                e.btncanceltext = Loc.Text("Common.No");
                e.btnoktext = Loc.Text("Common.Yes");
            }
            else
            {
                e.btncanceltext = Loc.Text("Common.Canel");
                e.btnoktext = Loc.Text("Common.Ok");
            }
            using (var source = new CancellationTokenSource())
            {
                Read(e).ContinueWith(t => source.Cancel(), TaskScheduler.FromCurrentSynchronizationContext());
                Dispatcher.UIThread.MainLoop(source.Token);
            }
        }

        public async Task Read(ReadEventArgs e)
        {
            try
            {
                
                UserInputViewModel tmp = ViewModelFactory.Current.Create<UserInputViewModel>();
                tmp.Args = e;

                await ShowUserInput.Handle(tmp);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reading user input");
                ConsoleVM.AddLine(Loc.Text("InstanceView.InputFailed", ex.Message));
            }
        }

        private void Prog_OnPrint(object? sender, PrintEventArgs e) { ConsoleVM.AddLine(e.Message); }

        private void Prog_OnExportSim(object? sender, ExportSimEventArgs e)
        {
            if (simControl == null)
            {
                ConsoleVM.AddLine(Loc.Text("Common.Simulation.NoneToExport"));
                return;
            }
            if (simControl.Running)
            {
                ConsoleVM.AddLine(Loc.Text("Common.Simulation.ExportRunning"));
                return;
            }
            if (simControl.CurrentSimulation == null)
            {
                ConsoleVM.AddLine(Loc.Text("Common.Simulation.NoneToExport"));
                return;
            }
            if (!simControl.Log)
            {
                ConsoleVM.AddLine(Loc.Text("Common.Simulation.ExportNoLog"));
                return;
            }
            simControl.Save(e.FileName);
        }

        private void Prog_OnChing(object? sender, EventArgs e) { PlaySound(_chime); }

        private void Prog_OnAlarm(object? sender, EventArgs e) { PlaySound(_alarm); }

        void ChangeSite()
        {
            botIns.StopStrategy(Loc.Text("Stop.LoggingOut"));
            botIns.Disconnect();
            ShowSites = true;

            this.RaisePropertyChanged(nameof(LoggedIn));
            this.RaisePropertyChanged(nameof(NotLoggedIn));
        }

        public async Task Exit() { await ExitInteraction.Handle(null); }

        void LoadInstanceSettings(string FileLocation)
        {
            string Settings = string.Empty;
            using (StreamReader sr = new StreamReader(FileLocation))
            {
                Settings = sr.ReadToEnd();
            }
            InstanceSettings tmp = JsonSerializer.Deserialize<InstanceSettings>(Settings);
            //botIns.ga

            if (LoginVM != null)
            {
                LoginVM.SelectedConnectionMode = LoginVM.ConnectionModes.Contains(tmp.ConnectionMode)
                    ? tmp.ConnectionMode
                    : LoginViewModel.DirectMode;
            }

            var tmpsite = Classes.AutoBet.Sites.FirstOrDefault(m => m.Name == tmp.Site);
            if (tmpsite != null)
            {
                ShowSites = false;
                SiteChanged(tmpsite, tmp.Currency, tmp.Game);
            }
            else
            {
                ShowSites = true;
            }
            if (tmp.Game != null)
                botIns.CurrentGame = Enum.Parse<Bot.Common.Games.Games>(tmp.Game);
        }

        private void LoginFinished(bool ChangeScreens)
        {
            if (ChangeScreens)
            {
                ShowSites = false;
            }
        }

        void LogOut()
        {
            botIns.StopStrategy(Loc.Text("Stop.LoggingOut"));
            botIns.Disconnect();
            ShowLogin();
            this.RaisePropertyChanged(nameof(LoggedIn));
            this.RaisePropertyChanged(nameof(NotLoggedIn));
        }

        async Task Open()
        {
            var result = await OpenFileInteraction.Handle(new FilePickerOpenOptions
            {
                FileTypeFilter = new List<FilePickerFileType> { new FilePickerFileType("json") { Patterns = new List<string>() { $"*.json" } } },
                Title = Loc.Text("InstanceView.OpenSettings"),
            });

            if (File.Exists(result))
            {
                SelectedStrategyFile = null;
                await LoadBetSettings(result);
            }
        }

        /// <summary>Loads bet settings from a file. Tells the user and returns false if that fails.</summary>
        async Task<bool> LoadBetSettings(string file)
        {
            try
            {
                botIns.LoadBetSettings(file);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.ToString());
                await MessageBox.Show(
    Loc.Text("InstanceView.ImportFailed"),
    Loc.Text("InstanceView.ImportFailed.Title"),
    MessageBoxButtons.OK);
                return false;
            }
        }

        #region Quick switch

        public Interaction<FolderPickerOpenOptions, string?> OpenFolderInteraction { get; } = new();
        public ICommand RefreshStrategyFilesCommand { get; }
        public ICommand ChooseStrategyFolderCommand { get; }

        IReadOnlyList<string> strategyFiles = Array.Empty<string>();
        /// <summary>The bet settings in the user's folder.</summary>
        public IReadOnlyList<string> StrategyFiles
        {
            get => strategyFiles;
            private set => this.RaiseAndSetIfChanged(ref strategyFiles, value);
        }

        string? selectedStrategyFile;
        /// <summary>Choosing a file loads its bet settings. Null once the settings come from anywhere else.</summary>
        public string? SelectedStrategyFile
        {
            get => selectedStrategyFile;
            set
            {
                if (selectedStrategyFile == value)
                    return;
                this.RaiseAndSetIfChanged(ref selectedStrategyFile, value);
                if (value != null)
                    _ = SwitchTo(value);
            }
        }

        async Task SwitchTo(string file)
        {
            if (botIns.Running || !await LoadBetSettings(Path.Combine(UISettings.Settings.StrategyFolder ?? "", file)))
                // posted: the list is still handling the choice
                Dispatcher.UIThread.Post(() => SelectedStrategyFile = null);
        }

        void RefreshStrategyFiles()
        {
            SelectedStrategyFile = null;
            try
            {
                StrategyFiles = StrategyFolder.Files(UISettings.Settings.StrategyFolder);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Could not read the strategy folder");
                StrategyFiles = Array.Empty<string>();
            }
        }

        async Task ChooseStrategyFolder()
        {
            string? folder = await OpenFolderInteraction.Handle(new FolderPickerOpenOptions { Title = Loc.Text("InstanceView.StrategyFolder") });
            if (folder == null)
                return;
            UISettings.Settings.StrategyFolder = folder;
            RefreshStrategyFiles();
        }

        #endregion

        private async void PlaceBetVM_PlaceBet(object? sender, PlaceBetEventArgs e)
        {
            // one at a time: a double click must not bet twice
            if (!CanPlaceBet)
                return;
            PlacingBet = true;
            LastManualBet = null;
            try
            {
                var bet = await botIns.PlaceBet(e.NewBet);
                LastManualBet = bet == null ? ManualBetResult.Failed(null) : ManualBetResult.Of(bet);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Manual bet failed");
                LastManualBet = ManualBetResult.Failed(ex.Message);
            }
            finally
            {
                PlacingBet = false;
            }
        }

        private bool placingBet;
        /// <summary>A bet placed by hand is waiting for the site.</summary>
        public bool PlacingBet { get => placingBet; private set { placingBet = value; this.RaisePropertyChanged(); } }

        private ManualBetResult? lastManualBet;
        public ManualBetResult? LastManualBet { get => lastManualBet; private set { lastManualBet = value; this.RaisePropertyChanged(); } }

        public bool CanPlaceBet => LoggedIn && !Running && !PlacingBet && PlaceBetVM != null;

        void Resume() { botIns.Resume(); }

        async Task Save()
        {
            var result = await SaveFileInteraction.Handle(new FilePickerSaveOptions
            {
                DefaultExtension = ".json",
                ShowOverwritePrompt = true,
                FileTypeChoices = new List<FilePickerFileType> { new FilePickerFileType(Loc.Text("InstanceView.BetSettings")) { Patterns = new List<string>() { $"*.json" } } },
                Title = Loc.Text("InstanceView.SaveSettings"),
                SuggestedFileName = $"NewScript.json"

            });
            if (result == null)
                return;
            TakeOverEdits();
            botIns.SaveBetSettings(result);
        }

        /// <summary>
        /// Puts what the strategy's editor shows in the strategy before it is saved to a file. Not while
        /// betting: that would change the running strategy. Scripts have a file and a save button of their own.
        /// </summary>
        void TakeOverEdits()
        {
            if (!botIns.Running && StrategyVM is not ProgrammerModeViewModel)
                StrategyVM?.Saving();
        }

        void ManualBet()
        {
            PlaceBetVM?.BetCommand();
        }

        void SaveINstanceSettings(string FileLocation)
        {
            if (Path.GetDirectoryName(FileLocation) != string.Empty && !Directory.Exists(Path.GetDirectoryName(FileLocation)))
                Directory.CreateDirectory(Path.GetDirectoryName(FileLocation));
            string Settings = JsonSerializer.Serialize<InstanceSettings>(
                new InstanceSettings
                {
                    Site = botIns.SiteName,
                    AutoLogin = false,
                    Game = botIns.CurrentGame.ToString(),
                    Currency = botIns.CurrentCurrency,
                    ConnectionMode = LoginVM?.SelectedConnectionMode ?? LoginViewModel.DirectMode
                });
            File.WriteAllText(FileLocation, Settings);
        }

        private void SelectSite_SelectedSiteChanged(object? sender, Gambler.Bot.Core.Helpers.SitesList e)
        {
            if (sender is SelectSiteViewModel selectSiteViewModel)
            {
                SiteChanged(e, e.SelectedCurrency?.Name, e.SelectedGame?.Name, !selectSiteViewModel.BypassLogIn);
            }
            if (SiteStatsData != null)
                SiteStatsData.SiteName = botIns?.SiteName;
        }

        private void SessionStatsData_OnResetStats(object? sender, EventArgs e)
        {
            botIns.ResetStats();
            SessionStatsData.StatsUpdated(botIns.Stats);
        }

        void setCanResume()
        {
            CanResume = ((botIns?.LoggedIn ?? false) &&
                botIns.Strategy != null &&
                !botIns.Running &&
                !botIns.RunningSimulation &&
                botIns.MostRecentBet != null);
        }
        void setCanStart()
        {
            CanStart = ((botIns?.LoggedIn ?? false) &&
                botIns.Strategy != null &&
                !botIns.Running &&
                !botIns.RunningSimulation);
        }

        void SetStrategy(string name)
        {
            if (botIns.Strategy.StrategyName != name && !string.IsNullOrWhiteSpace(BetSettingsFile))
            {
                SelectedStrategyFile = null;
                StrategyVM?.Saving();

                botIns.SaveBetSettings(BetSettingsFile);
                var Settings = botIns.LoadBetSettings(BetSettingsFile, false);
                IEnumerable<PropertyInfo> Props = Settings.GetType()
                    .GetProperties()
                    .Where(m => typeof(BaseStrategy).IsAssignableFrom(m.PropertyType));
                BaseStrategy newStrat = null;
                foreach (PropertyInfo x in Props)
                {
                    BaseStrategy strat = (BaseStrategy)x.GetValue(Settings);
                    if (strat != null)
                    {
                        PropertyInfo StratNameProp = strat.GetType().GetProperty("StrategyName");
                        string nm = (string)StratNameProp.GetValue(strat);
                        if (nm == name)
                        {
                            newStrat = strat;
                            break;
                        }
                    }
                }
                if (newStrat == null)
                {
                    newStrat = Activator.CreateInstance(botIns.Strategies[name]) as BaseStrategy;
                }
                botIns.Strategy = newStrat;
            }
        }

        void setTitle()
        {
            Title = $"{botIns?.SiteName} - {botIns?.CurrentGame.ToString()} - {botIns?.Strategy?.StrategyName} ({(Running ? "Running" : "Sopped")}";
        }

        async Task ShowLogin()
        {
            try
            {
                //LoginVM.Site = botIns;
                LoginVM.RefreshParams();
                LoginVM.LoginFinished = LoginFinished;
            }
            catch (Exception e)
            {
            }
        }

        SimulationViewModel simControl;

        async Task Simulate()
        {
            if (!(simControl?.Running ?? false))
            {
                simControl = ViewModelFactory.Current.Create<SimulationViewModel>();
                simControl.Bot = botIns;
                simControl.CanStart += SimControl_CanStart;
                await ShowSimulation.Handle(simControl);
            }
            else
            {
                await MessageBox.Show(
                    Loc.Text("Common.Simulation.WaitForOther"),
                    Loc.Text("Common.Simulation.WaitForOther.Title"));
            }
        }

        async Task StreakTable()
        {
            var streakTable = ViewModelFactory.Current.Create<StreakTableViewModel>();
            streakTable.Bot = botIns;
            streakTable.CanStart += StreakTable_CanStart;
            await ShowStreakTable.Handle(streakTable);
        }

        /// <param name="extension">Of the files of the language to list, or null for every language.</param>
        async Task ScriptLibrary(string? extension = null)
        {
            var library = ViewModelFactory.Current.Create<ScriptLibraryViewModel>();
            library.StartExtension = extension;
            library.OpenScript = OpenLibraryScript;
            await ShowScriptLibrary.Handle(library);
        }

        /// <summary>Opens a script from the library in programmer mode, and offers to simulate it first.</summary>
        async Task<bool> OpenLibraryScript(string strategy, string path)
        {
            if (!ShowBot || botIns.Running || botIns.RunningSimulation || (simControl?.Running ?? false))
                return false;
            if (SelectedStrategy != strategy)
                SetStrategy(strategy);
            if (SelectedStrategy != strategy || StrategyVM is not ProgrammerModeViewModel editor)
                return false;
            editor.OpenFile(path);

            static string Text(string key)
                => Avalonia.Application.Current?.TryGetResource("Localization.Common.ScriptLibrary." + key, null, out object? text) == true && text is string s ? s : key;
            var answer = await MessageBox.Show(Text("Opened"), Text("Title"), MessageBoxImage.Warning,
                new MessageBoxButton(Text("OpenSimulator"), MessageBoxResult.Yes, true), new MessageBoxButton(Text("Later"), MessageBoxResult.No));
            if (answer == MessageBoxResult.Yes)
                await Simulate();
            return true;
        }

        async Task HistoricCharts()
        {
            var charts = ViewModelFactory.Current.Create<HistoricChartsViewModel>(botIns);
            await ShowHistoricCharts.Handle(charts);
            await charts.LoadFilterOptions();
        }

        private void StreakTable_CanStart(object? sender, CanSimulateEventArgs e)
        {
            e.CanSimulate = !BotInstance.Running &&
                BotInstance.GetCurrentSite() != null &&
                BotInstance.Strategy != null;
        }

        private void SimControl_CanStart(object? sender, CanSimulateEventArgs e)
        {
            e.CanSimulate = !BotInstance.Running &&
                BotInstance.CurrentGame != null &&
                BotInstance.SiteName != null &&
                BotInstance.Strategy != null &&
                !(simControl?.Running ?? false);
        }

        public async Task RollVerifier()
        {
            // created directly: the site can be null, and the factory matches arguments by type
            RollVerifierViewModel simControl = new RollVerifierViewModel(
                _logger,
                BotInstance?.GetCurrentSite(),
                BotInstance?.CurrentGame ?? Bot.Common.Games.Games.Dice);

            await ShowRollVerifier.Handle(simControl);
        }

        void SiteChanged(SitesList SiteName, string currency, string game, bool showLogin = true)
        {
            botIns.SetSite(SiteName);
            if (currency != null && Array.IndexOf(botIns.Currencies, currency) >= 0)
                botIns.CurrentCurrency = currency;
            object curGame = Bot.Common.Games.Games.Dice;
            if (game != null &&
                Enum.TryParse(typeof(Bot.Common.Games.Games), game, out curGame) &&
                Array.IndexOf(botIns.SiteGames, (Bot.Common.Games.Games)curGame) >= 0)
                botIns.CurrentGame = (Bot.Common.Games.Games)curGame;
            ShowManualBetPanel();
            string tmpCurrency = CurrentCurrency;
            var tmpGame = botIns.CurrentGame;
            this.RaisePropertyChanged(nameof(Currencies));
            CurrentCurrency = tmpCurrency;
            this.RaisePropertyChanged(nameof(Games));
            CurrentGame = tmpGame;
            //this.RaisePropertyChanged(nameof(CurrentCurrency));
            //this.RaisePropertyChanged(nameof(CurrentGame));
            this.RaisePropertyChanged(nameof(SiteName));
            ShowLogin();
            /*if (showLogin)
               //.Wait();
            else*/
            ShowSites = false;
            RefreshGameModes();
        }

        void Start()
        {
            if (!botIns.Running)
            {
                StrategyVM?.Saving();
                botIns.SaveBetSettings(BetSettingsFile);
                botIns.Start();
            }
        }

        void Stop() { botIns.StopStrategy(Loc.Text("Stop.Button")); }

        /// <summary>Stop at the next win; can be taken back until then.</summary>
        public bool StopOnWin
        {
            get => botIns?.StopOnWin ?? false;
            set => botIns.StopOnWin = value;
        }

        /// <summary>Stop at the next loss; can be taken back until then.</summary>
        public bool StopOnLoss
        {
            get => botIns?.StopOnLoss ?? false;
            set => botIns.StopOnLoss = value;
        }

        private async Task<BrowserConfig> Tmp_OnBypassRequired(BypassRequiredArgs e)
        {
            return await BypassSession.StartAsync(e);
        }

        private void Tmp_OnSiteError(object sender, Bot.Common.Events.ErrorEventArgs e)
        {
            if (UiThread.Redirect(() => Tmp_OnSiteError(sender, e)))
                return;
            StatusMessage = Loc.Message(e.Message);
            ConsoleVM.AddLine(StatusMessage);
        }

        private void Tmp_OnSiteNotify(object sender, GenericEventArgs e)
        {
            if (UiThread.Redirect(() => Tmp_OnSiteNotify(sender, e)))
                return;
            StatusMessage = Loc.Message(e.Message);
            ConsoleVM.AddLine(StatusMessage);
        }

        public void LoadSettings(string Name)
        {
            try
            {
               
                InstanceName = Name;
                //load bet settings
                BetSettingsFile = Path.Combine(SettingsDirectory, Name + ".betset");

                InstanceSettingsFile = Path.Combine(SettingsDirectory, Name + ".siteset");
                if (File.Exists(InstanceSettingsFile))
                {
                    LoadInstanceSettings(InstanceSettingsFile);
                }
                else
                {
                    ShowSites = true;
                }
                if (!File.Exists(BetSettingsFile))
                {
                    //botIns.BetSettings = new Gambler.Bot.Strategies.AutoBet.BetSettings();
                    botIns.BetSettings = new InternalBetSettings();
                    botIns.Strategy = new Gambler.Bot.Strategies.Strategies.Martingale(_logger);
                    botIns.SaveBetSettings(BetSettingsFile);
                }
                botIns.LoadBetSettings(BetSettingsFile);
                this.RaisePropertyChanged(nameof(SelectedStrategy));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex.ToString());
            }

            //if password is available, log in.
            //do all of this async to the gui somewhow?
        }

        /// <summary>
        /// Ends betting, saves everything and releases the site and browser. The UI thread stays free
        /// meanwhile: in browser mode the result of the bet in flight arrives on it.
        /// </summary>
        public async Task CloseAsync()
        {
            botIns.StopStrategy(Loc.Text("Stop.Closing"));
            try
            {
                await botIns.CloseStorageAsync(grace: TimeSpan.FromSeconds(10), disconnectLimit: TimeSpan.FromSeconds(10));
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Closing bet storage failed");
            }
            await botIns.CloseNotificationsAsync(TimeSpan.FromSeconds(3));
            ReleaseAndSaveSettings();
        }

        /// <summary>As <see cref="CloseAsync"/>, but blocks and waits less: for when the computer shuts down.</summary>
        public void CloseNow()
        {
            botIns.StopStrategy(Loc.Text("Stop.Closing"));
            try
            {
                if (!Task.Run(() => botIns.CloseStorageAsync(grace: TimeSpan.FromSeconds(1), disconnectLimit: TimeSpan.FromSeconds(2))).Wait(TimeSpan.FromSeconds(20)))
                    _logger.LogWarning("Bet storage did not finish writing before the app closed.");
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Closing bet storage failed");
            }
            ReleaseAndSaveSettings();
        }

        void ReleaseAndSaveSettings()
        {
            botIns.Disconnect();
            siteClientFactory?.Dispose();
            BypassSession?.Dispose();
            SiteBrowser?.Dispose();
            ReleaseAlertSounds();
            if (!UISettings.Resetting)
            {
                TakeOverEdits();
                botIns.SaveBetSettings(Path.Combine(BetSettingsFile));
                botIns.SavePersonalSettings(PersonalSettingsFile);
                SaveINstanceSettings(Path.Combine(InstanceSettingsFile));
            }
        }

        bool uiSettingsWatched;

        internal void Loaded()
        {            
            // not in the constructor: the UI settings file is read after that
            if (!uiSettingsWatched)
            {
                uiSettingsWatched = true;
                UISettings.Settings.PropertyChanged += UiSettings_PropertyChanged;
                LoadAlertSounds();
                RefreshStrategyFiles();
            }
            //botIns.GetStrats();
            this.RaisePropertyChanged(nameof(Strategies));
            PersonalSettingsFile = Path.Combine(SettingsDirectory, "PersonalSettings.json");
            
            if (!File.Exists(PersonalSettingsFile))
            {
                botIns.PersonalSettings = PersonalSettings.Default();
                botIns.SavePersonalSettings(PersonalSettingsFile);
            }
            botIns.LoadPersonalSettings(PersonalSettingsFile);
            _ = UnlockStorage();
            LoadSettings("default");
            this.RaisePropertyChanged(nameof(Currencies));
            this.RaisePropertyChanged(nameof(Games));
            this.RaisePropertyChanged(nameof(CurrentCurrency));
            this.RaisePropertyChanged(nameof(CurrentGame));
        }

        /// <summary>Asks for the password of an encrypted storage connection string until it opens or the user cancels.</summary>
        async Task UnlockStorage()
        {
            while (botIns.StorageLocked)
            {
                var question = new ReadEventArgs { Prompt = Loc.Text("Common.StoragePassword"), DataType = 4, btnoktext = Loc.Text("Common.Ok"), btncanceltext = Loc.Text("Common.Canel") };
                await Read(question);
                if (question.Result is not string password || password.Length == 0)
                    return;
                botIns.StoragePassword = password;
                botIns.OpenSavedStorage();
            }
        }

        public AdvancedViewModel AdvancedSettingsVM { get; set; }// = new AdvancedViewModel();

        public ConsoleViewModel ConsoleVM { get; set; }// = new AdvancedViewModel();

        public Classes.AutoBet? BotInstance
        {
            get => botIns;
            set
            {
                botIns = value;
                this.RaisePropertyChanged();
            }
        }

        public SiteBrowser SiteBrowser { get; }

        public BypassSession BypassSession { get; }

        private bool _browserDisclaimerVisible;
        public bool BrowserDisclaimerVisible
        {
            get => _browserDisclaimerVisible;
            set { _browserDisclaimerVisible = value; this.RaisePropertyChanged(); }
        }

        private string _browserDisclaimerText = string.Empty;
        public string BrowserDisclaimerText
        {
            get => _browserDisclaimerText;
            set { _browserDisclaimerText = value; this.RaisePropertyChanged(); }
        }

        private bool _showBrowserButtons;
        public bool ShowBrowserButtons
        {
            get => _showBrowserButtons;
            set { _showBrowserButtons = value; this.RaisePropertyChanged(); }
        }

        private int _browserTabIndex;
        public int BrowserTabIndex
        {
            get => _browserTabIndex;
            set { _browserTabIndex = value; this.RaisePropertyChanged(); }
        }

        /// <summary>
        /// Attaches the hosting view's <see cref="Avalonia.Controls.NativeWebView"/> to the
        /// browser (non-Linux only, one-shot).
        /// </summary>
        public void AttachWebView(Avalonia.Controls.NativeWebView webview)
        {
            SiteBrowser.AttachWebView(webview);
        }

        private void BypassSession_Started(object? sender, BypassStartedEventArgs e)
        {
            RaiseBrowserUiState(() =>
            {
                BrowserDisclaimerVisible = true;
                BrowserDisclaimerText = e.Message;
                ShowBrowserButtons = true;
                if (!OperatingSystem.IsLinux())
                    BrowserTabIndex = 1;
            });
        }

        private void BypassSession_Finished(object? sender, BrowserConfig e)
        {
            RaiseBrowserUiState(() =>
            {
                BrowserDisclaimerVisible = false;
                ShowBrowserButtons = false;
                if (!OperatingSystem.IsLinux())
                    BrowserTabIndex = 0;
            });
        }

        private void SiteBrowser_CaptchaStarting(object? sender, EventArgs e)
        {
            RaiseBrowserUiState(() =>
            {
                BrowserDisclaimerVisible = true;
                BrowserDisclaimerText = Loc.Text("Common.Captcha");
                ShowBrowserButtons = true;
                if (!OperatingSystem.IsLinux())
                    BrowserTabIndex = 1;
            });
        }

        private void SiteBrowser_CaptchaFinished(object? sender, EventArgs e)
        {
            RaiseBrowserUiState(() =>
            {
                BrowserDisclaimerVisible = false;
                ShowBrowserButtons = false;
                if (!OperatingSystem.IsLinux())
                    BrowserTabIndex = 0;
            });
        }

        private static void RaiseBrowserUiState(Action action)
        {
            if (Dispatcher.UIThread.CheckAccess())
                action();
            else
                Dispatcher.UIThread.Post(action);
        }

        public bool CanResume
        {
            get { return canResume; }
            set
            {
                canResume = value;
                this.RaisePropertyChanged();
            }
        }

        public bool CanStart
        {
            get { return canStart; }
            set
            {
                canStart = value;
                this.RaisePropertyChanged();
            }
        }

        public ICommand ChangeSiteCommand { get; set; }

        public LiveChartsViewModel ChartData { get; set; }// = new ProfitChartViewModel();

        public string[] Currencies { get { return BotInstance?.Currencies; } }

        public string? CurrentCurrency
        {
            get { return BotInstance?.CurrentCurrency; }
            set
            {
                BotInstance.CurrentCurrency = value;
                this.RaisePropertyChanged();
            }
        }
        // Return a copy so the ComboBox refreshes when the site adds modes (e.g. bonuses found at login).
        public List<string> GameModes { get => botIns.GetCurrentSite()?.GameModes?.ToList(); }
        public string SelectedGameMode
        {
            get => botIns.GetCurrentSite()?.SelectedGameMode; set
            {
                if (botIns.GetCurrentSite() != null && value != null)
                    botIns.GetCurrentSite().SelectedGameMode = value;
                this.RaisePropertyChanged(nameof(SelectedGameMode));
                // Some modes (e.g. DuckDice wagering bonuses) switch the currency.
                this.RaisePropertyChanged(nameof(CurrentCurrency));
            }
        }
        private bool showGameMode;

        public bool ShowGameMode
        {
            get { return showGameMode; }
            set { showGameMode = value; this.RaisePropertyChanged(); }
        }



        public Bot.Common.Games.Games? CurrentGame
        {
            get
            {
                if (BotInstance?.SiteGames == null)
                    return null;
                return BotInstance?.CurrentGame;
            }
            set
            {
                if (BotInstance?.SiteGames != null)
                    BotInstance.CurrentGame = value ?? BotInstance.SiteGames.First();
                this.RaisePropertyChanged();
            }
        }

        public ICommand ExitCommand { get; }

        public Bot.Common.Games.Games[] Games { get { return BotInstance?.SiteGames; } }

        public string InstanceName { get; set; }

        public bool IsSelectSiteViewVisible { get; set; }

        public string LastAction
        {
            get { return lastAction; }
            set
            {
                lastAction = value;
                this.RaisePropertyChanged();
            }
        }
        GenericLiveBetViewModel genLiveBetView;
        Dictionary<Bot.Common.Games.Games, iLiveBet> LivebetVMs = new Dictionary<Bot.Common.Games.Games, iLiveBet>();
        Bot.Common.Games.Games? _selectedView;
        public Bot.Common.Games.Games? SelectedView
        {
            get => _selectedView; set
            {
                _selectedView = value;
                this.RaisePropertyChanged();
                SetGameVM(value, true);
            }
        }

        public iLiveBet LiveBets
        {
            get => _liveBets;
            set
            {
                _liveBets = value;
                this.RaisePropertyChanged();
            }
        }

        public bool LoggedIn { get { return botIns?.LoggedIn ?? false; } }

        public ICommand LogOutCommand { get; set; }

        public bool NotLoggedIn { get { return !(botIns?.LoggedIn ?? false); } }

        public ICommand OpenCommand { get; }

        public iPlaceBet PlaceBetVM
        {
            get => _placeBetVM;
            set
            {
                _placeBetVM = value;
                this.RaisePropertyChanged();
            }
        }

        private LoginViewModel LoginViewModel;

        public LoginViewModel LoginVM
        {
            get { return LoginViewModel; }
            set { LoginViewModel = value; this.RaisePropertyChanged(); }
        }

        public ResetSettingsViewModel ResetSettingsVM { get; set; }// = new ResetSettingsViewModel();

        public ICommand ResumeCommand { get; set; }

        public bool Running { get { return botIns?.Running ?? false; } }

        public ICommand SaveCommand { get; }
        public ICommand ManualBetCommand { get; }

        public IEnumerable<string> Strategies { get { return BotInstance?.Strategies?.Keys; } }

        public string SelectedStrategy
        {
            get { return BotInstance?.Strategy?.StrategyName; }
            set { SetStrategy(value); }
        }

        public SelectSiteViewModel SelectSite { get; set; }

        public SessionStatsViewModel SessionStatsData { get; set; }// = new SessionStatsViewModel();


        public bool ShowBot { get { return !ShowSites; } }

        public bool ShowChart
        {
            get { return showChart; }
            set
            {
                showChart = value;
                this.RaisePropertyChanged();
            }
        }
        public Interaction<AboutViewModel, Unit?> ShowAbout { get; }

        public bool ShowLiveBets
        {
            get { return showLiveBets; }
            set
            {
                showLiveBets = value;
                this.RaisePropertyChanged();
            }
        }

        public Interaction<SimulationViewModel, SimulationViewModel?> ShowSimulation { get; }
        public Interaction<StreakTableViewModel, Unit?> ShowStreakTable { get; }
        public Interaction<ScriptLibraryViewModel, Unit?> ShowScriptLibrary { get; }
        public Interaction<HistoricChartsViewModel, Unit?> ShowHistoricCharts { get; }


        public string SiteName { get { return BotInstance?.SiteName ?? "Site"; } }

        public bool ShowSites
        {
            get { return showSites; }
            set
            {
                showSites = value;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(ShowBot));
            }
        }

        public bool ShowStats
        {
            get { return showStats; }
            set
            {
                showStats = value;
                this.RaisePropertyChanged();
            }
        }
        
        public ICommand SimulateCommand { get; }
        public ICommand StreakTableCommand { get; }
        public ICommand ScriptLibraryCommand { get; }
        public ICommand HistoricChartsCommand { get; }

        public SiteStatsViewModel SiteStatsData { get; set; }// = new SiteStatsViewModel();

        public ICommand StartCommand { get; set; }
        public ICommand BrowserDoneCommand { get; set; }
        public ICommand BrowserCancelCommand { get; set; }

        public string StatusMessage
        {
            get { return _status; }
            set
            {
                _status = value;
                this.RaisePropertyChanged();
            }
        }

        public ICommand StopCommand { get; set; }

        public bool Stopped { get { return !(botIns?.Running ?? false); } }

        public IStrategy StrategyVM
        {
            get { return _strategyVM; }
            set
            {
                _strategyVM = value;
                this.RaisePropertyChanged();
            }
        }

        public string Title
        {
            get { return title; }
            set
            {
                title = value;
                this.RaisePropertyChanged();
            }
        }

        public async Task OpenSettingsCommand()
        {
            GlobalSettingsViewModel settingsControl = ViewModelFactory.Current.Create<GlobalSettingsViewModel>();
            settingsControl.SetSettings(botIns.PersonalSettings, botIns.StoragePassword);
            settingsControl.SettingsSaved += GlobalSettingsViewModel_SettingsSaved;
            settingsControl.General.PlaySound = alarm => PlaySound(alarm ? _alarm : _chime);
            await ShowSettings.Handle(settingsControl);
        }

        public async Task BetHistoryCommand()
        {
            BetHistoryViewModel settingsControl = ViewModelFactory.Current.Create<BetHistoryViewModel>();
            settingsControl.Site = botIns?.SiteName;
            settingsControl.CurrentSite = botIns?.GetCurrentSite();
            settingsControl.Game = botIns.CurrentGame;
            await botIns.BetStore.FlushAsync();
            settingsControl.History = botIns.History;

            await ShowBetHistory.Handle(settingsControl);
        }

        private void GlobalSettingsViewModel_SettingsSaved(object? sender, EventArgs e)
        {
            var saved = (GlobalSettingsViewModel)sender;
            BotInstance.PersonalSettings = saved.Settings;
            BotInstance.StoragePassword = saved.Storage.SavedPassword;
            BotInstance.SavePersonalSettings(PersonalSettingsFile);
            BotInstance.LoadPersonalSettings(PersonalSettingsFile);
        }

        public TriggersViewModel TriggersVM { get; set; }

        public Interaction<Unit?, Unit?> ExitInteraction { get; internal set; }

        public Interaction<RollVerifierViewModel, Unit?> ShowRollVerifier { get; internal set; }

        public Interaction<GlobalSettingsViewModel, Unit?> ShowSettings { get; internal set; }

        public Interaction<BetHistoryViewModel, Unit?> ShowBetHistory { get; internal set; }

        public Interaction<INotification, Unit?> ShowNotification { get; internal set; }

        public Interaction<UserInputViewModel, Unit?> ShowUserInput { get; internal set; }
        private readonly Interaction<FilePickerSaveOptions, string> saveFile;
        public Interaction<FilePickerSaveOptions, string> SaveFileInteraction => saveFile;

        private readonly Interaction<FilePickerOpenOptions, string> openFile;
        public Interaction<FilePickerOpenOptions, string> OpenFileInteraction => openFile;

        public void ThemeToggled()
        {
            ModernTheme.TryGetCurrent(out var theme);
            UISettings.Settings.DarkMode = App.Current.ActualThemeVariant.Key == "Light";
            //determine if dark theme
            //set uisettings
        }


        public void OpenLink(string link)
        {
            Process tmpProcess = new Process();
            tmpProcess.StartInfo.FileName = link;
            tmpProcess.StartInfo.UseShellExecute = true;
            tmpProcess.Start();
        }

        public async Task ResetCommand()
        {
            var result = await MessageBox.Show(
                Loc.Text("InstanceView.ResetAll"),
                Loc.Text("InstanceView.ResetAll.Title"),
                MessageBoxButtons.YesNo);
            if (result == MessageBoxResult.Yes)
            {
                if (File.Exists(BetSettingsFile))
                    File.Delete(PersonalSettingsFile);
                if (File.Exists(BetSettingsFile))
                    File.Delete(BetSettingsFile);
                if (File.Exists(InstanceSettingsFile))
                    File.Delete(InstanceSettingsFile);
                MainViewModel.ClearUiSettings();
                UISettings.Resetting = true;
                result = await MessageBox.Show(
                    Loc.Text("InstanceView.ResetDone"),
                    Loc.Text("InstanceView.ResetDone.Title"));
                await Exit();
            }
        }

        public async Task AboutClicked() { await ShowAbout.Handle(ViewModelFactory.Current.Create<AboutViewModel>()); }

    }
}

