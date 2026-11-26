using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOutputContractCompletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CompletedAt",
                table: "OutputContracts",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PrimaryFinalAttachmentId",
                table: "OutputContracts",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_OutputContracts_PrimaryFinalAttachmentId",
                table: "OutputContracts",
                column: "PrimaryFinalAttachmentId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_OutputContracts_CompletionMetadata",
                table: "OutputContracts",
                sql: "[Status] <> 1 OR ([CompletedAt] IS NULL AND [PrimaryFinalAttachmentId] IS NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_OutputContracts_Attachments_PrimaryFinalAttachmentId",
                table: "OutputContracts",
                column: "PrimaryFinalAttachmentId",
                principalTable: "Attachments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OutputContracts_Attachments_PrimaryFinalAttachmentId",
                table: "OutputContracts");

            migrationBuilder.DropIndex(
                name: "IX_OutputContracts_PrimaryFinalAttachmentId",
                table: "OutputContracts");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OutputContracts_CompletionMetadata",
                table: "OutputContracts");

            migrationBuilder.DropColumn(
                name: "CompletedAt",
                table: "OutputContracts");

            migrationBuilder.DropColumn(
                name: "PrimaryFinalAttachmentId",
                table: "OutputContracts");
        }
    }
}
