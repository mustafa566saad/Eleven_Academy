using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Eleven.Infrastructure.migrations
{
    /// <inheritdoc />
    public partial class AddAdmissionsAndPromotions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DiscountRedemptions_EnrollmentId_DiscountId",
                table: "DiscountRedemptions");

            migrationBuilder.AlterColumn<Guid>(
                name: "PlanId",
                table: "Enrollments",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<Guid>(
                name: "BillingEnrollmentId",
                table: "Enrollments",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MaxDiscountAmount",
                table: "Discounts",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Discounts",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AlterColumn<Guid>(
                name: "EnrollmentId",
                table: "DiscountRedemptions",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "AppliedAt",
                table: "DiscountRedemptions",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "DiscountRedemptions",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReleasedAt",
                table: "DiscountRedemptions",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RequestId",
                table: "DiscountRedemptions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReservedUntil",
                table: "DiscountRedemptions",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Savings",
                table: "DiscountRedemptions",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Status",
                table: "DiscountRedemptions",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsTrial",
                table: "Cohorts",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "NormalizedCode",
                table: "Discounts",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true,
                computedColumnSql: "UPPER(LTRIM(RTRIM([Code])))",
                stored: true);

            migrationBuilder.CreateTable(
                name: "AdmissionEmail",
                columns: table => new
                {
                    NotificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RetryAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdmissionEmail", x => x.NotificationId);
                    table.ForeignKey(
                        name: "FK_AdmissionEmail_Notifications_NotificationId",
                        column: x => x.NotificationId,
                        principalTable: "Notifications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AdmissionOperation",
                columns: table => new
                {
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Hash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Response = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdmissionOperation", x => new { x.ActorId, x.Key });
                    table.ForeignKey(
                        name: "FK_AdmissionOperation_Users_ActorId",
                        column: x => x.ActorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiscountStudent",
                columns: table => new
                {
                    DiscountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountStudent", x => new { x.DiscountId, x.StudentId });
                    table.ForeignKey(
                        name: "FK_DiscountStudent_Discounts_DiscountId",
                        column: x => x.DiscountId,
                        principalTable: "Discounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DiscountStudent_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DiscountTarget",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DiscountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CohortId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PackageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountTarget", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiscountTarget_Cohorts_CohortId",
                        column: x => x.CohortId,
                        principalTable: "Cohorts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountTarget_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountTarget_Discounts_DiscountId",
                        column: x => x.DiscountId,
                        principalTable: "Discounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DiscountTarget_Packages_PackageId",
                        column: x => x.PackageId,
                        principalTable: "Packages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountTarget_PricingPlans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "PricingPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EnrollmentRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "10001, 1"),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CohortId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CourseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PackageId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    StudentNotes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AdminNotes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClientRequestId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PayloadHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    QuoteJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    NeedsConfirmation = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    WaitlistedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ApprovedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Deadline = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CancelledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReminderSent = table.Column<bool>(type: "bit", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnrollmentRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EnrollmentRequests_Cohorts_CohortId",
                        column: x => x.CohortId,
                        principalTable: "Cohorts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EnrollmentRequests_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EnrollmentRequests_Packages_PackageId",
                        column: x => x.PackageId,
                        principalTable: "Packages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EnrollmentRequests_PricingPlans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "PricingPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EnrollmentRequests_Users_ReviewerId",
                        column: x => x.ReviewerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EnrollmentRequests_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequestEvent",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Previous = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Actor = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Sequence = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestEvent", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequestEvent_EnrollmentRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "EnrollmentRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestEvent_Users_Actor",
                        column: x => x.Actor,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequestReceipt",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClientRequestId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReceivedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReturnDue = table.Column<bool>(type: "bit", nullable: false),
                    ReturnedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReturnedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestReceipt", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RequestReceipt_EnrollmentRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "EnrollmentRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestReceipt_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestReceipt_Users_ReceivedBy",
                        column: x => x.ReceivedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestReceipt_Users_ReturnedBy",
                        column: x => x.ReturnedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RequestSeats",
                columns: table => new
                {
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CohortId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StudentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Open = table.Column<bool>(type: "bit", nullable: false),
                    EnrollmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RequestSeats", x => new { x.RequestId, x.CohortId });
                    table.ForeignKey(
                        name: "FK_RequestSeats_Cohorts_CohortId",
                        column: x => x.CohortId,
                        principalTable: "Cohorts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestSeats_EnrollmentRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "EnrollmentRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestSeats_Enrollments_EnrollmentId",
                        column: x => x.EnrollmentId,
                        principalTable: "Enrollments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RequestSeats_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Enrollments_BillingEnrollmentId",
                table: "Enrollments",
                column: "BillingEnrollmentId");

            migrationBuilder.CreateIndex(
                name: "IX_Discounts_CreatedAt",
                table: "Discounts",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Discounts_NormalizedCode",
                table: "Discounts",
                column: "NormalizedCode",
                unique: true,
                filter: "[IsDeleted] = 0 AND [Code] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Discounts_Scope_Type",
                table: "Discounts",
                columns: new[] { "Scope", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountRedemptions_Code",
                table: "DiscountRedemptions",
                column: "Code");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountRedemptions_DiscountId_Status_ReservedUntil",
                table: "DiscountRedemptions",
                columns: new[] { "DiscountId", "Status", "ReservedUntil" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountRedemptions_EnrollmentId_DiscountId",
                table: "DiscountRedemptions",
                columns: new[] { "EnrollmentId", "DiscountId" },
                unique: true,
                filter: "[EnrollmentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountRedemptions_RedeemedAt",
                table: "DiscountRedemptions",
                column: "RedeemedAt");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountRedemptions_RequestId_DiscountId",
                table: "DiscountRedemptions",
                columns: new[] { "RequestId", "DiscountId" },
                unique: true,
                filter: "[RequestId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AdmissionEmail_SentAt_RetryAt",
                table: "AdmissionEmail",
                columns: new[] { "SentAt", "RetryAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountStudent_StudentId",
                table: "DiscountStudent",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountTarget_CohortId",
                table: "DiscountTarget",
                column: "CohortId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountTarget_CourseId",
                table: "DiscountTarget",
                column: "CourseId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountTarget_DiscountId",
                table: "DiscountTarget",
                column: "DiscountId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountTarget_PackageId",
                table: "DiscountTarget",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountTarget_PlanId",
                table: "DiscountTarget",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentRequests_CohortId",
                table: "EnrollmentRequests",
                column: "CohortId");

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentRequests_CourseId",
                table: "EnrollmentRequests",
                column: "CourseId");

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentRequests_CreatedAt",
                table: "EnrollmentRequests",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentRequests_Number",
                table: "EnrollmentRequests",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentRequests_PackageId",
                table: "EnrollmentRequests",
                column: "PackageId");

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentRequests_PlanId",
                table: "EnrollmentRequests",
                column: "PlanId");

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentRequests_ReviewerId",
                table: "EnrollmentRequests",
                column: "ReviewerId");

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentRequests_Status_Deadline",
                table: "EnrollmentRequests",
                columns: new[] { "Status", "Deadline" });

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentRequests_StudentId_ClientRequestId",
                table: "EnrollmentRequests",
                columns: new[] { "StudentId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EnrollmentRequests_WaitlistedAt_Number",
                table: "EnrollmentRequests",
                columns: new[] { "WaitlistedAt", "Number" });

            migrationBuilder.CreateIndex(
                name: "IX_RequestEvent_Actor",
                table: "RequestEvent",
                column: "Actor");

            migrationBuilder.CreateIndex(
                name: "IX_RequestEvent_RequestId",
                table: "RequestEvent",
                column: "RequestId");

            migrationBuilder.CreateIndex(
                name: "IX_RequestReceipt_PaymentId",
                table: "RequestReceipt",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "IX_RequestReceipt_ReceivedBy",
                table: "RequestReceipt",
                column: "ReceivedBy");

            migrationBuilder.CreateIndex(
                name: "IX_RequestReceipt_RequestId_ClientRequestId",
                table: "RequestReceipt",
                columns: new[] { "RequestId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RequestReceipt_ReturnedBy",
                table: "RequestReceipt",
                column: "ReturnedBy");

            migrationBuilder.CreateIndex(
                name: "IX_RequestSeats_CohortId",
                table: "RequestSeats",
                column: "CohortId");

            migrationBuilder.CreateIndex(
                name: "IX_RequestSeats_EnrollmentId",
                table: "RequestSeats",
                column: "EnrollmentId");

            migrationBuilder.CreateIndex(
                name: "IX_RequestSeats_StudentId_CohortId",
                table: "RequestSeats",
                columns: new[] { "StudentId", "CohortId" },
                unique: true,
                filter: "[Open] = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_DiscountRedemptions_EnrollmentRequests_RequestId",
                table: "DiscountRedemptions",
                column: "RequestId",
                principalTable: "EnrollmentRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Enrollments_Enrollments_BillingEnrollmentId",
                table: "Enrollments",
                column: "BillingEnrollmentId",
                principalTable: "Enrollments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DiscountRedemptions_EnrollmentRequests_RequestId",
                table: "DiscountRedemptions");

            migrationBuilder.DropForeignKey(
                name: "FK_Enrollments_Enrollments_BillingEnrollmentId",
                table: "Enrollments");

            migrationBuilder.DropTable(
                name: "AdmissionEmail");

            migrationBuilder.DropTable(
                name: "AdmissionOperation");

            migrationBuilder.DropTable(
                name: "DiscountStudent");

            migrationBuilder.DropTable(
                name: "DiscountTarget");

            migrationBuilder.DropTable(
                name: "RequestEvent");

            migrationBuilder.DropTable(
                name: "RequestReceipt");

            migrationBuilder.DropTable(
                name: "RequestSeats");

            migrationBuilder.DropTable(
                name: "EnrollmentRequests");

            migrationBuilder.DropIndex(
                name: "IX_Enrollments_BillingEnrollmentId",
                table: "Enrollments");

            migrationBuilder.DropIndex(
                name: "IX_Discounts_CreatedAt",
                table: "Discounts");

            migrationBuilder.DropIndex(
                name: "IX_Discounts_NormalizedCode",
                table: "Discounts");

            migrationBuilder.DropIndex(
                name: "IX_Discounts_Scope_Type",
                table: "Discounts");

            migrationBuilder.DropIndex(
                name: "IX_DiscountRedemptions_Code",
                table: "DiscountRedemptions");

            migrationBuilder.DropIndex(
                name: "IX_DiscountRedemptions_DiscountId_Status_ReservedUntil",
                table: "DiscountRedemptions");

            migrationBuilder.DropIndex(
                name: "IX_DiscountRedemptions_EnrollmentId_DiscountId",
                table: "DiscountRedemptions");

            migrationBuilder.DropIndex(
                name: "IX_DiscountRedemptions_RedeemedAt",
                table: "DiscountRedemptions");

            migrationBuilder.DropIndex(
                name: "IX_DiscountRedemptions_RequestId_DiscountId",
                table: "DiscountRedemptions");

            migrationBuilder.DropColumn(
                name: "NormalizedCode",
                table: "Discounts");

            migrationBuilder.DropColumn(
                name: "BillingEnrollmentId",
                table: "Enrollments");

            migrationBuilder.DropColumn(
                name: "MaxDiscountAmount",
                table: "Discounts");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Discounts");

            migrationBuilder.DropColumn(
                name: "AppliedAt",
                table: "DiscountRedemptions");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "DiscountRedemptions");

            migrationBuilder.DropColumn(
                name: "ReleasedAt",
                table: "DiscountRedemptions");

            migrationBuilder.DropColumn(
                name: "RequestId",
                table: "DiscountRedemptions");

            migrationBuilder.DropColumn(
                name: "ReservedUntil",
                table: "DiscountRedemptions");

            migrationBuilder.DropColumn(
                name: "Savings",
                table: "DiscountRedemptions");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "DiscountRedemptions");

            migrationBuilder.DropColumn(
                name: "IsTrial",
                table: "Cohorts");

            migrationBuilder.AlterColumn<Guid>(
                name: "PlanId",
                table: "Enrollments",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "EnrollmentId",
                table: "DiscountRedemptions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiscountRedemptions_EnrollmentId_DiscountId",
                table: "DiscountRedemptions",
                columns: new[] { "EnrollmentId", "DiscountId" },
                unique: true);
        }
    }
}
