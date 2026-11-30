# MTU Assistant: instructions for Claude Code

A GM Assistant for running **Traveller** (Mongoose 2nd Edition) sessions. The main user is Paul, the GM, at the table and in the middle of a session. Optimise for speed and clarity: few clicks, readable at a glance, nothing that stalls play.

The app is well advanced. Extend and refine what's here; don't redesign it. If a request conflicts with this file, the request wins. Point out the conflict and suggest updating this file.

## Ground rules

- **Never change git state.** Paul handles all commits, pushes and pulls. Don't run `commit`, `push`, `pull`, `fetch`, `merge`, `rebase`, `checkout`/`switch`, `branch`, `stash`, `reset`, `restore`, `clean` or `add`. Read-only commands (`status`, `diff`, `log`) are fine.
- **Check `git status` before starting.** If there's uncommitted work, ask whether to wait or build on top of it.
- **When a change is ready**, list the changed files and suggest a one-line commit message.
- **Don't touch Paul's real data** (SQLite files): his campaign files in `%LOCALAPPDATA%\mtu` (`~/.local/share/mtu` on Linux), and the shared `data/charted-space.dat` and `data/core-data.dat` in the repo, which he commits himself when they change. Never create, regenerate or rewrite a `data/*.dat` file yourself. The app applies EF migrations to these files automatically at startup, so **don't launch the app after adding a migration** without asking first. The RuntimeChecks make their own files in a temporary folder, so they're safe.
- **Don't run the app.** Don't start it, including through a preview or dev server, to verify a change, and never leave a copy running. A running copy locks the build output. Paul runs the app himself, outside the agent.
- **Ask before:** migrations or other changes that could lose campaign data, deleting files or data, swapping frameworks or libraries, changing a rules interpretation, or building anything out of scope.
- **Otherwise, decide.** For routine or easily reversible choices, go with sensible defaults and list the choices you made at the end.
- **One feature or fix at a time,** so each makes a clean commit. Explain what changed, why, and how to test it.

## Scope

- **In scope:** campaigns, Travellers (PCs), Patrons and Enemies (NPCs), animals/creatures, equipment, Scenes and the Battlemap (tokens, fog, combat tracker, measuring), the Galaxy Map, trading, cargo and passengers, and the Cast view.
- **Out of scope for now:**
  - Ships and starship combat. Trading may treat "the party's ship" as a simple cargo/credits container.
  - Player interaction with the app.
  - Cloud hosting and multi-user access.
  - Rules supplements, except Central Supply Catalogue equipment, which may be added as data.
- **Not built yet:** Players as separate from Travellers, Encounter Areas, JSON export/import, homebrew world data, and an audit/session log. Raise the design before building any of these.

## Rules baseline

- Use the **MgT2 Core Rulebook** for rules, terms and stat formats:
  - Checks are 2D6 + DMs vs 8+, and Effect = roll − target.
  - Boon/Bane: roll 3D6 and keep the best or worst two.
  - Characteristic DMs follow the standard scale (0 → −3, 6–8 → 0, 15+ → +3).
  - An untrained skill is DM −3, reduced by Jack-of-All-Trades.
  - World profiles use UWP with eHex.
  - Squares are 1.5 m.
- **Setting:** Third Imperium, milieu **M1105**. Sector data comes from the Traveller Map API and is stored in `data/charted-space.dat`, so the app works without a network connection. A sector refresh replaces a sector's systems in one transaction, so key campaign data attached to worlds by sector + hex.
- **Unclear rules:** say so rather than guessing, and mark the assumption in code with `// RULES-ASSUMPTION:`.
- **House rules** must be configurable and labelled, not hard-coded.
- **Copyright:** don't paste rulebook text. Write short original summaries. Keep the CC BY-NC credit for Tim Heiderich's *Trade Goods Dice Modifiers* in `ARCHITECTURE.md` (Trading section).

## Stack and layout

- **.NET 11** with nullable enabled. A **Blazor Web App** with Interactive Server rendering applied globally. It must run on Windows, Linux and WSL: build paths with `Path.Combine`, and keep file and folder names lowercase where the app creates them.
- **EF Core 11 + SQLite**, in three kinds of data file (see **Data files** below). Migrations are applied automatically at startup.
- **UI:** Bootstrap 5 dark theme with no component library; use plain Razor components with scoped `.razor.css`.
- **Maps:** PixiJS + pixi-viewport in JS modules under `MTUAssistant/wwwroot/js`, called through `IJSRuntime` imports.

| Project | Purpose |
|---|---|
| `MTU.Core` | Rules, services, EF entities, the three DbContexts and their data stores, migrations, generators, combat, trade, map projections |
| `MTU.Mapping` | Minimal-API map endpoints |
| `MTU.TravellerMap` | travellermap.com client |
| `MTUAssistant` | Blazor app: pages, layout, map components, UI state services |
| `MTU.RuntimeChecks` | Console app of deterministic checks (the test suite). **Not in the `.slnx`**, so run it explicitly. |
| `MTU.DataTools` | One-off console tools: `convert-legacy` splits the old single-file `mtu.dat`. **Not in the `.slnx`.** |

Use the names already in the code:
- **Travellers** are PCs and **Patrons and Enemies** are NPCs. Both share the `Characters` table, and NPCs add an `NPCs` profile.
- **Scenes** are battlemap definitions.
- The **Combat Tracker** holds the per-scene encounter roster.

## Code conventions

- **Domain logic lives in `MTU.Core`,** in plain C# with no Blazor dependencies. Keep Razor pages and JS thin. Put testable JS logic in pure exported functions.
- **Services** are registered in `ServiceCollectionExtensions.AddMtuDatabase`. Data services are scoped. The data stores, `CampaignLibrary` and `CampaignService` are singletons, because the campaign in use is shared by every tab. The catalogue services (`SystemDataProvider`, `SearchService`, `MapDataService`, `WorldSelectionService`) are singletons publishing immutable snapshots, so never mutate them.
- **Large binaries** (scene images, tokens) go through endpoints addressed by campaign key, never Blazor UI state.
- **Randomness:** follow the existing approach in the class you're changing. Don't add a parallel dice abstraction without discussing it first.
- **Dependencies:** don't add NuGet or JS packages without saying why.

## Data files

`ARCHITECTURE.md` (Data files) is the full description. The rules to work by:

- **Three kinds of file.** `data/charted-space.dat` (sector data; only Refresh Sector Data Now writes to it) and `data/core-data.dat` (animals, equipment, cover; written only when one of those records is added, edited or deleted) are shared by every campaign and live in the repo. Each campaign has its own `<slug>.dat` in the user's `mtu` folder, and `CampaignLibrary` owns finding, naming, creating, renaming and deleting those files.
- **Queries read, commands write.** A service method opens its file through a store and disposes the context when it is done: `Read()` for a query (read-only connection, so it cannot change the file) and `Write()` for a command. Don't inject or keep a DbContext, don't open `Write()` for something that only reads, and don't hold a context across operations. A method that reads and then needs to write reads first and opens `Write()` only when there is something to save.
- **No campaign ids.** A campaign file holds one campaign, so its rows and the campaign services take no campaign id: they act on the campaign in use. Only the image endpoints name a campaign, by key.
- **No foreign keys across files.** A campaign row refers to a sector, an equipment item or an animal by plain Id, joined in code. Skip a reference whose target is gone; don't throw. In a scene, a combatant's `CharacterId` is negative for an animal (`SceneActor`).
- **Keep the files single and clean.** No WAL, no pooled connections, no writes on a read path: a `-wal` file or a changed `data/*.dat` after a read is a bug.

## Migrations

- Each kind of file has its own context and migration chain under `MTU.Core/Data/Migrations/ChartedSpace`, `CoreData` and `Campaigns`. Every schema change needs a new migration in the right chain that preserves existing data. Pass `--context` and `--output-dir` to `dotnet ef` (the commands are in `ARCHITECTURE.md`).
- **IDs:** migration IDs are hand-picked timestamps (the baselines are `20261201000000`, `20261201010000` and `20261201020000`). Rename a generated migration's ID (file names and the `[Migration("…")]` attribute) so it sorts after the latest one in its chain.
- **Model snapshots** are as EF generates them. Confirm with `dotnet ef migrations has-pending-model-changes --context <context> --project MTU.Core --startup-project MTU.Core`.
- **`CampaignDbContext.BaselineMigration`** is how a `.dat` file is recognised as a campaign. Never rename or remove the campaign baseline.
- **Shared files change in git.** A `ChartedSpace` or `CoreData` migration rewrites a file Paul commits. Say so when you add one, and leave running it against `data/` to him.
- **`Down()`:** SQLite can't drop or alter a column through EF without a table rebuild. If `DropColumn` fails, use `migrationBuilder.Sql("ALTER TABLE … DROP COLUMN …;")`.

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
- **JS logic:** add or extend `*.test.mjs` beside the components in `MTUAssistant/Components/Map/`.

```powershell
dotnet build MTUAssistant.slnx
dotnet run --project MTU.RuntimeChecks/MTU.RuntimeChecks.csproj
Get-ChildItem MTUAssistant -Recurse -Filter *.test.mjs | ForEach-Object { node $_.FullName }
csharpier check .
```

**Baseline (1 Dec 2026):** 0 warnings, 0 errors, all RuntimeChecks pass, all 24 `.mjs` tests pass. A new warning counts as a regression. When you add or remove a test file, update this count and date in the same change. If you can't run something, say so plainly. Paul checks the UI in a browser himself, so finish by telling him what to look at.

## Documentation

- **`ARCHITECTURE.md` is the feature spec.** It documents each feature's behaviour, edge cases, migrations and the checks that cover it. Update the matching section, or add one, in the same style with every feature change.
- **`README.md` is the end-user overview.** Keep it current when a major new feature would interest someone using the app: add or update a short, plain-language entry under "What you can do". Leave implementation detail, checks and minor tweaks to `ARCHITECTURE.md`.

## Cast view (player display)

The GM's cast icon opens two read-only player pages for a second monitor or TV:
- `/presentation` shows the Galaxy Map and System Data panel.
- `/battlemap-presentation` shows the Battlemap, player combat tracker and actions.

Each GM tab sends snapshots over a named **BroadcastChannel** and caches them in local storage. Both windows must be in the same browser profile and origin.

- **Read-only.** The GM drives everything, and the presentation has no editing or panning.
- **No GM-only information.** This is the most important rule. Hidden or unplaced combatants, fogged squares, NPC/creature stats and HP, GM notes, polygons, and anything starting or ending in fog (e.g. measurements) must never enter the player snapshot.
- **Fog soft edge (the one exception).** Players see the map image fade to black over the first 2 hidden squares. The fade is 3 squares wide and starts 1 square inside the revealed area (`fogGradientSquares` and `fogGradientLead` in `FogOfWar.js`). This is deliberate and covers the image only: tokens, trails, ranges, measurements and the pointer still stop at the hard square edge.
- **Filter when the snapshot is built** (`fogPublicState`, the `player*` helpers in `BattlemapPresentationSync.js`), and validate in `validBattlemapSnapshot`. Never send GM data and hide it in the presentation page. The snapshot's campaign key goes into image addresses, so it is validated as a slug (`validCampaignKey`).
- **Every new snapshot field needs a privacy check** in the matching `.test.mjs`.
- **Display-friendly:** large, high-contrast text with no hover-only information, and it should work full-screen on a TV.
- It's a UI convenience, not a security boundary.
- **Future (don't build):** per-player cloud views. Don't deepen same-browser assumptions more than needed, and keep the GM/player split explicit in the snapshot-building code.

## Battlemap interaction (current behaviour)

- **Left-drag** moves a token or pans the map. **Wheel** zooms.
- **Fog** is switched on or off per scene by the cloud toolbar button (`Scenes.FogEnabled`, off by default). When fog is off, the map gets `fog = null`.
- **Fog display:** the GM sees hard-edged squares at 55%. Players see a 3-square fade across the fog edge: it starts 1 square inside the revealed area and is solid 2 squares into the fog.
- **Fog editing:** Shift+drag clears fog and Ctrl+drag adds it. Shift/Ctrl+wheel changes the brush size (1, 3, 5 or 9).
- **Right-drag** targets during combatant targeting. Otherwise it measures square centre to square centre, and the measurement is cast to players when both ends are revealed.
- **Polygon mode (experimental)** is switched on by the Polygon toolbar button. Left-click adds a point snapped to a square corner or centre, and clicking the first point completes the polygon. Right-click takes back the last point, or deletes a finished polygon; Esc cancels the one being drawn. Left-drag still pans. Tokens, fog, measuring and targeting are off while it is on. Polygons are GM-only, saved in `Scenes.PolygonState`, and drawn red with a light fill in Polygon mode and faint blue outside it.
- **Polygons open and close:** outside Polygon mode, a left-click on a polygon switches it between active (shaded: solid, blocks sight) and inactive (outline only: ignored, like an open door).
- **Line-of-sight fog (experimental):** with fog on, fog clears from the squares the selected Traveller can see, as far as the higher of the scene's Ambient Light (toolbar, `Scenes.AmbientVisualDistance`) and the Traveller's own Light (Traveller dialog, `Characters.VisualDistance`). Both are in metres and default to 0, and when both are 0 the GM reveals the map by hand. It reveals when the selection, a saved move, a distance or a polygon changes. Active polygons block sight, and squares inside them stay hidden. Seen squares stay seen.
- The browser context menu is suppressed on the GM map.
