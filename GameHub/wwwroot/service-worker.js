const CACHE_NAME = 'gamehub-wasm-v5';
const RELATIVE_ASSETS = [
    './',
    'index.html',
    'offline.html',
    'manifest.webmanifest',
    'app.css',
    'js/gameHub.js',
    'Icons/pwa-192.png',
    'Icons/pwa-512.png',
    'Icons/pwa-maskable-192.png',
    'Icons/pwa-maskable-512.png',
    'Icons/pwa-icon.svg',
    'Icons/mask.png'
];

function scopedUrl(relativePath) {
    return new URL(relativePath, self.registration.scope).href;
}

self.addEventListener('install', (event) => {
    event.waitUntil(
        caches.open(CACHE_NAME)
            .then((cache) => cache.addAll(RELATIVE_ASSETS.map(scopedUrl)))
            .catch(() => {})
    );
    self.skipWaiting();
});

self.addEventListener('activate', (event) => {
    event.waitUntil(
        caches.keys().then((keys) =>
            Promise.all(keys.filter((k) => k !== CACHE_NAME).map((k) => caches.delete(k)))
        )
    );
    self.clients.claim();
});

self.addEventListener('fetch', (event) => {
    const req = event.request;
    if (req.method !== 'GET') return;

    const url = new URL(req.url);
    if (url.origin !== self.location.origin) {
        return;
    }

    // Navigation requests: network-first, fallback to cached index.html or offline.html
    if (req.mode === 'navigate') {
        event.respondWith(
            fetch(req).catch(async () => {
                const cache = await caches.open(CACHE_NAME);
                return (await cache.match(scopedUrl('index.html'))) ||
                       (await cache.match(scopedUrl('offline.html'))) ||
                       new Response('Offline', { status: 503, statusText: 'Offline' });
            })
        );
        return;
    }

    // Cache same-origin static assets (Icons, JS, CSS, _framework, _content) with stale-while-revalidate
    event.respondWith(
        caches.open(CACHE_NAME).then(async (cache) => {
            const cached = await cache.match(req);
            const networkPromise = fetch(req).then((resp) => {
                if (resp && resp.ok) {
                    cache.put(req, resp.clone()).catch(() => {});
                }
                return resp;
            }).catch(() => null);

            return cached || (await networkPromise) || new Response('', { status: 504 });
        })
    );
});
