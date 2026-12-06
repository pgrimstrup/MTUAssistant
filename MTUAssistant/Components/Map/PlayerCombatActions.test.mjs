import assert from 'node:assert/strict';
import {renderPlayerActions} from '../../wwwroot/js/PlayerCombatActions.js';
import {validBattlemapSnapshot,connectBattlemapPresentation} from '../../wwwroot/js/BattlemapPresentationSync.js';
class Element {
    constructor(tag){this.tag=tag;this.children=[];this.attributes={};this.textContent='';this.scrollTop=0;}
    appendChild(child){this.children.push(child);return child;}
    replaceChildren(){this.children=[];this.scrollTop=0;}
    setAttribute(key,value){this.attributes[key]=value;}
}
const doc={baseURI:'https://example.test/',createElement:tag=>new Element(tag)};
const host=new Element('aside');
const summary={id:1,characterId:10,name:'Captain <script>',secondary:'Alex',isNpc:false,hasTokenImage:true,
    actions:[{label:'Minor Before',value:'Aim'},{label:'Major Action',value:'Ranged Attack'},{label:'Minor After',value:'None'}],
    rows:[{label:'Combatant',value:'Captain <script>'},{label:'Armour',value:'Suit (DR +12)'},{label:'Weapon',value:'Rifle (100m, 3D)'},{label:'Stance',value:'Prone (-1)'},{label:'Reactions Made',value:'2 Reactions (DM -2)'},{label:'Target',value:'Guard — Short Range (DM +1)'}]};
summary.attackModifiers={rows:[{name:'Gun Combat (Slug)',dm:2},{name:'DEX',dm:1},{name:'Aim',dm:2},{name:'Target behind cover',dm:-2}],total:3,unavailableReason:null};
const state={combatMode:true,round:1,actionSummary:summary,scene:{id:1,campaignId:4,gridSize:100,gridColour:'#000000',gridOpacity:50,gridlineWidth:2},tokens:[],tracker:[{id:1,characterId:10,name:'Captain',isNpc:false,isVisible:true,initiative:10,currentHp:21,healthWidth:100,healthColour:'green'}],view:{x:0,y:0,scale:1,width:800,height:600,imageWidth:1000,imageHeight:1000}};
const all=e=>[e,...e.children.flatMap(all)];
renderPlayerActions(host,state,doc);
const modifierTable=all(host).find(e=>e.tag==='table');
assert.ok(modifierTable,'Cast includes attack modifier table');
assert.deepEqual(all(modifierTable).filter(e=>e.tag==='td').map(e=>e.textContent),['Gun Combat (Slug)','+2','DEX','+1','Aim','+2','Target behind cover','-2','+3']);
assert.ok(all(modifierTable).some(e=>e.textContent==='Total DM'));
assert.equal(host.hidden,false);assert.ok(all(host).some(e=>e.textContent === '2 Reactions (DM -2)'));assert.ok(all(host).some(e=>e.textContent === 'Combatant Summary'));assert.ok(!all(host).some(e=>e.textContent === 'Target Reaction'));assert.ok(!all(host).some(e=>e.textContent === 'Target Reaction Stance'));
assert.equal(all(host).find(e=>e.tag==='h3').textContent,summary.name,'names remain literal text');
assert.equal(all(host).filter(e=>['button','select','input'].includes(e.tag)).length,0,'Cast actions have no controls: no dropdowns, quick selectors or Reset');
const actionRows=all(host).find(e=>e.className==='action-rows');
assert.deepEqual(actionRows.children.map(e=>[e.tag,e.textContent]),[['dt','Minor Before'],['dd','Aim'],['dt','Major Action'],['dd','Ranged Attack'],['dt','Minor After'],['dd','None']],'Cast shows the three rows with the chosen action only');
assert.ok(all(host).some(e=>e.textContent==='Rifle (100m, 3D)'));
host.scrollTop=123;const oldHeading=host.children[0];renderPlayerActions(host,state,doc);assert.equal(host.children[0],oldHeading,'camera broadcasts do not rebuild panel');assert.equal(host.scrollTop,123);
renderPlayerActions(host,{...state,actionSummary:{...summary,isNpc:true}},doc);
assert.ok(!all(host).some(e=>['Armour','Weapon','Suit (DR +12)','Rifle (100m, 3D)'].includes(e.textContent)),'enemy equipment never rendered');
assert.ok(!all(host).some(e=>e.tag==='table'),'NPC attack modifiers never rendered');
renderPlayerActions(host,{...state,actionSummary:{...summary,attackModifiers:{rows:[{name:'DEX',dm:0},{name:'Reactions Made',dm:-2}],total:-2,unavailableReason:'Select a target to calculate attack modifiers.'}}},doc);
assert.ok(all(host).some(e=>e.textContent==='-2'));
assert.ok(all(host).some(e=>e.textContent==='0'),'zero DM is shown');
assert.ok(all(host).some(e=>e.textContent==='Select a target to calculate attack modifiers.'));
assert.equal(host.scrollTop,123,'modifier updates preserve scrolling');
renderPlayerActions(host,{...state,actionSummary:{...summary,attackModifiers:null}},doc);
assert.ok(!all(host).some(e=>e.tag==='table'),'table clears without modifiers');
assert.ok(validBattlemapSnapshot(state));
assert.equal(validBattlemapSnapshot({...state,actionSummary:{...summary,attackModifiers:{rows:summary.attackModifiers.rows,total:99}}}),false,'incorrect modifier totals rejected');
assert.equal(validBattlemapSnapshot({...state,actionSummary:{...summary,attackModifiers:{rows:[{name:'DEX',dm:'1'}],total:1}}}),false,'nonnumeric modifiers rejected');
assert.equal(validBattlemapSnapshot({...state,actionSummary:{...summary,id:99}}),false,'hidden actors rejected');
assert.equal(validBattlemapSnapshot({...state,actionSummary:{...summary,isNpc:true}}),false,'enemy gear rejected in public payload');
const {actions:_,...withoutActions}=summary;
assert.equal(validBattlemapSnapshot({...state,actionSummary:withoutActions}),false,'action rows are required');
assert.equal(validBattlemapSnapshot({...state,actionSummary:{...summary,actions:[{label:'Minor Before',value:{weapon:'Rifle'}}]}}),false,'action rows carry text only');
assert.equal(validBattlemapSnapshot({...state,actionSummary:{...summary,actions:[...summary.actions,{label:'GM note',value:'ambush'}]}}),false,'no more than the three action rows');
const values=new Map(),ports=[];
const createChannel=name=>{const port={name,postMessage(data){for(const p of ports)if(p!==port&&p.name===name)p.onmessage?.({data});},close(){}};ports.push(port);return port;};
const storage={getItem:key=>values.get(key)??null,setItem:(key,value)=>values.set(key,value)};
const admin=connectBattlemapPresentation({session:'combat-action-summary-1234',readOnly:false,storage,createChannel});admin.publish(state);
let received;const cast=connectBattlemapPresentation({session:'combat-action-summary-1234',readOnly:true,storage,createChannel,onState:s=>received=s});
assert.deepEqual(received.actionSummary,summary,'late cast receives action selection and modifier breakdown');
const updatedModifiers={rows:[{name:'DEX',dm:0},{name:'Long Range',dm:-2}],total:-2,unavailableReason:null};
admin.publish({...state,actionSummary:{...summary,attackModifiers:updatedModifiers}});
assert.deepEqual(received.actionSummary.attackModifiers,updatedModifiers,'modifier changes broadcast live');
admin.publish({...state,actionSummary:{...summary,rows:[{label:'Stance',value:'Prone (-1)'}]}});assert.equal(received.actionSummary.rows[0].value,'Prone (-1)');
admin.publish({...state,actionSummary:null});assert.equal(received.actionSummary,null);
cast.close();admin.close();
renderPlayerActions(host,{...state,combatMode:false},doc);assert.equal(host.hidden,true);
renderPlayerActions(host,null,doc);assert.equal(host.children.length,0);
console.log('Cast actions are read-only, preserve selections/scroll, update live/late, hide enemy gear and hidden actors, and clear outside combat.');

const multi={...summary,attackModifiers:null,targetAttackModifiers:[{targetId:1,name:'One',modifiers:summary.attackModifiers},{targetId:1,name:'Two',modifiers:updatedModifiers}]};
renderPlayerActions(host,{...state,actionSummary:multi},doc);
assert.equal(all(host).filter(e=>e.tag==='table').length,1);
assert.ok(all(host).some(e=>e.textContent==='One / Two'));
assert.ok(all(host).some(e=>e.textContent==='+3 / -2'));
assert.ok(all(host).some(e=>e.textContent==='-2 / 0'));
assert.equal(all(host).filter(e=>e.textContent==='DEX').length,1);
assert.ok(validBattlemapSnapshot({...state,actionSummary:multi}));
assert.equal(validBattlemapSnapshot({...state,actionSummary:{...multi,isNpc:true,rows:[]}}),false);
assert.equal(validBattlemapSnapshot({...state,actionSummary:{...multi,targetAttackModifiers:[{...multi.targetAttackModifiers[0],targetId:99}]}}),false);
console.log('Cast renders per-target Full Auto modifiers and rejects private data.');
