using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Xaml.Interactivity;
using AvaloniaEdit;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Gambler.Bot.Strategies.ScriptEditing;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Behaviours
{
    /// <summary>
    /// Helps with writing scripts: completes names, marks syntax errors, explains the name at the
    /// caret and comments lines out. What it knows comes from <see cref="ScriptAssistant"/> and
    /// <see cref="ScriptSyntax"/>.
    /// </summary>
    public class ScriptHelpBehavior : Behavior<TextEditor>
    {
        /// <summary>How long typing must stop before the script is checked.</summary>
        static readonly TimeSpan CheckDelay = TimeSpan.FromMilliseconds(500);

        /// <summary>The script's file extension, without the dot.</summary>
        public static readonly StyledProperty<string?> LanguageProperty =
            AvaloniaProperty.Register<ScriptHelpBehavior, string?>(nameof(Language));

        /// <summary>The first syntax error, or null if there is none.</summary>
        public static readonly StyledProperty<ScriptProblem?> ProblemProperty =
            AvaloniaProperty.Register<ScriptHelpBehavior, ScriptProblem?>(nameof(Problem), defaultBindingMode: BindingMode.TwoWay);

        public string? Language
        {
            get => GetValue(LanguageProperty);
            set => SetValue(LanguageProperty, value);
        }

        public ScriptProblem? Problem
        {
            get => GetValue(ProblemProperty);
            set => SetValue(ProblemProperty, value);
        }

        readonly ProblemMarker marker = new();
        CompletionWindow? completions;
        ScriptCompletion? completion;
        bool completionAsked;
        Popup? help;
        string helpSection = "";
        CancellationTokenSource? check;

        ScriptLanguage? ScriptLanguage => ScriptLanguages.FromExtension(Language);

        protected override void OnAttached()
        {
            base.OnAttached();
            if (AssociatedObject is not TextEditor editor)
                return;
            editor.TextChanged += TextChanged;
            editor.TextArea.TextEntered += TextEntered;
            // before the editor and the completion list see the key
            editor.AddHandler(InputElement.KeyDownEvent, KeyDown, RoutingStrategies.Tunnel);
            editor.TextArea.TextView.BackgroundRenderers.Add(marker);
        }

        protected override void OnDetaching()
        {
            base.OnDetaching();
            CloseAll();
            if (AssociatedObject is not TextEditor editor)
                return;
            editor.TextChanged -= TextChanged;
            editor.TextArea.TextEntered -= TextEntered;
            editor.RemoveHandler(InputElement.KeyDownEvent, KeyDown);
            editor.TextArea.TextView.BackgroundRenderers.Remove(marker);
        }

        protected override void OnAttachedToVisualTree()
        {
            base.OnAttachedToVisualTree();
            CheckSoon();
        }

        protected override void OnDetachedFromVisualTree()
        {
            base.OnDetachedFromVisualTree();
            CloseAll();
        }

        void CloseAll()
        {
            check?.Cancel();
            completions?.Hide();
            CloseHelp();
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == LanguageProperty)
                CheckSoon();
        }

        void TextChanged(object? sender, EventArgs e)
        {
            CloseHelp();
            UpdateCompletions();
            CheckSoon();
        }

        void KeyDown(object? sender, KeyEventArgs e)
        {
            if (AssociatedObject is not TextEditor editor || !editor.TextArea.IsKeyboardFocusWithin)
                return;
            // the search box is in the text area too, and its keys are its own
            if (editor.SearchPanel is { IsOpened: true, IsKeyboardFocusWithin: true })
                return;

            bool helpWasOpen = help != null;
            if (e.Key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt))
                CloseHelp();

            if (e.Key == Key.F1 && e.KeyModifiers == KeyModifiers.None)
            {
                if (helpWasOpen)
                    OpenGuide();
                else
                    ShowHelp();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && helpWasOpen)
                e.Handled = true;
            else if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control)
            {
                ShowCompletions(asked: true);
                e.Handled = true;
            }
            else if (e.KeyModifiers == KeyModifiers.Control && (e.Key is Key.Oem2 or Key.Divide || e.KeySymbol == "/"))
            {
                ToggleComment();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && completion != null && completions?.CompletionList.SelectedItem is CompletionItem selected && completion.IsComplete(selected.Entry))
                // nothing left to complete: let Enter start a new line
                completions.Hide();
        }

        #region Completion

        void TextEntered(object? sender, TextInputEventArgs e)
        {
            if (completions != null || AssociatedObject is not TextEditor editor || string.IsNullOrEmpty(e.Text))
                return;
            // once per word, so that a list closed with Escape stays away
            int start = editor.CaretOffset - 1;
            char before = start > 0 ? editor.Document.GetCharAt(start - 1) : ' ';
            if (e.Text == "." || (char.IsLetter(e.Text[0]) && !char.IsLetterOrDigit(before) && before != '_'))
                ShowCompletions(asked: false);
        }

        void ShowCompletions(bool asked)
        {
            completions?.Hide();
            if (AssociatedObject is not TextEditor editor || editor.IsReadOnly || ScriptLanguage is not ScriptLanguage language)
                return;
            var found = ScriptAssistant.Complete(editor.Document.Text, editor.CaretOffset, language, asked);
            if (found == null)
                return;

            var window = new CompletionWindow(editor.TextArea)
            {
                Width = 340,
                MaxHeight = 400,
                StartOffset = found.Start,
                EndOffset = found.End,
            };
            // ScriptAssistant does the matching
            window.CompletionList.IsFiltering = false;
            AddDescription(window);
            window.Closed += (_, _) =>
            {
                if (completions == window)
                {
                    completions = null;
                    completion = null;
                }
            };
            completions = window;
            completionAsked = asked;
            Fill(window, found);
            window.Show();
            ShowEntries(window);
        }

        /// <summary>Follows what is typed while the list is open.</summary>
        void UpdateCompletions()
        {
            if (completions is not CompletionWindow window || completion == null || AssociatedObject is not TextEditor editor || ScriptLanguage is not ScriptLanguage language)
                return;
            var found = ScriptAssistant.Complete(editor.Document.Text, editor.CaretOffset, language, completionAsked);
            if (found == null || found.Start != completion.Start)
            {
                window.Hide();
                return;
            }
            Fill(window, found);
            window.EndOffset = found.End;
            ShowEntries(window);
        }

        void Fill(CompletionWindow window, ScriptCompletion found)
        {
            completion = found;
            var items = window.CompletionList.CompletionData;
            items.Clear();
            foreach (ScriptEntry entry in found.Entries)
                items.Add(new CompletionItem(entry));
        }

        static void ShowEntries(CompletionWindow window)
        {
            if (window.CompletionList.ListBox is not { } list)
                return;
            // the list box does not notice that the names were replaced
            list.ItemsSource = window.CompletionList.CompletionData.ToList();
            list.SelectedIndex = 0;
            list.ScrollIntoView(0);
        }

        /// <summary>Shows what the selected name is for, below the list.</summary>
        static void AddDescription(CompletionWindow window)
        {
            var description = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(6, 4) };
            DockPanel.SetDock(description, Dock.Bottom);
            window.CompletionList.SelectionChanged += (_, _) =>
            {
                // nothing is selected for a moment while the list is filled again
                if (window.CompletionList.SelectedItem is CompletionItem selected)
                    description.Text = selected.Entry.Help;
            };
            // leaves room for the description, whatever the length of the list
            window.CompletionList.MaxHeight = 225;
            window.Child = null;
            window.Child = new FlyoutPresenter
            {
                Padding = new Thickness(0),
                MaxWidth = window.Width,
                Content = new DockPanel { Children = { description, window.CompletionList } },
            };
        }

        sealed class CompletionItem(ScriptEntry entry) : ICompletionData
        {
            public ScriptEntry Entry => entry;
            public IImage? Image => null;
            public string Text => entry.Name;
            public object Content => entry.Signature;
            // shown below the list instead of in a tooltip
            public object? Description => null;
            public double Priority => 0;

            public void Complete(TextArea textArea, ISegment segment, EventArgs e)
            {
                bool call = entry.Kind == ScriptEntryKind.Function
                    && (segment.EndOffset >= textArea.Document.TextLength || textArea.Document.GetCharAt(segment.EndOffset) != '(');
                int start = segment.Offset;
                string text = call ? entry.Name + "()" : entry.Name;
                textArea.Document.Replace(segment, text);
                // between the parentheses if there is something to fill in
                textArea.Caret.Offset = start + text.Length - (call && entry.Parameters.Count > 0 ? 1 : 0);
            }
        }

        #endregion

        #region Syntax check

        /// <summary>Checks the script once typing has stopped.</summary>
        async void CheckSoon()
        {
            check?.Cancel();
            if (AssociatedObject is not TextEditor editor)
                return;
            var cancel = check = new CancellationTokenSource();
            try
            {
                await Task.Delay(CheckDelay, cancel.Token);
                ScriptProblem? found = null;
                if (ScriptLanguage is ScriptLanguage language && editor.Document?.Text is string script)
                    found = await Task.Run(() => ScriptSyntax.Check(script, language), cancel.Token);
                if (cancel.IsCancellationRequested)
                    return;
                marker.Mark(editor.TextArea.TextView, found);
                Problem = found;
            }
            catch (OperationCanceledException)
            {
                // typing went on, or the editor was closed
            }
            catch (Exception)
            {
                // no parser on this platform, or it failed: carry on without the check
                if (cancel.IsCancellationRequested)
                    return;
                marker.Mark(editor.TextArea.TextView, null);
                Problem = null;
            }
        }

        /// <summary>Moves the caret to the syntax error.</summary>
        public void GoToProblem()
        {
            if (AssociatedObject is not TextEditor editor || Problem is not ScriptProblem problem)
                return;
            var line = editor.Document.GetLineByNumber(Math.Clamp(problem.Line, 1, editor.Document.LineCount));
            editor.CaretOffset = line.Offset + Math.Clamp(problem.Column - 1, 0, line.Length);
            editor.ScrollToLine(line.LineNumber);
            editor.TextArea.Focus();
        }

        /// <summary>Draws a wavy line under the line with the error, from where the error is.</summary>
        sealed class ProblemMarker : IBackgroundRenderer
        {
            static readonly IPen pen = new Pen(Brushes.Red, 1.2).ToImmutable();
            TextAnchor? anchor;
            TextDocument? document;

            public KnownLayer Layer => KnownLayer.Selection;

            public void Mark(TextView view, ScriptProblem? problem)
            {
                anchor = null;
                document = view.Document;
                if (problem != null && document != null)
                {
                    var line = document.GetLineByNumber(Math.Clamp(problem.Line, 1, document.LineCount));
                    // an anchor, so that the mark moves along until the next check
                    anchor = document.CreateAnchor(line.Offset + Math.Clamp(problem.Column - 1, 0, line.Length));
                    anchor.SurviveDeletion = true;
                }
                view.InvalidateLayer(Layer);
            }

            public void Draw(TextView view, DrawingContext context)
            {
                if (anchor == null || view.Document != document || document == null || !view.VisualLinesValid)
                    return;
                var line = document.GetLineByOffset(Math.Min(anchor.Offset, document.TextLength));
                int start = anchor.Offset;
                if (start >= line.EndOffset || string.IsNullOrWhiteSpace(document.GetText(line.Offset, start - line.Offset)))
                    start = line.Offset + TextUtilities.GetLeadingWhitespace(document, line).Length;
                // nothing to underline on an empty line, such as the last: draw at the margin
                foreach (Rect rect in BackgroundGeometryBuilder.GetRectsForSegment(view, new TextSegment { StartOffset = start, EndOffset = line.EndOffset }, extendToFullWidthAtLineEnd: false))
                    DrawWave(context, rect.BottomLeft, Math.Max(rect.Width, 20));
            }

            static void DrawWave(DrawingContext context, Point from, double width)
            {
                const double step = 3;
                var wave = new StreamGeometry();
                using (var path = wave.Open())
                {
                    path.BeginFigure(new Point(from.X, from.Y - 1), isFilled: false);
                    for (int i = 1; i * step <= width; i++)
                        path.LineTo(new Point(from.X + i * step, from.Y - (i % 2 == 0 ? 1 : 3)));
                    path.EndFigure(isClosed: false);
                }
                context.DrawGeometry(null, pen, wave);
            }
        }

        #endregion

        #region Help

        /// <summary>Explains the name at the caret.</summary>
        public void ShowHelp()
        {
            CloseHelp();
            completions?.Hide();
            if (AssociatedObject is not TextEditor editor || ScriptLanguage is not ScriptLanguage language)
                return;
            string script = editor.Document.Text;
            ScriptEntry? entry = ScriptAssistant.Help(script, editor.CaretOffset, language);
            helpSection = entry?.Section ?? "";

            var name = new TextBlock { Text = entry?.Signature ?? ScriptAssistant.Word(script, editor.CaretOffset), FontFamily = editor.FontFamily, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
            name.IsVisible = name.Text.Length > 0;
            var description = new TextBlock { Text = entry?.Help, TextWrapping = TextWrapping.Wrap };
            if (entry == null)
                description.Bind(TextBlock.TextProperty, editor.GetResourceObservable("Localization.Strategy.Programmer.NoHelp"));
            var guide = new Button { HorizontalAlignment = HorizontalAlignment.Left };
            guide.Bind(ContentControl.ContentProperty, editor.GetResourceObservable("Localization.Strategy.Programmer.OpenGuide"));
            guide.Click += (_, _) =>
            {
                CloseHelp();
                OpenGuide();
            };

            var view = editor.TextArea.TextView;
            view.EnsureVisualLines();
            var caret = editor.TextArea.Caret.CalculateCaretRectangle().Translate(-view.ScrollOffset);
            var popup = new Popup
            {
                PlacementTarget = view,
                Placement = PlacementMode.AnchorAndGravity,
                PlacementAnchor = Avalonia.Controls.Primitives.PopupPositioning.PopupAnchor.BottomLeft,
                PlacementGravity = Avalonia.Controls.Primitives.PopupPositioning.PopupGravity.BottomRight,
                PlacementRect = caret,
                IsLightDismissEnabled = true,
                Child = new FlyoutPresenter
                {
                    Content = new StackPanel { Spacing = 6, Margin = new Thickness(8), MaxWidth = 380, Children = { name, description, guide } },
                },
            };
            // for the theme and the language
            ((ISetLogicalParent)popup).SetParent(editor);
            popup.Closed += (_, _) =>
            {
                ((ISetLogicalParent)popup).SetParent(null);
                if (help == popup)
                    help = null;
            };
            help = popup;
            popup.IsOpen = true;
        }

        void CloseHelp()
        {
            if (help != null)
                help.IsOpen = false;
        }

        async void OpenGuide()
        {
            if (AssociatedObject is not TextEditor editor || TopLevel.GetTopLevel(editor) is not TopLevel top)
                return;
            string anchor = helpSection.Length > 0 ? "#" + helpSection : "";
            try
            {
                await top.Launcher.LaunchUriAsync(new Uri(ScriptCatalog.GuideUrl + anchor));
            }
            catch (Exception)
            {
                // no browser to open it with
            }
        }

        #endregion

        /// <summary>Comments the selected lines out, or in again.</summary>
        public void ToggleComment()
        {
            if (AssociatedObject is not TextEditor editor || editor.IsReadOnly || ScriptLanguage is not ScriptLanguage language)
                return;
            var document = editor.Document;
            int selectionStart = editor.SelectionStart, selectionEnd = selectionStart + editor.SelectionLength;
            var first = document.GetLineByOffset(selectionStart);
            var last = document.GetLineByOffset(selectionEnd);
            // a selection that stops before the first character of a line does not include it
            if (last.LineNumber > first.LineNumber && selectionEnd == last.Offset)
                last = last.PreviousLine;

            string lines = document.GetText(first.Offset, last.EndOffset - first.Offset);
            string changed = ScriptComments.Toggle(lines, language);
            if (changed == lines)
                return;
            bool selected = editor.SelectionLength > 0;
            // from the end of the line, which the change does not move the caret past
            int caretFromEnd = last.EndOffset - editor.CaretOffset;
            document.Replace(first.Offset, lines.Length, changed);
            int end = first.Offset + changed.Length;
            if (selected)
                editor.Select(first.Offset, changed.Length);
            else
                editor.CaretOffset = Math.Clamp(end - caretFromEnd, first.Offset, end);
            editor.TextArea.Focus();
        }
    }
}
