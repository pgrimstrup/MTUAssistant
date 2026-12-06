using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MTU.Core;
using MTU.Core.Data;

public static class CareerChecks
{
    /// <summary>Migrates an older campaign file, whose Military Academy terms could hold the
    /// commission, to the Graduated, Honors and Direct Entry Officer columns and back. The older
    /// rows are written with SQL, so later changes to the entities don't break this.</summary>
    private static void GraduationMigration(string path)
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new Exception(message);
        }
        long Scalar(string sql)
        {
            SqliteConnection.ClearAllPools();
            using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Convert.ToInt64(command.ExecuteScalar());
        }
        const string columns =
            "SELECT COUNT(*) FROM pragma_table_info('CareerTerms') WHERE name IN ('Graduated', 'Honors', 'DirectEntryOfficer')";
        const string before = "20261206040000_NaturalDrToProtectionAugments";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
        {
            db.GetService<IMigrator>().Migrate(before);
            db.Database.ExecuteSqlRaw("PRAGMA journal_mode = DELETE;");
        }
        Check(Scalar(columns) == 0, "The older schema has no graduation columns");
        // 1: Academy commission, then the Navy. 2: Academy commission, a Scout term, then the Army.
        // 3: Academy without a commission, then the Marines. 4: University, then a Navy commission.
        Scalar(
            """
            INSERT INTO Campaigns (Id, Name, Day, Year, IsActive) VALUES (1, 'Old', 1, 1105, 1);
            INSERT INTO Characters (Id, Description, IsNpc, CampaignId, PlayerName, Name, Race,
                Upp, VisualDistance, Inactive)
            VALUES (1, '', 0, 1, '', 'Cadet', '', '777777', 0, 0),
                   (2, '', 0, 1, '', 'Wanderer', '', '777777', 0, 0),
                   (3, '', 0, 1, '', 'Dropout', '', '777777', 0, 0),
                   (4, '', 0, 1, '', 'Scholar', '', '777777', 0, 0);
            INSERT INTO CareerTerms (Id, CharacterId, Sequence, Service, SurvivalCheck,
                AdvancementCheck, CommissionCheck, Notes)
            VALUES (1, 1, 1, 'Military Academy', 1, 0, 1, ''),
                   (2, 1, 2, 'Navy', 1, 1, 0, 'First cruise'),
                   (3, 1, 3, 'Navy', 1, 1, 0, ''),
                   (4, 2, 1, 'Military Academy', 1, 0, 1, ''),
                   (5, 2, 2, 'Scout', 1, 0, 0, ''),
                   (6, 2, 3, 'Army', 1, 1, 0, ''),
                   (7, 3, 1, 'Military Academy', 1, 0, 0, ''),
                   (8, 3, 2, 'Marine', 1, 0, 0, ''),
                   (9, 4, 1, 'University', 1, 0, 0, ''),
                   (10, 4, 2, 'Navy', 1, 0, 1, '');
            SELECT 0;
            """
        );
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
            db.GetService<IMigrator>().Migrate();
        Check(
            Scalar(columns) == 3
                && Scalar("SELECT COUNT(*) FROM CareerTerms") == 10
                && Scalar("SELECT COUNT(*) FROM CareerTerms WHERE Notes = 'First cruise'") == 1,
            "The graduation columns are added and the terms are kept"
        );
        Check(
            Scalar(
                "SELECT COUNT(*) FROM CareerTerms WHERE Id IN (1, 4) AND Graduated = 1 AND Honors = 0 AND CommissionCheck = 0"
            ) == 2
                && Scalar("SELECT COUNT(*) FROM CareerTerms WHERE Graduated = 1") == 2
                && Scalar(
                    "SELECT COUNT(*) FROM CareerTerms WHERE Service = 'Military Academy' AND CommissionCheck = 1"
                ) == 0,
            "A Military Academy commission becomes a graduation"
        );
        Check(
            Scalar(
                "SELECT COUNT(*) FROM CareerTerms WHERE Id = 2 AND DirectEntryOfficer = 1 AND AdvancementCheck = 1"
            ) == 1
                && Scalar("SELECT COUNT(*) FROM CareerTerms WHERE DirectEntryOfficer = 1") == 1
                && Scalar("SELECT CommissionCheck FROM CareerTerms WHERE Id = 10") == 1,
            "Only the military term straight after a commissioned Academy term becomes a Direct Entry Officer's"
        );
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        {
            var cadet = CareerService.Numbered(
                db.CareerTerms.AsNoTracking().Where(t => t.CharacterId == 1).ToArray()
            );
            Check(
                CareerRules.Rank(cadet, "Navy") is { Terms: 2, Officer: 3, Label: "O-3" },
                "A migrated Academy graduate keeps the rank they held"
            );
        }
        Scalar(
            "UPDATE CareerTerms SET Graduated = 1, Honors = 1 WHERE Id = 9; UPDATE CareerTerms SET DirectEntryOfficer = 1, CommissionCheck = 0 WHERE Id = 10; SELECT 0;"
        );
        using (var db = new CampaignDbContext(CampaignDbContext.Options(path)))
        using (db.Write())
            db.GetService<IMigrator>().Migrate(before);
        Check(
            Scalar(columns) == 0
                && Scalar("SELECT COUNT(*) FROM CareerTerms") == 10
                && Scalar("SELECT COUNT(*) FROM CareerTerms WHERE CommissionCheck = 1") == 2
                && Scalar(
                    "SELECT COUNT(*) FROM CareerTerms WHERE Id IN (1, 10) AND CommissionCheck = 1"
                ) == 2,
            "Rolling back returns a Direct Entry Officer's commission to the Academy term, or to the term itself after University"
        );
    }

    public static async Task RunAsync()
    {
        static void Check(bool condition, string message)
        {
            if (!condition)
                throw new Exception(message);
        }
        static async Task Rejects(Func<Task> action, string message)
        {
            try
            {
                await action();
            }
            catch (ArgumentException)
            {
                return;
            }
            throw new Exception(message);
        }
        var nextId = 0;
        CareerTerm Term(
            int number,
            string service,
            bool advancement = false,
            bool commission = false,
            bool graduated = false,
            bool honors = false,
            bool directEntry = false
        ) =>
            new(
                ++nextId,
                1,
                number,
                service,
                true,
                advancement,
                commission,
                "",
                graduated,
                honors,
                directEntry
            );

        // Rank rules.
        Check(
            CareerRules.Rank([], "Navy")
                is {
                    Terms: 0,
                    Enlisted: 0,
                    Officer: null,
                    Highest: 0,
                    Label: "E-0",
                    Military: true
                },
            "A recruit with no terms is E-0"
        );
        var enlisted = new[] { Term(1, "Navy", true), Term(2, "Navy"), Term(3, "Navy", true) };
        Check(
            CareerRules.Rank(enlisted, "navy")
                is { Terms: 3, Enlisted: 2, Officer: null, Label: "E-2" },
            "Each successful Advancement Check adds one enlisted rank"
        );
        var commissioned = enlisted.Append(Term(4, "Navy", commission: true)).ToArray();
        Check(
            CareerRules.Rank(commissioned, "Navy")
                is { Enlisted: 2, Officer: 1, Highest: 2, Label: "E-2" },
            "A commission starts officer rank at O-1, and the highest rank is the larger number"
        );
        var promoted = commissioned
            .Append(Term(5, "Navy", true))
            .Append(Term(6, "Navy", true))
            .ToArray();
        Check(
            CareerRules.Rank(promoted, "Navy")
                is { Enlisted: 2, Officer: 3, Highest: 3, Label: "O-3" },
            "Advancement after a commission raises officer rank, not enlisted rank"
        );
        Check(
            CareerRules.Rank([Term(1, "Marine", true, true)], "Marine")
                is { Enlisted: 0, Officer: 1, Label: "O-1" },
            "A commission is the term's one promotion, so an advancement in the same term is ignored"
        );
        Check(
            CareerRules.Rank(
                [Term(1, "Army", commission: true), Term(2, "Army", commission: true)],
                "Army"
            )
                is { Officer: 1 },
            "A second commission does not add rank"
        );
        Check(
            CareerRules.Rank([Term(1, "Scout", true, true), Term(2, "Scout", true)], "Scout")
                is { Enlisted: 2, Officer: null, Highest: 2, Label: "Rank 2", Military: false },
            "Non-military services ignore commissions and count advancements"
        );
        var mixed = new[]
        {
            Term(1, "Navy", true),
            Term(2, "Scout", true),
            Term(3, "Navy", true),
            Term(4, "Belter"),
            Term(5, "Military Academy", commission: true),
        };
        Check(
            CareerRules.HighestRank(mixed, "Navy") == 2
                && CareerRules.HighestRank(mixed, "Scout") == 1
                && CareerRules.HighestRank(mixed, "Army") == 0
                && CareerRules.HighestRank(null, "Navy") == 0
                && CareerRules.Rank(mixed, "Military Academy")
                    is { Terms: 1, Officer: null, Highest: 0, Military: false },
            "Rank is counted within each service, including non-consecutive terms"
        );
        // Graduation and Direct Entry Officers.
        var graduate = new[]
        {
            Term(1, "Military Academy", graduated: true),
            Term(2, "Navy", true, directEntry: true),
            Term(3, "Navy", true),
        };
        Check(
            CareerRules.Rank(graduate.Take(1), "Navy") is { Terms: 0, Highest: 0 }
                && CareerRules.Rank(graduate.Take(2), "Navy")
                    is { Terms: 1, Enlisted: 0, Officer: 2, Label: "O-2" }
                && CareerRules.Rank(graduate, "Navy") is { Terms: 2, Officer: 3, Label: "O-3" }
                && CareerRules.HighestRank(graduate, "Navy") == 3,
            "A Direct Entry Officer starts the first term at O-1, so its Advancement Check gives O-2"
        );
        Check(
            CareerRules.RankLabels(graduate).SequenceEqual(["Navy O-3"])
                && CareerRules.RankLabels(graduate.Take(1)).Count == 0
                && CareerRules.RankLabels(null).Count == 0,
            "Military Academy gives no rank of its own"
        );
        var graduatePromotions = CareerRules.PromotionInEachTerm(graduate);
        Check(
            graduate
                .Select(t => graduatePromotions.GetValueOrDefault(t.Id))
                .SequenceEqual([
                    "Graduated",
                    "Direct Entry Officer O-1, Promoted to O-2",
                    "Promoted to O-3",
                ]),
            "A graduation and a promoted Direct Entry Officer are described in the Promotion column"
        );
        var honored = new[]
        {
            Term(1, "University", true, true, graduated: true, honors: true),
            Term(2, "Army", directEntry: true),
            Term(3, "Army", commission: true),
            Term(4, "Scout", graduated: true, honors: true),
            Term(5, "University", honors: true),
        };
        var honoredPromotions = CareerRules.PromotionInEachTerm(honored);
        Check(
            honored
                .Select(t => honoredPromotions.GetValueOrDefault(t.Id))
                .SequenceEqual([
                    "Graduated with Honors",
                    "Direct Entry Officer O-1",
                    null,
                    null,
                    null,
                ])
                && CareerRules.Rank(honored, "Army") is { Enlisted: 0, Officer: 1, Label: "O-1" },
            "University graduates can enter directly too, a later commission adds nothing, and only study terms graduate"
        );
        var plain = new[]
        {
            Term(1, "Military Academy", graduated: true),
            Term(2, "Marine", true),
            Term(3, "Marine", true, true),
        };
        var plainPromotions = CareerRules.PromotionInEachTerm(plain);
        Check(
            CareerRules.Rank(plain.Take(2), "Marine")
                is { Enlisted: 1, Officer: null, Label: "E-1" }
                && plain
                    .Select(t => plainPromotions.GetValueOrDefault(t.Id))
                    .SequenceEqual(["Graduated", "Promoted to E-1", "Commissioned to O-1"]),
            "A graduate who does not enter directly starts at E-0 with the normal checks"
        );
        var dropout = new[]
        {
            Term(1, "Military Academy"),
            Term(2, "Navy", true, directEntry: true),
        };
        var gap = new[]
        {
            Term(1, "University", graduated: true),
            Term(2, "Drifter"),
            Term(3, "Navy", true, directEntry: true),
        };
        var veteran = new[]
        {
            Term(1, "Army", true),
            Term(2, "Military Academy", graduated: true),
            Term(3, "Navy", true, directEntry: true),
        };
        Check(
            CareerRules.Rank(dropout, "Navy") is { Enlisted: 1, Officer: null }
                && CareerRules.Rank(gap, "Navy") is { Enlisted: 1, Officer: null }
                && CareerRules.Rank(veteran, "Navy") is { Enlisted: 2, Officer: null }
                && CareerRules
                    .PromotionInEachTerm(dropout)
                    .Values.SequenceEqual(["Promoted to E-1"]),
            "A Direct Entry mark is ignored without a graduation in the term before, or after earlier military service"
        );
        Check(
            CareerRules.DirectEntryAvailable(graduate.Take(1), 0, "Navy")
                && CareerRules.DirectEntryAvailable(graduate.Take(1), 0, " marine ")
                && CareerRules.DirectEntryAvailable(honored.Take(1), 0, "Army")
                && CareerRules.DirectEntryAvailable(graduate, graduate[1].Id, "Navy")
                && !CareerRules.DirectEntryAvailable(graduate, graduate[2].Id, "Navy")
                && !CareerRules.DirectEntryAvailable(graduate, 0, "Navy")
                && !CareerRules.DirectEntryAvailable(graduate.Take(1), 0, "Scout")
                && !CareerRules.DirectEntryAvailable(graduate.Take(1), 0, "University")
                && !CareerRules.DirectEntryAvailable(graduate, graduate[0].Id, "Navy")
                && !CareerRules.DirectEntryAvailable([], 0, "Navy")
                && !CareerRules.DirectEntryAvailable(dropout.Take(1), 0, "Navy")
                && !CareerRules.DirectEntryAvailable(gap.Take(2), 0, "Navy")
                && !CareerRules.DirectEntryAvailable(veteran.Take(2), 0, "Navy"),
            "Direct Entry is only offered on the first military term straight after a graduation"
        );
        Check(
            !CareerRules.CommissionAvailable(graduate, graduate[2].Id, "Navy")
                && !CareerRules.CommissionAvailable(graduate, 0, "Army")
                && CareerRules.CommissionAvailable(plain, plain[2].Id, "Marine")
                && CareerRules.CommissionAvailable(dropout, 0, "Navy"),
            "A Direct Entry Officer holds the commission, so no other term can take the check"
        );
        Check(
            !CareerServices.HasAdvancement(" university ")
                && !CareerServices.HasAdvancement("Military Academy")
                && CareerServices.HasAdvancement("Navy")
                && CareerServices.HasAdvancement("Belter")
                && CareerRules.Rank([Term(1, "University", true, true)], "University")
                    is { Enlisted: 0, Officer: null, Highest: 0 }
                && CareerRules.Rank([Term(1, "Military Academy", true, true)], "Military Academy")
                    is { Enlisted: 0, Officer: null, Highest: 0 },
            "University and Military Academy have no Advancement Check and no commission"
        );
        var career = new[]
        {
            Term(1, "Army"),
            Term(2, "Army", commission: true),
            Term(3, "Navy"),
            Term(4, "Scout"),
        };
        Check(
            !CareerRules.CommissionAvailable(career, career[0].Id, "Army")
                && CareerRules.CommissionAvailable(career, career[1].Id, "Army")
                && !CareerRules.CommissionAvailable(career, career[2].Id, "Navy")
                && !CareerRules.CommissionAvailable(career, 0, "Marine")
                && !CareerRules.CommissionAvailable(career, career[3].Id, "Scout")
                && !CareerRules.CommissionAvailable(career.Take(1), 0, "Military Academy")
                && !CareerRules.CommissionAvailable([], 0, "University"),
            "A commission is only available on a military term while no other term holds it"
        );
        var transfer = new[]
        {
            Term(1, "Army", true, true),
            Term(2, "Navy"),
            Term(3, "Marine", true),
        };
        Check(
            CareerRules.Rank(transfer, "Army") is { Terms: 1, Officer: 1, Label: "O-1" }
                && CareerRules.Rank(transfer, "Navy") is { Terms: 1, Officer: 1, Label: "O-1" }
                && CareerRules.Rank(transfer, "Marine") is { Terms: 1, Officer: 2, Label: "O-2" }
                && CareerRules
                    .RankLabels(transfer)
                    .SequenceEqual(["Army O-1", "Navy O-1", "Marine O-2"]),
            "An officer moving from the Army to the Navy starts there at the same rank"
        );
        var enlistedTransfer = new[]
        {
            Term(1, "Navy", true),
            Term(2, "Navy", true),
            Term(3, "Army", true),
            Term(4, "Army", true),
        };
        Check(
            CareerRules.Rank(enlistedTransfer, "Navy") is { Enlisted: 2, Label: "E-2" }
                && CareerRules.Rank(enlistedTransfer, "Army") is { Enlisted: 4, Label: "E-4" },
            "Enlisted rank transfers too, and a service keeps the rank held when the character left it"
        );
        var civilian = new[]
        {
            Term(1, "Navy", true, true),
            Term(2, "Scout", true),
            Term(3, "Merchant"),
            Term(4, "Merchant", true),
            Term(5, "Navy"),
        };
        Check(
            CareerRules.Rank(civilian, "Scout") is { Enlisted: 1, Officer: null, Label: "Rank 1" }
                && CareerRules.Rank(civilian, "Merchant") is { Enlisted: 1, Label: "Rank 1" }
                && CareerRules.Rank(civilian.Take(3), "Merchant") is { Enlisted: 0, Highest: 0 }
                && CareerRules.Rank(civilian, "Navy") is { Terms: 2, Officer: 1 },
            "Rank does not transfer to or between non-military services, which start at 0"
        );
        var transferProgress = CareerRules.RankAfterEachTerm(transfer);
        Check(
            transfer.Select(t => transferProgress[t.Id].Label).SequenceEqual(["O-1", "O-1", "O-2"]),
            "Rank after each term carries across military services"
        );
        Check(
            CareerRules.Summary(mixed) == "Navy 2, Scout 1, Belter 1, Military Academy 1"
                && CareerRules.Summary(null) == "",
            "Summary lists terms per service in order of first term"
        );
        Check(
            CareerRules
                .ServiceLines(civilian)
                .SequenceEqual([
                    "2 Terms in Navy (O-1)",
                    "1 Term in Scout (Rank 1)",
                    "2 Terms in Merchant (Rank 1)",
                ])
                && CareerRules
                    .ServiceLines([Term(1, "Drifter"), Term(2, "Army", true)])
                    .SequenceEqual(["1 Term in Drifter", "1 Term in Army (E-1)"])
                && CareerRules.ServiceLines(null).Count == 0,
            "Service lines give terms and rank per service, leaving out a rank of 0"
        );
        var progress = CareerRules.RankAfterEachTerm(promoted);
        Check(
            promoted
                .Select(t => progress[t.Id].Label)
                .SequenceEqual(["E-1", "E-1", "E-2", "E-2", "O-2", "O-3"]),
            "Rank after each term follows the career in order"
        );
        var promotions = CareerRules.PromotionInEachTerm(promoted);
        Check(
            promoted
                .Select(t => promotions.GetValueOrDefault(t.Id))
                .SequenceEqual([
                    "Promoted to E-1",
                    null,
                    "Promoted to E-2",
                    "Commissioned to O-1",
                    "Promoted to O-2",
                    "Promoted to O-3",
                ]),
            "Each term shows its commission or promotion, naming the rank gained, or nothing"
        );
        var civilianPromotions = CareerRules.PromotionInEachTerm(civilian);
        Check(
            civilian
                .Select(t => civilianPromotions.GetValueOrDefault(t.Id))
                .SequenceEqual([
                    "Commissioned to O-1",
                    "Promoted to Rank 1",
                    null,
                    "Promoted to Rank 1",
                    null,
                ]),
            "A commission hides the same term's advancement, and other services promote to Rank n"
        );
        Check(
            CareerRules
                .PromotionInEachTerm([
                    Term(1, "University", true, true),
                    Term(2, "Military Academy", true),
                    Term(3, "Army", commission: true),
                    Term(4, "Navy", true, true),
                ])
                .Values.SequenceEqual(["Commissioned to O-1", "Promoted to O-2"]),
            "Study terms never promote, and only the first commission counts"
        );
        Check(
            CareerServices.All.Count == 15
                && CareerServices.All.Contains("Military Academy")
                && !CareerServices.All.Contains(CareerServices.Other)
                && CareerServices.Military.SequenceEqual(["Army", "Marine", "Navy"])
                && CareerServices.Education.SequenceEqual(["University", "Military Academy"])
                && CareerServices.IsEducation(" military academy ")
                && !CareerServices.IsEducation("Navy")
                && !CareerServices.IsMilitary("Military Academy")
                && CareerServices.IsMilitary(" navy ")
                && !CareerServices.IsMilitary("Scout")
                && CareerServices.Normalize(" MARINE ") == "Marine"
                && CareerServices.Normalize(" Belter ") == "Belter",
            "Service list, military services and name normalisation"
        );

        // Age.
        Check(
            CareerRules.AgeAtStart(1) == 16
                && CareerRules.AgeAtStart(2) == 20
                && CareerRules.AgeAtStart(5) == 32,
            "A career starts at 16 and each term lasts four years"
        );
        Check(
            CharacterAge.Calculate(0, 1, 1105) == 16
                && CharacterAge.Calculate(4, 1, 1105, 1) == 32
                && CharacterAge.Calculate(4, 1, 1105, 365) == 32
                && CharacterAge.Calculate(4, 1, 1106, 1) == 33,
            "A day-1 birthday ages the character at each new year"
        );
        Check(
            CharacterAge.Calculate(4, 100, 1105, 99) == 32
                && CharacterAge.Calculate(4, 100, 1105, 100) == 33
                && CharacterAge.Calculate(4, 100, 1106, 99) == 33
                && CharacterAge.Calculate(4, 100, 1106, 100) == 34
                && CharacterAge.Calculate(4, 365, 1105, 364) == 32
                && CharacterAge.Calculate(4, 365, 1105, 365) == 33,
            "A later birthday ages the character on that day of the year"
        );

        // Storage.
        {
            await using var data = await TestData.CreateAsync("Careers", "Elsewhere");
            var characters = data.Get<CharacterService>();
            var npcs = data.Get<NpcService>();
            var careers = data.Get<CareerService>();
            var id = await characters.SaveAsync(
                new Character(0, 1, "", "Veteran", "", "777777", Birthday: 120)
            );
            var otherId = await characters.SaveAsync(new Character(0, 2, "", "Outsider", "", ""));
            var npcId = await npcs.SaveAsync(
                new Npc(new Character(0, 1, "", "Contact", "Human", "", Birthday: 200))
            );
            Check(
                (await characters.ListAsync(1)).Single() is { Birthday: 120, Career.Count: 0 }
                    && (await npcs.ListAsync(1)).Single().Character.Birthday == 200,
                "Birthday is saved for Travellers and NPCs"
            );
            foreach (var birthday in new[] { 0, 366, -1 })
            {
                await Rejects(
                    () =>
                        characters.SaveAsync(
                            new Character(0, 1, "", "Bad", "", "", Birthday: birthday)
                        ),
                    "Invalid Traveller birthday accepted"
                );
                await Rejects(
                    () =>
                        npcs.SaveAsync(
                            new Npc(new Character(0, 1, "", "Bad", "", "", Birthday: birthday))
                        ),
                    "Invalid NPC birthday accepted"
                );
            }
            var first = await careers.SaveAsync(1, new CareerTerm(0, id, 0, " navy ", true, true));
            var second = await careers.SaveAsync(
                1,
                new CareerTerm(0, id, 0, "Scout", false, true, true, "  Lost in jumpspace.  ")
            );
            var third = await careers.SaveAsync(1, new CareerTerm(0, id, 0, "Belter"));
            Check(
                first is { Number: 1, Service: "Navy", Survival: true, Advancement: true }
                    && second
                        is {
                            Number: 2,
                            Service: "Scout",
                            Survival: false,
                            Commission: false,
                            Notes: "Lost in jumpspace."
                        }
                    && third is { Number: 3, Service: "Belter" },
                "Terms are added in order, with listed spelling, trimmed notes and no commission outside the military"
            );
            var edited = await careers.SaveAsync(
                1,
                second with
                {
                    Service = "Navy",
                    Commission = true,
                    Notes = "",
                }
            );
            var listed = await careers.ListAsync(1, id);
            Check(
                edited is { Id: var editedId, Number: 2, Commission: true, Advancement: false }
                    && editedId == second.Id
                    && listed.Select(t => t.Service).SequenceEqual(["Navy", "Navy", "Belter"])
                    && CareerRules.Rank(listed, "Navy")
                        is { Enlisted: 1, Officer: 1, Label: "O-1" },
                "Editing a term keeps its place and updates the rank"
            );
            // Checks a term does not have are stored as not passed.
            var study = await careers.SaveAsync(
                2,
                new CareerTerm(0, otherId, 0, "University", true, true, true, Honors: true)
            );
            var academy = await careers.SaveAsync(
                2,
                new CareerTerm(
                    0,
                    otherId,
                    0,
                    "Military Academy",
                    true,
                    true,
                    true,
                    Graduated: true,
                    Honors: true,
                    DirectEntry: true
                )
            );
            var service = await careers.SaveAsync(
                2,
                new CareerTerm(
                    0,
                    otherId,
                    0,
                    "Navy",
                    true,
                    true,
                    true,
                    Graduated: true,
                    DirectEntry: true
                )
            );
            var second2 = await careers.SaveAsync(
                2,
                new CareerTerm(0, otherId, 0, "Navy", true, true, true, DirectEntry: true)
            );
            Check(
                study is { Advancement: false, Commission: false, Graduated: false, Honors: false }
                    && academy
                        is {
                            Advancement: false,
                            Commission: false,
                            Graduated: true,
                            Honors: true,
                            DirectEntry: false
                        }
                    && service
                        is {
                            Advancement: true,
                            Commission: false,
                            Graduated: false,
                            DirectEntry: true
                        }
                    && second2 is { Advancement: true, Commission: false, DirectEntry: false }
                    && CareerRules
                        .RankLabels(await careers.ListAsync(2, otherId))
                        .SequenceEqual(["Navy O-3"]),
                "Study terms keep only a graduation, honors need one, and a Direct Entry Officer has no Commission Check"
            );
            Check(
                await careers.SaveAsync(2, service with { Notes = "Ensign" })
                    is { DirectEntry: true, Advancement: true, Notes: "Ensign" }
                    && (await careers.ListAsync(2, otherId))[1]
                        is { Graduated: true, Honors: true },
                "Re-saving the Direct Entry term keeps it, and the graduation is stored"
            );
            Check(
                await careers.SaveAsync(2, academy with { Graduated = false })
                    is { Graduated: false, Honors: false }
                    && await careers.SaveAsync(2, service with { Notes = "" })
                        is { DirectEntry: false, Advancement: true }
                    && CareerRules
                        .RankLabels(await careers.ListAsync(2, otherId))
                        .SequenceEqual(["Navy E-2"]),
                "Without the graduation the term is no longer a Direct Entry Officer's"
            );
            await careers.DeleteAsync(2, otherId, second2.Id);
            foreach (var term in new[] { study, academy, service })
                await careers.DeleteAsync(2, otherId, term.Id);
            var traveller = (await characters.ListAsync(1)).Single();
            Check(
                traveller.Career!.Select(t => t.Id).SequenceEqual(listed.Select(t => t.Id))
                    && CharacterAge.Calculate(
                        traveller.Career!.Count,
                        traveller.Birthday,
                        1105,
                        119
                    ) == 28
                    && CharacterAge.Calculate(
                        traveller.Career!.Count,
                        traveller.Birthday,
                        1105,
                        120
                    ) == 29,
                "The Traveller list carries the career used for age and rank"
            );
            Check(
                await characters.MailModifiersAsync(1) is (1, _),
                "Mail uses the Naval rank worked out from the career"
            );
            await careers.SaveAsync(1, new CareerTerm(0, npcId, 0, "Rogue", Advancement: true));
            Check(
                (await npcs.ListAsync(1)).Single().Character.Career is [{ Service: "Rogue" }]
                    && (await careers.ListAsync(1, id)).Count == 3
                    && await characters.MailModifiersAsync(1) is (1, _),
                "NPCs have their own career, which does not count towards mail"
            );
            await Rejects(
                () => careers.SaveAsync(1, new CareerTerm(0, id, 0, "  ")),
                "Blank service accepted"
            );
            await Rejects(
                () => careers.SaveAsync(1, new CareerTerm(0, id, 0, "other")),
                "Unnamed other service accepted"
            );
            await Rejects(
                () => careers.SaveAsync(1, new CareerTerm(0, id, 0, new string('x', 121))),
                "Overlong service accepted"
            );
            await Rejects(
                () =>
                    careers.SaveAsync(
                        1,
                        new CareerTerm(0, id, 0, "Navy", Notes: new string('x', 4001))
                    ),
                "Overlong notes accepted"
            );
            await Rejects(
                () => careers.SaveAsync(2, new CareerTerm(0, id, 0, "Navy")),
                "Term added through another campaign"
            );
            await Rejects(
                () => careers.SaveAsync(2, first with { Service = "Army" }),
                "Term edited through another campaign"
            );
            await Rejects(
                () => careers.SaveAsync(1, first with { CharacterId = otherId }),
                "Term moved to a character in another campaign"
            );
            await careers.DeleteAsync(2, id, first.Id);
            Check(
                (await careers.ListAsync(2, id)).Count == 0
                    && (await careers.ListAsync(1, id)).Count == 3,
                "Careers are isolated by campaign"
            );
            // Animals are shared core data, not characters, so their IDs name no character.
            var animalId = await data.Get<AnimalService>()
                .SaveAsync(
                    new Animal(
                        0,
                        "Beast",
                        10,
                        AnimalTypes.All[0],
                        AnimalTypes.Behaviours[0],
                        "",
                        []
                    )
                );
            await Rejects(
                () => careers.SaveAsync(1, new CareerTerm(0, animalId, 0, "Drifter")),
                "Animal given a career"
            );
            await careers.DeleteAsync(1, id, first.Id);
            var remaining = await careers.ListAsync(1, id);
            Check(
                remaining
                    .Select(t => (t.Number, t.Service))
                    .SequenceEqual([(1, "Navy"), (2, "Belter")])
                    && CareerRules.Rank(remaining, "Navy") is { Enlisted: 0, Officer: 1 },
                "Deleting a term renumbers the later ones"
            );
            await characters.DeleteAsync(1, id);
            Check(
                await data.Campaign(1).CareerTerms.CountAsync()
                    + await data.Campaign(2).CareerTerms.CountAsync()
                    == 1,
                "Deleting a Traveller deletes its career terms"
            );
            GraduationMigration(
                Path.Combine(data.DataDirectory, "elsewhere", "career-graduation.dat")
            );
        }

        Console.WriteLine(
            "Career ranks, commissions, graduation and Direct Entry Officers, age and birthdays, term storage, campaign isolation and the graduation migration checks passed."
        );
    }
}
