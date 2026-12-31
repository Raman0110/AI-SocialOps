using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocialOps.Api.Shared.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageDeliveryRetries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DeliveryAttempts",
                table: "messages",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastDeliveryAttemptAt",
                table: "messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextDeliveryAttemptAt",
                table: "messages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_messages_NextDeliveryAttemptAt",
                table: "messages",
                column: "NextDeliveryAttemptAt",
                filter: "\"DeliveryStatus\" = 'Pending'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_messages_NextDeliveryAttemptAt",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "DeliveryAttempts",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "LastDeliveryAttemptAt",
                table: "messages");

            migrationBuilder.DropColumn(
                name: "NextDeliveryAttemptAt",
                table: "messages");
        }
    }
}
