using Avalonia;
using Avalonia.Xaml.Interactivity;
using AvaloniaEdit;
using AvaloniaEdit.TextMate;
using Gambler.Bot.Classes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using TextMateSharp.Grammars;

namespace Gambler.Bot.Behaviours
{
    public class EditorBindingBehavior : Behavior<TextEditor>
    {
        private TextEditor _textEditor = null;
        private TextMate.Installation _textMateInstallation = null;
        private RegistryOptions _registryOptions = null;

        public static readonly StyledProperty<string> TextProperty =
            AvaloniaProperty.Register<EditorBindingBehavior, string>(nameof(Text));

        public static readonly StyledProperty<string> LanguageProperty =
            AvaloniaProperty.Register<EditorBindingBehavior, string>(nameof(Language));

        public string Text
        {
            get => GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        public string Language
        {
            get => GetValue(LanguageProperty);
            set => SetValue(LanguageProperty, value);
        }

        protected override void OnAttached()
        {
            base.OnAttached();

            if (AssociatedObject is TextEditor textEditor)
            {

                
                _textEditor = textEditor;
                _registryOptions = new RegistryOptions(ThemeName.DarkPlus);
                //Initial setup of TextMate.
                _textMateInstallation = _textEditor.InstallTextMate(_registryOptions);
                ShowTheme();
                _textEditor.TextChanged += TextChanged;
                
                this.GetObservable(TextProperty).Subscribe(TextPropertyChanged);
                this.GetObservable(LanguageProperty).Subscribe(LanguagePropertyChanged);
                UISettings.Settings.PropertyChanged += Settings_PropertyChanged;
            }
        }

        private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(UISettings.DarkMode))
            {
                ShowTheme();
            }
        }

        void ShowTheme()
        {
            var theme = UISettings.Settings?.DarkMode ?? true ? ThemeName.DarkPlus : ThemeName.LightPlus;
            _textMateInstallation?.SetTheme(_registryOptions.LoadTheme(theme));
        }

        protected override void OnDetaching()
        {
            base.OnDetaching();

            if (_textEditor != null)
            {
                _textEditor.TextChanged -= TextChanged;
            }
            UISettings.Settings.PropertyChanged -= Settings_PropertyChanged;
        }

        private void TextChanged(object sender, EventArgs eventArgs)
        {
            if (_textEditor != null && _textEditor.Document != null)
            {
                Text = _textEditor.Document.Text;
            }
        }

        private void TextPropertyChanged(string text)
        {
            // typing comes back here with the text the editor already has: replacing it would spoil undo
            if (_textEditor != null && _textEditor.Document != null && text != null && _textEditor.Document.Text != text)
            {
                // the text just typed comes back here: putting it in again would replace the whole document
                if (_textEditor.Document.Text == text)
                    return;
                var caretOffset = _textEditor.CaretOffset;
                _textEditor.Document.Text = text;
                _textEditor.CaretOffset = Math.Min(caretOffset, text.Length);
                // another file was loaded: undo must not bring back the previous one
                _textEditor.Document.UndoStack.ClearAll();
            }
        }

        private void LanguagePropertyChanged(string text)
        {
            if (_textEditor != null && text != null)
            {
                _textMateInstallation.SetGrammar(_registryOptions.GetScopeByLanguageId(_registryOptions.GetLanguageByExtension($".{text}").Id));
            }
        }
    }
}
