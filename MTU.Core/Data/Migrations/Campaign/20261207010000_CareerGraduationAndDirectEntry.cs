using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MTU.Core.Data.Migrations.Campaign
{
    /// <inheritdoc />
    public partial class CareerGraduationAndDirectEntry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Graduated",
                table: "CareerTerms",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "Honors",
                table: "CareerTerms",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "DirectEntryOfficer",
                table: "CareerTerms",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            // Military Academy no longer has a Commission Check. A commission passed there becomes
            // a graduation, and the first military term, when it comes straight after, becomes a
            // Direct Entry Officer's, so the character still starts that term at O-1.
            migrationBuilder.Sql(
                """
                UPDATE "CareerTerms" SET "DirectEntryOfficer" = 1
                WHERE "Service" IN ('Army', 'Marine', 'Navy')
                  AND EXISTS (
                    SELECT 1 FROM "CareerTerms" p
                    WHERE p."CharacterId" = "CareerTerms"."CharacterId"
                      AND p."Service" = 'Military Academy' AND p."CommissionCheck" = 1
                      AND p."Sequence" = (
                        SELECT MAX(q."Sequence") FROM "CareerTerms" q
                        WHERE q."CharacterId" = "CareerTerms"."CharacterId"
                          AND q."Sequence" < "CareerTerms"."Sequence"))
                  AND NOT EXISTS (
                    SELECT 1 FROM "CareerTerms" m
                    WHERE m."CharacterId" = "CareerTerms"."CharacterId"
                      AND m."Sequence" < "CareerTerms"."Sequence"
                      AND m."Service" IN ('Army', 'Marine', 'Navy'));
                UPDATE "CareerTerms" SET "Graduated" = 1, "CommissionCheck" = 0
                WHERE "Service" = 'Military Academy' AND "CommissionCheck" = 1;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A Direct Entry Officer's commission goes back to the Military Academy term before
            // it, or onto the term itself after University. Graduations and honors are lost.
            migrationBuilder.Sql(
                """
                UPDATE "CareerTerms" SET "CommissionCheck" = 1
                WHERE "Service" = 'Military Academy'
                  AND EXISTS (
                    SELECT 1 FROM "CareerTerms" n
                    WHERE n."CharacterId" = "CareerTerms"."CharacterId"
                      AND n."DirectEntryOfficer" = 1
                      AND n."Sequence" = (
                        SELECT MIN(q."Sequence") FROM "CareerTerms" q
                        WHERE q."CharacterId" = "CareerTerms"."CharacterId"
                          AND q."Sequence" > "CareerTerms"."Sequence"));
                UPDATE "CareerTerms" SET "CommissionCheck" = 1
                WHERE "DirectEntryOfficer" = 1
                  AND NOT EXISTS (
                    SELECT 1 FROM "CareerTerms" p
                    WHERE p."CharacterId" = "CareerTerms"."CharacterId"
                      AND p."Service" = 'Military Academy' AND p."CommissionCheck" = 1);
                """
            );
            migrationBuilder.DropColumn(name: "DirectEntryOfficer", table: "CareerTerms");
            migrationBuilder.DropColumn(name: "Honors", table: "CareerTerms");
            migrationBuilder.DropColumn(name: "Graduated", table: "CareerTerms");
        }
    }
}
