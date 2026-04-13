using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Wisc.Mind.API.Migrations
{
    /// <inheritdoc />
    public partial class AddDescriptionSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DescriptionSource",
                table: "TableColumns",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "DescriptionSource",
                table: "DatabaseTables",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DescriptionSource",
                table: "TableColumns");

            migrationBuilder.DropColumn(
                name: "DescriptionSource",
                table: "DatabaseTables");
        }
    }
}
