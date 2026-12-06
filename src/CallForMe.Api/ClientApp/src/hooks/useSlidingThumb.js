import { useLayoutEffect } from "react";

// Lets the selected pill of a segmented choice glide to the option that was picked.
// Measures the active button and hands its place to CSS (--thumb-x, --thumb-w on the container);
// motion.css draws the pill. Until a measurement succeeds the active button keeps its own background.
export function useSlidingThumb(ref, value) {
  useLayoutEffect(() => {
    const root = ref.current;
    if (!root || typeof ResizeObserver === "undefined") return undefined;
    let frame = 0;

    const measure = () => {
      const active = root.querySelector(":scope > .active");
      if (!active || !active.offsetWidth) {
        // Hidden (a closed dialog) or nothing selected: no pill, and the next one appears in place without sliding.
        cancelAnimationFrame(frame);
        delete root.dataset.thumb;
        return;
      }
      root.style.setProperty("--thumb-x", `${active.offsetLeft}px`);
      root.style.setProperty("--thumb-w", `${active.offsetWidth}px`);
      if (!root.dataset.thumb) {
        root.dataset.thumb = "on";
        // Sliding starts from the second position on, so the pill does not fly in from the edge.
        frame = requestAnimationFrame(() => {
          frame = requestAnimationFrame(() => {
            if (root.dataset.thumb) root.dataset.thumb = "ready";
          });
        });
      }
    };

    measure();
    const observer = new ResizeObserver(measure);
    observer.observe(root);
    for (const child of root.children) observer.observe(child);
    return () => {
      observer.disconnect();
      cancelAnimationFrame(frame);
    };
  }, [ref, value]);
}
