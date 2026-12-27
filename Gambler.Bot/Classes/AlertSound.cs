using LibVLCSharp.Shared;
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Gambler.Bot.Classes
{
    /// <summary>A short sound that is ready to play. Safe to use from any thread.</summary>
    public sealed class AlertSound : IDisposable
    {
        // finding its plugins takes VLC a while, so every sound shares one
        static readonly Lazy<LibVLC> Vlc = new(() =>
        {
            LibVLCSharp.Shared.Core.Initialize();
            return new LibVLC("--no-video");
        });

        readonly object gate = new();
        readonly MediaPlayer player;
        int waiting;
        bool disposed;

        AlertSound(MediaPlayer player) => this.player = player;

        /// <summary>Loads a sound file. Fails when it has no sound that can be played, or when VLC is missing.</summary>
        /// <param name="onError">Called, on another thread, when playing goes wrong later.</param>
        public static Task<AlertSound> LoadAsync(string file, Action<string> onError) => Task.Run(async () =>
        {
            if (!File.Exists(file))
                throw new FileNotFoundException("The file does not exist.", file);
            using var media = new Media(Vlc.Value, file, FromType.FromPath);
            var status = await media.Parse(MediaParseOptions.ParseLocal, timeout: 10000);
            if (status != MediaParsedStatus.Done || !media.Tracks.Any(t => t.TrackType == TrackType.Audio))
                throw new InvalidDataException("The file has no sound that can be played.");
            // the player keeps the media alive by itself
            var player = new MediaPlayer(media);
            player.EncounteredError += (_, _) => onError("VLC could not play the sound.");
            return new AlertSound(player);
        });

        /// <summary>Plays the sound from the start, also when it is still playing. Doesn't wait for it.</summary>
        public void Play()
        {
            // fast betting can ask again before the last request got its turn; once is enough
            if (Interlocked.Exchange(ref waiting, 1) == 1)
                return;
            Task.Run(() =>
            {
                lock (gate)
                {
                    Volatile.Write(ref waiting, 0);
                    if (disposed)
                        return;
                    player.Stop();
                    player.Play();
                }
            });
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed)
                    return;
                disposed = true;
                player.Stop();
                player.Dispose();
            }
        }
    }
}
