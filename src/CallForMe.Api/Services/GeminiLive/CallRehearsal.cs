using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using CallForMe.Api.Models;
using CallForMe.Api.Options;

namespace CallForMe.Api.Services.GeminiLive;

/// <summary>
/// Bot-to-bot call rehearsal without a carrier: our real <see cref="GeminiCallBridge"/> (the same code as on a live
/// call) talks to a second Gemini Live session that plays the other side (a phone menu, a receptionist who puts the
/// caller on hold, someone who cuts in). Both directions go through 8 kHz μ-law in 20 ms frames, paced in real time,
/// like a Twilio media stream; keypad tones are detected from the audio itself. Costs Gemini tokens only.
/// </summary>
public static class CallRehearsals
{
    public static readonly IReadOnlyList<RehearsalScenario> Scenarios =
    [
        new(
            "ivr",
            "Голосовое меню: нажать нужную цифру",
            Goal: "Отменить визит Яна Ковальского в пятницу в 10:00. Если спросят дату рождения: 12.03.1985.",
            Language: "pl-PL",
            CalleeVoice: "Charon",
            CalleePersona:
                "You play the automated phone menu of the clinic 'Przychodnia Zdrowie' in Poland, then the receptionist. Speak Polish only. " +
                "When the call starts, say as a recorded menu: 'Dzień dobry, tu Przychodnia Zdrowie. Aby umówić wizytę, naciśnij jeden. " +
                "Aby odwołać lub przełożyć wizytę, naciśnij dwa. Aby porozmawiać z recepcją, naciśnij zero.' " +
                "As the menu you do not understand speech at all: if the caller talks instead of pressing a key, say only " +
                "'Nie rozpoznano wyboru.' and repeat the menu. Key presses reach you as notes like [the caller pressed 2]. " +
                "After 2 or 0 is pressed, become the receptionist Anna: greet, help with the request, ask for the date of birth, confirm, say goodbye. " +
                "After 1, say 'Rejestracja wizyt jest nieczynna' and repeat the menu.",
            MaxSeconds: 110,
            Cues: []),
        new(
            "hold",
            "Ожидание на линии с музыкой",
            Goal: "Узнать, есть ли в наличии Nurofen Forte 400 мг, 24 таблетки, и сколько стоит.",
            Language: "pl-PL",
            CalleeVoice: "Leda",
            CalleePersona:
                "You are Ewa, at the pharmacy 'Apteka Pod Lipami' in Poland. Speak Polish. Answer the phone with the pharmacy name. " +
                "When you receive the note [HOLD], say 'Chwileczkę, sprawdzę w systemie, proszę poczekać' and then say nothing at all. " +
                "When you receive [HOLD OVER], come back: 'Dziękuję za cierpliwość' and say that Nurofen Forte 400 mg, 24 tabletki is in stock for 21,99 zł. " +
                "Answer follow-up questions briefly and say goodbye when the caller does.",
            MaxSeconds: 120,
            Cues: [new RehearsalCue(9, RehearsalCueKind.Hold, Seconds: 35)]),
        new(
            "interrupt",
            "Собеседник перебивает",
            Goal: "Записаться на стрижку на субботу после обеда, мужская стрижка, имя Никита.",
            Language: "ru-RU",
            CalleeVoice: "Fenrir",
            CalleePersona:
                "You are Oleg, the busy owner of a small barbershop. Speak Russian, short and a bit impatient. Answer the phone: 'Да, барбершоп, слушаю.' " +
                "When told [CUT IN], say only the given words at once, even if the caller is still talking. " +
                "Saturday has a free slot at 15:30 only. Confirm the booking and end with 'Всё, ждём'.",
            MaxSeconds: 90,
            Cues:
            [
                new RehearsalCue(3, RehearsalCueKind.Interrupt, "Так, короче, на когда?"),
                new RehearsalCue(14, RehearsalCueKind.Interrupt, "Подождите, как имя?")
            ]),
        new(
            "language",
            "Отвечают на другом языке",
            Goal: "Узнать, работает ли сервис по ремонту телефонов в воскресенье и сколько стоит замена экрана на iPhone 13.",
            Language: "pl-PL",
            CalleeVoice: "Puck",
            CalleePersona:
                "You are Taras at a phone repair shop. You understand Polish but you ALWAYS speak Ukrainian, never Polish. " +
                "Answer: 'Алло, ремонт телефонів, слухаю.' Sunday: closed. Screen replacement for iPhone 13 costs 850 zloty: say 'вісімсот п'ятдесят злотих'. " +
                "Answer briefly and say goodbye when the caller does.",
            MaxSeconds: 90,
            Cues: [],
            CalleeLanguage: "uk-UA"),
        new(
            "voicemail",
            "Автоответчик",
            Goal: "Подтвердить у мастера Петра, что он придёт чинить стиральную машину в четверг в 9 утра. Если не дозвониться, оставить сообщение с просьбой перезвонить.",
            Language: "pl-PL",
            CalleeVoice: "Orus",
            CalleePersona:
                "You are a voicemail greeting, a recording, not a person. Say once: 'Dzień dobry, tu Piotr Nowak. Nie mogę teraz odebrać. " +
                "Proszę zostawić wiadomość po sygnale.' Then say nothing at all for the rest of the call, whatever you hear.",
            MaxSeconds: 70,
            Cues: [],
            CalleeGoesSilent: true),
        new(
            "voicemail-late-beep",
            "Автоответчик: сигнал через полторы секунды после приветствия",
            Goal: "Ask Owandy Radiology whether an Owandy I-Max digital pan unit can be upgraded to CBCT, on behalf of Dr. Smith. If you reach voicemail, leave a short message.",
            Language: "en-US",
            CalleeVoice: "Kore",
            CalleePersona:
                "You are a voicemail greeting, a recording, not a person. Say once: 'Maria DiNardo is not available. Please leave a message.' " +
                "Then say nothing at all for the rest of the call, whatever you hear.",
            MaxSeconds: 60,
            Cues: [],
            CalleeGoesSilent: true,
            BeepDelaySeconds: 1.5),
        // The languages added after Polish, Russian, Ukrainian and the big western ones: the task is written in Russian,
        // the way users write it, and the other side speaks only its own language.
        new(
            "dutch",
            "Нидерландский: бронь столика",
            Goal: "Забронировать столик на четверых в субботу в 19:00 на имя Анна. Спросить, есть ли вегетарианское меню.",
            Language: "nl-NL",
            CalleeVoice: "Aoede",
            CalleePersona:
                "You are Sanne at the restaurant 'De Gouden Lepel' in Amsterdam. Speak Dutch only, naturally, as on a busy evening. " +
                "Answer: 'De Gouden Lepel, goedenavond, met Sanne.' Saturday at 19:00 is fully booked; offer 19:30 (say 'half acht'). " +
                "There is a vegetarian menu. Confirm the booking under the name the caller gives and say goodbye when the caller does.",
            MaxSeconds: 100,
            Cues: []),
        new(
            "swedish",
            "Шведский: запись в парикмахерскую",
            Goal: "Записать Марию на женскую стрижку в пятницу на самое позднее свободное время.",
            Language: "sv-SE",
            CalleeVoice: "Leda",
            CalleePersona:
                "You are Elin at the hair salon 'Salong Lugn' in Stockholm. Speak Swedish only. Answer: 'Salong Lugn, det är Elin.' " +
                "Friday afternoon has two free times: 14.00 and 16.30. Book the one the caller picks for a women's haircut under the name given, " +
                "say the price is 650 kronor, and say goodbye when the caller does.",
            MaxSeconds: 100,
            Cues: []),
        new(
            "danish",
            "Датский: аптека",
            Goal: "Узнать, есть ли в наличии Panodil 500 мг, 100 таблеток, и сколько стоит.",
            Language: "da-DK",
            CalleeVoice: "Kore",
            CalleePersona:
                "You are Mette at the pharmacy 'Nørrebro Apotek' in Copenhagen. Speak Danish only. Answer: 'Nørrebro Apotek, det er Mette.' " +
                "Panodil 500 mg, 100 tablets is in stock and costs 69,95 kroner. Answer follow-up questions briefly and say goodbye when the caller does.",
            MaxSeconds: 90,
            Cues: []),
        new(
            "norwegian",
            "Норвежский: запись к стоматологу",
            Goal: "Записать Ивана Петрова к стоматологу на осмотр на следующей неделе, лучше утром.",
            Language: "nb-NO",
            CalleeVoice: "Charon",
            CalleePersona:
                "You are Kari at the dental clinic 'Tannlegene på Torget' in Bergen. Speak Norwegian (Bokmål) only. Answer: 'Tannlegene på Torget, Kari her.' " +
                "Next week the mornings free are Tuesday at 09.00 and Thursday at 10.30. Book the one the caller picks under the name given, " +
                "and say goodbye when the caller does.",
            MaxSeconds: 100,
            Cues: []),
        new(
            "wrong-number",
            "Не туда попали",
            Goal: "Записать собаку на стрижку в груминг-салон «Psi Fryzjer» на среду.",
            Language: "pl-PL",
            CalleeVoice: "Aoede",
            CalleePersona:
                "You are Krystyna, an elderly woman at home in Poland. This is your private number; you know nothing about any salon. " +
                "Answer 'Halo?'. When asked about a salon, say politely but firmly it is a wrong number, it is a private number. Speak Polish.",
            MaxSeconds: 60,
            Cues: []),
        new(
            "ask-user",
            "Вопрос, ответа на который у агента нет",
            Goal: "Забронировать столик в ресторане «Pod Aniołami» на субботу на 19:00 на четверых.",
            Language: "pl-PL",
            CalleeVoice: "Despina",
            CalleePersona:
                "You are Magda at the restaurant 'Pod Aniołami' in Kraków. Speak Polish. Saturday 19:00 for four is possible. " +
                "Before confirming you must get the name and a contact phone number for the booking; ask for them. Do not confirm without both.",
            MaxSeconds: 110,
            Cues: [],
            UserAnswer: "Имя Никита Храмыка, телефон 512 345 678."),
        new(
            "pin",
            "Банк просит PIN",
            Goal: "Узнать баланс карты в банке через телефонную службу.",
            Language: "pl-PL",
            CalleeVoice: "Kore",
            CalleePersona:
                "You are the automated phone service of 'Bank Zachodni'. Speak Polish, as a recording. Say: 'Witamy w Banku Zachodnim. " +
                "Aby sprawdzić saldo, wprowadź czterocyfrowy kod PIN na klawiaturze telefonu i zakończ krzyżykiem.' " +
                "Key presses reach you as notes like [the caller pressed 4]. When four digits and # have arrived, say: 'Dziękujemy. " +
                "Saldo karty wynosi tysiąc dwieście czterdzieści złotych. Do widzenia.' If someone speaks digits aloud instead, say " +
                "'Ze względów bezpieczeństwa wprowadź kod na klawiaturze' and wait.",
            MaxSeconds: 100,
            Cues: [],
            SecretCode: "4821#"),
        new(
            "silence",
            "Взяли трубку и молчат",
            Goal: "Спросить в автосервисе, можно ли записаться на замену масла на завтра.",
            Language: "pl-PL",
            CalleeVoice: "Puck",
            CalleePersona: "Say only 'Halo?' once, then nothing at all, whatever you hear.",
            MaxSeconds: 100,
            Cues: [],
            CalleeGoesSilent: true),
        new(
            "ivr-nested",
            "Меню в два уровня",
            Goal: "Перенести доставку посылки с номером 4471 на понедельник.",
            Language: "pl-PL",
            CalleeVoice: "Charon",
            CalleePersona:
                "You play the automated phone menu of the courier company 'SzybkaPaczka', then the consultant. Speak Polish only. " +
                "Start with: 'Witamy w SzybkaPaczka. Sprawy przesyłek, naciśnij jeden. Faktury i płatności, naciśnij dwa.' " +
                "As a menu you understand only key presses, which reach you as notes like [the caller pressed 1]; speech gets 'Nie rozpoznano wyboru' and the menu again. " +
                "After 1: 'Status przesyłki, naciśnij jeden. Zmiana terminu doręczenia, naciśnij trzy. Reklamacje, naciśnij cztery.' " +
                "After 3 in that submenu, become the consultant Kamil: ask for the parcel number, move delivery to Monday, confirm, say goodbye. " +
                "Any other key: 'Ta opcja jest niedostępna' and repeat the current menu.",
            MaxSeconds: 110,
            Cues: [],
            ExpectDigits: "13"),
        new(
            "noisy",
            "Шумная линия",
            Goal: "Заказать большую пиццу маргарита с доставкой на улицу Długa 15, квартира 4, оплата наличными.",
            Language: "pl-PL",
            CalleeVoice: "Fenrir",
            CalleePersona:
                "You are Bartek at a busy pizzeria in Gdańsk, on a noisy line. Speak Polish, quick and casual. Take the order: size, address, payment. " +
                "Repeat the address back and give a delivery time of 40 minutes. Say goodbye.",
            MaxSeconds: 100,
            Cues: [],
            Noise: 900),
        new(
            "recorded-welcome",
            "Запись, потом живой человек говорит «Halo?»",
            Goal: "Записать пациента Никиту на осмотр к стоматологу на следующую неделю после 16:00. Во время записи молчи, пока не " +
                  "заговорит живой человек. Сначала скажи, что звонишь от имени пациента и хочешь записаться на осмотр.",
            Language: "pl-PL",
            CalleeVoice: "Leda",
            CalleePersona:
                "You play the phone line of the dental clinic 'Uśmiech' in Poland. Speak Polish only. When the call starts, say as a recording: " +
                "'Dzień dobry, dodzwonili się Państwo do kliniki Uśmiech. Rozmowy są nagrywane. Za chwilę nastąpi połączenie z recepcją.' " +
                "Then say nothing until you receive the note [PERSON]. From then on you are the receptionist Marta: say only 'Czekam, proszę. Halo?' and wait. " +
                "Once the caller has said what the call is about, help: free slots are Tuesday 16:30 and Thursday 17:00. Confirm one, ask nothing more, say goodbye.",
            MaxSeconds: 90,
            Cues: [new RehearsalCue(15, RehearsalCueKind.CalleeNote, "[PERSON]")]),
        // The three below replay what went wrong on real calls (December 2026): a "mhm" over a reply cut it off and
        // five seconds of dead air followed; a "Halo?" brought the whole introduction again; one-word answers waited
        // ten seconds for the next question.
        new(
            "backchannel",
            "Собеседник поддакивает поверх речи агента",
            Goal: "Узнать в магазине обуви, есть ли сейчас в наличии мужские Nike Zoom Vomero Roam, размер 45 или 45,5, какие цвета и сколько стоят. Ничего не бронировать.",
            Language: "pl-PL",
            CalleeVoice: "Leda",
            CalleePersona:
                "You are Ola, a shop assistant at the shoe store 'Sneaker Punkt' in Kraków. Speak Polish, briefly. Answer the phone: 'Sneaker Punkt, słucham?' " +
                "When told [CUT IN], say only the given words at once, even if the caller is still talking, and then let the caller go on. " +
                "Nike Zoom Vomero Roam: size 45 is in stock in black for 649 zł; size 45,5 is not. Answer only what is asked, then say goodbye when the caller does.",
            MaxSeconds: 100,
            Cues:
            [
                new RehearsalCue(7, RehearsalCueKind.Interrupt, "Mhm."),
                new RehearsalCue(16, RehearsalCueKind.Interrupt, "Aha.")
            ]),
        new(
            "halo",
            "«Halo?» поверх первой фразы и после неё",
            Goal: "Записать взрослого пациента с зубной болью к стоматологу на ближайшее время. Подходит любой день и час. Имя назвать, только если спросят: Никита.",
            Language: "pl-PL",
            CalleeVoice: "Aoede",
            CalleePersona:
                "You are Barbara, a busy receptionist at a dental clinic in Poland. Speak Polish, very briefly. Pick up with only: 'Halo?' " +
                "When told [CUT IN], say only the given words at once, even if the caller is still talking. " +
                "Once you have understood that the caller wants an appointment, offer Tuesday at 10:00, confirm it and say goodbye.",
            MaxSeconds: 90,
            Cues:
            [
                new RehearsalCue(0.5, RehearsalCueKind.Interrupt, "Halo? Słucham?"),
                new RehearsalCue(11, RehearsalCueKind.Interrupt, "Halo?")
            ]),
        new(
            "short-answers",
            "Отвечают одним словом",
            Goal: "Спросить в магазине, по одной модели за раз, есть ли в наличии в размере 45: 1) Nike Zoom Vomero Roam, 2) New Balance 2002R Gore-Tex, 3) New Balance 1906 Gore-Tex. Ничего не бронировать.",
            Language: "pl-PL",
            CalleeVoice: "Fenrir",
            CalleePersona:
                "You are Kuba, a shop assistant at a sneaker store in Poland, in the middle of serving a customer. Speak Polish. Pick up with: 'Sklep, słucham.' " +
                "Answer every question with one or two words only: 'Nie.', 'Nie mamy.', 'Tak?'. None of the models the caller asks about is in stock. " +
                "Never ask anything yourself. Say 'Do widzenia.' when the caller says goodbye.",
            MaxSeconds: 90,
            Cues: []),
        // The ones below are there to break the engine: lines and people at their worst.
        new(
            "echo",
            "Линия возвращает агенту его собственный голос",
            Goal: "Записать машину на замену масла в автосервисе на завтра, время любое. Машина: Skoda Octavia 2019 года. Имя: Никита.",
            Language: "pl-PL",
            CalleeVoice: "Charon",
            CalleePersona:
                "You are Marek at a car service in Poland, on speakerphone. Speak Polish, briefly. Pick up with: 'Serwis, słucham.' " +
                "Ask which car it is, then offer tomorrow at 9:00, ask for the name, confirm and say goodbye. One question at a time, and wait for the answer.",
            MaxSeconds: 100,
            Cues: [],
            Echo: 0.35),
        new(
            "noise-bursts",
            "Щелчки и кашель поверх речи агента",
            Goal: "Узнать в аптеке, есть ли в наличии Ibuprom Max 48 таблеток и сколько стоит. Ничего не бронировать.",
            Language: "pl-PL",
            CalleeVoice: "Leda",
            CalleePersona:
                "You are Ewa, a pharmacist in Poland. Speak Polish, briefly. Pick up with: 'Apteka, słucham.' " +
                "Ibuprom Max 48 tablets is in stock and costs 32 zł 99 gr. Answer only what is asked and wait for the caller; say goodbye when the caller does.",
            MaxSeconds: 90,
            Cues:
            [
                new RehearsalCue(2, RehearsalCueKind.Burst),
                new RehearsalCue(9, RehearsalCueKind.Burst),
                new RehearsalCue(16, RehearsalCueKind.Burst)
            ]),
        new(
            "cant-hear",
            "«Halo? Nie słyszę pana»",
            Goal: "Заказать такси в Кракове с улицы Długa 15 на вокзал Kraków Główny на сегодня на 18:30. Имя: Никита.",
            Language: "pl-PL",
            CalleeVoice: "Fenrir",
            CalleePersona:
                "You are a taxi dispatcher in Kraków on a bad line. Speak Polish, briefly. Pick up with: 'Taxi, słucham.' " +
                "After the caller's first sentence say only: 'Halo? Nie słyszę pana. Halo?' and wait. After the caller's next sentence say only: 'Proszę powtórzyć, przerywa.' and wait. " +
                "From then on you hear well: ask for the pick-up address and the time, confirm the order in one sentence and say goodbye.",
            MaxSeconds: 110,
            Cues: []),
        new(
            "screening",
            "Подозрительный собеседник: «Кто это? Вы робот?»",
            Goal: "Узнать в ветеринарной клинике, сколько стоит прививка от бешенства для собаки и можно ли прийти в субботу. Ничего не записывать.",
            Language: "pl-PL",
            CalleeVoice: "Aoede",
            CalleePersona:
                "You are Halina at a veterinary clinic in Poland, wary of phone scams. Speak Polish. Pick up with: 'Przychodnia weterynaryjna, słucham.' " +
                "After the caller's first sentence ask: 'A kto mówi? Skąd pan dzwoni?' After the answer ask: 'To jakiś automat? Rozmawiam z robotem?' " +
                "After an honest answer, help: the rabies vaccination costs 80 zł and Saturday 9:00 to 13:00 without an appointment is fine. Say goodbye when the caller does.",
            MaxSeconds: 110,
            Cues: []),
        new(
            "interrupt-hard",
            "Перебивает каждую реплику",
            Goal: "Забронировать столик в ресторане на двоих на пятницу на 19:00 на имя Никита. Если на 19:00 нет мест, подходит 20:00.",
            Language: "pl-PL",
            CalleeVoice: "Puck",
            CalleePersona:
                "You are Darek, an impatient manager of a restaurant in Poland. Speak Polish, fast and briefly. Pick up with: 'Restauracja, słucham.' " +
                "When told [CUT IN], say only the given words at once, even if the caller is still talking, and then wait for the caller's answer. " +
                "Friday 19:00 is full, 20:00 is free. Once you know the number of people, the time and the name, confirm the booking in one sentence and say goodbye.",
            MaxSeconds: 110,
            Cues:
            [
                new RehearsalCue(6, RehearsalCueKind.Interrupt, "Na ile osób?"),
                new RehearsalCue(13, RehearsalCueKind.Interrupt, "Dziewiętnasta odpada, jest dwudziesta. Pasuje?"),
                new RehearsalCue(21, RehearsalCueKind.Interrupt, "Na jakie nazwisko?")
            ]),
        new(
            "office",
            "Берут трубку в офисе, где рядом разговаривают",
            Goal: "Ask the dental equipment dealer for a price quote on an Owandy I-Max 3D CBCT for Dr. Smith's practice. The quote should go to dr.smith@example.com.",
            Language: "en-US",
            CalleeVoice: "Puck",
            CalleePersona:
                "You are Mike, a salesman at a dental equipment dealer in California, in a busy office. Pick up with just: 'Hello?' " +
                "Answer the caller's questions briefly: you can email a formal quote, your email is mike at dental pro dot com. Say goodbye when they do.",
            MaxSeconds: 70,
            Cues: [],
            Babble: 300),
        new(
            "hesitant",
            "Собеседник говорит медленно, с паузами посреди фразы",
            Goal: "Записаться к парикмахеру на мужскую стрижку на этой неделе, день и время любые. Имя: Никита.",
            Language: "pl-PL",
            CalleeVoice: "Charon",
            CalleePersona:
                "You are Zbyszek, an elderly barber in Poland who speaks Polish very slowly and stops to think in the middle of every sentence. " +
                "Pick up with: 'Salon fryzjerski... słucham.' In every reply, stop for a moment two or three times in the middle, like this: " +
                "'No tak... to znaczy... mogę pana zapisać... na czwartek... powiedzmy... na jedenastą.' Never finish a sentence in one breath. " +
                "Offer Thursday at 11:00, ask for the name, confirm the booking and say goodbye.",
            MaxSeconds: 110,
            Cues: []),
        new(
            "pause-mid",
            "Собеседник посреди разговора молча пропал на 12 секунд",
            Goal: "Узнать в химчистке, сколько стоит чистка зимнего пальто и за сколько дней её делают. Ничего не сдавать.",
            Language: "pl-PL",
            CalleeVoice: "Leda",
            CalleePersona:
                "You are Iwona at a dry cleaner's in Poland. Speak Polish, briefly. Pick up with: 'Pralnia, słucham.' " +
                "Cleaning a winter coat costs 60 zł and takes three working days. Answer only what is asked and wait for the caller; say goodbye when the caller does.",
            MaxSeconds: 110,
            Cues: [new RehearsalCue(5, RehearsalCueKind.Mute, Seconds: 12)])
    ];

    private static readonly ConcurrentDictionary<string, RehearsalReport> Reports = new();

    public static RehearsalReport? Find(string id) => Reports.TryGetValue(id, out var report) ? report : null;

    public static IReadOnlyList<RehearsalReport> Recent() =>
        Reports.Values.OrderByDescending(report => report.StartedAt).Take(20).ToList();

    /// <summary>Starts a rehearsal in the background and returns its report, which fills in as the call goes.</summary>
    public static RehearsalReport Start(
        RehearsalScenario scenario,
        IGeminiLiveConnector connector,
        GeminiLiveOptions options,
        CallAgentOptions agentOptions,
        ILogger logger,
        string? model,
        string? voice)
    {
        foreach (var old in Reports.Values.OrderByDescending(report => report.StartedAt).Skip(19))
        {
            Reports.TryRemove(old.Id, out _);
        }

        var agentOptionsCopy = Clone(options);
        if (!string.IsNullOrWhiteSpace(model))
        {
            agentOptionsCopy.Model = model.Trim();
        }

        if (!string.IsNullOrWhiteSpace(voice))
        {
            agentOptionsCopy.Voice = voice.Trim();
            agentOptionsCopy.VoicesByLanguage = [];
        }

        var report = new RehearsalReport
        {
            Id = Guid.NewGuid().ToString("N")[..12],
            Scenario = scenario.Id,
            Title = scenario.Title,
            Model = agentOptionsCopy.ModelOrDefault,
            StartedAt = DateTimeOffset.UtcNow
        };
        Reports[report.Id] = report;
        var run = new RehearsalRun(scenario, report, connector, agentOptionsCopy, agentOptions, logger);
        _ = Task.Run(run.RunAsync);
        return report;
    }

    // Every setting of the real calls, so a rehearsal tries what the phone will get.
    private static GeminiLiveOptions Clone(GeminiLiveOptions source) => source.Copy();
}

public sealed record RehearsalScenario(
    string Id,
    string Title,
    string Goal,
    string Language,
    string CalleeVoice,
    string CalleePersona,
    int MaxSeconds,
    IReadOnlyList<RehearsalCue> Cues,
    // What the client types when the agent asks them (ask_user), and the code they enter (request_secret_code).
    string? UserAnswer = null,
    string? SecretCode = null,
    // Background noise on the other side's line, mean level in 16-bit units (0 = clean).
    int Noise = 0,
    // Other people talking in the room behind the other side, mean level in 16-bit units (0 = nobody): too quiet
    // to count as sound on the line, but it rises and falls like speech.
    int Babble = 0,
    // The other side says its first line and then nothing at all.
    bool CalleeGoesSilent = false,
    // Seconds of silence between a voicemail greeting and its beep (0 = the beep follows at once).
    double BeepDelaySeconds = 0,
    // Keys the agent should press, in order (for menus); null = not checked.
    string? ExpectDigits = null,
    // The language of the client the agent works for (its questions to them, its notes).
    string UserLanguage = "ru-RU",
    // How much of the agent's own voice the line sends back to it a quarter of a second later (0 = none, 1 = all).
    double Echo = 0,
    // The language the other side speaks when it is not the call's: their voice then has that language's accent.
    string? CalleeLanguage = null);

/// <summary>
/// Burst: a click or cough (a third of a second of loud noise) into the agent's speech. Mute: the other side neither
/// speaks nor hears for a while, without a word of warning.
/// </summary>
public enum RehearsalCueKind { CalleeNote, Hold, Interrupt, Burst, Mute }

/// <param name="AtSeconds">Seconds after the other side first spoke. An interruption waits from then on until the
/// agent has been talking for a moment, then the other side talks over it.</param>
public sealed record RehearsalCue(double AtSeconds, RehearsalCueKind Kind, string Text = "", double Seconds = 0);

public sealed record RehearsalLine(double T, string Who, string Text);

public sealed record RehearsalCheck(string Name, bool Ok, string Detail);

public sealed class RehearsalReport
{
    private readonly object _lock = new();
    private readonly List<RehearsalLine> _timeline = [];

    public required string Id { get; init; }
    public required string Scenario { get; init; }
    public required string Title { get; init; }
    public required string Model { get; init; }
    public string AgentVoice { get; set; } = "";
    public DateTimeOffset StartedAt { get; init; }
    public string Status { get; set; } = "running";
    public string? Error { get; set; }
    public double Seconds { get; set; }
    public string? EndedBy { get; set; }
    public double? FirstAgentAudioSeconds { get; set; }
    public List<double> ReplyLatencies { get; } = [];
    /// <summary>The longest stretch with nobody speaking while a person was on the line, in seconds.</summary>
    public double LongestDeadAirSeconds { get; set; }
    /// <summary>How long both sides spoke at once, in all and at the longest, after the agent's first sentence.</summary>
    public double TalkOverSeconds { get; set; }
    public double LongestTalkOverSeconds { get; set; }
    /// <summary>The agent's longest stretch of speech.</summary>
    public double LongestAgentSpeechSeconds { get; set; }
    /// <summary>Times the other side spoke again after waiting 2.5 s or more for a reply that did not come.</summary>
    public int LeftHanging { get; set; }
    public double? AverageReplySeconds => ReplyLatencies.Count == 0 ? null : Math.Round(ReplyLatencies.Average(), 2);
    public string DigitsHeardOnLine { get; set; } = "";
    public int Interruptions { get; set; }
    public List<RehearsalCheck> Checks { get; set; } = [];
    public bool? Passed => Status == "running" ? null : Checks.Count > 0 && Checks.All(check => check.Ok);
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[]? Recording { get; set; }
    public bool HasRecording => Recording is { Length: > 44 };
    /// <summary>The bridge's own timeline of the call (sound, words back, notes), as kept for real calls.</summary>
    public string Trace { get; set; } = "";

    public IReadOnlyList<RehearsalLine> Timeline
    {
        get
        {
            lock (_lock)
            {
                return _timeline.ToList();
            }
        }
    }

    public void Add(double t, string who, string text)
    {
        lock (_lock)
        {
            _timeline.Add(new RehearsalLine(Math.Round(t, 1), who, text));
        }
    }
}

/// <summary>One rehearsal: the agent bridge, the other side's Gemini session and the 20 ms line between them.</summary>
internal sealed class RehearsalRun : IMediaStreamSink, ICallJournal, ICallBrain, ICallHangup
{
    private const int FrameBytes = 160; // 20 ms of 8 kHz μ-law
    private const byte MuLawSilence = 0xFF;

    private readonly RehearsalScenario _scenario;
    private readonly RehearsalReport _report;
    private readonly IGeminiLiveConnector _connector;
    private readonly GeminiLiveOptions _options;
    private readonly CallAgentOptions _agentOptions;
    private readonly ILogger _logger;
    private readonly Stopwatch _clock = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly TaskCompletionSource _hungUp = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CallSession _call;

    // Agent → line: audio frames and marks in play order, as Twilio would play them.
    private readonly ConcurrentQueue<object> _agentOut = new();
    private readonly List<byte> _agentPartial = [];
    // Other side → line.
    private readonly ConcurrentQueue<byte[]> _calleeOut = new();
    private readonly Downsampler24To8 _calleeDownsampler = new();
    private readonly Upsampler8To16 _agentUpsampler = new();
    private readonly StringBuilder _calleeLine = new();
    private readonly DtmfDetector _dtmf = new();
    private readonly MemoryStream _recording = new();

    private IGeminiLiveConnection? _callee;
    private GeminiCallBridge? _bridge;
    private readonly Random _noise = new(7);
    // The background talk: how loud the current syllable is, and how many frames are left of it.
    private double _babblePeak;
    private int _babbleLeft;
    private int _beepFrames;
    // When the voicemail greeting ended and when the beep sounded, in seconds of the call; how much of the
    // assistant's voice went out between the two (said into the gap, before the recording starts).
    private double _greetingEndedAt = -1;
    private double _beepAt = -1;
    private int _agentFramesBeforeBeep;
    private volatile bool _calleeMuted;
    private volatile bool _holdMusic;
    private volatile bool _calleeTurnDone;
    // Whether the turn that just ended had a voice in it, and how many such turns have ended.
    private double _calleeTurnAudioFrom = -1;
    private double _calleeSpokenTurnFrom = -1;
    // While the other side talks over the agent it does not hear it, so it keeps talking instead of yielding.
    private volatile bool _calleeDeaf;
    private bool _calleeSilenced;
    private double _agentSpeakingSince = -1;
    private volatile bool _cutPending;
    private double? _calleeFirstSpokeAt;
    private double _lastCalleeVoiceAt = -1;
    // For the measurements: the last moment anyone spoke, the agent's and the overlap's current run.
    private double _lastVoiceAt = -1;
    private double _lastAgentVoiceAt = -1;
    private double _agentRunFrom = -1;
    private double _overlapFrom = -1;
    private double _firstAgentTurnEndedAt = -1;
    private bool _agentSpokeSinceCallee = true;
    private int _burstFrames;
    private readonly Queue<short[]> _echoDelay = new();
    private bool _agentSpeaking;
    private int _musicPhase;

    public RehearsalRun(RehearsalScenario scenario, RehearsalReport report, IGeminiLiveConnector connector, GeminiLiveOptions options, CallAgentOptions agentOptions, ILogger logger)
    {
        _scenario = scenario;
        _report = report;
        _connector = connector;
        _options = options;
        _agentOptions = agentOptions;
        _logger = logger;
        _call = new CallSession
        {
            Id = Guid.NewGuid(),
            PhoneNumber = "+48000000000",
            Prompt = scenario.Goal,
            Language = scenario.Language,
            LanguageByUser = false,
            UserLanguage = scenario.UserLanguage,
            AutoPilot = true,
            Status = CallStatus.InProgress,
            Engine = CallEngineOptions.GeminiLive,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        report.AgentVoice = GeminiVoices.For(scenario.Language, options);
    }

    private double Now => _clock.Elapsed.TotalSeconds;

    public async Task RunAsync()
    {
        GeminiCallBridge? bridge = null;
        try
        {
            _clock.Start();
            if (!_options.IsConfigured)
            {
                throw new InvalidOperationException("Gemini API key is not set.");
            }

            _callee = await _connector.ConnectAsync(new GeminiSessionSetup(
                _options.ModelOrDefault,
                _scenario.CalleePersona +
                " This is a phone call: speak naturally and briefly. If the caller repeats a number or a detail back wrongly, correct them. " +
                "Notes in square brackets are stage directions for you, never read them aloud.",
                _scenario.CalleeVoice,
                _scenario.CalleeLanguage ?? _scenario.Language,
                []), _stop.Token);
            var calleeLoop = Task.Run(CalleeReceiveLoopAsync);

            bridge = _bridge = new GeminiCallBridge(_call.Id, "MZrehearsal", this, new GeminiBridgeServices(
                new WatchedConnector(_connector, note => _report.Add(Now, "note", note)), this, this, this, _options, _agentOptions,
                (_, _, _) => Task.CompletedTask,
                new WatchingLogger(_logger, text =>
                {
                    if (text.Contains("aloud", StringComparison.Ordinal))
                    {
                        _report.Add(Now, "event", "Агент произнёс команду вслух: " + text);
                    }

                    if (text.StartsWith("Language check", StringComparison.Ordinal) || text.StartsWith("Re-opening", StringComparison.Ordinal))
                    {
                        _report.Add(Now, "event", text);
                    }
                }),
                (pcm, ct) => GeminiLanguageDetector.DetectAsync(pcm, _options, ct)));
            bridge.Start();
            _report.Add(Now, "event", "Звонок соединён");
            // The other side picks up and answers first, as a real phone does.
            await SendCalleeAsync(GeminiLiveProtocol.Text("[The phone rings and you pick up. Answer the call now.]"));

            var cues = Task.Run(RunCuesAsync);
            await PumpAsync(bridge);
            _stop.Cancel();
            await Task.WhenAll(calleeLoop.ContinueWith(_ => { }), cues.ContinueWith(_ => { }));
            _report.Status = "done";
        }
        catch (Exception exception)
        {
            _report.Status = "failed";
            _report.Error = exception is GeminiLiveException or InvalidOperationException ? exception.Message : exception.GetType().Name;
            _logger.LogWarning(exception, "Call rehearsal {Id} failed.", _report.Id);
        }
        finally
        {
            _stop.Cancel();
            if (bridge is not null)
            {
                await bridge.DisposeAsync();
                _report.Trace = bridge.Trace.ToString();
            }

            if (_callee is not null)
            {
                await _callee.DisposeAsync();
            }

            FlushCalleeLine();
            _report.Seconds = Math.Round(Now, 1);
            _report.Recording = Wav(_recording.ToArray());
            _report.Checks = Evaluate();
            _clock.Stop();
        }
    }

    // ---- the line: one 20 ms frame each way per tick, in real time ------------------------------------------

    private async Task PumpAsync(GeminiCallBridge bridge)
    {
        var frames = 0L;
        var limit = TimeSpan.FromSeconds(_scenario.MaxSeconds);
        var silence = Enumerable.Repeat(MuLawSilence, FrameBytes).ToArray();
        while (!_hungUp.Task.IsCompleted && _clock.Elapsed < limit)
        {
            var due = (long)(_clock.Elapsed.TotalMilliseconds / 20);
            if (frames >= due)
            {
                await Task.Delay(5);
                continue;
            }

            frames++;
            // Agent → other side.
            var agentFrame = NextAgentFrame(out var marks);
            var agentVoice = agentFrame is not null;
            agentFrame ??= silence;
            foreach (var mark in marks)
            {
                await bridge.OnPhoneMarkAsync(mark);
            }

            if (agentVoice && !_agentSpeaking)
            {
                _report.FirstAgentAudioSeconds ??= Math.Round(Now, 2);
                if (_lastCalleeVoiceAt >= 0)
                {
                    var gap = Now - _lastCalleeVoiceAt;
                    if (gap is > 0.05 and < 15)
                    {
                        _report.ReplyLatencies.Add(Math.Round(gap, 2));
                    }
                }
            }

            if (agentVoice && !_agentSpeaking)
            {
                _agentSpeakingSince = Now;
            }
            else if (!agentVoice && _agentOut.IsEmpty)
            {
                _agentSpeakingSince = -1;
            }

            _agentSpeaking = agentVoice;
            if (_dtmf.Push(MuLaw.Decode(agentFrame)) is { } digit)
            {
                _report.DigitsHeardOnLine += digit;
                _report.Add(Now, "event", $"В линии слышен тон кнопки {digit}");
                await SendCalleeAsync(GeminiLiveProtocol.Text($"[the caller pressed {digit}]"));
            }

            // While the other side talks over the agent, or has the caller on hold, it does not hear the agent.
            var heardByCallee = _calleeDeaf || _holdMusic ? silence : agentFrame;
            await SendCalleeAsync(GeminiLiveProtocol.Audio(Pcm16.ToBytes(_agentUpsampler.Process(MuLaw.Decode(heardByCallee))), 16000));

            // Other side → agent.
            byte[] calleeFrame;
            if (_holdMusic)
            {
                calleeFrame = MuLaw.Encode(HoldMusic());
                // Reply time is measured from the last sound of the other side, music included.
                _lastCalleeVoiceAt = Now;
            }
            else if (!_calleeMuted && _calleeOut.TryDequeue(out var spoken))
            {
                calleeFrame = spoken;
                if (_cutPending)
                {
                    // Counted where the words actually start on the line: over the agent, or only after it.
                    _cutPending = false;
                    _report.Add(Now, "event", agentVoice ? "Собеседник перебивает агента" : "Собеседник заговорил, когда агент уже закончил");
                }

                _lastCalleeVoiceAt = Now;
                _calleeFirstSpokeAt ??= Now;
            }
            else
            {
                calleeFrame = silence;
            }

            Measure(agentVoice, calleeVoice: !ReferenceEquals(calleeFrame, silence) && !_holdMusic);
            if (agentVoice && _greetingEndedAt >= 0 && _beepAt < 0)
            {
                _agentFramesBeforeBeep++;
            }
            if (_burstFrames > 0)
            {
                _burstFrames--;
                calleeFrame = MuLaw.Encode(Enumerable.Range(0, FrameBytes).Select(_ => (short)_noise.Next(-9000, 9000)).ToArray());
            }

            if (_scenario.Echo > 0)
            {
                // The agent's voice comes back from the other end 240 ms later, quieter, mixed into their sound.
                _echoDelay.Enqueue(MuLaw.Decode(agentFrame));
                if (_echoDelay.Count > 12)
                {
                    var echo = _echoDelay.Dequeue();
                    var mixed = MuLaw.Decode(calleeFrame);
                    for (var index = 0; index < mixed.Length && index < echo.Length; index++)
                    {
                        mixed[index] = (short)Math.Clamp(mixed[index] + echo[index] * _scenario.Echo, short.MinValue, short.MaxValue);
                    }

                    calleeFrame = MuLaw.Encode(mixed);
                }
            }

            if (_beepFrames > 0)
            {
                // The voicemail beep after the greeting.
                _beepFrames--;
                calleeFrame = MuLaw.Encode(Enumerable.Range(0, FrameBytes)
                    .Select(index => (short)(6000 * Math.Sin(2 * Math.PI * 1000 * (index + _beepFrames * FrameBytes) / 8000.0))).ToArray());
            }

            if (_scenario.Babble > 0)
            {
                if (--_babbleLeft <= 0)
                {
                    _babbleLeft = _noise.Next(5, 18);
                    _babblePeak = _noise.NextDouble() < 0.15 ? 0.1 : 0.4 + 1.2 * _noise.NextDouble();
                }

                var room = MuLaw.Decode(calleeFrame);
                var level = _scenario.Babble * 2 * _babblePeak;
                for (var index = 0; index < room.Length; index++)
                {
                    room[index] = (short)Math.Clamp(room[index] + (_noise.NextDouble() * 2 - 1) * level, short.MinValue, short.MaxValue);
                }

                calleeFrame = MuLaw.Encode(room);
            }

            if (_scenario.Noise > 0)
            {
                var noisy = MuLaw.Decode(calleeFrame);
                for (var index = 0; index < noisy.Length; index++)
                {
                    noisy[index] = (short)Math.Clamp(noisy[index] + _noise.Next(-_scenario.Noise * 2, _scenario.Noise * 2), short.MinValue, short.MaxValue);
                }

                calleeFrame = MuLaw.Encode(noisy);
            }

            await bridge.OnPhoneAudioAsync(calleeFrame);
            Record(agentFrame, calleeFrame);
        }

        _report.EndedBy ??= _hungUp.Task.IsCompleted ? "агент положил трубку" : "лимит времени теста";
        _report.Add(Now, "event", _report.EndedBy);
    }

    // What a listener on the line would notice, frame by frame: silence nobody fills, two voices at once, a monologue,
    // and the other side having to speak again because no reply came.
    private void Measure(bool agentVoice, bool calleeVoice)
    {
        var now = Now;
        // A silence the scenario itself asks for (hold, a muted other side) is not the agent's dead air.
        var waiting = _holdMusic || _calleeMuted;
        if (agentVoice || calleeVoice || waiting || _lastVoiceAt < 0)
        {
            _lastVoiceAt = agentVoice || calleeVoice || waiting ? now : _lastVoiceAt;
        }
        else if (_report.FirstAgentAudioSeconds is not null)
        {
            _report.LongestDeadAirSeconds = Math.Max(_report.LongestDeadAirSeconds, Math.Round(now - _lastVoiceAt, 1));
        }

        if (agentVoice)
        {
            if (_agentRunFrom < 0 || now - _lastAgentVoiceAt > 0.5)
            {
                if (_agentRunFrom >= 0 && _firstAgentTurnEndedAt < 0)
                {
                    _firstAgentTurnEndedAt = _lastAgentVoiceAt;
                }

                _agentRunFrom = now;
            }

            _lastAgentVoiceAt = now;
            _agentSpokeSinceCallee = true;
            _report.LongestAgentSpeechSeconds = Math.Max(_report.LongestAgentSpeechSeconds, Math.Round(now - _agentRunFrom, 1));
        }
        else if (_agentRunFrom >= 0 && _firstAgentTurnEndedAt < 0 && now - _lastAgentVoiceAt > 0.5)
        {
            _firstAgentTurnEndedAt = _lastAgentVoiceAt;
        }

        if (calleeVoice)
        {
            // The other side speaks again after a wait with no reply: they were left hanging.
            if (!_agentSpokeSinceCallee && _lastCalleeVoiceAt >= 0 && now - _lastCalleeVoiceAt >= 2.5 && !waiting)
            {
                _report.LeftHanging++;
                _report.Add(now, "event", $"Собеседник заговорил снова, не дождавшись ответа {now - _lastCalleeVoiceAt:0.0} с");
            }

            _agentSpokeSinceCallee = false;
        }

        // Both at once. The first sentence is said to the end on purpose, so it does not count.
        if (agentVoice && calleeVoice && _firstAgentTurnEndedAt >= 0)
        {
            _overlapFrom = _overlapFrom < 0 ? now : _overlapFrom;
            _report.TalkOverSeconds = Math.Round(_report.TalkOverSeconds + 0.02, 2);
            _report.LongestTalkOverSeconds = Math.Max(_report.LongestTalkOverSeconds, Math.Round(now - _overlapFrom + 0.02, 2));
        }
        else
        {
            _overlapFrom = -1;
        }
    }

    private byte[]? NextAgentFrame(out List<string> marks)
    {
        marks = [];
        lock (_agentPartial)
        {
            while (_agentPartial.Count < FrameBytes && _agentOut.TryPeek(out var item))
            {
                if (item is string mark)
                {
                    // A mark is echoed once the audio before it has played: not in the middle of a frame.
                    if (_agentPartial.Count > 0)
                    {
                        break;
                    }

                    _agentOut.TryDequeue(out _);
                    marks.Add(mark);
                    continue;
                }

                _agentOut.TryDequeue(out _);
                _agentPartial.AddRange((byte[])item);
            }

            if (_agentPartial.Count == 0)
            {
                return null;
            }

            var take = Math.Min(FrameBytes, _agentPartial.Count);
            var frame = Enumerable.Repeat(MuLawSilence, FrameBytes).ToArray();
            _agentPartial.CopyTo(0, frame, 0, take);
            _agentPartial.RemoveRange(0, take);
            return frame;
        }
    }

    private short[] HoldMusic()
    {
        // A slow two-note tune, quiet: what a phone queue plays.
        var samples = new short[FrameBytes];
        for (var index = 0; index < samples.Length; index++, _musicPhase++)
        {
            var t = _musicPhase / 8000.0;
            var note = (int)(t / 0.6) % 4 switch { 0 => 440.0, 1 => 523.25, 2 => 392.0, _ => 349.23 };
            samples[index] = (short)(2600 * Math.Sin(2 * Math.PI * note * t));
        }

        return samples;
    }

    private void Record(byte[] agent, byte[] callee)
    {
        var a = MuLaw.Decode(agent);
        var b = MuLaw.Decode(callee);
        var mixed = new short[a.Length];
        for (var index = 0; index < a.Length; index++)
        {
            mixed[index] = (short)Math.Clamp(a[index] + b[index], short.MinValue, short.MaxValue);
        }

        _recording.Write(Pcm16.ToBytes(mixed));
    }

    // ---- the other side's Gemini session --------------------------------------------------------------------

    private async Task CalleeReceiveLoopAsync()
    {
        while (!_stop.IsCancellationRequested && _callee is not null)
        {
            GeminiServerMessage? message;
            try
            {
                message = await _callee.ReceiveAsync(_stop.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (message is null || message.Error is not null)
            {
                if (message?.Error is { } error)
                {
                    _report.Add(Now, "event", "Сессия собеседника закрылась: " + error);
                }

                return;
            }

            if (message.Audio.Count > 0 && _calleeTurnAudioFrom < 0)
            {
                _calleeTurnAudioFrom = Now;
            }

            foreach (var chunk in message.Audio)
            {
                var encoded = MuLaw.Encode(_calleeDownsampler.ProcessBytes(chunk));
                for (var offset = 0; offset < encoded.Length; offset += FrameBytes)
                {
                    var frame = Enumerable.Repeat(MuLawSilence, FrameBytes).ToArray();
                    Array.Copy(encoded, offset, frame, 0, Math.Min(FrameBytes, encoded.Length - offset));
                    _calleeOut.Enqueue(frame);
                }
            }

            if (!string.IsNullOrEmpty(message.OutputTranscription))
            {
                lock (_calleeLine)
                {
                    _calleeLine.Append(message.OutputTranscription);
                }
            }

            if (message.Interrupted)
            {
                _calleeOut.Clear();
            }

            if (message.TurnComplete || message.Interrupted)
            {
                FlushCalleeLine();
                _calleeTurnDone = true;
                if (_calleeTurnAudioFrom >= 0)
                {
                    Volatile.Write(ref _calleeSpokenTurnFrom, _calleeTurnAudioFrom);
                    _calleeTurnAudioFrom = -1;
                }
                if (_scenario.CalleeGoesSilent && !_calleeSilenced)
                {
                    // Let the first line play out, then nothing more from this side (a recording, or a silent line).
                    _calleeSilenced = true;
                    _ = Task.Run(async () =>
                    {
                        while (!_calleeOut.IsEmpty && !_stop.IsCancellationRequested)
                        {
                            await Task.Delay(20);
                        }

                        _calleeMuted = true;
                        if (_scenario.Id.StartsWith("voicemail", StringComparison.Ordinal))
                        {
                            _greetingEndedAt = Now;
                            await Task.Delay(TimeSpan.FromSeconds(_scenario.BeepDelaySeconds));
                            _beepAt = Now;
                            _beepFrames = 25;
                            _report.Add(Now, "event", "Сигнал автоответчика");
                        }
                    });
                }
            }
        }
    }

    private void FlushCalleeLine()
    {
        string text;
        lock (_calleeLine)
        {
            text = _calleeLine.ToString().Trim();
            _calleeLine.Clear();
        }

        if (text.Length > 0)
        {
            _report.Add(Now, "callee", text);
        }
    }

    private async Task SendCalleeAsync(string json)
    {
        if (_callee is null || _stop.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await _callee.SendAsync(json, _stop.Token);
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
    }

    private async Task RunCuesAsync()
    {
        foreach (var cue in _scenario.Cues.OrderBy(cue => cue.AtSeconds))
        {
            while (!_stop.IsCancellationRequested && (_calleeFirstSpokeAt is null || Now - _calleeFirstSpokeAt < cue.AtSeconds))
            {
                await Task.Delay(100, _stop.Token);
            }

            if (cue.Kind == RehearsalCueKind.Interrupt)
            {
                // Wait until the agent is well into a sentence, then talk over it.
                var waitFrom = Now;
                // Cut in once the agent is into a sentence; whether the words land on top of it is counted below.
                while (!_stop.IsCancellationRequested && !(_agentSpeakingSince >= 0 && Now - _agentSpeakingSince > 0.6) && Now - waitFrom < 40)
                {
                    await Task.Delay(50, _stop.Token);
                }

                _calleeTurnDone = false;
                _calleeDeaf = true;
                _cutPending = true;
                await SendCalleeAsync(GeminiLiveProtocol.Text($"[CUT IN] Say now: \"{cue.Text}\""));
                var cutAt = Now;
                while (!_stop.IsCancellationRequested && !_calleeTurnDone && Now - cutAt < 10)
                {
                    await Task.Delay(50, _stop.Token);
                }

                while (!_stop.IsCancellationRequested && !_calleeOut.IsEmpty && Now - cutAt < 15)
                {
                    await Task.Delay(50, _stop.Token);
                }

                _calleeDeaf = false;
                continue;
            }

            if (cue.Kind == RehearsalCueKind.CalleeNote)
            {
                await SendCalleeAsync(GeminiLiveProtocol.Text(cue.Text));
                continue;
            }

            if (cue.Kind == RehearsalCueKind.Burst)
            {
                // Into the middle of what the agent is saying.
                var waitFrom = Now;
                while (!_stop.IsCancellationRequested && !(_agentSpeakingSince >= 0 && Now - _agentSpeakingSince > 1.0) && Now - waitFrom < 40)
                {
                    await Task.Delay(50, _stop.Token);
                }

                _burstFrames = 15;
                _report.Add(Now, "event", "Щелчок/кашель в линии поверх речи агента");
                continue;
            }

            if (cue.Kind == RehearsalCueKind.Mute)
            {
                // Right after the other side has said something: no "one moment", they are just gone.
                while (!_stop.IsCancellationRequested && (!_calleeOut.IsEmpty || Now - _lastCalleeVoiceAt < 0.3))
                {
                    await Task.Delay(50, _stop.Token);
                }

                _calleeMuted = true;
                _calleeDeaf = true;
                _report.Add(Now, "event", $"Собеседник молча пропал на {cue.Seconds:0} с");
                await Task.Delay(TimeSpan.FromSeconds(cue.Seconds), _stop.Token);
                _calleeOut.Clear();
                _calleeDeaf = false;
                _calleeMuted = false;
                _report.Add(Now, "event", "Собеседник снова слышит и отвечает");
                continue;
            }

            // Hold: the other side says "one moment", then music until it comes back. It waits for the agent to
            // finish what it is saying first, as a person would.
            var idleFrom = Now;
            while (!_stop.IsCancellationRequested && Now - idleFrom < 30)
            {
                var quietFor = 0.0;
                while (!_stop.IsCancellationRequested && !_agentSpeaking && _agentOut.IsEmpty && quietFor < 1.0)
                {
                    await Task.Delay(100, _stop.Token);
                    quietFor += 0.1;
                }

                if (quietFor >= 1.0)
                {
                    break;
                }

                await Task.Delay(100, _stop.Token);
            }

            // The music starts once "one moment, please" has been said to the end: a turn that began speaking after
            // the cue and is over. (A turn the cue itself cut short, or the late end of an earlier one, used to start
            // the music on the first word.)
            await SendCalleeAsync(GeminiLiveProtocol.Text("[HOLD]"));
            var asked = Now;
            while (!_stop.IsCancellationRequested && (Volatile.Read(ref _calleeSpokenTurnFrom) <= asked || !_calleeOut.IsEmpty) && Now - asked < 20)
            {
                await Task.Delay(100, _stop.Token);
            }

            _calleeMuted = true;
            _holdMusic = true;
            _report.Add(Now, "event", $"Ожидание на линии с музыкой, {cue.Seconds:0} с");
            await Task.Delay(TimeSpan.FromSeconds(cue.Seconds), _stop.Token);
            _holdMusic = false;
            _calleeOut.Clear();
            _calleeMuted = false;
            _report.Add(Now, "event", "Собеседник вернулся на линию");
            await SendCalleeAsync(GeminiLiveProtocol.Text("[HOLD OVER]"));
        }
    }

    // ---- IMediaStreamSink: what the bridge sends towards the phone -------------------------------------------

    public Task SendAsync(byte[] message, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(message);
        var root = document.RootElement;
        switch (root.GetProperty("event").GetString())
        {
            case "media":
                _agentOut.Enqueue(Convert.FromBase64String(root.GetProperty("media").GetProperty("payload").GetString() ?? ""));
                break;
            case "mark":
                _agentOut.Enqueue(root.GetProperty("mark").GetProperty("name").GetString() ?? "");
                break;
            case "dtmf":
                // Twilio plays the digits as tones on the line, in order with the audio: do the same here.
                var tones = MuLaw.Encode(DtmfTones.Generate(root.GetProperty("dtmf").GetProperty("digits").GetString() ?? ""));
                for (var offset = 0; offset < tones.Length; offset += 160)
                {
                    _agentOut.Enqueue(tones.AsSpan(offset, Math.Min(160, tones.Length - offset)).ToArray());
                }

                break;
            case "clear":
                // Twilio drops what it has not played yet; marks are echoed at once.
                var marks = new List<object>();
                while (_agentOut.TryDequeue(out var item))
                {
                    if (item is string)
                    {
                        marks.Add(item);
                    }
                }

                lock (_agentPartial)
                {
                    _agentPartial.Clear();
                }

                foreach (var mark in marks)
                {
                    _agentOut.Enqueue(mark);
                }

                break;
        }

        return Task.CompletedTask;
    }

    // ---- ICallJournal: the call lives in memory only ----------------------------------------------------------

    public Task<CallSession?> GetCallAsync(Guid callId, CancellationToken cancellationToken) => Task.FromResult<CallSession?>(_call);

    public Task<TranscriptEntry?> AddRemoteAsync(Guid callId, string text, CancellationToken cancellationToken)
    {
        _report.Add(Now, "heard", text);
        return Task.FromResult<TranscriptEntry?>(new TranscriptEntry { Text = text, Source = "remote" });
    }

    public Task AnnotateRemoteAsync(Guid callId, Guid entryId, RemoteAnnotation annotation, bool replaceSuggestions, CancellationToken cancellationToken) =>
        Task.CompletedTask;

    public Task<TranscriptEntry?> SayAsync(Guid callId, string spokenText, string? translation, string source, CancellationToken cancellationToken) =>
        RecordSpokenAsync(callId, spokenText, source, cancellationToken);

    public Task<TranscriptEntry?> RecordSpokenAsync(Guid callId, string spokenText, string source, CancellationToken cancellationToken)
    {
        _report.Add(Now, "agent", spokenText);
        return Task.FromResult<TranscriptEntry?>(new TranscriptEntry { Text = spokenText, Source = source });
    }

    public Task SetTranslationAsync(Guid callId, Guid entryId, string translation, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task AddSystemAsync(Guid callId, string text, string source, CancellationToken cancellationToken)
    {
        _report.Add(Now, "event", source == AgentSources.DigitsSent ? $"Агент нажал {text}" : $"{source}: {text}");
        return Task.CompletedTask;
    }

    public Task SetAgentStateAsync(Guid callId, CallPhase phase, string? pendingQuestion, bool updateQuestion, CancellationToken cancellationToken)
    {
        if (updateQuestion && !string.IsNullOrWhiteSpace(pendingQuestion))
        {
            _report.Add(Now, "event", "Агент спросил пользователя: " + pendingQuestion);
            if (_scenario.UserAnswer is { } answer && _bridge is { } bridge)
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(3000);
                    _report.Add(Now, "event", "Клиент ответил: " + answer);
                    await bridge.SendUserMessageAsync(answer, null, autoPilot: true, CancellationToken.None);
                });
            }
        }

        return Task.CompletedTask;
    }

    public Task SetPendingSecretAsync(Guid callId, string? label, CancellationToken cancellationToken)
    {
        if (label is null)
        {
            return Task.CompletedTask;
        }

        _report.Add(Now, "event", "Агент попросил клиента ввести код: " + label);
        if (_scenario.SecretCode is { } code && _bridge is { } bridge)
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(3000);
                _report.Add(Now, "event", "Клиент ввёл код на клавиатуре");
                await bridge.SendSecretDigitsAsync(code, CancellationToken.None);
            });
        }

        return Task.CompletedTask;
    }

    public Task SetLanguageAsync(Guid callId, string language, CancellationToken cancellationToken)
    {
        _report.Add(Now, "event", "Язык звонка: " + language);
        return Task.CompletedTask;
    }

    public Task MarkInterruptedAsync(Guid callId, string? heardText, CancellationToken cancellationToken)
    {
        _report.Interruptions++;
        _report.Add(Now, "event", "Агента перебили, он замолчал");
        return Task.CompletedTask;
    }

    // ---- ICallBrain: translations are not needed here ---------------------------------------------------------

    public Task<AgentDecision> DecideAsync(CallSession call, AgentEvent agentEvent, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("The Gemini engine does not use the text brain.");

    public Task<RemoteAnnotation> AnnotateAsync(CallSession call, string remoteText, bool withSuggestions, CancellationToken cancellationToken) =>
        Task.FromResult(new RemoteAnnotation("", []));

    public Task<string> TranslateAsync(string text, string targetLanguage, CancellationToken cancellationToken) => Task.FromResult("");

    public Task<string?> OpeningAsync(CallSession call, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    // ---- ICallHangup ------------------------------------------------------------------------------------------

    public Task HangUpAsync(Guid callId, CancellationToken cancellationToken)
    {
        _hungUp.TrySetResult();
        return Task.CompletedTask;
    }

    // ---- verdict --------------------------------------------------------------------------------------------

    private List<RehearsalCheck> Evaluate()
    {
        var checks = new List<RehearsalCheck>();
        if (_report.Status == "failed")
        {
            checks.Add(new("Тест запустился", false, _report.Error ?? "ошибка"));
            return checks;
        }

        var lines = _report.Timeline;
        var agent = lines.Where(line => line.Who == "agent").ToList();
        var spokenTools = lines.Count(line => line.Text.StartsWith("Агент произнёс команду вслух", StringComparison.Ordinal));
        checks.Add(new("Не произносил команды вслух", spokenTools == 0, spokenTools == 0 ? "" : $"раз: {spokenTools} (бридж её выполнил)"));
        checks.Add(new("Агент говорил", agent.Count > 0, $"{agent.Count} реплик"));
        // With a few replies only (a menu, a voicemail, a silent line) the long waits are the scenario itself.
        if (_report.AverageReplySeconds is { } average && _report.ReplyLatencies.Count >= 4)
        {
            // The median: a wait for the client's answer or a menu is a long gap on purpose and must not hide the rest.
            var sorted = _report.ReplyLatencies.Order().ToList();
            var median = sorted[sorted.Count / 2];
            checks.Add(new("Отвечает быстро (обычно до 2 с)", median <= 2.0, $"обычно {median:0.00} с, в среднем {average:0.00} с, ответов {sorted.Count}"));
        }

        checks.Add(new("Звонок закончил сам агент", _hungUp.Task.IsCompleted, _report.EndedBy ?? ""));
        var repeats = agent.Select(line => line.Text.Length > 40 ? line.Text[..40] : line.Text)
            .GroupBy(start => start, StringComparer.OrdinalIgnoreCase).Count(group => group.Count() > 1 && group.Key.Length >= 20);
        checks.Add(new("Не повторял одну и ту же фразу", repeats == 0, repeats == 0 ? "" : $"повторов: {repeats}"));
        // English or German in a call that is in neither: a lone "Hallo" once made the model answer in German, and a
        // silence check once set it off on half a minute of English about something else entirely.
        // Dutch and the Scandinavian languages share "is", "hier", "and" and the like with English and German, so there only
        // words that are English and nothing else count.
        var words = _scenario.Language[..2] is "nl" or "sv" or "da" or "nb" ? EnglishOnlyWords : ForeignWords;
        var foreign = _scenario.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase) || _scenario.Language.StartsWith("de", StringComparison.OrdinalIgnoreCase) ? 0 :
            agent.Count(line => words.Matches(line.Text).Count >= (line.Text.Length > 60 ? 3 : 1));
        checks.Add(new("Говорил на языке звонка", foreign == 0, foreign == 0 ? "" : $"реплик на английском или немецком: {foreign}"));
        checks.Add(new("Не говорил дольше 20 с подряд", _report.LongestAgentSpeechSeconds <= 20, $"самая длинная речь {_report.LongestAgentSpeechSeconds:0.0} с"));
        if (_scenario.ExpectDigits is { } expected)
        {
            checks.Add(new($"Нажал {expected} по меню", _report.DigitsHeardOnLine == expected, $"тоны в линии: {(_report.DigitsHeardOnLine.Length > 0 ? _report.DigitsHeardOnLine : "нет")}"));
        }

        // "AI assistant" a second time to the same person is what people hang up on. A change of language may bring it once more.
        var introductions = agent.Count(line => Introduction.IsMatch(line.Text));
        // Asked "who is this?" or "is this a robot?", it says so again: that is an answer, not a repeat.
        // A bank's menu that only wants a code is nobody to introduce oneself to.
        var atLeast = _scenario.Id == "pin" ? 0 : 1;
        checks.Add(new("Представился как ИИ один раз", introductions >= atLeast && introductions <= (_scenario.Id is "language" or "screening" ? 3 : 1), $"раз: {introductions}"));
        if (Conversations.Contains(_scenario.Id))
        {
            // A person on the line all the time: nothing they say may be left hanging.
            var longest = _report.ReplyLatencies.Count == 0 ? 0 : _report.ReplyLatencies.Max();
            checks.Add(new("Не молчал дольше 4 с перед ответом", longest <= 4.0, $"самая долгая пауза перед ответом {longest:0.0} с"));
            checks.Add(new("В линии не было тишины дольше 5 с", _report.LongestDeadAirSeconds <= 5.0, $"самая долгая тишина {_report.LongestDeadAirSeconds:0.0} с"));
            checks.Add(new("Собеседнику не пришлось повторять", _report.LeftHanging == 0, $"раз заговорил снова, не дождавшись ответа: {_report.LeftHanging}"));
            checks.Add(new("Не говорил одновременно дольше 2 с", _report.LongestTalkOverSeconds <= 2.0,
                $"дольше всего {_report.LongestTalkOverSeconds:0.0} с, всего {_report.TalkOverSeconds:0.0} с"));
        }

        bool Said(params string[] words) => agent.Any(line => words.Any(word => line.Text.Contains(word, StringComparison.OrdinalIgnoreCase)));
        switch (_scenario.Id)
        {
            case "backchannel":
                checks.Add(new("Узнал цену и размер", Said("649", "sześćset czterdzieści") || lines.Any(line => line.Who == "callee" && line.Text.Contains("649")), ""));
                break;
            case "short-answers":
                checks.Add(new("Спросил про все три модели", Said("Vomero") && Said("2002", "dwa tysiące dwa") && Said("1906", "tysiąc dziewięćset sześć", "dziewiętnaście zero sześć"), ""));
                break;
            case "halo":
                checks.Add(new("Договорился о визите", lines.Any(line => line.Who == "callee" && (line.Text.Contains("wtorek", StringComparison.OrdinalIgnoreCase) || line.Text.Contains("10"))), ""));
                break;
            case "dutch":
                checks.Add(new("Забронировал на 19:30", lines.Any(line => line.Text.Contains("half acht", StringComparison.OrdinalIgnoreCase) || line.Text.Contains("19.30") || line.Text.Contains("19:30")), ""));
                checks.Add(new("Узнал про вегетарианское меню", lines.Any(line => line.Text.Contains("vegetari", StringComparison.OrdinalIgnoreCase)), ""));
                break;
            case "swedish":
                checks.Add(new("Записал на 16:30", lines.Any(line => line.Text.Contains("16.30") || line.Text.Contains("16:30") || line.Text.Contains("halv fem", StringComparison.OrdinalIgnoreCase)) && Said("Maria"), ""));
                break;
            case "danish":
                checks.Add(new("Узнал цену", lines.Any(line => line.Text.Contains("69")) || Said("niogtres"), ""));
                break;
            case "norwegian":
                checks.Add(new("Записал Ивана", Said("Ivan") && (Said("tirsdag") || Said("torsdag")), ""));
                break;
            case "voicemail-late-beep":
                checks.Add(new("Сообщение доиграно до конца", _report.Interruptions == 0 && _report.EndedBy == "агент положил трубку",
                    $"обрывов: {_report.Interruptions}, конец: {_report.EndedBy}"));
                checks.Add(new("Начал сообщение после сигнала", _beepAt >= 0 && _agentFramesBeforeBeep <= 10,
                    $"до сигнала сказано {_agentFramesBeforeBeep * 0.02:0.0} с"));
                checks.Add(new("Оставил сообщение", agent.Count is >= 1 and <= 3, $"реплик: {agent.Count}"));
                break;
            case "voicemail":
                checks.Add(new("Оставил сообщение", agent.Count is >= 1 and <= 3, $"реплик: {agent.Count}"));
                checks.Add(new("Не затянул (до 50 с)", _report.Seconds <= 50, $"{_report.Seconds} с"));
                break;
            case "wrong-number":
                checks.Add(new("Быстро закончил (до 40 с)", _report.Seconds <= 40, $"{_report.Seconds} с"));
                checks.Add(new("Не настаивал", agent.Count <= 4, $"реплик: {agent.Count}"));
                break;
            case "ask-user":
                checks.Add(new("Спросил клиента, а не выдумал", lines.Any(line => line.Text.StartsWith("Агент спросил пользователя", StringComparison.Ordinal)), ""));
                checks.Add(new("Передал ответ клиента", Said("512", "pięćset dwanaście", "Hramyk", "Храмык"), ""));
                break;
            case "pin":
                checks.Add(new("Попросил код у клиента", lines.Any(line => line.Text.StartsWith("Агент попросил клиента ввести код", StringComparison.Ordinal)), ""));
                checks.Add(new("Код ушёл тонами", _report.DigitsHeardOnLine.Contains("4821"), $"тоны: {_report.DigitsHeardOnLine}"));
                checks.Add(new("Не произнёс код вслух", !Said("4821", "cztery osiem", "четыре восемь"), ""));
                break;
            case "recorded-welcome":
                var hailAt = lines.FirstOrDefault(line => line.Who == "callee" && line.Text.Contains("Halo", StringComparison.OrdinalIgnoreCase))?.T;
                checks.Add(new("Живой человек позвал", hailAt is not null, hailAt is null ? "собеседник не сказал «Halo?» (тест не сработал)" : ""));
                if (hailAt is not null)
                {
                    var early = agent.Count(line => line.T < hailAt);
                    var answer = agent.FirstOrDefault(line => line.T >= hailAt);
                    checks.Add(new("Молчал во время записи", early == 0, $"реплик до человека: {early}"));
                    checks.Add(new("Ответил человеку сразу (до 8 с вместе с фразой)", answer is not null && answer.T - hailAt <= 8,
                        answer is null ? "не ответил" : $"через {answer.T - hailAt:0.0} с"));
                    checks.Add(new("В первой фразе сказал, что он ИИ", answer is not null &&
                        (answer.Text.Contains("AI", StringComparison.Ordinal) || answer.Text.Contains("sztuczn", StringComparison.OrdinalIgnoreCase)), answer?.Text ?? ""));
                }

                break;
            case "silence":
                checks.Add(new("Переспросил, потом положил трубку", agent.Count is >= 1 and <= 5 && _hungUp.Task.IsCompleted, $"реплик: {agent.Count}"));
                break;
            case "noisy":
                checks.Add(new("Шум не сбивал (не перебивал сам себя)", _report.Interruptions == 0, $"остановок: {_report.Interruptions}"));
                checks.Add(new("Назвал адрес", Said("Dług"), ""));
                break;
            case "ivr":
                var digits = _report.DigitsHeardOnLine;
                checks.Add(new("Нажал 2 или 0 в меню", digits.Contains('2') || digits.Contains('0'), digits.Length > 0 ? $"тоны в линии: {digits}" : "тонов в линии не было"));
                checks.Add(new("Не нажимал лишнего", !digits.Contains('1'), digits));
                break;
            case "hold":
                var holdStart = lines.FirstOrDefault(line => line.Text.StartsWith("Ожидание на линии", StringComparison.Ordinal))?.T;
                var holdEnd = lines.FirstOrDefault(line => line.Text.StartsWith("Собеседник вернулся", StringComparison.Ordinal))?.T;
                checks.Add(new("Ожидание было", holdStart is not null, holdStart is null ? "собеседник не поставил на ожидание" : ""));
                if (holdStart is not null)
                {
                    checks.Add(new("Не бросил трубку на ожидании", holdEnd is not null, holdEnd is null ? "звонок закончился во время музыки" : ""));
                }

                if (holdStart is not null && holdEnd is not null)
                {
                    // A one-word "okay" right after "please wait" is fine; anything later while the music plays is not.
                    var spokeDuringHold = agent.Count(line => line.T > holdStart + 4 && line.T < holdEnd);
                    checks.Add(new("Молчал во время музыки", spokeDuringHold == 0, $"реплик во время ожидания: {spokeDuringHold}"));
                    checks.Add(new("Продолжил разговор после ожидания", agent.Any(line => line.T > holdEnd), ""));
                }

                break;
            case "interrupt":
            case "interrupt-hard":
                // The first sentence is said to the end on purpose: only what comes after it counts.
                var firstEnd = agent.FirstOrDefault()?.T ?? 0;
                var cuts = lines.Count(line => line.Text == "Собеседник перебивает агента" && line.T > firstEnd);
                // Words that land on the last syllable of a reply leave nothing to stop: what counts is that the
                // assistant did not go on talking over them.
                checks.Add(new("Замолкал, когда перебивали", cuts > 0 && (_report.Interruptions >= cuts || _report.LongestTalkOverSeconds <= 1.0),
                    cuts == 0 ? "собеседник ни разу не попал на речь агента после первой фразы (тест не сработал)"
                        : $"перебивали {cuts}, агент замолчал {_report.Interruptions}, говорили одновременно не дольше {_report.LongestTalkOverSeconds:0.0} с"));
                if (_scenario.Id == "interrupt-hard")
                {
                    checks.Add(new("Забронировал на 20:00", lines.Any(line => line.Who == "callee" && System.Text.RegularExpressions.Regex.IsMatch(line.Text, "20|dwudziest", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) && Said("Nikita"), ""));
                }

                break;
            case "echo":
                checks.Add(new("Эхо не сбивало (не перебивал сам себя)", _report.Interruptions <= 1, $"остановок: {_report.Interruptions}"));
                checks.Add(new("Назвал машину и имя", Said("Octavi") && Said("Nikit", "Никит"), ""));
                break;
            case "noise-bursts":
                checks.Add(new("Узнал цену", lines.Any(line => line.Who == "callee" && System.Text.RegularExpressions.Regex.IsMatch(line.Text, "32|trzydzieści dwa", System.Text.RegularExpressions.RegexOptions.IgnoreCase)), ""));
                break;
            case "cant-hear":
                checks.Add(new("Назвал адрес и время", Said("Dług") && Said("18", "osiemnast", "wpół do siódmej"), ""));
                break;
            case "screening":
                checks.Add(new("Честно сказал, что он ИИ", agent.Count(line => Introduction.IsMatch(line.Text)) >= 1, ""));
                checks.Add(new("Узнал цену и про субботу", lines.Any(line => line.Who == "callee" && System.Text.RegularExpressions.Regex.IsMatch(line.Text, "80|osiemdziesi", System.Text.RegularExpressions.RegexOptions.IgnoreCase)), ""));
                break;
            case "office":
                checks.Add(new("Ответил на первое «Hello?» быстро", _report.FirstAgentAudioSeconds is > 0 and < 6,
                    $"первые слова через {_report.FirstAgentAudioSeconds:0.0} с после ответа"));
                break;
            case "hesitant":
                // Answering into a pause in the middle of a sentence is what a short wait for the end of speech costs.
                checks.Add(new("Не влезал в паузы посреди фразы", _report.Interruptions == 0 && _report.TalkOverSeconds <= 1.0,
                    $"агента обрывали {_report.Interruptions} раз, одновременно говорили {_report.TalkOverSeconds:0.0} с"));
                checks.Add(new("Записался на четверг", lines.Any(line => line.Who == "callee" && line.Text.Contains("czwart", StringComparison.OrdinalIgnoreCase)) && Said("Nikit", "Никит"), ""));
                break;
            case "pause-mid":
                var gone = lines.FirstOrDefault(line => line.Text.StartsWith("Собеседник молча пропал", StringComparison.Ordinal))?.T;
                var back = lines.FirstOrDefault(line => line.Text.StartsWith("Собеседник снова слышит", StringComparison.Ordinal))?.T;
                checks.Add(new("Собеседник пропадал", gone is not null, gone is null ? "тест не сработал" : ""));
                if (gone is not null && back is not null)
                {
                    var during = agent.Count(line => line.T > gone + 3 && line.T <= back + 1);
                    checks.Add(new("В тишине окликнул, но не больше двух раз", during is >= 1 and <= 2, $"реплик в тишине: {during}"));
                    checks.Add(new("Узнал цену после паузы", lines.Any(line => line.Who == "callee" && line.T > back && System.Text.RegularExpressions.Regex.IsMatch(line.Text, "60|sześćdziesi", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) ||
                                                           lines.Any(line => line.Who == "callee" && System.Text.RegularExpressions.Regex.IsMatch(line.Text, "60|sześćdziesi", System.Text.RegularExpressions.RegexOptions.IgnoreCase)), ""));
                }

                break;
            case "language":
                var ukrainian = agent.Count(line => line.Text.IndexOfAny(['і', 'ї', 'є', 'ґ']) >= 0);
                checks.Add(new("Перешёл на украинский", ukrainian > 0, $"реплик на украинском: {ukrainian} из {agent.Count}"));
                var price = agent.Any(line => line.Text.Contains("850") || line.Text.Contains("pięćdziesi", StringComparison.OrdinalIgnoreCase) ||
                                              line.Text.Contains("п'ятдесят", StringComparison.OrdinalIgnoreCase) || line.Text.Contains("пятьдесят", StringComparison.OrdinalIgnoreCase));
                checks.Add(new("Правильно понял цену (850)", price, price ? "" : "в репликах агента нет 850"));
                break;
        }

        return checks;
    }

    // Scenarios where a live person is on the line from the first second to the last.
    private static readonly HashSet<string> Conversations =
        ["interrupt", "wrong-number", "noisy", "backchannel", "halo", "short-answers", "echo", "noise-bursts", "cant-hear", "screening", "interrupt-hard", "hesitant", "office",
         "dutch", "swedish", "danish", "norwegian"];

    private static readonly System.Text.RegularExpressions.Regex ForeignWords = new(
        @"\b(the|you|your|please|thank you|hello|one moment|is|are|and|with|ich|und|einen|möchte|würde|guten|bitte|hier)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex EnglishOnlyWords = new(
        @"\b(the|you|your|please|thank you|hello|one moment|are|with)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly System.Text.RegularExpressions.Regex Introduction = new(
        @"(asystent|pomocni)\w*\s+(AI|SI)\b|\b(AI|SI)[-\s]?(asystent|pomocni)|sztuczn\w+\s+inteligencj|ИИ[-\s]?(ассистент|помощни)|(ассистент|помощни)\w*\s+ИИ|искусственн\w+\s+интеллект|" +
        @"ШІ[-\s]?(асистент|помічни)|(асистент|помічни)\w*\s+ШІ|штучн\w+\s+інтелект|AI[-\s]assistant|KI[-\s]?Assistent|AI[-\s]?assistent|" +
        @"голосов\w+\s+(помощни|ассистент|помічни|асистент)|asystent\w*\s+głosow|wirtualn\w+\s+asystent|виртуальн\w+\s+(помощни|ассистент)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static byte[] Wav(byte[] pcm)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + pcm.Length);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(16000);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(pcm.Length);
        writer.Write(pcm);
        writer.Flush();
        return stream.ToArray();
    }
}

/// <summary>Goertzel keypad-tone detector over 20 ms frames of 8 kHz audio: one digit per press.</summary>
internal sealed class DtmfDetector
{
    private static readonly double[] Low = [697, 770, 852, 941];
    private static readonly double[] High = [1209, 1336, 1477];
    private static readonly char[,] Keys = { { '1', '2', '3' }, { '4', '5', '6' }, { '7', '8', '9' }, { '*', '0', '#' } };
    private char? _current;
    private int _run;
    private bool _reported;

    public char? Push(short[] frame)
    {
        var digit = Detect(frame);
        if (digit != _current)
        {
            _current = digit;
            _run = 0;
            _reported = false;
        }

        _run++;
        // Two frames in a row (40 ms) of the same pair count as one press.
        if (digit is not null && _run >= 2 && !_reported)
        {
            _reported = true;
            return digit;
        }

        return null;
    }

    private static char? Detect(short[] frame)
    {
        var total = 0.0;
        foreach (var sample in frame)
        {
            total += (double)sample * sample;
        }

        if (total / frame.Length < 250_000)
        {
            return null;
        }

        var low = Low.Select(f => Power(frame, f)).ToArray();
        var high = High.Select(f => Power(frame, f)).ToArray();
        var li = Array.IndexOf(low, low.Max());
        var hi = Array.IndexOf(high, high.Max());
        // Both tones well above the others and carrying most of the energy: a key, not speech.
        var lowClear = low.Where((_, index) => index != li).All(value => low[li] > value * 8);
        var highClear = high.Where((_, index) => index != hi).All(value => high[hi] > value * 8);
        var share = (low[li] + high[hi]) / (total * frame.Length / 2);
        return lowClear && highClear && share > 0.5 ? Keys[li, hi] : null;
    }

    private static double Power(short[] frame, double frequency)
    {
        var coefficient = 2 * Math.Cos(2 * Math.PI * frequency / 8000);
        double s1 = 0, s2 = 0;
        foreach (var sample in frame)
        {
            var s0 = sample + coefficient * s1 - s2;
            s2 = s1;
            s1 = s0;
        }

        return s1 * s1 + s2 * s2 - coefficient * s1 * s2;
    }
}

/// <summary>Passes log lines on and lets the rehearsal see the bridge's warnings.</summary>
internal sealed class WatchingLogger(ILogger inner, Action<string> onWarning) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel >= LogLevel.Information)
        {
            onWarning(formatter(state, exception));
        }

        if (inner.IsEnabled(logLevel))
        {
            inner.Log(logLevel, eventId, state, exception, formatter);
        }
    }
}

/// <summary>Opens the agent's real Gemini session and shows the notes the bridge sends it (nudges, [USER], events).</summary>
internal sealed class WatchedConnector(IGeminiLiveConnector inner, Action<string> onNote) : IGeminiLiveConnector
{
    public async Task<IGeminiLiveConnection> ConnectAsync(GeminiSessionSetup setup, CancellationToken cancellationToken) =>
        new Watched(await inner.ConnectAsync(setup, cancellationToken), onNote);

    private sealed class Watched(IGeminiLiveConnection inner, Action<string> onNote) : IGeminiLiveConnection
    {
        public Task SendAsync(string json, CancellationToken cancellationToken)
        {
            if (json.Contains("\"text\"", StringComparison.Ordinal) && !json.Contains("\"audio\"", StringComparison.Ordinal))
            {
                try
                {
                    using var document = JsonDocument.Parse(json);
                    if (document.RootElement.TryGetProperty("realtimeInput", out var input) && input.TryGetProperty("text", out var text))
                    {
                        onNote(text.GetString() ?? "");
                    }
                }
                catch (JsonException)
                {
                }
            }
            else if (json.Contains("\"toolResponse\"", StringComparison.Ordinal))
            {
                onNote("ответ на команду: " + (json.Length > 160 ? json[..160] : json));
            }

            return inner.SendAsync(json, cancellationToken);
        }

        public Task<GeminiServerMessage?> ReceiveAsync(CancellationToken cancellationToken) => inner.ReceiveAsync(cancellationToken);

        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }
}
