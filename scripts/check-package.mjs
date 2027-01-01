// Run on the staged payload after MakeAppx validation and round-trip extraction.
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { createHash } from 'node:crypto'
import { join,basename } from 'node:path'
const root=process.argv[2]
const read=file=>readFileSync(join(root,file))
const manifest=JSON.parse(read('content.json'))
const ids=new Map(manifest.components.map(c=>[c.id,c]))
assert.equal(ids.size,manifest.components.length)
for(const c of ids.values()){
 for(const edition of c.editions){
  for(const id of c.requires)assert.ok(ids.get(id)?.editions.includes(edition),c.id+' missing '+id)
  if(c.kind==='character')assert.ok(c.requires.some(id=>ids.get(id).kind==='integration'))
  for(const f of c.files){
   assert.ok(f.root==='app'||f.root==='game')
   const bytes=read(f.root==='app'?f.path:join('content',edition,basename(f.path)))
   assert.equal(bytes.length,f.size)
   assert.equal(createHash('sha256').update(bytes).digest('hex'),f.sha256)
  }
 }
}
assert.equal(ids.get('akari').kind,'character')
assert.deepEqual(ids.get('akari').editions,['nights'])
assert.ok(ids.get('akari').requires.includes('bridge'))
assert.ok(ids.get('bridge').files.some(f=>f.path==='PinPartyBridge.dll'&&f.root==='app'))
assert.ok(ids.get('moonfall-shrine').files.some(f=>f.path==='levelpacks/Moonfall.pak'&&f.root==='game'))
console.log('Package verified across both editions:',[...ids.keys()].join(', '))
