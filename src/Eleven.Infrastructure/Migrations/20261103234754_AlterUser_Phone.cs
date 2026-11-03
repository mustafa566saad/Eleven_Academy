using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Eleven.Infrastructure.migrations
{
    /// <inheritdoc />
    public partial class AlterUser_Phone : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GuardianName",
                table: "Users");

            migrationBuilder.RenameColumn(
                name: "GuardianPhone",
                table: "Users",
                newName: "Phone");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Phone",
                table: "Users",
                newName: "GuardianPhone");

            migrationBuilder.AddColumn<string>(
                name: "GuardianName",
                table: "Users",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }
    }
}
