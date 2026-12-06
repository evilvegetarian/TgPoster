using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TgPoster.Storage.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRepostForwardOptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DefaultDropAuthor",
                table: "RepostSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "DefaultDropMediaCaptions",
                table: "RepostSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "DropAuthor",
                table: "RepostDestinations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "DropMediaCaptions",
                table: "RepostDestinations",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DefaultDropAuthor",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "DefaultDropMediaCaptions",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "DropAuthor",
                table: "RepostDestinations");

            migrationBuilder.DropColumn(
                name: "DropMediaCaptions",
                table: "RepostDestinations");
        }
    }
}
