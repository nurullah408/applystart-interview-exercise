using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Applystart.Web.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AliasPerProgramAndRunCounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_program_aliases_alias",
                table: "program_aliases");

            migrationBuilder.DropIndex(
                name: "ix_program_aliases_program_id",
                table: "program_aliases");

            migrationBuilder.AddColumn<int>(
                name: "unchanged",
                table: "import_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "updated",
                table: "import_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ix_program_aliases_program_id_alias",
                table: "program_aliases",
                columns: new[] { "program_id", "alias" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_program_aliases_program_id_alias",
                table: "program_aliases");

            migrationBuilder.DropColumn(
                name: "unchanged",
                table: "import_runs");

            migrationBuilder.DropColumn(
                name: "updated",
                table: "import_runs");

            migrationBuilder.CreateIndex(
                name: "ix_program_aliases_alias",
                table: "program_aliases",
                column: "alias",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_program_aliases_program_id",
                table: "program_aliases",
                column: "program_id");
        }
    }
}
