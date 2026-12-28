import {
  Button,
  Chip,
  EmptyState,
  formatBRL,
  Notice,
  Select,
  Skeleton,
  StatCard,
  StatGrid,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  TextField,
  Toolbar,
  useFaixa,
} from "@flow4tech/design-system";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { useCallback, useEffect, useState } from "react";
// The management look is the one of the menu and stock screens.
import "../cardapio/cardapio.css";
import "../estoque/estoque.css";
import "./financeiro.css";
import { TituloDaTela } from "../pagina/titulo";
import { useFuncionalidades } from "../sessao/funcionalidades";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { Categorias, NovaCategoria } from "./Categorias";
import { ContasFinanceiras, NovaContaFinanceira } from "./ContasFinanceiras";
import { DetalheDaConta } from "./Detalhe";
import { ExportarContas } from "./ExportarContas";
import { ListaDeContas } from "./ListaDeContas";
import { type Conta, type FiltroDeSituacao, hojeIso, SITUACOES } from "./logica";
import { Metodos } from "./Metodos";
import { type Categoria, NovaConta } from "./NovaConta";
import { Orcamento } from "./Orcamento";
import { PacoteDoContador } from "./Pacote";
import { Receber } from "./Receber";
import { Visao } from "./Visao";

const SEM_FILTRO = { situacao: "todas" as FiltroDeSituacao, categoriaId: "", de: "", ate: "" };

function Falha({ onTentar }: { onTentar: () => void }) {
  return (
    <Notice
      tone="error"
      action={
        <Button variant="secondary" onClick={onTentar}>
          Tentar novamente
        </Button>
      }
    >
      Não foi possível carregar as contas a pagar.
    </Notice>
  );
}

/** The skeleton has the shape of the screen: three indicators, the filters and rows of the table. */
function Esqueleto() {
  return (
    <div className="fin-esqueleto">
      <Skeleton variant="card" rows={3} label="Carregando as contas a pagar" />
      <Skeleton rows={6} label="Carregando a lista de contas" />
    </div>
  );
}

function Contas({
  categorias,
  celular,
  podeCriar,
  onNova,
  onVazio,
}: {
  categorias: readonly Categoria[];
  celular: boolean;
  podeCriar: boolean;
  onNova: () => void;
  onVazio: (vazio: boolean) => void;
}) {
  const permissoes = usePermissoes();
  const [filtro, setFiltro] = useState(SEM_FILTRO);
  const [aberta, setAberta] = useState<string>();
  const [paraPagar, setParaPagar] = useState<Conta>();
  const hoje = hojeIso();
  const consulta = useQuery({
    queryKey: ["financeiro", "contas", filtro],
    placeholderData: keepPreviousData,
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/contas-a-pagar", {
        params: {
          query: {
            ...(filtro.situacao === "todas" ? {} : { situacao: filtro.situacao }),
            ...(filtro.categoriaId ? { categoriaId: filtro.categoriaId } : {}),
            ...(filtro.de ? { de: filtro.de } : {}),
            ...(filtro.ate ? { ate: filtro.ate } : {}),
          },
        },
      });
      if (!data) {
        throw new Error("contas");
      }

      return data;
    },
  });

  const semFiltro = JSON.stringify(filtro) === JSON.stringify(SEM_FILTRO);
  const vazio = consulta.data?.contas.length === 0 && semFiltro;
  useEffect(() => onVazio(vazio), [vazio, onVazio]);

  if (consulta.isPending) {
    return <Esqueleto />;
  }

  if (!consulta.data) {
    return <Falha onTentar={() => void consulta.refetch()} />;
  }

  const { contas, totais } = consulta.data;
  // The list says nothing at all: no indicators or filters that would contradict it.
  if (contas.length === 0 && semFiltro) {
    return (
      <EmptyState
        title="Nenhuma conta a pagar"
        action={podeCriar ? <Button onClick={onNova}>Nova conta a pagar</Button> : undefined}
      >
        {podeCriar
          ? "Lance o aluguel, a luz ou um imposto. As compras a prazo aparecerão aqui."
          : "Quando houver contas, elas aparecem aqui."}
      </EmptyState>
    );
  }

  const quantas = totais.quantidade === 1 ? "1 conta" : `${totais.quantidade} contas`;
  const atrasado = Number(totais.atrasadoCentavos);
  return (
    <>
      <StatGrid label="Resumo">
        <StatCard label="A pagar" value={formatBRL(Number(totais.saldoCentavos))} note={`${quantas} no filtro`} />
        <StatCard
          label="Atrasado"
          value={formatBRL(atrasado)}
          tone={atrasado > 0 ? "alert" : undefined}
          note={atrasado > 0 ? "Venceu e ainda não foi paga" : "Nada vencido"}
        />
        <StatCard label="Já pago" value={formatBRL(Number(totais.pagoCentavos))} note="Pagamentos não estornados" />
      </StatGrid>

      <Toolbar>
        <fieldset className="cdp-chips" aria-label="Situação">
          {SITUACOES.map(([chave, rotulo]) => (
            <Chip
              key={chave}
              selected={filtro.situacao === chave}
              onClick={() => setFiltro({ ...filtro, situacao: chave })}
            >
              {rotulo}
            </Chip>
          ))}
        </fieldset>
        <Select
          label="Categoria"
          hideLabel
          value={filtro.categoriaId}
          onChange={(e) => setFiltro({ ...filtro, categoriaId: e.target.value })}
        >
          <option value="">Todas as categorias</option>
          {categorias.map((c) => (
            <option key={c.id} value={c.id}>
              {c.nome}
            </option>
          ))}
        </Select>
        <TextField
          label="Vence de"
          type="date"
          lang="pt-BR"
          value={filtro.de}
          max={filtro.ate || undefined}
          onChange={(e) => setFiltro({ ...filtro, de: e.target.value })}
        />
        <TextField
          label="Vence até"
          type="date"
          lang="pt-BR"
          value={filtro.ate}
          min={filtro.de || undefined}
          onChange={(e) => setFiltro({ ...filtro, ate: e.target.value })}
        />
      </Toolbar>

      {permissoes.pode("exportacao:executar") ? <ExportarContas filtro={filtro} /> : null}

      {contas.length === 0 ? (
        <EmptyState
          title="Nenhuma conta encontrada"
          action={
            <Button variant="secondary" onClick={() => setFiltro(SEM_FILTRO)}>
              Limpar filtros
            </Button>
          }
        >
          Mude a situação, a categoria ou o período.
        </EmptyState>
      ) : (
        <ListaDeContas
          key={JSON.stringify(filtro)}
          contas={contas}
          celular={celular}
          hoje={hoje}
          podePagar={permissoes.pode("conta-pagar:pagar")}
          onAbrir={(c) => setAberta(c.id)}
          onPagar={(c) => setParaPagar(c)}
        />
      )}
      {contas.length >= 200 ? (
        <p className="cdp-nota">Mostrando as 200 primeiras contas. Refine o período para ver as outras.</p>
      ) : null}

      {aberta ? <DetalheDaConta id={aberta} categorias={categorias} onFechar={() => setAberta(undefined)} /> : null}
      {paraPagar ? (
        <DetalheDaConta
          id={paraPagar.id}
          categorias={categorias}
          abrirEm="pagar"
          onFechar={() => setParaPagar(undefined)}
        />
      ) : null}
    </>
  );
}

/** Bills to pay of the unit at /gestao/financeiro (prototype #m=web&screen=financeiro&ntab=pagar). */
export function FinanceiroPage() {
  const permissoes = usePermissoes();
  const celular = useFaixa() === "celular";
  const pode = permissoes.carregado && permissoes.pode("conta-pagar:ver");
  const gerenciaCategorias = permissoes.pode("financeiro:categoria-gerenciar");
  const podeCriar = permissoes.pode("conta-pagar:criar");
  const podeImportar = permissoes.pode("conta-pagar:importar");
  const podeExportarPacote = permissoes.pode("financeiro:exportar");
  // A notice opens the screen on its tab (?aba=receber, ?aba=orcamento, ?pacote=), also when the screen is already open on another one.
  const { aba: abaDaUrl, pacote } = useSearch({ strict: false });
  const navigate = useNavigate();
  const [abaLocal, setAbaLocal] = useState("contas");
  const [janela, setJanela] = useState<"conta" | "categoria" | "financeira">();
  const veFinanceiras = permissoes.pode("conta-financeira:ver");
  const veReceber = permissoes.pode("conta-receber:ver");
  const veFluxo = permissoes.pode("financeiro:ver");
  const { ligadaComCerteza } = useFuncionalidades();
  const veOrcamento = permissoes.pode("orcamento:ver") && ligadaComCerteza("orcamento");
  const abaDoAviso =
    (abaDaUrl === "receber" && veReceber) || (abaDaUrl === "orcamento" && veOrcamento) ? abaDaUrl : undefined;
  const aba = abaDoAviso ?? (pacote && podeExportarPacote ? "pacote" : abaLocal);
  const setAba = (nova: string) => {
    const naUrl = nova === "receber" || nova === "orcamento";
    setAbaLocal(naUrl ? "contas" : nova);
    void navigate({ to: "/gestao/financeiro", search: naUrl ? { aba: nova } : {}, replace: true });
  };
  const gerenciaMetodos = permissoes.pode("metodo-pagamento:gerenciar");
  const gerenciaFinanceiras = permissoes.pode("conta-financeira:gerenciar");
  const [aviso, setAviso] = useState<string>();
  const [listaVazia, setListaVazia] = useState(false);
  const semConta = useCallback((vazio: boolean) => setListaVazia(vazio), []);
  const categorias = useQuery({
    queryKey: ["financeiro", "categorias"],
    enabled: pode,
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/categorias");
      if (!data) {
        throw new Error("categorias");
      }

      return data;
    },
  });

  const plano = useQuery({
    queryKey: ["financeiro", "categorias", "todas"],
    enabled: pode && gerenciaCategorias,
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/categorias", { params: { query: { tipo: "todas" } } });
      if (!data) {
        throw new Error("plano");
      }

      return data;
    },
  });

  if (!permissoes.carregado || (pode && categorias.isPending)) {
    return <Esqueleto />;
  }

  if (!pode) {
    return <Notice tone="info">Você não tem permissão para isso.</Notice>;
  }

  if (!categorias.data) {
    return <Falha onTentar={() => void categorias.refetch()} />;
  }

  const lista = categorias.data;
  const nova = () => {
    setAviso(undefined);
    setJanela("conta");
  };
  const conteudo = (
    <Contas categorias={lista} celular={celular} podeCriar={podeCriar} onNova={nova} onVazio={semConta} />
  );
  return (
    <section className="cdp fin" aria-labelledby="financeiro-titulo">
      <TituloDaTela
        reservaDeFoco
        titleId="financeiro-titulo"
        title="Financeiro"
        subtitle="Obrigações de fornecedores, aluguel, impostos e despesas. Pagar é total ou parcial e fica no histórico."
        actions={
          aba === "contas" && (podeImportar || (podeCriar && !(celular && listaVazia))) ? (
            <>
              {podeImportar ? (
                <Link to="/gestao/financeiro/importar" className="f4-btn" data-variant="secondary">
                  Importar por planilha
                </Link>
              ) : null}
              {podeCriar && !(celular && listaVazia) ? <Button onClick={nova}>Nova conta a pagar</Button> : null}
            </>
          ) : aba === "financeiras" && gerenciaFinanceiras ? (
            <Button onClick={() => setJanela("financeira")}>Nova conta financeira</Button>
          ) : aba === "categorias" && gerenciaCategorias ? (
            <Button onClick={() => setJanela("categoria")}>Nova categoria</Button>
          ) : null
        }
      />
      {aviso ? <Notice tone="warning">{aviso}</Notice> : null}
      {gerenciaCategorias ||
      veFinanceiras ||
      veReceber ||
      veFluxo ||
      veOrcamento ||
      gerenciaMetodos ||
      podeExportarPacote ? (
        <Tabs value={aba} onValueChange={setAba}>
          <TabList aria-label="Seções do financeiro">
            <Tab value="contas">Contas a pagar</Tab>
            {veFluxo ? <Tab value="visao">Visão geral</Tab> : null}
            {veReceber ? <Tab value="receber">A receber</Tab> : null}
            {veOrcamento ? <Tab value="orcamento">Orçamento</Tab> : null}
            {gerenciaMetodos ? <Tab value="metodos">Métodos de pagamento</Tab> : null}
            {veFinanceiras ? <Tab value="financeiras">Contas financeiras</Tab> : null}
            {gerenciaCategorias ? <Tab value="categorias">Categorias</Tab> : null}
            {podeExportarPacote ? <Tab value="pacote">Pacote do contador</Tab> : null}
          </TabList>
          <TabPanel value="contas" className="cdp">
            {conteudo}
          </TabPanel>
          {veFluxo ? (
            <TabPanel value="visao" className="cdp">
              <Visao celular={celular} onIr={(destino) => setAba(destino === "contas" ? "contas" : "receber")} />
            </TabPanel>
          ) : null}
          {veReceber ? (
            <TabPanel value="receber" className="cdp">
              <Receber categorias={lista.filter((c) => c.ativo)} />
            </TabPanel>
          ) : null}
          {veOrcamento ? (
            <TabPanel value="orcamento" className="cdp">
              <Orcamento />
            </TabPanel>
          ) : null}
          {gerenciaMetodos ? (
            <TabPanel value="metodos" className="cdp">
              <Metodos />
            </TabPanel>
          ) : null}
          {veFinanceiras ? (
            <TabPanel value="financeiras" className="cdp">
              <ContasFinanceiras categorias={lista.filter((c) => c.ativo)} />
            </TabPanel>
          ) : null}
          {gerenciaCategorias ? (
            <TabPanel value="categorias" className="cdp">
              <Categorias categorias={plano.data ?? []} />
            </TabPanel>
          ) : null}
          {podeExportarPacote ? (
            <TabPanel value="pacote" className="cdp">
              <PacoteDoContador />
            </TabPanel>
          ) : null}
        </Tabs>
      ) : (
        conteudo
      )}
      {janela === "conta" ? (
        <NovaConta
          categorias={lista.filter((c) => c.ativo)}
          onFechar={() => setJanela(undefined)}
          onCriada={(_, semAnexo) =>
            setAviso(
              semAnexo
                ? "A conta foi criada, mas o anexo não foi enviado. Abra a conta para anexar de novo."
                : undefined,
            )
          }
        />
      ) : null}
      {janela === "financeira" ? <NovaContaFinanceira onFechar={() => setJanela(undefined)} /> : null}
      {janela === "categoria" ? <NovaCategoria onFechar={() => setJanela(undefined)} /> : null}
    </section>
  );
}
