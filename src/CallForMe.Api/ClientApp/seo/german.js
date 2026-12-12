// German pages for people in Germany and Austria (/de/): a short home page and pages for calls people would rather
// hand off. They are written for locals, in German, and have no versions in the other languages, so they live apart
// from the ru/uk/en pages (content.js) and from the country pages for newcomers (countries.js: germany, austria).
// Only describe what the product does: the price is CallPricing.CreditsPerMinuteUsd (0.35 for +49 and +43), hold
// and call limits are AppOptions.MaxHoldMinutes / MaxCallMinutes (25 / 40), menus are press_digits, codes are
// request_secret_code and questions for the user are ask_user (GeminiLive/GeminiCallPrompt.cs), voicemail is
// CallLimits.Voicemail. The app shows money in euros in European time zones (utils/money.js) and opens in German
// with ?lang=de (utils/address.js). Change the text here when those change.
// German numbers are the Bundesnetzagentur's "Drama Numbers" for media (030 23125 xxx, 040 66969 xxx,
// 069 90009 xxx, 0221 4710 xxx, 089 99998 xxx, 0171 39200 xx, 0176 040690 xx); Austria has no such range, so
// Austrian numbers are only shown as "+43 1 …".

export const deLang = "de";
export const deHomePath = "/de/";
// The app opens in German from these pages.
export const deAppPath = "/?action=new-call&lang=de";
export const deAppHomePath = "/?app=1&lang=de";

export const deUseCaseSlugs = [
  "kuendigen-per-telefon",
  "arzttermin-vereinbaren",
  "versicherung-anrufen",
  "hausverwaltung-vermieter-anrufen",
  "handwerker-angebote-einholen",
  "behoerde-anrufen",
  "restaurant-reservieren"
];

// The same keys as ui.ru/uk/en in content.js, for the page frame (header, footer, FAQ, hero).
export const deUi = {
  htmlLang: "de",
  ogLocale: "de_DE",
  langName: "Deutsch",
  home: "Startseite",
  openApp: "CallForMe öffnen",
  ctaButton: "Für mich anrufen",
  freeCall: "Der erste Anruf ist kostenlos: bis zu 3 Minuten, wenn Sie sich mit Google, Facebook oder Telegram anmelden.",
  useCasesTitle: "Wofür Sie CallForMe nutzen können",
  tasksTitle: "Was CallForMe für Sie erledigen kann",
  faqTitle: "Häufige Fragen",
  limitsTitle: "Gut zu wissen",
  languagesLabel: "Sprachen",
  breadcrumbsLabel: "Navigation",
  footer: "CallForMe – ein KI-Assistent, der für Sie telefoniert."
};

const steps = [
  ["Aufgabe schreiben", "Geben Sie die Nummer mit Ländervorwahl ein: Aus 030 23125 017 wird +49 30 23125 017, österreichische Nummern beginnen mit +43. Schreiben Sie dazu, was Sie brauchen: kündigen, einen Termin vereinbaren, nach dem Stand fragen, einen Preis erfragen. Nennen Sie die Angaben, nach denen gefragt wird, etwa Kundennummer, Vertragsnummer oder Geburtsdatum, aber nur die, die Sie weitergeben möchten."],
  ["Die KI ruft an", "CallForMe wählt eine echte Telefonnummer. Der Assistent sagt zu Beginn, dass er ein KI-Assistent ist und in Ihrem Auftrag anruft. Er drückt im Sprachmenü die passenden Tasten, wartet in der Warteschleife und spricht mit der Person, die abhebt."],
  ["Mitlesen oder laufen lassen", "Sie lesen das Gespräch live mit. Wählen Sie eine vorgeschlagene Antwort, tippen Sie selbst etwas ein, oder lassen Sie die KI im Autopilot selbst antworten. Fragt die andere Seite etwas, das Ihre Aufgabe nicht abdeckt, erscheint die Frage auf Ihrem Bildschirm. Nach dem Anruf bekommen Sie eine kurze Zusammenfassung."]
];

const price = "Ein Anruf zu den meisten deutschen und österreichischen Nummern, Festnetz wie Handy, kostet 0,35 Credits pro Minute und wird sekundengenau abgerechnet (1 Credit entspricht etwa 1 US-Dollar). Ein Anruf von 10 Minuten kostet also 3,50 Credits. Einige Mobilfunknetze und Sondernummern sind teurer; die App zeigt Ihnen den Preis für die Nummer vor dem Anruf. Die App zeigt Ihnen die Preise in Euro, und Sie bezahlen in Euro per Karte, Apple Pay oder Google Pay. Hebt niemand ab oder ist besetzt, kostet der Anruf nichts. Zeit in der Warteschleife zählt als Gesprächszeit.";

// Section titles and texts for the German task pages (the same keys as usUi in us.js).
export const deSetUi = {
  sectionTitle: "Anrufe, die CallForMe für Sie übernimmt",
  otherTitle: "Weitere Anrufe, die die KI für Sie erledigt",
  typeTitle: "Was Sie eingeben",
  onCallTitle: "Was die KI am Telefon sagt",
  onCallNote: "Ein Beispiel. Bei einem echten Anruf geht der Assistent auf das ein, was die andere Seite sagt, und bleibt bei Ihrem Ziel.",
  resultTitle: "Was Sie zurückbekommen",
  howTitle: "So funktioniert es",
  steps,
  assistants: ["Sie können den Anruf auch aus Claude oder ChatGPT starten, mit dem CallForMe-Connector.", "/docs/mcp/", "So verbinden Sie ihn (auf Englisch)"],
  priceTitle: "Was es kostet",
  price,
  ctaTitle: "Geben Sie Ihr nächstes Telefonat ab",
  ctaText: "Öffnen Sie die App, tippen Sie auf „Neuer Anruf“, geben Sie die Nummer mit +49 oder +43 ein und schreiben Sie in einfachen Worten, was Sie brauchen."
};

const summaryNote = "Zusammenfassung und vollständiges Gesprächsprotokoll werden in Ihrem Anrufverlauf gespeichert. Für diesen Anruf sähe die Zusammenfassung so aus:";

export const deHome = {
  // The block of links to these pages in the English footer of the landing page.
  landingTitle: "Auf Deutsch",
  landingHome: "CallForMe auf Deutsch",
  title: "CallForMe – der KI-Assistent, der für Sie telefoniert",
  description: "Kündigen, Arzttermin, Versicherung, Hausverwaltung, Handwerker: Ein KI-Assistent ruft für Sie an, kommt durchs Sprachmenü, wartet in der Warteschleife und schickt Ihnen eine Zusammenfassung.",
  h1: "Der KI-Assistent, der für Sie telefoniert",
  lead: "CallForMe führt echte Telefonate für Sie: mit Arztpraxen, Versicherungen, Hausverwaltungen, Ämtern, Handwerkern und Restaurants in Deutschland und Österreich. Sie schreiben, was Sie brauchen. Der Assistent ruft an, sagt gleich zu Beginn, dass er ein KI-Assistent ist und in Ihrem Auftrag anruft, und schickt Ihnen danach eine Zusammenfassung.",
  audience: "Für alle, die ungern telefonieren, keine Zeit für die Warteschleife haben oder während der Sprechzeiten selbst arbeiten.",
  featuresTitle: "Was Sie während des Anrufs sehen",
  features: [
    "Das Gespräch live als Text.",
    "Antwortvorschläge, die Sie mit einem Tipp senden.",
    "Ein Feld für Ihre eigene Antwort, die der Assistent ausspricht.",
    "Einen Autopiloten: Die KI antwortet selbst und fragt Sie, wenn sie unsicher ist. Sie können jederzeit eingreifen.",
    "Nach dem Anruf eine Zusammenfassung und das Gesprächsprotokoll."
  ],
  languagesTitle: "Auch für Anrufe im Ausland",
  languagesText: "Der Assistent spricht neben Deutsch auch Englisch, Französisch, Italienisch, Spanisch, Niederländisch, Schwedisch, Dänisch, Norwegisch, Polnisch, Tschechisch, Russisch und Ukrainisch. Sie schreiben auf Deutsch, er führt das Gespräch in der Sprache der anderen Seite, zum Beispiel mit einem Hotel in Italien, und Sie lesen die Übersetzung mit.",
  faq: [
    ["Weiß die andere Seite, dass eine KI anruft?", "Ja. Zu Beginn jedes Anrufs sagt der Assistent, dass er ein KI-Assistent ist und in Ihrem Auftrag anruft."],
    ["Muss ich selbst sprechen?", "Nein. Sie schreiben Ihre Aufgabe, und der Assistent führt das Gespräch. Sie können live mitlesen, eine vorgeschlagene Antwort wählen oder selbst etwas eintippen, das der Assistent dann sagt."],
    ["Ist das ein echter Anruf?", "Ja. CallForMe wählt eine normale Telefonnummer, im Festnetz oder auf dem Handy."],
    ["Wird das Gespräch aufgezeichnet?", "Nein. Der Ton echter Anrufe wird nicht aufgezeichnet. Das Gesprächsprotokoll als Text und die Zusammenfassung bleiben in Ihrem Anrufverlauf."],
    ["Gibt es die App auf Deutsch?", "Ja. Über die Links auf dieser Seite öffnet sich die App auf Deutsch; die Sprache lässt sich auch in der App umstellen."],
    ["Was kostet ein Anruf?", `${deUi.freeCall} Danach kostet eine Minute zu den meisten deutschen und österreichischen Nummern 0,35 Credits, sekundengenau abgerechnet; einige Mobilfunknetze und Sondernummern sind teurer. Hebt niemand ab oder ist besetzt, kostet der Anruf nichts.`]
  ]
};

export const deUseCases = {
  "kuendigen-per-telefon": {
    linkText: "Verträge per Telefon kündigen",
    short: "Fitnessstudio, Handy- oder Internetvertrag: kündigen, Vertragsende erfragen, Bestätigung anfordern.",
    title: "Vertrag per Telefon kündigen lassen: Fitnessstudio, Handy, Internet | CallForMe",
    description: "Ein KI-Assistent ruft für Sie beim Anbieter an, kommt durchs Sprachmenü und die Warteschleife, fragt nach Kündigungsfrist und Vertragsende, lehnt Angebote ab und fordert eine Kündigungsbestätigung an.",
    h1: "Kündigen per Telefon, ohne selbst in der Warteschleife zu hängen",
    lead: "Wer kündigen will, landet oft erst im Sprachmenü, dann in der Warteschleife und schließlich bei jemandem, der Sie mit einem Angebot halten möchte. CallForMe übernimmt den Anruf. Die KI nennt Ihre Vertragsdaten, sagt, dass Sie kündigen möchten, lehnt Angebote ab, wenn Sie das so wünschen, und lässt sich Vertragsende und Kündigungsbestätigung nennen.",
    tasks: [
      "Fitnessstudio, Handyvertrag, DSL- oder Kabelvertrag, ein Abo oder eine Zusatzoption kündigen.",
      "Kündigungsfrist und Vertragsende erfragen.",
      "Rückgewinnungsangebote ablehnen oder sich erst das beste Angebot nennen lassen.",
      "Fragen, ob und wie Router oder Receiver zurückgeschickt werden müssen.",
      "Eine Kündigungsbestätigung per E-Mail anfordern."
    ],
    example: "Bitte bei meinem Fitnessstudio anrufen: +49 89 99998 214. Mitgliedsnummer 20417, Thomas Becker, geboren am 12.05.1986. Kündigung zum nächstmöglichen Termin. Fragen, wann der Vertrag endet und ob die Kündigung am Telefon reicht. Keine Angebote annehmen. Die Bestätigung bitte an thomas.becker@example.com.",
    onCall: [
      ["KI-Assistent", "Guten Tag, hier spricht ein KI-Assistent im Auftrag von Thomas Becker. Er möchte seine Mitgliedschaft kündigen, Mitgliedsnummer 20417."],
      ["Studio", "Können Sie mir sein Geburtsdatum nennen?"],
      ["KI-Assistent", "Der 12. Mai 1986."],
      ["Studio", "Danke. Wenn er bleibt, könnten wir ihm drei Monate zum halben Preis anbieten."],
      ["KI-Assistent", "Vielen Dank, aber er möchte kündigen. Zu wann endet der Vertrag, und reicht die Kündigung am Telefon?"],
      ["Studio", "Der Vertrag endet am 31. Juli. Ich trage die Kündigung ein, die Bestätigung kommt per E-Mail."],
      ["KI-Assistent", "Bitte schicken Sie sie an thomas punkt becker at example punkt com."]
    ],
    result: summaryNote,
    summary: "Mitgliedschaft 20417 gekündigt zum 31. Juli. Die Bestätigung kommt per E-Mail an thomas.becker@example.com. Angebot (drei Monate zum halben Preis) abgelehnt.",
    limits: [
      "Ein Anruf ersetzt keine schriftliche Kündigung, wenn Ihr Vertrag eine bestimmte Form verlangt, etwa die Textform. Der Assistent fragt nach, wie Sie wirksam kündigen, und die Antwort steht in der Zusammenfassung. Viele Anbieter haben außerdem einen Kündigungsbutton auf ihrer Website.",
      "Heben Sie die Kündigungsbestätigung auf und prüfen Sie die nächste Abrechnung. Das Gesprächsprotokoll zeigt, was gesagt wurde.",
      "Anbieter prüfen, wer anruft. Schreiben Sie nur die Daten in die Aufgabe, die Sie weitergeben möchten. Kennwörter und PINs spricht der Assistent nie aus: Verlangt ein Sprachmenü eine PIN, tippen Sie sie selbst in der App ein, sie geht als Tastentöne an die Leitung, und die KI sieht sie nicht. Verlangt ein Mitarbeiter ein Kennwort, möchte er vielleicht mit Ihnen selbst sprechen.",
      "Manche Anbieter nehmen eine Kündigung nur vom Vertragsinhaber persönlich an. Dann steht das in der Zusammenfassung.",
      "Der Assistent wartet bis zu 25 Minuten in der Warteschleife; diese Zeit wird als Gesprächszeit berechnet."
    ],
    faq: [
      ["Nimmt die KI ein Angebot statt der Kündigung an?", "Nur wenn Sie das wollen. Schreiben Sie „Keine Angebote annehmen“, lehnt sie ab und bleibt bei der Kündigung. Schreiben Sie „Erst das beste Angebot nennen lassen“, fragt sie danach, und die Entscheidung erscheint auf Ihrem Bildschirm."],
      ["Ist eine Kündigung am Telefon wirksam?", "Das hängt von Ihrem Vertrag ab, und CallForMe gibt keine Rechtsberatung. Der Assistent fragt den Anbieter, ob die telefonische Kündigung genügt, und lässt sich eine Bestätigung schicken. Verlangt der Vertrag die Textform, kündigen Sie zusätzlich per E-Mail, Brief oder Kündigungsbutton."],
      ["Kann die KI in meinem Namen kündigen?", "Sie sagt, dass sie ein KI-Assistent ist, der in Ihrem Auftrag anruft, und nennt die Vertragsdaten aus Ihrer Aufgabe. Ob der Anbieter das akzeptiert, entscheidet er."],
      ["Wird das Gespräch aufgezeichnet?", "Nein. Der Ton echter Anrufe wird nicht aufgezeichnet. Das Gesprächsprotokoll als Text und die Zusammenfassung bleiben in Ihrem Anrufverlauf."]
    ]
  },
  "arzttermin-vereinbaren": {
    linkText: "Arzttermin vereinbaren",
    short: "Hausarzt, Facharzt oder Zahnarzt: Termin vereinbaren, verschieben oder absagen.",
    title: "Arzttermin telefonisch vereinbaren lassen: Hausarzt, Facharzt, Zahnarzt | CallForMe",
    description: "Die Praxis ist ständig besetzt? Ein KI-Assistent ruft für Sie an, fragt nach einem Termin, der zu Ihren Zeiten passt, verschiebt oder sagt ab und schickt Ihnen Datum und Uhrzeit.",
    h1: "Arzttermin vereinbaren, ohne selbst anzurufen",
    lead: "Viele Praxen vergeben Termine vor allem am Telefon, oft nur zu bestimmten Zeiten, und die Leitung ist besetzt. CallForMe ruft für Sie an. Sie schreiben, wann Sie können, die KI vereinbart einen passenden Termin und schickt Ihnen Datum und Uhrzeit.",
    tasks: [
      "Einen Termin beim Hausarzt, Facharzt oder Zahnarzt vereinbaren, etwa für eine Vorsorge oder eine Kontrolle.",
      "Einen Termin verschieben oder rechtzeitig absagen.",
      "Fragen, ob die Praxis neue Patienten aufnimmt und ob Sie eine Überweisung brauchen.",
      "In Österreich fragen, ob die Ordination einen Kassenvertrag hat oder eine Wahlarztpraxis ist.",
      "Fragen, ob ein Rezept oder eine Überweisung zum Abholen bereitliegt."
    ],
    example: "Bitte bei der Zahnarztpraxis Dr. Krüger anrufen: +49 40 66969 352. Meine Kontrolle am Donnerstag, 14. Januar, um 10 Uhr auf einen Vormittag in der Woche danach verschieben. Julia Schneider, geboren am 22.09.1990, gesetzlich versichert. Wenn nichts frei ist, auf die Warteliste setzen lassen.",
    onCall: [
      ["Praxis", "Zahnarztpraxis Dr. Krüger, Sie sprechen mit Frau Yilmaz."],
      ["KI-Assistent", "Guten Morgen, hier spricht ein KI-Assistent im Auftrag von Julia Schneider. Sie hat am Donnerstag, dem 14. Januar, um 10 Uhr eine Kontrolle und möchte den Termin verschieben."],
      ["Praxis", "Wie ist das Geburtsdatum?"],
      ["KI-Assistent", "Der 22. September 1990. Ideal wäre ein Vormittag in der Woche ab dem 18. Januar."],
      ["Praxis", "Ich hätte Dienstag, den 19., um 9:30 Uhr."],
      ["KI-Assistent", "Das passt. Bitte tragen Sie den Termin ein."]
    ],
    result: summaryNote,
    summary: "Kontrolle verschoben auf Dienstag, 19. Januar, 9:30 Uhr. Der Termin am 14. Januar ist abgesagt. Gesprochen mit Frau Yilmaz.",
    limits: [
      "Bei akuten Beschwerden außerhalb der Sprechzeiten erreichen Sie in Deutschland den ärztlichen Bereitschaftsdienst unter 116117, in Österreich die Gesundheitsberatung unter 1450. Im Notfall rufen Sie selbst die 112 an, in Österreich auch die 144.",
      "Die KI vereinbart nur Termine in dem Rahmen, den Sie vorgeben. Schlägt die Praxis etwas anderes vor, erscheint die Frage auf Ihrem Bildschirm.",
      "Praxen fragen meist nach Geburtsdatum und Versicherung. Schreiben Sie diese Angaben nur in die Aufgabe, wenn Sie sie weitergeben möchten.",
      "Manche Praxen vergeben Termine nur online oder bitten neue Patienten, persönlich vorbeizukommen. Dann fragt die KI nach dem Weg und schreibt ihn in die Zusammenfassung.",
      "CallForMe gibt keine medizinischen Ratschläge."
    ],
    faq: [
      ["Vereinbart eine Praxis einen Termin mit einer KI?", "Für einen Termin braucht die Praxis Name, Geburtsdatum und eine passende Zeit, und der Assistent nennt sie aus Ihrer Aufgabe. Er sagt gleich zu Beginn, dass er ein KI-Assistent ist; ob die Praxis den Termin so vergibt, entscheidet sie."],
      ["Kann die KI eine Uhrzeit für mich auswählen?", "Ja, innerhalb der Zeiten, die Sie angeben. Sie können den Anruf auch live mitlesen und selbst wählen."],
      ["Was, wenn die Praxis zurückrufen will?", "Schreiben Sie Ihre eigene Telefonnummer in die Aufgabe; der Assistent gibt sie weiter. Der Anruf selbst kommt von einer Nummer, die die Praxis nicht kennt."],
      ["Geht das auch beim Tierarzt oder in der Physiotherapie?", "Ja. Jede Praxis, die Termine telefonisch vergibt, funktioniert genauso."]
    ]
  },
  "versicherung-anrufen": {
    linkText: "Versicherung oder Krankenkasse anrufen",
    short: "Stand einer Schadensmeldung, Kostenübernahme, fehlende Unterlagen, Beitragsfragen.",
    title: "Versicherung oder Krankenkasse anrufen lassen, ohne Warteschleife | CallForMe",
    description: "Stand der Schadensregulierung, Kostenübernahme, fehlende Unterlagen: Ein KI-Assistent ruft Ihre Versicherung oder Krankenkasse an, wartet in der Warteschleife und schickt Ihnen die Antwort mit Schadennummer.",
    h1: "Versicherung oder Krankenkasse anrufen lassen",
    lead: "Bei der Versicherung heißt es oft: Sprachmenü, Warteschleife, Versicherungsnummer durchgeben. CallForMe übernimmt den Anruf. Sie schreiben Ihre Frage und die Angaben dazu, die KI fragt nach, und Sie bekommen die Antwort schriftlich, mit Schadennummer oder Aktenzeichen.",
    tasks: [
      "Den Stand einer Schadensmeldung bei der Kfz-, Hausrat- oder Haftpflichtversicherung erfragen.",
      "Fragen, welche Unterlagen noch fehlen und wohin Sie sie schicken sollen.",
      "Bei der Krankenkasse fragen, ob eine Leistung übernommen wird oder ob Sie dafür einen Antrag brauchen.",
      "Eine Bescheinigung oder eine neue Versichertenkarte anfordern.",
      "Nach der Kündigungsfrist oder einer Beitragsänderung fragen."
    ],
    example: "Bitte bei meiner Kfz-Versicherung anrufen: +49 221 4710 186. Versicherungsnummer KV 448 120 77, Markus Weber, Schadennummer 2026-55821, Auffahrunfall am 3. November. Fragen, wie der Stand ist, ob noch Unterlagen fehlen und wann reguliert wird.",
    onCall: [
      ["Sprachmenü", "Wenn Sie einen Schaden melden oder zu einem bestehenden Schaden anrufen, drücken Sie die 2."],
      ["KI-Assistent", "(drückt die 2 und wartet)"],
      ["Sachbearbeiterin", "Schadenservice, mein Name ist Hoffmann."],
      ["KI-Assistent", "Guten Tag, hier spricht ein KI-Assistent im Auftrag von Markus Weber. Es geht um den Schaden 2026-55821, einen Auffahrunfall am 3. November. Wie ist der Stand?"],
      ["Sachbearbeiterin", "Uns fehlt noch der Kostenvoranschlag der Werkstatt. Wenn der da ist, dauert es etwa zwei Wochen."],
      ["KI-Assistent", "Wie kann er den Kostenvoranschlag schicken?"],
      ["Sachbearbeiterin", "Am einfachsten per E-Mail, mit der Schadennummer im Betreff."]
    ],
    result: summaryNote,
    summary: "Schaden 2026-55821: Es fehlt der Kostenvoranschlag der Werkstatt. Per E-Mail schicken, mit der Schadennummer im Betreff. Danach etwa zwei Wochen bis zur Regulierung. Gesprochen mit Frau Hoffmann.",
    limits: [
      "Versicherungen prüfen, wer anruft, und manche geben Auskünfte zu einem Vertrag nur der versicherten Person selbst. Der Assistent sagt gleich zu Beginn, dass er eine KI ist, die in Ihrem Auftrag anruft; was die Versicherung mitteilt, entscheidet sie.",
      "Schreiben Sie in die Aufgabe nur, was Sie weitergeben möchten. Fragt die Versicherung nach etwas, das nicht in der Aufgabe steht, erscheint die Frage auf Ihrem Bildschirm, und Sie entscheiden.",
      "PINs und Kennwörter spricht der Assistent nie aus. Verlangt ein Sprachmenü eine PIN, tippen Sie sie selbst in der App ein, und sie geht als Tastentöne an die Leitung.",
      "CallForMe gibt keine Rechts- oder Versicherungsberatung. Es stellt Ihre Fragen und schreibt die Antworten auf.",
      "Der Assistent wartet bis zu 25 Minuten in der Warteschleife; diese Zeit wird als Gesprächszeit berechnet."
    ],
    faq: [
      ["Spricht eine Versicherung mit einer KI?", "Das hängt von der Versicherung und der Frage ab. Allgemeine Fragen beantworten die meisten jedem Anrufer; für Fragen zu Ihrem Vertrag braucht es Ihre Daten, und manche möchten Sie selbst sprechen. Das Gesprächsprotokoll zeigt in jedem Fall, was gesagt wurde."],
      ["Kommt die KI durch das Sprachmenü?", "Ja. Der Assistent hört sich das Menü an, drückt die passenden Tasten und wartet auf einen Menschen."],
      ["Geht das auch bei der Krankenkasse?", "Ja, in Deutschland wie in Österreich. Die Fragen sind andere, der Anruf funktioniert gleich: Versichertennummer, Ihre Frage, eine Antwort mit Namen und Datum."]
    ]
  },
  "hausverwaltung-vermieter-anrufen": {
    linkText: "Hausverwaltung oder Vermieter anrufen",
    short: "Mängel melden, bei einer Reparatur nachhaken, Nebenkosten, Kaution, Wohnungsübergabe.",
    title: "Hausverwaltung oder Vermieter anrufen lassen: Mängel, Nebenkosten, Kaution | CallForMe",
    description: "Heizung kalt, Wasserschaden, Reparatur seit Wochen offen? Ein KI-Assistent ruft Ihre Hausverwaltung an, schildert das Problem, fragt nach einem Termin und notiert, mit wem er gesprochen hat.",
    h1: "Hausverwaltung oder Vermieter anrufen lassen",
    lead: "Die Hausverwaltung ist nur zu Bürozeiten erreichbar, und eine gemeldete Reparatur geht schnell unter, wenn niemand nachhakt. CallForMe ruft für Sie an, schildert das Problem klar, fragt, wann jemand kommt, und notiert den Namen Ihres Gesprächspartners.",
    tasks: [
      "Einen Mangel melden: Heizung oder Warmwasser fällt aus, Wasserschaden, Schimmel, defekte Klingel oder Haustür.",
      "Bei einer Reparatur nachhaken, die schon länger gemeldet ist.",
      "Fragen zur Nebenkostenabrechnung stellen, in Österreich zur Betriebskostenabrechnung.",
      "Fragen, wann die Kaution zurückgezahlt wird.",
      "Einen Termin für die Wohnungsübergabe, die Ablesung oder einen Handwerker abstimmen."
    ],
    example: "Bitte bei der Hausverwaltung anrufen: +49 69 90009 471. Ich bin Anna Wagner, Mieterin in der Gartenstraße 12, 2. OG links. Seit Samstag kommt kein warmes Wasser. Ich habe am Montag eine E-Mail geschrieben, aber keine Antwort bekommen. Fragen, wann ein Handwerker kommen kann. Ich bin werktags ab 17 Uhr und samstags ganztags zu Hause. Namen des Gesprächspartners notieren.",
    onCall: [
      ["KI-Assistent", "Guten Tag, hier spricht ein KI-Assistent im Auftrag von Anna Wagner, Mieterin in der Gartenstraße 12, zweiter Stock links. Seit Samstag gibt es dort kein warmes Wasser. Sie hat am Montag eine E-Mail geschickt und noch keine Antwort bekommen."],
      ["Hausverwaltung", "Die ist bei mir noch nicht angekommen. Ich gebe das gleich an den Installateur weiter. Er könnte Donnerstag zwischen 10 und 12 Uhr kommen."],
      ["KI-Assistent", "Frau Wagner ist werktags ab 17 Uhr oder samstags ganztags zu Hause. Ginge es zu einer dieser Zeiten?"],
      ["Hausverwaltung", "Samstag um 9 Uhr. Ich markiere es als dringend."],
      ["KI-Assistent", "Vielen Dank. Darf ich noch Ihren Namen notieren?"],
      ["Hausverwaltung", "Krause."]
    ],
    result: summaryNote,
    summary: "Kein Warmwasser in der Gartenstraße 12, 2. OG links. Der Installateur kommt am Samstag um 9 Uhr, als dringend markiert. Gesprochen mit Herrn Krause; die E-Mail vom Montag war dort nicht angekommen.",
    limits: [
      "Riechen Sie Gas, verlassen Sie die Wohnung und rufen Sie selbst den Notruf 112 oder den Gas-Notdienst an, in Österreich den Gasnotruf 128.",
      "Ein Anruf ersetzt keine schriftliche Mängelanzeige und keine Kündigung. Wenn etwas schriftlich nötig ist, fragt die KI, wie und wohin, und Sie schicken es selbst.",
      "CallForMe gibt keine Rechtsberatung zum Mietrecht.",
      "Möchte die Verwaltung mit Ihnen persönlich sprechen, gibt die KI das weiter, und Sie entscheiden."
    ],
    faq: [
      ["Streitet die KI mit meiner Hausverwaltung?", "Nein. Sie bleibt höflich und bei Ihrem Anliegen: Sie wiederholt Ihre Bitte und fragt nach einem Termin und einem Namen. Sie droht niemandem und stellt keine rechtlichen Forderungen."],
      ["Und wenn die Verwaltung Meldungen nur über ein Portal annimmt?", "Die KI fragt nach, und in der Zusammenfassung steht, wo Sie die Meldung einreichen."],
      ["Kann ich das Gespräch mitverfolgen?", "Ja. Sie lesen das Gespräch live mit und können jederzeit selbst eine Antwort eintippen."]
    ]
  },
  "handwerker-angebote-einholen": {
    linkText: "Handwerker anrufen und Angebote einholen",
    short: "Installateur, Elektriker, Maler, Umzugsfirma: Anfahrtskosten, Stundensatz, frühester Termin.",
    title: "Handwerker anrufen lassen: Preise und Termine einholen | CallForMe",
    description: "Ein KI-Assistent ruft Installateure, Elektriker, Maler oder Umzugsfirmen für Sie an, beschreibt die Arbeit jedes Mal gleich und notiert Anfahrtskosten, Stundensatz und den frühesten Termin.",
    h1: "Handwerker anrufen und Angebote einholen",
    lead: "Handwerker sind tagsüber auf der Baustelle und gehen selten ans Telefon, und wer mehrere Angebote möchte, erklärt sein Anliegen jedes Mal von vorn. CallForMe ruft für Sie an, beschreibt die Arbeit jedes Mal gleich und notiert Anfahrtskosten, Stundensatz und den frühesten Termin.",
    tasks: [
      "Einen Installateur wegen eines tropfenden Wasserhahns oder eines verstopften Abflusses anrufen: Anfahrt, Stundensatz, frühester Termin.",
      "Einen Elektriker fragen, was eine zusätzliche Steckdose ungefähr kostet.",
      "Einen Maler fragen, ob er für einen Kostenvoranschlag vorbeikommt und wann.",
      "Eine Umzugsfirma nach einem groben Preis für eine Zweizimmerwohnung und freien Terminen fragen.",
      "Eine kurze Nachricht mit Ihrer Rückrufnummer hinterlassen, wenn die Mailbox anspringt."
    ],
    example: "Bitte bei Sanitär Hofmann anrufen: +49 30 23125 088. In meiner Küche in Berlin-Neukölln tropft der Wasserhahn, und der Abfluss läuft langsam ab. Fragen nach Anfahrtskosten, Stundensatz und dem frühesten Termin diese Woche. Noch nichts buchen. Bei Mailbox eine Nachricht mit meiner Rückrufnummer 0171 39200 17 hinterlassen.",
    onCall: [
      ["KI-Assistent", "Guten Tag, hier spricht ein KI-Assistent im Auftrag einer Kundin aus Neukölln. In ihrer Küche tropft der Wasserhahn, und der Abfluss läuft langsam ab. Was berechnen Sie für die Anfahrt?"],
      ["Handwerker", "Die Anfahrt kostet 49 Euro, dazu 68 Euro pro Stunde plus Material."],
      ["KI-Assistent", "Danke. Wann könnten Sie frühestens kommen?"],
      ["Handwerker", "Mittwochnachmittag oder Freitag früh."],
      ["KI-Assistent", "Sie meldet sich dann zur Terminvereinbarung. Darf ich Ihren Namen notieren?"],
      ["Handwerker", "Hofmann, Jens Hofmann."]
    ],
    result: summaryNote,
    summary: "Sanitär Hofmann (Jens Hofmann): Anfahrt 49 €, 68 € pro Stunde plus Material. Frühester Termin: Mittwochnachmittag oder Freitag früh. Nichts gebucht.",
    limits: [
      "Ein Preis am Telefon ist eine Orientierung. Viele Handwerker wollen die Arbeit erst sehen, bevor sie ein verbindliches Angebot machen.",
      "Jeder Betrieb ist ein eigener Anruf, den Sie starten, und wird einzeln berechnet. Hebt niemand ab oder ist besetzt, kostet der Anruf nichts.",
      "Die KI bucht nichts, wenn Sie es nicht sagen, und nennt nie Kartendaten.",
      "Sie brauchen die Telefonnummer des Betriebs."
    ],
    faq: [
      ["Was, wenn niemand abhebt?", "Springt die Mailbox an, kann die KI eine kurze Nachricht mit der Rückrufnummer aus Ihrer Aufgabe hinterlassen. Klingelt es nur und niemand hebt ab, kostet der Anruf nichts."],
      ["Kann ich die Angebote vergleichen?", "Jeder Anruf hat eine eigene Zusammenfassung in Ihrem Anrufverlauf. So lesen Sie die Antworten nacheinander und vergleichen."],
      ["Nennt ein Handwerker einer KI einen Preis?", "Viele nennen jedem Anrufer ihre Anfahrtskosten und den Stundensatz. Manche möchten die Arbeit erst sehen oder zurückrufen; schreiben Sie dann Ihre Nummer in die Aufgabe."]
    ]
  },
  "behoerde-anrufen": {
    linkText: "Behörde oder Amt anrufen",
    short: "Bürgeramt, Zulassungsstelle, Finanzamt, Magistrat: Termine, Unterlagen, Bearbeitungsstand.",
    title: "Behörde oder Amt anrufen lassen: Termine, Unterlagen, Bearbeitungsstand | CallForMe",
    description: "Welche Unterlagen brauche ich, gibt es freie Termine, wie ist der Stand meines Antrags? Ein KI-Assistent ruft beim Amt an, wartet in der Warteschleife, stellt Ihre Fragen und schickt Ihnen die Antworten.",
    h1: "Behörde oder Amt anrufen lassen",
    lead: "Ein Anruf beim Amt bedeutet oft ein langes Menü und eine lange Warteschleife. CallForMe übernimmt den Anruf: Der Assistent wählt die passenden Optionen, wartet, stellt Ihre Fragen und schreibt die Antworten auf, während Sie etwas anderes erledigen.",
    tasks: [
      "Fragen, welche Unterlagen Sie für einen Personalausweis, einen Reisepass oder eine Ummeldung brauchen.",
      "Bei der Kfz-Zulassungsstelle nach Terminen und Unterlagen für eine Zulassung oder Ummeldung fragen.",
      "Nach dem Bearbeitungsstand eines Antrags fragen, etwa beim Elterngeld oder Wohngeld.",
      "Beim Finanzamt fragen, welches Formular Sie brauchen oder bis wann eine Frist läuft.",
      "In Österreich beim Magistrat oder der Bezirkshauptmannschaft nach Zuständigkeit und Öffnungszeiten fragen."
    ],
    example: "Bitte beim Bürgeramt anrufen: +49 30 23125 240. Ich bin umgezogen und muss mich ummelden. Fragen, welche Unterlagen ich mitbringen muss, ob ich einen Termin brauche und wie ich ihn bekomme. Falls nötig in der Warteschleife warten.",
    onCall: [
      ["Sprachmenü", "Für Fragen zum Melde- und Ausweiswesen drücken Sie bitte die 1."],
      ["KI-Assistent", "(drückt die 1 und wartet in der Warteschleife)"],
      ["Mitarbeiter", "Bürgeramt, guten Tag."],
      ["KI-Assistent", "Guten Tag, hier spricht ein KI-Assistent im Auftrag einer Bürgerin, die umgezogen ist. Welche Unterlagen braucht sie für die Ummeldung?"],
      ["Mitarbeiter", "Den Personalausweis oder Reisepass und die Wohnungsgeberbestätigung vom Vermieter."],
      ["KI-Assistent", "Danke. Braucht sie dafür einen Termin?"],
      ["Mitarbeiter", "Ja, die Termine gibt es online. Am besten morgens schauen, dann werden neue freigeschaltet."]
    ],
    result: summaryNote,
    summary: "Ummeldung: Personalausweis oder Reisepass und Wohnungsgeberbestätigung vom Vermieter mitbringen. Termin nötig, Buchung online; neue Termine werden morgens freigeschaltet.",
    limits: [
      "Ämter geben Auskünfte zu einem Vorgang oft nur der Person, um die es geht. Der Assistent sagt, dass er eine KI ist, die in Ihrem Auftrag anruft; was das Amt mitteilt, entscheidet das Amt.",
      "Der Assistent wartet bis zu 25 Minuten in der Warteschleife, ein Anruf dauert höchstens 40 Minuten. Die Warteschleife zählt als Gesprächszeit: 25 Minuten kosten 8,75 Credits.",
      "Ist besetzt, kostet der Anruf nichts, und Sie können es später noch einmal versuchen.",
      "Die KI füllt keine Formulare aus und gibt keine Rechtsberatung. Sie stellt Ihre Fragen und schreibt die Antworten auf."
    ],
    faq: [
      ["Was, wenn die Warteschleife länger als 25 Minuten dauert?", "Dann legt der Assistent auf. Sie bezahlen die Zeit in der Leitung und können es zu einer anderen Tageszeit noch einmal versuchen."],
      ["Kann die KI einen Termin beim Amt buchen?", "Wenn das Amt Termine telefonisch vergibt und Sie die nötigen Angaben machen, ja. Vergibt es Termine nur online, sagt die KI Ihnen das."],
      ["Funktioniert das auch in Österreich?", "Ja. Geben Sie die Nummer mit +43 ein, für Wien etwa +43 1 …, und schreiben Sie Ihre Frage wie gewohnt."]
    ]
  },
  "restaurant-reservieren": {
    linkText: "Tisch im Restaurant reservieren",
    short: "Tisch reservieren, für eine Gruppe anfragen, Öffnungszeiten, vegane oder glutenfreie Gerichte.",
    title: "Tisch reservieren lassen: Die KI ruft im Restaurant an | CallForMe",
    description: "Tisch reservieren, für eine Feier anfragen, nach glutenfreien Gerichten oder dem Ruhetag fragen: Ein KI-Assistent ruft im Restaurant an und schickt Ihnen die Antwort.",
    h1: "Im Restaurant anrufen: reservieren und nachfragen",
    lead: "Viele Restaurants nehmen Reservierungen nur am Telefon an, und gerade wenn Sie Zeit hätten, ist besetzt oder der Service hat alle Hände voll zu tun. CallForMe ruft für Sie an, fragt nach einem Tisch, nimmt notfalls Ihre Ausweichzeit und schickt Ihnen die Details.",
    tasks: [
      "Einen Tisch für ein Datum, eine Uhrzeit und eine Personenzahl reservieren, mit Ausweichzeit.",
      "Für eine größere Gruppe oder eine Feier anfragen, etwa eine Weihnachtsfeier.",
      "Nach veganen, vegetarischen oder glutenfreien Gerichten fragen.",
      "Öffnungszeiten, Ruhetag oder Plätze auf der Terrasse erfragen.",
      "Eine Bestellung zum Abholen aufgeben, wenn bei Abholung bezahlt wird."
    ],
    example: "Bitte bei der Trattoria Da Luca anrufen: +49 89 99998 427. Tisch für 4 Personen am Samstag um 19:30 Uhr auf den Namen Keller, zwischen 19 und 20 Uhr geht alles. Fragen, ob es glutenfreie Pasta gibt. Meine Nummer für die Reservierung: 0176 040690 12.",
    onCall: [
      ["KI-Assistent", "Guten Tag, hier spricht ein KI-Assistent im Auftrag von Herrn Keller. Ich möchte einen Tisch für vier Personen am Samstag um 19:30 Uhr reservieren."],
      ["Restaurant", "Um halb acht sind wir voll. Um Viertel nach acht hätte ich noch etwas."],
      ["KI-Assistent", "Ginge auch 19 Uhr oder Viertel nach sieben?"],
      ["Restaurant", "19 Uhr geht."],
      ["KI-Assistent", "Wunderbar, dann bitte 19 Uhr für vier Personen auf den Namen Keller. Seine Nummer ist 0176 040690 12. Haben Sie glutenfreie Pasta?"],
      ["Restaurant", "Ja, wir haben glutenfreie Penne."]
    ],
    result: summaryNote,
    summary: "Tisch für 4 Personen am Samstag um 19 Uhr auf den Namen Keller reserviert. Glutenfreie Penne gibt es.",
    limits: [
      "Die KI nennt keine Kartendaten. Verlangt ein Restaurant eine Kreditkarte als Sicherheit, fragt sie nach einer anderen Möglichkeit oder sagt Ihnen, dass Sie online reservieren müssen.",
      "Nimmt das Restaurant Reservierungen nur online an, fragt die KI nach und sagt es Ihnen.",
      "Angaben zu Allergenen kommen vom Restaurant. Bei einer ernsten Allergie sprechen Sie vor Ort noch einmal mit dem Service.",
      "Schreiben Sie eine Telefonnummer in die Aufgabe, wenn das Restaurant eine für die Reservierung braucht."
    ],
    faq: [
      ["Nimmt ein Restaurant eine Reservierung von einer KI an?", "Für eine Reservierung braucht es einen Namen, eine Uhrzeit und die Personenzahl, und der Assistent nennt alle drei. Er sagt gleich zu Beginn, dass er ein KI-Assistent ist; das Restaurant entscheidet."],
      ["Kann sie ein anderes Restaurant anrufen, wenn das erste voll ist?", "Starten Sie dafür einen neuen Anruf. Jeder Anruf wird einzeln berechnet, und ein Restaurant, das nicht abhebt, kostet nichts."],
      ["Was kostet so ein Anruf?", `Ein Anruf von drei Minuten zu einer deutschen oder österreichischen Nummer kostet 1,05 Credits, also etwa 1 US-Dollar; die App zeigt Ihnen den Betrag in Euro. ${deUi.freeCall}`]
    ]
  }
};
