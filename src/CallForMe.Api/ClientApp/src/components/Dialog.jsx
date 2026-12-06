import { useEffect, useRef, useState } from "react";
import { closeLayer, openLayer } from "../utils/routing.js";

export function Dialog({ className = "modal", open, children, onCancel }) {
  const ref = useRef(null);
  const cancelRef = useRef(onCancel);
  cancelRef.current = onCancel;

  // Back closes the window instead of leaving the screen under it.
  useEffect(() => {
    if (!open) return undefined;
    const close = () => cancelRef.current?.();
    openLayer(close);
    return () => closeLayer(close);
  }, [open]);

  useEffect(() => {
    const dialog = ref.current;
    if (!dialog) return;

    if (open && !dialog.open) {
      dialog.showModal();
    } else if (!open && dialog.open) {
      dialog.close();
    }
  }, [open]);

  return (
    <dialog
      ref={ref}
      className={className}
      onCancel={event => {
        if (onCancel) {
          event.preventDefault();
          onCancel();
        }
      }}
      onClose={() => {
        if (open) onCancel?.();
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
