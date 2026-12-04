// Builds the payload of a plain TON transfer with a text comment: one cell holding a zero 32-bit opcode
// followed by the UTF-8 text, serialized as a single-cell bag of cells (BoC) in base64.
// A cell holds 1023 bits, so the comment is limited to 123 bytes here — payment comments are far shorter.
export function commentPayload(comment) {
  const text = new TextEncoder().encode(String(comment || ""));
  if (text.length > 123) {
    throw new Error("The payment comment is too long for one cell.");
  }

  const data = new Uint8Array(4 + text.length);
  data.set(text, 4);
  // Cell = two descriptor bytes (no references; length in half-bytes for byte-aligned data) + data.
  const cell = new Uint8Array([0x00, data.length * 2, ...data]);
  const boc = new Uint8Array([
    0xb5, 0xee, 0x9c, 0x72, // BoC magic
    0x01,                   // no index, no checksum; cell references take 1 byte
    0x01,                   // offsets take 1 byte
    0x01,                   // one cell
    0x01,                   // one root
    0x00,                   // no absent cells
    cell.length,            // total size of the cells
    0x00,                   // the root is cell 0
    ...cell
  ]);
  return btoa(String.fromCharCode(...boc));
}

export function toNano(amount) {
  return String(Math.max(0, Math.round(Number(amount || 0) * 1_000_000_000)));
}
