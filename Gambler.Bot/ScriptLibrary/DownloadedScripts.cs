using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Gambler.Bot.ScriptLibrary
{
    /// <summary>A file with a script that came from the library.</summary>
    /// <param name="Sha256">Of the file as it was downloaded.</param>
    /// <param name="AllowMoney">Whether the user lets the script withdraw and tip.</param>
    public record DownloadedScript(string Path, Guid ScriptId, Guid VersionId, int Revision, string Name, string? Author, string Sha256, bool AllowMoney = false);

    /// <summary>
    /// Saves scripts from the library, and remembers which files they are in. Somebody else wrote those, so they may not
    /// withdraw or tip until the user allows it. That is no sandbox: a script can still do what a program can.
    /// </summary>
    public class DownloadedScripts
    {
        static readonly StringComparison PathComparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        static readonly string[] ReservedNames = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };

        /// <summary>The language names of the website, with the strategy that runs them and the extension of their files.</summary>
        static readonly (string Language, string Strategy, string Extension)[] Languages =
        {
            ("Lua", "ProgrammerLUA", "lua"),
            ("JavaScript", "ProgrammerJS", "js"),
            ("C#", "ProgrammerCS", "cs"),
            ("CSharp", "ProgrammerCS", "cs"),
            ("Python", "ProgrammerPython", "py"),
        };

        readonly object access = new();
        readonly string folder;
        readonly string listFile;

        /// <param name="folder">Where the scripts go.</param>
        /// <param name="listFile">The file that remembers them.</param>
        public DownloadedScripts(string folder, string listFile)
        {
            this.folder = Path.GetFullPath(folder);
            this.listFile = Path.GetFullPath(listFile);
        }

        /// <summary>The strategy that runs scripts in this language, or null if this version of the bot has none.</summary>
        public static string? StrategyFor(string? language) => Languages.FirstOrDefault(l => string.Equals(l.Language, language, StringComparison.OrdinalIgnoreCase)).Strategy;

        /// <summary>The extension of files in this language, without the dot, or null if this version of the bot cannot run them.</summary>
        public static string? ExtensionFor(string? language) => Languages.FirstOrDefault(l => string.Equals(l.Language, language, StringComparison.OrdinalIgnoreCase)).Extension;

        /// <summary>
        /// Saves the script in a new file, exactly as the library has it, and gives its path. Never replaces a file; if
        /// this version was saved before and not changed since, that file is used again.
        /// </summary>
        public string Save(LibraryScript script)
        {
            ArgumentNullException.ThrowIfNull(script);
            string extension = ExtensionFor(script.Language)
                ?? throw new NotSupportedException($"This version of the bot cannot run scripts in {script.Language}.");
            byte[] content = new UTF8Encoding(false).GetBytes(script.Body);
            string hash = Hash(content);
            lock (access)
            {
                // read first: a file must not be saved when it cannot be remembered
                List<DownloadedScript> all = Read();
                DownloadedScript? before = all.FirstOrDefault(d => d.VersionId == script.Version.Id && d.Sha256 == hash && HashOf(d.Path) == hash);
                if (before != null)
                    return before.Path;

                Directory.CreateDirectory(folder);
                string name = FileName(script.Name);
                for (int number = 1; ; number++)
                {
                    string path = Path.Combine(folder, $"{name}{(number == 1 ? "" : $" ({number})")}.{extension}");
                    if (File.Exists(path) || Directory.Exists(path))
                        continue;
                    // remembered before it is written, so there is never an unmarked file
                    Set(all, new DownloadedScript(path, script.Id, script.Version.Id, script.Version.Revision, script.Name, script.Author, hash));
                    Write(all);
                    try
                    {
                        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                        file.Write(content);
                    }
                    catch (IOException) when (File.Exists(path) && number < 1000 && HashOf(path) != hash)
                    {
                        // somebody else made it in the meantime
                        all.RemoveAll(d => SamePath(d.Path, path));
                        Write(all);
                        continue;
                    }
                    return path;
                }
            }
        }

        /// <summary>The library script in this file, or null if it is not one. An unchanged copy in another place counts too.</summary>
        /// <exception cref="IOException">The list cannot be read.</exception>
        public DownloadedScript? Identify(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            path = Path.GetFullPath(path);
            lock (access)
            {
                List<DownloadedScript> all = Read();
                DownloadedScript? found = all.FirstOrDefault(d => SamePath(d.Path, path));
                if (found != null || all.Count == 0)
                    return found;
                string? hash = HashOf(path);
                if (hash == null || all.FirstOrDefault(d => d.Sha256 == hash) is not DownloadedScript original)
                    return null;
                DownloadedScript copy = original with { Path = path, AllowMoney = false };
                Set(all, copy);
                Write(all);
                return copy;
            }
        }

        /// <summary>Whether this library script may withdraw and tip at this moment.</summary>
        public bool MayMoveMoney(DownloadedScript script)
        {
            lock (access)
                return Read().FirstOrDefault(d => SamePath(d.Path, script.Path))?.AllowMoney ?? false;
        }

        public void AllowMoney(string path, bool allow) => Change(path, d => d with { AllowMoney = allow });

        /// <summary>The script was saved under another name, perhaps with changes: it is still somebody else's.</summary>
        public void Copied(DownloadedScript script, string newPath)
        {
            newPath = Path.GetFullPath(newPath);
            if (SamePath(script.Path, newPath))
                return;
            lock (access)
            {
                List<DownloadedScript> all = Read();
                Set(all, script with { Path = newPath, AllowMoney = false });
                Write(all);
            }
        }

        /// <summary>The file now holds a script of the user.</summary>
        public void Forget(string path)
        {
            path = Path.GetFullPath(path);
            lock (access)
            {
                List<DownloadedScript> all = Read();
                if (all.RemoveAll(d => SamePath(d.Path, path)) > 0)
                    Write(all);
            }
        }

        void Change(string path, Func<DownloadedScript, DownloadedScript> change)
        {
            path = Path.GetFullPath(path);
            lock (access)
            {
                List<DownloadedScript> all = Read();
                int index = all.FindIndex(d => SamePath(d.Path, path));
                if (index < 0)
                    return;
                all[index] = change(all[index]);
                Write(all);
            }
        }

        static void Set(List<DownloadedScript> all, DownloadedScript script)
        {
            all.RemoveAll(d => SamePath(d.Path, script.Path));
            all.Add(script);
        }

        List<DownloadedScript> Read()
        {
            if (!File.Exists(listFile))
                return new List<DownloadedScript>();
            try
            {
                return JsonSerializer.Deserialize<List<DownloadedScript>>(File.ReadAllText(listFile)) ?? throw new JsonException("The list is empty.");
            }
            catch (JsonException e)
            {
                throw new IOException($"The list of downloaded scripts is damaged: {listFile}. Delete it to start a new one; after that the bot no longer knows which scripts were downloaded.", e);
            }
        }

        void Write(List<DownloadedScript> all)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(listFile)!);
            // whole or not at all, also when the bot is closed halfway
            string temporary = listFile + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(all, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, listFile, overwrite: true);
        }

        static bool SamePath(string a, string b) => string.Equals(a, b, PathComparison);

        static string Hash(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

        static string? HashOf(string path)
        {
            try
            {
                return File.Exists(path) ? Hash(File.ReadAllBytes(path)) : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>A file name, without extension, that is safe on every system: the name comes from somebody else.</summary>
        internal static string FileName(string? name)
        {
            var safe = new StringBuilder();
            foreach (Rune rune in (name ?? "").EnumerateRunes())
            {
                if (safe.Length >= 80)
                    break;
                if (Rune.IsLetterOrDigit(rune) || rune.Value is '-' or '_' or '(' or ')' or '+')
                    safe.Append(rune.ToString());
                else if (safe.Length > 0 && safe[^1] != ' ')
                    safe.Append(' ');
            }
            string result = safe.ToString().Trim();
            if (result.Length == 0)
                return "Script";
            return ReservedNames.Contains(result, StringComparer.OrdinalIgnoreCase) ? result + "_" : result;
        }
    }
}
