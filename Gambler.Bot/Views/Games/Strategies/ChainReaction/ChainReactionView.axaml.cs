using Avalonia.Controls;
using Gambler.Bot.Classes;
using Gambler.Bot.ViewModels.Strategies;
using System;

namespace Gambler.Bot.Views.Games.Strategies.ChainReaction
{
    public partial class ChainReactionView : UserControl
    {
        public ChainReactionView()
        {
            InitializeComponent();
        }

        IDisposable? _saveFile;

        protected override void OnDataContextChanged(EventArgs e)
        {
            base.OnDataContextChanged(e);
            _saveFile?.Dispose();
            _saveFile = (DataContext as ChainReactionViewModel)?.SaveFileInteraction.RegisterHandler(c => IOHelper.SaveFile(c, TopLevel.GetTopLevel(this)!));
        }
    }
}
