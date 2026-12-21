using System;

namespace Gambler.Bot.Classes
{
    /// <summary>What <see cref="UiThread"/> needs from the UI framework.</summary>
    public interface IUiDispatcher
    {
        /// <summary>True on the UI thread.</summary>
        bool CheckAccess();

        /// <summary>Runs the action on the UI thread later, without waiting.</summary>
        void Post(Action action);

        /// <summary>Runs the action on the UI thread and waits for it.</summary>
        void Invoke(Action action);
    }

    /// <summary>
    /// The one place that decides how work gets onto the UI thread. The bot raises its events on
    /// the betting thread; handlers start with <c>if (UiThread.Redirect(() =&gt; Handler(args))) return;</c>
    /// and the rest of the handler then runs on the UI thread.
    /// </summary>
    public static class UiThread
    {
        static IUiDispatcher dispatcher;
        static Func<bool> postUpdates = () => true;

        /// <summary>
        /// Sets the UI framework's dispatcher, and whether updates are posted (the bot carries on
        /// at once) or invoked (the bot waits for the screen to catch up). Called once at start-up.
        /// </summary>
        public static void Configure(IUiDispatcher uiDispatcher, Func<bool> postUpdates)
        {
            dispatcher = uiDispatcher ?? throw new ArgumentNullException(nameof(uiDispatcher));
            UiThread.postUpdates = postUpdates ?? throw new ArgumentNullException(nameof(postUpdates));
        }

        /// <summary>True on the UI thread, or before a dispatcher is configured (tests, start-up).</summary>
        public static bool IsCurrent => dispatcher?.CheckAccess() ?? true;

        /// <summary>
        /// Off the UI thread, schedules <paramref name="action"/> on it (posted or invoked, as
        /// configured) and returns true: the caller should return. On the UI thread it does
        /// nothing and returns false: the caller carries on.
        /// </summary>
        public static bool Redirect(Action action)
        {
            if (IsCurrent)
                return false;
            if (postUpdates())
                dispatcher.Post(action);
            else
                dispatcher.Invoke(action);
            return true;
        }

        /// <summary>Like <see cref="Redirect"/>, but always posts: for work the bot never needs to wait for.</summary>
        public static bool RedirectPosted(Action action)
        {
            if (IsCurrent)
                return false;
            dispatcher.Post(action);
            return true;
        }

        /// <summary>Runs the action on the UI thread: at once if already there, otherwise as <see cref="Redirect"/> does.</summary>
        public static void Run(Action action)
        {
            if (!Redirect(action))
                action();
        }
    }
}
