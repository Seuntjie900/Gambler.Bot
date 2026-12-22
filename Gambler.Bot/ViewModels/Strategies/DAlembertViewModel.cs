using Gambler.Bot.Classes.Strategies;
using Gambler.Bot.Strategies.Strategies;
using Microsoft.Extensions.Logging;

namespace Gambler.Bot.ViewModels.Strategies
{
    [EditsStrategy(typeof(Gambler.Bot.Strategies.Strategies.DAlembert))]
    internal class DAlembertViewModel : StartingBetViewModel<DAlembert>
    {
        public DAlembertViewModel(ILogger logger) : base(logger)
        {
        }

        protected override decimal StartAmount { get => Strategy.MinBet; set => Strategy.MinBet = value; }
        protected override decimal StartChance { get => Strategy.Chance; set => Strategy.Chance = value; }
        protected override bool StartHigh { get => Strategy.High; set => Strategy.High = value; }
    }
}
