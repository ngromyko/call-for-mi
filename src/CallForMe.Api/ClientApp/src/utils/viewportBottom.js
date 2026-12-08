// Safari on iPhone sometimes anchors position: fixed; bottom: 0 below what is on screen (behind its own
// toolbar, after it collapses or the keyboard closes), so the bottom navigation is cut off. A zero-height probe
// pinned to that bottom says how far below the visible area it is; the bars lift by that much.
export function trackViewportBottom() {
  const viewport = window.visualViewport;
  if (!viewport || typeof document === "undefined") return;
  const probe = document.createElement("div");
  probe.setAttribute("aria-hidden", "true");
  probe.style.cssText = "position:fixed;left:0;bottom:0;width:0;height:0;pointer-events:none;visibility:hidden";
  document.body.appendChild(probe);

  let frame = 0;
  const update = () => {
    frame = 0;
    const fixedBottom = probe.getBoundingClientRect().bottom;
    const visibleBottom = viewport.offsetTop + viewport.height;
    // Only a real gap counts; a pinch zoom (scale > 1) moves the visible area on purpose.
    const hidden = viewport.scale > 1.01 ? 0 : Math.max(0, Math.min(120, Math.round(fixedBottom - visibleBottom)));
    document.documentElement.style.setProperty("--hidden-bottom", `${hidden}px`);
  };
  const schedule = () => { if (!frame) frame = requestAnimationFrame(update); };
  viewport.addEventListener("resize", schedule);
  viewport.addEventListener("scroll", schedule);
  window.addEventListener("scroll", schedule, { passive: true });
  window.addEventListener("orientationchange", schedule);
  update();
}
