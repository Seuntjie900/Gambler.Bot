using LiveChartsCore.Drawing;
using LiveChartsCore.Motion;
using LiveChartsCore.Painting;

namespace Gambler.Bot.Classes.Charts
{
    /// <summary>Gives single chart points their own colour.</summary>
    public static class PointColor
    {
        static readonly PropertyDefinition[] PaintProperties = { DrawnGeometry.FillProperty, DrawnGeometry.StrokeProperty };

        /// <summary>Colours a point's fill and outline at once, without fading from the old colour.</summary>
        /// <remarks>
        /// The fade crashes the bot. While a new point fades in from "no paint", LiveCharts reads the paint being
        /// drawn at that moment from a static field, which another chart's render thread may be using. When that is
        /// a chart title (a DrawnTask), cloning it throws NotImplementedException. Still so in LiveCharts 2.2.0.
        /// The point's position is still animated.
        /// </remarks>
        public static void Set(DrawnGeometry visual, Paint paint)
        {
            visual.RemoveTransition(PaintProperties);
            visual.Fill = paint;
            visual.Stroke = paint;
        }
    }
}
