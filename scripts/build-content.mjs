// Collects components/ into out/content and writes content.json with a hash for every file.
// Usage: node scripts/build-content.mjs <version> [folder holding built app files]
import fs from 'node:fs'
import path from 'node:path'
import {createHash} from 'node:crypto'
import {fileURLToPath} from 'node:url'

const root=path.join(path.dirname(fileURLToPath(import.meta.url)),'..')
const [version,appFiles]=process.argv.slice(2)
const {version:declared,minVersion}=JSON.parse(fs.readFileSync(path.join(root,'version.json'),'utf8'))
if(!version||version.replace(/-.*/,'')!==declared)throw Error(`version.json says ${declared}, but this build is ${version}`)
const out=path.join(root,'out','content')
fs.rmSync(out,{recursive:true,force:true})
fs.mkdirSync(out,{recursive:true})

const components=[]
for(const id of fs.readdirSync(path.join(root,'components')).sort()){
 const dir=path.join(root,'components',id)
 if(!fs.statSync(dir).isDirectory())continue
 const c=JSON.parse(fs.readFileSync(path.join(dir,'component.json'),'utf8'))
 if(c.id!==id)throw Error(`${id}: folder name and id differ`)
 const files=(c.files??[]).map(f=>{
  const from=f.root==='app'?path.join(appFiles??'',f.path):path.join(dir,f.source)
  const bytes=fs.readFileSync(from)
  if(f.root==='game')for(const edition of c.editions){
   const to=path.join(out,edition,path.basename(f.path))
   if(fs.existsSync(to))throw Error(`${id}: ${f.path} is already used by another component`)
   fs.mkdirSync(path.dirname(to),{recursive:true})
   fs.writeFileSync(to,bytes)
  }
  return {root:f.root,path:f.path,sha256:createHash('sha256').update(bytes).digest('hex'),size:bytes.length,previous:f.previous??[]}
 })
 components.push({id,name:c.name,version:c.version,kind:c.kind,editions:c.editions,requires:c.requires??[],description:c.description??'',files})
}
fs.writeFileSync(path.join(root,'out','content.json'),JSON.stringify({schema:1,version,minVersion:minVersion===declared?version:minVersion,components},null,1)+'\n')
console.log(`content.json ${version}: ${components.map(c=>c.id+' '+c.version).join(', ')}`)
