import { AppView } from "./components/AppView.jsx";
import { ToastProvider } from "./components/Toast.jsx";
import { useCallForMeApp } from "./hooks/useCallForMeApp.js";
import { useSeoMetadata } from "./hooks/useSeoMetadata.js";

export function App() {
  useSeoMetadata();

  const app = useCallForMeApp();
  return (
    <ToastProvider message={app.toast} type={app.toastType}>
      <AppView app={app} />
    </ToastProvider>
  );
}
