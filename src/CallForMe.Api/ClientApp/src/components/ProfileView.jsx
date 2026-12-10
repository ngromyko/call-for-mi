import { AccountPanel } from "./AccountPanel.jsx";
import { WalletPanel } from "./WalletPanel.jsx";

// The Account or Wallet screen. On phones it fills the sidebar; on desktop it opens in the main column,
// so the sidebar and the navigation stay where they are.
export function ProfileView({
  money,
  view,
  auth,
  balance,
  config,
  isAdmin,
  tonPayments,
  processingPayments,
  checkingPayments,
  onOpenAuth,
  onLogout,
  onOpenSettings,
  onOpenTopup,
  onRedeemPromo,
  onRefreshPayments,
  onCopyAddress,
  onCopyComment
}) {
  if (view === "account") {
    return (
      <AccountPanel
        money={money}
        auth={auth}
        balance={balance}
        config={config}
        isAdmin={isAdmin}
        onOpenAuth={onOpenAuth}
        onLogout={onLogout}
        onOpenSettings={onOpenSettings}
        onOpenTopup={onOpenTopup}
        onCopy={onCopyAddress}
      />
    );
  }

  if (view === "wallet") {
    return (
      <WalletPanel
        authenticated={!!auth?.authenticated}
        balance={balance}
        config={config}
        payments={tonPayments}
        processingPayments={processingPayments}
        checkingPayments={checkingPayments}
        onRedeem={onRedeemPromo}
        onOpenAuth={onOpenAuth}
        onRefreshTon={onRefreshPayments}
        onCopyAddress={onCopyAddress}
        onCopyComment={onCopyComment}
      />
    );
  }

  return null;
}
