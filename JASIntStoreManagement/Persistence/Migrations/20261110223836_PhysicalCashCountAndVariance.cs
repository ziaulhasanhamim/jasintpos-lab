using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace JASIntStoreManagement.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PhysicalCashCountAndVariance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "CashSessionId",
                table: "CashMovements",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<decimal>(
                name: "BalanceAfter",
                table: "CashMovements",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "CashDrawerId",
                table: "CashMovements",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastCountedAt",
                table: "CashDrawers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "LastCountedCash",
                table: "CashDrawers",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.Sql(@"
                UPDATE ""CashMovements"" m
                SET ""CashDrawerId"" = s.""CashDrawerId""
                FROM ""CashSessions"" s
                WHERE m.""CashSessionId"" = s.""Id"" AND m.""CashDrawerId"" = 0;

                UPDATE ""CashMovements"" m
                SET ""CashDrawerId"" = COALESCE(
                    (SELECT ""Id"" FROM ""CashDrawers"" ORDER BY ""Id"" LIMIT 1),
                    1
                )
                WHERE m.""CashDrawerId"" = 0;
            ");

            migrationBuilder.Sql(@"
                UPDATE ""CashDrawers"" d
                SET ""LastCountedAt"" = sub.""ClosedAt"", ""LastCountedCash"" = sub.""ActualClosingCash""
                FROM (
                    SELECT DISTINCT ON (""CashDrawerId"") ""CashDrawerId"", ""ClosedAt"", ""ActualClosingCash""
                    FROM ""CashSessions""
                    WHERE ""ClosedAt"" IS NOT NULL AND ""ActualClosingCash"" IS NOT NULL
                    ORDER BY ""CashDrawerId"", ""ClosedAt"" DESC
                ) sub
                WHERE d.""Id"" = sub.""CashDrawerId"" AND d.""LastCountedAt"" IS NULL;
            ");

            migrationBuilder.CreateTable(
                name: "CashCounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    CashDrawerId = table.Column<int>(type: "integer", nullable: false),
                    StockLocationId = table.Column<int>(type: "integer", nullable: false),
                    BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CountedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CountedByUserId = table.Column<int>(type: "integer", nullable: false),
                    CountedCash = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    ExpectedCash = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedByUserId = table.Column<int>(type: "integer", nullable: true),
                    VarianceAcceptedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VarianceAcceptedByUserId = table.Column<int>(type: "integer", nullable: true),
                    VarianceMovementId = table.Column<int>(type: "integer", nullable: true),
                    IsVoided = table.Column<bool>(type: "boolean", nullable: false),
                    VoidedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    VoidedByUserId = table.Column<int>(type: "integer", nullable: true),
                    VoidReason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedByUserId = table.Column<int>(type: "integer", nullable: true),
                    UpdatedByUserId = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashCounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CashCounts_AspNetUsers_CountedByUserId",
                        column: x => x.CountedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashCounts_CashDrawers_CashDrawerId",
                        column: x => x.CashDrawerId,
                        principalTable: "CashDrawers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashCounts_CashMovements_VarianceMovementId",
                        column: x => x.VarianceMovementId,
                        principalTable: "CashMovements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CashCounts_StockLocations_StockLocationId",
                        column: x => x.StockLocationId,
                        principalTable: "StockLocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CashMovements_CashDrawerId_CreatedAt",
                table: "CashMovements",
                columns: new[] { "CashDrawerId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CashCounts_CashDrawerId_CountedAt",
                table: "CashCounts",
                columns: new[] { "CashDrawerId", "CountedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CashCounts_CountedByUserId",
                table: "CashCounts",
                column: "CountedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CashCounts_RequestId",
                table: "CashCounts",
                column: "RequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CashCounts_StockLocationId_BusinessDate",
                table: "CashCounts",
                columns: new[] { "StockLocationId", "BusinessDate" });

            migrationBuilder.CreateIndex(
                name: "IX_CashCounts_VarianceMovementId",
                table: "CashCounts",
                column: "VarianceMovementId");

            migrationBuilder.AddForeignKey(
                name: "FK_CashMovements_CashDrawers_CashDrawerId",
                table: "CashMovements",
                column: "CashDrawerId",
                principalTable: "CashDrawers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CashMovements_CashDrawers_CashDrawerId",
                table: "CashMovements");

            migrationBuilder.DropTable(
                name: "CashCounts");

            migrationBuilder.DropIndex(
                name: "IX_CashMovements_CashDrawerId_CreatedAt",
                table: "CashMovements");

            migrationBuilder.DropColumn(
                name: "BalanceAfter",
                table: "CashMovements");

            migrationBuilder.DropColumn(
                name: "CashDrawerId",
                table: "CashMovements");

            migrationBuilder.DropColumn(
                name: "LastCountedAt",
                table: "CashDrawers");

            migrationBuilder.DropColumn(
                name: "LastCountedCash",
                table: "CashDrawers");

            migrationBuilder.AlterColumn<int>(
                name: "CashSessionId",
                table: "CashMovements",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true);
        }
    }
}
