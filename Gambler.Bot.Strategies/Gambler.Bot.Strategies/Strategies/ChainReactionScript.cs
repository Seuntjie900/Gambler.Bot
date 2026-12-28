using Gambler.Bot.Common.Games.RangeDice;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Gambler.Bot.Strategies.Strategies.ChainReactionModels
{
    /// <summary>
    /// Writes Chain Reaction rules as a Lua script for programmer mode, one readable block per rule, so
    /// the user can go on from there.
    /// </summary>
    /// <remarks>
    /// Differences with the strategy itself: rules run again when the bot is resumed after a stop, and
    /// the counts then cover the whole session, because the bot loads the script again.
    /// </remarks>
    public static class ReactionScript
    {
        public static string ToLua(ChainReaction strategy)
        {
            var rules = strategy.Rules ?? new List<ReactionRule>();
            var used = rules.Where(r => r.Enabled).SelectMany(r => r.Actions).Select(a => a.Action).ToList();
            var lua = new StringBuilder();
            lua.Append(
$@"-- Made from the rules of the Chain Reaction strategy.
-- Test it in the simulator before you bet with it.

startAmount = {Number(strategy.StartAmount)}
startChance = {Number(strategy.StartChance)}
startHigh = {(strategy.StartHigh ? "true" : "false")}

-- your own variables; they keep their value when the bot resets the bet
vars = {{}}
");
            if (strategy.StartRange != null)
                lua.Append(RangeStart(strategy.StartRange));
            lua.Append(Common);
            lua.Append(RangeCode(strategy.StartRange != null, used));
            lua.Append(@"
function CalculateBet()
    ReadLastBet()
    ApplyRules()
    WriteNextBet()
end

-- Checks the rules from top to bottom. ""return"" skips the rules below.
function ApplyRules()
");
            int number = 0;
            foreach (ReactionRule rule in rules)
                AppendRule(lua, rule, ++number);
            lua.Append("end\n");
            return lua.ToString().Replace("\r\n", "\n");
        }

        static void AppendRule(StringBuilder lua, ReactionRule rule, int number)
        {
            lua.Append($"    -- Rule {number}: {OneLine(rule.ToString())}\n");
            if (!rule.Enabled || rule.Conditions.Count == 0)
            {
                lua.Append(rule.Enabled ? "    -- (left out: it has no conditions)\n" : "    -- (left out: it is turned off)\n");
                return;
            }
            string glue = rule.Match == ReactionMatch.Any ? " or " : " and ";
            var checks = rule.Conditions.Select(c => rule.Conditions.Count > 1 ? $"({Check(c)})" : Check(c));
            lua.Append($"    if {string.Join(glue, checks)} then\n");
            foreach (ReactionStep step in rule.Actions)
            {
                if (Step(step) is string line)
                    lua.Append($"        {line}\n");
            }
            if (rule.SkipRest)
                lua.Append("        return\n");
            lua.Append("    end\n");
        }

        static string Check(ReactionCheck check) => check.Subject switch
        {
            ReactionSubject.Wins => $"Win and {Count(check, "winCount", "winRun")}",
            ReactionSubject.Losses => $"not Win and {Count(check, "lossCount", "lossRun")}",
            ReactionSubject.Bets => Count(check, "betCount", "betCount"),
            ReactionSubject.Profit => Compare(check, "runProfit"),
            ReactionSubject.Loss => Compare(check, "-runProfit"),
            ReactionSubject.Balance => Compare(check, "Clean(Balance)"),
            ReactionSubject.PartialProfit => Compare(check, "Clean(Stats.PartialProfit)"),
            ReactionSubject.BetAmount => Compare(check, "betAmount"),
            ReactionSubject.Chance => Compare(check, "CurrentChance()"),
            ReactionSubject.LastRoll => $"lastRoll ~= nil and {Compare(check, "lastRoll")}",
            ReactionSubject.Variable => Compare(check, $"({Variable(check.Variable)} or 0)"),
            _ => "false"
        };

        static string Count(ReactionCheck check, string count, string streak)
        {
            decimal threshold = decimal.Truncate(check.Threshold);
            string n = Number(threshold);
            switch (check.Condition)
            {
                case ReactionCondition.StreakGreaterThan: return $"{streak} > {n}";
                case ReactionCondition.StreakLowerThan: return $"{streak} > 0 and {streak} < {n}";
            }
            if (threshold < 1)
                return "false";
            return check.Condition switch
            {
                ReactionCondition.Every => threshold == 1 ? $"{count} > 0" : $"{count} > 0 and {count} % {n} == 0",
                ReactionCondition.EveryStreakOf => threshold == 1 ? $"{streak} > 0" : $"{streak} > 0 and {streak} % {n} == 0",
                ReactionCondition.FirstStreakOf => $"{streak} == {n}",
                _ => "false"
            };
        }

        static string Compare(ReactionCheck check, string amount)
        {
            string op = check.Condition switch
            {
                ReactionCondition.GreaterThan => ">",
                ReactionCondition.GreaterThanOrEqualTo => ">=",
                ReactionCondition.LowerThan => "<",
                ReactionCondition.LowerThanOrEqualTo => "<=",
                ReactionCondition.EqualTo => "==",
                ReactionCondition.NotEqualTo => "~=",
                _ => null
            };
            return op == null ? "false" : $"{amount} {op} {Number(check.Threshold)}";
        }

        /// <summary>The Lua for an action, or null if it does nothing.</summary>
        static string Step(ReactionStep step)
        {
            string value = Number(step.Value);
            string variable = Variable(step.Variable);
            return step.Action switch
            {
                ReactionAction.IncreaseBetPercent => $"betAmount = LimitAmount(betAmount * (1 + {value} / 100))",
                ReactionAction.DecreaseBetPercent => $"betAmount = LimitAmount(betAmount * (1 - {value} / 100))",
                ReactionAction.AddToBet => $"betAmount = LimitAmount(betAmount + {value})",
                ReactionAction.SubtractFromBet => $"betAmount = LimitAmount(betAmount - {value})",
                ReactionAction.SetBet => $"betAmount = LimitAmount({value})",
                ReactionAction.ResetBet => "betAmount = startAmount",
                ReactionAction.IncreaseChancePercent => $"betChance = LimitChance(betChance * (1 + {value} / 100))",
                ReactionAction.DecreaseChancePercent => $"betChance = LimitChance(betChance * (1 - {value} / 100))",
                ReactionAction.AddToChance => $"betChance = LimitChance(betChance + {value})",
                ReactionAction.SubtractFromChance => $"betChance = LimitChance(betChance - {value})",
                ReactionAction.SetChance => $"betChance = LimitChance({value})",
                ReactionAction.ResetChance => "betChance = startChance",
                ReactionAction.SwitchHighLow => "betHigh = not betHigh",
                ReactionAction.BetHigh => "betHigh = true",
                ReactionAction.BetLow => "betHigh = false",
                ReactionAction.Stop => "Stop()",
                ReactionAction.SetVariable => $"{variable} = {value}",
                ReactionAction.AddToVariable => $"{variable} = Clean(({variable} or 0) + {value})",
                ReactionAction.AddProfitToVariable => $"{variable} = Clean(({variable} or 0) + PreviousBet.Profit)",
                ReactionAction.MoveRange => $"MoveRange({value})",
                ReactionAction.WidenRange => $"WidenRange({value})",
                ReactionAction.CentreRange => "CentreRange()",
                ReactionAction.ResetRange => "ResetRange()",
                _ => null
            };
        }

        /// <summary>A number as Lua reads it. Negative ones get brackets, as two minus signs start a comment.</summary>
        static string Number(decimal number)
        {
            string text = number.ToString("0.############################", CultureInfo.InvariantCulture);
            return number < 0 ? $"({text})" : text;
        }

        static string Variable(string name) => $"vars[{Quoted(ReactionRule.VariableKey(name))}]";

        /// <summary>The text as a Lua string, so that no name can end the string early.</summary>
        static string Quoted(string text)
        {
            var quoted = new StringBuilder("\"");
            foreach (char c in text)
            {
                if (c is '"' or '\\')
                    quoted.Append('\\').Append(c);
                else if (char.IsControl(c))
                    quoted.Append($"\\u{{{(int)c:X}}}");
                else
                    quoted.Append(c);
            }
            return quoted.Append('"').ToString();
        }

        /// <summary>The text on one line, so that it stays inside a comment.</summary>
        static string OneLine(string text) => new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());

        const string Common = @"
-- What the session had counted before betting started. The rules count from there.
baseWins, baseLosses, baseBets, baseProfit, lastBets = 0, 0, 0, 0, 0
if Stats ~= nil then
    baseWins, baseLosses, baseBets, baseProfit = Stats.Wins, Stats.Losses, Stats.Bets, Stats.Profit
    lastBets = Stats.Bets
end

-- Takes away the tiny errors that adding and multiplying numbers with decimals leaves
function Clean(number)
    return tonumber(string.format(""%.12f"", number))
end

function LimitAmount(amount)
    return Clean(math.max(0, amount))
end

-- The house edge and highest roll of each game, kept because looking them up is slow
edges, maxRolls = {}, {}

function Edge()
    if edges[Game] == nil then
        edges[Game] = 0
        if SiteDetails ~= nil and SiteDetails.GameSettings ~= nil then
            edges[Game] = SiteDetails.GameSettings[Game].Edge
        end
    end
    return edges[Game]
end

-- Keeps the chance where a win still pays more than the bet
function LimitChance(chance)
    return Clean(math.max(0.0001, math.min(chance, 99.99 - Edge())))
end

function Reset()
    betAmount = startAmount
    betChance = startChance
    betHigh = startHigh
    ResetRange()
    WriteNextBet()
end

function ReadLastBet()
    if Stats.Bets <= lastBets then
        -- the stats were cleared, or the bot was resumed: count everything in them
        baseWins, baseLosses, baseBets, baseProfit = 0, 0, 0, 0
    end
    lastBets = Stats.Bets
    winCount = Stats.Wins - baseWins
    lossCount = Stats.Losses - baseLosses
    betCount = Stats.Bets - baseBets
    winRun = math.min(Stats.WinStreak, winCount)
    lossRun = math.min(Stats.LossStreak, lossCount)
    runProfit = Clean(Stats.Profit - baseProfit)

    betAmount = PreviousBet.TotalAmount
    if betChance == nil then
        betChance = chance or startChance
    end
    lastRoll = nil
    if Game == ""Dice"" or Game == ""Twist"" or Game == ""HiLo"" then
        betHigh = NextBet.High
    elseif Game == ""RangeDice"" then
        ReadRange()
    end
    if betHigh == nil then
        betHigh = startHigh
    end
    if Game == ""Dice"" or Game == ""Twist"" or Game == ""RangeDice"" then
        lastRoll = PreviousBet.Roll
    elseif Game == ""Limbo"" or Game == ""HiLo"" then
        lastRoll = PreviousBet.Result
    elseif Game == ""Crash"" then
        lastRoll = PreviousBet.Crash
    end
end

function WriteNextBet()
    NextBet.Amount = betAmount
    if Game == ""RangeDice"" then
        WriteRange()
    elseif Game == ""Limbo"" or Game == ""Crash"" then
        NextBet.Payout = (100 - Edge()) / betChance
    else
        NextBet.Chance = betChance
        NextBet.High = betHigh
    end
end
";

        static string RangeStart(PlaceRangeDiceBet range) =>
$@"
-- the range to bet on in range dice: ""In"", ""Out"" or ""Double"" (which uses min2 and max2 too)
luanet.load_assembly(""Gambler.Bot.Common"")
RangeDiceType = luanet.import_type(""Gambler.Bot.Common.Games.RangeDice.RangeDiceType"")
startType = ""{range.Type}""
startRange = {{ min = {Number(range.Min)}, max = {Number(range.Max)}, min2 = {Number(range.Min2)}, max2 = {Number(range.Max2)} }}
";

        static string RangeCode(bool hasRange, List<ReactionAction> used)
        {
            if (!hasRange)
                return NoRange;
            string code = Range;
            bool move = used.Contains(ReactionAction.MoveRange), widen = used.Contains(ReactionAction.WidenRange), centre = used.Contains(ReactionAction.CentreRange);
            if (move || widen || centre)
                code += RangeMove;
            if (centre)
                code += RangeCentre;
            if (widen)
                code += RangeWiden;
            return code;
        }

        // the strategy had no range, so there is none to start from
        const string NoRange = @"
function CurrentChance()
    return betChance
end

-- Range dice needs a range to start from, which these rules did not have
function ResetRange() end
function MoveRange(by) end
function WidenRange(by) end
function CentreRange() end
function ReadRange() end
function WriteRange()
    Print(""Set the range to bet on in range dice."")
    Stop()
end
";

        const string Range = @"
function ResetRange()
    range = { min = startRange.min, max = startRange.max, min2 = startRange.min2, max2 = startRange.max2 }
end

function ReadRange()
    range = { min = NextBet.Min, max = NextBet.Max, min2 = NextBet.Min2, max2 = NextBet.Max2 }
    if startType ~= ""Double"" then
        -- betting the other way swaps inside and outside the range
        betHigh = (NextBet.Type:ToString() == startType) == startHigh
    end
end

-- True if a roll outside the range wins
function BetsOutside()
    return startType ~= ""Double"" and (startType == ""Out"") == (betHigh == startHigh)
end

function WriteRange()
    if startType == ""Double"" then
        NextBet.Type = RangeDiceType.Double
        NextBet.Min2 = range.min2
        NextBet.Max2 = range.max2
    elseif BetsOutside() then
        NextBet.Type = RangeDiceType.Out
    else
        NextBet.Type = RangeDiceType.In
    end
    NextBet.Min = range.min
    NextBet.Max = range.max
end

function MaxRoll()
    if maxRolls[Game] == nil then
        maxRolls[Game] = 100
        if SiteDetails ~= nil and SiteDetails.GameSettings ~= nil and SiteDetails.GameSettings[Game].MaxRoll > 0 then
            maxRolls[Game] = SiteDetails.GameSettings[Game].MaxRoll
        end
    end
    return maxRolls[Game]
end

function CurrentChance()
    if Game ~= ""RangeDice"" then
        return betChance
    elseif startType == ""Double"" then
        return Clean(range.max - range.min + range.max2 - range.min2 - 0.02)
    elseif BetsOutside() then
        return Clean(MaxRoll() - range.max + range.min)
    end
    return Clean(range.max - range.min - 0.01)
end
";

        const string RangeMove = @"
function LowestOfRange()
    return startType == ""Double"" and math.min(range.min, range.min2) or range.min
end

function HighestOfRange()
    return startType == ""Double"" and math.max(range.max, range.max2) or range.max
end

-- Moves the range up, or down for a negative number, as far as the dice go
function MoveRange(by)
    if Game ~= ""RangeDice"" then return end
    by = math.max(-LowestOfRange(), math.min(by, MaxRoll() - HighestOfRange()))
    range.min, range.max = Clean(range.min + by), Clean(range.max + by)
    if startType == ""Double"" then
        range.min2, range.max2 = Clean(range.min2 + by), Clean(range.max2 + by)
    end
end

function RoundDown(number)
    return math.floor(Clean(number * 100)) / 100
end
";

        const string RangeCentre = @"
-- Puts the range in the middle of the dice
function CentreRange()
    if Game ~= ""RangeDice"" then return end
    MoveRange(RoundDown((MaxRoll() - LowestOfRange() - HighestOfRange()) / 2))
end
";

        const string RangeWiden = @"
-- Makes the range wider, or narrower for a negative number, by the same amount on both ends
function WidenRange(by)
    if Game ~= ""RangeDice"" then return end
    local size = range.max - range.min
    if startType == ""Double"" then
        local size2 = range.max2 - range.min2
        local gap = math.max(range.min, range.min2) - math.min(range.max, range.max2)
        by = math.min(by, math.max(0, math.min(gap, (MaxRoll() - Edge() - size - size2) / 2)))
        by = math.max(by, math.min(0, 0.02 - math.min(size, size2)))
        local down = RoundDown(by / 2)
        range.min2 = Clean(math.max(0, range.min2 - down))
        range.max2 = Clean(math.min(MaxRoll(), range.max2 + by - down))
        range.min = Clean(math.max(0, range.min - down))
        range.max = Clean(math.min(MaxRoll(), range.max + by - down))
        return
    end
    local least, most = 0.02, MaxRoll() - Edge()
    if BetsOutside() then
        least, most = Edge() + 0.01, MaxRoll() - 0.01
    end
    by = Clean(math.max(math.min(0, least - size), math.min(by, math.max(0, most - size))))
    local down = RoundDown(by / 2)
    range.min, range.max = Clean(range.min - down), Clean(range.max + by - down)
    MoveRange(0)
end
";
    }
}
