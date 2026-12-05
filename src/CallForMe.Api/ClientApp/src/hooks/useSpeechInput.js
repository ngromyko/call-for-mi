import { useCallback, useEffect, useRef, useState } from "react";

// Dictation through the browser's own speech recognition. Where the browser has none, `supported` is false
// and the microphone button is simply not shown.
export function useSpeechInput({ language, onText }) {
  const Recognition = typeof window !== "undefined" ? window.SpeechRecognition || window.webkitSpeechRecognition : null;
  const [listening, setListening] = useState(false);
  const recognitionRef = useRef(null);
  const onTextRef = useRef(onText);
  onTextRef.current = onText;

  const stop = useCallback(() => {
    recognitionRef.current?.stop();
  }, []);

  const start = useCallback(() => {
    if (!Recognition || recognitionRef.current) return;
    const recognition = new Recognition();
    recognition.lang = language || "ru-RU";
    recognition.interimResults = false;
    recognition.continuous = true;
    recognition.onresult = event => {
      let text = "";
      for (let index = event.resultIndex; index < event.results.length; index += 1) {
        if (event.results[index].isFinal) text += event.results[index][0].transcript;
      }
      if (text.trim()) onTextRef.current(text.trim());
    };
    recognition.onend = () => {
      recognitionRef.current = null;
      setListening(false);
    };
    recognition.onerror = () => recognition.stop();
    recognitionRef.current = recognition;
    setListening(true);
    try {
      recognition.start();
    } catch {
      recognitionRef.current = null;
      setListening(false);
    }
  }, [Recognition, language]);

  useEffect(() => () => recognitionRef.current?.abort(), []);

  return { supported: !!Recognition, listening, toggle: listening ? stop : start, stop };
}
