using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExpandOrchardProtocolScopes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "BaseLifecycleId",
                table: "VarietyLifecycles",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "EffectiveTo",
                table: "VarietyLifecycles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ReviewOn",
                table: "VarietyLifecycles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AcknowledgmentSource",
                table: "ProtocolAdoptions",
                type: "varchar(20)",
                unicode: false,
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_VarietyLifecycles_Id_VarietyId",
                table: "VarietyLifecycles",
                columns: new[] { "Id", "VarietyId" });

            migrationBuilder.CreateTable(
                name: "ProtocolOrchardScopes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyLifecycleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VarietyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MemberOrchardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ValidFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    ValidTo = table.Column<DateOnly>(type: "date", nullable: true),
                    State = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    ReplacesScopeId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProtocolOrchardScopes", x => x.Id);
                    table.CheckConstraint("CK_ProtocolOrchardScopes_State", "[State] IN ('Proposed', 'Granted', 'Excluded', 'Suspended', 'Cancelled')");
                    table.CheckConstraint("CK_ProtocolOrchardScopes_ValidRange", "[ValidTo] IS NULL OR [ValidTo] >= [ValidFrom]");
                    table.ForeignKey(
                        name: "FK_ProtocolOrchardScopes_MemberOrchards_MemberOrchardId",
                        column: x => x.MemberOrchardId,
                        principalTable: "MemberOrchards",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProtocolOrchardScopes_ProtocolOrchardScopes_ReplacesScopeId",
                        column: x => x.ReplacesScopeId,
                        principalTable: "ProtocolOrchardScopes",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProtocolOrchardScopes_VarietyLifecycles_VarietyLifecycleId_VarietyId",
                        columns: x => new { x.VarietyLifecycleId, x.VarietyId },
                        principalTable: "VarietyLifecycles",
                        principalColumns: new[] { "Id", "VarietyId" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_VarietyLifecycles_BaseLifecycleId_VarietyId",
                table: "VarietyLifecycles",
                columns: new[] { "BaseLifecycleId", "VarietyId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProtocolOrchardScopes_MemberOrchardId_VarietyId_ValidFrom_ValidTo",
                table: "ProtocolOrchardScopes",
                columns: new[] { "MemberOrchardId", "VarietyId", "ValidFrom", "ValidTo" })
                .Annotation("SqlServer:Include", new[] { "State", "VarietyLifecycleId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProtocolOrchardScopes_ReplacesScopeId",
                table: "ProtocolOrchardScopes",
                column: "ReplacesScopeId");

            migrationBuilder.CreateIndex(
                name: "IX_ProtocolOrchardScopes_VarietyLifecycleId_VarietyId",
                table: "ProtocolOrchardScopes",
                columns: new[] { "VarietyLifecycleId", "VarietyId" });

            migrationBuilder.CreateIndex(
                name: "UQ_ProtocolOrchardScopes_GrantStart",
                table: "ProtocolOrchardScopes",
                columns: new[] { "MemberOrchardId", "VarietyId", "ValidFrom" },
                unique: true,
                filter: "[State] = 'Granted'");

            migrationBuilder.AddForeignKey(
                name: "FK_VarietyLifecycles_VarietyLifecycles_BaseLifecycleId_VarietyId",
                table: "VarietyLifecycles",
                columns: new[] { "BaseLifecycleId", "VarietyId" },
                principalTable: "VarietyLifecycles",
                principalColumns: new[] { "Id", "VarietyId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.ProtocolOrchardScopes WITH (TABLOCKX, HOLDLOCK))
                    OR EXISTS (
                        SELECT 1 FROM dbo.VarietyLifecycles WITH (TABLOCKX, HOLDLOCK)
                        WHERE BaseLifecycleId IS NOT NULL OR EffectiveTo IS NOT NULL OR ReviewOn IS NOT NULL
                    )
                    OR EXISTS (
                        SELECT 1 FROM dbo.ProtocolAdoptions WITH (TABLOCKX, HOLDLOCK)
                        WHERE AcknowledgmentSource IS NOT NULL
                    )
                    THROW 50010, 'Cannot remove protocol scope storage after VietGAP 1B data has been written.', 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_VarietyLifecycles_VarietyLifecycles_BaseLifecycleId_VarietyId",
                table: "VarietyLifecycles");

            migrationBuilder.DropTable(
                name: "ProtocolOrchardScopes");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_VarietyLifecycles_Id_VarietyId",
                table: "VarietyLifecycles");

            migrationBuilder.DropIndex(
                name: "IX_VarietyLifecycles_BaseLifecycleId_VarietyId",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "BaseLifecycleId",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "EffectiveTo",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "ReviewOn",
                table: "VarietyLifecycles");

            migrationBuilder.DropColumn(
                name: "AcknowledgmentSource",
                table: "ProtocolAdoptions");
        }
    }
}
