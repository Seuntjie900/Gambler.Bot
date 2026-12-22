using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gambler.Bot.Storage.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class HiLoBets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "HiLoBets",
                columns: table => new
                {
                    BetID = table.Column<string>(type: "text", nullable: false),
                    High = table.Column<bool>(type: "boolean", nullable: false),
                    Chance = table.Column<decimal>(type: "numeric(38,12)", precision: 38, scale: 12, nullable: false),
                    Card = table.Column<int>(type: "integer", nullable: false),
                    Result = table.Column<int>(type: "integer", nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: false),
                    ServerHash = table.Column<string>(type: "text", nullable: true),
                    ServerSeed = table.Column<string>(type: "text", nullable: true),
                    ClientSeed = table.Column<string>(type: "text", nullable: true),
                    Game = table.Column<int>(type: "integer", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "numeric(38,12)", precision: 38, scale: 12, nullable: false),
                    Date = table.Column<decimal>(type: "numeric(38,12)", precision: 38, scale: 12, nullable: false),
                    Profit = table.Column<decimal>(type: "numeric(38,12)", precision: 38, scale: 12, nullable: false),
                    Userid = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "text", nullable: false),
                    Guid = table.Column<string>(type: "text", nullable: false),
                    Edge = table.Column<decimal>(type: "numeric(38,12)", precision: 38, scale: 12, nullable: false),
                    IsWin = table.Column<bool>(type: "boolean", nullable: false),
                    Site = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HiLoBets", x => x.BetID);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HiLoBets");
        }
    }
}
