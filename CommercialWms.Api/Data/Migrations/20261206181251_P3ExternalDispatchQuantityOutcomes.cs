using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class P3ExternalDispatchQuantityOutcomes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ExternalDispatchDetails_Quantity",
                table: "ExternalDispatchDetails");

            migrationBuilder.RenameColumn(
                name: "ShippedQuantity",
                table: "ExternalDispatchDetails",
                newName: "ActualShippedQuantity");

            migrationBuilder.RenameColumn(
                name: "Quantity",
                table: "ExternalDispatchDetails",
                newName: "PlannedQuantity");

            migrationBuilder.AddColumn<decimal>(
                name: "QcPassedQuantity",
                table: "ExternalDispatchQualityInspectionDetails",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "QcPassedQuantity",
                table: "ExternalDispatchDetails",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_InventoryTransactions_ExternalDispatchIssue",
                table: "InventoryTransactions",
                columns: new[] { "ReferenceType", "ReferenceId", "TransactionType" },
                unique: true,
                filter: "[ReferenceType] = 'ExternalDispatchDetail' AND [TransactionType] = 'Issue'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExternalDispatchQualityInspectionDetails_QcPassedQuantity",
                table: "ExternalDispatchQualityInspectionDetails",
                sql: "([QcPassedQuantity] IS NULL OR ([QcPassedQuantity] >= 0 AND (([Result] = 'Pass' AND [QcPassedQuantity] > 0) OR ([Result] <> 'Pass' AND [QcPassedQuantity] = 0))))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExternalDispatchDetails_Quantities",
                table: "ExternalDispatchDetails",
                sql: "([PlannedQuantity] > 0 AND ([QcPassedQuantity] IS NULL OR ([QcPassedQuantity] >= 0 AND [QcPassedQuantity] <= [PlannedQuantity])) AND ([ActualShippedQuantity] IS NULL OR ([ActualShippedQuantity] >= 0 AND [ActualShippedQuantity] <= [PlannedQuantity] AND ([QcPassedQuantity] IS NULL OR [ActualShippedQuantity] <= [QcPassedQuantity]))))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_InventoryTransactions_ExternalDispatchIssue",
                table: "InventoryTransactions");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExternalDispatchQualityInspectionDetails_QcPassedQuantity",
                table: "ExternalDispatchQualityInspectionDetails");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ExternalDispatchDetails_Quantities",
                table: "ExternalDispatchDetails");

            migrationBuilder.DropColumn(
                name: "QcPassedQuantity",
                table: "ExternalDispatchQualityInspectionDetails");

            migrationBuilder.DropColumn(
                name: "QcPassedQuantity",
                table: "ExternalDispatchDetails");

            migrationBuilder.RenameColumn(
                name: "PlannedQuantity",
                table: "ExternalDispatchDetails",
                newName: "Quantity");

            migrationBuilder.RenameColumn(
                name: "ActualShippedQuantity",
                table: "ExternalDispatchDetails",
                newName: "ShippedQuantity");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ExternalDispatchDetails_Quantity",
                table: "ExternalDispatchDetails",
                sql: "[Quantity] > 0");
        }
    }
}
