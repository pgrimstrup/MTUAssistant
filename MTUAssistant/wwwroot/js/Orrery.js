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
// How large bodies are drawn on screen, in pixels: they grow as the view zooms in, up to the
// largest, so that close orbits stay readable, and never shrink below the smallest.
export const WORLD_PIXELS = { min: 2, max: 28 };
export const GIANT_PIXELS = { min: 2.5, max: 36 };
export const SATELLITE_PIXELS = { min: 1.5, max: 16 };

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
 * How large a star is drawn at a scale. A star large enough to engulf orbits fills them: it is
 * drawn out to the orbit at its surface, so its precluded orbits are inside it.
 */
export function starDrawRadius(star, scale = 1) {
    const base = starRadius(star.colour);
    return star.surfaceOrbit !== null && star.surfaceOrbit !== undefined
        ? Math.max(base, orbitRadius(star.surfaceOrbit, scale))
        : base;
}

/** How large a world or satellite is drawn at the base zoom, from its kind and Size. */
export function worldRadius(world) {
    if (world.style === "giant") return world.isSatellite ? 3 : 5;
    const size = world.size ?? 6;
    return world.isSatellite ? 1 + Math.min(size, 15) * .12 : 1.5 + Math.min(size, 15) * .2;
}

/** The screen sizes, in pixels, a world or satellite is drawn between. */
export function bodyPixels(world) {
    if (world.isSatellite) return SATELLITE_PIXELS;
    return world.style === "giant" ? GIANT_PIXELS : WORLD_PIXELS;
}

/**
 * How large a body is drawn at a zoom, in map units: its base radius on screen, held between its
 * smallest and largest sizes in pixels, and no larger than fit (in map units) when it is one of
 * a double planet and there is room on screen for both.
 */
export function bodyRadius(radius, zoom, pixels, fit = null) {
    let onScreen = Math.min(pixels.max, Math.max(pixels.min, radius * zoom));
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
 * group's scale. It reaches the centre when HZ−1 is before orbit 0. Null with no habitable zone.
 */
export function habitableBand(group) {
    const zone = group.habitableZone;
    if (zone === null || zone === undefined) return null;
    const scale = group.scale ?? 1;
    return { inner: zone >= 1 ? orbitRadius(zone - 1, scale) : 0, outer: orbitRadius(zone + 1, scale) };
}

/**
 * How a group's stars are drawn: their offsets from the group's centre and their radii. A single
 * star is drawn at its own size, which for a large star is out to its surface. A pair is centred
 * on its centre of mass, and shrunk when needed to fit inside the group's first orbit: orbit 0,
 * or the orbit after its preclusion zone (precluded, which for a binary giant pair reaches
 * past its surface by house rule), or failing that after its largest star's surface.
 */
export function starPlacement(stars, scale = 1, precluded = null) {
    const radii = stars.map(star => starDrawRadius(star, scale));
    if (stars.length < 2) return { offsets: radii.map(() => 0), radii };
    const surfaces = stars.map(star => star.surfaceOrbit).filter(orbit => orbit !== null && orbit !== undefined);
    const first = precluded !== null && precluded !== undefined ? precluded + 1
        : surfaces.length ? Math.max(...surfaces) + 1 : 0;
    return pairPlacement(radii, PAIR_FILL * orbitRadius(first, scale));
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
    for (const group of model.groups ?? []) {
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
            // The double planet's satellite, opposite its world on the orbit they share.
            worlds.push({ ...world, ...along(pair.centre, pair.radius, pair.angle), radius, fit: PAIR_FILL * pair.radius,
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
    }
    return { groups, stars, worlds };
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
