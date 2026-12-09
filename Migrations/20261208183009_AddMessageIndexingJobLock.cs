using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ai_companion2.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageIndexingJobLock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LockedBy",
                table: "MessageIndexingJobs",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LockedUntil",
                table: "MessageIndexingJobs",
                type: "datetime2",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LockedBy",
                table: "MessageIndexingJobs");

            migrationBuilder.DropColumn(
                name: "LockedUntil",
                table: "MessageIndexingJobs");
        }
    }
}
