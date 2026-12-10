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
      text: "Witamy w przychodni. Aby umówić wizytę, wybierz jeden.",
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
      text: "Dzień dobry. Jestem asystentem AI i dzwonię w imieniu klienta, aby zapytać o wolny termin.",
      translation: "Здравствуйте. Я ИИ-ассистент и звоню от имени клиента, чтобы узнать свободное время для записи.",
      timestamp: new Date(demoStartedAt + 34 * 1000).toISOString()
    },
    {
      id: "demo-2",
      speaker: "Remote",
      source: "conversation-relay",
      text: "Mamy wolne miejsce jutro o 10:30 albo w piątek po południu.",
      translation: "Есть свободное место завтра в 10:30 или в пятницу после обеда.",
      timestamp: new Date(demoStartedAt + 48 * 1000).toISOString()
    },
    {
      id: "demo-3",
      speaker: "Assistant",
      source: "operator",
      text: "Proszę potwierdzić piątek po południu i wysłać SMS z adresem.",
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
  },
  uk: {
    displayName: "Приклад дзвінка",
    prompt: "Дізнатися вільний час для запису й попросити підтвердження SMS.",
    userLanguage: "uk-UA",
    translations: {
      "demo-0": "Вітаємо в клініці. Щоб записатися на прийом, натисніть один.",
      "demo-1": "Добрий день. Я ШІ-асистент і телефоную від імені клієнта, щоб дізнатися про вільний час для запису.",
      "demo-2": "Є вільне місце завтра о 10:30 або в п'ятницю після обіду.",
      "demo-3": "Підтвердьте, будь ласка, п'ятницю після обіду й надішліть SMS з адресою."
    },
    summary: {
      title: "Запис узгоджено",
      outcome: "Запис на п'ятницю після обіду підтверджено.",
      keyPoint: "Клініка запропонувала завтра о 10:30 або п'ятницю після обіду — обрано п'ятницю.",
      nextStep: "Дочекайтеся SMS з адресою клініки.",
      nextSteps: ["Дочекатися SMS з адресою", "Взяти документ, якщо він потрібен для візиту"]
    }
  },
  pl: {
    displayName: "Przykładowa rozmowa",
    prompt: "Zapytać o wolny termin wizyty i poprosić o potwierdzenie SMS-em.",
    userLanguage: "pl-PL",
    translations: {
      "demo-0": "Witamy w przychodni. Aby umówić wizytę, wybierz jeden.",
      "demo-1": "Dzień dobry. Jestem asystentem AI i dzwonię w imieniu klienta, aby zapytać o wolny termin.",
      "demo-2": "Mamy wolne miejsce jutro o 10:30 albo w piątek po południu.",
      "demo-3": "Proszę potwierdzić piątek po południu i wysłać SMS z adresem."
    },
    summary: {
      title: "Wizyta umówiona",
      outcome: "Wizyta w piątek po południu potwierdzona.",
      keyPoint: "Przychodnia zaproponowała jutro o 10:30 albo piątek po południu — wybrano piątek.",
      nextStep: "Poczekaj na SMS z adresem przychodni.",
      nextSteps: ["Poczekać na SMS z adresem", "Zabrać dokument, jeśli jest potrzebny na wizytę"]
    }
  },
  es: {
    displayName: "Llamada de ejemplo",
    prompt: "Buscar una hora libre para una cita y pedir confirmación por SMS.",
    userLanguage: "es-ES",
    translations: {
      "demo-0": "Bienvenido a la clínica. Para pedir cita, pulse uno.",
      "demo-1": "Buenos días. Soy un asistente de IA y llamo en nombre de un cliente para preguntar por una cita libre.",
      "demo-2": "Tenemos un hueco mañana a las 10:30 o el viernes por la tarde.",
      "demo-3": "Por favor, confirme el viernes por la tarde y envíe un SMS con la dirección."
    },
    summary: {
      title: "Cita acordada",
      outcome: "Cita confirmada para el viernes por la tarde.",
      keyPoint: "La clínica ofreció mañana a las 10:30 o el viernes por la tarde; se eligió el viernes.",
      nextStep: "Espera el SMS con la dirección de la clínica.",
      nextSteps: ["Esperar el SMS con la dirección", "Llevar un documento de identidad si la cita lo requiere"]
    }
  },
  de: {
    displayName: "Beispielanruf",
    prompt: "Einen freien Termin finden und um eine Bestätigung per SMS bitten.",
    userLanguage: "de-DE",
    translations: {
      "demo-0": "Willkommen in der Praxis. Für eine Terminvereinbarung drücken Sie die Eins.",
      "demo-1": "Guten Tag. Ich bin ein KI-Assistent und rufe im Auftrag eines Kunden an, um nach einem freien Termin zu fragen.",
      "demo-2": "Wir haben morgen um 10:30 Uhr oder am Freitagnachmittag einen freien Termin.",
      "demo-3": "Bitte bestätigen Sie Freitagnachmittag und schicken Sie eine SMS mit der Adresse."
    },
    summary: {
      title: "Termin vereinbart",
      outcome: "Termin am Freitagnachmittag bestätigt.",
      keyPoint: "Die Praxis bot morgen um 10:30 Uhr oder Freitagnachmittag an; gewählt wurde Freitag.",
      nextStep: "Warte auf die SMS mit der Adresse der Praxis.",
      nextSteps: ["Auf die SMS mit der Adresse warten", "Ausweis mitnehmen, falls für den Termin nötig"]
    }
  }
};

export function localizeDemoCall(call, locale, recorded) {
  if (!call?.isDemo) return call;
  const written = writtenDemoCall(call, locale);
  // A real call recorded on the server in the site language: its own lines (no translation needed), its
  // AI summary and its sound.
  if (!recorded || recorded.locale !== locale) return written;
  const end = new Date(recorded.transcript[recorded.transcript.length - 1].timestamp).getTime();
  return {
    ...written,
    prompt: recorded.prompt || written.prompt,
    language: recorded.language,
    userLanguage: recorded.userLanguage,
    durationSeconds: recorded.durationSeconds,
    createdAt: recorded.transcript[0].timestamp,
    updatedAt: new Date(end + 2000).toISOString(),
    transcript: recorded.transcript.map(item => ({ ...item, translation: null })),
    summary: recorded.summary?.outcome ? { ...written.summary, ...recorded.summary, nextSteps: [] } : written.summary,
    demoAudio: `/api/demo-call/recording?locale=${encodeURIComponent(locale)}`
  };
}

function writtenDemoCall(call, locale) {
  if (locale === "ru") return call;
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
