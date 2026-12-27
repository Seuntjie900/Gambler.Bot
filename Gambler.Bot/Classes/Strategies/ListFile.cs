using Gambler.Bot.Classes;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reactive.Linq;
using System.Threading.Tasks;

namespace Gambler.Bot.Classes.Strategies
{
    /// <summary>A strategy editor whose bets can be opened from and saved to a text file.</summary>
    public interface IHasListFile
    {
        ListFile ListFile { get; }
    }

    /// <summary>Opens and saves a strategy's list of bets. The view shows the file pickers.</summary>
    /// <param name="load">Replaces the list with a file's text. Throws a <see cref="FormatException"/> if it is not a list.</param>
    /// <param name="save">Gives the list as text.</param>
    public sealed class ListFile(Action<string> load, Func<string> save, ILogger logger)
    {
        static List<FilePickerFileType> Types => new()
        {
            new FilePickerFileType(Loc.Text("Files.Text")) { Patterns = new[] { "*.txt", "*.csv" } },
            FilePickerFileTypes.All,
        };

        public Interaction<FilePickerOpenOptions, string?> OpenFileInteraction { get; } = new();
        public Interaction<FilePickerSaveOptions, string?> SaveFileInteraction { get; } = new();

        public async Task OpenAsync()
        {
            try
            {
                string? file = await OpenFileInteraction.Handle(new FilePickerOpenOptions { Title = Loc.Text("Files.OpenList"), FileTypeFilter = Types });
                if (file != null)
                    load(await File.ReadAllTextAsync(file));
            }
            catch (Exception e)
            {
                logger?.LogError(e, "Opening a bet list failed");
                await MessageBox.Show(Loc.Text("Files.ListNotLoaded", e.Message), Loc.Text("Files.ListNotLoaded.Title"), MessageBoxButtons.OK, MessageBoxImage.Error);
            }
        }

        public async Task SaveAsync()
        {
            try
            {
                string? file = await SaveFileInteraction.Handle(new FilePickerSaveOptions
                {
                    Title = Loc.Text("Files.SaveList"),
                    DefaultExtension = ".txt",
                    ShowOverwritePrompt = true,
                    FileTypeChoices = Types,
                    SuggestedFileName = "bets.txt",
                });
                if (file != null)
                    await File.WriteAllTextAsync(file, save());
            }
            catch (Exception e)
            {
                logger?.LogError(e, "Saving a bet list failed");
                await MessageBox.Show(Loc.Text("Files.ListNotSaved", e.Message), Loc.Text("Files.ListNotSaved.Title"), MessageBoxButtons.OK, MessageBoxImage.Error);
            }
        }
    }
}
