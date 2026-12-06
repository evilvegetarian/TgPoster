using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TgPoster.Storage.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddClassifierBalanceAlertsAndState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BalanceAlertBotId",
                table: "ClassifierSettings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "BalanceAlertThresholdUsd",
                table: "ClassifierSettings",
                type: "numeric(12,4)",
                precision: 12,
                scale: 4,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ClassifierBalanceStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CheckedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Label = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    LimitUsd = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: true),
                    LimitRemainingUsd = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: true),
                    LimitReset = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UsageUsd = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: true),
                    UsageDailyUsd = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: true),
                    UsageWeeklyUsd = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: true),
                    UsageMonthlyUsd = table.Column<decimal>(type: "numeric(12,6)", precision: 12, scale: 6, nullable: true),
                    IsDisabled = table.Column<bool>(type: "boolean", nullable: false),
                    IsFreeTier = table.Column<bool>(type: "boolean", nullable: false),
                    LastError = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Deleted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassifierBalanceStates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClassifierBalanceStates_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ClassifierBalanceStates_Users_DeletedById",
                        column: x => x.DeletedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ClassifierBalanceStates_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClassifierSettings_BalanceAlertBotId",
                table: "ClassifierSettings",
                column: "BalanceAlertBotId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassifierBalanceStates_CreatedById",
                table: "ClassifierBalanceStates",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_ClassifierBalanceStates_DeletedById",
                table: "ClassifierBalanceStates",
                column: "DeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_ClassifierBalanceStates_UpdatedById",
                table: "ClassifierBalanceStates",
                column: "UpdatedById");

            migrationBuilder.AddForeignKey(
                name: "FK_ClassifierSettings_TelegramBots_BalanceAlertBotId",
                table: "ClassifierSettings",
                column: "BalanceAlertBotId",
                principalTable: "TelegramBots",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ClassifierSettings_TelegramBots_BalanceAlertBotId",
                table: "ClassifierSettings");

            migrationBuilder.DropTable(
                name: "ClassifierBalanceStates");

            migrationBuilder.DropIndex(
                name: "IX_ClassifierSettings_BalanceAlertBotId",
                table: "ClassifierSettings");

            migrationBuilder.DropColumn(
                name: "BalanceAlertBotId",
                table: "ClassifierSettings");

            migrationBuilder.DropColumn(
                name: "BalanceAlertThresholdUsd",
                table: "ClassifierSettings");
        }
    }
}
