using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HQSCare.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInputCampaignRegistrationDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CampaignCode",
                table: "InputCampaigns",
                type: "varchar(35)",
                unicode: false,
                maxLength: 35,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "ExpectedDeliveryDate",
                table: "InputCampaigns",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "RegistrationStartDate",
                table: "InputCampaigns",
                type: "date",
                nullable: true);

            // Existing rows need distinct codes before nullability and uniqueness are enforced.
            migrationBuilder.Sql("UPDATE [InputCampaigns] SET [CampaignCode] = 'IC-' + UPPER(REPLACE(CONVERT(varchar(36), [Id]), '-', '')) WHERE [CampaignCode] IS NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "CampaignCode",
                table: "InputCampaigns",
                type: "varchar(35)",
                unicode: false,
                maxLength: 35,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(35)",
                oldUnicode: false,
                oldMaxLength: 35,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_InputCampaigns_CampaignCode",
                table: "InputCampaigns",
                column: "CampaignCode",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_InputCampaigns_RegistrationPeriod",
                table: "InputCampaigns",
                sql: "[RegistrationStartDate] IS NULL OR [RegistrationStartDate] <= [RegistrationDeadline]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_InputCampaigns_CampaignCode",
                table: "InputCampaigns");

            migrationBuilder.DropCheckConstraint(
                name: "CK_InputCampaigns_RegistrationPeriod",
                table: "InputCampaigns");

            migrationBuilder.DropColumn(
                name: "CampaignCode",
                table: "InputCampaigns");

            migrationBuilder.DropColumn(
                name: "ExpectedDeliveryDate",
                table: "InputCampaigns");

            migrationBuilder.DropColumn(
                name: "RegistrationStartDate",
                table: "InputCampaigns");
        }
    }
}
