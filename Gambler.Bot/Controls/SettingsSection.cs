using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Linq;

namespace Gambler.Bot.Controls
{
    /// <summary>
    /// A group of settings that folds away. Its header shows whether anything in it is on: with a switch for the whole
    /// group, or with the number of <see cref="RuleRow"/>s that are on. It starts closed and opens when something is
    /// switched on, also when that happens by loading other settings.
    /// </summary>
    public class SettingsSection : Expander
    {
        public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<SettingsSection, string?>(nameof(Title));
        public static readonly StyledProperty<bool> HasSwitchProperty = AvaloniaProperty.Register<SettingsSection, bool>(nameof(HasSwitch));
        public static readonly StyledProperty<bool> IsOnProperty =
            AvaloniaProperty.Register<SettingsSection, bool>(nameof(IsOn), defaultBindingMode: BindingMode.TwoWay);

        readonly TextBlock countText = new() { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        readonly Border count;
        bool wasActive, updating;

        public SettingsSection()
        {
            Classes.Add("section"); // styles see this as an Expander
            var title = new TextBlock { FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, [!TextBlock.TextProperty] = this[!TitleProperty] };
            count = new Border { Classes = { "count" }, Child = countText, IsVisible = false };
            count.Bind(ToolTip.TipProperty, this.GetResourceObservable("Localization.Common.Rule.Active"));
            var toggle = new ToggleSwitch
            {
                Classes = { "theme-solid", "accent" },
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                [!IsVisibleProperty] = this[!HasSwitchProperty],
                [!!ToggleSwitch.IsCheckedProperty] = this[!!IsOnProperty],
            };
            Grid.SetColumn(count, 1);
            Grid.SetColumn(toggle, 2);
            Header = new Grid { ColumnDefinitions = new("Auto,Auto,*"), ColumnSpacing = 8, MinHeight = 26, Children = { title, count, toggle } };
            Update();
        }

        protected override Type StyleKeyOverride => typeof(Expander);

        public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
        /// <summary>Whether the whole group is switched on and off with <see cref="IsOn"/>.</summary>
        public bool HasSwitch { get => GetValue(HasSwitchProperty); set => SetValue(HasSwitchProperty, value); }
        public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == IsOnProperty || change.Property == HasSwitchProperty || change.Property == ContentProperty || change.Property == DataContextProperty)
                Update();
        }

        protected override void OnAttachedToLogicalTree(LogicalTreeAttachmentEventArgs e)
        {
            base.OnAttachedToLogicalTree(e);
            Update();
        }

        /// <summary>
        /// Looks again at what is on, shortly: going to another tab and back switches everything off and on for a moment,
        /// which must not open what was closed.
        /// </summary>
        internal void Update()
        {
            if (updating)
                return;
            updating = true;
            Dispatcher.UIThread.Post(Refresh, DispatcherPriority.Loaded);
        }

        void Refresh()
        {
            updating = false;
            if (DataContext == null || !((ILogical)this).IsAttachedToLogicalTree)
                return;
            int on = this.GetLogicalDescendants().OfType<RuleRow>().Count(r => r.IsOn);
            countText.Text = on.ToString();
            count.IsVisible = on > 0;
            PseudoClasses.Set(":off", HasSwitch && !IsOn);
            bool active = IsOn || on > 0;
            // only when it becomes active: a section closed by hand stays closed
            if (active && !wasActive)
                IsExpanded = true;
            wasActive = active;
        }
    }
}
