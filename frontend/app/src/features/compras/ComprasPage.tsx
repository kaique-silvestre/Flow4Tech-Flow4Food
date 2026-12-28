import {
  Button,
  Checkbox,
  EmptyState,
  MoneyField,
  Notice,
  Select,
  Skeleton,
  Switch,
  Tab,
  TabList,
  TabPanel,
  Tabs,
  TextField,
} from "@flow4tech/design-system";
import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { useNavigate, useSearch } from "@tanstack/react-router";
import { lazy, Suspense, useRef, useState } from "react";
// The management look is the one of the menu and stock screens.
import "../cardapio/cardapio.css";
import "../estoque/estoque.css";
import { uuidv7 } from "../comandas/uuid";
import { useFornecedores } from "../estoque/FornecedorPreferido";
import { type Insumo, lerQuantidade } from "../estoque/logica";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { APedir } from "./APedir";
import { Detalhe } from "./Ciclo";
import {
  type Compra,
  chegaEm,
  data,
  type Fornecedor,
  type ItemAPedir,
  nome,
  pedirAte,
  previstoDe,
  reais,
  situacaoDe,
} from "./formatos";
import { Janela } from "./Janela";
import { LINHA, type Linha, Linhas } from "./Linhas";
import { Pedido } from "./Pedido";
import { Precos } from "./Precos";
import { CamposDaRotina, SEM_ROTINA } from "./Rotina";

const ImportarNfe = lazy(() => import("./ImportarNfe").then((m) => ({ default: m.ImportarNfe })));

function NovaCompra({
  fornecedores,
  insumos,
  onFechar,
}: {
  fornecedores: readonly Fornecedor[];
  insumos: readonly Insumo[];
  onFechar: () => void;
}) {
  const [fornecedorId, setFornecedorId] = useState("");
  const [tipo, setTipo] = useState("vista");
  const [previsto, setPrevisto] = useState("");
  const [vence, setVence] = useState("");
  const [linhas, setLinhas] = useState<Linha[]>([{ ...LINHA, chave: 0 }]);
  // The same key while nothing typed changes, so trying again after a lost answer never buys twice.
  const chave = useRef(uuidv7());

  function enviar() {
    const itens = linhas.map((l) => ({
      insumoId: l.insumoId,
      quantidade: lerQuantidade(l.quantia),
      medida: l.medida,
      valorTotalCentavos: l.valor === "" ? null : Number(l.valor),
    }));
    if (!fornecedorId || itens.some((i) => !i.insumoId || i.quantidade === null || i.valorTotalCentavos === null)) {
      return "Escolha o fornecedor e preencha insumo, quantidade e valor de cada linha.";
    }

    if (tipo === "agendada" && !previsto) {
      return "Informe quando a entrega é esperada.";
    }

    if (tipo === "prazo" && !vence) {
      return "Informe o vencimento.";
    }

    return api.POST("/compras", {
      body: {
        fornecedorId,
        chave: chave.current,
        tipo,
        previstoPara: tipo === "agendada" ? new Date(previsto).toISOString() : null,
        venceEm: tipo !== "vista" && vence ? vence : null,
        itens: itens as { insumoId: string; quantidade: number; medida: string; valorTotalCentavos: number }[],
      },
    });
  }

  return (
    <Janela
      titulo="Nova compra"
      acao={tipo === "agendada" ? "Agendar compra" : "Registrar e receber"}
      onFechar={onFechar}
      enviar={enviar}
    >
      <Select
        label="Tipo"
        value={tipo}
        onChange={(e) => {
          chave.current = uuidv7();
          setTipo(e.target.value);
        }}
      >
        <option value="vista">À vista: já recebi e paguei</option>
        <option value="prazo">A prazo: já recebi, pago depois</option>
        <option value="agendada">Agendada: chega depois</option>
      </Select>
      <Select
        label="Fornecedor"
        value={fornecedorId}
        onChange={(e) => {
          chave.current = uuidv7();
          setFornecedorId(e.target.value);
        }}
      >
        <option value="">Escolha</option>
        {fornecedores
          .filter((f) => f.ativo)
          .map((f) => (
            <option key={f.id} value={f.id}>
              {f.nome}
            </option>
          ))}
      </Select>
      {tipo === "agendada" ? (
        <TextField
          label="Entrega prevista"
          type="datetime-local"
          value={previsto}
          onChange={(e) => {
            chave.current = uuidv7();
            setPrevisto(e.target.value);
          }}
        />
      ) : null}
      {tipo === "vista" ? null : (
        <TextField
          label={tipo === "prazo" ? "Vencimento" : "Vencimento (opcional)"}
          type="date"
          value={vence}
          onChange={(e) => {
            chave.current = uuidv7();
            setVence(e.target.value);
          }}
        />
      )}
      <Linhas
        linhas={linhas}
        insumos={insumos}
        fornecidos={fornecedores.find((f) => f.id === fornecedorId)?.insumoIds ?? []}
        mudar={(novas) => {
          chave.current = uuidv7();
          setLinhas(novas);
        }}
      >
        {(l, n, mudar) => (
          <MoneyField
            label={tipo === "agendada" ? `Valor ${n + 1}` : `Valor pago ${n + 1}`}
            digits={l.valor}
            onDigitsChange={(valor) => mudar({ valor })}
          />
        )}
      </Linhas>
      <p className="f4-field-hint">
        {tipo === "agendada"
          ? "O estoque só muda quando você registrar o recebimento."
          : "Registrar dá entrada no estoque e recalcula o custo médio."}
      </p>
    </Janela>
  );
}

function FichaDoFornecedor({
  fornecedor,
  insumos,
  onFechar,
}: {
  fornecedor: Fornecedor | undefined;
  insumos: readonly Insumo[];
  onFechar: () => void;
}) {
  const [campos, setCampos] = useState({
    nome: fornecedor?.nome ?? "",
    cnpj: fornecedor?.cnpj ?? "",
    contato: fornecedor?.contato ?? "",
    telefone: fornecedor?.telefone ?? "",
    email: fornecedor?.email ?? "",
  });
  const [ativo, setAtivo] = useState(fornecedor?.ativo ?? true);
  const [rotina, setRotina] = useState(fornecedor?.rotina ?? SEM_ROTINA);
  const proximo = fornecedor?.proximoPedido;
  const [marcados, setMarcados] = useState<string[]>(fornecedor?.insumoIds ?? []);
  const campo = (chave: keyof typeof campos, rotulo: string, maximo: number) => (
    <TextField
      label={rotulo}
      value={campos[chave]}
      maxLength={maximo}
      onChange={(e) => setCampos({ ...campos, [chave]: e.target.value })}
    />
  );

  function enviar() {
    const body = {
      nome: campos.nome,
      cnpj: campos.cnpj.trim() || null,
      contato: campos.contato.trim() || null,
      telefone: campos.telefone.trim() || null,
      email: campos.email.trim() || null,
      insumoIds: marcados,
      ativo,
      versao: Number(fornecedor?.versao ?? 0),
      rotina: { ...rotina, condicaoDePagamento: rotina.condicaoDePagamento?.trim() || null },
    };
    return fornecedor
      ? api.PUT("/compras/fornecedores/{id}", { params: { path: { id: fornecedor.id } }, body })
      : api.POST("/compras/fornecedores", { body });
  }

  return (
    <Janela
      titulo={fornecedor?.nome ?? "Novo fornecedor"}
      acao={fornecedor ? "Salvar" : "Criar fornecedor"}
      onFechar={onFechar}
      enviar={enviar}
    >
      {proximo ? (
        <p>
          <strong>{pedirAte(proximo)}</strong> para chegar {chegaEm(proximo)}.
        </p>
      ) : null}
      <div className="cdp-campos">
        {campo("nome", "Nome", 80)}
        {campo("cnpj", "CNPJ", 18)}
        {campo("contato", "Contato", 80)}
        {campo("telefone", "Telefone", 30)}
        {campo("email", "E-mail", 120)}
      </div>
      <CamposDaRotina rotina={rotina} mudar={(mudanca) => setRotina({ ...rotina, ...mudanca })} />
      {insumos.length > 0 ? <h3 className="est-titulo">Insumos fornecidos</h3> : null}
      {insumos.map((i) => (
        <Checkbox
          key={i.id}
          label={i.nome}
          checked={marcados.includes(i.id)}
          onChange={(e) => setMarcados(e.target.checked ? [...marcados, i.id] : marcados.filter((x) => x !== i.id))}
        />
      ))}
      {fornecedor ? <Switch label="Fornecedor ativo" checked={ativo} onCheckedChange={setAtivo} /> : null}
    </Janela>
  );
}

/** Suppliers of the organization and purchases of the unit at /gestao/compras (prototype #screen=compras). */
export function ComprasPage() {
  const permissoes = usePermissoes();
  const pode = permissoes.carregado && permissoes.pode("fornecedor:ver");
  const verInsumos = pode && permissoes.pode("estoque:ver");
  const pede = verInsumos && permissoes.pode("compra:criar");
  // A notice opens the screen on its tab (?aba=precos), the assistant too (?aba=a-pedir), also when the screen is already open on another one.
  const { aba: abaDaUrl } = useSearch({ strict: false });
  const navigate = useNavigate();
  const [abaLocal, setAbaLocal] = useState("compras");
  const aba =
    (abaDaUrl === "precos" && permissoes.pode("compra:ver-precos")) || (abaDaUrl === "a-pedir" && pede)
      ? abaDaUrl
      : abaLocal;
  const setAba = (nova: string) => {
    const noEndereco = nova === "precos" || nova === "a-pedir";
    setAbaLocal(noEndereco ? "compras" : nova);
    void navigate({ to: "/gestao/compras", search: noEndereco ? { aba: nova } : {}, replace: true });
  };
  /** A purchase, a supplier, "compra" or "fornecedor" (new ones), the start of an order, "nfe" (import), or nothing open. */
  const [aberto, setAberto] = useState<
    Compra | Fornecedor | { pedirA: string; itens: readonly ItemAPedir[] } | "compra" | "fornecedor" | "nfe"
  >();
  const fechar = () => setAberto(undefined);
  const compras = useInfiniteQuery({
    queryKey: ["compras", "lista"],
    enabled: pode,
    initialPageParam: null as number | null,
    queryFn: async ({ pageParam }) => {
      const { data } = await api.GET("/compras", {
        params: { query: pageParam === null ? {} : { antes: pageParam } },
      });
      if (!data) {
        throw new Error("compras");
      }

      return data;
    },
    getNextPageParam: (pagina) => (pagina.proxima === null ? undefined : Number(pagina.proxima)),
  });
  const fornecedores = useFornecedores(pode);
  const insumos = useQuery({
    queryKey: ["estoque", "insumos"],
    enabled: verInsumos,
    queryFn: async () => {
      const { data } = await api.GET("/estoque/insumos");
      if (!data) {
        throw new Error("insumos");
      }

      return data;
    },
  });

  if (!permissoes.carregado || (pode && (compras.isPending || fornecedores.isPending))) {
    return <Skeleton rows={6} label="Carregando as compras" />;
  }

  if (!pode) {
    return <Notice tone="info">Você não tem permissão para isso.</Notice>;
  }

  if (!compras.data || !fornecedores.data) {
    return (
      <Notice
        tone="error"
        action={
          <Button
            variant="secondary"
            onClick={() => {
              void compras.refetch();
              void fornecedores.refetch();
            }}
          >
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar as compras.
      </Notice>
    );
  }

  const lista = compras.data.pages.flatMap((p) => p.compras);
  const gerencia = permissoes.pode("fornecedor:gerenciar");
  const compra = verInsumos && permissoes.pode("compra:criar") && permissoes.pode("compra:receber");

  const escrevePedido = verInsumos && permissoes.pode("pedido-compra:criar");
  const pedir = (pedirA = "", itens: readonly ItemAPedir[] = []) => setAberto({ pedirA, itens });
  const importa = verInsumos && permissoes.pode("compra:importar-nfe") && permissoes.pode("compra:criar");

  return (
    <section className="cdp" aria-labelledby="compras-titulo">
      <TituloDaTela
        reservaDeFoco
        titleId="compras-titulo"
        title="Compras e fornecedores"
        subtitle="Receber uma compra dá entrada no estoque desta unidade."
        actions={
          aba === "compras" || aba === "a-pedir" ? (
            <>
              {importa && aba === "compras" ? (
                <Button variant="secondary" onClick={() => setAberto("nfe")}>
                  Importar NF-e
                </Button>
              ) : null}
              {escrevePedido && (aba === "a-pedir" || !pede) ? (
                <Button variant="secondary" onClick={() => pedir()}>
                  Novo pedido
                </Button>
              ) : null}
              {compra && aba === "compras" ? <Button onClick={() => setAberto("compra")}>Nova compra</Button> : null}
            </>
          ) : aba === "fornecedores" && gerencia ? (
            <Button onClick={() => setAberto("fornecedor")}>Novo fornecedor</Button>
          ) : null
        }
      />
      <Tabs value={aba} onValueChange={setAba}>
        <TabList aria-label="Seções">
          <Tab value="compras">Compras</Tab>
          <Tab value="fornecedores">Fornecedores</Tab>
          {pede ? <Tab value="a-pedir">A pedir</Tab> : null}
          {permissoes.pode("compra:ver-precos") ? <Tab value="precos">Preços</Tab> : null}
        </TabList>
        <TabPanel value="compras">
          {lista.length === 0 ? (
            <EmptyState title="Nenhuma compra nesta unidade">Cadastre o fornecedor e registre a compra.</EmptyState>
          ) : (
            <ul className="cdp-lista" aria-label="Compras">
              {lista.map((c) => (
                <li key={c.id} className="cdp-linha">
                  <button type="button" className="cdp-nome est-linha" onClick={() => setAberto(c)}>
                    {nome(c)} · {c.fornecedor}
                  </button>
                  <small className="cdp-nota">
                    {situacaoDe(c)} ·{" "}
                    {(c.situacao === "aguardando" && previstoDe(c)) || data.format(new Date(c.quando))} ·{" "}
                    {c.itens.length === 1 ? "1 item" : `${c.itens.length} itens`}
                  </small>
                  <span className="f4-num">{reais(c.totalCentavos)}</span>
                </li>
              ))}
            </ul>
          )}
          {compras.hasNextPage ? (
            <Button
              variant="secondary"
              size="sm"
              loading={compras.isFetchingNextPage}
              onClick={() => void compras.fetchNextPage()}
            >
              Ver mais antigas
            </Button>
          ) : null}
        </TabPanel>
        <TabPanel value="fornecedores">
          {fornecedores.data.length === 0 ? (
            <EmptyState title="Nenhum fornecedor cadastrado">Cadastre de quem você compra.</EmptyState>
          ) : (
            <ul className="cdp-lista" aria-label="Fornecedores">
              {fornecedores.data.map((f) => (
                <li key={f.id} className="cdp-linha" data-parado={!f.ativo || undefined}>
                  {gerencia ? (
                    <button type="button" className="cdp-nome est-linha" onClick={() => setAberto(f)}>
                      {f.nome}
                    </button>
                  ) : (
                    <strong>{f.nome}</strong>
                  )}
                  <small className="cdp-nota">
                    {[
                      f.proximoPedido && pedirAte(f.proximoPedido),
                      f.cnpj,
                      f.contato,
                      f.telefone,
                      f.email,
                      f.ativo ? null : "Inativo",
                    ]
                      .filter(Boolean)
                      .join(" · ")}
                  </small>
                </li>
              ))}
            </ul>
          )}
        </TabPanel>
        {pede ? (
          <TabPanel value="a-pedir">
            <APedir
              permissoes={permissoes}
              temFornecedor={fornecedores.data.some((f) => f.ativo)}
              onNovoFornecedor={() => setAberto("fornecedor")}
              onPedir={escrevePedido ? pedir : undefined}
              onAbrir={(id) => {
                const rascunho = lista.find((c) => c.id === id);
                return rascunho && (() => setAberto(rascunho));
              }}
            />
          </TabPanel>
        ) : null}
        {permissoes.pode("compra:ver-precos") ? (
          <TabPanel value="precos" className="cdp">
            <Precos fornecedores={fornecedores.data} insumos={insumos.data ?? []} />
          </TabPanel>
        ) : null}
      </Tabs>

      {aberto === "compra" ? (
        <NovaCompra fornecedores={fornecedores.data} insumos={insumos.data ?? []} onFechar={fechar} />
      ) : null}
      {aberto === "nfe" ? (
        <Suspense fallback={null}>
          <ImportarNfe insumos={insumos.data ?? []} gerencia={gerencia} onFechar={fechar} />
        </Suspense>
      ) : null}
      {aberto === "fornecedor" || (typeof aberto === "object" && "nome" in aberto) ? (
        <FichaDoFornecedor
          fornecedor={aberto === "fornecedor" ? undefined : aberto}
          insumos={insumos.data ?? []}
          onFechar={fechar}
        />
      ) : null}
      {typeof aberto === "object" && "pedirA" in aberto ? (
        <Pedido
          fornecedorId={aberto.pedirA}
          itens={aberto.itens}
          fornecedores={fornecedores.data}
          insumos={insumos.data ?? []}
          onFechar={fechar}
          onFeito={setAberto}
        />
      ) : null}
      {typeof aberto === "object" && "numero" in aberto ? (
        <Detalhe
          compra={aberto}
          fornecedores={fornecedores.data}
          insumos={insumos.data ?? []}
          onMudou={setAberto}
          onFechar={fechar}
        />
      ) : null}
    </section>
  );
}
