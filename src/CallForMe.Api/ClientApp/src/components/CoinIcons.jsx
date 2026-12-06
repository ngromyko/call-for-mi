// Small coin marks for the payment method switch, drawn inline so they stay sharp and need no extra files.
export function TonIcon() {
  return (
    <svg className="coin-icon" viewBox="0 0 56 56" aria-hidden="true">
      <circle cx="28" cy="28" r="28" fill="#0098EA" />
      <path
        d="M19.2 16.5h17.6c3.1 0 5 3.3 3.5 6L29.8 39.9a2.1 2.1 0 0 1-3.6 0L15.7 22.5c-1.5-2.7.4-6 3.5-6Z M28 16.5v23.6"
        fill="none"
        stroke="#fff"
        strokeWidth="3.6"
        strokeLinejoin="round"
      />
    </svg>
  );
}

export function UsdtIcon() {
  return (
    <svg className="coin-icon" viewBox="0 0 56 56" aria-hidden="true">
      <circle cx="28" cy="28" r="28" fill="#26A17B" />
      <path d="M15.5 15.5h25v6.2h-9.2v4.1c6.2.4 10.6 1.7 10.6 3.3s-4.4 2.9-10.6 3.3V43h-6.6V32.4c-6.2-.4-10.6-1.7-10.6-3.3s4.4-2.9 10.6-3.3v-4.1h-9.2Z" fill="#fff" />
      <ellipse cx="28" cy="29.1" rx="10.6" ry="2.1" fill="#26A17B" />
    </svg>
  );
}

export function CardIcon() {
  return (
    <svg className="coin-icon" viewBox="0 0 56 56" aria-hidden="true">
      <circle cx="28" cy="28" r="28" fill="#635BFF" />
      <rect x="14" y="18" width="28" height="20" rx="3.5" fill="none" stroke="#fff" strokeWidth="3" />
      <path d="M14 25h28" stroke="#fff" strokeWidth="4" />
      <path d="M19 32.5h7" stroke="#fff" strokeWidth="3" strokeLinecap="round" />
    </svg>
  );
}
