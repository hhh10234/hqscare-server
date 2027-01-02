using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCommitmentAdjustmentCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CommitmentAdjustmentRequests_Status",
                table: "CommitmentAdjustmentRequests");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CommitmentAdjustmentRequests_Status",
                table: "CommitmentAdjustmentRequests",
                sql: "[Status] IN (1,2,3,4)");

            // Close the requests that nobody can decide any more: their contract ended or their commitment was withdrawn.
            migrationBuilder.Sql("""
                UPDATE r SET r.[Status] = 4, r.DecidedAt = SYSDATETIMEOFFSET()
                FROM CommitmentAdjustmentRequests AS r
                INNER JOIN OutputCommitments AS c ON c.Id = r.OutputCommitmentId
                INNER JOIN SupplyRequestItems AS s ON s.Id = c.SupplyRequestItemId
                INNER JOIN ContractItems AS i ON i.Id = s.ContractItemId
                INNER JOIN OutputContracts AS o ON o.Id = i.OutputContractId
                WHERE r.[Status] = 1 AND (c.DeletedAt IS NOT NULL OR o.[Status] <> 1);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The older model has no cancelled status; rejected is the closest one that needs no decision.
            migrationBuilder.Sql("UPDATE CommitmentAdjustmentRequests SET [Status] = 3 WHERE [Status] = 4;");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CommitmentAdjustmentRequests_Status",
                table: "CommitmentAdjustmentRequests");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CommitmentAdjustmentRequests_Status",
                table: "CommitmentAdjustmentRequests",
                sql: "[Status] IN (1,2,3)");
        }
    }
}
