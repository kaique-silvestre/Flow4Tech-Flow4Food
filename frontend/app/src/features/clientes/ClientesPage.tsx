import {
  Button,
  Notice,
  SearchField,
  Skeleton,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  ToneBadge,
  useFaixa,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { useEffect, useState } from "react";
// Layout rules the other desk screens already ship (title, table, sections, rows): reused so the stylesheet does not grow with a second copy of them.
import "../agenda/agenda.css";
import "../central/central.css";
import "./clientes.css";
import { usePermissoes } from "../sessao/permissoes";
import { ClienteSheet } from "./ClienteSheet";
import { type Cliente, LIMITE_DA_BUSCA, Recusado, useClientes } from "./consultas";
import { FiadoTab } from "./FiadoTab";
import { formatarContato, SEM_PERMISSAO, situacaoDoCliente } from "./logica";
import { NovoClienteSheet } from "./NovoClienteSheet";

/** One request per pause in the typing, not one per letter. */
function useDepoisDaPausa(valor: string): string {
  const [atrasado, setAtrasado] = useState(valor);
  useEffect(() => {
    const espera = setTimeout(() => setAtrasado(valor), 300);
    return () => clearTimeout(espera);
  }, [valor]);
  return atrasado;
}

function Selo({ cliente }: { cliente: Cliente }) {
  const { tom, texto } = situacaoDoCliente(cliente);
  return <ToneBadge tone={tom}>{texto}</ToneBadge>;
}

/** The whole row opens the record with the mouse; the name is the link the keyboard reaches. */
function Tabela({ clientes, onAbrir }: { clientes: Cliente[]; onAbrir: (id: string) => void }) {
  return (
    <div className="central-rolagem">
      <table className="central-tabela clientes-tabela" aria-label="Clientes">
        <thead>
          <tr>
            <th scope="col">Cliente</th>
            <th scope="col">Contato</th>
            <th scope="col">Situação</th>
          </tr>
        </thead>
        <tbody>
          {clientes.map((c) => (
            <tr
              key={c.id}
              onClick={(e) => {
                if (!(e.target as Element).closest("a")) {
                  onAbrir(c.id);
                }
              }}
            >
              <td>
                <Link to="/gestao/clientes" search={{ cliente: c.id }}>
                  {c.nome}
                </Link>
              </td>
              <td>
                <span className="clientes-telefone f4-num">
                  {formatarContato("telefone", c.telefone) ?? "Sem telefone"}
                </span>
                <span className="clientes-email">{c.email ?? "Sem e-mail"}</span>
              </td>
              <td>
                <div className="clientes-situacao">
                  <Selo cliente={c} />
                  <span className="clientes-abrir" aria-hidden="true">
                    ›
                  </span>
                </div>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

function Cartoes({ clientes }: { clientes: Cliente[] }) {
  return (
    <ul className="comanda-list clientes-cartoes" aria-label="Clientes">
      {clientes.map((c) => (
        <li key={c.id}>
          <Link to="/gestao/clientes" search={{ cliente: c.id }} className="comanda-card">
            <span className="comanda-card-nome">{c.nome}</span>
            <Selo cliente={c} />
            <span className="comanda-card-meta f4-num">
              {[formatarContato("telefone", c.telefone), c.email].filter(Boolean).join(" · ") || "Sem contato"}
            </span>
          </Link>
        </li>
      ))}
    </ul>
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
  const faixa = useFaixa();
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
  // An empty answer of the PREVIOUS search says nothing about this one: show it as loading.
  const carregando = consulta.isPending || (consulta.isPlaceholderData && consulta.data?.length === 0);
  const clientes = carregando ? undefined : consulta.data;
  const registros = (
    <>
      <p className="caixa-lead">
        Cadastro da organização, compartilhado entre as unidades. Ninguém precisa estar cadastrado para comprar.
      </p>
      <SearchField
        label="Buscar cliente"
        placeholder="Buscar por nome ou telefone"
        className="clientes-busca"
        value={texto}
        onChange={(e) => setTexto(e.target.value)}
      />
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
        <p className="caixa-lead">Dados pessoais mascarados para o seu perfil.</p>
      ) : null}
      {clientes?.length === 0 ? (
        busca ? (
          <div className="app-empty comandas-nada">
            <p>Nada com “{busca}”. Tente o nome ou o telefone.</p>
            <Button variant="secondary" onClick={() => setTexto("")}>
              Limpar busca
            </Button>
          </div>
        ) : (
          <div className="app-empty">
            <p>Nenhum cliente cadastrado.{podeCadastrar ? " Use Novo cliente quando houver motivo." : ""}</p>
          </div>
        )
      ) : null}
      {clientes && clientes.length > 0 ? (
        faixa === "celular" ? (
          <Cartoes clientes={clientes} />
        ) : (
          <Tabela clientes={clientes} onAbrir={abrir} />
        )
      ) : null}
      {clientes?.length === LIMITE_DA_BUSCA ? (
        <p className="caixa-lead">Mostrando os primeiros {LIMITE_DA_BUSCA}. Refine a busca para achar os demais.</p>
      ) : null}
    </>
  );
  return (
    <section aria-labelledby="clientes-titulo">
      <div className="central-barra">
        <h2 id="clientes-titulo" className="central-titulo" tabIndex={-1} data-foco-reserva>
          Clientes
        </h2>
        {podeCadastrar && aba === "cli" ? (
          <Button
            onClick={() => {
              setCadastrado(null);
              setCadastrando(true);
            }}
          >
            Novo cliente
          </Button>
        ) : null}
      </div>
      {podeVerFiado ? (
        <Tabs
          value={aba}
          onValueChange={(valor) =>
            void navigate({ to: "/gestao/clientes", search: valor === "fiado" ? { ltab: valor } : {}, replace: true })
          }
        >
          <TabList className="clientes-abas" aria-label="Seções de clientes">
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
