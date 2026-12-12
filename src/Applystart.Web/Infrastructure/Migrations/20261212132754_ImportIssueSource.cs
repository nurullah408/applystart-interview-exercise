using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Applystart.Web.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ImportIssueSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "import_issues",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "source",
                table: "import_issues");
        }
    }
}
