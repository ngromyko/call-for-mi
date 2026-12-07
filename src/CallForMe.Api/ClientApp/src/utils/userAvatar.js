// The signed-in user's profile photo (saved from Google or Telegram sign-in). One address for the whole page;
// when there is no photo the first failed load clears it everywhere and the letter or icon shows instead.
import { createElement, useEffect, useState } from "react";

let current = null;
const listeners = new Set();

export function setUserAvatar(next) {
  if (next === current) return;
  current = next;
  listeners.forEach(listener => listener(current));
}

export function useUserAvatar() {
  const [src, setSrc] = useState(current);
  useEffect(() => {
    listeners.add(setSrc);
    setSrc(current);
    return () => listeners.delete(setSrc);
  }, []);
  return src;
}

/** The photo, or `fallback` when there is none. */
export function UserPhoto({ className, fallback = null }) {
  const src = useUserAvatar();
  if (!src) return fallback;
  return createElement("img", {
    className,
    src,
    alt: "",
    decoding: "async",
    referrerPolicy: "no-referrer",
    onError: () => { if (current === src) setUserAvatar(null); }
  });
}
