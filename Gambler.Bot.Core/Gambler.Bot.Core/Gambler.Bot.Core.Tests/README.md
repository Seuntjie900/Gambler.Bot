# Live site tests

These log in to the real sites with real accounts and **place real bets, tips and withdrawals**. Run them by hand
only. No workflow may run this project, and the tests skip themselves on a build server. Tests that need no account
belong in `Gambler.Bot.Sites.Tests`.

Every site with `IsEnabled` is tested, with each of its `SupportedGames` and each `Can…`/`Auto…` flag it has switched
on. Disabled sites are left out. A new site needs no code here.

- Sites with `NeedsBrowserBypass` run through the app's own browser, in a window that opens during the run (Windows
  only). All logins come first: log in or solve the captcha when asked, then press Done. The browser profile is kept in
  `%LOCALAPPDATA%\Gambler.Bot.LiveTests`, so you usually stay logged in; delete that folder to forget the logins.
- All other sites use the direct HTTP client.

## Running

```powershell
dotnet test Gambler.Bot.Core/Gambler.Bot.Core/Gambler.Bot.Core.Tests                               # everything
dotnet test Gambler.Bot.Core/Gambler.Bot.Core/Gambler.Bot.Core.Tests --filter "DisplayName~Stake"  # one site
```

## Accounts file

Set the user secret (or environment variable) `DICETESTACCOUNTS` to the path of a JSON file, kept outside the repository:

```json
[
  { "site": "WinDice", "test": "a0_LogInWitInvalidCredentials",
    "loginParams": [ { "Param": { "Name": "API Key" }, "Value": "wrong" } ] },
  { "site": "WinDice", "test": "a1_LogInWithout2faWhenNotRequiredShouldLogIn",
    "loginParams": [ { "Param": { "Name": "API Key" }, "Value": "..." } ] },
  { "site": "WinDice", "test": "settings", "currency": "BTC", "betAmount": 0.000001, "bankAmount": 0.000001 }
]
```

- Every site with a normal login needs `a0` and `a1`. Sites with a 2FA field also need
  `a2_LogInWithout2faWhenRequiredShouldNotLogIn`, `a3_LogInWith2faWhenNotRequiredShouldLogIn` and
  `a4_LogInWit2faWhenRequiredShouldLogIn`; for `2FA Code` give the secret, not a code.
- Betting uses the `a4` account if there is one, otherwise `a1`.
- `settings` is optional, but the default bet is below the minimum of some sites (Frogbet wants at least 0.10):
  `currency`, `betAmount` (default 0.000001), `bankAmount` and `investAmount` (default: the bet
  amount). Sites that can tip or withdraw also need `tipUser` and `tipAmount`, or `withdrawAddress` and `withdrawAmount`;
  without them those tests fail. Stake pays some currencies out on several chains: put the chain in front of the
  address, like `trx:T...`.
- Stake asks for a 2FA or emailed code for every tip and withdrawal; type it in the window that pops up.
- Bitvest is tested without a window, so nothing can ask for its PIN or 2FA code: use an account that has neither.
