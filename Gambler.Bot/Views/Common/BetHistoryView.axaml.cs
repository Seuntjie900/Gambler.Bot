using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Gambler.Bot.Controls;
using Gambler.Bot.ViewModels.Common;
using System;
using System.Collections;
using System.ComponentModel;

namespace Gambler.Bot.Views.Common
{
    public partial class BetHistoryView : UserControl
    {
        const string Money = "0.00000000", Number = "0.00##";

        // what each game has of these is shown, in this order. The rest of a bet is for the bot itself.
        static readonly (string Property, string? Format)[] Shown =
        {
            ("DateValue", null), ("BetID", null), ("TotalAmount", Money), ("Currency", null),
            ("High", null), ("Type", null), ("Min", Number), ("Max", Number), ("Min2", Number), ("Max2", Number),
            ("Chance", Number), ("Payout", "0.00######"), ("CardName", null),
            ("Roll", Number), ("ResultName", null), ("Result", Number), ("Crash", Number),
            ("Profit", Money), ("Nonce", null), ("ClientSeed", null), ("ServerSeed", null), ("ServerHash", null),
        };

        BetHistoryViewModel? history;
        Type? shownType;

        public BetHistoryView()
        {
            InitializeComponent();
            DataContextChanged += (_, _) =>
            {
                if (history != null)
                    history.PropertyChanged -= History_PropertyChanged;
                history = DataContext as BetHistoryViewModel;
                if (history != null)
                    history.PropertyChanged += History_PropertyChanged;
                ShowColumns();
            };
        }

        void History_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(BetHistoryViewModel.Bets))
                ShowColumns();
        }

        /// <summary>Gives the grid the columns of the game the bets are of, after the verification.</summary>
        void ShowColumns()
        {
            IList? bets = history?.Bets;
            if (bets == null || bets.Count == 0 || bets[0]!.GetType() == shownType)
                return;
            shownType = bets[0]!.GetType();
            while (BetGrid.Columns.Count > 1)
                BetGrid.Columns.RemoveAt(1);
            foreach (var (property, format) in Shown)
            {
                // a card has a name to show instead of its number
                if (shownType.GetProperty(property) == null || property == "Result" && shownType.GetProperty("ResultName") != null)
                    continue;
                DataGridColumn column = property == "High"
                    ? new DataGridTemplateColumn { CellTemplate = new FuncDataTemplate<object>((_, _) => Side()) }
                    : new DataGridTextColumn { Binding = new ReflectionBinding(property) { StringFormat = format == null ? null : "{0:" + format + "}" } };
                column.Header = new LocalizedText { From = "BetColumn", Value = property };
                column.SortMemberPath = property;
                BetGrid.Columns.Add(column);
            }
        }

        static LocalizedText Side() => new()
        {
            From = "BetSide",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new(8, 0),
            [!LocalizedText.ValueProperty] = new ReflectionBinding("High"),
        };
    }
}
