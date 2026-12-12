// Guides and the comparison page: longer texts than a use-case page, built from titled sections.
// The same rule as in content.js: only what the product really does. Facts about other services are what their
// public pages said on the day in `checked`; when they are checked again, change the date and the texts together.
//
// A section: { title, text?: [paragraph], steps?: [[title, text]], list?: [item], code?, table?: { head, rows }, link?: [href, text] }.

import { callLanguagesText } from "./content.js";

export const articleSlugs = ["claude-phone-calls", "chatgpt-phone-calls", "compare"];

const mcpUrl = "https://callforme.xyz/mcp";
const docsPath = "/docs/mcp/";
const checked = { ru: "12 декабря 2026", uk: "12 грудня 2026", en: "12 December 2026" };

// What is the same for every assistant.
const shared = {
  ru: {
    askTitle: "Что можно попросить",
    ask: [
      "«Позвони по номеру +48 22 123 45 67 и запиши меня к терапевту на пятницу после 15:00».",
      "«Позвони в сервис и узнай, сколько стоит замена экрана на iPhone 13 и можно ли прийти завтра».",
      "«Позвони хозяину квартиры и скажи, что сломался бойлер. Договорись, когда придёт мастер».",
      "«Что было на последнем звонке? Покажи итог»."
    ],
    costTitle: "Сколько это стоит",
    cost: [
      "Первый звонок бесплатно: до 3 минут, если войти в CallForMe через Google, Facebook или Telegram.",
      "Дальше звонки оплачиваются с баланса CallForMe. Цена указана за минуту и зависит от страны, а считается разговор по секундам. Цену минуты ассистент видит до звонка и в его итоге.",
      "Если никто не ответил или линия занята, звонок бесплатный.",
      "Подписка на самого ассистента оплачивается отдельно, CallForMe к ней отношения не имеет."
    ],
    safetyTitle: "Что важно знать",
    safety: [
      "Звонок настоящий, отменить его после начала нельзя. Ассистент должен сначала уточнить у вас номер и задачу.",
      "В начале каждого звонка голосовой ассистент говорит, что он ИИ и звонит по вашему поручению. Отключить это нельзя.",
      "PIN-коды, пароли и коды из SMS через ассистента не передаются. Если линия просит код, вы получаете ссылку и вводите его сами на callforme.xyz.",
      `Языки звонка: ${callLanguagesText.ru}.`,
      "Звонок длится не дольше 40 минут, на удержании ассистент ждёт не дольше 25 минут. Одновременно идёт не больше трёх звонков.",
      "В экстренной ситуации звоните 112 сами."
    ],
    docs: "Полная инструкция и список инструментов (на английском)",
    accountQ: "Нужен ли аккаунт CallForMe?",
    accountA: "Да. При подключении открывается страница входа CallForMe: войти можно через Google, Facebook, Telegram или по логину и паролю. Бесплатный первый звонок получают те, кто вошёл через Google, Facebook или Telegram.",
    liveQ: "Можно ли следить за звонком, пока он идёт?",
    liveA: "Да. Ассистент показывает новые реплики и передаёт вам вопросы голосового ассистента. Кроме того, у каждого звонка есть страница на callforme.xyz с расшифровкой и переводом.",
    whereQ: "Куда можно звонить?",
    whereA: "На обычные телефонные номера в международном формате, например +48… для Польши или +49… для Германии. Звонки в некоторые страны стоят дороже."
  },
  uk: {
    askTitle: "Що можна попросити",
    ask: [
      "«Зателефонуй за номером +48 22 123 45 67 і запиши мене до терапевта на п'ятницю після 15:00».",
      "«Зателефонуй у сервіс і дізнайся, скільки коштує заміна екрана на iPhone 13 і чи можна прийти завтра».",
      "«Зателефонуй власнику квартири й скажи, що зламався бойлер. Домовся, коли прийде майстер».",
      "«Що було на останньому дзвінку? Покажи підсумок»."
    ],
    costTitle: "Скільки це коштує",
    cost: [
      "Перший дзвінок безкоштовно: до 3 хвилин, якщо увійти в CallForMe через Google, Facebook або Telegram.",
      "Далі дзвінки оплачуються з балансу CallForMe. Ціна вказана за хвилину й залежить від країни, а рахується розмова за секундами. Ціну хвилини асистент бачить до дзвінка та в його підсумку.",
      "Якщо ніхто не відповів або лінія зайнята, дзвінок безкоштовний.",
      "Підписка на самого асистента оплачується окремо, CallForMe до неї не має стосунку."
    ],
    safetyTitle: "Що важливо знати",
    safety: [
      "Дзвінок справжній, скасувати його після початку не можна. Асистент має спершу уточнити у вас номер і завдання.",
      "На початку кожного дзвінка голосовий асистент каже, що він ШІ й телефонує за вашим дорученням. Вимкнути це не можна.",
      "PIN-коди, паролі та коди з SMS через асистента не передаються. Якщо лінія просить код, ви отримуєте посилання й вводите його самі на callforme.xyz.",
      `Мови дзвінка: ${callLanguagesText.uk}.`,
      "Дзвінок триває не довше 40 хвилин, на утриманні асистент чекає не довше 25 хвилин. Одночасно йде не більше трьох дзвінків.",
      "В екстреній ситуації телефонуйте 112 самі."
    ],
    docs: "Повна інструкція та список інструментів (англійською)",
    accountQ: "Чи потрібен акаунт CallForMe?",
    accountA: "Так. Під час підключення відкривається сторінка входу CallForMe: увійти можна через Google, Facebook, Telegram або за логіном і паролем. Безкоштовний перший дзвінок отримують ті, хто увійшов через Google, Facebook або Telegram.",
    liveQ: "Чи можна стежити за дзвінком, поки він триває?",
    liveA: "Так. Асистент показує нові репліки й передає вам запитання голосового асистента. Крім того, кожен дзвінок має сторінку на callforme.xyz із розшифровкою та перекладом.",
    whereQ: "Куди можна телефонувати?",
    whereA: "На звичайні телефонні номери в міжнародному форматі, наприклад +48… для Польщі чи +49… для Німеччини. Дзвінки в деякі країни коштують дорожче."
  },
  en: {
    askTitle: "What you can ask",
    ask: [
      "“Call +48 22 123 45 67 and book a GP appointment for Friday after 15:00.”",
      "“Call the repair shop and ask how much an iPhone 13 screen replacement costs and whether I can come tomorrow.”",
      "“Call my landlord and say the boiler is broken. Agree on when a repairman can come.”",
      "“What happened on my last call? Show me the summary.”"
    ],
    costTitle: "What it costs",
    cost: [
      "Your first call is free: up to 3 minutes when you sign in to CallForMe with Google, Facebook or Telegram.",
      "After that, calls are paid from your CallForMe balance. The price is per minute and depends on the country, and talk time is counted by the second. The assistant sees the price per minute before the call and in its result.",
      "If nobody answers or the line is busy, the call is free.",
      "Your subscription to the assistant itself is paid separately; CallForMe has nothing to do with it."
    ],
    safetyTitle: "Good to know",
    safety: [
      "The call is real and cannot be undone once it starts. The assistant should confirm the number and the goal with you first.",
      "Every call opens with the voice assistant saying that it is an AI calling on your behalf. This cannot be turned off.",
      "PINs, passwords and SMS codes never pass through the assistant. When a line asks for one, you get a link and enter it yourself on callforme.xyz.",
      `Call languages: ${callLanguagesText.en}.`,
      "A call lasts at most 40 minutes, and the assistant waits on hold for at most 25 minutes. At most three calls run at once.",
      "In an emergency, call 112 yourself."
    ],
    docs: "Full instructions and the list of tools",
    accountQ: "Do I need a CallForMe account?",
    accountA: "Yes. Connecting opens the CallForMe sign-in page: you can sign in with Google, Facebook, Telegram or a username and password. The free first call is for people who sign in with Google, Facebook or Telegram.",
    liveQ: "Can I follow the call while it runs?",
    liveA: "Yes. The assistant shows new lines and passes the voice assistant's questions on to you. Each call also has a page on callforme.xyz with the transcript and translation.",
    whereQ: "Where can it call?",
    whereA: "Regular phone numbers in international format, for example +48… for Poland or +49… for Germany. Calls to some countries cost more."
  }
};

function guide(lang, own) {
  const s = shared[lang];
  return {
    ...own,
    sections: [
      ...own.sections,
      { title: s.askTitle, list: s.ask },
      { title: s.costTitle, list: s.cost },
      { title: s.safetyTitle, list: s.safety, link: [docsPath, s.docs] }
    ],
    faq: [...own.faq, [s.accountQ, s.accountA], [s.liveQ, s.liveA], [s.whereQ, s.whereA]]
  };
}

export const articles = {
  "claude-phone-calls": {
    ru: guide("ru", {
      linkText: "Может ли Claude звонить по телефону",
      short: "Сам нет, с коннектором CallForMe да. Подключение за минуту.",
      title: "Может ли Claude звонить по телефону? Да, с коннектором — CallForMe",
      description: "Сам Claude позвонить не может, но с коннектором CallForMe делает настоящий звонок: говорит на языке собеседника и возвращает итог и расшифровку. Как подключить за минуту.",
      h1: "Может ли Claude звонить по телефону?",
      lead: "Сам по себе нет: у Claude нет телефонной линии. Но к Claude можно подключить коннектор (удалённый MCP-сервер), и тогда звонить он сможет. CallForMe как раз такой коннектор: Claude передаёт ему, кому позвонить и чего добиться, голосовой ассистент CallForMe звонит, а Claude получает результат.",
      sections: [
        {
          title: "Как это работает",
          steps: [
            ["Вы пишете Claude задачу", "Например: «Позвони в поликлинику по номеру +48… и запиши меня к врачу на этой неделе». Писать можно на своём языке."],
            ["Claude уточняет и запускает звонок", "Он подтверждает у вас номер и цель, потом передаёт их в CallForMe."],
            ["Голосовой ассистент звонит", "Он говорит на языке собеседника, сразу сообщает, что он ИИ и звонит по вашему поручению, проходит голосовое меню и ждёт на линии."],
            ["Вы отвечаете на вопросы", "Если на том конце спросили то, чего нет в задаче, Claude задаёт вопрос вам и передаёт ваш ответ в звонок."],
            ["Claude показывает итог", "Короткий результат, что делать дальше и расшифровку разговора."]
          ]
        },
        {
          title: "Как подключить CallForMe к Claude",
          steps: [
            ["Откройте настройки", "В Claude (сайт, приложение для компьютера или телефона): Settings → Connectors → Add custom connector."],
            ["Укажите адрес", `Название: CallForMe. URL: ${mcpUrl}`],
            ["Войдите и разрешите доступ", "Нажмите Connect, войдите на callforme.xyz и нажмите Allow."]
          ],
          text: ["Доступны ли свои коннекторы, зависит от вашего тарифа Claude, а на работе ещё и от настроек организации. В Claude Code коннектор добавляется одной командой, после неё выполните /mcp и войдите:"],
          code: `claude mcp add --transport http callforme ${mcpUrl}`
        }
      ],
      faq: [
        ["Claude сам говорит по телефону?", "Нет. Claude передаёт задачу и читает расшифровку. Разговор ведёт голосовой ассистент CallForMe на базе Google Gemini."]
      ]
    }),
    uk: guide("uk", {
      linkText: "Чи може Claude телефонувати",
      short: "Сам ні, з конектором CallForMe так. Підключення за хвилину.",
      title: "Чи може Claude телефонувати? Так, з конектором — CallForMe",
      description: "Сам Claude зателефонувати не може, але з конектором CallForMe робить справжній дзвінок: говорить мовою співрозмовника й повертає підсумок і розшифровку. Як підключити за хвилину.",
      h1: "Чи може Claude телефонувати?",
      lead: "Сам по собі ні: у Claude немає телефонної лінії. Але до Claude можна підключити конектор (віддалений MCP-сервер), і тоді телефонувати він зможе. CallForMe саме такий конектор: Claude передає йому, кому зателефонувати й чого досягти, голосовий асистент CallForMe телефонує, а Claude отримує результат.",
      sections: [
        {
          title: "Як це працює",
          steps: [
            ["Ви пишете Claude завдання", "Наприклад: «Зателефонуй у поліклініку за номером +48… і запиши мене до лікаря цього тижня». Писати можна своєю мовою."],
            ["Claude уточнює й запускає дзвінок", "Він підтверджує у вас номер і мету, потім передає їх у CallForMe."],
            ["Голосовий асистент телефонує", "Він говорить мовою співрозмовника, одразу повідомляє, що він ШІ й телефонує за вашим дорученням, проходить голосове меню й чекає на лінії."],
            ["Ви відповідаєте на запитання", "Якщо на тому кінці запитали те, чого немає в завданні, Claude ставить запитання вам і передає вашу відповідь у дзвінок."],
            ["Claude показує підсумок", "Короткий результат, що робити далі, і розшифровку розмови."]
          ]
        },
        {
          title: "Як підключити CallForMe до Claude",
          steps: [
            ["Відкрийте налаштування", "У Claude (сайт, застосунок для комп'ютера чи телефона): Settings → Connectors → Add custom connector."],
            ["Вкажіть адресу", `Назва: CallForMe. URL: ${mcpUrl}`],
            ["Увійдіть і дозвольте доступ", "Натисніть Connect, увійдіть на callforme.xyz і натисніть Allow."]
          ],
          text: ["Чи доступні власні конектори, залежить від вашого тарифу Claude, а на роботі ще й від налаштувань організації. У Claude Code конектор додається однією командою, після неї виконайте /mcp і увійдіть:"],
          code: `claude mcp add --transport http callforme ${mcpUrl}`
        }
      ],
      faq: [
        ["Claude сам говорить телефоном?", "Ні. Claude передає завдання й читає розшифровку. Розмову веде голосовий асистент CallForMe на базі Google Gemini."]
      ]
    }),
    en: guide("en", {
      linkText: "Can Claude make phone calls?",
      short: "Not by itself; with the CallForMe connector it can. Setup takes a minute.",
      title: "Can Claude make phone calls? Yes, with a connector — CallForMe",
      description: "Claude cannot dial a phone by itself, but with the CallForMe connector it places a real call, talks in the other person's language and brings back a summary and transcript. Setup takes a minute.",
      h1: "Can Claude make phone calls?",
      lead: "Not by itself: Claude has no phone line. But you can add a connector (a remote MCP server) to Claude, and then it can. CallForMe is such a connector: Claude tells it who to call and what to achieve, CallForMe's voice assistant makes the call, and Claude gets the result.",
      sections: [
        {
          title: "How it works",
          steps: [
            ["You give Claude a task", "For example: “Call the clinic at +48… and book me a doctor's appointment this week.” You can write in your own language."],
            ["Claude checks and starts the call", "It confirms the number and the goal with you, then passes them to CallForMe."],
            ["The voice assistant makes the call", "It speaks the other person's language, says straight away that it is an AI calling on your behalf, gets through phone menus and waits on hold."],
            ["You answer questions", "If the other side asks something that is not in the task, Claude asks you and passes your answer into the call."],
            ["Claude shows the result", "A short outcome, what to do next and the transcript of the conversation."]
          ]
        },
        {
          title: "How to connect CallForMe to Claude",
          steps: [
            ["Open the settings", "In Claude (web, desktop or mobile): Settings → Connectors → Add custom connector."],
            ["Enter the address", `Name: CallForMe. URL: ${mcpUrl}`],
            ["Sign in and allow access", "Press Connect, sign in on callforme.xyz and press Allow."]
          ],
          text: ["Whether custom connectors are available depends on your Claude plan and, at work, on your organisation's settings. In Claude Code the connector is one command; after it, run /mcp and sign in:"],
          code: `claude mcp add --transport http callforme ${mcpUrl}`
        }
      ],
      faq: [
        ["Does Claude itself talk on the phone?", "No. Claude passes the task on and reads the transcript. The conversation is held by CallForMe's voice assistant, which is built on Google Gemini."]
      ]
    })
  },

  "chatgpt-phone-calls": {
    ru: guide("ru", {
      linkText: "Может ли ChatGPT звонить по телефону",
      short: "Сам на номер не позвонит. С коннектором CallForMe позвонит и расскажет итог.",
      title: "Может ли ChatGPT позвонить по телефону за вас? — CallForMe",
      description: "ChatGPT умеет разговаривать голосом в приложении, но набрать телефонный номер сам не может. С коннектором CallForMe он делает настоящий звонок и возвращает итог и расшифровку.",
      h1: "Может ли ChatGPT позвонить по телефону?",
      lead: "Голосовой режим ChatGPT — это разговор с вами в приложении. Набрать номер поликлиники или банка ChatGPT сам не может. Для этого к нему подключают коннектор (удалённый MCP-сервер). CallForMe такой коннектор: ChatGPT передаёт ему номер и задачу, голосовой ассистент CallForMe звонит, а ChatGPT показывает вам результат.",
      sections: [
        {
          title: "Как это работает",
          steps: [
            ["Вы пишете ChatGPT задачу", "Например: «Позвони в банк по номеру +48… и спроси, какие документы нужны иностранцу для открытия счёта». Писать можно на своём языке."],
            ["ChatGPT уточняет и запускает звонок", "Он подтверждает у вас номер и цель, потом передаёт их в CallForMe."],
            ["Голосовой ассистент звонит", "Он говорит на языке собеседника, сразу сообщает, что он ИИ и звонит по вашему поручению, проходит голосовое меню и ждёт на линии."],
            ["Вы отвечаете на вопросы", "Если на том конце спросили то, чего нет в задаче, ChatGPT задаёт вопрос вам и передаёт ваш ответ в звонок."],
            ["ChatGPT показывает итог", "Короткий результат, что делать дальше и расшифровку разговора."]
          ]
        },
        {
          title: "Как подключить CallForMe к ChatGPT",
          steps: [
            ["Включите режим разработчика", "В ChatGPT: Settings → Apps → Advanced → включите developer mode."],
            ["Создайте подключение", `Нажмите Create и укажите URL: ${mcpUrl}. Способ входа: OAuth.`],
            ["Войдите и разрешите доступ", "Откроется страница входа callforme.xyz. Войдите и нажмите Allow."]
          ],
          text: ["Есть ли режим разработчика, зависит от вашего тарифа ChatGPT, а на работе ещё и от настроек организации."]
        }
      ],
      faq: [
        ["Чем это отличается от голосового режима ChatGPT?", "В голосовом режиме ChatGPT разговаривает с вами. С коннектором CallForMe звонок идёт на обычный телефонный номер другому человеку или в организацию, а вы читаете расшифровку."]
      ]
    }),
    uk: guide("uk", {
      linkText: "Чи може ChatGPT телефонувати",
      short: "Сам на номер не зателефонує. З конектором CallForMe зателефонує й розповість підсумок.",
      title: "Чи може ChatGPT зателефонувати за вас? — CallForMe",
      description: "ChatGPT уміє розмовляти голосом у застосунку, але набрати телефонний номер сам не може. З конектором CallForMe він робить справжній дзвінок і повертає підсумок і розшифровку.",
      h1: "Чи може ChatGPT зателефонувати?",
      lead: "Голосовий режим ChatGPT — це розмова з вами в застосунку. Набрати номер поліклініки чи банку ChatGPT сам не може. Для цього до нього підключають конектор (віддалений MCP-сервер). CallForMe такий конектор: ChatGPT передає йому номер і завдання, голосовий асистент CallForMe телефонує, а ChatGPT показує вам результат.",
      sections: [
        {
          title: "Як це працює",
          steps: [
            ["Ви пишете ChatGPT завдання", "Наприклад: «Зателефонуй у банк за номером +48… і запитай, які документи потрібні іноземцю для відкриття рахунку». Писати можна своєю мовою."],
            ["ChatGPT уточнює й запускає дзвінок", "Він підтверджує у вас номер і мету, потім передає їх у CallForMe."],
            ["Голосовий асистент телефонує", "Він говорить мовою співрозмовника, одразу повідомляє, що він ШІ й телефонує за вашим дорученням, проходить голосове меню й чекає на лінії."],
            ["Ви відповідаєте на запитання", "Якщо на тому кінці запитали те, чого немає в завданні, ChatGPT ставить запитання вам і передає вашу відповідь у дзвінок."],
            ["ChatGPT показує підсумок", "Короткий результат, що робити далі, і розшифровку розмови."]
          ]
        },
        {
          title: "Як підключити CallForMe до ChatGPT",
          steps: [
            ["Увімкніть режим розробника", "У ChatGPT: Settings → Apps → Advanced → увімкніть developer mode."],
            ["Створіть підключення", `Натисніть Create і вкажіть URL: ${mcpUrl}. Спосіб входу: OAuth.`],
            ["Увійдіть і дозвольте доступ", "Відкриється сторінка входу callforme.xyz. Увійдіть і натисніть Allow."]
          ],
          text: ["Чи є режим розробника, залежить від вашого тарифу ChatGPT, а на роботі ще й від налаштувань організації."]
        }
      ],
      faq: [
        ["Чим це відрізняється від голосового режиму ChatGPT?", "У голосовому режимі ChatGPT розмовляє з вами. З конектором CallForMe дзвінок іде на звичайний телефонний номер іншій людині чи в організацію, а ви читаєте розшифровку."]
      ]
    }),
    en: guide("en", {
      linkText: "Can ChatGPT make phone calls?",
      short: "It cannot dial a number by itself. With the CallForMe connector it calls and reports back.",
      title: "Can ChatGPT make a phone call for you? — CallForMe",
      description: "ChatGPT can talk to you by voice in its app, but it cannot dial a phone number by itself. With the CallForMe connector it places a real call and brings back a summary and transcript.",
      h1: "Can ChatGPT make phone calls?",
      lead: "ChatGPT's voice mode is a conversation with you inside the app. It cannot dial a clinic or a bank by itself. For that you add a connector (a remote MCP server). CallForMe is such a connector: ChatGPT passes it the number and the task, CallForMe's voice assistant makes the call, and ChatGPT shows you the result.",
      sections: [
        {
          title: "How it works",
          steps: [
            ["You give ChatGPT a task", "For example: “Call the bank at +48… and ask which documents a foreigner needs to open an account.” You can write in your own language."],
            ["ChatGPT checks and starts the call", "It confirms the number and the goal with you, then passes them to CallForMe."],
            ["The voice assistant makes the call", "It speaks the other person's language, says straight away that it is an AI calling on your behalf, gets through phone menus and waits on hold."],
            ["You answer questions", "If the other side asks something that is not in the task, ChatGPT asks you and passes your answer into the call."],
            ["ChatGPT shows the result", "A short outcome, what to do next and the transcript of the conversation."]
          ]
        },
        {
          title: "How to connect CallForMe to ChatGPT",
          steps: [
            ["Turn on developer mode", "In ChatGPT: Settings → Apps → Advanced → turn on developer mode."],
            ["Create the connection", `Press Create and enter the URL: ${mcpUrl}. Authentication: OAuth.`],
            ["Sign in and allow access", "The callforme.xyz sign-in page opens. Sign in and press Allow."]
          ],
          text: ["Whether developer mode is available depends on your ChatGPT plan and, at work, on your organisation's settings."]
        }
      ],
      faq: [
        ["How is this different from ChatGPT's voice mode?", "In voice mode ChatGPT talks to you. With the CallForMe connector the call goes to a regular phone number, to another person or an organisation, and you read the transcript."]
      ]
    })
  },

  compare: {
    ru: {
      linkText: "CallForMe и похожие сервисы: сравнение",
      short: "Чем мы отличаемся от callforme.tel и call4me и в чём они сильнее.",
      title: "CallForMe, callforme.tel и call4me: честное сравнение (декабрь 2026)",
      description: "Несколько сервисов умеют звонить за вас с помощью ИИ. Сравниваем, куда они звонят, на каких языках говорят и как берут деньги. Включая то, в чём другие сильнее нас.",
      h1: "CallForMe и похожие сервисы: чем они отличаются",
      lead: `Сервисов, где ИИ звонит за вас, уже несколько, и названия у них похожи. Ниже то, что написано на их открытых страницах на ${checked.ru}. Условия меняются, поэтому перед оплатой проверьте их сайты.`,
      sections: [
        {
          title: "Коротко",
          list: [
            "CallForMe (callforme.xyz, это мы): для тех, кто живёт в Европе и звонит на чужом языке. Есть сайт с живым переводом разговора и бот в Telegram.",
            "callforme.tel: для звонков в компании США и Канады из ИИ-ассистента. Своего приложения нет.",
            "call4me (call4.me): для звонков из ИИ-ассистента по более низкой цене за минуту."
          ]
        },
        {
          title: "Сравнение по пунктам",
          table: {
            head: ["", "CallForMe", "callforme.tel", "call4me"],
            rows: [
              ["Куда звонит", "Номера в международном формате. Звонки в некоторые страны дороже", "США и Канада", "США, Канада, ЕС, Великобритания и ещё несколько стран"],
              ["Языки звонка", `Девять: ${callLanguagesText.ru}`, "Сначала английский, может перейти на испанский. Другие языки нужно указать заранее", "На главной странице не указаны"],
              ["Как пользоваться", "Сайт, бот в Telegram, коннектор для Claude, ChatGPT и других ассистентов", "Коннектор и API для ИИ-ассистентов", "Коннектор для ИИ-ассистентов, плагин ChatGPT"],
              ["Перевод разговора на ваш язык", "Да, во время звонка, с возможностью ответить своим текстом", "Не заявлен", "Не заявлен"],
              ["Цена", "От 0,35 кредита за минуту (1 кредит ≈ 1 USD), считается по секундам", "1 USD за отвеченный звонок с первыми 2 минутами, дальше 0,40 USD за минуту", "0,25 USD за минуту, ожидание на линии за полцены. Некоторые страны дороже"],
              ["Если не ответили", "Бесплатно", "Бесплатно", "Бесплатно"],
              ["Попробовать бесплатно", "Первый звонок на настоящий номер, до 3 минут (вход через Google, Facebook или Telegram)", "Демо-звонки в вымышленные компании, без аккаунта", "Не заявлено"]
            ]
          }
        },
        {
          title: "В чём другие сильнее",
          list: [
            "callforme.tel: попробовать можно совсем без аккаунта, а платить нужно только перед первым звонком в настоящую компанию. У нас сначала нужно войти.",
            "callforme.tel: у коннектора есть поиск номера компании и обзвон многих мест одной командой. У нас поиск мест с обзвоном есть только на сайте.",
            "call4me: цена минуты ниже нашей, а ожидание на линии стоит половину.",
            "callforme.tel: готовых инструкций по подключению к разным ИИ-ассистентам больше, чем у нас."
          ]
        },
        {
          title: "В чём сильнее CallForMe",
          list: [
            "Звонки в Польшу, Германию, Чехию и другие страны на местном языке. Задачу вы пишете на русском, украинском или английском.",
            "Вы читаете разговор с переводом, пока он идёт, и можете ответить своим текстом. Для этого не нужен ИИ-ассистент: хватит сайта или Telegram.",
            "Первый бесплатный звонок идёт на настоящий номер, а не в демо-компанию.",
            "Короткий звонок стоит меньше, чем у callforme.tel: две минуты разговора с номером в США стоят 0,70 кредита, а там 1 USD."
          ]
        },
        {
          title: "Как выбрать",
          list: [
            "Вам нужно позвонить в Европе на языке, которым вы не владеете: CallForMe.",
            "Вы в США, работаете через ИИ-ассистента и хотите обзвонить десятки компаний: посмотрите callforme.tel.",
            "У вас длинные звонки с ожиданием на линии и важна цена минуты: посмотрите call4me."
          ]
        }
      ],
      faq: [
        ["CallForMe и callforme.tel — это один сервис?", "Нет. Это разные компании с похожими названиями. Наш адрес callforme.xyz."],
        ["Откуда эти данные?", `С открытых страниц этих сервисов, проверено ${checked.ru}. Если вы заметили неточность, напишите на hello@callforme.xyz, и мы исправим.`],
        ["Почему в таблице нет других сервисов?", "Мы сравниваем только с теми, чьи условия смогли проверить сами по их сайтам."]
      ]
    },
    uk: {
      linkText: "CallForMe і схожі сервіси: порівняння",
      short: "Чим ми відрізняємося від callforme.tel і call4me і в чому вони сильніші.",
      title: "CallForMe, callforme.tel і call4me: чесне порівняння (грудень 2026)",
      description: "Кілька сервісів уміють телефонувати за вас за допомогою ШІ. Порівнюємо, куди вони телефонують, якими мовами говорять і як беруть гроші. Зокрема те, у чому інші сильніші за нас.",
      h1: "CallForMe і схожі сервіси: чим вони відрізняються",
      lead: `Сервісів, де ШІ телефонує за вас, уже кілька, і назви в них схожі. Нижче те, що написано на їхніх відкритих сторінках на ${checked.uk}. Умови змінюються, тому перед оплатою перевірте їхні сайти.`,
      sections: [
        {
          title: "Коротко",
          list: [
            "CallForMe (callforme.xyz, це ми): для тих, хто живе в Європі й телефонує чужою мовою. Є сайт із живим перекладом розмови та бот у Telegram.",
            "callforme.tel: для дзвінків у компанії США та Канади з ШІ-асистента. Власного застосунку немає.",
            "call4me (call4.me): для дзвінків із ШІ-асистента за нижчою ціною за хвилину."
          ]
        },
        {
          title: "Порівняння за пунктами",
          table: {
            head: ["", "CallForMe", "callforme.tel", "call4me"],
            rows: [
              ["Куди телефонує", "Номери в міжнародному форматі. Дзвінки в деякі країни дорожчі", "США та Канада", "США, Канада, ЄС, Велика Британія та ще кілька країн"],
              ["Мови дзвінка", `Дев'ять: ${callLanguagesText.uk}`, "Спершу англійська, може перейти на іспанську. Інші мови треба вказати заздалегідь", "На головній сторінці не вказані"],
              ["Як користуватися", "Сайт, бот у Telegram, конектор для Claude, ChatGPT та інших асистентів", "Конектор і API для ШІ-асистентів", "Конектор для ШІ-асистентів, плагін ChatGPT"],
              ["Переклад розмови вашою мовою", "Так, під час дзвінка, з можливістю відповісти своїм текстом", "Не заявлений", "Не заявлений"],
              ["Ціна", "Від 0,35 кредиту за хвилину (1 кредит ≈ 1 USD), рахується за секундами", "1 USD за дзвінок, на який відповіли, з першими 2 хвилинами, далі 0,40 USD за хвилину", "0,25 USD за хвилину, очікування на лінії за пів ціни. Деякі країни дорожчі"],
              ["Якщо не відповіли", "Безкоштовно", "Безкоштовно", "Безкоштовно"],
              ["Спробувати безкоштовно", "Перший дзвінок на справжній номер, до 3 хвилин (вхід через Google, Facebook або Telegram)", "Демо-дзвінки у вигадані компанії, без акаунта", "Не заявлено"]
            ]
          }
        },
        {
          title: "У чому інші сильніші",
          list: [
            "callforme.tel: спробувати можна зовсім без акаунта, а платити треба лише перед першим дзвінком у справжню компанію. У нас спершу треба увійти.",
            "callforme.tel: конектор має пошук номера компанії та обдзвін багатьох місць однією командою. У нас пошук місць з обдзвоном є лише на сайті.",
            "call4me: ціна хвилини нижча за нашу, а очікування на лінії коштує половину.",
            "callforme.tel: готових інструкцій з підключення до різних ШІ-асистентів більше, ніж у нас."
          ]
        },
        {
          title: "У чому сильніший CallForMe",
          list: [
            "Дзвінки в Польщу, Німеччину, Чехію та інші країни місцевою мовою. Завдання ви пишете українською, російською чи англійською.",
            "Ви читаєте розмову з перекладом, поки вона триває, і можете відповісти своїм текстом. Для цього не потрібен ШІ-асистент: вистачить сайту чи Telegram.",
            "Перший безкоштовний дзвінок іде на справжній номер, а не в демо-компанію.",
            "Короткий дзвінок коштує менше, ніж у callforme.tel: дві хвилини розмови з номером у США коштують 0,70 кредиту, а там 1 USD."
          ]
        },
        {
          title: "Як обрати",
          list: [
            "Вам треба зателефонувати в Європі мовою, якою ви не володієте: CallForMe.",
            "Ви в США, працюєте через ШІ-асистента й хочете обдзвонити десятки компаній: подивіться callforme.tel.",
            "У вас довгі дзвінки з очікуванням на лінії й важлива ціна хвилини: подивіться call4me."
          ]
        }
      ],
      faq: [
        ["CallForMe і callforme.tel — це один сервіс?", "Ні. Це різні компанії зі схожими назвами. Наша адреса callforme.xyz."],
        ["Звідки ці дані?", `З відкритих сторінок цих сервісів, перевірено ${checked.uk}. Якщо ви помітили неточність, напишіть на hello@callforme.xyz, і ми виправимо.`],
        ["Чому в таблиці немає інших сервісів?", "Ми порівнюємо лише з тими, чиї умови змогли перевірити самі на їхніх сайтах."]
      ]
    },
    en: {
      linkText: "CallForMe and similar services compared",
      short: "How we differ from callforme.tel and call4me, and where they are stronger.",
      title: "CallForMe vs callforme.tel vs call4me: an honest comparison (December 2026)",
      description: "Several services let an AI make a phone call for you. We compare where they call, which languages they speak and how they charge, including where the others are stronger than us.",
      h1: "CallForMe and similar services: how they differ",
      lead: `There are now several services where an AI makes a phone call for you, and their names are alike. Below is what their public pages said on ${checked.en}. Terms change, so check their sites before you pay.`,
      sections: [
        {
          title: "In short",
          list: [
            "CallForMe (callforme.xyz, that is us): for people who live in Europe and have to call in a language they do not speak. It has a web app with a live translation of the conversation and a Telegram bot.",
            "callforme.tel: for calling US and Canadian businesses from an AI assistant. It has no app of its own.",
            "call4me (call4.me): for calling from an AI assistant at a lower price per minute."
          ]
        },
        {
          title: "Point by point",
          table: {
            head: ["", "CallForMe", "callforme.tel", "call4me"],
            rows: [
              ["Where it calls", "Numbers in international format. Calls to some countries cost more", "The US and Canada", "The US, Canada, the EU, the UK and a few more countries"],
              ["Call languages", `Nine: ${callLanguagesText.en}`, "English first, can switch to Spanish. Other languages have to be asked for in advance", "Not stated on the home page"],
              ["How you use it", "Web app, Telegram bot, connector for Claude, ChatGPT and other assistants", "Connector and API for AI assistants", "Connector for AI assistants, ChatGPT plugin"],
              ["Translation of the call into your language", "Yes, during the call, and you can reply in your own words", "Not stated", "Not stated"],
              ["Price", "From 0.35 credits per minute (1 credit ≈ 1 USD), counted by the second", "1 USD per answered call with the first 2 minutes, then 0.40 USD per minute", "0.25 USD per minute, time on hold at half price. Some countries cost more"],
              ["If nobody answers", "Free", "Free", "Free"],
              ["Free to try", "The first call to a real number, up to 3 minutes (sign in with Google, Facebook or Telegram)", "Demo calls to fictional businesses, no account needed", "Not stated"]
            ]
          }
        },
        {
          title: "Where the others are stronger",
          list: [
            "callforme.tel: you can try it with no account at all, and you pay only before the first call to a real business. With us you sign in first.",
            "callforme.tel: its connector can look up a business's number and call many places with one command. With us, finding places and calling them all is only in the web app.",
            "call4me: its price per minute is lower than ours, and time on hold costs half.",
            "callforme.tel: it has ready setup instructions for more AI assistants than we do."
          ]
        },
        {
          title: "Where CallForMe is stronger",
          list: [
            "Calls to Poland, Germany, Czechia and other countries in the local language. You write the task in English, Russian or Ukrainian.",
            "You read the conversation with a translation while it runs and can reply in your own words. No AI assistant is needed for that: the web app or Telegram is enough.",
            "The free first call goes to a real number, not to a demo business.",
            "A short call costs less than at callforme.tel: two minutes of talk to a US number cost 0.70 credits with us and 1 USD there."
          ]
        },
        {
          title: "How to choose",
          list: [
            "You need to call somewhere in Europe in a language you do not speak: CallForMe.",
            "You are in the US, work through an AI assistant and want to call dozens of businesses: look at callforme.tel.",
            "Your calls are long, with time on hold, and the price per minute matters most: look at call4me."
          ]
        }
      ],
      faq: [
        ["Are CallForMe and callforme.tel the same service?", "No. They are different companies with similar names. Our address is callforme.xyz."],
        ["Where does this information come from?", `From these services' public pages, checked on ${checked.en}. If you spot a mistake, write to hello@callforme.xyz and we will fix it.`],
        ["Why are other services not in the table?", "We compare only with services whose terms we could check ourselves on their sites."]
      ]
    }
  }
};
