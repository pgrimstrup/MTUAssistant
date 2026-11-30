# MTUAssistant

MTUAssistant is a browser-based GM assistant for Mongoose Traveller 2nd Edition. Use it to explore Charted Space, prepare campaign characters and encounters, and run trading, travel and combat at the table.

## What you can do

- **Galaxy Map** — Explore the M1105 atlas, search for worlds, sectors and subsectors, and inspect world profiles, trade codes and travel zones. Right-click and drag to measure jump distance in parsecs and mark a jump destination. When the distance is more than the equipped starship can jump, the map plots the quickest routes through charted systems as animated dashed white lines and lists each option's stop-overs at the top left, or turns the line orange if there is no route. The route to the destination stays on the map until you clear it. The map remembers your position, zoom, selected world and destination in the same browser.
- **Trading, Passengers and Cargo** — Generate Broker and Streetwise markets, roll purchase and sale prices, and determine available passengers and freight between worlds. Passengers and Cargo starts with the Galaxy Map jump destination selected when it is within range.
- **Campaigns** — Keep as many campaigns as you like and switch between them from the selector at the top. Each campaign is one data file named after it (`my-campaign.dat`) in your `mtu` folder, so you can back up, copy or move a single campaign. The first start creates a Default Campaign.
- **Campaign characters** — Manage Travellers, generate patrons and enemies, and prepare animals and creatures. Animals and creatures are a bestiary shared by all your campaigns. Record each character's career term by term, with ranks and age worked out for you, and track skills and equipment using the shared Supply Catalog. Travellers and NPCs open as a character sheet showing their characteristics with DMs, the current STR, DEX and END after damage, and tabbed career, skills, armour and weapons records. Any character or creature can have several Injury Tolerances (against kinetic, energy, laser or disruptor damage), and the ones that match an attack stack.
- **Starships** — Keep the campaign's ships with their systems (hull, armour, drives, power plant, fuel, staterooms, cargo and more). Hull Points, M-Drive Thrust, J-Drive Jump, power and cargo space are worked out from the systems. Tick Equipped on the ship the Travellers are using now.
- **Scenes and Battlemap** — Upload scene images, configure a grid, place tokens, and run encounters with the Combat Tracker, fog of war and cover protection. An experimental Polygon mode lets the GM draw solid areas on the map, snapped to the grid and saved with the scene, and click them open or closed like doors. With fog on, an experimental line-of-sight option clears fog from what the selected Traveller can see, as far as the map's Ambient Light or the Traveller's own Light, whichever is higher, with the closed polygons blocking the view.
- **Player presentation** — Cast the Galaxy Map or Battlemap to a separate read-only window in the same browser. On the Battlemap, players see revealed areas and visible tokens.
- **Sector Data** — Review the loaded sectors, systems and population statistics. Charted Space comes with the app, so no network connection is needed; Refresh Sector Data Now fetches the latest from Traveller Map when you want it.

## Run locally

With the .NET 11 SDK installed, run this command from the repository root and open the local URL printed in the terminal.

```powershell
dotnet run --project MTUAssistant/MTUAssistant.csproj
```

This works the same on Windows, Linux and WSL, and needs no network connection: the sector data, bestiary, Supply Catalog and cover table are in the repository's `data` folder. Your campaigns are kept in `%LOCALAPPDATA%\mtu` on Windows and `~/.local/share/mtu` on Linux.

If you used a version that kept everything in one `mtu.dat` file, split it into the new files once, before starting the app. Your old file is left as it was.

```powershell
dotnet run --project MTU.DataTools -- convert-legacy
```

See [Architecture](ARCHITECTURE.md) for implementation decisions, persistence, detailed feature rules and verification commands.
