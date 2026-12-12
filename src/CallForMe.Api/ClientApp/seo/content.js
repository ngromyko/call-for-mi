// Content for the static, crawler-visible pages (home landing + use-case pages).
// Only describe what the product actually does (see README, i18n/locales.js,
// TwilioCallService.WelcomeGreeting, data/languages.js). No invented numbers,
// reviews or partners. The per-minute price is configured on the server, so it
// is not hard-coded here.

export const languages = ["ru", "uk", "en"];

// Home URL per language. "/" is the app itself (Russian), with the Russian
// landing prerendered into #root for crawlers.
export const homePaths = { ru: "/", uk: "/uk/", en: "/en/" };

export const useCaseSlugs = ["doctor-appointment", "government-office", "bank", "delivery", "landlord", "utilities", "school"];

export function pagePath(lang, slug) {
  return slug ? `/${lang}/${slug}/` : homePaths[lang];
}

// freeCall repeats the live offer (free first call, 180 seconds) as fixed text: change it here when the offer changes.
export const ui = {
  ru: {
    htmlLang: "ru",
    ogLocale: "ru_RU",
    langName: "Русский",
    home: "Главная",
    openApp: "Открыть CallForMe",
    ctaTitle: "Позвонить на чужом языке прямо сейчас",
    ctaText: "Откройте приложение, нажмите «Новый звонок», укажите номер и опишите задачу на своём языке.",
    ctaButton: "Позвонить за меня",
    freeCall: "Первый звонок бесплатно — до 3 минут, если войти через Google, Facebook или Telegram.",
    useCasesTitle: "Куда можно позвонить",
    otherUseCases: "Другие сценарии",
    countriesTitle: "Звонки по странам",
    guidesTitle: "Звонки из ИИ-ассистента и сравнение",
    otherCountries: "Другие страны",
    tasksTitle: "Что CallForMe может сделать за вас",
    howTitle: "Как это работает",
    faqTitle: "Частые вопросы",
    exampleTitle: "Пример задания",
    glossaryTitle: "Слова, которые вы увидите в расшифровке",
    glossaryNote: "Пример для Польши: польское слово — перевод.",
    limitsTitle: "Что важно знать",
    languagesLabel: "Языки",
    footer: "CallForMe — ИИ-помощник, который звонит за вас на чужом языке.",
    breadcrumbsLabel: "Навигация"
  },
  uk: {
    htmlLang: "uk",
    ogLocale: "uk_UA",
    langName: "Українська",
    home: "Головна",
    openApp: "Відкрити CallForMe",
    ctaTitle: "Зателефонувати іншою мовою просто зараз",
    ctaText: "Відкрийте застосунок, натисніть «Новий дзвінок», вкажіть номер і опишіть завдання своєю мовою.",
    ctaButton: "Зателефонувати за мене",
    freeCall: "Перший дзвінок безкоштовно — до 3 хвилин, якщо увійти через Google, Facebook або Telegram.",
    useCasesTitle: "Куди можна зателефонувати",
    otherUseCases: "Інші сценарії",
    countriesTitle: "Дзвінки за країнами",
    guidesTitle: "Дзвінки з ШІ-асистента та порівняння",
    otherCountries: "Інші країни",
    tasksTitle: "Що CallForMe може зробити за вас",
    howTitle: "Як це працює",
    faqTitle: "Часті запитання",
    exampleTitle: "Приклад завдання",
    glossaryTitle: "Слова, які ви побачите в розшифровці",
    glossaryNote: "Приклад для Польщі: польське слово — переклад.",
    limitsTitle: "Що важливо знати",
    languagesLabel: "Мови",
    footer: "CallForMe — ШІ-помічник, який телефонує за вас іноземною мовою.",
    breadcrumbsLabel: "Навігація"
  },
  en: {
    htmlLang: "en",
    ogLocale: "en_US",
    langName: "English",
    home: "Home",
    openApp: "Open CallForMe",
    ctaTitle: "Make a call in a language you don't speak",
    ctaText: "Open the app, tap “New call”, enter the number and describe the task in your own language.",
    ctaButton: "Call for me",
    freeCall: "Your first call is free: up to 3 minutes when you sign in with Google, Facebook or Telegram.",
    useCasesTitle: "Who you can call",
    otherUseCases: "Other use cases",
    countriesTitle: "Calls by country",
    guidesTitle: "Calls from an AI assistant, and a comparison",
    otherCountries: "Other countries",
    tasksTitle: "What CallForMe can do for you",
    howTitle: "How it works",
    faqTitle: "FAQ",
    exampleTitle: "Example request",
    glossaryTitle: "Words you will see in the transcript",
    glossaryNote: "Example for Poland: Polish word — translation.",
    limitsTitle: "Good to know",
    languagesLabel: "Languages",
    footer: "CallForMe — an AI assistant that places phone calls for you in another language.",
    breadcrumbsLabel: "Breadcrumbs"
  }
};

export const callLanguagesText = {
  ru: "русский, украинский, английский, польский, немецкий, испанский, французский, итальянский, чешский, нидерландский, шведский, датский и норвежский",
  uk: "українська, російська, англійська, польська, німецька, іспанська, французька, італійська, чеська, нідерландська, шведська, данська та норвезька",
  en: "English, Russian, Ukrainian, Polish, German, Spanish, French, Italian, Czech, Dutch, Swedish, Danish and Norwegian"
};

const steps = {
  ru: [
    ["Опишите задачу", "Укажите номер организации в международном формате (например, +48…) и напишите на своём языке, что нужно узнать или сделать: записаться, уточнить статус, перенести доставку."],
    ["ИИ звонит и говорит за вас", "CallForMe совершает настоящий телефонный звонок, представляется ИИ-ассистентом, который звонит по вашему поручению, и ведёт разговор на языке собеседника."],
    ["Следите и решайте", "Вы видите расшифровку и перевод в реальном времени, выбираете подсказанный ответ или пишете свой. После звонка остаётся краткий итог и история разговора."]
  ],
  uk: [
    ["Опишіть завдання", "Вкажіть номер організації в міжнародному форматі (наприклад, +48…) і напишіть своєю мовою, що потрібно дізнатися або зробити: записатися, уточнити статус, перенести доставку."],
    ["ШІ телефонує і говорить за вас", "CallForMe здійснює справжній телефонний дзвінок, представляється ШІ-асистентом, який телефонує за вашим дорученням, і веде розмову мовою співрозмовника."],
    ["Стежте і вирішуйте", "Ви бачите розшифровку та переклад у реальному часі, обираєте запропоновану відповідь або пишете свою. Після дзвінка залишається короткий підсумок та історія розмови."]
  ],
  en: [
    ["Describe the task", "Enter the organisation's number in international format (e.g. +48…) and write in your own language what you need: book an appointment, check a status, reschedule a delivery."],
    ["The AI calls and speaks for you", "CallForMe places a real phone call, introduces itself as an AI assistant calling on your behalf and talks to the other side in their language."],
    ["Follow along and decide", "You see a live transcript with translation, pick a suggested reply or type your own. After the call you get a short summary and the call history."]
  ]
};

const modes = {
  ru: [
    ["Подсказки ответов", "Пока собеседник говорит, ИИ готовит несколько вариантов ответа на вашем языке. Нажимаете на подходящий — он переводится и произносится в разговоре."],
    ["Свой текст", "Пишете ответ на своём языке, ИИ переводит его и озвучивает собеседнику."],
    ["Автопилот", "ИИ отвечает сам, исходя из цели звонка, и спрашивает вас, если не уверен. Вмешаться можно в любой момент."]
  ],
  uk: [
    ["Підказки відповідей", "Поки співрозмовник говорить, ШІ готує кілька варіантів відповіді вашою мовою. Натискаєте на потрібний — його перекладають і промовляють у розмові."],
    ["Свій текст", "Пишете відповідь своєю мовою, ШІ перекладає її та озвучує співрозмовнику."],
    ["Автопілот", "ШІ відповідає сам, виходячи з мети дзвінка, і питає вас, якщо не впевнений. Втрутитися можна будь-коли."]
  ],
  en: [
    ["Suggested replies", "While the other person is talking, the AI prepares several reply options in your language. Tap one and it is translated and spoken in the call."],
    ["Your own text", "Type a reply in your language; the AI translates it and says it to the other person."],
    ["Autopilot", "The AI answers on its own based on the goal of the call and asks you when it is unsure. You can step in at any moment."]
  ]
};

const homeFaq = {
  ru: [
    ["Собеседник узнает, что с ним говорит ИИ?", "Да. В начале звонка ассистент говорит на языке собеседника, что он ИИ-ассистент и звонит по поручению пользователя."],
    ["Мне нужно говорить самому?", "Нет. Вы пишете текст или выбираете готовый ответ, а ИИ произносит его на языке собеседника. Вы читаете расшифровку и перевод того, что говорят вам."],
    ["На каких языках можно звонить?", `Сейчас доступны: ${callLanguagesText.ru}. Язык собеседника можно выбрать или оставить автоопределение.`],
    ["Это настоящий звонок?", "Да, CallForMe звонит на обычный телефонный номер."],
    ["Сколько стоит звонок?", "Первый звонок бесплатно — до 3 минут, если войти через Google, Facebook или Telegram. Дальше звонок оплачивается с баланса: цена указана за минуту, а считается разговор по секундам. Если никто не ответил или линия занята, звонок бесплатный. Актуальная цена минуты показывается в приложении перед звонком. Баланс пополняется картой, BLIK, Apple Pay или Google Pay через Stripe, в GRAM или USDT (сеть TON) либо промокодом."],
    ["Что остаётся после звонка?", "Расшифровка с переводом и короткий итог разговора сохраняются в истории звонков вашего аккаунта."]
  ],
  uk: [
    ["Співрозмовник дізнається, що з ним говорить ШІ?", "Так. На початку дзвінка асистент каже мовою співрозмовника, що він ШІ-асистент і телефонує за дорученням користувача."],
    ["Мені потрібно говорити самому?", "Ні. Ви пишете текст або обираєте готову відповідь, а ШІ промовляє її мовою співрозмовника. Ви читаєте розшифровку та переклад того, що кажуть вам."],
    ["Якими мовами можна телефонувати?", `Зараз доступні: ${callLanguagesText.uk}. Мову співрозмовника можна обрати або залишити автовизначення.`],
    ["Це справжній дзвінок?", "Так, CallForMe телефонує на звичайний телефонний номер."],
    ["Скільки коштує дзвінок?", "Перший дзвінок безкоштовно — до 3 хвилин, якщо увійти через Google, Facebook або Telegram. Далі дзвінок оплачується з балансу: ціна вказана за хвилину, а рахується розмова за секундами. Якщо ніхто не відповів або лінія зайнята, дзвінок безкоштовний. Актуальна ціна хвилини показується в застосунку перед дзвінком. Баланс поповнюється карткою, BLIK, Apple Pay або Google Pay через Stripe, у GRAM або USDT (мережа TON) чи промокодом."],
    ["Що залишається після дзвінка?", "Розшифровка з перекладом і короткий підсумок розмови зберігаються в історії дзвінків вашого акаунта."]
  ],
  en: [
    ["Will the other side know they are talking to an AI?", "Yes. At the start of the call the assistant says, in the other person's language, that it is an AI assistant calling on behalf of a user."],
    ["Do I have to speak?", "No. You type a message or pick a suggested reply and the AI says it in the other person's language. You read the transcript and the translation of what they say."],
    ["Which languages are supported?", `Currently: ${callLanguagesText.en}. You can pick the other side's language or leave it on auto-detect.`],
    ["Is it a real phone call?", "Yes. CallForMe dials a regular phone number."],
    ["How much does a call cost?", "Your first call is free: up to 3 minutes when you sign in with Google, Facebook or Telegram. After that, calls are paid from your balance: the price is per minute and talk time is counted by the second. If nobody answers or the line is busy, the call is free. The current per-minute price is shown in the app before you call. You can top up by card, BLIK, Apple Pay or Google Pay via Stripe, with GRAM or USDT (TON network) or a promo code."],
    ["What do I get after the call?", "The transcript with translation and a short summary are saved in your account's call history."]
  ]
};

export const home = {
  ru: {
    title: "CallForMe — ИИ позвонит за вас на польском и других языках",
    description: "Нужно позвонить в поликлинику, банк, urząd или курьеру, но вы не говорите на языке? Напишите задачу по-русски — ИИ позвонит, переведёт разговор в реальном времени и пришлёт итог.",
    h1: "ИИ-помощник, который звонит за вас на чужом языке",
    lead: "CallForMe делает настоящие телефонные звонки в клиники, банки, государственные учреждения, службы доставки и арендодателям на языке собеседника. Вы пишете задачу по-русски, по-украински или по-английски, а во время звонка видите расшифровку и перевод и решаете, что ответить.",
    audience: "Сервис создан для тех, кто живёт в Польше или другой стране ЕС и ещё не говорит на местном языке настолько, чтобы спокойно решать вопросы по телефону: записаться к врачу, уточнить статус заявления, перенести доставку или сообщить о поломке в квартире.",
    stepsTitle: "Как это работает: три шага",
    modesTitle: "Три режима разговора",
    featuresTitle: "Что вы видите во время звонка",
    features: [
      "Расшифровку речи собеседника и перевод на ваш язык в реальном времени.",
      "Варианты ответа, которые можно отправить одним нажатием.",
      "Поле для собственного ответа: ИИ переведёт и озвучит его.",
      "Переключатель автопилота, чтобы ИИ отвечал сам.",
      "Итог звонка и историю разговоров после завершения."
    ],
    pricingTitle: "Оплата",
    pricing: "Первый звонок бесплатно — до 3 минут, если войти через Google, Facebook или Telegram. Дальше звонки оплачиваются с баланса аккаунта: цена указана за минуту, а считается разговор по секундам. Если никто не ответил или линия занята, звонок бесплатный. Цена минуты показывается в приложении перед звонком. Пополнить баланс можно картой, BLIK, Apple Pay или Google Pay через Stripe, в GRAM или USDT (сеть TON) или активировать промокод. Войти можно также по логину и паролю.",
    languagesTitle: "Языки звонка",
    languagesText: `CallForMe может говорить с собеседником на этих языках: ${callLanguagesText.ru}. Интерфейс приложения доступен на русском, украинском и английском.`,
    faq: homeFaq.ru
  },
  uk: {
    title: "CallForMe — ШІ зателефонує за вас польською та іншими мовами",
    description: "Потрібно зателефонувати в поліклініку, банк, urząd чи кур'єру, але ви не володієте мовою? Напишіть завдання українською — ШІ зателефонує, перекладе розмову в реальному часі й надішле підсумок.",
    h1: "ШІ-помічник, який телефонує за вас іноземною мовою",
    lead: "CallForMe здійснює справжні телефонні дзвінки в клініки, банки, державні установи, служби доставки та орендодавцям мовою співрозмовника. Ви пишете завдання українською, російською чи англійською, а під час дзвінка бачите розшифровку й переклад і вирішуєте, що відповісти.",
    audience: "Сервіс створений для тих, хто живе в Польщі чи іншій країні ЄС і ще не володіє місцевою мовою настільки, щоб спокійно вирішувати справи телефоном: записатися до лікаря, уточнити статус заяви, перенести доставку чи повідомити про поломку в квартирі.",
    stepsTitle: "Як це працює: три кроки",
    modesTitle: "Три режими розмови",
    featuresTitle: "Що ви бачите під час дзвінка",
    features: [
      "Розшифровку мови співрозмовника та переклад вашою мовою в реальному часі.",
      "Варіанти відповіді, які можна надіслати одним натисканням.",
      "Поле для власної відповіді: ШІ перекладе та озвучить її.",
      "Перемикач автопілота, щоб ШІ відповідав сам.",
      "Підсумок дзвінка та історію розмов після завершення."
    ],
    pricingTitle: "Оплата",
    pricing: "Перший дзвінок безкоштовно — до 3 хвилин, якщо увійти через Google, Facebook або Telegram. Далі дзвінки оплачуються з балансу акаунта: ціна вказана за хвилину, а рахується розмова за секундами. Якщо ніхто не відповів або лінія зайнята, дзвінок безкоштовний. Ціна хвилини показується в застосунку перед дзвінком. Поповнити баланс можна карткою, BLIK, Apple Pay або Google Pay через Stripe, у GRAM або USDT (мережа TON) чи активувати промокод. Увійти можна також за логіном і паролем.",
    languagesTitle: "Мови дзвінка",
    languagesText: `CallForMe може говорити зі співрозмовником такими мовами: ${callLanguagesText.uk}. Інтерфейс застосунку доступний українською, російською та англійською.`,
    faq: homeFaq.uk
  },
  en: {
    title: "CallForMe — AI phone call translator that calls for you",
    description: "Need to call a clinic, bank, government office or courier in a language you don't speak? Type the task in English — the AI places a real call, translates it live and sends you a summary.",
    h1: "An AI assistant that makes phone calls for you in another language",
    lead: "CallForMe places real phone calls to clinics, banks, government offices, delivery services and landlords in the other side's language. You write the task in English, Russian or Ukrainian, and during the call you see a live transcript with translation and decide what to say.",
    audience: "It is built for people living in Poland or another EU country who don't yet speak the local language well enough to handle things by phone: booking a doctor, checking an application, rescheduling a delivery or reporting a problem in a rented flat.",
    stepsTitle: "How it works in three steps",
    modesTitle: "Three conversation modes",
    featuresTitle: "What you see during the call",
    features: [
      "A live transcript of the other side with translation into your language.",
      "Reply options you can send with one tap.",
      "A text box for your own reply, which the AI translates and speaks.",
      "An autopilot switch so the AI can answer on its own.",
      "A call summary and conversation history afterwards."
    ],
    pricingTitle: "Pricing",
    pricing: "Your first call is free: up to 3 minutes when you sign in with Google, Facebook or Telegram. After that, calls are paid from your account's balance: the price is per minute and talk time is counted by the second. If nobody answers or the line is busy, the call is free. The per-minute price is shown in the app before you call. Top up by card, BLIK, Apple Pay or Google Pay via Stripe, with GRAM or USDT (TON network) or redeem a promo code. You can also sign in with a username and password.",
    languagesTitle: "Call languages",
    languagesText: `CallForMe can talk to the other side in: ${callLanguagesText.en}. The app interface is available in English, Russian and Ukrainian.`,
    faq: homeFaq.en
  }
};

// Use-case pages. `linkText` is the anchor text used in internal links.
export const useCases = {
  "doctor-appointment": {
    ru: {
      linkText: "Записаться к врачу и позвонить в поликлинику",
      short: "Запись к врачу, перенос визита, вопросы в регистратуру (rejestracja).",
      title: "Позвонить в поликлинику в Польше без польского — CallForMe",
      description: "Как записаться к врачу в Польше, не зная польского: ИИ позвонит в przychodnię на польском, переведёт разговор на русский в реальном времени и сохранит итог звонка.",
      h1: "Записаться к врачу в Польше, не зная польского",
      lead: "Регистратура поликлиники (rejestracja w przychodni) обычно решает всё по телефону и говорит только по-польски. CallForMe позвонит туда за вас: вы пишете задачу по-русски, ИИ говорит с регистратурой по-польски, а вы видите перевод и итог.",
      tasks: [
        "Записаться к семейному врачу (lekarz rodzinny, POZ) или специалисту.",
        "Узнать ближайший свободный термин и выбрать удобное время.",
        "Перенести или отменить визит.",
        "Уточнить, нужно ли направление (skierowanie) и какие документы взять с собой.",
        "Спросить, принимают ли по NFZ или только платно (prywatnie), и узнать часы работы."
      ],
      example: "Позвони в поликлинику и запиши меня к семейному врачу на следующей неделе, лучше утром. Меня зовут Иван Петров, дата рождения 01.02.1990. Если спросят PESEL — спроси меня.",
      glossary: [
        ["rejestracja", "регистратура"],
        ["wizyta", "визит, приём"],
        ["termin", "дата и время записи"],
        ["lekarz rodzinny / lekarz POZ", "семейный врач"],
        ["skierowanie", "направление"],
        ["recepta", "рецепт"],
        ["NFZ", "Национальный фонд здоровья (государственная страховка)"]
      ],
      limits: [
        "ИИ говорит только то, что вы указали в задаче или написали во время звонка. Заранее укажите данные, которые может спросить регистратура (имя, дата рождения), а чувствительные данные лучше сообщать по запросу через поле ответа.",
        "CallForMe не даёт медицинских советов — он помогает договориться о визите и понять, что вам сказали.",
        "В экстренной ситуации звоните 112 сами."
      ],
      faq: [
        ["Можно ли так записаться к врачу по NFZ?", "CallForMe звонит в регистратуру и передаёт вашу просьбу на польском. Условия записи (по NFZ, платно, нужно ли направление) определяет сама поликлиника — ИИ спросит и переведёт ответ."],
        ["Что если регистратура задаст вопрос, на который ИИ не знает ответа?", "В режиме подсказок или автопилота ИИ покажет вам вопрос с переводом и дождётся вашего ответа. Вы пишете его по-русски, ИИ произносит по-польски."],
        ["Работает ли это в других странах?", "Да, если собеседник говорит на одном из поддерживаемых языков: польский, немецкий, чешский, испанский, французский, итальянский, нидерландский, шведский, датский, норвежский, английский, украинский или русский."]
      ]
    },
    uk: {
      linkText: "Записатися до лікаря та зателефонувати в поліклініку",
      short: "Запис до лікаря, перенесення візиту, питання до реєстратури (rejestracja).",
      title: "Зателефонувати в поліклініку в Польщі без польської — CallForMe",
      description: "Як записатися до лікаря в Польщі без знання польської: ШІ зателефонує в przychodnię польською, перекладе розмову українською в реальному часі та збереже підсумок.",
      h1: "Записатися до лікаря в Польщі без знання польської",
      lead: "Реєстратура поліклініки (rejestracja w przychodni) зазвичай вирішує все телефоном і говорить лише польською. CallForMe зателефонує туди за вас: ви пишете завдання українською, ШІ говорить з реєстратурою польською, а ви бачите переклад і підсумок.",
      tasks: [
        "Записатися до сімейного лікаря (lekarz rodzinny, POZ) або спеціаліста.",
        "Дізнатися найближчий вільний термін і обрати зручний час.",
        "Перенести або скасувати візит.",
        "Уточнити, чи потрібне направлення (skierowanie) і які документи взяти.",
        "Запитати, чи приймають за NFZ чи лише платно (prywatnie), і дізнатися години роботи."
      ],
      example: "Зателефонуй у поліклініку й запиши мене до сімейного лікаря на наступному тижні, краще зранку. Мене звати Іван Петренко, дата народження 01.02.1990. Якщо запитають PESEL — запитай мене.",
      glossary: [
        ["rejestracja", "реєстратура"],
        ["wizyta", "візит, прийом"],
        ["termin", "дата й час запису"],
        ["lekarz rodzinny / lekarz POZ", "сімейний лікар"],
        ["skierowanie", "направлення"],
        ["recepta", "рецепт"],
        ["NFZ", "Національний фонд здоров'я (державне страхування)"]
      ],
      limits: [
        "ШІ говорить лише те, що ви вказали в завданні або написали під час дзвінка. Заздалегідь вкажіть дані, які може запитати реєстратура (ім'я, дата народження), а чутливі дані краще повідомляти на запит через поле відповіді.",
        "CallForMe не дає медичних порад — він допомагає домовитися про візит і зрозуміти, що вам сказали.",
        "У невідкладній ситуації телефонуйте 112 самі."
      ],
      faq: [
        ["Чи можна так записатися до лікаря за NFZ?", "CallForMe телефонує в реєстратуру й передає ваше прохання польською. Умови запису (за NFZ, платно, чи потрібне направлення) визначає сама поліклініка — ШІ запитає й перекладе відповідь."],
        ["Що, якщо реєстратура поставить питання, на яке ШІ не знає відповіді?", "У режимі підказок або автопілота ШІ покаже вам питання з перекладом і дочекається вашої відповіді. Ви пишете її українською, ШІ промовляє польською."],
        ["Чи працює це в інших країнах?", "Так, якщо співрозмовник говорить однією з підтримуваних мов: польська, німецька, чеська, іспанська, французька, італійська, нідерландська, шведська, данська, норвезька, англійська, українська або російська."]
      ]
    },
    en: {
      linkText: "Book a doctor's appointment by phone",
      short: "Booking or moving an appointment, questions for the clinic's front desk (rejestracja).",
      title: "Call a clinic in Poland without speaking Polish — CallForMe",
      description: "Book a doctor in Poland without speaking Polish: the AI calls the clinic (przychodnia) in Polish, translates the conversation into English live and saves a summary.",
      h1: "Book a doctor in Poland without speaking Polish",
      lead: "A clinic's front desk (rejestracja w przychodni) usually handles bookings by phone and speaks only Polish. CallForMe calls them for you: you write the task in English, the AI talks to the front desk in Polish, and you see the translation and a summary.",
      tasks: [
        "Book a family doctor (lekarz rodzinny, POZ) or a specialist.",
        "Ask for the next free slot and pick a convenient time.",
        "Reschedule or cancel an appointment.",
        "Check whether you need a referral (skierowanie) and which documents to bring.",
        "Ask whether the visit is covered by NFZ or private (prywatnie), and check opening hours."
      ],
      example: "Call the clinic and book me with a family doctor next week, preferably in the morning. My name is John Smith, date of birth 01.02.1990. If they ask for my PESEL, ask me.",
      glossary: [
        ["rejestracja", "front desk, registration"],
        ["wizyta", "appointment, visit"],
        ["termin", "appointment date and time"],
        ["lekarz rodzinny / lekarz POZ", "family doctor, GP"],
        ["skierowanie", "referral"],
        ["recepta", "prescription"],
        ["NFZ", "National Health Fund (public health insurance)"]
      ],
      limits: [
        "The AI only says what you put in the task or type during the call. Add details the clinic may ask for (name, date of birth) in advance; share sensitive data only when asked, through the reply box.",
        "CallForMe does not give medical advice — it helps you arrange a visit and understand what you were told.",
        "In an emergency, call 112 yourself."
      ],
      faq: [
        ["Can I book an NFZ appointment this way?", "CallForMe calls the front desk and passes on your request in Polish. Booking conditions (NFZ or private, whether a referral is needed) are set by the clinic — the AI asks and translates the answer."],
        ["What if the clinic asks something the AI doesn't know?", "In suggestions or autopilot mode the AI shows you the question with a translation and waits for your answer. You type it in English, the AI says it in Polish."],
        ["Does it work outside Poland?", "Yes, as long as the other side speaks a supported language: Polish, German, Czech, Spanish, French, Italian, Dutch, Swedish, Danish, Norwegian, English, Ukrainian or Russian."]
      ]
    }
  },
  "government-office": {
    ru: {
      linkText: "Позвонить в urząd, ZUS или налоговую",
      short: "Статус заявления, запись на визит, документы — urząd, ZUS, urząd skarbowy.",
      title: "Позвонить в urząd, ZUS или налоговую на польском — CallForMe",
      description: "Нужно позвонить в urząd wojewódzki, ZUS или urząd skarbowy, но не знаете польского? ИИ позвонит на польском, переведёт ответы на русский и сохранит итог разговора.",
      h1: "Звонок в urząd, ZUS или налоговую, если вы не говорите по-польски",
      lead: "Горячие линии государственных учреждений в Польше отвечают по-польски, а вопросы там часто формальные: номер дела, статус заявления, список документов. CallForMe позвонит за вас, задаст вопросы на польском и покажет вам перевод ответов.",
      tasks: [
        "Узнать статус заявления на karta pobytu в urząd wojewódzki.",
        "Записаться на визит (umówienie wizyty) или уточнить часы приёма.",
        "Спросить, какие документы нужны для заявления (wniosek).",
        "Задать вопрос в ZUS или urząd skarbowy и получить перевод ответа.",
        "Уточнить, куда отправить недостающие документы и в какие сроки."
      ],
      example: "Позвони в urząd wojewódzki и узнай статус моего заявления на karta pobytu. Номер дела: (укажите номер). Спроси, нужны ли ещё какие-то документы и до какого числа.",
      glossary: [
        ["urząd", "учреждение, ведомство"],
        ["wniosek", "заявление"],
        ["numer sprawy", "номер дела"],
        ["karta pobytu", "карта побыту (вид на жительство)"],
        ["umówienie wizyty", "запись на визит"],
        ["ZUS", "учреждение социального страхования"],
        ["urząd skarbowy", "налоговая инспекция"]
      ],
      limits: [
        "Учреждение может отказаться сообщать детали дела третьему лицу или по телефону — это решает само учреждение.",
        "ИИ не юрист и не представляет вас официально: он задаёт ваши вопросы и переводит ответы.",
        "Не все горячие линии быстро отвечают — оплачивается фактическое время звонка."
      ],
      faq: [
        ["Можно ли узнать статус karta pobytu по телефону через ИИ?", "ИИ позвонит и спросит, но решение, сообщать ли статус, принимает учреждение. Если нужна идентификация, ИИ покажет вам вопрос, и вы сможете ответить через поле ответа."],
        ["Сам ИИ знает правила urzędu?", "Нет, CallForMe не консультирует по законам. Он передаёт ваши вопросы и переводит то, что ответил сотрудник."],
        ["Можно ли позвонить в учреждение в Германии или Чехии?", "Да, если сотрудник говорит на одном из поддерживаемых языков, например на немецком или чешском."]
      ]
    },
    uk: {
      linkText: "Зателефонувати в urząd, ZUS чи податкову",
      short: "Статус заяви, запис на візит, документи — urząd, ZUS, urząd skarbowy.",
      title: "Зателефонувати в urząd, ZUS чи податкову польською — CallForMe",
      description: "Потрібно зателефонувати в urząd wojewódzki, ZUS чи urząd skarbowy, але не знаєте польської? ШІ зателефонує польською, перекладе відповіді українською й збереже підсумок.",
      h1: "Дзвінок в urząd, ZUS чи податкову, якщо ви не говорите польською",
      lead: "Гарячі лінії державних установ у Польщі відповідають польською, а питання там часто формальні: номер справи, статус заяви, перелік документів. CallForMe зателефонує за вас, поставить запитання польською й покаже вам переклад відповідей.",
      tasks: [
        "Дізнатися статус заяви на karta pobytu в urząd wojewódzki.",
        "Записатися на візит (umówienie wizyty) або уточнити години прийому.",
        "Запитати, які документи потрібні для заяви (wniosek).",
        "Поставити питання в ZUS чи urząd skarbowy й отримати переклад відповіді.",
        "Уточнити, куди надіслати відсутні документи і в які терміни."
      ],
      example: "Зателефонуй в urząd wojewódzki й дізнайся статус моєї заяви на karta pobytu. Номер справи: (вкажіть номер). Запитай, чи потрібні ще якісь документи і до якої дати.",
      glossary: [
        ["urząd", "установа, відомство"],
        ["wniosek", "заява"],
        ["numer sprawy", "номер справи"],
        ["karta pobytu", "карта побиту (посвідка на проживання)"],
        ["umówienie wizyty", "запис на візит"],
        ["ZUS", "установа соціального страхування"],
        ["urząd skarbowy", "податкова інспекція"]
      ],
      limits: [
        "Установа може відмовитися повідомляти деталі справи третій особі чи телефоном — це вирішує сама установа.",
        "ШІ не юрист і не представляє вас офіційно: він ставить ваші запитання й перекладає відповіді.",
        "Не всі гарячі лінії швидко відповідають — оплачується фактичний час дзвінка."
      ],
      faq: [
        ["Чи можна дізнатися статус karta pobytu телефоном через ШІ?", "ШІ зателефонує й запитає, але рішення, чи повідомляти статус, ухвалює установа. Якщо потрібна ідентифікація, ШІ покаже вам питання, і ви зможете відповісти через поле відповіді."],
        ["ШІ сам знає правила urzędu?", "Ні, CallForMe не консультує щодо законів. Він передає ваші запитання й перекладає те, що відповів працівник."],
        ["Чи можна зателефонувати в установу в Німеччині чи Чехії?", "Так, якщо працівник говорить однією з підтримуваних мов, наприклад німецькою чи чеською."]
      ]
    },
    en: {
      linkText: "Call a government office (urząd, ZUS, tax office)",
      short: "Application status, appointments, documents — urząd, ZUS, urząd skarbowy.",
      title: "Call urząd, ZUS or the tax office in Polish — CallForMe",
      description: "Need to call urząd wojewódzki, ZUS or urząd skarbowy but don't speak Polish? The AI calls in Polish, translates the answers into English live and saves a summary.",
      h1: "Call a Polish government office without speaking Polish",
      lead: "Government hotlines in Poland answer in Polish, and the questions are often formal: case number, application status, required documents. CallForMe calls for you, asks your questions in Polish and shows you the translated answers.",
      tasks: [
        "Check the status of a karta pobytu (residence card) application at urząd wojewódzki.",
        "Book an appointment (umówienie wizyty) or check opening hours.",
        "Ask which documents an application (wniosek) requires.",
        "Ask ZUS or urząd skarbowy a question and get the answer translated.",
        "Find out where to send missing documents and by when."
      ],
      example: "Call urząd wojewódzki and check the status of my karta pobytu application. Case number: (your number). Ask whether they need any more documents and by what date.",
      glossary: [
        ["urząd", "government office"],
        ["wniosek", "application"],
        ["numer sprawy", "case number"],
        ["karta pobytu", "residence card"],
        ["umówienie wizyty", "booking an appointment"],
        ["ZUS", "Social Insurance Institution"],
        ["urząd skarbowy", "tax office"]
      ],
      limits: [
        "An office may refuse to share case details with a third party or by phone — that is the office's decision.",
        "The AI is not a lawyer and does not officially represent you: it asks your questions and translates the answers.",
        "Hotlines can have long queues — you pay for the actual call time."
      ],
      faq: [
        ["Can I check my karta pobytu status by phone through the AI?", "The AI will call and ask, but the office decides whether to share the status. If they need to identify you, the AI shows you the question and you can answer through the reply box."],
        ["Does the AI know the office's rules?", "No. CallForMe does not give legal advice. It passes on your questions and translates what the officer says."],
        ["Can I call an office in Germany or Czechia?", "Yes, if the officer speaks a supported language such as German or Czech."]
      ]
    }
  },
  bank: {
    ru: {
      linkText: "Позвонить в банк на польском",
      short: "Вопросы на infolinię банка: отделения, документы, общие условия.",
      title: "Позвонить в польский банк без знания языка — CallForMe",
      description: "Не можете объясниться с infolinią польского банка? ИИ позвонит на польском, задаст ваши вопросы и переведёт ответы на русский в реальном времени.",
      h1: "Звонок в банк на польском, если вы не говорите по-польски",
      lead: "Горячая линия банка (infolinia) часто отвечает только по-польски. CallForMe позвонит туда за вас, задаст вопросы, которые вы написали по-русски, и покажет перевод ответов — а дальше вы решаете сами.",
      tasks: [
        "Узнать, какие документы нужны иностранцу для открытия счёта.",
        "Спросить адрес и часы работы отделения (oddział).",
        "Уточнить условия карты, тарифы или статус перевода (przelew) — если банк готов обсуждать это по телефону.",
        "Записаться на встречу в отделении."
      ],
      example: "Позвони в банк и спроси, какие документы нужны иностранцу с картой побыту, чтобы открыть счёт, и можно ли записаться в отделение в Варшаве на эту неделю.",
      glossary: [
        ["infolinia", "горячая линия"],
        ["konto", "счёт"],
        ["przelew", "перевод"],
        ["oddział", "отделение"],
        ["weryfikacja tożsamości", "проверка личности"],
        ["zastrzeżenie karty", "блокировка карты"]
      ],
      limits: [
        "Для операций по счёту банк обычно требует, чтобы с ним говорил сам владелец и прошёл проверку личности. Такие вопросы ИИ решить за вас не сможет.",
        "Никогда не пишите в задаче пароли, PIN-коды и коды из SMS.",
        "Если карту нужно срочно заблокировать, используйте приложение банка или позвоните сами."
      ],
      faq: [
        ["Можно ли через CallForMe проводить операции по счёту?", "Обычно нет: банк проверяет личность владельца. CallForMe подходит для общих вопросов — документы, отделения, условия, запись на встречу."],
        ["Нужно ли сообщать ИИ данные карты?", "Нет, и не стоит. Не указывайте пароли, PIN и коды подтверждения ни в задаче, ни в ответах."],
        ["Банк узнает, что звонит ИИ?", "Да, ассистент представляется ИИ-помощником, звонящим по поручению пользователя."]
      ]
    },
    uk: {
      linkText: "Зателефонувати в банк польською",
      short: "Питання на infolinię банку: відділення, документи, загальні умови.",
      title: "Зателефонувати в польський банк без знання мови — CallForMe",
      description: "Не можете порозумітися з infolinią польського банку? ШІ зателефонує польською, поставить ваші запитання й перекладе відповіді українською в реальному часі.",
      h1: "Дзвінок у банк польською, якщо ви не говорите польською",
      lead: "Гаряча лінія банку (infolinia) часто відповідає лише польською. CallForMe зателефонує туди за вас, поставить запитання, які ви написали українською, і покаже переклад відповідей — а далі ви вирішуєте самі.",
      tasks: [
        "Дізнатися, які документи потрібні іноземцю для відкриття рахунку.",
        "Запитати адресу й години роботи відділення (oddział).",
        "Уточнити умови картки, тарифи чи статус переказу (przelew) — якщо банк готовий обговорювати це телефоном.",
        "Записатися на зустріч у відділенні."
      ],
      example: "Зателефонуй у банк і запитай, які документи потрібні іноземцю з картою побиту, щоб відкрити рахунок, і чи можна записатися у відділення у Варшаві на цьому тижні.",
      glossary: [
        ["infolinia", "гаряча лінія"],
        ["konto", "рахунок"],
        ["przelew", "переказ"],
        ["oddział", "відділення"],
        ["weryfikacja tożsamości", "перевірка особи"],
        ["zastrzeżenie karty", "блокування картки"]
      ],
      limits: [
        "Для операцій за рахунком банк зазвичай вимагає, щоб із ним говорив сам власник і пройшов перевірку особи. Такі питання ШІ вирішити за вас не зможе.",
        "Ніколи не пишіть у завданні паролі, PIN-коди та коди з SMS.",
        "Якщо картку треба терміново заблокувати, скористайтеся застосунком банку або зателефонуйте самі."
      ],
      faq: [
        ["Чи можна через CallForMe проводити операції за рахунком?", "Зазвичай ні: банк перевіряє особу власника. CallForMe підходить для загальних питань — документи, відділення, умови, запис на зустріч."],
        ["Чи потрібно повідомляти ШІ дані картки?", "Ні, і не варто. Не вказуйте паролі, PIN і коди підтвердження ні в завданні, ні у відповідях."],
        ["Банк дізнається, що телефонує ШІ?", "Так, асистент представляється ШІ-помічником, який телефонує за дорученням користувача."]
      ]
    },
    en: {
      linkText: "Call a bank in Polish",
      short: "Questions for a bank hotline (infolinia): branches, documents, general terms.",
      title: "Call a Polish bank without speaking Polish — CallForMe",
      description: "Can't make yourself understood on a Polish bank's hotline? The AI calls in Polish, asks your questions and translates the answers into English live.",
      h1: "Call a bank in Polish when you don't speak Polish",
      lead: "A bank's hotline (infolinia) often answers only in Polish. CallForMe calls for you, asks the questions you wrote in English and shows you the translated answers — the decisions stay with you.",
      tasks: [
        "Find out which documents a foreigner needs to open an account.",
        "Ask for a branch (oddział) address and opening hours.",
        "Check card terms, fees or a transfer (przelew) status — if the bank is willing to discuss it by phone.",
        "Book a meeting at a branch."
      ],
      example: "Call the bank and ask which documents a foreigner with a residence card needs to open an account, and whether I can book a branch visit in Warsaw this week.",
      glossary: [
        ["infolinia", "hotline"],
        ["konto", "account"],
        ["przelew", "bank transfer"],
        ["oddział", "branch"],
        ["weryfikacja tożsamości", "identity verification"],
        ["zastrzeżenie karty", "blocking a card"]
      ],
      limits: [
        "For account operations a bank usually requires the account holder to speak and pass identity checks. The AI cannot do that for you.",
        "Never put passwords, PINs or SMS codes in the task.",
        "If a card must be blocked urgently, use the bank's app or call yourself."
      ],
      faq: [
        ["Can I make account operations through CallForMe?", "Usually not: banks verify the account holder. CallForMe works for general questions — documents, branches, terms, booking a meeting."],
        ["Should I give the AI my card details?", "No. Don't include passwords, PINs or confirmation codes in the task or in replies."],
        ["Will the bank know an AI is calling?", "Yes, the assistant introduces itself as an AI assistant calling on behalf of a user."]
      ]
    }
  },
  delivery: {
    ru: {
      linkText: "Позвонить курьеру или в службу доставки",
      short: "Где посылка, перенос доставки, смена адреса, возврат.",
      title: "Позвонить курьеру в Польше на польском — CallForMe",
      description: "Курьер не нашёл адрес или посылка застряла? ИИ позвонит в службу доставки или курьеру на польском, переведёт разговор на русский и поможет договориться о доставке.",
      h1: "Позвонить курьеру или в службу доставки на польском",
      lead: "Курьеры и службы доставки в Польше обычно говорят по-польски, а договориться нужно быстро: где посылка, когда привезут, можно ли оставить у соседа. CallForMe позвонит, объяснит вашу ситуацию на польском и покажет перевод ответа.",
      tasks: [
        "Узнать, где посылка, по номеру отправления (numer przesyłki).",
        "Договориться о другом времени или дне доставки.",
        "Попросить изменить адрес или оставить посылку в пункте выдачи или постамате (paczkomat).",
        "Объяснить курьеру, как найти вход, домофон или подъезд.",
        "Уточнить, как оформить возврат (zwrot)."
      ],
      example: "Позвони в службу доставки, номер посылки (укажите номер). Спроси, когда её привезут, и попроси доставить после 17:00 или оставить в ближайшем пункте выдачи.",
      glossary: [
        ["przesyłka", "посылка, отправление"],
        ["numer przesyłki", "номер отправления, трек-номер"],
        ["kurier", "курьер"],
        ["awizo", "извещение о посылке"],
        ["paczkomat", "постамат"],
        ["punkt odbioru", "пункт выдачи"],
        ["zwrot", "возврат"]
      ],
      limits: [
        "Многие службы доставки сначала включают голосовое меню. Если нужно выбрать пункт, ИИ сообщит вам, что говорит автоответчик.",
        "Изменить адрес или время могут не все службы — это зависит от перевозчика."
      ],
      faq: [
        ["Можно позвонить прямо курьеру на мобильный?", "Да, если у вас есть его номер. CallForMe звонит на обычный телефонный номер в международном формате."],
        ["Что если курьер говорит быстро или с акцентом?", "Вы видите расшифровку и перевод того, что ИИ распознал. Если что-то непонятно, можно попросить повторить через поле ответа."],
        ["Подходит для доставки еды или такси?", "Подходит для любого звонка, где нужно договориться на чужом языке, если собеседник говорит на одном из поддерживаемых языков."]
      ]
    },
    uk: {
      linkText: "Зателефонувати кур'єру чи в службу доставки",
      short: "Де посилка, перенесення доставки, зміна адреси, повернення.",
      title: "Зателефонувати кур'єру в Польщі польською — CallForMe",
      description: "Кур'єр не знайшов адресу чи посилка застрягла? ШІ зателефонує в службу доставки чи кур'єру польською, перекладе розмову українською й допоможе домовитися.",
      h1: "Зателефонувати кур'єру чи в службу доставки польською",
      lead: "Кур'єри та служби доставки в Польщі зазвичай говорять польською, а домовитися треба швидко: де посилка, коли привезуть, чи можна залишити в сусіда. CallForMe зателефонує, пояснить вашу ситуацію польською й покаже переклад відповіді.",
      tasks: [
        "Дізнатися, де посилка, за номером відправлення (numer przesyłki).",
        "Домовитися про інший час чи день доставки.",
        "Попросити змінити адресу чи залишити посилку в пункті видачі або поштоматі (paczkomat).",
        "Пояснити кур'єру, як знайти вхід, домофон чи під'їзд.",
        "Уточнити, як оформити повернення (zwrot)."
      ],
      example: "Зателефонуй у службу доставки, номер посилки (вкажіть номер). Запитай, коли її привезуть, і попроси доставити після 17:00 або залишити в найближчому пункті видачі.",
      glossary: [
        ["przesyłka", "посилка, відправлення"],
        ["numer przesyłki", "номер відправлення, трек-номер"],
        ["kurier", "кур'єр"],
        ["awizo", "повідомлення про посилку"],
        ["paczkomat", "поштомат"],
        ["punkt odbioru", "пункт видачі"],
        ["zwrot", "повернення"]
      ],
      limits: [
        "Багато служб доставки спершу вмикають голосове меню. Якщо потрібно обрати пункт, ШІ повідомить вам, що каже автовідповідач.",
        "Змінити адресу чи час можуть не всі служби — це залежить від перевізника."
      ],
      faq: [
        ["Можна зателефонувати просто кур'єру на мобільний?", "Так, якщо у вас є його номер. CallForMe телефонує на звичайний номер у міжнародному форматі."],
        ["Що, якщо кур'єр говорить швидко чи з акцентом?", "Ви бачите розшифровку й переклад того, що ШІ розпізнав. Якщо щось незрозуміло, можна попросити повторити через поле відповіді."],
        ["Підходить для доставки їжі чи таксі?", "Підходить для будь-якого дзвінка, де треба домовитися іноземною мовою, якщо співрозмовник говорить однією з підтримуваних мов."]
      ]
    },
    en: {
      linkText: "Call a courier or delivery service",
      short: "Where is my parcel, rescheduling, changing the address, returns.",
      title: "Call a courier in Poland in Polish — CallForMe",
      description: "Courier can't find your address or a parcel is stuck? The AI calls the delivery service or the courier in Polish, translates the call into English and helps you sort it out.",
      h1: "Call a courier or delivery service in Polish",
      lead: "Couriers and delivery services in Poland usually speak Polish, and you need to sort things out fast: where the parcel is, when it arrives, whether it can be left with a neighbour. CallForMe calls, explains your situation in Polish and shows you the translated answer.",
      tasks: [
        "Track a parcel by its number (numer przesyłki).",
        "Arrange a different delivery time or day.",
        "Ask to change the address or leave the parcel at a pickup point or parcel locker (paczkomat).",
        "Explain to the courier how to find the entrance or intercom.",
        "Ask how to arrange a return (zwrot)."
      ],
      example: "Call the delivery service, parcel number (your number). Ask when it will be delivered and ask them to deliver after 5 pm or leave it at the nearest pickup point.",
      glossary: [
        ["przesyłka", "parcel, shipment"],
        ["numer przesyłki", "tracking number"],
        ["kurier", "courier"],
        ["awizo", "delivery notice"],
        ["paczkomat", "parcel locker"],
        ["punkt odbioru", "pickup point"],
        ["zwrot", "return"]
      ],
      limits: [
        "Many delivery services start with a voice menu. If an option must be chosen, the AI shows you what the menu says.",
        "Not every carrier can change the address or time — it depends on the carrier."
      ],
      faq: [
        ["Can I call the courier's mobile directly?", "Yes, if you have the number. CallForMe dials a regular phone number in international format."],
        ["What if the courier speaks fast or with an accent?", "You see the transcript and translation of what the AI recognised. If something is unclear, you can ask them to repeat via the reply box."],
        ["Does it work for food delivery or taxis?", "It works for any call where you need to arrange something in another language, as long as the other side speaks a supported language."]
      ]
    }
  },
  landlord: {
    ru: {
      linkText: "Позвонить арендодателю или в администрацию дома",
      short: "Поломка в квартире, договор аренды, залог, показ квартиры.",
      title: "Позвонить арендодателю в Польше на польском — CallForMe",
      description: "Сломался бойлер или нужно обсудить договор аренды, а арендодатель говорит только по-польски? ИИ позвонит за вас, переведёт разговор на русский и сохранит договорённости.",
      h1: "Позвонить арендодателю или в администрацию дома на польском",
      lead: "С арендодателем (właściciel mieszkania) и администрацией дома нужно договариваться о ремонте, оплате и сроках — и часто по-польски. CallForMe позвонит, объяснит ситуацию и покажет перевод ответа, а итог звонка останется в истории.",
      tasks: [
        "Сообщить о поломке (awaria): бойлер, протечка, отопление — и договориться о визите мастера.",
        "Уточнить сумму и срок оплаты аренды (czynsz) и коммунальных платежей.",
        "Обсудить условия договора аренды (umowa najmu) или его продление.",
        "Договориться о возврате залога (kaucja) при выезде.",
        "Позвонить по объявлению и договориться о просмотре квартиры."
      ],
      example: "Позвони арендодателю и скажи, что со вчерашнего дня не работает бойлер и нет горячей воды. Спроси, когда может прийти мастер, — мне удобно завтра после 16:00.",
      glossary: [
        ["właściciel mieszkania / wynajmujący", "владелец квартиры, арендодатель"],
        ["umowa najmu", "договор аренды"],
        ["czynsz", "арендная плата, квартплата"],
        ["kaucja", "залог"],
        ["awaria", "поломка, авария"],
        ["administracja budynku / zarządca", "администрация дома, управляющий"],
        ["hydraulik", "сантехник"]
      ],
      limits: [
        "Устные договорённости по телефону лучше потом подтвердить письменно — сообщением или по почте.",
        "При пожаре, запахе газа или угрозе жизни звоните 112 сами."
      ],
      faq: [
        ["Можно ли позвонить по объявлению о квартире?", "Да. Опишите, что хотите узнать (цена, залог, когда можно посмотреть), и ИИ задаст эти вопросы на польском."],
        ["Сохранится ли то, о чём договорились?", "Да, расшифровка с переводом и короткий итог звонка сохраняются в истории вашего аккаунта."],
        ["Что если арендодатель захочет поговорить со мной лично?", "ИИ передаст вам его слова с переводом, а вы решите, что ответить, — через подсказки или своим текстом."]
      ]
    },
    uk: {
      linkText: "Зателефонувати орендодавцю чи в адміністрацію будинку",
      short: "Поломка в квартирі, договір оренди, застава, перегляд квартири.",
      title: "Зателефонувати орендодавцю в Польщі польською — CallForMe",
      description: "Зламався бойлер чи треба обговорити договір оренди, а орендодавець говорить лише польською? ШІ зателефонує за вас, перекладе розмову українською й збереже домовленості.",
      h1: "Зателефонувати орендодавцю чи в адміністрацію будинку польською",
      lead: "З орендодавцем (właściciel mieszkania) та адміністрацією будинку треба домовлятися про ремонт, оплату й терміни — і часто польською. CallForMe зателефонує, пояснить ситуацію й покаже переклад відповіді, а підсумок дзвінка залишиться в історії.",
      tasks: [
        "Повідомити про поломку (awaria): бойлер, протікання, опалення — і домовитися про візит майстра.",
        "Уточнити суму й термін оплати оренди (czynsz) та комунальних платежів.",
        "Обговорити умови договору оренди (umowa najmu) чи його продовження.",
        "Домовитися про повернення застави (kaucja) під час виїзду.",
        "Зателефонувати за оголошенням і домовитися про перегляд квартири."
      ],
      example: "Зателефонуй орендодавцю й скажи, що з учора не працює бойлер і немає гарячої води. Запитай, коли може прийти майстер, — мені зручно завтра після 16:00.",
      glossary: [
        ["właściciel mieszkania / wynajmujący", "власник квартири, орендодавець"],
        ["umowa najmu", "договір оренди"],
        ["czynsz", "орендна плата, квартплата"],
        ["kaucja", "застава"],
        ["awaria", "поломка, аварія"],
        ["administracja budynku / zarządca", "адміністрація будинку, управитель"],
        ["hydraulik", "сантехнік"]
      ],
      limits: [
        "Усні домовленості телефоном краще потім підтвердити письмово — повідомленням чи поштою.",
        "У разі пожежі, запаху газу чи загрози життю телефонуйте 112 самі."
      ],
      faq: [
        ["Чи можна зателефонувати за оголошенням про квартиру?", "Так. Опишіть, що хочете дізнатися (ціна, застава, коли можна подивитися), і ШІ поставить ці запитання польською."],
        ["Чи збережеться те, про що домовилися?", "Так, розшифровка з перекладом і короткий підсумок дзвінка зберігаються в історії вашого акаунта."],
        ["Що, якщо орендодавець захоче поговорити зі мною особисто?", "ШІ передасть вам його слова з перекладом, а ви вирішите, що відповісти, — через підказки чи своїм текстом."]
      ]
    },
    en: {
      linkText: "Call a landlord or building management",
      short: "Something broken in the flat, the lease, the deposit, a viewing.",
      title: "Call your landlord in Poland in Polish — CallForMe",
      description: "Boiler broken or need to discuss the lease, but your landlord only speaks Polish? The AI calls for you, translates the conversation into English and keeps a record of what was agreed.",
      h1: "Call a landlord or building management in Polish",
      lead: "With a landlord (właściciel mieszkania) or building management you have to agree on repairs, payments and dates — often in Polish. CallForMe calls, explains the situation and shows you the translated answer, and the call summary stays in your history.",
      tasks: [
        "Report a fault (awaria) — boiler, leak, heating — and arrange a repair visit.",
        "Check the rent (czynsz) and utility amounts and due dates.",
        "Discuss the lease (umowa najmu) or its extension.",
        "Arrange the return of the deposit (kaucja) when moving out.",
        "Call about a listing and book a viewing."
      ],
      example: "Call my landlord and say the boiler has not worked since yesterday and there is no hot water. Ask when a repairman can come — tomorrow after 4 pm works for me.",
      glossary: [
        ["właściciel mieszkania / wynajmujący", "owner, landlord"],
        ["umowa najmu", "lease agreement"],
        ["czynsz", "rent, service charge"],
        ["kaucja", "deposit"],
        ["awaria", "fault, breakdown"],
        ["administracja budynku / zarządca", "building management"],
        ["hydraulik", "plumber"]
      ],
      limits: [
        "It is a good idea to confirm verbal agreements in writing afterwards — by message or email.",
        "In case of fire, a gas smell or danger to life, call 112 yourself."
      ],
      faq: [
        ["Can I call about a flat listing?", "Yes. Describe what you want to know (price, deposit, when you can view it) and the AI asks these questions in Polish."],
        ["Will what we agreed be saved?", "Yes, the transcript with translation and a short summary are saved in your account's call history."],
        ["What if the landlord wants to talk to me directly?", "The AI passes on their words with a translation, and you decide what to answer — with a suggested reply or your own text."]
      ]
    }
  },
  utilities: {
    ru: {
      linkText: "Позвонить оператору, интернет-провайдеру или поставщику электричества",
      short: "Не работает интернет, вопрос по счёту, расторжение договора, тариф.",
      title: "Позвонить оператору или интернет-провайдеру в Польше на польском — CallForMe",
      description: "Не работает интернет или пришёл непонятный счёт, а на горячей линии говорят только по-польски? ИИ позвонит за вас, пройдёт голосовое меню, переведёт ответы на русский и сохранит итог.",
      h1: "Позвонить оператору связи, интернет-провайдеру или поставщику электричества на польском",
      lead: "На горячей линии (infolinia) оператора, интернет-провайдера или поставщика электричества сначала нужно пройти голосовое меню, потом дождаться консультанта и объяснить проблему по-польски. CallForMe сделает это за вас и покажет перевод ответов.",
      tasks: [
        "Сообщить, что не работает интернет или связь (awaria), и договориться о визите техника.",
        "Уточнить сумму счёта (faktura) и срок оплаты.",
        "Спросить, как расторгнуть договор (wypowiedzenie umowy) и какой срок предупреждения.",
        "Узнать условия тарифа (abonament) или переноса услуги на новый адрес.",
        "Спросить, как передать показания счётчика (stan licznika)."
      ],
      example: "Позвони интернет-провайдеру и скажи, что со вчерашнего вечера нет интернета. Адрес: (ваш адрес). Спроси, когда может прийти техник, — мне удобно в будни после 17:00.",
      glossary: [
        ["infolinia", "горячая линия"],
        ["awaria", "неисправность, авария"],
        ["faktura / rachunek", "счёт"],
        ["umowa", "договор"],
        ["wypowiedzenie umowy", "расторжение договора"],
        ["abonament", "абонентская плата, тариф"],
        ["stan licznika", "показания счётчика"]
      ],
      limits: [
        "Консультант обычно проверяет, кто звонит: спрашивает номер клиента, адрес или PESEL. Напишите в задаче только то, что готовы сообщить.",
        "Пароли и PIN-коды ассистент вслух не произносит. Если линия просит код, вы получаете ссылку и вводите его сами.",
        "Чтобы расторгнуть договор, часто нужно письменное заявление. По телефону можно узнать, как и куда его подать.",
        "На горячих линиях бывает очередь. Ассистент ждёт на линии не дольше 25 минут, и это время оплачивается как звонок."
      ],
      faq: [
        ["Пройдёт ли ИИ голосовое меню?", "Да. Ассистент слушает меню, выбирает нужный пункт и ждёт консультанта."],
        ["Что если консультант попросит данные, которых нет в задаче?", "ИИ покажет вам вопрос с переводом. Вы отвечаете своим текстом, и ассистент произносит ответ по-польски."],
        ["Можно ли позвонить оператору в Германии или Чехии?", "Да, если на линии говорят на поддерживаемом языке, например на немецком или чешском."]
      ]
    },
    uk: {
      linkText: "Зателефонувати оператору, інтернет-провайдеру чи постачальнику електроенергії",
      short: "Не працює інтернет, питання щодо рахунку, розірвання договору, тариф.",
      title: "Зателефонувати оператору чи інтернет-провайдеру в Польщі польською — CallForMe",
      description: "Не працює інтернет чи прийшов незрозумілий рахунок, а на гарячій лінії говорять лише польською? ШІ зателефонує за вас, пройде голосове меню, перекладе відповіді українською й збереже підсумок.",
      h1: "Зателефонувати оператору зв'язку, інтернет-провайдеру чи постачальнику електроенергії польською",
      lead: "На гарячій лінії (infolinia) оператора, інтернет-провайдера чи постачальника електроенергії спершу треба пройти голосове меню, потім дочекатися консультанта й пояснити проблему польською. CallForMe зробить це за вас і покаже переклад відповідей.",
      tasks: [
        "Повідомити, що не працює інтернет чи зв'язок (awaria), і домовитися про візит техніка.",
        "Уточнити суму рахунку (faktura) і термін оплати.",
        "Запитати, як розірвати договір (wypowiedzenie umowy) і який термін попередження.",
        "Дізнатися умови тарифу (abonament) чи перенесення послуги на нову адресу.",
        "Запитати, як передати показники лічильника (stan licznika)."
      ],
      example: "Зателефонуй інтернет-провайдеру й скажи, що з учорашнього вечора немає інтернету. Адреса: (ваша адреса). Запитай, коли може прийти технік, — мені зручно в будні після 17:00.",
      glossary: [
        ["infolinia", "гаряча лінія"],
        ["awaria", "несправність, аварія"],
        ["faktura / rachunek", "рахунок"],
        ["umowa", "договір"],
        ["wypowiedzenie umowy", "розірвання договору"],
        ["abonament", "абонентська плата, тариф"],
        ["stan licznika", "показники лічильника"]
      ],
      limits: [
        "Консультант зазвичай перевіряє, хто телефонує: питає номер клієнта, адресу чи PESEL. Напишіть у завданні лише те, що готові повідомити.",
        "Паролі та PIN-коди асистент уголос не промовляє. Якщо лінія просить код, ви отримуєте посилання й вводите його самі.",
        "Щоб розірвати договір, часто потрібна письмова заява. Телефоном можна дізнатися, як і куди її подати.",
        "На гарячих лініях буває черга. Асистент чекає на лінії не довше 25 хвилин, і цей час оплачується як дзвінок."
      ],
      faq: [
        ["Чи пройде ШІ голосове меню?", "Так. Асистент слухає меню, обирає потрібний пункт і чекає консультанта."],
        ["Що, якщо консультант попросить дані, яких немає в завданні?", "ШІ покаже вам запитання з перекладом. Ви відповідаєте своїм текстом, і асистент промовляє відповідь польською."],
        ["Чи можна зателефонувати оператору в Німеччині чи Чехії?", "Так, якщо на лінії говорять підтримуваною мовою, наприклад німецькою чи чеською."]
      ]
    },
    en: {
      linkText: "Call a mobile operator, internet provider or electricity supplier",
      short: "Internet down, a question about a bill, ending a contract, a tariff.",
      title: "Call a mobile operator or internet provider in Poland in Polish — CallForMe",
      description: "Internet down or a bill you don't understand, and the hotline only speaks Polish? The AI calls for you, gets through the phone menu, translates the answers into English and saves a summary.",
      h1: "Call a mobile operator, internet provider or electricity supplier in Polish",
      lead: "On the hotline (infolinia) of an operator, internet provider or electricity supplier you first get through a phone menu, then wait for an agent and explain the problem in Polish. CallForMe does that for you and shows you the translated answers.",
      tasks: [
        "Report that the internet or the line is down (awaria) and arrange a technician's visit.",
        "Check the amount of a bill (faktura) and its due date.",
        "Ask how to end the contract (wypowiedzenie umowy) and what the notice period is.",
        "Ask about a tariff (abonament) or moving the service to a new address.",
        "Ask how to send a meter reading (stan licznika)."
      ],
      example: "Call my internet provider and say there has been no internet since yesterday evening. Address: (your address). Ask when a technician can come — weekdays after 5 pm work for me.",
      glossary: [
        ["infolinia", "hotline"],
        ["awaria", "fault, outage"],
        ["faktura / rachunek", "bill, invoice"],
        ["umowa", "contract"],
        ["wypowiedzenie umowy", "ending the contract"],
        ["abonament", "subscription, tariff"],
        ["stan licznika", "meter reading"]
      ],
      limits: [
        "The agent usually checks who is calling: a customer number, an address or a PESEL. Put into the task only what you are ready to share.",
        "The assistant never says passwords or PINs aloud. When the line asks for a code, you get a link and enter it yourself.",
        "Ending a contract often needs a written notice. By phone you can find out how and where to send it.",
        "Hotlines can have queues. The assistant waits on hold for at most 25 minutes, and that time is paid as call time."
      ],
      faq: [
        ["Can the AI get through a phone menu?", "Yes. The assistant listens to the menu, picks the right option and waits for an agent."],
        ["What if the agent asks for details that are not in the task?", "The AI shows you the question with a translation. You answer in your own words and the assistant says it in Polish."],
        ["Can I call an operator in Germany or Czechia?", "Yes, if the line speaks a supported language such as German or Czech."]
      ]
    }
  },
  school: {
    ru: {
      linkText: "Позвонить в школу или детский сад",
      short: "Ребёнок заболел, запись в школу или сад, встреча с учителем.",
      title: "Позвонить в школу или детский сад в Польше на польском — CallForMe",
      description: "Нужно предупредить школу, что ребёнок заболел, или узнать о записи в детский сад, а вы не говорите по-польски? ИИ позвонит в секретариат, переведёт ответ на русский и сохранит итог.",
      h1: "Позвонить в школу или детский сад на польском",
      lead: "В школе и детском саду (przedszkole) на звонки отвечает секретариат, и говорить там приходится по-польски. CallForMe позвонит за вас, передаст вашу просьбу и покажет перевод ответа.",
      tasks: [
        "Предупредить, что ребёнок заболел и не придёт (nieobecność).",
        "Узнать о записи в школу или сад (rekrutacja): какие нужны документы, какие сроки, есть ли места.",
        "Договориться о встрече с классным руководителем (wychowawca).",
        "Спросить о продлёнке (świetlica), обедах (obiady) и кружках.",
        "Уточнить дату родительского собрания (zebranie rodziców)."
      ],
      example: "Позвони в секретариат школы и скажи, что (имя и фамилия ребёнка) из класса 3B заболел и не придёт до пятницы. Звоню от имени мамы, (ваше имя). Спроси, нужно ли потом принести справку.",
      glossary: [
        ["sekretariat", "секретариат, канцелярия"],
        ["przedszkole", "детский сад"],
        ["szkoła podstawowa", "начальная школа (классы 1–8)"],
        ["wychowawca", "классный руководитель"],
        ["nieobecność", "отсутствие, пропуск"],
        ["rekrutacja", "набор, запись"],
        ["świetlica", "продлёнка"]
      ],
      limits: [
        "Школа может не обсуждать ребёнка по телефону с посторонним. Ассистент говорит, что он ИИ и звонит по вашему поручению, а дальше решает школа.",
        "Во многих школах пропуски отмечают через электронный журнал. По телефону можно предупредить секретариат и спросить, что нужно сделать ещё.",
        "Напишите в задаче имя ребёнка и класс, иначе секретариат не поймёт, о ком речь."
      ],
      faq: [
        ["Как школа узнает, от чьего имени звонок?", "Напишите в задаче своё имя и кем вы приходитесь ребёнку. Ассистент скажет, что он ИИ и звонит по вашему поручению."],
        ["Что я получу после звонка?", "Расшифровку с переводом и короткий итог: что ответили и что делать дальше. Они сохраняются в истории звонков."],
        ["Можно ли позвонить в детский сад в Германии?", "Да, если там говорят на поддерживаемом языке, например на немецком."]
      ]
    },
    uk: {
      linkText: "Зателефонувати в школу чи дитячий садок",
      short: "Дитина захворіла, запис до школи чи садка, зустріч з учителем.",
      title: "Зателефонувати в школу чи дитячий садок у Польщі польською — CallForMe",
      description: "Треба попередити школу, що дитина захворіла, чи дізнатися про запис у дитячий садок, а ви не говорите польською? ШІ зателефонує в секретаріат, перекладе відповідь українською й збереже підсумок.",
      h1: "Зателефонувати в школу чи дитячий садок польською",
      lead: "У школі та дитячому садку (przedszkole) на дзвінки відповідає секретаріат, і говорити там доводиться польською. CallForMe зателефонує за вас, передасть ваше прохання й покаже переклад відповіді.",
      tasks: [
        "Попередити, що дитина захворіла й не прийде (nieobecność).",
        "Дізнатися про запис до школи чи садка (rekrutacja): які потрібні документи, які терміни, чи є місця.",
        "Домовитися про зустріч із класним керівником (wychowawca).",
        "Запитати про групу продовженого дня (świetlica), обіди (obiady) та гуртки.",
        "Уточнити дату батьківських зборів (zebranie rodziców)."
      ],
      example: "Зателефонуй у секретаріат школи й скажи, що (ім'я та прізвище дитини) з класу 3B захворів і не прийде до п'ятниці. Телефоную від імені мами, (ваше ім'я). Запитай, чи треба потім принести довідку.",
      glossary: [
        ["sekretariat", "секретаріат, канцелярія"],
        ["przedszkole", "дитячий садок"],
        ["szkoła podstawowa", "початкова школа (класи 1–8)"],
        ["wychowawca", "класний керівник"],
        ["nieobecność", "відсутність, пропуск"],
        ["rekrutacja", "набір, запис"],
        ["świetlica", "група продовженого дня"]
      ],
      limits: [
        "Школа може не обговорювати дитину телефоном зі сторонньою особою. Асистент каже, що він ШІ й телефонує за вашим дорученням, а далі вирішує школа.",
        "У багатьох школах пропуски відмічають через електронний журнал. Телефоном можна попередити секретаріат і запитати, що треба зробити ще.",
        "Напишіть у завданні ім'я дитини та клас, інакше секретаріат не зрозуміє, про кого йдеться."
      ],
      faq: [
        ["Як школа дізнається, від чийого імені дзвінок?", "Напишіть у завданні своє ім'я і ким ви доводитеся дитині. Асистент скаже, що він ШІ й телефонує за вашим дорученням."],
        ["Що я отримаю після дзвінка?", "Розшифровку з перекладом і короткий підсумок: що відповіли і що робити далі. Вони зберігаються в історії дзвінків."],
        ["Чи можна зателефонувати в дитячий садок у Німеччині?", "Так, якщо там говорять підтримуваною мовою, наприклад німецькою."]
      ]
    },
    en: {
      linkText: "Call a school or kindergarten",
      short: "A sick child, enrolment in a school or kindergarten, a meeting with a teacher.",
      title: "Call a school or kindergarten in Poland in Polish — CallForMe",
      description: "Need to tell the school your child is ill, or ask about kindergarten enrolment, but you don't speak Polish? The AI calls the school office, translates the answer into English and saves a summary.",
      h1: "Call a school or kindergarten in Polish",
      lead: "At a school or kindergarten (przedszkole) the office (sekretariat) answers the phone, and you have to speak Polish there. CallForMe calls for you, passes on your request and shows you the translated answer.",
      tasks: [
        "Say that your child is ill and will not come (nieobecność).",
        "Ask about enrolment (rekrutacja): which documents are needed, the dates, whether there are places.",
        "Arrange a meeting with the class teacher (wychowawca).",
        "Ask about the after-school club (świetlica), lunches (obiady) and activities.",
        "Check the date of the parents' meeting (zebranie rodziców)."
      ],
      example: "Call the school office and say that (child's full name) from class 3B is ill and will be away until Friday. I am calling on behalf of the mother, (your name). Ask whether a note is needed afterwards.",
      glossary: [
        ["sekretariat", "school office"],
        ["przedszkole", "kindergarten"],
        ["szkoła podstawowa", "primary school (years 1–8)"],
        ["wychowawca", "class teacher"],
        ["nieobecność", "absence"],
        ["rekrutacja", "enrolment"],
        ["świetlica", "after-school club"]
      ],
      limits: [
        "A school may refuse to discuss a child by phone with a third party. The assistant says that it is an AI calling on your behalf, and the rest is the school's decision.",
        "Many schools record absences in an electronic register. By phone you can warn the office and ask what else is needed.",
        "Put the child's name and class into the task, or the office will not know who you mean."
      ],
      faq: [
        ["How does the school know on whose behalf the call is?", "Put your name and your relation to the child into the task. The assistant says that it is an AI calling on your behalf."],
        ["What do I get after the call?", "A transcript with translation and a short summary: what they answered and what to do next. They are saved in your call history."],
        ["Can I call a kindergarten in Germany?", "Yes, if they speak a supported language such as German."]
      ]
    }
  }
};

export const homeSteps = steps;
export const homeModes = modes;
