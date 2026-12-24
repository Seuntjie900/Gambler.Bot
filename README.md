<div align="center">

<img src="Gambler.Bot/Assets/Images/logo3.png" alt="Gambler.Bot logo" width="160">

# Gambler.Bot

**Automated betting for online crypto casinos: your strategy, your rules, your limits.**

[![Build and tests](https://github.com/Seuntjie900/Gambler.Bot/actions/workflows/release.yml/badge.svg)](https://github.com/Seuntjie900/Gambler.Bot/actions/workflows/release.yml)
[![Latest release](https://img.shields.io/github/v/release/Seuntjie900/Gambler.Bot)](https://github.com/Seuntjie900/Gambler.Bot/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

[**Download**](https://github.com/Seuntjie900/Gambler.Bot/releases/latest) ·
[Tutorials](https://gambler.bot/tutorials) ·
[FAQ](https://gambler.bot/FAQ) ·
[YouTube](https://youtube.com/@GamblerdotBot) ·
[Programmer mode guide](ProgrammerMode.md)

</div>

Gambler.Bot is a free, open source desktop app for Windows, Linux and macOS. Pick a ready-made strategy, build one from simple rules, or script your own. Try it in the simulator, then let the bot place the bets while you watch the live charts.

> **Gambler.Bot is still in beta.** Test your settings in the simulator and start small.

## Highlights

- **Six configurable strategies**, plus scripting in **Lua, JavaScript, Python and C#**
- **Fast built-in simulator**, so you can test a strategy without risking a coin
- **Stop, reset and limit conditions** for profit, loss, streaks, bets and time
- **Custom triggers** that notify you or act on their own
- **Live and historic charts**, with a searchable bet history
- **Provably fair checks** that recalculate results from their seeds

## Strategies

| Strategy | How it bets |
|---|---|
| **Martingale** | Changes the bet after wins and losses, with plenty of ways to fine-tune it |
| **Labouchere** | Works through a list of bets, which you can load from a text file |
| **D'Alembert** | Raises and lowers the bet in fixed steps |
| **Fibonacci** | Follows the Fibonacci sequence |
| **Preset list** | Places the bets you list, in order |
| **Chain Reaction** | Follows your own list of rules, such as "every 3 losses, increase the bet by 100%" |
| **Programmer mode** | Runs your script in Lua, JavaScript, Python or C# |

Keep your saved setups in one folder and quick-switch between them.

### Write your own

A script needs just two functions: one for the first bet and one for every bet after it. This is a complete martingale in Lua:

```lua
function Reset()
    NextBet.Amount = 0.00000100
    NextBet.Chance = 49.5
    NextBet.High = true
end

function CalculateBet()
    if Win then
        NextBet.Amount = 0.00000100
    else
        NextBet.Amount = PreviousBet.TotalAmount * 2
    end
end
```

Scripts can also read your stats, handle errors and control the bot. The [programmer mode guide](ProgrammerMode.md) has examples in all four languages and a full reference.

## Sites and games

| Site | Dice | Range dice | Limbo | Crash | HiLo |
|---|:-:|:-:|:-:|:-:|:-:|
| [BCHGames](https://bch.games) | ✅ | | ✅ | ✅ | ✅ |
| [Bitvest](https://bitvest.io) | ✅ | | | | |
| [CryptoGames](https://www.crypto.games) | ✅ | | | | |
| [DuckDice](https://duckdice.io) | ✅ | ✅ | | | |
| [Frogbet](https://frogbet.com) | ✅ | | ✅ | | ✅ |
| [Stake](https://stake.com) | ✅ | | ✅ | ✅ | ✅ |
| [WinDice](https://windice.io) | ✅ | ✅ | | | |
| [Wolfbet](https://wolfbet.com) | ✅ | ✅ | ✅ | | ✅ |

Twist is also built in, but the only site that offers it, Bitsler, is currently disabled in the bot. Plinko and roulette are planned.

## Stay in control

- **Stop or reset** after a number of bets, wins or losses, a streak, or an amount won or lost. You can also stop after a set time.
- **Set limits** on your balance or profit, and on the smallest and largest bet.
- **Switch high/low or reset your seed** automatically.
- **Withdraw, tip or vault automatically** on sites that support it.
- **Build triggers** from almost any stat to play a sound, show a notification, send an email, stop, reset, withdraw and more.
- **Choose what happens on errors**: retry, resume, reset or stop.
- **Emergency stop** with <kbd>Ctrl</kbd>+<kbd>Shift</kbd>+<kbd>S</kbd>. On Windows it works even while you are using another program.

## See what's happening

- **Simulator:** runs your strategy and conditions using the site's own provably fair calculation and locally generated seeds.
- **Charts:** profit, bet size, drawdown, actual vs expected profit, win rate, streaks, roll distribution and betting speed. Combine them, or save them as images.
- **Bet history:** search your past bets and chart earlier sessions.
- **Bet verification:** dice and limbo bets are checked automatically on supported sites once the server seed is revealed. There is a manual roll verifier too.

## Make it yours

- Light and dark mode, with a choice of colour schemes
- Bet storage in SQLite (the default), SQL Server, MySQL/MariaDB or PostgreSQL
- Custom alarm and chime sounds
- Minimise to the tray, and start or stop the bot from there
- Built-in updates: install now, after closing, or not at all

## Get started

1. **Download** the [latest release](https://github.com/Seuntjie900/Gambler.Bot/releases/latest):

   | System | File |
   |---|---|
   | Windows (x64) | `Gambler.Bot-win-x64-Setup.exe`, or the `Portable.zip` |
   | Linux (x64) | `Gambler.Bot-linux-x64.AppImage` |
   | macOS (Apple silicon) | `Gambler.Bot-osx-arm64-Setup.pkg`, or the `Portable.zip` |
   | macOS (Intel) | `Gambler.Bot-osx-x64-Setup.pkg`, or the `Portable.zip` |

2. **Choose** a site, a game and a strategy.
3. **Simulate** it until you are happy with the settings.
4. **Log in**, press **Start**, and keep your first bets small.

### Build from source

You need the [.NET 11 SDK](https://dotnet.microsoft.com/download) and an [Avalonia](https://avaloniaui.net) licence key that covers its Charts and Media controls. Set the key in an environment variable named `AvaAcc` before you build.

```sh
git clone https://github.com/Seuntjie900/Gambler.Bot.git
cd Gambler.Bot
dotnet run --project Platforms/Gambler.Bot.Desktop
```

### Build your own bot

The parts behind Gambler.Bot are available as NuGet libraries:

| Package | What it does | Build | Tests | NuGet |
|---|---|---|---|---|
| Gambler.Bot.Common | Shared bet, game and stats types | [![Common build](https://img.shields.io/github/check-runs/Seuntjie900/Gambler.Bot/master?nameFilter=Common%20build&label=build)](https://github.com/Seuntjie900/Gambler.Bot/actions/workflows/common.yml) | [![Common tests](https://img.shields.io/github/check-runs/Seuntjie900/Gambler.Bot/master?nameFilter=Common%20tests&label=tests)](https://github.com/Seuntjie900/Gambler.Bot/actions/workflows/common.yml) | [![NuGet](https://img.shields.io/nuget/v/Gambler.Bot.Common.svg)](https://www.nuget.org/packages/Gambler.Bot.Common/) |
| [Gambler.Bot.Core](Gambler.Bot.Core/README.md) | Log in, place bets and read stats on the supported sites | [![Core build](https://img.shields.io/github/check-runs/Seuntjie900/Gambler.Bot/master?nameFilter=Core%20build&label=build)](https://github.com/Seuntjie900/Gambler.Bot/actions/workflows/core.yml) | [![Core tests](https://img.shields.io/github/check-runs/Seuntjie900/Gambler.Bot/master?nameFilter=Core%20tests&label=tests)](https://github.com/Seuntjie900/Gambler.Bot/actions/workflows/core.yml) | [![NuGet](https://img.shields.io/nuget/v/Gambler.Bot.Core.svg)](https://www.nuget.org/packages/Gambler.Bot.Core/) |
| [Gambler.Bot.Strategies](Gambler.Bot.Strategies/README.md) | The betting strategies | [![Strategies build](https://img.shields.io/github/check-runs/Seuntjie900/Gambler.Bot/master?nameFilter=Strategies%20build&label=build)](https://github.com/Seuntjie900/Gambler.Bot/actions/workflows/strategies.yml) | [![Strategies tests](https://img.shields.io/github/check-runs/Seuntjie900/Gambler.Bot/master?nameFilter=Strategies%20tests&label=tests)](https://github.com/Seuntjie900/Gambler.Bot/actions/workflows/strategies.yml) | [![NuGet](https://img.shields.io/nuget/v/Gambler.Bot.Strategies.svg)](https://www.nuget.org/packages/Gambler.Bot.Strategies/) |
| [Gambler.Bot.Engine](Gambler.Bot.Engine/README.md) | The betting loop, conditions and simulator | [![Engine build](https://img.shields.io/github/check-runs/Seuntjie900/Gambler.Bot/master?nameFilter=Engine%20build&label=build)](https://github.com/Seuntjie900/Gambler.Bot/actions/workflows/engine.yml) | [![Engine tests](https://img.shields.io/github/check-runs/Seuntjie900/Gambler.Bot/master?nameFilter=Engine%20tests&label=tests)](https://github.com/Seuntjie900/Gambler.Bot/actions/workflows/engine.yml) | [![NuGet](https://img.shields.io/nuget/v/Gambler.Bot.Engine.svg)](https://www.nuget.org/packages/Gambler.Bot.Engine/) |

The build and test badges show the latest commit on `master`. The tests run offline, without connecting to the live sites.

## Please gamble responsibly

Gambling is gambling no matter what you do or how good your strategy is. **The house always wins if you keep playing. Winners know when to stop.** Only bet what you can afford to lose, and make sure online gambling is legal where you live.

## Bugs and feedback

Like any human, I make mistakes, and like any program, the bot is bound to have a few bugs. Use it at your own risk. If you come across a bug, please [open an issue](https://github.com/Seuntjie900/Gambler.Bot/issues) or email [contact@seuntjie.com](mailto:contact@seuntjie.com) with as much detail as possible.

## License

Gambler.Bot is released under the [MIT License](LICENSE).
