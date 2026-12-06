import { useCallback, useEffect, useState } from "react";
import { canInstall, disablePush, enablePush, install, isInstalled, isIos, onDeviceChange, pushState } from "../utils/device.js";

export function useDevice(authenticated) {
  const [installable, setInstallable] = useState(canInstall);
  const [push, setPush] = useState("off");
  const [busy, setBusy] = useState(false);

  useEffect(() => onDeviceChange(() => setInstallable(canInstall())), []);

  useEffect(() => {
    let alive = true;
    pushState().then(state => alive && setPush(state)).catch(() => {});
    return () => { alive = false; };
  }, [authenticated]);

  const togglePush = useCallback(async () => {
    setBusy(true);
    try {
      if (push === "on") {
        await disablePush();
        setPush("off");
        return "off";
      }

      const next = await enablePush();
      setPush(next);
      return next;
    } catch {
      return "failed";
    } finally {
      setBusy(false);
    }
  }, [push]);

  return {
    busy,
    install,
    installable,
    // An iPhone installs from the Share menu only, and gets notifications only once installed.
    iosHint: isIos() && !isInstalled(),
    // Chrome on Android offers its own install button only after some use; until then the menu has it.
    menuHint: !isIos() && !isInstalled() && /Android/i.test(navigator.userAgent || ""),
    push,
    togglePush
  };
}
