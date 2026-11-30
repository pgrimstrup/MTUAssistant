using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MTU.Core;
using MTU.Core.Data;

/// <summary>The three kinds of data file: charted-space.dat and core-data.dat, shared and kept in
/// the repository, and one file per campaign in the user's folder. Covers file naming, startup,
/// switching, the read-only/read-write split, references between files, and the one-time
/// conversion of the old single-file mtu.dat.</summary>
public static class DataFileChecks
{
    private static void Check(bool value, string message)
    {
        if (!value)
            throw new Exception(message);
    }

    private static async Task Rejects<TException>(Func<Task> action, string message)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException)
        {
            return;
        }
        throw new Exception(message);
    }

    /// <summary>A file's SHA-256. The file may be open elsewhere, as a database in use is.</summary>
    private static string Hash(string path)
    {
        using var file = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete
        );
        return Convert.ToHexString(SHA256.HashData(file));
    }

    private static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(pair => b.GetValueOrDefault(pair.Key) == pair.Value);

    /// <summary>The files whose bytes differ between two snapshots, or that only one has.</summary>
    private static string[] Changed(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a
            .Keys.Union(b.Keys)
            .Where(key => a.GetValueOrDefault(key) != b.GetValueOrDefault(key))
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>True when no SQLite journal or write-ahead file lies anywhere under a folder.</summary>
    private static bool NoSidecars(string root) =>
        !Directory
            .EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Any(p => p.EndsWith("-wal") || p.EndsWith("-shm") || p.EndsWith("-journal"));

    /// <summary>True when a SQLite file's header says it is in write-ahead mode. The header is read
    /// as plain bytes: asking SQLite itself would open the file, and opening a write-ahead file
    /// can leave -wal and -shm files beside it.</summary>
    private static bool IsWriteAhead(string path)
    {
        using var file = File.OpenRead(path);
        var header = new byte[20];
        return file.Read(header) == 20 && header[18] == 2 && header[19] == 2;
    }

    /// <summary>The journal mode SQLite reports for one of the app's own data files.</summary>
    private static string JournalMode(string path)
    {
        using var connection = new SqliteConnection(
            DataFile.ConnectionString(path, readOnly: true)
        );
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode";
        return (string)command.ExecuteScalar()!;
    }

    /// <summary>The campaign remembered in settings.json, or null.</summary>
    private static string? Remembered(DataLocations locations)
    {
        if (!File.Exists(locations.SettingsPath))
            return null;
        using var json = JsonDocument.Parse(File.ReadAllText(locations.SettingsPath));
        return json.RootElement.GetProperty("currentCampaign").GetString();
    }

    /// <summary>What the app builds at startup, over data files that already exist.</summary>
    private static ServiceProvider Start(DataLocations locations) =>
        new ServiceCollection().AddMtuDatabase(locations).BuildServiceProvider();

    /// <summary>Creates a SQLite file, or adds to one, with plain SQL.</summary>
    private static void Sql(string path, string sql, params (string Name, object Value)[] values)
    {
        using var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()
        );
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values)
            command.Parameters.AddWithValue(name, value);
        command.ExecuteNonQuery();
    }

    private static long Count(string path, string sql)
    {
        using var connection = new SqliteConnection(
            DataFile.ConnectionString(path, readOnly: true)
        );
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    public static async Task RunAsync()
    {
        Slugs();
        await FirstStartAsync();
        await EnumerationAsync();
        await SwitchingAsync();
        await ReadWriteSplitAsync();
        await CrossFileReferencesAsync();
        await LegacyConversionAsync();
        Console.WriteLine(
            "Data files: slugs, first start, enumeration and renaming, switching, read-only queries, cross-file references and mtu.dat conversion passed."
        );
    }

    private static void Slugs()
    {
        foreach (
            var (name, slug) in new (string?, string)[]
            {
                ("Default Campaign", "default-campaign"),
                ("  The   Spinward-Marches!  ", "the-spinward-marches"),
                ("Paul's Game #2", "pauls-game-2"),
                ("Café Déjà Vu", "cafe-deja-vu"),
                ("UPPER lower 123", "upper-lower-123"),
                ("under_score/and\\slash", "under-score-and-slash"),
                ("Tabs\tand\nlines", "tabs-and-lines"),
                ("--Dashes--", "dashes"),
                ("", "campaign"),
                ("   ", "campaign"),
                ("!!! ???", "campaign"),
                (null, "campaign"),
                ("CON", "con-campaign"),
                ("Nul", "nul-campaign"),
                ("com1", "com1-campaign"),
                ("LPT9", "lpt9-campaign"),
                ("Console", "console"),
            }
        )
            Check(
                CampaignLibrary.Slug(name) == slug,
                $"The file name for '{name}' is '{slug}', not '{CampaignLibrary.Slug(name)}'"
            );
        Check(
            CampaignLibrary.Slug(new string('a', 150)).Length == 100
                && CampaignLibrary.Slug(string.Join(' ', Enumerable.Repeat("word", 40)))
                    is { Length: <= 100 } longSlug
                && !longSlug.EndsWith('-'),
            "A long name gives a file name of at most 100 characters that doesn't end in a hyphen"
        );
        foreach (var key in new[] { "default-campaign", "a", "game-2", "x1-y2-z3" })
            Check(
                CampaignLibrary.IsKey(key) && CampaignLibrary.Slug(key) == key,
                "Valid key: " + key
            );
        foreach (
            var key in new string?[]
            {
                null,
                "",
                "Default",
                "a b",
                "a--b",
                "-a",
                "a-",
                "../a",
                "a/b",
                "a\\b",
                "a.dat",
                new string('a', 151),
            }
        )
            Check(!CampaignLibrary.IsKey(key), "Invalid key: " + key);
    }

    private static async Task FirstStartAsync()
    {
        using var data = new TestData(campaign: null);
        var locations = data.Locations;
        Check(
            data.Library.CurrentKey is null
                && !Directory.EnumerateFiles(locations.UserDirectory).Any(),
            "A new user folder holds no campaign"
        );
        data.Provider.PrepareMtuData();
        Check(
            File.Exists(locations.CampaignPath("default-campaign"))
                && data.Library.List().Single()
                    is {
                        Key: "default-campaign",
                        Name: "Default Campaign",
                        Day: 1,
                        Year: 1105,
                        LocationSectorId: null,
                        LocationHex: null
                    }
                && data.Library.CurrentKey == "default-campaign",
            "The first start creates default-campaign.dat for the Default Campaign and selects it"
        );
        Check(
            Remembered(locations) == "default-campaign"
                && (await data.Campaigns.ListAsync()).Single()
                    is { Name: "Default Campaign", IsActive: true },
            "The selection is remembered in settings.json"
        );
        await data.Characters.SaveAsync(new Character(0, "", "Kept", "", "777777", 0));
        var settled = data.FileHashes();

        async Task<(string? Current, int Campaigns, string[] Travellers)> Restart()
        {
            using var app = Start(locations);
            app.PrepareMtuData();
            var library = app.GetRequiredService<CampaignLibrary>();
            using var scope = app.CreateScope();
            var travellers = await scope
                .ServiceProvider.GetRequiredService<CharacterService>()
                .ListAsync();
            return (
                library.CurrentKey,
                library.List().Count,
                travellers.Select(t => t.Name).ToArray()
            );
        }
        Check(
            await Restart() is ("default-campaign", 1, ["Kept"]),
            "A second start reuses the campaign and its data"
        );
        Check(
            Same(settled, data.FileHashes()) && NoSidecars(data.Root),
            "A start with nothing to create or migrate changes no file"
        );

        var second = data.AddCampaign("Second Run");
        Check(
            second == "second-run" && Remembered(locations) == "second-run",
            "Selecting another campaign is remembered"
        );
        Check(
            await Restart() is ("second-run", 2, []),
            "The next start opens the campaign that was in use"
        );
        File.Delete(locations.SettingsPath);
        Check(
            await Restart() is ("default-campaign", 2, ["Kept"])
                && Remembered(locations) == "default-campaign",
            "With nothing remembered, the first campaign by name is used and no Default Campaign is added"
        );
        data.Use(second);
        File.Delete(locations.CampaignPath(second));
        Check(
            await Restart() is ("default-campaign", 1, ["Kept"]),
            "When the remembered campaign's file is gone, another campaign is used"
        );
        File.Delete(locations.CampaignPath("default-campaign"));
        File.WriteAllText(locations.SettingsPath, "not json");
        Check(
            await Restart() is ("default-campaign", 1, [])
                && Remembered(locations) == "default-campaign",
            "With no campaign left and unreadable settings, the next start makes a new Default Campaign"
        );
    }

    private static async Task EnumerationAsync()
    {
        using var data = new TestData("Alpha");
        var library = data.Library;
        var locations = data.Locations;
        var user = locations.UserDirectory;
        string Named(string file) => Path.Combine(user, file);

        // Files in the user's folder that are not campaign files: the old single-file database
        // (in write-ahead mode, as EF created it), a file that isn't a database, and an empty one.
        Sql(
            Named("mtu.dat"),
            """
            PRAGMA journal_mode = WAL;
            CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT NOT NULL PRIMARY KEY, "ProductVersion" TEXT NOT NULL);
            INSERT INTO "__EFMigrationsHistory" VALUES ('20261127113500_StarshipPrototype', '11.0.0');
            CREATE TABLE "Campaigns" ("Id" INTEGER PRIMARY KEY, "Name" TEXT NOT NULL, "Day" INTEGER NOT NULL, "Year" INTEGER NOT NULL, "LocationSectorId" INTEGER, "LocationHex" TEXT, "IsActive" INTEGER NOT NULL);
            INSERT INTO "Campaigns" VALUES (1, 'Old Campaign', 1, 1105, NULL, NULL, 1);
            """
        );
        File.WriteAllText(Named("notes.dat"), "This is not a database.");
        File.WriteAllBytes(Named("empty.dat"), []);
        string[] foreign = ["mtu.dat", "notes.dat", "empty.dat"];
        Dictionary<string, string> Foreign() => foreign.ToDictionary(f => f, f => Hash(Named(f)));
        var foreignBefore = Foreign();
        Check(
            IsWriteAhead(Named("mtu.dat")) && NoSidecars(user),
            "The stand-in for the old database is a single file in write-ahead mode"
        );

        // A copy made by hand has the same campaign name, so it gets a numbered file name.
        File.Copy(locations.CampaignPath("alpha"), Named("Copy of Alpha.dat"));
        Check(
            library.List().Select(c => c.Key).SequenceEqual(["alpha", "alpha-2"])
                && File.Exists(locations.CampaignPath("alpha-2"))
                && !File.Exists(Named("Copy of Alpha.dat")),
            "A campaign file whose name is not a key is renamed, with a number when the name is taken"
        );
        Check(
            library.List().Select(c => c.Key).SequenceEqual(["alpha", "alpha-2"])
                && library.CurrentKey == "alpha",
            "Listing again leaves the numbered file and the current campaign as they are"
        );

        // The copy is given its own campaign name, as a user would in another tool.
        library.Select("alpha-2");
        await using (var db = data.Campaign.Write("alpha-2"))
        {
            (await db.Campaigns.SingleAsync()).Name = "Beta Quest";
            await db.SaveChangesAsync();
        }
        Check(
            library
                .List()
                .Select(c => (c.Key, c.Name))
                .SequenceEqual([("alpha", "Alpha"), ("beta-quest", "Beta Quest")])
                && File.Exists(locations.CampaignPath("beta-quest"))
                && !File.Exists(locations.CampaignPath("alpha-2")),
            "A campaign file whose name doesn't match its campaign's slug is renamed when listed"
        );
        Check(
            library.CurrentKey == "beta-quest" && Remembered(locations) == "beta-quest",
            "The current campaign follows its renamed file"
        );
        File.Move(locations.CampaignPath("beta-quest"), Named("Beta-Quest.DAT"));
        Check(
            library.List().Any(c => c.Key == "beta-quest")
                && Directory
                    .EnumerateFiles(user)
                    .Select(Path.GetFileName)
                    .Contains("beta-quest.dat"),
            "A file name is put into lowercase, which matters on Linux"
        );

        // Renaming through the app.
        var campaigns = data.Campaigns;
        Campaign? announced = null;
        campaigns.Changed += campaign => announced = campaign;
        var beta = (await campaigns.ListAsync()).Single(c => c.Key == "beta-quest");
        Check(beta.IsActive, "The renamed campaign is still the one in use");
        await campaigns.SaveAsync(beta with { Name = "  Gamma Station  ", Day = 12 });
        var gamma = (await campaigns.ListAsync()).Single(c => c.Name == "Gamma Station");
        Check(
            gamma is { Key: "gamma-station", Day: 12, IsActive: true }
                && File.Exists(locations.CampaignPath("gamma-station"))
                && !File.Exists(locations.CampaignPath("beta-quest"))
                && library.CurrentKey == "gamma-station"
                && Remembered(locations) == "gamma-station"
                && announced?.Key == "gamma-station",
            "Renaming a campaign renames its data file and keeps it the current campaign"
        );
        var alpha = (await campaigns.ListAsync()).Single(c => c.Key == "alpha");
        await campaigns.SaveAsync(alpha with { Name = "Alpha Prime" });
        Check(
            File.Exists(locations.CampaignPath("alpha-prime"))
                && !File.Exists(locations.CampaignPath("alpha"))
                && library.CurrentKey == "gamma-station"
                && (await campaigns.ListAsync()).Single(c => c.IsActive).Key == "gamma-station",
            "Renaming another campaign renames its file and leaves the current campaign alone"
        );
        await campaigns.SaveAsync(gamma with { Day = 20 });
        Check(
            (await campaigns.ListAsync()).Single(c => c.Key == "gamma-station").Day == 20,
            "An edit that keeps the name keeps the file"
        );
        await Rejects<ArgumentException>(
            () => campaigns.SaveAsync(gamma with { Name = "Alpha: Prime" }),
            "A campaign was renamed onto another campaign's file"
        );
        Check(
            library
                .List()
                .Select(c => (c.Key, c.Name))
                .SequenceEqual([
                    ("alpha-prime", "Alpha Prime"),
                    ("gamma-station", "Gamma Station"),
                ]),
            "A rejected rename changes neither the file name nor the name inside the file"
        );
        await Rejects<ArgumentException>(
            () => campaigns.SaveAsync(new Campaign("", "alpha prime", 1, 1105, null, null, false)),
            "A new campaign took another campaign's file name"
        );
        await Rejects<ArgumentException>(
            () => campaigns.SaveAsync(new Campaign("", "MTU", 1, 1105, null, null, false)),
            "A new campaign took the old database's file name"
        );
        foreach (
            var key in new[] { "mtu", "notes", "empty", "no-such-campaign", "../alpha-prime", "" }
        )
        {
            await Rejects<ArgumentException>(
                () => campaigns.ActivateAsync(key),
                "Switched to something that is not a campaign: " + key
            );
            await Rejects<ArgumentException>(
                () => campaigns.DeleteAsync(key),
                "Deleted something that is not a campaign: " + key
            );
        }
        library.EnsureCurrent();
        Check(
            library.List().Count == 2
                && library.CurrentKey == "gamma-station"
                && foreign.All(f => File.Exists(Named(f)))
                && Same(foreignBefore, Foreign()),
            "Files in the user's folder that are not campaign files are ignored and left exactly as they were"
        );
        Check(
            NoSidecars(user),
            "Looking at the old database leaves no write-ahead files beside it"
        );
    }

    private static async Task SwitchingAsync()
    {
        using var data = new TestData("One");
        var campaigns = data.Campaigns;
        var one = data.Campaign.Key;
        await data.Characters.SaveAsync(new Character(0, "", "First hero", "", "777777", 0));
        await data.Scenes.SaveAsync(
            new SceneInput { Name = "First scene" },
            SceneImageChecks.Png(16, 16)
        );
        var announced = new List<string?>();
        campaigns.Changed += campaign => announced.Add(campaign?.Key);

        await campaigns.SaveAsync(new Campaign("", "Two", 3, 1107, null, null, false));
        var two = data.Campaign.Key;
        Check(
            two == "two" && announced.SequenceEqual(["two"]),
            "A new campaign is announced as the one now in use"
        );
        Check(
            !(await data.Characters.ListAsync()).Any() && !(await data.Scenes.ListAsync()).Any(),
            "A new campaign starts with nothing in it"
        );
        await data.Characters.SaveAsync(new Character(0, "", "Second hero", "", "777777", 0));

        await campaigns.ActivateAsync(one);
        Check(
            (await data.Characters.ListAsync()).Single().Name == "First hero"
                && (await data.Scenes.ListAsync()).Single() is { Name: "First scene" } scene
                && scene.CampaignKey == one
                && announced.Last() == one,
            "Switching campaigns switches the data file the services read"
        );
        var list = await campaigns.ListAsync();
        Check(
            list.Select(c => c.Name).SequenceEqual(["One", "Two"])
                && list.Single(c => c.IsActive).Key == one
                && list.Single(c => c.Key == two) is { Day: 3, Year: 1107 },
            "Every campaign is listed from its own file, with one marked as in use"
        );
        await campaigns.AdjustDateAsync(two, 1);
        list = await campaigns.ListAsync();
        Check(
            list.Single(c => c.Key == two).Day == 4
                && list.Single(c => c.Key == one) is { Day: 1, IsActive: true },
            "A campaign is edited by key, whichever campaign is in use"
        );

        await campaigns.DeleteAsync(one);
        Check(
            !File.Exists(data.Locations.CampaignPath(one))
                && data.Campaign.Key == two
                && announced.Last() == two
                && (await data.Characters.ListAsync()).Single().Name == "Second hero",
            "Deleting the campaign in use deletes its file and selects another"
        );
        await campaigns.DeleteAsync(two);
        Check(
            !data.Campaign.HasCampaign
                && data.Library.CurrentKey is null
                && announced.Last() is null
                && !(await campaigns.ListAsync()).Any()
                && Remembered(data.Locations) is null,
            "Deleting the last campaign leaves none in use"
        );
        await Rejects<InvalidOperationException>(
            () => data.Characters.ListAsync(),
            "Travellers were read with no campaign in use"
        );
        await Rejects<InvalidOperationException>(
            () => data.Characters.SaveAsync(new Character(0, "", "Nobody", "", "", 0)),
            "A Traveller was saved with no campaign in use"
        );
        // The shared files don't depend on a campaign.
        var item = await data.Equipment.SaveAsync(
            new EquipmentItem { Kind = EquipmentKind.Weapon, Name = "Spare" }
        );
        var animal = await data.Animals.SaveAsync(
            new Animal(
                new Character(0, "", "Stray", "Animal", "", 0),
                3,
                "Omnivore",
                "Eater",
                "",
                []
            )
        );
        await data.Equipment.DeleteAsync(item.Id);
        await data.Animals.DeleteAsync(animal);
        Check(
            (await data.Cover.ListAsync()).Count == 21
                && !(await data.Equipment.ListAsync()).Any()
                && !(await data.Animals.ListAsync()).Any(),
            "The shared catalogues work, and can be edited, with no campaign in use"
        );
        data.Provider.PrepareMtuData();
        Check(data.Campaign.Key == "default-campaign", "The next start makes a Default Campaign");
    }

    private static async Task ReadWriteSplitAsync()
    {
        using var data = new TestData("Split");
        var locations = data.Locations;
        var key = data.Campaign.Key;
        var png = SceneImageChecks.Png(16, 16);

        // Something of every kind in each file.
        await using (var space = data.Space.Write())
        {
            space.Sectors.Add(
                new SectorEntity
                {
                    Name = "Spinward Marches",
                    X = -4,
                    Y = -1,
                    Milieu = "M1105",
                    Systems =
                    [
                        new SystemEntity
                        {
                            Name = "Regina",
                            Hex = "1910",
                            Uwp = "A788899-C",
                            Pbg = "703",
                        },
                    ],
                }
            );
            await space.SaveChangesAsync();
        }
        var rifle = await data.Equipment.SaveAsync(
            new EquipmentItem
            {
                Kind = EquipmentKind.Weapon,
                Name = "Rifle",
                Range = 100,
            }
        );
        var wolf = await data.Animals.SaveAsync(
            new Animal(
                new Character(0, "", "Wolf", "Animal", "", 0, TokenImage: png),
                9,
                "Carnivore",
                "Hunter",
                "",
                [new NaturalAttack("Bite", "1D")]
            )
        );
        var hero = await data.Characters.SaveAsync(
            new Character(0, "Player", "Hero", "Human", "777777", 0, TokenImage: png)
        );
        var guard = await data.Npcs.SaveAsync(
            new Npc(new Character(0, "", "Guard", "Human", "777777", 0))
        );
        await data.Characters.SaveSkillAsync(new CharacterSkill(0, hero, "Recon", 1));
        await data.Careers.SaveAsync(new CareerTerm(0, hero, 0, "Scout"));
        await data.Equipment.AddToCharacterAsync(hero, rifle.Id);
        var scene = await data.Scenes.SaveAsync(new SceneInput { Name = "Camp" }, png);
        await data.Scenes.MoveTravellersHereAsync(scene.Id);
        var guardToken = await data.Scenes.AddCharacterAsync(scene.Id, guard);
        var wolfToken = await data.Scenes.AddCharacterAsync(scene.Id, SceneActor.ForAnimal(wolf));
        await data.Scenes.SaveEncounterAsync(scene.Id, new Encounter().Snapshot());
        var ship = await data.Starships.SaveAsync(
            new Starship(0, "Beowulf", 12, 200, 0, false, "Pilot", false, [])
        );
        await data.Starships.SetEquippedAsync(ship.Id, true);
        await data.Trading.RollAsync(1, "1910", "Broker", 0, "");
        await data.Trading.RollSalesAsync(1, "1910", "Broker", 0, "");
        await data.Passengers.SaveAsync(
            1,
            "1910",
            PassengerTraffic.Roll("A788899-C", "A", 2, 1, () => 1)
        );
        await data.SectorData.RecordCompletedRefreshAsync(DateTime.UtcNow);

        string[] files =
        [
            locations.ChartedSpacePath,
            locations.CoreDataPath,
            locations.CampaignPath(key),
        ];
        Check(
            files.All(f => JournalMode(f) == "delete") && NoSidecars(data.Root),
            "Each data file is one self-contained file in rollback-journal mode"
        );

        // A context opened for a query cannot write.
        await using (var db = data.Campaign.Read())
        {
            db.Characters.Add(new CharacterEntity { Name = "Never saved" });
            await Rejects<InvalidOperationException>(
                () => db.SaveChangesAsync(),
                "A read-only campaign context saved"
            );
            try
            {
                db.SaveChanges();
                throw new Exception("A read-only campaign context saved synchronously");
            }
            catch (InvalidOperationException) { }
            await Rejects<SqliteException>(
                () => db.Characters.ExecuteUpdateAsync(c => c.SetProperty(x => x.Name, "Changed")),
                "A read-only campaign context ran an update"
            );
            await Rejects<SqliteException>(
                () => db.Characters.ExecuteDeleteAsync(),
                "A read-only campaign context ran a delete"
            );
        }
        await using (var db = data.Core.Read())
        {
            db.Equipment.Add(new EquipmentItem { Name = "Never saved" });
            await Rejects<InvalidOperationException>(
                () => db.SaveChangesAsync(),
                "A read-only core-data context saved"
            );
            await Rejects<SqliteException>(
                () => db.Animals.ExecuteDeleteAsync(),
                "A read-only core-data context ran a delete"
            );
            await Rejects<SqliteException>(
                () => db.Database.ExecuteSqlRawAsync("DELETE FROM CoverProtections"),
                "A read-only core-data context ran SQL that writes"
            );
        }
        await using (var db = data.Space.Read())
        {
            db.Sectors.Add(new SectorEntity { Name = "Never saved", Milieu = "M1105" });
            await Rejects<InvalidOperationException>(
                () => db.SaveChangesAsync(),
                "A read-only charted-space context saved"
            );
            await Rejects<SqliteException>(
                () => db.Systems.ExecuteUpdateAsync(s => s.SetProperty(x => x.Name, "Changed")),
                "A read-only charted-space context ran an update"
            );
        }
        Check(
            (await data.Characters.ListAsync()).Single().Name == "Hero"
                && (await data.Equipment.ListAsync()).Single().Name == "Rifle"
                && (await data.Cover.ListAsync()).Count == 21,
            "Rejected writes changed nothing"
        );

        // Every query the pages make, then a restart: no file may change by a single byte.
        var before = data.FileHashes();
        await data.Campaigns.ListAsync();
        await data.Campaigns.CurrentAsync();
        await data.Characters.ListAsync();
        await data.Characters.ListAsync(equippedOnly: true);
        await data.Characters.MailModifiersAsync();
        await data.Characters.StewardModifierAsync();
        await data.Characters.RecordCountsAsync(hero);
        await data.Characters.ListSkillsAsync(hero);
        await data.Careers.ListAsync(hero);
        await data.Npcs.ListAsync();
        await data.Equipment.ListAsync();
        await data.Equipment.ListForCharacterAsync(hero);
        await data.Equipment.ListDetailsForCharacterAsync(hero);
        await data.Cover.ListAsync();
        await data.Animals.ListAsync();
        await data.Animals.ListSkillsAsync(wolf);
        await data.Scenes.ListAsync();
        await data.Scenes.FindAsync(scene.Id);
        await data.Scenes.ImageAsync(key, scene.Id);
        await data.Scenes.TokenImageAsync(key, hero);
        await data.Scenes.TokenImageAsync(key, SceneActor.ForAnimal(wolf));
        await data.Scenes.NpcChoicesAsync();
        await data.Scenes.CombatantsAsync(scene.Id);
        await data.Scenes.PruneInactiveTravellersAsync(scene.Id);
        await data.Scenes.DescribeCombatantAsync(scene.Id, guardToken.Id);
        await data.Scenes.DescribeCombatantAsync(scene.Id, wolfToken.Id);
        await data.Scenes.CurrentCharacteristicsAsync(hero);
        await data.Scenes.LoadEncounterAsync(scene.Id);
        await data.Scenes.LoadFogAsync(scene.Id);
        await data.Scenes.FogEnabledAsync(scene.Id);
        await data.Scenes.LoadPolygonsAsync(scene.Id);
        await data.Scenes.AmbientVisualDistanceAsync(scene.Id);
        await data.Starships.ListAsync();
        await data.Starships.EquippedAsync();
        await data.Starships.GetAsync(ship.Id);
        await data.Trading.GetAsync(1, "1910", "Broker");
        await data.Trading.GetSalesAsync(1, "1910", "Broker");
        await data.Passengers.GetAsync(1, "1910");
        await data.Freight.GetAsync(1, "1910");
        await data.SectorData.GetStatisticsAsync();
        await data.Importer.ExistsAsync(
            new MTU.Core.Models.SectorSummary
            {
                X = -4,
                Y = -1,
                Milieu = "M1105",
            }
        );
        var catalogue = data.Provider.GetRequiredService<SystemDataProvider>();
        await catalogue.InitializeAsync();
        await catalogue.ReloadAsync();
        using (var app = Start(locations))
        {
            app.PrepareMtuData();
            await app.GetRequiredService<SystemDataProvider>().InitializeAsync();
        }
        Check(
            Changed(before, data.FileHashes()).Length == 0,
            "Queries and a restart leave every data file byte-for-byte unchanged: "
                + string.Join(", ", Changed(before, data.FileHashes()))
        );
        Check(NoSidecars(data.Root), "Queries leave no journal or write-ahead file behind");

        // A command writes to its own file and to no other.
        string In(string path) => Path.GetRelativePath(data.Root, path);
        await data.Characters.SaveAsync(new Character(0, "", "Newcomer", "", "777777", 0));
        var afterCampaign = data.FileHashes();
        Check(
            Changed(before, afterCampaign).SequenceEqual([In(locations.CampaignPath(key))]),
            "Saving a Traveller writes only to the campaign's file"
        );
        await data.Cover.SaveAsync(
            new CoverProtection
            {
                Name = "Crate",
                Protection = 2,
                Hits = 6,
            }
        );
        var afterCore = data.FileHashes();
        Check(
            Changed(afterCampaign, afterCore).SequenceEqual([In(locations.CoreDataPath)]),
            "Saving a catalogue record writes only to core-data.dat"
        );
        await data.SectorData.RecordCompletedRefreshAsync(DateTime.UtcNow.AddMinutes(1));
        Check(
            Changed(afterCore, data.FileHashes()).SequenceEqual([In(locations.ChartedSpacePath)]),
            "A sector refresh writes only to charted-space.dat"
        );
        Check(
            files.All(f => JournalMode(f) == "delete") && NoSidecars(data.Root),
            "Writing keeps each file self-contained"
        );

        // A command never creates a data file: only startup and creating a campaign do.
        File.Delete(locations.CoreDataPath);
        await Rejects<SqliteException>(
            () => data.Cover.SaveAsync(new CoverProtection { Name = "Barrel", Hits = 4 }),
            "A command created a missing data file"
        );
        await Rejects<SqliteException>(
            () => data.Cover.ListAsync(),
            "A query created a missing data file"
        );
        Check(!File.Exists(locations.CoreDataPath), "A missing data file stays missing");
        data.Core.EnsureReady();
        Check(
            (await data.Cover.ListAsync()).Count == 21
                && JournalMode(locations.CoreDataPath) == "delete",
            "Startup creates a missing shared file, with the seeded cover table"
        );
    }

    private static async Task CrossFileReferencesAsync()
    {
        using var data = new TestData("References");
        var key = data.Campaign.Key;
        var png = SceneImageChecks.Png(16, 16);
        var equipment = data.Equipment;
        var scenes = data.Scenes;

        // Equipment: the catalogue is in core-data.dat, who carries what is in the campaign file.
        var rifle = await equipment.SaveAsync(
            new EquipmentItem
            {
                Kind = EquipmentKind.Weapon,
                Name = "Rifle",
                Range = 100,
            }
        );
        var cloth = await equipment.SaveAsync(
            new EquipmentItem
            {
                Kind = EquipmentKind.Armour,
                Name = "Cloth",
                Protection = 5,
            }
        );
        var guard = await data.Npcs.SaveAsync(
            new Npc(new Character(0, "", "Guard", "Human", "777777", 0))
        );
        await equipment.AddToCharacterAsync(guard, rifle.Id);
        await equipment.AddToCharacterAsync(guard, cloth.Id);
        await equipment.SetEquippedAsync(guard, rifle.Id, true);
        await using (var db = data.Campaign.Write())
        {
            // An item deleted while another campaign was in use leaves a link like this behind.
            db.CharacterEquipment.Add(
                new CharacterEquipmentEntity
                {
                    CharacterId = guard,
                    EquipmentId = 999,
                    Equipped = true,
                }
            );
            await db.SaveChangesAsync();
        }
        Check(
            (await equipment.ListDetailsForCharacterAsync(guard))
                .Select(d => d.Equipment.Id)
                .SequenceEqual([cloth.Id, rifle.Id])
                && (await equipment.ListForCharacterAsync(guard)).Count == 2
                && (await data.Npcs.ListAsync()).Single().Character.Equipment!.Count == 2
                && (await data.Npcs.ListAsync(equippedOnly: true))
                    .Single()
                    .Character.Equipment!.Single()
                    .Id == rifle.Id
                && await data.Characters.RecordCountsAsync(guard)
                    == new CharacterRecordCounts(0, 0, 1, 1),
            "A link to equipment that is no longer in the catalogue is skipped, armour listed before weapons"
        );
        await Rejects<ArgumentException>(
            () =>
                equipment.SaveCharacterDetailsAsync(
                    guard,
                    new CharacterEquipmentDetails { Equipment = new EquipmentItem { Id = 999 } }
                ),
            "Options were saved for equipment that is not in the catalogue"
        );
        await Rejects<ArgumentException>(
            () => equipment.AddToCharacterAsync(guard, 998),
            "Equipment that is not in the catalogue was added"
        );
        await equipment.RemoveFromCharacterAsync(guard, 999);
        await equipment.DeleteAsync(rifle.Id);
        await using (var db = data.Campaign.Read())
            Check(
                (
                    await db.CharacterEquipment.Select(e => e.EquipmentId).ToArrayAsync()
                ).SequenceEqual([cloth.Id]),
                "Deleting equipment removes it from the characters of the campaign in use"
            );
        var pistol = await equipment.SaveAsync(
            new EquipmentItem { Kind = EquipmentKind.Weapon, Name = "Pistol" }
        );
        Check(
            pistol.Id > rifle.Id && pistol.Id > cloth.Id,
            "New equipment never takes the number of a deleted item"
        );

        // Animals: the bestiary is in core-data.dat, the tokens are in the campaign file.
        var wolf = await data.Animals.SaveAsync(
            new Animal(
                new Character(0, "", "Wolf", "Animal", "", 0, TokenImage: png),
                9,
                "Carnivore",
                "Hunter",
                "",
                [new NaturalAttack("Bite", "1D")]
            )
        );
        Check(wolf == guard, "The first animal and the first character have the same number");
        var beast = SceneActor.ForAnimal(wolf);
        Check(
            SceneActor.IsAnimal(beast)
                && !SceneActor.IsAnimal(guard)
                && SceneActor.AnimalId(beast) == wolf,
            "A scene tells an animal from a character by the sign of its id"
        );
        var scene = await scenes.SaveAsync(new SceneInput { Name = "Den" }, png);
        var guardToken = await scenes.AddCharacterAsync(scene.Id, guard);
        var wolfToken = await scenes.AddCharacterAsync(scene.Id, beast);
        var roster = await scenes.CombatantsAsync(scene.Id);
        Check(
            roster.Count == 2
                && roster.Single(e => e.CharacterId == guard)
                    is { IsAnimal: false, IsNpc: true, Name: "Guard", HasTokenImage: false }
                && roster.Single(e => e.CharacterId == beast)
                    is {
                        IsAnimal: true,
                        IsNpc: true,
                        Name: "Wolf",
                        AnimalHits: 9,
                        HasTokenImage: true
                    },
            "An animal and a character with the same number don't collide in a scene"
        );
        Check(
            await scenes.TokenImageAsync(key, beast) is not null
                && await scenes.TokenImageAsync(key, guard) is null,
            "A token image is looked up in the file its combatant comes from"
        );
        var wolfTwo = await scenes.AddCharacterAsync(scene.Id, beast);
        var guardTwo = await scenes.AddCharacterAsync(scene.Id, guard);
        Check(
            wolfTwo.Name == "Wolf 2" && guardTwo.Name == "Guard 2",
            "Instances of the animal and of the character are numbered separately"
        );
        Check(
            await scenes.DescribeCombatantAsync(scene.Id, wolfToken.Id)
                is { IsAnimal: true, Name: "Wolf 1" } wolfBlock
                && wolfBlock.CharacterId == beast
                && await scenes.DescribeCombatantAsync(scene.Id, guardToken.Id)
                    is { IsAnimal: false, Name: "Guard 1" } guardBlock
                && guardBlock.CharacterId == guard,
            "Each combatant is described from its own file"
        );
        await using (var db = data.Campaign.Write())
        {
            foreach (
                var invalid in new[]
                {
                    new SceneTokenEntity
                    {
                        SceneId = scene.Id,
                        CharacterId = guard,
                        AnimalId = wolf,
                        InstanceNumber = 9,
                    },
                    new SceneTokenEntity { SceneId = scene.Id, InstanceNumber = 9 },
                }
            )
            {
                db.SceneTokens.Add(invalid);
                await Rejects<DbUpdateException>(
                    () => db.SaveChangesAsync(),
                    "A token was saved as both, or neither, a character and an animal"
                );
                db.Entry(invalid).State = EntityState.Detached;
            }
        }
        // An animal deleted while another campaign was in use leaves a token like this behind.
        var ghost = new SceneTokenEntity
        {
            SceneId = scene.Id,
            AnimalId = 999,
            InstanceNumber = 1,
            Name = "Ghost",
        };
        await using (var db = data.Campaign.Write())
        {
            db.SceneTokens.Add(ghost);
            await db.SaveChangesAsync();
        }
        Check(
            (await scenes.CombatantsAsync(scene.Id)).Count == 4
                && !(await scenes.CombatantsAsync(scene.Id)).Any(e => e.Name == "Ghost"),
            "A token of an animal that is no longer in the bestiary is skipped"
        );
        await Rejects<ArgumentException>(
            () => scenes.DescribeCombatantAsync(scene.Id, ghost.Id),
            "A token of a deleted animal was described"
        );
        await scenes.PruneInactiveTravellersAsync(scene.Id);
        await using (var db = data.Campaign.Read())
            Check(
                await db.SceneTokens.CountAsync() == 4
                    && !await db.SceneTokens.AnyAsync(t => t.AnimalId == 999),
                "Opening the scene removes the token of the deleted animal and no other"
            );
        var pruned = data.FileHashes();
        await scenes.PruneInactiveTravellersAsync(scene.Id);
        Check(
            Changed(pruned, data.FileHashes()).Length == 0,
            "Opening a scene with nothing to remove writes nothing"
        );
        await data.Animals.DeleteAsync(wolf);
        roster = await scenes.CombatantsAsync(scene.Id);
        await using (var db = data.Campaign.Read())
            Check(
                roster.Count == 2
                    && roster.All(e => e.CharacterId == guard)
                    && !await db.SceneTokens.AnyAsync(t => t.AnimalId != null),
                "Deleting an animal removes its tokens from the campaign in use and leaves the others"
            );
    }

    // The schema of the last single-file mtu.dat, with the columns the split drops: the campaign
    // id on characters, scenes and starships, IsActive, IsAnimal and Shared.
    private const string LegacySchema = """
        CREATE TABLE "__EFMigrationsHistory" ("MigrationId" TEXT NOT NULL PRIMARY KEY, "ProductVersion" TEXT NOT NULL);
        CREATE TABLE "Sectors" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "X" INTEGER NOT NULL, "Y" INTEGER NOT NULL, "Milieu" TEXT NOT NULL, "Name" TEXT NOT NULL, "Abbreviation" TEXT, "Tags" TEXT, "Credits" TEXT, "Source" TEXT, "DataImportedUtc" TEXT, "Stylesheet" TEXT);
        CREATE TABLE "SectorNames" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "SectorId" INTEGER NOT NULL, "Text" TEXT NOT NULL, "Lang" TEXT, "Source" TEXT);
        CREATE TABLE "Subsectors" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "SectorId" INTEGER NOT NULL, "Letter" TEXT NOT NULL, "Name" TEXT NOT NULL);
        CREATE TABLE "Allegiances" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "SectorId" INTEGER NOT NULL, "Code" TEXT NOT NULL, "Name" TEXT NOT NULL, "Base" TEXT, "ShortName" TEXT);
        CREATE TABLE "Systems" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "SectorId" INTEGER NOT NULL, "SubsectorLetter" TEXT NOT NULL, "Hex" TEXT NOT NULL, "RelX" INTEGER NOT NULL, "RelY" INTEGER NOT NULL, "Name" TEXT NOT NULL, "Uwp" TEXT NOT NULL, "Remarks" TEXT NOT NULL, "Ix" TEXT NOT NULL, "Ex" TEXT NOT NULL, "Cx" TEXT NOT NULL, "N" TEXT NOT NULL, "B" TEXT NOT NULL, "Z" TEXT NOT NULL, "Pbg" TEXT NOT NULL, "W" TEXT NOT NULL, "A" TEXT NOT NULL, "Stellar" TEXT NOT NULL);
        CREATE TABLE "Borders" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "SectorId" INTEGER NOT NULL, "Path" TEXT NOT NULL, "Allegiance" TEXT, "Color" TEXT, "Style" TEXT, "RawJson" TEXT NOT NULL);
        CREATE TABLE "Routes" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "SectorId" INTEGER NOT NULL, "Start" TEXT NOT NULL, "End" TEXT NOT NULL, "StartOffsetX" INTEGER NOT NULL, "StartOffsetY" INTEGER NOT NULL, "EndOffsetX" INTEGER NOT NULL, "EndOffsetY" INTEGER NOT NULL, "Allegiance" TEXT, "Type" TEXT, "Color" TEXT, "Style" TEXT, "Width" REAL, "RawJson" TEXT NOT NULL);
        CREATE TABLE "SectorRefreshState" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "LastRefreshUtc" TEXT NOT NULL);
        CREATE TABLE "Campaigns" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "Name" TEXT NOT NULL, "Day" INTEGER NOT NULL, "Year" INTEGER NOT NULL, "LocationSectorId" INTEGER, "LocationHex" TEXT, "IsActive" INTEGER NOT NULL);
        CREATE TABLE "Characters" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "CampaignId" INTEGER NOT NULL, "Description" TEXT NOT NULL DEFAULT '', "IsNpc" INTEGER NOT NULL DEFAULT 0, "IsAnimal" INTEGER NOT NULL DEFAULT 0, "PlayerName" TEXT NOT NULL DEFAULT '', "Name" TEXT NOT NULL, "Race" TEXT NOT NULL DEFAULT '', "Upp" TEXT NOT NULL DEFAULT '', "Birthday" INTEGER NOT NULL DEFAULT 1, "NaturalDr" INTEGER NOT NULL DEFAULT 0, "Speed" INTEGER NOT NULL DEFAULT 6, "VisualDistance" INTEGER NOT NULL DEFAULT 0, "TokenImage" BLOB, "Inactive" INTEGER NOT NULL DEFAULT 0);
        CREATE TABLE "NPCs" ("CharacterId" INTEGER PRIMARY KEY, "Type" INTEGER NOT NULL, "Age" INTEGER, "Occupation" TEXT NOT NULL, "Gender" TEXT NOT NULL, "Quirks1" TEXT NOT NULL, "Quirks2" TEXT NOT NULL, "SkillLevel" INTEGER NOT NULL);
        CREATE TABLE "Animals" ("CharacterId" INTEGER PRIMARY KEY, "Shared" INTEGER NOT NULL, "Hits" INTEGER NOT NULL, "AnimalType" TEXT NOT NULL, "Behaviour" TEXT NOT NULL, "Traits" TEXT NOT NULL, "Description" TEXT NOT NULL);
        CREATE TABLE "AnimalAttacks" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "CharacterId" INTEGER NOT NULL, "Name" TEXT NOT NULL, "Damage" TEXT NOT NULL);
        CREATE TABLE "CharacterSkills" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "CharacterId" INTEGER NOT NULL, "Name" TEXT NOT NULL COLLATE NOCASE, "Level" INTEGER NOT NULL);
        CREATE TABLE "CareerTerms" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "CharacterId" INTEGER NOT NULL, "Sequence" INTEGER NOT NULL, "Service" TEXT NOT NULL, "SurvivalCheck" INTEGER NOT NULL, "AdvancementCheck" INTEGER NOT NULL, "CommissionCheck" INTEGER NOT NULL, "Notes" TEXT NOT NULL);
        CREATE TABLE "CharacterInjuryTolerances" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "CharacterId" INTEGER NOT NULL, "Sequence" INTEGER NOT NULL, "Tolerance" INTEGER NOT NULL);
        CREATE TABLE "Equipment" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "Kind" INTEGER NOT NULL, "Name" TEXT NOT NULL, "Protection" INTEGER NOT NULL DEFAULT 0, "ProtectionL" INTEGER, "ProtectionE" INTEGER, "ProtectionP" INTEGER, "ProtectionK" INTEGER, "Tl" INTEGER NOT NULL DEFAULT 0, "Rad" INTEGER NOT NULL DEFAULT 0, "Kg" TEXT NOT NULL DEFAULT '0.0', "Cost" TEXT NOT NULL DEFAULT '0.0', "RequiredSkill" TEXT, "Range" REAL NOT NULL DEFAULT 0, "Damage" TEXT NOT NULL DEFAULT '', "Magazine" TEXT NOT NULL DEFAULT '', "MagCost" TEXT NOT NULL DEFAULT '0.0', "Traits" TEXT NOT NULL DEFAULT '', "Notes" TEXT NOT NULL DEFAULT '');
        CREATE TABLE "CharacterEquipment" ("CharacterId" INTEGER NOT NULL, "EquipmentId" INTEGER NOT NULL, "XRayOutliningAid" INTEGER NOT NULL DEFAULT 0, "Equipped" INTEGER NOT NULL DEFAULT 0, "Quantity" INTEGER NOT NULL DEFAULT 1, "Scope" INTEGER NOT NULL DEFAULT 0, "TargetingSystem" INTEGER NOT NULL DEFAULT 0, "LaserSight" INTEGER NOT NULL DEFAULT 0, "HolographicSight" INTEGER NOT NULL DEFAULT 0, "Fof" INTEGER NOT NULL DEFAULT 0, "Phud" INTEGER NOT NULL DEFAULT 0, "SmartTracker" INTEGER NOT NULL DEFAULT 0, PRIMARY KEY ("CharacterId", "EquipmentId"));
        CREATE TABLE "CoverProtections" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "Name" TEXT NOT NULL COLLATE NOCASE, "Protection" INTEGER NOT NULL, "Hits" INTEGER NOT NULL);
        CREATE TABLE "Scenes" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "CampaignId" INTEGER NOT NULL, "Name" TEXT NOT NULL, "Image" BLOB NOT NULL, "ContentType" TEXT NOT NULL, "GridSize" INTEGER NOT NULL, "GridColour" TEXT NOT NULL, "GridOpacity" INTEGER NOT NULL, "GridlineWidth" REAL NOT NULL, "FogState" TEXT, "FogEnabled" INTEGER NOT NULL DEFAULT 0, "PolygonState" TEXT, "AmbientVisualDistance" INTEGER NOT NULL DEFAULT 0, "EncounterState" TEXT, "Revision" INTEGER NOT NULL);
        CREATE TABLE "SceneTokens" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "SceneId" INTEGER NOT NULL, "CharacterId" INTEGER NOT NULL, "Name" TEXT NOT NULL DEFAULT '', "HasCustomName" INTEGER NOT NULL DEFAULT 0, "InstanceNumber" INTEGER, "IsVisible" INTEGER NOT NULL DEFAULT 1, "Column" INTEGER, "Row" INTEGER);
        CREATE TABLE "Starships" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "CampaignId" INTEGER NOT NULL, "Name" TEXT NOT NULL, "Classification" TEXT NOT NULL, "TechLevel" INTEGER NOT NULL, "Displacement" INTEGER NOT NULL, "DamageTaken" INTEGER NOT NULL, "Prototype" INTEGER NOT NULL, "PurchaseCost" TEXT NOT NULL, "MaintenanceCost" TEXT NOT NULL, "Crew" TEXT NOT NULL, "Equipped" INTEGER NOT NULL);
        CREATE TABLE "StarshipSystems" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "StarshipId" INTEGER NOT NULL, "Type" INTEGER NOT NULL, "Sequence" INTEGER NOT NULL, "Description" TEXT NOT NULL, "Displacement" TEXT NOT NULL, "Cost" TEXT NOT NULL, "PowerRequirement" TEXT NOT NULL, "Rating" INTEGER NOT NULL);
        CREATE TABLE "TradeMarkets" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "SectorId" INTEGER NOT NULL, "Hex" TEXT NOT NULL, "Mode" TEXT NOT NULL, "ResultJson" TEXT NOT NULL);
        CREATE TABLE "TransportMarkets" ("Id" INTEGER PRIMARY KEY AUTOINCREMENT, "SectorId" INTEGER NOT NULL, "Hex" TEXT NOT NULL, "Kind" TEXT NOT NULL, "ResultJson" TEXT NOT NULL);
        """;

    /// <summary>Builds an old single-file database with three campaigns, in write-ahead mode as
    /// EF created the real one: a Traveller and an NPC with a full sheet, a shared animal with
    /// tokens in two campaigns' scenes, a campaign-only animal, starships, markets and a sector.</summary>
    private static void BuildLegacy(string path, string migration)
    {
        var png = SceneImageChecks.Png(16, 16);
        var encounter = JsonSerializer.Serialize(
            new EncounterSnapshot(
                false,
                0,
                null,
                0,
                [],
                null,
                [],
                new Dictionary<int, CombatHealth> { [3] = new(0, 0, 7) }
            )
        );
        var market = JsonSerializer.Serialize(MarketGenerator.Generate("Broker", 0, "", () => 3));
        var passengers = JsonSerializer.Serialize(
            PassengerTraffic.Roll("A788899-C", "A", 2, 1, () => 1)
        );
        Sql(path, "PRAGMA journal_mode = WAL;");
        Sql(path, LegacySchema);
        Sql(
            path,
            """
            INSERT INTO "__EFMigrationsHistory" VALUES ('20261020100154_InitialCreate', '11.0.0'), ($migration, '11.0.0');
            INSERT INTO "Sectors" ("Id", "X", "Y", "Milieu", "Name", "Abbreviation", "Stylesheet", "DataImportedUtc") VALUES (7, -4, -1, 'M1105', 'Spinward Marches', 'Spin', 'border.Im { color: red; }', '2026-11-02 11:30:00');
            INSERT INTO "SectorNames" ("SectorId", "Text", "Lang") VALUES (7, 'Spinward Marches', 'en');
            INSERT INTO "Subsectors" ("SectorId", "Letter", "Name") VALUES (7, 'C', 'Regina');
            INSERT INTO "Allegiances" ("SectorId", "Code", "Name", "ShortName") VALUES (7, 'ImDd', 'Third Imperium, Domain of Deneb', 'Imperium');
            INSERT INTO "Systems" ("Id", "SectorId", "SubsectorLetter", "Hex", "RelX", "RelY", "Name", "Uwp", "Remarks", "Ix", "Ex", "Cx", "N", "B", "Z", "Pbg", "W", "A", "Stellar")
                VALUES (40, 7, 'C', '1910', -110, -70, 'Regina', 'A788899-C', 'Ri Pa Ph An Cp', '', '', '', '', 'NS', '', '703', '8', 'ImDd', 'F7 V'),
                       (41, 7, 'C', '1912', -110, -68, 'Yori', 'C360757-A', 'De Ri', '', '', '', '', '', '', '112', '9', 'ImDd', 'M1 V');
            INSERT INTO "Borders" ("SectorId", "Path", "Allegiance", "Color", "RawJson") VALUES (7, '0101 0102 0101', 'ImDd', 'red', '{}');
            INSERT INTO "Routes" ("SectorId", "Start", "End", "StartOffsetX", "StartOffsetY", "EndOffsetX", "EndOffsetY", "Allegiance", "Color", "RawJson") VALUES (7, '1910', '1912', 0, 0, 0, 0, 'ImDd', 'green', '{}');
            INSERT INTO "SectorRefreshState" ("Id", "LastRefreshUtc") VALUES (1, '2026-11-02 11:30:00');

            INSERT INTO "Campaigns" VALUES (1, 'Alpha Run', 5, 1105, 7, '1910', 0), (2, 'Beta Run', 9, 1106, NULL, NULL, 1), (3, 'Alpha-Run!', 1, 1105, NULL, NULL, 0);

            INSERT INTO "Equipment" ("Id", "Kind", "Name", "Tl", "Kg", "Cost", "Range", "Damage", "Magazine", "MagCost", "Traits", "Notes", "RequiredSkill")
                VALUES (1, 1, 'Rifle', 7, '4.5', '500.0', 150.5, '3D', '20', '10.0', 'Auto 2', 'Kept', 'Gun Combat (Slug)');
            INSERT INTO "Equipment" ("Id", "Kind", "Name", "Protection", "ProtectionL", "Tl", "Rad", "Kg", "Cost", "RequiredSkill")
                VALUES (2, 0, 'Cloth', 8, 2, 10, 5, '2.5', '250.0', 'Vacc Suit');
            INSERT INTO "CoverProtections" VALUES (1, 'Vegetation', 5, 1), (2, 'Tree Trunk', 6, 8), (30, 'Crate', 3, 9);

            INSERT INTO "Characters" ("Id", "CampaignId", "Name", "PlayerName", "Race", "Upp", "Birthday", "NaturalDr", "Speed", "VisualDistance", "Description", "TokenImage")
                VALUES (1, 1, 'Ava', 'Paul', 'Human', '789ABC', 120, 1, 7, 12, 'Scout', $png);
            INSERT INTO "Characters" ("Id", "CampaignId", "Name", "Race", "Upp", "IsNpc", "Description") VALUES (2, 1, 'Guard', 'Vargr', '987654', 1, 'On watch');
            INSERT INTO "Characters" ("Id", "CampaignId", "Name", "Upp", "Inactive") VALUES (3, 2, 'Bo', '777777', 0);
            INSERT INTO "Characters" ("Id", "CampaignId", "Name", "Race", "IsAnimal", "Speed", "TokenImage") VALUES (4, 1, 'Wolf', 'Animal', 1, 9, $png);
            INSERT INTO "Characters" ("Id", "CampaignId", "Name", "Race", "IsAnimal", "Speed") VALUES (5, 2, 'Boar', 'Animal', 1, 5);
            INSERT INTO "NPCs" VALUES (2, 2, 35, 'Sentry', 'Female', 'Alert', 'Quiet', 3);
            INSERT INTO "Animals" VALUES (4, 1, 12, 'Carnivore', 'Hunter', 'Small (-1)', 'Grey and lean'), (5, 0, 20, 'Omnivore', 'Gatherer', '', '');
            INSERT INTO "AnimalAttacks" ("Id", "CharacterId", "Name", "Damage") VALUES (10, 4, 'Bite', '1D'), (11, 4, 'Claw', '1D+1');
            INSERT INTO "CharacterSkills" ("CharacterId", "Name", "Level")
                VALUES (1, 'Pilot (Spacecraft)', 1), (2, 'Recon', 1), (2, 'Gun Combat (Slug)', 2), (4, 'Melee (Natural)', 1);
            INSERT INTO "CareerTerms" ("CharacterId", "Sequence", "Service", "SurvivalCheck", "AdvancementCheck", "CommissionCheck", "Notes")
                VALUES (1, 1, 'Scout', 1, 1, 0, 'First term'), (2, 1, 'Army', 1, 0, 0, '');
            INSERT INTO "CharacterInjuryTolerances" ("CharacterId", "Sequence", "Tolerance") VALUES (2, 1, 5), (4, 1, 6), (4, 2, 17);
            INSERT INTO "CharacterEquipment" ("CharacterId", "EquipmentId", "Equipped", "Quantity", "Scope") VALUES (2, 1, 1, 2, 1), (2, 2, 0, 1, 0), (3, 2, 1, 1, 0);

            INSERT INTO "Scenes" ("Id", "CampaignId", "Name", "Image", "ContentType", "GridSize", "GridColour", "GridOpacity", "GridlineWidth", "FogState", "FogEnabled", "AmbientVisualDistance", "EncounterState", "Revision")
                VALUES (1, 1, 'Dock', $png, 'image/png', 50, '#112233', 40, 1.5, '[{"Column":0,"Row":0}]', 1, 24, $encounter, 3);
            INSERT INTO "Scenes" ("Id", "CampaignId", "Name", "Image", "ContentType", "GridSize", "GridColour", "GridOpacity", "GridlineWidth", "Revision")
                VALUES (2, 2, 'Wilds', $png, 'image/png', 100, '#000000', 50, 2, 1);
            INSERT INTO "SceneTokens" ("Id", "SceneId", "CharacterId", "Name", "InstanceNumber", "IsVisible", "Column", "Row")
                VALUES (1, 1, 1, '', NULL, 1, 1, 1),
                       (2, 1, 2, 'Guard', 1, 0, NULL, NULL),
                       (3, 1, 4, 'Wolf 1', 1, 1, 3, 3),
                       (4, 1, 4, 'Wolf 2', 2, 1, NULL, NULL),
                       (5, 2, 3, '', NULL, 1, NULL, NULL),
                       (6, 2, 4, 'Wolf', 1, 1, 2, 2),
                       (7, 2, 5, 'Boar', 1, 1, NULL, NULL);

            INSERT INTO "Starships" VALUES (1, 1, 'Beowulf', 'Free Trader', 12, 200, 3, 0, '22.5', '1875.0', 'Pilot', 1), (2, 2, 'Scout', 'Type-S', 12, 100, 0, 1, '10.0', '833.0', '', 1);
            INSERT INTO "StarshipSystems" ("StarshipId", "Type", "Sequence", "Description", "Displacement", "Cost", "PowerRequirement", "Rating")
                VALUES (1, 0, 1, 'Standard hull', '0.0', '10.0', '0.0', 80), (1, 0, 2, 'Reinforced', '0.0', '2.5', '0.0', 8), (2, 0, 1, 'Scout hull', '0.0', '5.0', '0.0', 40);
            INSERT INTO "TradeMarkets" ("SectorId", "Hex", "Mode", "ResultJson") VALUES (7, '1910', 'Broker', $market);
            INSERT INTO "TransportMarkets" ("SectorId", "Hex", "Kind", "ResultJson") VALUES (7, '1910', 'Passengers', $passengers);
            """,
            ("$migration", migration),
            ("$png", png),
            ("$encounter", encounter),
            ("$market", market),
            ("$passengers", passengers)
        );
    }

    private static async Task LegacyConversionAsync()
    {
        // The data folder already holds the two shared files as a first start leaves them: the
        // schema, the seeded cover table and nothing else.
        using var data = new TestData(campaign: null);
        var locations = data.Locations;
        var legacy = Path.Combine(locations.UserDirectory, LegacyConverter.LegacyFileName);
        BuildLegacy(legacy, LegacyConverter.RequiredMigration);
        var legacyHash = Hash(legacy);
        Check(
            IsWriteAhead(legacy) && NoSidecars(data.Root),
            "The old file is in write-ahead mode, as EF created it"
        );
        var png = SceneImageChecks.Png(16, 16);

        var report = LegacyConverter.Convert(legacy, locations);
        Check(
            report.Matches,
            "Every row of the old file is accounted for: "
                + string.Join(
                    ", ",
                    report
                        .Counts.Where(c => !c.Matches)
                        .Select(c => $"{c.Table} {c.Legacy}/{c.Converted}")
                )
        );
        Check(
            Hash(legacy) == legacyHash && NoSidecars(data.Root),
            "The old file is left byte-for-byte as it was, with nothing beside it"
        );
        Check(
            report.Files.SequenceEqual([
                locations.ChartedSpacePath,
                locations.CoreDataPath,
                locations.CampaignPath("alpha-run"),
                locations.CampaignPath("beta-run"),
                locations.CampaignPath("alpha-run-2"),
            ])
                && report.Files.All(File.Exists)
                && report.Files.All(f => JournalMode(f) == "delete"),
            "The conversion writes the two shared files and one self-contained file per campaign"
        );
        Check(
            report.CurrentCampaign == "beta-run" && Remembered(locations) == "beta-run",
            "The campaign that was active is the one remembered"
        );
        foreach (
            var (table, expected) in new (string, long)[]
            {
                ("Sectors", 1),
                ("Systems", 2),
                ("Equipment", 2),
                ("CoverProtections", 3),
                ("Animals", 2),
                ("AnimalAttacks", 2),
                ("AnimalSkills", 1),
                ("AnimalInjuryTolerances", 2),
                ("Campaigns", 3),
                ("Characters", 3),
                ("NPCs", 1),
                ("CharacterSkills", 3),
                ("CareerTerms", 2),
                ("CharacterInjuryTolerances", 1),
                ("CharacterEquipment", 3),
                ("Scenes", 2),
                ("SceneTokens", 7),
                ("Starships", 2),
                ("StarshipSystems", 3),
                ("TradeMarkets", 3),
                ("TransportMarkets", 3),
            }
        )
            Check(
                report.Counts.Single(c => c.Table == table) is { Matches: true } count
                    && count.Converted == expected,
                $"The report counts {expected} converted rows of {table}"
            );

        // What the app sees when it starts on the converted files. The old file is still in the
        // user's folder and is not taken for a campaign.
        data.Provider.PrepareMtuData();
        var campaigns = await data.Campaigns.ListAsync();
        Check(
            campaigns
                .Select(c => (c.Key, c.Name))
                .SequenceEqual([
                    ("alpha-run", "Alpha Run"),
                    ("alpha-run-2", "Alpha-Run!"),
                    ("beta-run", "Beta Run"),
                ])
                && campaigns.Single(c => c.IsActive).Key == "beta-run"
                && campaigns.Single(c => c.Key == "alpha-run")
                    is { Day: 5, Year: 1105, LocationSectorId: 7, LocationHex: "1910" }
                && campaigns.Single(c => c.Key == "beta-run")
                    is { Day: 9, Year: 1106, LocationSectorId: null },
            "Each campaign has its own file, named after it, with its date and location"
        );
        Check(
            Hash(legacy) == legacyHash && File.Exists(legacy) && NoSidecars(data.Root),
            "Starting the app leaves the old file alone, with nothing beside it"
        );

        // charted-space.dat
        var statistics = await data.SectorData.GetStatisticsAsync();
        var catalogue = data.Provider.GetRequiredService<SystemDataProvider>();
        await catalogue.InitializeAsync();
        Check(
            statistics
                is {
                    Sectors: 1,
                    SectorNames: 1,
                    Subsectors: 1,
                    Systems: 2,
                    Allegiances: 1,
                    Borders: 1,
                    Routes: 1
                }
                && statistics.LastRefreshUtc
                    == new DateTime(2026, 11, 2, 11, 30, 0, DateTimeKind.Utc)
                && catalogue.Catalogue.SectorsById[7].Name == "Spinward Marches"
                && catalogue.Catalogue.SystemsById[40].MainWorld
                    is { Name: "Regina", AllegianceName: "Third Imperium, Domain of Deneb" },
            "Sector data is moved to charted-space.dat with its Ids and refresh time"
        );

        // core-data.dat
        var equipment = await data.Equipment.ListAsync();
        var cover = await data.Cover.ListAsync();
        var animals = await data.Animals.ListAsync();
        var wolf = animals.Single(a => a.Character.Name == "Wolf");
        Check(
            equipment.Select(e => (e.Id, e.Name)).SequenceEqual([(2, "Cloth"), (1, "Rifle")])
                && equipment.Single(e => e.Id == 1)
                    is { Range: 150.5, Kg: 4.5m, Cost: 500m, RequiredSkill: "Gun Combat (Slug)" }
                && equipment.Single(e => e.Id == 2) is { Protection: 8, ProtectionL: 2, Rad: 5 },
            "The equipment catalogue is moved to core-data.dat with its Ids"
        );
        Check(
            cover.Select(c => c.Name).SequenceEqual(["Crate", "Tree Trunk", "Vegetation"])
                && cover.Single(c => c.Name == "Vegetation").Protection == 5
                && cover.Single(c => c.Name == "Crate").Id == 30,
            "The old file's cover table, edits and deletions included, replaces the seeded one"
        );
        Check(
            animals
                .Select(a => (a.Character.Id, a.Character.Name))
                .SequenceEqual([(5, "Boar"), (4, "Wolf")])
                && wolf
                    is {
                        Hits: 12,
                        AnimalType: "Carnivore",
                        Behaviour: "Hunter",
                        Traits: "Small (-1)",
                        Description: "Grey and lean"
                    }
                && wolf.Character.Speed == 9
                && wolf.Character.TokenImage!.SequenceEqual(png)
                && wolf.Character.Skills!.Single() is { Name: "Melee (Natural)", Level: 1 }
                && wolf.NaturalAttacks.SequenceEqual([new("Bite", "1D"), new("Claw", "1D+1")])
                && wolf.Character.InjuryTolerances!.SequenceEqual([
                    (InjuryTolerance)6,
                    (InjuryTolerance)17,
                ]),
            "Every animal, shared or not, is moved to the bestiary with its old character's Id, name, speed, token, skills, attacks and tolerance"
        );

        // The campaign that was active: Beta Run.
        Check(
            (await data.Characters.ListAsync()).Single() is { Id: 3, Name: "Bo" } bo
                && bo.Equipment!.Single().Id == 2
                && !(await data.Npcs.ListAsync()).Any()
                && (await data.Scenes.ListAsync()).Single() is { Id: 2, Name: "Wilds" }
                && (await data.Starships.ListAsync()).Single()
                    is { Name: "Scout", Equipped: true, Prototype: true, Systems.Count: 1 },
            "A campaign file holds its own Travellers, scenes and starships and no one else's"
        );
        var wilds = await data.Scenes.CombatantsAsync(2);
        Check(
            wilds
                .Select(e => (e.Id, e.CharacterId, e.Name))
                .SequenceEqual([(5, 3, "Bo"), (6, -4, "Wolf"), (7, -5, "Boar")])
                && wilds.Single(e => e.Id == 6)
                    is { IsAnimal: true, AnimalHits: 12, Column: 2, Row: 2, HasTokenImage: true }
                && wilds.Single(e => e.Id == 7) is { IsAnimal: true, AnimalHits: 20 },
            "Tokens of animals became tokens that name the animal in the bestiary, the shared one from another campaign included"
        );
        Check(
            await data.Trading.GetAsync(7, "1910", "Broker") is { Mode: "Broker" }
                && await data.Passengers.GetAsync(7, "1910") is not null,
            "The markets, which every campaign shared, are in this campaign's file"
        );

        // Alpha Run.
        await data.Campaigns.ActivateAsync("alpha-run");
        var ava = (await data.Characters.ListAsync()).Single();
        var guard = (await data.Npcs.ListAsync()).Single();
        Check(
            ava
                is {
                    Id: 1,
                    Name: "Ava",
                    PlayerName: "Paul",
                    Race: "Human",
                    Upp: "789ABC",
                    Birthday: 120,
                    NaturalDr: 1,
                    Speed: 7,
                    VisualDistance: 12,
                    Description: "Scout"
                }
                && ava.TokenImage!.SequenceEqual(png)
                && ava.Skills!.Single() is { Name: "Pilot (Spacecraft)", Level: 1 }
                && ava.Career!.Single()
                    is { Service: "Scout", Advancement: true, Notes: "First term" },
            "A Traveller keeps every field, their token, skills and career"
        );
        var guardGear = await data.Equipment.ListDetailsForCharacterAsync(guard.Character.Id);
        Check(
            guard
                is {
                    Occupation: "Sentry",
                    Gender: "Female",
                    Quirks1: "Alert",
                    Quirks2: "Quiet",
                    Age: 35,
                    SkillLevel: NpcSkillLevel.Practitioner,
                    Type: NpcType.Combatant
                }
                && guard.Character is { Id: 2, Race: "Vargr", Description: "On watch" }
                && guard.Character.Skills!.Count == 2
                && guard.Character.Career!.Single().Service == "Army"
                && guard.Character.InjuryTolerances!.Single() == (InjuryTolerance)5
                && guardGear.Select(g => g.Equipment.Id).SequenceEqual([2, 1])
                && guardGear.Single(g => g.Equipment.Id == 1)
                    is { Equipped: true, Quantity: 2, Scope: true }
                && !guardGear.Single(g => g.Equipment.Id == 2).Equipped,
            "An NPC keeps its profile, skills, career, tolerance and equipment, which still finds the catalogue"
        );
        var dock = (await data.Scenes.ListAsync()).Single();
        var roster = await data.Scenes.CombatantsAsync(1);
        Check(
            dock
                is {
                    Id: 1,
                    Name: "Dock",
                    GridSize: 50,
                    GridColour: "#112233",
                    GridOpacity: 40,
                    GridlineWidth: 1.5,
                    Revision: 3,
                    HasTravellers: true,
                    AmbientVisualDistance: 24
                }
                && (await data.Scenes.ImageAsync("alpha-run", 1))!.Bytes.SequenceEqual(png)
                && await data.Scenes.FogEnabledAsync(1)
                && (await data.Scenes.LoadFogAsync(1)).Single() == new FogCell(0, 0),
            "A scene keeps its image, grid, fog and Ambient Light"
        );
        Check(
            roster
                .Select(e => (e.Id, e.CharacterId, e.Name))
                .SequenceEqual([
                    (1, 1, "Ava"),
                    (3, -4, "Wolf 1"),
                    (4, -4, "Wolf 2"),
                    (2, 2, "Guard"),
                ])
                && roster.Single(e => e.Id == 1) is { Column: 1, Row: 1 }
                && roster.Single(e => e.Id == 2) is { IsVisible: false, OnMap: false }
                && roster.Single(e => e.Id == 3) is { IsAnimal: true, Column: 3, Row: 3 },
            "A scene's tokens keep their Ids, names, places and visibility"
        );
        Check(
            (await data.Scenes.LoadEncounterAsync(1))!.Attributes![3] == new CombatHealth(0, 0, 7),
            "The Combat Tracker's saved state still matches its tokens"
        );
        Check(
            (await data.Starships.ListAsync()).Single()
                is {
                    Name: "Beowulf",
                    Classification: "Free Trader",
                    DamageTaken: 3,
                    Equipped: true,
                    Systems.Count: 2
                }
                && await data.Trading.GetAsync(7, "1910", "Broker") is not null,
            "Each campaign has its own equipped starship, and its own copy of the markets"
        );
        var alpha = locations.CampaignPath("alpha-run");
        Check(
            Count(
                alpha,
                "SELECT COUNT(*) FROM pragma_table_info('Characters') WHERE name IN ('CampaignId', 'IsAnimal')"
            ) == 0
                && Count(
                    alpha,
                    "SELECT COUNT(*) FROM pragma_table_info('Scenes') WHERE name = 'CampaignId'"
                ) == 0
                && Count(
                    alpha,
                    "SELECT COUNT(*) FROM pragma_table_info('Campaigns') WHERE name = 'IsActive'"
                ) == 0
                && Count(alpha, "SELECT COUNT(*) FROM Characters") == 2
                && Count(alpha, "SELECT COUNT(*) FROM Campaigns") == 1
                && Count(alpha, "SELECT COUNT(*) FROM SceneTokens WHERE AnimalId = 4") == 2
                && Count(locations.CampaignPath("alpha-run-2"), "SELECT COUNT(*) FROM Characters")
                    == 0
                && Count(locations.CampaignPath("alpha-run-2"), "SELECT COUNT(*) FROM TradeMarkets")
                    == 1
                && Count(
                    locations.CoreDataPath,
                    "SELECT COUNT(*) FROM pragma_table_info('Animals') WHERE name = 'Shared'"
                ) == 0,
            "A campaign file has no campaign id, animal or active-campaign columns, and only its own rows"
        );
        // New rows carry on after the highest converted Id.
        Check(
            await data.Animals.SaveAsync(
                new Animal(
                    new Character(0, "", "Newcomer", "Animal", "", 0),
                    4,
                    "Omnivore",
                    "Eater",
                    "",
                    []
                )
            ) == 6
                && (
                    await data.Equipment.SaveAsync(
                        new EquipmentItem { Kind = EquipmentKind.Weapon, Name = "Pistol" }
                    )
                ).Id == 3,
            "A new animal or item is numbered after the converted ones"
        );

        // Converting again must not overwrite anything.
        var converted = data.FileHashes();
        try
        {
            LegacyConverter.Convert(legacy, locations);
            throw new Exception("The old file was converted over existing campaign files");
        }
        catch (InvalidOperationException) { }
        Check(
            Changed(converted, data.FileHashes()).Length == 0,
            "A refused conversion changes no file"
        );

        using (var other = new TestData(campaign: null))
        {
            // Shared files that already hold data are not converted over.
            var copy = Path.Combine(other.Locations.UserDirectory, LegacyConverter.LegacyFileName);
            File.Copy(legacy, copy);
            await other.Equipment.SaveAsync(new EquipmentItem { Name = "Already here" });
            try
            {
                LegacyConverter.Convert(copy, other.Locations);
                throw new Exception("The old file was converted over a catalogue that holds data");
            }
            catch (InvalidOperationException) { }
            Check(
                (await other.Equipment.ListAsync()).Single().Name == "Already here"
                    && !other.Library.List().Any(),
                "A shared file that already holds data stops the conversion before anything is written"
            );
            try
            {
                LegacyConverter.Convert(
                    Path.Combine(other.Locations.UserDirectory, "missing.dat"),
                    other.Locations
                );
                throw new Exception("A missing old file was converted");
            }
            catch (FileNotFoundException) { }
        }

        using (var busy = new TestData(campaign: null))
        {
            // The old file while something still has it open: the latest change is only in its
            // write-ahead log so far, and the conversion must still pick it up.
            var open = Path.Combine(busy.Locations.UserDirectory, LegacyConverter.LegacyFileName);
            BuildLegacy(open, LegacyConverter.RequiredMigration);
            var settled = Hash(open);
            using (
                var connection = new SqliteConnection(
                    new SqliteConnectionStringBuilder
                    {
                        DataSource = open,
                        Pooling = false,
                    }.ToString()
                )
            )
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText =
                        "INSERT INTO \"Campaigns\" (\"Name\", \"Day\", \"Year\", \"IsActive\") VALUES ('Late Arrival', 2, 1107, 0)";
                    command.ExecuteNonQuery();
                }
                Check(
                    Hash(open) == settled && new FileInfo(open + "-wal").Length > 0,
                    "The latest change to the old file is in its write-ahead log"
                );
                var late = LegacyConverter.Convert(open, busy.Locations);
                Check(
                    late.Matches
                        && late.Files.Contains(busy.Locations.CampaignPath("late-arrival"))
                        && busy.Library.List().Single(c => c.Key == "late-arrival")
                            is { Name: "Late Arrival", Day: 2, Year: 1107 }
                        && Hash(open) == settled,
                    "A change still in the old file's write-ahead log is converted too"
                );
            }
        }

        using (var outdated = new TestData(campaign: null))
        {
            // An old file that an earlier version of the app left on an earlier schema.
            var old = Path.Combine(
                outdated.Locations.UserDirectory,
                LegacyConverter.LegacyFileName
            );
            BuildLegacy(old, "20261122040000_InjuryToleranceRecords");
            var before = outdated.FileHashes();
            try
            {
                LegacyConverter.Convert(old, outdated.Locations);
                throw new Exception("An old file on another schema version was converted");
            }
            catch (InvalidOperationException) { }
            Check(
                Changed(before, outdated.FileHashes()).Length == 0
                    && !outdated.Library.List().Any()
                    && NoSidecars(outdated.Root),
                "An old file on another schema version is refused and nothing is written"
            );
        }
    }
}
