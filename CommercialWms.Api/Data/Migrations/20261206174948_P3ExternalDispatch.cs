using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class P3ExternalDispatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExternalDispatches",
                columns: table => new
                {
                    ExternalDispatchId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DispatchNumber = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    WarehouseId = table.Column<int>(type: "int", nullable: false),
                    RecipientName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    RecipientAddress = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false, defaultValueSql: "('Draft')"),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "(sysutcdatetime())"),
                    CreatedByEmployeeId = table.Column<int>(type: "int", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    ApprovedByEmployeeId = table.Column<int>(type: "int", nullable: true),
                    ShippedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    ShippedByEmployeeId = table.Column<int>(type: "int", nullable: true),
                    DeliveredAt = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    DeliveredByEmployeeId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalDispatches", x => x.ExternalDispatchId);
                    table.CheckConstraint("CK_ExternalDispatches_Status", "(([Status]='Cancelled' OR [Status]='Delivered' OR [Status]='Shipped' OR [Status]='Picking' OR [Status]='Approved' OR [Status]='Draft'))");
                    table.ForeignKey(
                        name: "FK_ExternalDispatches_ApprovedByEmployees",
                        column: x => x.ApprovedByEmployeeId,
                        principalTable: "Employees",
                        principalColumn: "EmployeeId");
                    table.ForeignKey(
                        name: "FK_ExternalDispatches_CreatedByEmployees",
                        column: x => x.CreatedByEmployeeId,
                        principalTable: "Employees",
                        principalColumn: "EmployeeId");
                    table.ForeignKey(
                        name: "FK_ExternalDispatches_DeliveredByEmployees",
                        column: x => x.DeliveredByEmployeeId,
                        principalTable: "Employees",
                        principalColumn: "EmployeeId");
                    table.ForeignKey(
                        name: "FK_ExternalDispatches_ShippedByEmployees",
                        column: x => x.ShippedByEmployeeId,
                        principalTable: "Employees",
                        principalColumn: "EmployeeId");
                    table.ForeignKey(
                        name: "FK_ExternalDispatches_Warehouses",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "WarehouseId");
                });

            migrationBuilder.CreateTable(
                name: "ExternalDispatchDetails",
                columns: table => new
                {
                    ExternalDispatchDetailId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ExternalDispatchId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    UnitId = table.Column<int>(type: "int", nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: false),
                    BinId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalDispatchDetails", x => x.ExternalDispatchDetailId);
                    table.CheckConstraint("CK_ExternalDispatchDetails_Quantity", "[Quantity] > 0");
                    table.ForeignKey(
                        name: "FK_ExternalDispatchDetails_Bins",
                        column: x => x.BinId,
                        principalTable: "WarehouseBins",
                        principalColumn: "BinId");
                    table.ForeignKey(
                        name: "FK_ExternalDispatchDetails_ExternalDispatches",
                        column: x => x.ExternalDispatchId,
                        principalTable: "ExternalDispatches",
                        principalColumn: "ExternalDispatchId");
                    table.ForeignKey(
                        name: "FK_ExternalDispatchDetails_Lots",
                        column: x => x.LotId,
                        principalTable: "InventoryLots",
                        principalColumn: "LotId");
                    table.ForeignKey(
                        name: "FK_ExternalDispatchDetails_Products",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "ProductId");
                    table.ForeignKey(
                        name: "FK_ExternalDispatchDetails_Units",
                        column: x => x.UnitId,
                        principalTable: "Units",
                        principalColumn: "UnitId");
                });

            migrationBuilder.CreateTable(
                name: "ExternalDispatchQualityInspections",
                columns: table => new
                {
                    ExternalDispatchQualityInspectionId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InspectionNumber = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    ExternalDispatchId = table.Column<long>(type: "bigint", nullable: false),
                    InspectedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "(sysutcdatetime())"),
                    InspectorEmployeeId = table.Column<int>(type: "int", nullable: true),
                    Result = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false, defaultValueSql: "('Pending')"),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalDispatchQualityInspections", x => x.ExternalDispatchQualityInspectionId);
                    table.CheckConstraint("CK_ExternalDispatchQualityInspections_Result", "(([Result]='Conditional' OR [Result]='Failed' OR [Result]='Passed' OR [Result]='Pending'))");
                    table.ForeignKey(
                        name: "FK_ExternalDispatchQualityInspections_Employees",
                        column: x => x.InspectorEmployeeId,
                        principalTable: "Employees",
                        principalColumn: "EmployeeId");
                    table.ForeignKey(
                        name: "FK_ExternalDispatchQualityInspections_ExternalDispatches",
                        column: x => x.ExternalDispatchId,
                        principalTable: "ExternalDispatches",
                        principalColumn: "ExternalDispatchId");
                });

            migrationBuilder.CreateTable(
                name: "ExternalDispatchQualityInspectionDetails",
                columns: table => new
                {
                    ExternalDispatchQualityInspectionDetailId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ExternalDispatchQualityInspectionId = table.Column<long>(type: "bigint", nullable: false),
                    ExternalDispatchDetailId = table.Column<long>(type: "bigint", nullable: false),
                    CheckName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Result = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Note = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExternalDispatchQualityInspectionDetails", x => x.ExternalDispatchQualityInspectionDetailId);
                    table.CheckConstraint("CK_ExternalDispatchQualityInspectionDetails_Result", "(([Result]='NotApplicable' OR [Result]='Pending' OR [Result]='Fail' OR [Result]='Pass'))");
                    table.ForeignKey(
                        name: "FK_ExternalDispatchQualityInspectionDetails_DispatchDetails",
                        column: x => x.ExternalDispatchDetailId,
                        principalTable: "ExternalDispatchDetails",
                        principalColumn: "ExternalDispatchDetailId");
                    table.ForeignKey(
                        name: "FK_ExternalDispatchQualityInspectionDetails_Inspections",
                        column: x => x.ExternalDispatchQualityInspectionId,
                        principalTable: "ExternalDispatchQualityInspections",
                        principalColumn: "ExternalDispatchQualityInspectionId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalDispatchDetails_ExternalDispatchId_ProductId_LotId_BinId",
                table: "ExternalDispatchDetails",
                columns: new[] { "ExternalDispatchId", "ProductId", "LotId", "BinId" });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalDispatches_DispatchNumber",
                table: "ExternalDispatches",
                column: "DispatchNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExternalDispatches_Warehouse_Status_CreatedAt",
                table: "ExternalDispatches",
                columns: new[] { "WarehouseId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalDispatchQualityInspectionDetails_ExternalDispatchQualityInspectionId_ExternalDispatchDetailId_CheckName",
                table: "ExternalDispatchQualityInspectionDetails",
                columns: new[] { "ExternalDispatchQualityInspectionId", "ExternalDispatchDetailId", "CheckName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ExternalDispatchQualityInspections_ExternalDispatchId_InspectedAt",
                table: "ExternalDispatchQualityInspections",
                columns: new[] { "ExternalDispatchId", "InspectedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ExternalDispatchQualityInspections_InspectionNumber",
                table: "ExternalDispatchQualityInspections",
                column: "InspectionNumber",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ExternalDispatchQualityInspectionDetails");

            migrationBuilder.DropTable(
                name: "ExternalDispatchDetails");

            migrationBuilder.DropTable(
                name: "ExternalDispatchQualityInspections");

            migrationBuilder.DropTable(
                name: "ExternalDispatches");
        }
    }
}
