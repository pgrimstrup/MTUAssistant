// The Orrery's world surfaces, kept free of PixiJS and the page so they can be tested: what each
// world looks like (from its kind, UWP and climate) and the pixels of its texture. A texture is a
// map of the whole surface, longitude across and latitude down (equirectangular), that the globe
// shader wraps round a sphere. Everything is seeded from the world, so it always looks the same.
// It is a picture, not a simulation: the GM's "good enough".

export const TEXTURE_WIDTH = 256;
export const TEXTURE_HEIGHT = 128;
const EHEX = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ";

/** The value of an eHex digit, or null. */
export function ehex(digit) {
    if (typeof digit !== "string" || digit.length !== 1) return null;
    const value = EHEX.indexOf(digit.toUpperCase());
    return value < 0 ? null : value;
}

/** The digits of a UWP ("A788899-C"), or null when there isn't one. */
export function parseUwp(uwp) {
    if (typeof uwp !== "string" || uwp.length < 7) return null;
    return { starport: uwp[0].toUpperCase(), size: ehex(uwp[1]), atmosphere: ehex(uwp[2]), hydrographics: ehex(uwp[3]),
        population: ehex(uwp[4]), government: ehex(uwp[5]), law: ehex(uwp[6]) };
}

/** True when a world or satellite has people on it: a Population above 0. */
export function isPopulated(world) {
    return (parseUwp(world.uwp)?.population ?? 0) > 0;
}

/**
 * A world's climate from its orbit against its star's habitable zone (orbit − HZ), as the trade
 * classes read it: hot at HZ−2 or nearer, warm at HZ−1, temperate in it, cold at HZ+1 and frozen
 * further out. Temperate when the zone isn't known.
 */
export function climate(hzOffset) {
    if (hzOffset === null || hzOffset === undefined) return "temperate";
    if (hzOffset <= -2) return "hot";
    if (hzOffset === -1) return "warm";
    if (hzOffset === 0) return "temperate";
    return hzOffset === 1 ? "cold" : "frozen";
}

export const CLOUD_COLOURS = {
    white: [244, 246, 250],
    grey: [166, 170, 178],
    brown: [178, 146, 108],
    green: [186, 216, 160],
    yellow: [218, 196, 116],
    orange: [214, 150, 92],
    blue: [178, 206, 242],
    violet: [196, 170, 232],
};

/**
 * A world's clouds by its Atmosphere: their colour and how much of the world they cover, or null
 * for none (vacuum and trace). Breathable air has white clouds, tainted air brownish, exotic
 * greenish, corrosive yellow, insidious orange, dense high grey, thin low bluish and unusual violet.
 */
export function cloudStyle(atmosphere) {
    const { white, grey, brown, green, yellow, orange, blue, violet } = CLOUD_COLOURS;
    switch (atmosphere) {
        case 2: return { colour: brown, cover: .15 };
        case 3: return { colour: white, cover: .15 };
        case 4: return { colour: brown, cover: .3 };
        case 5: return { colour: white, cover: .3 };
        case 6: return { colour: white, cover: .45 };
        case 7: return { colour: brown, cover: .45 };
        case 8: return { colour: white, cover: .6 };
        case 9: return { colour: brown, cover: .6 };
        case 10: return { colour: green, cover: .55 };
        case 11: return { colour: yellow, cover: .75 };
        case 12: return { colour: orange, cover: .75 };
        case 13: return { colour: grey, cover: .7 };
        case 14: return { colour: blue, cover: .25 };
        case 15: return { colour: violet, cover: .5 };
        default: return null;
    }
}

/**
 * The glow at a world's edge, its air seen edge-on: its colour and strength (0 to 1), or null
 * with no air to speak of. Sky blue where the clouds are white, otherwise the clouds' colour.
 */
export function rimStyle(atmosphere) {
    const clouds = cloudStyle(atmosphere);
    if (!clouds) return null;
    const strength = atmosphere <= 3 ? .25 : atmosphere <= 5 ? .4 : atmosphere <= 7 ? .55 : atmosphere <= 9 ? .7 : .6;
    return { colour: clouds.colour === CLOUD_COLOURS.white ? [120, 172, 255] : clouds.colour, strength };
}

/**
 * A world's city lights on its night side by its Population, or null for none: none below 5, sparse
 * at 5, growing with each level to Earth-like at 9 and dense beyond. share is how much of its land
 * is lit and brightness how bright the brightest lights are (0 to 1).
 */
const CITY_SHARES = { 5: .025, 6: .04, 7: .06, 8: .085, 9: .11, 10: .15, 11: .19 };
export function cityLights(population) {
    if (population === null || population === undefined || population < 5) return null;
    const level = population <= 5 ? "sparse" : population <= 9 ? "normal" : "dense";
    return { level, share: CITY_SHARES[population] ?? .23, brightness: Math.min(.85, .45 + (population - 5) * .07) };
}

/** A 32-bit seed for a world: its id and seeded start angles, so the same world in another system differs. */
export function worldSeed(world) {
    const text = `${world.id}|${world.startDegrees}|${world.rotationStartDegrees}`;
    let hash = 0x811c9dc5;
    for (let index = 0; index < text.length; index++) {
        hash ^= text.charCodeAt(index);
        hash = Math.imul(hash, 0x01000193);
    }
    return hash >>> 0;
}

/** A repeatable generator of numbers from 0 up to 1 (mulberry32). */
export function seededRandom(seed) {
    let state = seed >>> 0;
    return () => {
        state = (state + 0x6d2b79f5) >>> 0;
        let value = state;
        value = Math.imul(value ^ (value >>> 15), value | 1);
        value ^= value + Math.imul(value ^ (value >>> 7), value | 61);
        return ((value ^ (value >>> 14)) >>> 0) / 4294967296;
    };
}

const pick = (random, list) => list[Math.floor(random() * list.length) % list.length];

// Surface palettes: [low, high] ground colours, chosen among by the world's seed.
const ROCK = [[[78, 74, 70], [150, 144, 136]], [[92, 74, 58], [170, 146, 118]], [[104, 58, 40], [190, 120, 82]], [[52, 52, 58], [118, 116, 122]]];
const DESERT = [[[150, 110, 70], [222, 186, 130]], [[160, 92, 52], [226, 156, 98]], [[128, 104, 78], [204, 182, 146]]];
const LAND = {
    hot: [[150, 116, 66], [206, 168, 108]],
    warm: [[88, 104, 52], [182, 160, 104]],
    temperate: [[44, 96, 46], [146, 140, 92]],
    cold: [[86, 102, 84], [160, 158, 146]],
};
const ICE = [[[176, 200, 222], [244, 248, 252]], [[160, 184, 200], [232, 238, 240]], [[190, 196, 214], [250, 250, 255]]];
const GAS = [
    [[226, 206, 168], [190, 140, 94], [240, 228, 204], [158, 104, 70]],
    [[214, 182, 138], [236, 216, 180], [176, 122, 86], [204, 160, 112]],
    [[230, 220, 190], [200, 176, 130], [244, 238, 220], [182, 150, 110]],
    [[220, 170, 120], [246, 222, 188], [180, 110, 70], [232, 196, 150]],
];
// Gas giant varieties by a 2D roll, each a palette of [band, band, pale band, dark band] (the pale
// band also colours the rim, the dark band the storm). 7, the most common, is the tans and browns
// of GAS; 2 is bright green and 12 banded in colours very close together.
const GAS_VARIETIES = {
    2: [[[96, 206, 92], [168, 240, 120], [214, 250, 176], [36, 132, 64]]],
    3: [[[176, 64, 48], [214, 120, 88], [236, 182, 150], [112, 34, 30]]],
    4: [[[136, 100, 176], [184, 150, 214], [226, 206, 240], [84, 58, 128]]],
    5: [[[230, 146, 64], [246, 214, 168], [252, 236, 210], [176, 90, 40]]],
    6: [[[222, 196, 132], [238, 220, 164], [248, 238, 204], [184, 152, 92]]],
    7: GAS,
    8: [[[118, 82, 58], [176, 138, 100], [214, 190, 156], [74, 50, 36]]],
    9: [[[138, 146, 160], [184, 190, 200], [228, 232, 238], [92, 100, 116]]],
    10: [[[84, 172, 168], [150, 210, 200], [212, 240, 232], [44, 116, 118]]],
    11: [[[222, 140, 140], [240, 186, 176], [250, 226, 220], [168, 88, 96]]],
    12: [[[212, 198, 170], [206, 192, 164], [218, 204, 176], [200, 186, 158]]],
};
export const GAS_VARIETY_ROLLS = Object.keys(GAS_VARIETIES).map(Number);
const ICE_GIANT = [
    [[120, 190, 214], [160, 214, 230], [96, 160, 196], [190, 228, 238]],
    [[80, 122, 204], [120, 160, 226], [64, 98, 180], [150, 186, 236]],
];
// Ice giant varieties by their own 2D roll, in cool colours, the palette as for a gas giant's.
// 7, the most common, is the blues of ICE_GIANT; 12 is banded in pale cyans very close together.
const ICE_VARIETIES = {
    2: [[[96, 84, 180], [140, 128, 214], [196, 188, 240], [56, 44, 128]]],
    3: [[[60, 170, 150], [120, 206, 186], [190, 238, 224], [28, 112, 100]]],
    4: [[[34, 58, 138], [70, 100, 178], [140, 168, 220], [18, 32, 90]]],
    5: [[[80, 200, 210], [140, 226, 230], [206, 246, 248], [36, 138, 158]]],
    6: [[[110, 150, 220], [154, 186, 236], [214, 228, 250], [60, 96, 176]]],
    7: ICE_GIANT,
    8: [[[104, 124, 230], [146, 162, 242], [204, 212, 252], [62, 76, 184]]],
    9: [[[100, 128, 156], [146, 168, 190], [204, 218, 230], [60, 82, 108]]],
    10: [[[52, 172, 196], [236, 246, 250], [196, 236, 244], [24, 116, 148]]],
    11: [[[150, 140, 210], [186, 178, 230], [228, 224, 248], [100, 90, 164]]],
    12: [[[176, 222, 230], [170, 216, 226], [182, 228, 236], [164, 210, 222]]],
};
export const ICE_VARIETY_ROLLS = Object.keys(ICE_VARIETIES).map(Number);

/**
 * How a world or satellite looks: its kind of surface and its palette, water, ice caps, craters,
 * clouds and the glow at its edge, from its kind, its UWP and its climate (hzOffset, its orbit
 * against its star's habitable zone; a satellite's is its world's).
 *
 * Gas giants are banded in one of 11 varieties of colour by a 2D roll, ice giants in one of 11
 * cool varieties by their own roll. An Inferno, a Rad World and an Ice World look like
 * their kind. Other worlds are read from their UWP: no water is a desert under air or bare cratered
 * rock without; water under air is seas and land coloured by the climate, frozen over beyond HZ+1;
 * water without air is ice caps on rock. A Storm World is heavily clouded.
 */
export function surfaceStyle(world, hzOffset = null) {
    const seed = worldSeed(world);
    const random = seededRandom(seed);
    const uwp = parseUwp(world.uwp);
    const atmosphere = uwp?.atmosphere ?? 0;
    const water = Math.min(10, uwp?.hydrographics ?? 0) / 10;
    const zone = climate(hzOffset);
    const base = { seed, climate: zone, water, atmosphere, clouds: cloudStyle(atmosphere), rim: rimStyle(atmosphere), craters: atmosphere < 2, iceCaps: 0,
        lights: cityLights(uwp?.population) };

    if (world.style === "giant") {
        // A giant's colours come from a 2D roll: a gas giant's from GAS_VARIETIES, an ice giant's
        // from the cool ICE_VARIETIES.
        const ice = world.kind === "IceGiant";
        const variety = 2 + Math.floor(random() * 6) + Math.floor(random() * 6);
        const palette = pick(random, (ice ? ICE_VARIETIES : GAS_VARIETIES)[variety]);
        return { ...base, kind: "gas", variety, palette, bands: 6 + Math.floor(random() * 7), spot: random() < .4,
            water: 0, clouds: null, craters: false, rim: { colour: palette[2], strength: .5 }, lights: null };
    }
    switch (world.kind) {
        case "Inferno":
            return { ...base, kind: "inferno", palette: [[40, 14, 10], [96, 40, 24]], glow: [255, 128, 36], water: 0,
                clouds: { colour: CLOUD_COLOURS.yellow, cover: .55 }, craters: false };
        case "RadWorld":
            return { ...base, kind: "rad", palette: [[46, 48, 30], [110, 112, 64]], glow: [196, 255, 84], water: 0 };
        case "IceWorld":
            return { ...base, kind: "ice", palette: pick(random, ICE), crack: [96, 138, 170], craters: false };
    }
    const storm = world.kind === "StormWorld";
    const clouds = storm ? { colour: base.clouds?.colour ?? CLOUD_COLOURS.grey, cover: Math.max(.8, base.clouds?.cover ?? 0) } : base.clouds;
    if (water === 0)
        return { ...base, kind: atmosphere >= 2 ? "desert" : "rocky", palette: pick(random, atmosphere >= 2 ? DESERT : ROCK), clouds, storm };
    if (atmosphere < 2)
        return { ...base, kind: "rocky", palette: pick(random, ROCK), iceCaps: water, clouds, storm };
    if (zone === "frozen")
        return { ...base, kind: "ice", palette: pick(random, ICE), crack: [96, 138, 170], craters: false, clouds, storm };
    // Ice caps reach further from the poles the colder the world: none when hot.
    const iceCaps = { hot: 0, warm: .03, temperate: .08, cold: .25 }[zone];
    return { ...base, kind: "terran", palette: LAND[zone], ocean: [[18, 44, 96], [44, 102, 160]], iceCaps, clouds, storm };
}

const BROWN_DWARF = [[[120, 64, 50], [150, 86, 62], [176, 112, 82], [86, 42, 36]], [[96, 52, 60], [128, 74, 70], [160, 100, 86], [70, 36, 44]]];

/**
 * How a star looks: its surface in its own colour (colour, 0xRRGGBB, as the Orrery draws its
 * disc) with granulation, mottling and bright patches, or
 * for a brown dwarf dim red-brown bands like a small cool gas giant. Null for a black hole,
 * which is drawn as a plain disc. Seeded from the star, so it always looks the same.
 */
export function starStyle(star, colour) {
    if (star.colour === "BH") return null;
    const seed = worldSeed({ id: star.id, startDegrees: star.code, rotationStartDegrees: "star" });
    const random = seededRandom(seed);
    if (star.colour === "BD")
        return { seed, kind: "gas", palette: pick(random, BROWN_DWARF), bands: 5 + Math.floor(random() * 5), spot: random() < .3,
            water: 0, clouds: null, craters: false, rim: null, lights: null, star: true };
    return { seed, kind: "star", colour: [(colour >> 16) & 255, (colour >> 8) & 255, colour & 255],
        clouds: null, rim: null, lights: null, star: true };
}

/** Value noise in three dimensions, seeded, from 0 to 1, with fractal and ridged sums of octaves. */
export function makeNoise(seed) {
    const random = seededRandom(seed);
    const values = new Float32Array(256);
    for (let index = 0; index < 256; index++) values[index] = random();
    const order = Array.from({ length: 256 }, (_, index) => index);
    for (let index = 255; index > 0; index--) {
        const other = Math.floor(random() * (index + 1));
        [order[index], order[other]] = [order[other], order[index]];
    }
    const perm = new Uint8Array(768);
    for (let index = 0; index < 768; index++) perm[index] = order[index & 255];
    const lattice = (x, y, z) => values[perm[(x & 255) + perm[(y & 255) + perm[z & 255]]]];
    const fade = t => t * t * (3 - 2 * t);
    const lerp = (a, b, t) => a + (b - a) * t;
    function noise(x, y, z) {
        const ix = Math.floor(x), iy = Math.floor(y), iz = Math.floor(z);
        const fx = fade(x - ix), fy = fade(y - iy), fz = fade(z - iz);
        return lerp(
            lerp(lerp(lattice(ix, iy, iz), lattice(ix + 1, iy, iz), fx), lerp(lattice(ix, iy + 1, iz), lattice(ix + 1, iy + 1, iz), fx), fy),
            lerp(lerp(lattice(ix, iy, iz + 1), lattice(ix + 1, iy, iz + 1), fx), lerp(lattice(ix, iy + 1, iz + 1), lattice(ix + 1, iy + 1, iz + 1), fx), fy),
            fz);
    }
    function fbm(x, y, z, octaves = 5) {
        let sum = 0, amplitude = .5, frequency = 1, total = 0;
        for (let octave = 0; octave < octaves; octave++) {
            sum += amplitude * noise(x * frequency, y * frequency, z * frequency);
            total += amplitude;
            amplitude *= .5;
            frequency *= 2.03;
        }
        return sum / total;
    }
    // Sharp crests where the noise crosses its middle: cracks and ridges.
    const ridged = (x, y, z, octaves = 4) => 1 - Math.abs(2 * fbm(x, y, z, octaves) - 1);
    return { noise, fbm, ridged };
}

const mix = (a, b, t) => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t];
const clamp01 = t => t < 0 ? 0 : t > 1 ? 1 : t;
const smooth = (edge0, edge1, x) => { const t = clamp01((x - edge0) / (edge1 - edge0)); return t * t * (3 - 2 * t); };

/** The value below which a share of the values lies. */
function quantile(values, share) {
    if (share <= 0) return -Infinity;
    if (share >= 1) return Infinity;
    const sample = [];
    for (let index = 0; index < values.length; index += 7) sample.push(values[index]);
    sample.sort((a, b) => a - b);
    return sample[Math.min(sample.length - 1, Math.floor(share * sample.length))];
}

/**
 * The pixels of a world's texture (RGBA, width × height, longitude across from 0 and latitude
 * down from the north pole) and their average colour, for drawing it too small to see. Noise is
 * sampled on the sphere itself, so the map joins where it wraps and isn't pinched at the poles.
 * A world with city lights also has the pixels of its lights (RGBA, the same size, black where
 * dark), and lit, the share of its texture they light; otherwise lights is null and lit 0.
 */
export function surfacePixels(style, width = TEXTURE_WIDTH, height = TEXTURE_HEIGHT) {
    const { fbm, ridged } = makeNoise(style.seed);
    const random = seededRandom(style.seed ^ 0x9e3779b9);
    const count = width * height;
    // Where each pixel is on the unit sphere, and its latitude.
    const xs = new Float32Array(count), ys = new Float32Array(count), zs = new Float32Array(count), lats = new Float32Array(count);
    for (let y = 0; y < height; y++) {
        const lat = (.5 - (y + .5) / height) * Math.PI;
        const cosLat = Math.cos(lat), sinLat = Math.sin(lat);
        for (let x = 0; x < width; x++) {
            const lon = (x + .5) / width * 2 * Math.PI;
            const index = y * width + x;
            xs[index] = cosLat * Math.cos(lon);
            ys[index] = sinLat;
            zs[index] = cosLat * Math.sin(lon);
            lats[index] = lat;
        }
    }
    const colours = new Float32Array(count * 3);
    const set = (index, colour) => { colours[index * 3] = colour[0]; colours[index * 3 + 1] = colour[1]; colours[index * 3 + 2] = colour[2]; };
    const get = index => [colours[index * 3], colours[index * 3 + 1], colours[index * 3 + 2]];

    let land = null, cloud = null;
    if (style.kind === "star") paintStar(style, random, fbm, xs, ys, zs, lats, set);
    else if (style.kind === "gas") paintGas(style, random, fbm, xs, ys, zs, lats, set);
    else land = paintSolid(style, random, fbm, ridged, xs, ys, zs, lats, set, get);
    if (style.clouds) cloud = paintClouds(style, fbm, xs, ys, zs, get, set);
    const { lights, lit } = style.lights && land ? paintLights(style.lights, fbm, xs, ys, zs, land, cloud) : { lights: null, lit: 0 };

    const pixels = new Uint8ClampedArray(count * 4);
    let red = 0, green = 0, blue = 0;
    for (let index = 0; index < count; index++) {
        pixels[index * 4] = colours[index * 3];
        pixels[index * 4 + 1] = colours[index * 3 + 1];
        pixels[index * 4 + 2] = colours[index * 3 + 2];
        pixels[index * 4 + 3] = 255;
        red += colours[index * 3];
        green += colours[index * 3 + 1];
        blue += colours[index * 3 + 2];
    }
    return { pixels, width, height, average: (Math.round(red / count) << 16) | (Math.round(green / count) << 8) | Math.round(blue / count), lights, lit };
}

// A star's surface in its colour: fine granulation over larger mottling, and brighter patches.
// (It had sunspots for a while; the GM took them out.)
function paintStar(style, random, fbm, xs, ys, zs, lats, set) {
    const hot = style.colour.map(value => Math.min(255, value + (255 - value) * .55));
    for (let index = 0; index < xs.length; index++) {
        const x = xs[index], y = ys[index], z = zs[index];
        const granules = fbm(x * 40 + 5, y * 40, z * 40 - 3, 2);
        const mottle = fbm(x * 6 - 8, y * 6 + 2, z * 6, 3);
        const patch = smooth(.6, .74, fbm(x * 3 + 30, y * 3, z * 3 + 11, 3));
        const brightness = 1.02 + (granules - .5) * .24 + (mottle - .5) * .16;
        const colour = mix(style.colour, hot, patch * .35);
        set(index, colour.map(value => Math.min(255, value * brightness)));
    }
}

// Bands across the latitudes, wavy and streaked, in the palette's colours, with a chance of a great spot.
function paintGas(style, random, fbm, xs, ys, zs, lats, set) {
    const { palette, bands } = style;
    const bandColours = Array.from({ length: bands * 2 + 2 }, () => pick(random, palette));
    // The spot is an oval storm, wider than tall, in a darker, warmer shade of the palette (on a
    // cool palette, such as an ice giant's blues, a deeper shade of it), with paler swirls round its middle.
    const spotLat = (random() - .5) * .9, spotLon = random() * 2 * Math.PI;
    const spotWidth = .22 + random() * .18, spotHeight = spotWidth * .5;
    const dark = palette[3];
    const spotColour = dark[2] > dark[0] ? mix(dark, [20, 30, 70], .45) : mix(dark, [190, 84, 56], .45);
    for (let index = 0; index < xs.length; index++) {
        const x = xs[index], y = ys[index], z = zs[index];
        const turbulence = (fbm(x * 3 + 7, y * 9, z * 3, 4) - .5) * 1.6;
        const t = (lats[index] / Math.PI + .5) * bands + turbulence;
        const band = Math.floor(t);
        const through = t - band;
        const from = bandColours[((band % bandColours.length) + bandColours.length) % bandColours.length];
        const to = bandColours[(((band + 1) % bandColours.length) + bandColours.length) % bandColours.length];
        let colour = mix(from, to, smooth(.7, 1, through));
        const streak = .9 + .2 * fbm(x * 2 + 3, y * 40, z * 2, 3);
        colour = [colour[0] * streak, colour[1] * streak, colour[2] * streak];
        if (style.spot) {
            const lat = lats[index];
            let dLon = Math.atan2(z, x) - spotLon;
            dLon -= Math.round(dLon / (2 * Math.PI)) * 2 * Math.PI;
            const across = dLon * Math.cos(lat) / spotWidth, down = (lat - spotLat) / spotHeight;
            const distance = Math.sqrt(across * across + down * down) + (fbm(x * 10, y * 10, z * 10, 2) - .5) * .25;
            if (distance < 1.1) {
                const inside = 1 - smooth(.75, 1.1, distance);
                const swirl = .5 + .5 * Math.sin(distance * 14 + Math.atan2(down, across) * 2);
                colour = mix(colour, mix(spotColour, palette[2], swirl * .35 * (1 - distance)), inside * .9);
            }
        }
        set(index, colour);
    }
}

// Ground from fractal heights in the palette, then by kind: seas, ice, cracks, glowing patches,
// craters and ice caps. Returns where people can build: 1 on land, 0 at sea; on a world with less
// than a tenth of it land, the shallowest seas too, for islands and floating towns.
function paintSolid(style, random, fbm, ridged, xs, ys, zs, lats, set, get) {
    const count = xs.length;
    const heights = new Float32Array(count);
    for (let index = 0; index < count; index++)
        heights[index] = fbm(xs[index] * 2.2 + 11, ys[index] * 2.2, zs[index] * 2.2 - 5, 6);
    const [low, high] = style.palette;
    const seaLevel = style.kind === "terran" ? quantile(heights, style.water) : -Infinity;
    const land = new Float32Array(count);
    const shore = Math.min(seaLevel, quantile(heights, .9));

    for (let index = 0; index < count; index++) {
        const x = xs[index], y = ys[index], z = zs[index], height = heights[index];
        land[index] = height < shore ? 0 : 1;
        const detail = fbm(x * 9 - 3, y * 9 + 1, z * 9, 3);
        let colour = mix(low, high, clamp01((height - .3) * 2.2 + (detail - .5) * .5));
        switch (style.kind) {
            case "terran": {
                if (height < seaLevel) {
                    const depth = clamp01((seaLevel - height) * 6);
                    colour = mix(style.ocean[1], style.ocean[0], depth);
                } else {
                    const moisture = fbm(x * 3 + 20, y * 3, z * 3 + 4, 4);
                    const rise = clamp01((height - seaLevel) * 4);
                    colour = mix(mix(style.palette[0], style.palette[1], clamp01((.55 - moisture) * 2.5 + rise * .4)), [236, 232, 226], smooth(.75, .95, rise) * .5);
                }
                break;
            }
            case "desert":
                colour = mix(colour, mix(low, high, .8), smooth(.5, .7, fbm(x * 4, y * 14, z * 4, 3)) * .4);
                break;
            case "ice": {
                const crack = ridged(x * 5 + 2, y * 5, z * 5 - 1, 4);
                colour = mix(colour, style.crack, smooth(.9, .98, crack) * .7);
                break;
            }
            case "rad": {
                const patch = fbm(x * 4 - 9, y * 4, z * 4 + 2, 4);
                colour = mix(colour, style.glow, smooth(.6, .72, patch) * .75);
                break;
            }
            case "inferno": {
                const crack = ridged(x * 4 + 5, y * 4, z * 4, 4);
                colour = mix(colour, style.glow, smooth(.88, .97, crack));
                break;
            }
        }
        set(index, colour);
    }

    if (style.craters) {
        const craters = Array.from({ length: 28 }, () => {
            const lat = Math.asin(random() * 2 - 1), lon = random() * 2 * Math.PI;
            return { x: Math.cos(lat) * Math.cos(lon), y: Math.sin(lat), z: Math.cos(lat) * Math.sin(lon), size: .02 + random() ** 3 * .25 };
        });
        for (let index = 0; index < count; index++) {
            let shade = 1;
            for (const crater of craters) {
                const angle = Math.acos(Math.min(1, xs[index] * crater.x + ys[index] * crater.y + zs[index] * crater.z));
                const through = angle / crater.size;
                if (through < .85) shade *= .82 + .1 * through;
                else if (through < 1.15) shade *= 1.12;
            }
            if (shade !== 1) { const colour = get(index); set(index, [colour[0] * shade, colour[1] * shade, colour[2] * shade]); }
        }
    }

    // Ice caps cover their share of the world, both poles together (1 − sin of their edge's latitude).
    if (style.iceCaps > 0) {
        const edge = Math.asin(1 - Math.min(1, style.iceCaps));
        for (let index = 0; index < count; index++) {
            const wobble = (fbm(xs[index] * 6, ys[index] * 6 + 30, zs[index] * 6, 3) - .5) * .25;
            const ice = smooth(edge - .03, edge + .03, Math.abs(lats[index]) + wobble);
            if (ice > 0) set(index, mix(get(index), [238, 244, 250], ice));
        }
    }
    return land;
}

// Clouds over everything, their cover the share of the world they hide, swirled by warped noise
// and stretched along the latitudes by the wind; a Storm World's swirl harder. Returns how thick
// they are over each pixel, from 0 to 0.9.
function paintClouds(style, fbm, xs, ys, zs, get, set) {
    const count = xs.length;
    const warp = style.storm ? 2.6 : 1.4;
    const values = new Float32Array(count);
    for (let index = 0; index < count; index++) {
        const x = xs[index], y = ys[index], z = zs[index];
        const q = fbm(x * 2 + 40, y * 2, z * 2, 3);
        values[index] = fbm(x * 3 + q * warp, y * 7 + q * warp, z * 3 - q * warp, 5);
    }
    // Soft edges, thin wisps and thick cores: the cover is where they start, and they thicken
    // towards their middles, broken up by finer noise.
    const threshold = quantile(values, 1 - style.clouds.cover);
    const thickness = new Float32Array(count);
    for (let index = 0; index < count; index++) {
        const value = values[index];
        if (value < threshold - .04) continue;
        const edge = smooth(threshold - .04, threshold + .1, value);
        const core = smooth(threshold + .02, threshold + .22, value);
        const wisp = .7 + .3 * fbm(xs[index] * 14 + 3, ys[index] * 24, zs[index] * 14, 3);
        const amount = edge * (.4 + .45 * core) * wisp;
        if (amount > 0) {
            thickness[index] = Math.min(.9, amount);
            set(index, mix(get(index), style.clouds.colour, thickness[index]));
        }
    }
    return thickness;
}

// City lights: on land, in clusters where people gather, each a scatter of bright specks with a dim
// haze round it, lighting the share of the land its population calls for, and dimmed under cloud.
// An asteroid belt's tile: BELT_TEXTURE_WIDTH round the belt by BELT_TEXTURE_HEIGHT across it,
// joining itself at its ends. BELT_TILE_ROCKS rocks, thickest in the middle of the band and gathered
// into clumps by a few waves of density along it, mostly tiny with a few larger, each a lumpy disc
// in one of BELT_ROCK_COLOURS, darker at its edge; under them a faint dust in BELT_DUST, thickest in
// the middle and the clumps.
export const BELT_TEXTURE_WIDTH = 4096;
export const BELT_TEXTURE_HEIGHT = 256;
export const BELT_TILE_ROCKS = 3600;
const BELT_ROCK_COLOURS = [[124, 112, 100], [156, 140, 120], [186, 168, 140], [96, 90, 86]];
const BELT_DUST = [200, 178, 146];
const BELT_DUST_ALPHA = .16;

/** The rocks of a belt tile, from a seeded random: { x, y (pixels), radius, colour, lumps }. */
export function beltTileRocks(random, width = BELT_TEXTURE_WIDTH, height = BELT_TEXTURE_HEIGHT, count = BELT_TILE_ROCKS) {
    const waves = Array.from({ length: 3 }, (_, index) => ({ count: 2 + index * 4 + Math.floor(random() * 3), phase: random() * 2 * Math.PI, depth: .2 + random() * .15 }));
    const density = u => waves.reduce((total, wave) => total - wave.depth * (1 + Math.cos(2 * Math.PI * wave.count * u + wave.phase)) / 2, 1);
    const scale = height / 256;
    const rocks = [];
    for (let tries = 0; rocks.length < count && tries < count * 20; tries++) {
        const u = random();
        if (random() > density(u)) continue;
        const across = (random() + random() - 1) * .46;
        const size = random() ** 4;
        rocks.push({
            x: u * width, y: (.5 + across) * height, radius: (1.1 + size * 6) * scale,
            colour: BELT_ROCK_COLOURS[Math.floor(random() * BELT_ROCK_COLOURS.length)],
            lumps: [random() * .3, random() * 2 * Math.PI, random() * .2, random() * 2 * Math.PI],
        });
    }
    return { rocks, density };
}

/** A belt tile's pixels (RGBA, not premultiplied) from a seeded random: { pixels, width, height }. */
export function beltPixels(random, width = BELT_TEXTURE_WIDTH, height = BELT_TEXTURE_HEIGHT) {
    const { rocks, density } = beltTileRocks(random, width, height);
    const pixels = new Uint8ClampedArray(width * height * 4);
    const alpha = new Float32Array(width * height);
    const colour = new Float32Array(width * height * 3);
    const columns = Float32Array.from({ length: width }, (_, x) => density((x + .5) / width));
    for (let y = 0; y < height; y++) {
        const across = (y + .5) / height - .5, profile = Math.exp(-((across / .26) ** 2));
        for (let x = 0; x < width; x++) {
            const index = y * width + x;
            alpha[index] = BELT_DUST_ALPHA * profile * (.4 + .6 * columns[x]);
            colour.set(BELT_DUST, index * 3);
        }
    }
    for (const rock of rocks) {
        const [lump1, phase1, lump2, phase2] = rock.lumps, reach = rock.radius * (1 + lump1 + lump2) + 1;
        for (let y = Math.max(0, Math.floor(rock.y - reach)); y <= Math.min(height - 1, Math.ceil(rock.y + reach)); y++)
            for (let dx = Math.floor(-reach); dx <= Math.ceil(reach); dx++) {
                const px = Math.floor(rock.x) + dx, ox = px + .5 - rock.x, oy = y + .5 - rock.y;
                const distance = Math.hypot(ox, oy), angle = Math.atan2(oy, ox);
                const edge = rock.radius * (1 + lump1 * Math.cos(2 * angle + phase1) + lump2 * Math.cos(3 * angle + phase2));
                const cover = clamp01(edge - distance + .5);
                if (cover <= 0) continue;
                const index = y * width + ((px % width) + width) % width;
                const shade = 1 - .4 * clamp01(distance / edge) ** 2;
                for (let channel = 0; channel < 3; channel++)
                    colour[index * 3 + channel] += (rock.colour[channel] * shade - colour[index * 3 + channel]) * cover;
                alpha[index] += (1 - alpha[index]) * cover;
            }
    }
    for (let index = 0; index < width * height; index++) {
        pixels[index * 4] = colour[index * 3];
        pixels[index * 4 + 1] = colour[index * 3 + 1];
        pixels[index * 4 + 2] = colour[index * 3 + 2];
        pixels[index * 4 + 3] = alpha[index] * 255;
    }
    return { pixels, width, height };
}

const CITY_COLOUR = [255, 196, 122];
function paintLights(city, fbm, xs, ys, zs, land, cloud) {
    const count = xs.length;
    const scores = new Float32Array(count);
    const onLand = [];
    for (let index = 0; index < count; index++) {
        if (!land[index]) { scores[index] = -1; continue; }
        const x = xs[index], y = ys[index], z = zs[index];
        const cluster = fbm(x * 3 + 60, y * 3 - 20, z * 3 + 9, 4);
        const speck = fbm(x * 34 - 7, y * 34 + 50, z * 34, 2);
        scores[index] = cluster * .62 + speck * .38;
        onLand.push(scores[index]);
    }
    const lights = new Uint8ClampedArray(count * 4);
    if (onLand.length === 0) return { lights: null, lit: 0 };
    const threshold = quantile(onLand, 1 - city.share);
    let lit = 0;
    for (let index = 0; index < count; index++) {
        lights[index * 4 + 3] = 255;
        const score = scores[index];
        if (score < threshold - .06) continue;
        const bright = smooth(threshold, threshold + .07, score);
        const haze = smooth(threshold - .06, threshold, score) * .3;
        const amount = Math.max(bright, haze) * city.brightness * (1 - .5 * (cloud?.[index] ?? 0));
        if (bright > .5) lit++;
        lights[index * 4] = CITY_COLOUR[0] * amount;
        lights[index * 4 + 1] = CITY_COLOUR[1] * amount;
        lights[index * 4 + 2] = CITY_COLOUR[2] * amount;
    }
    return { lights, lit: lit / count };
}
