using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Gambler.Bot.Classes
{
    /// <summary>
    /// Stops the bot when Ctrl+Shift+S is pressed, whichever program has the focus. It looks at the keys
    /// instead of registering a hotkey, which would take the combination away from every other program. It
    /// does so on its own thread, so it also works while the window is busy. Only Windows lets a program do
    /// this; elsewhere the keys work while the bot's window has the focus.
    /// </summary>
    public sealed class EmergencyStop : IDisposable
    {
        const int Shift = 0x10, Control = 0x11, S = 0x53;
        static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(30);

        readonly Func<int, short> _keyState;
        readonly Func<bool> _armed;
        readonly Action _stop;
        Timer? _timer;
        bool _wasArmed;

        /// <param name="armed">Whether there is anything to stop. Asked, like the rest, on a background thread.</param>
        /// <param name="keyState">For tests: a key's state, as Windows' GetAsyncKeyState gives it.</param>
        public EmergencyStop(Func<bool> armed, Action stop, Func<int, short>? keyState = null)
        {
            _armed = armed ?? throw new ArgumentNullException(nameof(armed));
            _stop = stop ?? throw new ArgumentNullException(nameof(stop));
            _keyState = keyState ?? GetAsyncKeyState;
        }

        public void Start()
        {
            if (OperatingSystem.IsWindows())
                _timer ??= new Timer(_ => Poll(), null, Interval, Interval);
        }

        internal void Poll()
        {
            bool armed = _armed();
            // Windows remembers that S was pressed since the last look, so a quick tap is not missed. The first
            // look only clears that, as it can be from any time before.
            short s = armed ? _keyState(S) : (short)0;
            bool ready = armed && _wasArmed;
            _wasArmed = armed;
            if (ready && s != 0 && IsDown(Control) && IsDown(Shift))
                _stop();
        }

        bool IsDown(int key) => _keyState(key) < 0; // the highest bit

        public void Dispose() => _timer?.Dispose();

        [DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int key);
    }
}
