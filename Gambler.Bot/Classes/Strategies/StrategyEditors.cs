using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Gambler.Bot.Classes.Strategies
{
    /// <summary>Marks the view model that edits a strategy's settings.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    public sealed class EditsStrategyAttribute : Attribute
    {
        public EditsStrategyAttribute(Type strategyType)
        {
            StrategyType = strategyType ?? throw new ArgumentNullException(nameof(strategyType));
        }

        public Type StrategyType { get; }
    }

    /// <summary>
    /// Finds the view model for a strategy from the <see cref="EditsStrategyAttribute"/> on the
    /// view models, so adding a strategy means adding its view model and nothing else.
    /// </summary>
    public sealed class StrategyEditors
    {
        readonly Dictionary<Type, Type> editors;

        StrategyEditors(Dictionary<Type, Type> editors) => this.editors = editors;

        /// <summary>Strategy type to the type of its view model.</summary>
        public IReadOnlyDictionary<Type, Type> All => editors;

        /// <summary>The marked view models among the given types.</summary>
        /// <exception cref="InvalidOperationException">Two view models edit the same strategy, or a marked view model is abstract.</exception>
        public static StrategyEditors Discover(IEnumerable<Type> types)
        {
            var found = new Dictionary<Type, Type>();
            foreach (Type editor in types)
            {
                foreach (EditsStrategyAttribute mark in editor.GetCustomAttributes<EditsStrategyAttribute>(false))
                {
                    if (editor.IsAbstract)
                        throw new InvalidOperationException($"{editor.Name} edits {mark.StrategyType.Name} but is abstract.");
                    if (found.TryGetValue(mark.StrategyType, out Type other))
                        throw new InvalidOperationException($"{other.Name} and {editor.Name} both edit {mark.StrategyType.Name}.");
                    found.Add(mark.StrategyType, editor);
                }
            }
            return new StrategyEditors(found);
        }

        public static StrategyEditors Discover(Assembly assembly) => Discover(assembly.GetTypes());

        /// <summary>
        /// The view model type for the strategy, or for the nearest base class that has one;
        /// null if there is none.
        /// </summary>
        public Type EditorFor(Type strategyType)
        {
            for (Type t = strategyType; t != null; t = t.BaseType)
            {
                if (editors.TryGetValue(t, out Type editor))
                    return editor;
            }
            return null;
        }

        /// <summary>Creates the strategy's view model with the given constructor arguments, or returns null if it has none.</summary>
        public object Create(Type strategyType, params object[] args)
        {
            Type editor = EditorFor(strategyType);
            return editor == null ? null : Activator.CreateInstance(editor, args);
        }

        /// <summary>The given strategy types that have no view model.</summary>
        public IEnumerable<Type> Missing(IEnumerable<Type> strategyTypes) => strategyTypes.Where(t => EditorFor(t) == null);
    }
}
