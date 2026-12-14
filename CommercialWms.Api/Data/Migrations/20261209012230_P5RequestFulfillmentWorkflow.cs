using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class P5RequestFulfillmentWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_WmsRequests_Status",
                table: "WmsRequests");

            migrationBuilder.AddColumn<decimal>(
                name: "ApprovedQuantity",
                table: "WmsRequestLines",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OperationId",
                table: "WmsRequestHistory",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OperationPayloadHash",
                table: "WmsRequestHistory",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "QcAcceptedQuantity",
                table: "StockTransferDetails",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "QcRejectedQuantity",
                table: "StockTransferDetails",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ShippedQuantity",
                table: "StockTransferDetails",
                type: "decimal(18,3)",
                precision: 18,
                scale: 3,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_WmsRequests_Status",
                table: "WmsRequests",
                sql: "([Status] IN ('Draft','Pending','Approved','Rejected','InProgress','PartiallyFulfilled','Shipped','PartiallyReceived','Completed','Cancelled'))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WmsRequestLines_ApprovedQuantity",
                table: "WmsRequestLines",
                sql: "([ApprovedQuantity] IS NULL OR ([ApprovedQuantity] > 0 AND [ApprovedQuantity] <= [Quantity]))");

            migrationBuilder.CreateIndex(
                name: "IX_WmsRequestHistory_RequestId_OperationId",
                table: "WmsRequestHistory",
                columns: new[] { "RequestId", "OperationId" },
                unique: true,
                filter: "[OperationId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WmsRequestHistory_OperationPair",
                table: "WmsRequestHistory",
                sql: "(([OperationId] IS NULL AND [OperationPayloadHash] IS NULL) OR ([OperationId] IS NOT NULL AND [OperationPayloadHash] IS NOT NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockTransferDetails_QcWithinReceived",
                table: "StockTransferDetails",
                sql: "(([QcAcceptedQuantity] IS NULL AND [QcRejectedQuantity] IS NULL) OR ([QcAcceptedQuantity] IS NOT NULL AND [QcRejectedQuantity] IS NOT NULL AND [QcAcceptedQuantity] >= 0 AND [QcRejectedQuantity] >= 0 AND [QcAcceptedQuantity] + [QcRejectedQuantity] <= [ReceivedQuantity]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockTransferDetails_ReceivedWithinShipped",
                table: "StockTransferDetails",
                sql: "([ShippedQuantity] IS NULL OR [ReceivedQuantity] <= [ShippedQuantity])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockTransferDetails_Shipped",
                table: "StockTransferDetails",
                sql: "([ShippedQuantity] IS NULL OR ([ShippedQuantity] >= 0 AND [ShippedQuantity] <= [RequestedQuantity]))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (
                    SELECT 1
                    FROM [WmsRequests]
                    WHERE [Status] IN ('PartiallyFulfilled', 'Shipped', 'PartiallyReceived')
                )
                    THROW 51000, 'P5 cannot be rolled back while requests use fulfillment statuses.', 1;

                IF EXISTS (
                    SELECT 1
                    FROM [WmsRequestLines]
                    WHERE [ApprovedQuantity] IS NOT NULL
                )
                    THROW 51000, 'P5 cannot be rolled back while approved quantities are recorded.', 1;

                IF EXISTS (
                    SELECT 1
                    FROM [WmsRequestHistory]
                    WHERE [OperationId] IS NOT NULL OR [OperationPayloadHash] IS NOT NULL
                )
                    THROW 51000, 'P5 cannot be rolled back while idempotency history is recorded.', 1;

                IF EXISTS (
                    SELECT 1
                    FROM [StockTransferDetails]
                    WHERE [ShippedQuantity] IS NOT NULL
                       OR [QcAcceptedQuantity] IS NOT NULL
                       OR [QcRejectedQuantity] IS NOT NULL
                )
                    THROW 51000, 'P5 cannot be rolled back while shipment or QC quantities are recorded.', 1;
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_WmsRequests_Status",
                table: "WmsRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WmsRequestLines_ApprovedQuantity",
                table: "WmsRequestLines");

            migrationBuilder.DropIndex(
                name: "IX_WmsRequestHistory_RequestId_OperationId",
                table: "WmsRequestHistory");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WmsRequestHistory_OperationPair",
                table: "WmsRequestHistory");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockTransferDetails_QcWithinReceived",
                table: "StockTransferDetails");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockTransferDetails_ReceivedWithinShipped",
                table: "StockTransferDetails");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockTransferDetails_Shipped",
                table: "StockTransferDetails");

            migrationBuilder.DropColumn(
                name: "ApprovedQuantity",
                table: "WmsRequestLines");

            migrationBuilder.DropColumn(
                name: "OperationId",
                table: "WmsRequestHistory");

            migrationBuilder.DropColumn(
                name: "OperationPayloadHash",
                table: "WmsRequestHistory");

            migrationBuilder.DropColumn(
                name: "QcAcceptedQuantity",
                table: "StockTransferDetails");

            migrationBuilder.DropColumn(
                name: "QcRejectedQuantity",
                table: "StockTransferDetails");

            migrationBuilder.DropColumn(
                name: "ShippedQuantity",
                table: "StockTransferDetails");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WmsRequests_Status",
                table: "WmsRequests",
                sql: "([Status] IN ('Draft','Pending','Approved','Rejected','InProgress','Completed','Cancelled'))");
        }
    }
}
