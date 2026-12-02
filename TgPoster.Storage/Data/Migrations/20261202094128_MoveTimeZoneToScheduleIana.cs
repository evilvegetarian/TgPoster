using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TgPoster.Storage.Data.Migrations
{
    /// <inheritdoc />
    public partial class MoveTimeZoneToScheduleIana : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TimeZoneId",
                table: "Schedules",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "UTC");

            migrationBuilder.Sql("""
                UPDATE "Schedules" AS s
                SET "TimeZoneId" = CASE bis."TimeZoneOffsetMinutes"
                    WHEN 120 THEN 'Europe/Kaliningrad'
                    WHEN 180 THEN 'Europe/Moscow'
                    WHEN 240 THEN 'Europe/Samara'
                    WHEN 300 THEN 'Asia/Yekaterinburg'
                    WHEN 330 THEN 'Asia/Kolkata'
                    WHEN 360 THEN 'Asia/Omsk'
                    WHEN 420 THEN 'Asia/Krasnoyarsk'
                    WHEN 480 THEN 'Asia/Irkutsk'
                    WHEN 540 THEN 'Asia/Yakutsk'
                    WHEN 600 THEN 'Asia/Vladivostok'
                    WHEN 660 THEN 'Asia/Magadan'
                    WHEN 720 THEN 'Asia/Kamchatka'
                    WHEN -300 THEN 'America/New_York'
                    ELSE 'UTC'
                END
                FROM "TelegramBotInboxSettings" AS bis
                WHERE s."TelegramBotId" = bis."TelegramBotId"
                  AND bis."TimeZoneOffsetMinutes" <> 0;
                """);

            migrationBuilder.DropColumn(
                name: "TimeZoneOffsetMinutes",
                table: "TelegramBotInboxSettings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TimeZoneId",
                table: "Schedules");

            migrationBuilder.AddColumn<int>(
                name: "TimeZoneOffsetMinutes",
                table: "TelegramBotInboxSettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }
    }
}
