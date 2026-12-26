using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Handlers;
using Gambler.Bot.Strategies.Helpers;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static Gambler.Bot.Strategies.Helpers.InternalBetSettings;

namespace Gambler.Bot.ViewModels.Common
{
    public class AdvancedViewModel:ViewModelBase
    {
		private InternalBetSettings _settings;

		public InternalBetSettings BetSettings
		{
			get { return _settings; }
			set
			{
				ChooseCompares(value);
				_settings = value;
				this.RaisePropertyChanged();
				foreach (var name in new[] { nameof(UpperLimitAction), nameof(ShowUpperAmount), nameof(ShowUpperTo), nameof(LowerLimitAction), nameof(ShowLowerAmount), nameof(ShowLowerTo) })
					this.RaisePropertyChanged(name);
			}
		}

        /// <summary>
        /// A limit without a choice of what to compare never does anything, so limits that are off start with one.
        /// One that is on keeps behaving as it did.
        /// </summary>
        static void ChooseCompares(InternalBetSettings settings)
        {
            if (settings == null)
                return;
            // without a choice of its own, the lower limit follows the upper one
            if (settings.EnableLowerLimit && string.IsNullOrEmpty(settings.LowerLimitCompare))
                settings.LowerLimitCompare = settings.UpperLimitCompare;
            if (!settings.EnableUpperLimit && string.IsNullOrEmpty(settings.UpperLimitCompare))
                settings.UpperLimitCompare = "Balance";
            if (!settings.EnableLowerLimit && string.IsNullOrEmpty(settings.LowerLimitCompare))
                settings.LowerLimitCompare = "Balance";
        }

        private bool _canTrackOpposite = true;

        /// <summary>The current game can tell what the other side of a bet would have done.</summary>
        public bool CanTrackOpposite
        {
            get { return _canTrackOpposite; }
            private set { _canTrackOpposite = value; this.RaisePropertyChanged(); }
        }

        public void GameChanged(Bot.Common.Games.Games game) => CanTrackOpposite = GameHandlers.TryGet(game)?.CanTrackOpposite ?? false;

        public List<LimitAction> Actions { get; set; } = new List<LimitAction> { LimitAction.Bank, LimitAction.Invest, LimitAction.Stop, LimitAction.Tip, LimitAction.Withdraw };
        public List<string> Compares { get; set; } = new List<string> { "Balance", "Profit" };

		

		public LimitAction? UpperLimitAction
		{
			get { return BetSettings?.UpperLimitAction; }
			set 
            { 
                BetSettings.UpperLimitAction = value ?? LimitAction.Stop;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(ShowUpperAmount));
                this.RaisePropertyChanged(nameof(ShowUpperTo));
            }
		}
        public LimitAction? LowerLimitAction
        {
            get { return BetSettings?.LowerLimitAction; }
            set 
            {
                
                BetSettings.LowerLimitAction = value ?? LimitAction.Stop; 
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(ShowLowerAmount));
                this.RaisePropertyChanged(nameof(ShowLowerTo));
            }
        }
        public bool ShowUpperAmount
		{
			get => UpperLimitAction != LimitAction.Stop &&	UpperLimitAction != LimitAction.Reset;
		}
        public bool ShowUpperTo
        {
            get => UpperLimitAction == LimitAction.Withdraw || UpperLimitAction == LimitAction.Tip;
        }
        public bool ShowLowerAmount
        {
            get => LowerLimitAction != LimitAction.Stop && LowerLimitAction != LimitAction.Reset;
        }
        public bool ShowLowerTo
        {
            get => LowerLimitAction == LimitAction.Withdraw || LowerLimitAction == LimitAction.Tip;
        }
        public AdvancedViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            
        }
    }
}
