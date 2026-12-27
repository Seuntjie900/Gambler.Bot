using Avalonia;
using Avalonia.Controls;
using Gambler.Bot.Classes;
using Gambler.Bot.Strategies.Helpers;
using System;
using System.ComponentModel;

namespace Gambler.Bot.Controls
{
    /// <summary>A trigger as a sentence, which follows changes of the trigger and of the language.</summary>
    public class TriggerText : TextBlock
    {
        public static readonly StyledProperty<Trigger?> TriggerProperty = AvaloniaProperty.Register<TriggerText, Trigger?>(nameof(Trigger));
        public static readonly StyledProperty<bool> IsNotificationProperty = AvaloniaProperty.Register<TriggerText, bool>(nameof(IsNotification));
        public static readonly DirectProperty<TriggerText, bool> IsIncompleteProperty =
            AvaloniaProperty.RegisterDirect<TriggerText, bool>(nameof(IsIncomplete), t => t.IsIncomplete);

        bool isIncomplete, attached;

        public TriggerText() => ResourcesChanged += (_, _) => Update();

        protected override Type StyleKeyOverride => typeof(TextBlock);

        public Trigger? Trigger { get => GetValue(TriggerProperty); set => SetValue(TriggerProperty, value); }
        /// <summary>Whether it is one of the app's notifications, instead of a trigger of the bet settings.</summary>
        public bool IsNotification { get => GetValue(IsNotificationProperty); set => SetValue(IsNotificationProperty, value); }
        /// <summary>Whether something the trigger needs isn't filled in.</summary>
        public bool IsIncomplete { get => isIncomplete; private set => SetAndRaise(IsIncompleteProperty, ref isIncomplete, value); }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == TriggerProperty && attached)
            {
                if (change.OldValue is Trigger old)
                    old.PropertyChanged -= Trigger_PropertyChanged;
                if (change.NewValue is Trigger added)
                    added.PropertyChanged += Trigger_PropertyChanged;
            }
            if (change.Property == TriggerProperty || change.Property == IsNotificationProperty)
                Update();
        }

        // only listens while on screen: the trigger lives longer than this control
        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            attached = true;
            if (Trigger != null)
                Trigger.PropertyChanged += Trigger_PropertyChanged;
            Update();
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            attached = false;
            if (Trigger != null)
                Trigger.PropertyChanged -= Trigger_PropertyChanged;
        }

        void Trigger_PropertyChanged(object? sender, PropertyChangedEventArgs e) => Update();

        void Update()
        {
            Text = Trigger == null ? null : TriggerTexts.Describe(Trigger);
            IsIncomplete = Trigger != null && !TriggerTexts.IsComplete(Trigger, IsNotification);
        }
    }
}
