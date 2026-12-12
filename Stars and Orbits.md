## Determining Star Orbit Band based on pre-existing Stellar Data for a system

Stars have Spectral Types, Decimal and Sizes: 
	Spectral Types: O, B, A, F, G, K, M, with BD = Brown Dwarf and D<spectral> = White Dwarf
	Spectral Decimal: 1 to 9
	Spectral Size: I to VI (or 1 to 6), with I being the most massive and VI being the smaller
	Brown Dwarf (BD) stars are the smallest (ranked VII)
	
There are four slots:
	Primary, Close, Near, Far
	
Each slot may have a companion, forming a binary around a common barycenter.

Stars and companions are allocated to slots in this order:
	Primary, Primary Companion, Close, Close Companion, Near, Near Companion, Far, Far companion

- First star is always in the Primary slot
- White Dwarf - if the next available slot is a companion slot, skip it and allocate to the next non-companion slot
- Primary Companions must have the same size rank - if the second star has a different size rank, skip the companion slot and allocate to the next non-companion slot
- Close stars must have a smaller size rank than the primary
- non-Primary Companions must have the same or smaller size rank - if not, then skip the companion slot and allocate to the next non-companion slot

## Examples
		
Castor	A1 V M5 V A2 V M2 V M1 V M1 V	
	Primary	A1 V + M5 V (companion/binary - same size rank)
	Near	A2 V + M2 V (companion/binary - same size rank, not smaller than V, so Near)
	Far	M1 V + M1 V (companion/binary - same size rank)
		
Regina	F7 V BD M3 V	
	Primary	F7 V
	Close	BD (not size rank V, so not a companion, smaller than V, so Close)
	Near	M3 V (larger than BD, so not a companion)
		
Thetis	M1 V M1 V	
	Primary	M1 V + M1 V (companion/binary - same size rank)
		
Caledonia	M4 III M0 V	
	Primary	M4 III
	Close	M0 V (not size rank III, so not a companion, smaller than III, so Close)
		
Lima	M3 V M8 V M6 V M0 V	
	Primary	M3 V + M8 V (companion/binary - same size rank)
	Near	M6 V + M0 V (companion/binary - same size rank, not smaller than V, so Near)
		
Capella	G8 III G1 III M1 V M5 V	
	Primary	G8 III + G1 III (companion/binary - same size rank)
	Near	M1 V + M5 V (companion/binary - same size rank, not smaller than III, so Near)

## Planetary Orbits:

There are 17 oribital positions around the Primary Star:
- Orbit 1: 0.25 AU, then doubling for each subsequent orbit