// English-only pages for people in the United Kingdom, Canada, Australia and Ireland (one short hub per country
// and pages for local calls people would rather hand off), and one page each for the Netherlands, Sweden, Denmark
// and Norway, where the AI speaks the local language on the call. Like us.js they have no Russian or Ukrainian
// versions, so they are rendered, linked and listed only in English (render.js, llms.js).
// Only describe what the product does: the price is CallPricing.CreditsPerMinuteUsd (0.35 for these countries),
// hold and call limits are AppOptions.MaxHoldMinutes / MaxCallMinutes (25 / 40), menus are press_digits, codes are
// request_secret_code and questions for the user are ask_user (GeminiLive/GeminiCallPrompt.cs), voicemail is
// CallLimits.Voicemail, the call languages are CallLanguages.Supported. The app shows money in the visitor's
// currency from the time zone (utils/money.js): pounds, euros, kronor, kroner, Canadian and Australian dollars.
// Card payments in GBP, EUR, SEK, DKK and NOK are promised here; CAD and AUD only as the shown price.
// Change the text here when those change.
// The phone numbers are from the regulators' ranges for drama: Ofcom (020 7946 0xxx, 0117 496 0xxx,
// 0161 496 0xxx, 07700 900xxx), North America (555-01xx), ACMA (02 5550 xxxx, 0491 570 xxx), ComReg (020 91x xxxx),
// PTS in Sweden (08-465 004 xx, 070-174 06 xx). The Netherlands, Denmark and Norway have no such range, so their
// numbers are shown with x in place of the digits.

export const marketsLang = "en";

export const marketsUi = {
  sectionTitle: "Calls in the UK, Canada, Australia and Ireland",
  sectionLead: "CallForMe calls numbers in the UK, Canada, Australia and Ireland in English, for the calls you would rather not make yourself: the GP, the council, a phone or energy provider, a government line, a tradie. A minute costs from 0.35 credits (about US$0.35).",
  otherCountriesTitle: "Other countries"
};

// Texts every page of a country shares; `example` is a sample number in the local format.
function countryUi({ example, price, ctaPrefix, otherTitle }) {
  return {
    otherTitle,
    typeTitle: "What you type",
    onCallTitle: "What the AI says on the call",
    onCallNote: "An example. On a real call the assistant follows what the other side says and sticks to your goal.",
    resultTitle: "What you get back",
    howTitle: "How it works",
    steps: [
      ["Write the task", `Enter the number with the country code, for example ${example}, and write what you need: book, cancel, chase, ask a price. Add the details the other side will ask for, such as a name, an account number or a date of birth, but only the ones you are happy to share.`],
      ["The AI places the call", "CallForMe dials a real phone number. The assistant says up front that it is an AI assistant calling for you. It presses the menu options that fit your goal, waits in the queue and talks to the person who picks up."],
      ["Follow along or let it run", "You see a live transcript. Pick a suggested reply, type your own, or switch on autopilot and let the AI answer by itself. If the other side asks something the task does not cover, the question shows up on your screen. After the call you get a short summary."]
    ],
    assistants: ["You can also start the call from Claude or ChatGPT with the CallForMe connector.", "/docs/mcp/", "How to connect it"],
    priceTitle: "What it costs",
    price,
    ctaTitle: "Hand off your next phone call",
    ctaText: `Open the app, tap “New call”, enter the number with ${ctaPrefix} and write what you need in plain English.`
  };
}

const ukUi = countryUi({
  example: "+44 20 7946 0123",
  otherTitle: "More calls in the UK",
  ctaPrefix: "+44",
  price: "A call to a UK landline costs 0.35 credits per minute, counted by the second (a credit is about US$1), so a 10-minute call costs 3.50 credits. Many UK mobile numbers cost 0.80 credits per minute, because UK mobile networks charge far more for calls coming from abroad, and service numbers such as 0870 cost more too. The app shows the price for the number before you call. In the UK the app shows prices in pounds, and you can pay in pounds by card, Apple Pay or Google Pay. A call nobody answers, or to an engaged line, is free. Time in a queue counts as call time."
});

const canadaUi = countryUi({
  example: "+1 416 555 0143",
  otherTitle: "More calls in Canada",
  ctaPrefix: "+1",
  price: "Most Canadian numbers cost 0.35 credits per minute, counted by the second. A few mobile networks and special numbers cost more; the app shows the price for the number before you call. A credit is about US$1, so a 10-minute call costs about US$3.50; in Canada the app shows prices in Canadian dollars. A call nobody answers, or to a busy line, is free. Time on hold counts as call time. Pay by card, Apple Pay or Google Pay."
});

const australiaUi = countryUi({
  example: "+61 2 5550 1234",
  otherTitle: "More calls in Australia",
  ctaPrefix: "+61",
  price: "Most Australian landline and mobile numbers cost 0.35 credits per minute, counted by the second. A few mobile networks and special numbers cost more; the app shows the price for the number before you call. A credit is about US$1, so a 10-minute call costs about US$3.50; in Australia the app shows prices in Australian dollars. A call nobody answers, or to a busy line, is free. Time on hold counts as call time. Pay by card, Apple Pay or Google Pay."
});

const irelandUi = countryUi({
  example: "+353 20 910 1234",
  otherTitle: "More calls in Ireland",
  ctaPrefix: "+353",
  price: "Most Irish landline and mobile numbers cost 0.35 credits per minute, counted by the second (a credit is about US$1), so a 10-minute call costs 3.50 credits. A few mobile networks and special numbers cost more; the app shows the price for the number before you call. In Ireland the app shows prices in euros, and you can pay in euros by card, Apple Pay or Google Pay. A call nobody answers, or to a busy line, is free. Time on hold counts as call time."
});

const summaryNote = "A short summary and the full transcript are saved in your call history. For this call the summary would read like this:";

export const markets = {
  uk: {
    ui: ukUi,
    hub: {
      slug: "ai-phone-calls-uk",
      linkText: "AI phone calls in the UK",
      short: "The GP at 8am, the council, broadband and energy providers, letting agents: calls to +44 numbers.",
      title: "AI phone calls in the UK: an assistant makes the call for you — CallForMe",
      description: "CallForMe places real calls to UK numbers for you: the GP surgery at 8am, the council, your broadband or energy provider, a letting agent. It gets through the menu, waits in the queue and sends you a summary.",
      h1: "AI phone calls in the UK",
      lead: "CallForMe is an AI assistant that phones UK numbers for you. You write what you need; it dials, says it is an AI calling on your behalf, gets through the menu, waits in the queue and talks to the person who answers. You get the transcript and a short summary.",
      callsTitle: "Calls people hand off in the UK",
      calls: [
        "The GP surgery when the lines open, for a same-day or routine appointment.",
        "The council: council tax, a missed bin collection, a parking permit.",
        "Broadband, mobile and energy providers: leaving a contract, exit fees, price rises, a final meter reading.",
        "Letting agents and landlords: repairs, the deposit, renewing the tenancy.",
        "Dentists, vets, garages, restaurants and shops: bookings, prices and opening hours."
      ],
      pagesTitle: "UK calls, step by step",
      numbersTitle: "Dialling UK numbers",
      numbers: [
        "Enter the number with +44 and drop the 0 at the start: 020 7946 0123 becomes +44 20 7946 0123, and the mobile 07700 900123 becomes +44 7700 900123.",
        "You can write the task in English, or in another language such as Polish, Russian or Ukrainian if that is easier for you. The assistant still talks to the other side in English, and you follow a translated transcript."
      ],
      limits: [
        "In an emergency, call 999 yourself. CallForMe is not for emergencies.",
        "The call may come from a number the other side does not know. If they need to call you back, put your own number in the task.",
        "Whether a company or an office deals with an AI assistant is their decision. Some want to speak to the account holder; then the summary says so.",
        "The assistant waits in a queue for up to 25 minutes, and a call can last up to 40 minutes."
      ],
      faq: [
        ["Will they know an AI is calling?", "Yes. At the start of every call the assistant says that it is an AI assistant calling on your behalf."],
        ["Do I have to stay on the line?", "No. You can follow the live transcript, or switch on autopilot and come back to the summary. Questions the task does not cover show up on your screen."],
        ["Is the call recorded?", "No. The audio of real calls is not recorded. The text transcript and the summary stay in your call history."]
      ]
    },
    slugs: ["book-gp-appointment-uk", "call-the-council", "cancel-broadband-mobile-energy-uk", "call-letting-agent"]
  },
  canada: {
    ui: canadaUi,
    hub: {
      slug: "ai-phone-calls-canada",
      linkText: "AI phone calls in Canada",
      short: "Service Canada, the CRA, provincial offices, phone and internet providers: calls to Canadian numbers.",
      title: "AI phone calls in Canada: an assistant makes the call for you — CallForMe",
      description: "CallForMe places real calls to Canadian numbers for you, in English or French: Service Canada, the CRA, a provincial office, your cellphone or internet provider. It waits on hold and sends you a summary.",
      h1: "AI phone calls in Canada",
      lead: "CallForMe is an AI assistant that phones Canadian numbers for you, in English or in French. You write what you need; it dials, says it is an AI calling on your behalf, gets through the menu, waits on hold and talks to the person who answers. You get the transcript and a short summary.",
      callsTitle: "Calls people hand off in Canada",
      calls: [
        "Service Canada, the CRA and provincial offices: which documents to bring, which form to use, a health card or a driver's licence.",
        "Cellphone, internet and TV providers: cancelling, downgrading, a cancellation fee, the device balance.",
        "Clinics and dentists: booking, moving or cancelling an appointment.",
        "Landlords and property managers: repairs, a lease renewal, the deposit.",
        "Restaurants, garages and shops: bookings, prices and opening hours."
      ],
      pagesTitle: "Canadian calls, step by step",
      numbersTitle: "Dialling Canadian numbers",
      numbers: [
        "Canadian numbers start with +1, like US ones: (416) 555-0143 becomes +1 416 555 0143. A call to Canada costs the same as a call to the US.",
        "French is one of the 13 call languages. Pick it for a call to a Quebec office or business, or leave the language on auto-detect: a call can switch language when the other side answers in French."
      ],
      limits: [
        "In an emergency, call 911 yourself. CallForMe is not for emergencies.",
        "The call may come from a number the other side does not know. If they need to call you back, put your own number in the task.",
        "Whether a company or an office deals with an AI assistant is their decision. Some want to speak to the account holder; then the summary says so.",
        "The assistant waits on hold for up to 25 minutes, and a call can last up to 40 minutes."
      ],
      faq: [
        ["Will they know an AI is calling?", "Yes. At the start of every call the assistant says that it is an AI assistant calling on your behalf."],
        ["Do I have to stay on the line?", "No. You can follow the live transcript, or switch on autopilot and come back to the summary. Questions the task does not cover show up on your screen."],
        ["Is the call recorded?", "No. The audio of real calls is not recorded. The text transcript and the summary stay in your call history."]
      ],
      // Calls that work the same way on both sides of the border.
      sharedTitle: "More calls that work the same way in Canada",
      shared: ["call-insurance-company", "call-pharmacy", "call-restaurant", "call-for-quotes"]
    },
    slugs: ["call-government-office-canada", "cancel-phone-internet-plan-canada"]
  },
  australia: {
    ui: australiaUi,
    hub: {
      slug: "ai-phone-calls-australia",
      linkText: "AI phone calls in Australia",
      short: "The GP and bulk billing, tradies, gyms, phone and NBN plans: calls to +61 numbers.",
      title: "AI phone calls in Australia: an assistant makes the call for you — CallForMe",
      description: "CallForMe places real calls to Australian numbers for you: book a GP and ask about bulk billing, ring around tradies for quotes, cancel a gym or a phone plan. It waits on hold and sends you a summary.",
      h1: "AI phone calls in Australia",
      lead: "CallForMe is an AI assistant that phones Australian numbers for you. You write what you need; it dials, says it is an AI calling on your behalf, gets through the menu, waits on hold and talks to the person who answers. You get the transcript and a short summary.",
      callsTitle: "Calls people hand off in Australia",
      calls: [
        "The medical centre: a GP appointment, whether they bulk bill, the gap you'd pay.",
        "Tradies and removalists: call-out fees, hourly rates, the earliest they can come.",
        "Gyms: cancelling or freezing a membership, the notice period, the last debit.",
        "Phone and NBN providers: cancelling or changing a plan, a bill you don't recognise.",
        "Real estate agents, restaurants and shops: repairs, bookings, prices and opening hours."
      ],
      pagesTitle: "Australian calls, step by step",
      numbersTitle: "Dialling Australian numbers",
      numbers: [
        "Enter the number with +61 and drop the 0 at the start: (02) 5550 1234 becomes +61 2 5550 1234, and the mobile 0491 570 156 becomes +61 491 570 156.",
        "Write the task in plain English. If it is easier for you, you can also write it in another language; the assistant still talks to the other side in English, and you follow a translated transcript."
      ],
      limits: [
        "In an emergency, call 000 yourself. CallForMe is not for emergencies.",
        "The call may come from a number the other side does not know. If they need to call you back, put your own number in the task.",
        "Whether a business deals with an AI assistant is its decision. Some want to speak to the account holder; then the summary says so.",
        "The assistant waits on hold for up to 25 minutes, and a call can last up to 40 minutes."
      ],
      faq: [
        ["Will they know an AI is calling?", "Yes. At the start of every call the assistant says that it is an AI assistant calling on your behalf."],
        ["Can it cancel my gym membership?", "If the gym cancels over the phone, yes: put the member number and the date you want it to end in the task, and tell the AI to turn down offers. Some gyms want a form or an email instead; then the AI asks how and the steps end up in the summary."],
        ["Is the call recorded?", "No. The audio of real calls is not recorded. The text transcript and the summary stay in your call history."]
      ]
    },
    slugs: ["book-gp-bulk-billing", "call-tradies-for-quotes"]
  },
  ireland: {
    ui: irelandUi,
    hub: {
      slug: "ai-phone-calls-ireland",
      linkText: "AI phone calls in Ireland",
      short: "A GP taking new patients, electricity, gas and broadband providers: calls to +353 numbers.",
      title: "AI phone calls in Ireland: an assistant makes the call for you — CallForMe",
      description: "CallForMe places real calls to Irish numbers for you: find a GP taking new patients, book an appointment, give a meter reading or close an account when you move. It waits on hold and sends you a summary.",
      h1: "AI phone calls in Ireland",
      lead: "CallForMe is an AI assistant that phones Irish numbers for you. You write what you need; it dials, says it is an AI calling on your behalf, gets through the menu, waits on hold and talks to the person who answers. You get the transcript and a short summary.",
      callsTitle: "Calls people hand off in Ireland",
      calls: [
        "GP surgeries: whether they are taking new patients, an appointment, the fee for a visit.",
        "Electricity, gas and broadband providers: moving house, a meter reading, a bill, a payment plan.",
        "Landlords and letting agents: repairs, the deposit, the end of a tenancy.",
        "The county council: motor tax, housing, planning or a pothole on your road.",
        "Dentists, garages, restaurants and shops: bookings, prices and opening hours."
      ],
      pagesTitle: "Irish calls, step by step",
      numbersTitle: "Dialling Irish numbers",
      numbers: [
        "Enter the number with +353 and drop the 0 at the start: (020) 910 1234 becomes +353 20 910 1234.",
        "You can write the task in English, or in another language such as Polish, Russian or Ukrainian if that is easier for you. The assistant still talks to the other side in English, and you follow a translated transcript."
      ],
      limits: [
        "In an emergency, call 112 or 999 yourself. CallForMe is not for emergencies.",
        "The call may come from a number the other side does not know. If they need to call you back, put your own number in the task.",
        "Whether a company or an office deals with an AI assistant is their decision. Some want to speak to the account holder; then the summary says so.",
        "The assistant waits on hold for up to 25 minutes, and a call can last up to 40 minutes."
      ],
      faq: [
        ["Will they know an AI is calling?", "Yes. At the start of every call the assistant says that it is an AI assistant calling on your behalf."],
        ["Do I have to stay on the line?", "No. You can follow the live transcript, or switch on autopilot and come back to the summary. Questions the task does not cover show up on your screen."],
        ["Is the call recorded?", "No. The audio of real calls is not recorded. The text transcript and the summary stay in your call history."]
      ]
    },
    slugs: ["book-gp-ireland", "call-energy-broadband-provider-ireland"]
  }
};

export const marketKeys = Object.keys(markets);

export const marketPages = {
  // United Kingdom
  "book-gp-appointment-uk": {
    linkText: "Book a GP appointment",
    short: "Wait in the 8am phone queue for a same-day or routine appointment, or move one.",
    title: "Book a GP appointment without sitting in the 8am queue yourself — CallForMe",
    description: "At many surgeries same-day GP appointments go to whoever gets through when the lines open. An AI assistant waits in the queue for you, asks for an appointment that fits your times and sends you the details.",
    h1: "Book a GP appointment without the 8am phone queue",
    lead: "At many GP surgeries the phone lines open at 8am, and the same-day appointments go to whoever gets through first. CallForMe can wait in that queue for you. Start the call when the lines open and get on with your morning; the AI asks the receptionist for an appointment that fits the times you gave and sends you what was booked.",
    tasks: [
      "Ask for a same-day or routine appointment with a GP or the practice nurse.",
      "Accept a phone appointment instead of a face-to-face one, if that's fine with you.",
      "Book, move or cancel an appointment, such as a blood test, a review or a vaccination.",
      "Ask whether a repeat prescription or a fit note is ready, or how to request one.",
      "Ask how to register as a new patient."
    ],
    example: "Call my GP surgery on +44 20 7946 0321 as soon as the lines open. I'm Sarah Collins, date of birth 14 March 1988. I need an appointment about a rash that hasn't cleared up in two weeks. Today is best, or any morning this week before 10. A phone appointment is fine. My mobile for a call-back is 07700 900123.",
    onCall: [
      ["Phone menu", "Thank you for calling Riverside Surgery. If this is a medical emergency, hang up and dial 999. To book an appointment, press 1."],
      ["AI assistant", "(presses 1 and waits in the queue)"],
      ["Receptionist", "Riverside Surgery, how can I help?"],
      ["AI assistant", "Good morning. I'm an AI assistant calling on behalf of a patient, Sarah Collins, date of birth 14 March 1988. She'd like an appointment about a rash that hasn't cleared up in two weeks."],
      ["Receptionist", "There are no face-to-face appointments left today. I can book a GP phone call for this morning."],
      ["AI assistant", "That's fine. Her mobile is 07700 900123."],
      ["Receptionist", "Done. The GP will ring her between 10 and 12."]
    ],
    result: summaryNote,
    summary: "GP phone appointment booked for today: the GP will call 07700 900123 between 10am and 12pm. No face-to-face appointments were left today.",
    limits: [
      "In an emergency, call 999. For urgent medical help that isn't an emergency, call NHS 111 yourself.",
      "CallForMe can't start a call at 8am by itself: you start it when the lines open, and the AI does the waiting.",
      "The assistant waits in the queue for up to 25 minutes, and queue time is billed as call time: 25 minutes cost 8.75 credits. If the line is engaged, the call is free and you can try again.",
      "Receptionists often ask what the appointment is about. Write a short reason in the task, only as much as you want to share. Questions the task doesn't cover show up on your screen.",
      "Some surgeries ask patients to use an online form or the NHS App for some requests. Then the AI asks what to do, and the steps end up in the summary.",
      "CallForMe does not give medical advice."
    ],
    faq: [
      ["Can it get me an appointment when everyone is calling at 8am?", "It waits in the queue so you don't have to, but it can't skip the queue or make appointments appear. If none are left, the AI asks what the surgery suggests, such as calling back tomorrow or a phone appointment, and that goes in the summary."],
      ["Will the receptionist book with an AI?", "The assistant says up front that it is an AI calling on your behalf and gives your name and date of birth from the task. Whether they book is up to the surgery. If they want to speak to you, the summary says so."],
      ["Does it work for dentists and private clinics?", "Yes. Any surgery, dentist, physio or clinic that books by phone works the same way."],
      ["Is the call recorded?", "No. The audio of real calls is not recorded. The text transcript and the summary stay in your call history."]
    ]
  },
  "call-the-council": {
    linkText: "Call the council",
    short: "Council tax, a missed bin collection, a parking permit, a pothole on your street.",
    title: "Call your council about council tax, bins or parking — CallForMe",
    description: "Council tax questions, a missed bin collection, a parking permit or a pothole. An AI assistant calls the council, gets through the menu, waits in the queue and sends you the answer with a reference number.",
    h1: "Call the council: council tax, bins and parking",
    lead: "Council phone lines usually start with a long menu and a queue. CallForMe makes the call for you: it picks the right option, waits, asks your question and writes down the answer and the reference number.",
    tasks: [
      "Tell the council tax team you've moved in or out, and ask for a final bill.",
      "Ask to pay council tax over 12 months instead of 10, or ask about a single person discount and how to apply.",
      "Report a missed bin collection, or ask for a new bin or a bulky waste collection.",
      "Ask about a residents' or visitor parking permit, or how to challenge a parking ticket.",
      "Report a pothole, fly-tipping or a broken street light, and get a reference number."
    ],
    example: "Call the council on +44 20 7946 0555. The council tax account is in the name Tom Baker, account number 4471 0293. I moved out of 12 Elm Road on 30 April into 3B Park Court, in the same borough. Give them the new address, ask for a final bill for the old one, and ask if I can pay over 12 months. Get a reference number.",
    onCall: [
      ["Phone menu", "For council tax, press 1. For bins and recycling, press 2. For parking, press 3."],
      ["AI assistant", "(presses 1 and waits in the queue)"],
      ["Adviser", "Council tax, you're speaking to Priya. Can I take the account number?"],
      ["AI assistant", "Hello, I'm an AI assistant calling on behalf of the account holder, Tom Baker. The account number is 4471 0293. He moved out of 12 Elm Road on 30 April and into 3B Park Court, in the same borough."],
      ["Adviser", "Thanks, I've updated that. The final bill for Elm Road will be posted to the new address, and the new bill can be spread over 12 months."],
      ["AI assistant", "Thank you. Could I have a reference number?"],
      ["Adviser", "It's CT-58213."]
    ],
    result: summaryNote,
    summary: "Council tax account 4471 0293 moved to 3B Park Court from 30 April. Final bill for 12 Elm Road to be posted to the new address. New bill spread over 12 monthly payments. Reference CT-58213. Spoke with Priya.",
    limits: [
      "Councils check who they're talking to and may discuss an account only with the account holder. The AI says up front that it is an AI calling for you; what they share is their decision.",
      "The AI never reads out card numbers. If you want to pay, it asks how, and you pay yourself online or by phone.",
      "A parking ticket challenge usually has to be made in writing or online. The AI can ask how and by when, and you send it yourself.",
      "The assistant waits in the queue for up to 25 minutes, and queue time is billed as call time."
    ],
    faq: [
      ["Which number should I give it?", "The council tax or customer services number on your bill or on the council's website, with +44 in front, for example +44 20 7946 0555."],
      ["Can it report a missed bin?", "Yes. Put your address and collection day in the task; the AI reports it and asks when they'll come back. Many councils also take these reports online."],
      ["Will the council talk to an AI about my account?", "General questions, yes. For your own account they usually want the account number and address, and some want to speak to you. The transcript shows what they said either way."]
    ]
  },
  "cancel-broadband-mobile-energy-uk": {
    linkText: "Cancel or leave broadband, mobile or energy",
    short: "End a contract, ask about exit fees, query a price rise or give a final meter reading.",
    title: "Cancel broadband, mobile or energy by phone, without the retentions pitch — CallForMe",
    description: "Out of contract, moving home or unhappy with a price rise? An AI assistant calls your broadband, mobile or energy provider, asks about exit fees, turns down offers you didn't ask for and saves what was agreed.",
    h1: "Call your broadband, mobile or energy provider",
    lead: "Leaving a provider often means a call to the retentions team and a sales pitch before they let you go. CallForMe makes the call for you. The AI asks your questions, says no to offers unless you told it otherwise, and writes down the dates, fees and reference numbers.",
    tasks: [
      "Cancel broadband or a landline when you're out of contract or moving home, and agree the end date.",
      "Ask what early termination charges you'd pay if you left now.",
      "Ask for a better price when your deal ends, or hear the retention offer before you decide.",
      "Ask why a bill went up, and whether a price rise lets you leave without a fee.",
      "Tell an energy supplier you're moving out, give a final meter reading and ask for a final bill."
    ],
    example: "Call my broadband provider on +44 161 496 0702. Account name David Hughes, account number BB-339201, address 27 Mill Lane. I'm moving out on 28 February and want the broadband to end that day. Ask if there's an early termination charge and how to return the router. Don't accept any offers. Get a reference number.",
    onCall: [
      ["Phone menu", "To leave us or talk about your contract, press 4."],
      ["AI assistant", "(presses 4 and waits)"],
      ["Agent", "You're through to Gemma. Can I take the account number and the first line of the address?"],
      ["AI assistant", "Hello, I'm an AI assistant calling on behalf of David Hughes. The account number is BB-339201, and the address is 27 Mill Lane. He's moving out on 28 February and would like the broadband to end that day."],
      ["Agent", "He's in contract until May, so there's an early termination charge of £64. I could move the service to his new address instead, at no charge."],
      ["AI assistant", "One moment, please. (The charge isn't covered by the task, so the question shows up on David's screen. He types: cancel anyway.) He'd still like to cancel on 28 February. How does he return the router?"],
      ["Agent", "We'll post a prepaid returns bag. Your reference is LV-77120."]
    ],
    result: summaryNote,
    summary: "Broadband cancelled from 28 February. Early termination charge £64 (contract runs to May), agreed by David during the call. Router goes back in a prepaid bag they'll post. Offer to move the service to the new address declined. Reference LV-77120.",
    limits: [
      "To keep your mobile number when you switch network, you can usually get a PAC code by text, with no call at all.",
      "To switch energy supplier you usually just sign up with the new one, which arranges the switch. A call to the old one is for moving home, a final meter reading or a billing question.",
      "Providers check who's calling, often with a security question or a password. The AI never says passwords or PINs aloud. If an automated line asks for a PIN, you type it in the app and it goes to the line as keypad tones; if a person asks for a password, they may need to speak to you.",
      "Retentions teams are persuasive. The AI turns down offers unless your task says to hear them, and asks you before agreeing to anything the task doesn't cover.",
      "Queues for leaving can be long. The assistant waits for up to 25 minutes, and queue time is billed as call time."
    ],
    faq: [
      ["Will it accept a deal instead of cancelling?", "Not unless you say so. Write “Don't accept any offers” and it declines and asks again to cancel. Write “Tell me the best offer first” and it asks; whether to take it shows up on your screen."],
      ["Can it haggle for a cheaper price?", "It asks for what you tell it to ask for, for example “match £25 a month or I'll leave”. It can't promise the provider will agree, and any offer the task doesn't cover shows up on your screen before the AI says yes."],
      ["Does it work for TV, landlines and mobile contracts too?", "Yes. The questions change, but the call works the same way: account details, the end date, any fee, a reference number."]
    ]
  },
  "call-letting-agent": {
    linkText: "Call a letting agent or landlord",
    short: "Chase a repair, ask about the deposit, renewing the tenancy or giving notice.",
    title: "Call your letting agent or landlord about a repair or the deposit — CallForMe",
    description: "No hot water, damp, a repair that's been ignored for weeks? An AI assistant calls your letting agent or landlord, explains the problem, asks when someone will come and writes down who said what.",
    h1: "Call your letting agent or landlord",
    lead: "Letting agents are busy, and a repair request can sit for weeks unless someone chases it. CallForMe makes the call for you: it explains the problem, asks when someone will come, and writes down the name of the person you spoke to.",
    tasks: [
      "Report a repair: no heating or hot water, a leak, damp and mould, a broken appliance.",
      "Chase a repair you reported days or weeks ago.",
      "Ask which deposit protection scheme holds your deposit, and when you'll get it back after you move out.",
      "Ask about renewing the tenancy, a rent increase, or how much notice you need to give.",
      "Book or move a viewing, an inventory check or a check-out."
    ],
    example: "Call my letting agent on +44 117 496 0832. I'm Emma Walsh, tenant at Flat 4, 9 Harbour Street. There's been no hot water since Saturday. I emailed on Monday and nobody replied. Ask when an engineer can come. I'm in after 5pm on weekdays, or any time Friday. Get the name of the person you speak to.",
    onCall: [
      ["AI assistant", "Hello, I'm an AI assistant calling on behalf of Emma Walsh, the tenant at Flat 4, 9 Harbour Street. There's been no hot water since Saturday. She emailed on Monday and hasn't heard back."],
      ["Agent", "Sorry about that. I'll raise it with the landlord's plumber now. They could do Thursday morning."],
      ["AI assistant", "She's in after 5pm on weekdays, or any time on Friday. Would Friday work?"],
      ["Agent", "Friday between 8 and 12. I'll mark it urgent."],
      ["AI assistant", "Thank you. Could I have your name?"],
      ["Agent", "It's Josh."]
    ],
    result: summaryNote,
    summary: "No hot water at Flat 4, 9 Harbour Street. Plumber booked for Friday, 8am to 12pm, marked urgent. Spoke with Josh at the letting agent; Monday's email hadn't been picked up.",
    limits: [
      "If you smell gas, leave and call the National Gas Emergency Service on 0800 111 999 yourself. In an emergency, call 999.",
      "A phone call isn't written notice. If your tenancy needs notice in writing, the AI asks how to send it, and you send it yourself.",
      "CallForMe does not give legal advice about tenants' rights.",
      "If the landlord or agent wants to speak to you, the AI passes that on and you decide."
    ],
    faq: [
      ["Will the AI argue with my letting agent?", "It stays polite and sticks to your goal. It repeats your request and asks for a date and a name. It does not threaten anyone or make legal claims."],
      ["What if the agent only takes repairs through a portal?", "The AI asks, and the summary says where to report it."],
      ["Can I follow the call?", "Yes. You see a live transcript and can type a reply at any moment."]
    ]
  },

  // Canada
  "call-government-office-canada": {
    linkText: "Call Service Canada, the CRA or a provincial office",
    short: "Long holds for a passport, a SIN, a tax question, a health card or a driver's licence.",
    title: "Call Service Canada, the CRA or a provincial office without waiting on hold — CallForMe",
    description: "Which documents to bring, which form to use, how to renew a health card or a driver's licence? An AI assistant calls the office, gets through the menu, waits on hold and saves the answers.",
    h1: "Call Service Canada, the CRA or a provincial office",
    lead: "Government lines in Canada are known for long menus and longer holds. CallForMe makes the call for you: it picks the menu options, waits on hold for up to 25 minutes and asks your questions while you get on with your day.",
    tasks: [
      "Ask Service Canada which documents you need for a passport or a SIN, and whether you need an appointment.",
      "Ask the CRA which form to use, about a deadline, or where to send a document.",
      "Ask a provincial office how to apply for or renew a health card or a driver's licence.",
      "Ask the city about a parking ticket, a property tax bill or garbage and recycling pickup.",
      "Ask which office handles your question, and the right number to call."
    ],
    example: "Call the provincial health card line at +1 416 555 0143. My partner moved here from another province in September. Ask what documents she needs to apply for a health card and whether she needs an appointment at a service centre. Pick English in the menu and wait on hold if needed.",
    onCall: [
      ["Phone menu", "For service in English, press 1. Pour le service en français, appuyez sur le 2."],
      ["AI assistant", "(presses 1, then waits on hold)"],
      ["Agent", "Thanks for waiting, this is Mark. How can I help?"],
      ["AI assistant", "Hi Mark, I'm an AI assistant calling on behalf of someone who moved here from another province in September. What documents does she need to apply for a health card?"],
      ["Agent", "Documents that show her citizenship or immigration status, that she lives in the province, and who she is. The full list is on our website."],
      ["AI assistant", "Thank you. Does she need an appointment?"],
      ["Agent", "She applies in person at a service centre. Booking ahead is recommended."]
    ],
    result: summaryNote,
    summary: "Health card: apply in person at a service centre with documents showing status, residence in the province and identity; full list on the website. Booking an appointment is recommended. Spoke with Mark.",
    limits: [
      "The CRA and Service Canada verify who they're speaking to and discuss your file only with you or a representative you've authorized. The AI can ask general questions for you; for your own file they may need you on the line.",
      "Don't put your SIN in the task unless you're ready to share it. PINs and passwords are never said aloud: if a line asks for one, you type it in the app, and it goes to the line as keypad tones.",
      "The assistant waits on hold for up to 25 minutes, and a call can last up to 40 minutes. Hold time is billed as call time: 25 minutes on hold cost about US$8.75. A busy line is free.",
      "The AI does not fill in forms or give tax or legal advice. It asks your questions and writes down the answers."
    ],
    faq: [
      ["Can it call in French?", "Yes. French is one of the 13 call languages. Pick it for the call, or leave the language on auto-detect and the assistant switches when the other side answers in French."],
      ["What if the hold lasts longer than 25 minutes?", "The assistant hangs up. You pay for the time on the line, and you can try again at another time of day."],
      ["Will a government office talk to an AI?", "General questions are usually answered for any caller. Questions about your own file need your details, and some offices want you on the line. Either way the transcript shows what they said."]
    ]
  },
  "cancel-phone-internet-plan-canada": {
    linkText: "Cancel a cellphone, internet or TV plan in Canada",
    short: "Cancel or downgrade a plan, check the device balance and get a confirmation number.",
    title: "Cancel a cellphone, internet or TV plan by phone in Canada — CallForMe",
    description: "Cancelling a plan means the loyalty department and a round of offers. An AI assistant makes the call, asks for the end date you want, turns down offers unless you say otherwise and saves the confirmation number.",
    h1: "Cancel or change a cellphone, internet or TV plan",
    lead: "Cancelling a plan usually means a transfer to the loyalty department and a round of offers before they let you go. CallForMe makes the call for you. The AI asks to cancel on the date you chose, says no to offers unless you told it otherwise, and writes down the confirmation number and any fees.",
    tasks: [
      "Cancel a home internet, TV or home phone plan, with the date you want it to end.",
      "Cancel or downgrade a cellphone plan, and ask what's left on the device balance.",
      "Ask about any cancellation fee, and how to return a modem or TV box.",
      "Hear the loyalty offer first, if you want to compare before deciding.",
      "Get a confirmation number and the date of the final bill."
    ],
    example: "Call my internet provider at +1 604 555 0168. Account name Priya Shah, account number 7720 1184 3, service address 1550 Fir Street, unit 802, Vancouver. Cancel internet and TV as of June 30. Don't accept any offers. Ask whether there's a cancellation fee and how to return the modem. Get a confirmation number.",
    onCall: [
      ["AI assistant", "Hi, I'm an AI assistant calling on behalf of Priya Shah. She'd like to cancel her internet and TV service."],
      ["Agent", "I can help with that. You've reached loyalty, I'm Alex. Can I get the account number?"],
      ["AI assistant", "It's 7720 1184 3, and the service address is 1550 Fir Street, unit 802, in Vancouver."],
      ["Agent", "Before we go ahead, I can take $30 a month off for the next year."],
      ["AI assistant", "Thanks, but she'd like to cancel, effective June 30. Is there a cancellation fee?"],
      ["Agent", "No fee, she's past her term. She can drop the modem at one of our stores or ship it with a prepaid label. Your confirmation number is CN-40871."]
    ],
    result: summaryNote,
    summary: "Internet and TV cancelled effective June 30. No cancellation fee. Modem: drop it at a store or ship it with a prepaid label. Offer of C$30 off a month for a year declined. Confirmation CN-40871. Spoke with Alex.",
    limits: [
      "Providers verify the account holder, often with a PIN or a security question. The AI never says PINs or passwords aloud. If an automated line asks for a PIN, you type it in the app and it goes to the line as keypad tones; if an agent needs to hear from the account holder, the AI tells you and you decide.",
      "If you're keeping your number, talk to the new provider before you cancel: the number usually moves with the switch, and cancelling first can lose it. The AI won't cancel a cellphone line unless your task says to.",
      "Keep the confirmation number and check your final bill. The transcript is your record of what was said.",
      "Loyalty lines can have long queues. The assistant waits on hold for up to 25 minutes, and hold time is billed as call time."
    ],
    faq: [
      ["Will the AI take a loyalty offer?", "Not unless you say so. If you write “Don't accept any offers”, it declines and asks again to cancel. If you write “Tell me the best offer first”, it asks, and whether to take it shows up on your screen."],
      ["Can it cancel in my name?", "It says that it is an AI assistant calling on your behalf and gives the account details from your task. Whether the provider accepts that is up to them; if they want to hear from the account holder, the summary says so."],
      ["Does it work in Quebec?", "Yes. French is one of the call languages, so the assistant can hold the whole call in French."]
    ]
  },

  // Australia
  "book-gp-bulk-billing": {
    linkText: "Book a GP and ask about bulk billing",
    short: "Get an appointment, and ask whether the GP bulk bills or what you'd pay out of pocket.",
    title: "Book a GP appointment and ask about bulk billing — CallForMe",
    description: "An AI assistant calls the medical centre, asks whether the GP bulk bills or what the out-of-pocket cost is, and books a time that fits the times you gave.",
    h1: "Book a GP appointment and ask about bulk billing",
    lead: "Before you book, you often want to know two things: when's the next appointment, and will it be bulk billed or will there be a gap to pay? CallForMe calls the medical centre, asks both, and books the time that suits you.",
    tasks: [
      "Book, move or cancel a GP appointment, or ask for a telehealth consult.",
      "Ask whether the practice bulk bills, and for whom, such as concession card holders or children.",
      "Ask what a standard consult costs if it isn't bulk billed.",
      "Ask whether the practice is taking new patients.",
      "Ask whether a script or a referral is ready to collect, or book a skin check or a flu shot."
    ],
    example: "Call the medical centre on +61 2 5550 1234. Book a standard GP consult for Liam Nguyen, date of birth 2 July 1991, any weekday after 3pm this week. He's a new patient. Ask whether they bulk bill, and if not, what a standard consult costs.",
    onCall: [
      ["AI assistant", "Hi, I'm an AI assistant calling on behalf of Liam Nguyen. He'd like to book a standard GP consult this week, any weekday after 3pm. He'd be a new patient."],
      ["Reception", "Sure. Just so you know, we bulk bill concession card holders and children. For other adults a standard consult is $95, and Medicare pays part of that back."],
      ["AI assistant", "Thank you. What's the first appointment after 3pm?"],
      ["Reception", "Thursday at 3:40 with Dr Roberts."],
      ["AI assistant", "Please book that. His date of birth is 2 July 1991."],
      ["Reception", "Done. Ask him to bring his Medicare card."]
    ],
    result: summaryNote,
    summary: "Booked: Thursday 3:40pm with Dr Roberts, as a new patient. The practice bulk bills concession card holders and children; for other adults a standard consult is A$95, with part paid back by Medicare. Bring the Medicare card.",
    limits: [
      "In an emergency, call 000 yourself.",
      "Fees and bulk-billing rules belong to each practice and can change. The answer you get is what reception said on the day.",
      "Reception may ask for your Medicare number or date of birth. Put them in the task only if you're happy to share them; questions the task doesn't cover show up on your screen.",
      "CallForMe does not give medical advice."
    ],
    faq: [
      ["Can it ring around to find a GP that bulk bills?", "Yes, one call per practice. Each call is billed on its own, and a practice that doesn't answer costs nothing. Each answer is saved as its own summary."],
      ["Will reception book an appointment with an AI?", "A booking needs a name, a date of birth and a time, and the assistant gives them from your task. It says up front that it is an AI calling for you; the practice decides."],
      ["Can it book a telehealth appointment?", "If the practice offers one and books it by phone, yes. Put your mobile number in the task so the GP can call you."]
    ]
  },
  "call-tradies-for-quotes": {
    linkText: "Ring around tradies for quotes",
    short: "Plumbers, sparkies, painters, removalists: call-out fees, hourly rates and the earliest date.",
    title: "Ring around tradies for quotes and availability — CallForMe",
    description: "An AI assistant rings plumbers, electricians, painters or removalists for you, describes the job the same way each time, and writes down the call-out fee, the rate and the earliest date.",
    h1: "Ring around tradies for quotes",
    lead: "Tradies are often on a job and can't pick up, and when they do, you explain the job all over again. CallForMe makes the calls, describes the job the same way each time, and writes down the call-out fee, the rate and the earliest date each one can come.",
    tasks: [
      "Ask a plumber about a dripping tap or a blocked drain: the call-out fee, the rate and the earliest visit.",
      "Ask a sparky for a rough price to add a power point or replace a light fitting.",
      "Ask a painter or a handyman whether they do free quotes and when they could come and look.",
      "Ask a removalist about the hourly rate for a two-bedroom unit, the truck size and free dates.",
      "Leave a short message with your number if the call goes to voicemail."
    ],
    example: "Call Harbour Plumbing on +61 491 570 156. The kitchen tap in my unit in Parramatta drips and the hot tap is stiff. Ask their call-out fee, the rate after that, and the earliest they could come this week. Don't book anything. If it goes to voicemail, leave a message asking them to call me back on 0491 570 157.",
    onCall: [
      ["AI assistant", "Hi, I'm an AI assistant calling for a customer in Parramatta. She has a dripping kitchen tap and a stiff hot tap. What's your call-out fee?"],
      ["Tradie", "Call-out's $99, that covers the first half hour. After that it's $45 per quarter hour, plus parts."],
      ["AI assistant", "Thanks. What's the earliest you could come this week?"],
      ["Tradie", "Wednesday arvo, or first thing Friday."],
      ["AI assistant", "Great, she'll get back to you to book. Can I take your name?"],
      ["Tradie", "It's Dave."]
    ],
    result: summaryNote,
    summary: "Harbour Plumbing (Dave): call-out A$99 including the first 30 minutes, then A$45 per 15 minutes plus parts. Earliest: Wednesday afternoon or Friday morning. Nothing booked.",
    limits: [
      "A price over the phone is a rough guide. Many tradies need to see the job before they give a firm quote.",
      "Each business is a separate call that you start, billed on its own. A call nobody answers, or to a busy line, is free.",
      "The AI doesn't book anything unless you tell it to, and it never reads out card numbers.",
      "You can ask whether they're licensed for the work; to check a licence, use your state's licensing body yourself."
    ],
    faq: [
      ["What if the tradie doesn't pick up?", "If the call goes to voicemail, the AI can leave a short message with the number from your task for a call-back. A call that rings out with no answer is free."],
      ["Can I compare the quotes?", "Each call has its own summary in your call history, so you can read them one after another and compare."],
      ["Will a tradie give a price to an AI?", "Many quote their call-out fee and rate to any caller. Some want to see the job first or call you back; put your number in the task if that's fine with you."]
    ]
  },

  // Ireland
  "book-gp-ireland": {
    linkText: "Book a GP appointment in Ireland",
    short: "Find a GP taking new patients, book an appointment and ask the fee for a visit.",
    title: "Find a GP taking new patients and book an appointment in Ireland — CallForMe",
    description: "Finding a GP who is taking new patients can mean calling surgery after surgery. An AI assistant makes the calls, asks about new patients and the fee for a visit, and books a time that suits you.",
    h1: "Book a GP appointment in Ireland",
    lead: "Finding a GP who is taking on new patients can mean calling surgery after surgery, and booking means getting through in the morning rush. CallForMe makes the calls for you, asks your questions and books a time that suits you.",
    tasks: [
      "Ask whether a surgery is taking new patients, and how to register.",
      "Book, move or cancel an appointment with a GP or the practice nurse.",
      "Ask the fee for a visit, and whether they see medical card or GP visit card patients.",
      "Ask whether a prescription or a referral letter is ready to collect.",
      "Ask about a flu vaccine or a phone consultation."
    ],
    example: "Call the surgery on +353 20 910 1234. Ask if they're taking new patients. If they are, book me a first appointment next week, any morning. I'm Aoife Byrne, date of birth 19 May 1993. Ask how much a visit costs. I don't have a medical card.",
    onCall: [
      ["AI assistant", "Good morning, I'm an AI assistant calling on behalf of Aoife Byrne. Are you taking on new patients at the moment?"],
      ["Receptionist", "We are, but only people living locally. What's her address?"],
      ["AI assistant", "One moment, please. (The question shows up on Aoife's screen. She types her address, and the assistant reads it out.)"],
      ["Receptionist", "That's grand. A visit is €70, and I can give her Tuesday at 9:20."],
      ["AI assistant", "Please book Tuesday at 9:20. Her date of birth is 19 May 1993."],
      ["Receptionist", "She's booked in."]
    ],
    result: summaryNote,
    summary: "The surgery is taking new patients who live locally. First appointment booked for Tuesday at 9:20am. A visit costs €70 (no medical card).",
    limits: [
      "In an emergency, call 112 or 999 yourself.",
      "Fees and who is seen for free are the surgery's answer on the day; check them when you go in.",
      "Surgeries ask for a date of birth and often an address. Put them in the task only if you're happy to share them; questions the task doesn't cover show up on your screen.",
      "CallForMe does not give medical advice."
    ],
    faq: [
      ["Can it call several surgeries to find one taking new patients?", "Yes, one call per surgery. Each call is billed on its own, a surgery that doesn't answer costs nothing, and each answer is saved as its own summary."],
      ["Will the surgery book with an AI?", "A booking needs a name, a date of birth and a time, and the assistant gives them from your task. It says up front that it is an AI calling for you; the surgery decides."],
      ["Is the call recorded?", "No. The audio of real calls is not recorded. The text transcript and the summary stay in your call history."]
    ]
  },
  "call-energy-broadband-provider-ireland": {
    linkText: "Call your electricity, gas or broadband provider in Ireland",
    short: "Moving house, a meter reading, a high bill, a payment plan or leaving a contract.",
    title: "Call your electricity, gas or broadband provider in Ireland — CallForMe",
    description: "Moving house, an estimated bill or a contract that's ending? An AI assistant calls your provider, gives the account details and meter reading, asks your questions and writes down what was agreed.",
    h1: "Call your electricity, gas or broadband provider",
    lead: "Moving house, a bill that looks too high or a contract that's ending all mean a call to the provider. CallForMe makes the call for you: it gives your account details and meter reading, asks your questions and writes down what was agreed, with a reference number.",
    tasks: [
      "Tell your electricity or gas supplier you're moving out, give a closing meter reading and ask for a final bill.",
      "Set up an account at a new address, with the MPRN for electricity or the GPRN for gas.",
      "Query a bill that looks too high, and ask whether it was based on an estimated reading.",
      "Ask for a payment plan, or ask when your fixed-price contract ends.",
      "Cancel broadband or move it to a new address, and ask about any early exit fee."
    ],
    example: "Call my electricity supplier on +353 20 910 2345. Account holder Conor Walsh, account number 9012 4477. I'm moving out of 14 Church Road on 31 March; the closing meter reading is 48213. Ask them to close the account that day and email the final bill to conor.walsh@example.com. Get a reference number.",
    onCall: [
      ["Phone menu", "If you're moving home, press 3."],
      ["AI assistant", "(presses 3 and waits)"],
      ["Agent", "Hi, you're through to Niamh. Can I take the account number?"],
      ["AI assistant", "Hello, I'm an AI assistant calling on behalf of the account holder, Conor Walsh. The account number is 9012 4477. He's moving out of 14 Church Road on 31 March, and the closing meter reading is 48213."],
      ["Agent", "Grand. I'll close the account on the 31st on that reading. The final bill will go out within two weeks."],
      ["AI assistant", "Please email it to conor dot walsh at example dot com. Could I have a reference number?"],
      ["Agent", "It's MV-22094."]
    ],
    result: summaryNote,
    summary: "Account 9012 4477 closes on 31 March with a closing reading of 48213. Final bill to be emailed to conor.walsh@example.com within two weeks. Reference MV-22094. Spoke with Niamh.",
    limits: [
      "If you smell gas, call Gas Networks Ireland's 24-hour emergency line, 1800 20 50 50, yourself.",
      "To switch supplier you usually just sign up with the new one, which arranges the switch, so you may not need to call the old one at all.",
      "Suppliers check the account holder. The AI never says passwords or PINs aloud. If an automated line asks for a PIN, you type it in the app and it goes to the line as keypad tones.",
      "The assistant waits on hold for up to 25 minutes, and hold time is billed as call time."
    ],
    faq: [
      ["Where do I find my MPRN or GPRN?", "The MPRN is on your electricity bill and the GPRN is on your gas bill. Put the one you need in the task."],
      ["Can it ask for a better price?", "It asks for what you tell it to ask for. Any offer the task doesn't cover shows up on your screen before the AI agrees to anything."],
      ["Does it work for broadband too?", "Yes. Cancelling, moving to a new address or asking about an exit fee works the same way: account details, the date, any fee, a reference number."]
    ]
  }
};

// Countries where the call is held in the local language while the user writes and reads English.
// A line of `onCall` may carry a third item: its English translation, as the app shows it under the line.
export const abroadUi = {
  sectionTitle: "Calls in Dutch, Swedish, Danish and Norwegian",
  sectionLead: "Living in the Netherlands, Sweden, Denmark or Norway and the call has to be in the local language? Write the task in English; the AI speaks Dutch, Swedish, Danish or Norwegian on the call, and you follow a translated transcript. A minute costs from 0.35 credits (about US$0.35)."
};

function abroadUiFor({ example, ctaPrefix, country, place, money, otherTitle }) {
  return {
    ...countryUi({
      example,
      ctaPrefix,
      otherTitle,
      price: `Most ${country} landline and mobile numbers cost 0.35 credits per minute, counted by the second (a credit is about US$1), so a 10-minute call costs 3.50 credits. A few mobile networks and special numbers cost more; the app shows the price for the number before you call. In ${place} the app shows prices in ${money}, and you can pay in ${money} by card, Apple Pay or Google Pay. A call nobody answers, or to a busy line, is free. Time on hold counts as call time.`
    }),
    ctaText: `Open the app, tap “New call”, enter the number with ${ctaPrefix} and write what you need in English. The AI holds the call in ${country}.`
  };
}

export const abroad = {
  netherlands: {
    slug: "ai-phone-calls-netherlands",
    callLang: "nl",
    ui: abroadUiFor({ example: "+31 20 xxx xxxx", ctaPrefix: "+31", country: "Dutch", place: "the Netherlands", money: "euros", otherTitle: "Calls in other countries" })
  },
  sweden: {
    slug: "ai-phone-calls-sweden",
    callLang: "sv",
    ui: abroadUiFor({ example: "+46 8 465 004 12", ctaPrefix: "+46", country: "Swedish", place: "Sweden", money: "Swedish kronor", otherTitle: "Calls in other countries" })
  },
  denmark: {
    slug: "ai-phone-calls-denmark",
    callLang: "da",
    ui: abroadUiFor({ example: "+45 33 xx xx xx", ctaPrefix: "+45", country: "Danish", place: "Denmark", money: "Danish kroner", otherTitle: "Calls in other countries" })
  },
  norway: {
    slug: "ai-phone-calls-norway",
    callLang: "no",
    ui: abroadUiFor({ example: "+47 xx xx xx xx", ctaPrefix: "+47", country: "Norwegian", place: "Norway", money: "Norwegian kroner", otherTitle: "Calls in other countries" })
  }
};

export const abroadKeys = Object.keys(abroad);
export const abroadSlugs = abroadKeys.map(key => abroad[key].slug);

export const abroadPages = {
  "ai-phone-calls-netherlands": {
    linkText: "Phone calls in Dutch in the Netherlands",
    short: "The huisarts, the gemeente, a landlord or an insurer: the AI speaks Dutch, you write in English.",
    title: "Phone calls in Dutch without speaking Dutch: an AI calls for you in the Netherlands — CallForMe",
    description: "Need to call a huisarts, the gemeente, a landlord or a health insurer in the Netherlands? Write the task in English; the AI calls in Dutch, you follow a translated transcript and get a summary.",
    h1: "Phone calls in the Netherlands, in Dutch, without speaking Dutch",
    lead: "Plenty of people in the Netherlands switch to English happily, but a phone menu, a busy doctor's assistant or a municipal line often won't. CallForMe calls Dutch numbers for you and holds the call in Dutch. You write the task in English, or in another language you're comfortable with, follow a live transcript with an English translation, and get a summary at the end.",
    tasks: [
      "Book or move an appointment with your huisarts (GP) through the doctor's assistant.",
      "Call the gemeente (municipality) about an appointment, registering a new address or waste collection.",
      "Call your verhuurder (landlord) or housing association about a repair.",
      "Ask your zorgverzekeraar (health insurer) whether something is covered, or about a bill.",
      "Cancel or change an internet, mobile or energy contract, and ask for the confirmation by email."
    ],
    example: "Call my huisarts on +31 20 xxx xxxx and speak Dutch. I'm Mark Evans, date of birth 4 June 1990. I'd like an appointment this week about back pain, preferably in the afternoon.",
    onCallNote: "An example in Dutch, with the English translation you'd see in the app under each line. On a real call the assistant follows what the other side says and sticks to your goal.",
    onCall: [
      ["Practice", "Huisartsenpraktijk De Linde, met Sanne.", "De Linde GP practice, Sanne speaking."],
      ["AI assistant", "Goedemiddag, u spreekt met een AI-assistent die belt namens Mark Evans, geboren op 4 juni 1990. Hij wil graag deze week een afspraak vanwege rugpijn, het liefst 's middags.", "Good afternoon, this is an AI assistant calling on behalf of Mark Evans, born 4 June 1990. He'd like an appointment this week for back pain, preferably in the afternoon."],
      ["Practice", "Donderdag om half drie kan.", "Thursday at half past two is possible."],
      ["AI assistant", "Dat is goed. Wilt u dat voor hem inplannen?", "That's fine. Could you book that for him?"],
      ["Practice", "Staat genoteerd.", "It's booked."]
    ],
    result: summaryNote,
    summary: "Appointment at De Linde GP practice on Thursday at 2:30pm, about back pain. Spoke with Sanne.",
    limits: [
      "In an emergency, call 112 yourself. For urgent care outside office hours, call the huisartsenpost yourself.",
      "Many practices take appointment calls only at set times of the day. Start the call then; the AI waits on hold for up to 25 minutes, and hold time is billed as call time.",
      "The gemeente and insurers check who's calling and may discuss your file only with you, often after you log in with DigiD. The AI says up front that it is an AI calling for you; what they share is their decision.",
      "Questions the task doesn't cover show up on your screen in English. The AI never says PINs or passwords aloud; if a line asks for one, you type it in the app and it goes to the line as keypad tones."
    ],
    faq: [
      ["Do I need to speak any Dutch?", "No. You write the task and your replies in English, the AI says them in Dutch, and you read what the other side says in English."],
      ["Will they know an AI is calling?", "Yes. At the start of the call the assistant says, in Dutch, that it is an AI assistant calling on your behalf."],
      ["What if they switch to English?", "The call can move between languages while it runs, so the assistant can carry on in English if the other side prefers."]
    ]
  },
  "ai-phone-calls-sweden": {
    linkText: "Phone calls in Swedish in Sweden",
    short: "A landlord, a vårdcentral, a phone or electricity company: the AI speaks Swedish, you write in English.",
    title: "Phone calls in Swedish without speaking Swedish: an AI calls for you in Sweden — CallForMe",
    description: "Need to call your landlord's repair line, a vårdcentral or a phone company in Sweden? Write the task in English; the AI calls in Swedish, you follow a translated transcript and get a summary.",
    h1: "Phone calls in Sweden, in Swedish, without speaking Swedish",
    lead: "Most people in Sweden speak good English, but phone menus, repair lines and receptionists usually start in Swedish. CallForMe calls Swedish numbers for you and holds the call in Swedish. You write the task in English, or in another language you're comfortable with, follow a live transcript with an English translation, and get a summary at the end.",
    tasks: [
      "Report a repair to your hyresvärd (landlord) and agree a time for the technician.",
      "Ask a vårdcentral (health centre) or a dentist about an appointment.",
      "Ask Skatteverket or Försäkringskassan a general question: which form to use, a deadline, where to send a document.",
      "Cancel or change a mobile, broadband or electricity contract.",
      "Book a table, a haircut or a car service."
    ],
    example: "Call my landlord's repair line on +46 8 465 004 12 and speak Swedish. I'm Anna Clarke, Storgatan 5, flat 1102. The dishwasher is leaking. Ask when a technician can come. I'm home on weekdays after 5pm.",
    onCallNote: "An example in Swedish, with the English translation you'd see in the app under each line. On a real call the assistant follows what the other side says and sticks to your goal.",
    onCall: [
      ["Landlord", "Felanmälan, det är Johan.", "Repairs, this is Johan."],
      ["AI assistant", "Hej, jag är en AI-assistent som ringer å Anna Clarkes vägnar. Hon bor på Storgatan 5, lägenhet 1102, och hennes diskmaskin läcker.", "Hi, I'm an AI assistant calling on behalf of Anna Clarke. She lives at Storgatan 5, flat 1102, and her dishwasher is leaking."],
      ["Landlord", "Okej. En tekniker kan komma på torsdag förmiddag.", "Okay. A technician can come on Thursday morning."],
      ["AI assistant", "Hon är hemma vardagar efter klockan fem. Skulle det gå då?", "She's home on weekdays after five. Would that work?"],
      ["Landlord", "Då säger vi torsdag klockan fem.", "Then let's say Thursday at five."]
    ],
    result: summaryNote,
    summary: "Leaking dishwasher at Storgatan 5, flat 1102, reported. Technician coming Thursday at 5pm. Spoke with Johan at the repair line.",
    limits: [
      "In an emergency, call 112 yourself. For health advice, 1177 is the place to start.",
      "Some health centres only offer a call-back or online booking through 1177. A call-back has to reach your own phone, so the AI tells you when that's the only way.",
      "Skatteverket and Försäkringskassan discuss your own case only with you, usually after you identify yourself with BankID. The AI can ask general questions for you.",
      "Questions the task doesn't cover show up on your screen in English. The AI never says PINs or passwords aloud; if a line asks for one, you type it in the app and it goes to the line as keypad tones.",
      "The assistant waits on hold for up to 25 minutes, and hold time is billed as call time."
    ],
    faq: [
      ["Do I need to speak any Swedish?", "No. You write the task and your replies in English, the AI says them in Swedish, and you read what the other side says in English."],
      ["Will they know an AI is calling?", "Yes. At the start of the call the assistant says, in Swedish, that it is an AI assistant calling on your behalf."],
      ["What if they switch to English?", "The call can move between languages while it runs, so the assistant can carry on in English if the other side prefers."]
    ]
  },
  "ai-phone-calls-denmark": {
    linkText: "Phone calls in Danish in Denmark",
    short: "Your own doctor, the kommune, a landlord or a phone company: the AI speaks Danish, you write in English.",
    title: "Phone calls in Danish without speaking Danish: an AI calls for you in Denmark — CallForMe",
    description: "Need to call your doctor during telefontid, the kommune or your landlord in Denmark? Write the task in English; the AI calls in Danish, you follow a translated transcript and get a summary.",
    h1: "Phone calls in Denmark, in Danish, without speaking Danish",
    lead: "Most people in Denmark speak English, but phone menus, doctors' phone hours and municipal lines usually run in Danish. CallForMe calls Danish numbers for you and holds the call in Danish. You write the task in English, or in another language you're comfortable with, follow a live transcript with an English translation, and get a summary at the end.",
    tasks: [
      "Book or move an appointment with your own doctor (egen læge), during the practice's telefontid.",
      "Call the kommune (municipality) about an appointment, a move or waste collection.",
      "Call your udlejer (landlord) or housing association about a repair or the deposit.",
      "Cancel or change a mobile, internet or electricity subscription.",
      "Book a table, a haircut or a car service."
    ],
    example: "Call my doctor on +45 33 xx xx xx during telefontid and speak Danish. I'm Tom Wilson, born 21 August 1987. I'd like an appointment this week about a cough that has lasted three weeks. Any morning is fine.",
    onCallNote: "An example in Danish, with the English translation you'd see in the app under each line. On a real call the assistant follows what the other side says and sticks to your goal.",
    onCall: [
      ["Practice", "Lægehuset, det er Mette.", "The doctors' practice, this is Mette."],
      ["AI assistant", "Goddag, jeg er en AI-assistent, der ringer på vegne af Tom Wilson, født den 21. august 1987. Han vil gerne have en tid i denne uge, fordi han har haft hoste i tre uger.", "Hello, I'm an AI assistant calling on behalf of Tom Wilson, born 21 August 1987. He'd like an appointment this week because he has had a cough for three weeks."],
      ["Practice", "Jeg har en tid onsdag klokken 9.20.", "I have a slot on Wednesday at 9:20."],
      ["AI assistant", "Det passer fint. Vil du booke den til ham?", "That suits him. Would you book it for him?"],
      ["Practice", "Det er gjort. Husk sundhedskortet.", "Done. Remember the health insurance card."]
    ],
    result: summaryNote,
    summary: "Appointment on Wednesday at 9:20am about a cough that has lasted three weeks. Bring the health insurance card (sundhedskort). Spoke with Mette.",
    limits: [
      "In an emergency, call 112 yourself. Outside the practice's opening hours, call the out-of-hours doctor (lægevagten, or 1813 in the Capital Region) yourself.",
      "Many practices answer the phone only during telefontid, often early in the morning. Start the call then; the AI waits on hold for up to 25 minutes, and hold time is billed as call time.",
      "The kommune and other public offices may discuss your own case only with you, usually after you identify yourself with MitID. The AI can ask general questions for you.",
      "Questions the task doesn't cover show up on your screen in English. The AI never says PINs or passwords aloud; if a line asks for one, you type it in the app and it goes to the line as keypad tones."
    ],
    faq: [
      ["Do I need to speak any Danish?", "No. You write the task and your replies in English, the AI says them in Danish, and you read what the other side says in English."],
      ["Will they know an AI is calling?", "Yes. At the start of the call the assistant says, in Danish, that it is an AI assistant calling on your behalf."],
      ["What if they switch to English?", "The call can move between languages while it runs, so the assistant can carry on in English if the other side prefers."]
    ]
  },
  "ai-phone-calls-norway": {
    linkText: "Phone calls in Norwegian in Norway",
    short: "A garage, your fastlege, a landlord or a power company: the AI speaks Norwegian, you write in English.",
    title: "Phone calls in Norwegian without speaking Norwegian: an AI calls for you in Norway — CallForMe",
    description: "Need to book an EU-kontroll, call your fastlege or your landlord in Norway? Write the task in English; the AI calls in Norwegian, you follow a translated transcript and get a summary.",
    h1: "Phone calls in Norway, in Norwegian, without speaking Norwegian",
    lead: "Most people in Norway speak English, but garages, surgeries and phone menus usually start in Norwegian. CallForMe calls Norwegian numbers for you and holds the call in Norwegian (Bokmål). You write the task in English, or in another language you're comfortable with, follow a live transcript with an English translation, and get a summary at the end.",
    tasks: [
      "Book a car service or the EU-kontroll (roadworthiness test), and ask the price.",
      "Book or move an appointment with your fastlege (GP).",
      "Ask NAV or Skatteetaten a general question: which form to use, a deadline, where to send a document.",
      "Call your utleier (landlord) about a repair or the deposit.",
      "Cancel or change a mobile, broadband or electricity contract."
    ],
    example: "Call the garage on +47 xx xx xx xx and speak Norwegian. My car needs its EU-kontroll before the end of March. Ask what it costs and book the first free time next week for James Taylor. If they ask for the registration number, ask me.",
    onCallNote: "An example in Norwegian, with the English translation you'd see in the app under each line. On a real call the assistant follows what the other side says and sticks to your goal.",
    onCall: [
      ["Garage", "Bilverkstedet, Ola her.", "The garage, Ola speaking."],
      ["AI assistant", "Hei, jeg er en AI-assistent som ringer på vegne av James Taylor. Bilen hans trenger EU-kontroll før utgangen av mars. Hva koster det, og når har dere første ledige time neste uke?", "Hi, I'm an AI assistant calling on behalf of James Taylor. His car needs its EU-kontroll before the end of March. What does it cost, and when is your first free slot next week?"],
      ["Garage", "EU-kontroll koster 1090 kroner. Hva er registreringsnummeret?", "The EU-kontroll costs 1,090 kroner. What's the registration number?"],
      ["AI assistant", "Et øyeblikk. (The question shows up on James's screen. He types the number, and the assistant reads it out.)", "One moment."],
      ["Garage", "Takk. Første ledige er tirsdag klokka åtte.", "Thanks. The first free slot is Tuesday at eight."],
      ["AI assistant", "Det passer. Kan du sette ham opp på den?", "That works. Can you book him in?"]
    ],
    result: summaryNote,
    summary: "EU-kontroll booked for Tuesday at 8am. Price: NOK 1,090. Spoke with Ola at the garage.",
    limits: [
      "In an emergency, call 113 for an ambulance or 112 for the police yourself.",
      "NAV and Skatteetaten discuss your own case only with you, usually after you identify yourself with BankID. The AI can ask general questions for you.",
      "Questions the task doesn't cover show up on your screen in English. The AI never says PINs or passwords aloud; if a line asks for one, you type it in the app and it goes to the line as keypad tones.",
      "The assistant speaks Norwegian Bokmål. It waits on hold for up to 25 minutes, and hold time is billed as call time."
    ],
    faq: [
      ["Do I need to speak any Norwegian?", "No. You write the task and your replies in English, the AI says them in Norwegian, and you read what the other side says in English."],
      ["Will they know an AI is calling?", "Yes. At the start of the call the assistant says, in Norwegian, that it is an AI assistant calling on your behalf."],
      ["Does it understand dialects?", "It speaks Bokmål. A strong dialect can be harder to follow, so keep an eye on the transcript as it goes; you can step in with your own reply at any moment."]
    ]
  }
};

/** The country settings of a page in Dutch, Swedish, Danish or Norwegian. */
export function abroadOf(slug) {
  return abroad[abroadKeys.find(key => abroad[key].slug === slug)];
}

// Every page, in the order they are listed: each country's hub, then its pages.
export const marketSlugs =marketKeys.flatMap(key => [markets[key].hub.slug, ...markets[key].slugs]);

/** The country a page belongs to, and whether the page is its hub. */
export function marketOf(slug) {
  const key = marketKeys.find(k => markets[k].hub.slug === slug || markets[k].slugs.includes(slug));
  return key ? { key, market: markets[key], isHub: markets[key].hub.slug === slug } : null;
}

/** The texts of a page or hub, with the link text and short line every list uses. */
export function marketPage(slug) {
  const found = marketOf(slug);
  return found?.isHub ? found.market.hub : marketPages[slug];
}
