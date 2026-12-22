using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TgPoster.Storage.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageAutoTranslation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TranslationLanguage",
                table: "Schedules",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TranslationSeparator",
                table: "Schedules",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "────────────");

            migrationBuilder.AddColumn<string>(
                name: "TranslatedText",
                table: "Messages",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TranslationLanguage",
                table: "Messages",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TranslationSeparator",
                table: "Messages",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TranslationStatus",
                table: "Messages",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TranslationLanguage",
                table: "Schedules");

            migrationBuilder.DropColumn(
                name: "TranslationSeparator",
                table: "Schedules");

            migrationBuilder.DropColumn(
                name: "TranslatedText",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "TranslationLanguage",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "TranslationSeparator",
                table: "Messages");

            migrationBuilder.DropColumn(
                name: "TranslationStatus",
                table: "Messages");
        }
    }
}
