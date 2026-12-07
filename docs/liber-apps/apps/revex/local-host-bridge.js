(function(root){
'use strict';
if(root.RevexLocalHost)return;
let serial=0;
const pending=new Map();
function post(action,extra={}){
 const requestId='host_'+Date.now().toString(36)+'_'+(++serial);
 return new Promise((resolve,reject)=>{
  const timer=setTimeout(()=>{pending.delete(requestId);reject(new Error('REVEX desktop host did not respond.'))},30000);
  pending.set(requestId,{resolve,reject,timer});
  try{root.chrome?.webview?.postMessage({type:'revex:host',action,requestId,...extra});}
  catch(error){clearTimeout(timer);pending.delete(requestId);reject(error);}
 });
}
if(root.chrome?.webview){
 root.chrome.webview.addEventListener('message',event=>{
  const row=event.data||{};
  if(row.type!=='revex:host:response'||!row.requestId)return;
  const item=pending.get(row.requestId);if(!item)return;
  clearTimeout(item.timer);pending.delete(row.requestId);
  row.ok?item.resolve(row):item.reject(new Error(row.error||'Desktop host action failed.'));
 });
}
const api=async(path,init={})=>{
 const response=await fetch(path,{cache:'no-store',...init});
 if(!response.ok){
  let detail='';try{const json=await response.json();detail=json.error||json.message||'';}catch(_){}
  throw new Error(detail||('REVEX local service returned '+response.status));
 }
 const type=response.headers.get('content-type')||'';
 return type.includes('application/json')?response.json():response;
};
root.RevexLocalHost=Object.freeze({
 build:'standalone-native-1',
 post,
 api,
 health:()=>api('/api/local/health'),
 getProjectRoot:()=>api('/api/local/project/root'),
 chooseProjectRoot:()=>post('choose-project-root'),
 openProjectRoot:()=>post('open-project-root'),
 ollamaTags:()=>api('/api/local/ollama/tags'),
 chat:(body)=>api('/api/local/ollama/chat',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)})
});
})(window);
