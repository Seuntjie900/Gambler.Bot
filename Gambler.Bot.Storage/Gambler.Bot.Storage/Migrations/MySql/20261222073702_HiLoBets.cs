using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gambler.Bot.Storage.Migrations.MySql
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
                    BetID = table.Column<string>(type: "varchar(255)", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    High = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Chance = table.Column<decimal>(type: "decimal(38,12)", precision: 38, scale: 12, nullable: false),
                    Card = table.Column<int>(type: "int", nullable: false),
                    Result = table.Column<int>(type: "int", nullable: false),
                    Nonce = table.Column<long>(type: "bigint", nullable: false),
                    ServerHash = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ServerSeed = table.Column<string>(type: "longtext", nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ClientSeed = table.Column<string>(type: "longtext", nullable: true)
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
                    table.PrimaryKey("PK_HiLoBets", x => x.BetID);
                })
                .Annotation("MySql:CharSet", "utf8mb4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "HiLoBets");
        }
    }
}
