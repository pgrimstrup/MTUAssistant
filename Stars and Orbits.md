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
		
Lima	M3 V M8 V M6 V M0 V	
	Primary	M3 V + M8 V 
	Near	M6 V + M0 V 
		
Capella	G8 III G1 III M1 V M5 V	
	Primary	G8 III + G1 III 
	Near	M1 V + M5 V 

## Oribital Positions:

There are 17 orbital positions around the Primary Star:
- Orbit 1: 0.25 AU, then doubling for each subsequent orbit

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
	- If a Satellite with no Gas Giants available, then place a Host World (Big World) in the Mainworld orbit
	- If a Satellite with Gas Giants available, then allocate a Gas Giant to the Mainworld orbit
	- If an Asteroid Belt, then allocate an Asteroid Belt in its normal Orbit
	- Place mainworld normally
Allocate placement of remaining Gas Giants
Allocate placement of remaining Asteroid Belts
Allocate placement of remaining Other Worlds