import {
  Avatar,
  Button,
  Chip,
  type Column,
  DataTable,
  EmptyState,
  Pagination,
  SearchField,
  Select,
  StatCard,
  StatGrid,
  ToneBadge,
  Toolbar,
} from "@flow4tech/design-system";
import { useState } from "react";
import {
  type Filtro,
  filtrar,
  nomesDasUnidades,
  nomesDosPerfis,
  type Pessoa,
  SEM_FILTRO,
  ultimoAcesso,
} from "./logica";
import { Marcas, type PropsDasPessoas } from "./PessoasLista";

const POR_PAGINA = [10, 25, 50] as const;

const textoDeInativas = (n: number) => {
  if (n === 0) {
    return "Nenhuma inativa";
  }

  return n === 1 ? "1 inativa" : `${n} inativas`;
};

const SITUACOES = [
  ["todas", "Todas"],
  ["ativas", "Ativas"],
  ["inativas", "Inativas"],
] as const;

/** The people on the tablet and the computer (prototype #m=web&screen=usuarios): indicators, filters and one paginated table. A row opens the person. */
export function PessoasTabela({ pessoas, perfis, unidades, eu, onAbrir }: PropsDasPessoas) {
  const [filtro, setFiltro] = useState<Filtro>(SEM_FILTRO);
  const [pagina, setPagina] = useState(1);
  const [porPagina, setPorPagina] = useState<number>(POR_PAGINA[0]);
  const visiveis = filtrar(pessoas, filtro);
  // A change of profile may take a row out of the filtered list: the page never points past its end.
  const atual = Math.min(pagina, Math.max(1, Math.ceil(visiveis.length / porPagina)));
  const ativas = pessoas.filter((p) => p.ativa);
  const inativas = pessoas.length - ativas.length;

  /** A new question starts on the first page. */
  const perguntar = (mudanca: Partial<Filtro>) => {
    setFiltro({ ...filtro, ...mudanca });
    setPagina(1);
  };

  const colunas: Column<Pessoa>[] = [
    {
      key: "pessoa",
      header: "Pessoa",
      cell: (p) => (
        <span className="pessoa-quem">
          <Avatar name={p.nome} size="md" />
          <span>
            <span className="pessoa-marcas">
              {onAbrir ? (
                // The row opens by pointer and keyboard; the name stays in the tab order, a button that says what it does.
                <button
                  type="button"
                  className="pessoa-nome"
                  aria-label={`Abrir ${p.nome}`}
                  onClick={() => onAbrir(p.id)}
                >
                  <strong>{p.nome}</strong>
                </button>
              ) : (
                <strong>{p.nome}</strong>
              )}{" "}
              <Marcas pessoa={p} eu={eu} />
            </span>
            <small className="pessoa-meta">{p.usuario ? `${p.usuario} · usuário e senha` : "Conta com e-mail"}</small>
          </span>
        </span>
      ),
    },
    {
      key: "perfil",
      header: "Perfil",
      cell: (p) => {
        const dela = nomesDosPerfis(p, perfis);
        const lugares = nomesDasUnidades(p, unidades);
        return (
          <>
            {dela.length > 0 || p.dono ? (
              <b>{dela.length > 0 ? dela.join(", ") : "Dono"}</b>
            ) : (
              <ToneBadge tone="warning">Sem perfil</ToneBadge>
            )}
            <small className="pessoa-meta">{lugares.length > 0 ? lugares.join(", ") : "Sem unidade"}</small>
          </>
        );
      },
    },
    {
      key: "acesso",
      header: "Último acesso",
      cell: (p) => {
        const a = ultimoAcesso(p);
        return (
          <>
            <span className="pessoa-acesso">{a.quando}</span>
            {a.aparelho ? <small className="pessoa-meta">{a.aparelho}</small> : null}
          </>
        );
      },
    },
    {
      key: "situacao",
      header: "Situação",
      cell: (p) => <ToneBadge tone={p.ativa ? "success" : "neutral"}>{p.ativa ? "Ativa" : "Inativa"}</ToneBadge>,
    },
  ];
  if (onAbrir) {
    colunas.push({
      key: "abrir",
      header: <span className="f4-visually-hidden">Abrir</span>,
      align: "end",
      cell: () => (
        <span className="pessoa-meta pessoa-seta" aria-hidden="true">
          ›
        </span>
      ),
    });
  }

  return (
    <>
      <StatGrid label="Resumo">
        <StatCard label="Usuários ativos" value={ativas.length} note={textoDeInativas(inativas)} />
        <StatCard
          label="Contas operacionais"
          value={ativas.filter((p) => p.usuario !== null).length}
          note="Usuário e senha, sem e-mail"
        />
      </StatGrid>

      <Toolbar>
        <SearchField
          label="Buscar pessoa"
          placeholder="Buscar por nome ou usuário"
          value={filtro.busca}
          onChange={(e) => perguntar({ busca: e.target.value })}
        />
        <div className="pessoa-marcas" role="group" aria-label="Situação">
          {SITUACOES.map(([situacao, nome]) => (
            <Chip
              key={situacao}
              selected={filtro.situacao === situacao}
              count={filtrar(pessoas, { ...SEM_FILTRO, situacao }).length}
              onClick={() => perguntar({ situacao })}
            >
              {nome}
            </Chip>
          ))}
        </div>
        <Select
          label="Perfil"
          hideLabel
          value={filtro.perfilId}
          onChange={(e) => perguntar({ perfilId: e.target.value })}
        >
          <option value="">Todos os perfis</option>
          {perfis.map((p) => (
            <option key={p.id} value={p.id}>
              {p.nome}
            </option>
          ))}
        </Select>
        <Select
          label="Tipo de conta"
          hideLabel
          value={filtro.conta}
          onChange={(e) => perguntar({ conta: e.target.value as Filtro["conta"] })}
        >
          <option value="">Qualquer conta</option>
          <option value="email">Com e-mail</option>
          <option value="usuario">Usuário e senha</option>
        </Select>
      </Toolbar>

      {visiveis.length === 0 ? (
        <EmptyState
          title="Ninguém encontrado"
          action={
            <Button variant="secondary" onClick={() => perguntar(SEM_FILTRO)}>
              Limpar filtros
            </Button>
          }
        >
          Mude a busca ou os filtros.
        </EmptyState>
      ) : (
        <DataTable
          caption="Pessoas"
          tall
          columns={colunas}
          rows={visiveis.slice((atual - 1) * porPagina, atual * porPagina)}
          rowKey={(p) => p.id}
          rowState={(p) => (p.ativa ? undefined : "off")}
          onRowClick={onAbrir ? (p) => onAbrir(p.id) : undefined}
          footer={
            <Pagination
              page={atual}
              pageSize={porPagina}
              total={visiveis.length}
              onPageChange={setPagina}
              pageSizes={POR_PAGINA}
              onPageSizeChange={(n) => {
                setPorPagina(n);
                setPagina(1);
              }}
            />
          }
        />
      )}
    </>
  );
}
