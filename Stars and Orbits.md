## Determining Star Orbit Band based on pre-existing Stellar Data for a system

Stars have Spectral Types, Decimal and Sizes: 
	Spectral Types: O, B, A, F, G, K, M, with BD = Brown Dwarf and D[spectral] = White Dwarf (spectral is optional)
	Spectral Decimal: 0 to 9
	Spectral Size: Ia/Ib/I (largest size rank), II, III, IV, V and VI (smallest size rank)
		- note that some stars may be denoted with only 'I'. When comparing size rank consider 'I', 'Ia' and 'Ib' to be equal in rank
	Brown Dwarf (BD) stars are ranked smaller than size VI
	
There are eight slots in which stars can be allocated. If a slot is skipped, it remains empty. Slots are allocated in order. 
	Primary, Primary Companion, Close, Close Companion, Near, Near Companion, Far, Far Companion
	
If the Primary star is of size rank III or larger, the Close and Close Companion slots are closed to all stars except White Dwarf stars. Any rule that would allocate to Close allocates to Near instead (skipping all previous slots). 
	
Primary star (including White Dwarf):
- First star is always allocated to the Primary slot

Second Star (excluding White Dwarf):
- If the Primary star is a White Dwarf, then allocate to the Close slot, skipping all previous slots
- Second star of the same size rank to the Primary - allocate to the Primary Companion slot
- Second star of a smaller size rank to the Primary - allocate to the Close slot
- Second star of a larger size rank to the Primary - allocate to the Near slot, skipping all previous slots
(general rule - Primary Companion must be the same size as the Primary)

Third Star (excluding White Dwarf) when Primary star has a Companion:
- Primary star is a White Dwarf then allocate to the Close slot
- third star is of smaller size rank to the Primary - allocate to the Close slot
- otherwise allocation to the Near slot, skipping all previous slots

Subsequent stars (excluding White Dwarf):
- If the previous star was a White Dwarf, then skip Companion slots and allocate to the next non-Companion slot
- If the next slot is a "Companion" slot and the star is of the same or smaller size rank than the previous star, then it is allocated to the "Companion" slot.
- If the next slot is a "Companion" slot and the star is of a size rank larger than the previous star, then the "Companion" slot is skipped and the star is allocated to the next slot (a non-Companion slot)
- Otherwise, the star is allocated to the next slot (a non-Companion slot)
(general rule - Close/Near/Far Companions must be same or smaller size than the Close/Near/Far)

White Dwarf (excluding the Primary):
- If the previous star was a White Dwarf, then allocate this one to the next slot (Companion or non-Companion)
- Otherwise, skip any Companion slot and allocate this star to the next non-Companion slot (Close/Near/Far)
- White dwarf stars can only have White Dwarf stars as Companions
(general rule - White Dwarf stars can only be Companions of other White Dwarf stars)

Once all slots are skipped or allocated, ignore any subsequent stars. They are considered Distant.

## Examples
		
Castor	A1 V M5 V A2 V M2 V M1 V M1 V	
	Primary	A1 V + M5 V 
	Near	A2 V + M2 V 
	Far	M1 V + M1 V 
		
Regina	F7 V BD M3 V	
	Primary	F7 V
	Close	BD 
	Near	M3 V 
		
Thetis	M1 V M1 V	
	Primary	M1 V + M1 V 
		
Caledonia	M4 III M0 V	
	Primary	M4 III
	Near	M0 V 
		
Lima	M0 V M8 V M6 V M3 V	
	Primary	M0 V + M8 V 
	Near	M6 V + M3 V 
		
Capella	G1 III G8 III M1 V M5 V	
	Primary	G1 III + G8 III 
	Near	M1 V + M5 V 

## Oribital Positions:

Orbits are numbered 0 to 20 and use the distances of the T5 Orbital Distances table (A1):
- Orbit 0: 0.2 AU, Orbit 3: 1.0 AU, Orbit 6: 5.2 AU, Orbit 17: 9,800 AU
- The Primary may have worlds out to Orbit 19

Place stars in orbit around the Primary:
- Close: Orbits 0 to 5 (1D-1)
- Near: Orbits 6 to 11 (1D+5)
- Far: Orbits 12 to 17 (1D+11)

Number of worlds in the system, using the PBG and W values from the UWP:
- G number of Gas Giants
- B number of Asteroid Belts
- W total number of worlds
- Other Worlds = W - G - B - 1

Order of Placement:
Start with the Primary star, and rotate around Close/Near/Far/Primary...
Allocate placement of Mainworld
	- A Mainworld is a Satellite when its Trade Codes include Sa (Satellite) or Lk (Locked, a close Satellite)
	- If a Satellite with Gas Giants available, then place one of the Gas Giants in the habitable zone as the Mainworld's Host World. This leaves one less Gas Giant to place
	- If a Satellite with no Gas Giants available, then place one of the Other Worlds in the habitable zone as the Mainworld's Host World. It is automatically a Big World. This leaves one less Other World to place
		- If there are no Other Worlds, add a Big World as the Host World anyway, without increasing the Other Worlds count (a GM override)
	- If an Asteroid Belt, then allocate an Asteroid Belt in its normal Orbit
	- Place mainworld normally
Allocate placement of remaining Gas Giants
Allocate placement of remaining Asteroid Belts
Allocate placement of remaining Other Worlds

## World Placement (as built in the app)

Uses the T5 pages: Habitable Zone Orbits (HZ), Basic Placement Chart (P2), Orbital Distances (A1) and Placing Worlds.

Habitable zone:
- Each Primary, Close, Near and Far star has its own HZ orbit, from the HZ table by Spectral Type and Size. A Companion does not change it
- The HZ table has no M IV or O/B/A VI stars, as they cannot be generated. If the data has one (older generation rules, or a GM override), use size V as a fallback: M IV uses M V, A VI uses A V
- Worlds orbit the Primary, Close, Near and Far stars. A Companion shares the worlds of its star

Available orbits:
- The Primary has orbits out to Orbit 19
- A Close, Near or Far star has orbits out to its own Orbit minus 3 (Orbit 3 has Orbit 0 only; Orbit 2 or less has none)
- Precluded orbits: stars of size Ia, Ib, II and III have a surface at the Orbit shown in table A1. The first orbit is the next one out

Rotation:
- The Mainworld is placed first, around the Primary (or around the star in its orbit, see Mainworld)
- For each kind of world (Gas Giants, then Asteroid Belts, then Other Worlds) the first goes to the Primary, the second to the Close star, the third to the Near star, the fourth to the Far star, then repeat
- A star with no free orbit is skipped
- If there are more worlds than free orbits, the excess worlds are ignored

Mainworld:
- A planet is placed in the HZ orbit of the Primary, moved by its climate Trade Codes:
	- Ho (Hot) or Tr (Tropic): HZ-1
	- Co (Cold) or Tu (Tundra): HZ+1
	- Fr (Frozen): HZ+2
	- Tz (Twilight Zone): Orbit 0 or 1. If the world would be further out, use Orbit 1
	- There is no orbit inside Orbit 0
- A Satellite is placed with its Host World, in the Mainworld's orbit (see above, and moved by the climate Trade Codes). The Host World counts as the first Gas Giant (or Other World) in the rotation
- An Asteroid Belt is placed like any other belt (P2 Belt column), not in the HZ. Its climate Trade Codes are not used
- House rule: if the Mainworld's orbit around the Primary is occupied by a star, a planet or Satellite Mainworld (not an Asteroid Belt) is placed around that star instead, in that star's HZ (moved by the climate Trade Codes). A Satellite's Host World goes with it, and the next Gas Giant (or Other World) goes to the star after it
	- The orbit checked is the Mainworld's own: the HZ moved by the climate Trade Codes
	- If that star has no free orbit of its own, the Mainworld stays with the Primary, in the closest free orbit

Gas Giants:
- Roll 2D for each: 2-3 is a Small Gas Giant, 4+ is a Large Gas Giant. Every second Small Gas Giant is an Ice Giant
- Roll 2D on the P2 LGG, SGG or IG column for the orbit, relative to the HZ of its star

Asteroid Belts:
- Roll 2D on the P2 Belt column for the orbit, relative to the HZ of its star

Other Worlds:
- Roll 2D on the P2 World1 column for the orbit. The last Other World uses the World2 column
- Roll 1D for the type: Inner and HZ Worlds table if the orbit is HZ+1 or less, Outer Worlds table if beyond HZ+1

Orbits:
- One world per orbit. If the orbit is taken or precluded, use the closest free orbit around the same star (the outer one if two are equally close)
- If W is missing, the number of Other Worlds is rolled (2D)

Satellites:
- Every world except Asteroid Belts rolls for Satellites: Gas Giants 1D-1, Inner worlds (HZ-2 or less) 1D-5, Hospitable worlds (HZ-1 to HZ+1) 1D-4, Outer worlds (HZ+2 or more) 1D-3
- A result of 0 is a Ring, then roll again. Less than 0 is no Satellites
- Satellite orbits are numbered 1 (Ay) to 26 (Zee), outwards
- House rule, allocation (replaces the T5 Close or Far roll and Flux roll):
	- Determine the number of Satellites
	- Determine the inclusion zone: the orbits no more than 20% of the distance between the world's orbit and the next inner orbit (orbit - 1). For a world in orbit 0, 20% of its distance to the star (see Satellite distances)
	- A Satellite larger than Size 2 is kept in orbits Dee (4) outwards: the floor of its range is 4
	- Roll a flat allocation roll, from the floor (1 or 4) to the last orbit in the inclusion zone
	- If the rolled orbit has already been allocated, move to the closest available slot
	- Close or Far follows from the final allocation: orbits 1 to 13 are Close, 14 to 26 are Far
	- A Close Satellite in orbits 1 to 3 whose world has rings that extend out to the same orbit is a Close Shepherd
- Each Satellite rolls 1D for its type (Inner And HZ Satellites table, or Outer Satellites table if its world is beyond HZ+1)
- A Satellite Mainworld is an extra Satellite of its Host World: Lk is Close, Sa is Far. An Sa Mainworld rolls across the included Far orbits; if there are none it is placed at orbit 14 to keep the Far code (an exception to the inclusion zone)

Satellite distances (T5 tables 7b1 and 7b2):
- Look up the orbit multiplier for the Satellite's orbit (1 for Ay, up to 1000 for Zee)
- Take the diameter of its world in thousands of miles: the UWP Size, or for a Gas Giant the diameter from the GG table divided by 1000
- Multiplier x diameter is the distance from the centre of its world, in thousands of km (Luna: 50 x 8 = 400 thousand km)
- Shown in MM (megametres, 1,000's of km) or GM (gigametres, 1,000,000's of km). Stars and planets are shown in AU (one decimal place under 10 AU)

Sizes:
- The Mainworld has the Size of its UWP. An Asteroid Belt is Size 0. A Gas Giant has the Size of its roll on the GG table
- Other worlds and Satellites roll by type: Inferno 6+1D, BigWorld 2D+7, Worldlet 1D-3 (minimum 0), RadWorld and Stormworld 2D
- Hospitable, Iceworld and Inner World: 2D-2. On a 10, reroll at 1D+9
- T5 rule: a Satellite is always smaller than its world. If it rolls the same Size or larger, it is sized down to one less. Nothing is smaller than Size 0
- House rule: only the first Satellite is checked for a binary. If it rolls exactly the Size of its world, the two are a Double Planet (binary). All other Satellites must be smaller
- A Satellite Mainworld keeps its UWP Size. Its Host World is made one larger if it rolls smaller (or the same Size, unless the Mainworld is its first Satellite, which is then a binary)

World type after sizing (house rules). Only keep the type name if the new Size still fits the category:
- Satellites of a Worldlet will always be Worldlet
- A Satellite that is sized down and no longer fits its original Size category (Big World below 9, Inferno below 7, RadWorld or Stormworld below 2) changes type:
	- Inner (its world's orbit is HZ+1 or less): Inner World
	- Outer (its world's orbit is HZ+2 or more): Iceworld
- Hospitable, Iceworld, Inner World and Worldlet go down to Size 0, so they keep their type. Nothing becomes a Worldlet for being small (Inner Worlds can be Size 0, Worldlets up to Size 3)
- Big/Rad/Storm/Inferno Worlds can only be satellites/companion of Big/Rad/Storm/Inferno Worlds. Around any other world (including the Mainworld) they change type the same way
- Any type of Satellite can orbit a Gas Giant

UWP (T5 charts B, C and Other Worlds):
- The Mainworld keeps the UWP from the data. A Gas Giant has no UWP
- Atm = Flux + Siz (Siz 0 is Atm 0). Hyd = Flux + Atm, DM-4 if Atm is under 2 or over 9 (Siz under 2 is Hyd 0, maximum A)
- Pop = 2D-2, on a 10 reroll as 2D+3. Maximum Pop is Mainworld Pop - 1 (Mainworld Pop - 2 for a Satellite)
- Gov = Flux + Pop (maximum F). Law = Flux + Gov (maximum J)
- Spaceport = Pop - 1D: 4+ is F, 3 is G, 1-2 is H, 0 or less is Y
- TL = 1D + modifiers (Spaceport F, Siz, Atm, Hyd, Pop, Gov)
- By type: Inferno YSB0000-0. RadWorld StSAH000-0. Asteroid Belt St000PGL-T. Iceworld Pop DM-6. Inner World Pop DM-4 and Hyd DM-4. Stormworld Atm DM+4, Hyd DM-4 and Pop DM-6
- House rule: a world with Pop 0 has Gov, Law and TL 0, and Spaceport Y (Y...000-0)
- House rule, Satellite populations (not a Satellite Mainworld): Pop DM-4 if its world's orbit is less than HZ-1, DM-2 from HZ-1 to HZ+1, DM-4 at HZ+2 or more. Cumulative with the DM for its type
- House rule: a Satellite that changes type keeps the Pop DM of its original type (Inner World DM-4, Stormworld DM-6, Iceworld DM-6), combined with the Satellite DM above, which is the minimum DM for any Satellite
- House rule: a Satellite that was an Inferno or RadWorld (uninhabitable) and changed type stays uninhabited: Pop 0
- House rule, Tech Level: if TL is 2 or more above the Mainworld's TL, roll 2D+2 for a Starport: 4- is A, 5-6 is B, 7-8 is C, 9 is D, 10-11 is E, 12+ is X. On X keep the Spaceport code, otherwise the Starport code replaces it. TL stays as rolled. No bases or High Port are generated

Names:
- A world is named after its star (or both stars of a pair) and its position out from it: A1, A2, A3, or AB1, AB2 around a binary pair
- A Satellite adds a letter, 'A' to 'Y', to the name of its world, closest first: the moons of A3 are A3A, A3B, A3C

Assumptions (not in the T5 pages, change as needed):
- Around the Primary, an orbit that holds another star is taken
- Table A1 lists surfaces at intervals (A0, A5-G0, G5...). A star between two entries uses the earlier one. O and B stars use the first entry
- Iab and I use the Ib column
- Brown Dwarfs, plain White Dwarfs (D), Black Holes and Neutron Stars have HZ orbit 0
- With more than one climate code the furthest out is used
- If two Satellites roll the same orbit, the second takes the closest free one
- A Size 0 world counts as half a thousand miles across when working out the distance of its Satellites
- Satellite distance is in thousands of km, as the T5 table says, not thousands of miles
- An Lk Mainworld rolls among the Close orbits of the inclusion zone (from orbit 4 if it is larger than Size 2)
- Rings are one to an orbit from orbit 1, no further out than orbit 3: a world with 2 rings has them in orbits 1 and 2
- If every orbit a Satellite is allowed in the inclusion zone were taken, it would take the closest free orbit beyond the zone (not orbits 1 to 3 if it is larger than Size 2). At 20% this cannot happen: the smallest zone has orbits 1 to 9
- The Size that sets a Satellite's floor is the Size it will be sized down to (or its world's Size if it rolled exactly that and may be a binary)
- The flat roll uses two dice read as 1 to 36, counted round the orbits of the zone and rerolled above the last whole round
- A Satellite whose orbit is taken stays inside the inclusion zone (the outer of two equally close slots)
- Worlds are sized before their Satellites are placed, and each Satellite is sized before its orbit is rolled
- Distances are in MM under 1,000 MM and in GM (one decimal place) from there
- A Big/Rad/Storm/Inferno Satellite around a world of another type changes type the same way as one that is sized down too far (Inner World or Iceworld)
- "Satellite populations cannot be more than 2 levels lower than the Mainworld" is read as: maximum Pop is Mainworld Pop - 2
- No extra Pop DM is applied for a Worldlet Satellite (T5 gives a Worldlet no Pop DM)
- A Big World, RadWorld or Inferno has no Pop DM to keep. When one becomes an Inner World or Iceworld it has that type's DM. Of the original and the new type's DM the larger applies, not both
- The Satellite Pop DM stays DM-4 / DM-2 / DM-4 by its world's orbit
- A Satellite sized down too far beyond HZ+1 becomes an Iceworld, not an Inner World
- An Inferno or RadWorld that changed type because of the world it orbits (not sized down) also stays uninhabited
