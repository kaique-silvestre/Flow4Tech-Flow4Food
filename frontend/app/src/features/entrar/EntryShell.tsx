import { Outlet, useNavigate } from "@tanstack/react-router";
import { useEffect } from "react";
import { useSessao } from "../sessao/sessao";

/** Sign-in, password change and unit choice: one centered column, no tab bar (nothing else is reachable yet). */
export function EntryShell() {
  const sessao = useSessao();
  const navigate = useNavigate();
  useEffect(() => {
    if (sessao.status === "anonima" && window.location.pathname !== "/salao/entrar") {
      void navigate({ to: "/salao/entrar" });
    }
  }, [sessao.status, navigate]);
  return (
    <div className="entry-shell">
      <p className="entry-brand">Flow4Tech Salão</p>
      <main className="entry-main">
        <Outlet />
      </main>
    </div>
  );
}
