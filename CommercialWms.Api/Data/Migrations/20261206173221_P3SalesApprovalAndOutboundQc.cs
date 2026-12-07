using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class P3SalesApprovalAndOutboundQc : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesOrders_Status",
                table: "SalesOrders");

            migrationBuilder.CreateTable(
                name: "DeliveryQualityInspections",
                columns: table => new
                {
                    DeliveryQualityInspectionId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InspectionNumber = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    DeliveryId = table.Column<long>(type: "bigint", nullable: false),
                    InspectedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "(sysutcdatetime())"),
                    InspectorEmployeeId = table.Column<int>(type: "int", nullable: true),
                    Result = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false, defaultValueSql: "('Pending')"),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryQualityInspections", x => x.DeliveryQualityInspectionId);
                    table.CheckConstraint("CK_DeliveryQualityInspections_Result", "(([Result]='Conditional' OR [Result]='Failed' OR [Result]='Passed' OR [Result]='Pending'))");
                    table.ForeignKey(
                        name: "FK_DeliveryQualityInspections_Deliveries",
                        column: x => x.DeliveryId,
                        principalTable: "Deliveries",
                        principalColumn: "DeliveryId");
                    table.ForeignKey(
                        name: "FK_DeliveryQualityInspections_Employees",
                        column: x => x.InspectorEmployeeId,
                        principalTable: "Employees",
                        principalColumn: "EmployeeId");
                });

            migrationBuilder.CreateTable(
                name: "DeliveryQualityInspectionDetails",
                columns: table => new
                {
                    DeliveryQualityInspectionDetailId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DeliveryQualityInspectionId = table.Column<long>(type: "bigint", nullable: false),
                    DeliveryDetailId = table.Column<long>(type: "bigint", nullable: false),
                    CheckName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Result = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryQualityInspectionDetails", x => x.DeliveryQualityInspectionDetailId);
                    table.CheckConstraint("CK_DeliveryQualityInspectionDetails_Result", "(([Result]='NotApplicable' OR [Result]='Pending' OR [Result]='Fail' OR [Result]='Pass'))");
                    table.ForeignKey(
                        name: "FK_DeliveryQualityInspectionDetails_DeliveryDetails",
                        column: x => x.DeliveryDetailId,
                        principalTable: "DeliveryDetails",
                        principalColumn: "DeliveryDetailId");
                    table.ForeignKey(
                        name: "FK_DeliveryQualityInspectionDetails_Inspections",
                        column: x => x.DeliveryQualityInspectionId,
                        principalTable: "DeliveryQualityInspections",
                        principalColumn: "DeliveryQualityInspectionId");
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesOrders_Status",
                table: "SalesOrders",
                sql: "(([Status]='Cancelled' OR [Status]='Delivered' OR [Status]='PartiallyDelivered' OR [Status]='Confirmed' OR [Status]='Approved' OR [Status]='Draft'))");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryQualityInspectionDetails_DeliveryQualityInspectionId_DeliveryDetailId_CheckName",
                table: "DeliveryQualityInspectionDetails",
                columns: new[] { "DeliveryQualityInspectionId", "DeliveryDetailId", "CheckName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryQualityInspections_Delivery_InspectedAt",
                table: "DeliveryQualityInspections",
                columns: new[] { "DeliveryId", "InspectedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryQualityInspections_InspectionNumber",
                table: "DeliveryQualityInspections",
                column: "InspectionNumber",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DeliveryQualityInspectionDetails");

            migrationBuilder.DropTable(
                name: "DeliveryQualityInspections");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SalesOrders_Status",
                table: "SalesOrders");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SalesOrders_Status",
                table: "SalesOrders",
                sql: "(([Status]='Cancelled' OR [Status]='Delivered' OR [Status]='PartiallyDelivered' OR [Status]='Confirmed' OR [Status]='Draft'))");
        }
    }
}
