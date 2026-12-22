using Gambler.Bot.Common.Games.Dice;
using System;
using System.Linq;

namespace Gambler.Bot.Common.Games.HiLo
{
    public class HiLoConfig : IGameConfig
    {
        public decimal Edge { get; set; }

        /// <summary>
        /// True if drawing a card of the same rank loses, as on sites that offer strictly higher or
        /// lower. False for "higher or same" and "lower or same".
        /// </summary>
        public bool EqualLoses { get; set; }
    }
}
