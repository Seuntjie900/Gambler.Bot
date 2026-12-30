using Avalonia;
using Gambler.Bot.Classes;
using Gambler.Bot.ScriptLibrary;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace Gambler.Bot.ViewModels.Common
{
    /// <summary>Browses the public scripts of gambler.bot and saves them. Needs no sign-in.</summary>
    public class ScriptLibraryViewModel : ViewModelBase, IDisposable
    {
        static readonly HttpClient Http = ScriptLibraryClient.CreateHttpClient();
        static readonly string[] SortKeys = { "score", "newest", "oldest", "name" };

        static readonly Lazy<DownloadedScripts> downloaded = new(() => new DownloadedScripts(
            Path.Combine(InstanceViewModel.SettingsDirectory, "Scripts"),
            Path.Combine(InstanceViewModel.SettingsDirectory, "DownloadedScripts.json")));

        /// <summary>The scripts this bot has from the library.</summary>
        public static DownloadedScripts Downloaded => downloaded.Value;

        readonly Lazy<ScriptLibraryClient> client;
        readonly DownloadedScripts scripts;
        readonly CancellationTokenSource closed = new();
        CancellationTokenSource listing = new();
        CancellationTokenSource loading = new();
        bool filtersLoaded;
        bool filling;

        /// <summary>Opens a saved script in programmer mode: the strategy and the file. False if that was not possible.</summary>
        public Func<string, string, Task<bool>>? OpenScript { get; set; }

        public ScriptLibraryViewModel(ILogger logger)
            : this(logger, new Lazy<ScriptLibraryClient>(() => new ScriptLibraryClient(Http, $"Gambler.Bot/{App.GetVersion()}")), Downloaded) { }

        /// <param name="client">Made when it is first used, away from the screen's thread.</param>
        internal ScriptLibraryViewModel(ILogger logger, Lazy<ScriptLibraryClient> client, DownloadedScripts scripts) : base(logger)
        {
            this.client = client;
            this.scripts = scripts;
            foreach (ObservableCollection<string> filter in new[] { Languages, Games, Sites })
                filter.Add(Text("Any"));
            Sorts = SortKeys.Select(k => Text("Sort." + k)).ToList();
            SearchCommand = ReactiveCommand.CreateFromTask(() => Load(1));
            PreviousCommand = ReactiveCommand.CreateFromTask(() => Load(page - 1), this.WhenAnyValue(x => x.HasPrevious));
            NextCommand = ReactiveCommand.CreateFromTask(() => Load(page + 1), this.WhenAnyValue(x => x.HasNext));
            SaveCommand = ReactiveCommand.Create(() => { Save(); }, this.WhenAnyValue(x => x.CanSave));
            SaveAndOpenCommand = ReactiveCommand.CreateFromTask(SaveAndOpen, this.WhenAnyValue(x => x.CanSave));
        }

        static string Text(string key)
            => Application.Current?.TryGetResource("Localization.Common.ScriptLibrary." + key, null, out object? text) == true && text is string s ? s : key;

        public ICommand SearchCommand { get; }
        public ICommand PreviousCommand { get; }
        public ICommand NextCommand { get; }
        public ICommand SaveCommand { get; }
        public ICommand SaveAndOpenCommand { get; }

        public ObservableCollection<string> Languages { get; } = new();
        public ObservableCollection<string> Games { get; } = new();
        public ObservableCollection<string> Sites { get; } = new();
        public IReadOnlyList<string> Sorts { get; }
        public ObservableCollection<LibraryListItem> Items { get; } = new();

        public string? Search { get; set; }

        int language, game, site, sort;
        // 0 is any
        public int LanguageIndex { get => language; set => SetFilter(ref language, value); }
        public int GameIndex { get => game; set => SetFilter(ref game, value); }
        public int SiteIndex { get => site; set => SetFilter(ref site, value); }
        public int SortIndex { get => sort; set => SetFilter(ref sort, value); }

        void SetFilter(ref int field, int value, [CallerMemberName] string? name = null)
        {
            if (value < 0 || value == field)
                return;
            field = value;
            this.RaisePropertyChanged(name);
            _ = Load(1);
        }

        int page = 1, pageCount;
        public bool HasPrevious => page > 1;
        public bool HasNext => page < pageCount;
        public string PageText => pageCount == 0 ? "" : $"{page} / {pageCount}";

        // the window loads the list as soon as it is shown
        bool busy = true;
        /// <summary>Whether the list is being loaded.</summary>
        public bool Busy { get => busy; private set => this.RaiseAndSetIfChanged(ref busy, value); }

        bool loadingScript;
        /// <summary>Whether the selected script is being loaded.</summary>
        public bool LoadingScript { get => loadingScript; private set => this.RaiseAndSetIfChanged(ref loadingScript, value); }

        /// <summary>The language to list, as the extension of its files, until the languages of the library are known.</summary>
        public string? StartExtension { get; set; }

        /// <summary>Lists the scripts in the language with this file extension, in a window that is already open.</summary>
        public void ShowLanguage(string extension)
        {
            if (filtersLoaded)
            {
                LanguageIndex = IndexOfLanguage(extension);
                return;
            }
            StartExtension = extension;
            // the languages could not be loaded before
            if (!Busy)
                _ = Load(1);
        }

        /// <summary>Any if the library does not have the language.</summary>
        int IndexOfLanguage(string extension)
            => Math.Max(0, Languages.ToList().FindIndex(name => DownloadedScripts.ExtensionFor(name) == extension));

        string? error;
        public string? Error { get => error; private set => this.RaiseAndSetIfChanged(ref error, value); }

        string? message;
        /// <summary>What was done last, such as where a script was saved.</summary>
        public string? Message { get => message; private set => this.RaiseAndSetIfChanged(ref message, value); }

        bool isEmpty;
        public bool IsEmpty { get => isEmpty; private set => this.RaiseAndSetIfChanged(ref isEmpty, value); }

        LibraryListItem? selected;
        public LibraryListItem? Selected
        {
            get => selected;
            set
            {
                // the list lets go of its selection while it is filled again
                if (filling || ReferenceEquals(selected, value))
                    return;
                this.RaiseAndSetIfChanged(ref selected, value);
                _ = LoadScript(value);
            }
        }

        LibraryScript? script;
        /// <summary>The selected script with its code, once that is loaded.</summary>
        public LibraryScript? Script
        {
            get => script;
            private set
            {
                script = value;
                this.RaisePropertyChanged();
                this.RaisePropertyChanged(nameof(CanSave));
                this.RaisePropertyChanged(nameof(CodeLanguage));
                this.RaisePropertyChanged(nameof(Code));
            }
        }

        public bool CanSave => DownloadedScripts.StrategyFor(Script?.Language) != null;

        public string CodeLanguage => DownloadedScripts.ExtensionFor(Script?.Language) ?? "lua";

        public string Code
        {
            get => Script?.Body ?? "";
            set { } // the editor is read only, but tells its text back
        }

        /// <summary>Fills the window when it opens.</summary>
        public Task Load() => Load(1);

        async Task Load(int number)
        {
            listing.Cancel();
            var mine = listing = CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
            Busy = true;
            IsEmpty = false;
            Error = null;
            try
            {
                if (!filtersLoaded)
                    await LoadFilters(mine.Token);
                static string? Chosen(IReadOnlyList<string> names, int index) => index > 0 && index < names.Count ? names[index] : null;
                var query = new LibraryQuery(Search, Chosen(Languages, language), Chosen(Games, game), Chosen(Sites, site), SortKeys[sort], Math.Max(1, number));
                // starting a request can take a while too, such as looking for a proxy
                LibraryPage result = await Task.Run(() => client.Value.ListAsync(query, mine.Token), mine.Token);
                if (mine.IsCancellationRequested)
                    return;
                Guid? before = selected?.Id;
                filling = true;
                Items.Clear();
                foreach (LibraryListItem item in result.Items)
                    Items.Add(item);
                filling = false;
                selected = Items.FirstOrDefault(i => i.Id == before);
                if (selected == null)
                {
                    loading.Cancel();
                    Script = null;
                }
                page = Math.Max(1, result.Page);
                pageCount = result.PageCount;
                IsEmpty = Items.Count == 0;
                foreach (string name in new[] { nameof(Selected), nameof(HasPrevious), nameof(HasNext), nameof(PageText) })
                    this.RaisePropertyChanged(name);
            }
            catch (OperationCanceledException) { }
            catch (ScriptLibraryException e)
            {
                if (!mine.IsCancellationRequested)
                    Error = e.Message;
                _logger?.LogWarning(e, "Could not list the script library");
            }
            finally
            {
                filling = false;
                if (listing == mine)
                    Busy = false;
            }
        }

        async Task LoadFilters(CancellationToken cancellationToken)
        {
            Task<IReadOnlyList<string>> languages = Task.Run(() => client.Value.LanguagesAsync(cancellationToken), cancellationToken),
                games = Task.Run(() => client.Value.GamesAsync(cancellationToken), cancellationToken),
                sites = Task.Run(() => client.Value.SitesAsync(cancellationToken), cancellationToken);
            await Task.WhenAll(languages, games, sites);
            if (filtersLoaded || cancellationToken.IsCancellationRequested)
                return;
            filtersLoaded = true;
            foreach (string name in languages.Result) Languages.Add(name);
            foreach (string name in games.Result) Games.Add(name);
            foreach (string name in sites.Result) Sites.Add(name);
            if (StartExtension != null)
            {
                // not through the property: the list is about to be loaded anyway
                language = IndexOfLanguage(StartExtension);
                this.RaisePropertyChanged(nameof(LanguageIndex));
            }
        }

        async Task LoadScript(LibraryListItem? item)
        {
            loading.Cancel();
            var mine = loading = CancellationTokenSource.CreateLinkedTokenSource(closed.Token);
            Script = null;
            Error = null;
            Message = null;
            LoadingScript = item != null;
            if (item == null)
                return;
            try
            {
                LibraryScript loaded = await Task.Run(() => client.Value.GetAsync(item.Id, mine.Token), mine.Token);
                if (!mine.IsCancellationRequested)
                    Script = loaded;
            }
            catch (OperationCanceledException) { }
            catch (ScriptLibraryException e)
            {
                if (!mine.IsCancellationRequested)
                    Error = e.Message;
                _logger?.LogWarning(e, "Could not load a script from the library");
            }
            finally
            {
                if (loading == mine)
                    LoadingScript = false;
            }
        }

        /// <summary>Saves what is on the screen, so the user gets the code they saw.</summary>
        string? Save()
        {
            if (Script == null)
                return null;
            Error = null;
            try
            {
                string path = scripts.Save(Script);
                Message = $"{Text("Saved")} {path}";
                return path;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                _logger?.LogError(e, "Could not save a script from the library");
                Error = e.Message;
                return null;
            }
        }

        async Task SaveAndOpen()
        {
            string? strategy = DownloadedScripts.StrategyFor(Script?.Language);
            if (strategy == null || Save() is not string path || OpenScript == null)
                return;
            if (!await OpenScript(strategy, path))
                Error = Text("CannotOpen");
        }

        public void Dispose()
        {
            closed.Cancel();
        }
    }
}
