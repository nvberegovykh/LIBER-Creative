(function(root){
'use strict';
if(!root.__REVEX_LOCAL_MODE__)return;
const Store=root.RevexStore;
const api=root.RevexLocalHost;
if(!Store||!api)throw new Error('REVEX local bootstrap requires the native host and the original REVEX Store.');
const $=(selector,base=document)=>base.querySelector(selector);
const encodePath=value=>String(value||'').split('/').map(encodeURIComponent).join('/');
const jsonFile=(files,name)=>files.find(file=>String(file.name||'').toLowerCase()===name);
const originalInit=Store.init.bind(Store);
Store.init=async function(){
 this.fs=null;this.api=null;this.db=null;this.user=null;this.mode='local';this.authSettled=true;this._lastAuthUid=null;
 root.dispatchEvent(new CustomEvent('revex:auth-mode-changed',{detail:{mode:'local',source:'standalone-native-host'}}));
 return 'local';
};
Store.isCloud=()=>false;
const originalListProjects=Store.listProjects.bind(Store);
Store.listProjects=async function(){
 const local=await originalListProjects();
 try{
  const remote=await api.api('/api/local/projects');
  const byId=new Map(local.map(row=>[row.id,row]));
  for(const row of remote||[])byId.set(row.id,{...(byId.get(row.id)||{}),...row});
  return [...byId.values()].sort((a,b)=>String(b.updatedAt||'').localeCompare(String(a.updatedAt||'')));
 }catch(error){console.warn('[REVEX local] project folder enumeration',error);return local;}
};
const originalGetProject=Store.getProject.bind(Store);
Store.getProject=async function(id){
 const saved=await originalGetProject(id);if(saved)return saved;
 try{const rows=await api.api('/api/local/projects');return rows.find(row=>row.id===id)||null;}catch(_){return null;}
};
Store.getLocalPackage=async function(projectId){
 const response=await api.api('/api/local/projects/'+encodeURIComponent(projectId)+'/current');
 return {...response,cloud:false,localOnly:true,projectId:response.projectId,revision:response.revision};
};
const originalSyncPackage=Store.syncPackage.bind(Store);
Store.syncPackage=async function(fileList,preferredProjectId,preferredSpecProjectId){
 const files=Array.from(fileList||[]);
 if(!jsonFile(files,'affected-plan-views.json')){
  files.push(new File([JSON.stringify({schema:'liber.revex.affected-plan-views.v1',revision:null,exportedAt:new Date().toISOString(),source:'standalone-compatible-empty-plan-manifest',changedElementCount:0,hadDeletion:false,views:[]},null,2)],'affected-plan-views.json',{type:'application/json'}));
 }
 const result=await originalSyncPackage(files,preferredProjectId,preferredSpecProjectId);
 if(result.cloud)throw new Error('Standalone mode blocked an unexpected cloud publication.');
 const revision=String(result.revision||'').trim();
 for(const file of files){
  const url='/api/local/projects/'+encodeURIComponent(result.projectId)+'/revisions/'+encodeURIComponent(revision)+'/'+encodeURIComponent(file.name);
  const response=await fetch(url,{method:'POST',headers:{'Content-Type':file.type||'application/octet-stream'},body:file});
  if(!response.ok)throw new Error('Could not store local Revit package file '+file.name+' ('+response.status+').');
 }
 const metadata={
  projectId:result.projectId,revision,syncedAt:result.syncedAt||new Date().toISOString(),
  files:files.map(file=>({name:file.name,size:file.size,type:file.type||''})),
  central:result.project?.central||null,
  elementCount:result.integrity?.counts?.elements||result.viewer?.elements?.length||0,
  scheduleCount:result.integrity?.counts?.schedules||result.design?.schedules?.length||0,
  storage:'local-project-folder'
 };
 const commit=await fetch('/api/local/projects/'+encodeURIComponent(result.projectId)+'/revisions/'+encodeURIComponent(revision)+'/commit',{
  method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(metadata)
 });
 if(!commit.ok)throw new Error('The local Revit revision could not be committed to the selected project folder.');
 const model=files.find(file=>/\.rvxmesh\.gz$/i.test(file.name))||files.find(file=>/\.fbx$/i.test(file.name));
 const fallback=files.find(file=>/\.fbx$/i.test(file.name));
 return {...result,modelUrl:model?'/api/local/projects/'+encodeURIComponent(result.projectId)+'/revisions/'+encodeURIComponent(revision)+'/'+encodeURIComponent(model.name):null,
  modelFormat:model?.name.toLowerCase().endsWith('.rvxmesh.gz')?'rvxmesh-gzip':(model?.name.toLowerCase().endsWith('.fbx')?'fbx':null),
  fallbackModelUrl:fallback?'/api/local/projects/'+encodeURIComponent(result.projectId)+'/revisions/'+encodeURIComponent(revision)+'/'+encodeURIComponent(fallback.name):null,
  cloud:false,localOnly:true};
};
const originalListDesign=Store.listDesignEdits.bind(Store);
Store.listDesignEdits=async function(projectId){
 if(this.isCloud())return originalListDesign(projectId);
 try{return Object.values(JSON.parse(localStorage.getItem('liber.revex.design.'+projectId)||'{}'));}catch(_){return [];}
};
const originalListLibrary=Store.listLibrary.bind(Store);
Store.listLibrary=async function(projectId){
 if(this.isCloud())return originalListLibrary(projectId);
 try{return await api.api('/api/local/docs/'+encodeURIComponent(projectId));}catch(error){console.warn('[REVEX local] documents',error);return [];}
};
const originalUploadLibrary=Store.uploadLibraryFile.bind(Store);
Store.uploadLibraryFile=async function(projectId,file,folderPath='record_in/docs',metadata={}){
 if(this.isCloud())return originalUploadLibrary(projectId,file,folderPath,metadata);
 if(!projectId||!file)throw new Error('Choose a project and a document.');
 const id='manual_'+Date.now().toString(36)+'_'+Math.random().toString(36).slice(2,8);
 const relative=(String(folderPath||'record_in/docs').replace(/^\/+|\/+$/g,'')+'/'+id+'_'+String(file.name||'file').replace(/[\\/:*?"<>|]+/g,'_'));
 const response=await fetch('/api/local/docs/'+encodeURIComponent(projectId)+'/'+encodePath(relative),{method:'POST',headers:{'Content-Type':file.type||'application/octet-stream'},body:file});
 if(!response.ok)throw new Error('Could not save the document into the local project folder ('+response.status+').');
 return {id,type:'file',name:file.name,folderPath,size:file.size||0,mimeType:file.type||'',createdAt:new Date().toISOString(),source:'manual',editable:true,localUrl:'/api/local/docs/'+encodeURIComponent(projectId)+'/'+encodePath(relative),...metadata};
};
const originalFileUrl=Store.fileUrl.bind(Store);
Store.fileUrl=async function(storagePath){
 if(this.isCloud())return originalFileUrl(storagePath);
 if(!storagePath)return null;
 return String(storagePath).startsWith('/')?storagePath:'/api/local/docs/'+encodeURI(String(storagePath).replace(/^\/+/,'')); 
};
const originalEngineering=Store.syncEngineeringPackage?.bind(Store);
if(originalEngineering){
 Store.syncEngineeringPackage=async function(fileList,projectId){
  const files=Array.from(fileList||[]);
  const result=await originalEngineering(files,projectId);
  if(result.cloud)throw new Error('Standalone mode blocked an unexpected cloud Engineering upload.');
  const revision=String(result.revision||'local-engineering');
  const urls=[];
  for(const file of files){
   const relative='Energy/Engineering/'+revision+'/'+file.name;
   const response=await fetch('/api/local/docs/'+encodeURIComponent(projectId)+'/'+encodePath(relative),{method:'POST',headers:{'Content-Type':file.type||'application/octet-stream'},body:file});
   if(!response.ok)throw new Error('Could not store Energy evidence locally: '+file.name);
   urls.push({name:file.name,bytes:file.size||0,url:'/api/local/docs/'+encodeURIComponent(projectId)+'/'+encodePath(relative),cloud:false});
  }
  const saved={...result,cloud:false,artifacts:urls};
  localStorage.setItem('liber.revex.engineering.'+projectId,JSON.stringify({...saved,artifacts:urls}));
  return saved;
 };
}
const originalEngineeringState=Store.getEngineeringState.bind(Store);
Store.getEngineeringState=async function(projectId){
 const value=await originalEngineeringState(projectId);
 if(this.isCloud()||!value)return value;
 const artifacts=(value.artifacts||[]).map(row=>({...row,url:row.url||'/api/local/docs/'+encodeURIComponent(projectId)+'/Energy/Engineering/'+encodeURIComponent(value.revision)+'/'+encodeURIComponent(row.name)}));
 return {...value,artifacts,cloud:false};
};
const originalEnergyResult=Store.publishEnergyResult.bind(Store);
Store.publishEnergyResult=async function(fileList,projectId){
 const files=Array.from(fileList||[]);
 if(this.isCloud())return originalEnergyResult(files,projectId);
 const result=await originalEnergyResult(files,projectId);
 const revision=String(result.revision||'local-energy-result');
 const manifestFile=jsonFile(files,'energy-result.json');
 const artifacts=[];
 for(const file of files){
  if(file===manifestFile)continue;
  const relative='Energy/Results/'+revision+'/'+file.name;
  const response=await fetch('/api/local/docs/'+encodeURIComponent(projectId)+'/'+encodePath(relative),{method:'POST',headers:{'Content-Type':file.type||'application/octet-stream'},body:file});
  if(!response.ok)throw new Error('Could not store Energy result locally: '+file.name);
  artifacts.push({name:file.name,bytes:file.size||0,url:'/api/local/docs/'+encodeURIComponent(projectId)+'/'+encodePath(relative),cloud:false});
 }
 const saved={...result,artifacts,cloud:false};
 localStorage.setItem('liber.revex.energy-result.'+projectId,JSON.stringify(saved));
 return saved;
};
const originalGetEnergyResult=Store.getEnergyResult.bind(Store);
Store.getEnergyResult=async function(projectId){
 const value=await originalGetEnergyResult(projectId);
 if(this.isCloud()||!value)return value;
 const artifacts=(value.artifacts||[]).map(row=>({...row,url:row.url||'/api/local/docs/'+encodeURIComponent(projectId)+'/Energy/Results/'+encodeURIComponent(value.revision)+'/'+encodeURIComponent(row.name)}));
 return {...value,artifacts,cloud:false};
};
Store.ensureProjectChat=async function(){throw new Error('Hosted project chat is disabled in REVEX Standalone. Use local WALLT chat.');};
function addStorageControls(){
 if($('#revex-local-storage-bar'))return;
 const bar=document.createElement('div');bar.id='revex-local-storage-bar';
 bar.style.cssText='position:fixed;right:16px;top:10px;z-index:10050;display:flex;align-items:center;gap:7px;font:11px Segoe UI,sans-serif';
 bar.innerHTML='<span id="revex-local-ai-state" style="color:#9fd8c4;background:#151b24;border:1px solid #354253;border-radius:7px;padding:7px 9px">LOCAL AI</span><button id="revex-local-folder" type="button" style="border:1px solid #48566a;background:#202a38;color:#edf2f8;border-radius:7px;padding:7px 10px;cursor:pointer">Storage folder</button><button id="revex-local-open-folder" type="button" style="border:1px solid #48566a;background:#202a38;color:#edf2f8;border-radius:7px;padding:7px 10px;cursor:pointer" title="Open the selected REVEX project storage folder">Open folder</button>';
 document.body.appendChild(bar);
 $('#revex-local-folder').addEventListener('click',async()=>{
  try{const result=await api.chooseProjectRoot();$('#revex-local-folder').textContent=result.projectRoot.split(/[\\/]/).pop()||'Storage folder';}
  catch(error){console.error(error);alert(error.message);}
 });
 $('#revex-local-open-folder').addEventListener('click',()=>api.openProjectRoot().catch(error=>alert(error.message)));
 Promise.all([api.getProjectRoot(),api.health()]).then(([rootInfo,health])=>{
  $('#revex-local-folder').textContent=rootInfo.name||'Storage folder';
  $('#revex-local-ai-state').textContent='LOCAL AI  /  '+(health.aiProcessing||'local');
 }).catch(()=>{$('#revex-local-ai-state').textContent='LOCAL HOST ERROR';});
}
if(document.readyState==='loading')document.addEventListener('DOMContentLoaded',addStorageControls,{once:true});else addStorageControls();
root.__REVEX_LOCAL_MODE__=true;
root.__REVEX_LOCAL_BOOTSTRAP__={build:'standalone-local-1',cloudRuntime:false,aiEndpoint:'127.0.0.1:11434'};
console.info('[REVEX] Standalone local mode. Hosted Firebase, chat, and Google AI startup are disabled.');
})(window);
