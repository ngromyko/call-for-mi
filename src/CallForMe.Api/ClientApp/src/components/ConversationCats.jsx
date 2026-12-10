import { isLive } from "../utils/callState.js";

// Line-art cats drawn faintly behind the conversation. One shows what the call is doing
// (talking on the phone, on hold with a headset, waving once it is over), a second one just sits there.
const CATS = {
  phone: (
    <>
      <g className="ln">
      <path d="M54,70 Q65,71 65,61 Q65,54 60,52"/>
      <path className="bg" d="M33,62 L19,48 L24.5,43.5 L36,55 Z"/>
      <path className="bg" d="M32,44 Q23,58 25,71 Q25,74 29,74 H51 Q55,74 55,71 Q57,58 48,44"/>
      <path d="M37,64 V74 M43,64 V74"/>
      <g className="c1-head">
      <path className="bg" d="M28,31 L28,17 L36,25 Z"/>
      <path className="bg" d="M44,25 L52,17 L52,31 Z"/>
      <ellipse className="bg" cx="40" cy="36" rx="14" ry="12"/>
      <circle className="dot" cx="35" cy="34.5" r="1.5"/>
      <circle className="dot" cx="46" cy="34.5" r="1.5"/>
      <path className="dot" d="M39.3,38.4 h2.4 l-1.2,1.3 z"/>
      <ellipse className="c1-mouth bg" cx="40.5" cy="42.3" rx="1.6" ry="1.4"/>
      <path className="thin" d="M51,38.5 L58,37.5 M51,41 L58,42"/>
      <g transform="rotate(9 21 35)">
      <rect className="bg" x="16" y="26" width="10.5" height="18" rx="2.2"/>
      <path className="thin" d="M19.7,28.6 H22.8"/>
      </g>
      </g>
      <path className="bg" d="M17,44 Q17,40.5 21,40.5 Q25,40.5 25,44.5 Q25,48.5 21,48.5 Q17,48.5 17,44 Z"/>
      <path className="thin" d="M19.7,41.2 V43.2 M22.3,41.2 V43.2"/>
      </g>
      <g className="ln">
      <path className="bg" d="M58,5 H71 Q74,5 74,8 V15 Q74,18 71,18 H63 L58,22 L59.5,18 H58 Q55,18 55,15 V8 Q55,5 58,5 Z"/>
      </g>
      <circle className="dot c1-d" cx="60" cy="11.5" r="1.2"/>
      <circle className="dot c1-d c1-d2" cx="64.5" cy="11.5" r="1.2"/>
      <circle className="dot c1-d c1-d3" cx="69" cy="11.5" r="1.2"/>
    </>
  ),
  wave: (
    <>
      <g className="ln">
      <path d="M26,70 Q15,71 15,61 Q15,54 20,52"/>
      <g className="c2-arm">
      <path className="bg" d="M46,58 L52,39 L60,41.5 L54,60 Z"/>
      <circle className="bg" cx="57" cy="34" r="6.3"/>
      <ellipse className="dot" cx="57" cy="36.3" rx="2.4" ry="1.9"/>
      <circle className="dot" cx="53.7" cy="32.6" r="1.1"/>
      <circle className="dot" cx="57" cy="30.9" r="1.1"/>
      <circle className="dot" cx="60.3" cy="32.6" r="1.1"/>
      </g>
      <path className="bg" d="M32,44 Q23,58 25,71 Q25,74 29,74 H51 Q55,74 55,71 Q57,58 48,44"/>
      <path d="M37,64 V74 M43,64 V74"/>
      <path className="bg" d="M28,31 L28,17 L36,25 Z"/>
      <path className="bg" d="M44,25 L52,17 L52,31 Z"/>
      <ellipse className="bg" cx="40" cy="36" rx="14" ry="12"/>
      <circle className="dot" cx="35" cy="35" r="1.5"/>
      <circle className="dot" cx="45" cy="35" r="1.5"/>
      <path className="dot" d="M38.8,38.6 h2.4 l-1.2,1.3 z"/>
      <path className="thin" d="M37.5,41 Q38.75,42.4 40,41 Q41.25,42.4 42.5,41"/>
      <path className="thin" d="M29,38.5 L22,37.5 M29,41 L22,42"/>
      </g>
    </>
  ),
  tail: (
    <>
      <g className="ln">
      <path className="c3-tail" d="M53,71 Q66,72 66,61 Q66,53 60,51"/>
      <path className="bg" d="M32,44 Q23,58 25,71 Q25,74 29,74 H51 Q55,74 55,71 Q57,58 48,44"/>
      <path d="M37,64 V74 M43,64 V74"/>
      <path className="bg" d="M28,31 L28,17 L36,25 Z"/>
      <path className="bg c3-ear" d="M44,25 L52,17 L52,31 Z"/>
      <ellipse className="bg" cx="40" cy="36" rx="14" ry="12"/>
      <circle className="dot" cx="35" cy="35" r="1.5"/>
      <circle className="dot" cx="45" cy="35" r="1.5"/>
      <path className="dot" d="M38.8,38.6 h2.4 l-1.2,1.3 z"/>
      <path className="thin" d="M37.5,41 Q38.75,42.4 40,41 Q41.25,42.4 42.5,41"/>
      <path className="thin" d="M29,38.5 L22,37.5 M29,41 L22,42 M51,38.5 L58,37.5 M51,41 L58,42"/>
      </g>
    </>
  ),
  sleep: (
    <>
      <g className="ln c4-body">
      <path className="bg" d="M22,64 Q20,46 44,46 Q66,46 67,62 Q67,72 56,72 H30"/>
      <path d="M66.2,64 Q63,67.8 54,67.2 Q46.5,66.7 43,62.5"/>
      <path className="bg" d="M20,53 L18,42 L26,47 Z"/>
      <path className="bg" d="M34,47 L41,41 L40,53 Z"/>
      <ellipse className="bg" cx="30" cy="57" rx="12" ry="10"/>
      <path className="thin" d="M23.5,57 Q25.5,59 27.5,57 M32.5,57 Q34.5,59 36.5,57"/>
      <path className="dot" d="M28.8,60.6 h2.4 l-1.2,1.3 z"/>
      </g>
      <g className="ln thin">
      <path className="c4-z" d="M48,37 h3.5 l-3.5,4 h3.5"/>
      <path className="c4-z c4-z2" d="M54,29 h4.5 l-4.5,5 h4.5"/>
      <path className="c4-z c4-z3" d="M61,19 h5.5 l-5.5,6 h5.5"/>
      </g>
    </>
  ),
  hold: (
    <>
      <g className="ln">
      <path d="M54,71 Q65,72 65,62 Q65,55 60,53"/>
      <path className="bg" d="M32,44 Q23,58 25,71 Q25,74 29,74 H51 Q55,74 55,71 Q57,58 48,44"/>
      <path d="M37,64 V74 M43,64 V74"/>
      <g className="c5-head">
      <path className="bg" d="M28,31 L28,17 L36,25 Z"/>
      <path className="bg" d="M44,25 L52,17 L52,31 Z"/>
      <ellipse className="bg" cx="40" cy="36" rx="14" ry="12"/>
      <path d="M25.5,34 Q25,22 40,22 Q55,22 54.5,34"/>
      <rect className="bg" x="22" y="32" width="6" height="9" rx="2"/>
      <rect className="bg" x="52" y="32" width="6" height="9" rx="2"/>
      <path className="thin" d="M25,41 Q26,46 33,45.5"/>
      <circle className="dot" cx="34" cy="45.4" r="1.2"/>
      <path className="thin" d="M33.5,35 Q35,33.4 36.5,35 M43.5,35 Q45,33.4 46.5,35"/>
      <path className="dot" d="M38.8,38.6 h2.4 l-1.2,1.3 z"/>
      <path className="thin" d="M38,41 Q40,43 42,41"/>
      </g>
      </g>
      <g className="ln thin">
      <g className="c5-n"><path d="M62,22 V13 L66,12 V15"/><ellipse className="dot" cx="60.6" cy="22.2" rx="1.8" ry="1.4"/></g>
      <g className="c5-n c5-n2"><path d="M68,16 V7 L72,6 V9"/><ellipse className="dot" cx="66.6" cy="16.2" rx="1.8" ry="1.4"/></g>
      </g>
    </>
  )
};

function stateCat(call) {
  if (!call) return "wave";
  if (!isLive(call)) return "wave";
  const phase = call.agent?.phase;
  if (phase === "OnHold" || phase === "Voicemail") return "hold";
  return "phone";
}

export function ConversationCats({ call }) {
  const main = stateCat(call);
  const second = main === "hold" ? "sleep" : "tail";
  return (
    <div className="convo-cats" aria-hidden="true">
      <svg key={main} className="convo-cat convo-cat-main" viewBox="0 0 80 80">{CATS[main]}</svg>
      <svg className="convo-cat convo-cat-second" viewBox="0 0 80 80">{CATS[second]}</svg>
    </div>
  );
}
