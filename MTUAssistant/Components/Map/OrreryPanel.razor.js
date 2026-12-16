import { layout, habitableBand, formatDate, starColour, worldColour, orbitRadius, bodyRadius, bodyPixels, ORBIT_STEP } from "../../js/Orrery.js";

const BACKGROUND = 0x070b13;
const ORBIT_COLOUR = 0x6881a8;
const HABITABLE_COLOUR = 0x7be38f;
// Satellite labels and rotation markers appear once they have room on screen.
const SATELLITE_LABEL_ZOOM = 12;
// A satellite's orbit is drawn once it is this many pixels across.
const SATELLITE_ORBIT_MIN_PIXELS = 6;
const MARKER_MIN_PIXELS = 4;
let scriptsPromise;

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

/** Draws a system's orrery in host and shows the date in dateElement. */
export async function createOrrery(host, dateElement, model, elapsed) {
    await loadLibraries();
    const orrery = new OrreryView(host, dateElement, model, elapsed);
    await orrery.start();
    return orrery;
}

class OrreryView {
    constructor(host, dateElement, model, elapsed) {
        this.host = host;
        this.dateElement = dateElement;
        this.model = model;
        this.elapsed = elapsed;
        this.playing = false;
        this.speed = 1;
        this.aligned = false;
        this.dirty = true;
        this.labels = new Map();
        this.disposed = false;
    }

    async start() {
        this.app = new PIXI.Application();
        await this.app.init({ resizeTo: this.host, background: BACKGROUND, antialias: true,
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
        this.graphics = new PIXI.Graphics();
        this.labelLayer = new PIXI.Container();
        for (const layer of [this.graphics, this.labelLayer]) {
            layer.eventMode = "none";
            this.viewport.addChild(layer);
        }
        this.onContextMenu = event => event.preventDefault();
        this.app.canvas.addEventListener("contextmenu", this.onContextMenu);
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
        const g = this.graphics;
        g.clear();

        // Each group's habitable zone, HZ−1 to HZ+1, is a faint green band: a ring as wide as the
        // band, drawn under the orbits.
        for (const group of placed.groups) {
            const band = habitableBand(group);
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
                g.circle(world.orbitCentre.x, world.orbitCentre.y, world.orbitRadius)
                    .stroke({ color: worldColour("belt"), width: ORBIT_STEP * .25, alpha: .22 });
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
        for (const star of placed.stars)
            g.circle(star.x, star.y, star.radius).fill({ color: starColour(star.colour) });
        for (const world of placed.worlds) {
            if (world.style === "belt") continue;
            // Worlds and satellites stop growing on screen as the view zooms in.
            const radius = bodyRadius(world.radius, zoom, bodyPixels(world), world.fit);
            world.drawn = radius;
            g.circle(world.x, world.y, radius).fill({ color: worldColour(world.style) });
            // The surface marker shows which way the world faces, once it is large enough to see.
            if (radius * zoom >= MARKER_MIN_PIXELS && world.dayHours !== null && world.dayHours !== undefined) {
                const radians = world.rotation * Math.PI / 180;
                g.moveTo(world.x, world.y)
                    .lineTo(world.x + radius * Math.cos(radians), world.y - radius * Math.sin(radians))
                    .stroke({ color: BACKGROUND, width: Math.max(radius * .25, 1.5 / zoom) });
            }
        }

        this.drawLabels(placed, zoom);
        const date = formatDate(this.elapsed);
        if (this.dateElement && this.dateElement.textContent !== date) this.dateElement.textContent = date;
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
            show(world.id, world.name, belt ? world.orbitCentre.x : world.x,
                belt ? world.orbitCentre.y - world.orbitRadius : world.y, belt ? 3 : world.drawn ?? world.radius, worldColour(world.style));
        }
        for (const [id, label] of this.labels) if (!seen.has(id)) label.visible = false;
    }

    // Fits the whole system on screen, centred on the Primary.
    fit() {
        if (!this.viewport) return;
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

    setModel(model) { this.model = model; for (const label of this.labels.values()) label.destroy(); this.labels.clear(); this.fit(); }
    setElapsed(elapsed) { this.elapsed = elapsed; this.dirty = true; }
    step(days) { this.elapsed += days; this.dirty = true; }
    play() { this.playing = true; }
    pause() { this.playing = false; this.dirty = true; }
    setSpeed(days) { this.speed = days; }
    setAligned(aligned) { this.aligned = aligned; this.dirty = true; }
    getElapsed() { return this.elapsed; }

    dispose() {
        this.disposed = true;
        this.resizeObserver?.disconnect();
        this.app?.canvas?.removeEventListener("contextmenu", this.onContextMenu);
        if (this.app?.renderer) this.app.destroy(true, { children: true });
        this.app = null;
    }
}
