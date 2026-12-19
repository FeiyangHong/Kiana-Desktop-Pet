// Read only notification metadata already held by the main app.
// No message text, tokens, prompts, tool arguments, clicks, or read acknowledgments.
(()=>{
 const clients=new Set(),rows=new Map();let ready=false;
 const fiberOf=el=>el[Object.keys(el).find(k=>k.startsWith('__reactFiber$'))];
 const validId=id=>typeof id==='string'&&/^[a-zA-Z0-9_-]{1,160}$/.test(id);
 const waitingFlag=flag=>flag==='waitingOnApproval'||flag==='waitingOnUserInput';
 const order={waiting:0,failed:1,running:2,review:3,idle:4};
 for(const element of [...document.querySelectorAll('button')].slice(0,8)){
  let fiber=fiberOf(element);
  for(let depth=0;fiber&&depth<100;depth++,fiber=fiber.return){
   const props=fiber.memoizedProps;
   for(const name of ['value','client']){
    const client=props?.[name];if(typeof client?.getQueryCache!=='function'||clients.has(client))continue;
    clients.add(client);
    for(const query of client.getQueryCache().getAll()){
     if(!['recent-conversations-meta','recent-conversations'].includes(query.queryKey?.[0])||query.state?.status!=='success'||!Array.isArray(query.state.data))continue;
     ready=true;
     for(const item of query.state.data){
      if(!validId(item?.id))continue;
      // Navigation below matches the native local-task notification action.
      if(item.hostId&&item.hostId!=='local')continue;
      const runtime=item.threadRuntimeStatus,flags=runtime?.activeFlags||[],requests=Array.isArray(item.requests)?item.requests:[];
      const turns=Array.isArray(item.turns)?item.turns:[];const turn=turns.length?turns[turns.length-1]:null;
      const waiting=(Array.isArray(flags)&&flags.some(waitingFlag))||requests.some(r=>['item/tool/requestUserInput','item/tool/requestOptionPicker','item/commandExecution/requestApproval','item/fileChange/requestApproval','item/permissions/requestApproval','item/tool/requestMcpServerElicitation'].includes(r?.method));
      const running=runtime?.type==='active'||item.resumeState==='resuming'||turn?.status==='inProgress';
      const failed=runtime?.type==='systemError'||turn?.status==='failed';
      const state=waiting?'waiting':failed?'failed':running?'running':item.hasUnreadTurn===true?'review':'idle';
      const stamp=Number(item.updatedAt)||0,previous=rows.get(item.id);
      if(!previous||stamp>=previous.updatedAt)rows.set(item.id,{id:item.id,state,title:typeof item.title==='string'?item.title.slice(0,100):'',updatedAt:stamp});
     }
    }
   }
  }
 }
 // Newer builds can leave recent-conversations-meta pending indefinitely.
 // Use mounted local rows only when the original source has no successful result.
 // A selected row is not necessarily running. Its summary may be absent, while
 // its status component still reports the actual loading/unread indicator.
 if(!ready){
  for(const el of document.querySelectorAll('[data-app-action-sidebar-thread-row]')){
   const attr=name=>el.getAttribute?.('data-app-action-sidebar-thread-'+name);
   if(attr('kind')!=='local'||attr('host-id')!=='local')continue;
   const key=attr('id')||'',id=key.slice(6);
   if(!key.startsWith('local:')||!validId(id))continue;
   let indicator=null,meta=null,fiber=fiberOf(el);
   // React may keep the previous fiber on a reused row after its badge changes.
   const propsKey=Object.keys(el).find(k=>k.startsWith('__reactProps$'));
   if(propsKey&&fiber?.alternate&&fiber.memoizedProps!==el[propsKey]&&fiber.alternate.memoizedProps===el[propsKey])fiber=fiber.alternate;
   for(let depth=0;fiber&&depth<64;depth++,fiber=fiber.return){
    const props=fiber.memoizedProps;
    if(props?.conversationId!==id)continue;
    if(props.hostId!=null&&props.hostId!=='local')break;
    if(!indicator&&typeof props.statusState?.type==='string')indicator=props.statusState;
    if(props.hostId==='local'&&typeof props.isUnread==='boolean'){
     meta=props;
     break;
    }
   }
   if(!meta)continue;
   const summary=meta.threadSummary;
   if(summary&&(summary.conversationId!==id||summary.hostId!=='local'))continue;
   const runtime=summary?.threadRuntimeStatus,kind=indicator?.type;
   const waiting=kind==='waiting'||waitingFlag(kind)||(Array.isArray(runtime?.activeFlags)&&runtime.activeFlags.some(waitingFlag));
   const failed=kind==='error'||kind==='failed'||runtime?.type==='systemError';
   const running=kind==='loading'||kind==='running'||runtime?.type==='active';
   const unread=indicator?.unread??meta.isUnread;
   if(!waiting&&!failed&&!running&&kind!=='idle'&&!['idle','notLoaded'].includes(runtime?.type))continue;
   ready=true;
   const state=waiting?'waiting':failed?'failed':running?'running':unread?'review':'idle';
   const updatedAt=Number(summary?.updatedAt)||null,previous=rows.get(id);
   if(previous&&(previous.updatedAt>updatedAt||(previous.updatedAt===updatedAt&&order[previous.state]<=order[state])))continue;
   const title=state==='idle'?'':(attr('title')||summary?.title||'');
   rows.set(id,{id,state,title:typeof title==='string'?title.slice(0,100):'',updatedAt});
  }
 }
 const notices=[...rows.values()].filter(r=>r.state!=='idle').sort((a,b)=>order[a.state]-order[b.state]||b.updatedAt-a.updatedAt).slice(0,100);
 return JSON.stringify({ready,notices});
})()
