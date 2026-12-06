const demoStartedAt = Date.now() - 9 * 60 * 1000;

export const demoCall = {
  id: "demo-call",
  displayName: "Пример звонка",
  phoneNumber: "+48123456789",
  prompt: "Уточнить свободное время для записи и попросить подтверждение по SMS.",
  language: "pl-PL",
  userLanguage: "ru-RU",
  autoPilot: false,
  status: "Completed",
  createdAt: new Date(demoStartedAt).toISOString(),
  updatedAt: new Date(demoStartedAt + 2 * 60 * 1000).toISOString(),
  durationSeconds: 74,
  transcript: [
    {
      id: "demo-0",
      speaker: "Remote",
      source: "conversation-relay",
      text: "Witamy w przychodni. Aby umowic wizyte, wybierz jeden.",
      translation: "Добро пожаловать в клинику. Чтобы записаться на приём, нажмите один.",
      timestamp: new Date(demoStartedAt).toISOString()
    },
    {
      id: "demo-0a",
      speaker: "System",
      source: "dtmf-sent",
      text: "1",
      timestamp: new Date(demoStartedAt + 4 * 1000).toISOString()
    },
    {
      id: "demo-0b",
      speaker: "System",
      source: "hold-start",
      text: "",
      timestamp: new Date(demoStartedAt + 9 * 1000).toISOString()
    },
    {
      id: "demo-0c",
      speaker: "System",
      source: "hold-end",
      text: "",
      timestamp: new Date(demoStartedAt + 31 * 1000).toISOString()
    },
    {
      id: "demo-1",
      speaker: "Assistant",
      source: "autopilot",
      text: "Dzien dobry. Jestem asystentem AI i dzwonie w imieniu klienta, aby zapytac o wolny termin.",
      translation: "Здравствуйте. Я ИИ-ассистент и звоню от имени клиента, чтобы узнать свободное время для записи.",
      timestamp: new Date(demoStartedAt + 34 * 1000).toISOString()
    },
    {
      id: "demo-2",
      speaker: "Remote",
      source: "conversation-relay",
      text: "Mamy wolne miejsce jutro o 10:30 albo w piatek po poludniu.",
      translation: "Есть свободное место завтра в 10:30 или в пятницу после обеда.",
      timestamp: new Date(demoStartedAt + 48 * 1000).toISOString()
    },
    {
      id: "demo-3",
      speaker: "Assistant",
      source: "operator",
      text: "Prosze potwierdzic piatek po poludniu i wyslac SMS z adresem.",
      translation: "Подтвердите, пожалуйста, пятницу после обеда и отправьте SMS с адресом.",
      timestamp: new Date(demoStartedAt + 62 * 1000).toISOString()
    }
  ],
  suggestions: [],
  summary: {
    title: "Запись согласована",
    result: "achieved",
    outcome: "Запись на пятницу после обеда подтверждена.",
    keyPoint: "Клиника предложила завтра в 10:30 или пятницу после обеда — выбрана пятница.",
    nextStep: "Дождитесь SMS с адресом клиники.",
    nextSteps: ["Дождаться SMS с адресом", "Взять документ, если он нужен для визита"]
  },
  isDemo: true
};

// The sample is written in Russian; these are the same texts in the other site languages.
// Missing languages fall back to English.
const demoTexts = {
  en: {
    displayName: "Sample call",
    prompt: "Find a free appointment slot and ask for an SMS confirmation.",
    userLanguage: "en-US",
    translations: {
      "demo-0": "Welcome to the clinic. To book an appointment, press one.",
      "demo-1": "Hello. I am an AI assistant calling on behalf of a client to ask about a free appointment slot.",
      "demo-2": "We have a free slot tomorrow at 10:30 or on Friday afternoon.",
      "demo-3": "Please confirm Friday afternoon and send an SMS with the address."
    },
    summary: {
      title: "Appointment agreed",
      outcome: "Friday afternoon appointment confirmed.",
      keyPoint: "The clinic offered tomorrow at 10:30 or Friday afternoon; Friday was chosen.",
      nextStep: "Wait for an SMS with the clinic's address.",
      nextSteps: ["Wait for the SMS with the address", "Bring an ID if the visit needs one"]
    }
  }
};

export function localizeDemoCall(call, locale) {
  if (!call?.isDemo || locale === "ru") return call;
  const texts = demoTexts[locale] || demoTexts.en;
  return {
    ...call,
    displayName: texts.displayName,
    prompt: texts.prompt,
    userLanguage: texts.userLanguage,
    transcript: call.transcript.map(item => texts.translations[item.id] ? { ...item, translation: texts.translations[item.id] } : item),
    summary: { ...call.summary, ...texts.summary }
  };
}
