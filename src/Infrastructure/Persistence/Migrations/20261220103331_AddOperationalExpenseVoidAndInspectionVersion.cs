using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOperationalExpenseVoidAndInspectionVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OperationalExpenses_MemberOrchardId",
                table: "OperationalExpenses");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "OperationalExpenses",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "DeletedBy",
                table: "OperationalExpenses",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "OperationalExpenses",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "InspectionResults",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.CreateIndex(
                name: "IX_OperationalExpenses_MemberOrchardId",
                table: "OperationalExpenses",
                column: "MemberOrchardId",
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OperationalExpenses_MemberOrchardId",
                table: "OperationalExpenses");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "OperationalExpenses");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                table: "OperationalExpenses");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "OperationalExpenses");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "InspectionResults");

            migrationBuilder.CreateIndex(
                name: "IX_OperationalExpenses_MemberOrchardId",
                table: "OperationalExpenses",
                column: "MemberOrchardId");
        }
    }
}
