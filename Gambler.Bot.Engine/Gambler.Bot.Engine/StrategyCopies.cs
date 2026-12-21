using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;
using System;

namespace Gambler.Bot.Engine
{
    /// <summary>Copies of the live strategy and bet settings, so offline runs cannot change the live bot.</summary>
    public static class StrategyCopies
    {
        public static BaseStrategy Copy(BaseStrategy source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));
            var copy = (BaseStrategy)CopyHelper.CreateCopy(source.GetType(), source);
            // Config is [JsonIgnore], so the serialised copy loses it
            copy.Config = source.Config;
            if (copy is IProgrammerMode prog)
                prog.CreateRuntime();
            return copy;
        }

        public static InternalBetSettings Copy(InternalBetSettings source) => CopyHelper.CreateCopy(source);
    }
}
