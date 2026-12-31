import {validate,installMap,fileOrNull,fingerprint} from './maps.mjs'
const $=id=>document.getElementById(id)
const version='0.3.0'
let promptEvent,busy=false,folder
$('version').textContent='Launcher v'+version
$('install').hidden=matchMedia('(display-mode: standalone)').matches
window.addEventListener('beforeinstallprompt',event=>{
 event.preventDefault()
 promptEvent=event
 $('hint').textContent=''
})
window.addEventListener('appinstalled',()=>{
 $('install').hidden=true
 $('hint').textContent='Installed. Open PinParty Launcher from Start.'
})
$('install').onclick=async()=>{
 if(!promptEvent){
  $('hint').textContent='In Chrome or Edge on Windows, use the install icon in the address bar or the browser menu to install this page as an app. If already installed, open it from Start.'
  return
 }
 const current=promptEvent
 promptEvent=null
 await current.prompt()
}
if('serviceWorker' in navigator)navigator.serviceWorker.register('./sw.js',{updateViaCache:'none'}).catch(()=>{$('hint').textContent='Open in a regular Chrome or Edge window to install.'})
async function json(url){
 const r=await fetch(url,{cache:'no-store'})
 if(!r.ok)throw Error('Cannot reach the latest release.')
 return r.json()
}
async function check(manual=false){
 if(busy)return
 try{
  const release=await json('version.json')
  if(busy)return
  if(release.version!==version){
   if(sessionStorage.lastReload!==release.version){
    sessionStorage.lastReload=release.version
    location.reload()
   }else $('hint').textContent='Update pending. Close and reopen the launcher in a minute.'
  }else{
   sessionStorage.removeItem('lastReload')
   if(manual)$('hint').textContent='Launcher up to date. Check your maps below with Nights closed.'
  }
 }catch{$('hint').textContent='Could not check updates. Check your connection.'}
}
$('refresh').onclick=()=>check(true)
check()
setInterval(()=>check(),600000)
$('maps').onclick=async()=>{
 if(busy)return
 if(!window.showDirectoryPicker){$('info').textContent='Use Chrome or Edge on Windows.';return}
 busy=true
 $('maps').disabled=true
 $('info').textContent=''
 try{
  const root=await showDirectoryPicker({id:'pinparty',mode:'readwrite',...(folder?{startIn:folder}:{})})
  $('game').textContent='Checking…'
  $('hero').textContent='Unchecked'
  $('mapState').textContent='Unchecked'
  if(!await fileOrNull(root,'PeggleNights.exe')){
   $('game').textContent='Not detected'
   throw Error('Choose the folder containing PeggleNights.exe.')
  }
  folder=root
  $('game').textContent='Nights detected'
  const catalog=validate(await json('catalog.json'))
  const levels=await root.getDirectoryHandle('levelpacks',{create:true})
  let count=0
  const lines=[]
  for(const pack of catalog.packs){
   try{
    const action=await installMap(levels,pack)
    lines.push(action+' · '+pack.maps.join(', ')+' v'+pack.version)
    count++
   }catch(e){lines.push(pack.file+' · '+e.message)}
  }
  $('mapState').textContent=count+' of '+catalog.packs.length+' verified'
  $('info').textContent=lines.join('\n')
  $('hero').textContent='Mod not verified'
  try{
   const mods=await root.getDirectoryHandle('mods')
   const dll=await fileOrNull(mods,'Moonfall.dll')
   if(dll&&(await fileOrNull(mods,'cache.bin'))?.size&&await fileOrNull(root,'Haggle.exe')&&await fingerprint(dll)===catalog.akari.sha256)
    $('hero').textContent='v'+catalog.akari.version+' files detected'
  }catch{}
 }catch(e){
  if(e.name!=='AbortError')$('info').textContent=e.name==='NotAllowedError'?'Folder access unavailable. Copy the bundled file from docs/packs to levelpacks if the destination file is missing.':e.message
 }finally{busy=false;$('maps').disabled=false}
}
