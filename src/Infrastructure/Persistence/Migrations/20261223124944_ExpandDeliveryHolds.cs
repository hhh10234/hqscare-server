using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExpandDeliveryHolds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DeliveryHolds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    HandlerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignedVerifierId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HeldAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReleasedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReleaseReference = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeliveryHolds", x => x.Id);
                    table.CheckConstraint("CK_DeliveryHolds_Independent", "[HandlerId] <> [AssignedVerifierId]");
                    table.CheckConstraint("CK_DeliveryHolds_Release", "([ReleasedAt] IS NULL AND [ReleaseReference] IS NULL) OR ([ReleasedAt] IS NOT NULL AND [ReleasedAt] >= [HeldAt] AND [ReleaseReference] IS NOT NULL AND LEN([ReleaseReference]) > 0)");
                    table.ForeignKey(
                        name: "FK_DeliveryHolds_CropSeasons_CropSeasonId",
                        column: x => x.CropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeliveryHolds_Users_AssignedVerifierId",
                        column: x => x.AssignedVerifierId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DeliveryHolds_Users_HandlerId",
                        column: x => x.HandlerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryHolds_AssignedVerifierId",
                table: "DeliveryHolds",
                column: "AssignedVerifierId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryHolds_CropSeasonId",
                table: "DeliveryHolds",
                column: "CropSeasonId",
                filter: "[ReleasedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryHolds_CropSeasonId_RequestId",
                table: "DeliveryHolds",
                columns: new[] { "CropSeasonId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryHolds_HandlerId",
                table: "DeliveryHolds",
                column: "HandlerId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [DeliveryHolds] WITH (TABLOCKX, HOLDLOCK))
                    THROW 50025, 'Delivery hold history exists. Retain the schema and roll forward.', 1;
                """);

            migrationBuilder.DropTable(
                name: "DeliveryHolds");
        }
    }
}
