const CACHE_NAME = "callforme-light-shell-v48";
const APP_SHELL = [
  "/index.html",
  "/vendor/signalr.min.js?v=8.0.7",
  "/manifest.webmanifest?v=3",
  "/icon-192.png?v=3",
  "/icon-512.png?v=3",
  "/splash-robot-sm.webp?v=1",
  "/brand-mark.webp?v=1",
  "/favicon.ico?v=3"
];

self.addEventListener("install", event => {
  event.waitUntil(
    caches.open(CACHE_NAME)
      .then(cache => cache.addAll(APP_SHELL))
      .then(() => self.skipWaiting())
  );
});

self.addEventListener("activate", event => {
  event.waitUntil(
    caches.keys()
      .then(keys => Promise.all(keys
        .filter(key => key !== CACHE_NAME)
        .map(key => caches.delete(key))))
      .then(() => self.clients.claim())
  );
});

self.addEventListener("fetch", event => {
  const request = event.request;
  const url = new URL(request.url);

  if (
    request.method !== "GET" ||
    url.origin !== self.location.origin ||
    url.pathname.startsWith("/api/") ||
    url.pathname.startsWith("/hubs/") ||
    url.pathname.startsWith("/twilio/") ||
    // OAuth for AI assistants: server redirects and metadata, never a saved copy of the app.
    url.pathname.startsWith("/oauth/") ||
    url.pathname.startsWith("/.well-known/") ||
    url.pathname.startsWith("/mcp")
  ) {
    return;
  }

  // The page comes from the network so a new release shows at once; the fresh copy is kept for offline use.
  // On a slow connection the saved copy is shown after 3 seconds instead of a blank screen.
  if (request.mode === "navigate") {
    const network = fetch(request).then(response => {
      // "/" is the landing page for a new visitor; only the app itself is kept.
      if (response && response.ok && url.pathname === "/" && response.headers.get("X-CFM-Page") !== "landing") {
        const copy = response.clone();
        caches.open(CACHE_NAME).then(cache => cache.put("/index.html", copy));
      }
      return response;
    });
    const fallback = new Promise(resolve => setTimeout(resolve, 3000))
      .then(() => caches.match("/index.html"))
      .then(cached => cached || network);
    event.respondWith(Promise.race([network.catch(() => caches.match("/index.html")), fallback]));
    return;
  }

  event.respondWith(
    caches.match(request).then(cached => {
      if (cached) {
        return cached;
      }

      return fetch(request).then(response => {
        if (!response || response.status !== 200 || response.type !== "basic") {
          return response;
        }

        const copy = response.clone();
        caches.open(CACHE_NAME).then(cache => cache.put(request, copy));
        return response;
      });
    })
  );
});

// A notification from the server: the assistant waits for an answer, a code is needed, the call is over.
self.addEventListener("push", event => {
  let data = {};
  try {
    data = event.data ? event.data.json() : {};
  } catch {
  }

  event.waitUntil(
    self.clients.matchAll({ type: "window", includeUncontrolled: true }).then(windows => {
      // Someone looking at the site already sees it live.
      if (windows.some(client => client.focused)) {
        return undefined;
      }

      return self.registration.showNotification(data.title || "CallForMe", {
        body: data.body || "",
        icon: "/icon-192.png?v=3",
        badge: "/icon-192.png?v=3",
        tag: data.callId || "callforme",
        renotify: true,
        data: { url: data.url || "/", callId: data.callId || null }
      });
    })
  );
});

self.addEventListener("notificationclick", event => {
  event.notification.close();
  const { url, callId } = event.notification.data || {};
  event.waitUntil(
    self.clients.matchAll({ type: "window", includeUncontrolled: true }).then(windows => {
      const open = windows.find(client => new URL(client.url).origin === self.location.origin);
      if (open) {
        open.postMessage({ type: "open-call", callId });
        return open.focus();
      }

      return self.clients.openWindow(url || "/");
    })
  );
});
