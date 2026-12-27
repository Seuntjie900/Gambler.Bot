using Gambler.Bot.Classes;
using Gambler.Bot.Controls;
using Avalonia;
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
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Common
{
    public class SelectSiteViewModel:ViewModelBase
    {
        private ObservableCollection<AvaSitesList> _sites = new ObservableCollection<AvaSitesList>();
        public ObservableCollection<AvaSitesList> Sites { get=> _sites; set => this.RaiseAndSetIfChanged(ref _sites, value); }
        /// <summary>The filter that shows every site.</summary>
        const string AllGames = "AllGames";

        private string? _search;
        /// <summary>Part of a site's name, or the start of a currency or game it has.</summary>
        public string? Search
        {
            get => _search;
            set { this.RaiseAndSetIfChanged(ref _search, value); Filter(); }
        }

        public IReadOnlyList<string> GameFilters { get; }

        private string? _gameFilter = AllGames;
        public string? GameFilter
        {
            get => _gameFilter;
            set { this.RaiseAndSetIfChanged(ref _gameFilter, value); Filter(); }
        }

        /// <summary>The sites that fit the search and the game.</summary>
        public IReadOnlyList<AvaSitesList> VisibleSites { get; private set; } = Array.Empty<AvaSitesList>();

        void Filter()
        {
            string search = Search?.Trim() ?? "";
            VisibleSites = Sites
                .Where(s => (GameFilter ?? AllGames) == AllGames || s.Games.Any(g => g.Name == GameFilter))
                .Where(s => s.Matches(search))
                .ToList();
            this.RaisePropertyChanged(nameof(VisibleSites));
        }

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
            GameFilters = Sites.SelectMany(s => s.Games).Select(g => g.Name).Distinct().Order().Prepend(AllGames).ToList();
            Filter();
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
        
        /// <summary>The site's address without the parts everyone knows.</summary>
        public string Address => Uri.TryCreate(Site.URL, UriKind.Absolute, out var uri)
            ? uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host
            : Site.URL ?? "";

        public bool Matches(string search) => search.Length == 0
            || Site.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
            || Address.Contains(search, StringComparison.OrdinalIgnoreCase)
            || Currencies.Any(c => c.Currency.StartsWith(search, StringComparison.OrdinalIgnoreCase))
            || Games.Any(g => g.Name.StartsWith(search, StringComparison.OrdinalIgnoreCase));

        bool imageRead;
        Bitmap? image;
        IBrush? logoBackground;

        /// <summary>The logo, or null if the app has none for the site.</summary>
        public Bitmap? Image { get { ReadImage(); return image; } }

        /// <summary>The logo's colours at its left and right edges, to fill the space beside it.</summary>
        public IBrush? LogoBackground { get { ReadImage(); return logoBackground; } }

        // read when first shown: the list is not, if the user already chose a site
        void ReadImage()
        {
            if (imageRead)
                return;
            imageRead = true;
            var uri = new Uri($"avares://Gambler.Bot/Assets/Images/Sites/{Site.Name.ToLowerInvariant()}.png");
            if (!AssetLoader.Exists(uri))
                return;
            using (Stream asset = AssetLoader.Open(uri))
                image = new Bitmap(asset);
            int middle = image.PixelSize.Height / 2;
            Color left = PixelAt(image, 0, middle), right = PixelAt(image, image.PixelSize.Width - 1, middle);
            logoBackground = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops = { new GradientStop(left, 0.2), new GradientStop(right, 0.8) },
            };
        }

        static Color PixelAt(Bitmap image, int x, int y)
        {
            var pixel = new byte[4];
            var pinned = GCHandle.Alloc(pixel, GCHandleType.Pinned);
            try
            {
                image.CopyPixels(new PixelRect(x, y, 1, 1), pinned.AddrOfPinnedObject(), pixel.Length, pixel.Length);
            }
            finally
            {
                pinned.Free();
            }
            return image.Format == PixelFormat.Rgba8888
                ? Color.FromRgb(pixel[0], pixel[1], pixel[2])
                : Color.FromRgb(pixel[2], pixel[1], pixel[0]);
        }

        public List<AvaCurrency> Currencies { get; set; }
        public List<AvaGame> Games { get; set; }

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
        /// <summary>The name in words: "Range Dice".</summary>
        public string Name => Game == "HiLo" ? Game : Regex.Replace(Game, "(?<=[a-z])(?=[A-Z])", " ");
        // loaded when first shown
        public IImage? Icon => SvgAsset.Load($"avares://Gambler.Bot/Assets/Images/Games/{Game.ToLower()}.svg");
    }
}
