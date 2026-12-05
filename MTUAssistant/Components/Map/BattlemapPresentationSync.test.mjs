import assert from 'node:assert/strict';
import {playerTokens,playerScene,validBattlemapSnapshot,connectBattlemapPresentation} from '../../wwwroot/js/BattlemapPresentationSync.js';
const visible={id:1,characterId:10,name:'Mercenary 1',isNpc:true,hasTokenImage:false,isVisible:true,column:2,row:3,container:{secret:true}};
const hidden={...visible,id:2,name:'Hidden captain',isVisible:false};
const offMap={...visible,id:3,column:null,row:null};
const tokens=playerTokens([visible,hidden,offMap]);
assert.equal(tokens.length,1); assert.equal(tokens[0].container,undefined);
assert.ok(!JSON.stringify(tokens).includes('Hidden captain'));
const state={scene:{id:1,campaignId:1,revision:1,gridSize:100,gridColour:'#ffffff',gridOpacity:50,gridlineWidth:2},
    view:{x:-100,y:20,scale:2,width:800,height:600,imageWidth:2000,imageHeight:1200},tokens};
assert.ok(validBattlemapSnapshot(state)); assert.ok(validBattlemapSnapshot(null));
assert.equal(validBattlemapSnapshot({...state,tokens:[hidden]}),false);
assert.equal(validBattlemapSnapshot({...state,view:{...state.view,scale:0}}),false);
const ports=[],values=new Map();
const storage={getItem:key=>values.get(key) ?? null,setItem:(key,value)=>values.set(key,value)};
const createChannel=name=>{
    const port={name,onmessage:null,closed:false,postMessage(data){
        for(const other of ports) if(other!==port && other.name===name && !other.closed) other.onmessage?.({data});
    },close(){this.closed=true;}};
    ports.push(port); return port;
};
const session='battlemap-test-session-1234';
const admin=connectBattlemapPresentation({session,readOnly:false,storage,createChannel});
admin.publish(state);
const received=[];
const player=connectBattlemapPresentation({session,readOnly:true,storage,createChannel,onState:s=>received.push(s)});
assert.deepEqual(received.at(-1),state,'late presentation receives the cached/current map');
const other=[];
const isolated=connectBattlemapPresentation({session:'another-admin-session-1234',readOnly:true,storage,createChannel,onState:s=>other.push(s)});
admin.publish({...state,tokens:[]});
assert.equal(received.at(-1).tokens.length,0,'hiding a token removes it from player state');
assert.ok(!other.some(Boolean),'sessions remain isolated');
const count=received.length; player.publish(state); assert.equal(received.length,count,'player view cannot publish changes');
admin.publish(null); assert.equal(received.at(-1),null,'closing the scene clears the player view');
player.close(); admin.close(); isolated.close();
console.log('Battlemap public filtering, read-only sync, late join, visibility, close and session isolation checks passed.');

const unconsciousTokens=playerTokens([{...visible,isUnconscious:true},{...hidden,isUnconscious:true}]);
assert.equal(unconsciousTokens.length,1);assert.equal(unconsciousTokens[0].isUnconscious,true,"Cast shares unconscious status only for visible tokens");
const statusTokens=playerTokens([{...visible,isCurrent:true,isDead:true,currentHp:-2},{...hidden,isCurrent:true,isDead:true}]);
assert.equal(statusTokens.length,1);
assert.equal(statusTokens[0].isCurrent,true); assert.equal(statusTokens[0].isDead,true);
assert.equal(statusTokens[0].currentHp,undefined,'casting shares only visual status, not HP totals');
assert.equal(playerTokens([{...hidden,isCurrent:true}]).length,0,'hidden current turns are never disclosed');
console.log('Casting shares turn/death indicators only for visible tokens.');

const pointerAdmin=connectBattlemapPresentation({session,readOnly:false,storage,createChannel});
let pointer;
const pointerPlayer=connectBattlemapPresentation({session,readOnly:true,storage,createChannel,onPointer:p=>pointer=p});
pointerAdmin.publishPointer({x:100,y:200});assert.deepEqual(pointer,{x:100,y:200});
pointerPlayer.publishPointer({x:1,y:2});assert.deepEqual(pointer,{x:100,y:200},'players cannot publish the pointer');
pointerAdmin.publishPointer({x:Infinity,y:0});assert.deepEqual(pointer,{x:100,y:200},'invalid pointer coordinates are ignored');
let latePointer;
const pointerLate=connectBattlemapPresentation({session,readOnly:true,storage,createChannel,onPointer:p=>latePointer=p});
assert.deepEqual(latePointer,{x:100,y:200},'late casts receive the live pointer');
pointerAdmin.publish(state);
assert.equal(JSON.parse(storage.getItem('mtu.battlemap.presentation.'+session)).pointer,undefined,'pointer positions are never stored in map snapshots');
pointerAdmin.publishPointer(null);assert.equal(pointer,null,'leaving the canvas hides the pointer');
pointerAdmin.publishPointer({x:10,y:20});pointerAdmin.close();assert.equal(pointer,null,'disposing the Admin renderer clears the pointer');
pointerPlayer.close();pointerLate.close();
console.log('Battlemap live pointer, read-only protection, late join, storage and cleanup passed.');

const {playerMovementRanges}=await import('../../wwwroot/js/BattlemapPresentationSync.js');
const ranges=playerMovementRanges([{id:1,column:2,row:3,diameter:4.5,colour:'#87cefa',isVisible:true},{id:2,column:4,row:5,diameter:37.5,colour:'#3388ff',isVisible:false}]);
assert.equal(ranges.length,1);assert.equal(ranges[0].id,1);
assert.ok(validBattlemapSnapshot({...state,movementRanges:ranges}));
assert.equal(validBattlemapSnapshot({...state,movementRanges:[{...ranges[0],diameter:Infinity}]}),false);
console.log('Cast movement range filtering and validation passed.');
for(const diameter of [4.5,7.5,10.5,13.5,19.5,25.5,37.5]) assert.ok(validBattlemapSnapshot({...state,movementRanges:[{...ranges[0],diameter}]}),'cast accepts each Move cycle diameter');

for(const diameter of [1.5,5,8.5,15.5,31.5,55.5,73.5]) assert.ok(validBattlemapSnapshot({...state,movementRanges:[{...ranges[0],diameter}]}),'cast accepts custom character Speed movement');
for(const diameter of [0,-1,NaN,Infinity]) assert.equal(validBattlemapSnapshot({...state,movementRanges:[{...ranges[0],diameter}]}),false,'cast rejects invalid Speed movement diameter');

const gmScene={id:3,campaignId:1,name:'Dock',gridSize:100,gridColour:'#000000',gridOpacity:50,gridlineWidth:2,revision:4,ambientVisualDistance:24};
const castScene=playerScene(gmScene);
assert.equal('ambientVisualDistance' in castScene,false,'the cast scene leaves out the Ambient Light');
assert.deepEqual(castScene,{id:3,campaignId:1,name:'Dock',gridSize:100,gridColour:'#000000',gridOpacity:50,gridlineWidth:2,revision:4},'the cast scene keeps the grid');
assert.equal(gmScene.ambientVisualDistance,24,'the GM scene is not changed');
console.log('Cast scene privacy passed.');

// Regression (alpha test, 5 Dec 2026): one Combat Tracker row the validator refused made the GM tab drop every
// snapshot, so the Cast View stopped following the camera, tracker, combatant state, Describe, measurements
// and fog all at once. The rows below are shaped as Encounter.PlayerTracker sends them.
const {playerCombatants,playerMeasure,playerMovementTrails,playerTargetSelection,publishableBattlemapSnapshot,castProblemMessage}=await import('../../wwwroot/js/BattlemapPresentationSync.js');
const {fogPublicState,fogCells,fogKey}=await import('../../wwwroot/js/FogOfWar.js');
const {playerDescription}=await import('../../wwwroot/js/CombatDescription.js');
const serverRow=(id,extra)=>({id,characterId:id+100,name:'Combatant '+id,isNpc:false,hasTokenImage:false,isVisible:true,initiative:2,healthWidth:100,healthColour:'green',isDead:false,isCurrent:false,...extra});
const healthy=serverRow(1,{isCurrent:true,currentHp:27,currentStrength:8,currentDexterity:9,currentEndurance:10,originalStrength:8,originalDexterity:9,originalEndurance:10});
// Saved health from before the Traveller's STR was lowered from 7 to 6 on the sheet.
const staleHealth=serverRow(2,{currentHp:24,currentStrength:7,currentDexterity:10,currentEndurance:7,originalStrength:6,originalDexterity:10,originalEndurance:8});
const brokenSum=serverRow(3,{currentHp:20,currentStrength:7,currentDexterity:7,currentEndurance:7,originalStrength:7,originalDexterity:7,originalEndurance:7});
const guard=serverRow(4,{isNpc:true,healthWidth:50,healthColour:'orange',currentHp:9,currentStrength:3,currentDexterity:3,currentEndurance:3,originalStrength:7,originalDexterity:7,originalEndurance:7});
const hiddenGuard=serverRow(5,{isNpc:true,isVisible:false,name:'Hidden sniper'});
const builtRows=playerCombatants([healthy,staleHealth,brokenSum,guard,hiddenGuard]);
assert.equal(builtRows.length,4,'hidden combatants never reach the player tracker');
assert.ok(validBattlemapSnapshot({...state,tracker:builtRows}),'every row the tracker builder makes is one the validator accepts');
assert.equal(builtRows[0].originalStrength,8,'a consistent Traveller keeps the STR/DEX/END detail');
assert.equal(builtRows[1].currentStrength,7); assert.equal(builtRows[1].originalStrength,undefined,'originals that are below the current values are left out');
assert.equal(builtRows[2].currentHp,20); assert.equal(builtRows[2].currentStrength,undefined,'STR/DEX/END that do not add up to the HP total are left out');
assert.equal(builtRows[3].currentHp,undefined); assert.equal(builtRows[3].currentStrength,undefined); assert.equal(builtRows[3].originalStrength,undefined,'NPC hit points and characteristics stay private');

// The GM map's snapshot, assembled the way Battlemap.publishPresentation assembles it.
const combatTokens=[
    {id:1,characterId:101,name:'Combatant 1',isNpc:false,hasTokenImage:false,isVisible:true,column:2,row:2,isCurrent:true,healthWidth:100,healthColour:'green'},
    {id:2,characterId:102,name:'Combatant 2',isNpc:false,hasTokenImage:false,isVisible:true,column:3,row:2,isUnconscious:true,healthWidth:100,healthColour:'green'},
    {id:4,characterId:104,name:'Combatant 4',isNpc:true,hasTokenImage:false,isVisible:true,column:4,row:3,healthWidth:50,healthColour:'orange'},
    {id:5,characterId:105,name:'Hidden sniper',isNpc:true,hasTokenImage:false,isVisible:false,column:4,row:2},
    {id:6,characterId:106,name:'Fogged brute',isNpc:true,hasTokenImage:false,isVisible:true,column:9,row:9}];
const revealedFog=new Set(); for(let column=1;column<=5;column++) for(let row=1;row<=4;row++) revealedFog.add(fogKey(column,row));
const describe={id:4,campaignId:1,characterId:104,name:'Combatant 4',hasTokenImage:false,isAnimal:false,description:'A guard.',skills:'Gun Combat 1',overview:[{label:'Species',value:'Human'}],attributes:[],rows:[]};
const turnSummary={id:1,characterId:101,name:'Combatant 1',secondary:'Sam',isNpc:false,hasTokenImage:false,
    columns:[{title:'Major Action',buttons:[{text:'Ranged Attack',selected:true}]}],rows:[{label:'Target',value:'Combatant 4'}],
    attackModifiers:{rows:[{name:'DEX',dm:1},{name:'Medium Range',dm:0}],total:1,unavailableReason:null}};
function gmSnapshot({tracker,view,measure,description=describe,summary=turnSummary}) {
    const map={characterTokens:new Map(combatTokens.map(t=>[t.id,t])),revealedFog,movementTrails:new Map([[1,{id:1,fromColumn:1,fromRow:1,toColumn:2,toRow:2,isNpc:false}]]),
        displayMovementRanges:()=>[{id:1,column:1,row:1,diameter:13.5,colour:'#3388ff',isVisible:true}],playerTracker:tracker,targetIds:[4],actionSummary:summary,description};
    const visible=fogPublicState(map);
    return {fog:fogCells(revealedFog),description:playerDescription(visible.description),combatMode:true,round:2,
        actionSummary:visible.tracker.some(e=>e.id === visible.summary?.id && e.isVisible === true) ? visible.summary : null,
        tracker:visible.tracker,movementRanges:playerMovementRanges(visible.ranges),measure:playerMeasure(measure,revealedFog),
        movementTrails:playerMovementTrails(visible.trails,visible.tokens),targetSelection:playerTargetSelection(1,[4],visible.tokens,{range:50,scope:false,aimBonus:1}),
        scene:playerScene({...gmScene,id:1}),tokens:playerTokens(visible.tokens),view};
}
const castSession='alpha-test-regression-0001';
const problems=[];
const gm=connectBattlemapPresentation({session:castSession,readOnly:false,storage,createChannel,onProblem:d=>problems.push(d)});
const cast=[];
const castView=connectBattlemapPresentation({session:castSession,readOnly:true,storage,createChannel,onState:s=>cast.push(s)});
const firstView={x:-40,y:10,scale:1.5,width:800,height:600,imageWidth:2000,imageHeight:1200};
gm.publish(gmSnapshot({tracker:builtRows,view:firstView,measure:{origin:{column:2,row:2},target:{column:4,row:3}}}));
assert.ok(cast.at(-1),'a snapshot with a stale-health Traveller still reaches the Cast View');
const shown=cast.at(-1);
assert.deepEqual(problems,[],'nothing had to be left out');
assert.deepEqual(shown.view,firstView,'zoom and pan reach the Cast View');
assert.deepEqual(shown.tracker.map(e=>e.id),[1,2,4],'with fog on, the Combat Tracker reaches the Cast View with the combatants on revealed squares');
assert.equal(shown.tokens.find(t=>t.id === 1).isCurrent,true,'the current combatant reaches the Cast View');
assert.equal(shown.tokens.find(t=>t.id === 2).isUnconscious,true,'combatant state reaches the Cast View');
assert.equal(shown.tokens.find(t=>t.id === 4).healthColour,'orange','health bars reach the Cast View');
assert.equal(shown.description.name,'Combatant 4','Describe reaches the Cast View');
assert.deepEqual(shown.measure,{fromColumn:2,fromRow:2,toColumn:4,toRow:3},'measurements reach the Cast View');
assert.equal(shown.fog.length,20,'the revealed area reaches the Cast View');
assert.equal(shown.actionSummary.id,1); assert.equal(shown.targetSelection.targetId,4); assert.equal(shown.movementRanges.length,1); assert.equal(shown.movementTrails.length,1);
assert.ok(!JSON.stringify(shown).includes('Hidden sniper') && !JSON.stringify(shown).includes('Fogged brute'),'hidden and fogged combatants stay out of the snapshot');
const secondView={...firstView,x:120,y:-60,scale:3};
gm.publish(gmSnapshot({tracker:builtRows,view:secondView,measure:null}));
assert.deepEqual(cast.at(-1).view,secondView,'later pans and zooms keep arriving'); assert.equal(cast.at(-1).measure,null);

// Should a bad row ever get past the builder, only that row is lost and the GM is told.
const badRow={...builtRows[1],originalStrength:6,originalDexterity:10,originalEndurance:8};
assert.equal(validBattlemapSnapshot({...state,tracker:[badRow]}),false,'the validator still refuses the row');
const thirdView={...firstView,x:5};
gm.publish(gmSnapshot({tracker:[builtRows[0],badRow,builtRows[3]],view:thirdView,measure:{origin:{column:2,row:2},target:{column:4,row:3}}}));
assert.deepEqual(cast.at(-1).view,thirdView,'one bad tracker row no longer freezes the Cast View');
assert.deepEqual(cast.at(-1).tracker.map(e=>e.id),[1,4],'only the bad row is left out');
assert.ok(cast.at(-1).description && cast.at(-1).measure && cast.at(-1).fog.length === 20 && cast.at(-1).actionSummary,'everything else is still cast');
assert.deepEqual(problems.at(-1),['tracker'],'the GM is told the tracker is incomplete');
gm.publish(gmSnapshot({tracker:[builtRows[0],badRow,builtRows[3]],view:firstView,measure:null}));
assert.equal(problems.length,1,'the same problem is reported once, not on every pan');
gm.publish(gmSnapshot({tracker:builtRows,view:firstView,measure:null}));
assert.deepEqual(problems.at(-1),[],'the warning clears once the snapshot is whole again');

// Each optional part is left out on its own.
const whole=gmSnapshot({tracker:builtRows,view:firstView,measure:{origin:{column:2,row:2},target:{column:4,row:3}}});
assert.deepEqual(publishableBattlemapSnapshot(whole),{state:whole,dropped:[]},'a valid snapshot is published untouched');
for(const [part,bad] of [['description',{...describe,characterId:0}],['actionSummary',{...turnSummary,rows:[{label:'Target',value:7}]}],
    ['measure',{fromColumn:2,fromRow:2,toColumn:9,toRow:9}],['targetSelection',{actorId:1,targetId:1}]]) {
    const result=publishableBattlemapSnapshot({...whole,[part]:bad});
    assert.deepEqual(result.dropped,[part],'a bad '+part+' is the only thing left out');
    assert.equal(result.state[part],null); assert.ok(validBattlemapSnapshot(result.state));
    for(const kept of ['description','actionSummary','measure','targetSelection'].filter(name=>name !== part)) assert.deepEqual(result.state[kept],whole[kept]);
    assert.deepEqual(result.state.view,whole.view); assert.deepEqual(result.state.tracker,whole.tracker);
}
const badRanges=publishableBattlemapSnapshot({...whole,movementRanges:[...whole.movementRanges,{...whole.movementRanges[0],diameter:NaN}],movementTrails:[null]});
assert.deepEqual(badRanges.dropped,['movementRanges','movementTrails']); assert.equal(badRanges.state.movementRanges.length,1); assert.equal(badRanges.state.movementTrails.length,0);
const lostCurrent=publishableBattlemapSnapshot({...whole,tracker:[{...whole.tracker[0],healthWidth:140},...whole.tracker.slice(1)]});
assert.deepEqual(lostCurrent.dropped,['tracker','actionSummary'],'the action panel goes with its combatant\'s tracker row');
assert.ok(validBattlemapSnapshot(lostCurrent.state));

// Privacy: salvaging only ever removes, and the map itself is never sent in a state the validator refuses.
const exposed={...whole,tokens:[...whole.tokens,{id:6,characterId:106,name:'Fogged brute',isNpc:true,isVisible:true,column:9,row:9}]};
assert.deepEqual(publishableBattlemapSnapshot(exposed),{state:undefined,dropped:['snapshot']},'a token in fog is never published');
assert.equal(publishableBattlemapSnapshot({...whole,tokens:[{...whole.tokens[0],isVisible:false}]}).state,undefined,'a hidden token is never published');
assert.equal(publishableBattlemapSnapshot({...whole,view:{...whole.view,scale:0}}).state,undefined);
assert.equal(publishableBattlemapSnapshot({...whole,fog:[{column:-1,row:0}]}).state,undefined);
assert.equal(publishableBattlemapSnapshot(undefined).state,undefined); assert.equal(publishableBattlemapSnapshot('x').state,undefined);
const npcLeak=publishableBattlemapSnapshot({...whole,tracker:[...whole.tracker.slice(0,2),{...whole.tracker[2],currentHp:9}]});
assert.ok(!npcLeak.state.tracker.some(e=>e.isNpc),'an NPC row carrying hit points is removed, not published');
const before=cast.length; gm.publish(exposed);
assert.equal(cast.length,before,'an invalid map is not sent'); assert.deepEqual(problems.at(-1),['snapshot'],'and the GM is told the Cast View has stopped');
assert.equal(castProblemMessage([]),null); assert.equal(castProblemMessage(null),null);
assert.match(castProblemMessage(['tracker','description']),/some Combat Tracker rows, the Describe dialog/);
assert.match(castProblemMessage(['snapshot']),/not updating/);
gm.publish(null); assert.equal(cast.at(-1),null,'closing the scene still clears the Cast View'); assert.deepEqual(problems.at(-1),[]);
gm.close(); castView.close();
console.log('Cast View regression passed: stale Traveller health, partial snapshots, GM warning and salvage privacy.');
