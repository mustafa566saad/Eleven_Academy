using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Eleven.Infrastructure.migrations
{
    /// <inheritdoc />
    public partial class AddReportingIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Payments_Status_ReceivedAt",
                table: "Payments",
                columns: new[] { "Status", "ReceivedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_EnrolledAt",
                table: "Enrollments",
                column: "EnrolledAt");

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_Status",
                table: "Enrollments",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_Cohorts_Status",
                table: "Cohorts",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payments_Status_ReceivedAt",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Enrollments_EnrolledAt",
                table: "Enrollments");

            migrationBuilder.DropIndex(
                name: "IX_Enrollments_Status",
                table: "Enrollments");

            migrationBuilder.DropIndex(
                name: "IX_Cohorts_Status",
                table: "Cohorts");
        }
    }
}
