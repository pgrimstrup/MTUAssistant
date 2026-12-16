import assert from 'node:assert/strict';
import { DAYS_PER_YEAR, ORBIT_STEP, SATELLITE_STEP, GROUP_SHARE, PAIR_FILL, PAIR_GAP, WORLD_PIXELS, GIANT_PIXELS, SATELLITE_PIXELS,
    elapsedDays, imperialDate, formatDate, normalise, orbitAngle, rotationAngle, orbitRadius, satelliteRadius, starRadius,
    starDrawRadius, groupScale, pairPlacement, starPlacement, habitableBand, bodyRadius, bodyPixels, layout, starColour, worldColour } from '../../wwwroot/js/Orrery.js';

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
assert.equal(starDrawRadius({ colour: 'M', surfaceOrbit: 5 }), orbitRadius(5), 'a giant is drawn out to the orbit at its surface');
assert.equal(starDrawRadius({ colour: 'M', surfaceOrbit: 5 }, .5), orbitRadius(5, .5), "around another group, at that group's scale");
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
assert.ok(stars.offsets[1] + stars.radii[1] <= PAIR_FILL * orbitRadius(6) + 1e-9, "a giant's pair fits inside the giant's first orbit");
// The habitable zone band, HZ-1 to HZ+1, at the group's scale.
assert.deepEqual(habitableBand({ habitableZone: 3 }), { inner: orbitRadius(2), outer: orbitRadius(4) }, 'HZ-1 to HZ+1');
assert.deepEqual(habitableBand({ habitableZone: 0 }), { inner: 0, outer: orbitRadius(1) }, 'from the centre when HZ-1 is before orbit 0');
assert.deepEqual(habitableBand({ habitableZone: 1 }), { inner: orbitRadius(0), outer: orbitRadius(2) }, 'from orbit 0 when the zone is orbit 1');
assert.deepEqual(habitableBand({ habitableZone: 4, scale: .5 }), { inner: orbitRadius(3, .5), outer: orbitRadius(5, .5) }, "at the group's scale");
assert.equal(habitableBand({ habitableZone: null }), null, 'no zone, no band');
const widened = starPlacement([{ colour: 'M', surfaceOrbit: 5 }, { colour: 'K', surfaceOrbit: 4 }], 1, 7);
assert.ok(widened.offsets[1] + widened.radii[1] <= PAIR_FILL * orbitRadius(8) + 1e-9, 'a pair fits inside the orbit after its preclusion zone, when it has one');
assert.ok(widened.radii[0] > starPlacement([{ colour: 'M', surfaceOrbit: 5 }, { colour: 'K', surfaceOrbit: 4 }]).radii[0], 'so a wider zone shrinks the pair less');
stars = starPlacement([{ colour: 'M', surfaceOrbit: 5 }]);
assert.deepEqual(stars, { offsets: [0], radii: [orbitRadius(5)] }, 'a single giant fills out to its surface, at the centre');

// Body sizes on screen.
assert.equal(bodyRadius(3, 1, WORLD_PIXELS), 3, 'at the base zoom a world is its base size');
assert.equal(bodyRadius(3, 10, WORLD_PIXELS) * 10, WORLD_PIXELS.max, 'zoomed in, a world stops growing on screen');
assert.equal(bodyRadius(3, .1, WORLD_PIXELS) * .1, WORLD_PIXELS.min, 'zoomed out, a world stays visible');
near(bodyRadius(3, 100, WORLD_PIXELS, .02) * 100, 2, 'a double planet is shrunk to keep its two apart, while there is room');
near(bodyRadius(3, 1, WORLD_PIXELS, .02), WORLD_PIXELS.min, 'but never below its smallest size');
assert.equal(bodyPixels({ isSatellite: true }), SATELLITE_PIXELS);
assert.equal(bodyPixels({ style: 'giant' }), GIANT_PIXELS);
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

console.log('Orrery: dates, orbits, rotation and locks, scales, layout and colours passed.');
