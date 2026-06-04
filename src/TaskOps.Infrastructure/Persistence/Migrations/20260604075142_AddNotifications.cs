using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskOps.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IssueWatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    IssueId = table.Column<Guid>(type: "uuid", nullable: false),
                    WatcherMemberId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IssueWatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IssueWatches_Issues_IssueId_OrganizationId",
                        columns: x => new { x.IssueId, x.OrganizationId },
                        principalTable: "Issues",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_IssueWatches_OrganizationMembers_WatcherMemberId_Organizati~",
                        columns: x => new { x.WatcherMemberId, x.OrganizationId },
                        principalTable: "OrganizationMembers",
                        principalColumns: new[] { "Id", "OrganizationId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipientUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    IssueId = table.Column<Guid>(type: "uuid", nullable: true),
                    Type = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Body = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Notifications_Issues_IssueId_OrganizationId",
                        columns: x => new { x.IssueId, x.OrganizationId },
                        principalTable: "Issues",
                        principalColumns: new[] { "Id", "OrganizationId" });
                    table.ForeignKey(
                        name: "FK_Notifications_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Notifications_Projects_ProjectId_OrganizationId",
                        columns: x => new { x.ProjectId, x.OrganizationId },
                        principalTable: "Projects",
                        principalColumns: new[] { "Id", "OrganizationId" });
                    table.ForeignKey(
                        name: "FK_Notifications_Users_RecipientUserId",
                        column: x => x.RecipientUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IssueWatches_IssueId_OrganizationId",
                table: "IssueWatches",
                columns: new[] { "IssueId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_IssueWatches_OrganizationId_IssueId_WatcherMemberId",
                table: "IssueWatches",
                columns: new[] { "OrganizationId", "IssueId", "WatcherMemberId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IssueWatches_WatcherMemberId",
                table: "IssueWatches",
                column: "WatcherMemberId");

            migrationBuilder.CreateIndex(
                name: "IX_IssueWatches_WatcherMemberId_OrganizationId",
                table: "IssueWatches",
                columns: new[] { "WatcherMemberId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_IssueId_OrganizationId",
                table: "Notifications",
                columns: new[] { "IssueId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_OrganizationId_CreatedAt",
                table: "Notifications",
                columns: new[] { "OrganizationId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_ProjectId_OrganizationId",
                table: "Notifications",
                columns: new[] { "ProjectId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_RecipientUserId_ReadAt_CreatedAt",
                table: "Notifications",
                columns: new[] { "RecipientUserId", "ReadAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_RecipientUserId_Type_SourceId",
                table: "Notifications",
                columns: new[] { "RecipientUserId", "Type", "SourceId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IssueWatches");

            migrationBuilder.DropTable(
                name: "Notifications");
        }
    }
}
