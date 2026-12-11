using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Applystart.Web.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AssessmentMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_assessments_application_id",
                table: "assessments");

            migrationBuilder.AddColumn<string>(
                name: "fallback_reason",
                table: "assessments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "input_hash",
                table: "assessments",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "input_tokens",
                table: "assessments",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "model",
                table: "assessments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "output_tokens",
                table: "assessments",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_assessments_application_id_generated_at",
                table: "assessments",
                columns: new[] { "application_id", "generated_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_assessments_application_id_generated_at",
                table: "assessments");

            migrationBuilder.DropColumn(
                name: "fallback_reason",
                table: "assessments");

            migrationBuilder.DropColumn(
                name: "input_hash",
                table: "assessments");

            migrationBuilder.DropColumn(
                name: "input_tokens",
                table: "assessments");

            migrationBuilder.DropColumn(
                name: "model",
                table: "assessments");

            migrationBuilder.DropColumn(
                name: "output_tokens",
                table: "assessments");

            migrationBuilder.CreateIndex(
                name: "ix_assessments_application_id",
                table: "assessments",
                column: "application_id");
        }
    }
}
