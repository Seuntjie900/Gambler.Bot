using Gambler.Bot.Classes;
using Gambler.Bot.Controls;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Svg;
using Gambler.Bot.Core.Helpers;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Common
{
    public class SelectSiteViewModel:ViewModelBase
    {
        private ObservableCollection<AvaSitesList> _sites = new ObservableCollection<AvaSitesList>();
        public ObservableCollection<AvaSitesList> Sites { get=> _sites; set => this.RaiseAndSetIfChanged(ref _sites, value); }
        public string Text { get; set; }

        public List<string> strings { get; set; } = new List<string> { "1", "2", "three", "fuck", "you" };

        public event EventHandler<SitesList> SelectedSiteChanged;
        public bool BypassLogIn { get; set; } = false;

        public SelectSiteViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            logger.LogDebug("SelectSite Creating");
            Classes.AutoBet botIns = Classes.ViewModelFactory.Current.Create<Classes.AutoBet>();
            botIns.CompileSites();
            botIns.GetStrats();
            LoginCommand = ReactiveCommand.Create<object>(LogIn);
            SimulateCommand = ReactiveCommand.Create<object>(Simulate);
            ViewSiteCommand = ReactiveCommand.Create<object>(ViewSite);
            Sites = new ObservableCollection<AvaSitesList>(Classes.AutoBet.Sites.Select(x=>new AvaSitesList(x) ));
            logger.LogDebug("SelectSite Created");
        }


        public ICommand LoginCommand { get; }

        void LogIn(object site)
        {
            if (site is AvaSitesList Site)
            {
                BypassLogIn = false;
                SelectedSiteChanged.Invoke(this, Site.Site);
            }
        }
        public ICommand SimulateCommand { get; }

        void Simulate(object site)
        {
            if (site is AvaSitesList Site)
            {
                BypassLogIn = true;
                SelectedSiteChanged.Invoke(this, Site.Site);
            }
        }
        public ICommand ViewSiteCommand { get; }

        void ViewSite(object site)
        {
            if (site is AvaSitesList Site)
            {
                Process.Start( new ProcessStartInfo { FileName= Site.Site.URL, UseShellExecute = true });
            }
        }
    }

    public class AvaSitesList
    {
        public AvaSitesList(SitesList site)
        {
            Site = site;
            Currencies = site.Currencies.Select(x => new AvaCurrency (x)).ToList();
            Games = site.SupportedGames.Select(x => new AvaGame(x.ToString())).ToList();
        }
    
        public SitesList Site { get; set; }
        
        private Bitmap image;

        public Bitmap Image
        {
            // loaded when first shown: the list is not, if the user already chose a site
            get { return image ??= new Bitmap(AssetLoader.Open(new Uri($"avares://Gambler.Bot/Assets/Images/Sites/{Site.Name.ToLower()}.png"))); }
            set { image = value; }
        }
        public List<AvaCurrency> Currencies { get; set; }
        public List<AvaGame> Games { get; set; }
        public string SelectString { get => "Bet @ " + Site.Name; }

    }
    static class SvgAsset
    {
        // most sites have the same currencies and games
        static readonly Dictionary<string, SvgImage?> loaded = new();

        /// <summary>The app's own SVG image, or null if there is none by that name. Only for the UI thread.</summary>
        public static SvgImage? Load(string uri)
        {
            if (!loaded.TryGetValue(uri, out SvgImage? image))
                loaded[uri] = image = Read(uri);
            return image;
        }

        static SvgImage? Read(string uri)
        {
            var image = new Uri(uri);
            if (!AssetLoader.Exists(image))
                return null;
            using Stream asset = AssetLoader.Open(image);
            return new SvgImage { Source = SvgSource.Load(asset) };
        }
    }
    public class AvaCurrency : INamedIcon
    {
        public AvaCurrency(string currency)
        {
            Currency = currency;
        }
        
    
        public string Currency { get; set; }
        public string? Img 
        { 
            get; 
            set; 
        }

        // loaded when first shown
        public IImage? Icon => SvgAsset.Load($"avares://Gambler.Bot/Assets/Images/Currencies/{Currency.ToLower()}.svg");
        string INamedIcon.Name => Currency;
    }
    public class AvaGame : INamedIcon
    {
        public AvaGame(string game)
        {
            Game = game;
        }

        public string Game { get; set; }
        // loaded when first shown
        public IImage? Icon => SvgAsset.Load($"avares://Gambler.Bot/Assets/Images/Games/{Game.ToLower()}.svg");
        string INamedIcon.Name => Game;
    }
}
