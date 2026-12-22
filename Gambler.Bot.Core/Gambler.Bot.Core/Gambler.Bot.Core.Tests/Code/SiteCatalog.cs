using System.Reflection;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Core.Sites;
using Microsoft.Extensions.Logging;

namespace Gambler.Bot.Core.Tests.Code;

/// <summary>
/// What there is to test, read from the site classes themselves: a new site, game or feature is
/// picked up as soon as it is enabled, and nothing of a disabled site is ever listed.
/// </summary>
public static class SiteCatalog
{
    static readonly Dictionary<string, Type> EnabledSites = typeof(BaseSite).Assembly.GetTypes()
        .Where(type => type.IsSubclassOf(typeof(BaseSite)) && !type.IsAbstract)
        .Select(type => (Type: type, Site: Create(type, null)))
        .Where(entry => entry.Site.IsEnabled)
        .ToDictionary(entry => entry.Site.SiteName, entry => entry.Type);

    static readonly PropertyInfo[] FeatureFlags = typeof(BaseSite).GetProperties()
        .Where(property => property.PropertyType == typeof(bool)
            && (property.Name.StartsWith("Can") || property.Name.StartsWith("Auto")))
        .ToArray();

    static BaseSite Create(Type type, ILogger? logger) => (BaseSite)Activator.CreateInstance(type, logger)!;

    /// <summary>A new, logged out instance of an enabled site.</summary>
    public static BaseSite Create(string siteName, ILogger logger) => Create(EnabledSites[siteName], logger);

    static IEnumerable<BaseSite> All => EnabledSites.Values.Select(type => Create(type, null));

    public static IEnumerable<object[]> Sites() => All.Select(site => new object[] { site.SiteName });

    /// <summary>The credential tests each site can be put through with details from the accounts file.</summary>
    public static IEnumerable<object[]> Logins() =>
        from site in All
        where site.SupportsNormalLogin
        from login in LiveAccounts.LoginTests
        where !login.NeedsTwoFactor || site.LoginParams.Any(param => param.IsMFA)
        select new object[] { site.SiteName, login.Name };

    public static IEnumerable<object[]> Games() =>
        from site in All
        from game in site.SupportedGames
        select new object[] { site.SiteName, game };

    public static IEnumerable<object[]> DiceSites() =>
        All.Where(site => site.SupportedGames.Contains(Common.Games.Games.Dice)).Select(site => new object[] { site.SiteName });

    public static IEnumerable<object[]> ValidBets() =>
        from site in All
        from game in site.SupportedGames
        from bet in BetCases.For(game, site.GetGameSettings(game))
        select new object[] { site.SiteName, game, bet };

    /// <summary>Every feature flag a site has switched on.</summary>
    public static IEnumerable<object[]> Features() =>
        from site in All
        from flag in FeatureFlags
        where (bool)flag.GetValue(site)!
        select new object[] { site.SiteName, flag.Name };

    public static bool IsOn(BaseSite site, string feature) =>
        (bool)FeatureFlags.Single(flag => flag.Name == feature).GetValue(site)!;
}
