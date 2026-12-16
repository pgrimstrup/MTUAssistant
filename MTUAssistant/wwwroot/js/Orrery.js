// The Orrery's arithmetic, kept free of PixiJS so it can be tested: Imperial dates, where each
// body is at a given time, and how the system is laid out on screen. Time is counted in days
// since the epoch, day 1 of year 0 of the Imperial calendar (negative before it).

export const DAYS_PER_YEAR = 365;

// Orbits are spaced evenly by number: orbit n is n × ORBIT_STEP from its star, and orbit 0 is
// half of orbit 1, the GM's choice. The distances in AU would crowd the inner orbits.
export const ORBIT_STEP = 40;
// A satellite's orbit n is n × SATELLITE_STEP from its world, so even orbit 26 (Zee) stays
// within half the gap between two orbits of a star. Zoom in on a world to see them.
export const SATELLITE_STEP = .7;
// The worlds around a star other than the Primary stay within this share of its distance.
export const GROUP_SHARE = .4;
// A pair of stars sits centred on its centre of mass, filling at most this share of the orbit
// around it (orbit 0, or the first orbit outside a large star). A double planet's bodies are
// drawn no larger than this share of their distance from their centre of mass.
export const PAIR_FILL = .9;
// The gap between a pair's stars, before they are shrunk to fit.
export const PAIR_GAP = 2;
// A star whose surface engulfs orbits (a giant) is drawn this share of the way from a star's
// usual size out to its surface, so it doesn't swamp the view. A pair with a giant in it is
// fitted inside GIANT_PAIR_FILL of the orbit around it rather than PAIR_FILL, smaller still.
export const GIANT_SCALE = .7;
export const GIANT_PAIR_FILL = .6;
// How large bodies are drawn on screen, in pixels across their radius: their smallest size up to
// SIZE_ZOOM_START, growing evenly on a log scale to their largest at SIZE_ZOOM_END and beyond, so
// that close orbits stay readable. Gas giants are the largest, half as large again as worlds.
export const SIZE_ZOOM_START = 5;
export const SIZE_ZOOM_END = 50;
export const WORLD_PIXELS = { min: 4, max: 56 };
export const GIANT_PIXELS = { min: 5, max: 84 };
export const SATELLITE_PIXELS = { min: 3, max: 32 };
// Satellites of Size 0, 1 and 2 are smaller than other satellites: these shares of their sizes,
// but never under SMALLEST_PIXELS.
export const SMALL_SATELLITE_SCALE = [.45, .6, .8];
export const SMALLEST_PIXELS = 1.5;

/** Days since the epoch of an Imperial date: day 1 to 365 of a year. */
export function elapsedDays(year, day) {
    return year * DAYS_PER_YEAR + day - 1;
}

/** The Imperial date, day 1 to 365 and year, of a time in days since the epoch. */
export function imperialDate(elapsed) {
    const whole = Math.floor(elapsed);
    const year = Math.floor(whole / DAYS_PER_YEAR);
    return { day: whole - year * DAYS_PER_YEAR + 1, year };
}

/** A date as the app writes it, day-year: "1-1105". */
export function formatDate(elapsed) {
    const { day, year } = imperialDate(elapsed);
    return `${day}-${year}`;
}

/** An angle in degrees, between 0 and 360. */
export function normalise(degrees) {
    const result = degrees % 360;
    return result < 0 ? result + 360 : result;
}

/**
 * Where a body is on its orbit, in degrees anticlockwise, at a time: its start angle at the
 * epoch plus a whole turn every period. Aligned puts every body at 0 at the epoch, for testing.
 * A body with no period stays at its start.
 */
export function orbitAngle(startDegrees, periodDays, elapsed, aligned = false) {
    const start = aligned ? 0 : startDegrees;
    if (!(periodDays > 0)) return normalise(start);
    // The fraction is taken before multiplying, so millions of turns keep their precision.
    const turns = elapsed / periodDays;
    return normalise(start + (turns - Math.floor(turns)) * 360);
}

/**
 * Which way a body's surface marker points, in degrees: its rotation start plus a turn every
 * day. A body locked to its star or its world always faces it, so the marker points back along
 * its orbit (its orbit angle + 180). A world locked to its close binary satellite faces that
 * satellite (the satellite's orbit angle). A body with no day doesn't turn.
 */
export function rotationAngle(world, elapsed, aligned, angles) {
    switch (world.lock) {
        case "Star":
        case "World":
            return normalise(angles.get(world.id) + 180);
        case "Satellite": {
            const partner = angles.get(world.partnerId ?? "");
            if (partner !== undefined) return partner;
            break;
        }
    }
    return orbitAngle(world.rotationStartDegrees, world.dayHours > 0 ? world.dayHours / 24 : null, elapsed, aligned);
}

/** The radius of a star's orbit by number, at a group's scale: orbit 0 is half of orbit 1. */
export function orbitRadius(orbit, scale = 1) {
    return ORBIT_STEP * scale * (orbit > 0 ? orbit : .5);
}

/** The radius of a satellite's orbit by number (1 to 26) around its world. */
export function satelliteRadius(orbit) {
    return SATELLITE_STEP * (orbit > 0 ? orbit : 0);
}

/** How large a star is drawn, before a pair is fitted inside orbit 0. */
export function starRadius(colour) {
    switch (colour) {
        case "BD": case "D": case "NS": case "PSR": case "BH": return 4;
        default: return 7;
    }
}

/**
 * How large a star is drawn at a scale. A star large enough to engulf orbits (a giant) is drawn
 * GIANT_SCALE of the way from its usual size out to the orbit at its surface: still much larger
 * than other stars, and larger the further its surface reaches, but not filling every orbit it
 * engulfs.
 */
export function starDrawRadius(star, scale = 1) {
    const base = starRadius(star.colour);
    return star.surfaceOrbit !== null && star.surfaceOrbit !== undefined
        ? base + Math.max(0, orbitRadius(star.surfaceOrbit, scale) - base) * GIANT_SCALE
        : base;
}

// A star's glow reaches past its surface by this many times its radius, but no further than
// GLOW_MAX_REACH (so a giant's glow hugs its edge instead of flooding the orbits beyond it),
// and never less than GLOW_MIN_PIXELS on screen, so even a dwarf shows when zoomed out.
export const GLOW_REACH = 1.6;
export const GLOW_MAX_REACH = ORBIT_STEP / 2;
export const GLOW_MIN_PIXELS = 8;
// The glow's alpha at the surface, before the star's strength.
export const GLOW_PEAK = .55;
// The glow is a smooth gradient texture. Its inner edge (the star's surface, as a share of the
// glow's radius) is rounded to one of this many steps, so stars share textures.
export const GLOW_TEXTURE_STEPS = 50;
// A glowing star's disc whitens towards its centre, from STAR_CORE of its radius inwards, up to
// STAR_CORE_PEAK white at the centre.
export const STAR_CORE = .85;
export const STAR_CORE_PEAK = .45;

/** How bright a star's glow is, 0 to 1, by its colour key: hot stars brightest, a black hole none. */
export function glowStrength(colour) {
    switch (colour) {
        case "O": case "B": return 1;
        case "A": return .95;
        case "F": case "G": case "D": case "NS": case "PSR": return .9;
        case "K": return .8;
        case "M": return .7;
        case "BD": return .35;
        case "BH": return 0;
        default: return .8;
    }
}

/** How far a star's glow reaches past its surface at a zoom, in map units. */
export function glowReach(radius, zoom) {
    return Math.max(Math.min(radius * GLOW_REACH, GLOW_MAX_REACH), GLOW_MIN_PIXELS / zoom);
}

/**
 * Where a star's surface is in its glow, as a share of the glow's radius (its radius plus its
 * reach), rounded to one of GLOW_TEXTURE_STEPS so that stars can share a glow texture.
 */
export function glowInner(radius, reach) {
    const share = radius / (radius + reach);
    return Math.min(1 - 1 / GLOW_TEXTURE_STEPS, Math.round(share * GLOW_TEXTURE_STEPS) / GLOW_TEXTURE_STEPS);
}

/**
 * How bright a star's glow is, 0 to 1, at a distance from its centre as a share of the glow's
 * radius: full inside the surface (inner), fading with the square of the distance from the
 * surface to nothing at the glow's edge.
 */
export function glowAlpha(distance, inner) {
    if (distance <= inner) return 1;
    if (distance >= 1) return 0;
    return (1 - (distance - inner) / (1 - inner)) ** 2;
}

/**
 * How white a glowing star's disc is at a distance from its centre, 0 to 1, as a share of
 * STAR_CORE of its radius: brightest at the centre, fading to none at that edge.
 */
export function coreAlpha(distance) {
    return distance >= 1 ? 0 : (1 - Math.max(0, distance)) ** 2;
}

/** How large a world or satellite is drawn at the base zoom, from its kind and Size. */
export function worldRadius(world) {
    if (world.style === "giant") return world.isSatellite ? 3 : 5;
    const size = world.size ?? 6;
    return world.isSatellite ? 1 + Math.min(size, 15) * .12 : 1.5 + Math.min(size, 15) * .2;
}

/**
 * How far bodies have grown at a zoom, 0 to 1: 0 up to SIZE_ZOOM_START, then evenly on a log scale
 * to 1 at SIZE_ZOOM_END and beyond.
 */
export function sizeGrowth(zoom) {
    if (!(zoom > SIZE_ZOOM_START)) return 0;
    return Math.min(1, Math.log(zoom / SIZE_ZOOM_START) / Math.log(SIZE_ZOOM_END / SIZE_ZOOM_START));
}

/**
 * The screen sizes, in pixels, a world or satellite is drawn between: by kind, gas giants the
 * largest and satellites the smallest, and a satellite of Size 0, 1 or 2 smaller still. A double
 * planet's twin is sized as its host world (sizeAs), not as a satellite.
 */
export function bodyPixels(world) {
    const body = world.sizeAs ?? world;
    // A belt main world's worldlet is as small as the smallest moons.
    if (body.isBeltMainWorld) return bodyPixels({ isSatellite: true, size: 0 });
    const pixels = body.isSatellite ? SATELLITE_PIXELS : body.style === "giant" ? GIANT_PIXELS : WORLD_PIXELS;
    const scale = body.isSatellite && body.style !== "giant" ? SMALL_SATELLITE_SCALE[body.size] ?? 1 : 1;
    return { min: Math.max(SMALLEST_PIXELS, pixels.min * scale), max: pixels.max * scale };
}

/** The zoom as the view shows it: ×0.42, ×3.6, ×12, ×250. */
export function formatZoom(zoom) {
    if (!(zoom > 0)) return "";
    const digits = zoom < 1 ? 2 : zoom < 10 ? 1 : 0;
    return `×${zoom.toFixed(digits)}`;
}

// Focusing on a world from the Stars and Orbits table: the zoom a world or satellite is shown at
// (its largest size, as bodies stop growing at SIZE_ZOOM_END), the share of the view's height a
// world's satellites or a belt fill, and how far across the view the world sits, clear of the table.
export const FOCUS_ZOOM = 60;
export const FOCUS_FILL = .4;
export const FOCUS_ACROSS = 2 / 3;
// A belt main world's worldlet is shown closer out, among its belt's rocks rather than lost behind them.
export const FOCUS_BELT_WORLD_ZOOM = 24;

// Asteroid belts: a band BELT_WIDTH across on the belt's orbit, drawn with a tile of rocks
// (OrreryTextures.beltPixels) repeated round it. The tile is BELT_TILE_LENGTH long, so its rocks are
// the same size on every belt, from orbit 0 to orbit 20.
export const BELT_WIDTH = ORBIT_STEP * .25;
export const BELT_TILE_LENGTH = BELT_WIDTH * 16;

/** How many times a belt's tile goes round a belt of this radius: a whole number, at least 1. */
export function beltRepeats(radius) {
    return Math.max(1, Math.round(2 * Math.PI * radius / BELT_TILE_LENGTH));
}

/** How many segments make a belt's band smooth: more for a larger belt, which can be seen zoomed in. */
export function ringSegments(radius) {
    return Math.max(96, Math.min(2048, Math.round(radius * 1.5)));
}

/**
 * A band round the origin from radius - width / 2 to radius + width / 2, as a mesh: vertices (x, y
 * pairs, inner then outer at each step, the first step repeated at the end so the tile meets
 * itself), uvs (u round it, 0 to repeats; v 0 inside to 1 outside) and triangle indices. Angles go
 * the way point() does, up the screen from the right.
 */
export function ringMesh(radius, width, repeats, segments = ringSegments(radius)) {
    const vertices = new Float32Array((segments + 1) * 4), uvs = new Float32Array((segments + 1) * 4);
    const indices = new Uint32Array(segments * 6);
    const inner = radius - width / 2, outer = radius + width / 2;
    for (let step = 0; step <= segments; step++) {
        const angle = step / segments * 2 * Math.PI, cos = Math.cos(angle), sin = Math.sin(angle), u = step / segments * repeats;
        vertices.set([inner * cos, -inner * sin, outer * cos, -outer * sin], step * 4);
        uvs.set([u, 0, u, 1], step * 4);
        if (step < segments) {
            const at = step * 2;
            indices.set([at, at + 1, at + 2, at + 1, at + 3, at + 2], step * 6);
        }
    }
    return { vertices, uvs, indices };
}

// Rings: they start a little outside a body as drawn and reach out to satellite orbit 1, 2 or 3
// for 1, 2 or 3 rings (3 for more), but always at least a little further out than the body as
// drawn, which is usually far larger than its true size. Seen from the globes' tilt, in the plane
// of the equator: an ellipse as tall as the sine of the tilt.
export const RING_INNER = 1.2;
export const RING_REACH = [1.6, 1.9, 2.2];

/** How far a body's rings reach, in map units, from its drawn radius: { inner, outer }, or null for none. */
export function ringExtent(drawn, rings) {
    if (!(rings > 0) || !(drawn > 0)) return null;
    const size = Math.min(3, rings);
    return { inner: drawn * RING_INNER, outer: Math.max(drawn * RING_REACH[size - 1], satelliteRadius(size)) };
}

/**
 * The back or front half of a ring band round (x, y), from inner to outer radius, tilted towards
 * the viewer by tilt (radians), as polygon points [x0, y0, x1, y1, ...]: the back half is above
 * the body on screen, behind it, and the front half below, in front of it.
 */
export function ringArc(x, y, inner, outer, tilt, front, steps = 48) {
    const squash = Math.sin(tilt) * (front ? 1 : -1);
    const points = [];
    for (let step = 0; step <= steps; step++) {
        const angle = Math.PI * step / steps;
        points.push(x + outer * Math.cos(angle), y + outer * squash * Math.sin(angle));
    }
    for (let step = steps; step >= 0; step--) {
        const angle = Math.PI * step / steps;
        points.push(x + inner * Math.cos(angle), y + inner * squash * Math.sin(angle));
    }
    return points;
}

/**
 * A ring's bands, from a seeded random (0 up to 1): each { from, to, alpha }, as shares of the
 * way from its inner edge to its outer, in order outwards, with narrow gaps between some of them.
 */
export function ringBands(random) {
    const count = 3 + Math.floor(random() * 4);
    const cuts = Array.from({ length: count - 1 }, () => random()).sort((a, b) => a - b);
    const edges = [0, ...cuts, 1];
    const bands = [];
    for (let index = 0; index < count; index++) {
        const gap = random() < .45 ? .02 + random() * .05 : 0;
        const from = edges[index] + (index > 0 ? gap / 2 : 0), to = edges[index + 1] - (index < count - 1 ? gap / 2 : 0);
        if (to > from) bands.push({ from, to, alpha: .18 + random() * .4 });
    }
    return bands;
}

/** How many pixels round a body a click still picks it, so a small one can be clicked. */
export const PICK_PIXELS = 6;

/**
 * The world or satellite at a point on the map, as last drawn at a zoom (each world's drawn
 * radius), or null: the one whose edge is nearest the point, within PICK_PIXELS of it. Belts
 * aren't picked.
 */
export function bodyAt(worlds, point, zoom) {
    let best = null, bestGap = Infinity;
    for (const world of worlds) {
        if (world.style === "belt" || !(world.drawn > 0)) continue;
        const gap = Math.hypot(world.x - point.x, world.y - point.y) - world.drawn;
        if (gap <= PICK_PIXELS / zoom && gap < bestGap) { best = world; bestGap = gap; }
    }
    return best;
}

/** Where the view centres on a laid-out body: a belt's centre, or the body itself. */
export function focusTarget(world) {
    return world.style === "belt" ? world.orbitCentre : { x: world.x, y: world.y };
}

/**
 * The zoom to focus on a laid-out body in a view this many pixels high: a belt's ring, or a world's
 * satellites, filling FOCUS_FILL of its height (never closer than FOCUS_ZOOM); otherwise FOCUS_ZOOM.
 */
export function focusZoom(world, worlds, height) {
    const fill = Math.max(100, height) * FOCUS_FILL;
    if (world.style === "belt") return world.orbitRadius > 0 ? fill / world.orbitRadius : FOCUS_ZOOM;
    if (world.isBeltMainWorld) return FOCUS_BELT_WORLD_ZOOM;
    if (world.isSatellite) return FOCUS_ZOOM;
    const reach = Math.max(0, ...worlds.filter(other => other.parentId === world.id && other.isSatellite)
        .map(satellite => Math.hypot(satellite.orbitCentre.x - world.x, satellite.orbitCentre.y - world.y) + satellite.orbitRadius));
    return reach > 0 ? Math.min(FOCUS_ZOOM, fill / reach) : FOCUS_ZOOM;
}

/**
 * The centre, in map units, of a view this many pixels wide at a zoom that puts a point
 * FOCUS_ACROSS of the way across it and halfway down.
 */
export function focusCentre(point, zoom, width, across = FOCUS_ACROSS) {
    return { x: point.x - (across - .5) * width / zoom, y: point.y };
}

/**
 * How large a body is drawn at a zoom, in map units: its smallest size in pixels up to
 * SIZE_ZOOM_START, growing evenly on a log scale to its largest at SIZE_ZOOM_END (sizeGrowth), and
 * no larger than fit (in map units) when it is one of a double planet and there is room on screen
 * for both.
 */
export function bodyRadius(zoom, pixels, fit = null) {
    let onScreen = pixels.min * (pixels.max / pixels.min) ** sizeGrowth(zoom);
    if (fit > 0) onScreen = Math.max(Math.min(onScreen, fit * zoom), Math.min(pixels.min, onScreen));
    return onScreen / zoom;
}

/**
 * The scale of a group's worlds. The Primary's are at the full scale. Another group's are
 * shrunk, when needed, so its outermost world stays within GROUP_SHARE of its distance.
 */
export function groupScale(group, worlds) {
    if (!(group.orbit > 0)) return 1;
    const outermost = Math.max(-1, ...worlds
        .filter(world => world.parentId === group.id && !world.isSatellite && world.orbit !== null && world.orbit !== undefined)
        .map(world => world.orbit));
    if (outermost < 0) return 1;
    return Math.min(1, GROUP_SHARE * orbitRadius(group.orbit) / orbitRadius(outermost));
}

/**
 * Places bodies side by side, centred on their centre: their offsets along the line and their
 * radii, all shrunk by the same factor when needed so the row reaches no further than limit
 * from the centre.
 */
export function pairPlacement(radii, limit, gap = PAIR_GAP) {
    const total = radii.reduce((sum, radius) => sum + 2 * radius, 0) + gap * Math.max(0, radii.length - 1);
    const half = total / 2;
    const factor = limit > 0 && half > limit ? limit / half : 1;
    const offsets = [];
    let edge = -half;
    for (const radius of radii) {
        offsets.push((edge + radius) * factor);
        edge += 2 * radius + gap;
    }
    return { offsets, radii: radii.map(radius => radius * factor) };
}

/**
 * The band a group's habitable zone is shaded in, HZ−1 to HZ+1, as inner and outer radii at the
 * group's scale. When HZ−1 is before orbit 0 it reaches in from orbit 0 only halfway to the
 * stars' surface (surface: how far the group's stars reach from its centre as drawn), leaving a
 * gap round them; never inside the surface. Null with no habitable zone.
 */
export function habitableBand(group, surface = 0) {
    const zone = group.habitableZone;
    if (zone === null || zone === undefined) return null;
    const scale = group.scale ?? 1;
    const first = orbitRadius(0, scale);
    return { inner: zone >= 1 ? orbitRadius(zone - 1, scale) : Math.max(surface, (first + surface) / 2), outer: orbitRadius(zone + 1, scale) };
}

/**
 * How a group's stars are drawn: their offsets from the group's centre and their radii. A single
 * star is drawn at its own size (starDrawRadius). A pair is centred on its centre of mass, and
 * shrunk when needed to fit inside a share of the group's first orbit: orbit 0, or the orbit
 * after its preclusion zone (precluded, which for a binary giant pair reaches past its surface by
 * house rule), or failing that after its largest star's surface. The share is PAIR_FILL, or the
 * smaller GIANT_PAIR_FILL when a star of the pair is a giant.
 */
export function starPlacement(stars, scale = 1, precluded = null) {
    const radii = stars.map(star => starDrawRadius(star, scale));
    if (stars.length < 2) return { offsets: radii.map(() => 0), radii };
    const surfaces = stars.map(star => star.surfaceOrbit).filter(orbit => orbit !== null && orbit !== undefined);
    const first = precluded !== null && precluded !== undefined ? precluded + 1
        : surfaces.length ? Math.max(...surfaces) + 1 : 0;
    return pairPlacement(radii, (surfaces.length ? GIANT_PAIR_FILL : PAIR_FILL) * orbitRadius(first, scale));
}

/**
 * The direction of a body's light, as the globe shader sees it: a unit vector (x right, y up, z
 * towards the viewer) from the body towards light, a point on the map. Light travels in the plane
 * of the orbits, which the globes are seen from tilt above, so light from further up the screen
 * comes from behind the globe (lighting its far side) and from further down from in front.
 * Straight at the viewer when there is no light or it is where the body is.
 */
export function lightDirection(body, light, tilt) {
    if (!light) return [0, 0, 1];
    const across = light.x - body.x, up = body.y - light.y; // screen y grows downwards
    const length = Math.hypot(across, up);
    if (!(length > 0)) return [0, 0, 1];
    const sideways = across / length, away = up / length;
    return [sideways, away * Math.sin(tilt), -away * Math.cos(tilt)];
}

function point(centre, radius, degrees) {
    const radians = degrees * Math.PI / 180;
    // Screen y grows downwards, so anticlockwise subtracts.
    return { x: centre.x + radius * Math.cos(radians), y: centre.y - radius * Math.sin(radians) };
}

function along(centre, offset, degrees) {
    return offset >= 0 ? point(centre, offset, degrees) : point(centre, -offset, degrees + 180);
}

/**
 * Where everything is at a time. Returns the groups, stars and worlds with their positions (x,
 * y), base radius, orbit centre and orbit radius, and each world's rotation. The Primary group
 * is at the centre, and every group's orbits circle its centre of mass. A double planet's world
 * and satellite sit opposite each other on their pair orbit (pairOrbit, the satellite orbit
 * nearest half their separation) around their centre of mass, which is on the world's orbit and
 * is what its other satellites orbit; they turn about it with their orbit, and are given fit, the
 * largest radius that keeps them apart.
 */
export function layout(model, elapsed, aligned = false) {
    const groups = [];
    const stars = [];
    const worlds = [];
    const angles = new Map();
    const centres = new Map();
    const scales = new Map();
    const zones = new Map(); // group id → its habitable zone
    const offsets = new Map(); // world id → its orbit less its group's habitable zone
    const lights = new Map(); // world id → the centre of the stars that light it
    for (const group of model.groups ?? []) {
        zones.set(group.id, group.habitableZone ?? null);
        const origin = { x: 0, y: 0 };
        const orbit = group.orbit > 0 ? orbitRadius(group.orbit) : 0;
        const angle = orbitAngle(group.startDegrees, group.periodDays, elapsed, aligned);
        const centre = orbit > 0 ? point(origin, orbit, angle) : origin;
        const scale = groupScale(group, model.worlds ?? []);
        groups.push({ ...group, ...centre, orbitCentre: origin, orbitRadius: orbit, angle, scale });
        centres.set(group.id, centre);
        scales.set(group.id, scale);
        const placement = starPlacement(group.stars, scale, group.precludedOrbit);
        // The stars of a group with more than one each orbit its centre of mass at their offset,
        // turning together with the pair's period (Orrery.PairSeparationAu has the assumption).
        const binary = group.stars.length > 1;
        const pairAngle = binary ? orbitAngle(group.pairStartDegrees ?? 0, group.pairPeriodDays, elapsed, aligned) : 0;
        group.stars.forEach((star, index) => stars.push({ ...star, groupId: group.id,
            ...along(centre, placement.offsets[index], pairAngle), radius: placement.radii[index],
            orbitCentre: centre, orbitRadius: binary ? Math.abs(placement.offsets[index]) : 0, angle: pairAngle }));
    }

    const all = model.worlds ?? [];
    const twins = new Map(); // world id → its double planet satellite
    for (const world of all)
        if (world.isSatellite && world.isDoublePlanet && !twins.has(world.parentId)) twins.set(world.parentId, world);
    const pairs = new Map(); // world id → { centre, angle, radius } of a double planet

    // Worlds come before their satellites, so a satellite's world is always placed first.
    for (const world of all) {
        const parent = centres.get(world.parentId);
        if (!parent) continue;
        const radius = worldRadius(world);
        const angle = orbitAngle(world.startDegrees, world.periodDays, elapsed, aligned);
        angles.set(world.id, angle);
        // Its climate comes from how far its orbit is from the habitable zone; a satellite's is its world's.
        const zone = zones.get(world.parentId);
        // It is lit by its own group's stars, from their centre; a satellite by its world's.
        lights.set(world.id, world.isSatellite ? lights.get(world.parentId) : centres.get(world.parentId));
        offsets.set(world.id, world.isSatellite ? offsets.get(world.parentId) ?? null
            : zone !== null && zone !== undefined && world.orbit !== null && world.orbit !== undefined ? world.orbit - zone : null);
        if (!world.isSatellite) {
            const orbit = orbitRadius(world.orbit, scales.get(world.parentId) ?? 1);
            const centre = world.style === "belt" ? parent : point(parent, orbit, angle);
            centres.set(world.id, centre);
            const twin = twins.get(world.id);
            if (twin) {
                const pairAngle = orbitAngle(twin.startDegrees, twin.periodDays, elapsed, aligned);
                const pairRadius = satelliteRadius(twin.pairOrbit ?? 1);
                pairs.set(world.id, { centre, angle: pairAngle, radius: pairRadius });
                worlds.push({ ...world, ...along(centre, -pairRadius, pairAngle), radius, fit: PAIR_FILL * pairRadius,
                    orbitCentre: parent, orbitRadius: orbit, angle });
            } else {
                worlds.push({ ...world, ...centre, radius, orbitCentre: parent, orbitRadius: orbit, angle });
            }
            continue;
        }
        const pair = pairs.get(world.parentId);
        if (pair && twins.get(world.parentId) === world) {
            // The double planet's satellite, opposite its world on the orbit they share, and as
            // large as it: drawn at its world's size, not a satellite's.
            const host = worlds.find(other => other.id === world.parentId);
            worlds.push({ ...world, ...along(pair.centre, pair.radius, pair.angle), radius: host?.radius ?? radius,
                sizeAs: host ? { isSatellite: false, style: host.style } : undefined, fit: PAIR_FILL * pair.radius,
                orbitCentre: pair.centre, orbitRadius: pair.radius, pairRing: true, angle: pair.angle });
            continue;
        }
        const orbit = satelliteRadius(world.orbit);
        worlds.push({ ...world, ...point(parent, orbit, angle), radius, orbitCentre: parent, orbitRadius: orbit, angle });
    }
    // A world locked to its satellite faces its first satellite, its close binary partner.
    for (const world of worlds) {
        if (world.lock === "Satellite") world.partnerId = worlds.find(other => other.parentId === world.id)?.id;
        world.rotation = rotationAngle(world, elapsed, aligned, angles);
        world.hzOffset = offsets.get(world.id) ?? null;
        world.light = lights.get(world.id) ?? null;
    }
    return { groups, stars, worlds };
}

/**
 * The outline of a crescent hugging a body, as a flat list of points (x0, y0, x1, y1...): an arc
 * gap outside its edge, centred on centreDegrees (anticlockwise from the right; 135, the default, is its top left)
 * and spanning spanDegrees, swelling to width at its middle and tapering to points at its ends.
 */
export function crescentPoints(x, y, radius, gap, width, centreDegrees = 135, spanDegrees = 150, steps = 24) {
    const points = [];
    const start = centreDegrees - spanDegrees / 2;
    const add = (distance, degrees) => { const at = point({ x, y }, distance, degrees); points.push(at.x, at.y); };
    for (let step = 0; step <= steps; step++)
        add(radius + gap + width * Math.sin(Math.PI * step / steps), start + spanDegrees * step / steps);
    for (let step = steps - 1; step > 0; step--) add(radius + gap, start + spanDegrees * step / steps);
    return points;
}

// A crescent is drawn as a solid core and this many fainter layers round it, each a feather
// larger, so its edges fade out; the core and each layer at these alphas.
export const CRESCENT_LAYERS = 3;
export const CRESCENT_CORE_ALPHA = .72;
export const CRESCENT_LAYER_ALPHA = .13;
// Each layer reaches this many degrees further round at each end, so the tips fade too.
export const CRESCENT_TIP_DEGREES = 4;

/**
 * The layers a soft-edged crescent is drawn with, outermost first: each its gap from the body,
 * width, span in degrees and alpha. The core is the crescent itself, a little inside its edges;
 * each layer round it is a feather wider, half of that on each side, and reaches further round.
 */
export function crescentLayers(gap, width, feather, spanDegrees = 150) {
    const step = feather / CRESCENT_LAYERS;
    const layers = [];
    for (let layer = CRESCENT_LAYERS; layer >= 1; layer--)
        layers.push({ gap: Math.max(0, gap - step * layer / 2), width: width + step * layer,
            span: spanDegrees + 2 * CRESCENT_TIP_DEGREES * layer, alpha: CRESCENT_LAYER_ALPHA });
    layers.push({ gap, width, span: spanDegrees, alpha: CRESCENT_CORE_ALPHA });
    return layers;
}

/** The colour of a star, as the Stars and Orbits table colours its row. */
export function starColour(colour) {
    switch (colour) {
        case "O": case "B": return 0x9ac7ff;
        case "A": return 0xe1ecff;
        case "F": case "G": return 0xf6dd93;
        case "K": return 0xffbd89;
        case "M": return 0xffa39c;
        case "BD": return 0xddb391;
        case "D": case "NS": case "PSR": return 0xbdb4ff;
        case "BH": return 0xb6c0ce;
        default: return 0xc6cfff;
    }
}

/** The colour of a world, as the Stars and Orbits table colours its row. */
export function worldColour(style) {
    switch (style) {
        case "main": return 0x82d9cf;
        case "giant": return 0xf6dd93;
        case "belt": return 0xdcbf94;
        default: return 0xc6cfff;
    }
}
