using Avalonia.Controls;
using Gambler.Bot.Classes;

namespace Gambler.Bot.Views.Games.Strategies.PresetList
{
    public partial class PresetListView : UserControl
    {
        public PresetListView()
        {
            InitializeComponent();
            IOHelper.HandleListFile(this);
        }
    }
}
