using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ai_companion2.Migrations
{
    /// <inheritdoc />
    public partial class AddTwoLayerManagedMemory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "UseCompanionMemory",
                table: "Conversations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AllowCompanionMemory",
                table: "ConversationMessages",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "MemoryStateVersion",
                table: "Companions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "ManagedMemories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CompanionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ScopeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Text = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false),
                    IsSuppressed = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSourceAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastSourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagedMemories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ManagedMemoryJobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    CompanionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SourceMessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    MemoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TargetVersion = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    LockedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LockedUntil = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagedMemoryJobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ManagedMemoryJobs_ConversationMessages_SourceMessageId",
                        column: x => x.SourceMessageId,
                        principalTable: "ConversationMessages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MemoryRevisions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemoryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Text = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    IsValid = table.Column<bool>(type: "bit", nullable: false),
                    IsManual = table.Column<bool>(type: "bit", nullable: false),
                    SourceCreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SourceMessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemoryRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MemoryRevisions_ManagedMemories_MemoryId",
                        column: x => x.MemoryId,
                        principalTable: "ManagedMemories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MemorySources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RevisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MessageId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConversationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MemorySources", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MemorySources_MemoryRevisions_RevisionId",
                        column: x => x.RevisionId,
                        principalTable: "MemoryRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ManagedMemories_CompanionId_Scope_ScopeId_Key",
                table: "ManagedMemories",
                columns: new[] { "CompanionId", "Scope", "ScopeId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ManagedMemoryJobs_MemoryId_TargetVersion",
                table: "ManagedMemoryJobs",
                columns: new[] { "MemoryId", "TargetVersion" },
                unique: true,
                filter: "[MemoryId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ManagedMemoryJobs_NextAttemptAt_Id",
                table: "ManagedMemoryJobs",
                columns: new[] { "NextAttemptAt", "Id" },
                filter: "[CompletedAt] IS NULL AND [FailedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ManagedMemoryJobs_SourceMessageId",
                table: "ManagedMemoryJobs",
                column: "SourceMessageId",
                unique: true,
                filter: "[SourceMessageId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_MemoryRevisions_MemoryId_Version",
                table: "MemoryRevisions",
                columns: new[] { "MemoryId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_MemorySources_ConversationId",
                table: "MemorySources",
                column: "ConversationId");

            migrationBuilder.CreateIndex(
                name: "IX_MemorySources_RevisionId_MessageId",
                table: "MemorySources",
                columns: new[] { "RevisionId", "MessageId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ManagedMemoryJobs");

            migrationBuilder.DropTable(
                name: "MemorySources");

            migrationBuilder.DropTable(
                name: "MemoryRevisions");

            migrationBuilder.DropTable(
                name: "ManagedMemories");

            migrationBuilder.DropColumn(
                name: "UseCompanionMemory",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "AllowCompanionMemory",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "MemoryStateVersion",
                table: "Companions");
        }
    }
}
