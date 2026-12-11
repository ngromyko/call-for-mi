import { useEffect, useState } from "react";
import { Icon } from "./Dialog.jsx";
import { useI18n } from "../i18n/I18nContext.jsx";

const STEPS = ["batch.scene1", "batch.scene2", "batch.scene3", "batch.scene4"];
// Where the found places light up on the radar, in % of its size, and when. The round badge in the middle
// takes up about 24% around the centre: pins stay outside it.
const PINS = [
  { x: 28, y: 32, delay: 0.6 },
  { x: 70, y: 26, delay: 1.8 },
  { x: 76, y: 64, delay: 3.1 },
  { x: 36, y: 72, delay: 4.4 },
  { x: 57, y: 85, delay: 5.6 },
  { x: 18, y: 54, delay: 6.9 }
];

// While the web is searched (often 20-40 s): a radar sweeps for places, pins light up, the step below changes,
// and three result cards shimmer where the list will appear.
export function SearchScene() {
  const { t } = useI18n();
  const [step, setStep] = useState(0);

  useEffect(() => {
    const timer = setInterval(() => setStep(current => Math.min(current + 1, STEPS.length - 1)), 6000);
    return () => clearInterval(timer);
  }, []);

  return (
    <div className="search-scene" role="status" aria-live="polite">
      <div className="search-radar" aria-hidden="true">
        <span className="radar-ring" />
        <span className="radar-ring" />
        <span className="radar-ring" />
        <span className="radar-sweep" />
        <span className="radar-core"><Icon>travel_explore</Icon></span>
        {PINS.map((pin, index) => (
          <span
            key={index}
            className="radar-pin"
            style={{ left: `${pin.x}%`, top: `${pin.y}%`, animationDelay: `${pin.delay}s` }}
          >
            <Icon>call</Icon>
          </span>
        ))}
      </div>
      <p key={step} className="search-step">{t(STEPS[step])}</p>
      <div className="search-skeleton" aria-hidden="true">
        {[0, 1, 2].map(index => (
          <div key={index} className="skeleton-card" style={{ animationDelay: `${index * 0.15}s` }}>
            <span className="skeleton-check" />
            <span className="skeleton-lines"><i /><i /><i /></span>
          </div>
        ))}
      </div>
    </div>
  );
}
