import { useState } from "react";
import { TonConnectUIProvider, useTonConnectUI, useTonWallet } from "@tonconnect/ui-react";
import { Icon } from "./Dialog.jsx";
import { formatTon } from "../utils/format.js";
import { commentPayload, toNano } from "../utils/tonComment.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// Wallets download the manifest themselves, so it has to be a public address even when the app runs locally.
const MANIFEST_URL = "https://callforme.xyz/tonconnect-manifest.json";

function PayButton({ walletAddress, amount, comment, onPaid, onError }) {
  const { t } = useI18n();
  const [tonConnectUI] = useTonConnectUI();
  const wallet = useTonWallet();
  const [busy, setBusy] = useState(false);

  const pay = async () => {
    if (!wallet) {
      await tonConnectUI.openModal();
      return;
    }

    setBusy(true);
    try {
      await tonConnectUI.sendTransaction({
        validUntil: Math.floor(Date.now() / 1000) + 600,
        messages: [{ address: walletAddress, amount: toNano(amount), payload: commentPayload(comment) }]
      });
      onPaid?.();
    } catch (error) {
      // Closing the wallet window or declining the transfer is not an error worth a message.
      if (!/reject|cancel|declin/i.test(String(error?.message || error))) {
        onError?.(error);
      }
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="wallet-connect-pay">
      <button type="button" className="primary-button" onClick={pay} disabled={busy}>
        <Icon>account_balance_wallet</Icon>
        <span>
          {wallet
            ? t("topup.payFromWallet", { amount: formatTon(amount), wallet: walletName(wallet) || t("topup.wallet") })
            : t("topup.connectWallet")}
        </span>
      </button>
      {wallet ? (
        <button type="button" className="link-button" onClick={() => tonConnectUI.disconnect()}>
          {t("topup.disconnectWallet")}
        </button>
      ) : (
        <small>{t("topup.connectWalletHint")}</small>
      )}
    </div>
  );
}

// The wallet's own title ("Wallet", "Tonkeeper"); the app id ("telegram-wallet") only as a fallback.
function walletName(wallet) {
  const name = wallet?.name || wallet?.device?.appName || "";
  return name ? name.charAt(0).toUpperCase() + name.slice(1) : "";
}

export default function TonConnectPay(props) {
  const { locale } = useI18n();
  return (
    <TonConnectUIProvider manifestUrl={MANIFEST_URL} language={locale === "ru" ? "ru" : "en"}>
      <PayButton {...props} />
    </TonConnectUIProvider>
  );
}
