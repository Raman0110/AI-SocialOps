using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocialOps.Api.Shared.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSupportTicketAssignee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssignedToUserId",
                table: "support_tickets",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_support_tickets_AssignedToUserId",
                table: "support_tickets",
                column: "AssignedToUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_support_tickets_users_AssignedToUserId",
                table: "support_tickets",
                column: "AssignedToUserId",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_support_tickets_users_AssignedToUserId",
                table: "support_tickets");

            migrationBuilder.DropIndex(
                name: "IX_support_tickets_AssignedToUserId",
                table: "support_tickets");

            migrationBuilder.DropColumn(
                name: "AssignedToUserId",
                table: "support_tickets");
        }
    }
}
