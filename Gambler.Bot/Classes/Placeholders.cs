using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Gambler.Bot.Classes
{
    /// <summary>
    /// Lets the language choose whether placeholders are slanted. The theme always slants them, but the usual fonts
    /// have no slanted Arabic letters and show boxes instead. Styles can't change it: the theme sets it on the text itself.
    /// </summary>
    static class Placeholders
    {
        /// <summary>For every text and combo box that gets its template from now on.</summary>
        public static void FollowLanguage()
        {
            TemplatedControl.TemplateAppliedEvent.AddClassHandler<TextBox>((box, e) => Follow(box, e, "PART_Placeholder"));
            TemplatedControl.TemplateAppliedEvent.AddClassHandler<ComboBox>((box, e) => Follow(box, e, "placeholder"));
        }

        static void Follow(TemplatedControl control, TemplateAppliedEventArgs e, string name)
        {
            // see App.axaml
            if (e.NameScope.Find(name) is TextBlock placeholder)
                placeholder.Bind(TextBlock.FontStyleProperty, control.GetResourceObservable("LanguagePlaceholderStyle"));
        }
    }
}
