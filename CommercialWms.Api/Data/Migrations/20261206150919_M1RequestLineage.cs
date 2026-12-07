using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CommercialWms.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class M1RequestLineage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StockTransferDetails_Transfers",
                table: "StockTransferDetails");

            migrationBuilder.AddColumn<long>(
                name: "OriginalRequestIdKey",
                table: "WmsRequests",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "SourceAssignmentVersion",
                table: "WmsRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql(
                "UPDATE [WmsRequests] SET [OriginalRequestIdKey] = COALESCE([OriginalRequestId], 0);");

            migrationBuilder.AddColumn<long>(
                name: "OriginalRequestId",
                table: "WmsRequestLines",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OriginalRequestIdKey",
                table: "WmsRequestLines",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "LineageKind",
                table: "WmsRequestLines",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: false,
                defaultValue: "Legacy");

            migrationBuilder.AddColumn<long>(
                name: "OriginalRequestLineId",
                table: "WmsRequestLines",
                type: "bigint",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE lines SET [OriginalRequestIdKey] = requests.[OriginalRequestIdKey] FROM [WmsRequestLines] AS lines INNER JOIN [WmsRequests] AS requests ON requests.[RequestId] = lines.[RequestId];");

            migrationBuilder.AddColumn<int>(
                name: "SourceAssignmentVersion",
                table: "WmsRequestHistory",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "WarehouseId",
                table: "WmsRequestHistory",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LineageKind",
                table: "StockTransfers",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: false,
                defaultValue: "Legacy");

            migrationBuilder.AddColumn<long>(
                name: "WmsRequestId",
                table: "StockTransfers",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "WmsRequestIdKey",
                table: "StockTransfers",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "LineageKind",
                table: "StockTransferDetails",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: false,
                defaultValue: "Legacy");

            migrationBuilder.AddColumn<int>(
                name: "UnitId",
                table: "StockTransferDetails",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "WmsRequestId",
                table: "StockTransferDetails",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "WmsRequestIdKey",
                table: "StockTransferDetails",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "WmsRequestLineId",
                table: "StockTransferDetails",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_WmsRequests_RequestId_OriginalRequestIdKey",
                table: "WmsRequests",
                columns: new[] { "RequestId", "OriginalRequestIdKey" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_WmsRequestLines_RequestId_RequestLineId_ProductId_UnitId",
                table: "WmsRequestLines",
                columns: new[] { "RequestId", "RequestLineId", "ProductId", "UnitId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_StockTransfers_TransferId_WmsRequestIdKey_LineageKind",
                table: "StockTransfers",
                columns: new[] { "TransferId", "WmsRequestIdKey", "LineageKind" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_WmsRequests_OriginalRequestKey",
                table: "WmsRequests",
                sql: "(([OriginalRequestId] IS NULL AND [OriginalRequestIdKey]=0) OR ([OriginalRequestId] IS NOT NULL AND [OriginalRequestIdKey]=[OriginalRequestId]))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_WmsRequestLines_OriginalLinePair",
                table: "WmsRequestLines",
                sql: "(([LineageKind]='Legacy' AND [OriginalRequestId] IS NULL AND [OriginalRequestLineId] IS NULL) OR ([LineageKind]='Root' AND [OriginalRequestId] IS NULL AND [OriginalRequestLineId] IS NULL AND [OriginalRequestIdKey]=0) OR ([LineageKind]='Request' AND [OriginalRequestId] IS NOT NULL AND [OriginalRequestLineId] IS NOT NULL AND [OriginalRequestIdKey]=[OriginalRequestId]))");

            migrationBuilder.CreateIndex(
                name: "IX_WmsRequestHistory_RequestId_SourceAssignmentVersion",
                table: "WmsRequestHistory",
                columns: new[] { "RequestId", "SourceAssignmentVersion" },
                unique: true,
                filter: "[ActionName] IN ('SourceAccepted','SourceRejected') AND [SourceAssignmentVersion] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransfers_WmsRequestId",
                table: "StockTransfers",
                column: "WmsRequestId",
                unique: true,
                filter: "[WmsRequestId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockTransfers_Lineage",
                table: "StockTransfers",
                sql: "(([LineageKind]='Legacy' AND [WmsRequestId] IS NULL AND [WmsRequestIdKey]=0) OR ([LineageKind]='Request' AND [WmsRequestId] IS NOT NULL AND [WmsRequestIdKey]=[WmsRequestId]))");

            migrationBuilder.CreateIndex(
                name: "IX_StockTransferDetails_TransferId_WmsRequestLineId",
                table: "StockTransferDetails",
                columns: new[] { "TransferId", "WmsRequestLineId" },
                unique: true,
                filter: "[WmsRequestLineId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockTransferDetails_Lineage",
                table: "StockTransferDetails",
                sql: "(([LineageKind]='Legacy' AND [WmsRequestId] IS NULL AND [WmsRequestIdKey]=0 AND [WmsRequestLineId] IS NULL AND [UnitId] IS NULL) OR ([LineageKind]='Request' AND [WmsRequestId] IS NOT NULL AND [WmsRequestIdKey]=[WmsRequestId] AND [WmsRequestLineId] IS NOT NULL AND [UnitId] IS NOT NULL))");

            migrationBuilder.AddForeignKey(
                name: "FK_StockTransferDetails_Transfers",
                table: "StockTransferDetails",
                columns: new[] { "TransferId", "WmsRequestIdKey", "LineageKind" },
                principalTable: "StockTransfers",
                principalColumns: new[] { "TransferId", "WmsRequestIdKey", "LineageKind" });

            migrationBuilder.AddForeignKey(
                name: "FK_StockTransferDetails_Units",
                table: "StockTransferDetails",
                column: "UnitId",
                principalTable: "Units",
                principalColumn: "UnitId");

            migrationBuilder.AddForeignKey(
                name: "FK_StockTransferDetails_WmsRequestLines",
                table: "StockTransferDetails",
                columns: new[] { "WmsRequestId", "WmsRequestLineId", "ProductId", "UnitId" },
                principalTable: "WmsRequestLines",
                principalColumns: new[] { "RequestId", "RequestLineId", "ProductId", "UnitId" });

            migrationBuilder.AddForeignKey(
                name: "FK_StockTransfers_WmsRequests",
                table: "StockTransfers",
                column: "WmsRequestId",
                principalTable: "WmsRequests",
                principalColumn: "RequestId");

            migrationBuilder.AddForeignKey(
                name: "FK_WmsRequestHistory_Warehouses_WarehouseId",
                table: "WmsRequestHistory",
                column: "WarehouseId",
                principalTable: "Warehouses",
                principalColumn: "WarehouseId");

            migrationBuilder.AddForeignKey(
                name: "FK_WmsRequestLines_WmsRequestLines_OriginalRequestId_OriginalRequestLineId_ProductId_UnitId",
                table: "WmsRequestLines",
                columns: new[] { "OriginalRequestId", "OriginalRequestLineId", "ProductId", "UnitId" },
                principalTable: "WmsRequestLines",
                principalColumns: new[] { "RequestId", "RequestLineId", "ProductId", "UnitId" });

            migrationBuilder.AddForeignKey(
                name: "FK_WmsRequestLines_WmsRequests_RequestId_OriginalRequestIdKey",
                table: "WmsRequestLines",
                columns: new[] { "RequestId", "OriginalRequestIdKey" },
                principalTable: "WmsRequests",
                principalColumns: new[] { "RequestId", "OriginalRequestIdKey" });

            migrationBuilder.AlterColumn<string>(
                name: "LineageKind",
                table: "StockTransfers",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: false,
                defaultValue: "Request",
                oldClrType: typeof(string),
                oldType: "varchar(16)",
                oldUnicode: false,
                oldMaxLength: 16,
                oldDefaultValue: "Legacy");

            migrationBuilder.AlterColumn<string>(
                name: "LineageKind",
                table: "WmsRequestLines",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: false,
                defaultValue: "Root",
                oldClrType: typeof(string),
                oldType: "varchar(16)",
                oldUnicode: false,
                oldMaxLength: 16,
                oldDefaultValue: "Legacy");

            migrationBuilder.AlterColumn<string>(
                name: "LineageKind",
                table: "StockTransferDetails",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: false,
                defaultValue: "Request",
                oldClrType: typeof(string),
                oldType: "varchar(16)",
                oldUnicode: false,
                oldMaxLength: 16,
                oldDefaultValue: "Legacy");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StockTransferDetails_Transfers",
                table: "StockTransferDetails");

            migrationBuilder.DropForeignKey(
                name: "FK_StockTransferDetails_Units",
                table: "StockTransferDetails");

            migrationBuilder.DropForeignKey(
                name: "FK_StockTransferDetails_WmsRequestLines",
                table: "StockTransferDetails");

            migrationBuilder.DropForeignKey(
                name: "FK_StockTransfers_WmsRequests",
                table: "StockTransfers");

            migrationBuilder.DropForeignKey(
                name: "FK_WmsRequestHistory_Warehouses_WarehouseId",
                table: "WmsRequestHistory");

            migrationBuilder.DropForeignKey(
                name: "FK_WmsRequestLines_WmsRequestLines_OriginalRequestId_OriginalRequestLineId_ProductId_UnitId",
                table: "WmsRequestLines");

            migrationBuilder.DropForeignKey(
                name: "FK_WmsRequestLines_WmsRequests_RequestId_OriginalRequestIdKey",
                table: "WmsRequestLines");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_WmsRequests_RequestId_OriginalRequestIdKey",
                table: "WmsRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WmsRequests_OriginalRequestKey",
                table: "WmsRequests");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_WmsRequestLines_RequestId_RequestLineId_ProductId_UnitId",
                table: "WmsRequestLines");

            migrationBuilder.DropCheckConstraint(
                name: "CK_WmsRequestLines_OriginalLinePair",
                table: "WmsRequestLines");

            migrationBuilder.DropIndex(
                name: "IX_WmsRequestHistory_RequestId_SourceAssignmentVersion",
                table: "WmsRequestHistory");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_StockTransfers_TransferId_WmsRequestIdKey_LineageKind",
                table: "StockTransfers");

            migrationBuilder.DropIndex(
                name: "IX_StockTransfers_WmsRequestId",
                table: "StockTransfers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockTransfers_Lineage",
                table: "StockTransfers");

            migrationBuilder.DropIndex(
                name: "IX_StockTransferDetails_TransferId_WmsRequestLineId",
                table: "StockTransferDetails");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockTransferDetails_Lineage",
                table: "StockTransferDetails");

            migrationBuilder.DropColumn(
                name: "OriginalRequestIdKey",
                table: "WmsRequests");

            migrationBuilder.DropColumn(
                name: "SourceAssignmentVersion",
                table: "WmsRequests");

            migrationBuilder.DropColumn(
                name: "OriginalRequestId",
                table: "WmsRequestLines");

            migrationBuilder.DropColumn(
                name: "OriginalRequestIdKey",
                table: "WmsRequestLines");

            migrationBuilder.DropColumn(
                name: "LineageKind",
                table: "WmsRequestLines");

            migrationBuilder.DropColumn(
                name: "OriginalRequestLineId",
                table: "WmsRequestLines");

            migrationBuilder.DropColumn(
                name: "SourceAssignmentVersion",
                table: "WmsRequestHistory");

            migrationBuilder.DropColumn(
                name: "WarehouseId",
                table: "WmsRequestHistory");

            migrationBuilder.DropColumn(
                name: "LineageKind",
                table: "StockTransfers");

            migrationBuilder.DropColumn(
                name: "WmsRequestId",
                table: "StockTransfers");

            migrationBuilder.DropColumn(
                name: "WmsRequestIdKey",
                table: "StockTransfers");

            migrationBuilder.DropColumn(
                name: "LineageKind",
                table: "StockTransferDetails");

            migrationBuilder.DropColumn(
                name: "UnitId",
                table: "StockTransferDetails");

            migrationBuilder.DropColumn(
                name: "WmsRequestId",
                table: "StockTransferDetails");

            migrationBuilder.DropColumn(
                name: "WmsRequestIdKey",
                table: "StockTransferDetails");

            migrationBuilder.DropColumn(
                name: "WmsRequestLineId",
                table: "StockTransferDetails");

            migrationBuilder.AddForeignKey(
                name: "FK_StockTransferDetails_Transfers",
                table: "StockTransferDetails",
                column: "TransferId",
                principalTable: "StockTransfers",
                principalColumn: "TransferId");
        }
    }
}
