using Avalonia.Media;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace Gambler.Bot.Classes.Charts
{
    public class RealTimeDataCollection : ObservableCollection<SimpleDataPoint>
    {
        public void AddRange(IList<SimpleDataPoint> items)
        {
            foreach (SimpleDataPoint item in items)
                Items.Add(item);
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, (IList)items, Items.Count - items.Count));
        }
        /// <summary>Swaps all points for these, as one change.</summary>
        public void ReplaceAll(IList<SimpleDataPoint> items)
        {
            if (Items.Count == 0 && items.Count == 0)
                return;
            Items.Clear();
            foreach (SimpleDataPoint item in items)
                Items.Add(item);
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
        public void RemoveRangeAt(int startingIndex, int count)
        {
            // all at once: one by one moves every later point each time
            var points = (List<SimpleDataPoint>)Items;
            var removedItems = points.GetRange(startingIndex, count);
            points.RemoveRange(startingIndex, count);
            if (count > 0)
                OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removedItems, startingIndex));
        }
    }

    /// <summary>One point of a chart. The chart reads the properties by name, see <see cref="BetChartControl"/>.</summary>
    public class SimpleDataPoint
    {
        public double Argument { get; }
        /// <summary>The bet it belongs to. Differs from <see cref="Argument"/> on the edges of a bar.</summary>
        public double Bet { get; }
        public double Value { get; }
        /// <summary>The value to show in the tooltip. Differs from <see cref="Value"/> at the foot of a bar.</summary>
        public double Shown { get; init; }
        public bool Win { get; set; }

        /// <summary>Green for a win, red for a loss.</summary>
        public IBrush Brush => Win ? Brushes.Green : Brushes.Red;

        /// <summary>The top of a bar or area drawn between the value and zero.</summary>
        public double High => Math.Max(0, Value);
        /// <summary>The bottom of a bar or area drawn between the value and zero.</summary>
        public double Low => Math.Min(0, Value);
        public double Zero => 0;

        public SimpleDataPoint(double arg, double val, bool win, double? bet = null)
        {
            Bet = bet ?? arg;
            Argument = arg;
            Value = val;
            Shown = val;
            Win = win;
        }
    }
}
