using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Gambler.Bot.Classes;
using System;

namespace Gambler.Bot.Controls
{
    /// <summary>
    /// Shows a value, such as an enum's, in the current language: the text "Localization.{From}.{Value}".
    /// Without such a text it shows the value itself. Follows changes of the language.
    /// </summary>
    public class LocalizedText : TextBlock
    {
        public static readonly StyledProperty<string?> FromProperty =
            AvaloniaProperty.Register<LocalizedText, string?>(nameof(From));
        public static readonly StyledProperty<object?> ValueProperty =
            AvaloniaProperty.Register<LocalizedText, object?>(nameof(Value));

        /// <summary>Set on a list, such as a combo box, to show its items this way.</summary>
        public static readonly AttachedProperty<string?> ItemsFromProperty =
            AvaloniaProperty.RegisterAttached<LocalizedText, ItemsControl, string?>("ItemsFrom");

        static LocalizedText()
        {
            ItemsFromProperty.Changed.AddClassHandler<ItemsControl>((list, e) =>
            {
                var from = e.NewValue as string;
                list.ItemTemplate = from == null ? null : new FuncDataTemplate<object>((value, _) => new LocalizedText { From = from, Value = value });
            });
        }

        public LocalizedText() => ResourcesChanged += (_, _) => Update();

        protected override Type StyleKeyOverride => typeof(TextBlock);

        public string? From { get => GetValue(FromProperty); set => SetValue(FromProperty, value); }
        public object? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

        public static string? GetItemsFrom(ItemsControl list) => list.GetValue(ItemsFromProperty);
        public static void SetItemsFrom(ItemsControl list, string? value) => list.SetValue(ItemsFromProperty, value);

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == FromProperty || change.Property == ValueProperty)
                Update();
        }

        void Update()
        {
            var value = Value?.ToString();
            Text = value == null ? null : Loc.Find($"{From}.{value}") ?? value;
        }
    }
}
