using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Gambler.Bot.Classes.Strategies;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web;

namespace Gambler.Bot.Classes
{
    internal class IOHelper
    {
        public static async Task SaveFile(IInteractionContext<FilePickerSaveOptions, string?> interaction, TopLevel topLevel)
        {
            
            var storage = topLevel.StorageProvider;
            var options = interaction.Input;
            var dirs = await storage.SaveFilePickerAsync(options);
            interaction.SetOutput(LocalPath(dirs));
        }

        public static async Task OpenFile(IInteractionContext<FilePickerOpenOptions, string?> interaction, TopLevel topLevel)
        {
            
            var storage = topLevel.StorageProvider;
            var options = interaction.Input;
            var dirs = await storage.OpenFilePickerAsync(options);
            interaction.SetOutput(LocalPath(dirs.FirstOrDefault()));
        }

        // decoding the address instead turns a + in a file name into a space
        static string? LocalPath(IStorageItem? item) => item?.TryGetLocalPath() ?? HttpUtility.UrlDecode(item?.Path.AbsolutePath);

        public static async Task OpenFolder(IInteractionContext<FolderPickerOpenOptions, string?> interaction, TopLevel topLevel)
        {
            var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(interaction.Input);
            interaction.SetOutput(LocalPath(folders.FirstOrDefault()));
        }

        /// <summary>Lets a strategy's view show the file pickers for its list of bets.</summary>
        public static void HandleListFile(Control view)
        {
            view.DataContextChanged += (_, _) =>
            {
                if (view.DataContext is not IHasListFile editor)
                    return;
                editor.ListFile.OpenFileInteraction.RegisterHandler(c => OpenFile(c, TopLevel.GetTopLevel(view)));
                editor.ListFile.SaveFileInteraction.RegisterHandler(c => SaveFile(c, TopLevel.GetTopLevel(view)));
            };
        }
    }
}
