// Records the microphone in the browser as 16 kHz WAV (every browser can make it, Gemini reads it) and sends it
// to the server, which writes the words down. Safari, Chrome and Telegram's browser alike: no Web Speech API.
const TARGET_RATE = 16000;
export const MAX_SECONDS = 60;

export async function startRecording() {
  const stream = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true } });
  const AudioContextClass = window.AudioContext || window.webkitAudioContext;
  const context = new AudioContextClass();
  await context.resume?.();
  const source = context.createMediaStreamSource(stream);
  const processor = context.createScriptProcessor(4096, 1, 1);
  const chunks = [];
  // Where the phrase not yet sent begins, in chunks.
  let cut = 0;
  let level = 0;
  processor.onaudioprocess = event => {
    const data = event.inputBuffer.getChannelData(0);
    chunks.push(new Float32Array(data));
    let sum = 0;
    for (let i = 0; i < data.length; i += 16) sum += Math.abs(data[i]);
    level = sum / (data.length / 16);
  };
  source.connect(processor);
  processor.connect(context.destination);

  return {
    level: () => level,
    /** The audio since the last call, as WAV: a phrase to write down while the recording goes on. */
    segment() {
      const part = chunks.slice(cut);
      cut = chunks.length;
      return toWav(downsample(join(part), context.sampleRate));
    },
    async stop() {
      processor.disconnect();
      source.disconnect();
      stream.getTracks().forEach(track => track.stop());
      const rate = context.sampleRate;
      await context.close().catch(() => {});
      return toWav(downsample(join(chunks), rate));
    },
    cancel() {
      processor.disconnect();
      source.disconnect();
      stream.getTracks().forEach(track => track.stop());
      context.close().catch(() => {});
    }
  };
}

export async function transcribe(wav) {
  const response = await fetch("/api/dictation", {
    method: "POST",
    credentials: "same-origin",
    headers: { "Content-Type": "audio/wav" },
    body: wav
  });
  if (!response.ok) throw new Error(String(response.status));
  const result = await response.json();
  return (result.text || "").trim();
}

function join(chunks) {
  const length = chunks.reduce((sum, chunk) => sum + chunk.length, 0);
  const all = new Float32Array(length);
  let offset = 0;
  for (const chunk of chunks) {
    all.set(chunk, offset);
    offset += chunk.length;
  }
  return all;
}

function downsample(samples, rate) {
  if (rate <= TARGET_RATE) return samples;
  const ratio = rate / TARGET_RATE;
  const length = Math.floor(samples.length / ratio);
  const out = new Float32Array(length);
  for (let i = 0; i < length; i++) {
    // The average of the samples this one stands for: a simple low-pass so speech stays clear.
    const start = Math.floor(i * ratio);
    const end = Math.min(samples.length, Math.floor((i + 1) * ratio));
    let sum = 0;
    for (let j = start; j < end; j++) sum += samples[j];
    out[i] = sum / Math.max(1, end - start);
  }
  return out;
}

function toWav(samples) {
  const buffer = new ArrayBuffer(44 + samples.length * 2);
  const view = new DataView(buffer);
  const text = (offset, value) => { for (let i = 0; i < value.length; i++) view.setUint8(offset + i, value.charCodeAt(i)); };
  text(0, "RIFF");
  view.setUint32(4, 36 + samples.length * 2, true);
  text(8, "WAVEfmt ");
  view.setUint32(16, 16, true);
  view.setUint16(20, 1, true);
  view.setUint16(22, 1, true);
  view.setUint32(24, TARGET_RATE, true);
  view.setUint32(28, TARGET_RATE * 2, true);
  view.setUint16(32, 2, true);
  view.setUint16(34, 16, true);
  text(36, "data");
  view.setUint32(40, samples.length * 2, true);
  for (let i = 0; i < samples.length; i++) {
    const value = Math.max(-1, Math.min(1, samples[i]));
    view.setInt16(44 + i * 2, value < 0 ? value * 0x8000 : value * 0x7fff, true);
  }
  return new Blob([buffer], { type: "audio/wav" });
}
