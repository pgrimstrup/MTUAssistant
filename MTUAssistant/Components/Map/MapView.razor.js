import { attachCastWindow } from "../../js/CastWindow.js";
import { observeClicks, isDoubleClick } from "../../js/WorldSelection.js";
import { presentationSession, connectPresentation } from "../../js/PresentationSync.js";
import { loadMapDestination, saveMapDestination } from "../../js/MapDestination.js";
import { drawHexSelection, hexSelectionGeometry, drawHexDestination, hexDestinationGeometry } from "../../js/HexSelection.js";
import { HEX_X, SECTOR_WIDTH, SECTOR_HEIGHT, MAP_PADDING, DETAIL_LEVELS,
    hexCenter, findHex, parseHex, detailLevel, intersects, worldPriority, worldLabelRules,
    mapAppearance, baseSymbols, isSubsectorCapital, worldName, borderSegments, routePoints, insetBorderSegment,
    globalHex, hexDistance } from "../../js/MapGeometry.js";
import { JumpRouter, jumpPlan, jumpPlanLabel, dashedSegments, routeLists, moreRoutesLabel, sectorHex } from "../../js/JumpRoute.js";

const MAX_ZOOM = 192;
const ROUTE_BLOCKED_COLOUR = 0xffa500;
const ROUTE_DASH_SPEED = 20; // Screen pixels per second along the direction of travel.
const ROUTE_OPTION_ALPHA = .45; // Other options with the same number of jumps as the quickest.
const VIEW_STORAGE_KEY = "mtu.map.view";
const SELECTION_STORAGE_KEY = "mtu.map.selection";
const MAX_CACHED_SECTORS = 24;
const MAX_REQUESTS = 4;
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

export async function createMap(host, statusEl, callback, options = {}, presentationLink = null) {
    await loadLibraries();
    const map = new DynamicMap(host, statusEl, callback, options, presentationLink);
    try { await map.start(); return map; }
    catch (error) { map.dispose(); throw error; }
}

export class DynamicMap {
    constructor(host, statusEl, callback, options = {}, presentationLink = null) {
        Object.assign(this, { host, statusEl, callback, readOnly: !!options.readOnly, session: options.session, presentationLink });
        this.abort = new AbortController();
        this.sectorCache = new Map();
        this.markers = [];
        this.labels = [];
        this.textures = new Map();
        this.activeRequests = 0;
        this.lastMarkerCount = this.lastLabelCount = 0;
        this.lastView = "";
        this.lastUpdate = 0;
        this.disposed = false;
    }

    async start() {
        await this.loadOverview();
        if (this.disposed) return;

        this.app = new PIXI.Application();
        await this.app.init({ resizeTo: this.host, background: 0x070b13, antialias: true,
            autoDensity: true, resolution: Math.min(window.devicePixelRatio || 1, 2) });
        if (this.disposed) { this.app.destroy(true, { children: true }); this.app = null; return; }
        this.host.appendChild(this.app.canvas);
        if (this.readOnly) {
            this.presentationPointer = document.createElement("div");
            this.presentationPointer.className = "presentation-pointer";
            this.presentationPointer.setAttribute("aria-hidden", "true");
            this.presentationPointer.hidden = true;
            this.host.appendChild(this.presentationPointer);
        }
        this.viewport = new pixi_viewport.Viewport({ screenWidth: this.host.clientWidth,
            screenHeight: this.host.clientHeight, worldWidth: this.worldW, worldHeight: this.worldH,
            events: this.app.renderer.events });
        this.app.stage.addChild(this.viewport);
        // The right button is reserved for jump measurement, so it never pans.
        if (!this.readOnly) this.viewport.drag({ mouseButtons: "left-middle" }).pinch().wheel({ smooth: 6 }).decelerate({ friction: .92 });
        this.viewport.interactiveChildren = false;

        this.grid = new PIXI.Graphics();
        this.boundaries = new PIXI.Graphics();
        this.political = new PIXI.Graphics();
        this.markerLayer = new PIXI.Container();
        this.labelLayer = new PIXI.Container();
        this.destinationMarker = new PIXI.Graphics();
        this.selection = new PIXI.Graphics();
        for (const layer of [this.grid, this.boundaries, this.political, this.markerLayer, this.labelLayer, this.destinationMarker, this.selection]) {
            layer.eventMode = "none";
            this.viewport.addChild(layer);
        }
        // Jump measurement is drawn in screen space so it matches the Battlemap measurement style.
        this.measureGraphics = new PIXI.Graphics();
        this.measureLabelBackground = new PIXI.Graphics();
        this.measureLabelText = new PIXI.Text({ text: "", style: { fontFamily: "Arial", fontSize: 14, fontWeight: "bold", fill: 0xffffff } });
        this.measureLabel = new PIXI.Container();
        this.measureLabel.addChild(this.measureLabelBackground, this.measureLabelText);
        this.measureLabel.visible = false;
        this.measureOverlay = new PIXI.Container();
        this.measureOverlay.eventMode = "none";
        this.measureOverlay.addChild(this.measureGraphics, this.measureLabel);
        this.app.stage.addChild(this.measureOverlay);
        if (!this.readOnly) {
            this.removeClickObserver = observeClicks(this.app.canvas, event => this.selectWorld(event));
            this.onMeasureDown = event => this.beginMeasure(event);
            this.onMeasureMove = event => { if (this.measure?.id === event.pointerId) this.updateMeasure(event); };
            this.onMeasureEnd = event => this.endMeasure(event);
            this.onContextMenu = event => event.preventDefault();
            this.app.canvas.addEventListener("pointerdown", this.onMeasureDown);
            this.app.canvas.addEventListener("pointermove", this.onMeasureMove, { passive:true });
            for (const name of ["pointerup", "pointercancel", "lostpointercapture"])
                this.app.canvas.addEventListener(name, this.onMeasureEnd);
            // Right-drag measures, so the browser menu never opens over the GM map.
            this.app.canvas.addEventListener("contextmenu", this.onContextMenu);
        }
        this.onPointerMove = event => {
            if (event.pointerType === "touch") return;
            this.pointerPosition = { x:event.clientX, y:event.clientY };
            this.updatePointerLocation();
        };
        this.onPointerLeave = () => { this.cancelMeasure(); this.pointerPosition = null; this.updatePointerLocation(); };
        this.app.canvas.addEventListener("pointermove", this.onPointerMove, { passive:true });
        this.app.canvas.addEventListener("pointerleave", this.onPointerLeave, { passive:true });
        this.app.canvas.addEventListener("pointercancel", this.onPointerLeave, { passive:true });
        globalThis.addEventListener("blur", this.onPointerLeave);
        globalThis.addEventListener("pagehide", this.onPointerLeave);
        this.onVisibilityChange = () => { if (document.hidden) this.onPointerLeave(); };
        document.addEventListener("visibilitychange", this.onVisibilityChange);
        this.resizeObserver = new ResizeObserver(() => this.onResize());
        this.resizeObserver.observe(this.host);
        this.onResize();
        if (this.readOnly || !this.restoreView()) this.fit();
        this.restoreDestination();
        this.startPresentation();
        this.selectionTime = 0;
        this.reducedMotion = globalThis.matchMedia?.("(prefers-reduced-motion: reduce)") ?? null;
        this.tick = ticker => this.onTick(ticker);
        this.app.ticker.add(this.tick);
        this.update();
    }

    async loadOverview() {
        const response = await fetch(new URL("api/map/overview", document.baseURI), { signal: this.abort.signal });
        if (!response.ok) throw new Error(`World database request failed: ${response.status}`);
        this.overview = await response.json();
        if (this.disposed) return;
        this.worldW = this.overview.columns * SECTOR_WIDTH + MAP_PADDING * 2;
        this.worldH = this.overview.rows * SECTOR_HEIGHT + MAP_PADDING * 2 + .5;
        this.sectors = this.overview.sectors.map(sector => {
            const col = sector.x - this.overview.minSectorX, row = sector.y - this.overview.minSectorY;
            const result = { ...sector, col, row,
                rect: { x: MAP_PADDING + col * SECTOR_WIDTH, y: MAP_PADDING + row * SECTOR_HEIGHT,
                    w: SECTOR_WIDTH, h: SECTOR_HEIGHT + .5 } };
            result.borders = (sector.borders ?? []).map(b => ({ color:b.color, segments:borderSegments(b.path,col,row) }));
            result.routes = (sector.routes ?? []).map(r => ({ color:r.color, points:routePoints(r,col,row) })).filter(r => r.points);
            result.points = sector.worlds.map(world => this.positionWorld(result, world)).filter(Boolean);
            return result;
        });
        this.jumpRouter = null;

    }

    async reloadData() {
        if (this.disposed) return;
        const previousOverview = this.overview;
        const centre = this.viewport?.center;
        for (const entry of this.sectorCache.values()) entry.controller?.abort();
        this.sectorCache.clear();
        await this.loadOverview();
        if (this.disposed) return;
        this.selected = null;
        this.cancelMeasure();
        this.jumpRouter = null;
        this.restoreDestination();
        this.presentationSelectionKey = null;
        this.updatePointerLocation();
        this.onResize();
        if (centre && previousOverview) this.viewport.moveCenter(
            centre.x + (previousOverview.minSectorX - this.overview.minSectorX) * SECTOR_WIDTH,
            centre.y + (previousOverview.minSectorY - this.overview.minSectorY) * SECTOR_HEIGHT);
        if (this.readOnly && this.presentationState) this.applyPresentation(this.presentationState);
        this.lastView = "";
        this.update();
    }

    positionWorld(sector, world) {
        const hex = parseHex(world.hex);
        if (!hex) return null;
        const column = sector.col * 32 + hex.column - 1, row = sector.row * 40 + hex.row - 1;
        return { ...world, ...hexCenter(column, row), column, row, sector,
            priority: worldPriority(world), key: `${sector.abbreviation}/${world.hex}` };
    }

    get fitZoom() { return Math.min(this.host.clientWidth / this.worldW, this.host.clientHeight / this.worldH); }

    onResize() {
        if (!this.viewport || !this.host.clientWidth || !this.host.clientHeight) return;
        this.viewport.resize(this.host.clientWidth, this.host.clientHeight, this.worldW, this.worldH);
        if (!this.readOnly) {
            this.viewport.clampZoom({ minScale: this.fitZoom, maxScale: MAX_ZOOM });
            this.updatePanBounds();
        }
        else if (this.presentationState) this.applyPresentation(this.presentationState);
        this.lastView = "";
    }

    updatePanBounds() {
        if (!this.allowEdgeCentering) {
            this.viewport.clamp({ direction: "all", underflow: "center" });
            return;
        }
        this.viewport.clamp({ left: -this.viewport.worldScreenWidth / 2,
            right: this.worldW + this.viewport.worldScreenWidth / 2,
            top: -this.viewport.worldScreenHeight / 2,
            bottom: this.worldH + this.viewport.worldScreenHeight / 2 });
    }

    fit() {
        this.viewport.setZoom(this.fitZoom, true);
        this.viewport.moveCenter(this.worldW / 2, this.worldH / 2);
        this.lastView = "";
    }

    zoomIn() { this.zoomBy(2); }
    zoomOut() { this.zoomBy(.5); }
    zoomBy(factor) {
        this.viewport.animate({ time: 250,
            scale: Math.min(MAX_ZOOM, Math.max(this.fitZoom, this.viewport.scale.x * factor)), ease: "easeInOutSine" });
    }

    onTick(ticker) {
        if (this.disposed) return;
        this.selectionTime += ticker?.deltaMS ?? 0;
        // Selection and destination markers and route dashes animate every frame, and the
        // screen-space measurement and routes follow the view; the rest of the map redraws on
        // view changes. drawSelection also draws the measurement and routes.
        if ((this.selected || this.destination) && this.reducedMotion?.matches !== true) this.drawSelection(this.viewport.scale.x);
        else if (this.measure || this.destinationRoute) this.drawMeasure();
        const v = this.viewport;
        const signature = `${v.left.toFixed(2)},${v.top.toFixed(2)},${v.scale.x.toFixed(4)},${this.host.clientWidth},${this.host.clientHeight}`;
        const retryDue = [...this.sectorCache.values()].some(entry => entry.state === "failed" && entry.retryAt <= Date.now());
        if ((signature !== this.lastView || retryDue) && performance.now() - this.lastUpdate > 70) {
            this.lastView = signature;
            this.lastUpdate = performance.now();
            this.update();
            this.updatePointerLocation();
            this.saveView();
        }
    }

    update() {
        const v = this.viewport, zoom = v.scale.x;
        const level = detailLevel(zoom);
        const view = { x: v.left, y: v.top, w: v.worldScreenWidth, h: v.worldScreenHeight };
        const margin = 3;
        const expanded = { x: view.x - margin, y: view.y - margin, w: view.w + margin * 2, h: view.h + margin * 2 };
        const sectors = this.sectors.filter(sector => intersects(sector.rect, expanded));
        this.ensureDetails(level >= 1 ? sectors : []);
        this.markerIndex = this.labelIndex = 0;
        this.drawGrid(view, sectors, level, zoom);
        this.drawPolitical(view, zoom);
        this.drawRegionLabels(sectors, view, level, zoom);
        const worlds = sectors.flatMap(sector => this.sectorCache.get(sector.abbreviation)?.worlds ?? sector.points)
            .filter(world => world.x >= expanded.x && world.x <= expanded.x + expanded.w
                && world.y >= expanded.y && world.y <= expanded.y + expanded.h);
        this.visibleWorlds = worlds;
        for (const world of worlds) {
            this.drawWorld(world, level, zoom);
            this.drawWorldLabels(world, view, level, zoom);
        }
        for (let i = this.markerIndex; i < this.lastMarkerCount; i++) this.markers[i].visible = false;
        for (let i = this.labelIndex; i < this.lastLabelCount; i++) this.labels[i].visible = false;
        this.lastMarkerCount = this.markerIndex;
        this.lastLabelCount = this.labelIndex;
        this.drawSelection(zoom);
        const pending = sectors.filter(sector => !this.sectorCache.get(sector.abbreviation)?.worlds).length;
        const failed = sectors.filter(sector => this.sectorCache.get(sector.abbreviation)?.state === "failed").length;
        this.statusEl.textContent = this.sectors.length === 0 ? "No sector data — import world data to populate the map."
            : `${DETAIL_LEVELS[level].name} · ${zoom.toFixed(1)} px/pc · ${worlds.length.toLocaleString()} worlds`
                + (level >= 1 && failed ? ` · ${failed} sectors unavailable; retrying` : level >= 1 && pending ? " · loading sector data…" : "");
        if (this.readOnly && !this.presentationState) this.statusEl.textContent = "Waiting for the Galaxy Map…";
    }

    ensureDetails(sectors) {
        const wanted = new Set(sectors.map(sector => sector.abbreviation));
        for (const [id, entry] of this.sectorCache) {
            if (entry.state === "failed" && !wanted.has(id)) this.sectorCache.delete(id);
            if (entry.state === "loading" && !wanted.has(id)) {
                entry.controller.abort(); this.sectorCache.delete(id);
            }
        }
        sectors.sort((a, b) => Math.hypot(a.rect.x - this.viewport.center.x, a.rect.y - this.viewport.center.y)
            - Math.hypot(b.rect.x - this.viewport.center.x, b.rect.y - this.viewport.center.y));
        for (const sector of sectors) {
            let entry = this.sectorCache.get(sector.abbreviation);
            if (entry) entry.lastUsed = performance.now();
            if (entry?.state === "ready" || entry?.state === "loading" || entry?.retryAt > Date.now()) continue;
            if (this.activeRequests >= MAX_REQUESTS) break;
            entry = { state: "loading", controller: new AbortController(), lastUsed: performance.now() };
            this.sectorCache.set(sector.abbreviation, entry);
            this.activeRequests++;
            this.loadSector(sector, entry);
        }
        if (this.sectorCache.size > MAX_CACHED_SECTORS) {
            const old = [...this.sectorCache].filter(([id, entry]) => !wanted.has(id) && entry.state !== "loading")
                .sort((a, b) => a[1].lastUsed - b[1].lastUsed);
            for (const [id] of old) {
                if (this.sectorCache.size <= MAX_CACHED_SECTORS) break;
                this.sectorCache.delete(id);
            }
        }
    }

    async loadSector(sector, entry) {
        try {
            const response = await fetch(new URL(`api/map/sectors/${encodeURIComponent(sector.abbreviation)}`, document.baseURI), { signal: entry.controller.signal });
            if (!response.ok) throw new Error(`Sector data request failed: ${response.status}`);
            const data = await response.json();
            if (this.disposed || this.sectorCache.get(sector.abbreviation) !== entry) return;
            entry.worlds = data.map(world => this.positionWorld(sector, world)).filter(Boolean);
            entry.state = "ready";
        } catch (error) {
            if (error.name !== "AbortError" && !this.disposed) {
                entry.state = "failed"; entry.retryAt = Date.now() + 5000;
                console.warn(error);
            }
        } finally {
            this.activeRequests--;
            this.lastView = "";
        }
    }

    drawPolitical(view, zoom) {
        const g=this.political;
        g.clear();
        const visible=(a,b) => Math.max(a.x,b.x)>=view.x-1 && Math.min(a.x,b.x)<=view.x+view.w+1
            && Math.max(a.y,b.y)>=view.y-1 && Math.min(a.y,b.y)<=view.y+view.h+1;
        const draw=(a,b,color,width) => {
            if(!visible(a,b)) return;
            g.moveTo(a.x,a.y).lineTo(b.x,b.y).stroke({color:color || 0x91a9c4,width:width/zoom,alpha:.85});
        };
        for(const sector of this.sectors) {
            for(const border of sector.borders) for(const [a,b] of border.segments) {
                const [insideA,insideB]=insetBorderSegment(a,b,zoom);
                draw(insideA,insideB,border.color,1.5);
            }
            if (zoom >= 10) for(const route of sector.routes) draw(route.points[0],route.points[1],route.color,1.2);
        }
    }

    drawGrid(view, sectors, level, zoom) {
        this.grid.clear(); this.boundaries.clear();
        const x1 = Math.max(0, Math.floor((view.x - MAP_PADDING) / HEX_X) - 1);
        const x2 = Math.min(this.overview.columns * 32 - 1, Math.ceil((view.x + view.w - MAP_PADDING) / HEX_X) + 1);
        const y1 = Math.max(0, Math.floor(view.y - MAP_PADDING) - 1);
        const y2 = Math.min(this.overview.rows * 40 - 1, Math.ceil(view.y + view.h - MAP_PADDING) + 1);
        if (level >= 1) {
            const present = new Set(sectors.map(sector => `${sector.col},${sector.row}`));
            for (let column = x1; column <= x2; column++) {
                for (let row = y1; row <= y2; row++) {
                    if (present.has(`${Math.floor(column / 32)},${Math.floor(row / 40)}`))
                        this.hexPath(this.grid, hexCenter(column, row));
                }
            }
            this.grid.stroke({ color: 0x344963, width: .65 / zoom, alpha: .55 });
        }
        for (const sector of sectors) {
            const { x, y, w } = sector.rect;
            this.boundaries.rect(x, y, w, SECTOR_HEIGHT);
        }
        this.boundaries.stroke({ color: 0x6881a8, width: 1 / zoom, alpha: .55 });
        {
            for (const sector of sectors) {
                const { x, y, w } = sector.rect;
                for (let i = 1; i < 4; i++) {
                    this.boundaries.moveTo(x + i * w / 4, y).lineTo(x + i * w / 4, y + SECTOR_HEIGHT);
                    this.boundaries.moveTo(x, y + i * 10).lineTo(x + w, y + i * 10);
                }
            }
            this.boundaries.stroke({ color: 0x57718e, width: .7 / zoom, alpha: .4 });
        }
    }

    hexPath(graphics, point) {
        const rx = 1 / Math.sqrt(3), x = point.x, y = point.y;
        graphics.poly([x - rx, y, x - rx / 2, y - .5, x + rx / 2, y - .5,
            x + rx, y, x + rx / 2, y + .5, x - rx / 2, y + .5], true);
    }

    drawRegionLabels(sectors, view, level, zoom) {
        for (const sector of sectors) {
            const x = sector.rect.x + SECTOR_WIDTH / 2, y = sector.rect.y + .3;
            const size = mapAppearance(zoom, level).sectorSize;
            this.placeLabel(sector.name, x, y, size, 0xa9b8cf, zoom, view);
            if (level >= 2) for (const subsector of sector.subsectors) {
                const index = subsector.letter.charCodeAt(0) - 65;
                if (index < 0 || index >= 16) continue;
                this.placeLabel(subsector.name || subsector.letter,
                    sector.rect.x + (index % 4 + .5) * SECTOR_WIDTH / 4,
                    sector.rect.y + Math.floor(index / 4) * 10 + .3,
                    mapAppearance(zoom, level).subsectorSize, 0x8fa6c4, zoom, view, true);
            }
        }
    }

    drawWorld(world, level, zoom) {
        const sizeCode = world.uwp?.[1], hydrographics = world.uwp?.[3];
        const wet = hydrographics && !["0", "?"].includes(hydrographics);
        const kind = level >= 2 && sizeCode === "0" ? "belt" : "world";
        const colour = level === 0 ? 0xa1c0da : sizeCode === "0" ? 0xd4bd96 : wet ? 0x87cde6 : 0xdcbf94;
        const { worldDiameter: size, zoneDiameter, gasDiameter, baseSize } = mapAppearance(zoom, level);
        if (level >= 2 && ["A", "R"].includes(world.zone?.trim()))
            this.marker("zone", world.x, world.y, zoneDiameter,
                world.zone.trim() === "R" ? 0xff727f : 0xf1c36c, zoom);
        this.marker(kind, world.x, world.y, size, colour, zoom);
        // Halfway along a ray from the circle surface to the flat-topped hex edge.
        const worldRadius = size / zoom / 2;
        // Match the upper-left base inset on the upper-right side of the hex.
        const gasOffset = (worldRadius + .5) / 2 * HEX_X;
        const baseOffset = (worldRadius + .5) / 2;
        if (level >= 2 && world.pbg?.[2] && !["0", "?"].includes(world.pbg[2]))
            this.marker("gas", world.x + gasOffset, world.y - baseOffset / 2, gasDiameter * .8, 0xabc4e4, zoom);
        if (level >= 2) {
            const slots = { top: 0, bottom: 0 };
            for (const symbol of baseSymbols(world.bases)) {
                const index = slots[symbol.slot]++;
                this.marker(symbol.kind, world.x - baseOffset * HEX_X + (index % 2) * .13,
                    world.y + (symbol.slot === "top" ? -1 : 1) * (baseOffset / 2 + Math.floor(index / 2) * .12),
                    baseSize, symbol.slot === "top" ? 0xbccfff : 0x94dfcf, zoom);
            }
        }
    }

    drawWorldLabels(world, view, level, zoom) {
        const rules = worldLabelRules(world, zoom);
        const { nameSize, uwpSize, portSize, hexSize, worldDiameter } = mapAppearance(zoom, level);
        const place = (text, offset, size, colour) => {
            if (!text) return;
            this.placeLabel(text, world.x, world.y + offset / zoom, size, colour, zoom, view);
        };
        const radius = worldDiameter * .44;
        const nameY = level >= 3 ? zoom / 2 - nameSize - 4 : radius + 5;
        if (rules.name && world.name) place(worldName(world), nameY, nameSize,
            isSubsectorCapital(world) ? 0xff727f : world.priority >= 100 ? 0xf3d89b : 0xe3ecf7);
        if (rules.port && world.uwp?.[0] !== "?") place(world.uwp?.[0], -radius - 15, portSize, 0xb7c6db);
        if (rules.hex) place(world.hex, -zoom / 2, hexSize, 0x657e9e);
        if (rules.uwp) place(world.uwp || "Unknown UWP", -zoom / 2 + (rules.hex ? 14 : 0), uwpSize, 0xb3c7e2);
    }

    placeLabel(text, x, y, size, colour, zoom, view) {
        const width = text.length * size * .58;
        const box = { x: (x - view.x) * zoom - width / 2, y: (y - view.y) * zoom, w: width, h: size + 3 };
        if (box.x + box.w < 0 || box.x > this.host.clientWidth || box.y + box.h < 0 || box.y > this.host.clientHeight) return;
        this.label(text, x, y, size, colour, zoom);
    }

    label(text, x, y, size, colour, zoom) {
        let label = this.labels[this.labelIndex];
        if (!label) {
            label = new PIXI.BitmapText({ text: "", style: { fontFamily: "Arial", fontSize: 24, fill: 0xffffff } });
            label.anchor.set(.5, 0);
            this.labelLayer.addChild(label);
            this.labels.push(label);
        }
        this.labelIndex++;
        label.text = text;
        label.tint = colour;
        label.scale.set(size / 24 / zoom);
        label.position.set(x, y);
        label.visible = true;
    }

    marker(kind, x, y, size, tint, zoom, alpha = 1) {
        let sprite = this.markers[this.markerIndex];
        if (!sprite) {
            sprite = new PIXI.Sprite(); sprite.anchor.set(.5);
            this.markerLayer.addChild(sprite); this.markers.push(sprite);
        }
        this.markerIndex++;
        sprite.texture = this.texture(kind, kind === "zone" ? size : 0);
        sprite.position.set(x, y);
        sprite.width = sprite.height = size / zoom;
        sprite.tint = tint;
        sprite.alpha = alpha;
        sprite.visible = true;
    }

    texture(kind, screenSize = 0) {
        // Textures use 32 drawing units. Round up to keep the displayed stroke >= 2 CSS px.
        const zoneStroke = screenSize > 0 ? Math.max(1.2, Math.ceil(2 * 32 / screenSize * 4) / 4) : 1.2;
        const textureKey = kind === "zone" ? kind + ":" + zoneStroke : kind;
        if (this.textures.has(textureKey)) return this.textures.get(textureKey);
        const canvas = document.createElement("canvas");
        canvas.width = canvas.height = 128;
        const ctx = canvas.getContext("2d");
        ctx.scale(4, 4);
        ctx.fillStyle = ctx.strokeStyle = "white"; ctx.lineWidth = 2.5;
        if (kind === "zone") {
            // Rasterise at a generous radius so Pixi never tessellates a tiny circle into a diamond.
            ctx.lineWidth = zoneStroke;
            ctx.beginPath(); ctx.arc(16, 16, Math.min(14, 16 - zoneStroke / 2 - .25), 0, Math.PI * 2); ctx.stroke();
        } else if (kind.startsWith("base-")) {
            const star = points => {
                ctx.beginPath();
                for (let i = 0; i < points * 2; i++) {
                    const angle = -Math.PI / 2 + i * Math.PI / points;
                    const radius = i % 2 ? 5 : 13;
                    const x = 16 + Math.cos(angle) * radius, y = 16 + Math.sin(angle) * radius;
                    if (i === 0) ctx.moveTo(x, y); else ctx.lineTo(x, y);
                }
                ctx.closePath();
            };
            switch (kind) {
                case "base-naval": case "base-depot": case "base-tlaukhu":
                    star(kind === "base-tlaukhu" ? 8 : 5);
                    if (kind === "base-depot") ctx.stroke(); else ctx.fill();
                    break;
                case "base-scout": case "base-waystation":
                    ctx.beginPath(); ctx.moveTo(16, 3); ctx.lineTo(29, 27); ctx.lineTo(3, 27); ctx.closePath();
                    if (kind === "base-scout") ctx.fill(); else ctx.stroke();
                    break;
                case "base-military":
                    ctx.strokeRect(5, 5, 22, 22);
                    ctx.beginPath(); ctx.moveTo(5, 5); ctx.lineTo(27, 27); ctx.moveTo(27, 5); ctx.lineTo(5, 27); ctx.stroke();
                    break;
                case "base-corsair":
                    ctx.beginPath(); ctx.moveTo(5, 5); ctx.lineTo(27, 27); ctx.moveTo(27, 5); ctx.lineTo(5, 27); ctx.stroke();
                    break;
                case "base-clan":
                    ctx.beginPath(); ctx.moveTo(4, 25); ctx.lineTo(16, 5); ctx.lineTo(28, 25);
                    ctx.moveTo(9, 26); ctx.lineTo(16, 14); ctx.lineTo(23, 26); ctx.stroke();
                    break;
                default:
                    ctx.beginPath(); ctx.moveTo(16, 3); ctx.lineTo(29, 16); ctx.lineTo(16, 29); ctx.lineTo(3, 16); ctx.closePath(); ctx.stroke();
                    if (kind === "base-embassy") { ctx.beginPath(); ctx.arc(16, 16, 3, 0, Math.PI * 2); ctx.fill(); }
            }
        } else if (kind === "belt") {
            for (const [x, y, r] of [[7, 13, 3], [15, 7, 2], [22, 12, 3], [11, 23, 2], [23, 23, 2.5]]) {
                ctx.beginPath(); ctx.arc(x, y, r, 0, Math.PI * 2); ctx.fill();
            }
        } else {
            ctx.beginPath(); ctx.arc(16, 16, kind === "gas" ? 6 : 11, 0, Math.PI * 2); ctx.fill();
            if (kind === "gas") {
                ctx.beginPath(); ctx.ellipse(16, 16, 14, 5, -.4, 0, Math.PI * 2); ctx.stroke();
            }
        }
        const texture = PIXI.Texture.from(canvas);
        this.textures.set(textureKey, texture);
        return texture;
    }

    drawSelection(zoom) {
        const reduced = this.reducedMotion?.matches === true, time = this.selectionTime ?? 0;
        drawHexSelection(this.selection, hexSelectionGeometry(this.selected, zoom, time, reduced));
        if (this.destinationMarker)
            drawHexDestination(this.destinationMarker, hexDestinationGeometry(this.destination, zoom, time, reduced));
        this.drawMeasure();
    }

    // Global hex under a pointer event, clamped to the atlas so dragging off it stops at the edge.
    hexAtClient(event) {
        const bounds = this.app.canvas.getBoundingClientRect();
        const point = this.viewport.toWorld((event.clientX - bounds.left) * this.host.clientWidth / bounds.width,
            (event.clientY - bounds.top) * this.host.clientHeight / bounds.height);
        const hex = globalHex(point.x, point.y);
        return { column: Math.min(Math.max(0, hex.column), this.overview.columns * 32 - 1),
            row: Math.min(Math.max(0, hex.row), this.overview.rows * 40 - 1) };
    }

    beginMeasure(event) {
        if (this.readOnly || this.disposed || this.measure || event.button !== 2 || !this.viewport) return;
        event.preventDefault();
        const hex = this.hexAtClient(event);
        this.measure = { id: event.pointerId, origin: hex, target: hex };
        this.planMeasure();
        // Capture keeps the drag alive outside the canvas; an inactive pointer cannot be captured.
        try { this.app.canvas.setPointerCapture?.(event.pointerId); } catch { /* Measure without capture. */ }
        this.drawMeasure();
        this.publishPresentation();
    }

    updateMeasure(event) {
        const measure = this.measure;
        if (!measure) return;
        const target = this.hexAtClient(event);
        if (target.column === measure.target.column && target.row === measure.target.row) return;
        measure.target = target;
        this.planMeasure();
        this.drawMeasure();
        this.publishPresentation();
    }

    // Releasing the right button makes the hex under the pointer the jump destination.
    endMeasure(event) {
        const measure = this.measure;
        if (!measure || measure.id !== event.pointerId) return;
        const released = event.type === "pointerup" && event.button === 2;
        if (released) this.updateMeasure(event);
        this.cancelMeasure();
        if (released) this.chooseDestination(measure.origin, measure.target);
    }

    cancelMeasure() {
        const measure = this.measure;
        // The presentation only mirrors the GM's measurement from snapshots.
        if (!measure || this.readOnly) return;
        this.measure = null;
        this.measureRoute = null;
        if (measure.id != null && this.app?.canvas?.hasPointerCapture?.(measure.id)) this.app.canvas.releasePointerCapture(measure.id);
        this.drawMeasure();
        this.publishPresentation();
    }

    // The equipped ship's jump range in parsecs, or null when no ship (or no J-Drive) is equipped.
    setJumpRange(jump) {
        if (this.readOnly || this.disposed) return;
        this.jumpRange = Number.isInteger(jump) && jump > 0 ? jump : null;
        this.planMeasure();
        this.planDestination();
        this.drawMeasure();
        this.publishPresentation();
    }

    // Charted systems by global hex, for routing and for the stop-over lists.
    router() {
        this.jumpRouter ??= new JumpRouter((this.sectors ?? []).flatMap(sector => sector.points ?? []));
        return this.jumpRouter;
    }

    // A measurement longer than the ship's jump range plots the quickest routes through charted systems.
    planMeasure() {
        if (this.readOnly) return;
        const measure = this.measure;
        this.measureRoute = measure && this.jumpRange ? jumpPlan(this.router(), measure.origin, measure.target, this.jumpRange) : null;
    }

    // The route stays on the map, from the hex the measurement started at, while the destination is set.
    planDestination() {
        if (this.readOnly) return;
        const from = this.destinationOrigin, destination = this.destination;
        const to = destination ? globalHex(destination.x, destination.y) : null;
        const plan = from && to && this.jumpRange ? jumpPlan(this.router(), from, to, this.jumpRange) : null;
        this.destinationRoute = plan ? { from, to, ...plan } : null;
    }

    // What the routes and lists show now: the live measurement, otherwise the destination route.
    shownRoute() {
        if (this.measure) return this.measureRoute ? { from: this.measure.origin, to: this.measure.target, ...this.measureRoute } : null;
        return this.destinationRoute ?? null;
    }

    drawMeasure() {
        const graphics = this.measureGraphics;
        if (!graphics || !this.viewport) return;
        graphics.clear();
        const measure = this.measure, shown = this.shownRoute();
        this.measureLabel.visible = !!measure;
        this.renderRouteLists(shown);
        if (!measure && !shown) return;
        const screen = hex => this.viewport.toScreen(hexCenter(hex.column, hex.row));
        const start = screen(measure?.origin ?? shown.from), end = screen(measure?.target ?? shown.to);
        if (shown?.routes.length) {
            // Every fewest-jump option is drawn as dashed white legs marching towards the target,
            // the quickest last and brightest, with a small dot at each stop on the way.
            const reduced = this.reducedMotion?.matches === true;
            const offset = reduced ? 0 : (this.selectionTime ?? 0) * ROUTE_DASH_SPEED / 1000;
            shown.routes.map((route, index) => ({ route, index })).reverse().forEach(({ route, index }) => {
                const stops = route.map(screen), alpha = index === 0 ? 1 : ROUTE_OPTION_ALPHA;
                for (const [a, b] of dashedSegments(stops, 8, 6, offset)) graphics.moveTo(a.x, a.y).lineTo(b.x, b.y);
                graphics.stroke({ color: 0xffffff, width: 2, alpha });
                for (const stop of stops.slice(1, -1)) graphics.circle(stop.x, stop.y, 3).fill({ color: 0xffffff, alpha });
            });
        } else graphics.moveTo(start.x, start.y).lineTo(end.x, end.y)
            .stroke({ color: shown ? ROUTE_BLOCKED_COLOUR : 0xffffff, width: 2 });
        graphics.circle(start.x, start.y, 4).fill({ color: 0xffffff });
        if (!measure) return;
        this.measureLabelText.text = jumpPlanLabel(hexDistance(measure.origin, measure.target), this.measureRoute ?? null);
        const width = this.measureLabelText.width + 10, height = this.measureLabelText.height + 6;
        this.measureLabelText.position.set(5, 3);
        this.measureLabelBackground.clear().rect(0, 0, width, height).fill({ color: 0x000000, alpha: .75 });
        this.measureLabel.position.set((start.x + end.x) / 2 - width / 2, (start.y + end.y) / 2 - height / 2);
    }

    // Stop-over lists at the top left, one per route option, side by side. Rebuilt only when the
    // lists change, since drawMeasure runs every frame while the dashes march.
    renderRouteLists(shown) {
        const model = routeLists(shown, hex => this.router().system(hex));
        const key = JSON.stringify(model);
        if (key === this.routeListsKey) return;
        this.routeListsKey = key;
        this.routeListsModel = model;
        const document = globalThis.document;
        if (!document || !this.host?.appendChild) return;
        if (!this.routeListsElement) {
            this.routeListsElement = document.createElement("div");
            this.routeListsElement.className = "jump-routes";
            this.routeListsElement.setAttribute("aria-label", "Jump route");
            this.host.appendChild(this.routeListsElement);
        }
        const panel = this.routeListsElement, element = (tag, className, text) => {
            const node = document.createElement(tag);
            node.className = className;
            if (text != null) node.textContent = text;
            return node;
        };
        panel.replaceChildren();
        panel.hidden = !model;
        if (!model) return;
        panel.classList.toggle("blocked", !model.lists.length);
        panel.appendChild(element("div", "jump-routes-title", model.title));
        const lists = element("div", "jump-routes-lists");
        for (const list of model.lists) {
            const column = element("div", "jump-route");
            column.appendChild(element("div", "jump-route-title", list.title));
            const stops = element("ol", "jump-route-stops");
            for (const stop of list.stops) {
                const row = element("li", "jump-route-stop");
                row.append(element("span", "jump-route-hex", stop.hex), element("span", "jump-route-uwp", stop.uwp || "—"),
                    element("span", "jump-route-name", stop.name));
                stops.appendChild(row);
            }
            column.appendChild(stops);
            lists.appendChild(column);
        }
        if (model.lists.length) panel.appendChild(lists);
        if (model.more) panel.appendChild(element("div", "jump-routes-more", moreRoutesLabel(model.more)));
    }

    // A destination needs a charted sector to persist by sector abbreviation and hex. A right-click without
    // dragging on the current destination clears it. The hex the measurement started at is kept
    // with it, when it is in a charted sector, so the route stays on the map.
    chooseDestination(origin, target) {
        const sector = this.sectorAt(target);
        if (!sector) return;
        const hex = sectorHex(target);
        const key = `${sector.abbreviation}/${hex}`;
        const clear = origin.column === target.column && origin.row === target.row && this.destination?.key === key;
        const fromSector = clear ? null : this.sectorAt(origin);
        this.destination = clear ? null : { ...hexCenter(target.column, target.row), key };
        this.destinationOrigin = fromSector ? { column: origin.column, row: origin.row } : null;
        this.saveDestination(clear ? null : { sector: sector.abbreviation, hex,
            ...(fromSector ? { from: { sector: fromSector.abbreviation, hex: sectorHex(origin) } } : {}) });
        this.planDestination();
        this.drawSelection(this.viewport.scale.x);
        this.publishPresentation();
    }

    sectorAt(hex) {
        return this.sectors.find(s => s.col === Math.floor(hex.column / 32) && s.row === Math.floor(hex.row / 40)) ?? null;
    }

    // Selecting the destination hex (map click or search) clears the destination. Restoring a
    // saved selection on load does not count as selecting.
    clearDestinationIfSelected() {
        const selected = this.selected, destination = this.destination;
        if (!selected || !destination || selected.x !== destination.x || selected.y !== destination.y) return;
        this.destination = null;
        this.destinationOrigin = null;
        this.destinationRoute = null;
        this.saveDestination(null);
        if (this.viewport) this.drawSelection(this.viewport.scale.x);
        this.publishPresentation();
    }

    saveDestination(destination) {
        if (this.readOnly || this.disposed) return;
        saveMapDestination(destination);
    }

    // Restores the saved destination, and the hex its route starts at, by sector abbreviation and hex,
    // like the selected world.
    restoreDestination() {
        if (this.readOnly) return;
        const saved = loadMapDestination();
        const resolve = place => {
            const sector = place ? this.sectors.find(s => s.abbreviation === place.sector) : null;
            const location = place ? parseHex(place.hex) : null;
            return sector && location ? { sector, column: sector.col * 32 + location.column - 1, row: sector.row * 40 + location.row - 1 } : null;
        };
        const target = resolve(saved), from = target ? resolve(saved.from) : null;
        this.destination = target ? { ...hexCenter(target.column, target.row), key: `${target.sector.abbreviation}/${saved.hex}` } : null;
        this.destinationOrigin = from ? { column: from.column, row: from.row } : null;
        this.planDestination();
    }

    saveWorldSelection(sector, hex) {
        if (this.readOnly || this.disposed) return;
        try {
            if (sector == null) localStorage.removeItem(SELECTION_STORAGE_KEY);
            else localStorage.setItem(SELECTION_STORAGE_KEY, JSON.stringify({ sector, hex }));
        } catch { /* World selection remains usable without browser storage. */ }
    }

    loadWorldSelection() {
        if (this.readOnly || this.disposed) return null;
        try {
            const saved = JSON.parse(localStorage.getItem(SELECTION_STORAGE_KEY) ?? "null");
            return typeof saved?.sector === "string" && saved.sector.length > 0
                && typeof saved.hex === "string" && parseHex(saved.hex) ? saved : null;
        } catch { return null; }
    }

    restoreSelection(abbreviation, hex) {
        if (this.disposed || !this.viewport) return false;
        const sector = this.sectors.find(sector => sector.abbreviation === abbreviation);
        const location = parseHex(hex);
        if (!sector || !location) return false;
        const point = hexCenter(sector.col * 32 + location.column - 1,
            sector.row * 40 + location.row - 1);
        this.selected = { ...point, key: abbreviation + "/" + hex };
        this.lastView = "";
        this.update();
        return true;
    }

    focusWorld(abbreviation, hex) {
        if (this.disposed || !this.viewport) return false;
        const sector = this.sectors.find(sector => sector.abbreviation === abbreviation);
        const location = parseHex(hex);
        if (!sector || !location) return false;
        const point = hexCenter(sector.col * 32 + location.column - 1,
            sector.row * 40 + location.row - 1);
        this.selected = { ...point, key: abbreviation + "/" + hex };
        this.clearDestinationIfSelected();
        return this.panToPoint(point);
    }

    focusRegion(abbreviation, letter = null) {
        if (this.disposed || !this.viewport) return false;
        const sector = this.sectors.find(sector => sector.abbreviation === abbreviation);
        if (!sector || (letter !== null && !/^[A-P]$/.test(letter))) return false;
        let x = MAP_PADDING + sector.col * SECTOR_WIDTH;
        let y = MAP_PADDING + sector.row * SECTOR_HEIGHT;
        if (letter === null) {
            x += SECTOR_WIDTH / 2;
            y += SECTOR_HEIGHT / 2;
        } else {
            const index = letter.charCodeAt(0) - 65;
            x += (index % 4 + .5) * SECTOR_WIDTH / 4;
            y += (Math.floor(index / 4) + .5) * SECTOR_HEIGHT / 4;
        }
        this.selected = null;
        return this.panToPoint({ x, y });
    }

    panToPoint(point) {
        // Replace any previous flight and stop drag momentum before search navigation.
        this.viewport.plugins.remove("animate");
        this.viewport.plugins.get("decelerate")?.reset();
        // Permit edge worlds to sit at the centre even when the atlas fits the viewport.
        this.allowEdgeCentering = true;
        this.updatePanBounds();
        if (globalThis.matchMedia?.("(prefers-reduced-motion: reduce)").matches) {
            this.viewport.moveCenter(point.x, point.y);
            this.saveView();
        } else {
            this.viewport.animate({ time: 650, position: point, ease: "easeInOutSine",
                callbackOnComplete: () => {
                    if (this.disposed) return;
                    this.lastView = "";
                    this.saveView();
                } });
        }
        this.lastView = "";
        this.update();
        return true;
    }

    updatePointerLocation() {
        if (this.readOnly) return;
        this.publishPresentationPointer();
        if (this.disposed || !this.viewport || (!this.pointerPosition && !this.pointerLocationKey)) return;
        let sectorName = null, subsectorName = null;
        if (this.pointerPosition) {
            const bounds = this.app.canvas.getBoundingClientRect();
            const px = (this.pointerPosition.x - bounds.left) * this.host.clientWidth / bounds.width;
            const py = (this.pointerPosition.y - bounds.top) * this.host.clientHeight / bounds.height;
            const point = this.viewport.toWorld(px, py);
            const hex = findHex(point.x, point.y);
            const sector = this.sectors.find(s => s.col === hex.sectorColumn && s.row === hex.sectorRow);
            if (sector) {
                sectorName = sector.name;
                const index = Math.floor((hex.row - 1) / 10) * 4 + Math.floor((hex.column - 1) / 8);
                const letter = String.fromCharCode(65 + index);
                const subsector = sector.subsectors.find(s => s.letter === letter);
                subsectorName = subsector?.name || letter;
            }
        }
        const key = JSON.stringify([sectorName, subsectorName]);
        if (this.pointerLocationKey === key) return;
        this.pointerLocationKey = key;
        this.callback.invokeMethodAsync("SetPointerLocation", sectorName, subsectorName)
            .catch(error => { if (!this.disposed) console.warn("Pointer location update failed", error); });
    }

    async selectWorld(event) {
        if (this.readOnly) return;
        // A double-click selects the system, then opens its Orrery. A third click starts afresh.
        const click = { time: event.timeStamp, x: event.clientX, y: event.clientY };
        const open = isDoubleClick(this.lastClick, click);
        this.lastClick = open ? null : click;
        const bounds = this.app.canvas.getBoundingClientRect();
        let point = this.viewport.toWorld((event.clientX - bounds.left) * this.host.clientWidth / bounds.width,
            (event.clientY - bounds.top) * this.host.clientHeight / bounds.height);
        let nearest, distance = Math.max(4, this.viewport.scale.x * .13);
        for (const world of this.visibleWorlds ?? []) {
            const d = Math.hypot(point.x - world.x, point.y - world.y) * this.viewport.scale.x;
            if (d < distance) { nearest = world; distance = d; }
        }
        if (nearest) point = nearest;
        const hex = findHex(point.x, point.y);
        const column = hex.sectorColumn * 32 + hex.column - 1, row = hex.sectorRow * 40 + hex.row - 1;
        this.selected = { ...hexCenter(column, row), key: nearest?.key };
        this.clearDestinationIfSelected();
        this.lastView = "";
        try {
            await this.callback.invokeMethodAsync("SelectHex", this.overview.minSectorX + hex.sectorColumn,
                this.overview.minSectorY + hex.sectorRow, hex.column, hex.row);
            if (open && !this.disposed) await this.callback.invokeMethodAsync("OpenWorld");
        } catch (error) { if (!this.disposed) console.warn("World selection failed", error); }
    }

    startPresentation() {
        if (!this.readOnly) {
            this.session = presentationSession();
            if (this.presentationLink)
                this.detachCastWindow = attachCastWindow(this.presentationLink,this.session,false);
        }
        this.presentation = connectPresentation({ session: this.session, readOnly: this.readOnly,
            onState: state => this.applyPresentation(state),
            onPointer: point => { this.presentedPointer = point; this.drawPresentationPointer(); } });
        if (!this.readOnly) this.publishPresentation();
    }

    publishPresentation() {
        if (this.readOnly || !this.presentation || !this.viewport) return;
        const offsetX = this.overview.minSectorX * SECTOR_WIDTH;
        const offsetY = this.overview.minSectorY * SECTOR_HEIGHT;
        const { x, y } = this.viewport.center;
        const marked = hex => hex ? { x: hex.x + offsetX, y: hex.y + offsetY, key: hex.key ?? null } : null;
        const centre = hex => { const point = hexCenter(hex.column, hex.row); return { x: point.x + offsetX, y: point.y + offsetY }; };
        // A route plan is cast only past the ship's jump range: the range, up to ROUTE_OPTIONS
        // routes as absolute hex centres, and how many routes share the fewest jumps.
        const plan = value => ({ jump: value.jump, routes: value.routes.map(route => route.map(centre)), count: value.count });
        const destinationRoute = this.destination && this.destinationRoute
            ? { from: centre(this.destinationRoute.from), to: centre(this.destinationRoute.to), ...plan(this.destinationRoute) } : null;
        this.presentation.publish({ version: 1, x: x + offsetX, y: y + offsetY, zoom: this.viewport.scale.x,
            selected: marked(this.selected), destination: marked(this.destination),
            measure: this.measure ? { from: centre(this.measure.origin), to: centre(this.measure.target),
                ...(this.measureRoute ? plan(this.measureRoute) : {}) } : null,
            destinationRoute });
    }

    applyPresentation(state) {
        if (this.disposed) return;
        this.presentationState = state;
        const offsetX = this.overview.minSectorX * SECTOR_WIDTH;
        const offsetY = this.overview.minSectorY * SECTOR_HEIGHT;
        this.viewport.setZoom(state.zoom, true);
        this.viewport.moveCenter(state.x - offsetX, state.y - offsetY);
        this.selected = state.selected ? { ...state.selected,
            x: state.selected.x - offsetX, y: state.selected.y - offsetY } : null;
        this.destination = state.destination ? { ...state.destination,
            x: state.destination.x - offsetX, y: state.destination.y - offsetY } : null;
        const hex = point => globalHex(point.x - offsetX, point.y - offsetY);
        this.measure = state.measure ? { origin: hex(state.measure.from), target: hex(state.measure.to) } : null;
        const plan = value => ({ jump: value.jump, routes: value.routes.map(route => route.map(hex)), count: value.count });
        this.measureRoute = state.measure?.jump ? plan(state.measure) : null;
        const destinationRoute = state.destinationRoute;
        this.destinationRoute = destinationRoute
            ? { from: hex(destinationRoute.from), to: hex(destinationRoute.to), ...plan(destinationRoute) } : null;
        this.updatePresentationSelection();
        this.drawPresentationPointer();
        this.lastView = "";
        this.update();
    }

    updatePresentationSelection() {
        if (!this.readOnly) return;
        const key = this.selected ? JSON.stringify([this.selected.x, this.selected.y, this.selected.key]) : "none";
        if (key === this.presentationSelectionKey) return;
        this.presentationSelectionKey = key;
        let result;
        if (this.selected) {
            const hex = findHex(this.selected.x, this.selected.y);
            result = this.callback.invokeMethodAsync("SelectHex", this.overview.minSectorX + hex.sectorColumn,
                this.overview.minSectorY + hex.sectorRow, hex.column, hex.row);
        } else result = this.callback.invokeMethodAsync("ClearPresentationSelection");
        result.catch(error => { if (!this.disposed) console.warn("Presentation world details update failed", error); });
    }

    publishPresentationPointer() {
        if (this.disposed || this.readOnly || !this.presentation || !this.viewport) return;
        let point = null;
        if (this.pointerPosition) {
            const bounds = this.app.canvas.getBoundingClientRect();
            if (bounds.width > 0 && bounds.height > 0) {
                const x = (this.pointerPosition.x - bounds.left) * this.host.clientWidth / bounds.width;
                const y = (this.pointerPosition.y - bounds.top) * this.host.clientHeight / bounds.height;
                if (x >= 0 && y >= 0 && x <= this.host.clientWidth && y <= this.host.clientHeight) {
                    const world = this.viewport.toWorld(x, y);
                    point = { x: world.x + this.overview.minSectorX * SECTOR_WIDTH,
                        y: world.y + this.overview.minSectorY * SECTOR_HEIGHT };
                }
            }
        }
        const key = JSON.stringify(point);
        if (key === this.publishedPointerKey) return;
        this.publishedPointerKey = key;
        this.presentation.publishPointer(point);
    }

    drawPresentationPointer() {
        const marker = this.presentationPointer;
        if (!marker) return;
        const point = this.presentedPointer;
        if (!point || !this.viewport) { marker.hidden = true; return; }
        const x = (point.x - this.overview.minSectorX * SECTOR_WIDTH - this.viewport.left) * this.viewport.scale.x;
        const y = (point.y - this.overview.minSectorY * SECTOR_HEIGHT - this.viewport.top) * this.viewport.scale.y;
        marker.hidden = x < 0 || y < 0 || x > this.host.clientWidth || y > this.host.clientHeight;
        marker.style.left = `${x}px`;
        marker.style.top = `${y}px`;
    }

    saveView() {
        if (!this.viewport || this.readOnly) return;
        this.publishPresentation();
        try {
            const { x, y } = this.viewport.center;
            localStorage.setItem(VIEW_STORAGE_KEY, JSON.stringify({ x, y, zoom: this.viewport.scale.x }));
        } catch { /* Map navigation remains usable without browser storage. */ }
    }

    restoreView() {
        try {
            const saved = JSON.parse(localStorage.getItem(VIEW_STORAGE_KEY) ?? "null");
            if (!saved || ![saved.x, saved.y, saved.zoom].every(Number.isFinite)) return false;
            this.viewport.setZoom(Math.min(MAX_ZOOM, Math.max(this.fitZoom, saved.zoom)), true);
            this.viewport.moveCenter(Math.max(0, Math.min(this.worldW, saved.x)), Math.max(0, Math.min(this.worldH, saved.y)));
            return true;
        } catch { return false; }
    }

    dispose() {
        if (this.disposed) return;
        this.disposed = true;
        this.saveView();
        this.presentation?.close();
        this.detachCastWindow?.();
        this.abort.abort();
        this.removeClickObserver?.();
        if (this.app?.canvas) {
            this.app.canvas.removeEventListener("pointermove", this.onPointerMove);
            this.app.canvas.removeEventListener("pointerleave", this.onPointerLeave);
            this.app.canvas.removeEventListener("pointercancel", this.onPointerLeave);
            if (this.onMeasureDown) {
                this.app.canvas.removeEventListener("pointerdown", this.onMeasureDown);
                this.app.canvas.removeEventListener("pointermove", this.onMeasureMove);
                for (const name of ["pointerup", "pointercancel", "lostpointercapture"])
                    this.app.canvas.removeEventListener(name, this.onMeasureEnd);
                this.app.canvas.removeEventListener("contextmenu", this.onContextMenu);
            }
        }
        this.measure = null;
        this.measureRoute = null;
        globalThis.removeEventListener("blur", this.onPointerLeave);
        globalThis.removeEventListener("pagehide", this.onPointerLeave);
        document.removeEventListener("visibilitychange", this.onVisibilityChange);
        this.presentationPointer?.remove();
        this.routeListsElement?.remove();
        this.destinationRoute = null;
        this.resizeObserver?.disconnect();
        for (const entry of this.sectorCache.values()) entry.controller.abort();
        this.sectorCache.clear();
        if (this.app?.renderer) this.app.destroy(true, { children: true });
        for (const texture of this.textures.values()) texture.destroy(true);
        this.textures.clear(); this.markers.length = this.labels.length = 0;
    }
}
