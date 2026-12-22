using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System;
using System.Linq;

namespace Gambler.Bot.Classes
{
    /// <summary>Creates view models (and the bot engine) with what they need from the container.</summary>
    public interface IViewModelFactory
    {
        /// <summary>
        /// Creates <paramref name="type"/>. A plain <see cref="ILogger"/> parameter gets a logger named
        /// after the type; <paramref name="args"/> fill the other parameters they match by type; the
        /// rest come from the container.
        /// </summary>
        object Create(Type type, params object[] args);
    }

    /// <summary>
    /// The app's <see cref="IViewModelFactory"/>. View models create their children through
    /// <see cref="Current"/>, so construction lives in one place and each class logs under its own name.
    /// </summary>
    public sealed class ViewModelFactory : IViewModelFactory
    {
        static IViewModelFactory current;

        /// <summary>The factory the app set up at start-up.</summary>
        public static IViewModelFactory Current
        {
            get => current ?? throw new InvalidOperationException("ViewModelFactory.Current is not set: the app sets it at start-up.");
            set => current = value;
        }

        readonly IServiceProvider services;
        readonly ILoggerFactory loggers;

        public ViewModelFactory(IServiceProvider services, ILoggerFactory loggers)
        {
            this.services = services ?? throw new ArgumentNullException(nameof(services));
            this.loggers = loggers ?? throw new ArgumentNullException(nameof(loggers));
        }

        public object Create(Type type, params object[] args)
        {
            ArgumentNullException.ThrowIfNull(type);
            args ??= Array.Empty<object>();
            bool takesPlainLogger = type.GetConstructors()
                .Any(c => c.GetParameters().Any(p => p.ParameterType == typeof(ILogger)));
            if (takesPlainLogger && !args.OfType<ILogger>().Any())
                args = args.Prepend(loggers.CreateLogger(type)).ToArray();
            return ActivatorUtilities.CreateInstance(services, type, args);
        }
    }

    public static class ViewModelFactoryExtensions
    {
        /// <summary>Creates a <typeparamref name="T"/>; see <see cref="IViewModelFactory.Create"/>.</summary>
        public static T Create<T>(this IViewModelFactory factory, params object[] args) where T : class
            => (T)factory.Create(typeof(T), args);
    }
}
