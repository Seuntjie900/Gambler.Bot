# Gambler.Bot Programmer Mode

Programmer mode lets you write your own betting strategy as a script. You can use Lua, JavaScript, Python or C#. Your script decides the first bet, and then every next bet based on the result of the last one.

> **Betting with a script uses real money.** Test every script in the simulator first, and start live betting with the smallest amount the site allows. No strategy removes the house edge.

**Contents**

- [Quick start](#quick-start)
- [How a script runs](#how-a-script-runs)
- [A complete example in each language](#a-complete-example-in-each-language)
- [Setting up the bet](#setting-up-the-bet)
- [Variables](#variables)
- [Functions](#functions)
- [Handling errors with OnError](#handling-errors-with-onerror)
- [Testing and debugging](#testing-and-debugging)
- [Language notes](#language-notes)
- [Known issues](#known-issues)
- [Scripts from version 3 (legacy Lua)](#scripts-from-version-3-legacy-lua)
- [Class reference](#class-reference)

## Quick start

1. Choose a site and a game, then select a programmer strategy: `ProgrammerLUA`, `ProgrammerJS`, `ProgrammerPython` or `ProgrammerCS`.
2. The editor opens a default script. Use **New** to create your own file or **Open** to load one.
3. Write your script. The [examples below](#a-complete-example-in-each-language) are a good starting point.
4. Open **Simulate** and run the script there. No real bets are placed.
5. Log in and press **Start**.

If something goes wrong, look at the **Console** tab. Script errors and everything you `Print` appear there.

Good to know about files:

- Pressing **Start** saves the script and loads it from disk. Changes you make while the bot is running take effect the next time you start it.
- **Resume** loads the script from disk without saving it first, so press **Save** before you resume.
- You can edit the file in another editor. The bot shows the new version when the file changes.
- The default scripts are stored in the `Gambler.Bot` folder in your application data folder (`%APPDATA%\Gambler.Bot` on Windows).

## How a script runs

Every script needs two functions. Neither takes parameters or returns anything. They read and change [variables](#variables) instead.

| Function | When it is called | What it must do |
|---|---|---|
| `Reset()` | For the first bet, and whenever the bot resets the strategy | Fill in `NextBet` with your starting bet, and set your own variables back to their starting values |
| `CalculateBet()` | After every bet | Change `NextBet` into the bet you want to place next |
| `OnError(...)` | When a bet or site action fails | Optional. See [Handling errors](#handling-errors-with-onerror) |

The full sequence is:

1. You press **Start**. The bot runs the whole script file once, so code outside functions runs now.
2. The bot creates an empty `NextBet` for the selected game and calls `Reset()`.
3. The bot places the bet and waits for the result.
4. The bot updates `Stats`, `SiteStats`, `Balance` and the other variables.
5. The bot checks your triggers and your reset and stop conditions. If one of them stops the bot, betting ends here. If one asks for a reset, the bot calls `Reset()` instead of `CalculateBet()`.
6. The bot sets `Win` and `PreviousBet`, makes `NextBet` a copy of the previous bet, and calls `CalculateBet()`.
7. The bot applies your high/low switching and your minimum and maximum bet settings, then goes back to step 3.

Because `NextBet` starts as a copy of the previous bet, you only need to change what should be different. If `CalculateBet()` does nothing, the same bet is placed again.

**Resume** continues from the last bet: it runs the script file and then calls `CalculateBet()` without calling `Reset()`. Your own variables start again from the values at the top of the script.

Set your variables up in `Reset()` rather than relying on code at the top of the file. Variables such as `SiteDetails`, `SiteStats` and `Currency` may not be available until `Reset()` is called.

## A complete example in each language

All four scripts do the same thing. They bet on dice, double the bet after a loss (martingale), go back to the base bet after a win, and stop once the session has made a set profit or loss.

The amounts are examples. Change `base`, `target` and `maxLoss` to suit your currency and balance.

### Lua

```lua
base = 0.00000100
target = 0.00010000
maxLoss = 0.00050000

function Reset()
    NextBet.Amount = base
    NextBet.Chance = 49.5
    NextBet.High = true
end

function CalculateBet()
    if Stats.Profit >= target or Stats.Profit <= -maxLoss then
        Print("Stopping with a profit of " .. tostring(Stats.Profit))
        Stop()
        return
    end

    if Win then
        NextBet.Amount = base
        NextBet.High = not PreviousBet.High
    else
        NextBet.Amount = PreviousBet.TotalAmount * 2
    end
end
```

### JavaScript

```js
var base = 0.00000100;
var target = 0.00010000;
var maxLoss = 0.00050000;

function Reset() {
    NextBet.Amount = base;
    NextBet.Chance = 49.5;
    NextBet.High = true;
}

function CalculateBet() {
    if (Stats.Profit >= target || Stats.Profit <= -maxLoss) {
        Print("Stopping with a profit of " + Stats.Profit);
        Stop();
        return;
    }

    if (Win) {
        NextBet.Amount = base;
        NextBet.High = !PreviousBet.High;
    } else {
        NextBet.Amount = PreviousBet.TotalAmount * 2;
    }
}
```

### Python

```python
base = 0.00000100
target = 0.00010000
maxLoss = 0.00050000

def Reset():
    NextBet.Amount = base
    NextBet.Chance = 49.5
    NextBet.High = True

def CalculateBet():
    if Stats.Profit >= target or Stats.Profit <= -maxLoss:
        Print("Stopping with a profit of " + str(Stats.Profit))
        Stop()
        return

    if Win:
        NextBet.Amount = base
        NextBet.High = not PreviousBet.High
    else:
        NextBet.Amount = PreviousBet.TotalAmount * 2
```

### C#

```csharp
decimal baseBet = 0.00000100m;
decimal target = 0.00010000m;
decimal maxLoss = 0.00050000m;

void Reset()
{
    NextBet.Amount = baseBet;
    NextBet.Chance = 49.5m;
    NextBet.High = true;
}

void CalculateBet()
{
    if (Stats.Profit >= target || Stats.Profit <= -maxLoss)
    {
        Print($"Stopping with a profit of {Stats.Profit}");
        Stop();
        return;
    }

    if (Win)
    {
        NextBet.Amount = baseBet;
        NextBet.High = !PreviousBet.High;
    }
    else
    {
        NextBet.Amount = PreviousBet.TotalAmount * 2;
    }
}
```

## Setting up the bet

`NextBet` always has an `Amount`. The other properties depend on the game:

| Game | Properties to set | Works in the simulator |
|---|---|---|
| Dice | `Amount`, `Chance`, `High` | Yes |
| Twist | `Amount`, `Chance`, `High` | Yes |
| Limbo | `Amount`, `Payout` | Yes |
| Crash | `Amount`, `Payout` | No |
| HiLo | `Amount`, `Chance`, `High` | No |
| RangeDice | `Amount`, `Type`, `Min`, `Max`, `Min2`, `Max2` | No |

- **`Amount`** is the bet size in the current currency.
- **`Chance`** is the chance to win in percent. Use `49.5` for 49.5%.
- **`High`** is `true` to bet high and `false` to bet low.
- **`Payout`** is the multiplier to play for. Use `2` for 2x. To get it from a chance, use `(100 - edge) / chance`, where `edge` is the house edge in percent.

In `Reset()`, `NextBet` is empty: every number is 0. Set all the properties for your game, or the site or the bot will reject the bet.

### Crash

A bet waits for the next round and finishes when that round crashes. You win if the round reaches your `Payout`, which must be more than 1.

### HiLo

Each bet is one guess. The bot starts from a card that gives the chance you asked for, guesses higher or lower, and cashes out if the guess was right.

There are 13 card ranks, so your chance is rounded to the nearest of 1/13 (7.69%) to 12/13 (92.31%). Whether drawing the same rank wins depends on the site. See `EqualLoses` in [HiLoConfig](#game-settings).

### RangeDice

You bet that the roll lands inside or outside a range. `Type` sets which:

| Value | Name | You win when the roll is |
|---|---|---|
| 0 | `In` | between `Min` and `Max` |
| 1 | `Out` | below `Min` or above `Max` |
| 2 | `Double` | between `Min` and `Max`, or between `Min2` and `Max2` |

`Double` only works on sites that support it. The default is `In`. To choose another type:

```lua
-- Lua: put the first two lines at the top of the script
luanet.load_assembly("Gambler.Bot.Common")
RangeDiceType = luanet.import_type("Gambler.Bot.Common.Games.RangeDice.RangeDiceType")

NextBet.Type = RangeDiceType.Out
```

```js
NextBet.Type = 1; // Out
```

```python
NextBet.Type = type(NextBet.Type).Out
```

```csharp
NextBet.Type = Gambler.Bot.Common.Games.RangeDice.RangeDiceType.Out;
```

## Variables

Names are case sensitive.

### Set by the bot

| Variable | What it is |
|---|---|
| `NextBet` | The bet to place next. Change its properties. See [Setting up the bet](#setting-up-the-bet) |
| `PreviousBet` | The result of the last bet. Not available in `Reset()` on the first bet. See [Bet results](#bet-results) |
| `Win` | `true` if the last bet won. Not meaningful in `Reset()` |
| `Balance` | Your balance in the current currency |
| `Currency` | The current currency, such as `btc` |
| `Stats` | Statistics for this betting session. See [SessionStats](#sessionstats) |
| `SiteStats` | Your totals at the site. See [SiteStats](#sitestats) |
| `SiteDetails` | What the site supports, and its game settings. See [SiteDetails](#sitedetails) |
| `InSimulation` | `true` when the script runs in the simulator |

Apart from `NextBet`, treat these as read only. They are copies: you can change them, but it has no effect on the bot, and they are overwritten after the next bet.

### Set by you

| Variable | What it does |
|---|---|
| `BetDelay` | Milliseconds to wait between the last bet and the next one, as a whole number |
| `MaintainBetDelay` | `true` keeps `BetDelay` for every bet. `false` (the default) uses it once and then sets it back to 0 |

To wait 2 seconds before the next bet only:

```lua
BetDelay = 2000
```

In Python, declare both as global in any function that changes them:

```python
def CalculateBet():
    global BetDelay, MaintainBetDelay
    BetDelay = 2000
```

The simulator ignores delays.

## Functions

These functions are available in all four languages.

### Controlling the bot

| Function | What it does |
|---|---|
| `Stop()` | Stops betting. The rest of your function still runs, so use `return` after it if needed |
| `ResetStats()` | Starts a new session with empty statistics |
| `ChangeGame(game)` | Switches to another game, such as `ChangeGame("Limbo")`, and gives you a new `NextBet` with the same amount. Set its other properties, such as `Payout`, after calling it |
| `SetCurrency(currency)` | Switches to another currency, written exactly as in `SiteDetails.Currencies`. Does nothing if the site does not have it |
| `SetBotSpeed(enabled, betsPerSecond)` | Turns the bot speed limit on or off and sets the maximum bets per second |
| `Sleep(milliseconds)` | Pauses the script. Use `BetDelay` to wait between bets, as the bot can stop while it is waiting for that |

### Moving money and changing seeds

Each of these does nothing if the site does not support it. You can check with the `SiteDetails` property shown.

| Function | What it does | Check first |
|---|---|---|
| `Withdraw(address, amount)` | Withdraws to an address | `SiteDetails.canwithdraw` |
| `Tip(user, amount)` | Tips another user | `SiteDetails.cantip` |
| `Bank(amount)` | Moves money to the site's bank or vault | `SiteDetails.canbank` |
| `Invest(amount)` | Invests in the site's bankroll | `SiteDetails.caninvest` |
| `ResetSeed()` | Changes to a new seed | `SiteDetails.canresetseed` |

**In a script from the script library, `Withdraw` and `Tip` are blocked** until you tick **Allow withdrawals and tips** above the script. This is remembered for that script. It is not a sandbox: other people's scripts can still do what any program on your computer can, so read them before you run them.

**These functions use real money.** Check the address or user name carefully. They start the action and your script continues straight away, so `Balance` does not change until later.

### Messages, sounds and questions

| Function | What it does |
|---|---|
| `Print(message)` | Writes a line to the **Console** tab |
| `Alarm()` | Plays the alarm sound |
| `Ching()` | Plays the chime sound |
| `Read(question, type)` | Asks you a question in a pop-up and returns the answer |
| `Readadv(question, type, inputText, cancelText, okText)` | The same, with your own text on the buttons. `inputText` is not shown at the moment, so pass an empty string |

`type` sets the kind of answer:

| Type | Answer | If you cancel |
|---|---|---|
| 0 | Yes or no, returned as `true` or `false` | `false` |
| 1 | A whole number | nothing (`nil`, `null` or `None`) |
| 2 | A number with decimals | nothing |
| 3 | Text | nothing |
| 4 | Text, hidden as you type | nothing |

The script waits until you answer. Don't use `Read` in a script you run in the simulator, as there it always returns nothing.

```lua
local answer = Read("What should the base bet be?", 2)
if answer ~= nil then
    base = answer
end
```

### Simulations

| Function | What it does |
|---|---|
| `RunSim(balance, bets, saveLog)` | Runs the current script in the simulator. Use `true` for `saveLog` if you want to export the bets |
| `ExportSim(fileName)` | Saves the bets of the last finished simulation started with `saveLog` as a CSV file |

You can't start a simulation while the bot is betting, so run these from the [Console](#the-console) rather than from your betting functions:

```lua
RunSim(0.01, 100000, true)
```

When the simulation has finished:

```lua
ExportSim("C:/temp/simulation.csv")
```

## Handling errors with OnError

When a bet or a site action fails, the bot first calls `OnError` in your script. If your script doesn't handle the error, the bot does what you chose under **Errors** in the settings.

`OnError` gets one parameter with these properties:

| Property | What it is |
|---|---|
| `Type` | The kind of error. See the list below |
| `Message` | The message from the site or the bot |
| `Handled` | Set this to `true` if your script has decided what to do |
| `Action` | What the bot must do. Only used when `Handled` is `true` |

**Error types**

- Bets: `InvalidBet`, `BalanceTooLow`, `BetTooLow`, `BetMismatch`, `NotImplemented`, `Other`, `Unknown`
- Site actions: `ResetSeed`, `Withdrawal`, `Tip`, `Bank`

**Actions**

| Action | What the bot does |
|---|---|
| `Retry` | Tries the same bet again. This is the default |
| `Resume` | For a failed bet, the same as `Retry`. For a failed site action, carries on betting |
| `Reset` | Calls `Reset()` and places that bet |
| `ResumeAsWin` | Calls `CalculateBet()` as if the last completed bet had won |
| `ResumeAsLoss` | Calls `CalculateBet()` as if the last completed bet had lost |
| `Stop` | Stops betting |

For failed site actions only `Resume`, `Reset` and `Stop` apply. Any other action means `Resume`.

After a failed bet the bot waits for the retry delay in your settings, and stops after the maximum number of retries. This also applies when your script handles the error.

These examples stop when the bet is too low, and leave all other errors to your settings.

**Lua**

```lua
luanet.load_assembly("Gambler.Bot.Strategies")
ErrorActions = luanet.import_type("Gambler.Bot.Helpers.ErrorActions")

function OnError(error)
    if error.Type:ToString() == "BetTooLow" then
        Print("Bet too low: " .. error.Message)
        error.Action = ErrorActions.Stop
        error.Handled = true
    end
end
```

In Lua, always set `Action` in this way. If you use a number or text, the bot will use the wrong action without warning.

**Python**

```python
def OnError(error):
    if str(error.Type) == "BetTooLow":
        Print("Bet too low: " + error.Message)
        error.Action = type(error.Action).Stop
        error.Handled = True
```

**C#**

```csharp
void OnError(dynamic error)
{
    if (error.Type.ToString() == "BetTooLow")
    {
        Print("Bet too low: " + error.Message);
        error.Action = Gambler.Bot.Helpers.ErrorActions.Stop;
        error.Handled = true;
    }
}
```

**JavaScript**

```js
function OnError(error) {
    if (error.Type === 2) { // BetTooLow
        Print("Bet too low: " + error.Message);
        error.Action = "Stop";
        error.Handled = true;
    }
}
```

In JavaScript, `Type` is a number: 0 `InvalidBet`, 1 `BalanceTooLow`, 2 `BetTooLow`, 3 `ResetSeed`, 4 `Withdrawal`, 5 `Tip`, 6 `NotImplemented`, 7 `Other`, 8 `BetMismatch`, 9 `Unknown`, 10 `Bank`.

### Errors in the script itself

If your script fails in `Reset()`, `CalculateBet()` or `OnError`, the bot stops and shows the error in the **Console** tab. `OnError` is not called for these.

## Testing and debugging

### The simulator

Open **Simulate**, enter a starting balance and a number of bets, and start it. It runs a separate copy of your script, so it doesn't change the variables of the live one.

Some things work differently in the simulator:

- `Print`, `Alarm` and `Ching` do nothing, and `Read` returns nothing.
- `Withdraw`, `Tip`, `Bank`, `Invest`, `ResetSeed`, `ResetStats`, `SetCurrency`, `SetBotSpeed` and `RunSim` do nothing.
- `Stop()` works and ends the simulation.
- `Currency` is empty.
- `SiteStats` starts from zero, with the starting balance you entered.
- Errors in your script are not shown in the **Console** tab. If a simulation ends straight away, or with "Strategy failed to generate next bet", start the bot with a very small bet to see the actual error.
- Only Dice, Twist and Limbo can be simulated.

Use `InSimulation` to skip code that shouldn't run there:

```lua
if not InSimulation then
    Alarm()
end
```

### The Console

Type a line of code in the **Console** tab and press Enter to run it. Use the up and down arrow keys to get earlier commands back. Shift+Enter starts a new line, for code of more than one line.

In Lua, JavaScript and C# you can use the bot's variables and functions, and those in your script once it has been loaded. This also works while the bot is running, so you can check or change a variable:

```lua
Print(Stats.Profit)
base = 0.00000200
```

In Python the console can't reach your script's variables or the bot's functions, including `Print`.

### Common problems

| What you see | What to check |
|---|---|
| The bot stops straight away | Look for a script error in the **Console** tab |
| "Chance to win must be > 0" or "Payout must be > 1" | Set `Chance` or `Payout` in `Reset()` |
| "The strategy returned no bet" | `Reset()` failed. Look at the error above it in the **Console** tab |
| Your changes have no effect | Stop the bot and press **Start** again |
| The bet differs from what you set | Check your minimum and maximum bet and high/low switching settings. They are applied after your script |
| A variable keeps its value after a reset | Set it back in `Reset()` |
| A withdrawal or tip does nothing | Check that the site supports it, using `SiteDetails`. For a script from the script library, also allow it above the script |

## Language notes

**Lua**
- Join text with `..`, and use `tostring(...)` for values that may be empty.
- `print` does the same as `Print`.

**JavaScript**
- This is plain JavaScript, not a browser or Node.js. There is no `window`, `require` or `console.log`. Use `Print`.

**Python**
- The bot uses IronPython. Packages that need the standard Python (CPython), such as NumPy, don't work.
- `Print` only takes text, so use `Print(str(value))`.
- To change a variable of your own from inside a function, declare it with `global` first.

**C#**
- Write the functions and variables directly in the file, without a class or namespace.
- Amounts and chances are `decimal`, so add `m` to numbers: `0.001m`.
- `Print` only takes text, so use `Print($"{value}")`.
- Put any `using` lines at the top. `System` is already included.

## Known issues

These are problems in the current version (5.1), with a way around them where there is one.

| Language | Problem | What to do |
|---|---|---|
| C# | A default script created by an older version still uses `SiteDetails.Wagered` and doesn't compile | Create a script with **New**, or use the [C# example](#c) |
| All | `ResetBuiltIn()` exists but does nothing | Don't use it |

## Scripts from version 3 (legacy Lua)

The Lua mode can run many scripts written for version 3 (DiceBot). If your script has a `CalculateBet` function the bot uses that. Otherwise it uses the old `dobet` function.

The first bet uses the values of `nextbet`, `chance` and `bethigh` at the top of the script. When the bot resets the strategy, it goes back to those values, but it doesn't change your own variables:

```lua
base = 0.00000100
nextbet = base
chance = 49.5
bethigh = true

function dobet()
    if win then
        nextbet = base
    else
        nextbet = previousbet * 2
    end
end
```

**Variables you can use in `dobet`**

- Set these: `nextbet`, `chance`, `bethigh`, `currency`, `game`
- Read these: `win`, `previousbet`, `lastBet`, `currentprofit`, `balance`, `profit`, `partialprofit`, `currentstreak`, `bets`, `wins`, `losses`, `wagered`, `site`, `currencies`

On crash, the bot works out the payout from `chance`. For range dice, set `rangeType` (`"In"`, `"Out"` or `"Double"`), `min`, `max`, `min2` and `max2` instead of `chance` and `bethigh`, and set `rangeType` every time `dobet` runs.

**Functions that still work**

`withdraw`, `invest`, `tip`, `vault` (the same as `Bank`), `stop`, `resetseed`, `print`, `resetstats`, `resetprofit`, `resetpartialprofit`, `read`, `readadv`, `alarm`, `ching`, `exportsim`

`resetprofit()` sets the session profit back to 0, and `resetpartialprofit()` does the same for the partial profit. They only exist in Lua, with these lower case names.

**Functions that do nothing**

`resetbuiltin`

**Functions that no longer exist**

A script that calls one of these stops with an error:

`getHistory`, `getHistoryByDate`, `getHistoryByQuery`, `runsim` (use `RunSim`), `martingale`, `labouchere`, `fibonacci`, `dalembert`, `presetlist`, `setvalueint`, `setvaluestring`, `setvaluedecimal`, `setvaluebool`, `getvalue`, `loadstrategy`

## Class reference

Property names must be written exactly as shown, including the unusual ones. `decimal` is a number with decimals, `long` and `int` are whole numbers, and `bool` is true or false. A `?` means the value can be empty (`nil`, `null` or `None`).

### SessionStats

The type of `Stats`.

**Bets and profit**

| Property | Type | Description |
|---|---|---|
| `Bets`, `Wins`, `Losses` | long | Number of bets, wins and losses |
| `Wagered` | decimal | Total amount bet |
| `Profit` | decimal | Profit for the session |
| `PartialProfit` | decimal | Profit since the partial profit was last reset |
| `TotalProfit` | decimal | Profit including what was cleared by `resetprofit()` |
| `ProfitPerBet`, `ProfitPerHour`, `ProfitPer24Hour` | decimal | Average profit |
| `MaxProfit`, `MinProfit` | decimal | Highest and lowest profit reached |
| `MaxProfitSinceReset`, `MinProfitSinceReset` | decimal | Highest and lowest profit since the last reset |
| `LargestBet`, `LargestWin`, `LargestLoss` | decimal | Largest single bet, win and loss |
| `ProfitSinceLastReset` | decimal | Profit since the last reset |
| `ProfitSinceSeedReset` | decimal | Profit since the seed was last reset for reaching a profit or loss. 0 while no such rule is on |
| `PorfitSinceLimitAction` | decimal | Profit since the last limit action (the name is misspelled in the bot) |
| `Luck` | decimal | The average result of your bets as a percentage of what was to be expected: 100 is as expected, more is lucky |
| `HasLuck` | bool | Whether `Luck` means anything yet: true once a bet with a known chance has been counted |

**Streaks**

| Property | Type | Description |
|---|---|---|
| `WinStreak`, `LossStreak` | long | Length of the current streak. One of the two is always 0 |
| `CurrentStreak` | long | The current streak as one number: positive for wins, negative for losses |
| `CurrentProfit` | decimal | Profit of the current streak |
| `StreakProfitSinceLastReset` | decimal | Profit of the current winning streak |
| `StreakLossSinceLastReset` | decimal | Loss of the current losing streak, as a negative number |
| `BestStreak`, `BestStreak2`, `BestStreak3` | long | The three longest winning streaks, including the current one |
| `WorstStreak`, `WorstStreak2`, `WorstStreak3` | long | The three longest losing streaks, including the current one |
| `AvgWin`, `AvgLoss`, `AvgStreak` | decimal | Average length of winning streaks, losing streaks and all streaks |
| `NumWinStreaks`, `NumLossStreaks`, `NumStreaks` | long | Number of streaks that have ended |
| `laststreakwin`, `laststreaklose`, `winsAtLastReset` | long | Used by the bot's own reset settings |

**The other side**

These tell you how often betting the other way (low instead of high) would have won. They are empty for games other than Dice, Twist and HiLo.

| Property | Type | Description |
|---|---|---|
| `MissedOppositeHits` | long? | How often the other side would have won in the current losing streak. Starts again when you change sides |
| `OppositeWins` | long? | How often the other side would have won in total |

**Time**

| Property | Type | Description |
|---|---|---|
| `StartTime`, `EndTime` | DateTime | When betting last started and stopped |
| `RunningTime` | long | Milliseconds spent betting, not counting the current run |
| `BettingSpeed` | decimal | Recent bets per second |
| `AvgBettingSpeed` | decimal | Average bets per second |
| `Simulation` | bool | True for a simulation |

### SiteStats

| Property | Type | Description |
|---|---|---|
| `Balance` | decimal | Your balance |
| `Bets`, `Wins`, `Losses` | long | Your totals at the site |
| `Wagered` | decimal | Total amount bet at the site |
| `Profit` | decimal | Your profit at the site |

What these include, such as whether they cover all games, depends on the site.

### SiteDetails

| Property | Type | Description |
|---|---|---|
| `Name` | string | Name of the site |
| `siteurl` | string | Address of the site |
| `edge` | decimal | House edge in percent. Use the edge in `GameSettings` for a specific game |
| `maxroll` | decimal | Highest dice roll |
| `Currencies` | list of string | Currencies you can use |
| `Games` | list of string | Games the bot supports at this site |
| `GameSettings` | dictionary | Settings for each game, by game name. See [below](#game-settings) |
| `canwithdraw`, `cantip`, `canbank`, `caninvest`, `canresetseed` | bool | What the site supports |
| `tipusingname` | bool | True if you tip by user name |
| `NonceBased` | bool | True if the site uses one seed for many bets |

### Game settings

Get the settings for a game with its name, for example `SiteDetails.GameSettings["Dice"].Edge`. In C#, first convert to the game's class to use anything other than `Edge`.

| Game | Properties |
|---|---|
| All | `Edge`: house edge in percent |
| Dice, Twist | `MaxRoll`: highest roll |
| Limbo | `MaxPayout`: highest payout you can choose |
| Crash | `IsMultiplayer`: true if all players share a round |
| HiLo | `EqualLoses`: true if drawing the same rank loses, false if it wins |
| RangeDice | `MaxRoll`: highest roll. `SupportsDouble`: true if you can bet on two ranges |

### Bet results

`PreviousBet` always has these properties:

| Property | Type | Description |
|---|---|---|
| `Game` | Games | The game that was played |
| `TotalAmount` | decimal | Amount that was bet. Use this instead of `Amount` |
| `Profit` | decimal | Profit of the bet, negative for a loss |
| `IsWin` | bool | True if the bet won |
| `BetID` | string | The site's ID for the bet |
| `DateValue` | DateTime | When the bet was placed |
| `Currency` | string | Currency of the bet |
| `Edge` | decimal | House edge in percent |
| `Site` | string | Name of the site |
| `Userid` | long | Your user ID at the site |
| `Guid` | string | The bot's own ID for the bet |

Each game adds its own:

| Game | Properties |
|---|---|
| Dice, Twist | `Roll`, `High`, `Chance` |
| Limbo | `Payout` (what you chose), `Result` (the multiplier that came up) |
| Crash | `Payout` (what you chose), `Crash` (where the round crashed) |
| HiLo | `High`, `Chance`, `Card` (the card guessed from), `Result` (the card drawn). Cards are numbers: 1 is an ace and 11 to 13 are J, Q and K. `CardName` and `ResultName` give them as text |
| RangeDice | `Roll`, `Type`, `Min`, `Max`, `Min2`, `Max2` |

All games also have `Nonce`, `ServerHash` and `ServerSeed`, and all except Crash have `ClientSeed`. Not every site fills these in, and `ServerSeed` is normally only known after the seed has changed.
