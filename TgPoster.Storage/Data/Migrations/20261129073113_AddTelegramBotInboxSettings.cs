using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TgPoster.Storage.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramBotInboxSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TelegramBotInboxSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TelegramBotId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActiveScheduleId = table.Column<Guid>(type: "uuid", nullable: true),
                    RemoveText = table.Column<bool>(type: "boolean", nullable: false),
                    RemoveLinks = table.Column<bool>(type: "boolean", nullable: false),
                    RemoveMentions = table.Column<bool>(type: "boolean", nullable: false),
                    RemoveHashtags = table.Column<bool>(type: "boolean", nullable: false),
                    RemoveMedia = table.Column<bool>(type: "boolean", nullable: false),
                    StripFormatting = table.Column<bool>(type: "boolean", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Deleted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TelegramBotInboxSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TelegramBotInboxSettings_Schedules_ActiveScheduleId",
                        column: x => x.ActiveScheduleId,
                        principalTable: "Schedules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_TelegramBotInboxSettings_TelegramBots_TelegramBotId",
                        column: x => x.TelegramBotId,
                        principalTable: "TelegramBots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TelegramBotInboxSettings_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TelegramBotInboxSettings_Users_DeletedById",
                        column: x => x.DeletedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TelegramBotInboxSettings_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotInboxSettings_ActiveScheduleId",
                table: "TelegramBotInboxSettings",
                column: "ActiveScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotInboxSettings_CreatedById",
                table: "TelegramBotInboxSettings",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotInboxSettings_DeletedById",
                table: "TelegramBotInboxSettings",
                column: "DeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotInboxSettings_TelegramBotId",
                table: "TelegramBotInboxSettings",
                column: "TelegramBotId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotInboxSettings_UpdatedById",
                table: "TelegramBotInboxSettings",
                column: "UpdatedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TelegramBotInboxSettings");
        }
    }
}
