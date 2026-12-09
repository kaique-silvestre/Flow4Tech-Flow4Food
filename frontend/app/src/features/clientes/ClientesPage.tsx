import {
  Button,
  Chip,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  Notice,
  Pagination,
  SearchField,
  Skeleton,
  StatCard,
  StatGrid,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  ToneBadge,
  Toolbar,
  useFaixa,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import "./clientes.css";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { ClienteSheet } from "./ClienteSheet";
import { AvatarDoCliente, Seta } from "./comum";
import { type Cliente, LIMITE_DA_BUSCA, Recusado, useClientes } from "./consultas";
import { useContasDeFiado } from "./consultasDoCredito";
import { totaisDoFiado } from "./credito";
import { FiadoTab } from "./FiadoTab";
import { formatarContato, SEM_PERMISSAO, situacaoDoCliente } from "./logica";
import { NovoClienteSheet } from "./NovoClienteSheet";

const SOBRE_O_CADASTRO =
  "Cadastro da organização, compartilhado entre as unidades. Ninguém precisa estar cadastrado para comprar";
/** The phone keeps the shorter line: the header is the first thing the list competes with. */
const QUANDO_CADASTRAR = "; o cadastro entra quando há motivo (fiado, nota com CPF, reserva)";
const SOBRE_O_FIADO = "Quem tem limite de fiado ou deve aparece aqui. Quem deve continua na lista até pagar.";
const POR_PAGINA = [10, 25, 50] as const;

/** What each customer owes, by id; empty for who may not see the store credit. */
type Dividas = ReadonlyMap<string, number>;

/** One request per pause in the typing, not one per letter. */
function useDepoisDaPausa(valor: string): string {
  const [atrasado, setAtrasado] = useState(valor);
  useEffect(() => {
    const espera = setTimeout(() => setAtrasado(valor), 300);
    return () => clearTimeout(espera);
  }, [valor]);
  return atrasado;
}

/** Only what is out of the ordinary is marked: a record that no longer changes and an open debt. */
function Selos({ cliente, divida = 0 }: { cliente: Cliente; divida?: number | undefined }) {
  const { tom, texto, vigente } = situacaoDoCliente(cliente);
  return (
    <>
      {vigente ? null : <ToneBadge tone={tom}>{texto}</ToneBadge>}
      {divida > 0 ? <ToneBadge tone="warning">Fiado {formatBRL(divida)}</ToneBadge> : null}
    </>
  );
}

const colunas = (dividas: Dividas): Column<Cliente>[] => [
  {
    key: "cliente",
    header: "Cliente",
    cell: (c) => (
      <span className="cli-quem">
        <AvatarDoCliente nome={c.nome} />
        {/* The row opens by pointer and keyboard; the name stays in the tab order, a link that says where it goes. */}
        <Link to="/gestao/clientes" search={{ cliente: c.id }} className="cli-nome">
          {c.nome}
        </Link>
      </span>
    ),
  },
  {
    key: "contato",
    header: "Contato",
    cell: (c) => (
      <>
        <span className="cli-fone f4-num">{formatarContato("telefone", c.telefone) ?? "Sem telefone"}</span>
        {c.email ? <small className="cli-sub">{c.email}</small> : null}
      </>
    ),
  },
  { key: "situacao", header: "Situação", cell: (c) => <Selos cliente={c} divida={dividas.get(c.id)} /> },
  { key: "abrir", header: <span className="f4-visually-hidden">Abrir</span>, align: "end", cell: () => <Seta /> },
];

function Cartoes({ clientes, dividas }: { clientes: readonly Cliente[]; dividas: Dividas }) {
  return (
    <ul className="cli-cartoes" aria-label="Clientes">
      {clientes.map((c) => (
        <li key={c.id}>
          <Link to="/gestao/clientes" search={{ cliente: c.id }} className="f4-section cli-cartao">
            <AvatarDoCliente nome={c.nome} />
            <span className="cli-texto">
              <b>{c.nome}</b>
              <span className="cli-sub f4-num">
                {[formatarContato("telefone", c.telefone), c.email].filter(Boolean).join(" · ") || "Sem contato"}
              </span>
              <Selos cliente={c} divida={dividas.get(c.id)} />
            </span>
          </Link>
        </li>
      ))}
    </ul>
  );
}

/** The registrations: search, the open store credit of the house, the table (cards on the phone) in pages over what the search brought. */
function Cadastros({
  consulta,
  texto,
  busca,
  onBuscar,
  podeCadastrar,
  podeVerFiado,
  cadastrado,
  onAbrir,
}: {
  consulta: ReturnType<typeof useClientes>;
  texto: string;
  busca: string;
  onBuscar: (texto: string) => void;
  podeCadastrar: boolean;
  podeVerFiado: boolean;
  cadastrado: string | null;
  onAbrir: (id: string) => void;
}) {
  const celular = useFaixa() === "celular";
  const contas = useContasDeFiado(podeVerFiado).data;
  const [soComFiado, setSoComFiado] = useState(false);
  const [pagina, setPagina] = useState(1);
  const [porPagina, setPorPagina] = useState<number>(POR_PAGINA[0]);
  // An empty answer of the PREVIOUS search says nothing about this one: show it as loading.
  const carregando = consulta.isPending || (consulta.isPlaceholderData && consulta.data?.length === 0);
  const clientes = carregando ? undefined : consulta.data;
  const dividas: Dividas = new Map(contas?.map((c) => [c.clienteId, c.dividaCentavos]));
  const totais = contas ? totaisDoFiado(contas) : undefined;
  const deve = (c: Cliente) => (dividas.get(c.id) ?? 0) > 0;
  // A list cut at the limit of the search cannot say how many owe: the filter is offered only over a whole answer.
  const filtros = !celular && contas && clientes && clientes.length > 0 && clientes.length < LIMITE_DA_BUSCA;
  const visiveis = filtros && soComFiado ? clientes.filter(deve) : clientes;
  const atual = Math.min(pagina, Math.max(1, Math.ceil((visiveis?.length ?? 0) / porPagina)));
  /** A new question starts on the first page. */
  const doInicio = (mudar: () => void) => {
    mudar();
    setPagina(1);
  };
  const limpar = (rotulo: string) => (
    <Button
      variant="secondary"
      onClick={() =>
        doInicio(() => {
          setSoComFiado(false);
          onBuscar("");
        })
      }
    >
      {rotulo}
    </Button>
  );

  return (
    <div className="cli-pilha">
      {!celular && totais ? (
        <StatGrid label="Resumo">
          <StatCard
            label="Fiado em aberto"
            value={formatBRL(totais.abertoCentavos)}
            tone={totais.abertoCentavos > 0 ? "warning" : undefined}
            note={
              totais.devedores === 0
                ? "Ninguém devendo"
                : `${totais.devedores} ${totais.devedores === 1 ? "cliente" : "clientes"}`
            }
          />
        </StatGrid>
      ) : null}
      <Toolbar>
        <SearchField
          label="Buscar cliente"
          placeholder="Buscar por nome ou telefone"
          value={texto}
          onChange={(e) => doInicio(() => onBuscar(e.target.value))}
        />
        {filtros ? (
          <>
            <Chip selected={!soComFiado} count={clientes.length} onClick={() => doInicio(() => setSoComFiado(false))}>
              Todos
            </Chip>
            <Chip
              selected={soComFiado}
              count={clientes.filter(deve).length}
              onClick={() => doInicio(() => setSoComFiado(true))}
            >
              Com fiado em aberto
            </Chip>
          </>
        ) : null}
      </Toolbar>
      {cadastrado ? <Notice tone="info">Cliente cadastrado: {cadastrado}.</Notice> : null}
      {consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar os clientes.
        </Notice>
      ) : null}
      {carregando ? <Skeleton rows={5} label="Carregando os clientes" /> : null}
      {clientes?.some((c) => c.dadosMascarados) ? (
        <p className="f4-field-hint">Dados pessoais mascarados para o seu perfil.</p>
      ) : null}
      {clientes?.length === 0 ? (
        busca ? (
          <EmptyState title="Nenhum cliente encontrado" action={limpar("Limpar busca")}>
            Nada com “{busca}”. Tente o nome ou o telefone.
          </EmptyState>
        ) : (
          <EmptyState title="Nenhum cliente cadastrado">
            {podeCadastrar ? "Use Novo cliente quando houver motivo." : null}
          </EmptyState>
        )
      ) : null}
      {visiveis && visiveis.length === 0 && clientes && clientes.length > 0 ? (
        <EmptyState title="Nenhum cliente encontrado" action={limpar("Limpar filtros")}>
          Mude a busca ou os filtros.
        </EmptyState>
      ) : null}
      {visiveis && visiveis.length > 0 ? (
        celular ? (
          <Cartoes clientes={visiveis} dividas={dividas} />
        ) : (
          <DataTable
            caption="Clientes"
            columns={colunas(dividas)}
            rows={visiveis.slice((atual - 1) * porPagina, atual * porPagina)}
            rowKey={(c) => c.id}
            rowState={(c) => (c.estado === "ativo" ? undefined : "off")}
            onRowClick={(c) => onAbrir(c.id)}
            tall
            footer={
              <Pagination
                page={atual}
                pageSize={porPagina}
                total={visiveis.length}
                onPageChange={setPagina}
                pageSizes={POR_PAGINA}
                onPageSizeChange={(n) => doInicio(() => setPorPagina(n))}
              />
            }
          />
        )
      ) : null}
      {clientes?.length === LIMITE_DA_BUSCA ? (
        <p className="f4-field-hint">Mostrando os primeiros {LIMITE_DA_BUSCA}. Refine a busca para achar os demais.</p>
      ) : null}
    </div>
  );
}

/**
 * Customers at /gestao/clientes (ADR-017): search, registration with the LGPD consent, the duplicate warning, the record with edit, consent, anonymization and the optional link to a comanda, and the store
 * credit and vouchers of each one (ADR-021, tab "Fiado"). The server decides every action and what comes masked; the permissions here only leave out what it would refuse.
 * Visual reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web&screen=clientes.
 */
export function ClientesPage() {
  const permissoes = usePermissoes();
  const pode = permissoes.carregado && permissoes.pode("cliente:ver");
  const celular = useFaixa() === "celular";
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { cliente: aberto, ltab, ktab } = useSearch({ strict: false });
  const podeVerFiado = permissoes.pode("fiado:ver");
  const aba = podeVerFiado && ltab === "fiado" ? "fiado" : "cli";
  const lista = ltab ? { ltab } : {};
  const [texto, setTexto] = useState("");
  const busca = useDepoisDaPausa(texto.trim());
  const consulta = useClientes(busca, pode);
  const [cadastrando, setCadastrando] = useState(false);
  const [cadastrado, setCadastrado] = useState<string | null>(null);
  const abrir = (cliente: string) => {
    setCadastrando(false);
    void navigate({ to: "/gestao/clientes", search: { ...lista, cliente, ...(aba === "fiado" ? { ktab: aba } : {}) } });
  };

  if (!permissoes.carregado) {
    return <Skeleton label="Carregando os clientes" />;
  }

  if (!pode || consulta.error instanceof Recusado) {
    return <Notice tone="info">{SEM_PERMISSAO}</Notice>;
  }

  const podeCadastrar = permissoes.pode("cliente:cadastrar");
  const podeImportar = permissoes.pode("cliente:importar");
  const registros = (
    <Cadastros
      consulta={consulta}
      texto={texto}
      busca={busca}
      onBuscar={setTexto}
      podeCadastrar={podeCadastrar}
      podeVerFiado={podeVerFiado}
      cadastrado={cadastrado}
      onAbrir={abrir}
    />
  );
  return (
    <section className="cli-pilha" aria-labelledby="clientes-titulo">
      <TituloDaTela
        reservaDeFoco
        titleId="clientes-titulo"
        title="Clientes"
        subtitle={aba === "fiado" ? SOBRE_O_FIADO : `${SOBRE_O_CADASTRO}${celular ? "" : QUANDO_CADASTRAR}.`}
        actions={
          aba === "cli" && (podeCadastrar || podeImportar) ? (
            <>
              {podeImportar ? (
                <Link to="/gestao/clientes/importar" className="f4-btn" data-variant="secondary">
                  Importar por planilha
                </Link>
              ) : null}
              {podeCadastrar ? (
                <Button
                  onClick={() => {
                    setCadastrado(null);
                    setCadastrando(true);
                  }}
                >
                  Novo cliente
                </Button>
              ) : null}
            </>
          ) : null
        }
      />
      {podeVerFiado ? (
        <Tabs
          className="cli-pilha"
          value={aba}
          onValueChange={(valor) =>
            void navigate({ to: "/gestao/clientes", search: valor === "fiado" ? { ltab: valor } : {}, replace: true })
          }
        >
          <TabList className="cli-abas" aria-label="Seções de clientes">
            <Tab value="cli">Clientes</Tab>
            <Tab value="fiado">Fiado</Tab>
          </TabList>
          <TabPanel value="cli">{registros}</TabPanel>
          <TabPanel value="fiado">
            <FiadoTab permissoes={permissoes} onAbrir={abrir} />
          </TabPanel>
        </Tabs>
      ) : (
        registros
      )}
      {cadastrando ? (
        <NovoClienteSheet
          onFechar={() => setCadastrando(false)}
          onAbrir={abrir}
          onCadastrado={(c) => {
            setCadastrando(false);
            setCadastrado(c.nome);
            void queryClient.invalidateQueries({ queryKey: ["clientes"] });
          }}
        />
      ) : null}
      {aberto ? (
        <ClienteSheet
          key={aberto}
          id={aberto}
          permissoes={permissoes}
          onAbrir={abrir}
          abaInicial={ktab}
          onFechar={() => void navigate({ to: "/gestao/clientes", search: lista, replace: true })}
        />
      ) : null}
    </section>
  );
}
