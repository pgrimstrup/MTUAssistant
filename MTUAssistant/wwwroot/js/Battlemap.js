import { fogKey, fogCells, fogVisible, paintFog, fogRectangles, fogPublicState, fogStrokeMode, fogBrushSizes, stepFogBrush, fogEqual, fogGradientSamples, fogGradientField } from './FogOfWar.js';
import { polygonColour, polygonStyle, polygonClickSlop, polygonHitPixels, samePolygonPoint, validPolygons, polygonSnap, addPolygonPoint, polygonAt } from './Polygons.js';
import { visibleSquares, sightRangeSquares } from './LineOfSight.js';
import { DescriptionDialog, playerDescription } from './CombatDescription.js';
import { automaticMoveRange } from './AutomaticMovement.js';
import { movementGeometry, weaponRangeBand, measureGeometry, measureLabel, measureCell } from './MovementIndicators.js';
import { attachCastWindow } from './CastWindow.js';
import { presentationSession } from './PresentationSync.js';
import { createRingTextures, destroyRingTextures, ringRotation, ringSpriteScale, selectionRingPlacements, RING_OUTER_EXTENTS, RING_SPEEDS, RING_TINTS } from './SelectionRings.js';
import { connectBattlemapPresentation, castProblemMessage, playerScene, playerMeasure, playerTokens, playerCombatants, playerMovementRanges, playerMovementTrails, playerTargetSelection } from './BattlemapPresentationSync.js';
export function fitView(width, height, imageWidth, imageHeight) {
    const scale = Math.min(width / imageWidth, height / imageHeight);
    return { x: (width - imageWidth * scale) / 2, y: (height - imageHeight * scale) / 2, scale };
}
export function zoomView(view, factor, point, min, max) {
    const scale = Math.max(min, Math.min(max, view.scale * factor));
    return { x: point.x - (point.x - view.x) * scale / view.scale,
        y: point.y - (point.y - view.y) * scale / view.scale, scale };
}
export function restoreView(saved, width, height, imageWidth, imageHeight) {
    if (!saved || ![saved.x, saved.y, saved.scale, saved.width, saved.height].every(Number.isFinite)
        || saved.scale <= 0 || saved.imageWidth !== imageWidth || saved.imageHeight !== imageHeight) return null;
    return { x: saved.x + (width - saved.width) / 2, y: saved.y + (height - saved.height) / 2, scale: saved.scale };
}
export function snapToken(x, y, size, imageWidth, imageHeight) {
    return { column:Math.max(0, Math.min(Math.floor((imageWidth-size)/size), Math.round(x/size))),
        row:Math.max(0, Math.min(Math.floor((imageHeight-size)/size), Math.round(y/size))) };
}
export function tokenInitials(name) {
    return String(name ?? '').trim().split(/\s+/).filter(Boolean).slice(0,2)
        .map(word => Array.from(word)[0]).join('').toUpperCase() || '?';
}
export function drawFallbackToken(canvas, name, isNpc) {
    // Rasterize at a fixed resolution, independent of a potentially tiny map grid.
    const context = canvas.getContext('2d');
    const size = canvas.width, centre = size/2;
    context.clearRect(0,0,size,size);
    context.beginPath(); context.arc(centre,centre,size*.46,0,Math.PI*2);
    context.fillStyle = isNpc ? '#8b493c' : '#284f86'; context.fill();
    context.strokeStyle = '#ffffff'; context.lineWidth = size*.025; context.stroke();
    const initials = tokenInitials(name);
    let fontSize = size*.3;
    context.font = `bold ${fontSize}px Arial, sans-serif`;
    const width = context.measureText(initials).width;
    if (width > size*.76) {
        fontSize *= size*.76/width;
        context.font = `bold ${fontSize}px Arial, sans-serif`;
    }
    context.fillStyle = '#ffffff'; context.textAlign = 'center'; context.textBaseline = 'middle';
    context.fillText(initials,centre,centre);
    return initials;
}
export async function createBattlemap(host, url, scene, key, tokens = [], callback = null, options = {}, presentationLink = null) {
    const map = new Battlemap(host, scene, key);
    map.callback = callback; map.readOnly = !!options.readOnly;
    map.revealedFog = options.fog == null ? null : new Set(options.fog.map(c=>fogKey(c.column,c.row)));
    map.fogHistory = []; map.fogBrush = 3;
    // Polygons are GM-only, so a read-only presentation map never holds any.
    if (!map.readOnly && validPolygons(options.polygons)) map.polygons = options.polygons.map(polygon => ({points:polygon.points.map(({x,y}) => ({x,y})),active:polygon.active !== false}));
    // The scene's Ambient Light in metres, for line-of-sight fog. The player view never reveals fog itself.
    if (!map.readOnly) map.ambientSight = Number(options.ambientSight) > 0 ? Number(options.ambientSight) : 0;
    try { await map.start(url); await Promise.all(tokens.filter(t => t.column != null && t.row != null).map(token => map.upsertToken(token))); if (presentationLink) map.attachPresentation(presentationLink); return map; }
    catch (error) { await map.dispose(); throw error; }
}
export class Battlemap {
    constructor(host, scene, key) {
        Object.assign(this, { host, scene, key: 'mtu.battlemap.' + key });
        this.disposed = false;
        this.characterTokens = new Map();
        this.pendingSaves = new Set();
        this.automaticMoveQueue = Promise.resolve();
        this.movementTrails = new Map(); this.movementLabels = new Map(); this.movementEpoch = 0;
        this.polygons = []; this.polygonHistory = []; this.polygonDraft = null; this.polygonCursor = null;
    }
    async start(url) {
        if (!globalThis.PIXI) await new Promise((resolve, reject) => {
            const script = document.createElement('script');
            script.src = new URL('lib/pixi/pixi.min.js', document.baseURI).href;
            script.onload = resolve;
            script.onerror = () => { script.remove(); reject(Error('Unable to load PixiJS.')); };
            document.head.appendChild(script);
        });
        this.image = new Image(); this.image.alt = this.scene.name; this.image.draggable = false;
        await new Promise((resolve, reject) => {
            this.image.onload = resolve; this.image.onerror = () => reject(Error('Unable to load scene background.'));
            this.image.src = new URL(url, document.baseURI).href;
        });
        this.imageWidth = this.image.naturalWidth; this.imageHeight = this.image.naturalHeight;
        if (!this.imageWidth || !this.imageHeight) throw Error('Empty scene background.');
        this.width = this.host.clientWidth; this.height = this.host.clientHeight;
        this.app = new PIXI.Application();
        await this.app.init({width:this.width,height:this.height,background:0x080c14,
            antialias:true,autoDensity:true,resolution:Math.min(window.devicePixelRatio || 1,2)});
        this.initialized = true;
        this.app.canvas.draggable = false;
        this.app.canvas.setAttribute('aria-label', this.scene.name + ' battlemap');
        this.host.replaceChildren(this.app.canvas);
        if (this.readOnly) {
            this.presentationPointer = document.createElement('div');
            this.presentationPointer.className = 'presentation-pointer';
            this.presentationPointer.setAttribute('aria-hidden','true');
            this.presentationPointer.hidden = true;
            this.host.appendChild(this.presentationPointer);
        }
        this.world = new PIXI.Container();
        this.background = new PIXI.Container();
        this.tokens = new PIXI.Container();
        this.fog = new PIXI.Container();
        this.fogGraphics = new PIXI.Graphics(); this.fog.addChild(this.fogGraphics);
        this.rangeGraphics = new PIXI.Graphics();
        this.grid = new PIXI.Graphics();
        this.movementOverlay = new PIXI.Container();
        this.movementStroke = new PIXI.Graphics(); this.movementOverlay.addChild(this.movementStroke);
        this.ringLayer = new PIXI.Container();
        this.ringTextures = createRingTextures(PIXI, this.app.renderer);
        this.measureOverlay = new PIXI.Container();
        this.measureGraphics = new PIXI.Graphics();
        this.measureLabelBackground = new PIXI.Graphics();
        this.measureLabelText = new PIXI.Text({text:'',style:{fontFamily:'Arial',fontSize:14,fontWeight:'bold',fill:0xffffff}});
        this.measureLabel = new PIXI.Container(); this.measureLabel.addChild(this.measureLabelBackground,this.measureLabelText); this.measureLabel.visible = false;
        this.measureOverlay.addChild(this.measureGraphics,this.measureLabel);
        // GM-only polygons sit above the fog so they stay readable over hidden squares.
        this.polygonGraphics = new PIXI.Graphics();
        this.world.addChild(this.background);
        this.app.stage.addChild(this.world, this.grid, this.rangeGraphics, this.movementOverlay, this.ringLayer, this.tokens, this.fog, this.polygonGraphics, this.measureOverlay);
        this.placementPreview = new PIXI.Graphics();
        this.tokens.addChild(this.placementPreview);
        this.tiles = new Map();
        this.overviewScale = Math.min(1,2048/Math.max(this.imageWidth,this.imageHeight));
        const canvas = document.createElement('canvas');
        canvas.width = Math.max(1,Math.round(this.imageWidth*this.overviewScale));
        canvas.height = Math.max(1,Math.round(this.imageHeight*this.overviewScale));
        canvas.getContext('2d').drawImage(this.image,0,0,canvas.width,canvas.height);
        this.overviewTexture = PIXI.Texture.from(canvas);
        const overview = new PIXI.Sprite(this.overviewTexture);
        overview.width = this.imageWidth; overview.height = this.imageHeight;
        this.background.addChild(overview);
        let saved; try { saved = JSON.parse(sessionStorage.getItem(this.key) ?? 'null'); } catch { }
        this.view = restoreView(saved, this.width, this.height, this.imageWidth, this.imageHeight)
            ?? fitView(this.width, this.height, this.imageWidth, this.imageHeight);
        this.drawFog();
        this.apply();
        this.ringTime = 0;
        this.reducedMotion = globalThis.matchMedia?.('(prefers-reduced-motion: reduce)') ?? null;
        this.animateTurn = ticker => {
            this.ringTime += ticker.deltaMS;
            this.advancePan(ticker.deltaMS);
            this.drawSelectionRings();
        };
        this.app.ticker.add(this.animateTurn);
        this.down = event => {
            if (this.readOnly || this.dragging || this.targetDrag || this.measure || this.fogStroke || this.fogSaving) return;
            // Polygon mode takes the pointer, except while a token is being placed.
            if (this.polygonMode && !this.placement) { this.polygonDown(event); return; }
            // Shift-drag clears fog and Ctrl-drag sets it; the mode is fixed when the stroke starts.
            const fogMode = event.button === 0 && !this.placement && this.revealedFog != null ? fogStrokeMode(event) : null;
            if (fogMode) {
                const point=this.pointerWorld(event);
                if (!this.fogPointInside(point)) return;
                event.preventDefault(); this.cancelPan();
                this.fogStroke={id:event.pointerId,before:new Set(this.revealedFog),last:null,reveal:fogMode === 'clear'};
                this.host.setPointerCapture(event.pointerId); this.paintFogAt(event); return;
            }
            if (event.button === 2) {
                // Combatant targeting takes priority; otherwise right-drag measures.
                if (!this.targetingContext || this.placement || this.targetSavePending) { this.beginMeasure(event); return; }
                event.preventDefault(); this.cancelPan();
                this.targetDrag = {id:event.pointerId,context:this.targetingContext};
                this.host.setPointerCapture(event.pointerId); this.previewTarget(event); return;
            }
            if (event.button !== 0) return;
            event.preventDefault();
            this.cancelPan();
            const point = this.pointerWorld(event);
            if (this.placement) {
                if (point.x < 0 || point.y < 0 || point.x >= this.imageWidth || point.y >= this.imageHeight) return;
                const instanceId = this.placement;
                const cell = snapToken(point.x-this.scene.gridSize/2, point.y-this.scene.gridSize/2,
                    this.scene.gridSize, this.imageWidth, this.imageHeight);
                this.cancelPlacement();
                this.trackSave((async () => {
                    const token = await this.callback.invokeMethodAsync('PlaceToken', instanceId, cell.column, cell.row);
                    if (token && !this.disposed) await this.upsertToken(token);
                })());
                return;
            }
            const token = this.hitToken(point);
            if (token?.saving || (token && this.pendingSaves.size > 0)) return;
            this.dragging = token ? { id:event.pointerId, token, column:token.column, row:token.row,
                offsetX:point.x-token.column*this.scene.gridSize, offsetY:point.y-token.row*this.scene.gridSize }
                : { id:event.pointerId, x:event.clientX, y:event.clientY, press:{x:event.clientX,y:event.clientY} };
            if (token) { this.dragging.previousTrail = this.movementTrails.get(token.id); this.dragging.movementEpoch = this.movementEpoch; }
            this.host.setPointerCapture(event.pointerId);
        };
        this.move = event => {
            if (this.readOnly) return;
            this.pointerPosition = {clientX:event.clientX,clientY:event.clientY};
            this.publishPresentationPointer();
            const point = this.pointerWorld(event);
            if (this.fogStroke) { if(this.fogStroke.id === event.pointerId) this.paintFogAt(event); return; }
            if (this.targetDrag) { if (this.targetDrag.id === event.pointerId) this.previewTarget(event); return; }
            if (this.measure) { if (this.measure.id === event.pointerId) this.updateMeasure(event); return; }
            if (!this.dragging) {
                const token = this.hitToken(point);
                this.host.title = token?.name ?? '';
                this.hoverToken = token != null;
                this.hoverPolygon = !token && this.polygonUnder(point) >= 0;
                this.updateCursor(event);
                if (this.placement) this.previewPlacement(point);
                if (this.polygonMode) this.polygonHover(point);
                return;
            }
            if (this.dragging.id !== event.pointerId) return;
            if (this.dragging.polygonClick && !this.polygonDragStarted(event)) return;
            this.pressMoved(event);
            if (this.dragging.token) {
                const cell = snapToken(point.x-this.dragging.offsetX, point.y-this.dragging.offsetY,
                    this.scene.gridSize, this.imageWidth, this.imageHeight);
                if (cell.column !== this.dragging.token.column || cell.row !== this.dragging.token.row)
                    this.previewAutomaticMovement(this.dragging,cell.column,cell.row);
                this.positionToken(this.dragging.token, cell.column, cell.row);
                return;
            }
            this.view.x += event.clientX - this.dragging.x; this.view.y += event.clientY - this.dragging.y;
            this.dragging.x = event.clientX; this.dragging.y = event.clientY; this.apply();
        };
        this.up = event => {
            if (this.measure?.id === event.pointerId) { this.cancelMeasure(); return; }
            if (this.fogStroke?.id === event.pointerId) {
                if(event.type === 'pointerup' && event.button === 0) {
                    this.paintFogAt(event);
                    const stroke=this.fogStroke; this.fogStroke=null;
                    if(this.host.hasPointerCapture(event.pointerId))this.host.releasePointerCapture(event.pointerId);
                    this.trackSave(this.saveFogEdit(stroke.before));
                } else this.cancelFogStroke();
                return;
            }
            if (this.targetDrag?.id === event.pointerId) {
                const drag = this.targetDrag;
                if (event.type === 'pointerup') this.previewTarget(event);
                const target = this.targetDrag?.target;
                this.cancelTargetDrag();
                if (event.type === 'pointerup' && event.button === 2 && target) {
                    this.targetSavePending = true;
                    this.callback.invokeMethodAsync('SelectMapTarget',drag.context.actorId,drag.context.round,drag.context.slot,target.id)
                        .catch(error => console.warn('Unable to select target.',error))
                        .finally(() => { this.targetSavePending = false; });
                }
                return;
            }
            if (this.dragging?.id !== event.pointerId) return;
            const drag = this.dragging;
            this.dragging = null;
            if (this.host.hasPointerCapture(event.pointerId)) this.host.releasePointerCapture(event.pointerId);
            // A press that never became a pan is a click: it adds a point in Polygon mode, and otherwise
            // opens or closes the polygon under the pointer.
            if (event.type === 'pointerup' && event.button === 0) {
                if (drag.polygonClick) this.polygonClick(event);
                else if (drag.press) this.togglePolygonAt(event);
            }
            if (!drag.token) return;
            if (event.type !== 'pointerup') {
                this.restoreMovementTrail(drag); this.positionToken(drag.token, drag.column, drag.row);
                if (drag.automaticMove) {
                    drag.token.saving=true;
                    this.trackSave(this.automaticMoveQueue.catch(()=>{}).then(()=>this.callback.invokeMethodAsync('CancelAutomaticMove',drag.token.id,drag.automaticMove.context.round))
                        .finally(()=>{drag.token.saving=false;this.clearAutomaticMovementPreview();}));
                }
                return;
            }
            if (drag.column === drag.token.column && drag.row === drag.token.row && !drag.automaticMove) return;
            drag.token.saving = true;
            this.trackSave((async () => {
                let saved = false;
                try { await this.automaticMoveQueue.catch(()=>{}); saved = await this.callback.invokeMethodAsync('MoveToken', drag.token.id, drag.token.column, drag.token.row, drag.automaticMove?.context.round ?? null, drag.automaticMove?.context.column ?? null, drag.automaticMove?.context.row ?? null); }
                finally {
                    if (!this.disposed && this.characterTokens.get(drag.token.id) === drag.token) {
                        if (!saved) { this.restoreMovementTrail(drag); this.positionToken(drag.token, drag.column, drag.row); }
                        drag.token.saving = false;
                        this.clearAutomaticMovementPreview();
                        this.revealSight();
                    }
                }
            })());
        };
        this.wheel = event => {
            event.preventDefault(); if (this.readOnly) return;
            if (!this.placement && !this.polygonMode && this.revealedFog != null && fogStrokeMode(event)) { this.wheelFogBrush(event); return; }
            this.fogWheelDelta = 0;
            const bounds = this.host.getBoundingClientRect();
            this.zoom(Math.exp(-event.deltaY * .0015), { x:event.clientX-bounds.left, y:event.clientY-bounds.top });
        };
        // Right-drag targets or measures, so the browser menu never opens over the GM map.
        this.contextMenu = event => { if (!this.readOnly) event.preventDefault(); };
        this.host.addEventListener('contextmenu',this.contextMenu);
        this.pointerLeave = () => { this.cancelFogStroke(); this.cancelTargetDrag(); this.cancelMeasure(); this.polygonHover(null); this.pointerPosition = null; this.publishPresentationPointer(); };
        this.visibilityChange = () => { if (document.hidden) this.pointerLeave(); };
        this.modifierKey = event => {
            if (event.type === 'keydown' && event.key === 'Escape') this.cancelPolygonDraft();
            if (this.pointerPosition) this.updateCursor(event);
        };
        globalThis.addEventListener('keydown',this.modifierKey);
        globalThis.addEventListener('keyup',this.modifierKey);
        this.host.addEventListener('pointerleave',this.pointerLeave);
        this.host.addEventListener('pointercancel',this.pointerLeave);
        globalThis.addEventListener('blur',this.pointerLeave);
        globalThis.addEventListener('pagehide',this.pointerLeave);
        document.addEventListener('visibilitychange',this.visibilityChange);
        this.preventDrag = event => event.preventDefault();
        this.host.addEventListener('dragstart',this.preventDrag);
        this.host.addEventListener('selectstart',this.preventDrag);
        this.doubleClick = event => { void this.selectTokenAt(event); };
        this.host.addEventListener('dblclick', this.doubleClick);
        this.host.addEventListener('pointerdown', this.down);
        this.host.addEventListener('pointermove', this.move);
        this.host.addEventListener('pointerup', this.up);
        this.host.addEventListener('pointercancel', this.up);
        this.host.addEventListener('lostpointercapture', this.up);
        this.host.addEventListener('wheel', this.wheel, { passive:false });
        this.resizeObserver = new ResizeObserver(() => {
            const width = this.host.clientWidth, height = this.host.clientHeight;
            if (!width || !height || this.disposed) return;
            this.cancelPan();
            this.view.x += (width - this.width) / 2; this.view.y += (height - this.height) / 2;
            this.width = width; this.height = height; this.app.renderer.resize(width,height); this.apply();
        });
        this.resizeObserver.observe(this.host);
    }
    pointerWorld(event) {
        const rect = this.host.getBoundingClientRect();
        return { x:(event.clientX-rect.left-this.host.clientLeft-this.view.x)/this.view.scale,
            y:(event.clientY-rect.top-this.host.clientTop-this.view.y)/this.view.scale };
    }
    async selectTokenAt(event) {
        if (this.readOnly || this.disposed || this.placement || this.polygonMode || fogStrokeMode(event) || this.fogSaving || !this.callback || event.button !== 0) return;
        const token = this.hitToken(this.pointerWorld(event));
        if (!token) return;
        event.preventDefault();
        try {
            await this.flushTokenMoves();
            if (!this.disposed) await this.callback.invokeMethodAsync('SelectMapToken',token.id);
        } catch (error) { if (!this.disposed) console.warn('Unable to select the battlemap token.',error); }
    }
    tokenDisplaySize() {
        const scale=this.view?.scale > 0 ? this.view.scale : 1;
        return Math.max(this.scene.gridSize,36/scale);
    }
    layoutToken(token) {
        const cell=this.scene.gridSize, size=this.tokenDisplaySize(), offset=(cell-size)/2;
        if (token.fallback) {
            token.fallback.width=token.fallback.height=size;
            token.fallback.position?.set(offset,offset);
        }
        if (token.imageSprite) {
            const aspect=token.imageAspect ?? 1;
            token.imageSprite.width=size*Math.min(1,aspect);
            token.imageSprite.height=size*Math.min(1,1/aspect);
            token.imageSprite.position.set((cell-token.imageSprite.width)/2,(cell-token.imageSprite.height)/2);
        }
    }
    hitToken(point) {
        const cell=this.scene.gridSize, half=this.tokenDisplaySize()/2;
        const distance=token=>Math.hypot(point.x-(token.column+.5)*cell,point.y-(token.row+.5)*cell);
        return [...this.characterTokens.values()].reverse().filter(token=>
            Math.abs(point.x-(token.column+.5)*cell)<=half && Math.abs(point.y-(token.row+.5)*cell)<=half)
            .sort((a,b)=>distance(a)-distance(b))[0];
    }
    positionToken(token, column, row) {
        if (this.combatMode && this.dragging?.token === token && this.dragging.movementEpoch === this.movementEpoch) {
            const origin=this.dragging.automaticMove?.context;
            this.updateMovementTrail(token, origin?.column ?? this.dragging.column, origin?.row ?? this.dragging.row, column, row);
        }
        token.column = column; token.row = row;
        token.container.position.set(column*this.scene.gridSize, row*this.scene.gridSize);
        this.drawMovementIndicators(); this.drawSelectionRings();
        this.publishPresentation();
    }
    clearAutomaticMovementPreview() {
        this.automaticMovePreview=null;
        this.drawMovementRanges();
        this.publishPresentation();
    }
    previewAutomaticMovement(drag,column,row) {
        if (this.readOnly || !this.combatMode || drag.movementEpoch !== this.movementEpoch || !this.automaticMoveContext || this.automaticMoveContext.id !== drag.token.id) return;
        if (!drag.automaticMove) {
            const context=this.automaticMoveContext;
            if (!context || context.id !== drag.token.id || context.id !== this.selectedId) return;
            drag.automaticMove={context:{...context},moves:null};
        }
        const session=drag.automaticMove;
        const preview=automaticMoveRange(session.context,column,row);
        if (!preview) return;
        // With no Move selected the preview hides this token's circle instead of drawing one.
        this.automaticMovePreview=preview.range ?? {id:session.context.id,hidden:true};
        this.drawMovementRanges();
        if (session.moves === preview.moves) return;
        session.moves=preview.moves;
        this.automaticMoveQueue=this.automaticMoveQueue.catch(()=>{}).then(async()=>{
            if (this.disposed || drag.movementEpoch !== this.movementEpoch) return;
            await this.callback.invokeMethodAsync('PreviewAutomaticMove',drag.token.id,column,row,session.context.round,session.context.column,session.context.row);
        });
        this.trackSave(this.automaticMoveQueue);
    }
    trackSave(promise) {
        const tracked = promise.catch(error => {
            if (!this.disposed) console.warn('Unable to save a battlemap token.', error);
        }).finally(() => this.pendingSaves.delete(tracked));
        this.pendingSaves.add(tracked);
    }
    async flushTokenMoves() { await Promise.allSettled([...this.pendingSaves]); }
    beginPlacement(characterId) {
        this.placement = characterId;
        this.host.style.cursor = 'crosshair';
    }
    cancelPlacement() {
        this.placement = null; this.placementPreview?.clear();
        this.host.style.cursor = 'grab';
    }
    previewPlacement(point) {
        this.placementPreview.clear();
        if (point.x < 0 || point.y < 0 || point.x >= this.imageWidth || point.y >= this.imageHeight) return;
        const size = this.scene.gridSize;
        const cell = snapToken(point.x-size/2, point.y-size/2, size, this.imageWidth, this.imageHeight);
        this.placementPreview.rect(cell.column*size, cell.row*size, size, size)
            .fill({color:0x70c9ff,alpha:.25}).stroke({color:0x70c9ff,width:2/this.view.scale});
    }
    async upsertToken(data) {
        if (data.column == null || data.row == null || (this.readOnly && !data.isVisible)) { this.removeToken(data.id); return; }
        this.removeToken(data.id, false);
        const size = this.scene.gridSize;
        const container = new PIXI.Container();
        const token = {...data, container};
        token.halo = new PIXI.Graphics(); container.addChild(token.halo);
        token.label = new PIXI.Container();
        token.labelBackground = new PIXI.Graphics();
        token.labelText = new PIXI.Text({text:data.name,style:{fontFamily:'Arial',fontSize:14,fill:data.isNpc ? 0xffb3b3 : 0xb3ffb3}});
        token.label.addChild(token.labelBackground,token.labelText);
        container.addChild(token.label);
        token.healthBar = new PIXI.Graphics(); container.addChild(token.healthBar);
        this.characterTokens.set(data.id, token);
        this.tokens.addChild(container);
        this.positionToken(token, data.column, data.row);
        this.refreshFallback(token);
        const fallback = token.fallback;
        container.addChildAt(fallback,1);
        this.tokenAppearance(token); this.publishPresentation();
        this.revealSight();
        if (!data.hasTokenImage) return;
        const image = new Image();
        try {
            await new Promise((resolve,reject) => {
                image.onload = resolve; image.onerror = reject;
                image.src = new URL(`api/scenes/${this.scene.campaignId}/tokens/${data.id}/image`,document.baseURI).href;
            });
            if (this.disposed || this.characterTokens.get(data.id) !== token) return;
            token.texture = PIXI.Texture.from(image);
            const sprite = new PIXI.Sprite(token.texture);
            token.imageSprite = sprite; token.imageAspect = image.naturalWidth/image.naturalHeight;
            const displaySize = this.scene.gridSize;
            const scale = displaySize/Math.max(image.naturalWidth,image.naturalHeight);
            sprite.width = image.naturalWidth*scale; sprite.height = image.naturalHeight*scale;
            sprite.position.set((displaySize-sprite.width)/2,(displaySize-sprite.height)/2);
            fallback.visible = false; container.addChildAt(sprite,2); this.tokenAppearance(token);
        } catch { /* Keep the initials marker if the character image cannot be decoded. */ }
    }
    removeToken(id, publish = true) {
        const token = this.characterTokens.get(id);
        if (!token) return;
        if (id === this.selectedId) this.cancelPan();
        if (this.dragging?.token === token) {
            const pointerId = this.dragging.id; this.dragging = null;
            if (this.host.hasPointerCapture(pointerId)) this.host.releasePointerCapture(pointerId);
        }
        token.container.destroy({children:true}); token.texture?.destroy(true); token.fallbackTexture?.destroy(true); token.filter?.destroy();
        this.characterTokens.delete(id);
        this.movementTrails.delete(id); this.drawMovementIndicators(); this.drawSelectionRings();
        if (publish) this.publishPresentation();
    }
    setCombatMode(active) {
        this.setEncounterState(active,this.selectedId,[...(this.deadIds ?? [])],this.combatRound,this.playerTracker ?? [],[...(this.tokenHealth?.values() ?? [])],this.movementRanges ?? [],this.targetIds ?? this.targetId ?? null,this.targetRange ?? null,this.actionSummary ?? null,[...(this.unconsciousIds ?? [])],this.automaticMoveContext ?? null,undefined,this.targetOrigin ?? null);
    }
    // targetOrigin: the square the attack is made from when the Move comes after it ({column,row}), else null.
    setEncounterState(active,selectedId,deadIds = [],round = 0,tracker = [],health = tracker,ranges = [],targetId = null,targetRange = null,actionSummary = null,unconsciousIds = [],automaticMoveContext = null,targetingContext = null,targetOrigin = null) {
        this.cancelTargetDrag(); this.targetingContext = targetingContext;
        const turnChanged = active === true && (!this.combatMode || selectedId !== this.selectedId || round !== this.combatRound);
        this.combatRound = round;
        this.playerTracker = playerCombatants(tracker);
        this.tokenHealth = new Map(health.map(e => [e.id,e]));
        this.combatMode = active === true;
        if (!this.combatMode || turnChanged) this.clearMovementTrails();
        if (!this.combatMode || turnChanged) this.automaticMovePreview=null;
        this.automaticMoveContext=automaticMoveContext;
        if (this.automaticMovePreview && (!automaticMoveContext || automaticMoveContext.id !== this.automaticMovePreview.id)) this.automaticMovePreview=null;
        this.movementRanges = ranges;
        this.drawMovementRanges();
        this.selectedId = selectedId;
        this.targetActorId = selectedId; this.targetIds = Array.isArray(targetId) ? targetId : targetId == null ? [] : [targetId]; this.targetId = this.targetIds[0] ?? null; this.targetRange = targetRange; this.targetOrigin = targetOrigin; this.actionSummary = actionSummary;
        this.deadIds = new Set(deadIds);
        this.unconsciousIds = new Set(unconsciousIds);
        for (const token of this.characterTokens.values()) this.tokenAppearance(token);
        this.drawMovementIndicators(); this.drawSelectionRings();
        if (!this.combatMode || turnChanged) this.cancelPan();
        if (turnChanged && !this.readOnly) this.panToToken(selectedId);
        this.publishPresentation();
        this.revealSight();
    }
    updateMovementTrail(token,fromColumn,fromRow,toColumn,toRow) {
        if (!this.combatMode || this.readOnly) return;
        const previous = this.movementTrails.get(token.id);
        const trail = {id:token.id,fromColumn:previous?.fromColumn ?? fromColumn,fromRow:previous?.fromRow ?? fromRow,toColumn,toRow,isNpc:token.isNpc};
        if (trail.fromColumn === toColumn && trail.fromRow === toRow) this.movementTrails.delete(token.id);
        else this.movementTrails.set(token.id,trail);
    }
    restoreMovementTrail(drag) {
        if (drag.movementEpoch !== this.movementEpoch) return;
        if (drag.previousTrail) this.movementTrails.set(drag.token.id,drag.previousTrail);
        else this.movementTrails.delete(drag.token.id);
    }
    resetTokenMovement(id) {
        this.movementTrails.delete(id);
        this.movementRanges=(this.movementRanges ?? []).filter(range=>range.id!==id);
        if (this.automaticMovePreview?.id===id) this.automaticMovePreview=null;
        this.drawMovementRanges();
        this.drawMovementIndicators();
        this.publishPresentation();
    }
    clearMovementTrails() { this.movementEpoch++; this.movementTrails.clear(); this.drawMovementIndicators(); }
    setMovementTrails(trails) { this.movementTrails = new Map(trails.map(t => [t.id,t])); this.drawMovementIndicators(); }
    setTargetSelection(selection) {
        this.targetActorId = selection?.actorId ?? null; this.targetIds = selection?.targetIds ?? (selection?.targetId == null ? [] : [selection.targetId]); this.targetId = this.targetIds[0] ?? null; this.targetRange = selection?.rangeProfile ?? null; this.targetOrigin = selection?.origin ?? null;
        this.drawMovementIndicators(); this.drawSelectionRings();
    }
    setFogBrush(brush) {
        if(this.readOnly) return;
        this.fogBrush=fogBrushSizes.includes(brush) ? brush : 3;
    }
    // Shift/Ctrl+wheel steps through the brush sizes. Deltas accumulate so trackpads don't skip sizes.
    wheelFogBrush(event) {
        if(this.readOnly) return;
        const delta=(event.deltaY || event.deltaX) * (event.deltaMode === 1 ? 33 : event.deltaMode === 2 ? 100 : 1);
        if(!delta) return;
        if(Math.sign(delta) !== Math.sign(this.fogWheelDelta || delta)) this.fogWheelDelta=0;
        this.fogWheelDelta=(this.fogWheelDelta || 0)+delta;
        if(Math.abs(this.fogWheelDelta)<50) return;
        const size=stepFogBrush(this.fogBrush,this.fogWheelDelta<0 ? 1 : -1);
        this.fogWheelDelta=0;
        if(size === this.fogBrush) return;
        this.fogBrush=size;
        this.callback?.invokeMethodAsync('FogBrushChanged',size)
            .catch(error => { if(!this.disposed) console.warn('Unable to update the fog brush.',error); });
    }
    updateCursor(event) {
        if (this.readOnly || this.disposed || this.dragging || this.fogStroke || this.targetDrag) return;
        const fog = !this.placement && !this.polygonMode && this.revealedFog != null && fogStrokeMode(event) != null;
        this.host.style.cursor = fog || this.placement || this.polygonMode ? 'crosshair' : this.hoverToken ? 'move' : this.hoverPolygon ? 'pointer' : 'grab';
    }
    // Turns fog on (with the saved revealed cells) or off (null) in the GM view and the player snapshot.
    setFogEnabled(cells) {
        if(this.readOnly || this.disposed) return;
        this.sightPending=false; this.cancelFogStroke();
        this.fogEpoch=(this.fogEpoch ?? 0)+1;
        this.revealedFog=cells == null ? null : new Set(cells.map(c=>fogKey(c.column,c.row)));
        this.fogHistory=[]; this.fogWheelDelta=0;
        this.drawFog(); this.publishPresentation(); this.publishPresentationPointer();
        // Fog that has just been switched on is cleared at once from what the selected Traveller can see.
        this.sightKey=null; this.revealSight();
    }
    // Line-of-sight fog (experimental). While fog is on, the squares the selected Traveller can see are cleared
    // whenever the selection, that Traveller's position or Visual Distance, the map's Ambient Light or
    // the polygons change. The Traveller sees as far as the higher of the two distances; when both are 0 nothing
    // is cleared and the GM reveals the map by hand. Seen squares stay seen: fog is never put back.
    setAmbientSight(metres) {
        if(this.readOnly || this.disposed) return;
        this.ambientSight=Number(metres) > 0 ? Number(metres) : 0;
        this.revealSight();
    }
    revealSight() {
        if(this.readOnly || this.disposed || this.revealedFog == null) return;
        const token=this.characterTokens.get(this.selectedId);
        // Only a Traveller on the map reveals fog, and only with somewhere to see to. Otherwise the last view is
        // forgotten, so coming back to the Traveller, or giving them a distance, reveals again.
        const range=token && token.isNpc === false && token.isAnimal !== true ? sightRangeSquares(this.ambientSight,token.visualDistance) : 0;
        if(!(range>0)) { this.sightKey=null; return; }
        // Not while its move is still being dragged or saved.
        if(this.dragging?.token === token || token.saving) return;
        // Reveal once per situation, so Undo fog and Ctrl+drag are not overridden straight away.
        const key=[token.id,token.column,token.row,this.scene.gridSize,range,this.polygonVersion ?? 0].join(':');
        if(key === this.sightKey) return;
        // Fog is being painted or saved: reveal as soon as that finishes.
        if(this.fogStroke || this.fogSaving) { this.sightPending=true; return; }
        this.sightKey=key;
        const size=this.scene.gridSize, before=new Set(this.revealedFog);
        // Only active polygons block sight; an inactive one is an open door.
        const solid=this.polygons.filter(polygon=>polygon.active !== false);
        for(const cell of visibleSquares(token,solid,Math.ceil(this.imageWidth/size),Math.ceil(this.imageHeight/size),range))
            this.revealedFog.add(fogKey(cell.column,cell.row));
        if(this.revealedFog.size === before.size) return;
        this.drawFog();
        // Saved like a fog stroke, so it reaches players once stored and Undo fog takes it back.
        this.trackSave(this.saveFogEdit(before));
    }
    resumeSight() {
        if(!this.sightPending) return;
        this.sightPending=false; this.revealSight();
    }
    setFog(cells) {
        this.revealedFog=cells == null ? null : new Set(cells.map(c=>fogKey(c.column,c.row)));
        this.drawFog(); this.drawPresentationPointer();
    }
    fogPointInside(point) {
        return point.x>=0 && point.y>=0 && point.x<this.imageWidth && point.y<this.imageHeight;
    }
    paintFogAt(event) {
        const stroke=this.fogStroke, point=this.pointerWorld(event);
        if(!stroke) return;
        if(!this.fogPointInside(point)) { stroke.last=null; return; }
        const cell={column:Math.floor(point.x/this.scene.gridSize),row:Math.floor(point.y/this.scene.gridSize)};
        paintFog(this.revealedFog,stroke.last ?? cell,cell,this.fogBrush,stroke.reveal === true,
            Math.ceil(this.imageWidth/this.scene.gridSize),Math.ceil(this.imageHeight/this.scene.gridSize));
        stroke.last=cell; this.drawFog();
    }
    cancelFogStroke() {
        const stroke=this.fogStroke; if(!stroke) return;
        this.fogStroke=null; this.revealedFog=stroke.before;
        if(this.host.hasPointerCapture(stroke.id))this.host.releasePointerCapture(stroke.id);
        this.drawFog();
        this.resumeSight();
    }
    async saveFogEdit(before,undo=false) {
        if(this.revealedFog.size === before.size && [...before].every(key=>this.revealedFog.has(key)))return;
        this.fogSaving=true;
        let saved=false;
        const epoch=this.fogEpoch ?? 0;
        try {
            saved=await this.callback.invokeMethodAsync('SaveFog',this.scene.campaignId,this.scene.id,this.scene.revision,this.scene.gridSize,DotNet.createJSStreamReference(new TextEncoder().encode(JSON.stringify(fogCells(this.revealedFog)))));
        } catch(error) { if(!this.disposed) console.warn('Unable to save fog.',error); }
        finally {
            // Fog was switched off or reloaded while saving; keep the newer state.
            if(epoch !== (this.fogEpoch ?? 0)) {}
            else if(!saved) this.revealedFog=before;
            else if(undo) this.fogHistory.pop();
            else { this.fogHistory.push(before); if(this.fogHistory.length>20)this.fogHistory.shift(); }
            this.fogSaving=false;
            if(!this.disposed) {this.drawFog();this.publishPresentation();this.publishPresentationPointer();}
            this.resumeSight();
        }
    }
    async undoFog() {
        if(this.readOnly || this.fogSaving || this.fogStroke || !this.fogHistory?.length)return;
        const before=new Set(this.revealedFog);
        this.revealedFog=new Set(this.fogHistory.at(-1)); this.drawFog();
        const save=this.saveFogEdit(before,true); this.trackSave(save); await save;
    }
    drawFog() {
        const graphics=this.fogGraphics;
        if(!graphics) return;
        graphics.clear();
        // Players get a soft edge. The GM keeps exact square edges for painting, and players get solid
        // squares too if the gradient cannot be drawn, so a failure never shows them more of the map.
        if(this.readOnly && this.drawFogGradient()) return;
        for(const rect of fogRectangles(this.revealedFog,this.imageWidth,this.imageHeight,this.scene.gridSize))
            graphics.rect(rect.x,rect.y,rect.width,rect.height);
        graphics.fill({color:0x000000,alpha:this.readOnly ? 1 : .55});
    }
    // Player view: one black sprite over the map whose alpha fades across the edge of the revealed squares into full fog.
    // Returns false when it could not be drawn.
    drawFogGradient() {
        if(this.fogGradientFailed) return false;
        try {
            const keys=this.revealedFog, size=this.scene.gridSize;
            let layer=this.fogGradient;
            if(keys == null) { if(layer) layer.sprite.visible=false; return true; }
            // The presentation re-sends fog with every pan and zoom, so only rebuild when the squares change.
            if(layer && layer.size === size && fogEqual(layer.keys,keys)) { layer.sprite.visible=true; return true; }
            const columns=Math.ceil(this.imageWidth/size), rows=Math.ceil(this.imageHeight/size), samples=fogGradientSamples(columns,rows);
            const field=fogGradientField(keys,columns,rows,samples);
            if(!layer || layer.canvas.width !== field.width || layer.canvas.height !== field.height) {
                this.destroyFogGradient();
                const canvas=document.createElement('canvas'); canvas.width=field.width; canvas.height=field.height;
                const context=canvas.getContext('2d');
                // Crop to the image so a partial last square does not draw fog past the map edge.
                const texture=new PIXI.Texture({source:new PIXI.CanvasSource({resource:canvas,scaleMode:'linear'}),
                    frame:new PIXI.Rectangle(0,0,this.imageWidth*samples/size,this.imageHeight*samples/size)});
                const sprite=new PIXI.Sprite(texture);
                sprite.width=this.imageWidth; sprite.height=this.imageHeight;
                this.fog.addChild(sprite);
                layer=this.fogGradient={canvas,context,image:context.createImageData(field.width,field.height),texture,sprite};
            }
            // The pixels stay black; only their alpha carries the fog.
            for(let i=0;i<field.alpha.length;i++) layer.image.data[i*4+3]=field.alpha[i];
            layer.context.putImageData(layer.image,0,0);
            layer.texture.source.update();
            layer.keys=new Set(keys); layer.size=size; layer.sprite.visible=true;
            return true;
        } catch(error) {
            console.warn('Unable to draw the fog gradient; showing solid fog instead.',error);
            this.fogGradientFailed=true;
            if(this.fogGradient?.sprite) this.fogGradient.sprite.visible=false;
            return false;
        }
    }
    destroyFogGradient() {
        const layer=this.fogGradient; if(!layer) return;
        this.fogGradient=null;
        layer.sprite.destroy(); layer.texture.destroy(true);
    }
    // Polygon mode (experimental, GM only). Clicks add points snapped to square corners and centres instead of
    // moving tokens, painting fog, targeting or measuring. Polygons never enter the player snapshot.
    setPolygonMode(active) {
        if(this.readOnly || this.disposed) return;
        this.polygonMode=active === true;
        this.polygonDraft=null; this.polygonCursor=null;
        if(this.polygonMode) { this.cancelFogStroke(); this.cancelTargetDrag(); this.cancelMeasure(); }
        this.host.style.cursor=this.polygonMode ? 'crosshair' : this.hoverToken ? 'move' : 'grab';
        this.drawPolygons();
    }
    // A left press may become a click that adds a point or a drag that pans; a right press removes.
    polygonDown(event) {
        if(event.button !== 0 && event.button !== 2) return;
        event.preventDefault?.(); this.cancelPan?.();
        if(event.button === 2) { this.polygonRightClick(event); return; }
        this.dragging={id:event.pointerId,x:event.clientX,y:event.clientY,polygonClick:{x:event.clientX,y:event.clientY}};
        this.host.setPointerCapture?.(event.pointerId);
    }
    // True once a polygon-mode press has moved far enough to be a pan rather than a click.
    polygonDragStarted(event) {
        const press=this.dragging?.polygonClick;
        if(!press) return true;
        if(Math.hypot(event.clientX-press.x,event.clientY-press.y)<polygonClickSlop) return false;
        this.dragging.polygonClick=null;
        return true;
    }
    polygonSnapAt(event) {
        return polygonSnap(this.pointerWorld(event),this.scene.gridSize,this.imageWidth,this.imageHeight);
    }
    // Moves the snap marker and the preview line to the snap point nearest a map position.
    polygonHover(position) {
        const point=position && this.polygonMode ? polygonSnap(position,this.scene.gridSize,this.imageWidth,this.imageHeight) : null;
        if(samePolygonPoint(point,this.polygonCursor)) return;
        this.polygonCursor=point; this.drawPolygons();
    }
    polygonClick(event) {
        if(!this.polygonMode || this.polygonSaving || this.readOnly) return;
        const point=this.polygonSnapAt(event);
        if(!point) return;
        const draft=this.polygonDraft ?? [], next=addPolygonPoint(draft,point);
        this.polygonCursor=point;
        if(next.closed) { this.polygonDraft=null; this.trackSave(this.savePolygons([...this.polygons,{points:draft,active:true}])); return; }
        this.polygonDraft=next.points; this.drawPolygons();
    }
    // The most recently drawn polygon under a map position outside Polygon mode, or -1.
    polygonUnder(position) {
        if(this.readOnly || this.polygonMode || !this.polygons.length || !this.view) return -1;
        return polygonAt(this.polygons,position,this.scene.gridSize,polygonHitPixels/this.view.scale);
    }
    // A press that has moved this far is a pan, not a click.
    pressMoved(event) {
        const press=this.dragging?.press;
        if(press && Math.hypot(event.clientX-press.x,event.clientY-press.y)>=polygonClickSlop) this.dragging.press=null;
    }
    // Outside Polygon mode a click on a polygon switches it between active (solid: it blocks line of sight) and
    // inactive (ignored), like closing and opening a door. The change is saved like any other polygon edit.
    togglePolygonAt(event) {
        if(this.disposed || this.polygonSaving || !this.callback) return;
        const index=this.polygonUnder(this.pointerWorld(event));
        if(index<0) return;
        this.trackSave(this.savePolygons(this.polygons.map((polygon,i)=>i === index ? {...polygon,active:polygon.active === false} : polygon)));
    }
    // While drawing, a right-click takes back the last point. Otherwise it deletes the polygon under the pointer.
    polygonRightClick(event) {
        if(!this.polygonMode || this.polygonSaving || this.readOnly) return;
        if(this.polygonDraft) { this.removePolygonPoint(); return; }
        const index=polygonAt(this.polygons,this.pointerWorld(event),this.scene.gridSize,polygonHitPixels/this.view.scale);
        if(index>=0) this.trackSave(this.savePolygons(this.polygons.filter((_,i)=>i !== index)));
    }
    removePolygonPoint() {
        if(!this.polygonDraft) return;
        this.polygonDraft=this.polygonDraft.length>1 ? this.polygonDraft.slice(0,-1) : null;
        this.drawPolygons();
    }
    cancelPolygonDraft() {
        if(!this.polygonDraft) return;
        this.polygonDraft=null; this.drawPolygons();
    }
    // Shows the new set of polygons at once and goes back to the old set if the save fails.
    async savePolygons(next,undo=false) {
        const before=this.polygons, epoch=this.polygonEpoch ?? 0;
        this.polygons=next; this.polygonSaving=true; this.drawPolygons();
        let saved=false;
        try {
            saved=await this.callback.invokeMethodAsync('SavePolygons',this.scene.campaignId,this.scene.id,this.scene.revision,this.scene.gridSize,DotNet.createJSStreamReference(new TextEncoder().encode(JSON.stringify(next))));
        } catch(error) { if(!this.disposed) console.warn('Unable to save polygons.',error); }
        finally {
            // The grid size changed while saving, which discards polygons; keep that newer state.
            if(epoch !== (this.polygonEpoch ?? 0)) {}
            else if(!saved) this.polygons=before;
            else if(undo) this.polygonHistory.pop();
            else { this.polygonHistory.push(before); if(this.polygonHistory.length>20)this.polygonHistory.shift(); }
            this.polygonSaving=false;
            if(!this.disposed) this.drawPolygons();
            // Polygons block sight, so a saved change may let the selected Traveller see more.
            if(saved) { this.polygonVersion=(this.polygonVersion ?? 0)+1; this.revealSight(); }
        }
    }
    // Takes back the last point while drawing; otherwise reverses the last saved add or delete.
    async undoPolygon() {
        if(this.readOnly || this.disposed || this.polygonSaving) return;
        if(this.polygonDraft) { this.removePolygonPoint(); return; }
        if(!this.polygonHistory.length) return;
        const save=this.savePolygons(this.polygonHistory.at(-1),true); this.trackSave(save); await save;
    }
    // Drawn in screen space so the lines stay the same width at every zoom.
    drawPolygons() {
        const graphics=this.polygonGraphics;
        if(!graphics || !this.view) return;
        graphics.clear();
        if(this.readOnly) return;
        const {x,y,scale}=this.view, half=this.scene.gridSize/2;
        const screen=point=>({x:x+point.x*half*scale,y:y+point.y*half*scale});
        const line={color:polygonColour,width:2};
        // Markers are white with a dark edge so they show on light and dark maps alike.
        const marker=(point,radius,width)=>{
            graphics.circle(point.x,point.y,radius).stroke({color:0x000000,width:width+2,alpha:.8});
            graphics.circle(point.x,point.y,radius).stroke({color:0xffffff,width});
        };
        // Red while editing, faint blue otherwise. Active polygons are lightly shaded; inactive ones are outlines.
        for(const polygon of this.polygons) {
            const points=polygon.points.map(screen), style=polygonStyle(this.polygonMode === true,polygon.active !== false);
            graphics.moveTo(points[0].x,points[0].y);
            for(const point of points.slice(1)) graphics.lineTo(point.x,point.y);
            graphics.closePath();
            if(style.fill) graphics.fill({color:style.colour,alpha:style.fill});
            graphics.stroke({color:style.colour,width:2,alpha:style.line});
        }
        const draft=this.polygonDraft, cursor=this.polygonMode ? this.polygonCursor : null;
        // A click on the first point closes the polygon once it has three points.
        const closing=draft?.length>=3 && samePolygonPoint(cursor,draft[0]);
        if(draft?.length) {
            const points=draft.map(screen), last=points.at(-1);
            if(points.length>1) {
                graphics.moveTo(points[0].x,points[0].y);
                for(const point of points.slice(1)) graphics.lineTo(point.x,point.y);
                graphics.stroke(line);
            }
            // Preview of the next side, from the last point to the snapped pointer.
            if(cursor && !samePolygonPoint(cursor,draft.at(-1))) {
                const end=screen(cursor);
                graphics.moveTo(last.x,last.y).lineTo(end.x,end.y).stroke({...line,alpha:.6});
            }
            for(const point of points) graphics.circle(point.x,point.y,3).fill({color:polygonColour});
            // The first point is ringed in red, and gets a larger white ring when a click there would close the polygon.
            if(closing) marker(points[0],8,2);
            else graphics.circle(points[0].x,points[0].y,6).stroke(line);
        }
        // Where the next click will land.
        if(cursor && !closing) marker(screen(cursor),4,1.5);
    }
    beginMeasure(event) {
        if (this.readOnly || this.disposed || this.placement || !this.view) return false;
        const point = this.pointerWorld(event);
        if (point.x < 0 || point.y < 0 || point.x >= this.imageWidth || point.y >= this.imageHeight) return false;
        event.preventDefault?.(); this.cancelPan?.();
        const cell = measureCell(point,this.scene.gridSize,this.imageWidth,this.imageHeight);
        this.measure = {id:event.pointerId,origin:cell,target:cell};
        this.host.setPointerCapture?.(event.pointerId);
        this.drawMeasure(); this.publishPresentation(); return true;
    }
    updateMeasure(event) {
        const measure = this.measure; if (!measure) return;
        const target = measureCell(this.pointerWorld(event),this.scene.gridSize,this.imageWidth,this.imageHeight);
        if (target.column === measure.target.column && target.row === measure.target.row) return;
        measure.target = target; this.drawMeasure(); this.publishPresentation();
    }
    cancelMeasure() {
        const measure = this.measure; if (!measure) return;
        this.measure = null;
        if (measure.id != null && this.host.hasPointerCapture?.(measure.id)) this.host.releasePointerCapture(measure.id);
        this.drawMeasure(); this.publishPresentation();
    }
    // Presentation maps show the GM's measurement as sent in the player snapshot.
    setMeasure(measure) {
        this.measure = measure == null ? null : {origin:{column:measure.fromColumn,row:measure.fromRow},target:{column:measure.toColumn,row:measure.toRow}};
        this.drawMeasure();
    }
    measureGeometry() {
        return this.measure && this.view ? measureGeometry(this.measure.origin,this.measure.target,this.scene.gridSize,this.view) : null;
    }
    drawMeasure() {
        const graphics = this.measureGraphics;
        if (!graphics) return;
        graphics.clear();
        const geometry = this.measureGeometry();
        this.measureLabel.visible = geometry != null;
        if (!geometry) return;
        const {start,end,midpoint,distance} = geometry;
        graphics.moveTo(start.x,start.y).lineTo(end.x,end.y).stroke({color:0xffffff,width:2});
        graphics.circle(start.x,start.y,4).fill({color:0xffffff});
        this.measureLabelText.text = measureLabel(distance);
        const width = this.measureLabelText.width+10, height = this.measureLabelText.height+6;
        this.measureLabelText.position.set(5,3);
        this.measureLabelBackground.clear().rect(0,0,width,height).fill({color:0x000000,alpha:.75});
        this.measureLabel.position.set(midpoint.x-width/2,midpoint.y-height/2);
    }
    cancelTargetDrag() {
        const drag = this.targetDrag; this.targetDrag = null;
        if (drag && this.host.hasPointerCapture(drag.id)) this.host.releasePointerCapture(drag.id);
        if (drag) { this.drawMovementIndicators(); this.drawSelectionRings(); }
    }
    previewTarget(event) {
        const drag = this.targetDrag;
        if (!drag) return;
        const bounds = this.host.getBoundingClientRect();
        const inside = event.clientX >= bounds.left && event.clientX < bounds.right && event.clientY >= bounds.top && event.clientY < bounds.bottom;
        const point = this.pointerWorld(event), token = inside ? this.hitToken(point) : null;
        drag.target = token && drag.context.targetIds.includes(token.id) ? token : null;
        drag.point = point;
        this.drawMovementIndicators(); this.drawSelectionRings();
    }
    targetTrail() { return this.targetTrails()[0] ?? null; }
    targetTrails() {
        if (!this.combatMode) return [];
        const actor = this.characterTokens.get(this.targetActorId);
        if (!actor) return [];
        // Attack then Move: the line starts where the attack is made from, not at the moved token.
        const from = this.targetOrigin ?? actor;
        const trails = (this.targetIds ?? (this.targetId == null ? [] : [this.targetId])).flatMap((id,index) => {
            const target = this.characterTokens.get(id);
            return !target || actor.id === id ? [] : [{id:index === 0 ? 'target' : 'target:'+id,fromColumn:from.column,fromRow:from.row,toColumn:target.column,toRow:target.row,isNpc:actor.isNpc,isTarget:true}];
        });
        const drag = this.targetDrag;
        if (drag?.point) {
            const target = drag.target;
            trails.push({id:'target-preview',fromColumn:from.column,fromRow:from.row,
                toColumn:target?.column ?? drag.point.x/this.scene.gridSize-.5,
                toRow:target?.row ?? drag.point.y/this.scene.gridSize-.5,isTarget:true,preview:true,snapped:!!target});
        }
        return trails;
    }
    // Screen-space ring sprites, pooled per design; recomputed on every frame and view change.
    drawSelectionRings() {
        if (!this.view) return;
        const size = this.scene.gridSize, {x,y,scale} = this.view, tokenSize = this.tokenDisplaySize();
        const reduced = this.reducedMotion?.matches === true;
        const outerRotation = ringRotation(this.ringTime ?? 0,RING_SPEEDS.outer,reduced);
        const innerRotation = ringRotation(this.ringTime ?? 0,RING_SPEEDS.inner,reduced);
        const active = this.characterTokens.get(this.selectedId);
        this.selectionRings = selectionRingPlacements({combatMode:this.combatMode,active,deadIds:this.deadIds,trails:this.targetTrails()})
            .map(ring => ({...ring,x:x+(ring.column+.5)*size*scale,y:y+(ring.row+.5)*size*scale,
                scale:ringSpriteScale(tokenSize,scale,RING_OUTER_EXTENTS[ring.design]),outerRotation,innerRotation}));
        if (!this.ringLayer || !this.ringTextures) return;
        this.ringPools ??= new Map();
        const used = new Map();
        for (const ring of this.selectionRings) {
            const pool = this.ringPools.get(ring.design) ?? [];
            this.ringPools.set(ring.design,pool);
            const index = used.get(ring.design) ?? 0; used.set(ring.design,index+1);
            let pair = pool[index];
            if (!pair) {
                const textures = this.ringTextures[ring.design];
                pair = {outer:new PIXI.Sprite(textures.outer),inner:new PIXI.Sprite(textures.inner)};
                for (const sprite of [pair.outer,pair.inner]) { sprite.anchor.set(.5); this.ringLayer.addChild(sprite); }
                pool.push(pair);
            }
            for (const sprite of [pair.outer,pair.inner]) {
                sprite.visible = true; sprite.tint = ring.tint; sprite.alpha = 1;
                sprite.position.set(ring.x,ring.y); sprite.scale.set(ring.scale);
            }
            pair.outer.rotation = outerRotation; pair.inner.rotation = innerRotation;
        }
        for (const [design,pool] of this.ringPools)
            for (let i = used.get(design) ?? 0; i < pool.length; i++) pool[i].outer.visible = pool[i].inner.visible = false;
    }
    drawMovementIndicators() {
        const graphics = this.movementStroke;
        if (!graphics || !this.view) return;
        graphics.clear();
        const visible = new Set();
        const indicators = [...this.movementTrails.values(),...this.targetTrails()];
        if (this.combatMode) for (const trail of indicators) {
            const {start,end,midpoint,distance} = movementGeometry(trail,this.scene.gridSize,this.view);
            // Target lines are solid so they read clearly; movement trails stay translucent.
            const colour = trail.isTarget ? RING_TINTS.target : 0xffffff, alpha = trail.isTarget ? 1 : .25;
            graphics.moveTo(start.x,start.y).lineTo(end.x,end.y).stroke({color:colour,alpha,width:6});
            graphics.circle(start.x,start.y,5).fill({color:colour,alpha});
            let label = this.movementLabels.get(trail.id);
            if (!label) {
                const container = new PIXI.Container(), background = new PIXI.Graphics();
                const text = new PIXI.Text({text:'',style:{fontFamily:'Arial',fontSize:14,fontWeight:'bold',fill:0xffffff}});
                container.addChild(background,text); this.movementOverlay.addChild(container);
                label = {container,background,text}; this.movementLabels.set(trail.id,label);
            }
            const band = trail.isTarget ? weaponRangeBand(distance,this.targetRange) : null;
            label.text.text = `${distance.toFixed(1)} m${band ? ` · ${band}` : ""}`;
            const width = label.text.width+10, height = label.text.height+6;
            label.text.position.set(5,3);
            label.background.clear().rect(0,0,width,height).fill({color:0x000000,alpha:.75});
            label.container.position.set(midpoint.x-width/2,midpoint.y-height/2);
            visible.add(trail.id);
        }
        for (const [id,label] of this.movementLabels) if (!visible.has(id)) { label.container.destroy({children:true}); this.movementLabels.delete(id); }
    }
    setMovementRanges(ranges) { this.movementRanges = ranges; this.drawMovementRanges(); }
    displayMovementRanges() {
        return this.automaticMovePreview
            ? [...(this.movementRanges ?? []).filter(r=>r.id!==this.automaticMovePreview.id),...(this.automaticMovePreview.hidden ? [] : [this.automaticMovePreview])]
            : this.movementRanges ?? [];
    }
    drawMovementRanges() {
        const graphics = this.rangeGraphics;
        if (!graphics || !this.view) return;
        graphics.clear();
        graphics.position.set(this.view.x,this.view.y); graphics.scale.set(this.view.scale);
        if (!this.combatMode) return;
        const size = this.scene.gridSize;
        const ranges=this.displayMovementRanges();
        for (const range of ranges) {
            const radius = range.diameter/1.5*size/2;
            graphics.circle((range.column+.5)*size,(range.row+.5)*size,radius)
                .fill({color:range.colour,alpha:.15}).stroke({color:range.colour,alpha:.7,width:1/this.view.scale});
        }
    }
    panToToken(id) {
        const token = this.characterTokens.get(id);
        if (this.disposed || !this.view || !token || token.isDead ||
            ![token.column,token.row,this.width,this.height].every(Number.isFinite)) return;
        const size = this.scene.gridSize, scale = this.view.scale;
        const x = this.width/2-(token.column+.5)*size*scale;
        const y = this.height/2-(token.row+.5)*size*scale;
        this.panAnimation = {fromX:this.view.x,fromY:this.view.y,x,y,scale,elapsed:0,duration:550};
    }
    advancePan(deltaMs) {
        const pan = this.panAnimation;
        if (!pan || this.disposed) return;
        pan.elapsed = Math.min(pan.duration,pan.elapsed+Math.max(0,deltaMs));
        const progress = pan.elapsed/pan.duration;
        const eased = progress*progress*(3-2*progress);
        this.view = {x:pan.fromX+(pan.x-pan.fromX)*eased,y:pan.fromY+(pan.y-pan.fromY)*eased,scale:pan.scale};
        if (progress === 1) this.panAnimation = null;
        // Publish the animated camera frames so the cast view follows the same pan.
        this.apply();
    }
    cancelPan() { this.panAnimation = null; }
    drawTokenHealth(token) {
        const bar = token.healthBar;
        if (!bar) return;
        bar.clear();
        const health = this.tokenHealth?.get(token.id) ?? token;
        if (Number.isFinite(health.healthWidth)) {
            token.healthWidth = health.healthWidth; token.healthColour = health.healthColour;
        }
        bar.visible = this.combatMode === true && Number.isFinite(token.healthWidth);
        if (!bar.visible) return;
        const scale = this.view.scale, width = Math.max(this.scene.gridSize*.8,36/scale);
        const x = (this.scene.gridSize-width)/2, y = (this.scene.gridSize-this.tokenDisplaySize())/2-10/scale, height = 5/scale;
        bar.rect(x,y,width,height).fill({color:0x000000,alpha:.75});
        const colour = {red:0xff0000,orange:0xffa500,green:0x008000}[token.healthColour] ?? 0xff0000;
        bar.rect(x,y,width*Math.max(0,Math.min(100,token.healthWidth))/100,height).fill({color:colour});
        bar.rect(x,y,width,height).stroke({color:0xffffff,alpha:.6,width:1/scale});
    }
    decorateToken(token) {
        const size = this.scene.gridSize;
        this.layoutToken(token);
        token.isDead = this.deadIds?.has(token.id) ?? false;
        token.isUnconscious = this.unconsciousIds?.has(token.id) ?? false;
        token.isCurrent = token.id === this.selectedId && !token.isDead;
        this.drawTokenHealth(token);
        token.halo.clear();
        if (this.combatMode) token.halo.circle(size/2,size/2,this.tokenDisplaySize()*.57).fill({color:token.isNpc ? 0xff0000 : 0x00ff00,alpha:.25});
        token.labelText.text = token.name;
        token.labelText.style.fontSize = this.scene.gridSize * this.view.scale <= 36 ? 10 : 14;
        token.labelText.style.fill = token.isNpc ? 0xffb3b3 : 0xb3ffb3;
        token.label.scale.set(1/this.view.scale);
        const width = token.labelText.width + 10, height = token.labelText.height + 4;
        token.label.position.set(size/2-width/(2*this.view.scale),(size+this.tokenDisplaySize())/2+4/this.view.scale);
        token.labelText.position.set(5,2);
        token.labelBackground.clear().rect(0,0,width,height).fill({color:0x000000,alpha:.5});
    }
    tokenAppearance(token) {
        this.decorateToken(token);
        token.container.alpha = token.isVisible === false ? .4 : 1;
        if (token.isDead || token.isUnconscious || token.isVisible === false) {
            token.filter ??= new PIXI.ColorMatrixFilter();
            if (token.isDead) {
                // Keep image detail and transparency while washing the portrait in red.
                token.filter.matrix = [
                    .5,.45,.15,0,.12,
                    .08,.10,.02,0,0,
                    .08,.10,.02,0,0,
                    0,0,0,1,0
                ];
            } else if (token.isUnconscious) {
                token.filter.matrix = [
                    .5,.45,.15,0,.12,
                    .5,.45,.15,0,.12,
                    .08,.10,.02,0,0,
                    0,0,0,1,0
                ];
            } else token.filter.desaturate();
        }
        // Filter portraits only, keeping faction markers and labels legible.
        token.container.filters = [];
        for (const portrait of [token.fallback,token.imageSprite])
            if (portrait) portrait.filters = token.isDead || token.isUnconscious || token.isVisible === false ? [token.filter] : [];
    }
    refreshFallback(token) {
        const key = `${token.isNpc}:${tokenInitials(token.name)}`;
        if (token.fallbackKey === key) return;
        const canvas = document.createElement('canvas'); canvas.width = canvas.height = 512;
        drawFallbackToken(canvas,token.name,token.isNpc);
        const texture = PIXI.Texture.from(canvas), previous = token.fallbackTexture;
        if (token.fallback) token.fallback.texture = texture;
        else token.fallback = new PIXI.Sprite(texture);
        this.layoutToken(token);
        token.fallbackTexture = texture; token.fallbackKey = key;
        previous?.destroy(true);
    }
    async updateCombatant(data) {
        if (data.column == null || data.row == null || (this.readOnly && !data.isVisible)) { this.removeToken(data.id); return; }
        const token = this.characterTokens.get(data.id);
        if (!token) { await this.upsertToken(data); return; }
        Object.assign(token, data); this.positionToken(token, data.column, data.row);
        this.refreshFallback(token);
        this.tokenAppearance(token); this.publishPresentation();
        this.revealSight();
    }
    setGrid(scene) {
        const oldSize = this.scene.gridSize;
        this.scene = {...this.scene, ...scene};
        if (this.scene.gridSize !== oldSize) {
            this.cancelFogStroke();
            if(this.revealedFog != null) {this.revealedFog=new Set();this.fogHistory=[];this.drawFog();}
            // Polygons are positioned by the grid, so a new grid size discards them, as the server does.
            this.polygonEpoch=(this.polygonEpoch ?? 0)+1;
            this.polygons=[]; this.polygonHistory=[]; this.polygonDraft=null;
            const size = this.scene.gridSize;
            this.placementPreview?.clear();
            for (const token of this.characterTokens.values()) {
                token.container.position.set(token.column*size,token.row*size);
                this.layoutToken(token);
            }
        }
        this.apply();
    }
    showDescription(data) {
        this.description = data;
        this.descriptionDialog ??= new DescriptionDialog(false, () => { this.description=null; this.publishPresentation(); });
        this.descriptionDialog.show(data);
        this.publishPresentation();
    }
    attachPresentation(link) {
        const session = presentationSession();
        this.detachCastWindow = attachCastWindow(link,session,true);
        // A snapshot the player view would refuse is never dropped silently: the GM is told what is missing.
        this.presentation = connectBattlemapPresentation({session, readOnly:false, onProblem:dropped => {
            const message = castProblemMessage(dropped);
            if (message) console.warn(message);
            this.callback?.invokeMethodAsync('CastProblem',message).catch(() => { });
        }});
        this.publishPresentation();
    }
    publishPresentation() {
        if (this.disposed || this.presentationCleared || this.readOnly || this.fogStroke || this.fogSaving || !this.presentation || !this.view) return;
        const visible=fogPublicState(this);
        this.presentation.publish({fog:this.revealedFog == null ? null : fogCells(this.revealedFog),description:playerDescription(visible.description),combatMode:this.combatMode === true,round:this.combatRound ?? 0,
            actionSummary:this.combatMode && visible.tracker.some(e=>e.id === visible.summary?.id && e.isVisible === true) ? visible.summary : null,
            tracker:visible.tracker,movementRanges:playerMovementRanges(visible.ranges),measure:playerMeasure(this.measure,this.revealedFog),
            movementTrails:playerMovementTrails(visible.trails,visible.tokens),
            targetSelection:this.combatMode ? playerTargetSelection(this.targetActorId,this.targetIds ?? this.targetId,visible.tokens,this.targetRange,this.targetOrigin,this.revealedFog) : null,
            scene:playerScene(this.scene),tokens:playerTokens(visible.tokens),
            view:{...this.view,width:this.width,height:this.height,imageWidth:this.imageWidth,imageHeight:this.imageHeight}});
    }
    publishPresentationPointer() {
        if (this.disposed || this.presentationCleared || this.readOnly || !this.presentation?.publishPointer || !this.view) return;
        let point = null;
        if (this.pointerPosition) {
            const bounds = this.host.getBoundingClientRect();
            const x = this.pointerPosition.clientX-bounds.left-this.host.clientLeft;
            const y = this.pointerPosition.clientY-bounds.top-this.host.clientTop;
            if (x >= 0 && y >= 0 && x <= this.width && y <= this.height)
                point = {x:(x-this.view.x)/this.view.scale,y:(y-this.view.y)/this.view.scale};
        }
        if(this.fogStroke || this.fogSaving)point=null;
        if(point && !fogVisible(this.revealedFog,Math.floor(point.x/this.scene.gridSize),Math.floor(point.y/this.scene.gridSize)))point=null;
        const key = JSON.stringify(point);
        if (key === this.publishedPointerKey) return;
        this.publishedPointerKey = key;
        this.presentation.publishPointer(point);
    }
    setPresentedPointer(point) { this.presentedPointer = point; this.drawPresentationPointer(); }
    drawPresentationPointer() {
        const marker = this.presentationPointer, point = this.presentedPointer;
        if (!marker) return;
        if (!point || !this.view || !fogVisible(this.revealedFog,Math.floor(point.x/this.scene.gridSize),Math.floor(point.y/this.scene.gridSize))) { marker.hidden = true; return; }
        const x = this.view.x+point.x*this.view.scale, y = this.view.y+point.y*this.view.scale;
        marker.hidden = x < 0 || y < 0 || x > this.width || y > this.height;
        marker.style.left = `${x}px`; marker.style.top = `${y}px`;
    }
    closePresentation() { this.pointerLeave?.(); this.presentationCleared = true; this.presentation?.publish(null); }
    draw() {
        const {x,y,scale} = this.view;
        this.drawMovementRanges();
        this.drawMovementIndicators(); this.drawSelectionRings(); this.drawMeasure(); this.drawPolygons();
        this.world.position.set(x,y); this.world.scale.set(scale);
        for (const token of this.characterTokens.values()) this.decorateToken(token);
        this.tokens?.position.set(x,y); this.tokens?.scale.set(scale);
        this.fog?.position.set(x,y); this.fog?.scale.set(scale);
        const left=Math.max(0,-x/scale), top=Math.max(0,-y/scale);
        const right=Math.min(this.imageWidth,(this.width-x)/scale), bottom=Math.min(this.imageHeight,(this.height-y)/scale);
        this.drawTiles(left,top,right,bottom);
        this.grid.clear();
        if(left>right || top>bottom) return;
        const {gridSize:size,gridColour:color,gridOpacity:opacity,gridlineWidth:width}=this.scene;
        if(!opacity) return;
        // Screen-space grid strokes remain the configured width at every zoom.
        for(let i=Math.ceil(left/size);i<=Math.floor(right/size);i++)
            this.grid.moveTo(x+i*size*scale,y+top*scale).lineTo(x+i*size*scale,y+bottom*scale);
        for(let i=Math.ceil(top/size);i<=Math.floor(bottom/size);i++)
            this.grid.moveTo(x+left*scale,y+i*size*scale).lineTo(x+right*scale,y+i*size*scale);
        this.grid.stroke({color,alpha:opacity/100,width});
    }
    drawTiles(left,top,right,bottom) {
        // Use bounded textures and upload only visible tiles of large backgrounds.
        const size=1024, visible=new Set();
        const firstCol=Math.max(0,Math.floor(left/size)), firstRow=Math.max(0,Math.floor(top/size));
        const lastCol=Math.min(Math.ceil(this.imageWidth/size)-1,Math.floor(right/size));
        const lastRow=Math.min(Math.ceil(this.imageHeight/size)-1,Math.floor(bottom/size));
        if(this.view.scale>this.overviewScale && (lastCol-firstCol+1)*(lastRow-firstRow+1)<=64) {
            for(let row=firstRow;row<=lastRow;row++) for(let col=firstCol;col<=lastCol;col++) {
                const key=`${col},${row}`; visible.add(key);
                if(this.tiles.has(key)) continue;
                const canvas=document.createElement('canvas');
                canvas.width=Math.min(size,this.imageWidth-col*size); canvas.height=Math.min(size,this.imageHeight-row*size);
                canvas.getContext('2d').drawImage(this.image,col*size,row*size,canvas.width,canvas.height,0,0,canvas.width,canvas.height);
                const texture=PIXI.Texture.from(canvas), sprite=new PIXI.Sprite(texture);
                sprite.position.set(col*size,row*size); this.background.addChild(sprite);
                this.tiles.set(key,{sprite,texture});
            }
        }
        for(const [key,tile] of this.tiles) if(!visible.has(key)) {
            tile.sprite.destroy(); tile.texture.destroy(true); this.tiles.delete(key);
        }
    }
    apply() {
        if (this.disposed || !this.view) return;
        if (this.world) this.draw();
        this.publishPresentation();
        this.publishPresentationPointer();
        this.drawPresentationPointer();
        if (this.readOnly) return;
        try { sessionStorage.setItem(this.key, JSON.stringify({ ...this.view, width:this.width, height:this.height,
            imageWidth:this.imageWidth, imageHeight:this.imageHeight })); } catch { }
    }
    zoom(factor, point = { x:this.width/2, y:this.height/2 }) {
        this.cancelPan();
        const fit = Math.min(this.width/this.imageWidth, this.height/this.imageHeight);
        this.view = zoomView(this.view, factor, point, fit/8, Math.max(8, fit*8)); this.apply();
    }
    zoomIn() { this.zoom(2); }
    zoomOut() { this.zoom(.5); }
    fit() { this.cancelPan(); this.view = fitView(this.width, this.height, this.imageWidth, this.imageHeight); this.apply(); }
    async dispose() {
        this.descriptionDialog?.dispose(); this.description=null;
        if (this.disposed) return;
        this.cancelPan();
        if (this.animateTurn) this.app?.ticker.remove(this.animateTurn);
        this.apply(); this.disposed = true; this.resizeObserver?.disconnect();
        for (const [name, handler] of [['contextmenu',this.contextMenu],['dblclick',this.doubleClick],['pointerdown',this.down],['pointermove',this.move],['pointerup',this.up],['pointercancel',this.up],['lostpointercapture',this.up],['wheel',this.wheel]])
            if (handler) this.host.removeEventListener(name, handler);
        this.cancelFogStroke(); this.cancelTargetDrag(); this.cancelMeasure(); this.polygonDraft=null;
        if(this.dragging && this.host.hasPointerCapture(this.dragging.id)) this.host.releasePointerCapture(this.dragging.id);
        this.dragging=null;
        for (const token of this.characterTokens.values()) { token.texture?.destroy(true); token.fallbackTexture?.destroy(true); token.filter?.destroy(); }
        this.characterTokens.clear();
        this.movementTrails.clear(); this.movementLabels.clear();
        this.presentation?.close();
        this.detachCastWindow?.();
        this.presentationPointer?.remove();
        if (this.pointerLeave) {
            this.host.removeEventListener('pointerleave',this.pointerLeave);
            this.host.removeEventListener('pointercancel',this.pointerLeave);
            globalThis.removeEventListener('blur',this.pointerLeave);
            globalThis.removeEventListener('pagehide',this.pointerLeave);
        }
        if (this.visibilityChange) document.removeEventListener('visibilitychange',this.visibilityChange);
        if (this.modifierKey) {
            globalThis.removeEventListener('keydown',this.modifierKey);
            globalThis.removeEventListener('keyup',this.modifierKey);
        }
        if(this.initialized) this.app.destroy(true,{children:true});
        destroyRingTextures(this.ringTextures); this.ringTextures=null; this.ringPools?.clear();
        for(const tile of this.tiles?.values() ?? []) tile.texture.destroy(true);
        this.tiles?.clear(); this.overviewTexture?.destroy(true); this.image=null;
        this.fogGradient?.texture.destroy(true); this.fogGradient=null;
        if(this.preventDrag) {
            this.host.removeEventListener('dragstart',this.preventDrag);
            this.host.removeEventListener('selectstart',this.preventDrag);
        }
        this.host.style.cursor = ''; this.host.title = '';
        await Promise.allSettled([...this.pendingSaves]);
    }
}
