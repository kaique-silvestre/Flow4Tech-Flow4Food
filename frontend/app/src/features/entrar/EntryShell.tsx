import { Outlet, useNavigate } from "@tanstack/react-router";
import { useEffect } from "react";
import { useSessao } from "../sessao/sessao";
import { EntryBrand } from "./EntryParts";
import mesa from "./mesa.svg";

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
      <div className="entry-panel">
        <img className="entry-table" src={mesa} alt="" />
        <p className="entry-pitch">Do primeiro pedido ao fechamento do caixa.</p>
      </div>
      <main className="entry-main">
        <EntryBrand />
        <Outlet />
      </main>
    </div>
  );
}
