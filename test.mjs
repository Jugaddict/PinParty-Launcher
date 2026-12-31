import assert from 'node:assert/strict'
import fs from 'node:fs'
import {validate,installMap,fingerprint} from './docs/maps.mjs'
const read=name=>fs.readFileSync('docs/'+name,'utf8')
const catalog=validate(JSON.parse(read('catalog.json')))
assert.ok(read('app.mjs').includes("const version='"+JSON.parse(read('version.json')).version+"'"))
for(const icon of JSON.parse(read('app.webmanifest')).icons)assert.ok(fs.existsSync('docs/'+icon.src))
const pack=catalog.packs[0]
for(const file of ['../test.pak','test.exe','a/b.pak'])assert.throws(()=>validate({packs:[{...pack,file}]}))
const data=new Blob(['new'])
let disk=null,writes=0
const dir={async getFileHandle(name,{create}={}){
 if(!disk&&!create)throw new DOMException('missing','NotFoundError')
 return {getFile:async()=>disk,createWritable:async()=>({write:async b=>{disk=b;writes++},close:async()=>{}})}
}}
const stub={...pack,sha256:await fingerprint(data)}
global.fetch=async()=>new Response(data)
await assert.rejects(installMap(dir,pack),/match/)
assert.equal(await installMap(dir,stub),'Installed')
assert.equal(await installMap(dir,stub),'Verified')
disk=new Blob(['custom'])
await assert.rejects(installMap(dir,stub),/Kept/)
assert.equal(writes,1)
assert.equal(await installMap(dir,{...stub,previous:[await fingerprint(disk)]}),'Updated')
assert.equal(writes,2)
console.log('Catalog, versions, icons, integrity, install, verify, conflict and update checks passed.')
