# Gambler.Bot.Engine

The betting engine behind Gambler.Bot, with no UI dependencies.

- **`BettingPipeline`** decides what happens after every bet: stop/reset conditions, session
  stats, triggers, automatic withdraw/bank/tip/seed reset, the strategy's next bet, high/low
  switching and min/max bet limits. Live betting, the simulator and the streak table all use it,
  so they cannot drift apart.
- **`IBetExecutor`** carries out bets and site actions:
  - `LiveSiteExecutor` places real bets through a `Gambler.Bot.Core` site.
  - `SimulatedExecutor` rolls provably fair results locally.
  - `ScriptedOutcomeExecutor` forces a given sequence of wins and losses.
- **`BettingSession`** runs the place → decide → place loop against any executor.
- **`Simulation`** and **`StreakRunner`** are ready-made sessions for simulations and streak tables.
