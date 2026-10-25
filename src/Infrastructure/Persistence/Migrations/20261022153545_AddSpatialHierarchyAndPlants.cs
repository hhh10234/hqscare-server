using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSpatialHierarchyAndPlants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Zones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ZoneCode = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    ZoneName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ZonePolygon = table.Column<Polygon>(type: "geometry", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Zones", x => x.Id);
                    table.CheckConstraint("CK_Zones_ZonePolygon_Srid4326", "[ZonePolygon].STSrid = 4326");
                    table.CheckConstraint("CK_Zones_ZonePolygon_Valid", "[ZonePolygon].STIsValid() = 1");
                    table.ForeignKey(
                        name: "FK_Zones_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PlantingRows",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ZoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowCode = table.Column<string>(type: "varchar(50)", unicode: false, maxLength: 50, nullable: false),
                    RowName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    RowLineGeometry = table.Column<LineString>(type: "geometry", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlantingRows", x => x.Id);
                    table.CheckConstraint("CK_PlantingRows_RowLineGeometry_Srid4326", "[RowLineGeometry].STSrid = 4326");
                    table.CheckConstraint("CK_PlantingRows_RowLineGeometry_Valid", "[RowLineGeometry].STIsValid() = 1");
                    table.ForeignKey(
                        name: "FK_PlantingRows_Zones_ZoneId",
                        column: x => x.ZoneId,
                        principalTable: "Zones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PlantPositions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlantingRowId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PositionCode = table.Column<int>(type: "int", nullable: false),
                    Coordinates = table.Column<Point>(type: "geometry", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlantPositions", x => x.Id);
                    table.CheckConstraint("CK_PlantPositions_Coordinates_Srid4326", "[Coordinates].STSrid = 4326");
                    table.CheckConstraint("CK_PlantPositions_Coordinates_Valid", "[Coordinates].STIsValid() = 1");
                    table.CheckConstraint("CK_PlantPositions_PositionCode_Positive", "[PositionCode] > 0");
                    table.ForeignKey(
                        name: "FK_PlantPositions_PlantingRows_PlantingRowId",
                        column: x => x.PlantingRowId,
                        principalTable: "PlantingRows",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Plants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlantPositionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlantingDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LifecycleStatus = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "Active"),
                    StatusEffectiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    StatusReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    ReplacesPlantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Plants", x => x.Id);
                    table.CheckConstraint("CK_Plants_LifecycleStatus", "[LifecycleStatus] IN ('Active', 'Dead', 'Removed', 'Ended')");
                    table.ForeignKey(
                        name: "FK_Plants_PlantPositions_PlantPositionId",
                        column: x => x.PlantPositionId,
                        principalTable: "PlantPositions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Plants_Plants_ReplacesPlantId",
                        column: x => x.ReplacesPlantId,
                        principalTable: "Plants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.NoAction);
                    table.ForeignKey(
                        name: "FK_Plants_Varieties_VarietyId",
                        column: x => x.VarietyId,
                        principalTable: "Varieties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlantingRows_ZoneId_RowCode",
                table: "PlantingRows",
                columns: new[] { "ZoneId", "RowCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlantPositions_PlantingRowId_PositionCode",
                table: "PlantPositions",
                columns: new[] { "PlantingRowId", "PositionCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Plants_ReplacesPlantId",
                table: "Plants",
                column: "ReplacesPlantId");

            migrationBuilder.CreateIndex(
                name: "IX_Plants_VarietyId",
                table: "Plants",
                column: "VarietyId");

            migrationBuilder.CreateIndex(
                name: "UQ_Plants_ActivePlant_Per_Position",
                table: "Plants",
                column: "PlantPositionId",
                unique: true,
                filter: "[LifecycleStatus] = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_Zones_MemberOrchardId_ZoneCode",
                table: "Zones",
                columns: new[] { "MemberOrchardId", "ZoneCode" },
                unique: true);

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT * FROM sys.spatial_indexes WHERE name = 'SI_Zones_ZonePolygon')
BEGIN
    CREATE SPATIAL INDEX [SI_Zones_ZonePolygon] ON [Zones]([ZonePolygon])
    USING GEOMETRY_GRID
    WITH (
        BOUNDING_BOX = (xmin = 102.0, ymin = 8.0, xmax = 110.0, ymax = 24.0),
        GRIDS = (LEVEL_1 = MEDIUM, LEVEL_2 = MEDIUM, LEVEL_3 = MEDIUM, LEVEL_4 = MEDIUM),
        CELLS_PER_OBJECT = 16
    );
END;");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT * FROM sys.spatial_indexes WHERE name = 'SI_MemberOrchards_Boundary')
BEGIN
    CREATE SPATIAL INDEX [SI_MemberOrchards_Boundary] ON [MemberOrchards]([Boundary])
    USING GEOMETRY_GRID
    WITH (
        BOUNDING_BOX = (xmin = 102.0, ymin = 8.0, xmax = 110.0, ymax = 24.0),
        GRIDS = (LEVEL_1 = MEDIUM, LEVEL_2 = MEDIUM, LEVEL_3 = MEDIUM, LEVEL_4 = MEDIUM),
        CELLS_PER_OBJECT = 16
    );
END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF EXISTS (SELECT * FROM sys.indexes WHERE name = 'SI_MemberOrchards_Boundary' AND object_id = OBJECT_ID('MemberOrchards'))
BEGIN
    DROP INDEX [SI_MemberOrchards_Boundary] ON [MemberOrchards];
END;");

            migrationBuilder.Sql(@"
IF EXISTS (SELECT * FROM sys.indexes WHERE name = 'SI_Zones_ZonePolygon' AND object_id = OBJECT_ID('Zones'))
BEGIN
    DROP INDEX [SI_Zones_ZonePolygon] ON [Zones];
END;");

            migrationBuilder.DropTable(
                name: "Plants");

            migrationBuilder.DropTable(
                name: "PlantPositions");

            migrationBuilder.DropTable(
                name: "PlantingRows");

            migrationBuilder.DropTable(
                name: "Zones");
        }
    }
}
