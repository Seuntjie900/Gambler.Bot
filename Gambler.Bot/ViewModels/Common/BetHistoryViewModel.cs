using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Engine;
using Gambler.Bot.Storage;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Gambler.Bot.ViewModels.Common
{
    /// <summary>
    /// Pages through a site's stored bets, newest first. Only the page on screen is read from
    /// the database, through its own short-lived connection, so the window costs nothing while betting.
    /// </summary>
    public class BetHistoryViewModel : ViewModelBase
    {
        public BetHistoryViewModel(ILogger logger) : base(logger)
        {
        }

        IList bets = new List<Bet>();
        /// <summary>The bets on the current page, in a list of the game's own bet type so the grid shows its columns.</summary>
        public IList Bets
        {
            get => bets;
            private set => this.RaiseAndSetIfChanged(ref bets, value);
        }

        BetHistory history;
        public BetHistory History
        {
            get => history;
            set { history = value; pageIndex = 0; LoadData(); }
        }

        /// <summary>The site the bets are of, which knows how to recalculate them. Null leaves them unchecked.</summary>
        public BaseSite CurrentSite { get; set; }

        #region Search

        public string SearchText { get; set; }
        /// <summary>Index into <see cref="BetField"/>.</summary>
        public int SearchField { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        // 0: any
        public int DirectionIndex { get; set; }
        public int ResultIndex { get; set; }
        public int VerificationIndex { get; set; }

        /// <summary>The game has bets on high and low.</summary>
        public bool HasDirection => Game is Bot.Common.Games.Games.Dice or Bot.Common.Games.Games.Twist or Bot.Common.Games.Games.HiLo;

        // what was searched for last: typing in the boxes changes nothing until the next search
        BetFilter filter;
        Func<BetVerification, bool> verificationFilter;

        static bool? Choice(int index) => index switch { 1 => true, 2 => false, _ => null };

        public void Search()
        {
            filter = new BetFilter
            {
                Text = SearchText,
                Field = (BetField)Math.Max(0, SearchField),
                From = FromDate,
                To = ToDate,
                High = HasDirection ? Choice(DirectionIndex) : null,
                Win = Choice(ResultIndex),
            };
            verificationFilter = VerificationIndex switch
            {
                1 => v => v == BetVerification.Verified,
                2 => v => v is BetVerification.Failed or BetVerification.HashMismatch,
                3 => v => v is BetVerification.SeedHidden or BetVerification.NoSeeds or BetVerification.NotSupported,
                _ => null,
            };
            GoTo(0);
        }

        public void ClearSearch()
        {
            SearchText = null;
            FromDate = ToDate = null;
            SearchField = DirectionIndex = ResultIndex = VerificationIndex = 0;
            foreach (string name in new[] { nameof(SearchText), nameof(FromDate), nameof(ToDate), nameof(SearchField), nameof(DirectionIndex), nameof(ResultIndex), nameof(VerificationIndex) })
                this.RaisePropertyChanged(name);
            Search();
        }

        #endregion

        #region Verification

        Dictionary<string, string> seeds = new();
        // hashes the site was asked about, so that a seed still in use is not asked for again and again
        readonly HashSet<string> askedFor = new();

        int verificationVersion;
        /// <summary>Changes when <see cref="Verify"/> can give other answers than before.</summary>
        public int VerificationVersion
        {
            get => verificationVersion;
            private set => this.RaiseAndSetIfChanged(ref verificationVersion, value);
        }

        public BetVerification Verify(Bet bet) => Verify(bet, seeds);

        BetVerification Verify(Bet bet, Dictionary<string, string> seeds)
        {
            string hash = BetVerifier.SeedsOf(bet)?.ServerHash;
            return BetVerifier.Verify(CurrentSite, bet, hash != null && seeds.TryGetValue(hash, out string seed) ? seed : null);
        }

        /// <summary>Asks the site for the server seeds the bets on the page still miss.</summary>
        async Task FetchSeeds(IReadOnlyList<Bet> page)
        {
            if (CurrentSite is not { CanGetSeed: true, LoggedIn: true })
                return;
            foreach (Bet bet in page.Where(b => Verify(b) == BetVerification.SeedHidden))
            {
                BetSeeds bets = BetVerifier.SeedsOf(bet).Value;
                if (!askedFor.Add(bets.ServerHash))
                    continue;
                string seed = await CurrentSite.TryGetSeed(bet.BetID);
                if (seed == null)
                    continue;
                seeds[bets.ServerHash] = seed;
                VerificationVersion++;
                await Task.Run(() => History.SaveSeed(new SeedDetails { ServerHash = bets.ServerHash, ServerSeed = seed, ClientSeed = bets.ClientSeed }));
            }
        }

        #endregion

        string site;
        public string Site
        {
            get => site;
            set { site = value; pageIndex = 0; LoadData(); this.RaisePropertyChanged(); }
        }

        Bot.Common.Games.Games game = Bot.Common.Games.Games.Dice;
        public Bot.Common.Games.Games Game
        {
            get => game;
            set { game = value; pageIndex = 0; LoadData(); this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(HasDirection)); }
        }

        int pageSize = 20;
        public int PageSize
        {
            get => pageSize;
            set { pageSize = Math.Max(1, value); pageIndex = 0; LoadData(); this.RaisePropertyChanged(); }
        }

        int pageIndex;
        /// <summary>The page shown, counting from 1.</summary>
        public int CurrentPage => pageIndex + 1;

        int totalPages;
        public int TotalPages
        {
            get => totalPages;
            private set => this.RaiseAndSetIfChanged(ref totalPages, value);
        }

        int totalBets;
        public int TotalBets
        {
            get => totalBets;
            private set => this.RaiseAndSetIfChanged(ref totalBets, value);
        }

        public void FirstPage() => GoTo(0);
        public void NextPage() => GoTo(pageIndex + 1);
        public void PreviousPage() => GoTo(pageIndex - 1);
        public void LastPage() => GoTo(int.MaxValue);

        void GoTo(int index)
        {
            pageIndex = Math.Max(0, index);
            LoadData();
        }

        bool isLoading;
        public bool IsLoading
        {
            get => isLoading;
            private set => this.RaiseAndSetIfChanged(ref isLoading, value);
        }

        int loadCount;

        async void LoadData()
        {
            if (History == null)
                return;
            int load = ++loadCount;
            IsLoading = true;
            try
            {
                // a search can go through every stored bet, so the window must not wait for it
                BetHistory history = History;
                (Bot.Common.Games.Games game, string site, int index, int size) = (Game, Site, pageIndex, PageSize);
                BetFilter filter = this.filter;
                Func<BetVerification, bool> wanted = verificationFilter;
                (BetPage page, Dictionary<string, string> revealed) = await Task.Run(() =>
                {
                    Dictionary<string, string> revealed = history.RevealedSeeds();
                    return (history.GetPage(game, site, index, size, filter, wanted == null ? null : bet => wanted(Verify(bet, revealed))), revealed);
                });
                if (load != loadCount)
                    return; // another page or search was asked for meanwhile
                seeds = revealed;
                pageIndex = page.PageIndex;
                TotalBets = page.TotalCount;
                TotalPages = Math.Max(1, page.PageCount);
                Bets = TypedList(page.Bets);
                this.RaisePropertyChanged(nameof(CurrentPage));
                VerificationVersion++;
                IsLoading = false;
                await FetchSeeds(page.Bets);
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Error loading bet history");
            }
            finally
            {
                if (load == loadCount)
                    IsLoading = false;
            }
        }

        /// <summary>The bets in a List of their own type, so the grid generates that type's columns.</summary>
        static IList TypedList(IReadOnlyList<Bet> page)
        {
            Type itemType = page.Count > 0 ? page[0].GetType() : typeof(Bet);
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(itemType));
            foreach (Bet bet in page)
                list.Add(bet);
            return list;
        }
    }
}
