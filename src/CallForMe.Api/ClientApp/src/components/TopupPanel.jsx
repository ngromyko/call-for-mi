import { lazy, Suspense, useEffect, useMemo, useRef, useState } from "react";
import { TonIcon, UsdtIcon } from "./CoinIcons.jsx";
import { CardTopup } from "./CardTopup.jsx";
import { Icon } from "./Dialog.jsx";
import { Segmented } from "./Segmented.jsx";
import { formatBalance, formatTon, formatUsdt, isTonUsdtNetwork, tonTransferLink, usdtTransferLink } from "../utils/format.js";
import { callPrice } from "../utils/callMetrics.js";
import { useI18n } from "../i18n/I18nContext.jsx";

// The wallet connector is heavy, so it is only loaded once payment details are opened.
const TonConnectPay = lazy(() => import("./TonConnectPay.jsx"));

export function TopupPanel({ config, onRefreshTon, onCopyAddress, onCopyComment }) {
  const { t } = useI18n();
  // Card and BLIK come first when they are switched on; until the person picks something else, that is the choice.
  const cardEnabled = !!config.stripePayments?.enabled;
  const [chosenCurrency, setCurrency] = useState(null);
  const currency = chosenCurrency ?? (cardEnabled ? "CARD" : "TON");
  const [amount, setAmount] = useState("0.1");
  // Starts on the same pack as the card form, so a choice is always visible.
  const [pack, setPack] = useState(10);
  const [showDetails, setShowDetails] = useState(false);
  const [notice, setNotice] = useState("");
  const detailsRef = useRef(null);

  // The details open below the form, often under the fold: bring them into view so Pay visibly does something.
  useEffect(() => {
    if (showDetails) {
      detailsRef.current?.scrollIntoView({ behavior: "smooth", block: "nearest" });
    }
  }, [showDetails, currency]);

  const payment = useMemo(() => {
    const ton = config.tonPayments || {};
    const usdt = config.usdtPayments || {};
    const current = currency === "USDT" ? usdt : ton;
    const min = Number(currency === "USDT" ? current.minUsdtAmount || 1 : current.minTonAmount || 0.1);
    const normalizedAmount = Math.max(Number(amount || min), min);
    const credits = normalizedAmount * Number(currency === "USDT" ? current.creditsPerUsdt || 0 : current.creditsPerTon || 0);
    return { current, min, amount: normalizedAmount, credits };
  }, [amount, config, currency]);

  const rate = Number(currency === "USDT" ? payment.current.creditsPerUsdt || 0 : payment.current.creditsPerTon || 0);
  const pricePerMinute = callPrice(config);
  const minutes = pricePerMinute > 0 ? Math.floor(payment.credits / pricePerMinute) : 0;

  // A chosen pack is an amount in credits; the coin amount follows the currency and its rate.
  useEffect(() => {
    if (pack && rate > 0) {
      setAmount(String(Math.max(payment.min, Math.ceil(pack / rate * 100) / 100)));
    }
  }, [pack, rate, payment.min]);

  const loadFailed = !!payment.current.loadFailed;
  const enabled = !!payment.current.enabled && !loadFailed;
  const amountValue = Number(amount || 0) < payment.min ? String(payment.min) : amount;
  const qrAmount = encodeURIComponent(String(payment.amount));
  const isUsdt = currency === "USDT";
  // The coin of the TON network is called Gram now; "TON" stays as the internal currency code.
  const currencyLabel = isUsdt ? "USDT" : "GRAM";
  const walletAddress = payment.current.walletAddress || "";
  const comment = payment.current.comment || "";
  const paymentLink = isUsdt
    ? usdtTransferLink(walletAddress, payment.amount, comment, payment.current.network, payment.current.jettonMasterAddress)
    : tonTransferLink(walletAddress, payment.amount, comment);
  const canOpenWallet = !isUsdt || isTonUsdtNetwork(payment.current.network);
  const text = isUsdt
    ? t("topup.usdtText", {
      amount: formatUsdt(payment.amount),
      network: payment.current.network || "TON",
      credits: formatBalance(payment.credits),
      address: payment.current.walletAddress || ""
    })
    : t("topup.tonText", {
      amount: formatTon(payment.amount),
      credits: formatBalance(payment.credits)
    });

  const methodPicker = (
    <div className="field">
      <span>{t(cardEnabled ? "topup.method" : "topup.currency")}</span>
      <Segmented
        label={t(cardEnabled ? "topup.method" : "topup.currency")}
        value={currency}
        options={[
          ...(cardEnabled ? [{ value: "CARD", label: t(config.stripePayments?.currency === "pln" ? "topup.cardBlik" : "topup.card") }] : []),
          { value: "TON", label: <><TonIcon />GRAM</> },
          { value: "USDT", label: <><UsdtIcon />USDT</> }
        ]}
        onChange={setCurrency}
      />
    </div>
  );

  if (currency === "CARD") {
    return (
      <section className="ton-topup-panel payment-card" aria-label={t("topup.payment")}>
        <CardTopup config={config} methodPicker={methodPicker} />
      </section>
    );
  }

  return (
    <section className="ton-topup-panel payment-card" aria-label={t("topup.payment")}>
      <form onSubmit={event => {
        event.preventDefault();
        setShowDetails(true);
      }}>
        <div className="pack-row" role="group" aria-label={t("topup.packs")}>
          {[5, 10, 20, 50].map(credits => (
            <button
              type="button"
              key={credits}
              className={`pack-chip ${pack === credits ? "selected" : ""}`}
              aria-pressed={pack === credits}
              disabled={!(rate > 0)}
              onClick={() => setPack(credits)}
            >
              <strong>{credits}</strong>
              <span>{t("topup.credits")}</span>
              {pricePerMinute > 0 ? <small>{t("topup.packMinutes", { minutes: Math.floor(credits / pricePerMinute) })}</small> : null}
            </button>
          ))}
        </div>
        <label>
          <span>{t("topup.amountCurrency", { currency: currencyLabel })}</span>
          <div className="amount-input-shell">
            <input
              type="number"
              min={payment.min}
              step="0.01"
              value={amountValue}
              inputMode="decimal"
              onChange={event => {
                setPack(null);
                setAmount(event.target.value);
              }}
            />
            <span>{currencyLabel} {t("topup.approxUsd", { amount: formatBalance(payment.credits) })}</span>
          </div>
        </label>
        {methodPicker}
        {minutes > 0 ? (
          <p className="pack-summary">
            {t("topup.youGet", { credits: formatBalance(payment.credits), minutes })}
          </p>
        ) : null}
        <button type="submit" className="primary-button">
          <Icon>payments</Icon>
          {t("topup.pay")}
        </button>
      </form>

      {showDetails && !enabled ? (
        <p className="topup-unavailable">
          {loadFailed ? t("topup.loadFailed") : t("topup.unavailable", { currency: currencyLabel })}
          {loadFailed ? <button type="button" className="link-button" onClick={onRefreshTon}>{t("topup.retry")}</button> : null}
        </p>
      ) : null}

      <div className="ton-payment-box" ref={detailsRef} hidden={!showDetails || !enabled}>
        <strong>{isUsdt ? t("topup.usdtDetails") : t("topup.tonDetails")}</strong>
        <span>{text}</span>

        {/* One action: TON Connect covers Telegram Wallet, Tonkeeper and the rest, and fills in the amount and the comment.
            USDT goes through a transfer link instead. */}
        {showDetails && enabled && !isUsdt ? (
          <Suspense fallback={null}>
            <TonConnectPay
              walletAddress={walletAddress}
              amount={payment.amount}
              comment={comment}
              onPaid={() => {
                setNotice(t("topup.walletPaid"));
                onRefreshTon?.();
              }}
              onError={() => setNotice(t("topup.walletFailed"))}
            />
          </Suspense>
        ) : null}
        {isUsdt && canOpenWallet ? (
          <a className="primary-button open-wallet-button" href={paymentLink} target="_blank" rel="noreferrer">
            <Icon>account_balance_wallet</Icon>
            <span>{t("topup.openUsdtWallet")}</span>
          </a>
        ) : null}
        {notice ? <p className="topup-notice">{notice}</p> : null}

        {/* A manual transfer needs the address and the comment: the comment is how the server knows whose payment it is. */}
        <details className="manual-transfer" open={isUsdt && !canOpenWallet}>
          <summary>
            <Icon>qr_code_2</Icon>
            <span>{t("topup.manualTransfer")}</span>
            <Icon className="manual-chevron">expand_more</Icon>
          </summary>
          <div className="payment-details-layout">
            <div className="ton-qr-box">
              <img
                src={isUsdt ? `/api/usdt/qr?amount=${qrAmount}` : `/api/ton/qr?amount=${qrAmount}`}
                alt={isUsdt ? t("topup.qrUsdt") : t("topup.qrTon")}
                loading="lazy"
              />
            </div>
            <div className="payment-details-values">
              <div className="payment-value-card">
                <span>{t("topup.walletAddress")}</span>
                <button
                  type="button"
                  className="copy-value-button"
                  onClick={() => onCopyAddress(walletAddress)}
                  aria-label={t("topup.copyAddress")}
                  title={t("topup.copyAddress")}
                >
                  <code>{walletAddress}</code>
                  <Icon>content_copy</Icon>
                </button>
              </div>
              <div className="payment-value-card">
                <span>{t("topup.comment")}</span>
                <button
                  type="button"
                  className="copy-value-button"
                  onClick={() => onCopyComment(comment)}
                  aria-label={t("topup.copyComment")}
                  title={t("topup.copyComment")}
                >
                  <code>{comment}</code>
                  <Icon>content_copy</Icon>
                </button>
              </div>
              <p className="manual-transfer-note">{t("topup.commentRequired")}</p>
            </div>
          </div>
        </details>

        <button type="button" className="link-button refresh-payment-button" onClick={onRefreshTon}>
          <Icon>refresh</Icon>
          <span>{t("topup.refreshNow")}</span>
        </button>
      </div>
    </section>
  );
}
