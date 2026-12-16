import { layout, habitableBand, formatDate, starColour, worldColour, orbitRadius, bodyRadius, bodyPixels, glowStrength, glowReach,
    glowInner, glowAlpha, coreAlpha, crescentPoints, crescentLayers, formatZoom, lightDirection, bodyAt, ringExtent, ringArc, ringBands, beltRepeats, ringMesh, BELT_WIDTH, focusTarget, focusZoom, focusCentre, GLOW_PEAK, STAR_CORE, STAR_CORE_PEAK, ORBIT_STEP } from "../../js/Orrery.js";
import { TEXTURE_WIDTH, TEXTURE_HEIGHT, surfaceStyle, starStyle, surfacePixels, isPopulated, worldSeed, seededRandom, beltPixels } from "../../js/OrreryTextures.js";

const BACKGROUND = 0x070b13;
const ORBIT_COLOUR = 0x6881a8;
const HABITABLE_COLOUR = 0x7be38f;
// The main world's colour, for the crescents of populated worlds.
const TEAL = 0x82d9cf;
// Satellite labels appear once they have room on screen.
const SATELLITE_LABEL_ZOOM = 12;
// A satellite's orbit is drawn once it is this many pixels across.
const SATELLITE_ORBIT_MIN_PIXELS = 6;
// A world is drawn as a textured globe once it is this many pixels across its radius; smaller,
// it is a disc in its texture's average colour. Making a texture takes a few milliseconds, so at
// most this many are made each time the view is drawn.
const GLOBE_MIN_PIXELS = 3;
const TEXTURES_PER_DRAW = 2;
// Globes are seen from this far above the plane of their equator, so their north poles lean
// towards the viewer and their spin carries their surface across them.
const GLOBE_TILT = 30 * Math.PI / 180;
// Rings are drawn round a globe (not a disc, which is under the far half), in a pale shade of a
// giant's palette or a dusty grey round other worlds.
const RING_GREY = [196, 190, 180];
// A star large enough on screen is a textured globe in its colour, turning once in this many days
// (for the look of it: the data gives no star's rotation), with its white core fainter over it.
const STAR_TURN_DAYS = 27;
const STAR_TEXTURED_CORE = .5;
// How dark a globe is at its edge: a world a little, a star more (limb darkening). A star's
// texture is twice the size of a world's, for its fine granulation.
const GLOBE_LIMB = .7;
const STAR_LIMB = .45;
// A globe's night side is this bright, so its surface still shows faintly.
const GLOBE_NIGHT = .1;
// A world with air glows faintly round its edge in its air's colour (its rim colour): this share
// of its radius past its edge, at least this many pixels, at this alpha times the air's strength.
const AIR_GLOW_REACH = .18;
const AIR_GLOW_PIXELS = 2;
const AIR_GLOW_ALPHA = .9;
// A populated world's crescent is centred at its top left (degrees anticlockwise from the right),
// this far outside its edge and this wide at its middle, as shares of its radius and at least
// these many pixels.
const CRESCENT_CENTRE = 135;
const CRESCENT_GAP = .2;
const CRESCENT_WIDTH = .28;
const CRESCENT_PIXELS = 1.5;
// Its edges fade over this share of its width, and at least this many pixels.
const CRESCENT_FEATHER = .35;
const CRESCENT_FEATHER_PIXELS = .8;

// A globe is a square from −1 to 1 that the fragment shader turns into a sphere: it finds the
// point on the sphere under each pixel, tips it by the tilt, turns it by the spin, and reads the
// world's texture at its longitude and latitude. It is lit from its star (uLight, the direction
// towards it): its day side full, its night side dimmed to uNight, with a soft terminator between,
// and a world with people on it shows its city lights (uLights, scaled by uCity) on its night side.
// Its edge is darkened, its air glows at the rim (brighter on its day side), and the edge is
// smoothed over about a pixel. PixiJS supplies the matrices and the GLSL version.
const GLOBE_VERTEX = `
in vec2 aPosition;
out vec2 vPosition;
uniform mat3 uProjectionMatrix;
uniform mat3 uWorldTransformMatrix;
uniform mat3 uTransformMatrix;
void main() {
    mat3 mvp = uProjectionMatrix * uWorldTransformMatrix * uTransformMatrix;
    gl_Position = vec4((mvp * vec3(aPosition, 1.0)).xy, 0.0, 1.0);
    vPosition = aPosition;
}`;
const GLOBE_FRAGMENT = `
in vec2 vPosition;
out vec4 finalColor;
uniform sampler2D uTexture;
uniform float uSpin;
uniform float uTilt;
uniform float uEdge;
uniform vec4 uRim;
uniform vec3 uLight;
uniform float uNight;
uniform float uLimb;
uniform sampler2D uLights;
uniform float uCity;
void main() {
    vec2 p = vec2(vPosition.x, -vPosition.y);
    float r2 = dot(p, p);
    if (r2 > 1.0) discard;
    float z = sqrt(1.0 - r2);
    float ct = cos(uTilt);
    float st = sin(uTilt);
    float lat = asin(clamp(p.y * ct + z * st, -1.0, 1.0));
    float lon = atan(p.x, z * ct - p.y * st);
    vec2 uv = vec2(fract(lon / 6.28318531 + 0.5 - uSpin), 0.5 - lat / 3.14159265);
    vec3 colour = texture(uTexture, uv).rgb;
    float facing = dot(vec3(p, z), uLight);
    float day = smoothstep(-0.12, 0.22, facing);
    colour *= mix(uNight, 1.0, day) * mix(uLimb, 1.0, pow(z, 0.6));
    colour += texture(uLights, uv).rgb * uCity * 1.25 * (1.0 - smoothstep(-0.2, 0.1, facing));
    float rim = pow(1.0 - z, 3.0) * uRim.a * mix(0.15, 1.0, smoothstep(-0.35, 0.25, facing));
    colour = mix(colour, uRim.rgb, clamp(rim, 0.0, 1.0));
    float alpha = clamp((1.0 - sqrt(r2)) / uEdge, 0.0, 1.0);
    finalColor = vec4(colour * alpha, alpha);
}`;
// The glow and core gradients are drawn into textures this many pixels across, with this much
// noise (in 8-bit levels, either way) to dither away the bands between levels.
const GLOW_TEXTURE_SIZE = 512;
const CORE_TEXTURE_SIZE = 256;
const DITHER_LEVELS = 1.5;
let scriptsPromise;

/**
 * A white texture whose alpha follows alphaAt(distance from the centre, 0 at the centre and 1 at
 * the edge), dithered so it shades smoothly. A sprite tints it.
 */
function gradientTexture(size, alphaAt) {
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = size;
    const context = canvas.getContext("2d");
    const image = context.createImageData(size, size);
    const data = image.data;
    const half = size / 2;
    for (let y = 0; y < size; y++)
        for (let x = 0; x < size; x++) {
            const index = (y * size + x) * 4;
            let alpha = alphaAt(Math.hypot(x + .5 - half, y + .5 - half) / half) * 255;
            if (alpha > 0) alpha += (Math.random() * 2 - 1) * DITHER_LEVELS;
            data[index] = data[index + 1] = data[index + 2] = 255;
            data[index + 3] = Math.max(0, Math.min(255, Math.round(alpha)));
        }
    context.putImageData(image, 0, 0);
    return PIXI.Texture.from(canvas);
}

function loadScript(src) {
    return new Promise((resolve, reject) => {
        const script = document.createElement("script");
        script.src = new URL(src, document.baseURI).href;
        script.onload = resolve;
        script.onerror = () => { script.remove(); reject(new Error(`Failed to load ${src}`)); };
        document.head.appendChild(script);
    });
}

async function loadLibraries() {
    scriptsPromise ??= (async () => {
        if (!globalThis.PIXI) await loadScript("lib/pixi/pixi.min.js");
        globalThis.pixi_js = globalThis.PIXI;
        if (!globalThis.pixi_viewport) await loadScript("lib/pixi-viewport/pixi-viewport.umd.js");
    })().catch(error => { scriptsPromise = null; throw error; });
    await scriptsPromise;
}

/** Draws a system's orrery in host, and shows the date in dateElement and the zoom in zoomElement. */
export async function createOrrery(host, dateElement, model, elapsed, zoomElement = null) {
    await loadLibraries();
    const orrery = new OrreryView(host, dateElement, model, elapsed, zoomElement);
    await orrery.start();
    return orrery;
}

class OrreryView {
    constructor(host, dateElement, model, elapsed, zoomElement = null) {
        this.host = host;
        this.dateElement = dateElement;
        this.zoomElement = zoomElement;
        this.model = model;
        this.elapsed = elapsed;
        this.playing = false;
        this.speed = 1;
        this.aligned = false;
        this.dirty = true;
        this.labels = new Map();
        this.starSprites = new Map(); // star id → { glow, core }
        this.glowTextures = new Map(); // inner edge → texture
        this.globes = new Map(); // world id → { style, average, populated, mesh, texture, uniforms }
        this.starGlobes = new Map(); // star id → { style, mesh, texture, uniforms }
        this.belts = new Map(); // belt id → { mesh, texture, radius }
        this.airGlows = new Map(); // world id → the glow of its air
        this.disposed = false;
    }

    async start() {
        this.app = new PIXI.Application();
        // WebGL, as the globes' shader is written in GLSL.
        await this.app.init({ resizeTo: this.host, background: BACKGROUND, antialias: true, preference: "webgl",
            autoDensity: true, resolution: Math.min(window.devicePixelRatio || 1, 2) });
        if (this.disposed) { this.app.destroy(true, { children: true }); this.app = null; return; }
        this.host.appendChild(this.app.canvas);
        this.viewport = new pixi_viewport.Viewport({ screenWidth: this.host.clientWidth,
            screenHeight: this.host.clientHeight, events: this.app.renderer.events });
        this.app.stage.addChild(this.viewport);
        this.viewport.drag({ mouseButtons: "left-middle" }).pinch().wheel({ smooth: 6 }).decelerate({ friction: .92 })
            .clampZoom({ minScale: .02, maxScale: 400 });
        this.viewport.on("moved", () => { this.dirty = true; });
        this.viewport.on("zoomed", () => { this.dirty = true; });
        // The stars' glows are under the orbits and bodies, and their white cores over their discs.
        // Worlds too small for a globe are discs in the graphics; the glow of a world's air is
        // under the globes and the crescents of populated worlds over them.
        this.glowLayer = new PIXI.Container();
        this.graphics = new PIXI.Graphics();
        this.starLayer = new PIXI.Container();
        this.coreLayer = new PIXI.Container();
        this.haloLayer = new PIXI.Container();
        this.ringBack = new PIXI.Graphics();
        this.globeLayer = new PIXI.Container();
        this.ringFront = new PIXI.Graphics();
        this.marks = new PIXI.Graphics();
        this.labelLayer = new PIXI.Container();
        this.beltLayer = new PIXI.Container();
        for (const layer of [this.glowLayer, this.graphics, this.beltLayer, this.starLayer, this.coreLayer, this.haloLayer, this.ringBack, this.globeLayer, this.ringFront, this.marks, this.labelLayer]) {
            layer.eventMode = "none";
            this.viewport.addChild(layer);
        }
        this.onContextMenu = event => event.preventDefault();
        this.app.canvas.addEventListener("contextmenu", this.onContextMenu);
        // A focused world is followed until the GM pans or zooms (a click doesn't stop it).
        this.onTakeOver = () => { this.following = null; };
        this.viewport.on("drag-start", this.onTakeOver);
        this.viewport.on("pinch-start", this.onTakeOver);
        this.app.canvas.addEventListener("wheel", this.onTakeOver, { passive: true });
        // A click (not a drag) on a globe or disc selects that world for the world panel.
        this.viewport.on("clicked", event => this.pick(event.world));
        this.resizeObserver = new ResizeObserver(() => {
            this.viewport?.resize(this.host.clientWidth, this.host.clientHeight);
            this.dirty = true;
        });
        this.resizeObserver.observe(this.host);
        this.fit();
        this.app.ticker.add(ticker => this.tick(ticker.deltaMS));
    }

    tick(deltaMs) {
        if (this.playing) {
            this.elapsed += this.speed * deltaMs / 1000;
            this.dirty = true;
        }
        if (!this.dirty) return;
        this.dirty = false;
        this.draw();
    }

    // Everything is drawn again each time: a system has at most a few dozen bodies.
    draw() {
        const zoom = this.viewport.scale.x || 1;
        const placed = layout(this.model, this.elapsed, this.aligned);
        this.follow(placed, zoom);
        this.drawn = placed; // with each world's drawn radius, for picking
        const g = this.graphics;
        g.clear();
        this.drawStarLight(placed, zoom);

        // Each group's habitable zone, HZ−1 to HZ+1, is a faint green band: a ring as wide as the
        // band, drawn under the orbits, with a gap round the stars when the zone is at orbit 0.
        for (const group of placed.groups) {
            const surface = Math.max(0, ...placed.stars.filter(star => star.groupId === group.id)
                .map(star => Math.hypot(star.x - group.x, star.y - group.y) + star.radius));
            const band = habitableBand(group, surface);
            if (band) g.circle(group.x, group.y, (band.inner + band.outer) / 2)
                .stroke({ color: HABITABLE_COLOUR, width: band.outer - band.inner, alpha: .1 });
        }
        for (const group of placed.groups)
            if (group.orbitRadius > 0)
                g.circle(group.orbitCentre.x, group.orbitCentre.y, group.orbitRadius)
                    .stroke({ color: ORBIT_COLOUR, width: 1 / zoom, alpha: .35 });
        for (const world of placed.worlds) {
            if (!(world.orbitRadius > 0)) continue;
            if (world.isSatellite && world.orbitRadius * zoom < SATELLITE_ORBIT_MIN_PIXELS) continue;
            if (world.style === "belt") {
                this.drawBelt(world);
                continue;
            }
            // A double planet's shared orbit around their centre of mass is a little brighter.
            g.circle(world.orbitCentre.x, world.orbitCentre.y, world.orbitRadius)
                .stroke({ color: ORBIT_COLOUR, width: 1 / zoom, alpha: world.pairRing ? .4 : world.isSatellite ? .2 : .3 });
        }

        // Each star of a binary orbits their centre of mass.
        for (const star of placed.stars)
            if (star.orbitRadius > 0)
                g.circle(star.orbitCentre.x, star.orbitCentre.y, star.orbitRadius)
                    .stroke({ color: starColour(star.colour), width: 1 / zoom, alpha: .35 });
        this.drawStars(placed, zoom);
        this.drawWorlds(placed, zoom);
        this.drawLabels(placed, zoom);
        const date = formatDate(this.elapsed);
        if (this.dateElement && this.dateElement.textContent !== date) this.dateElement.textContent = date;
        const zoomText = formatZoom(zoom);
        if (this.zoomElement && this.zoomElement.textContent !== zoomText) this.zoomElement.textContent = zoomText;
    }

    // Each star glows in its own colour, brightest at its surface and fading outwards, and its disc
    // whitens towards its centre. The glow is added to what is under it, so a binary's glows
    // brighten each other. Both are smooth gradient sprites, kept from draw to draw.
    drawStarLight(placed, zoom) {
        this.coreTexture ??= gradientTexture(CORE_TEXTURE_SIZE, coreAlpha);
        const seen = new Set();
        for (const star of placed.stars) {
            const strength = glowStrength(star.colour);
            if (!(strength > 0)) continue;
            seen.add(star.id);
            let sprites = this.starSprites.get(star.id);
            if (!sprites) {
                const glow = new PIXI.Sprite(this.coreTexture);
                glow.anchor.set(.5);
                glow.blendMode = "add";
                const core = new PIXI.Sprite(this.coreTexture);
                core.anchor.set(.5);
                core.alpha = STAR_CORE_PEAK;
                this.glowLayer.addChild(glow);
                this.coreLayer.addChild(core);
                sprites = { glow, core };
                this.starSprites.set(star.id, sprites);
            }
            const reach = glowReach(star.radius, zoom);
            const { glow, core } = sprites;
            glow.texture = this.glowTexture(glowInner(star.radius, reach));
            glow.position.set(star.x, star.y);
            glow.width = glow.height = 2 * (star.radius + reach);
            glow.tint = starColour(star.colour);
            glow.alpha = GLOW_PEAK * strength;
            core.position.set(star.x, star.y);
            core.width = core.height = 2 * star.radius * STAR_CORE;
            core.alpha = STAR_CORE_PEAK * (this.starGlobes.get(star.id)?.mesh?.visible ? STAR_TEXTURED_CORE : 1);
            glow.visible = core.visible = true;
        }
        for (const [id, { glow, core }] of this.starSprites) if (!seen.has(id)) glow.visible = core.visible = false;
    }

    // The smooth glow texture whose inner edge (a body's surface) is at a share of its radius.
    glowTexture(inner) {
        let texture = this.glowTextures.get(inner);
        if (!texture) {
            texture = gradientTexture(GLOW_TEXTURE_SIZE, distance => glowAlpha(distance, inner));
            this.glowTextures.set(inner, texture);
        }
        return texture;
    }

    clearStarSprites() {
        for (const { glow, core } of this.starSprites.values()) { glow.destroy(); core.destroy(); }
        this.starSprites.clear();
        for (const globe of this.starGlobes.values()) { globe.mesh?.destroy(); globe.texture?.destroy(true); }
        this.starGlobes.clear();
    }

    // Worlds and satellites: a textured globe, turning with its day, once large enough to see, or a
    // disc in its texture's average colour; a faint glow of its air round a globe with air, and a
    // teal crescent at the top left of every world with people on it. Each world's look is worked
    // out once and kept.
    drawWorlds(placed, zoom) {
        const g = this.graphics;
        const marks = this.marks;
        marks.clear();
        this.ringBack.clear();
        this.ringFront.clear();
        const seen = new Set();
        const glowing = new Set();
        let made = 0;
        for (const world of placed.worlds) {
            if (world.style === "belt") continue;
            // Worlds and satellites keep their smallest size until zoomed in, then grow to their largest.
            const radius = bodyRadius(zoom, bodyPixels(world), world.fit);
            world.drawn = radius;
            let globe = this.globes.get(world.id);
            if (!globe) {
                const style = surfaceStyle(world, world.hzOffset);
                globe = { style, average: surfacePixels(style, 32, 16).average, populated: isPopulated(world) };
                this.globes.set(world.id, globe);
            }
            const large = radius * zoom >= GLOBE_MIN_PIXELS;
            if (large && !globe.mesh) {
                if (made < TEXTURES_PER_DRAW) { this.makeGlobe(globe); made++; }
                else this.dirty = true; // the rest next time
            }

            // The glow of its air, in the colour of the rim the globe shades its edge with: sky blue
            // under white clouds, otherwise the clouds' colour, a gas giant's in its pale band.
            const rim = globe.style.rim;
            if (large && globe.mesh && rim) {
                glowing.add(world.id);
                let air = this.airGlows.get(world.id);
                if (!air) {
                    air = new PIXI.Sprite();
                    air.anchor.set(.5);
                    air.blendMode = "add";
                    air.tint = (rim.colour[0] << 16) | (rim.colour[1] << 8) | rim.colour[2];
                    air.alpha = AIR_GLOW_ALPHA * rim.strength;
                    this.haloLayer.addChild(air);
                    this.airGlows.set(world.id, air);
                }
                const reach = Math.max(radius * AIR_GLOW_REACH, AIR_GLOW_PIXELS / zoom);
                air.texture = this.glowTexture(glowInner(radius, reach));
                air.position.set(world.x, world.y);
                air.width = air.height = 2 * (radius + reach);
                air.visible = true;
            }

            if (large && globe.mesh) {
                seen.add(world.id);
                const { mesh, uniforms } = globe;
                mesh.position.set(world.x, world.y);
                mesh.scale.set(radius);
                // Its texture turns a full turn each day (or stays facing what it is locked to).
                uniforms.uSpin = world.rotation / 360;
                uniforms.uEdge = 1.2 / (radius * zoom);
                // Lit from its own stars: day towards them, night away.
                uniforms.uLight = lightDirection(world, world.light, GLOBE_TILT);
                mesh.visible = true;
            } else {
                g.circle(world.x, world.y, radius).fill({ color: globe.average });
            }

            // Its rings, the far half behind the globe and the near half over it.
            if (world.rings > 0 && large && globe.mesh) this.drawRings(world, globe, radius);

            if (globe.populated) {
                const pixel = CRESCENT_PIXELS / zoom;
                const width = Math.max(radius * CRESCENT_WIDTH, pixel);
                // Soft edges: fainter, slightly larger crescents round a solid core.
                for (const layer of crescentLayers(Math.max(radius * CRESCENT_GAP, pixel), width,
                    Math.max(width * CRESCENT_FEATHER, CRESCENT_FEATHER_PIXELS / zoom)))
                    marks.poly(crescentPoints(world.x, world.y, radius, layer.gap, layer.width, CRESCENT_CENTRE, layer.span))
                        .fill({ color: TEAL, alpha: layer.alpha });
            }
        }
        for (const [id, globe] of this.globes) if (globe.mesh && !seen.has(id)) globe.mesh.visible = false;
        for (const [id, air] of this.airGlows) if (!glowing.has(id)) air.visible = false;
    }

    // A belt: its tile of rocks and dust (seeded from the belt) repeated round a band on its orbit,
    // turning with the belt. The tile is made once, with mipmaps so a far belt is a soft band.
    drawBelt(belt) {
        let drawn = this.belts.get(belt.id);
        if (!drawn) {
            const { pixels, width, height } = beltPixels(seededRandom(worldSeed(belt) ^ 0x42454c54));
            const canvas = document.createElement("canvas");
            canvas.width = width;
            canvas.height = height;
            canvas.getContext("2d").putImageData(new ImageData(pixels, width, height), 0, 0);
            const source = new PIXI.CanvasSource({ resource: canvas, addressModeU: "repeat", addressModeV: "clamp-to-edge",
                scaleMode: "linear", mipmapFilter: "linear", autoGenerateMipmaps: true });
            drawn = { texture: new PIXI.Texture({ source }), mesh: null, radius: null };
            this.belts.set(belt.id, drawn);
        }
        if (drawn.radius !== belt.orbitRadius) {
            drawn.mesh?.destroy();
            const { vertices, uvs, indices } = ringMesh(belt.orbitRadius, BELT_WIDTH, beltRepeats(belt.orbitRadius));
            drawn.mesh = new PIXI.MeshSimple({ texture: drawn.texture, vertices, uvs, indices });
            drawn.radius = belt.orbitRadius;
            this.beltLayer.addChild(drawn.mesh);
        }
        drawn.mesh.position.set(belt.orbitCentre.x, belt.orbitCentre.y);
        drawn.mesh.rotation = -belt.angle * Math.PI / 180; // angles go up the screen, rotation down it
    }

    clearBelts() {
        for (const drawn of this.belts.values()) { drawn.mesh?.destroy(); drawn.texture.destroy(true); }
        this.belts.clear();
    }

    // Each star: a textured globe in its colour once large enough on screen, turning slowly with no
    // night side; otherwise, and for a black hole, a disc in its colour.
    drawStars(placed, zoom) {
        for (const star of placed.stars) {
            let globe = this.starGlobes.get(star.id);
            if (!globe) {
                globe = { style: starStyle(star, starColour(star.colour)) };
                this.starGlobes.set(star.id, globe);
            }
            const large = globe.style && star.radius * zoom >= GLOBE_MIN_PIXELS;
            if (large && !globe.mesh) this.makeGlobe(globe, this.starLayer);
            if (large) {
                globe.mesh.position.set(star.x, star.y);
                globe.mesh.scale.set(star.radius);
                globe.uniforms.uSpin = ((this.elapsed / STAR_TURN_DAYS) % 1 + 1) % 1;
                globe.uniforms.uEdge = 1.2 / (star.radius * zoom);
                globe.mesh.visible = true;
            } else {
                if (globe.mesh) globe.mesh.visible = false;
                this.graphics.circle(star.x, star.y, star.radius).fill({ color: starColour(star.colour) });
            }
        }
    }

    // A ring's bands, seeded from its world, in a pale shade of a giant's colours or a dusty grey.
    drawRings(world, globe, radius) {
        const extent = ringExtent(radius, world.rings);
        if (!extent) return;
        if (!globe.rings) {
            const palette = globe.style.kind === "gas" ? globe.style.palette : null;
            const colour = palette ? palette[2].map((value, index) => (value + RING_GREY[index]) / 2) : RING_GREY;
            globe.rings = { bands: ringBands(seededRandom(worldSeed(world) ^ 0x52494e47)),
                colour: (Math.round(colour[0]) << 16) | (Math.round(colour[1]) << 8) | Math.round(colour[2]) };
        }
        const width = extent.outer - extent.inner;
        for (const band of globe.rings.bands) {
            const inner = extent.inner + width * band.from, outer = extent.inner + width * band.to;
            this.ringBack.poly(ringArc(world.x, world.y, inner, outer, GLOBE_TILT, false)).fill({ color: globe.rings.colour, alpha: band.alpha });
            this.ringFront.poly(ringArc(world.x, world.y, inner, outer, GLOBE_TILT, true)).fill({ color: globe.rings.colour, alpha: band.alpha });
        }
    }

    // Makes a world's globe: its texture, wrapping round in longitude, and a mesh with its own
    // spin, tilt, edge and rim.
    makeGlobe(globe, layer = this.globeLayer) {
        const { pixels, width, height, average, lights } = globe.style.star
            ? surfacePixels(globe.style, TEXTURE_WIDTH * 2, TEXTURE_HEIGHT * 2) : surfacePixels(globe.style);
        globe.average = average;
        const sourceOf = data => {
            const canvas = document.createElement("canvas");
            canvas.width = width;
            canvas.height = height;
            canvas.getContext("2d").putImageData(new ImageData(data, width, height), 0, 0);
            return new PIXI.CanvasSource({ resource: canvas, addressModeU: "repeat", addressModeV: "clamp-to-edge", scaleMode: "linear" });
        };
        const source = sourceOf(pixels);
        globe.texture = new PIXI.Texture({ source });
        // City lights in a second texture; a world without them reads its surface there, unused.
        const lightsSource = lights ? sourceOf(lights) : source;
        if (lights) globe.lightsTexture = new PIXI.Texture({ source: lightsSource });
        this.globeProgram ??= PIXI.GlProgram.from({ vertex: GLOBE_VERTEX, fragment: GLOBE_FRAGMENT, name: "orrery-globe" });
        this.globeGeometry ??= new PIXI.Geometry({ attributes: { aPosition: [-1, -1, 1, -1, 1, 1, -1, 1] }, indexBuffer: [0, 1, 2, 0, 2, 3] });
        const rim = globe.style.rim;
        const shader = new PIXI.Shader({ glProgram: this.globeProgram, resources: {
            uTexture: source,
            uLights: lightsSource,
            globeUniforms: new PIXI.UniformGroup({
                uSpin: { value: 0, type: "f32" },
                uTilt: { value: GLOBE_TILT, type: "f32" },
                uLight: { value: [0, 0, 1], type: "vec3<f32>" },
                uNight: { value: GLOBE_NIGHT, type: "f32" },
                uLimb: { value: globe.style.star ? STAR_LIMB : GLOBE_LIMB, type: "f32" },
                uCity: { value: lights ? 1 : 0, type: "f32" },
                uEdge: { value: .05, type: "f32" },
                uRim: { value: rim ? [rim.colour[0] / 255, rim.colour[1] / 255, rim.colour[2] / 255, rim.strength] : [0, 0, 0, 0], type: "vec4<f32>" },
            }),
        } });
        globe.uniforms = shader.resources.globeUniforms.uniforms;
        if (globe.style.star) globe.uniforms.uNight = 1; // a star has no night side
        globe.mesh = new PIXI.Mesh({ geometry: this.globeGeometry, shader });
        layer.addChild(globe.mesh);
    }

    clearWorlds() {
        for (const globe of this.globes.values()) { globe.mesh?.destroy(); globe.texture?.destroy(true); globe.lightsTexture?.destroy(true); }
        this.globes.clear();
        for (const air of this.airGlows.values()) air.destroy();
        this.airGlows.clear();
    }

    drawLabels(placed, zoom) {
        const seen = new Set();
        const show = (id, text, x, y, radius, colour) => {
            seen.add(id);
            let label = this.labels.get(id);
            if (!label) {
                label = new PIXI.Text({ text, style: { fontFamily: "Arial", fontSize: 13, fontWeight: "bold", fill: colour } });
                label.resolution = 2;
                this.labels.set(id, label);
                this.labelLayer.addChild(label);
            }
            label.visible = true;
            label.scale.set(1 / zoom);
            label.position.set(x + radius + 3 / zoom, y - label.height / 2);
        };
        for (const group of placed.groups) {
            const width = Math.max(...placed.stars.filter(star => star.groupId === group.id).map(star => Math.abs(star.x - group.x) + star.radius));
            show(group.id, group.name, group.x, group.y, width, 0xedf2ff);
        }
        for (const world of placed.worlds) {
            if (world.isSatellite && zoom < SATELLITE_LABEL_ZOOM) continue;
            const belt = world.style === "belt";
            if (belt && world.isBeltMainWorld) continue; // its worldlet has the label
            show(world.id, world.name, belt ? world.orbitCentre.x : world.x,
                belt ? world.orbitCentre.y - world.orbitRadius : world.y, belt ? 3 : world.drawn ?? world.radius, worldColour(world.style));
        }
        for (const [id, label] of this.labels) if (!seen.has(id)) label.visible = false;
    }

    // Zooms to a world or satellite (or a belt's ring) and follows it, two-thirds of the way across
    // the view and halfway down, clear of the Stars and Orbits table. False when there is no such body.
    focus(id) {
        if (!this.viewport) return false;
        const placed = layout(this.model, this.elapsed, this.aligned);
        const world = placed.worlds.find(item => item.id === id);
        if (!world) return false;
        const zoom = focusZoom(world, placed.worlds, this.host.clientHeight);
        this.viewport.setZoom(zoom, true);
        this.following = id;
        this.follow(placed, zoom);
        this.dirty = true;
        return true;
    }

    // Tells the page which world was clicked, by its name in the Stars and Orbits table.
    pick(point) {
        if (!this.drawn || !this.selection) return;
        const world = bodyAt(this.drawn.worlds, point, this.viewport.scale.x || 1);
        if (world) this.selection.invokeMethodAsync("SelectWorld", world.id.replace(/^w:/, "")).catch(() => { });
    }

    // The page's handler for picked worlds (a .NET object reference with SelectWorld).
    onSelect(selection) { this.selection = selection; }

    // Keeps the followed body where focus put it as it moves on its orbit.
    follow(placed, zoom) {
        if (!this.following) return;
        const world = placed.worlds.find(item => item.id === this.following);
        if (!world) { this.following = null; return; }
        const centre = focusCentre(focusTarget(world), zoom, this.host.clientWidth);
        this.viewport.moveCenter(centre.x, centre.y);
    }

    // Fits the whole system on screen, centred on the Primary.
    fit() {
        if (!this.viewport) return;
        this.following = null;
        const placed = layout(this.model, this.elapsed, this.aligned);
        let extent = orbitRadius(1);
        for (const group of placed.groups) extent = Math.max(extent, group.orbitRadius + ORBIT_STEP * .75);
        for (const world of placed.worlds)
            if (!world.isSatellite) extent = Math.max(extent, Math.hypot(world.orbitCentre.x, world.orbitCentre.y) + world.orbitRadius + 10);
        const size = Math.max(100, Math.min(this.host.clientWidth, this.host.clientHeight));
        this.viewport.setZoom(size / (extent * 2.1), true);
        this.viewport.moveCenter(0, 0);
        this.dirty = true;
    }

    setModel(model) {
        this.model = model;
        for (const label of this.labels.values()) label.destroy();
        this.labels.clear();
        this.clearStarSprites();
        this.clearWorlds();
        this.clearBelts();
        this.fit();
    }
    setElapsed(elapsed) { this.elapsed = elapsed; this.dirty = true; }
    step(days) { this.elapsed += days; this.dirty = true; }
    play() { this.playing = true; }
    pause() { this.playing = false; this.dirty = true; }
    setSpeed(days) { this.speed = days; }
    setAligned(aligned) { this.aligned = aligned; this.dirty = true; }
    getElapsed() { return this.elapsed; }

    dispose() {
        this.disposed = true;
        this.selection = null;
        this.resizeObserver?.disconnect();
        this.app?.canvas?.removeEventListener("contextmenu", this.onContextMenu);
        this.app?.canvas?.removeEventListener("wheel", this.onTakeOver);
        if (this.app?.renderer) this.clearWorlds();
        if (this.app?.renderer) this.app.destroy(true, { children: true });
        this.app = null;
        // The gradient textures are the view's own, so they go with it.
        for (const texture of this.glowTextures.values()) texture.destroy(true);
        this.glowTextures.clear();
        this.coreTexture?.destroy(true);
        this.coreTexture = null;
    }
}
