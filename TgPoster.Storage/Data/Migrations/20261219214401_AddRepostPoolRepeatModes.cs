using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TgPoster.Storage.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRepostPoolRepeatModes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "PoolRepeatCooldownDays",
                table: "RepostSettings",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<string>(
                name: "PoolRepeatMode",
                table: "RepostSettings",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "CycleLeastRecent");

            migrationBuilder.AddColumn<DateTime>(
                name: "HistoryResetAt",
                table: "RepostPromoItems",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsExhausted",
                table: "RepostPromoItems",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PoolRepeatCooldownDays",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "PoolRepeatMode",
                table: "RepostSettings");

            migrationBuilder.DropColumn(
                name: "HistoryResetAt",
                table: "RepostPromoItems");

            migrationBuilder.DropColumn(
                name: "IsExhausted",
                table: "RepostPromoItems");
        }
    }
}
