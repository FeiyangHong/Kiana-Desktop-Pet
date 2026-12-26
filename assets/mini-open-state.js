// The last module script is the app's already loaded entry point. Reuse its
// public services without starting a new host connection or running factories.
(async function miniLifecycle(open) {
 const doc=window.document;
 async function overlayService(){
  if(!doc?.scripts?.length||!window.electronBridge)return;
  const entry=doc.scripts[doc.scripts.length-1];
  if(entry.type!=='module'||!entry.src)return;
  const url=new URL(entry.src);
  if(url.protocol!=='app:'||url.host!==window.location.host||url.username||url.password||
     url.search||url.hash||!/^\/assets\/[\w-]+\.[a-f0-9]+\.js$/i.test(url.pathname))return;
  const cache=(await import(url.href)).__webpack_require__?.c;
  if(!cache)return;
  for(const record of Object.values(cache)){
   const api=record?.exports;
   if(api && Object.hasOwn(api,'setAppServices') && Object.hasOwn(api,'appServices') &&
      Object.hasOwn(api,'setAppHost'))return {overlay:api.appServices?.avatarOverlay};
  }
 }
 let overlay;
 try{overlay=(await overlayService())?.overlay;}catch{/* Older bundles use the message bridge. */}
 if(open){
  try{
   // Explicit true is idempotent even if a user opens Mini at the same time.
   if(typeof overlay?.toggle==='function'){
    await overlay.toggle({open:true});
    return 'service:requested';
   }
   if(window.electronBridge?.sendMessageFromView){
    await window.electronBridge.sendMessageFromView({type:'avatar-overlay-open'});
    return 'legacy:requested';
   }
  }catch{}
  return 'unavailable';
 }
 return new Promise(resolve=>{
  const modern=typeof overlay?.requestOpenState==='function';
  const receive=event=>{
   const data=event.data;
   if(event.source&&event.source!==window)return;
   if(data?.type==='avatar-overlay-open-state-changed'&&typeof data.isOpen==='boolean')
    finish((modern?'service:':'legacy:')+(data.isOpen?'open':'closed'));
  };
  let done=false;
  function finish(value){
   if(done)return;
   done=true;
   clearTimeout(timer);
   window.removeEventListener('message',receive);
   resolve(value);
  }
  // Parked Mini hides its body with CSS. Do not trust a hidden or incomplete document.
  function mounted(){
   if(doc?.visibilityState!=='visible'||doc.readyState!=='complete'||!window.electronBridge)return false;
   const surface=id=>doc.querySelector('[data-avatar-overlay-native-surface-id="'+id+'"]');
   return surface('composer')&&surface('voice-controls')&&
    (doc.querySelector('[data-codex-pet-state]')||surface('mascot-badge')||doc.querySelector('[data-avatar-overlay-activity-stack-item]'));
  }
  const timer=setTimeout(()=>finish(mounted()?'surface:open':'unknown'),700);
  window.addEventListener('message',receive);
  try{
   const request=modern?overlay.requestOpenState():
    window.electronBridge?.sendMessageFromView?.({type:'avatar-overlay-open-state-request'});
   request?.catch?.(()=>{ /* Keep the bounded surface check available. */ });
  }catch{/* Let the bounded surface check run. */}
 });
})
