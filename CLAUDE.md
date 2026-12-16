# MTU Assistant: instructions for Claude Code

A GM Assistant for running **Traveller** (Mongoose 2nd Edition) sessions. The main user is Paul, the GM, at the table and in the middle of a session. Optimise for speed and clarity: few clicks, readable at a glance, nothing that stalls play.

The app is well advanced. Extend and refine what's here; don't redesign it. If a request conflicts with this file, the request wins. Point out the conflict and suggest updating this file.

## Ground rules

- **Never change git state.** Paul handles all commits, pushes and pulls. Don't run `commit`, `push`, `pull`, `fetch`, `merge`, `rebase`, `checkout`/`switch`, `branch`, `stash`, `reset`, `restore`, `clean` or `add`. Read-only commands (`status`, `diff`, `log`) are fine.
- **Check `git status` before starting.** If there's uncommitted work, ask whether to wait or build on top of it.
- **When a change is ready**, list the changed files and suggest a one-line commit message.
- **Don't touch Paul's real data**: the SQLite files in `%ProgramData%\mtu` (`charted-space.dat`, `core-data.dat`, `campaigns\*.dat`, `user-auth.dat` and the `keys` folder). The app applies EF migrations to them automatically at startup, so **don't launch or restart the app after adding a migration** without asking first. The RuntimeChecks use in-memory databases or their own temporary data folders (`TestData`), so they're safe.
- **Restart the app only to rebuild it.** A running copy locks the build output, so when changing code you may stop a running instance of this app to rebuild. Afterwards restart it the same way (launch profile or command, environment and URL) and leave it running, so Paul's open browser window reconnects. If it wasn't running (for example, Paul has ended his Visual Studio debug session), start it once the change is built, with the `http` launch profile. If it's running under the Visual Studio debugger, don't stop it; build somewhere else to check your change compiles, and tell Paul to restart it from Visual Studio. Never run a second copy, preview or dev server alongside a running one. With a new migration, ask before stopping or starting the app (see the real-data rule).
- **Start the server in a visible console.** Whenever you start or restart it, give it its own console window, so Paul can see the logs at a glance and stop it with Ctrl+C or by closing the window. Never start it hidden, minimised, as a background task or in a terminal panel, and don't redirect its output. From the repository root in PowerShell (substitute the launch profile it was running with):

  ```powershell
  Start-Process powershell -WorkingDirectory (Get-Location).Path -ArgumentList '-NoExit','-Command',"`$Host.UI.RawUI.WindowTitle='MTU Assistant server'; dotnet run --project MTUAssistant/MTUAssistant.csproj --launch-profile http"
  ```

  `-NoExit` keeps a startup error or crash on screen. When restarting, close the window you opened last time so they don't pile up, but leave Paul's own windows open. Afterwards confirm the server is listening, and tell Paul which window it's in.
- **Ask before:** migrations or other changes that could lose campaign data, deleting files or data, swapping frameworks or libraries, changing a rules interpretation, or building anything out of scope.
- **Otherwise, decide.** For routine or easily reversible choices, go with sensible defaults and list the choices you made at the end.
- **One feature or fix at a time,** so each makes a clean commit. Explain what changed, why, and how to test it.

## Scope

- **In scope:** campaigns, Travellers (PCs) with their careers, skills and equipment, Patrons and Enemies (NPCs), animals/creatures, equipment (the Supply Catalog) and Cover Protection, Starships (the campaign's ships, their systems and the equipped ship), Scenes and the Battlemap (tokens, fog, polygons and line of sight, measuring, and the Combat Tracker with its encounters and attack resolution), the Galaxy Map (jump measurement and jump routes, Stars and Orbits and the Orrery), Sector Data, trading, cargo and passengers, and the Cast view.
- **Out of scope for now:**
  - Starship combat, and crew assignments to ship positions. Freight reads its cargo capacity from the equipped Starship; beyond that, trading may treat "the party's ship" as a simple cargo/credits container.
  - Player interaction with the app.
  - Cloud hosting and multi-user access.
  - Rules supplements, except Central Supply Catalogue equipment, which may be added as data, and the High Guard figures the Starships page already uses (standard hull points, the standard-design discount and monthly maintenance).
- **Not built yet:** Players as separate from Travellers (a Traveller only records its player's name), Encounter Areas, JSON export/import, homebrew world data, and an audit/session log. Raise the design before building any of these.

## Rules baseline

- Use the **MgT2 Core Rulebook** for rules, terms and stat formats:
  - Checks are 2D6 + DMs vs 8+, and Effect = roll − target.
  - Boon/Bane: roll 3D6 and keep the best or worst two.
  - Characteristic DMs follow the standard scale (0 → −3, 6–8 → 0, 15+ → +3).
  - An untrained skill is DM −3, reduced by Jack-of-All-Trades.
  - World profiles use UWP with eHex.
  - Squares are 1.5 m.
- **Setting:** Third Imperium, milieu **M1105**. Sector data comes from the Traveller Map API, stored locally, and keeps Traveller Map's T5 Second Survey definitions (PBG, world counts, population) rather than the Core Rulebook's. A sector refresh replaces a sector's systems in one transaction, so key campaign data attached to worlds by sector abbreviation + hex.
- **Unclear rules:** say so rather than guessing, and mark the assumption in code with `// RULES-ASSUMPTION:`.
- **House rules** must be configurable and labelled, not hard-coded.
- **Copyright:** don't paste rulebook text. Write short original summaries. Keep the CC BY-NC credit for Tim Heiderich's *Trade Goods Dice Modifiers* in `ARCHITECTURE.md` (Trading section).

## Stack and layout

- **.NET 10** with nullable enabled. A **Blazor Web App** with Interactive Server rendering applied globally.
- **EF Core 10 + SQLite.** Four contexts, one per data file: `ChartedSpaceDbContext` (sector data), `CoreDataDbContext` (Supply Catalog, Cover Protection, animals), `CampaignDbContext` (one file per campaign, opened through `CampaignDatabases`) and `UserAuthDbContext` (ASP.NET Core Identity sign-in accounts in `user-auth.dat`, read-write, not a `DataFileContext`). Migrations are applied automatically at startup. `ARCHITECTURE.md` (Data files) has the detail.
- **UI:** Bootstrap 5 dark theme with no component library; use plain Razor components with scoped `.razor.css`.
- **Maps:** PixiJS + pixi-viewport in JS modules under `MTUAssistant/wwwroot/js`, called through `IJSRuntime` imports.

| Project | Purpose |
|---|---|
| `MTU.Core` | Rules, services, EF entities, the three data contexts, migrations, generators, combat, trade, map projections |
| `MTU.Mapping` | Minimal-API map endpoints |
| `MTU.TravellerMap` | travellermap.com client |
| `MTUAssistant` | Blazor app: pages, layout, map components, UI state services |
| `MTU.RuntimeChecks` | Console app of deterministic checks (the test suite). **Not in the `.slnx`**, so run it explicitly. |

Use the names already in the code:
- **Travellers** are PCs and **Patrons and Enemies** are NPCs. Both share the `Characters` table, and NPCs add an `NPCs` profile. **Animals and Creatures** are separate: an `Animals` table in core data, shared by every campaign.
- **Scenes** are battlemap definitions.
- The **Combat Tracker** holds the per-scene encounter roster.

## Code conventions

- **Domain logic lives in `MTU.Core`,** in plain C# with no Blazor dependencies. Keep Razor pages and JS thin. Put testable JS logic in pure exported functions.
- **Services** are registered in `ServiceCollectionExtensions.AddMtuDatabase`. Data services are scoped. The catalogue services (`SystemDataProvider`, `SearchService`, `MapDataService`, `WorldSelectionService`) are singletons publishing immutable snapshots, so never mutate them.
- **Campaign isolation:** every campaign-owned query and command is scoped by `campaignId`, opens that campaign's file and rejects cross-campaign IDs. Saved trade, passenger and freight results belong to a campaign too. Shared data is the deliberate exception: the Supply Catalog, Cover Protection and animals (core data) and sector data belong to every campaign. References across files have no foreign keys, so deletes that cross files are done in code (`CampaignDatabases.EquipmentDeletedAsync`, `AnimalDeletedAsync`).
- **Read-only unless writing:** data files open read-only. `SaveChanges` handles itself; wrap `ExecuteUpdate`, `ExecuteDelete` and raw SQL writes in `using (db.Write())`, begin writing transactions with `db.BeginWriteTransactionAsync()`, and migrate with `MigrateIfNeeded()`, never `Database.Migrate()`. Don't switch a file to write-ahead logging.
- **Access control:** everything needs the Admin role by default (the fallback policy, and `[Authorize]` from `Components/Pages/_Imports.razor`). A page or endpoint that anyone may open needs `[AllowAnonymous]` (or `.AllowAnonymous()`) and must not use `MainLayout` or show campaign data. `ARCHITECTURE.md` (Authentication and access) has the detail.
- **Large binaries** (scene images, tokens) go through campaign-scoped endpoints, never Blazor UI state.
- **Randomness:** follow the existing approach in the class you're changing. Don't add a parallel dice abstraction without discussing it first.
- **Dependencies:** don't add NuGet or JS packages without saying why.

## Migrations

- Every schema change needs a new migration that preserves existing data, in the folder of its context: `MTU.Core/Data/Migrations/ChartedSpace`, `CoreData`, `Campaign` or `UserAuth`. Pass `--context` to `dotnet ef`. Each folder starts from a `20261202010000_…Baseline` migration.
- **IDs:** migrations use hand-picked timestamps (e.g. `20261202010000_CampaignBaseline`), some later than the real time. Rename a generated migration's ID (file names and the `[Migration("…")]` attribute) so it sorts after the latest one.
- **Model snapshots:** add only the new lines to the context's snapshot rather than replacing it with a regenerated one. Then confirm with `dotnet ef migrations has-pending-model-changes --project MTU.Core --startup-project MTU.Core --context <Context>` for each context you changed.
- **`Down()`:** keep a Designer file with every migration, or EF can't rebuild SQLite tables when rolling back past it. Without one, use `migrationBuilder.Sql("ALTER TABLE … DROP COLUMN …;")` instead of `DropColumn`.
- **Migration checks** that migrate to an older schema and then insert data must insert it with raw SQL, not with current services or entities, or every new column breaks them.
- **Sector references:** campaign files name a sector by its abbreviation (`LocationSector`, `Sector`, `DestinationSector`), never by a row ID. `CampaignSectorKeys.Prepare` must run before a campaign file is migrated, wherever that happens.
- **Charted-space keys:** sectors are keyed by abbreviation, subsectors by sector abbreviation + letter, and systems by sector abbreviation + hex. None has a row ID, so don't add one. `LegacySectorIds` exists only to convert older campaign files; leave it alone.

## Formatting: CSharpier

- Format every C# file you create or change with **CSharpier, default settings**, e.g. `csharpier format <files>` or `dotnet csharpier format <files>`, depending on how it's installed. Don't add a `.csharpierrc` or `.editorconfig`.
- The whole solution is CSharpier-clean, so `csharpier check .` should report nothing. If it does, mention it to Paul rather than fixing it in an unrelated change.
- Format only the files you touched. Don't reformat the solution in a feature change.
- CSharpier skips `// <auto-generated />` files, such as migration Designers. That's fine.
- CSharpier doesn't format `.razor`, `.css` or `.js`. Match the surrounding style in those by hand.
- `.gitattributes` has `* text=auto`. Keep each file's existing line endings.

## Checks (run before saying a change is done)

There's no xUnit/NUnit project.
- **C# rules and data:** add checks in `MTU.RuntimeChecks/<Area>Checks.cs` and wire them into `Program.cs`.
- **JS logic:** add or extend the `*.test.mjs` beside the component it covers. Most are in `MTUAssistant/Components/Map/`; a few sit in `Components/` and `Components/Layout/`.

```powershell
dotnet build MTUAssistant.slnx
dotnet run --project MTU.RuntimeChecks/MTU.RuntimeChecks.csproj
Get-ChildItem MTUAssistant -Recurse -Filter *.test.mjs | ForEach-Object { node $_.FullName }
csharpier check .
```

**Baseline (16 Dec 2026):** 0 warnings, 0 errors, all RuntimeChecks pass, all 26 `.mjs` tests pass. A new warning counts as a regression. When you add or remove a test file, update this count and date in the same change. If you can't run something, say so plainly. Paul checks the UI in a browser himself, so finish by telling him what to look at.

## Documentation

- **`ARCHITECTURE.md` is the feature spec.** It documents each feature's behaviour, edge cases, migrations and the checks that cover it. Update the matching section, or add one, in the same style with every feature change.
- **`README.md` is the end-user overview.** Keep it current when a major new feature would interest someone using the app: add or update a short, plain-language entry under "What you can do". Leave implementation detail, checks and minor tweaks to `ARCHITECTURE.md`.

## Cast view (player display)

The GM's cast icon opens two read-only player pages for a second monitor or TV:
- `/presentation` shows the Galaxy Map and System Data panel.
- `/battlemap-presentation` shows the Battlemap, player combat tracker and actions.

Each GM tab sends snapshots over a named **BroadcastChannel** and caches them in local storage. Both windows must be in the same browser profile and origin.

- **Read-only.** The GM drives everything, and the presentation has no editing or panning.
- **No GM-only information.** This is the most important rule. Hidden combatants, tokens that aren't placed, fogged squares and anything on them, an NPC's or creature's hit points, characteristics, armour, weapons and attack modifiers, the injury applied to it, GM notes, polygons, sight distances, and anything starting or ending in fog (e.g. measurements) must never enter the player snapshot.
- **What players do see of NPCs and creatures is deliberate:** a health bar (width and colour only), the current combatant's action choices with its Attack Result and Damage Result rows, and whatever the GM shows with **Describe** (never weapon damage or range, armour protection, or current damage). With fog off, the player tracker also lists visible combatants that haven't been placed. Don't widen this list without asking.
- **Fog soft edge (the one exception).** Players see the map image fade to black over the first 2 hidden squares. The fade is 3 squares wide and starts 1 square inside the revealed area (`fogGradientSquares` and `fogGradientLead` in `FogOfWar.js`). This is deliberate and covers the image only: tokens, trails, ranges, measurements and the pointer still stop at the hard square edge.
- **Filter when the snapshot is built** (`fogPublicState`, the `player*` helpers in `BattlemapPresentationSync.js`), and validate in `validBattlemapSnapshot`. Never send GM data and hide it in the presentation page.
- **Every new snapshot field needs a privacy check** in the matching `.test.mjs`.
- **Display-friendly:** large, high-contrast text with no hover-only information, and it should work full-screen on a TV.
- It's a UI convenience, not a security boundary.
- **Future (don't build):** per-player cloud views. Don't deepen same-browser assumptions more than needed, and keep the GM/player split explicit in the snapshot-building code.

## Galaxy Map interaction (current behaviour)

- **Left-click** selects a hex and loads its System Data. **Double-click** a system to open its Orrery. **Left- or middle-drag** pans. **Wheel** zooms.
- **Right-drag** measures a jump, hex centre to hex centre, in whole parsecs. Releasing it sets the **jump destination**; a right-click on the destination clears it, and so does selecting that hex.
- **Jump routes:** when the campaign's equipped Starship has a J-Drive and the measurement is longer than its Jump rating, the map plots up to four fewest-jump routes through charted systems and lists their stop-overs. The destination keeps its route on the map. With no route, the line turns orange.
- The viewport, selected world and destination are remembered in browser storage. Passengers and Cargo preselects the destination when it is in range.
- The Galaxy Map has no GM-only data, so the selection, destination, measurement and routes are all cast to players.
- The browser context menu is suppressed on the GM map.
- **Orrery:** the System Data panel's Orrery button (beside the travel zone), or a double-click on a system, opens an animated view of the selected system over the map, with the Stars and Orbits table as a collapsible panel on it. Bodies start at seeded angles at the epoch (day 1, year 0), and **Align at epoch** starts them all at 0 for testing. It is GM-only and not cast.
  - **Selecting:** a click on a Stars and Orbits row or on a globe selects that world for the collapsible world panel (top right: facts and the UWP explained). A double-click on a row also zooms to the world, puts it two-thirds across and halfway down, and follows it until the GM drags, pinches or wheels. Belts aren't picked.
  - **Look:** everything is seeded from the system, so it looks the same every time. Stars glow and, up close, are mottled globes in their colour (no sunspots). Worlds and moons are WebGL globes with procedural textures from their kind and UWP, a day and night side, air glow, rings, and city lights from Population 5 (Earth-like at 9). Gas and ice giants each take one of 11 colour varieties on a 2D roll. A teal crescent marks populated bodies, and the zoom readout sits at the bottom right.
  - **Lighting:** each body is lit only by its own star group's centre. Light from two groups was considered and declined.
  - **Belts:** a seeded tile of rocks repeats round the band, so a belt is as dense at orbit 20 as at orbit 1, and the band turns with the belt. A belt main world (`As`) is drawn as its belt plus a tiny worldlet that carries its label and crescent and marks where its one starport is: a large asteroid with the port, or just a highport. The worldlet is display-only and must never appear in the Stars and Orbits table or the world panel.
  - **Code:** layout and drawing maths live in `wwwroot/js/Orrery.js` and textures in `wwwroot/js/OrreryTextures.js`, both pure and tested. `OrreryPanel.razor.js` only draws.

## Battlemap interaction (current behaviour)

- **Left-drag** moves a token or pans the map. **Wheel** zooms.
- **Double-click** a token, or click its Combat Tracker row, to make it the current combatant. In an encounter, dragging the current combatant's token sets Move in its free action rows and leaves a trail.
- **Fog** is switched on or off per scene by the cloud toolbar button (`Scenes.FogEnabled`, off by default). When fog is off, the map gets `fog = null`.
- **Fog display:** the GM sees hard-edged squares at 55%. Players see a 3-square fade across the fog edge: it starts 1 square inside the revealed area and is solid 2 squares into the fog.
- **Fog editing:** Shift+drag clears fog and Ctrl+drag adds it. Shift/Ctrl+wheel changes the brush size (1, 3, 5 or 9).
- **Right-drag** targets during combatant targeting. Otherwise it measures square centre to square centre, and the measurement is cast to players when both ends are revealed.
- **Polygon mode (experimental)** is switched on by the Polygon toolbar button. Left-click adds a point snapped to a square corner or centre, and clicking the first point completes the polygon. Right-click takes back the last point, or deletes a finished polygon; Esc cancels the one being drawn. Left-drag still pans. Tokens, fog, measuring and targeting are off while it is on. Polygons are GM-only, saved in `Scenes.PolygonState`, and drawn red with a light fill in Polygon mode and faint blue outside it.
- **Polygons open and close:** outside Polygon mode, a left-click on a polygon switches it between active (shaded: solid, blocks sight) and inactive (outline only: ignored, like an open door).
- **Line-of-sight fog (experimental):** with fog on, fog clears from the squares the selected Traveller can see, as far as the higher of the scene's Ambient Light (toolbar, `Scenes.AmbientVisualDistance`) and the Traveller's own Light (Traveller dialog, `Characters.VisualDistance`). Both are in metres and default to 0, and when both are 0 the GM reveals the map by hand. It reveals when the selection, a saved move, a distance or a polygon changes. Active polygons block sight, and squares inside them stay hidden. Seen squares stay seen.
- The browser context menu is suppressed on the GM map.

## Combat Tracker (current behaviour)

`ARCHITECTURE.md` has the detail under Combat encounters, Attacks and damage, Cover Protection and Combat descriptions. The points that matter when changing it:

- **The GM drives; the app records.** It draws ranges and works out modifiers but enforces very little: tokens can be dropped outside their Move circle, which only turns orange. Don't add enforcement without asking.
- **Encounters:** Begin Encounter opens Pre-engagement (who is aware, Traveller Tactics and initiative). Initiative is the Effect of a DEX or INT check (2D + the higher DM − 8) for Travellers and NPCs alike, plus the side's Tactics Effect, and +6/−6 in round 1 when only one side is aware. A Traveller's Effect is typed into the dialog or auto-rolled. Order is initiative, DEX, INT, then Travellers first. Next turn skips the dead, not the unconscious.
- **Actions:** three dropdown rows, Minor Before, Major Action and Minor After, one action each. The Major Action row also takes a minor action, for three minor actions; with a major action only one minor row is open. Quick selectors (Reset, Aim, Ranged Attack, Melee Attack) sit under the rows. Choices are a draft until **Resolve Actions**; **Reset** clears the draft and puts the token back. Aim adds +1 per Aim up to +6 and is reset by any other action.
- **Attacks:** every DM is a named row from `AttackModifierCalculator`. The GM confirms the attack roll, damage roll and Actual Injury in the Attack Resolution dialog; a Traveller's dice are typed in and an NPC's or animal's are rolled. Health changes only on that confirmation.
- **Health:** damage comes off END, then the higher of STR and DEX, then the other; animals have Hits. 0 is dead. Unconscious is a checkbox, never automatic.
- **Movement:** a Move is Speed metres standing, half crouching and a quarter prone, up to three Moves a turn.
- **State:** the whole encounter is one `EncounterSnapshot` saved as JSON in `Scenes.EncounterState` on every change. New combat fields usually need no migration, but older saved encounters must still load, so give new fields a default and keep the legacy readers.
- **Rules:** most combat interpretations (ambush, Dodge and Parry, cover, mishaps, auto fire) are constants in code and aren't yet marked `// RULES-ASSUMPTION:`. Mark them when you touch them, and ask before changing what they do.
