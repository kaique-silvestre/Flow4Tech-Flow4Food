import {
  Button,
  Chip,
  type Column,
  DataTable,
  EmptyState,
  Icon,
  Notice,
  Pagination,
  SearchField,
  Skeleton,
  ToneBadge,
} from "@flow4tech/design-system";
import { useNavigate } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import { useAdministrador } from "../../administrador";
import { ErroDeApi, type FiltroDaLista, type Resumo } from "./api";
import { useLista } from "./consultas";
import { NovaOrganizacao } from "./NovaOrganizacao";
import { haQuanto, SITUACOES } from "./texto";

const CHIPS: readonly { chave: FiltroDaLista["situacao"]; nome: string }[] = [
  { chave: "todas", nome: "Todas" },
  { chave: "ativa", nome: "Ativas" },
  { chave: "em_teste", nome: "Em teste" },
  { chave: "em-atraso", nome: "Em atraso" },
  { chave: "suspensa", nome: "Suspensas" },
  { chave: "bloqueada", nome: "Bloqueadas" },
  { chave: "encerrada", nome: "Encerradas" },
];

/** The search waits for the person to stop typing: one request per pause, not per key. */
function useAdiado(valor: string, ms = 250): string {
  const [adiado, setAdiado] = useState(valor);
  useEffect(() => {
    const espera = setTimeout(() => setAdiado(valor), ms);
    return () => clearTimeout(espera);
  }, [valor, ms]);
  return adiado;
}

const colunas: readonly Column<Resumo>[] = [
  {
    key: "nome",
    header: "Organização",
    cell: (o) => (
      <span className="ct-duas-linhas">
        <b>{o.nome}</b>
        <small>{[o.donoNome, o.documento].filter(Boolean).join(" · ") || "—"}</small>
      </span>
    ),
  },
  {
    key: "situacao",
    header: "Situação",
    cell: (o) => (
      <span className="ct-duas-linhas">
        <ToneBadge tone={SITUACOES[o.situacao].tom}>{SITUACOES[o.situacao].nome}</ToneBadge>
        {o.suspensaoMotivo !== null && o.situacao === "suspensa" ? <small>{o.suspensaoMotivo}</small> : null}
      </span>
    ),
  },
  {
    key: "unidades",
    header: "Unidades",
    align: "end",
    cell: (o) => (o.limiteDeUnidades === null ? `${o.unidades} (sem limite)` : `${o.unidades}/${o.limiteDeUnidades}`),
  },
  { key: "usuarios", header: "Usuários ativos", align: "end", cell: (o) => o.usuarios },
  {
    key: "ultimo",
    header: "Último acesso",
    cell: (o) =>
      o.situacao === "encerrada" ? "—" : <span title={o.ultimoAcesso ?? undefined}>{haQuanto(o.ultimoAcesso)}</span>,
  },
];

export function OrganizacoesPage() {
  const navigate = useNavigate();
  const administrador = useAdministrador();
  const [busca, setBusca] = useState("");
  const [situacao, setSituacao] = useState<FiltroDaLista["situacao"]>("todas");
  const [escolhida, setEscolhida] = useState({ chave: "", pagina: 1 });
  const [criando, setCriando] = useState(false);
  const buscaAdiada = useAdiado(busca);
  // A new search or status goes back to page 1: the chosen page only counts for the filter it was chosen under.
  const chave = `${buscaAdiada}|${situacao}`;
  const pagina = escolhida.chave === chave ? escolhida.pagina : 1;
  const lista = useLista({ busca: buscaAdiada, situacao, pagina });
  const podeCriar = administrador.data?.permissoes.includes("organizacao:criar") ?? false;

  const dados = lista.data;
  const limpar = () => {
    setBusca("");
    setSituacao("todas");
  };

  return (
    <>
      <div className="ct-cabeca-acoes">
        <p className="ct-sub">Cada organização é um cliente. Abra uma para ver unidades, usuários e histórico.</p>
        {podeCriar ? (
          <Button onClick={() => setCriando(true)}>
            <Icon name="plus" size={16} /> Nova organização
          </Button>
        ) : null}
      </div>
      <div className="ct-barra-lista">
        <SearchField
          label="Buscar organização"
          placeholder="Nome, documento ou dono"
          value={busca}
          onChange={(e) => setBusca(e.target.value)}
        />
        <div className="ct-chips" role="group" aria-label="Situação">
          {CHIPS.map((c) => (
            <Chip
              key={c.chave}
              selected={situacao === c.chave}
              {...(dados ? { count: dados.contagens[c.chave] ?? 0 } : {})}
              onClick={() => setSituacao(c.chave)}
            >
              {c.nome}
            </Chip>
          ))}
        </div>
      </div>
      {lista.isError ? (
        <Notice
          tone="error"
          title={
            lista.error instanceof ErroDeApi && lista.error.status === 503
              ? "Sem credencial de operação"
              : "Não foi possível carregar as organizações"
          }
          action={
            <Button size="sm" onClick={() => void lista.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          {lista.error instanceof ErroDeApi && lista.error.status === 503
            ? "Este servidor não tem a credencial que a Control Tower usa para agir nas organizações."
            : "Verifique a conexão e tente de novo."}
        </Notice>
      ) : dados === undefined ? (
        <Skeleton rows={5} label="Carregando as organizações" />
      ) : (
        <DataTable
          caption="Organizações"
          columns={colunas}
          rows={dados.itens}
          rowKey={(o) => o.id}
          tall
          onRowClick={(o) => void navigate({ to: "/organizacoes/$id", params: { id: o.id } })}
          empty={
            <EmptyState
              plain
              title="Nenhuma organização encontrada"
              action={
                <Button variant="secondary" size="sm" onClick={limpar}>
                  Limpar filtros
                </Button>
              }
            >
              Mude a busca ou os filtros.
            </EmptyState>
          }
          footer={
            <Pagination
              page={dados.pagina}
              pageSize={dados.tamanho}
              total={dados.total}
              onPageChange={(p) => setEscolhida({ chave, pagina: p })}
              label="Páginas das organizações"
            />
          }
        />
      )}
      <NovaOrganizacao
        aberta={criando}
        aoFechar={() => setCriando(false)}
        aoAbrirFicha={(id) => {
          setCriando(false);
          void navigate({ to: "/organizacoes/$id", params: { id } });
        }}
      />
    </>
  );
}
