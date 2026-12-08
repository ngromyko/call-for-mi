import { useCallback, useEffect, useRef, useState } from "react";
import { apiClient } from "../api/client.js";
import { isDemoCall, isLive, speakerName } from "../utils/callState.js";
import { clearLivePartial, setLivePartial } from "../utils/livePartial.js";

export function useRealtimeCalls({
  activeCall,
  activeCallRef,
  auth,
  authRef,
  loadBalance,
  mergeCall,
  setActiveCall,
  onBalanceChanged,
  onReconnected
}) {
  // The server pushes every change (the user's calls, the balance, the open call's words), so nothing here polls.
  const handlersRef = useRef({ onBalanceChanged, onReconnected });
  handlersRef.current = { onBalanceChanged, onReconnected };
  const [elapsedSeconds, setElapsedSeconds] = useState(0);
  const hubRef = useRef(null);
  const subscribedCallIdRef = useRef(null);

  const resetRealtime = useCallback(() => {
    subscribedCallIdRef.current = null;
  }, []);

  const subscribeActiveCall = useCallback(async callId => {
    const hub = hubRef.current;
    if (!hub || !callId || isDemoCall(callId) || subscribedCallIdRef.current === callId) return;

    try {
      if (subscribedCallIdRef.current) {
        await hub.invoke("UnsubscribeCall", subscribedCallIdRef.current);
      }
      await hub.invoke("SubscribeCall", callId);
      subscribedCallIdRef.current = callId;
    } catch {
      subscribedCallIdRef.current = null;
    }
  }, []);

  // The server reads who the connection belongs to once, when it opens. So the hub is tied to one signed-in user:
  // signing out or into another account closes it and opens a fresh one, or the new account's calls (the trial
  // just started included) would get no updates and the server would refuse to stream their words.
  const hubUserId = auth.authenticated ? auth.user?.id || "signed-in" : null;
  useEffect(() => {
    if (!hubUserId || !window.signalR) return;

    const hub = new window.signalR.HubConnectionBuilder()
      .withUrl("/hubs/calls")
      // Never give up: 0, 2, 5, 10 s, then every 15 s (the default stops after four tries).
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: context => [0, 2000, 5000, 10000][context.previousRetryCount] ?? 15000
      })
      .build();

    hub.on("CallUpdated", call => {
      if (!authRef.current?.authenticated) return;
      mergeCall(call);
      if (!isLive(call)) {
        clearLivePartial();
        loadBalance().catch(() => {});
      }
    });

    hub.on("BalanceChanged", balance => {
      if (!authRef.current?.authenticated) return;
      handlersRef.current.onBalanceChanged?.(balance);
    });

    hub.on("RemotePartial", partial => {
      if (!authRef.current?.authenticated || partial?.callId !== activeCallRef.current?.id) return;
      setLivePartial(partial.callId, partial.text);
    });

    hub.on("TranscriptAdded", entry => {
      if (!authRef.current?.authenticated) return;
      if (speakerName(entry) === "Remote") clearLivePartial();
      const current = activeCallRef.current;
      if (!current?.id || current.transcript?.some(item => item.id === entry.id)) return;

      const updated = { ...current, transcript: [...(current.transcript || []), entry] };
      mergeCall(updated);
      setActiveCall(updated);
    });

    // While the connection was down, updates were missed: read the current state once.
    hub.onreconnected(async () => {
      subscribedCallIdRef.current = null;
      handlersRef.current.onReconnected?.();
      const current = activeCallRef.current;
      if (current?.id && !isDemoCall(current)) {
        subscribeActiveCall(current.id);
        apiClient.call(current.id).then(nextCall => {
          mergeCall(nextCall);
          setActiveCall(nextCall);
        }).catch(() => {});
      }
    });

    // The first connection (and one that closed for good, e.g. the server restarted for a release)
    // is retried here; once connected, the automatic reconnect above takes over.
    let retryTimer = null;
    let disposed = false;
    const connect = () => {
      retryTimer = null;
      if (disposed || !authRef.current?.authenticated || hub.state !== "Disconnected") return;
      hub.start()
        .then(() => {
          if (disposed) return;
          hubRef.current = hub;
          subscribedCallIdRef.current = null;
          handlersRef.current.onReconnected?.();
          if (activeCallRef.current?.id) subscribeActiveCall(activeCallRef.current.id);
        })
        .catch(() => {
          if (!disposed) retryTimer = setTimeout(connect, 10000);
        });
    };
    hub.onclose(() => {
      if (!retryTimer && !disposed) retryTimer = setTimeout(connect, 5000);
    });
    // Back to the app or back online. A phone freezes a backgrounded page: the socket can come back looking
    // connected while every update sent meanwhile is gone, so the open call is read again either way, and a
    // connection that no longer answers is restarted.
    const refreshActiveCall = () => {
      const current = activeCallRef.current;
      if (!current?.id || isDemoCall(current)) return;
      apiClient.call(current.id).then(nextCall => {
        mergeCall(nextCall);
        if (activeCallRef.current?.id === nextCall.id) setActiveCall(nextCall);
      }).catch(() => {});
    };
    const wake = () => {
      if (document.hidden || disposed) return;
      refreshActiveCall();
      handlersRef.current.onReconnected?.();
      if (hub.state === "Disconnected") {
        clearTimeout(retryTimer);
        connect();
        return;
      }
      if (hub.state !== "Connected") return;
      const callId = activeCallRef.current?.id;
      const probe = callId && !isDemoCall(callId) ? hub.invoke("SubscribeCall", callId) : hub.invoke("UnsubscribeCall", "00000000-0000-0000-0000-000000000000");
      const timeout = new Promise((_, reject) => setTimeout(() => reject(new Error("stale")), 4000));
      Promise.race([probe, timeout]).catch(() => {
        // No answer: the socket died while the app was away. Restart it; connect() resubscribes and reloads.
        subscribedCallIdRef.current = null;
        hub.stop().catch(() => {}).finally(() => {
          clearTimeout(retryTimer);
          connect();
        });
      });
    };
    document.addEventListener("visibilitychange", wake);
    window.addEventListener("online", wake);
    window.addEventListener("pageshow", wake);
    hubRef.current = hub;
    connect();

    return () => {
      disposed = true;
      clearTimeout(retryTimer);
      document.removeEventListener("visibilitychange", wake);
      window.removeEventListener("online", wake);
      window.removeEventListener("pageshow", wake);
      if (hubRef.current === hub) hubRef.current = null;
      subscribedCallIdRef.current = null;
      hub.stop().catch(() => {});
    };
  }, [activeCallRef, hubUserId, authRef, loadBalance, mergeCall, setActiveCall, subscribeActiveCall]);

  useEffect(() => {
    if (activeCall?.id) {
      subscribeActiveCall(activeCall.id);
    }
  }, [activeCall?.id, subscribeActiveCall]);

  // Whole seconds, checked four times a second: the value (and with it the app) changes exactly once per second,
  // on time. A fractional value set by a drifting 1 s timer and then rounded made the clock skip or repeat
  // a second, and re-rendered everything on every tick even when the shown time did not change.
  useEffect(() => {
    const interval = setInterval(() => {
      const current = activeCallRef.current;
      if (!isLive(current)) {
        setElapsedSeconds(current?.durationSeconds || 0);
        return;
      }
      setElapsedSeconds(Math.max(0, Math.floor((Date.now() - new Date(current.createdAt).getTime()) / 1000)));
    }, 250);

    return () => clearInterval(interval);
  }, [activeCallRef]);

  return {
    elapsedSeconds,
    resetRealtime,
    subscribeActiveCall
  };
}
