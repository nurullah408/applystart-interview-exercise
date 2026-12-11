using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Applystart.Web.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProgramStudyQaLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "source_url",
                table: "programs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "study_qa_id",
                table: "programs",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "synced_at",
                table: "programs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_programs_study_qa_id",
                table: "programs",
                column: "study_qa_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_programs_study_qa_id",
                table: "programs");

            migrationBuilder.DropColumn(
                name: "source_url",
                table: "programs");

            migrationBuilder.DropColumn(
                name: "study_qa_id",
                table: "programs");

            migrationBuilder.DropColumn(
                name: "synced_at",
                table: "programs");
        }
    }
}
