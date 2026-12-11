// Country landing pages (/{lang}/{country}/): "call in <country> without speaking
// <language>". Same rule as content.js: only describe what the product does.
// Institutions are named so people recognise them; the pages never promise that
// an office books by phone, the AI asks and translates the answer.

import { ui } from "./content.js";

export const countrySlugs = ["poland", "germany", "austria", "czechia", "spain", "italy"];

const data = {
  poland: {
    langCode: "pl",
    phone: "+48",
    ru: { name: "Польша", in: "в Польше", lang: "польский", adv: "по-польски", gen: "польского" },
    uk: { name: "Польща", in: "у Польщі", lang: "польська", adv: "польською", gen: "польської" },
    en: { name: "Poland", in: "in Poland", lang: "Polish" },
    places: {
      ru: ["Поликлиника (przychodnia): запись к врачу, перенос визита.", "Urząd wojewódzki: статус дела о karta pobytu, назначенный термин.", "ZUS, NFZ, urząd skarbowy: справки, статус заявлений.", "Банк: блокировка карты, вопросы по счёту.", "Курьер и InPost: перенос доставки, где посылка.", "Арендодатель или администрация дома: поломка, договор."],
      uk: ["Поліклініка (przychodnia): запис до лікаря, перенесення візиту.", "Urząd wojewódzki: статус справи про karta pobytu, призначений термін.", "ZUS, NFZ, urząd skarbowy: довідки, статус заяв.", "Банк: блокування картки, питання щодо рахунку.", "Кур'єр та InPost: перенесення доставки, де посилка.", "Орендодавець або адміністрація будинку: поломка, договір."],
      en: ["Clinic (przychodnia): book or move a doctor's appointment.", "Urząd wojewódzki: status of a karta pobytu case, appointment dates.", "ZUS, NFZ, urząd skarbowy: certificates and application status.", "Bank: block a card, questions about an account.", "Couriers and InPost: reschedule a delivery, find a parcel.", "Landlord or building management: repairs, the lease."]
    },
    glossary: [["termin", { ru: "дата и время записи", uk: "дата й час запису", en: "appointment date and time" }], ["wniosek", { ru: "заявление", uk: "заява", en: "application" }], ["karta pobytu", { ru: "вид на жительство", uk: "посвідка на проживання", en: "residence card" }], ["skierowanie", { ru: "направление к врачу", uk: "направлення до лікаря", en: "referral" }], ["przesyłka", { ru: "посылка", uk: "посилка", en: "parcel" }], ["właściciel mieszkania", { ru: "владелец квартиры", uk: "власник квартири", en: "landlord" }]]
  },
  germany: {
    langCode: "de",
    phone: "+49",
    ru: { name: "Германия", in: "в Германии", lang: "немецкий", adv: "по-немецки", gen: "немецкого" },
    uk: { name: "Німеччина", in: "у Німеччині", lang: "німецька", adv: "німецькою", gen: "німецької" },
    en: { name: "Germany", in: "in Germany", lang: "German" },
    places: {
      ru: ["Врач (Arztpraxis, Hausarzt): записаться на Termin, перенести приём.", "Ausländerbehörde: статус ВНЖ, срок рассмотрения, какие документы нужны.", "Bürgeramt: Anmeldung и другие записи.", "Krankenkasse, Jobcenter, Finanzamt: вопросы по письмам и заявлениям.", "Банк, Paketdienst, DHL: карта, счёт, доставка.", "Vermieter или Hausverwaltung: поломка, отопление, договор."],
      uk: ["Лікар (Arztpraxis, Hausarzt): записатися на Termin, перенести прийом.", "Ausländerbehörde: статус посвідки, строк розгляду, які документи потрібні.", "Bürgeramt: Anmeldung та інші записи.", "Krankenkasse, Jobcenter, Finanzamt: питання щодо листів і заяв.", "Банк, Paketdienst, DHL: картка, рахунок, доставка.", "Vermieter або Hausverwaltung: поломка, опалення, договір."],
      en: ["Doctor (Arztpraxis, Hausarzt): book or move a Termin.", "Ausländerbehörde: residence permit status, processing time, required documents.", "Bürgeramt: Anmeldung and other appointments.", "Krankenkasse, Jobcenter, Finanzamt: questions about letters and applications.", "Bank, parcel services, DHL: cards, accounts, deliveries.", "Vermieter or Hausverwaltung: repairs, heating, the lease."]
    },
    glossary: [["Termin", { ru: "запись, назначенное время", uk: "запис, призначений час", en: "appointment" }], ["Aufenthaltstitel", { ru: "вид на жительство", uk: "посвідка на проживання", en: "residence permit" }], ["Anmeldung", { ru: "регистрация по месту жительства", uk: "реєстрація місця проживання", en: "address registration" }], ["Krankenkasse", { ru: "медицинская страховая касса", uk: "медична страхова каса", en: "health insurance fund" }], ["Überweisung", { ru: "направление к врачу (или банковский перевод)", uk: "направлення до лікаря (або банківський переказ)", en: "referral (or bank transfer)" }], ["Hausverwaltung", { ru: "управляющая компания дома", uk: "керуюча компанія будинку", en: "property management" }]]
  },
  austria: {
    langCode: "de",
    phone: "+43",
    ru: { name: "Австрия", in: "в Австрии", lang: "немецкий", adv: "по-немецки", gen: "немецкого" },
    uk: { name: "Австрія", in: "в Австрії", lang: "німецька", adv: "німецькою", gen: "німецької" },
    en: { name: "Austria", in: "in Austria", lang: "German" },
    places: {
      ru: ["Hausarzt, Facharzt, Ambulanz: записаться на Termin, перенести приём.", "Миграционные органы (в Вене — MA 35): статус дела, какие документы нужны.", "Meldeamt: регистрация (Meldezettel).", "ÖGK, AMS, Finanzamt: вопросы по письмам, страховке, пособиям.", "Банк, Post, курьеры: карта, счёт, доставка.", "Vermieter или Hausverwaltung: поломка, отопление, договор."],
      uk: ["Hausarzt, Facharzt, Ambulanz: записатися на Termin, перенести прийом.", "Міграційні органи (у Відні — MA 35): статус справи, які документи потрібні.", "Meldeamt: реєстрація (Meldezettel).", "ÖGK, AMS, Finanzamt: питання щодо листів, страховки, виплат.", "Банк, Post, кур'єри: картка, рахунок, доставка.", "Vermieter або Hausverwaltung: поломка, опалення, договір."],
      en: ["Hausarzt, Facharzt, Ambulanz: book or move a Termin.", "Immigration offices (MA 35 in Vienna): case status, required documents.", "Meldeamt: registration (Meldezettel).", "ÖGK, AMS, Finanzamt: letters, insurance, benefits.", "Bank, Post, couriers: cards, accounts, deliveries.", "Vermieter or Hausverwaltung: repairs, heating, the lease."]
    },
    glossary: [["Termin", { ru: "запись, назначенное время", uk: "запис, призначений час", en: "appointment" }], ["Meldezettel", { ru: "подтверждение регистрации", uk: "підтвердження реєстрації", en: "registration confirmation" }], ["Aufenthaltstitel", { ru: "вид на жительство", uk: "посвідка на проживання", en: "residence permit" }], ["e-card", { ru: "карта медицинского страхования", uk: "картка медичного страхування", en: "health insurance card" }], ["Ordination", { ru: "приём врача, кабинет", uk: "прийом лікаря, кабінет", en: "doctor's office hours" }], ["Hausverwaltung", { ru: "управляющая компания дома", uk: "керуюча компанія будинку", en: "property management" }]]
  },
  czechia: {
    langCode: "cs",
    phone: "+420",
    ru: { name: "Чехия", in: "в Чехии", lang: "чешский", adv: "по-чешски", gen: "чешского" },
    uk: { name: "Чехія", in: "у Чехії", lang: "чеська", adv: "чеською", gen: "чеської" },
    en: { name: "Czechia", in: "in Czechia", lang: "Czech" },
    places: {
      ru: ["Praktický lékař, poliklinika: записаться к врачу, перенести визит.", "Отделы МВД по делам иностранцев (OAMP): статус заявления, запись.", "Úřad práce, pojišťovna, finanční úřad: письма, страховка, пособия.", "Банк: карта, счёт, платежи.", "Zásilkovna, PPL, Česká pošta: где посылка, перенос доставки.", "Pronajímatel или správa domu: поломка, договор аренды."],
      uk: ["Praktický lékař, poliklinika: записатися до лікаря, перенести візит.", "Відділи МВС у справах іноземців (OAMP): статус заяви, запис.", "Úřad práce, pojišťovna, finanční úřad: листи, страховка, допомога.", "Банк: картка, рахунок, платежі.", "Zásilkovna, PPL, Česká pošta: де посилка, перенесення доставки.", "Pronajímatel або správa domu: поломка, договір оренди."],
      en: ["Praktický lékař, poliklinika: book or move a doctor's appointment.", "Ministry of the Interior foreigners' offices (OAMP): application status, appointments.", "Úřad práce, pojišťovna, finanční úřad: letters, insurance, benefits.", "Bank: cards, accounts, payments.", "Zásilkovna, PPL, Česká pošta: find a parcel, reschedule a delivery.", "Pronajímatel or správa domu: repairs, the lease."]
    },
    glossary: [["objednání", { ru: "запись", uk: "запис", en: "booking" }], ["praktický lékař", { ru: "терапевт, семейный врач", uk: "терапевт, сімейний лікар", en: "general practitioner" }], ["žádost", { ru: "заявление", uk: "заява", en: "application" }], ["povolení k pobytu", { ru: "разрешение на проживание", uk: "дозвіл на проживання", en: "residence permit" }], ["pojišťovna", { ru: "страховая компания", uk: "страхова компанія", en: "insurance company" }], ["nájemní smlouva", { ru: "договор аренды", uk: "договір оренди", en: "lease" }]]
  },
  spain: {
    langCode: "es",
    phone: "+34",
    ru: { name: "Испания", in: "в Испании", lang: "испанский", adv: "по-испански", gen: "испанского" },
    uk: { name: "Іспанія", in: "в Іспанії", lang: "іспанська", adv: "іспанською", gen: "іспанської" },
    en: { name: "Spain", in: "in Spain", lang: "Spanish" },
    places: {
      ru: ["Centro de salud: записаться к врачу (cita previa), перенести визит.", "Extranjería, полиция: вопросы по NIE и TIE, статус заявления.", "Ayuntamiento: empadronamiento и справки.", "Seguridad Social, SEPE, Hacienda: письма, пособия, налоги.", "Банк, Correos, курьеры: карта, счёт, доставка.", "Casero или администрация дома: поломка, договор аренды."],
      uk: ["Centro de salud: записатися до лікаря (cita previa), перенести візит.", "Extranjería, поліція: питання щодо NIE і TIE, статус заяви.", "Ayuntamiento: empadronamiento та довідки.", "Seguridad Social, SEPE, Hacienda: листи, допомога, податки.", "Банк, Correos, кур'єри: картка, рахунок, доставка.", "Casero або адміністрація будинку: поломка, договір оренди."],
      en: ["Centro de salud: book or move a doctor's appointment (cita previa).", "Extranjería and police: NIE and TIE questions, application status.", "Ayuntamiento: empadronamiento and certificates.", "Seguridad Social, SEPE, Hacienda: letters, benefits, taxes.", "Bank, Correos, couriers: cards, accounts, deliveries.", "Casero or building administration: repairs, the lease."]
    },
    glossary: [["cita previa", { ru: "предварительная запись", uk: "попередній запис", en: "appointment" }], ["médico de cabecera", { ru: "семейный врач", uk: "сімейний лікар", en: "family doctor" }], ["solicitud", { ru: "заявление", uk: "заява", en: "application" }], ["empadronamiento", { ru: "регистрация по месту жительства", uk: "реєстрація місця проживання", en: "address registration" }], ["tarjeta sanitaria", { ru: "медицинская карта", uk: "медична картка", en: "health card" }], ["contrato de alquiler", { ru: "договор аренды", uk: "договір оренди", en: "lease" }]]
  },
  italy: {
    langCode: "it",
    phone: "+39",
    ru: { name: "Италия", in: "в Италии", lang: "итальянский", adv: "по-итальянски", gen: "итальянского" },
    uk: { name: "Італія", in: "в Італії", lang: "італійська", adv: "італійською", gen: "італійської" },
    en: { name: "Italy", in: "in Italy", lang: "Italian" },
    places: {
      ru: ["Medico di base, ASL, CUP: записаться к врачу, перенести визит.", "Questura: вопросы о permesso di soggiorno, статус.", "Comune (anagrafe): регистрация, справки.", "INPS, Agenzia delle Entrate: письма, пособия, codice fiscale.", "Банк, Poste Italiane, курьеры: карта, счёт, доставка.", "Padrone di casa или amministratore: поломка, договор аренды."],
      uk: ["Medico di base, ASL, CUP: записатися до лікаря, перенести візит.", "Questura: питання щодо permesso di soggiorno, статус.", "Comune (anagrafe): реєстрація, довідки.", "INPS, Agenzia delle Entrate: листи, допомога, codice fiscale.", "Банк, Poste Italiane, кур'єри: картка, рахунок, доставка.", "Padrone di casa або amministratore: поломка, договір оренди."],
      en: ["Medico di base, ASL, CUP: book or move a doctor's appointment.", "Questura: permesso di soggiorno questions and status.", "Comune (anagrafe): registration and certificates.", "INPS, Agenzia delle Entrate: letters, benefits, codice fiscale.", "Bank, Poste Italiane, couriers: cards, accounts, deliveries.", "Padrone di casa or amministratore: repairs, the lease."]
    },
    glossary: [["prenotazione", { ru: "запись", uk: "запис", en: "booking" }], ["medico di base", { ru: "семейный врач", uk: "сімейний лікар", en: "family doctor" }], ["permesso di soggiorno", { ru: "вид на жительство", uk: "посвідка на проживання", en: "residence permit" }], ["impegnativa", { ru: "направление к врачу", uk: "направлення до лікаря", en: "referral" }], ["pratica", { ru: "дело, заявление", uk: "справа, заява", en: "case, application" }], ["contratto d'affitto", { ru: "договор аренды", uk: "договір оренди", en: "lease" }]]
  }
};

function texts(slug, lang) {
  const c = data[slug];
  const n = c[lang];
  const p = c.phone;
  if (lang === "ru") {
    return {
      linkText: `Позвонить ${n.in} без знания языка`,
      short: `ИИ звонит ${n.adv} врачу, в учреждения, банк и курьеру.`,
      title: `Позвонить ${n.in} без ${n.gen} — ИИ звонит за вас | CallForMe`,
      description: `Не говорите ${n.adv}? Напишите задачу по-русски — ИИ позвонит ${n.in} врачу, в учреждение, банк или арендодателю ${n.adv}, переведёт разговор вживую и пришлёт итог.`,
      h1: `Позвонить ${n.in}, не зная ${n.gen}`,
      lead: `CallForMe делает настоящий телефонный звонок на номер ${p}… и говорит ${n.adv} от вашего имени. Вы пишете задачу по-русски, а во время звонка видите расшифровку с переводом и выбираете, что ответить. После звонка остаётся итог.`,
      placesTitle: `Куда звонят ${n.in}`,
      example: `Позвони по номеру ${p}… и узнай, есть ли свободное время на следующей неделе. Говори ${n.adv}. Меня зовут Анна Коваль. Если спросят номер документа — спроси меня.`,
      glossaryNote: `${n.lang[0].toUpperCase() + n.lang.slice(1)} язык: слово — перевод.`,
      limits: [
        "Некоторые учреждения записывают только онлайн или лично. Тогда ИИ узнает, как записаться, и переведёт ответ.",
        "ИИ говорит только то, что вы указали в задаче или написали во время звонка. Документы можно приложить к звонку как справку.",
        "В экстренной ситуации звоните 112 сами."
      ],
      faq: [
        [`На каком языке ИИ будет говорить ${n.in}?`, `${n.lang[0].toUpperCase() + n.lang.slice(1)} язык можно выбрать при создании звонка или оставить автоопределение. Вы при этом пишете и читаете по-русски.`],
        ["Собеседник узнает, что звонит ИИ?", "Да. В начале звонка ассистент на языке собеседника говорит, что он ИИ-ассистент и звонит по вашему поручению."],
        ["Сколько это стоит?", `${ui.ru.freeCall} Дальше оплата поминутно с баланса. Цена минуты видна в приложении перед звонком. Пополнить можно картой, BLIK, Apple Pay или Google Pay через Stripe, а также в GRAM или USDT.`]
      ]
    };
  }
  if (lang === "uk") {
    return {
      linkText: `Зателефонувати ${n.in} без знання мови`,
      short: `ШІ телефонує ${n.adv} лікарю, в установи, банк і кур'єру.`,
      title: `Зателефонувати ${n.in} без ${n.gen} — ШІ телефонує за вас | CallForMe`,
      description: `Не говорите ${n.adv}? Напишіть завдання українською — ШІ зателефонує ${n.in} лікарю, в установу, банк чи орендодавцю ${n.adv}, перекладе розмову наживо й надішле підсумок.`,
      h1: `Зателефонувати ${n.in} без знання мови`,
      lead: `CallForMe здійснює справжній телефонний дзвінок на номер ${p}… і говорить ${n.adv} від вашого імені. Ви пишете завдання українською, а під час дзвінка бачите розшифровку з перекладом і обираєте, що відповісти. Після дзвінка залишається підсумок.`,
      placesTitle: `Куди телефонують ${n.in}`,
      example: `Зателефонуй за номером ${p}… і дізнайся, чи є вільний час наступного тижня. Говори ${n.adv}. Мене звати Анна Коваль. Якщо запитають номер документа — запитай мене.`,
      glossaryNote: `${n.lang[0].toUpperCase() + n.lang.slice(1)} мова: слово — переклад.`,
      limits: [
        "Деякі установи записують лише онлайн або особисто. Тоді ШІ дізнається, як записатися, і перекладе відповідь.",
        "ШІ говорить лише те, що ви вказали в завданні або написали під час дзвінка. Документи можна додати до дзвінка як довідку.",
        "У невідкладній ситуації телефонуйте 112 самі."
      ],
      faq: [
        [`Якою мовою ШІ говоритиме ${n.in}?`, `${n.lang[0].toUpperCase() + n.lang.slice(1)} мову можна обрати під час створення дзвінка або залишити автовизначення. Ви при цьому пишете й читаєте українською.`],
        ["Співрозмовник дізнається, що телефонує ШІ?", "Так. На початку дзвінка асистент мовою співрозмовника каже, що він ШІ-асистент і телефонує за вашим дорученням."],
        ["Скільки це коштує?", `${ui.uk.freeCall} Далі оплата похвилинно з балансу. Ціна хвилини видна в застосунку перед дзвінком. Поповнити можна карткою, BLIK, Apple Pay або Google Pay через Stripe, а також у GRAM чи USDT.`]
      ]
    };
  }
  return {
    linkText: `Make calls ${n.in} without ${n.lang}`,
    short: `The AI calls doctors, offices, banks and couriers in ${n.lang}.`,
    title: `Call ${n.in} without speaking ${n.lang} — AI calls for you | CallForMe`,
    description: `Don't speak ${n.lang}? Type the task in English — the AI calls a doctor, office, bank or landlord ${n.in} in ${n.lang}, translates the call live and sends you a summary.`,
    h1: `Make phone calls ${n.in} without speaking ${n.lang}`,
    lead: `CallForMe places a real phone call to a ${p}… number and speaks ${n.lang} on your behalf. You write the task in English, follow a live transcript with translation during the call and choose what to say. You get a summary afterwards.`,
    placesTitle: `Who people call ${n.in}`,
    example: `Call ${p}… and ask whether they have a free slot next week. Speak ${n.lang}. My name is Anna Koval. If they ask for my document number, ask me.`,
    glossaryNote: `${n.lang}: word — translation.`,
    limits: [
      "Some offices only book online or in person. In that case the AI asks how to book and translates the answer.",
      "The AI only says what you put in the task or type during the call. You can attach documents to the call as reference.",
      "In an emergency, call 112 yourself."
    ],
    faq: [
      [`Which language will the AI speak ${n.in}?`, `Pick ${n.lang} when you create the call or leave it on auto-detect. You keep writing and reading in English.`],
      ["Will they know an AI is calling?", "Yes. At the start of the call the assistant says, in their language, that it is an AI assistant calling on your behalf."],
      ["How much does it cost?", `${ui.en.freeCall} After that, calls are billed per minute from your balance. The price per minute is shown in the app before the call. Top up by card, BLIK, Apple Pay or Google Pay via Stripe, or with GRAM or USDT.`]
    ]
  };
}

export function countryPage(slug, lang) {
  const c = data[slug];
  return {
    ...texts(slug, lang),
    langCode: c.langCode,
    places: c.places[lang],
    glossary: c.glossary.map(([word, meaning]) => [word, meaning[lang]])
  };
}
