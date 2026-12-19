using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TgPoster.Storage.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRepostMediaPoolAndPerChatOptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RepostSettings_Schedules_ScheduleId",
                table: "RepostSettings");

            migrationBuilder.AddColumn<Guid>(
                name: "ActiveRepostSettingsId",
                table: "TelegramBotInboxSettings",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "ScheduleId",
                table: "RepostSettings",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<TimeOnly>(
                name: "ActiveHoursEnd",
                table: "RepostSettings",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(22, 0, 0));

            migrationBuilder.AddColumn<TimeOnly>(
                name: "ActiveHoursStart",
                table: "RepostSettings",
                type: "time without time zone",
                nullable: false,
                defaultValue: new TimeOnly(9, 0, 0));

            migrationBuilder.AddColumn<bool>(
                name: "DefaultRemoveLinks",
                table: "RepostSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "DefaultRemoveSignature",
                table: "RepostSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "DefaultSourceModeOverride",
                table: "RepostSettings",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxSessionPostsPerDay",
                table: "RepostSettings",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Name",
                table: "RepostSettings",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextPoolSendAt",
                table: "RepostSettings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PoolIntervalMaxMinutes",
                table: "RepostSettings",
                type: "integer",
                nullable: false,
                defaultValue: 45);

            migrationBuilder.AddColumn<int>(
                name: "PoolIntervalMinMinutes",
                table: "RepostSettings",
                type: "integer",
                nullable: false,
                defaultValue: 15);

            migrationBuilder.AddColumn<string>(
                name: "SourceMode",
                table: "RepostSettings",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "ScheduleOnly");

            migrationBuilder.AddColumn<string>(
                name: "TimeZoneId",
                table: "RepostSettings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "UTC");

            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "RepostSettings",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE "RepostSettings" rs
                SET "UserId" = s."UserId"
                FROM "Schedules" s
                WHERE rs."ScheduleId" = s."Id";

                DELETE FROM "RepostSettings"
                WHERE "UserId" IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "UserId",
                table: "RepostSettings",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "MessageId",
                table: "RepostLog",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "RepostPromoItemId",
                table: "RepostLog",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RemoveLinks",
                table: "RepostDestinations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "RemoveSignature",
                table: "RepostDestinations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SourceModeOverride",
                table: "RepostDestinations",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RepostPromoItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RepostSettingsId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true),
                    CaptionVariants = table.Column<string[]>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Deleted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RepostPromoItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RepostPromoItems_RepostSettings_RepostSettingsId",
                        column: x => x.RepostSettingsId,
                        principalTable: "RepostSettings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RepostPromoItems_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RepostPromoItems_Users_DeletedById",
                        column: x => x.DeletedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RepostPromoItems_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RepostPromoFiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RepostPromoItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileType = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    ContentType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    FileName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    S3Key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Deleted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RepostPromoFiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RepostPromoFiles_RepostPromoItems_RepostPromoItemId",
                        column: x => x.RepostPromoItemId,
                        principalTable: "RepostPromoItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RepostPromoFiles_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RepostPromoFiles_Users_DeletedById",
                        column: x => x.DeletedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RepostPromoFiles_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RepostPromoMediaCaches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RepostPromoFileId = table.Column<Guid>(type: "uuid", nullable: false),
                    TelegramSessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    SavedMessageId = table.Column<int>(type: "integer", nullable: false),
                    Created = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Updated = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Deleted = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedById = table.Column<Guid>(type: "uuid", nullable: true),
                    DeletedById = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RepostPromoMediaCaches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RepostPromoMediaCaches_RepostPromoFiles_RepostPromoFileId",
                        column: x => x.RepostPromoFileId,
                        principalTable: "RepostPromoFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RepostPromoMediaCaches_TelegramSessions_TelegramSessionId",
                        column: x => x.TelegramSessionId,
                        principalTable: "TelegramSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RepostPromoMediaCaches_Users_CreatedById",
                        column: x => x.CreatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RepostPromoMediaCaches_Users_DeletedById",
                        column: x => x.DeletedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RepostPromoMediaCaches_Users_UpdatedById",
                        column: x => x.UpdatedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_TelegramBotInboxSettings_ActiveRepostSettingsId",
                table: "TelegramBotInboxSettings",
                column: "ActiveRepostSettingsId");

            migrationBuilder.CreateIndex(
                name: "IX_RepostSettings_UserId",
                table: "RepostSettings",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_RepostLog_RepostPromoItemId",
                table: "RepostLog",
                column: "RepostPromoItemId");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoFiles_CreatedById",
                table: "RepostPromoFiles",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoFiles_DeletedById",
                table: "RepostPromoFiles",
                column: "DeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoFiles_RepostPromoItemId",
                table: "RepostPromoFiles",
                column: "RepostPromoItemId");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoFiles_UpdatedById",
                table: "RepostPromoFiles",
                column: "UpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoItems_CreatedById",
                table: "RepostPromoItems",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoItems_DeletedById",
                table: "RepostPromoItems",
                column: "DeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoItems_RepostSettingsId",
                table: "RepostPromoItems",
                column: "RepostSettingsId");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoItems_UpdatedById",
                table: "RepostPromoItems",
                column: "UpdatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoMediaCaches_CreatedById",
                table: "RepostPromoMediaCaches",
                column: "CreatedById");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoMediaCaches_DeletedById",
                table: "RepostPromoMediaCaches",
                column: "DeletedById");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoMediaCaches_RepostPromoFileId_TelegramSessionId",
                table: "RepostPromoMediaCaches",
                columns: new[] { "RepostPromoFileId", "TelegramSessionId" },
                unique: true,
                filter: "\"Deleted\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoMediaCaches_TelegramSessionId",
                table: "RepostPromoMediaCaches",
                column: "TelegramSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_RepostPromoMediaCaches_UpdatedById",
                table: "RepostPromoMediaCaches",
                column: "UpdatedById");

            migrationBuilder.AddForeignKey(
                name: "FK_RepostLog_RepostPromoItems_RepostPromoItemId",
                table: "RepostLog",
                column: "RepostPromoItemId",
                principalTable: "RepostPromoItems",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_RepostSettings_Schedules_ScheduleId",
                table: "RepostSettings",
                column: "ScheduleId",
                principalTable: "Schedules",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_RepostSettings_Users_UserId",
                table: "RepostSettings",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_TelegramBotInboxSettings_RepostSettings_ActiveRepostSetting~",
                table: "TelegramBotInboxSettings",
                column: "ActiveRepostSettingsId",
                principalTable: "RepostSettings",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RepostLog_RepostPromoItems_RepostPromoItemId",
                table: "RepostLog");

            migrationBuilder.DropForeignKey(
                name: "FK_RepostSettings_Schedules_ScheduleId",
                table: "RepostSettings");

            migrationBuilder.DropForeignKey(
                name: "FK_RepostSettings_Users_UserId",
                table: "RepostSettings");

            migrationBuilder.DropForeignKey(
                name: "FK_TelegramBotInboxSettings_RepostSettings_ActiveRepostSetting~",
                table: "TelegramBotInboxSettings");

            migrationBuilder.DropTable(
                name: "RepostPromoMediaCaches");

            migrationBuilder.DropTable(
                name: "RepostPromoFiles");

            migrationBuilder.DropTable(
                name: "RepostPromoItems");

            migrationBuilder.DropIndex(
                name: "IX_TelegramBotInboxSettings_ActiveRepostSettingsId",
                table: "TelegramBotInboxSettings");

            migrationBuilder.DropIndex(
                name: "IX_RepostSettings_UserId",
                table: "RepostSettings");

            migrationBuilder.DropIndex(
                name: "IX_RepostLog_RepostPromoItemId",
                table: "RepostLog");

            migrationBuilder.DropColumn(
                name: "ActiveRepostSettingsId",
                table: "TelegramBotInboxSettings");

            migrationBuilder.DropColumn(
                name: "ActiveHoursEnd",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "ActiveHoursStart",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "DefaultRemoveLinks",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "DefaultRemoveSignature",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "DefaultSourceModeOverride",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "MaxSessionPostsPerDay",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "Name",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "NextPoolSendAt",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "PoolIntervalMaxMinutes",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "PoolIntervalMinMinutes",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "SourceMode",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "TimeZoneId",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "RepostPromoItemId",
                table: "RepostLog");

            migrationBuilder.DropColumn(
                name: "RemoveLinks",
                table: "RepostDestinations");

            migrationBuilder.DropColumn(
                name: "RemoveSignature",
                table: "RepostDestinations");

            migrationBuilder.DropColumn(
                name: "SourceModeOverride",
                table: "RepostDestinations");

            migrationBuilder.AlterColumn<Guid>(
                name: "ScheduleId",
                table: "RepostSettings",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "MessageId",
                table: "RepostLog",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_RepostSettings_Schedules_ScheduleId",
                table: "RepostSettings",
                column: "ScheduleId",
                principalTable: "Schedules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
