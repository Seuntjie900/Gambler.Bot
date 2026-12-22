using ActiproSoftware.UI.Avalonia.Controls;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Gambler.Bot.Classes.Charts;
using Gambler.Bot.ViewModels.Common;
using LiveChartsCore.Kernel;
using LiveChartsCore.Kernel.Sketches;
using System;

namespace Gambler.Bot.Views.Common
{
    public partial class LiveChartsView : UserControl
    {
        // Repaints the chart once when it can be seen again after points were added out of sight.
        // See ChartRepaintGate for why LiveCharts does not do this by itself.
        readonly ChartRepaintGate repaintGate = new();
        LiveChartsViewModel viewModel;
        Window window;
        bool frameRequested;

        public LiveChartsView()
        {
            InitializeComponent();
        }

        protected override void OnDataContextChanged(EventArgs e)
        {
            base.OnDataContextChanged(e);
            if (viewModel != null)
                viewModel.DataChanged -= OnChartDataChanged;
            viewModel = DataContext as LiveChartsViewModel;
            if (viewModel != null)
                viewModel.DataChanged += OnChartDataChanged;
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            window = TopLevel.GetTopLevel(this) as Window;
            if (window != null)
                window.PropertyChanged += OnWindowPropertyChanged;
            LayoutUpdated += OnLayoutUpdated;
            Chart.CoreChart.Measuring += OnChartMeasuring;
            UpdateVisibility();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            if (window != null)
                window.PropertyChanged -= OnWindowPropertyChanged;
            window = null;
            LayoutUpdated -= OnLayoutUpdated;
            Chart.CoreChart.Measuring -= OnChartMeasuring;
        }

        async void OnSaveImageClick(object sender, RoutedEventArgs e)
        {
            try
            {
                // Draw the image before asking where to save it: a live chart moves on while the dialog is open.
                var png = ChartImage.ToPng(Chart);
                var name = viewModel?.SelectedChart?.Name ?? "Chart";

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

        void OnChartDataChanged(object sender, EventArgs e) => repaintGate.DataChanged();

        void OnChartMeasuring(IChartView chart) => repaintGate.Measured();

        void OnWindowPropertyChanged(object sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == Window.WindowStateProperty)
                UpdateVisibility();
        }

        // Showing a hidden ancestor (IsVisible bindings in the parent views) always runs a layout pass.
        void OnLayoutUpdated(object sender, EventArgs e) => UpdateVisibility();

        void UpdateVisibility()
        {
            bool visible = IsEffectivelyVisible && window?.WindowState != WindowState.Minimized;
            if (repaintGate.VisibilityChanged(visible))
                RequestRepaintFrame();
        }

        void RequestRepaintFrame()
        {
            if (frameRequested)
                return;
            var topLevel = TopLevel.GetTopLevel(this);
            if (topLevel == null)
                return;
            frameRequested = true;
            topLevel.RequestAnimationFrame(_ =>
            {
                frameRequested = false;
                if (!repaintGate.TryStartAttempt())
                    return;
                // Make sure a frame gets drawn, so LiveCharts does not skip the update below,
                // then update now rather than after the usual throttle.
                Chart.CoreChart.Canvas.Invalidate();
                Chart.CoreChart.Update(new ChartUpdateParams { IsAutomaticUpdate = false, Throttling = false });
                if (repaintGate.IsRepaintPending)
                    RequestRepaintFrame();
            });
        }
    }
}
