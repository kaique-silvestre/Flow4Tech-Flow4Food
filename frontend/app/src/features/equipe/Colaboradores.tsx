import {
  Button,
  Chip,
  type Column,
  DataTable,
  EmptyState,
  SearchField,
  StatCard,
  StatGrid,
  ToneBadge,
  Toolbar,
} from "@flow4tech/design-system";
import { useState } from "react";
import { busca, type Colaborador, nomeDaFuncao, textoDoPercentual } from "./logica";

type Situacao = "ativos" | "inativos" | "todos";

const SITUACOES: readonly (readonly [Situacao, string])[] = [
  ["ativos", "Ativos"],
  ["inativos", "Inativos"],
  ["todos", "Todos"],
];

interface Props {
  colaboradores: readonly Colaborador[];
  unidades: ReadonlyMap<string, string>;
  /** The rule's percentage, when the caller may read it. */
  regraPadrao: number | undefined;
  celular: boolean;
  gerencia: boolean;
  onAbrir: (c: Colaborador) => void;
  onNovo: () => void;
}

const acesso = (c: Colaborador) => (c.usuarioId ? "Com acesso ao sistema" : "Sem acesso ao sistema");
const ondeAtua = (c: Colaborador, unidades: ReadonlyMap<string, string>) =>
  c.unidadeIds.map((id) => unidades.get(id) ?? "Outra unidade").join(", ");

function comissao(c: Colaborador, regraPadrao: number | undefined): string {
  if (c.funcao !== "garcom") {
    return "Não comissiona";
  }

  if (c.excecao !== null) {
    return `${textoDoPercentual(c.excecao)} próprio`;
  }

  return regraPadrao === undefined ? "Regra padrão" : `Regra padrão (${textoDoPercentual(regraPadrao)})`;
}

/** The people of the unit (prototype `eqColabHtml`): indicators, search, situation chips and one table; cards on the phone. A row opens the person. */
export function Colaboradores({ colaboradores, unidades, regraPadrao, celular, gerencia, onAbrir, onNovo }: Props) {
  const [texto, setTexto] = useState("");
  const [situacao, setSituacao] = useState<Situacao>("ativos");
  const ativos = colaboradores.filter((c) => c.ativo);
  const daSituacao = (c: Colaborador) => situacao === "todos" || c.ativo === (situacao === "ativos");
  const visiveis = busca(colaboradores.filter(daSituacao), texto).sort(
    (a, b) => Number(b.ativo) - Number(a.ativo) || a.nome.localeCompare(b.nome, "pt-BR"),
  );

  if (colaboradores.length === 0) {
    return (
      <EmptyState
        title="Nenhum colaborador ainda."
        action={gerencia ? <Button onClick={onNovo}>Novo colaborador</Button> : undefined}
      >
        Quem trabalha na casa, com ou sem acesso ao sistema, aparece aqui.
      </EmptyState>
    );
  }

  const semResultado = (
    <div className="eq-lista">
      <p>Nenhum colaborador encontrado. Mude a busca ou a situação.</p>
    </div>
  );
  const colunas: Column<Colaborador>[] = [
    {
      key: "nome",
      header: "Colaborador",
      cell: (c) => (
        <>
          <strong>{c.nome}</strong>
          {c.ativo ? null : <small>Inativo</small>}
        </>
      ),
    },
    { key: "funcao", header: "Função", cell: (c) => nomeDaFuncao(c.funcao) },
    { key: "unidade", header: "Unidade", cell: (c) => ondeAtua(c, unidades) },
    { key: "acesso", header: "Acesso", cell: acesso },
    { key: "comissao", header: "Comissão", cell: (c) => comissao(c, regraPadrao) },
    {
      key: "abrir",
      header: <span className="f4-visually-hidden">Ações</span>,
      align: "end",
      cell: (c) => (
        <Button
          variant="secondary"
          size="sm"
          aria-label={`${gerencia ? "Editar" : "Ver"} ${c.nome}`}
          onClick={() => onAbrir(c)}
        >
          {gerencia ? "Editar" : "Ver"}
        </Button>
      ),
    },
  ];

  return (
    <>
      {celular ? null : (
        <StatGrid label="Resumo">
          <StatCard
            label="Colaboradores ativos"
            value={ativos.length}
            note={`${ativos.filter((c) => c.funcao === "garcom").length} garçons`}
          />
          <StatCard
            label="Sem acesso ao sistema"
            value={ativos.filter((c) => !c.usuarioId).length}
            note="cadastrados só para comissão e escala"
          />
          <StatCard
            label="Inativos"
            value={colaboradores.length - ativos.length}
            note="mantêm o histórico das comandas"
          />
        </StatGrid>
      )}
      <Toolbar
        end={
          <div className="eq-chips" role="group" aria-label="Situação">
            {SITUACOES.map(([valor, nome]) => (
              <Chip key={valor} selected={situacao === valor} onClick={() => setSituacao(valor)}>
                {nome}
              </Chip>
            ))}
          </div>
        }
      >
        <SearchField
          label="Buscar colaborador"
          placeholder="Buscar por nome ou função"
          value={texto}
          onChange={(e) => setTexto(e.target.value)}
        />
      </Toolbar>
      {celular ? (
        visiveis.length === 0 ? (
          semResultado
        ) : (
          <ul className="eq-cartoes" aria-label="Colaboradores">
            {visiveis.map((c) => (
              <li key={c.id}>
                <strong>{c.nome}</strong>
                <span>{`${nomeDaFuncao(c.funcao)} · ${ondeAtua(c, unidades)}`}</span>
                <small>{acesso(c)}</small>
                <small>{comissao(c, regraPadrao)}</small>
                <div className="eq-marcas">
                  {c.ativo ? null : <ToneBadge tone="neutral">Inativo</ToneBadge>}
                  <Button
                    variant="secondary"
                    size="sm"
                    aria-label={`${gerencia ? "Editar" : "Ver"} ${c.nome}`}
                    onClick={() => onAbrir(c)}
                  >
                    {gerencia ? "Editar" : "Ver"}
                  </Button>
                </div>
              </li>
            ))}
          </ul>
        )
      ) : (
        <DataTable
          caption="Colaboradores"
          columns={colunas}
          rows={visiveis}
          rowKey={(c) => c.id}
          rowState={(c) => (c.ativo ? undefined : "off")}
          onRowClick={onAbrir}
          tall
          empty={semResultado}
        />
      )}
    </>
  );
}
