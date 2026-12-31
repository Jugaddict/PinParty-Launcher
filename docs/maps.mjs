export function validate(catalog){
 const names=new Set()
 if(!catalog.packs?.length)throw Error('No maps available.')
 for(const p of catalog.packs){
  if(!/^[a-z0-9_-]+\.pak$/i.test(p.file)||names.has(p.file.toLowerCase())||
     !p.url.startsWith('https://raw.githubusercontent.com/Jugaddict/')||
     ![p.sha256,...p.previous].every(s=>/^[0-9a-f]{64}$/.test(s)))throw Error('Invalid map catalog.')
  names.add(p.file.toLowerCase())
 }
 return catalog
}
async function fingerprint(file){
 if(file.size>12*1024*1024)throw Error('File too large to verify.')
 return Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',await file.arrayBuffer())),x=>x.toString(16).padStart(2,'0')).join('')
}
async function fileOrNull(dir,name){
 try{return await (await dir.getFileHandle(name)).getFile()}
 catch(e){if(e.name==='NotFoundError')return null;throw e}
}
async function installMap(dir,pack,bundled){
 const existing=await fileOrNull(dir,pack.file)
 const before=existing?await fingerprint(existing):null
 if(before===pack.sha256)return 'Verified'
 if(existing&&!pack.previous.includes(before))throw Error('Different '+pack.file+' found. Kept your file.')
 let data=bundled
 if(!data){
 const response=await fetch(pack.url,{cache:'no-store',redirect:'error',credentials:'omit'})
 if(!response.ok)throw Error('Download unavailable. Try again later.')
 data=await response.blob()
 }
 if(await fingerprint(data)!==pack.sha256)throw Error('Download does not match this version.')
 const now=await fileOrNull(dir,pack.file)
 if((now?await fingerprint(now):null)!==before)throw Error('File changed. Check it again.')
 const handle=await dir.getFileHandle(pack.file,{create:true})
 const writer=await handle.createWritable()
 try{await writer.write(data);await writer.close()}catch(e){await writer.abort().catch(()=>{});throw e}
 if(await fingerprint(await handle.getFile())!==pack.sha256)throw Error('Could not verify the installed file.')
 return existing?'Updated':'Installed'
}
export {installMap,fileOrNull,fingerprint}
