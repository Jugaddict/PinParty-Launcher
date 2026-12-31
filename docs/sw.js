// Online only. Never replay an old catalog or package from an offline cache.
self.addEventListener('install',event=>event.waitUntil(self.skipWaiting()))
self.addEventListener('activate',event=>event.waitUntil(self.clients.claim()))
self.addEventListener('fetch',event=>{
 if(new URL(event.request.url).origin===self.location.origin)
  event.respondWith(fetch(event.request,{cache:'no-store'}))
})
