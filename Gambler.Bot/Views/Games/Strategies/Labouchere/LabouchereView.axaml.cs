using Avalonia.Controls;
using Gambler.Bot.Classes;

namespace Gambler.Bot.Views.Games.Strategies.Labouchere
{
    public partial class LabouchereView : UserControl
    {
        public LabouchereView()
        {
            InitializeComponent();
            IOHelper.HandleListFile(this);
        }
    }
}
