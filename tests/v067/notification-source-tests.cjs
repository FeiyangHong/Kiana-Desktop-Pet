const fs=require('fs'),vm=require('vm'),assert=require('assert'),path=require('path');
const root=path.resolve(__dirname,'../..'),script=fs.readFileSync(path.join(root,'assets/main-notification-state.js'),'utf8');
let rows=[],status='success';const query={queryKey:['recent-conversations-meta'],get state(){return {status,data:rows}}};
const client={getQueryCache:()=>({getAll:()=>[query,query]})};
const fiber={memoizedProps:{client},return:null};const element={__reactFiber$test:fiber};
const run=()=>JSON.parse(vm.runInNewContext(script,{document:{querySelectorAll:()=>[element,element]}}));
const item=(id,runtime,unread=false)=>({id,hostId:'local',title:'测试任务',threadRuntimeStatus:runtime,hasUnreadTurn:unread,updatedAt:1});
rows=[item('task-1',{type:'active',activeFlags:[]})];let v=run();assert(v.ready);assert.equal(v.notices.length,1);assert.equal(v.notices[0].state,'running');
rows=[item('task-1',{type:'idle'},true)];assert.equal(run().notices[0].state,'review');
rows=[item('task-1',{type:'idle'},false)];assert.equal(run().notices.length,0);
for(const flag of ['waitingOnApproval','waitingOnUserInput']){rows=[item('task-1',{type:'active',activeFlags:[flag]})];assert.equal(run().notices[0].state,'waiting');}
rows=[item('task-1',{type:'systemError'})];assert.equal(run().notices[0].state,'failed');
rows=[item('bad-id\"',{type:'active'}),{...item('remote',{type:'active'}),hostId:'other'}];assert.equal(run().notices.length,0);
rows=[item('task-1',{type:'active'})];Object.defineProperty(rows[0],'turns',{get:()=>[]});Object.defineProperty(rows[0],'prompt',{get:()=>{throw Error('Prompt must not be read');}});assert.equal(run().notices.length,1);
status='error';assert.equal(run().ready,false);assert.equal(run().notices.length,0);
const lifecycle=fs.readFileSync(path.join(root,'assets/mini-open-state.js'),'utf8');
async function health(value,document,expected){
 let listener,timer,cleaned=0,requests=0;
 const result=vm.runInNewContext(lifecycle,{setTimeout:f=>(timer=f,1),clearTimeout:()=>{},window:{
  document,addEventListener:(_,f)=>listener=f,removeEventListener:()=>cleaned++,
  electronBridge:{sendMessageFromView:m=>{assert.equal(m.type,'avatar-overlay-open-state-request');requests++;}}
 }});
 if(value!==null)listener({data:{type:'avatar-overlay-open-state-changed',isOpen:value}});
 timer();
 assert.equal(await result,expected);assert.equal(cleaned,1);assert.equal(requests,1);
}
function mini(markers,visibilityState='visible',readyState='complete'){
 return {visibilityState,readyState,querySelector:selector=>markers.some(name=>selector.includes(name))?{}:null};
}
(async()=>{
 const controls=['composer','voice-controls'],full=[...controls,'data-codex-pet-state'];
 await health(true,undefined,'open');
 await health(false,mini(full),'closed');
 await health(null,undefined,'unknown');
 await health(null,mini(full),'open');
 await health(null,mini([...controls,'mascot-badge']),'open');
 await health(null,mini([...controls,'data-avatar-overlay-activity-stack-item']),'open');
 await health(null,mini(full,'hidden'),'unknown');
 await health(null,mini(full,'visible','loading'),'unknown');
 await health(null,mini(controls),'unknown');
 await health(null,mini(['data-codex-pet-state']),'unknown');
 console.log('PASS: notification metadata, native lifecycle, visible Mini fallback, hidden and incomplete surfaces, listener cleanup');
})().catch(e=>{console.error(e);process.exitCode=1});
