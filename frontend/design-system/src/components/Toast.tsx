import { useEffect, useRef } from "react";

export interface ToastProps {
  /** What happened ("Pagamento recebido"). */
  message: string;
  /** The time on screen is over: the owner removes the toast. */
  onExpire: () => void;
  durationMs?: number;
}

/** The time one message stays on screen. Keyed by the message, so a new one mounts a new clock while the live region around it stays. */
function Prazo({ durationMs, onExpire }: { durationMs: number; onExpire: () => void }) {
  const expirou = useRef(onExpire);
  expirou.current = onExpire;

  useEffect(() => {
    const timer = window.setTimeout(() => expirou.current(), durationMs);
    return () => window.clearTimeout(timer);
  }, [durationMs]);

  return null;
}

/** A confirmation with nothing to do about it. With an undo, use `UndoToast`. */
export function Toast({ message, onExpire, durationMs = 2600 }: ToastProps) {
  return (
    <div className="f4-toast f4-toast-simple" role="status" aria-live="polite">
      {message}
      <Prazo key={message} durationMs={durationMs} onExpire={onExpire} />
    </div>
  );
}
