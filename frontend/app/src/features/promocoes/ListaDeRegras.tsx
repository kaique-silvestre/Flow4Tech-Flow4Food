import { Button, type Column, DataTable, type Tone, ToneBadge } from "@flow4tech/design-system";
import type { ReactNode } from "react";
import {
  nomesEntreAspas,
  type ProdutoDoCardapio,
  type Regra,
  type Situacao,
  situacao,
  textoDaOferta,
  textoDeQuando,
  textoDosProdutos,
} from "./logica";

const SELOS: Record<Situacao, { texto: string; tom: Tone }> = {
  agora: { texto: "Ativa agora", tom: "success" },
  agendada: { texto: "Agendada", tom: "warning" },
  fora: { texto: "Fora da janela", tom: "warning" },
  desativada: { texto: "Desativada", tom: "neutral" },
  encerrada: { texto: "Encerrada", tom: "neutral" },
};

/** What every line needs to word a rule and to act on it. */
export interface Linhas {
  agora: Date;
  produtos: readonly ProdutoDoCardapio[] | undefined;
  unidade: string | undefined;
  /** The rules each rule disputes a product with, by id. */
  disputas: ReadonlyMap<string, readonly Regra[]>;
  gerencia: boolean;
  /** The rule whose switch is waiting for the server, if any. */
  emCurso: string | null;
  erros: Readonly<Record<string, string>>;
  onEditar: (regra: Regra) => void;
  onAtivar: (regra: Regra) => void;
}

const tipoDe = (r: Regra) => (r.tipo === "combo" ? "Combo" : "Promoção");
const parada = (r: Regra, agora: Date) => SELOS[situacao(r, agora)].tom === "neutral";
const onde = (r: Regra, unidade: string | undefined) =>
  r.todasAsUnidades ? "Todas as unidades" : `Só em ${unidade ?? "esta unidade"}`;

function Nome({ regra, produtos, erros }: { regra: Regra } & Pick<Linhas, "produtos" | "erros">) {
  const erro = erros[regra.id];
  return (
    <>
      <strong>{regra.nome}</strong>
      <small>{textoDosProdutos(regra, produtos)}</small>
      {erro ? (
        <p role="alert" className="f4-field-error">
          {erro}
        </p>
      ) : null}
    </>
  );
}

function Oferta({ regra, produtos }: { regra: Regra } & Pick<Linhas, "produtos">) {
  const { valor, nota } = textoDaOferta(regra, produtos);
  return (
    <>
      <strong className="f4-num">{valor}</strong>
      <small className="f4-num">{nota}</small>
    </>
  );
}

function SituacaoDaRegra({ regra, agora, disputas }: { regra: Regra } & Pick<Linhas, "agora" | "disputas">) {
  const selo = SELOS[situacao(regra, agora)];
  const disputa = disputas.get(regra.id) ?? [];
  return (
    <>
      <ToneBadge tone={selo.tom}>{selo.texto}</ToneBadge>
      {disputa.length > 0 ? (
        <small className="promo-conflito">
          <ToneBadge tone="alert">Conflito</ToneBadge>
          <span>{` com ${nomesEntreAspas(disputa)} no mesmo produto e momento.`}</span>
        </small>
      ) : null}
    </>
  );
}

function Acoes({ regra, emCurso, onEditar, onAtivar }: { regra: Regra } & Linhas) {
  const verbo = regra.ativo ? "Desativar" : "Ativar";
  return (
    <div className="promo-acoes">
      <Button variant="secondary" size="sm" aria-label={`Editar ${regra.nome}`} onClick={() => onEditar(regra)}>
        Editar
      </Button>
      <Button
        variant="ghost"
        size="sm"
        aria-label={`${verbo} ${regra.nome}`}
        loading={emCurso === regra.id}
        disabled={emCurso !== null}
        onClick={() => onAtivar(regra)}
      >
        {verbo}
      </Button>
    </div>
  );
}

/** One card per rule: the phone, and any box too narrow for the table. */
export function CartoesDeRegras({ regras, ...linhas }: { regras: readonly Regra[] } & Linhas) {
  return (
    <ul className="promo-cartoes" aria-label="Promoções e combos">
      {regras.map((regra) => (
        <li key={regra.id} data-parado={parada(regra, linhas.agora) || undefined}>
          <div className="promo-topo">
            <div>
              <Nome regra={regra} {...linhas} />
            </div>
            <div>
              <Oferta regra={regra} produtos={linhas.produtos} />
            </div>
          </div>
          <span className="f4-num">{`${tipoDe(regra)} · ${textoDeQuando(regra)}`}</span>
          <small>{onde(regra, linhas.unidade)}</small>
          <div>
            <SituacaoDaRegra regra={regra} {...linhas} />
          </div>
          {linhas.gerencia ? <Acoes regra={regra} {...linhas} /> : null}
        </li>
      ))}
    </ul>
  );
}

/** The rules in the prototype's table: name and products, type, offer, when and where, situation and the two actions. */
export function TabelaDeRegras({ regras, vazio, ...linhas }: { regras: readonly Regra[]; vazio: ReactNode } & Linhas) {
  const colunas: Column<Regra>[] = [
    { key: "nome", header: "Nome", className: "promo-nome", cell: (r) => <Nome regra={r} {...linhas} /> },
    { key: "tipo", header: "Tipo", cell: tipoDe },
    {
      key: "oferta",
      header: "Oferta",
      className: "promo-valor",
      cell: (r) => <Oferta regra={r} produtos={linhas.produtos} />,
    },
    {
      key: "quando",
      header: "Quando e onde",
      className: "promo-quando",
      cell: (r) => (
        <>
          <span className="f4-num">{textoDeQuando(r)}</span>
          <small>{onde(r, linhas.unidade)}</small>
        </>
      ),
    },
    { key: "situacao", header: "Situação", cell: (r) => <SituacaoDaRegra regra={r} {...linhas} /> },
    ...(linhas.gerencia
      ? [
          {
            key: "acoes",
            header: <span className="f4-visually-hidden">Ações</span>,
            cell: (r: Regra) => <Acoes regra={r} {...linhas} />,
          },
        ]
      : []),
  ];
  return (
    <DataTable
      caption="Promoções e combos"
      columns={colunas}
      rows={regras}
      rowKey={(r) => r.id}
      rowState={(r) => (parada(r, linhas.agora) ? "off" : undefined)}
      tall
      empty={vazio}
    />
  );
}
