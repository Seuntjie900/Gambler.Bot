using Gambler.Bot.Strategies.Helpers;
using Gambler.Bot.Strategies.Strategies.PresetListModels;

namespace Gambler.Bot.Strategies.Tests.Helpers
{
    public class BetListFileTests
    {
        [Fact]
        public void Amounts_OnePerLine_SkippingBlankLines()
        {
            Assert.Equal(new[] { 1m, 0.00000001m, 0.5m }, BetListFile.ParseAmounts("1\r\n\r\n 1e-8 \n0.5\n"));
        }

        [Theory]
        [DecimalData("1\n\nabc", "Line 3: \"abc\" is not a number.")]
        [DecimalData("1/2", "Line 1: \"1/2\" is not a number.")]
        [DecimalData("-1", "Line 1: \"-1\" is less than 0.")]
        [DecimalData(" \n ", "The file has no bets in it.")]
        public void Amounts_InvalidFile_SaysWhatIsWrong(string text, string message)
        {
            Assert.Equal(message, Assert.Throws<FormatException>(() => BetListFile.ParseAmounts(text)).Message);
        }

        [Theory]
        // what DiceBot accepts
        [DecimalData("0.1", null, null, false)]
        [DecimalData("0.1-49.5", 49.5, null, false)]
        [DecimalData("0.1/low", null, false, false)]
        [DecimalData("0.1\\Hi\\33", 33.0, true, false)]
        [DecimalData("0.1&33&lo", 33.0, false, false)]
        [DecimalData("1e-1 - 20 - high", 20.0, true, false)]
        [DecimalData("0.1;;high;switch", null, true, true)]
        public void Presets_ReadsEveryForm(string line, double? chance, bool? high, bool switches)
        {
            PresetDiceBet bet = Assert.Single(BetListFile.ParsePresets(line));

            Assert.Equal((0.1m, (decimal?)chance, high, switches), (bet.Amount, bet.Chance, bet.High, bet.Switch));
        }

        [Theory]
        [DecimalData("1\n2/up", "Line 2: \"up\" is not a number.")]
        [DecimalData("1/100", "Line 1: \"100\" is not a chance between 0 and 100.")]
        [DecimalData("/50", "Line 1: \"\" is not a number.")]
        public void Presets_InvalidFile_SaysWhatIsWrong(string text, string message)
        {
            Assert.Equal(message, Assert.Throws<FormatException>(() => BetListFile.ParsePresets(text)).Message);
        }

        [Fact]
        public void SavedLists_ReadBackTheSame()
        {
            string presets = BetListFile.FormatPresets(BetListFile.ParsePresets("0.00000001/49.5/high/switch\n2/low\n3"));

            Assert.Equal(string.Join(Environment.NewLine, "0.00000001/49.5/high/switch", "2/low", "3"), presets);
            Assert.Equal(presets, BetListFile.FormatPresets(BetListFile.ParsePresets(presets)));
            Assert.Equal(new[] { 0.00000001m, 10m }, BetListFile.ParseAmounts(BetListFile.FormatAmounts(new[] { 0.00000001m, 10m })));
        }
    }
}
