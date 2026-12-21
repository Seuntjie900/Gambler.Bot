using Avalonia.Threading;
using System;

namespace Gambler.Bot.Classes
{
    /// <summary>Avalonia's UI thread, for <see cref="UiThread"/>.</summary>
    public sealed class AvaloniaUiDispatcher : IUiDispatcher
    {
        public bool CheckAccess() => Dispatcher.UIThread.CheckAccess();
        public void Post(Action action) => Dispatcher.UIThread.Post(action);
        public void Invoke(Action action) => Dispatcher.UIThread.Invoke(action);
    }
}
