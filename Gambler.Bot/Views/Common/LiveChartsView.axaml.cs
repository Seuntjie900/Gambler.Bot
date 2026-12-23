using Gambler.Bot.Classes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Gambler.Bot.Classes.Charts;
using Gambler.Bot.ViewModels.Common;
using System;

namespace Gambler.Bot.Views.Common
{
    public partial class LiveChartsView : UserControl
    {
        public LiveChartsView()
        {
            InitializeComponent();
        }

        async void OnSaveImageClick(object sender, RoutedEventArgs e)
        {
            try
            {
                // Draw the image before asking where to save it: a live chart moves on while the dialog is open.
                var png = ChartImage.ToPng(Chart);
                var name = (DataContext as LiveChartsViewModel)?.SelectedChart?.Name ?? "Chart";

                var file = await TopLevel.GetTopLevel(this).StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Save chart image",
                    SuggestedFileName = $"{name} {DateTime.Now:yyyy-MM-dd HH-mm-ss}.png",
                    DefaultExtension = "png",
                    ShowOverwritePrompt = true,
                    FileTypeChoices = new[] { FilePickerFileTypes.ImagePng }
                });
                if (file == null)
                    return;

                using (file)
                {
                    await using var stream = await file.OpenWriteAsync();
                    await stream.WriteAsync(png);
                }
            }
            catch (Exception ex)
            {
                await MessageBox.Show("Could not save the chart image: " + ex.Message, "Save chart image", MessageBoxButtons.OK);
            }
        }
    }
}
