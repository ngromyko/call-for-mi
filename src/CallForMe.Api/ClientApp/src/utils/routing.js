// Back (the swipe, the Android back button) walks the app's own screens and open windows
// before it leaves the site. The browser's list stays short: the call list at the bottom,
// at most one other screen above it, and one entry for each open window.

export function isAdminPath(pathname = window.location.pathname) {
  const normalized = (pathname || "/").replace(/\/+$/, "").toLowerCase();
  return normalized === "/admin" || normalized.startsWith("/admin/");
}

const homeView = "history";
const layers = [];
const viewListeners = new Set();
let currentView = homeView;
let pending = Promise.resolve();
let popping = false;

const state = () => window.history.state || {};
const urlFor = view => (view === "admin" ? "/admin" : "/");

// History changes run one after another: going back finishes only when the browser reports it.
function queue(step) {
  pending = pending.then(step, step);
  return pending;
}

function back() {
  return new Promise(resolve => {
    popping = true;
    const done = () => {
      window.removeEventListener("popstate", done);
      clearTimeout(timer);
      popping = false;
      resolve();
    };
    const timer = setTimeout(done, 500);
    window.addEventListener("popstate", done);
    window.history.back();
  });
}

window.addEventListener("popstate", () => {
  if (popping) return;
  const target = state().layers || 0;
  while (layers.length > target) layers.pop()();

  const view = state().view || homeView;
  if (view !== currentView) {
    currentView = view;
    viewListeners.forEach(listener => listener(view));
  }
});

// The landing page's buttons open a window here (the call form, sign-in). It gets no entry of its own, so the first Back
// or swipe returns to the landing page; closing the window with its button stays in the app. The mark is on the app's
// first entry and goes away with that window.
export function openedByLanding() {
  const query = new URLSearchParams(window.location.search);
  if (!query.has("action") && !query.has("signin")) return false;
  try {
    const from = new URL(document.referrer);
    return from.origin === window.location.origin && from.pathname.replace(/\/+$/, "") === "/welcome";
  } catch {
    return false; // no referrer
  }
}

// The windows on the current entry are gone: one step back, or only a new mark where the window had no entry.
async function leaveLayer() {
  if (state().landing) window.history.replaceState({ ...state(), layers: 0, landing: false }, "");
  else await back();
}

/** Called once with the screen the app opens on. */
export function startHistory(view) {
  if (state().view) {
    // A reload keeps the list it had; windows did not survive it.
    currentView = state().view;
    if (state().layers || state().landing) window.history.replaceState({ ...state(), layers: 0, landing: false }, "");
    return;
  }

  window.history.replaceState({ view: homeView, depth: 0, layers: 0, landing: view === homeView && openedByLanding() }, "", "/" + window.location.search);
  currentView = homeView;
  if (view !== homeView) {
    window.history.pushState({ view, depth: 1, layers: 0 }, "", urlFor(view) + window.location.search);
    currentView = view;
  }
}

/** Records a move to another screen; going back to the call list steps back instead of piling up. */
export function showView(view) {
  return queue(async () => {
    // A window open on top closes first (it is closing anyway when a screen changes under it).
    for (let guard = 0; (state().layers || 0) > 0 && guard < 5; guard++) {
      await leaveLayer();
    }

    const current = state();
    currentView = view;
    if ((current.view || homeView) === view) return;

    if (view === homeView) {
      if (current.depth > 0) await back();
      else window.history.replaceState({ view, depth: 0, layers: 0 }, "", urlFor(view));
    } else if (current.depth > 0) {
      window.history.replaceState({ view, depth: 1, layers: 0 }, "", urlFor(view));
    } else {
      window.history.pushState({ view, depth: 1, layers: 0 }, "", urlFor(view));
    }
  });
}

/** Screen changes made by the browser's back and forward. */
export function onHistoryView(listener) {
  viewListeners.add(listener);
  return () => viewListeners.delete(listener);
}

/** An open window (dialog): back closes it. */
export function openLayer(close) {
  layers.push(close);
  const count = layers.length;
  queue(async () => {
    // One window taking another's place in the same render (New call -> Sign in and back): the closing one's
    // entry is still there, so it is reused. Pushing another would leave an entry that Back has nothing to close on.
    if ((state().layers || 0) >= count || (state().landing && count === 1)) window.history.replaceState({ ...state(), layers: count }, "");
    else window.history.pushState({ ...state(), layers: count, landing: false }, "");
  });
}

/** The window closed by itself (its button, Escape, a finished action). */
export function closeLayer(close) {
  const index = layers.lastIndexOf(close);
  if (index < 0) return;
  layers.splice(index, 1);
  queue(async () => {
    if ((state().layers || 0) > layers.length) await leaveLayer();
  });
}
