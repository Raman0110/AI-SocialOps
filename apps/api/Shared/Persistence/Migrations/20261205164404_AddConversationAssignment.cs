using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SocialOps.Api.Shared.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddConversationAssignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssignedToUserId",
                table: "conversations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_conversations_AssignedToUserId",
                table: "conversations",
                column: "AssignedToUserId");

            migrationBuilder.CreateIndex(
                name: "IX_conversations_OrganizationId_AssignedToUserId_LastMessageAt",
                table: "conversations",
                columns: new[] { "OrganizationId", "AssignedToUserId", "LastMessageAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_conversations_users_AssignedToUserId",
                table: "conversations",
                column: "AssignedToUserId",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_conversations_users_AssignedToUserId",
                table: "conversations");

            migrationBuilder.DropIndex(
                name: "IX_conversations_AssignedToUserId",
                table: "conversations");

            migrationBuilder.DropIndex(
                name: "IX_conversations_OrganizationId_AssignedToUserId_LastMessageAt",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "AssignedToUserId",
                table: "conversations");
        }
    }
}
