// Build a standalone desktop shortcut target. Only data files come from stable at runtime.
import fs from 'node:fs'
import {createHash} from 'node:crypto'
import {validate} from './docs/maps.mjs'
const catalog=validate(JSON.parse(fs.readFileSync('docs/catalog.json')))
const assets={}
for(const pack of catalog.packs){
 const bytes=fs.readFileSync('docs/packs/'+pack.file)
 if(createHash('sha256').update(bytes).digest('hex')!==pack.sha256)throw Error('Wrong bundled map')
 assets[pack.sha256]=bytes.toString('base64')
}
const read=name=>fs.readFileSync('docs/'+name,'utf8')
const base='https://raw.githubusercontent.com/Jugaddict/PinParty-Launcher/stable/docs/'
const version=JSON.parse(read('version.json')).version
const imports=read('maps.mjs').replace('export function','function').split('export {')[0]
const app=read('app.mjs')
const script='const embedded='+JSON.stringify(assets)+';const fallback='+JSON.stringify(catalog)+';\n'+imports+app.slice(app.indexOf('const $='),app.indexOf("$('install').hidden"))+
 `async function json(file){
 try{
 const response=await fetch('${base}'+file,{cache:'no-store',credentials:'omit',redirect:'error'})
 if(!response.ok)throw Error('Could not reach the stable release.')
 return await response.json()
 }catch(error){
  if(file!=='catalog.json')throw error
  $('hint').textContent='Offline. Checking bundled maps only.'
  return fallback
 }
}
async function check(){
 try{
 const latest=await json('version.json')
 $('hint').textContent=latest.version===version?'Installer is current. Close Nights before updating maps.':'A newer installer is available. Refresh your shortcut from the repository.'
 }catch{$('hint').textContent='Cannot check for updates. Check your internet connection.'}
}
$('refresh').onclick=check
check()
`+app.slice(app.indexOf("$('maps').onclick")).replace("installMap(levels,pack)", "installMap(levels,pack,embedded[pack.sha256]?new Blob([Uint8Array.from(atob(embedded[pack.sha256]),c=>c.charCodeAt(0))]):null)")
const html=read('index.html')
 .replace("default-src 'self';","default-src 'none'; img-src data:; script-src 'unsafe-inline';")
 .replace(/<link rel="manifest".*$/m,'')
 .replace('src="icon192.png"','src="data:image/png;base64,'+fs.readFileSync('docs/icon192.png').toString('base64')+'"')
 .replaceAll('PinParty Launcher','PinParty Mod Installer')
 .replace('pinparty / launcher','pinparty / mod installer')
 .replace('<button id="install">Install launcher</button>','')
 .replace('Choose Nights folder','Update maps &amp; check Akari')
 .replace('<script type="module" src="app.mjs"></script>',()=>'<script type="module">'+script.replace('Launcher v','Installer v')+'</script>')
if(process.argv.includes('--check')){
 if(fs.readFileSync('Mod Installer.html','utf8').replaceAll('\r','')!==html.replaceAll('\r',''))throw Error('Rebuild the local installer')
}else fs.writeFileSync('Mod Installer.html',html)
