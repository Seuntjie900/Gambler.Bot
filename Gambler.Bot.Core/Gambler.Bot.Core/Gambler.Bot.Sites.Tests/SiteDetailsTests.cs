using Gambler.Bot.Core.Sites;

namespace Gambler.Bot.Sites.Tests;

public class SiteDetailsTests
{
    public static TheoryData<Type> Sites()
    {
        var sites = new TheoryData<Type>();
        foreach (Type type in typeof(BaseSite).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(BaseSite)) && !t.IsAbstract))
            sites.Add(type);
        return sites;
    }

    // the database requires these: one site without them stops all new sites from being registered
    [Theory]
    [MemberData(nameof(Sites))]
    public void EverySite_HasTheDetailsTheDatabaseRequires(Type type)
    {
        var site = (BaseSite)Activator.CreateInstance(type, new object?[] { null })!;

        var details = site.SiteDetails;

        Assert.False(string.IsNullOrEmpty(details.name));
        Assert.NotNull(details.siteurl);
        Assert.NotEmpty(details.Currencies);
        Assert.Equal(site.SupportedGames.Select(g => g.ToString()), details.Games);
    }
}
