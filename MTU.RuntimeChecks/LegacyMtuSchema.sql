CREATE TABLE "Allegiances" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Allegiances" PRIMARY KEY AUTOINCREMENT,
    "SectorId" INTEGER NOT NULL,
    "Code" TEXT NOT NULL,
    "Name" TEXT NOT NULL, "Base" TEXT NULL, "ShortName" TEXT NULL,
    CONSTRAINT "FK_Allegiances_Sectors_SectorId" FOREIGN KEY ("SectorId") REFERENCES "Sectors" ("Id") ON DELETE CASCADE
);
CREATE TABLE "AnimalAttacks" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_AnimalAttacks" PRIMARY KEY AUTOINCREMENT,
    "CharacterId" INTEGER NOT NULL,
    "Name" TEXT NOT NULL,
    "Damage" TEXT NOT NULL,
    CONSTRAINT "FK_AnimalAttacks_Animals_CharacterId" FOREIGN KEY ("CharacterId") REFERENCES "Animals" ("CharacterId") ON DELETE CASCADE
);
CREATE TABLE "Animals" (
    "CharacterId" INTEGER NOT NULL CONSTRAINT "PK_Animals" PRIMARY KEY,
    "Hits" INTEGER NOT NULL,
    "AnimalType" TEXT NOT NULL,
    "Behaviour" TEXT NOT NULL,
    "Traits" TEXT NOT NULL, "Description" TEXT NOT NULL DEFAULT '', "Shared" INTEGER NOT NULL DEFAULT 0,
    CONSTRAINT "FK_Animals_Characters_CharacterId" FOREIGN KEY ("CharacterId") REFERENCES "Characters" ("Id") ON DELETE CASCADE
);
CREATE TABLE "Borders" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Borders" PRIMARY KEY AUTOINCREMENT,
    "SectorId" INTEGER NOT NULL,
    "Path" TEXT NOT NULL,
    "Allegiance" TEXT NULL,
    "Color" TEXT NULL,
    "Style" TEXT NULL,
    "RawJson" TEXT NOT NULL,
    CONSTRAINT "FK_Borders_Sectors_SectorId" FOREIGN KEY ("SectorId") REFERENCES "Sectors" ("Id") ON DELETE CASCADE
);
CREATE TABLE "Campaigns" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Campaigns" PRIMARY KEY AUTOINCREMENT,
    "Name" TEXT NOT NULL,
    "Day" INTEGER NOT NULL,
    "Year" INTEGER NOT NULL,
    "LocationSectorId" INTEGER NULL,
    "LocationHex" TEXT NULL,
    "IsActive" INTEGER NOT NULL
);
CREATE TABLE "CareerTerms" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_CareerTerms" PRIMARY KEY AUTOINCREMENT,
    "CharacterId" INTEGER NOT NULL,
    "Sequence" INTEGER NOT NULL,
    "Service" TEXT NOT NULL,
    "SurvivalCheck" INTEGER NOT NULL,
    "AdvancementCheck" INTEGER NOT NULL,
    "CommissionCheck" INTEGER NOT NULL,
    "Notes" TEXT NOT NULL,
    CONSTRAINT "FK_CareerTerms_Characters_CharacterId" FOREIGN KEY ("CharacterId") REFERENCES "Characters" ("Id") ON DELETE CASCADE
);
CREATE TABLE "CharacterEquipment" (
    "CharacterId" INTEGER NOT NULL,
    "EquipmentId" INTEGER NOT NULL, "Fof" INTEGER NOT NULL DEFAULT 0, "HolographicSight" INTEGER NOT NULL DEFAULT 0, "LaserSight" INTEGER NOT NULL DEFAULT 0, "Phud" INTEGER NOT NULL DEFAULT 0, "Quantity" INTEGER NOT NULL DEFAULT 1, "Scope" INTEGER NOT NULL DEFAULT 0, "SmartTracker" INTEGER NOT NULL DEFAULT 0, "TargetingSystem" INTEGER NOT NULL DEFAULT 0, "Equipped" INTEGER NOT NULL DEFAULT 0, "XRayOutliningAid" INTEGER NOT NULL DEFAULT 0,
    CONSTRAINT "PK_TravellerEquipment" PRIMARY KEY ("CharacterId", "EquipmentId"),
    CONSTRAINT "FK_TravellerEquipment_Equipment_EquipmentId" FOREIGN KEY ("EquipmentId") REFERENCES "Equipment" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_TravellerEquipment_Travellers_TravellerId" FOREIGN KEY ("CharacterId") REFERENCES "Characters" ("Id") ON DELETE CASCADE
);
CREATE TABLE "CharacterInjuryTolerances" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_CharacterInjuryTolerances" PRIMARY KEY AUTOINCREMENT,
    "CharacterId" INTEGER NOT NULL,
    "Sequence" INTEGER NOT NULL,
    "Tolerance" INTEGER NOT NULL,
    CONSTRAINT "FK_CharacterInjuryTolerances_Characters_CharacterId" FOREIGN KEY ("CharacterId") REFERENCES "Characters" ("Id") ON DELETE CASCADE
);
CREATE TABLE "CharacterSkills" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_TravellerSkills" PRIMARY KEY AUTOINCREMENT,
    "CharacterId" INTEGER NOT NULL,
    "Name" TEXT COLLATE NOCASE NOT NULL,
    "Level" INTEGER NOT NULL,
    CONSTRAINT "FK_TravellerSkills_Travellers_TravellerId" FOREIGN KEY ("CharacterId") REFERENCES "Characters" ("Id") ON DELETE CASCADE
);
CREATE TABLE "Characters" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Travellers" PRIMARY KEY AUTOINCREMENT,
    "CampaignId" INTEGER NOT NULL,
    "NaturalDr" INTEGER NOT NULL,
    "PlayerName" TEXT NOT NULL,
    "Race" TEXT NOT NULL,
    "TokenImage" BLOB NULL,
    "Name" TEXT NOT NULL,
    "Upp" TEXT NOT NULL, "Inactive" INTEGER NOT NULL DEFAULT 0, "IsNpc" INTEGER NOT NULL DEFAULT 0, "Speed" INTEGER NOT NULL DEFAULT 6, "IsAnimal" INTEGER NOT NULL DEFAULT 0, "Description" TEXT NOT NULL DEFAULT '', "Birthday" INTEGER NOT NULL DEFAULT 1, "VisualDistance" INTEGER NOT NULL DEFAULT 0,
    CONSTRAINT "FK_Travellers_Campaigns_CampaignId" FOREIGN KEY ("CampaignId") REFERENCES "Campaigns" ("Id") ON DELETE CASCADE
);
CREATE TABLE "CoverProtections" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_CoverProtections" PRIMARY KEY AUTOINCREMENT,
    "Name" TEXT COLLATE NOCASE NOT NULL,
    "Protection" INTEGER NOT NULL,
    "Hits" INTEGER NOT NULL,
    CONSTRAINT "CK_CoverProtections_Hits" CHECK (Hits > 0),
    CONSTRAINT "CK_CoverProtections_Protection" CHECK (Protection >= 0)
);
CREATE TABLE "Equipment" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Equipment" PRIMARY KEY AUTOINCREMENT,
    "Cost" TEXT NOT NULL,
    "Damage" TEXT NOT NULL,
    "Kg" TEXT NOT NULL,
    "Kind" INTEGER NOT NULL,
    "MagCost" TEXT NOT NULL,
    "Magazine" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "Notes" TEXT NOT NULL,
    "Protection" INTEGER NOT NULL,
    "ProtectionE" INTEGER NULL,
    "ProtectionK" INTEGER NULL,
    "ProtectionL" INTEGER NULL,
    "ProtectionP" INTEGER NULL,
    "Rad" INTEGER NOT NULL,
    "Range" REAL NOT NULL,
    "RequiredSkill" TEXT NULL,
    "Tl" INTEGER NOT NULL,
    "Traits" TEXT NOT NULL
);
CREATE TABLE "NPCs" (
    "CharacterId" INTEGER NOT NULL CONSTRAINT "PK_PatronsAndEnemies" PRIMARY KEY,
    "Occupation" TEXT NOT NULL,
    "Gender" TEXT NOT NULL,
    "Quirks1" TEXT NOT NULL,
    "Quirks2" TEXT NOT NULL,
    "SkillLevel" INTEGER NOT NULL, "Age" INTEGER NULL, "Type" INTEGER NOT NULL DEFAULT 0,
    CONSTRAINT "FK_PatronsAndEnemies_Travellers_TravellerId" FOREIGN KEY ("CharacterId") REFERENCES "Characters" ("Id") ON DELETE CASCADE
);
CREATE TABLE "Routes" (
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
    CONSTRAINT "FK_Routes_Sectors_SectorId" FOREIGN KEY ("SectorId") REFERENCES "Sectors" ("Id") ON DELETE CASCADE
);
CREATE TABLE "SceneTokens" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_SceneTokens" PRIMARY KEY AUTOINCREMENT,
    "SceneId" INTEGER NOT NULL,
    "CharacterId" INTEGER NOT NULL,
    "Name" TEXT NOT NULL,
    "InstanceNumber" INTEGER NULL,
    "IsVisible" INTEGER NOT NULL DEFAULT 1,
    "Column" INTEGER NULL,
    "Row" INTEGER NULL, "HasCustomName" INTEGER NOT NULL DEFAULT 0,
    CONSTRAINT "CK_SceneTokens_Position" CHECK (("Column" IS NULL AND "Row" IS NULL) OR ("Column" IS NOT NULL AND "Row" IS NOT NULL AND "Column" >= 0 AND "Row" >= 0)),
    CONSTRAINT "FK_SceneTokens_Scenes_SceneId" FOREIGN KEY ("SceneId") REFERENCES "Scenes" ("Id") ON DELETE CASCADE,
    CONSTRAINT "FK_SceneTokens_Characters_CharacterId" FOREIGN KEY ("CharacterId") REFERENCES "Characters" ("Id") ON DELETE CASCADE
);
CREATE TABLE "Scenes" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Scenes" PRIMARY KEY AUTOINCREMENT,
    "CampaignId" INTEGER NOT NULL,
    "Name" TEXT NOT NULL,
    "Image" BLOB NOT NULL,
    "ContentType" TEXT NOT NULL,
    "GridSize" INTEGER NOT NULL,
    "GridColour" TEXT NOT NULL,
    "GridOpacity" INTEGER NOT NULL,
    "GridlineWidth" REAL NOT NULL,
    "Revision" INTEGER NOT NULL, "EncounterState" TEXT NULL, "FogState" TEXT NULL, "FogEnabled" INTEGER NOT NULL DEFAULT 0, "PolygonState" TEXT NULL, "AmbientVisualDistance" INTEGER NOT NULL DEFAULT 0,
    CONSTRAINT "FK_Scenes_Campaigns_CampaignId" FOREIGN KEY ("CampaignId") REFERENCES "Campaigns" ("Id") ON DELETE CASCADE
);
CREATE TABLE "SectorNames" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_SectorNames" PRIMARY KEY AUTOINCREMENT,
    "SectorId" INTEGER NOT NULL,
    "Text" TEXT NOT NULL,
    "Lang" TEXT NULL,
    "Source" TEXT NULL,
    CONSTRAINT "FK_SectorNames_Sectors_SectorId" FOREIGN KEY ("SectorId") REFERENCES "Sectors" ("Id") ON DELETE CASCADE
);
CREATE TABLE "SectorRefreshState" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_SectorRefreshState" PRIMARY KEY AUTOINCREMENT,
    "LastRefreshUtc" TEXT NOT NULL
);
CREATE TABLE "Sectors" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Sectors" PRIMARY KEY AUTOINCREMENT,
    "X" INTEGER NOT NULL,
    "Y" INTEGER NOT NULL,
    "Milieu" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "Abbreviation" TEXT NULL,
    "Tags" TEXT NULL,
    "Credits" TEXT NULL,
    "Source" TEXT NULL,
    "DataImportedUtc" TEXT NULL
, "Stylesheet" TEXT NULL);
CREATE TABLE "StarshipSystems" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_StarshipSystems" PRIMARY KEY AUTOINCREMENT,
    "StarshipId" INTEGER NOT NULL,
    "Type" INTEGER NOT NULL,
    "Sequence" INTEGER NOT NULL,
    "Description" TEXT NOT NULL,
    "Displacement" TEXT NOT NULL,
    "Cost" TEXT NOT NULL,
    "PowerRequirement" TEXT NOT NULL,
    "Rating" INTEGER NOT NULL,
    CONSTRAINT "FK_StarshipSystems_Starships_StarshipId" FOREIGN KEY ("StarshipId") REFERENCES "Starships" ("Id") ON DELETE CASCADE
);
CREATE TABLE "Starships" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Starships" PRIMARY KEY AUTOINCREMENT,
    "CampaignId" INTEGER NOT NULL,
    "Name" TEXT NOT NULL,
    "TechLevel" INTEGER NOT NULL,
    "Displacement" INTEGER NOT NULL,
    "DamageTaken" INTEGER NOT NULL,
    "PurchaseCost" TEXT NOT NULL,
    "MaintenanceCost" TEXT NOT NULL,
    "Crew" TEXT NOT NULL,
    "Equipped" INTEGER NOT NULL, "Classification" TEXT NOT NULL DEFAULT '', "Prototype" INTEGER NOT NULL DEFAULT 0,
    CONSTRAINT "FK_Starships_Campaigns_CampaignId" FOREIGN KEY ("CampaignId") REFERENCES "Campaigns" ("Id") ON DELETE CASCADE
);
CREATE TABLE "Subsectors" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_Subsectors" PRIMARY KEY AUTOINCREMENT,
    "SectorId" INTEGER NOT NULL,
    "Letter" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    CONSTRAINT "FK_Subsectors_Sectors_SectorId" FOREIGN KEY ("SectorId") REFERENCES "Sectors" ("Id") ON DELETE CASCADE
);
CREATE TABLE "Systems" (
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
    CONSTRAINT "FK_Systems_Sectors_SectorId" FOREIGN KEY ("SectorId") REFERENCES "Sectors" ("Id") ON DELETE CASCADE
);
CREATE TABLE "TradeMarkets" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_TradeMarkets" PRIMARY KEY AUTOINCREMENT,
    "SectorId" INTEGER NOT NULL,
    "Hex" TEXT NOT NULL,
    "Mode" TEXT NOT NULL,
    "ResultJson" TEXT NOT NULL,
    CONSTRAINT "FK_TradeMarkets_Sectors_SectorId" FOREIGN KEY ("SectorId") REFERENCES "Sectors" ("Id") ON DELETE CASCADE
);
CREATE TABLE "TransportMarkets" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_TransportMarkets" PRIMARY KEY AUTOINCREMENT,
    "SectorId" INTEGER NOT NULL,
    "Hex" TEXT NOT NULL,
    "Kind" TEXT NOT NULL,
    "ResultJson" TEXT NOT NULL,
    CONSTRAINT "FK_TransportMarkets_Sectors_SectorId" FOREIGN KEY ("SectorId") REFERENCES "Sectors" ("Id") ON DELETE CASCADE
);
CREATE TABLE "__EFMigrationsHistory" (
    "MigrationId" TEXT NOT NULL CONSTRAINT "PK___EFMigrationsHistory" PRIMARY KEY,
    "ProductVersion" TEXT NOT NULL
);
CREATE UNIQUE INDEX "IX_Allegiances_SectorId_Code" ON "Allegiances" ("SectorId", "Code");
CREATE INDEX "IX_AnimalAttacks_CharacterId" ON "AnimalAttacks" ("CharacterId");
CREATE INDEX "IX_Borders_SectorId" ON "Borders" ("SectorId");
CREATE UNIQUE INDEX "IX_Campaigns_IsActive" ON "Campaigns" ("IsActive") WHERE "IsActive" = 1;
CREATE INDEX "IX_CareerTerms_CharacterId_Sequence" ON "CareerTerms" ("CharacterId", "Sequence");
CREATE INDEX "IX_CharacterEquipment_EquipmentId" ON "CharacterEquipment" ("EquipmentId");
CREATE INDEX "IX_CharacterInjuryTolerances_CharacterId_Sequence" ON "CharacterInjuryTolerances" ("CharacterId", "Sequence");
CREATE UNIQUE INDEX "IX_CharacterSkills_CharacterId_Name" ON "CharacterSkills" ("CharacterId", "Name");
CREATE INDEX "IX_Characters_CampaignId_Name" ON "Characters" ("CampaignId", "Name");
CREATE UNIQUE INDEX "IX_CoverProtections_Name" ON "CoverProtections" ("Name");
CREATE UNIQUE INDEX "IX_Equipment_Kind_Name_Tl" ON "Equipment" ("Kind", "Name", "Tl");
CREATE INDEX "IX_Routes_SectorId" ON "Routes" ("SectorId");
CREATE INDEX "IX_SceneTokens_CharacterId" ON "SceneTokens" ("CharacterId");
CREATE UNIQUE INDEX "IX_SceneTokens_SceneId_CharacterId" ON "SceneTokens" ("SceneId", "CharacterId") WHERE "InstanceNumber" IS NULL;
CREATE UNIQUE INDEX "IX_SceneTokens_SceneId_CharacterId_InstanceNumber" ON "SceneTokens" ("SceneId", "CharacterId", "InstanceNumber");
CREATE INDEX "IX_Scenes_CampaignId" ON "Scenes" ("CampaignId");
CREATE INDEX "IX_SectorNames_SectorId" ON "SectorNames" ("SectorId");
CREATE UNIQUE INDEX "IX_Sectors_Milieu_X_Y" ON "Sectors" ("Milieu", "X", "Y");
CREATE INDEX "IX_Sectors_Name" ON "Sectors" ("Name");
CREATE INDEX "IX_StarshipSystems_StarshipId_Type_Sequence" ON "StarshipSystems" ("StarshipId", "Type", "Sequence");
CREATE UNIQUE INDEX "IX_Starships_CampaignId_Equipped" ON "Starships" ("CampaignId") WHERE "Equipped" = 1;
CREATE INDEX "IX_Starships_CampaignId_Name" ON "Starships" ("CampaignId", "Name");
CREATE UNIQUE INDEX "IX_Subsectors_SectorId_Letter" ON "Subsectors" ("SectorId", "Letter");
CREATE INDEX "IX_Systems_Name" ON "Systems" ("Name");
CREATE UNIQUE INDEX "IX_Systems_SectorId_Hex" ON "Systems" ("SectorId", "Hex");
CREATE UNIQUE INDEX "IX_TradeMarkets_SectorId_Hex_Mode" ON "TradeMarkets" ("SectorId", "Hex", "Mode");
CREATE UNIQUE INDEX "IX_TransportMarkets_SectorId_Hex_Kind" ON "TransportMarkets" ("SectorId", "Hex", "Kind");
