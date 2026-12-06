using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MTU.Core.Data.Migrations.Campaign
{
    /// <inheritdoc />
    public partial class NaturalDrToProtectionAugments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // A character's Natural DR becomes a Protection Augment (AugmentType.Protection = 4)
            // of the same value, named "Natural DR", so it protects exactly as before.
            migrationBuilder.Sql(
                """
                INSERT INTO "CharacterAugments" ("CharacterId", "Name", "Type", "Target", "Dm", "Exceptions")
                SELECT "Id", 'Natural DR', 4, '', "NaturalDr", 0 FROM "Characters" WHERE "NaturalDr" > 0;
                """
            );
            migrationBuilder.DropColumn(name: "NaturalDr", table: "Characters");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Natural DR comes back as the total of the character's Protection Augments, which
            // the older schema's Augment types don't include, so those Augments are removed.
            migrationBuilder.AddColumn<int>(
                name: "NaturalDr",
                table: "Characters",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0
            );
            migrationBuilder.Sql(
                """
                UPDATE "Characters" SET "NaturalDr" = COALESCE(
                    (SELECT SUM("Dm") FROM "CharacterAugments"
                     WHERE "CharacterId" = "Characters"."Id" AND "Type" = 4), 0);
                DELETE FROM "CharacterAugments" WHERE "Type" = 4;
                """
            );
        }
    }
}
