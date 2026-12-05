# Combat modifiers: Core Rulebook and Central Supply Catalogue

Attack, defence, initiative and related modifiers for personal combat, from two books:

- **CRB**: *Traveller Core Rulebook* (2022 update)
- **CSC**: *Central Supply Catalogue* (Update 2023)

Notes on using this file:

- Page numbers are the printed ones. In both PDFs the PDF page is one higher.
- Where both books cover the same item, it has one row with both references.
- Compiled from a text search of both PDFs for DM, attack, parry, dodge, initiative and trait mentions. Anything shown only in artwork would be missed.
- Descriptions are short summaries, not rulebook text. Check the page before coding a rule.
- Starship combat is left out. Vehicle rules are included only where they affect people shooting.
- Places where the books disagree are listed under [Discrepancies](#discrepancies-to-resolve).

## The attack roll

| Name | Description | Source | Modifier |
|---|---|---|---|
| Melee attack | Close combat attack, Average (8+) | CRB 74 | 2D + Melee (speciality) + STR or DEX DM |
| Ranged attack | Shooting or throwing, Average (8+) | CRB 74 | 2D + Gun Combat (speciality) + DEX DM; Heavy Weapons or Athletics (dexterity) for some weapons |
| Unskilled | No level in the skill used | CRB 59 | DM−3 |
| Jack-of-All-Trades | Broad experience | CRB 69 | Reduces the unskilled penalty by 1 per level |
| Boon / Bane | Helpful or hindering circumstances (dim light is the book's Bane example) | CRB 61 | Roll 3D, keep best two / worst two; one of each cancels; never more than one |
| Leadership | Leader gives orders, Leadership check (INT, EDU or SOC) | CRB 74 | Effect = number of DM+1 bonuses to hand out, one per check per Traveller; negative Effect gives the enemy that many DM−1 penalties to impose |

## Range

| Name | Description | Source | Modifier |
|---|---|---|---|
| Short Range | Target within a quarter of the weapon's Range | CRB 74, 76 | DM+1 |
| Long Range | Beyond Range, up to twice Range | CRB 74, 76 | DM−2 |
| Extreme Range | Beyond Long, up to four times Range | CRB 74, 76 | DM−4 |
| 100 m limit | Any shot beyond 100 m without the Scope trait | CRB 77 | Counts as Extreme Range (referee may allow 300 m when not under stress) |

## Attacker's actions

| Name | Description | Source | Modifier |
|---|---|---|---|
| Aiming | Minor Actions spent only on aiming at one target | CRB 74, 75 | DM+1 per action, up to DM+6, on the next ranged attack |
| Dual weapons | Attacking with a one-handed weapon in each hand | CRB 78 | DM−2 to both attacks; no aiming |
| Reaction taken | Each Dodge or Parry made since the last turn | CRB 76 | DM−1 per Reaction on the next set of actions |
| Dived for cover | Dived for cover since the last turn | CRB 76 | Loses the next actions entirely |
| Free attack | Opponent moves away while locked in close combat | CRB 76 | Immediate free attack at DM+2 |
| Close combat limits | Within 2 m of an enemy | CRB 76 | Only one-handed ranged weapons may shoot (and can be parried); rifles are used as clubs; neither side may attack anyone else |
| Grappling | Opposed Melee (unarmed) check, STR or DEX | CRB 78 | Winner picks an outcome (prone, disarm, throw, 2 + Effect damage ignoring armour, and others) |

## Target and defender

| Name | Description | Source | Modifier |
|---|---|---|---|
| Fast-moving target | Target moving relative to the attacker | CRB 74 | DM−1 per full 10 m of movement |
| Target in cover | Target using cover while fighting | CRB 74, 77 | DM−2 to ranged attacks |
| Prone target | Target lying down | CRB 74 | DM−1 |
| Dodge (Reaction) | Ducking a ranged or melee attack | CRB 76 | Attack suffers the dodger's DEX DM or Athletics (dexterity), whichever is higher |
| Parry (Reaction) | Blocking a melee attack in close combat | CRB 76 | Attack suffers the parrier's Melee skill |
| Diving for cover (Reaction) | Throwing oneself behind cover within 1.5 m; ranged attacks only | CRB 76 | DM−2 to every attack on them that round (DM−1 as prone if no cover); may add cover Protection |
| Hiding | Completely behind cover and not attacking | CRB 77–78 | Cover's DM−2 plus bonus Protection (table below); best cover only |
| Small (creature trait) | Very small target | CRB 85 | Ranged attacks suffer the listed DM |
| Large (creature trait) | Very large target | CRB 85 | Ranged attacks gain the listed DM |

### Cover Protection (when hiding)

| Cover | Bonus Protection | Source |
|---|---|---|
| Vegetation | +2 | CRB 78 |
| Tree trunk | +6 | CRB 78 |
| Stone wall | +8 | CRB 78 |
| Civilian vehicle | +10 | CRB 78 |
| Armoured vehicle | +15 | CRB 78 |
| Fortifications | +20 | CRB 78 |
| Boarding / Expandable Shield | +8 | CSC 140 |

## Initiative and reactions

| Name | Description | Source | Modifier |
|---|---|---|---|
| Initiative | DEX or INT check at the start of combat | CRB 73 | Effect of the check; ties go to higher DEX |
| Opposing forces | Referee may roll once for a whole side | CRB 73 | Uses the side's highest DEX or INT |
| Ambush | Only one side is aware | CRB 73 | Aware side DM+6, unaware side DM−6, first round only |
| Tactics | One unsurprised character per side makes a Tactics check | CRB 73 | Effect added to the Initiative of everyone on that side |
| Fast Metabolism (creature trait) | Very fast reactions | CRB 85 | Listed DM to Initiative |
| Slow Metabolism (creature trait) | Very slow reactions | CRB 85 | Listed negative DM to Initiative |
| Combat Drug | Lasts about 10 minutes, Fatigued afterwards | CRB 115, CSC 93 | DM+4 Initiative; one free Reaction per round with no penalty; −2 damage sustained |
| Metabolic Accelerator | Lasts about 10 minutes, then 2D damage and Fatigue | CRB 115, CSC 94 | DM+8 Initiative; two free Reactions per round with no penalty |
| Peripheral Vision Enhancement (augment) | Wider field of view | CSC 60 | DM+1 Initiative |

## Weapon traits

| Name | Description | Source | Modifier |
|---|---|---|---|
| AP X | Armour piercing | CRB 77, 79 | Ignores X points of Protection |
| Auto X: single | One shot | CRB 79 | Normal attack |
| Auto X: burst | Short burst, uses X rounds | CRB 79 | +X damage; no aiming or Scope benefit |
| Auto X: full auto | Uses 3 × X rounds | CRB 79 | X attacks, on targets within 6 m of each other; no aiming or Scope benefit |
| Blast X | Area effect, X metres | CRB 79 | Damage to everyone in the area; cannot be dodged, but targets may dive for cover |
| Bulky | Heavy recoil or weight; needs STR 9+ | CRB 79 | Below STR 9: negative DM equal to the gap between STR DM and +1 |
| Very Bulky | Needs STR 12+ | CRB 79 | Below STR 12: negative DM equal to the gap between STR DM and +2 |
| Scope | Vision-enhancing sight | CRB 79 | Ignores the 100 m Extreme Range limit, if the shooter aims first |
| Smart | Self-guiding rounds | CRB 79 | DM = weapon TL − target TL, minimum +1, maximum +6 |
| Stun | Non-lethal | CRB 79 | Damage to END only; incapacitated at END 0 |
| Zero-G | Little or no recoil | CRB 79 | No Athletics check needed to fire in zero gravity |
| Destructive | Damage shown as DD | CRB 78 | Damage total × 10 |
| Artillery (indirect fire) | Lobbing shots at a target that can't be seen | CSC 131 | DM−2; also scatters 1D m per 100 m, less the Effect, if the location isn't known |
| Smasher | Heavy swung weapon | CSC 131 | Cannot be parried |
| Dangerous | Weapon can explode on its user | CSC 131 | Explodes on Effect −5 or worse |
| Very Dangerous | As above, worse | CSC 131 | Explodes on Effect −3 or worse |
| TL0 weapons | Stone-age materials | CSC 131 | Weapon breaks on Effect −3 or worse |

## Damage and armour

| Name | Description | Source | Modifier |
|---|---|---|---|
| Effect on damage | Successful attack | CRB 77 | Add the attack's Effect to the damage rolled |
| Melee STR bonus | Successful melee attack | CRB 77 | Add STR DM to damage |
| Armour | Protection score | CRB 77 | Reduces damage by Protection; Effect 6+ always does at least 1 point |
| Wounds | Characteristics reduced by damage | CRB 77 | Recalculate characteristic DMs and use the impaired DM until healed |

## Sights and weapon accessories

| Name | Description | Source | Modifier |
|---|---|---|---|
| Laser Sight | Integrated optics and laser dot | CRB 135, CSC 176 | DM+1 to attacks under 50 m (the CRB 74 table says "+1 if Aiming") |
| Holographic Sights | Projected aim point that compensates for conditions | CSC 175 | Scope trait, plus DM+1 at 50 m or more |
| Personal HUD (P-HUD) | Aim point shown on a visor or glasses, keyed per weapon | CSC 176 | DM+1 to ranged attacks at all ranges |
| Scope | Telescopic sight for a rifle or heavy weapon | CRB 135, CSC 176 | Adds Scope trait; the TL7 version removes low-light penalties |
| Smart Tracker | Tags a target just hit (Minor Action, needs Intelligent Weapon) | CSC 177 | DM+2 against the tagged target next round |
| Psi-enhanced Targeting | Psionic aiming rig; no other sight may be used with it | CSC 176 | Add PSI DM to non-Auto shooting attacks |
| Ballistic Tracking Lenses (augment) | Retinal outlining of the weapon's target | CSC 58 | DM+1 to ranged attacks on a visible target; not with scopes or sights |
| Bipod | Support frame, two Minor Actions to set up | CSC 174 | Ignores Bulky and Very Bulky |
| Gyrostabiliser | Recoil stabiliser, not for Destructive weapons | CRB 135, CSC 175 | Removes Bulky; Very Bulky becomes Bulky (CSC) |
| Gyro-stabiliser Rig (armour mod) | Waist-mounted weapon arm | CSC 23 | Negates Bulky penalties (TL9), and Very Bulky (TL11) |
| Shoulder Stock | Turns a pistol into a crude carbine | CSC 177 | +25% effective and long range |
| X-Ray Outlining Aid | Scope add-on that sees through non-metal cover | CSC 177 | Target can't hide behind cover up to 1 m (TL11: 3 m) thick; it keeps the cover's Protection |

A weapon may carry only one sight or scope (CSC 174).

## Weapon quality and individual weapons

| Name | Description | Source | Modifier |
|---|---|---|---|
| Improvised weapon | Whatever comes to hand | CRB 124–125, CSC 132 | CRB: 2D−2 damage. CSC: attacks as the nearest real weapon at DM−1, −1 per damage die, unusable after Effect −3 or less |
| Finely made: Accurate | Premium workmanship | CSC 132 | DM+1 to attack rolls |
| Finely made: Deadly | Premium workmanship | CSC 132 | Damage dice showing 1 or 2 count as 3 |
| Finely made: Long Range | Premium workmanship | CSC 132 | Range +50% |
| Antique Pistol / Antique Rifle | Flintlock or musket, unless well made | CRB 127, CSC 142 / 146 | DM−1 to attacks |
| Shotgun (pellet) | Multiple pellets | CRB 127, CSC 148 | Ignores Dodge DMs; armour counts double; CSC adds damage halved beyond listed range |
| Sawed-off Shotgun | Wide spread at short range | CSC 148 | DM+2 at short range |
| Assault Pistol | Inaccurate machine pistol | CSC 142 | DM−2 in burst or full auto |
| Zip Gun | Home-made one-shot gun | CSC 144 | DM−1 |
| Gravity Hammer | Hard to control mid-swing | CSC 132 | DM−6 against anything smaller than a vehicle |
| Returning Boomerang | Comes back on a miss | CSC 155 | DM−2 |
| ARL weapons | Rocket-launcher rifle family | CSC 160 | DM−1; the PDW variant is DM−2 beyond 10 m |
| Pepper Spray | Chemical irritant | CSC 150 | May attack with an Average (8+) DEX check instead of Gun Combat |
| Flare Launcher | Used as a weapon | CSC 105 | DM−2, 5 m range, 1D |
| Grapnel Launcher | Used as a weapon | CSC 115 | DM−2, 2D |
| Chainsaw | Used as a melee weapon | CSC 125 | DM−2, 4D |
| Laser Cutting Gear | Used as a weapon | CSC 127 | DM−2, 10 m, 6D |
| Laser Drill | Used as a weapon | CSC 127 | DM−2, 10 m, 9D |
| Tool Laser | Used as a weapon | CSC 130 | DM−2, 5 m, 1D |

## Parrying and shields

| Name | Description | Source | Modifier |
|---|---|---|---|
| Rapier | Duelling sword | CRB 125, CSC 137 | DM+1 when parrying |
| Shield | Standard shield | CRB 125, CSC 140 | Effective Melee +1 when parrying; unskilled wielder counts as Melee 1 (CRB) or Melee 0 (CSC) |
| Buckler | Small hand shield | CSC 140 | As Shield, but no effective skill for the unskilled |
| Large Shield | Needs STR 9+, otherwise a normal shield | CSC 141 | Effective Melee +2 when parrying; counts as Melee 1 if unskilled |
| Staff | Two-handed, wielder has Melee skill | CSC 134 | Counts as a shield for parrying |
| Boarding / Expandable Shield | Movable cover, cannot parry | CSC 140 | Cover with Protection +8 |
| Riot Shield | Modern plastic shield | CSC 141 | As Shield, plus Protection +1 against ranged attacks |

## Armour and suits

| Name | Description | Source | Modifier |
|---|---|---|---|
| Armour skill shortfall | Suit needs a higher skill level than the wearer has | CRB 100, CSC 12 | DM−1 to all checks per missing level; DM−3 instead if unskilled (CRB 72 says DM−2 per level) |
| Additional Padding | Furs or hides layered over armour | CSC 20 | DM−1 to DEX checks including attacks; Protection +1 |
| Conduit-bleed over armour | Bulky layering | CSC 18 | DM−1 to physical checks, including close combat attacks |
| Flak Shell, Poly Carapace, Plate | Heavy armour | CSC 14, 17 | DM−1 (Plate DM−2) to physical checks, but explicitly not to close combat attacks |
| Powered plate and exoskeletons | Servo-assisted suits | CSC 35–36 | DEX−1 or DEX−2 (and STR +1 to +3), which changes the characteristic DM |
| Hands-Free Cuff | Wrist-mounted weapons | CSC 23 | DM−1 to ranged attacks unless used with a laser sight or P-HUD |
| Artillery Battle Dress | Too clumsy for handheld weapons | CSC 40 | DM−2 to attacks with handheld weapons |
| High Velocity Targeting Array | Battle dress anti-aircraft sensors | CSC 46 | Ignores negative DMs for fast-moving targets |
| Integrated Weapon Mounts (linked) | Several identical weapons fired together | CSC 46 | One attack roll; +1 per damage die for each extra weapon |
| Prismatic Aerosol | Obscuring cloud around battle dress, 1D rounds | CSC 47 | DM−2 to attacks on the wearer; Protection +6 against lasers |
| Anti-Missile System | Shoots down incoming missiles and grenades | CSC 44 | 2D 8+ with a DM by type; DM−1 per extra incoming attack that round |
| Nerve-plug Response Rig (augment) | Spinal link to powered armour or battle dress | CSC 60 | DM+2 to DEX-based checks while in the suit |

## Attacker's condition and environment

| Name | Description | Source | Modifier |
|---|---|---|---|
| Fatigue | Too long awake, heavy labour, or more consecutive melee attacks than END | CRB 80 | DM−2 to all checks until rested |
| Encumbrance | Carrying more than STR + END kg (plus Athletics levels), up to double | CRB 98 | DM−2 to physical actions; counts as heavy labour; worn armour counts at 25% mass |
| High gravity | 1.4 G or more, until acclimatised | CRB 80–81 | DM−1 to all skill checks |
| Low gravity | 0.7 G or less, until acclimatised | CRB 81 | DM−1 to physical skill checks |
| Zero gravity | As low gravity, plus recoil | CRB 81 | Close combat or non-Zero-G ranged attack needs an Average (8+) Athletics (dexterity) check, or it misses and the attacker spins |
| Radiation nausea | Immediate dose of 51–150 rads | CRB 81 | −1 to all checks until treated |
| Vargr in the dark | Poor night vision | CRB 54 | DM−1 to sight-based checks in dark conditions |
| Tactical Awareness (psionic) | Clairvoyant sense of surroundings | CRB 232 | Ignores darkness, smoke, fog and similar vision effects for Effect rounds |

Neither book gives a fixed DM for darkness. The Core Rulebook treats dim light as an example of a Bane (CRB 61).

## Battlefield conditions

| Name | Description | Source | Modifier |
|---|---|---|---|
| Smoke Grenade | Vision-blocking cloud, 1D×3 rounds | CRB 131, CSC 158 | DM−2 to attacks on targets in the cloud; IR vision ignores it |
| Thermal Smoke Grenade | Smoke that also blocks IR | CSC 158 | DM−2 to attacks on targets in the cloud |
| Smoke / Thermal Smoke rounds | The same effects as ammunition | CSC 181 | DM−2 as above |
| Aerosol (grenade or round) | Laser-diffusing mist, 1D×3 rounds | CRB 131, CSC 157, 178 | Laser damage −10 through the mist; no attack DM |
| Forward Observer | Spotter calls in artillery, aircraft or orbital fire | CSC 164 | Electronics (comms) check takes the usual attack modifiers and starts a task chain; the firer applies only the chain result and own skill |

## Shooting at, from and around vehicles

| Name | Description | Source | Modifier |
|---|---|---|---|
| Closed vehicle | Visible occupants | CRB 138 | Cover, with bonus Protection equal to the vehicle's Armour on that facing; unseen occupants can't be attacked |
| Open vehicle | Bikes, air/rafts | CRB 138 | No cover; passengers may fire in any direction |
| Speed difference | Attacker and target at different Speed Bands | CRB 139 | DM−1 per Speed Band of difference, passengers included |
| Evasive Action | Driver's skill check, with Agility | CRB 138–139 | Effect is a negative DM to attacks on the vehicle and its passengers, and to attacks made from it |
| Dogfight | Opposed driving checks | CRB 138 | Winner DM+2 to attacks this round, loser DM−2 |
| Vehicle weapon range | Mounted weapons without Scope | CRB 139 | Extreme Range beyond 1 km; closed-vehicle weapons can't hit within 5% of Range |

## Discrepancies to resolve

These are places where the books disagree, or where the extracted text was unclear. Each needs a ruling before it goes into code.

- **Laser Sight.** The Common Modifiers table (CRB 74) gives "+1 if Aiming"; the item descriptions (CRB 135, CSC 176) give DM+1 under 50 m with no mention of aiming.
- **Shield, unskilled wielder.** CRB 125 counts them as Melee 1 when parrying; CSC 140 says Melee 0 (and gives Melee 1 to the Large Shield).
- **Armour skill shortfall.** CRB 100 and CSC 12 say DM−1 per missing level; the Vacc Suit skill description (CRB 72) says DM−2 per missing level.
- **Combat Drug damage reduction.** CRB 115 says −2 points of damage sustained; CSC 93 says −2 per attack.
- **Gyrostabiliser.** CRB 135 only removes Bulky; CSC 175 also reduces Very Bulky to Bulky.
- **Improvised weapons.** CRB lists a flat 2D−2 weapon; CSC uses the nearest real weapon with penalties.
- **Anti-Missile System DMs.** The type DMs (+1 and +4) came out scrambled in the extracted CSC table, so confirm which type gets which on CSC 44.
