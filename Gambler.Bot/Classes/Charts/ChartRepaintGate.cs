namespace Gambler.Bot.Classes.Charts
{
    /// <summary>
    /// Decides when a live chart needs one forced repaint after being out of sight.
    /// </summary>
    /// <remarks>
    /// LiveCharts skips a chart update when no frame was drawn since its last one. A minimized window
    /// or a hidden chart draws no frames, so points added meanwhile are measured late or not at all,
    /// and the chart shows old data until something else (such as a resize) updates it.
    /// This gate never asks for work while the chart is out of sight: it only remembers that data
    /// changed, and asks for one repaint when the chart can be seen again.
    /// Because the first update after showing can still be skipped (no frame drawn yet), the repaint
    /// is retried once per frame, up to <see cref="MaxAttempts"/> times, until the chart reports a measure.
    /// Not thread-safe: use it from the UI thread only.
    /// </remarks>
    public sealed class ChartRepaintGate
    {
        /// <summary>The most frames a repaint is retried on before giving up.</summary>
        public const int MaxAttempts = 10;

        bool visible = true;
        bool dirty;
        int attemptsLeft;

        /// <summary>True while the chart can be seen (window not minimized, chart effectively visible).</summary>
        public bool IsVisible => visible;

        /// <summary>True when data changed while the chart was out of sight and no repaint has started yet.</summary>
        public bool IsDirty => dirty;

        /// <summary>True while a repaint has been asked for and the chart has not measured yet.</summary>
        public bool IsRepaintPending => attemptsLeft > 0;

        /// <summary>Call when the chart's data changes. Only remembers it when the chart is out of sight.</summary>
        public void DataChanged()
        {
            if (!visible)
                dirty = true;
        }

        /// <summary>
        /// Call when the chart becomes visible or hidden.
        /// Returns true when a repaint should start now: the chart just became visible and data changed meanwhile.
        /// </summary>
        public bool VisibilityChanged(bool isVisible)
        {
            if (isVisible == visible)
                return false;
            visible = isVisible;
            if (!visible)
            {
                // Never repaint while out of sight; a pending repaint waits for the next show.
                if (attemptsLeft > 0)
                    dirty = true;
                attemptsLeft = 0;
                return false;
            }
            if (!dirty)
                return false;
            dirty = false;
            attemptsLeft = MaxAttempts;
            return true;
        }

        /// <summary>
        /// Call once per frame while <see cref="IsRepaintPending"/>.
        /// Returns true when the chart should be asked to update on this frame.
        /// </summary>
        public bool TryStartAttempt()
        {
            if (!visible || attemptsLeft <= 0)
                return false;
            attemptsLeft--;
            return true;
        }

        /// <summary>Call when the chart measured (redrew its points). Ends a pending repaint.</summary>
        public void Measured()
        {
            if (visible)
                attemptsLeft = 0;
        }
    }
}
