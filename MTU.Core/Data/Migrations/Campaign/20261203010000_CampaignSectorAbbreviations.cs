using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MTU.Core.Data.Migrations.Campaign
{
    /// <summary>Names sectors by abbreviation instead of by charted-space row ID: the campaign's
    /// location, the saved trade and transport markets, and the destination inside saved passenger
    /// and freight results. The ID to abbreviation map comes from charted-space.dat, so
    /// CampaignSectorKeys copies it into the SectorKeyMap table before this runs; a location or
    /// market whose sector is not in the map is cleared.</summary>
    public partial class CampaignSectorAbbreviations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE TABLE IF NOT EXISTS "SectorKeyMap" (
                    "Id" INTEGER NOT NULL PRIMARY KEY, "Abbreviation" TEXT NOT NULL);

                ALTER TABLE "Campaigns" ADD COLUMN "LocationSector" TEXT NULL;
                UPDATE "Campaigns" SET "LocationSector" =
                    (SELECT "Abbreviation" FROM "SectorKeyMap" WHERE "Id" = "LocationSectorId");
                UPDATE "Campaigns" SET "LocationHex" = NULL WHERE "LocationSector" IS NULL;
                ALTER TABLE "Campaigns" DROP COLUMN "LocationSectorId";

                DROP INDEX "IX_TradeMarkets_SectorId_Hex_Mode";
                ALTER TABLE "TradeMarkets" ADD COLUMN "Sector" TEXT NOT NULL DEFAULT '';
                UPDATE "TradeMarkets" SET "Sector" = COALESCE(
                    (SELECT "Abbreviation" FROM "SectorKeyMap" WHERE "Id" = "SectorId"), '');
                DELETE FROM "TradeMarkets" WHERE "Sector" = '';
                DELETE FROM "TradeMarkets" WHERE "Id" NOT IN
                    (SELECT MAX("Id") FROM "TradeMarkets" GROUP BY "Sector", "Hex", "Mode");
                ALTER TABLE "TradeMarkets" DROP COLUMN "SectorId";
                CREATE UNIQUE INDEX "IX_TradeMarkets_Sector_Hex_Mode"
                    ON "TradeMarkets" ("Sector", "Hex", "Mode");

                DROP INDEX "IX_TransportMarkets_SectorId_Hex_Kind";
                ALTER TABLE "TransportMarkets" ADD COLUMN "Sector" TEXT NOT NULL DEFAULT '';
                UPDATE "TransportMarkets" SET "Sector" = COALESCE(
                    (SELECT "Abbreviation" FROM "SectorKeyMap" WHERE "Id" = "SectorId"), '');
                DELETE FROM "TransportMarkets" WHERE "Sector" = '';
                DELETE FROM "TransportMarkets" WHERE "Id" NOT IN
                    (SELECT MAX("Id") FROM "TransportMarkets" GROUP BY "Sector", "Hex", "Kind");
                ALTER TABLE "TransportMarkets" DROP COLUMN "SectorId";
                CREATE UNIQUE INDEX "IX_TransportMarkets_Sector_Hex_Kind"
                    ON "TransportMarkets" ("Sector", "Hex", "Kind");

                UPDATE "TransportMarkets" SET "ResultJson" = json_set(
                    json_remove("ResultJson", '$.DestinationSectorId'),
                    '$.DestinationSector',
                    (SELECT "Abbreviation" FROM "SectorKeyMap"
                        WHERE "Id" = json_extract("ResultJson", '$.DestinationSectorId')))
                WHERE json_valid("ResultJson")
                    AND json_type("ResultJson", '$.DestinationSectorId') IS NOT NULL;

                DROP TABLE "SectorKeyMap";
                """
            );
        }

        /// <summary>Sector IDs cannot be worked out again from here, so going back clears the
        /// campaign's location and its saved markets.</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE "Campaigns" ADD COLUMN "LocationSectorId" INTEGER NULL;
                UPDATE "Campaigns" SET "LocationHex" = NULL;
                ALTER TABLE "Campaigns" DROP COLUMN "LocationSector";

                DROP INDEX "IX_TradeMarkets_Sector_Hex_Mode";
                DELETE FROM "TradeMarkets";
                ALTER TABLE "TradeMarkets" ADD COLUMN "SectorId" INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE "TradeMarkets" DROP COLUMN "Sector";
                CREATE UNIQUE INDEX "IX_TradeMarkets_SectorId_Hex_Mode"
                    ON "TradeMarkets" ("SectorId", "Hex", "Mode");

                DROP INDEX "IX_TransportMarkets_Sector_Hex_Kind";
                DELETE FROM "TransportMarkets";
                ALTER TABLE "TransportMarkets" ADD COLUMN "SectorId" INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE "TransportMarkets" DROP COLUMN "Sector";
                CREATE UNIQUE INDEX "IX_TransportMarkets_SectorId_Hex_Kind"
                    ON "TransportMarkets" ("SectorId", "Hex", "Kind");
                """
            );
        }
    }
}
