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
// Main window fallback. The active thread has a prefixed row ID but no summary.
const sidebar=(...elements)=>JSON.parse(vm.runInNewContext(script,{document:{querySelectorAll:sel=>sel==='button'?[element]:elements}}));
function row(id,kind='idle',options={}){
 const {host='local',rowKind='local',selected=false,unread=false,summary=null,propsId=id,propsHost=host}=options;
 const attrs={'host-id':host,kind:rowKind,id:'local:'+id,title:'标题 '+id,active:String(selected),selected:String(selected)};
 const meta={conversationId:propsId,hostId:propsHost,isUnread:unread,threadSummary:summary};
 Object.defineProperty(meta,'turns',{get(){throw Error('Must not read thread contents')}});
 return {getAttribute:k=>attrs[k.replace('data-app-action-sidebar-thread-','')],
  __reactFiber$row:{memoizedProps:{conversationId:propsId,statusState:{type:kind,unread}},return:{memoizedProps:meta,return:null}}};
}
status='pending';
const active=row('task-1','loading',{selected:true}),idle=row('task-2','idle',{selected:true});
assert.deepStrictEqual(sidebar(active,active,idle),{ready:true,notices:[{id:'task-1',state:'running',title:'标题 task-1',updatedAt:null}]});
assert.deepStrictEqual(sidebar(idle),{ready:true,notices:[]});
const reused=row('task-2','loading');
reused.__reactFiber$row.alternate=idle.__reactFiber$row;
reused.__reactProps$row=idle.__reactFiber$row.memoizedProps;
assert.deepStrictEqual(sidebar(reused),{ready:true,notices:[]});
assert.deepStrictEqual(sidebar(),{ready:false,notices:[]});
assert.equal(sidebar(row('task-1','idle',{unread:true})).notices[0].state,'review');
assert.equal(sidebar(row('task-1','error')).notices[0].state,'failed');
const summary={conversationId:'task-1',hostId:'local',updatedAt:123,threadRuntimeStatus:{type:'active',activeFlags:['waitingOnApproval']}};
assert.deepStrictEqual(sidebar(row('task-1','loading',{summary})).notices.map(n=>[n.state,n.updatedAt]),[['waiting',123]]);
assert.equal(sidebar(row('task-1','idle',{summary:{...summary,threadRuntimeStatus:{type:'systemError'}}})).notices[0].state,'failed');
assert.deepStrictEqual(sidebar(active,row('task-2','waiting'),row('task-3','failed')).notices.map(n=>n.state),['waiting','failed','running']);
for(const bad of [row('task-1','unknown'),row('bad/id','loading'),row('id','loading',{host:'remote'}),
 row('id','loading',{rowKind:'cloud'}),row('id','loading',{propsId:'other'}),row('id','loading',{propsHost:'remote'}),
 row('id','loading',{summary}),row('task-1','idle',{summary:{...summary,hostId:'remote'}})])
 assert.deepStrictEqual(sidebar(bad),{ready:false,notices:[]});
status='success';rows=[];
assert.deepStrictEqual(sidebar(active),{ready:true,notices:[]});
rows=[item('task-3',{type:'active'})];
assert.deepStrictEqual(sidebar(active).notices.map(n=>n.id),['task-3']);
const lifecycle=fs.readFileSync(path.join(root,'assets/mini-open-state.js'),'utf8');
async function serviceTests(){
 const entry={type:'module',src:'app://local/assets/345.aabb11.js'};
 const calls=[];
 let listener,opened=false;
 const overlay={
  toggle:arg=>{calls.push(arg.open);opened=arg.open;},
  requestOpenState:()=>listener({data:{type:'avatar-overlay-open-state-changed',isOpen:opened}})
 };
 const exports={setAppHost(){},setAppServices(){},appServices:{avatarOverlay:overlay}};
 const window={document:{scripts:[entry]},location:{host:'local'},
  addEventListener:(_,f)=>listener=f,removeEventListener:()=>listener=null,
  electronBridge:{sendMessageFromView:m=>calls.push(m.type)}};
 const load=async url=>{
  calls.push(url);
  return {__webpack_require__:{c:{changedModuleId:{exports}}}};
 };
 const run=open=>vm.runInNewContext(lifecycle.replace('import(url.href)','load(url.href)')+'('+open+')',
  {window,load,URL,setTimeout,clearTimeout});
 assert.equal(await run(false),'service:closed');
 assert.equal(await run(true),'service:requested');
 assert.equal(await run(true),'service:requested');
 assert.equal(await run(false),'service:open');
 assert.equal(listener,null);
 assert.deepStrictEqual(calls,[entry.src,entry.src,true,entry.src,true,entry.src]);
 calls.length=0;
 entry.src='https://external.invalid/assets/345.aabb11.js';
 assert.equal(await run(true),'legacy:requested');
 assert.deepStrictEqual(calls,['avatar-overlay-open']);
 entry.src='app://local/assets/123.abc.js';
 overlay.toggle=()=>{throw Error('unavailable')};
 assert.equal(await run(true),'unavailable');
 assert.equal(calls.length,2);
}
async function health(value,document,expected){
 let listener,timer,cleaned=0,requests=0;
 const result=vm.runInNewContext(lifecycle+"(false)",{setTimeout:f=>(timer=f,1),clearTimeout:()=>{},window:{
  document,addEventListener:(_,f)=>listener=f,removeEventListener:()=>cleaned++,
  electronBridge:{sendMessageFromView:m=>{assert.equal(m.type,'avatar-overlay-open-state-request');requests++;}}
 }});
 await new Promise(setImmediate);
 if(value!==null)listener({data:{type:'avatar-overlay-open-state-changed',isOpen:value}});
 timer();
 assert.equal(await result,expected==='unknown'?expected:(value===null?'surface:':'legacy:')+expected);assert.equal(cleaned,1);assert.equal(requests,1);
}
function mini(markers,visibilityState='visible',readyState='complete'){
 return {visibilityState,readyState,querySelector:selector=>markers.some(name=>selector.includes(name))?{}:null};
}
(async()=>{
 await serviceTests();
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
 console.log('PASS: notification metadata, local sidebar fallback, source priority, matching and deduplication, native lifecycle, visible Mini fallback, hidden and incomplete surfaces, listener cleanup');
})().catch(e=>{console.error(e);process.exitCode=1});
