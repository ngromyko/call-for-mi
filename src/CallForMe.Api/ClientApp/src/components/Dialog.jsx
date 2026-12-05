import { useEffect, useRef } from "react";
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

export function Icon({ children, className = "", ...props }) {
  return <span className={`material-symbols-rounded ${className}`.trim()} {...props}>{children}</span>;
}
