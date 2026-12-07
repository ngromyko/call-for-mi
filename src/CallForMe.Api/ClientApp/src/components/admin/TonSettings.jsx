import { useEffect, useState } from "react";
import { Icon } from "../Dialog.jsx";
import { useI18n } from "../../i18n/I18nContext.jsx";


export function TonSettings({ config, onSave }) {
  const { t } = useI18n();
  const ton = config.tonPayments || {};
  const [walletAddress, setWalletAddress] = useState(ton.walletAddress || "");
  const [creditsPerTon, setCreditsPerTon] = useState(ton.creditsPerTon || 1000);
  const [minTonAmount, setMinTonAmount] = useState(ton.minTonAmount || 0.1);

  useEffect(() => {
    setWalletAddress(ton.walletAddress || "");
    setCreditsPerTon(ton.creditsPerTon || 1000);
    setMinTonAmount(ton.minTonAmount || 0.1);
  }, [ton.walletAddress, ton.creditsPerTon, ton.minTonAmount]);

  return (
    <div className="settings-section">
      <h3>Gram (TON)</h3>
      <div className="settings-form ton-settings-form">
        <label>
          <span>{t("admin.tonWallet")}</span>
          <input type="text" placeholder="UQ..." autoComplete="off" value={walletAddress} onChange={event => setWalletAddress(event.target.value)} />
        </label>
        <label>
          <span>{t("admin.creditsPerTon")}</span>
          <input type="number" min="1" step="1" value={creditsPerTon} onChange={event => setCreditsPerTon(event.target.value)} />
        </label>
        <label>
          <span>{t("admin.minTon")}</span>
          <input type="number" min="0.01" step="0.01" value={minTonAmount} onChange={event => setMinTonAmount(event.target.value)} />
        </label>
        <button type="button" className="primary-button" onClick={() => onSave({ walletAddress, creditsPerTon: Number(creditsPerTon), minTonAmount: Number(minTonAmount) })}>
          <Icon>account_balance_wallet</Icon>
          {t("admin.saveTon")}
        </button>
      </div>
      <p className="settings-help-text">{t("admin.tonWalletHelp")}</p>
    </div>
  );
}
