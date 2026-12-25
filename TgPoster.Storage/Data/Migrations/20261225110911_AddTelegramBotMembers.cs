using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TgPoster.Storage.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTelegramBotMembers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_TelegramBotInboxSettings_TelegramBotId",
                table: "TelegramBotInboxSettings");

            migrationBuilder.AddColumn<string>(
                name: "Username",
                table: "TelegramBots",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE \"TelegramBots\" SET \"Username\" = LTRIM(\"Name\", '@') WHERE \"Name\" ~ '^@?[A-Za-z0-9_]{5,32}$';");

            migrationBuilder.AddColumn<long>(
                name: "ChatId",
                table: "TelegramBotInboxSettings",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.Sql(
                "UPDATE \"TelegramBotInboxSettings\" s SET \"ChatId\" = b.\"ChatId\" FROM \"TelegramBots\" b WHERE b.\"Id\" = s.\"TelegramBotId\";");

            migrationBuilder.CreateTable(
                name: "TelegramBotMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TelegramBotId = table.Column<Guid>(type: "uuid", nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ChatId = table.Column<long>(type: "bigint", nullable: true),
                    TelegramUsername = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TelegramFirstName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    InviteToken = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    InviteExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ActivatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    RepostPoolAccess = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Deleted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TelegramBotMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TelegramBotMembers_TelegramBots_TelegramBotId",
                        column: x => x.TelegramBotId,
                        principalTable: "TelegramBots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TelegramBotMembers_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TelegramBotMembers_Users_DeletedById",
                        column: x => x.DeletedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TelegramBotMembers_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TelegramBotMemberSchedules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TelegramBotMemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScheduleId = table.Column<Guid>(type: "uuid", nullable: false),
                    CanAddPosts = table.Column<bool>(type: "boolean", nullable: false),
                    RequireModeration = table.Column<bool>(type: "boolean", nullable: false),
                    CanEditPostContent = table.Column<bool>(type: "boolean", nullable: false),
                    CanEditPostTime = table.Column<bool>(type: "boolean", nullable: false),
                    CanDeletePosts = table.Column<bool>(type: "boolean", nullable: false),
                    CanApprovePosts = table.Column<bool>(type: "boolean", nullable: false),
                    CanPublishNow = table.Column<bool>(type: "boolean", nullable: false),
                    CanManageScheduleGrid = table.Column<bool>(type: "boolean", nullable: false),
                    CanManageChannelSettings = table.Column<bool>(type: "boolean", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Deleted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TelegramBotMemberSchedules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TelegramBotMemberSchedules_Schedules_ScheduleId",
                        column: x => x.ScheduleId,
                        principalTable: "Schedules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TelegramBotMemberSchedules_TelegramBotMembers_TelegramBotMe~",
                        column: x => x.TelegramBotMemberId,
                        principalTable: "TelegramBotMembers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TelegramBotMemberSchedules_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TelegramBotMemberSchedules_Users_DeletedById",
                        column: x => x.DeletedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TelegramBotMemberSchedules_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotInboxSettings_TelegramBotId_ChatId",
                table: "TelegramBotInboxSettings",
                columns: new[] { "TelegramBotId", "ChatId" },
                unique: true,
                filter: "\"Deleted\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotMembers_CreatedById",
                table: "TelegramBotMembers",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotMembers_DeletedById",
                table: "TelegramBotMembers",
                column: "DeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotMembers_InviteToken",
                table: "TelegramBotMembers",
                column: "InviteToken",
                unique: true,
                filter: "\"Deleted\" IS NULL AND \"InviteToken\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotMembers_TelegramBotId_ChatId",
                table: "TelegramBotMembers",
                columns: new[] { "TelegramBotId", "ChatId" },
                unique: true,
                filter: "\"Deleted\" IS NULL AND \"ChatId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotMembers_UpdatedById",
                table: "TelegramBotMembers",
                column: "UpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotMemberSchedules_CreatedById",
                table: "TelegramBotMemberSchedules",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotMemberSchedules_DeletedById",
                table: "TelegramBotMemberSchedules",
                column: "DeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotMemberSchedules_ScheduleId",
                table: "TelegramBotMemberSchedules",
                column: "ScheduleId");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotMemberSchedules_TelegramBotMemberId_ScheduleId",
                table: "TelegramBotMemberSchedules",
                columns: new[] { "TelegramBotMemberId", "ScheduleId" },
                unique: true,
                filter: "\"Deleted\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotMemberSchedules_UpdatedById",
                table: "TelegramBotMemberSchedules",
                column: "UpdatedById");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TelegramBotMemberSchedules");

            migrationBuilder.DropTable(
                name: "TelegramBotMembers");

            migrationBuilder.DropIndex(
                name: "IX_TelegramBotInboxSettings_TelegramBotId_ChatId",
                table: "TelegramBotInboxSettings");

            migrationBuilder.DropColumn(
                name: "Username",
                table: "TelegramBots");

            migrationBuilder.DropColumn(
                name: "ChatId",
                table: "TelegramBotInboxSettings");

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotInboxSettings_TelegramBotId",
                table: "TelegramBotInboxSettings",
                column: "TelegramBotId",
                unique: true);
        }
    }
}
