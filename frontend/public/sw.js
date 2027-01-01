const CACHE = 'simon-shell-portfolio-01';
const ASSETS = ['/index.html', '/manifest.json', '/icon-192.png', '/icon-512.png', '/app.js', '/estilo.css', '/logo.png', '/brand.png', '/DMSans_400Regular.ttf', '/DMSans_700Bold.ttf'];
self.addEventListener('install', e => e.waitUntil(caches.open(CACHE).then(c => c.addAll(ASSETS)).then(() => self.skipWaiting())));
self.addEventListener('activate', e => e.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k.startsWith('simon-shell-') && k !== CACHE).map(k => caches.delete(k)))).then(() => self.clients.claim())));
self.addEventListener('fetch', e => { const u = new URL(e.request.url); if (e.request.method !== 'GET' || u.origin !== self.location.origin || u.pathname.startsWith('/api/')) return; if (e.request.mode === 'navigate') { e.respondWith(fetch(e.request).catch(() => caches.match('/index.html'))); return; } if (ASSETS.includes(u.pathname)) e.respondWith(fetch(e.request).catch(() => caches.match(u.pathname))); });

