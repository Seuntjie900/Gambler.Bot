using Serilog;
using System;
using System.IO;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace Gambler.Bot.Classes
{
    /// <summary>
    /// An update that is available for the app. It is downloaded while the app runs and installed by
    /// Velopack's updater once the app has saved everything and exited.
    /// </summary>
    public sealed class AppUpdater
    {
        private const string RepositoryUrl = "https://github.com/Seuntjie900/Gambler.Bot";

        private static AppUpdater? applyOnExit;
        private static bool restartAfterApply;

        private readonly UpdateManager manager;
        private readonly UpdateInfo update;

        private AppUpdater(UpdateManager manager, UpdateInfo update)
        {
            this.manager = manager;
            this.update = update;
        }

        public string Version => update.TargetFullRelease.Version.ToString();

        internal static UpdateManager CreateManager() => new UpdateManager(new GithubSource(RepositoryUrl, null, false));

        /// <summary>Returns the available update, or null when the app is up to date.</summary>
        public static async Task<AppUpdater?> CheckAsync()
        {
            UpdateManager manager = CreateManager();
            UpdateInfo? update = await manager.CheckForUpdatesAsync();
            return update == null ? null : new AppUpdater(manager, update);
        }

        /// <param name="progress">Receives the percentage that is done, 0 to 100.</param>
        public Task DownloadAsync(IProgress<int>? progress = null)
            => Task.Run(() => manager.DownloadUpdatesAsync(update, percent => progress?.Report(percent)));

        /// <summary>Installs this downloaded update when the app exits.</summary>
        public void ApplyOnExit(bool restart)
        {
            applyOnExit = this;
            restartAfterApply = restart;
        }

        /// <summary>For when the computer shuts down: there is no time to install anything then.</summary>
        public static void CancelApplyOnExit() => applyOnExit = null;

        /// <summary>
        /// Hands a waiting update to Velopack's updater. The updater waits at most 60 seconds for this process to
        /// end, so this is only called once all windows are closed and everything is saved.
        /// </summary>
        internal static void OnAppExit()
        {
            AppUpdater? updater = applyOnExit;
            if (updater == null)
                return;
            applyOnExit = null;
            try
            {
                // the update replaces the folder the app runs from
                if (updater.manager.IsPortable)
                    MoveDataFilesUpOneDirectory();
                updater.manager.WaitExitThenApplyUpdates(updater.update.TargetFullRelease, silent: false, restart: restartAfterApply);
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, "Error starting the updater");
                return;
            }
            // everything is saved, but a leftover foreground thread can keep the process alive past the updater's limit
            Environment.Exit(0);
        }

        /// <summary>
        /// Moves data files one directory up when in portable mode
        /// </summary>
        private static void MoveDataFilesUpOneDirectory()
        {
            try
            {
                // Get the current executable directory
                string currentDir = Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location);
                
                // Get the parent directory (one level up)
                string parentDir = Path.GetDirectoryName(currentDir);
                
                if (string.IsNullOrEmpty(parentDir))
                    return;
                
                // Check if we're in portable mode by checking for a marker file or similar
                // For now, just move files from current directory to parent
                
                // Define the file extensions to look for
                string[] fileExtensions = { "*.json", "*.betset", "*.siteset", "*.db" };
                
                foreach (string extension in fileExtensions)
                {
                    string[] files = Directory.GetFiles(currentDir, extension);
                    
                    foreach (string file in files)
                    {
                        try
                        {
                            // Get the filename
                            string fileName = Path.GetFileName(file);
                            
                            // Define the destination path (one directory up)
                            string destPath = Path.Combine(parentDir, fileName);
                            
                            // Only move if the file doesn't already exist at destination
                            if (!File.Exists(destPath))
                            {
                                File.Move(file, destPath);
                            }
                        }
                        catch (Exception ex)
                        {
                            // Log error but continue with other files
                            Log.Logger.Error(ex, "Error moving data file {FileName}", file);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Logger.Error(ex, "Error in MoveDataFilesUpOneDirectory");
            }
        }
    }
}
