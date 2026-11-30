import { useNavigate } from "@tanstack/react-router";
import { sair } from "../sessao/sessao";

/** Signing out from the app proper. Ending the session forgets what was waiting (the session hooks count it and tell the sign-in screen): the next person on the device never sends it. */
export function useSair() {
  const navigate = useNavigate();
  return () => void sair().then(() => navigate({ to: "/salao/entrar" }));
}
