using System.Text.Json;
using System.Web;
using Gambler.Bot.Core.Sites;
using Gambler.Bot.Core.Sites.Classes;
using Microsoft.Extensions.Configuration;
using OtpNet;

namespace Gambler.Bot.Core.Tests.Code;

/// <summary>An entry of the accounts file; see README.md.</summary>
public class SiteLogins
{
    public string site { get; set; } = "";
    public string test { get; set; } = "";
    public LoginParamValue[]? loginParams { get; set; }

    // Only on the "settings" entry of a site.
    public string? currency { get; set; }
    public decimal? betAmount { get; set; }
    public decimal? bankAmount { get; set; }
    public decimal? investAmount { get; set; }
    public string? tipUser { get; set; }
    public decimal? tipAmount { get; set; }
    public string? withdrawAddress { get; set; }
    public decimal? withdrawAmount { get; set; }
}

/// <summary>Reads login details and per-site settings from the DICETESTACCOUNTS file.</summary>
public static class LiveAccounts
{
    public record LoginTest(string Name, bool ShouldLogIn, bool NeedsTwoFactor);

    /// <summary>The names are the keys used in the accounts file.</summary>
    public static readonly LoginTest[] LoginTests =
    {
        new("a0_LogInWitInvalidCredentials", false, false),
        new("a1_LogInWithout2faWhenNotRequiredShouldLogIn", true, false),
        new("a2_LogInWithout2faWhenRequiredShouldNotLogIn", false, true),
        new("a3_LogInWith2faWhenNotRequiredShouldLogIn", true, true),
        new("a4_LogInWit2faWhenRequiredShouldLogIn", true, true),
    };

    const string Setting = "DICETESTACCOUNTS";

    static readonly Lazy<SiteLogins[]> Entries = new(Load);

    static SiteLogins[] Load()
    {
        string? value = new ConfigurationBuilder().AddUserSecrets(typeof(LiveAccounts).Assembly).Build()[Setting]
            ?? Environment.GetEnvironmentVariable(Setting);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"Set the {Setting} user secret or environment variable to the path of the accounts file. See README.md.");
        // the environment variable may hold the JSON itself
        bool isJson = value.TrimStart().StartsWith('[');
        if (!isJson && !File.Exists(value))
            throw new InvalidOperationException($"There is no accounts file at the path in {Setting}. See README.md.");
        string json = isJson ? value : File.ReadAllText(value);
        return JsonSerializer.Deserialize<SiteLogins[]>(json) ?? Array.Empty<SiteLogins>();
    }

    static SiteLogins? Find(string siteName, string test) => Entries.Value.FirstOrDefault(entry =>
        entry.site.Equals(siteName, StringComparison.OrdinalIgnoreCase) && entry.test.Equals(test, StringComparison.OrdinalIgnoreCase));

    /// <summary>The login details for one login test.</summary>
    public static LoginParamValue[] For(BaseSite site, string test) => ToParams(
        Find(site.SiteName, test) ?? throw new InvalidOperationException($"The accounts file has no \"{test}\" entry for {site.SiteName}."));

    /// <summary>The account to bet with: the one with 2FA if there is one, else the one without.</summary>
    public static LoginParamValue[] MainAccount(BaseSite site) => ToParams(
        Find(site.SiteName, LoginTests[4].Name) ?? Find(site.SiteName, LoginTests[1].Name)
        ?? throw new InvalidOperationException($"The accounts file has no \"{LoginTests[4].Name}\" or \"{LoginTests[1].Name}\" entry for {site.SiteName}."));

    /// <summary>
    /// The site's settings, or the defaults. Sites the user logs in to in the browser need no accounts
    /// file at all unless they need settings.
    /// </summary>
    public static SiteLogins Settings(BaseSite site)
    {
        try
        {
            return Find(site.SiteName, "settings") ?? new SiteLogins();
        }
        catch (InvalidOperationException) when (!site.SupportsNormalLogin)
        {
            return new SiteLogins();
        }
    }

    /// <summary>Copies the details, with the 2FA secret replaced by the current code.</summary>
    static LoginParamValue[] ToParams(SiteLogins entry) => (entry.loginParams ?? Array.Empty<LoginParamValue>())
        .Select(param => new LoginParamValue
        {
            ParameterId = param.ParameterId,
            Param = param.Param,
            Value = param.Param.Name.Equals("2fa code", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(param.Value)
                ? CurrentCode(param.Value)
                : param.Value,
        }).ToArray();

    // the time step of the last code given out for each secret
    static readonly Dictionary<string, long> UsedSteps = new();

    /// <summary>
    /// The current code for a base32 secret or a Google Authenticator export link. Sites take a code only
    /// once, so asking again within its 30 seconds waits for the next one.
    /// </summary>
    static string CurrentCode(string secret)
    {
        secret = HttpUtility.UrlDecode(secret);
        byte[] key;
        if (secret.StartsWith("otpauth-migration"))
        {
            string data = secret[(secret.IndexOf("?data=") + "?data=".Length)..];
            key = MigrationPayload.Parser.ParseFrom(Convert.FromBase64String(data)).OtpParameters[0].Secret.ToByteArray();
        }
        else
        {
            key = Base32Encoding.ToBytes(secret);
        }
        lock (UsedSteps)
        {
            string id = Convert.ToHexString(key);
            static long Step() => DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
            while (UsedSteps.TryGetValue(id, out long used) && used == Step())
                Thread.Sleep(500);
            UsedSteps[id] = Step();
            return new Totp(key).ComputeTotp(DateTime.UtcNow);
        }
    }
}
