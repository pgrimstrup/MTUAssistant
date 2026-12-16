import assert from 'node:assert/strict';
import { TEXTURE_WIDTH, TEXTURE_HEIGHT, CLOUD_COLOURS, ehex, parseUwp, isPopulated, climate, cloudStyle, rimStyle, worldSeed, cityLights,
    seededRandom, surfaceStyle, makeNoise, surfacePixels, GAS_VARIETY_ROLLS, ICE_VARIETY_ROLLS, starStyle,
    BELT_TILE_ROCKS, beltTileRocks, beltPixels } from '../../wwwroot/js/OrreryTextures.js';

// UWPs, eHex and population.
assert.equal(ehex('A'), 10);
assert.equal(ehex('J'), 18, 'eHex skips I');
assert.equal(ehex('?'), null);
assert.deepEqual(parseUwp('A788899-C'), { starport: 'A', size: 7, atmosphere: 8, hydrographics: 8, population: 8, government: 9, law: 9 });
assert.equal(parseUwp(null), null, 'a gas giant has no UWP');
assert.ok(isPopulated({ uwp: 'A788899-C' }), 'a world with a Population is populated');
assert.ok(!isPopulated({ uwp: 'YS00000-0' }), 'Population 0 is not');
assert.ok(!isPopulated({ uwp: null }), 'nor is a world with no UWP');

// Climate from the orbit against the habitable zone.
assert.deepEqual([-3, -2, -1, 0, 1, 2, 5].map(climate), ['hot', 'hot', 'warm', 'temperate', 'cold', 'frozen', 'frozen']);
assert.equal(climate(null), 'temperate', 'temperate when the zone is not known');

// Clouds and the glow at the edge by Atmosphere.
assert.equal(cloudStyle(0), null, 'vacuum has no clouds');
assert.equal(cloudStyle(1), null, 'nor has a trace atmosphere');
assert.equal(cloudStyle(6).colour, CLOUD_COLOURS.white, 'breathable air has white clouds');
assert.equal(cloudStyle(7).colour, CLOUD_COLOURS.brown, 'tainted air brownish');
assert.equal(cloudStyle(10).colour, CLOUD_COLOURS.green, 'exotic greenish');
assert.equal(cloudStyle(13).colour, CLOUD_COLOURS.grey, 'dense high grey');
assert.equal(cloudStyle(14).colour, CLOUD_COLOURS.blue, 'thin low bluish');
assert.ok(cloudStyle(8).cover > cloudStyle(6).cover && cloudStyle(6).cover > cloudStyle(3).cover, 'denser air is cloudier');
assert.equal(rimStyle(0), null, 'no air, no glow at the edge');
assert.notEqual(rimStyle(6).colour, CLOUD_COLOURS.white, 'breathable air glows sky blue');
assert.equal(rimStyle(10).colour, CLOUD_COLOURS.green, 'other air glows in its clouds\' colour');
assert.ok(rimStyle(8).strength > rimStyle(3).strength, 'denser air glows more');

// Seeds.
const world = { id: 'w:A3', startDegrees: 12.5, rotationStartDegrees: 200.25 };
assert.equal(worldSeed(world), worldSeed({ ...world }), 'a world always has the same seed');
assert.notEqual(worldSeed(world), worldSeed({ ...world, startDegrees: 99 }), 'the same name in another system differs');
const random = seededRandom(42), again = seededRandom(42);
const draws = Array.from({ length: 5 }, random);
assert.deepEqual(draws, Array.from({ length: 5 }, again), 'the generator repeats');
assert.ok(draws.every(value => value >= 0 && value < 1), 'from 0 up to 1');

// Surface kinds.
const style = (kind, uwp, offset = 0, extra = {}) => surfaceStyle({ ...world, kind, uwp, style: 'other', ...extra }, offset);
assert.equal(surfaceStyle({ ...world, kind: 'LargeGasGiant', style: 'giant', uwp: null }).kind, 'gas', 'a gas giant is banded');
const iceGiant = surfaceStyle({ ...world, kind: 'IceGiant', style: 'giant', uwp: null });
assert.ok(iceGiant.palette[0][2] > iceGiant.palette[0][0], 'an ice giant is blue');
assert.equal(style('Inferno', 'YAB0000-0').kind, 'inferno');
assert.equal(style('RadWorld', 'H540000-0').kind, 'rad');
assert.equal(style('IceWorld', 'G5A6000-0', 3).kind, 'ice');
assert.equal(style('MainWorld', 'A788899-C', 0, { style: 'main' }).kind, 'terran', 'air and water in the zone is seas and land');
near(style('MainWorld', 'A788899-C', 0).water, .8, 'its seas cover its Hydrographics');
assert.equal(style('Hospitable', 'F76A000-0').water, 1, 'Hydrographics A is a water world');
assert.equal(style('MainWorld', 'X766000-0', 3).kind, 'ice', 'beyond HZ+1 its water is frozen over');
assert.equal(style('InnerWorld', 'H560000-0', -2).kind, 'desert', 'no water under air is desert');
const vacuum = style('Worldlet', 'Y200000-0', 1);
assert.equal(vacuum.kind, 'rocky', 'no water and no air is bare rock');
assert.ok(vacuum.craters, 'cratered');
assert.equal(vacuum.clouds, null, 'with no clouds');
const iceCapped = style('BigWorld', 'Y904000-0', 1);
assert.equal(iceCapped.kind, 'rocky', 'water with no air is rock');
assert.equal(iceCapped.iceCaps, .4, 'with its water as ice caps');
assert.equal(style('MainWorld', 'A786000-0', -2).iceCaps, 0, 'a hot world has no ice caps');
assert.ok(style('MainWorld', 'A786000-0', 1).iceCaps > style('MainWorld', 'A786000-0', 0).iceCaps, 'a cold world has larger ones');
assert.ok(style('StormWorld', 'H8C3000-0').clouds.cover >= .8, 'a Storm World is heavily clouded');
assert.equal(style('MainWorld', 'A7A6000-0').clouds.colour, CLOUD_COLOURS.green, 'an exotic atmosphere has greenish clouds');

// Giant varieties: a 2D roll for each gas giant, seeded; 2 bright green, 7 the tans and browns, 12 nearly one colour.
// Ice giants roll on their own table of cool colours.
assert.deepEqual(GAS_VARIETY_ROLLS, [2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12], 'there is a variety for every 2D roll');
const giants = Array.from({ length: 3600 }, (_, index) => surfaceStyle({ ...world, id: `w:G${index}`, kind: 'LargeGasGiant', style: 'giant', uwp: null }));
const rolls = new Map();
for (const giant of giants) rolls.set(giant.variety, (rolls.get(giant.variety) ?? 0) + 1);
assert.deepEqual([...rolls.keys()].sort((a, b) => a - b), GAS_VARIETY_ROLLS, 'every variety turns up');
near(rolls.get(7) / giants.length, 6 / 36, '7 is the most common, one in six', .025);
near(rolls.get(2) / giants.length, 1 / 36, '2 is rare, one in 36', .012);
near(rolls.get(12) / giants.length, 1 / 36, 'and so is 12', .012);
assert.equal(surfaceStyle({ ...world, kind: 'LargeGasGiant', style: 'giant', uwp: null }).variety,
    surfaceStyle({ ...world, kind: 'LargeGasGiant', style: 'giant', uwp: null }).variety, 'the same giant always rolls the same');
const byVariety = roll => giants.find(giant => giant.variety === roll);
assert.ok(byVariety(2).palette.every(([r, g, b]) => g > r + 30 && g > b + 30), 'variety 2 is bright green');
const spread = palette => Math.max(...[0, 1, 2].map(channel => Math.max(...palette.map(colour => colour[channel])) - Math.min(...palette.map(colour => colour[channel]))));
assert.ok(spread(byVariety(12).palette) <= 20, 'variety 12 is banded in colours very close together');
assert.ok(GAS_VARIETY_ROLLS.filter(roll => roll !== 12).every(roll => spread(byVariety(roll).palette) > 40), 'the others are banded in distinct colours');
const tans = new Set(giants.filter(giant => giant.variety === 7).map(giant => JSON.stringify(giant.palette)));
assert.equal(tans.size, 4, 'variety 7 is the four tan and brown palettes');
const iceGiants = Array.from({ length: 3600 }, (_, index) => surfaceStyle({ ...world, id: `w:I${index}`, kind: 'IceGiant', style: 'giant', uwp: null }));
const iceRolls = new Map();
for (const giant of iceGiants) iceRolls.set(giant.variety, (iceRolls.get(giant.variety) ?? 0) + 1);
assert.deepEqual(ICE_VARIETY_ROLLS, GAS_VARIETY_ROLLS, 'ice giants have a variety for every 2D roll too');
assert.deepEqual([...iceRolls.keys()].sort((a, b) => a - b), ICE_VARIETY_ROLLS, 'every one turns up');
near(iceRolls.get(7) / iceGiants.length, 6 / 36, 'an ice giant rolls 7 one time in six', .025);
const iceByVariety = roll => iceGiants.find(giant => giant.variety === roll);
assert.ok(ICE_VARIETY_ROLLS.every(roll => iceByVariety(roll).palette.every(([r, , b]) => b > r)), 'every ice giant variety is in cool colours');
assert.ok(spread(iceByVariety(12).palette) <= 20, 'ice giant variety 12 is banded in colours very close together');
assert.ok(ICE_VARIETY_ROLLS.filter(roll => roll !== 12).every(roll => spread(iceByVariety(roll).palette) > 40), 'the others in distinct colours');
assert.equal(new Set(iceGiants.filter(giant => giant.variety === 7).map(giant => JSON.stringify(giant.palette))).size, 2, 'ice giant variety 7 is the two blue palettes');
const iceColours = new Set(ICE_VARIETY_ROLLS.map(roll => JSON.stringify(iceByVariety(roll).palette)));
assert.ok(GAS_VARIETY_ROLLS.every(roll => !iceColours.has(JSON.stringify(byVariety(roll).palette))), 'ice giants and gas giants have their own colours');
assert.ok(giants.filter(giant => giant.variety === 7).every(giant => giant.palette[0][0] >= giant.palette[0][2]), 'and variety 7 is never its blues');

// Stars: a surface in the star's own colour, with no sunspots; a brown dwarf banded; no black hole.
const yellow = 0xf6dd93;
assert.equal(starStyle({ id: 's:A', code: 'BH', colour: 'BH' }, 0xb6c0ce), null, 'a black hole has no surface');
const sun = starStyle({ id: 's:A', code: 'G2 V', colour: 'G' }, yellow);
assert.equal(sun.kind, 'star', 'a star has a star surface');
assert.deepEqual(sun.colour, [0xf6, 0xdd, 0x93], 'in its own colour');
assert.ok(sun.star && sun.rim === null && sun.lights === null && sun.clouds === null, 'with no air, clouds or city lights');
assert.deepEqual(starStyle({ id: 's:A', code: 'G2 V', colour: 'G' }, yellow), sun, 'the same star always looks the same');
const mean = values => values.reduce((a, b) => a + b, 0) / values.length;
const dwarf = starStyle({ id: 's:B', code: 'BD', colour: 'BD' }, 0xddb391);
assert.equal(dwarf.kind, 'gas', 'a brown dwarf is banded like a small gas giant');
assert.ok(dwarf.star && dwarf.palette.every(([r, , b]) => r > b), 'in reddish browns');
const sunPixels = surfacePixels(sun, 128, 64);
const reds = []; for (let index = 0; index < sunPixels.pixels.length; index += 4) reds.push(sunPixels.pixels[index]);
assert.ok(mean(reds) > 200, 'a star is bright');
assert.ok(Math.max(...reds) - Math.min(...reds) > 20, 'and mottled');
const cool = surfacePixels(starStyle({ id: 's:M', code: 'M5 V', colour: 'M' }, 0xffa39c), 256, 128);
let darkest = 255; for (let index = 0; index < cool.pixels.length; index += 4) darkest = Math.min(darkest, cool.pixels[index]);
assert.ok(darkest > 180, 'with no dark sunspots, even on a cool star');

// Noise.
const { noise, fbm, ridged } = makeNoise(7);
assert.equal(noise(1.3, 2.7, -4.1), makeNoise(7).noise(1.3, 2.7, -4.1), 'noise repeats with its seed');
const samples = Array.from({ length: 500 }, (_, index) => fbm(index * .37, index * .11, -index * .23));
assert.ok(samples.every(value => value >= 0 && value <= 1), 'fractal noise is from 0 to 1');
assert.ok(Math.max(...samples) - Math.min(...samples) > .3, 'and varies');
assert.ok(ridged(.4, .5, .6) >= 0 && ridged(.4, .5, .6) <= 1, 'ridged noise too');

// Textures.
const textureOf = (kind, uwp, offset = 0, extra = {}) => surfacePixels(style(kind, uwp, offset, extra), 64, 32);
const share = (texture, test) => {
    let hits = 0;
    for (let index = 0; index < texture.pixels.length; index += 4)
        if (test(texture.pixels[index], texture.pixels[index + 1], texture.pixels[index + 2])) hits++;
    return hits / (texture.pixels.length / 4);
};
const blueish = (r, g, b) => b > r + 30 && b > g;
const full = surfacePixels(style('MainWorld', 'A788899-C'));
assert.equal(full.pixels.length, TEXTURE_WIDTH * TEXTURE_HEIGHT * 4, 'a texture is its full size');
assert.deepEqual(surfacePixels(style('MainWorld', 'A788899-C'), 64, 32).pixels, textureOf('MainWorld', 'A788899-C').pixels, 'textures repeat');
assert.ok(Array.from(textureOf('MainWorld', 'A788899-C').pixels).every((value, index) => index % 4 !== 3 || value === 255), 'and are opaque');
const ocean = textureOf('Hospitable', 'F76A000-0');
const dry = textureOf('InnerWorld', 'H560000-0', -2);
assert.ok(share(ocean, blueish) > .5, 'a water world is mostly blue');
assert.ok(share(dry, blueish) < .02, 'a desert has no seas');
const seas = style('MainWorld', 'A565000-0');
const halfSea = surfacePixels({ ...seas, water: .5, clouds: null, iceCaps: 0 }, 64, 32);
near(share(halfSea, blueish), .5, 'seas cover about their share of the world', .12);
const exotic = textureOf('MainWorld', 'A7A6000-0');
assert.ok(share(exotic, (r, g, b) => g > r && g > b) > .2, 'exotic clouds are green');
const giant = surfacePixels(surfaceStyle({ ...world, kind: 'LargeGasGiant', style: 'giant', uwp: null }), 64, 32);
const variance = values => { const mean = values.reduce((a, b) => a + b, 0) / values.length; return values.reduce((a, b) => a + (b - mean) ** 2, 0) / values.length; };
const red = (x, y) => giant.pixels[(y * 64 + x) * 4];
assert.ok(variance(Array.from({ length: 32 }, (_, y) => red(10, y))) > variance(Array.from({ length: 64 }, (_, x) => red(x, 16))),
    'a gas giant varies more across its bands than along them');
// City lights: none below Population 5, sparse at 5, growing with each level to Earth-like at 9, dense beyond.
assert.equal(cityLights(4), null, 'Population 4 has no city lights');
assert.equal(cityLights(null), null, 'nor does a world with no Population');
assert.equal(cityLights(5).level, 'sparse', 'Population 5 has sparse lights');
assert.equal(cityLights(6).level, 'normal', 'Population 6 has more');
assert.equal(cityLights(9).level, 'normal', 'up to 9');
assert.equal(cityLights(10).level, 'dense', 'Population 10 has dense lights');
assert.equal(cityLights(15).level, 'dense', 'and higher');
for (let population = 6; population <= 15; population++) {
    assert.ok(cityLights(population).share >= cityLights(population - 1).share, `Population ${population} lights at least as much land as ${population - 1}`);
    assert.ok(cityLights(population).brightness >= cityLights(population - 1).brightness, 'and is at least as bright');
}
assert.ok(cityLights(9).share > cityLights(5).share && cityLights(12).share > cityLights(9).share, 'more for each band');
assert.ok(cityLights(9).share <= .12, 'an Earth-like Population 9 lights about a tenth of its land');
assert.equal(style('MainWorld', 'A565800-0').lights.level, 'normal', "a world's lights come from its UWP");
assert.equal(surfaceStyle({ ...world, kind: 'LargeGasGiant', style: 'giant', uwp: null }).lights, null, 'a gas giant has none');
const litBy = population => surfacePixels({ ...style('MainWorld', `A565${population}00-0`), clouds: null }, 128, 64);
const [none, sparse, normal, dense] = ['4', '5', '9', 'C'].map(litBy);
assert.equal(none.lights, null, 'a world without lights has no lights texture');
assert.equal(none.lit, 0, 'and nothing lit');
assert.ok(sparse.lit > 0 && sparse.lit < normal.lit && normal.lit < dense.lit, 'more of a world is lit the more people live there');
assert.equal(dense.lights.length, dense.pixels.length, 'the lights texture matches the surface');
assert.ok(Array.from(dense.lights).every((value, index) => index % 4 !== 3 || value === 255), 'and is opaque, black where dark');
let lightAtSea = 0;
for (let index = 0; index < dense.pixels.length; index += 4)
    if (blueish(dense.pixels[index], dense.pixels[index + 1], dense.pixels[index + 2])) lightAtSea = Math.max(lightAtSea, dense.lights[index]);
assert.equal(lightAtSea, 0, 'cities are on land, not at sea');
const waterWorld = surfacePixels(style('Hospitable', 'F76A700-0'), 128, 64);
assert.ok(waterWorld.lit > 0, 'a world all sea has towns on its shallows');
const cloudy = surfacePixels(style('MainWorld', 'A588A00-0'), 128, 64);
const clear = surfacePixels({ ...style('MainWorld', 'A588A00-0'), clouds: null }, 128, 64);
const sum = lights => lights.reduce((total, value, index) => index % 4 === 3 ? total : total + value, 0);
assert.ok(sum(cloudy.lights) < sum(clear.lights), 'clouds dim the lights under them');
assert.deepEqual(litBy('9').lights, normal.lights, 'lights repeat');
const average = full.average;
assert.ok(average >= 0 && average <= 0xffffff, 'the average is a colour');
const start = performance.now();
surfacePixels(style('MainWorld', 'A788899-C'));
assert.ok(performance.now() - start < 1000, 'a full texture is quick to make');

function near(actual, expected, message, tolerance = 1e-6) {
    assert.ok(Math.abs(actual - expected) <= tolerance, `${message}: ${actual} is not ${expected}`);
}

// An asteroid belt's tile: its rocks, thickest in the middle of the band, mostly small, in clumps.
const tile = beltTileRocks(seededRandom(11), 1024, 128);
assert.equal(tile.rocks.length, BELT_TILE_ROCKS, 'a tile has its full count of rocks');
assert.deepEqual(beltTileRocks(seededRandom(11), 1024, 128).rocks, tile.rocks, 'the same seed gives the same tile');
assert.ok(tile.rocks.every(rock => rock.x >= 0 && rock.x < 1024 && rock.y > 0 && rock.y < 128), 'every rock is on the tile');
assert.ok(tile.rocks.filter(rock => Math.abs(rock.y - 64) < 32).length / tile.rocks.length > .7, 'most are in the middle half of the band');
assert.ok(tile.rocks.filter(rock => rock.radius < 1.5).length > tile.rocks.length / 2, 'most are small');
assert.ok(Math.max(...tile.rocks.map(rock => rock.radius)) > 2.5, 'a few larger');
const strips = Array(16).fill(0);
for (const rock of tile.rocks) strips[Math.floor(rock.x / 64)]++;
assert.ok(Math.max(...strips) > Math.min(...strips) * 1.3, 'gathered into clumps along the band');
near(tile.density(0), tile.density(1), 'which join up where the tile meets itself');
const belt = beltPixels(seededRandom(11), 512, 64);
assert.equal(belt.pixels.length, 512 * 64 * 4, 'a tile is RGBA');
const alphaAt = (x, y) => belt.pixels[(y * 512 + x) * 4 + 3];
const rowAlpha = y => { let total = 0; for (let x = 0; x < 512; x++) total += alphaAt(x, y); return total / 512; };
assert.ok(rowAlpha(32) > rowAlpha(2) * 3, 'its middle is far fuller than its edges');
assert.ok(rowAlpha(0) < 40, 'its edges fade out');
assert.ok(belt.pixels.some((value, index) => index % 4 === 3 && value === 255), 'its rocks are solid');

console.log('Orrery textures: UWPs, climate, clouds, seeds, surface kinds, gas giant varieties, stars, belts, noise, textures and city lights passed.');
