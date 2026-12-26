import { Outlet, useNavigate } from "@tanstack/react-router";
import { useEffect } from "react";
import { useSessao } from "../sessao/sessao";
import { EntryBrand } from "./EntryParts";
import { EntryPlan } from "./EntryPlan";

/** Sign-in, password change and unit choice: the brand panel beside the form (above it under 1000px), no tab bar (nothing else is reachable yet). */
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
      <header className="entry-panel">
        <EntryBrand />
        <EntryPlan />
        <p className="entry-pitch">Mesas, comandas e caixa no mesmo lugar.</p>
      </header>
      <main className="entry-main">
        <Outlet />
      </main>
    </div>
  );
}
