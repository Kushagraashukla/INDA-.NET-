const C = 'ekb-scanner-v4', F = ['./', 'index.html', 'style.css', 'app.js', 'vendor/JsBarcode.code128.min.js', 'manifest.webmanifest'];
self.addEventListener('install', e => e.waitUntil(caches.open(C).then(c => c.addAll(F)).then(() => self.skipWaiting())));
self.addEventListener('activate', e => e.waitUntil(caches.keys().then(k => Promise.all(k.filter(x => x !== C).map(x => caches.delete(x)))).then(() => self.clients.claim())));
// Only this site's own files are cached; calls to INDA always go to the network.
self.addEventListener('fetch', e => { if (new URL(e.request.url).origin === location.origin) e.respondWith(fetch(e.request).catch(() => caches.match(e.request))); });
