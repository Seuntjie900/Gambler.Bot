using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Gambler.Bot.Classes
{
    public class UISettings: INotifyPropertyChanged
    {
        public static UISettings Settings = new UISettings();
        public static bool Portable = App.IsPortable();
        public static bool Resetting = false;
        bool? darkMode = true;
        public bool? DarkMode { get=>darkMode; set { darkMode = value; RaisePropertyChanged(); } }
        string themeName;
        public string ThemeName { get => themeName; set { themeName = value; RaisePropertyChanged(); } }
        int chartBets = 1000;
        public int ChartBets { get => chartBets; set { chartBets = value; RaisePropertyChanged(); } }
        bool chartVerticalLines = true;
        /// <summary>Whether charts show the vertical lines of their grid.</summary>
        public bool ChartVerticalLines { get => chartVerticalLines; set { chartVerticalLines = value; RaisePropertyChanged(); } }

        string selectedLiveChart = "Profit";
        public string SelectedLiveChart { get => selectedLiveChart; set { selectedLiveChart = value; RaisePropertyChanged(); } }

        string combinedChartSeries = "Profit,Drawdown,Streak";
        /// <summary>The lines shown on the combined live chart, separated by commas.</summary>
        public string CombinedChartSeries { get => combinedChartSeries; set { combinedChartSeries = value; RaisePropertyChanged(); } }

        bool streakLengthsLog;
        /// <summary>Whether the streak length charts count on a log scale.</summary>
        public bool StreakLengthsLog { get => streakLengthsLog; set { streakLengthsLog = value; RaisePropertyChanged(); } }

        int liveBets = 100;
        public int LiveBets { get => liveBets; set { liveBets = value; RaisePropertyChanged(); } }
        int consoleLines = 1000;
        public int ConsoleLines { get => consoleLines; set { consoleLines = value; RaisePropertyChanged(); } }
        bool asyncUIUpdates = false;
        public bool AsyncUIUpdates { get => asyncUIUpdates; set { asyncUIUpdates = value; RaisePropertyChanged(); } }
        string donateMode;
        string updateMode ="Prompt";
        public string UpdateMode 
        { 
            get =>updateMode; 
            set 
            { updateMode = value; RaisePropertyChanged(); } 
        }
        public string DonateMode
        {
            get => donateMode;
            set { donateMode = value; RaisePropertyChanged(); }
        }


        bool minimizeToTray;
        /// <summary>Show an icon in the notification area, and hide the window there when it is minimised.</summary>
        public bool MinimizeToTray { get => minimizeToTray; set { minimizeToTray = value; RaisePropertyChanged(); } }
        bool emergencyStopKeys = true;
        /// <summary>Ctrl+Shift+S stops the bot, also while another program has the focus.</summary>
        public bool EmergencyStopKeys { get => emergencyStopKeys; set { emergencyStopKeys = value; RaisePropertyChanged(); } }
        string alarmSound;
        /// <summary>The sound file for the alarm, or null for the app's own.</summary>
        public string AlarmSound { get => alarmSound; set { alarmSound = value; RaisePropertyChanged(); } }
        string chimeSound;
        /// <summary>The sound file for the chime, or null for the app's own.</summary>
        public string ChimeSound { get => chimeSound; set { chimeSound = value; RaisePropertyChanged(); } }
        string strategyFolder;
        /// <summary>The folder with bet settings to switch between.</summary>
        public string StrategyFolder { get => strategyFolder; set { strategyFolder = value; RaisePropertyChanged(); } }

        public event PropertyChangedEventHandler? PropertyChanged;

        public void RaisePropertyChanged( [CallerMemberName] string propertyName = null)
        {

            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));

        }
    }
}
