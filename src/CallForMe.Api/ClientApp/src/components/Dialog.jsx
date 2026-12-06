import { useEffect, useRef, useState } from "react";
import { closeLayer, openLayer } from "../utils/routing.js";

// modal={false}: the window opens in the page instead of over everything, so what is above it in the page
// (the bottom navigation on a phone) stays in sight and in reach.
export function Dialog({ className = "modal", open, modal = true, children, onCancel }) {
  const ref = useRef(null);
  const switchingRef = useRef(false);
  const cancelRef = useRef(onCancel);
  cancelRef.current = onCancel;

  // Back closes the window instead of leaving the screen under it.
  useEffect(() => {
    if (!open) return undefined;
    const close = () => cancelRef.current?.();
    openLayer(close);
    return () => closeLayer(close);
  }, [open]);

  // A window opened in the page gets no Escape from the browser: close it here, as a modal one would be.
  useEffect(() => {
    if (!open || modal) return undefined;
    const onKey = event => {
      if (event.key === "Escape" && !event.defaultPrevented) cancelRef.current?.();
    };
    document.addEventListener("keydown", onKey);
    return () => document.removeEventListener("keydown", onKey);
  }, [open, modal]);

  useEffect(() => {
    const dialog = ref.current;
    if (!dialog) return;

    const isModal = dialog.matches(":modal");
    if (open && dialog.open && isModal !== modal) {
      // The same window changes how it is shown (Find becomes a single call): reopen it without closing it for good.
      switchingRef.current = true;
      dialog.close();
      switchingRef.current = false;
    }

    if (open && !dialog.open) {
      if (modal) dialog.showModal();
      else dialog.show();
    } else if (!open && dialog.open) {
      dialog.close();
    }
  }, [open, modal]);

  return (
    <dialog
      ref={ref}
      className={`${className}${modal ? "" : " docked"}`}
      onCancel={event => {
        if (onCancel) {
          event.preventDefault();
          onCancel();
        }
      }}
      onClose={() => {
        if (open && !switchingRef.current && !ref.current?.open) onCancel?.();
      }}
    >
      {children}
    </dialog>
  );
}

// For a dialog that is only rendered while open: keeps it in the page a moment longer after closing,
// so its closing animation can play before it is removed.
export function useLingering(open, ms = 360) {
  const [present, setPresent] = useState(open);
  useEffect(() => {
    if (open) {
      setPresent(true);
      return undefined;
    }
    const timer = setTimeout(() => setPresent(false), ms);
    return () => clearTimeout(timer);
  }, [open, ms]);
  return open || present;
}

export function Icon({ children, className = "", ...props }) {
  return <span className={`material-symbols-rounded ${className}`.trim()} {...props}>{children}</span>;
}
