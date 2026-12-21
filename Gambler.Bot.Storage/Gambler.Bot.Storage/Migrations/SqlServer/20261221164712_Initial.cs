using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gambler.Bot.Storage.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CrashBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Payout = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Crash = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: false),
                    ServerHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ServerSeed = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Guid = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "bit", nullable: false),
                    Site = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CrashBets", x => x.BetID);
                });

            migrationBuilder.CreateTable(
                name: "Currencies",
                columns: table => new
                {
                    Symbol = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Icon = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Currencies", x => x.Symbol);
                });

            migrationBuilder.CreateTable(
                name: "DiceBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Roll = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    High = table.Column<bool>(type: "bit", nullable: false),
                    Chance = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: false),
                    ServerHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ServerSeed = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClientSeed = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    WinnableType = table.Column<int>(type: "int", nullable: false),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Guid = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "bit", nullable: false),
                    Site = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiceBets", x => x.BetID);
                });

            migrationBuilder.CreateTable(
                name: "LimboBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Payout = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Result = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: false),
                    ServerHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ServerSeed = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClientSeed = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    WinnableType = table.Column<int>(type: "int", nullable: false),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Guid = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "bit", nullable: false),
                    Site = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LimboBets", x => x.BetID);
                });

            migrationBuilder.CreateTable(
                name: "PlinkoBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Guid = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "bit", nullable: false),
                    Site = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlinkoBets", x => x.BetID);
                });

            migrationBuilder.CreateTable(
                name: "RouletteBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Guid = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "bit", nullable: false),
                    Site = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RouletteBets", x => x.BetID);
                });

            migrationBuilder.CreateTable(
                name: "Seeds",
                columns: table => new
                {
                    ServerHash = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ClientSeed = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ServerSeed = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PreviousServer = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PreviousClient = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PreviousHash = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Seeds", x => x.ServerHash);
                });

            migrationBuilder.CreateTable(
                name: "Sessions",
                columns: table => new
                {
                    SessionStatsId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Simulation = table.Column<bool>(type: "bit", nullable: false),
                    RunningTime = table.Column<long>(type: "bigint", nullable: false),
                    Losses = table.Column<long>(type: "bigint", nullable: false),
                    Wins = table.Column<long>(type: "bigint", nullable: false),
                    Bets = table.Column<long>(type: "bigint", nullable: false),
                    LossStreak = table.Column<long>(type: "bigint", nullable: false),
                    WinStreak = table.Column<long>(type: "bigint", nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    TotalProfit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    PartialProfit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Wagered = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    WorstStreak = table.Column<long>(type: "bigint", nullable: false),
                    WorstStreak3 = table.Column<long>(type: "bigint", nullable: false),
                    WorstStreak2 = table.Column<long>(type: "bigint", nullable: false),
                    BestStreak = table.Column<long>(type: "bigint", nullable: false),
                    BestStreak3 = table.Column<long>(type: "bigint", nullable: false),
                    BestStreak2 = table.Column<long>(type: "bigint", nullable: false),
                    StartTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndTime = table.Column<DateTime>(type: "datetime2", nullable: false),
                    laststreaklose = table.Column<long>(type: "bigint", nullable: false),
                    laststreakwin = table.Column<long>(type: "bigint", nullable: false),
                    LargestBet = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    LargestLoss = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    LargestWin = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Luck = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    AvgWin = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    AvgLoss = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    AvgStreak = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    CurrentProfit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    StreakProfitSinceLastReset = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    StreakLossSinceLastReset = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    ProfitSinceLastReset = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    winsAtLastReset = table.Column<long>(type: "bigint", nullable: false),
                    NumLossStreaks = table.Column<long>(type: "bigint", nullable: false),
                    NumWinStreaks = table.Column<long>(type: "bigint", nullable: false),
                    NumStreaks = table.Column<long>(type: "bigint", nullable: false),
                    PorfitSinceLimitAction = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    ProfitPerHour = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    ProfitPer24Hour = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    ProfitPerBet = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    MaxProfit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    MinProfit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    MaxProfitSinceReset = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    MinProfitSinceReset = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    BettingSpeed = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    AvgBettingSpeed = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sessions", x => x.SessionStatsId);
                });

            migrationBuilder.CreateTable(
                name: "Sites",
                columns: table => new
                {
                    name = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    maxroll = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    cantip = table.Column<bool>(type: "bit", nullable: false),
                    tipusingname = table.Column<bool>(type: "bit", nullable: false),
                    canwithdraw = table.Column<bool>(type: "bit", nullable: false),
                    canresetseed = table.Column<bool>(type: "bit", nullable: false),
                    caninvest = table.Column<bool>(type: "bit", nullable: false),
                    canbank = table.Column<bool>(type: "bit", nullable: false),
                    siteurl = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Currencies = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Games = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    NonceBased = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sites", x => x.name);
                });

            migrationBuilder.CreateTable(
                name: "TwistBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Roll = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    High = table.Column<bool>(type: "bit", nullable: false),
                    Chance = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: false),
                    ServerHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ServerSeed = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClientSeed = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    WinnableType = table.Column<int>(type: "int", nullable: false),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Guid = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "bit", nullable: false),
                    Site = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TwistBets", x => x.BetID);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Sitename = table.Column<string>(type: "nvarchar(450)", nullable: true),
                    UserName = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_Users_Sites_Sitename",
                        column: x => x.Sitename,
                        principalTable: "Sites",
                        principalColumn: "name");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_Sitename",
                table: "Users",
                column: "Sitename");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CrashBets");

            migrationBuilder.DropTable(
                name: "Currencies");

            migrationBuilder.DropTable(
                name: "DiceBets");

            migrationBuilder.DropTable(
                name: "LimboBets");

            migrationBuilder.DropTable(
                name: "PlinkoBets");

            migrationBuilder.DropTable(
                name: "RouletteBets");

            migrationBuilder.DropTable(
                name: "Seeds");

            migrationBuilder.DropTable(
                name: "Sessions");

            migrationBuilder.DropTable(
                name: "TwistBets");

            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.DropTable(
                name: "Sites");
        }
    }
}
