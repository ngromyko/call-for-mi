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

  useEffect(() => {
    if (!auth.authenticated || hubRef.current || !window.signalR) return;

    const hub = new window.signalR.HubConnectionBuilder()
      .withUrl("/hubs/calls")
      .withAutomaticReconnect()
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

    hub.start()
      .then(() => {
        hubRef.current = hub;
        if (activeCallRef.current?.id) subscribeActiveCall(activeCallRef.current.id);
      })
      .catch(() => {
        hubRef.current = null;
      });
  }, [activeCallRef, auth.authenticated, authRef, loadBalance, mergeCall, setActiveCall, subscribeActiveCall]);

  useEffect(() => {
    if (activeCall?.id) {
      subscribeActiveCall(activeCall.id);
    }
  }, [activeCall?.id, subscribeActiveCall]);

  useEffect(() => {
    const interval = setInterval(() => {
      const current = activeCallRef.current;
      if (!isLive(current)) {
        setElapsedSeconds(current?.durationSeconds || 0);
        return;
      }
      setElapsedSeconds(Math.max(0, (Date.now() - new Date(current.createdAt).getTime()) / 1000));
    }, 1000);

    return () => clearInterval(interval);
  }, [activeCallRef]);

  return {
    elapsedSeconds,
    resetRealtime,
    subscribeActiveCall
  };
}
