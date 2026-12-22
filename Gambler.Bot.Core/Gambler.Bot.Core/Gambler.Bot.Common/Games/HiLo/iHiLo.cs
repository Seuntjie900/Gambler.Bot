using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Gambler.Bot.Common.Games.Dice;

namespace Gambler.Bot.Common.Games.HiLo
{
    public interface iHiLo
    {
        Task<HiLoBet> PlaceHiLoBet(PlaceHiLoBet BetDetails);
        HiLoConfig HiLoSettings { get; set; }
    }
    public class HiLoResult : IGameResult
    {
        /// <summary>The rank drawn, from 1 (ace) to 13 (king).</summary>
        public int Result { get; set; }

        public Games Game { get => Games.HiLo; }
    }
}
