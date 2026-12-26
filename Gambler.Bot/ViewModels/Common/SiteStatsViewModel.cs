using Gambler.Bot.Classes;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Helpers;
using Gambler.Bot.Core.Sites.Classes;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Common
{
    public class SiteStatsViewModel:ViewModelBase
    {
        

        private SiteStats _stats;

		public SiteStats Stats
		{
			get { return _stats; }
			set { _stats = value; this.RaisePropertyChanged(); }
		}

		private string siteName;

		public string SiteName
		{
			get { return siteName; }
			set { siteName = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(TabName)); }
		}

		private string tabName;

		public string TabName
		{
			get { return Loc.Text("Common.SiteTab", SiteName); }
		}



		public SiteStatsViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            
        }

        public void StatsUpdated(SiteStats stats)
		{
			// copied on the betting thread; the screen update is posted, so the bot never waits for it
			SiteStats copy = CopyHelper.CreateCopy(stats);
			if (!Gambler.Bot.Classes.UiThread.RedirectPosted(() => Stats = copy))
				Stats = copy;
        }

		
	}
}
