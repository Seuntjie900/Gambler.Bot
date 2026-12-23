using Gambler.Bot.Strategies.Helpers;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Gambler.Bot.ViewModels.Common
{
    public class ResetSettingsViewModel:ViewModelBase
    {
		private InternalBetSettings _betSettings;

		public InternalBetSettings BetSettings
        {
			get { return _betSettings; }
			set
            {
                _betSettings = value;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(StopHours));
                this.RaisePropertyChanged(nameof(StopMinutes));
                this.RaisePropertyChanged(nameof(StopSeconds));
            }
		}

        /// <summary>The run time to stop after; the settings store it in milliseconds.</summary>
        TimeSpan StopTime
        {
            get => TimeSpan.FromMilliseconds(BetSettings?.StopAfterTime ?? 0);
            set
            {
                if (BetSettings != null)
                    BetSettings.StopAfterTime = (long)value.TotalMilliseconds;
            }
        }

        public int StopHours
        {
            get => (int)StopTime.TotalHours;
            set { StopTime = new TimeSpan(value, StopTime.Minutes, StopTime.Seconds); this.RaisePropertyChanged(); }
        }

        public int StopMinutes
        {
            get => StopTime.Minutes;
            set { StopTime = new TimeSpan(StopHours, value, StopTime.Seconds); this.RaisePropertyChanged(); }
        }

        public int StopSeconds
        {
            get => StopTime.Seconds;
            set { StopTime = new TimeSpan(StopHours, StopTime.Minutes, value); this.RaisePropertyChanged(); }
        }

        public ResetSettingsViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            
        }
    }
}
