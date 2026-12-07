using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class P2RequestsAndNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WmsRequests",
                columns: table => new
                {
                    RequestId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RequestNumber = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    RequestType = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    RequesterUserId = table.Column<int>(type: "int", nullable: false),
                    RequesterEmployeeId = table.Column<int>(type: "int", nullable: true),
                    RequesterWarehouseId = table.Column<int>(type: "int", nullable: true),
                    SourceWarehouseId = table.Column<int>(type: "int", nullable: true),
                    DestinationWarehouseId = table.Column<int>(type: "int", nullable: true),
                    OriginalRequestId = table.Column<long>(type: "bigint", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    AssignedToUserId = table.Column<int>(type: "int", nullable: true),
                    ApprovedByUserId = table.Column<int>(type: "int", nullable: true),
                    ApprovedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    RejectedByUserId = table.Column<int>(type: "int", nullable: true),
                    RejectedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "(sysutcdatetime())"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "(sysutcdatetime())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WmsRequests", x => x.RequestId);
                    table.CheckConstraint("CK_WmsRequests_RequestType", "([RequestType] IN ('Inbound','Outbound','Transfer','StockCount','Disposal','Discrepancy'))");
                    table.CheckConstraint("CK_WmsRequests_Status", "([Status] IN ('Draft','Pending','Approved','Rejected','InProgress','Completed','Cancelled'))");
                    table.ForeignKey(
                        name: "FK_WmsRequests_AspNetUsers_ApprovedByUserId",
                        column: x => x.ApprovedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WmsRequests_AspNetUsers_AssignedToUserId",
                        column: x => x.AssignedToUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WmsRequests_AspNetUsers_RejectedByUserId",
                        column: x => x.RejectedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WmsRequests_AspNetUsers_RequesterUserId",
                        column: x => x.RequesterUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WmsRequests_Employees_RequesterEmployeeId",
                        column: x => x.RequesterEmployeeId,
                        principalTable: "Employees",
                        principalColumn: "EmployeeId");
                    table.ForeignKey(
                        name: "FK_WmsRequests_Warehouses_DestinationWarehouseId",
                        column: x => x.DestinationWarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "WarehouseId");
                    table.ForeignKey(
                        name: "FK_WmsRequests_Warehouses_RequesterWarehouseId",
                        column: x => x.RequesterWarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "WarehouseId");
                    table.ForeignKey(
                        name: "FK_WmsRequests_Warehouses_SourceWarehouseId",
                        column: x => x.SourceWarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "WarehouseId");
                    table.ForeignKey(
                        name: "FK_WmsRequests_WmsRequests_OriginalRequestId",
                        column: x => x.OriginalRequestId,
                        principalTable: "WmsRequests",
                        principalColumn: "RequestId");
                });

            migrationBuilder.CreateTable(
                name: "WmsNotifications",
                columns: table => new
                {
                    NotificationId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    RequestId = table.Column<long>(type: "bigint", nullable: true),
                    Title = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Link = table.Column<string>(type: "varchar(300)", unicode: false, maxLength: 300, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "(sysutcdatetime())"),
                    ReadAt = table.Column<DateTime>(type: "datetime2(7)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WmsNotifications", x => x.NotificationId);
                    table.ForeignKey(
                        name: "FK_WmsNotifications_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_WmsNotifications_WmsRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "WmsRequests",
                        principalColumn: "RequestId");
                });

            migrationBuilder.CreateTable(
                name: "WmsRequestHistory",
                columns: table => new
                {
                    RequestHistoryId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RequestId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: true),
                    ActionName = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    FromStatus = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    ToStatus = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: true),
                    Comment = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(7)", nullable: false, defaultValueSql: "(sysutcdatetime())")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WmsRequestHistory", x => x.RequestHistoryId);
                    table.ForeignKey(
                        name: "FK_WmsRequestHistory_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_WmsRequestHistory_WmsRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "WmsRequests",
                        principalColumn: "RequestId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WmsRequestLines",
                columns: table => new
                {
                    RequestLineId = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RequestId = table.Column<long>(type: "bigint", nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: false),
                    UnitId = table.Column<int>(type: "int", nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,3)", precision: 18, scale: 3, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WmsRequestLines", x => x.RequestLineId);
                    table.CheckConstraint("CK_WmsRequestLines_Quantity", "([Quantity] > 0)");
                    table.ForeignKey(
                        name: "FK_WmsRequestLines_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "ProductId");
                    table.ForeignKey(
                        name: "FK_WmsRequestLines_Units_UnitId",
                        column: x => x.UnitId,
                        principalTable: "Units",
                        principalColumn: "UnitId");
                    table.ForeignKey(
                        name: "FK_WmsRequestLines_WmsRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "WmsRequests",
                        principalColumn: "RequestId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UX_WarehouseEmployees_ActiveEmployee",
                table: "WarehouseEmployees",
                columns: new[] { "WarehouseId", "EmployeeId" },
                unique: true,
                filter: "[AssignedTo] IS NULL");

            migrationBuilder.CreateIndex(
                name: "UX_WarehouseEmployees_ActiveManager",
                table: "WarehouseEmployees",
                column: "WarehouseId",
                unique: true,
                filter: "[AssignmentRole] = 'Manager' AND [AssignedTo] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WmsNotifications_UserId_ReadAt_CreatedAt",
                table: "WmsNotifications",
                columns: new[] { "UserId", "ReadAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_WmsRequestHistory_RequestId_CreatedAt",
                table: "WmsRequestHistory",
                columns: new[] { "RequestId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_WmsRequestLines_RequestId",
                table: "WmsRequestLines",
                column: "RequestId");

            migrationBuilder.CreateIndex(
                name: "IX_WmsRequests_RequestNumber",
                table: "WmsRequests",
                column: "RequestNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WmsRequests_Status_CreatedAt",
                table: "WmsRequests",
                columns: new[] { "Status", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WmsNotifications");

            migrationBuilder.DropTable(
                name: "WmsRequestHistory");

            migrationBuilder.DropTable(
                name: "WmsRequestLines");

            migrationBuilder.DropTable(
                name: "WmsRequests");

            migrationBuilder.DropIndex(
                name: "UX_WarehouseEmployees_ActiveEmployee",
                table: "WarehouseEmployees");

            migrationBuilder.DropIndex(
                name: "UX_WarehouseEmployees_ActiveManager",
                table: "WarehouseEmployees");
        }
    }
}
