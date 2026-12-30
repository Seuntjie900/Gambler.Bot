using Gambler.Bot.Classes;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Gambler.Bot.Strategies.ScriptEditing;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.ScriptLibrary;
using Gambler.Bot.ViewModels.Common;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reactive.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Gambler.Bot.Common.Games;

namespace Gambler.Bot.ViewModels.Strategies
{
    public class ProgrammerModeViewModel : ViewModelBase, IStrategy
    {
        private readonly Interaction<FilePickerSaveOptions, string> saveFile;
        public Interaction<FilePickerSaveOptions, string> SaveFileInteraction => saveFile;

        private readonly Interaction<FilePickerOpenOptions, string> openFile;
        public Interaction<FilePickerOpenOptions, string> OpenFileInteraction => openFile;

        public string fileName { get=>Strat?.FileName; set{ Strat.FileName = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(ShortFileName)); } }

        /// <summary>The name of the script without its folder.</summary>
        public string ShortFileName => Path.GetFileName(fileName);

        /// <summary>What the file holds, as far as we know.</summary>
        private string savedContent;

        /// <summary>Whether the editor holds changes that aren't in the file.</summary>
        public bool HasChanges => Content != null && savedContent != null && Content != savedContent;

        private string _content;

        public string Content
        {
            get { return _content; }
            set { _content = value; this.RaisePropertyChanged(); this.RaisePropertyChanged(nameof(HasChanges)); }
        }

        private ScriptProblem? _problem;
        /// <summary>The first syntax error in the script, set by the editor. Null if there is none.</summary>
        public ScriptProblem? Problem
        {
            get { return _problem; }
            set { this.RaiseAndSetIfChanged(ref _problem, value); }
        }

        private DownloadedScript? _libraryScript;
        /// <summary>Where the script came from, if that is the script library.</summary>
        public DownloadedScript? LibraryScript
        {
            get { return _libraryScript; }
            private set
            {
                _libraryScript = value;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(AllowMoney));
            }
        }

        /// <summary>Whether the user lets this script from the library withdraw and tip.</summary>
        public bool AllowMoney
        {
            get { return LibraryScript?.AllowMoney ?? false; }
            set
            {
                if (LibraryScript == null || value == AllowMoney)
                    return;
                ChangeOrigin(() => ScriptLibraryViewModel.Downloaded.AllowMoney(LibraryScript.Path, value));
            }
        }

        /// <summary>Changes what is remembered about the script's origin, and shows the outcome.</summary>
        void ChangeOrigin(Action? change = null)
        {
            try
            {
                change?.Invoke();
                LibraryScript = ScriptLibraryViewModel.Downloaded.Identify(Strat?.FileName);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                _logger?.LogError(e, "Could not look up or change where the script came from");
                LibraryScript = null;
            }
        }

        /// <summary>After saving under a name, perhaps a new one: a script from the library stays one.</summary>
        void SavedAs(string path)
        {
            DownloadedScript? origin = LibraryScript;
            ChangeOrigin(() =>
            {
                if (origin == null)
                    ScriptLibraryViewModel.Downloaded.Forget(path);
                else
                    ScriptLibraryViewModel.Downloaded.Copied(origin, path);
            });
        }

        /// <summary>Opens a script. The one in the editor is saved first, as when switching strategies.</summary>
        internal void OpenFile(string path)
        {
            Save();
            Strat.FileName = path;
            LoadDocument();
            CreateWatcher();
        }

        public string FileExtension { get; protected set; } = "lua";
        public string LanguageName { get; protected set; } = "LUA";

        public string TemplateName { get; protected set; } = "LUATemplate.lua";

        public IProgrammerMode Strat { get; private set; }
        DateTime LastChanged = DateTime.Now;
        FileSystemWatcher FileWatcher;
        private readonly ILogger _logger;

        public ProgrammerModeViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            _logger = logger;
            saveFile = new Interaction<FilePickerSaveOptions, string>();
            openFile = new Interaction<FilePickerOpenOptions, string>();
            NewCommand = ReactiveCommand.Create(New);
            OpenCommand = ReactiveCommand.Create(Open);
            SaveCommand = ReactiveCommand.Create(Save);
            SaveAsCommand = ReactiveCommand.Create(SaveAs);
            LibraryCommand = ReactiveCommand.CreateFromTask(() => OpenLibrary?.Invoke() ?? Task.CompletedTask);

            SetLanguage();
            CreateWatcher();
        }

        protected virtual void SetLanguage()
        {
            FileExtension = "lua";
            LanguageName = "LUA";
            TemplateName = "LUATemplate.lua";
        }
        void CreateWatcher()
        {
            if (FileWatcher != null)
            {
                FileWatcher.Dispose();
            }
            if (Strat != null && File.Exists(Strat.FileName))
            {
                FileWatcher = new FileSystemWatcher(System.IO.Path.GetDirectoryName(Strat.FileName), System.IO.Path.GetFileName(Strat.FileName));
                FileWatcher.Changed += FileWatcher_Changed;
                FileWatcher.EnableRaisingEvents = true;
            }
        }
        bool saving = false;
        private void FileWatcher_Changed(object sender, FileSystemEventArgs e)
        {
            if (e.ChangeType == WatcherChangeTypes.Changed)
            {
                if (!saving)
                    Dispatcher.UIThread.Invoke(ReloadDocument);
            }
        }
        void ReloadDocument()
        {
            try
            {
                // the report of our own save can come late: loading then would undo what was typed since
                if (Strat == null || File.ReadAllText(Strat.FileName) == savedContent)
                    return;
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
                return;
            }
            LoadDocument();
        }
        void LoadDocument()
        {
            if (!Dispatcher.UIThread.CheckAccess()) // CheckAccess returns true if you're on the dispatcher thread
            {
                Dispatcher.UIThread.Invoke(LoadDocument);
                return;
            }
            if (Strat != null)
            {
                string path = Strat.FileName;
                
                try
                {
                    if (string.IsNullOrWhiteSpace(path))
                    {
                        path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Gambler.Bot", $"default.{FileExtension}");
                        if (!File.Exists(path))
                            CreateNewScript(path);
                    }
                    savedContent = File.ReadAllText(path);
                    Content = savedContent;
                    Strat.FileName = path;
                }
                catch (Exception e)
                {
                    _logger?.LogError(e.ToString());
                }
                this.RaisePropertyChanged(nameof(fileName));
                this.RaisePropertyChanged(nameof(ShortFileName));
                ChangeOrigin();
            }
        }

        public void GameChanged(Bot.Common.Games.Games newGame, IGameConfig config)
        {
            
        }

        public void Saving()
        {
            Save();
        }

       

        public void SetStrategy(BaseStrategy Strategy)
        {
            Strat = Strategy as IProgrammerMode;
            LoadDocument();
            CreateWatcher();
        }

        public bool TopAlign()
        {
            return false;
        }

        /// <summary>Opens the script library on the scripts in this language.</summary>
        public Func<Task>? OpenLibrary { get; set; }

        public ICommand LibraryCommand { get; }

        public ICommand NewCommand { get; set; }
        async Task New()
        {
            var result =await SaveFileInteraction.Handle(new FilePickerSaveOptions 
            { 
                DefaultExtension= FileExtension, 
                ShowOverwritePrompt=true ,
                 FileTypeChoices = new List<FilePickerFileType> { new FilePickerFileType(LanguageName) { Patterns= new List<string>() { $"*.{FileExtension}" } } },
                 Title=Loc.Text("Files.NewScript"),
                  SuggestedFileName = $"NewScript.{FileExtension}"
            
            });
            
            if (result!=null)
            {
                string FileName = result;
                CreateNewScript(FileName);
                ChangeOrigin(() => ScriptLibraryViewModel.Downloaded.Forget(FileName));
                LoadDocument();
                CreateWatcher();
            }
        }

        void CreateNewScript(string FileName)
        {
            Stream x = typeof(BaseStrategy).Assembly.GetManifestResourceStream($"Gambler.Bot.Strategies.Samples.{TemplateName}");
            string[] items = typeof(BaseStrategy).Assembly.GetManifestResourceNames();
            byte[] buffer = new byte[x.Length];
            x.Read(buffer, 0, (int)x.Length);
            try
            {
                File.WriteAllBytes(FileName, buffer);
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
            Strat.FileName = FileName;
            
        }

        public ICommand OpenCommand { get; set; }
        async Task Open()
        {
            var result = await OpenFileInteraction.Handle(new FilePickerOpenOptions
            {   
                FileTypeFilter = new List<FilePickerFileType> { new FilePickerFileType(LanguageName) { Patterns = new List<string>() { $"*.{FileExtension}" } } },
                Title = Loc.Text("Files.OpenScript"),
            });

            if (File.Exists(result))
            {
                Strat.FileName = result;
                LoadDocument();
                CreateWatcher();
            }
        }

        public ICommand SaveCommand { get; set; }
        void Save()
        {
            
            try
            {
                saving = true;
                File.WriteAllText(Strat.FileName, Content);
                savedContent = Content;
                this.RaisePropertyChanged(nameof(HasChanges));
                SavedAs(Strat.FileName);
            }
            catch (Exception e)
            {
                _logger?.LogError(e.ToString());
            }
            finally
            {
                saving = false;
            }
        }

        public ICommand SaveAsCommand { get; set; }
        async Task SaveAs()
        {
            var result = await SaveFileInteraction.Handle(new FilePickerSaveOptions
            {
                DefaultExtension = FileExtension,
                ShowOverwritePrompt = true,
                FileTypeChoices = new List<FilePickerFileType> { new FilePickerFileType(LanguageName) { Patterns = new List<string>() { $"*.{FileExtension}" } } },
                Title = Loc.Text("Files.SaveScript"),
                SuggestedFileName = $"NewScript.{FileExtension}"

            });
            if (result == null)
                return;
            Strat.FileName= result;
            Save();
            this.RaisePropertyChanged(nameof(fileName));
            this.RaisePropertyChanged(nameof(ShortFileName));
            CreateWatcher();
        }

        public void Dispose()
        {
            if (FileWatcher != null)
            {
                FileWatcher.Dispose();
                
            }
            Content = null;

        }
    }
}
