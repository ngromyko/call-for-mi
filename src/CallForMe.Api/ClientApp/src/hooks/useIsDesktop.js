import { useEffect, useState } from "react";

// Matches the CSS breakpoint: above 780px the app uses the two-column desktop layout.
const QUERY = "(min-width: 781px)";

export function useIsDesktop() {
  const [desktop, setDesktop] = useState(() => window.matchMedia(QUERY).matches);

  useEffect(() => {
    const media = window.matchMedia(QUERY);
    const update = () => setDesktop(media.matches);
    media.addEventListener("change", update);
    update();
    return () => media.removeEventListener("change", update);
  }, []);

  return desktop;
}
