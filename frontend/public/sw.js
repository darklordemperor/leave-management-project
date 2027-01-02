// Shows a page when there is no connection, and the push messages of the server. The app itself is never kept here, so a
// new version is there at once. Change the number when a file of the list changes.
const CACHE = 'leave-offline-1';
const FILES = ['/offline.html', '/icons/icon-192.png'];

self.addEventListener('install', (event) => {
  event.waitUntil(caches.open(CACHE).then((cache) => cache.addAll(FILES)).then(() => self.skipWaiting()));
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys()
      .then((names) => Promise.all(names.filter((name) => name !== CACHE).map((name) => caches.delete(name))))
      .then(() => self.clients.claim())
  );
});

self.addEventListener('fetch', (event) => {
  // Only whole pages. Everything else goes its normal way, so nothing of the API is ever kept
  if (event.request.mode === 'navigate') {
    event.respondWith(fetch(event.request).catch(() => caches.match('/offline.html')));
  } else if (new URL(event.request.url).pathname === '/icons/icon-192.png') {
    event.respondWith(fetch(event.request).catch(() => caches.match('/icons/icon-192.png')));
  }
});

self.addEventListener('push', (event) => {
  let message = {};
  try {
    message = event.data.json();
  } catch {
    // The browser wants a notification for every message, also for one that cannot be read
  }

  event.waitUntil(self.registration.showNotification(message.title || 'Leave Management', {
    body: message.body || '',
    lang: message.lang,
    // The same message a second time takes the place of the first one
    tag: message.id,
    icon: '/icons/icon-192.png'
  }));
});

self.addEventListener('notificationclick', (event) => {
  event.notification.close();
  event.waitUntil(
    self.clients.matchAll({ type: 'window', includeUncontrolled: true })
      .then(([open]) => (open ? open.focus() : self.clients.openWindow('/')))
  );
});
