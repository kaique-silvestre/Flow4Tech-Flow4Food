import { useEffect, useRef } from "react";

export interface ToastProps {
  /** What happened ("Pagamento recebido"). */
  message: string;
  /** The time on screen is over: the owner removes the toast. */
  onExpire: () => void;
  durationMs?: number;
}

/** A confirmation with nothing to do about it. With an undo, use `UndoToast`. */
export function Toast({ message, onExpire, durationMs = 2600 }: ToastProps) {
  const expirou = useRef(onExpire);
  expirou.current = onExpire;

  // A new message restarts the time.
  // biome-ignore lint/correctness/useExhaustiveDependencies: `message` is not read by the effect, it restarts it.
  useEffect(() => {
    const timer = window.setTimeout(() => expirou.current(), durationMs);
    return () => window.clearTimeout(timer);
  }, [message, durationMs]);

  return (
    <div className="f4-toast f4-toast-simple" role="status" aria-live="polite">
      {message}
    </div>
  );
}
