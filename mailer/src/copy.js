// Default wording for every template, in the six languages the service speaks.
// A project overrides any key per language in its projects/<id>.json under copy.<template>.<lang>.
// Placeholders in {braces} are filled from the brand and the request's data, HTML-escaped.

export const LANGUAGES = ["en", "ru", "uk", "pl", "es", "de"];

export const COMMON = {
  en: {
    footerReason: "You are getting this email because you signed up at {brand}.",
    unsubscribe: "Unsubscribe from these emails",
    buttonFallback: "If the button does not work, copy this link into your browser:"
  },
  ru: {
    footerReason: "Вы получили это письмо, потому что зарегистрировались в {brand}.",
    unsubscribe: "Отписаться от этих писем",
    buttonFallback: "Если кнопка не работает, скопируйте ссылку в браузер:"
  },
  uk: {
    footerReason: "Ви отримали цей лист, тому що зареєструвалися в {brand}.",
    unsubscribe: "Відписатися від цих листів",
    buttonFallback: "Якщо кнопка не працює, скопіюйте посилання в браузер:"
  },
  pl: {
    footerReason: "Dostajesz tę wiadomość, bo założyłeś konto w {brand}.",
    unsubscribe: "Wypisz się z tych wiadomości",
    buttonFallback: "Jeśli przycisk nie działa, skopiuj ten link do przeglądarki:"
  },
  es: {
    footerReason: "Recibes este correo porque te registraste en {brand}.",
    unsubscribe: "Darse de baja de estos correos",
    buttonFallback: "Si el botón no funciona, copia este enlace en tu navegador:"
  },
  de: {
    footerReason: "Du bekommst diese E-Mail, weil du dich bei {brand} registriert hast.",
    unsubscribe: "Diese E-Mails abbestellen",
    buttonFallback: "Wenn der Button nicht funktioniert, kopiere diesen Link in deinen Browser:"
  }
};

export const TEMPLATE_COPY = {
  welcome: {
    en: {
      subject: "Welcome to {brand}",
      preheader: "Your account is ready.",
      heading: "Welcome, {name}!",
      headingNoName: "Welcome to {brand}!",
      intro: "Your account is ready. Here is how to get started.",
      primaryLabel: "Open {brand}"
    },
    ru: {
      subject: "Добро пожаловать в {brand}",
      preheader: "Ваш аккаунт готов.",
      heading: "Добро пожаловать, {name}!",
      headingNoName: "Добро пожаловать в {brand}!",
      intro: "Ваш аккаунт готов. Вот как начать.",
      primaryLabel: "Открыть {brand}"
    },
    uk: {
      subject: "Ласкаво просимо до {brand}",
      preheader: "Ваш акаунт готовий.",
      heading: "Ласкаво просимо, {name}!",
      headingNoName: "Ласкаво просимо до {brand}!",
      intro: "Ваш акаунт готовий. Ось як почати.",
      primaryLabel: "Відкрити {brand}"
    },
    pl: {
      subject: "Witamy w {brand}",
      preheader: "Twoje konto jest gotowe.",
      heading: "Witaj, {name}!",
      headingNoName: "Witamy w {brand}!",
      intro: "Twoje konto jest gotowe. Oto jak zacząć.",
      primaryLabel: "Otwórz {brand}"
    },
    es: {
      subject: "Bienvenido a {brand}",
      preheader: "Tu cuenta está lista.",
      heading: "¡Hola, {name}!",
      headingNoName: "¡Bienvenido a {brand}!",
      intro: "Tu cuenta está lista. Así puedes empezar.",
      primaryLabel: "Abrir {brand}"
    },
    de: {
      subject: "Willkommen bei {brand}",
      preheader: "Dein Konto ist bereit.",
      heading: "Willkommen, {name}!",
      headingNoName: "Willkommen bei {brand}!",
      intro: "Dein Konto ist bereit. So legst du los.",
      primaryLabel: "{brand} öffnen"
    }
  },
  "low-balance": {
    en: {
      subject: "Your {brand} balance is running low",
      preheader: "{balance} left. Top up to keep going.",
      heading: "Your balance is running low",
      body: "You have {balance} left on your {brand} balance. Top up to keep going.",
      primaryLabel: "Top up"
    },
    ru: {
      subject: "На балансе {brand} заканчиваются средства",
      preheader: "Осталось {balance}. Пополните, чтобы продолжить.",
      heading: "Баланс почти закончился",
      body: "На вашем балансе {brand} осталось {balance}. Пополните его, чтобы продолжить.",
      primaryLabel: "Пополнить"
    },
    uk: {
      subject: "На балансі {brand} закінчуються кошти",
      preheader: "Залишилося {balance}. Поповніть, щоб продовжити.",
      heading: "Баланс майже закінчився",
      body: "На вашому балансі {brand} залишилося {balance}. Поповніть його, щоб продовжити.",
      primaryLabel: "Поповнити"
    },
    pl: {
      subject: "Kończą się środki na koncie {brand}",
      preheader: "Zostało {balance}. Doładuj, żeby korzystać dalej.",
      heading: "Kończą się środki",
      body: "Na Twoim koncie {brand} zostało {balance}. Doładuj je, żeby korzystać dalej.",
      primaryLabel: "Doładuj"
    },
    es: {
      subject: "Tu saldo de {brand} se está agotando",
      preheader: "Te quedan {balance}. Recarga para seguir.",
      heading: "Tu saldo se está agotando",
      body: "Te quedan {balance} en tu saldo de {brand}. Recarga para seguir usándolo.",
      primaryLabel: "Recargar"
    },
    de: {
      subject: "Dein {brand}-Guthaben wird knapp",
      preheader: "Noch {balance}. Lade auf, um weiterzumachen.",
      heading: "Dein Guthaben wird knapp",
      body: "Auf deinem {brand}-Guthaben sind noch {balance}. Lade es auf, um weiterzumachen.",
      primaryLabel: "Aufladen"
    }
  }
};

// The page an unsubscribe link opens. The link only shows a button, so mail scanners that
// follow links do not unsubscribe anyone; the button (or a one-click client) sends the POST.
export const UNSUBSCRIBE_PAGE = {
  en: { title: "Unsubscribe", question: "Stop getting emails from {brand} at {email}?", button: "Unsubscribe", done: "Done: {email} will not get these emails from {brand} anymore.", invalid: "This link is not valid." },
  ru: { title: "Отписка", question: "Больше не присылать письма {brand} на {email}?", button: "Отписаться", done: "Готово: {brand} больше не будет присылать эти письма на {email}.", invalid: "Ссылка недействительна." },
  uk: { title: "Відписка", question: "Більше не надсилати листи {brand} на {email}?", button: "Відписатися", done: "Готово: {brand} більше не надсилатиме ці листи на {email}.", invalid: "Посилання недійсне." },
  pl: { title: "Wypisz się", question: "Nie wysyłać już wiadomości od {brand} na {email}?", button: "Wypisz się", done: "Gotowe: {brand} nie będzie już wysyłać tych wiadomości na {email}.", invalid: "Ten link jest nieprawidłowy." },
  es: { title: "Darse de baja", question: "¿Dejar de recibir correos de {brand} en {email}?", button: "Darse de baja", done: "Listo: {brand} ya no enviará estos correos a {email}.", invalid: "Este enlace no es válido." },
  de: { title: "Abmelden", question: "Keine E-Mails mehr von {brand} an {email}?", button: "Abmelden", done: "Erledigt: {brand} schickt diese E-Mails nicht mehr an {email}.", invalid: "Dieser Link ist ungültig." }
};
