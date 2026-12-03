using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MTU.Core.Data.Migrations.ChartedSpace
{
    /// <summary>Replaces the row IDs of sectors, subsectors and systems with natural keys: a sector
    /// is keyed by its abbreviation, a subsector by sector abbreviation and letter, and a system by
    /// sector abbreviation and hex. The other sector tables keep their own row IDs and refer to
    /// their sector by abbreviation. SQLite cannot change a primary key in place, so each table is
    /// rebuilt and its rows copied across. A sector without an abbreviation, or one whose
    /// abbreviation another sector already has (the M1105 one is kept), is dropped with its
    /// contents; it can be downloaded again. LegacySectorIds keeps the old sector IDs so that a
    /// campaign file from before sectors were named by abbreviation can still be converted.</summary>
    public partial class ChartedSpaceNaturalKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE TABLE "LegacySectorIds" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_LegacySectorIds" PRIMARY KEY,
                    "Abbreviation" TEXT NOT NULL);
                INSERT INTO "LegacySectorIds" ("Id", "Abbreviation")
                    SELECT s."Id", s."Abbreviation" FROM "Sectors" s
                    WHERE s."Abbreviation" IS NOT NULL AND s."Abbreviation" <> ''
                        AND s."Id" = (
                            SELECT o."Id" FROM "Sectors" o
                            WHERE o."Abbreviation" = s."Abbreviation" COLLATE NOCASE
                            ORDER BY (o."Milieu" <> 'M1105'), o."Id" LIMIT 1);

                CREATE TABLE "Sectors_new" (
                    "Abbreviation" TEXT NOT NULL CONSTRAINT "PK_Sectors" PRIMARY KEY,
                    "X" INTEGER NOT NULL,
                    "Y" INTEGER NOT NULL,
                    "Milieu" TEXT NOT NULL,
                    "Name" TEXT NOT NULL,
                    "Tags" TEXT NULL,
                    "Credits" TEXT NULL,
                    "Source" TEXT NULL,
                    "DataImportedUtc" TEXT NULL,
                    "Stylesheet" TEXT NULL);
                INSERT INTO "Sectors_new" ("Abbreviation", "X", "Y", "Milieu", "Name", "Tags",
                        "Credits", "Source", "DataImportedUtc", "Stylesheet")
                    SELECT k."Abbreviation", s."X", s."Y", s."Milieu", s."Name", s."Tags",
                        s."Credits", s."Source", s."DataImportedUtc", s."Stylesheet"
                    FROM "Sectors" s JOIN "LegacySectorIds" k ON k."Id" = s."Id";

                CREATE TABLE "SectorNames_new" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_SectorNames" PRIMARY KEY AUTOINCREMENT,
                    "SectorAbbreviation" TEXT NOT NULL,
                    "Text" TEXT NOT NULL,
                    "Lang" TEXT NULL,
                    "Source" TEXT NULL,
                    CONSTRAINT "FK_SectorNames_Sectors_SectorAbbreviation"
                        FOREIGN KEY ("SectorAbbreviation")
                        REFERENCES "Sectors_new" ("Abbreviation") ON DELETE CASCADE);
                INSERT INTO "SectorNames_new" ("Id", "SectorAbbreviation", "Text", "Lang", "Source")
                    SELECT c."Id", k."Abbreviation", c."Text", c."Lang", c."Source"
                    FROM "SectorNames" c JOIN "LegacySectorIds" k ON k."Id" = c."SectorId";

                CREATE TABLE "Subsectors_new" (
                    "SectorAbbreviation" TEXT NOT NULL,
                    "Letter" TEXT NOT NULL,
                    "Name" TEXT NOT NULL,
                    CONSTRAINT "PK_Subsectors" PRIMARY KEY ("SectorAbbreviation", "Letter"),
                    CONSTRAINT "FK_Subsectors_Sectors_SectorAbbreviation"
                        FOREIGN KEY ("SectorAbbreviation")
                        REFERENCES "Sectors_new" ("Abbreviation") ON DELETE CASCADE);
                INSERT INTO "Subsectors_new" ("SectorAbbreviation", "Letter", "Name")
                    SELECT k."Abbreviation", c."Letter", c."Name"
                    FROM "Subsectors" c JOIN "LegacySectorIds" k ON k."Id" = c."SectorId";

                CREATE TABLE "Allegiances_new" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_Allegiances" PRIMARY KEY AUTOINCREMENT,
                    "SectorAbbreviation" TEXT NOT NULL,
                    "Code" TEXT NOT NULL,
                    "Name" TEXT NOT NULL,
                    "Base" TEXT NULL,
                    "ShortName" TEXT NULL,
                    CONSTRAINT "FK_Allegiances_Sectors_SectorAbbreviation"
                        FOREIGN KEY ("SectorAbbreviation")
                        REFERENCES "Sectors_new" ("Abbreviation") ON DELETE CASCADE);
                INSERT INTO "Allegiances_new" ("Id", "SectorAbbreviation", "Code", "Name", "Base",
                        "ShortName")
                    SELECT c."Id", k."Abbreviation", c."Code", c."Name", c."Base", c."ShortName"
                    FROM "Allegiances" c JOIN "LegacySectorIds" k ON k."Id" = c."SectorId";

                CREATE TABLE "Systems_new" (
                    "SectorAbbreviation" TEXT NOT NULL,
                    "Hex" TEXT NOT NULL,
                    "SubsectorLetter" TEXT NOT NULL,
                    "RelX" INTEGER NOT NULL,
                    "RelY" INTEGER NOT NULL,
                    "Name" TEXT NOT NULL,
                    "Uwp" TEXT NOT NULL,
                    "Remarks" TEXT NOT NULL,
                    "Ix" TEXT NOT NULL,
                    "Ex" TEXT NOT NULL,
                    "Cx" TEXT NOT NULL,
                    "N" TEXT NOT NULL,
                    "B" TEXT NOT NULL,
                    "Z" TEXT NOT NULL,
                    "Pbg" TEXT NOT NULL,
                    "W" TEXT NOT NULL,
                    "A" TEXT NOT NULL,
                    "Stellar" TEXT NOT NULL,
                    CONSTRAINT "PK_Systems" PRIMARY KEY ("SectorAbbreviation", "Hex"),
                    CONSTRAINT "FK_Systems_Sectors_SectorAbbreviation"
                        FOREIGN KEY ("SectorAbbreviation")
                        REFERENCES "Sectors_new" ("Abbreviation") ON DELETE CASCADE);
                INSERT INTO "Systems_new" ("SectorAbbreviation", "Hex", "SubsectorLetter", "RelX",
                        "RelY", "Name", "Uwp", "Remarks", "Ix", "Ex", "Cx", "N", "B", "Z", "Pbg",
                        "W", "A", "Stellar")
                    SELECT k."Abbreviation", c."Hex", c."SubsectorLetter", c."RelX", c."RelY",
                        c."Name", c."Uwp", c."Remarks", c."Ix", c."Ex", c."Cx", c."N", c."B", c."Z",
                        c."Pbg", c."W", c."A", c."Stellar"
                    FROM "Systems" c JOIN "LegacySectorIds" k ON k."Id" = c."SectorId";

                CREATE TABLE "Borders_new" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_Borders" PRIMARY KEY AUTOINCREMENT,
                    "SectorAbbreviation" TEXT NOT NULL,
                    "Path" TEXT NOT NULL,
                    "Allegiance" TEXT NULL,
                    "Color" TEXT NULL,
                    "Style" TEXT NULL,
                    "RawJson" TEXT NOT NULL,
                    CONSTRAINT "FK_Borders_Sectors_SectorAbbreviation"
                        FOREIGN KEY ("SectorAbbreviation")
                        REFERENCES "Sectors_new" ("Abbreviation") ON DELETE CASCADE);
                INSERT INTO "Borders_new" ("Id", "SectorAbbreviation", "Path", "Allegiance", "Color",
                        "Style", "RawJson")
                    SELECT c."Id", k."Abbreviation", c."Path", c."Allegiance", c."Color", c."Style",
                        c."RawJson"
                    FROM "Borders" c JOIN "LegacySectorIds" k ON k."Id" = c."SectorId";

                CREATE TABLE "Routes_new" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_Routes" PRIMARY KEY AUTOINCREMENT,
                    "SectorAbbreviation" TEXT NOT NULL,
                    "Start" TEXT NOT NULL,
                    "End" TEXT NOT NULL,
                    "StartOffsetX" INTEGER NOT NULL,
                    "StartOffsetY" INTEGER NOT NULL,
                    "EndOffsetX" INTEGER NOT NULL,
                    "EndOffsetY" INTEGER NOT NULL,
                    "Allegiance" TEXT NULL,
                    "Type" TEXT NULL,
                    "Color" TEXT NULL,
                    "Style" TEXT NULL,
                    "Width" REAL NULL,
                    "RawJson" TEXT NOT NULL,
                    CONSTRAINT "FK_Routes_Sectors_SectorAbbreviation"
                        FOREIGN KEY ("SectorAbbreviation")
                        REFERENCES "Sectors_new" ("Abbreviation") ON DELETE CASCADE);
                INSERT INTO "Routes_new" ("Id", "SectorAbbreviation", "Start", "End", "StartOffsetX",
                        "StartOffsetY", "EndOffsetX", "EndOffsetY", "Allegiance", "Type", "Color",
                        "Style", "Width", "RawJson")
                    SELECT c."Id", k."Abbreviation", c."Start", c."End", c."StartOffsetX",
                        c."StartOffsetY", c."EndOffsetX", c."EndOffsetY", c."Allegiance", c."Type",
                        c."Color", c."Style", c."Width", c."RawJson"
                    FROM "Routes" c JOIN "LegacySectorIds" k ON k."Id" = c."SectorId";

                DROP TABLE "SectorNames";
                DROP TABLE "Subsectors";
                DROP TABLE "Allegiances";
                DROP TABLE "Systems";
                DROP TABLE "Borders";
                DROP TABLE "Routes";
                DROP TABLE "Sectors";

                ALTER TABLE "Sectors_new" RENAME TO "Sectors";
                ALTER TABLE "SectorNames_new" RENAME TO "SectorNames";
                ALTER TABLE "Subsectors_new" RENAME TO "Subsectors";
                ALTER TABLE "Allegiances_new" RENAME TO "Allegiances";
                ALTER TABLE "Systems_new" RENAME TO "Systems";
                ALTER TABLE "Borders_new" RENAME TO "Borders";
                ALTER TABLE "Routes_new" RENAME TO "Routes";

                CREATE UNIQUE INDEX "IX_Sectors_Milieu_X_Y" ON "Sectors" ("Milieu", "X", "Y");
                CREATE INDEX "IX_Sectors_Name" ON "Sectors" ("Name");
                CREATE INDEX "IX_SectorNames_SectorAbbreviation"
                    ON "SectorNames" ("SectorAbbreviation");
                CREATE UNIQUE INDEX "IX_Allegiances_SectorAbbreviation_Code"
                    ON "Allegiances" ("SectorAbbreviation", "Code");
                CREATE INDEX "IX_Systems_Name" ON "Systems" ("Name");
                CREATE INDEX "IX_Borders_SectorAbbreviation" ON "Borders" ("SectorAbbreviation");
                CREATE INDEX "IX_Routes_SectorAbbreviation" ON "Routes" ("SectorAbbreviation");
                """
            );
        }

        /// <summary>Goes back to row IDs. A sector gets the ID it had before, from LegacySectorIds,
        /// or a new one; subsectors and systems are numbered again, as a sector refresh already
        /// did.</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                CREATE TABLE "Sectors_old" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_Sectors" PRIMARY KEY AUTOINCREMENT,
                    "X" INTEGER NOT NULL,
                    "Y" INTEGER NOT NULL,
                    "Milieu" TEXT NOT NULL,
                    "Name" TEXT NOT NULL,
                    "Abbreviation" TEXT NULL,
                    "Tags" TEXT NULL,
                    "Credits" TEXT NULL,
                    "Source" TEXT NULL,
                    "DataImportedUtc" TEXT NULL,
                    "Stylesheet" TEXT NULL);
                INSERT INTO "Sectors_old" ("Id", "X", "Y", "Milieu", "Name", "Abbreviation", "Tags",
                        "Credits", "Source", "DataImportedUtc", "Stylesheet")
                    SELECT k."Id", s."X", s."Y", s."Milieu", s."Name", s."Abbreviation", s."Tags",
                        s."Credits", s."Source", s."DataImportedUtc", s."Stylesheet"
                    FROM "Sectors" s JOIN "LegacySectorIds" k ON k."Abbreviation" = s."Abbreviation";
                INSERT INTO "Sectors_old" ("X", "Y", "Milieu", "Name", "Abbreviation", "Tags",
                        "Credits", "Source", "DataImportedUtc", "Stylesheet")
                    SELECT s."X", s."Y", s."Milieu", s."Name", s."Abbreviation", s."Tags",
                        s."Credits", s."Source", s."DataImportedUtc", s."Stylesheet"
                    FROM "Sectors" s
                    WHERE s."Abbreviation" NOT IN (SELECT "Abbreviation" FROM "LegacySectorIds")
                    ORDER BY s."Abbreviation";

                CREATE TABLE "SectorNames_old" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_SectorNames" PRIMARY KEY AUTOINCREMENT,
                    "SectorId" INTEGER NOT NULL,
                    "Text" TEXT NOT NULL,
                    "Lang" TEXT NULL,
                    "Source" TEXT NULL,
                    CONSTRAINT "FK_SectorNames_Sectors_SectorId" FOREIGN KEY ("SectorId")
                        REFERENCES "Sectors_old" ("Id") ON DELETE CASCADE);
                INSERT INTO "SectorNames_old" ("Id", "SectorId", "Text", "Lang", "Source")
                    SELECT c."Id", s."Id", c."Text", c."Lang", c."Source"
                    FROM "SectorNames" c
                    JOIN "Sectors_old" s ON s."Abbreviation" = c."SectorAbbreviation";

                CREATE TABLE "Subsectors_old" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_Subsectors" PRIMARY KEY AUTOINCREMENT,
                    "SectorId" INTEGER NOT NULL,
                    "Letter" TEXT NOT NULL,
                    "Name" TEXT NOT NULL,
                    CONSTRAINT "FK_Subsectors_Sectors_SectorId" FOREIGN KEY ("SectorId")
                        REFERENCES "Sectors_old" ("Id") ON DELETE CASCADE);
                INSERT INTO "Subsectors_old" ("SectorId", "Letter", "Name")
                    SELECT s."Id", c."Letter", c."Name"
                    FROM "Subsectors" c
                    JOIN "Sectors_old" s ON s."Abbreviation" = c."SectorAbbreviation"
                    ORDER BY s."Id", c."Letter";

                CREATE TABLE "Allegiances_old" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_Allegiances" PRIMARY KEY AUTOINCREMENT,
                    "SectorId" INTEGER NOT NULL,
                    "Code" TEXT NOT NULL,
                    "Name" TEXT NOT NULL,
                    "Base" TEXT NULL,
                    "ShortName" TEXT NULL,
                    CONSTRAINT "FK_Allegiances_Sectors_SectorId" FOREIGN KEY ("SectorId")
                        REFERENCES "Sectors_old" ("Id") ON DELETE CASCADE);
                INSERT INTO "Allegiances_old" ("Id", "SectorId", "Code", "Name", "Base", "ShortName")
                    SELECT c."Id", s."Id", c."Code", c."Name", c."Base", c."ShortName"
                    FROM "Allegiances" c
                    JOIN "Sectors_old" s ON s."Abbreviation" = c."SectorAbbreviation";

                CREATE TABLE "Systems_old" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_Systems" PRIMARY KEY AUTOINCREMENT,
                    "SectorId" INTEGER NOT NULL,
                    "SubsectorLetter" TEXT NOT NULL,
                    "Hex" TEXT NOT NULL,
                    "RelX" INTEGER NOT NULL,
                    "RelY" INTEGER NOT NULL,
                    "Name" TEXT NOT NULL,
                    "Uwp" TEXT NOT NULL,
                    "Remarks" TEXT NOT NULL,
                    "Ix" TEXT NOT NULL,
                    "Ex" TEXT NOT NULL,
                    "Cx" TEXT NOT NULL,
                    "N" TEXT NOT NULL,
                    "B" TEXT NOT NULL,
                    "Z" TEXT NOT NULL,
                    "Pbg" TEXT NOT NULL,
                    "W" TEXT NOT NULL,
                    "A" TEXT NOT NULL,
                    "Stellar" TEXT NOT NULL,
                    CONSTRAINT "FK_Systems_Sectors_SectorId" FOREIGN KEY ("SectorId")
                        REFERENCES "Sectors_old" ("Id") ON DELETE CASCADE);
                INSERT INTO "Systems_old" ("SectorId", "SubsectorLetter", "Hex", "RelX", "RelY",
                        "Name", "Uwp", "Remarks", "Ix", "Ex", "Cx", "N", "B", "Z", "Pbg", "W", "A",
                        "Stellar")
                    SELECT s."Id", c."SubsectorLetter", c."Hex", c."RelX", c."RelY", c."Name",
                        c."Uwp", c."Remarks", c."Ix", c."Ex", c."Cx", c."N", c."B", c."Z", c."Pbg",
                        c."W", c."A", c."Stellar"
                    FROM "Systems" c
                    JOIN "Sectors_old" s ON s."Abbreviation" = c."SectorAbbreviation"
                    ORDER BY s."Id", c."Hex";

                CREATE TABLE "Borders_old" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_Borders" PRIMARY KEY AUTOINCREMENT,
                    "SectorId" INTEGER NOT NULL,
                    "Path" TEXT NOT NULL,
                    "Allegiance" TEXT NULL,
                    "Color" TEXT NULL,
                    "Style" TEXT NULL,
                    "RawJson" TEXT NOT NULL,
                    CONSTRAINT "FK_Borders_Sectors_SectorId" FOREIGN KEY ("SectorId")
                        REFERENCES "Sectors_old" ("Id") ON DELETE CASCADE);
                INSERT INTO "Borders_old" ("Id", "SectorId", "Path", "Allegiance", "Color", "Style",
                        "RawJson")
                    SELECT c."Id", s."Id", c."Path", c."Allegiance", c."Color", c."Style",
                        c."RawJson"
                    FROM "Borders" c
                    JOIN "Sectors_old" s ON s."Abbreviation" = c."SectorAbbreviation";

                CREATE TABLE "Routes_old" (
                    "Id" INTEGER NOT NULL CONSTRAINT "PK_Routes" PRIMARY KEY AUTOINCREMENT,
                    "SectorId" INTEGER NOT NULL,
                    "Start" TEXT NOT NULL,
                    "End" TEXT NOT NULL,
                    "StartOffsetX" INTEGER NOT NULL,
                    "StartOffsetY" INTEGER NOT NULL,
                    "EndOffsetX" INTEGER NOT NULL,
                    "EndOffsetY" INTEGER NOT NULL,
                    "Allegiance" TEXT NULL,
                    "Type" TEXT NULL,
                    "Color" TEXT NULL,
                    "Style" TEXT NULL,
                    "Width" REAL NULL,
                    "RawJson" TEXT NOT NULL,
                    CONSTRAINT "FK_Routes_Sectors_SectorId" FOREIGN KEY ("SectorId")
                        REFERENCES "Sectors_old" ("Id") ON DELETE CASCADE);
                INSERT INTO "Routes_old" ("Id", "SectorId", "Start", "End", "StartOffsetX",
                        "StartOffsetY", "EndOffsetX", "EndOffsetY", "Allegiance", "Type", "Color",
                        "Style", "Width", "RawJson")
                    SELECT c."Id", s."Id", c."Start", c."End", c."StartOffsetX", c."StartOffsetY",
                        c."EndOffsetX", c."EndOffsetY", c."Allegiance", c."Type", c."Color",
                        c."Style", c."Width", c."RawJson"
                    FROM "Routes" c
                    JOIN "Sectors_old" s ON s."Abbreviation" = c."SectorAbbreviation";

                DROP TABLE "SectorNames";
                DROP TABLE "Subsectors";
                DROP TABLE "Allegiances";
                DROP TABLE "Systems";
                DROP TABLE "Borders";
                DROP TABLE "Routes";
                DROP TABLE "Sectors";
                DROP TABLE "LegacySectorIds";

                ALTER TABLE "Sectors_old" RENAME TO "Sectors";
                ALTER TABLE "SectorNames_old" RENAME TO "SectorNames";
                ALTER TABLE "Subsectors_old" RENAME TO "Subsectors";
                ALTER TABLE "Allegiances_old" RENAME TO "Allegiances";
                ALTER TABLE "Systems_old" RENAME TO "Systems";
                ALTER TABLE "Borders_old" RENAME TO "Borders";
                ALTER TABLE "Routes_old" RENAME TO "Routes";

                CREATE UNIQUE INDEX "IX_Allegiances_SectorId_Code"
                    ON "Allegiances" ("SectorId", "Code");
                CREATE INDEX "IX_Borders_SectorId" ON "Borders" ("SectorId");
                CREATE INDEX "IX_Routes_SectorId" ON "Routes" ("SectorId");
                CREATE INDEX "IX_SectorNames_SectorId" ON "SectorNames" ("SectorId");
                CREATE UNIQUE INDEX "IX_Sectors_Milieu_X_Y" ON "Sectors" ("Milieu", "X", "Y");
                CREATE INDEX "IX_Sectors_Name" ON "Sectors" ("Name");
                CREATE UNIQUE INDEX "IX_Subsectors_SectorId_Letter"
                    ON "Subsectors" ("SectorId", "Letter");
                CREATE INDEX "IX_Systems_Name" ON "Systems" ("Name");
                CREATE UNIQUE INDEX "IX_Systems_SectorId_Hex" ON "Systems" ("SectorId", "Hex");
                """
            );
        }
    }
}
