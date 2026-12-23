using System.Collections.Generic;

namespace Gambler.Bot.Strategies.Strategies.Abstractions
{
    /// <summary>
    /// Remembers the value of a starting setting (amount, chance, side...) the strategy last worked with,
    /// so it can tell when the user changes the setting while the bot runs.
    /// </summary>
    internal struct LiveSetting<T>
    {
        bool _known;
        T _used;

        /// <summary>The strategy now works with this value: it started or was reset.</summary>
        public void Use(T value)
        {
            _used = value;
            _known = true;
        }

        /// <summary>True, once per change, when the setting is no longer what the strategy last worked with.</summary>
        public bool Changed(T value, out T old)
        {
            old = _used;
            bool changed = _known && !EqualityComparer<T>.Default.Equals(old, value);
            Use(value);
            return changed;
        }

        /// <summary>
        /// Moves the strategy's working value along with a changed setting, but only if it is still at the
        /// old starting value: a progression or streak rule that moved it runs its course first.
        /// </summary>
        public void Follow(T setting, ref T current)
        {
            if (Changed(setting, out T old) && EqualityComparer<T>.Default.Equals(current, old))
                current = setting;
        }
    }
}
