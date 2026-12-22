using Gambler.Bot.Common.Games;
using Gambler.Bot.Storage;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections;
using System.Collections.Generic;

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
            set { game = value; pageIndex = 0; LoadData(); this.RaisePropertyChanged(); }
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

        void LoadData()
        {
            if (History == null)
                return;
            try
            {
                BetPage page = History.GetPage(Game, Site, pageIndex, PageSize);
                pageIndex = page.PageIndex;
                TotalBets = page.TotalCount;
                TotalPages = Math.Max(1, page.PageCount);
                Bets = TypedList(page.Bets);
                this.RaisePropertyChanged(nameof(CurrentPage));
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "Error loading bet history");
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
