using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAllocationResponseAndAdjustment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DeclineReason",
                table: "SupplementaryRequests",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReminderCount",
                table: "SupplementaryRequests",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RespondedAt",
                table: "SupplementaryRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ResponseDeadline",
                table: "SupplementaryRequests",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ResponseStatus",
                table: "SupplementaryRequests",
                type: "int",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RegistrationClosedAt",
                table: "OrchardSupplyRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RegistrationClosedBy",
                table: "OrchardSupplyRequests",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "AcceptedQuantity",
                table: "ContractAllocations",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "DeclineReason",
                table: "ContractAllocations",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReminderCount",
                table: "ContractAllocations",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RespondedAt",
                table: "ContractAllocations",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ResponseDeadline",
                table: "ContractAllocations",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ResponseStatus",
                table: "ContractAllocations",
                type: "int",
                nullable: false,
                defaultValue: 2);

            // AMENDMENT-v0.8 B5: allocations made before this change count as accepted in full.
            migrationBuilder.Sql("UPDATE [ContractAllocations] SET [AcceptedQuantity] = [AllocatedQuantity];");

            migrationBuilder.CreateTable(
                name: "CommitmentAdjustmentRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    OutputCommitmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PreviousQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    RequestedQuantity = table.Column<decimal>(type: "decimal(18,4)", precision: 18, scale: 4, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    DecidedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CommitmentAdjustmentRequests", x => x.Id);
                    table.CheckConstraint("CK_CommitmentAdjustmentRequests_Quantity", "[RequestedQuantity] >= 0 AND [RequestedQuantity] < [PreviousQuantity]");
                    table.CheckConstraint("CK_CommitmentAdjustmentRequests_Status", "[Status] IN (1,2,3)");
                    table.ForeignKey(
                        name: "FK_CommitmentAdjustmentRequests_OutputCommitments_OutputCommitmentId",
                        column: x => x.OutputCommitmentId,
                        principalTable: "OutputCommitments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_SupplementaryRequests_ResponseStatus",
                table: "SupplementaryRequests",
                sql: "[ResponseStatus] IN (1,2,3)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ContractAllocations_ResponseStatus",
                table: "ContractAllocations",
                sql: "[ResponseStatus] IN (1,2,3)");

            migrationBuilder.CreateIndex(
                name: "IX_CommitmentAdjustmentRequests_Commitment",
                table: "CommitmentAdjustmentRequests",
                columns: new[] { "OutputCommitmentId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_CommitmentAdjustmentRequests_Pending",
                table: "CommitmentAdjustmentRequests",
                column: "OutputCommitmentId",
                unique: true,
                filter: "[Status] = 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CommitmentAdjustmentRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_SupplementaryRequests_ResponseStatus",
                table: "SupplementaryRequests");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ContractAllocations_ResponseStatus",
                table: "ContractAllocations");

            migrationBuilder.DropColumn(
                name: "DeclineReason",
                table: "SupplementaryRequests");

            migrationBuilder.DropColumn(
                name: "ReminderCount",
                table: "SupplementaryRequests");

            migrationBuilder.DropColumn(
                name: "RespondedAt",
                table: "SupplementaryRequests");

            migrationBuilder.DropColumn(
                name: "ResponseDeadline",
                table: "SupplementaryRequests");

            migrationBuilder.DropColumn(
                name: "ResponseStatus",
                table: "SupplementaryRequests");

            migrationBuilder.DropColumn(
                name: "RegistrationClosedAt",
                table: "OrchardSupplyRequests");

            migrationBuilder.DropColumn(
                name: "RegistrationClosedBy",
                table: "OrchardSupplyRequests");

            migrationBuilder.DropColumn(
                name: "AcceptedQuantity",
                table: "ContractAllocations");

            migrationBuilder.DropColumn(
                name: "DeclineReason",
                table: "ContractAllocations");

            migrationBuilder.DropColumn(
                name: "ReminderCount",
                table: "ContractAllocations");

            migrationBuilder.DropColumn(
                name: "RespondedAt",
                table: "ContractAllocations");

            migrationBuilder.DropColumn(
                name: "ResponseDeadline",
                table: "ContractAllocations");

            migrationBuilder.DropColumn(
                name: "ResponseStatus",
                table: "ContractAllocations");
        }
    }
}
