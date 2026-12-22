using System;
using Gambler.Bot.Classes.Strategies;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Gambler.Bot.ViewModels.Strategies
{
    [EditsStrategy(typeof(Gambler.Bot.Strategies.Strategies.ProgrammerLUA))]
    public class ProgrammerModeLUAViewModel:ProgrammerModeViewModel
    {
        public ProgrammerModeLUAViewModel(Microsoft.Extensions.Logging.ILogger logger) : base(logger)
        {
            
        }
        protected override void SetLanguage()
        {
            base.SetLanguage();
        }
    }
}
