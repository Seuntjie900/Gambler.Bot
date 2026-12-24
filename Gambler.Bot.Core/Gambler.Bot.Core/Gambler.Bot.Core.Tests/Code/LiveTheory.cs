using Xunit.Abstractions;
using Xunit.Sdk;

namespace Gambler.Bot.Core.Tests.Code;

/// <summary>
/// A test against the live sites, run once per row of its data. Each step is run
/// for every site before the next step starts. Skipped on build servers: live tests are only ever run by hand.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
[XunitTestCaseDiscoverer("Xunit.Sdk.SkippableTheoryDiscoverer", "Xunit.SkippableFact")]
public sealed class LiveTheoryAttribute : SkippableTheoryAttribute
{
    // set by GitHub Actions and most others, Azure Pipelines, and Jenkins/TeamCity
    static readonly string[] BuildServerVariables = { "CI", "GITHUB_ACTIONS", "TF_BUILD", "JENKINS_URL", "TEAMCITY_VERSION" };

    public int Step { get; set; }

    public LiveTheoryAttribute()
    {
        if (OnBuildServer)
            Skip = "Live site tests never run on a build server.";
    }

    public static bool OnBuildServer => BuildServerVariables.Any(name =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value && !value.Equals("false", StringComparison.OrdinalIgnoreCase));
}

/// <summary>Orders by <see cref="LiveTheoryAttribute.Step"/>, then by site (the first argument of every live test).</summary>
public sealed class StepThenSiteOrderer : ITestCaseOrderer
{
    public IEnumerable<TTestCase> OrderTestCases<TTestCase>(IEnumerable<TTestCase> testCases) where TTestCase : ITestCase
        => testCases
            .OrderBy(test => test.TestMethod.Method.GetCustomAttributes(typeof(LiveTheoryAttribute))
                .Select(attribute => attribute.GetNamedArgument<int>(nameof(LiveTheoryAttribute.Step))).FirstOrDefault())
            .ThenBy(test => test.TestMethodArguments?.FirstOrDefault() as string, StringComparer.Ordinal)
            .ToList();
}
