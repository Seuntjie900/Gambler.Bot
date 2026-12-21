using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gambler.Bot.Storage.Migrations.MySql
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "CrashBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Payout = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Crash = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: false),
                    ServerHash = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ServerSeed = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Amount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Guid = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Site = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CrashBets", x => x.BetID);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Currencies",
                columns: table => new
                {
                    Symbol = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Name = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Icon = table.Column<byte[]>(type: "longblob", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Currencies", x => x.Symbol);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DiceBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Roll = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    High = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Chance = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: false),
                    ServerHash = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ServerSeed = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ClientSeed = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    WinnableType = table.Column<int>(type: "int", nullable: false),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Guid = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Site = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiceBets", x => x.BetID);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "LimboBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Payout = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Result = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: false),
                    ServerHash = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ServerSeed = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ClientSeed = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    WinnableType = table.Column<int>(type: "int", nullable: false),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Guid = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Site = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LimboBets", x => x.BetID);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PlinkoBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Guid = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Site = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlinkoBets", x => x.BetID);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "RouletteBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Guid = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Site = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RouletteBets", x => x.BetID);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Seeds",
                columns: table => new
                {
                    ServerHash = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ClientSeed = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ServerSeed = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PreviousServer = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PreviousClient = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    PreviousHash = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Nonce = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Seeds", x => x.ServerHash);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Sessions",
                columns: table => new
                {
                    SessionStatsId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    Simulation = table.Column<bool>(type: "tinyint(1)", nullable: false),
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
                    StartTime = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EndTime = table.Column<DateTime>(type: "datetime(6)", nullable: false),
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
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Sites",
                columns: table => new
                {
                    name = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    maxroll = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    cantip = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    tipusingname = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    canwithdraw = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    canresetseed = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    caninvest = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    canbank = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    siteurl = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Currencies = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Games = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    NonceBased = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Sites", x => x.name);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TwistBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Roll = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    High = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Chance = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: false),
                    ServerHash = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ServerSeed = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ClientSeed = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    WinnableType = table.Column<int>(type: "int", nullable: false),
                    Game = table.Column<int>(type: "int", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Guid = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Edge = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Site = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TwistBets", x => x.BetID);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    Sitename = table.Column<string>(type: "varchar(255)", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    UserName = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_Users_Sites_Sitename",
                        column: x => x.Sitename,
                        principalTable: "Sites",
                        principalColumn: "name");
                })
                .Annotation("MySql:CharSet", "utf8mb4");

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
