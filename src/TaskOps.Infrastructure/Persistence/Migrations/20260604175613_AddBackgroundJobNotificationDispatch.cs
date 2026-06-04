using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskOps.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBackgroundJobNotificationDispatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EmailDispatchedAt",
                table: "Notifications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_EmailDispatchedAt_CreatedAt",
                table: "Notifications",
                columns: new[] { "EmailDispatchedAt", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Notifications_EmailDispatchedAt_CreatedAt",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "EmailDispatchedAt",
                table: "Notifications");
        }
    }
}
