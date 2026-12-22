using Gambler.Bot.Helpers;
using Gambler.Bot.Common.Enums;
using Gambler.Bot.Engine.Executors;
using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Games.Dice;
using Gambler.Bot.Common.Games.Limbo;
using Gambler.Bot.Common.Games.Twist;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.Abstractions;

namespace Gambler.Bot.Engine.Tests;

/// <summary>Sites, bets, triggers and contexts shared by the engine tests.</summary>
public static class Fixtures
{
    public static readonly DiceConfig Dice = new() { Edge = 1, MaxRoll = 99.99m };
    public static readonly TwistConfig Twist = new() { Edge = 1, MaxRoll = 99.99m };
    public static readonly LimboConfig Limbo = new() { Edge = 1, MaxPayout = 1000 };

    public static SiteDetails Site(bool nonceBased = true) => new()
    {
        name = "FakeSite",
        edge = 1,
        maxroll = 99.99m,
        NonceBased = nonceBased,
        Currencies = new[] { "BTC" },
        Games = new[] { "Dice", "Limbo", "Twist" },
        GameSettings = new Dictionary<string, IGameConfig>
        {
            ["Dice"] = Dice,
            ["Limbo"] = Limbo,
            ["Twist"] = Twist,
        }
    };

    public static Bet DiceBet(bool win, decimal amount = 1m, bool high = true, decimal chance = 49.5m)
        => SimulatedBets.Forced(new PlaceDiceBet(amount, high, chance), win, Dice);

    public static Bet LimboBet(bool win, decimal amount = 1m, decimal payout = 2m)
        => SimulatedBets.Forced(new PlaceLimboBet(amount, payout), win, Limbo);

    public static Trigger Trigger(TriggerAction action, string property, TriggerComparison comparison, decimal target,
        decimal value = 0, string? destination = null, bool enabled = true) => new()
    {
        Enabled = enabled,
        Action = action,
        TriggerProperty = property,
        TargetType = CompareAgainst.Value,
        Target = target.ToString(System.Globalization.CultureInfo.CurrentCulture),
        Comparison = comparison,
        ValueType = CompareAgainst.Value,
        ValueProperty = property,
        ValueValue = value,
        Destination = destination!,
    };

    /// <summary>A trigger that fires when the session has had exactly <paramref name="bets"/> bets.</summary>
    public static Trigger AtBets(TriggerAction action, int bets, decimal value = 0, string? destination = null)
        => Trigger(action, "SessionStats.Bets", TriggerComparison.Equals, bets, value, destination);

    /// <summary>A context with the strategy wired to it the way <see cref="BettingSession"/> wires it.</summary>
    public static BettingContext Context(IBetExecutor executor, BaseStrategy strategy, InternalBetSettings? settings = null, Games game = Games.Dice)
    {
        var context = new BettingContext(executor, strategy, settings ?? new InternalBetSettings(), new SessionStats(true), game)
        {
            TrackBettingSpeed = false,
        };
        strategy.OnNeedStats += (s, e) => context.Stats;
        strategy.NeedBalance += () => context.Executor.SiteStats.Balance;
        return context;
    }

    /// <summary>Counts a bet into the context's stats, as the pipeline's counting step would.</summary>
    public static Bet Counted(this BettingContext context, Bet bet)
    {
        BettingPipeline.CountBet(context, bet);
        return bet;
    }
}

/// <summary>A strategy whose bets are set by the test, and which records how it was used.</summary>
public sealed class StubStrategy : BaseStrategy
{
    public override string StrategyName { get; protected set; } = "Stub";

    public Func<Bet, bool, PlaceBet?> Next { get; set; } = (bet, win) => new PlaceDiceBet(1m, true, 49.5m);
    public Func<Games, PlaceBet?> Reset { get; set; } = game => game switch
    {
        Games.Limbo => new PlaceLimboBet(1m, 2m),
        Games.Twist => new PlaceTwistBet(1m, true, 49.5m),
        _ => new PlaceDiceBet(1m, true, 49.5m),
    };

    public int NextCalls { get; private set; }
    public int ResetCalls { get; private set; }
    public bool? HighSetTo { get; private set; }

    protected override PlaceBet NextBet(Bet previousBet, bool win)
    {
        NextCalls++;
        return Next(previousBet, win)!;
    }

    public override PlaceBet RunReset(Games game)
    {
        ResetCalls++;
        return Reset(game)!;
    }

    public override void SetHigh(bool high) => HighSetTo = high;

    /// <summary>The strategy's own error handling: return an action to handle the error, or null to leave it.</summary>
    public Func<BotErrorEventArgs, ErrorActions?>? HandleError { get; set; }

    public List<ErrorType> ErrorsSeen { get; } = new();

    public override void OnError(BotErrorEventArgs details)
    {
        ErrorsSeen.Add(details.Type);
        ErrorActions? action = HandleError?.Invoke(details);
        details.Handled = action != null;
        if (action != null)
            details.Action = action.Value;
    }

    public void RequestStop(string reason) => CallStop(reason);

    public decimal SeenBalance => Balance;
}

/// <summary>
/// An executor whose results are set by the test, and which records every call. Each outcome is
/// a win (true), a loss (false) or a failed bet (null, reported as <see cref="FailWith"/>).
/// </summary>
public sealed class FakeExecutor : IBetExecutor
{
    readonly Queue<bool?> _outcomes;

    public FakeExecutor(params bool?[] outcomes)
    {
        _outcomes = new Queue<bool?>(outcomes);
    }

    public SiteStats SiteStats { get; } = new SiteStats { Balance = 100m };
    public SiteDetails SiteDetails { get; } = Fixtures.Site();
    public string Currency => "BTC";
    public bool IsBusy { get; set; }
    public BetFailure? LastFailure { get; private set; }

    /// <summary>The failure reported for a null outcome.</summary>
    public BetFailure FailWith { get; set; } = new(ErrorType.Other, "The site refused the bet.");

    /// <summary>What <see cref="TimeToBet"/> reports.</summary>
    public decimal SiteTimeToBet { get; set; }

    /// <summary>What site actions (withdraw, bank, ...) report back.</summary>
    public bool ActionsSucceed { get; set; } = true;

    /// <summary>Called as each bet is placed, before its outcome is known.</summary>
    public Action<PlaceBet>? OnPlacing { get; set; }

    public List<string> Calls { get; } = new();
    public List<PlaceBet> Placed { get; } = new();

    public decimal TimeToBet(PlaceBet bet) => SiteTimeToBet;

    public ValueTask<Bet?> PlaceBetAsync(PlaceBet bet, CancellationToken cancellationToken = default)
    {
        Placed.Add(bet);
        OnPlacing?.Invoke(bet);
        if (_outcomes.Count == 0)
        {
            LastFailure = BetFailure.Unknown("No more outcomes.");
            return new ValueTask<Bet?>((Bet?)null);
        }
        bool? outcome = _outcomes.Dequeue();
        if (outcome == null)
        {
            LastFailure = FailWith;
            return new ValueTask<Bet?>((Bet?)null);
        }
        LastFailure = null;
        IGameConfig config = SiteDetails.GameSettings[bet.Game.ToString()];
        return new ValueTask<Bet?>(SimulatedBets.Forced(bet, outcome.Value, config));
    }

    public ValueTask<bool> WithdrawAsync(string address, decimal amount) => Record($"Withdraw {address} {amount}");
    public ValueTask<bool> BankAsync(decimal amount) => Record($"Bank {amount}");
    public ValueTask<bool> InvestAsync(decimal amount) => Record($"Invest {amount}");
    public ValueTask<bool> TipAsync(string receiver, decimal amount) => Record($"Tip {receiver} {amount}");
    public ValueTask<bool> ResetSeedAsync() => Record("ResetSeed");

    ValueTask<bool> Record(string call)
    {
        Calls.Add(call);
        return new ValueTask<bool>(ActionsSucceed);
    }
}

/// <summary>A clock that never really waits: each delay moves time forward and is recorded.</summary>
public sealed class FakeClock : IBetClock
{
    public DateTime UtcNow { get; private set; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public List<TimeSpan> Delays { get; } = new();

    /// <summary>Called during each delay, e.g. to stop the session while it waits.</summary>
    public Action<TimeSpan>? OnDelay { get; set; }

    public void Advance(TimeSpan time) => UtcNow += time;

    public Task Delay(TimeSpan delay, CancellationToken cancellationToken)
    {
        Delays.Add(delay);
        OnDelay?.Invoke(delay);
        cancellationToken.ThrowIfCancellationRequested();
        UtcNow += delay;
        return Task.CompletedTask;
    }
}
