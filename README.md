# MTUAssistant

MTUAssistant is a browser-based GM assistant for Mongoose Traveller 2nd Edition. Use it to explore Charted Space, prepare campaign characters and encounters, and run trading, travel and combat at the table.

## What you can do

- **Galaxy Map** — Explore the M1105 atlas, search for worlds, sectors and subsectors, and inspect world profiles, trade codes and travel zones. Its Orrery button, or a double-click on a system, opens the Orrery, which shows the system in motion with a Stars and Orbits table beside it that you can collapse. The table shows which stars are companions, which orbit the primary star and how far out in AU, and the worlds around each star: the main world, gas giants, belts and other worlds, each with its orbit and a generated UWP, and their moons and rings, with each moon's distance from its world. It also gives a rough mass for every star and world, and how long each orbit takes: a world's year and a moon's orbit around its world, and the length of each world's and moon's day, including which are tidally locked to their star, their world or each other, and how long a pair of stars takes to turn about each other. In the Orrery, step or play time forward and back from the campaign date, and watch the stars, worlds and moons move on their orbits. Stars glow, with turning, mottled surfaces up close, and every world and moon is a turning globe, lit by its star with a day and a night side and city lights on the night side of busier worlds, whose surface, seas, ice and clouds follow its kind, its profile and how far it is from its star; worlds with air glow faintly in its colour, ringed worlds show their rings, asteroid belts are bands of rocks (a belt main world shows a tiny world in its belt, where its starport is), and a teal crescent marks every inhabited world and moon. Click a world in the table, or its globe in the Orrery, to see it described, with its UWP explained, in a panel at the top right; double-click it to zoom the Orrery to it and follow it. It is the same every time you select that system. Right-click and drag to measure jump distance in parsecs and mark a jump destination. When the distance is more than the equipped starship can jump, the map plots the quickest routes through charted systems as animated dashed white lines and lists each option's stop-overs at the top left, or turns the line orange if there is no route. The route to the destination stays on the map until you clear it. The map remembers your position, zoom, selected world and destination in the same browser.
- **Campaigns** — Keep separate campaigns, each with its own Travellers, NPCs, scenes, starships, saved markets and calendar, stored in its own file. Switch campaign and step the date from the top bar.
- **Trading, Passengers and Cargo** — Generate Broker and Streetwise markets, roll purchase and sale prices, and determine available passengers and freight between worlds. Passengers and Cargo starts with the Galaxy Map jump destination selected when it is within range.
- **Campaign characters** — Manage Travellers, generate patrons and enemies, and prepare animals and creatures, which every campaign shares. Record each character's career term by term, with ranks and age worked out for you, and track skills and equipment using the shared Supply Catalog. Travellers and NPCs open as a character sheet showing their characteristics with DMs (and an optional PSI, which opens the psionic talents in the skill list), the current STR, DEX and END after damage, and tabbed career, skills, augments, armour and weapons records. Augments give a Traveller or NPC a DM to an attribute (which changes its hit points too), a skill, Initiative or attack rolls, or built-in Protection that stacks with worn armour (this replaces Natural DR), and the Combat Tracker applies them for you. Any character or creature can have several Injury Tolerances (against kinetic, energy, laser or disintegrator damage), and the ones that match an attack stack.
- **Starships** — Keep the campaign's ships with their systems (hull, armour, drives, power plant, fuel, staterooms, cargo and more). Hull Points, M-Drive Thrust, J-Drive Jump, power and cargo space are worked out from the systems. Tick Equipped on the ship the Travellers are using now.
- **Scenes and Battlemap** — Upload scene images, configure a grid, place tokens, and run encounters with the Combat Tracker, fog of war and cover protection. The tracker rolls initiative, follows each combatant's actions, stance, cover and health, and works out attack modifiers, auto fire and damage through armour, cover and Injury Tolerance for you to confirm. An experimental Polygon mode lets the GM draw solid areas on the map, snapped to the grid and saved with the scene, and click them open or closed like doors. With fog on, an experimental line-of-sight option clears fog from what the selected Traveller can see, as far as the map's Ambient Light or the Traveller's own Light, whichever is higher, with the closed polygons blocking the view.
- **Player presentation (Cast view)** — Cast the Galaxy Map or Battlemap to a separate read-only window in the same browser. On the Battlemap, players see revealed areas and visible tokens.
- **Sector Data** — Open Refresh Sector Data to refresh Traveller Map data and review loaded sectors, systems and population statistics. At the bottom of the page you can download the data files (sector data, core data and each campaign) as backups, and upload one to restore it or to move your data to another machine. An uploaded campaign replaces the campaign with the same name, or is added as a new one.
- **Sign-in** — Sign in with Google, Microsoft or Apple, or with an email and password, with optional authenticator-app two-factor sign-in. The browser stays signed in until the app has gone unused for a day. Only the GM (an Admin) can open the app for now; anyone else sees an under-construction page. From your profile you can change your password, sign out everywhere, download your data or delete your account.

## Run locally

With the .NET 10 SDK (or later) installed, run this command from the repository root and open the local URL printed in the terminal.

```powershell
dotnet run --project MTUAssistant/MTUAssistant.csproj
```

Data is kept in `%ProgramData%\mtu` on Windows (`/var/lib/mtu` elsewhere): `charted-space.dat` for sector data, `core-data.dat` for the Supply Catalog, Cover Protection and animals, and one file per campaign in `campaigns`.

Sign-in accounts are kept in `user-auth.dat` in the same folder, with the sign-in key ring in `keys`. Keep both out of version control and out of any copy of the data you share. Set up Google sign-in before the first start, because only a Google account whose verified email is listed under `Authentication:AdminEmails` in `appsettings.json` becomes an Admin:

1. In the Google Cloud console, create an OAuth client ID of type Web application, with the redirect URI `https://localhost:7074/signin-google` (and `https://<your-host>/signin-google` for the server).
2. Store its keys as user secrets on your PC, or as environment variables such as `Authentication__Google__ClientId` on the server:

```powershell
dotnet user-secrets set "Authentication:Google:ClientId" "<client id>" --project MTUAssistant
```

```powershell
dotnet user-secrets set "Authentication:Google:ClientSecret" "<client secret>" --project MTUAssistant
```

Without an email provider, confirmation and password-reset emails aren't sent: in Development they are shown in the console window, and on a server they are discarded, so set up SMTP there. Microsoft and Apple sign-in, the SMTP settings and the other keys are listed in [Architecture](ARCHITECTURE.md#authentication-and-access).

See [Architecture](ARCHITECTURE.md) for implementation decisions, persistence, detailed feature rules and verification commands.
