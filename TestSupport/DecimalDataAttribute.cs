using System.Reflection;
using Gambler.Bot.Common.Helpers;
using Xunit.Sdk;

namespace Gambler.Bot.TestSupport;

/// <summary>
/// InlineData for tests with decimal parameters. Attributes can only hold doubles, and since .NET 11 xUnit's
/// cast would pass 0.1 on as 0.1000000000000000055511151231; this passes on 0.1.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class DecimalDataAttribute(params object?[] data) : DataAttribute
{
    public override IEnumerable<object?[]> GetData(MethodInfo testMethod)
    {
        Type[] types = testMethod.GetParameters().Select(p => Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType).ToArray();
        yield return data.Select((value, i) => value is double number && types[i] == typeof(decimal) ? DoubleDecimal.FromDouble(number) : value).ToArray();
    }
}
