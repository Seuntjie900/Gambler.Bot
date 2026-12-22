using Avalonia;
using Avalonia.Controls;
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
