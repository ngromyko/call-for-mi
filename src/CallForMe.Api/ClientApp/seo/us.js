// English-only pages for people in the United States: calls they would rather not make themselves.
// They have no Russian or Ukrainian versions, so they live apart from the ru/uk/en use cases in content.js and are
// rendered, linked and listed only in English (render.js, llms.js).
// Only describe what the product does: the price is CallPricing.CreditsPerMinuteUsd (0.35 for +1 numbers), the hold
// and call limits are AppOptions.MaxHoldMinutes / MaxCallMinutes (25 / 40), menus are press_digits and codes are
// request_secret_code in GeminiLive/GeminiCallPrompt.cs. Change the text here when those change.
// The phone numbers in the examples are fictional (555-01xx).

export const usLang = "en";

export const usUseCaseSlugs = [
  "cancel-subscription-by-phone",
  "call-insurance-company",
  "call-pharmacy",
  "schedule-doctor-dentist-appointment",
  "dispute-a-bill",
  "call-property-manager",
  "call-restaurant",
  "call-for-quotes",
  "call-dmv"
];

export const usUi = {
  sectionTitle: "Calls in the United States",
  sectionLead: "CallForMe also calls US and Canadian numbers in English, for the calls you would rather not make yourself. It gets through the phone menu, waits on hold and talks to the person who picks up. A minute to a US number costs 0.35 credits (about $0.35).",
  otherTitle: "More calls the AI can make for you",
  typeTitle: "What you type",
  onCallTitle: "What the AI says on the call",
  onCallNote: "An example. On a real call the assistant follows what the other side says and sticks to your goal.",
  resultTitle: "What you get back",
  howTitle: "How it works",
  steps: [
    ["Write the task", "Enter the number with the country code, for example +1 312 555 0147, and write what you need: cancel, reschedule, check a status, ask a price. Add the details the other side will ask for, such as a name, an account number or a date of birth, but only the ones you are ready to share."],
    ["The AI places the call", "CallForMe dials a real phone number. The assistant says up front that it is an AI assistant calling for you. It presses the menu options that fit your goal, waits on hold and talks to the person who picks up."],
    ["Follow along or let it run", "You see a live transcript. Pick a suggested reply, type your own, or switch on autopilot and let the AI answer by itself. If the other side asks something the task does not cover, the question shows up on your screen. After the call you get a short summary."]
  ],
  assistants: ["You can also start the call from Claude or ChatGPT with the CallForMe connector.", "/docs/mcp/", "How to connect it"],
  priceTitle: "What it costs",
  price: "A call to a US number, and to most Canadian numbers, costs 0.35 credits per minute (1 credit is about $1), counted by the second. A 10-minute call costs about $3.50. The app shows the price for the number before you call. A call nobody answers, or to a busy line, is free. Time on hold counts as call time. Pay by card, Apple Pay or Google Pay.",
  ctaTitle: "Hand off your next phone call",
  ctaText: "Open the app, tap “New call”, enter the number with +1 and write what you need in plain English."
};

export const usUseCases = {
  "cancel-subscription-by-phone": {
    linkText: "Cancel a subscription by phone",
    short: "Gym memberships, cable, internet and other services that make you call to cancel.",
    title: "Cancel a subscription by phone without making the call — CallForMe",
    description: "Some services only let you cancel by phone. An AI assistant calls for you, gets through the menu and the hold, asks to cancel, turns down offers you did not ask for and saves the confirmation number.",
    h1: "Cancel a subscription that makes you call",
    lead: "Some gyms, cable and internet companies still make you call to cancel. That means a phone menu, a wait on hold and a sales pitch to keep you. CallForMe makes the call for you. The AI asks to cancel, says no to offers unless you told it otherwise, and writes down the confirmation number.",
    tasks: [
      "Cancel a gym membership, cable TV, internet service or a phone add-on.",
      "Ask for the cancellation to take effect on a date you choose, such as the end of the billing cycle.",
      "Turn down retention offers, or hear the best offer first if you want to compare.",
      "Ask whether there is an early termination fee or equipment to return, and how to return it.",
      "Get a confirmation number and the date of the last charge."
    ],
    example: "Call (800) 555-0199 and cancel my internet service. The account is under Jane Miller, service address 412 Oak Street, Columbus, OH 43215, account number 8812 4473. I want it to end on March 31. Don't accept any offers. Ask whether I need to return the router, and get a confirmation number.",
    onCall: [
      ["AI assistant", "Hi, this is an AI assistant calling on behalf of Jane Miller. I'd like to cancel her internet service."],
      ["Agent", "I can help with that. Can I get the account number?"],
      ["AI assistant", "Sure, it's 8812 4473. The service address is 412 Oak Street, Columbus, Ohio."],
      ["Agent", "Before I cancel, I can offer you three months at half price."],
      ["AI assistant", "Thank you, but she'd like to cancel. Please set the end date to March 31."],
      ["Agent", "Done. Your confirmation number is C-55821. Please return the router within 30 days."]
    ],
    result: "A short summary and the full transcript are saved in your call history, so you have a record of who said what. For this call the summary would read like this:",
    summary: "Internet service cancelled, effective March 31. Confirmation number C-55821. The router must be returned within 30 days. Retention offer (three months at half price) declined.",
    limits: [
      "Most companies verify the account before they cancel. Put the details they usually ask for into the task (name, service address, account number), and only the ones you are ready to share.",
      "Some companies cancel only for the account holder, or only online or in person. Then the AI asks what the steps are, and you get them in the summary.",
      "The assistant never says PINs, passwords or one-time codes aloud. If the line asks for one, you type it yourself in the app. It goes to the line as keypad tones, and the AI never sees it.",
      "Cancellation lines can have long queues. The assistant waits on hold for up to 25 minutes, and hold time is billed as call time.",
      "Check your next statement. The transcript is your record of what the company said."
    ],
    faq: [
      ["Will the AI accept a discount instead of cancelling?", "Not unless you say so. If you write “Don't accept any offers”, it declines and asks again to cancel. If you write “Tell me the best offer first”, it asks, and the question of whether to take it shows up on your screen."],
      ["Can the AI cancel in my name?", "It says that it is an AI assistant calling on your behalf and gives the account details from your task. Whether the company accepts that is up to the company. Some want to hear from the account holder; then the summary says so."],
      ["What if the company only cancels online?", "The AI asks where and how to do it, and the steps end up in the summary."],
      ["Can it cancel a streaming service?", "If the service has a phone line that handles cancellations, yes. Many streaming services are cancelled in the account settings instead, and then you don't need a call at all."]
    ]
  },
  "call-insurance-company": {
    linkText: "Call your insurance company",
    short: "Claim status, what a plan covers, a denied claim, a new ID card.",
    title: "Call your insurance company without sitting on hold — CallForMe",
    description: "Check a claim status, ask what your plan covers or why a claim was denied. An AI assistant calls the insurer, gets through the menu, waits on hold and brings back a summary with a reference number.",
    h1: "Call your health, auto or home insurance company",
    lead: "Insurance calls mean a long phone menu, a wait on hold and a lot of numbers to read out. CallForMe makes the call for you. You write the question and the details, the AI asks, and you get the answer and the call reference number in writing.",
    tasks: [
      "Check the status of a claim and when it will be paid.",
      "Ask why a claim was denied and how to appeal.",
      "Ask whether a procedure, a specialist or a medication is covered, and whether it needs prior authorization.",
      "Ask whether a doctor or a facility is in network.",
      "Request a new insurance ID card or a copy of a document by mail or email."
    ],
    example: "Call my health insurance at the member services number on my card, (800) 555-0142. Member ID XJH 4471 2290, name Robert Chen, date of birth June 3, 1984. Ask about the status of claim 2026-118834 for an MRI on November 14. If it was denied, ask why and how to appeal. Get a call reference number.",
    onCall: [
      ["AI assistant", "Hi, this is an AI assistant calling on behalf of Robert Chen, a member. I'm calling about the status of a claim."],
      ["Representative", "I'll need the member ID and date of birth."],
      ["AI assistant", "The member ID is X-J-H 4471 2290, and the date of birth is June 3, 1984. The claim number is 2026-118834."],
      ["Representative", "That claim was denied because there was no prior authorization."],
      ["AI assistant", "I see. How can he appeal, and is there a deadline?"],
      ["Representative", "He can file an appeal within 180 days. The form is on the member portal. Your reference number for this call is 7741-22."]
    ],
    result: "A short summary and the full transcript are saved in your call history. For this call the summary would read like this:",
    summary: "Claim 2026-118834 (MRI, November 14) was denied: no prior authorization. Appeal within 180 days with the form on the member portal. Call reference 7741-22.",
    limits: [
      "Insurers verify the caller. Some talk to a third party only with the member's permission, and some want the member on the line. The AI says up front that it is an AI calling for you; what happens next is the insurer's decision.",
      "Put into the task only what you are ready to share. If the representative asks for something the task does not cover, such as the last four digits of a Social Security number, the question shows up on your screen and you decide whether to answer.",
      "PINs and passcodes are never said aloud. If the line asks for one, you type it yourself in the app, and it goes to the line as keypad tones.",
      "CallForMe does not give medical, legal or coverage advice. It asks your questions and writes down the answers.",
      "The assistant waits on hold for up to 25 minutes, and hold time is billed as call time."
    ],
    faq: [
      ["Will the insurer talk to an AI?", "It depends on the insurer and the question. General questions are usually answered for any caller; account questions need the member details, and some insurers want the member in person on the line. Either way the transcript shows what they said."],
      ["Can it get through the phone menu?", "Yes. The assistant listens to the menu, presses the keys that fit your goal and waits for a person."],
      ["Does it work for auto and home insurance?", "Yes. The questions change, but the call works the same way: claim status, how to reach the adjuster, what a policy covers."],
      ["Is the call recorded?", "No. The audio of real calls is not recorded. The text transcript and the summary stay in your account's call history."]
    ]
  },
  "call-pharmacy": {
    linkText: "Call a pharmacy",
    short: "Is my refill ready, is a medication in stock, what does it cost without insurance.",
    title: "Call a pharmacy about a refill, stock or a price — CallForMe",
    description: "Ask whether a prescription is ready, whether a medication is in stock, or what it costs without insurance. An AI assistant calls the pharmacy and sends you the answer.",
    h1: "Call a pharmacy: refills, stock and prices",
    lead: "Pharmacy lines are busy, and the automated system often can't answer the one question you have. CallForMe calls the pharmacy for you, gets through the menu to the pharmacy staff, asks your question and sends you the answer.",
    tasks: [
      "Check whether a refill is ready for pickup.",
      "Ask whether a medication in a given strength is in stock before you drive over.",
      "Ask the cash price of a prescription without insurance.",
      "Ask the pharmacy to request a refill from your doctor, or to transfer a prescription from another pharmacy.",
      "Check pharmacy hours, including weekend and holiday hours."
    ],
    example: "Call the pharmacy at (614) 555-0123. Ask whether the refill for Maria Lopez, date of birth 4/12/1979, is ready. If it isn't, ask when it will be. Also ask whether they have amoxicillin 500 mg capsules in stock.",
    onCall: [
      ["Phone menu", "For prescription refills, press 1. To speak with the pharmacy staff, press 2."],
      ["AI assistant", "(presses 2 and waits)"],
      ["Pharmacy", "Pharmacy, this is Dan."],
      ["AI assistant", "Hi Dan, this is an AI assistant calling for Maria Lopez. Is her refill ready? Her date of birth is April 12, 1979."],
      ["Pharmacy", "It'll be ready after 4 p.m. today."],
      ["AI assistant", "Thank you. Do you also have amoxicillin 500 milligram capsules in stock?"],
      ["Pharmacy", "Yes, we do."]
    ],
    result: "A short summary and the full transcript are saved in your call history. For this call the summary would read like this:",
    summary: "Refill for Maria Lopez ready after 4 p.m. today. Amoxicillin 500 mg capsules in stock. Spoke with Dan at the pharmacy.",
    limits: [
      "Pharmacies protect patient privacy. Some confirm a refill status for a caller who has the patient's name and date of birth; others discuss a prescription only with the patient. The AI says it is an AI calling for you, and the pharmacy decides.",
      "CallForMe does not give medical advice. It can pass your question on to the pharmacist and write down the answer, but it does not interpret it for you.",
      "Stock and prices change. Ask the pharmacy to set the item aside if it matters.",
      "The assistant does not read out card numbers. You pay at pickup or online.",
      "In a medical emergency, call 911 yourself."
    ],
    faq: [
      ["Can it call several pharmacies to find a medication in stock?", "Yes, one call per pharmacy. Each call is billed on its own, and a pharmacy that does not answer costs nothing."],
      ["Does it work with chain pharmacies?", "Yes, as long as there is a phone number. Chain pharmacies often start with an automated menu; the assistant listens and presses the option for the pharmacy staff."],
      ["What if the pharmacy asks for something I didn't put in the task?", "The question shows up on your screen. You type the answer, and the assistant says it."]
    ]
  },
  "schedule-doctor-dentist-appointment": {
    linkText: "Book or reschedule a doctor or dentist appointment",
    short: "A checkup, a cleaning, a new patient visit, moving or cancelling an appointment.",
    title: "Book or reschedule a doctor or dentist appointment by phone — CallForMe",
    description: "An AI assistant calls the front desk, asks for an open slot that fits your schedule, books or moves the appointment and sends you the date and time.",
    h1: "Book or reschedule a doctor or dentist appointment",
    lead: "Many offices still book by phone, during business hours, while you are at work. CallForMe calls the front desk for you. You write when you are free; the AI finds a slot that fits and sends you the confirmed date and time.",
    tasks: [
      "Book a checkup, a cleaning or a follow-up visit.",
      "Reschedule or cancel an appointment before the late-cancellation window.",
      "Ask whether the office takes your insurance and is accepting new patients.",
      "Ask to be put on the cancellation list for an earlier slot.",
      "Ask what to bring and how early to arrive."
    ],
    example: "Call Dr. Patel's dental office at (312) 555-0188 and move my cleaning from Thursday, January 14, at 10 a.m. to any morning the week after. Name: Michael Brown, date of birth 9/22/1990. If nothing is open, ask to be put on the cancellation list.",
    onCall: [
      ["AI assistant", "Good morning, this is an AI assistant calling for Michael Brown. He has a cleaning on Thursday, January 14, at 10 a.m. and would like to move it."],
      ["Front desk", "Sure. What's his date of birth?"],
      ["AI assistant", "September 22, 1990. He's looking for any morning the week of January 18."],
      ["Front desk", "I have Tuesday the 19th at 9:30."],
      ["AI assistant", "That works. Please book it."],
      ["Front desk", "He's all set for Tuesday, January 19, at 9:30."]
    ],
    result: "A short summary and the full transcript are saved in your call history. For this call the summary would read like this:",
    summary: "Cleaning moved to Tuesday, January 19, at 9:30 a.m. The Thursday, January 14 appointment is cancelled.",
    limits: [
      "The AI books only within what you allow. Give it the days and times that work for you; if the office offers something else, the question shows up on your screen.",
      "Offices ask for a date of birth and often for insurance details. Put them in the task only if you are ready to share them.",
      "Some offices want a new patient to fill out forms online or to call in person. The AI asks what is needed and puts it in the summary.",
      "CallForMe does not give medical advice. In an emergency, call 911."
    ],
    faq: [
      ["Will the office book an appointment with an AI?", "A booking needs the patient's name, date of birth and a time that works, and the assistant gives them from your task. It says up front that it is an AI calling for you; the office decides. If they want to speak with you, the summary says so."],
      ["Can it pick a time for me?", "Yes, within the times you give. You can also follow the call live and choose from the options yourself."],
      ["Does it work for vets, physical therapists and other offices?", "Yes. Any office that books by phone works the same way."],
      ["What if the office wants to call me back?", "Put your own phone number in the task, and the assistant passes it on."]
    ]
  },
  "dispute-a-bill": {
    linkText: "Ask about a charge or dispute a bill",
    short: "A medical bill, a phone or utility bill, a charge you don't recognize.",
    title: "Call to question a bill or dispute a charge — CallForMe",
    description: "A charge you don't recognize or a bill that looks wrong? An AI assistant calls the company or billing office, asks what the charge is for, asks for a correction, an itemized bill or a payment plan, and saves what they said.",
    h1: "Ask about a charge or dispute a bill by phone",
    lead: "Questioning a bill takes patience: a menu, a wait, then reading out account and invoice numbers. CallForMe makes the call for you. The AI asks what the charge is for, asks for the fix you want and writes down the answer and the name of the person you spoke with.",
    tasks: [
      "Ask what a charge on a phone, internet or utility bill is for.",
      "Ask a hospital or clinic billing office for an itemized bill.",
      "Ask to remove a late fee, or a charge for a service you already cancelled.",
      "Ask for a payment plan and what the monthly amount would be.",
      "Ask a merchant about a charge on your card statement that you don't recognize."
    ],
    example: "Call the hospital billing office at (617) 555-0164 about account 55302178 for Linda Park. The bill shows $1,240 for a visit on October 2. Ask for an itemized bill by email to linda.park@example.com, and ask whether a payment plan is available. Don't agree to anything yet.",
    onCall: [
      ["AI assistant", "Hello, this is an AI assistant calling on behalf of Linda Park about a bill. The account number is 55302178."],
      ["Billing office", "Can you confirm the patient's date of birth?"],
      ["AI assistant", "One moment, please. (The question shows up on Linda's screen. She types the date, and the assistant says it.) It's March 8, 1975."],
      ["Billing office", "Thank you. I can email an itemized statement today, and we offer payment plans of up to 12 months."],
      ["AI assistant", "Please email the statement to linda dot park at example dot com. She'll decide on a payment plan after she reviews it. May I have your name?"],
      ["Billing office", "This is Carla."]
    ],
    result: "A short summary and the full transcript are saved in your call history. For this call the summary would read like this:",
    summary: "Itemized statement for account 55302178 to be emailed today. Payment plans of up to 12 months are available; nothing agreed yet. Spoke with Carla in billing.",
    limits: [
      "To dispute a card charge with your bank, the bank usually needs the cardholder, or a dispute filed in its app. The AI can call the merchant first and ask; you file the dispute with your bank yourself.",
      "The assistant never says card numbers, PINs or passwords aloud. If the line asks for one, you type it yourself in the app, and it goes to the line as keypad tones.",
      "The AI can ask for a correction, but it cannot make the company agree. Whatever they promise is in the transcript.",
      "CallForMe does not give legal or financial advice."
    ],
    faq: [
      ["Can the AI negotiate a medical bill?", "It asks for what you tell it to ask for: an itemized bill, a correction, a discount for paying in full, a payment plan. If they offer something your task does not cover, the question shows up on your screen before the AI agrees to anything."],
      ["What if they need to confirm my identity?", "Any question the AI can't answer from the task shows up on your screen. You type the answer, and the assistant says it. PINs and codes you type yourself; they go to the line as keypad tones."],
      ["Do I get a record of the call?", "Yes. The transcript and a short summary are saved in your call history, with the representative's name and a reference number if they gave them."]
    ]
  },
  "call-property-manager": {
    linkText: "Call a landlord or property manager",
    short: "A repair request, a lease renewal, the security deposit, parking or noise.",
    title: "Call your landlord or property manager — CallForMe",
    description: "Report a repair, follow up on a maintenance request, ask about a lease renewal or your security deposit. An AI assistant calls the leasing office or landlord and gets a time and a name.",
    h1: "Call your landlord or property manager",
    lead: "The leasing office is open while you are at work, and repair requests get lost when nobody follows up. CallForMe calls for you, explains the problem clearly, asks when someone will come and writes down who you spoke with.",
    tasks: [
      "Report a repair: a leak, no hot water, a broken appliance, heat or AC not working.",
      "Follow up on a maintenance request that was never handled.",
      "Ask about lease renewal terms or the notice needed to move out.",
      "Ask when the security deposit will be returned and whether there are deductions.",
      "Ask about parking, packages, pets or noise rules."
    ],
    example: "Call my leasing office at (512) 555-0176. I'm Kevin Ross in unit 3B. The kitchen sink has been leaking under the cabinet since Monday. I put in maintenance request 20931 on Tuesday and nobody came. Ask when a technician can come. I'm home weekdays after 5 p.m. and anytime Saturday.",
    onCall: [
      ["AI assistant", "Hi, this is an AI assistant calling for Kevin Ross in unit 3B. He reported a leak under the kitchen sink on Tuesday, request number 20931, and no one has come yet."],
      ["Leasing office", "Let me look. I see it. Our tech can come Thursday between 1 and 3."],
      ["AI assistant", "He's home weekdays after 5 p.m. or anytime Saturday. Would either of those work?"],
      ["Leasing office", "Saturday at 10 works. I'll mark it urgent."],
      ["AI assistant", "Thank you. May I have your name?"],
      ["Leasing office", "It's Tara."]
    ],
    result: "A short summary and the full transcript are saved in your call history. For this call the summary would read like this:",
    summary: "Leak in unit 3B, request 20931. Technician scheduled for Saturday at 10 a.m., marked urgent. Spoke with Tara at the leasing office.",
    limits: [
      "If you smell gas, or there is a fire or a flood that puts people at risk, call 911 or your gas company's emergency line yourself first.",
      "A phone call is not written notice. If your lease requires written notice, for example to move out, the AI asks how to send it, and you send it yourself.",
      "CallForMe does not give legal advice about tenant rights.",
      "If the landlord wants to speak with you directly, the AI passes that on and you decide."
    ],
    faq: [
      ["Will the AI argue with my landlord?", "It stays polite and sticks to your goal. It repeats your request and asks for a date and a name. It does not threaten anyone or make legal claims."],
      ["What if the office only takes requests through a portal?", "The AI asks, and the summary says where to file the request."],
      ["Can I follow the call?", "Yes. You see a live transcript and can type a reply at any moment."]
    ]
  },
  "call-restaurant": {
    linkText: "Call a restaurant",
    short: "A reservation, a large party, today's hours, a dietary question.",
    title: "Call a restaurant to book a table or ask a question — CallForMe",
    description: "Book a table, ask about a large party, gluten-free options or today's hours. An AI assistant calls the restaurant and sends you the answer.",
    h1: "Call a restaurant: reservations, hours and questions",
    lead: "Plenty of restaurants still take reservations and questions only by phone, and the line is busiest when you finally have time to call. CallForMe calls for you, asks your question, books the table if there is one and sends you the details.",
    tasks: [
      "Book a table for a date, a time and a party size, with a backup time.",
      "Ask about a large party or a private room.",
      "Ask about gluten-free, vegan or allergy-friendly options.",
      "Check today's hours, the wait time or whether they take walk-ins.",
      "Place a pickup order when the restaurant lets you pay at pickup."
    ],
    example: "Call Lucia's Trattoria at (415) 555-0131. Book a table for 4 this Saturday at 7:30 p.m. under the name Sarah Kim; anything from 7:00 to 8:00 is fine. Ask if they have gluten-free pasta. My number for the reservation is (415) 555-0102.",
    onCall: [
      ["AI assistant", "Hi, this is an AI assistant calling for Sarah Kim. I'd like to book a table for four this Saturday at 7:30."],
      ["Host", "7:30 is full. I have 8:15."],
      ["AI assistant", "Is there anything at 7:00 or 7:15?"],
      ["Host", "7:00 works."],
      ["AI assistant", "Great, please book 7:00 for four under Sarah Kim. Her number is 415-555-0102. Do you have gluten-free pasta?"],
      ["Host", "Yes, we have a gluten-free penne."]
    ],
    result: "A short summary and the full transcript are saved in your call history. For this call the summary would read like this:",
    summary: "Table for 4 booked for Saturday at 7:00 p.m. under Sarah Kim. Gluten-free penne available.",
    limits: [
      "The AI does not read out card numbers. If a restaurant needs a card to hold the table, the AI asks for another way, or tells you to book online.",
      "If the restaurant takes bookings only online, the AI asks and tells you.",
      "Allergy answers come from the restaurant. Confirm with your server if an allergy is serious.",
      "Put a phone number in the task if the restaurant needs one for the booking."
    ],
    faq: [
      ["Will a restaurant take a reservation from an AI?", "A booking needs a name, a time and a party size, and the assistant gives all three. It says up front that it is an AI calling for you; the restaurant decides."],
      ["Can it call another restaurant if the first one is full?", "Start a new call for the next restaurant. Each call is billed on its own, and a restaurant that does not answer costs nothing."],
      ["What does a call like this cost?", "A three-minute call to a US number costs about $1.05. Your first call is free, up to 3 minutes, when you sign in with Google, Facebook or Telegram."]
    ]
  },
  "call-for-quotes": {
    linkText: "Call around for prices and availability",
    short: "Tire shops, auto repair, plumbers, movers: get a price and a date before you commit.",
    title: "Call around for quotes and availability — CallForMe",
    description: "Need a price from a tire shop, a plumber or a mover? An AI assistant calls each business, asks the same questions and saves each answer as a written summary in your call history.",
    h1: "Call around for prices and availability",
    lead: "Getting three quotes means three calls, the same questions each time, and notes on a scrap of paper. CallForMe makes each call for you, asks the questions you wrote and saves each answer as a written summary.",
    tasks: [
      "Ask a tire shop whether a size is in stock and what it costs installed.",
      "Ask an auto shop for a rough price on brakes or an oil change, and the next opening.",
      "Ask a plumber, electrician or handyman when they can come and what the service call fee is.",
      "Ask a moving company for a rough quote and which dates are open.",
      "Ask a store whether an item is in stock and whether they will hold it."
    ],
    example: "Call Main Street Tire at (602) 555-0155. Ask if they have four 225/65R17 tires in stock, the price installed with balancing, and the soonest appointment this week. Don't book anything; just get the prices and times.",
    onCall: [
      ["AI assistant", "Hi, this is an AI assistant calling for a customer. Do you have four 225/65R17 tires in stock?"],
      ["Shop", "We've got two brands in that size, $142 and $189 per tire."],
      ["AI assistant", "What would the total be for the $142 tires, installed and balanced?"],
      ["Shop", "Installation is $25 a tire, so $668 plus tax."],
      ["AI assistant", "And what's the soonest appointment this week?"],
      ["Shop", "Wednesday at 2."]
    ],
    result: "A short summary and the full transcript are saved in your call history. For this call the summary would read like this:",
    summary: "Main Street Tire: 225/65R17 in stock, $142 or $189 per tire. Cheaper set: $668 plus tax, installed and balanced. Soonest opening: Wednesday at 2 p.m. Nothing booked.",
    limits: [
      "A price over the phone is an estimate. Many contractors need to see the job before they commit to a price.",
      "Each business is a separate call that you start, billed on its own. A call nobody answers, or to a busy line, is free.",
      "The AI does not book anything unless you tell it to, and it never reads out card numbers.",
      "You need the phone number of each business."
    ],
    faq: [
      ["Can I compare the answers?", "Each call has its own summary in your call history, so you can read them one after another and compare."],
      ["Will a business give a price to an AI?", "Many quote a standard price to any caller. Some want to see the job first, or call you back; put your number in the task if that's fine with you."],
      ["Can it call a business in Spanish?", "Yes. Spanish is one of the 13 call languages. Pick it for the call, or leave the language on auto-detect."]
    ]
  },
  "call-dmv": {
    linkText: "Call the DMV or a government office",
    short: "Appointments, which documents to bring, the status of a title or a permit.",
    title: "Call the DMV or a government office — CallForMe",
    description: "Ask the DMV, a county office or a city permit office about appointments, documents or the status of an application. An AI assistant waits on hold, asks your questions and saves the answers.",
    h1: "Call the DMV or another government office",
    lead: "Government phone lines often mean a long menu and a long wait. CallForMe makes the call for you. It gets through the menu, waits on hold, asks your questions and saves the answers, so you can do something else meanwhile.",
    tasks: [
      "Ask which documents to bring for a REAL ID, a license renewal or a title transfer.",
      "Ask about appointment availability, or whether walk-ins are accepted.",
      "Check the status of a title, a registration or a permit application.",
      "Ask a county or city office about a property tax bill, a permit or a records request.",
      "Ask which form to use and where to send it."
    ],
    example: "Call the DMV at (916) 555-0137. Ask which documents I need to bring for a REAL ID if I already have a California driver's license, and whether I need an appointment at the downtown office. Wait on hold if needed.",
    onCall: [
      ["Phone menu", "For driver's license and ID card questions, press 2."],
      ["AI assistant", "(presses 2, then waits on hold in silence)"],
      ["Agent", "DMV, how can I help you?"],
      ["AI assistant", "Hi, this is an AI assistant calling for a California license holder. Which documents does she need to bring for a REAL ID?"],
      ["Agent", "Proof of identity, like a passport or a birth certificate, proof of her Social Security number, and two proofs of address. The full list is on our website."],
      ["AI assistant", "Thank you. Does she need an appointment at the downtown office?"],
      ["Agent", "Appointments are recommended. She can book one online."]
    ],
    result: "A short summary and the full transcript are saved in your call history. For this call the summary would read like this:",
    summary: "REAL ID: bring proof of identity (passport or birth certificate), proof of Social Security number and two proofs of address; full list on the DMV website. Appointment at the downtown office recommended; book online.",
    limits: [
      "Government offices often discuss a record only with the person it belongs to. The AI says it is an AI calling for you; the office decides what it shares.",
      "The assistant waits on hold for up to 25 minutes, and a call can last up to 40 minutes. Hold time is billed as call time: 25 minutes on hold costs about $8.75.",
      "If the line is busy, the call is free and you can try again later.",
      "The AI does not fill in forms or give legal advice. It asks your questions and writes down the answers."
    ],
    faq: [
      ["What if the hold lasts longer than 25 minutes?", "The assistant hangs up. You pay for the time on the line, and you can try again at another time of day."],
      ["Can it book a DMV appointment?", "If the office books appointments by phone and you give the details they ask for, yes. If the office books online only, the AI tells you so."],
      ["Does it work for city and county offices?", "Yes. Any office with a phone line works: the county clerk, a permit office, the tax assessor, a court clerk's office for general questions."]
    ]
  }
};
