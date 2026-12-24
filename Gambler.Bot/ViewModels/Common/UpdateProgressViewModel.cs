using Gambler.Bot.Classes;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Threading.Tasks;

namespace Gambler.Bot.ViewModels.Common
{
    public class UpdateProgressViewModel : ViewModelBase
    {
        private readonly AppUpdater update;

        public UpdateProgressViewModel(ILogger logger, AppUpdater update) : base(logger)
        {
            this.update = update;
        }

        public string Message => $"Downloading version {update.Version}. The app restarts when it is done.";

        private int progress;
        public int Progress
        {
            get => progress;
            private set => this.RaiseAndSetIfChanged(ref progress, value);
        }

        /// <summary>Why the download failed, or null.</summary>
        public Exception? Error { get; private set; }

        /// <summary>True once the update is downloaded and waits for the app to exit.</summary>
        public bool ReadyToInstall { get; private set; }

        /// <summary>Call on the UI thread. Does not throw: see <see cref="Error"/>.</summary>
        public async Task DownloadAsync()
        {
            try
            {
                await update.DownloadAsync(new Progress<int>(percent => Progress = percent));
                update.ApplyOnExit(restart: true);
                ReadyToInstall = true;
            }
            catch (Exception ex)
            {
                Error = ex;
            }
        }
    }
}
