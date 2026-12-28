using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddContractDocumentRemoval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContractDocumentRemovals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OutputContractId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttachmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RemovedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RemovedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ReplacementAttachmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractDocumentRemovals", x => x.Id);
                    table.CheckConstraint("CK_ContractDocumentRemovals_Reason", "LEN(LTRIM(RTRIM([Reason]))) > 0");
                    table.CheckConstraint("CK_ContractDocumentRemovals_Replacement", "[ReplacementAttachmentId] IS NULL OR [ReplacementAttachmentId] <> [AttachmentId]");
                    table.ForeignKey(
                        name: "FK_ContractDocumentRemovals_Attachments_AttachmentId",
                        column: x => x.AttachmentId,
                        principalTable: "Attachments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractDocumentRemovals_Attachments_ReplacementAttachmentId",
                        column: x => x.ReplacementAttachmentId,
                        principalTable: "Attachments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractDocumentRemovals_OutputContracts_OutputContractId",
                        column: x => x.OutputContractId,
                        principalTable: "OutputContracts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractDocumentRemovals_Users_RemovedBy",
                        column: x => x.RemovedBy,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractDocumentRemovals_OutputContractId",
                table: "ContractDocumentRemovals",
                column: "OutputContractId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractDocumentRemovals_RemovedBy",
                table: "ContractDocumentRemovals",
                column: "RemovedBy");

            migrationBuilder.CreateIndex(
                name: "UX_ContractDocumentRemovals_Attachment",
                table: "ContractDocumentRemovals",
                column: "AttachmentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_ContractDocumentRemovals_Replacement",
                table: "ContractDocumentRemovals",
                column: "ReplacementAttachmentId",
                unique: true,
                filter: "[ReplacementAttachmentId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractDocumentRemovals");
        }
    }
}
