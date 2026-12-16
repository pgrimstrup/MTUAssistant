import assert from 'node:assert/strict';
import { seededRandom } from '../../wwwroot/js/OrreryTextures.js';
import { DAYS_PER_YEAR, ORBIT_STEP, SATELLITE_STEP, GROUP_SHARE, PAIR_FILL, PAIR_GAP, WORLD_PIXELS, GIANT_PIXELS, SATELLITE_PIXELS,
    elapsedDays, imperialDate, formatDate, normalise, orbitAngle, rotationAngle, orbitRadius, satelliteRadius, starRadius,
    starDrawRadius, groupScale, pairPlacement, starPlacement, habitableBand, bodyRadius, bodyPixels, layout, starColour, worldColour,
    GIANT_SCALE, GIANT_PAIR_FILL, GLOW_REACH, GLOW_MAX_REACH, GLOW_MIN_PIXELS, GLOW_PEAK, GLOW_TEXTURE_STEPS, STAR_CORE, STAR_CORE_PEAK,
    glowStrength, glowReach, glowInner, glowAlpha, coreAlpha, crescentPoints, crescentLayers, lightDirection, RING_INNER, RING_REACH, ringExtent, ringArc, ringBands, bodyAt, PICK_PIXELS, FOCUS_ZOOM, FOCUS_FILL, FOCUS_ACROSS, FOCUS_BELT_WORLD_ZOOM, focusTarget, focusZoom, focusCentre, SIZE_ZOOM_START, SIZE_ZOOM_END,
    SMALL_SATELLITE_SCALE, SMALLEST_PIXELS, CRESCENT_LAYERS, CRESCENT_CORE_ALPHA, sizeGrowth, formatZoom,
    BELT_WIDTH, BELT_TILE_LENGTH, beltRepeats, ringSegments, ringMesh } from '../../wwwroot/js/Orrery.js';

const near = (actual, expected, message, tolerance = 1e-6) =>
    assert.ok(Math.abs(actual - expected) <= tolerance, `${message}: ${actual} is not ${expected}`);
const near2 = (a, b) => Math.abs(a.x - b.x) < 1e-9 && Math.abs(a.y - b.y) < 1e-9;

// Imperial dates: the epoch is day 1 of year 0, and a year is 365 days.
assert.equal(DAYS_PER_YEAR, 365);
assert.equal(elapsedDays(0, 1), 0, 'the epoch is day 0');
assert.equal(elapsedDays(1105, 1), 1105 * 365, 'day 1 of 1105');
assert.equal(elapsedDays(1105, 365), 1105 * 365 + 364, 'the last day of 1105');
assert.deepEqual(imperialDate(elapsedDays(1105, 200)), { day: 200, year: 1105 }, 'dates round trip');
assert.deepEqual(imperialDate(elapsedDays(1105, 200) + .9), { day: 200, year: 1105 }, 'part of a day is still that day');
assert.deepEqual(imperialDate(-1), { day: 365, year: -1 }, 'the day before the epoch is the last day of year -1');
assert.equal(formatDate(elapsedDays(1105, 1)), '1-1105', 'dates are written day-year, as the app does');

// Orbits.
assert.equal(normalise(-90), 270);
assert.equal(normalise(720), 0);
assert.equal(orbitAngle(0, 100, 50), 180, 'half a period is half a turn');
assert.equal(orbitAngle(90, 100, 0), 90, 'at the epoch a body is at its start angle');
assert.equal(orbitAngle(90, 100, 0, true), 0, 'aligned at the epoch, every body starts at 0');
assert.equal(orbitAngle(90, 100, 25, true), 90, 'aligned, a quarter period is a quarter turn from 0');
assert.equal(orbitAngle(0, 100, -25), 270, 'before the epoch a body is behind its start');
assert.equal(orbitAngle(45, null, 1000), 45, 'a body with no period stays at its start');
near(orbitAngle(0, .25, elapsedDays(1105, 1) + .125), 180, 'millions of turns keep their precision');
near(orbitAngle(10, 365.25, 365.25 * 1105), 10, 'a whole number of years later a body is back at its start', 1e-6);

// Rotation.
const angles = new Map([['w:A1', 30], ['w:A1A', 100]]);
assert.equal(rotationAngle({ id: 'w:A1', lock: 'Star' }, 5, false, angles), 210, 'locked to its star, it faces back along its orbit');
assert.equal(rotationAngle({ id: 'w:A1A', lock: 'World' }, 5, false, angles), 280, 'locked to its world, it faces its world');
assert.equal(rotationAngle({ id: 'w:A1', lock: 'Satellite', partnerId: 'w:A1A' }, 5, false, angles), 100,
    'locked to its close binary satellite, it faces the satellite');
assert.equal(rotationAngle({ id: 'w:A1', lock: 'None', dayHours: 24, rotationStartDegrees: 40 }, .5, false, angles), 220,
    'half a day is half a turn from its rotation start');
assert.equal(rotationAngle({ id: 'w:A1', lock: 'None', dayHours: 24, rotationStartDegrees: 40 }, .5, true, angles), 180,
    'aligned, the rotation starts at 0 too');
assert.equal(rotationAngle({ id: 'w:A1', lock: 'None', dayHours: null, rotationStartDegrees: 40 }, .5, false, angles), 40,
    'a body with no day keeps its rotation start');

// Scales: orbits evenly spaced by number, orbit 0 half of orbit 1.
assert.equal(orbitRadius(1), ORBIT_STEP);
assert.equal(orbitRadius(0), ORBIT_STEP / 2, 'orbit 0 is half of orbit 1');
assert.equal(orbitRadius(7) - orbitRadius(6), orbitRadius(2) - orbitRadius(1), 'orbits are evenly spaced');
assert.equal(orbitRadius(3, .5), orbitRadius(3) / 2, "another group's orbits can be at a smaller scale");
assert.equal(satelliteRadius(1), SATELLITE_STEP);
assert.ok(satelliteRadius(26) < ORBIT_STEP / 2, "a world's furthest satellite orbit stays within half the gap between orbits");
assert.equal(starDrawRadius({ colour: 'G' }), starRadius('G'), 'a star that engulfs no orbits is drawn at its usual size');
assert.ok(starRadius('G') < orbitRadius(0), 'a star sits inside orbit 0');
near(starDrawRadius({ colour: 'M', surfaceOrbit: 5 }), 7 + (orbitRadius(5) - 7) * GIANT_SCALE,
    'a giant is drawn its share of the way from a star\'s usual size out to its surface');
assert.ok(starDrawRadius({ colour: 'M', surfaceOrbit: 5 }) < orbitRadius(5), 'so it no longer fills every orbit it engulfs');
assert.ok(starDrawRadius({ colour: 'G', surfaceOrbit: 0 }) > starRadius('G'), 'a giant with its surface at orbit 0 is still larger than a usual star');
assert.ok(starDrawRadius({ colour: 'M', surfaceOrbit: 9 }) > starDrawRadius({ colour: 'M', surfaceOrbit: 5 }), 'the further its surface, the larger');
near(starDrawRadius({ colour: 'M', surfaceOrbit: 5 }, .5), 7 + (orbitRadius(5, .5) - 7) * GIANT_SCALE, "around another group, at that group's scale");
const nearGroup = { id: 'g:C', orbit: 8 };
const farWorld = { id: 'w:C1', parentId: 'g:C', isSatellite: false, orbit: 5 };
assert.equal(groupScale({ id: 'g:A', orbit: null }, [farWorld]), 1, 'the Primary uses the full scale');
near(orbitRadius(5, groupScale(nearGroup, [farWorld])), GROUP_SHARE * orbitRadius(8), "another star's worlds stay within their share of its distance");
assert.equal(groupScale(nearGroup, []), 1, 'a star with no worlds keeps the full scale');
assert.equal(groupScale({ id: 'g:C', orbit: 8 }, [{ ...farWorld, orbit: 0 }]), 1, 'worlds already within the share keep the full scale');

// Pairs: centred on their centre, shrunk to fit.
let pair = pairPlacement([7, 7], 100);
assert.deepEqual(pair.radii, [7, 7], 'a pair that fits keeps its size');
near(pair.offsets[0], -pair.offsets[1], 'a pair is centred');
near(pair.offsets[1], 7 + PAIR_GAP / 2, 'side by side, the gap between them');
pair = pairPlacement([7, 7], 9);
near(pair.offsets[1] + pair.radii[1], 9, 'a pair that is too wide is shrunk to reach the limit');
near(pair.radii[0], pair.radii[1], 'both shrink by the same factor');
let stars = starPlacement([{ colour: 'G' }, { colour: 'M' }]);
near(stars.offsets[1] + stars.radii[1], Math.min(PAIR_FILL * orbitRadius(0), 7 + PAIR_GAP / 2 + 7), 'a pair of stars fits inside orbit 0');
near(stars.offsets[0] + stars.offsets[1], 0, 'a pair of stars is centred on the group');
stars = starPlacement([{ colour: 'M', surfaceOrbit: 5 }, { colour: 'K' }]);
assert.ok(stars.offsets[1] + stars.radii[1] <= GIANT_PAIR_FILL * orbitRadius(6) + 1e-9, "a giant's pair fits inside its smaller share of the giant's first orbit");
assert.ok(GIANT_PAIR_FILL < PAIR_FILL, 'a pair with a giant is fitted tighter than other pairs');
// The habitable zone band, HZ-1 to HZ+1, at the group's scale.
assert.deepEqual(habitableBand({ habitableZone: 3 }), { inner: orbitRadius(2), outer: orbitRadius(4) }, 'HZ-1 to HZ+1');
assert.deepEqual(habitableBand({ habitableZone: 0 }, 6), { inner: (orbitRadius(0) + 6) / 2, outer: orbitRadius(1) },
    'when HZ-1 is before orbit 0, from halfway between the stars\' surface and orbit 0');
assert.deepEqual(habitableBand({ habitableZone: 0 }), { inner: orbitRadius(0) / 2, outer: orbitRadius(1) }, 'halfway to the centre with no surface given');
assert.equal(habitableBand({ habitableZone: 0, scale: .5 }, 4).inner, (orbitRadius(0, .5) + 4) / 2, "at the group's scale");
assert.equal(habitableBand({ habitableZone: 0 }, orbitRadius(0) + 5).inner, orbitRadius(0) + 5, 'never inside a star reaching past orbit 0');
assert.deepEqual(habitableBand({ habitableZone: 1 }), { inner: orbitRadius(0), outer: orbitRadius(2) }, 'from orbit 0 when the zone is orbit 1');
assert.deepEqual(habitableBand({ habitableZone: 4, scale: .5 }), { inner: orbitRadius(3, .5), outer: orbitRadius(5, .5) }, "at the group's scale");
assert.equal(habitableBand({ habitableZone: null }), null, 'no zone, no band');
const widened = starPlacement([{ colour: 'M', surfaceOrbit: 5 }, { colour: 'K', surfaceOrbit: 4 }], 1, 7);
assert.ok(widened.offsets[1] + widened.radii[1] <= GIANT_PAIR_FILL * orbitRadius(8) + 1e-9, 'a pair fits inside the orbit after its preclusion zone, when it has one');
assert.ok(widened.radii[0] > starPlacement([{ colour: 'M', surfaceOrbit: 5 }, { colour: 'K', surfaceOrbit: 4 }]).radii[0], 'so a wider zone shrinks the pair less');
stars = starPlacement([{ colour: 'M', surfaceOrbit: 5 }]);
assert.deepEqual(stars, { offsets: [0], radii: [starDrawRadius({ colour: 'M', surfaceOrbit: 5 })] }, 'a single giant is at the centre at its own size');
// Adlvazdiet (Stiatlchepr 1335, K9 II M6 II): surfaces at orbits 4 and 6, precluded to 8 by house rule.
const adlvazdiet = starPlacement([{ colour: 'K', surfaceOrbit: 4 }, { colour: 'M', surfaceOrbit: 6 }], 1, 8);
near(adlvazdiet.offsets[1] + adlvazdiet.radii[1], GIANT_PAIR_FILL * orbitRadius(9), 'a binary giant pair reaches its share of its first orbit');
assert.ok(adlvazdiet.radii[1] < starDrawRadius({ colour: 'M', surfaceOrbit: 6 }), 'shrunk below its single size to fit');
assert.ok(adlvazdiet.radii[1] / adlvazdiet.radii[0] > 1, 'the larger giant stays the larger');

// Body sizes on screen: their smallest up to ×5, growing evenly on a log scale to their largest at ×50.
assert.deepEqual([SIZE_ZOOM_START, SIZE_ZOOM_END], [5, 50]);
assert.deepEqual([WORLD_PIXELS, GIANT_PIXELS, SATELLITE_PIXELS], [{ min: 4, max: 56 }, { min: 5, max: 84 }, { min: 3, max: 32 }],
    'smallest sizes twice the old ones (2, 2.5, 1.5), largest twice the old for worlds and satellites (28, 16), more for gas giants');
assert.equal(sizeGrowth(1), 0, 'zoomed out, bodies are at their smallest');
assert.equal(sizeGrowth(SIZE_ZOOM_START), 0, 'until ×5');
near(sizeGrowth(Math.sqrt(SIZE_ZOOM_START * SIZE_ZOOM_END)), .5, 'growing evenly on a log scale');
assert.equal(sizeGrowth(SIZE_ZOOM_END), 1, 'to their largest at ×50');
assert.equal(sizeGrowth(400), 1, 'and no larger beyond');
near(bodyRadius(2, WORLD_PIXELS) * 2, WORLD_PIXELS.min, 'at ×2 a world is its smallest size on screen');
near(bodyRadius(5, WORLD_PIXELS) * 5, WORLD_PIXELS.min, 'and at ×5');
near(bodyRadius(50, WORLD_PIXELS) * 50, WORLD_PIXELS.max, 'at ×50 it is its largest');
near(bodyRadius(300, GIANT_PIXELS) * 300, GIANT_PIXELS.max, 'and stays so');
assert.ok(bodyRadius(20, WORLD_PIXELS) * 20 > bodyRadius(10, WORLD_PIXELS) * 10, 'growing as the view zooms in between');
near(bodyRadius(100, WORLD_PIXELS, .2) * 100, 20, 'a double planet is shrunk to keep its two apart, while there is room');
near(bodyRadius(1, WORLD_PIXELS, .02), WORLD_PIXELS.min, 'but never below its smallest size');
assert.deepEqual(bodyPixels({ isSatellite: true, size: 5 }), SATELLITE_PIXELS);
assert.deepEqual(bodyPixels({ style: 'giant' }), GIANT_PIXELS);
assert.deepEqual(bodyPixels({ style: 'other', size: 1 }), WORLD_PIXELS, 'a small world is as large as other worlds');
assert.ok(GIANT_PIXELS.max >= 1.5 * WORLD_PIXELS.max, 'gas giants grow half as large again as worlds');
const tiny = [0, 1, 2, 3].map(size => bodyPixels({ isSatellite: true, size }));
assert.ok(tiny[0].max < tiny[1].max && tiny[1].max < tiny[2].max && tiny[2].max < tiny[3].max, 'satellites of Size 0, 1 and 2 are smaller, the smallest least');
assert.equal(tiny[3].max, SATELLITE_PIXELS.max, 'from Size 3 a satellite is its usual size');
assert.ok(tiny.every(pixels => pixels.min >= SMALLEST_PIXELS), 'but never too small to see');
assert.equal(tiny[0].max, SATELLITE_PIXELS.max * SMALL_SATELLITE_SCALE[0]);
assert.deepEqual(bodyPixels({ isSatellite: true, size: null }), SATELLITE_PIXELS, 'a satellite of unknown Size is its usual size');
assert.deepEqual(bodyPixels({ isSatellite: true, size: 1, style: 'giant' }), SATELLITE_PIXELS, 'the Size rule is for rocky satellites');
assert.deepEqual(bodyPixels({ isSatellite: true, size: 2, sizeAs: { isSatellite: false, style: 'main' } }), WORLD_PIXELS, "a double planet's twin is sized as its world");
assert.equal(formatZoom(.4234), '×0.42');
assert.equal(formatZoom(3.64), '×3.6');
assert.equal(formatZoom(250.4), '×250');
assert.equal(formatZoom(0), '', 'no zoom, no text');
assert.ok(SATELLITE_PIXELS.max < WORLD_PIXELS.max && WORLD_PIXELS.max < GIANT_PIXELS.max, 'satellites smaller than worlds, worlds than gas giants');

// Layout.
const model = {
    known: true,
    groups: [
        { id: 'g:AB', name: 'AB', orbit: null, periodDays: null, startDegrees: 70, pairPeriodDays: 8, pairStartDegrees: 30,
            stars: [{ id: 's:A', designation: 'A', code: 'G2 V', colour: 'G' }, { id: 's:B', designation: 'B', code: 'M1 V', colour: 'M' }] },
        { id: 'g:C', name: 'C', orbit: 10, periodDays: 600 * 365, startDegrees: 200,
            stars: [{ id: 's:C', designation: 'C', code: 'K0 V', colour: 'K' }] },
    ],
    worlds: [
        { id: 'w:AB1', parentId: 'g:AB', name: 'AB1', style: 'main', isSatellite: false, size: 8, orbit: 3, periodDays: 365,
            startDegrees: 33, dayHours: 24, rotationStartDegrees: 5, lock: 'None' },
        { id: 'w:AB1A', parentId: 'w:AB1', name: 'AB1A', style: 'other', isSatellite: true, size: 2, orbit: 12, periodDays: 29,
            startDegrees: 150, dayHours: 29 * 24, rotationStartDegrees: 80, lock: 'World' },
        { id: 'w:AB2', parentId: 'g:AB', name: 'AB2', style: 'belt', isSatellite: false, size: 0, orbit: 5, periodDays: 1700,
            startDegrees: 12, dayHours: null, rotationStartDegrees: 0, lock: 'None' },
        { id: 'w:AB3', parentId: 'g:AB', name: 'AB3', style: 'other', isSatellite: false, size: 6, orbit: 7, periodDays: 9000,
            startDegrees: 100, dayHours: 9 * 24, rotationStartDegrees: 0, lock: 'Satellite' },
        { id: 'w:AB3A', parentId: 'w:AB3', name: 'AB3A', style: 'other', isSatellite: true, isDoublePlanet: true, pairOrbit: 8, size: 6, orbit: 9, periodDays: 9,
            startDegrees: 40, dayHours: 9 * 24, rotationStartDegrees: 0, lock: 'World' },
        { id: 'w:AB3B', parentId: 'w:AB3', name: 'AB3B', style: 'other', isSatellite: true, size: 2, orbit: 20, periodDays: 60,
            startDegrees: 0, dayHours: 10, rotationStartDegrees: 0, lock: 'None' },
        { id: 'w:C1', parentId: 'g:C', name: 'C1', style: 'giant', isSatellite: false, size: 27, orbit: 6, periodDays: 4000,
            startDegrees: 300, dayHours: 10, rotationStartDegrees: 0, lock: 'None' },
    ],
};
let placed = layout(model, 0, true);
assert.deepEqual([placed.groups[0].x, placed.groups[0].y], [0, 0], 'the Primary group is at the centre');
assert.ok(placed.worlds.filter(world => world.style !== 'belt' && !world.isDoublePlanet && world.id !== 'w:AB3')
    .every(world => Math.abs(world.y - world.orbitCentre.y) < 1e-9 && world.x > world.orbitCentre.x),
    'aligned at the epoch, every body is at angle 0, to the right of what it orbits');
near(placed.groups[1].x, orbitRadius(10), 'another group orbits the Primary at its orbit');
const [starA, starB] = placed.stars;
near(starA.x, -starB.x, "a pair of stars is centred on the group's centre of mass");
assert.ok(Math.abs(starA.y) < 1e-9 && Math.abs(starB.y) < 1e-9 && starB.x + starB.radius <= orbitRadius(0), 'and fits inside orbit 0');
assert.ok(starA.orbitRadius === Math.abs(starA.x) && starB.orbitRadius === Math.abs(starB.x) && starA.orbitCentre.x === 0 && starB.orbitCentre.y === 0,
    'each star of the pair orbits their centre of mass, through where it is drawn');
assert.equal(placed.stars.find(star => star.groupId === 'g:C').orbitRadius, 0, 'a single star has no orbit of its own');
placed = layout(model, 1000, false);
const [turnedA, turnedB] = placed.stars;
near(normalise(Math.atan2(-turnedB.y, turnedB.x) * 180 / Math.PI), orbitAngle(30, 8, 1000), 'a binary turns about its centre of mass with its period');
near(turnedA.x, -turnedB.x, 'its stars stay opposite each other');
near(turnedA.y, -turnedB.y, 'across their centre of mass');
near(Math.hypot(turnedB.x, turnedB.y), turnedB.orbitRadius, 'each on its own orbit');
near(Math.hypot(turnedB.x, turnedB.y), Math.abs(starB.x), 'at the same distance as at the epoch');
const find = id => placed.worlds.find(item => item.id === id);
const world = find('w:AB1');
const satellite = find('w:AB1A');
near(Math.hypot(world.x, world.y), orbitRadius(3), 'a world orbits its group at its orbit');
near(Math.hypot(satellite.x - world.x, satellite.y - world.y), satelliteRadius(12), 'a satellite orbits its world at its orbit');
near(world.angle, orbitAngle(33, 365, 1000), 'a world is where its orbit says');
near(satellite.rotation, normalise(satellite.angle + 180), 'a locked satellite faces its world');
const belt = find('w:AB2');
assert.deepEqual([belt.x, belt.y, belt.orbitRadius], [0, 0, orbitRadius(5)], 'a belt is a ring around its group, centred on it');
const giant = find('w:C1');
near(Math.hypot(giant.x - placed.groups[1].x, giant.y - placed.groups[1].y),
    orbitRadius(6, groupScale(model.groups[1], model.worlds)), "another group's world orbits that group");

// A double planet: centred on its centre of mass, on the world's orbit, turning with their orbit.
const host = find('w:AB3');
const twin = find('w:AB3A');
const other = find('w:AB3B');
const barycentre = { x: (host.x + twin.x) / 2, y: (host.y + twin.y) / 2 };
near(Math.hypot(barycentre.x, barycentre.y), orbitRadius(7), "a double planet's centre of mass is on the world's orbit");
near(Math.atan2(-barycentre.y, barycentre.x) * 180 / Math.PI, orbitAngle(100, 9000, 1000) - 360 * (orbitAngle(100, 9000, 1000) > 180),
    "at the world's orbit angle");
near(Math.hypot(twin.x - barycentre.x, twin.y - barycentre.y), satelliteRadius(8), 'the satellite is on their pair orbit');
near(Math.hypot(host.x - barycentre.x, host.y - barycentre.y), satelliteRadius(8), 'and so is the world, opposite it');
assert.equal(host.fit, PAIR_FILL * satelliteRadius(8), 'neither is drawn wider than its share of the pair orbit');
near(normalise(Math.atan2(-(twin.y - host.y), twin.x - host.x) * 180 / Math.PI), orbitAngle(40, 9, 1000), 'the pair turns with their orbit');
assert.ok(twin.pairRing && twin.orbitRadius === satelliteRadius(8) && near2(twin.orbitCentre, barycentre),
    'their shared orbit circles their centre of mass');
const plain = layout({ ...model, worlds: model.worlds.map(world => world.id === 'w:AB3A' ? { ...world, pairOrbit: undefined } : world) }, 1000);
near(Math.hypot(plain.worlds.find(world => world.id === 'w:AB3A').x - plain.worlds.find(world => world.id === 'w:AB3').x,
    plain.worlds.find(world => world.id === 'w:AB3A').y - plain.worlds.find(world => world.id === 'w:AB3').y), 2 * satelliteRadius(1),
    'with no pair orbit, the pair is on satellite orbit 1');
assert.equal(host.fit, twin.fit, 'both are given the same room');
assert.equal(twin.radius, host.radius, "a double planet's twin is drawn as large as its world");
assert.deepEqual(bodyPixels(twin), bodyPixels(host), 'and held to the same sizes on screen');
assert.ok(other.radius < host.radius && other.sizeAs === undefined, "the world's other satellites keep a satellite's size");
near(Math.hypot(other.x - barycentre.x, other.y - barycentre.y), satelliteRadius(20), "the double planet's other satellites orbit their centre of mass");
near(host.rotation, twin.angle, 'the world faces its binary partner');
near(twin.rotation, normalise(twin.angle + 180), 'and its partner faces it');
assert.deepEqual(layout({ groups: [], worlds: [] }, 0), { groups: [], stars: [], worlds: [] }, 'an empty system lays out nothing');

// Colours follow the Stars and Orbits dialog.
assert.equal(starColour('G'), 0xf6dd93);
assert.equal(starColour('M'), 0xffa39c);
assert.equal(starColour('BH'), 0xb6c0ce);
assert.equal(worldColour('main'), 0x82d9cf);
assert.equal(worldColour('other'), 0xc6cfff);

// Star glow: it reaches past the surface in proportion to the star, hugs a giant's edge, and
// always shows on screen.
near(glowReach(7, 1), 7 * GLOW_REACH, 'a star glows out past its surface in proportion to its size');
assert.equal(glowReach(orbitRadius(6), 1), GLOW_MAX_REACH, "a giant's glow hugs its edge");
assert.ok(GLOW_MAX_REACH < ORBIT_STEP, "a giant's glow stays within the gap to the next orbit");
near(glowReach(7, .02) * .02, GLOW_MIN_PIXELS, 'zoomed out, a glow still shows on screen');
assert.ok(glowStrength('O') > glowStrength('G') && glowStrength('G') > glowStrength('M'), 'hotter stars glow brighter');
assert.ok(glowStrength('BD') > 0 && glowStrength('BD') < glowStrength('M'), 'a brown dwarf glows faintly');
assert.equal(glowStrength('BH'), 0, 'a black hole has no glow');
// The glow gradient: full inside the surface, fading smoothly to nothing at its edge.
near(glowInner(10, 10), .5, "the surface is the glow's inner edge, as a share of its radius");
near(glowInner(10, 6.1), glowInner(10, 6), 'it is rounded so stars can share a texture');
assert.ok(Number.isInteger(Math.round(glowInner(7, 3.3) * GLOW_TEXTURE_STEPS * 1e6) / 1e6), 'to one of its steps');
assert.ok(glowInner(1000, 1) < 1, 'a glow always has some width to fade across');
assert.equal(glowAlpha(.3, .5), 1, 'full inside the surface');
assert.equal(glowAlpha(.5, .5), 1, 'and at it');
near(glowAlpha(.75, .5), .25, 'fading with the square of the distance from the surface');
assert.equal(glowAlpha(1, .5), 0, 'to nothing at its edge');
const samples = Array.from({ length: 101 }, (_, index) => glowAlpha(.5 + index / 200, .5));
assert.ok(samples.every((alpha, index) => index === 0 || alpha <= samples[index - 1]), 'it only fades outwards');
assert.ok(samples.every((alpha, index) => index === 0 || samples[index - 1] - alpha < .025), 'smoothly, with no steps');
assert.equal(coreAlpha(0), 1, "a star's core is whitest at its centre");
assert.equal(coreAlpha(1), 0, 'and not white at its edge');
assert.ok(coreAlpha(.5) < coreAlpha(.25), 'fading outwards');
assert.ok(GLOW_PEAK <= 1 && STAR_CORE_PEAK <= 1 && STAR_CORE < 1, 'the peaks are alphas and the core is inside the disc');


// Focusing on a world from the Stars and Orbits table: the zoom, and where it sits in the view.
assert.equal(focusZoom(satellite, placed.worlds, 800), FOCUS_ZOOM, 'a satellite is shown at the focus zoom');
const lone = { id: 'w:X', x: 100, y: 0, style: 'other', isSatellite: false };
assert.equal(focusZoom(lone, [lone], 800), FOCUS_ZOOM, 'and so is a world with no satellites');
const reach = Math.max(...placed.worlds.filter(other => other.parentId === world.id && other.isSatellite)
    .map(other => Math.hypot(other.orbitCentre.x - world.x, other.orbitCentre.y - world.y) + other.orbitRadius));
near(focusZoom(world, placed.worlds, 800), Math.min(FOCUS_ZOOM, 800 * FOCUS_FILL / reach), "a world's satellites fill their share of the view");
const farMoon = { id: 'w:XA', parentId: 'w:X', isSatellite: true, orbitCentre: { x: 100, y: 0 }, orbitRadius: 50, x: 150, y: 0 };
near(focusZoom(lone, [lone, farMoon], 800), 800 * FOCUS_FILL / 50, 'zooming out for a far satellite');
const nearMoon = { ...farMoon, orbitRadius: .01 };
assert.equal(focusZoom(lone, [lone, nearMoon], 800), FOCUS_ZOOM, 'but never closer than the focus zoom');
near(focusZoom(belt, placed.worlds, 800), 800 * FOCUS_FILL / belt.orbitRadius, 'a belt fills its share with its ring');
assert.deepEqual(focusTarget(belt), belt.orbitCentre, 'centred on its middle');
assert.deepEqual(focusTarget(world), { x: world.x, y: world.y }, 'a world is centred on itself');
const centre = focusCentre({ x: 30, y: -12 }, 4, 900);
near(450 + (30 - centre.x) * 4, 900 * FOCUS_ACROSS, 'the world sits two-thirds of the way across');
near(centre.y, -12, 'and halfway down');
near(FOCUS_ACROSS, 2 / 3, 'clear of the table on the left');

// Rings: from just outside the body to satellite orbit 1, 2 or 3, never inside the body as drawn.
assert.equal(ringExtent(5, 0), null, 'no rings, nothing drawn');
assert.equal(ringExtent(0, 2), null, 'nor round a body not drawn');
assert.deepEqual(ringExtent(.1, 1), { inner: .1 * RING_INNER, outer: satelliteRadius(1) }, 'one ring reaches satellite orbit 1');
near(ringExtent(.1, 3).outer, satelliteRadius(3), 'three reach satellite orbit 3');
assert.equal(ringExtent(.1, 6).outer, ringExtent(.1, 3).outer, 'more than three are drawn as three');
near(ringExtent(5, 2).outer, 5 * RING_REACH[1], 'but always at least a little past a body drawn larger than its orbits');
assert.ok(ringExtent(.1, 1).outer < ringExtent(.1, 2).outer && ringExtent(.1, 2).outer < ringExtent(.1, 3).outer, 'more rings reach further');
const tilt30 = Math.PI / 6;
const back = ringArc(10, 20, 2, 4, tilt30, false, 8), front = ringArc(10, 20, 2, 4, tilt30, true, 8);
const ys = points => points.filter((_, index) => index % 2 === 1);
assert.ok(ys(back).every(y => y <= 20 + 1e-9), 'the far half of a ring is above its body, behind it');
assert.ok(ys(front).every(y => y >= 20 - 1e-9), 'the near half below, in front of it');
near(Math.max(...ys(front)) - 20, 4 * Math.sin(tilt30), 'flattened by the tilt', 1e-9);
near(Math.max(...back.filter((_, index) => index % 2 === 0)) - 10, 4, 'and as wide as its outer radius');
assert.equal(back.length, 2 * 2 * 9, 'an outer and an inner edge, each a point a step');
for (let seed = 1; seed < 50; seed++) {
    const bands = ringBands(seededRandom(seed));
    assert.ok(bands.length >= 1 && bands.every(band => band.from >= 0 && band.to <= 1 && band.to > band.from && band.alpha > 0 && band.alpha < 1),
        'a ring has bands across it, each faint');
    assert.ok(bands.every((band, index) => index === 0 || band.from >= bands[index - 1].to), 'in order outwards, not overlapping');
}
assert.deepEqual(ringBands(seededRandom(7)), ringBands(seededRandom(7)), 'the same world always has the same bands');

// Picking a body with a click: the one whose edge is nearest, within a few pixels; never a belt.
const big = { id: 'w:Big', x: 0, y: 0, drawn: 10, style: 'other' };
const moon = { id: 'w:BigA', x: 14, y: 0, drawn: 2, style: 'other', isSatellite: true };
const ring = { id: 'w:Belt', x: 0, y: 0, drawn: 50, style: 'belt', orbitRadius: 50 };
const unseen = { id: 'w:Unseen', x: 100, y: 100, style: 'other' };
assert.equal(bodyAt([big, moon, ring], { x: 3, y: 4 }, 1)?.id, 'w:Big', 'a click on a globe picks it');
assert.equal(bodyAt([big, moon, ring], { x: 14.5, y: 0 }, 1)?.id, 'w:BigA', 'a click on a small moon beside it picks the moon');
assert.equal(bodyAt([big], { x: 10 + PICK_PIXELS - .5, y: 0 }, 1)?.id, 'w:Big', 'a click just off its edge still picks it');
assert.equal(bodyAt([big], { x: 10 + PICK_PIXELS + .5, y: 0 }, 1), null, 'but not further away');
assert.equal(bodyAt([big], { x: 10 + PICK_PIXELS / 4 + .1, y: 0 }, 4), null, 'the slack is in screen pixels, so smaller in map units zoomed in');
assert.equal(bodyAt([ring], { x: 50, y: 0 }, 1), null, 'a belt is never picked');
assert.equal(bodyAt([unseen], { x: 100, y: 100 }, 1), null, 'nor a body not yet drawn');
assert.equal(bodyAt([], { x: 0, y: 0 }, 1), null, 'empty space picks nothing');

// Day and night: each body is lit from its own star (a binary from their centre of mass) and a satellite
// from its world's. Light runs in the orbital plane, but globes are seen tilted towards the viewer.
assert.ok(near2(world.light, placed.groups[0]), "a world is lit from its group's centre");
assert.ok(near2(satellite.light, world.light), "a satellite is lit from its world's star");
assert.ok(near2(twin.light, host.light), "a double planet's twin shares its world's light");
assert.ok(near2(giant.light, placed.groups[1]), "another group's world is lit by that group's stars");
const tilt = Math.PI / 6;
const lightNear = (actual, expected, message) => actual.forEach((value, index) => near(value, expected[index], message));
lightNear(lightDirection({ x: 0, y: 0 }, { x: 50, y: 0 }, tilt), [1, 0, 0], 'a star to the right lights the right half');
lightNear(lightDirection({ x: 0, y: 50 }, { x: 0, y: 0 }, tilt), [0, Math.sin(tilt), -Math.cos(tilt)],
    'a body below its star on screen is between it and the viewer, lit from behind and above: mostly its night side');
lightNear(lightDirection({ x: 0, y: -50 }, { x: 0, y: 0 }, tilt), [0, -Math.sin(tilt), Math.cos(tilt)],
    'a body above its star shows its day side');
assert.deepEqual(lightDirection({ x: 0, y: 0 }, null, tilt), [0, 0, 1], 'a body with no star is lit from the front');
assert.deepEqual(lightDirection({ x: 3, y: 4 }, { x: 3, y: 4 }, tilt), [0, 0, 1], 'and so is one at its star');
near(Math.hypot(...lightDirection({ x: 0, y: 0 }, { x: 30, y: -40 }, tilt)), 1, 'the direction is a unit vector');

// Climate: each world's orbit against its group's habitable zone; a satellite's is its world's.
const climateModel = { groups: [{ id: 'g:A', stars: [{ id: 's:A', colour: 'G' }], habitableZone: 3 }, { id: 'g:B', orbit: 12, stars: [{ id: 's:B', colour: 'M' }] }],
    worlds: [{ id: 'w:A1', parentId: 'g:A', orbit: 1 }, { id: 'w:A1A', parentId: 'w:A1', isSatellite: true, orbit: 5 },
        { id: 'w:A5', parentId: 'g:A', orbit: 5 }, { id: 'w:B1', parentId: 'g:B', orbit: 1 }] };
const climates = new Map(layout(climateModel, 0).worlds.map(world => [world.id, world.hzOffset]));
assert.equal(climates.get('w:A1'), -2, 'a world two orbits inside the zone is at HZ-2');
assert.equal(climates.get('w:A1A'), -2, 'its satellite shares its climate');
assert.equal(climates.get('w:A5'), 2, 'a world two orbits outside is at HZ+2');
assert.equal(climates.get('w:B1'), null, "a star with no known zone gives its worlds none");

// A populated world's crescent: outside its edge, swelling in the middle and tapering at its ends.
const crescent = crescentPoints(0, 0, 10, 2, 3);
const distances = [];
for (let index = 0; index < crescent.length; index += 2) distances.push(Math.hypot(crescent[index], crescent[index + 1]));
assert.ok(distances.every(distance => distance >= 12 - 1e-9), 'a crescent stays outside the body, beyond its gap');
near(Math.max(...distances), 15, 'it is its width at its middle');
near(distances[0], 12, 'and tapers to a point at its ends');
const middle = crescent.slice(24, 26);
near(middle[0], middle[1], 'by default it is centred at the top left of the body', 1e-9);
assert.ok(middle[0] < 0 && middle[1] < 0, 'left, and up, as screen y grows downwards');
const below = crescentPoints(0, 0, 10, 2, 3, 270).slice(24, 26);
assert.ok(Math.abs(below[0]) < 1e-9 && below[1] > 0, 'it can be centred anywhere round the body');
const layers = crescentLayers(2, 3, .9);
assert.equal(layers.length, CRESCENT_LAYERS + 1, 'a soft crescent is a core and its fainter layers');
assert.deepEqual(layers.at(-1), { gap: 2, width: 3, span: 150, alpha: CRESCENT_CORE_ALPHA }, 'the core, drawn last, is the crescent itself');
assert.ok(layers.slice(0, -1).every(layer => layer.alpha < CRESCENT_CORE_ALPHA), 'its layers are fainter');
near(layers[0].width - 3, .9, 'the outermost reaches a feather wider');
near(2 - layers[0].gap, .45, 'half of it on the inside');
assert.ok(layers.every((layer, index) => index === 0 || layer.width < layers[index - 1].width && layer.span < layers[index - 1].span),
    'each layer inside the last, tips and all');
assert.ok(crescentLayers(.1, 3, 3).every(layer => layer.gap >= 0), 'never reaching into the body');

// Asteroid belts: a band on the belt's orbit with its tile repeated round it, the same size on every belt.
assert.equal(beltRepeats(1), 1, 'a tiny belt still has its tile once');
assert.equal(beltRepeats(orbitRadius(1)), Math.round(2 * Math.PI * orbitRadius(1) / BELT_TILE_LENGTH), 'a belt has its tile once for each tile length');
assert.ok(beltRepeats(orbitRadius(20)) > 10 * beltRepeats(orbitRadius(1)), 'an outer belt many more times, so its rocks are as dense');
assert.ok(ringSegments(orbitRadius(20)) > ringSegments(orbitRadius(1)), 'and it is smoother');
const band = ringMesh(100, 10, 4, 8);
assert.equal(band.vertices.length, 9 * 4, 'a ring has an inner and outer point at each step, the first repeated at the end');
assert.equal(band.indices.length, 8 * 6, 'two triangles for each segment');
assert.deepEqual([...band.vertices.slice(0, 4)], [95, -0, 105, -0], 'it starts at the right, inner then outer');
near(band.vertices[2 * 4 + 1], -95, 'a quarter of the way round it is above the centre', 1e-4);
assert.deepEqual([...band.uvs.slice(0, 4)], [0, 0, 0, 1], 'v goes from the inside to the outside');
assert.equal(band.uvs.at(-2), 4, 'u goes round it once for each repeat');
assert.ok(band.indices.every(index => index < 18), 'every triangle uses the ring\'s points');
const worldlet = bodyPixels({ isBeltMainWorld: true, style: 'main', isSatellite: false, size: 0 });
assert.equal(focusZoom({ isBeltMainWorld: true, style: 'main', id: 'w:C' }, [], 800), FOCUS_BELT_WORLD_ZOOM, 'and focused on closer out than another world');
assert.deepEqual(worldlet, bodyPixels({ isSatellite: true, size: 0, style: 'other' }), "a belt main world's worldlet is as small as the smallest moons");

console.log('Orrery: dates, orbits, rotation and locks, scales, layout, rings, belts, picking, focus, glow, light, climate, crescents and colours passed.');
