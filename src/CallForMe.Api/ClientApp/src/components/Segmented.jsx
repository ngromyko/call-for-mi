import { useRef } from "react";
import { useSlidingThumb } from "../hooks/useSlidingThumb.js";

// A short either/or choice shown as buttons side by side instead of a dropdown.
export function Segmented({ value, options, onChange, label, className = "" }) {
  const ref = useRef(null);
  useSlidingThumb(ref, `${value}/${options.length}`);

  return (
    <div ref={ref} className={`segmented ${className}`.trim()} role="radiogroup" aria-label={label}>
      {options.map(option => (
        <button
          type="button"
          role="radio"
          key={option.value}
          aria-checked={option.value === value}
          className={option.value === value ? "active" : ""}
          onClick={() => onChange(option.value)}
        >
          {option.label}
        </button>
      ))}
    </div>
  );
}
