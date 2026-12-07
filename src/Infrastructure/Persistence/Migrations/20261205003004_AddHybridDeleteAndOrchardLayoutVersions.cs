using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHybridDeleteAndOrchardLayoutVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PlantPositions_PlantingRowId_PositionCode",
                table: "PlantPositions");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "PlantPositions",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "PlantPositions",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "PlantingRows",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "PlantingRows",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "OrchardLayoutVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    VersionName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    SourceType = table.Column<string>(type: "varchar(30)", unicode: false, maxLength: 30, nullable: false),
                    CropSeasonId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CropSeasonName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                    CapturedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CapturedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ZoneCount = table.Column<int>(type: "int", nullable: false),
                    RowCount = table.Column<int>(type: "int", nullable: false),
                    PositionCount = table.Column<int>(type: "int", nullable: false),
                    ActivePlantCount = table.Column<int>(type: "int", nullable: false),
                    BoundaryAreaSquareMeters = table.Column<double>(type: "float", nullable: true),
                    CompressedPayload = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrchardLayoutVersions", x => x.Id);
                    table.CheckConstraint("CK_OrchardLayoutVersions_SourceType", "[SourceType] IN ('Manual', 'AutoBeforeRelocate', 'CropSeasonClosed')");
                    table.ForeignKey(
                        name: "FK_OrchardLayoutVersions_CropSeasons_CropSeasonId",
                        column: x => x.CropSeasonId,
                        principalTable: "CropSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrchardLayoutVersions_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_OrchardLayoutVersions_Users_CapturedByUserId",
                        column: x => x.CapturedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlantPositions_PlantingRowId_PositionCode",
                table: "PlantPositions",
                columns: new[] { "PlantingRowId", "PositionCode" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_OrchardLayoutVersions_CapturedByUserId",
                table: "OrchardLayoutVersions",
                column: "CapturedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_OrchardLayoutVersions_CropSeasonId",
                table: "OrchardLayoutVersions",
                column: "CropSeasonId");

            migrationBuilder.CreateIndex(
                name: "IX_OrchardLayoutVersions_MemberOrchardId_CapturedAt",
                table: "OrchardLayoutVersions",
                columns: new[] { "MemberOrchardId", "CapturedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_OrchardLayoutVersions_MemberOrchardId_VersionNumber",
                table: "OrchardLayoutVersions",
                columns: new[] { "MemberOrchardId", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrchardLayoutVersions");

            migrationBuilder.DropIndex(
                name: "IX_PlantPositions_PlantingRowId_PositionCode",
                table: "PlantPositions");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "PlantPositions");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "PlantPositions");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "PlantingRows");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "PlantingRows");

            migrationBuilder.CreateIndex(
                name: "IX_PlantPositions_PlantingRowId_PositionCode",
                table: "PlantPositions",
                columns: new[] { "PlantingRowId", "PositionCode" },
                unique: true);
        }
    }
}
