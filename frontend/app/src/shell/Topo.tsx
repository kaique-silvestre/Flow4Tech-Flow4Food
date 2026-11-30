import { Button, Icon } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";
import { useLeituraDoCaixa } from "../features/caixa/dados";
import { useAgora } from "../features/comandas/agora";
import { useTema } from "../features/sessao/tema";

const horaLocal = new Intl.DateTimeFormat("pt-BR", { hour: "2-digit", minute: "2-digit" });
const diaLocal = new Intl.DateTimeFormat("pt-BR", { weekday: "long", day: "numeric", month: "short" });

/** "Segunda, 30 nov". */
export function dataDoTopo(agora: number): string {
  const partes = new Map(diaLocal.formatToParts(agora).map((p) => [p.type, p.value]));
  const semana = (partes.get("weekday") ?? "").replace("-feira", "");
  const mes = (partes.get("month") ?? "").replace(".", "");
  return `${semana.charAt(0).toLocaleUpperCase("pt-BR")}${semana.slice(1)}, ${partes.get("day")} ${mes}`;
}

export function Hoje() {
  return <b>{dataDoTopo(useAgora())}</b>;
}

/** The caller's cash register, read from the server like the rest of the header; absent while unknown (mounted only for callers with `caixa:ver`). */
export function CaixaDoCabecalho() {
  const leitura = useLeituraDoCaixa();
  const dado = leitura.data;
  if (dado === undefined) {
    return null;
  }

  const texto =
    dado.tipo === "turno"
      ? `Caixa aberto desde ${horaLocal.format(new Date(dado.resumo.turno.abertoEm))}`
      : "Sem caixa aberto";
  return (
    <>
      {" · "}
      <span className="app-turno">{texto}</span>
    </>
  );
}

export function BotaoDeTema() {
  const { tema, alternar } = useTema();
  return (
    <Button
      variant="secondary"
      iconOnly
      className="app-tema"
      onClick={alternar}
      aria-label={tema === "escuro" ? "Mudar para o tema claro" : "Mudar para o tema escuro"}
    >
      <Icon name={tema === "escuro" ? "sun" : "moon"} size={18} />
    </Button>
  );
}

/** Where the screen sits: its group, the screen it belongs to (a link) and itself. */
export function Migalhas({
  grupo,
  pai,
  titulo,
}: {
  grupo: string | undefined;
  pai: { titulo: string; to: string } | undefined;
  titulo: string;
}) {
  return (
    <nav className="app-migalhas" aria-label="Você está em">
      <ol>
        {grupo ? <li>{grupo}</li> : null}
        {pai ? (
          <li>
            <Link to={pai.to}>{pai.titulo}</Link>
          </li>
        ) : null}
        <li aria-current="page">{titulo}</li>
      </ol>
    </nav>
  );
}
