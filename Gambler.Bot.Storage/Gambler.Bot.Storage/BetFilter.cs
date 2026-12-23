using Gambler.Bot.Common.Games;
using Gambler.Bot.Common.Helpers;
using Gambler.Bot.Core.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using System.Globalization;
using System.Linq.Expressions;

namespace Gambler.Bot.Storage
{
    /// <summary>What a search for bets looks at.</summary>
    public enum BetField { Any, BetId, Amount, Chance, Roll, Profit, ClientSeed, ServerSeed, ServerHash }

    /// <summary>Which stored bets to show. Everything left empty matches every bet.</summary>
    public sealed record BetFilter
    {
        /// <summary>Text to find: part of an id, seed or hash, or the exact value of a number.</summary>
        public string? Text { get; init; }
        public BetField Field { get; init; }
        /// <summary>The first day to show.</summary>
        public DateTime? From { get; init; }
        /// <summary>The last day to show.</summary>
        public DateTime? To { get; init; }
        /// <summary>Only bets on high (true) or low (false). Matches nothing in games without the choice.</summary>
        public bool? High { get; init; }
        public bool? Win { get; init; }

        // Games name the same thing differently: a game without a chance has a payout, and so on.
        static readonly Dictionary<BetField, string[]> Columns = new()
        {
            [BetField.BetId] = new[] { nameof(Bet.BetID) },
            [BetField.Amount] = new[] { nameof(Bet.TotalAmount) },
            [BetField.Chance] = new[] { "Chance", "Payout" },
            [BetField.Roll] = new[] { "Roll", "Result", "Crash" },
            [BetField.Profit] = new[] { nameof(Bet.Profit) },
            [BetField.ClientSeed] = new[] { "ClientSeed" },
            [BetField.ServerSeed] = new[] { "ServerSeed" },
            [BetField.ServerHash] = new[] { "ServerHash" },
        };

        /// <param name="query">A game's bets, not narrowed down yet: that would hide which game they are of.</param>
        internal IQueryable<Bet> Apply(BotContext db, IQueryable<Bet> query)
        {
            IEntityType entity = db.Model.FindEntityType(query.ElementType)
                ?? throw new InvalidOperationException($"{query.ElementType.Name} is not stored.");
            // dates are decimals, which SQLite cannot compare; as doubles they keep their order
            if (From is DateTime from)
            {
                double start = (double)Epoch.DateToDecimal(from.Date);
                query = query.Where(b => (double)b.Date >= start);
            }
            if (To is DateTime to)
            {
                double end = (double)Epoch.DateToDecimal(to.Date.AddDays(1));
                query = query.Where(b => (double)b.Date < end);
            }
            if (Win is bool win)
                query = query.Where(b => b.IsWin == win);

            ParameterExpression bet = Expression.Parameter(typeof(Bet), "b");
            if (High is bool high)
                query = query.Where(Where(bet, entity.FindProperty("High") == null ? null : Expression.Equal(Column<bool>(bet, "High"), Expression.Constant(high))));
            if (!string.IsNullOrWhiteSpace(Text))
                query = query.Where(Where(bet, TextCondition(db, entity, bet, Text.Trim())));
            return query;
        }

        Expression? TextCondition(BotContext db, IEntityType entity, ParameterExpression bet, string text)
        {
            string lower = text.ToLowerInvariant();
            decimal? number = ParseNumber(text);
            IEnumerable<string> names = Field == BetField.Any ? Columns.Values.SelectMany(c => c) : Columns[Field];
            var conditions = new List<Expression>();
            foreach (IProperty column in names.Select(n => entity.FindProperty(n)).OfType<IProperty>())
            {
                if (column.ClrType == typeof(string))
                    conditions.Add(Expression.Call(
                        Expression.Call(Column<string>(bet, column.Name), nameof(string.ToLower), null),
                        nameof(string.Contains), null, Expression.Constant(lower)));
                else if (column.ClrType == typeof(decimal) && number is decimal value)
                    conditions.Add(Expression.Equal(Column<decimal>(bet, column.Name), Expression.Constant(value)));
                else if (column.ClrType == typeof(int) && number is decimal whole && whole == Math.Truncate(whole) && Math.Abs(whole) < int.MaxValue)
                    conditions.Add(Expression.Equal(Column<int>(bet, column.Name), Expression.Constant((int)whole)));
            }
            // a seed the site revealed later is stored with its hash, not with the bets
            if (Field is BetField.Any or BetField.ServerSeed && entity.FindProperty("ServerHash") != null)
            {
                List<string> hashes = db.Seeds.AsNoTracking().Where(s => s.ServerSeed.ToLower().Contains(lower)).Select(s => s.ServerHash).Take(500).ToList();
                foreach (string hash in hashes)
                    conditions.Add(Expression.Equal(Column<string>(bet, "ServerHash"), Expression.Constant(hash)));
            }
            return conditions.Count == 0 ? null : conditions.Aggregate(Expression.OrElse);
        }

        static decimal? ParseNumber(string text)
            => decimal.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out decimal local) ? local
                : decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal value) ? value : null;

        static Expression Column<T>(ParameterExpression bet, string name)
            => Expression.Call(typeof(EF), nameof(EF.Property), new[] { typeof(T) }, bet, Expression.Constant(name));

        /// <summary>The condition as a filter; without one, nothing matches.</summary>
        static Expression<Func<Bet, bool>> Where(ParameterExpression bet, Expression? condition)
            => Expression.Lambda<Func<Bet, bool>>(condition ?? Expression.Constant(false), bet);
    }
}
