#nullable enable
using Acornima;
using IronPython.Hosting;
using Jint;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Scripting;
using Microsoft.Scripting.Hosting;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Gambler.Bot.Strategies.ScriptEditing
{
    /// <summary>A mistake in a script. Lines and columns count from 1.</summary>
    /// <param name="Column">Where in the line it is, or 0 if the parser does not say.</param>
    public sealed record ScriptProblem(int Line, int Column, string Message);

    /// <summary>
    /// Checks scripts with the parsers that also run them. Only parses: nothing in the script runs.
    /// </summary>
    public static partial class ScriptSyntax
    {
        /// <summary>
        /// The first mistake in the script, or null if it can be read. Starting a parser for the first
        /// time can take a second, so call this away from the UI thread.
        /// </summary>
        public static ScriptProblem? Check(string script, ScriptLanguage language) => language switch
        {
            ScriptLanguage.Lua => CheckLua(script),
            ScriptLanguage.JavaScript => CheckJavaScript(script),
            ScriptLanguage.Python => CheckPython(script),
            ScriptLanguage.CSharp => CheckCSharp(script),
            _ => throw new ArgumentOutOfRangeException(nameof(language)),
        };

        static ScriptProblem? CheckLua(string script)
        {
            // like running a file, which may start with a #! line
            if (script.StartsWith('#'))
                script = "-- " + script[1..];
            using var lua = new KeraLua.Lua(openLibs: false) { Encoding = Encoding.UTF8 };
            // loading compiles the text to a function that is never called; "t" refuses compiled code
            if (lua.LoadBuffer(Encoding.UTF8.GetBytes(script), "=script", "t") == KeraLua.LuaStatus.OK)
                return null;
            string message = lua.ToString(-1) ?? "";
            Match at = LuaPosition().Match(message);
            return at.Success
                ? new ScriptProblem(int.Parse(at.Groups[1].Value), 0, at.Groups[2].Value)
                : new ScriptProblem(1, 0, message);
        }

        [GeneratedRegex(@"^script:(\d+): (.*)$", RegexOptions.Singleline)]
        private static partial Regex LuaPosition();

        static ScriptProblem? CheckJavaScript(string script)
        {
            try
            {
                Engine.PrepareScript(script);
                return null;
            }
            catch (ScriptPreparationException e) when (e.InnerException is ParseErrorException error)
            {
                return new ScriptProblem(error.LineNumber, error.Column + 1, error.Description ?? error.Message);
            }
        }

        // takes long to create, and is not made to be used from more than one thread at a time
        static readonly Lazy<ScriptEngine> python = new(() => Python.CreateEngine());

        static ScriptProblem? CheckPython(string script)
        {
            lock (python)
            {
                var errors = new PythonErrors();
                python.Value.CreateScriptSourceFromString(script, Microsoft.Scripting.SourceCodeKind.File).Compile(errors);
                // the first is the mistake, the rest are what the parser made of it
                return errors.Found.FirstOrDefault();
            }
        }

        sealed class PythonErrors : ErrorListener
        {
            public List<ScriptProblem> Found { get; } = [];

            public override void ErrorReported(ScriptSource source, string message, SourceSpan span, int errorCode, Severity severity)
            {
                if (severity is Severity.Error or Severity.FatalError)
                    Found.Add(new ScriptProblem(Math.Max(1, span.Start.Line), Math.Max(0, span.Start.Column), message));
            }
        }

        static ScriptProblem? CheckCSharp(string script)
        {
            Diagnostic? error = CSharpSyntaxTree.ParseText(script, new CSharpParseOptions(kind: Microsoft.CodeAnalysis.SourceCodeKind.Script))
                .GetDiagnostics()
                .Where(d => d.Severity == DiagnosticSeverity.Error)
                .MinBy(d => d.Location.SourceSpan.Start);
            if (error == null)
                return null;
            var start = error.Location.GetLineSpan().StartLinePosition;
            return new ScriptProblem(start.Line + 1, start.Character + 1, error.GetMessage());
        }
    }
}
