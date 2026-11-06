using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ai_companion2.Migrations
{
    /// <inheritdoc />
    public partial class LinkConversationsToCompanions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CompanionId",
                table: "Conversations",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_CompanionId",
                table: "Conversations",
                column: "CompanionId");

            migrationBuilder.AddForeignKey(
                name: "FK_Conversations_Companions_CompanionId",
                table: "Conversations",
                column: "CompanionId",
                principalTable: "Companions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Conversations_Companions_CompanionId",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_CompanionId",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "CompanionId",
                table: "Conversations");
        }
    }
}
