using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.LogicalTree;

namespace Gambler.Bot.Controls
{
    /// <summary>
    /// A rule that can be switched on, with its value: "[x] Stop after [100] bets". The value can be
    /// changed while the rule is off too, so that it is right when the rule is switched on.
    /// </summary>
    public partial class RuleRow : UserControl
    {
        public static readonly StyledProperty<bool> IsOnProperty =
            AvaloniaProperty.Register<RuleRow, bool>(nameof(IsOn), defaultBindingMode: BindingMode.TwoWay);
        public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<RuleRow, string?>(nameof(Label));
        public static readonly StyledProperty<decimal?> ValueProperty =
            AvaloniaProperty.Register<RuleRow, decimal?>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);
        public static readonly StyledProperty<string> FormatProperty = AvaloniaProperty.Register<RuleRow, string>(nameof(Format), "");
        public static readonly StyledProperty<string?> UnitProperty = AvaloniaProperty.Register<RuleRow, string?>(nameof(Unit));
        public static readonly StyledProperty<object?> EditorProperty = AvaloniaProperty.Register<RuleRow, object?>(nameof(Editor));
        public static readonly DirectProperty<RuleRow, bool> NeedsValueProperty =
            AvaloniaProperty.RegisterDirect<RuleRow, bool>(nameof(NeedsValue), r => r.NeedsValue);

        bool needsValue;

        public RuleRow()
        {
            InitializeComponent();
            Update();
        }

        public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
        /// <summary>The text before the value.</summary>
        public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
        public decimal? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
        public string Format { get => GetValue(FormatProperty); set => SetValue(FormatProperty, value); }
        /// <summary>The text after the value.</summary>
        public string? Unit { get => GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
        /// <summary>Shown instead of the number box, for values that aren't one number.</summary>
        public object? Editor { get => GetValue(EditorProperty); set => SetValue(EditorProperty, value); }
        /// <summary>The rule is on but has no usable value.</summary>
        public bool NeedsValue { get => needsValue; private set => SetAndRaise(NeedsValueProperty, ref needsValue, value); }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == IsOnProperty || change.Property == ValueProperty || change.Property == EditorProperty)
                Update();
            if (change.Property == IsOnProperty)
                this.FindLogicalAncestorOfType<SettingsSection>()?.Update();
        }

        void Update()
        {
            NeedsValue = IsOn && Editor == null && !(Value > 0);
            PseudoClasses.Set(":off", !IsOn);
        }
    }
}
