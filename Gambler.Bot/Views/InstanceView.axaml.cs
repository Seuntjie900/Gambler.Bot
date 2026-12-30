using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Notifications;
using ReactiveUI.Avalonia;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gambler.Bot.ViewModels;
using Gambler.Bot.ViewModels.AppSettings;
using Gambler.Bot.ViewModels.Common;
using Gambler.Bot.Views.AppSettings;
using Gambler.Bot.Views.Common;
using ReactiveUI;
using System;
using System.Linq;
using System.Reactive;
using System.Threading.Tasks;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Gambler.Bot.Classes;

namespace Gambler.Bot.Views;

public partial class InstanceView : ReactiveUserControl<InstanceViewModel>
{
    private Window parentWindow;
    private INotificationManager notificationManager;
    private bool _browserUiSetup;

    public InstanceView()
    {
        InitializeComponent();
        Loaded += InstanceView_Loaded;
        if (!Design.IsDesignMode)
        {
            this.WhenActivated((Action<IDisposable> action) =>
            {
                ViewModel!.ShowSimulation.RegisterHandler(DoShowSimulation);
                ViewModel!.ShowStreakTable.RegisterHandler(DoShowStreakTable);
                ViewModel!.ShowScriptLibrary.RegisterHandler(DoShowScriptLibrary);
                ViewModel!.ShowHistoricCharts.RegisterHandler(DoShowHistoricCharts);
                ViewModel!.ShowRollVerifier.RegisterHandler(ShowRollVerifier);
                ViewModel!.ShowSettings.RegisterHandler(ShowSettings);
                ViewModel!.ShowBetHistory.RegisterHandler(ShowBetHistory);
                ViewModel!.ExitInteraction.RegisterHandler(Close);
                ViewModel!.ShowAbout.RegisterHandler(ShowAbout);
                ViewModel!.ShowNotification.RegisterHandler(ShowNotification);
                ViewModel!.ShowUserInput.RegisterHandler(ShowUserInput);
                ViewModel.SaveFileInteraction.RegisterHandler(SaveFile);
                ViewModel.OpenFileInteraction.RegisterHandler(OpenFile);
                ViewModel.OpenFolderInteraction.RegisterHandler(c => IOHelper.OpenFolder(c, TopLevel.GetTopLevel(this)!));
                SetupBrowserUi();
                ViewModel.PropertyChanged -= ViewModel_PropertyChanged;
                ViewModel.PropertyChanged += ViewModel_PropertyChanged;
                ArrangeChartAndBets();
            });
        }

        this.AttachedToVisualTree += OnAttachedToVisualTree;
        ResourcesChanged += (_, _) => ArrangeAgain();

    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(InstanceViewModel.ShowChart) or nameof(InstanceViewModel.ShowLiveBets))
            ArrangeChartAndBets();
    }

    private (GridLength Chart, GridLength Bets)? _sharedHeights;

    /// <summary>
    /// Gives all of the space to the chart or the live bets while the other is hidden. When both show again they get
    /// back the heights the user gave them.
    /// </summary>
    private void ArrangeChartAndBets()
    {
        var rows = ChartAndBets.RowDefinitions;
        bool chart = ViewModel!.ShowChart, bets = ViewModel.ShowLiveBets, both = chart && bets;
        if (!both && ChartAndBetsSplitter.IsVisible)
            _sharedHeights = (rows[0].Height, rows[2].Height);
        var one = new GridLength(1, GridUnitType.Star);
        var none = new GridLength(0);
        rows[0].Height = both ? _sharedHeights?.Chart ?? rows[0].Height : chart ? one : none;
        rows[1].Height = both ? new GridLength(7) : none;
        rows[2].Height = both ? _sharedHeights?.Bets ?? rows[2].Height : bets ? one : none;
        ChartAndBetsSplitter.IsVisible = both;
        if (both)
            _sharedHeights = null;
    }

    private bool _arranging;

    /// <summary>
    /// After a change of language some tabs and buttons can keep the width of their old text, when something else
    /// changes the layout at the same moment. So once that is done, everything gets its place again.
    /// </summary>
    private void ArrangeAgain()
    {
        if (_arranging)
            return;
        _arranging = true;
        Dispatcher.UIThread.Post(() =>
        {
            _arranging = false;
            foreach (var control in this.GetVisualDescendants().OfType<Layoutable>())
                control.InvalidateArrange();
        }, DispatcherPriority.Background);
    }

    /// <summary>
    /// Creates and hosts the Browser tab's <see cref="NativeWebView"/> and injects it into the
    /// browser owned by the viewmodel. Non-Linux only (Linux uses a per-session dialog); the
    /// <c>_browserUiSetup</c> guard keeps the attach one-shot.
    /// </summary>
    private void SetupBrowserUi()
    {
        if (_browserUiSetup)
            return;
        _browserUiSetup = true;

        if (OperatingSystem.IsLinux())
            return;

        var webview = new NativeWebView();
        webview.BeginInit();
        layoutgrd.Children.Add(webview);
        Grid.SetRow(webview, 1);
        webview.EndInit();
        ViewModel.AttachWebView(webview);
    }

    private async Task ShowUserInput(IInteractionContext<UserInputViewModel, Unit?> context)
    {
        var ParentWindow = this.FindAncestorOfType<Window>();
        ReactiveWindow<UserInputViewModel> window = new();
        window.DataContext = context.Input;
        var dialog = new UserInputView();
        window.Content = dialog;
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        // no title bar
        window.WindowDecorations = WindowDecorations.BorderOnly;
        window.Title = context.Input.Args.Prompt;
        dialog.DataContext = context.Input;
        window.SizeToContent = SizeToContent.WidthAndHeight;
        window.Title = Loc.Text("Common.UserInput");
        MainView.EnsureVisible(this.parentWindow);
        await window.ShowDialog(this.parentWindow);
        context.SetOutput(default);
    }

    private void ShowNotification(IInteractionContext<INotification, Unit?> context)
    {
        context.SetOutput(null);
        ShowNotification(context.Input);
    }

    private void ShowNotification(INotification notification)
    {
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.InvokeAsync(() => ShowNotification(notification));
            return;
        }

        try
        {
            notificationManager.Show(notification);
        }
        catch (Exception e)
        {

        }
    }

    private void ShowAbout(IInteractionContext<AboutViewModel, Unit?> context)
    {
        var ParentWindow = this.FindAncestorOfType<Window>();
        ReactiveWindow<AboutViewModel> window = new();
        window.DataContext = context.Input;
        var dialog = new AboutView();
        window.Content = dialog;
        dialog.DataContext = context.Input;
        window.Width = 640;
        window.SizeToContent = SizeToContent.Height;
        window.CanResize = false;
        window.Title = $"{Loc.Text("InstanceView.Menu.About")}: Gambler.Bot";
        window.Show();
        context.SetOutput(null);
    }

    private void Close(IInteractionContext<Unit?, Unit?> context)
    {
        context.SetOutput(null);
        this.parentWindow.Close();
    }

    private void ShowBetHistory(IInteractionContext<BetHistoryViewModel, Unit?> context)
    {
        var ParentWindow = this.FindAncestorOfType<Window>();
        ReactiveWindow<BetHistoryViewModel> window = new();
        window.DataContext = context.Input;
        var dialog = new BetHistoryView();
        window.Content = dialog;
        dialog.DataContext = context.Input;
        window.Width = 1400;
        window.Height = 700;
        window.Title = Loc.Text("InstanceView.Menu.BetHistory");
        window.Show();
        context.SetOutput(null);
    }

    private void InstanceView_Loaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ViewModel.Loaded();
    }

    private async Task ShowRollVerifier(IInteractionContext<RollVerifierViewModel,
                                        Unit?> interaction)
    {
        var ParentWindow = this.FindAncestorOfType<Window>();
        ReactiveWindow<RollVerifierViewModel> window = new();
        window.DataContext = interaction.Input;
        var dialog = new RollVerifierView();
        window.Content = dialog;
        dialog.DataContext = interaction.Input;
        window.Width = 640;
        window.Height = 600;
        window.MinWidth = 520;
        window.MinHeight = 400;
        window.Title = $"{Loc.Text("InstanceView.Menu.RollVerifier")} - {interaction.Input.Site?.SiteName}";
        window.Show();
        interaction.SetOutput(null);
    }
    private async Task ShowSettings(IInteractionContext<GlobalSettingsViewModel,
                                        Unit?> interaction)
    {
        var ParentWindow = this.FindAncestorOfType<Window>();
        ReactiveWindow<GlobalSettingsViewModel> window = new();
        window.DataContext = interaction.Input;
        var dialog = new GlobalSettingsView();
        window.Content = dialog;
        dialog.DataContext = interaction.Input;
        window.Width = 800;
        window.Height = 600;
        window.MinWidth = 700;
        window.MinHeight = 450;
        window.Title = Loc.Text("InstanceView.Menu.Settings");
        window.Show();
        interaction.SetOutput(null);
    }

    private async Task DoShowSimulation(IInteractionContext<SimulationViewModel,
                                        SimulationViewModel?> interaction)
    {
        
        
        var ParentWindow = this.FindAncestorOfType<Window>();
        ReactiveWindow< SimulationViewModel> window = new();
        window.DataContext = interaction.Input;
        var dialog = new SimulationView();
        window.Content = dialog;
        dialog.DataContext = interaction.Input;
        window.Width = 1100;
        window.Height = 750;
        window.MinWidth = 800;
        window.MinHeight = 600;
        window.Title=$"{Loc.Text("InstanceView.Menu.Simulate")} - {interaction.Input.Bot?.SiteName} - {Loc.Strategy(interaction.Input.Bot.Strategy?.StrategyName)}";
        // nothing shows it any more, and it would keep the next one from starting
        window.Closed += (_, _) => interaction.Input.Stop();
        window.Show();
        interaction.SetOutput(null);
    }
    private void DoShowHistoricCharts(IInteractionContext<HistoricChartsViewModel, Unit?> interaction)
    {
        Window window = new();
        var view = new HistoricChartsView();
        view.DataContext = interaction.Input;
        window.Content = view;
        window.DataContext = interaction.Input;
        window.Width = 1100;
        window.Height = 700;
        window.Title = $"{Loc.Text("InstanceView.Menu.HistoricCharts")} - {ViewModel?.BotInstance?.SiteName}";
        window.Show();
        interaction.SetOutput(null);
    }

    private Window? libraryWindow;

    private void DoShowScriptLibrary(IInteractionContext<ScriptLibraryViewModel, Unit?> interaction)
    {
        interaction.SetOutput(null);
        if (libraryWindow != null)
        {
            if (interaction.Input.StartExtension is string extension && libraryWindow.DataContext is ScriptLibraryViewModel open)
                open.ShowLanguage(extension);
            interaction.Input.Dispose();
            libraryWindow.Activate();
            return;
        }
        ScriptLibraryViewModel library = interaction.Input;
        libraryWindow = new Window
        {
            Content = new ScriptLibraryView { DataContext = library },
            DataContext = library,
            Width = 1100,
            Height = 700,
        };
        libraryWindow.Bind(Window.TitleProperty, this.GetResourceObservable("Localization.Common.ScriptLibrary.Title"));
        libraryWindow.Closed += (_, _) =>
        {
            libraryWindow = null;
            library.Dispose();
        };
        // below the priority of drawing, so the window is on the screen before the list is loaded
        libraryWindow.Opened += (_, _) => Dispatcher.UIThread.Post(() => _ = library.Load(), DispatcherPriority.Background);
        libraryWindow.Show();
    }

    private void DoShowStreakTable(IInteractionContext<StreakTableViewModel, Unit?> interaction)
    {
        Window window = new();
        var view = new StreakTableView();
        view.DataContext = interaction.Input;
        window.Content = view;
        window.DataContext = interaction.Input;
        window.Width = 1000;
        window.Height = 650;
        window.Title = $"{Loc.Text("InstanceView.Menu.StreakTable")} - {interaction.Input.Bot?.SiteName} - {Loc.Strategy(interaction.Input.Bot?.Strategy?.StrategyName)}";
        window.Show();
        interaction.SetOutput(null);
    }

    private void OnAttachedToVisualTree(object sender, VisualTreeAttachmentEventArgs e)
    {
        parentWindow = this.FindAncestorOfType<Window>();
        this.notificationManager = new WindowNotificationManager(TopLevel.GetTopLevel(this));
    }

    private void OnMenuItemClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem)
        {
            if (menuItem.Icon is CheckBox checkBox)
            {
                // Toggle check state
                checkBox.IsChecked = !checkBox.IsChecked;
            }
            else if (menuItem.Icon is RadioButton radioButton)
            {
                // Select new radio button and other radio buttons
                // with same group name will be unselected
                radioButton.IsChecked = true;
            }
        }
           
	
    }

    private void Expander_Expanding(object? sender, Avalonia.Interactivity.CancelRoutedEventArgs e)
    {
        
    }

    private void Expander_Collapsing_1(object? sender, Avalonia.Interactivity.CancelRoutedEventArgs e)
    {
        if (e.Source == sender)
        {
            e.Cancel = true;
        }
    }
    async Task SaveFile(IInteractionContext<FilePickerSaveOptions, string?> interaction)
    {
        await IOHelper.SaveFile(interaction, TopLevel.GetTopLevel(this));
    }

    async Task OpenFile(IInteractionContext<FilePickerOpenOptions, string?> interaction)
    {
        await IOHelper.OpenFile(interaction, TopLevel.GetTopLevel(this));
    }

    private void Button_Click_1(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        cmbGrid.Clear();
    }
}
