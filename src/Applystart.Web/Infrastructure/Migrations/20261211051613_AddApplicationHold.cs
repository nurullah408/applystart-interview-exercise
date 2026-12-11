using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Applystart.Web.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddApplicationHold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "hold_reason",
                table: "student_applications",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "hold_set_at",
                table: "student_applications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "hold_set_by",
                table: "student_applications",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "on_hold",
                table: "student_applications",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "hold_reason",
                table: "student_applications");

            migrationBuilder.DropColumn(
                name: "hold_set_at",
                table: "student_applications");

            migrationBuilder.DropColumn(
                name: "hold_set_by",
                table: "student_applications");

            migrationBuilder.DropColumn(
                name: "on_hold",
                table: "student_applications");
        }
    }
}
