// Ask native lifecycle state: a retained DOM can outlive a closed Mini window.
new Promise(resolve=>{
 let done=false;const finish=value=>{if(done)return;done=true;clearTimeout(timer);window.removeEventListener('message',receive);resolve(value);};
 const receive=event=>{const data=event.data;if(data?.type==='avatar-overlay-open-state-changed'&&typeof data.isOpen==='boolean')finish(data.isOpen?'open':'closed');};
 // Some Mini builds still render live controls but never answer the lifecycle
 // request. A parked Mini hides its body with CSS, not the document itself.
 const onTimeout=()=>{
  const doc=window.document;
  if(doc?.visibilityState!=='visible'||doc.readyState!=='complete'||!window.electronBridge?.sendMessageFromView)return finish('unknown');
  const surface=id=>doc.querySelector('[data-avatar-overlay-native-surface-id="'+id+'"]');
  const mounted=surface('composer')&&surface('voice-controls')&&
   (doc.querySelector('[data-codex-pet-state]')||surface('mascot-badge')||doc.querySelector('[data-avatar-overlay-activity-stack-item]'));
  finish(mounted?'open':'unknown');
 };
 const timer=setTimeout(onTimeout,700);
 window.addEventListener('message',receive);
 try{const result=window.electronBridge?.sendMessageFromView?.({type:'avatar-overlay-open-state-request'});if(result?.catch)result.catch(()=>finish('unknown'));}catch{finish('unknown');}
})
