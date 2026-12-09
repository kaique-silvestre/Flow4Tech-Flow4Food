import type { components } from "@flow4tech/api-client";
import {
  BottomSheet,
  Button,
  Checkbox,
  EmptyState,
  formatBRL,
  LogItem,
  LogList,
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
import { useInfiniteQuery, useQuery, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, type ReactNode, useId, useRef, useState } from "react";
// The management look is the one of the menu and stock screens.
import "../cardapio/cardapio.css";
import "../estoque/estoque.css";
import { uuidv7 } from "../comandas/uuid";
import { type Insumo, lerQuantidade, medidasDe, quantidade } from "../estoque/logica";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";

type Compra = components["schemas"]["CompraDto"];
type Fornecedor = components["schemas"]["FornecedorDto"];

const MENSAGENS: Record<string, string> = {
  invalido: "Confira os campos (quantidade com até 3 casas, CNPJ válido).",
  "nome-em-uso": "Já existe um fornecedor com este nome.",
  "cnpj-em-uso": "Já existe um fornecedor com este CNPJ.",
  "versao-desatualizada": "Outra pessoa mudou este cadastro. Feche e abra de novo.",
  "fornecedor-inativo": "Este fornecedor está inativo.",
  "insumo-inativo": "Um dos insumos está inativo.",
};

const data = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });
const reais = (centavos: number | string | null) => (centavos === null ? null : formatBRL(Number(centavos)));

/** A window with a form: one send at a time, the refusal of the server said inside it. */
function Janela({
  titulo,
  acao,
  onFechar,
  enviar,
  children,
}: {
  titulo: string;
  acao: string;
  onFechar: () => void;
  /** Returns why it was not sent, or the answer of the server. */
  enviar: () => string | Promise<{ error?: unknown; response: Response }>;
  children: ReactNode;
}) {
  const id = useId();
  const cache = useQueryClient();
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);

  async function salvar(evento: FormEvent) {
    evento.preventDefault();
    const pedido = enviar();
    if (typeof pedido === "string") {
      setFalha(pedido);
      return;
    }

    setFalha(undefined);
    setEnviando(true);
    try {
      const { error, response } = await pedido;
      if (response.ok) {
        await cache.invalidateQueries({ queryKey: ["compras"] });
        await cache.invalidateQueries({ queryKey: ["estoque"] });
        onFechar();
        return;
      }

      const codigo = (error as { codigo?: string } | undefined)?.codigo;
      setFalha(
        response.status === 403
          ? "Você não tem permissão para isso."
          : ((codigo && MENSAGENS[codigo]) ?? "Não foi possível registrar. Tente de novo."),
      );
    } catch {
      setFalha("Sem conexão. Tente de novo.");
    }

    setEnviando(false);
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      title={titulo}
      error={falha}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button type="submit" form={id} loading={enviando}>
            {acao}
          </Button>
        </>
      }
    >
      <form id={id} onSubmit={(e) => void salvar(e)} noValidate className="est-campos">
        {children}
      </form>
    </BottomSheet>
  );
}

const LINHA = { insumoId: "", quantia: "", medida: "", valor: "" };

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
  const [linhas, setLinhas] = useState([{ ...LINHA, chave: 0 }]);
  // The same key while nothing typed changes, so trying again after a lost answer never buys twice.
  const chave = useRef(uuidv7());
  const mudar = (qual: number, mudanca: Partial<typeof LINHA>) => {
    chave.current = uuidv7();
    setLinhas((atuais) => atuais.map((l) => (l.chave === qual ? { ...l, ...mudanca } : l)));
  };
  const fornecidos = fornecedores.find((f) => f.id === fornecedorId)?.insumoIds ?? [];
  const ativos = insumos.filter((i) => i.ativo);
  // What this supplier usually brings comes first.
  const opcoes = [...ativos].sort((a, b) => Number(fornecidos.includes(b.id)) - Number(fornecidos.includes(a.id)));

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

    return api.POST("/compras", {
      body: {
        fornecedorId,
        chave: chave.current,
        itens: itens as { insumoId: string; quantidade: number; medida: string; valorTotalCentavos: number }[],
      },
    });
  }

  return (
    <Janela titulo="Nova compra à vista" acao="Registrar e receber" onFechar={onFechar} enviar={enviar}>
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
      {linhas.map((l, n) => {
        const insumo = insumos.find((i) => i.id === l.insumoId);
        const medidas = insumo ? [...medidasDe(insumo.unidadeBase), ...insumo.embalagens.map((e) => e.nome)] : [];
        return (
          <div key={l.chave} className="est-embalagem">
            <Select
              label={`Insumo ${n + 1}`}
              value={l.insumoId}
              onChange={(e) => {
                const unidade = insumos.find((i) => i.id === e.target.value)?.unidadeBase;
                mudar(l.chave, { insumoId: e.target.value, medida: unidade ? (medidasDe(unidade)[0] as string) : "" });
              }}
            >
              <option value="">Escolha</option>
              {opcoes.map((i) => (
                <option key={i.id} value={i.id}>
                  {i.nome}
                </option>
              ))}
            </Select>
            <TextField
              label={`Quantidade ${n + 1}`}
              inputMode="decimal"
              value={l.quantia}
              onChange={(e) => mudar(l.chave, { quantia: e.target.value })}
            />
            <Select
              label={`Medida ${n + 1}`}
              value={l.medida}
              onChange={(e) => mudar(l.chave, { medida: e.target.value })}
            >
              {medidas.map((m) => (
                <option key={m} value={m}>
                  {m}
                </option>
              ))}
            </Select>
            <MoneyField
              label={`Valor pago ${n + 1}`}
              digits={l.valor}
              onDigitsChange={(valor) => mudar(l.chave, { valor })}
            />
            {linhas.length > 1 ? (
              <Button
                variant="ghost"
                size="sm"
                aria-label={`Remover linha ${n + 1}`}
                onClick={() => {
                  chave.current = uuidv7();
                  setLinhas(linhas.filter((x) => x.chave !== l.chave));
                }}
              >
                Remover
              </Button>
            ) : null}
          </div>
        );
      })}
      <Button
        variant="secondary"
        size="sm"
        onClick={() => setLinhas([...linhas, { ...LINHA, chave: Math.max(...linhas.map((l) => l.chave)) + 1 }])}
      >
        Adicionar item
      </Button>
      <p className="f4-field-hint">Registrar dá entrada no estoque e recalcula o custo médio.</p>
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
      <div className="cdp-campos">
        {campo("nome", "Nome", 80)}
        {campo("cnpj", "CNPJ", 18)}
        {campo("contato", "Contato", 80)}
        {campo("telefone", "Telefone", 30)}
        {campo("email", "E-mail", 120)}
      </div>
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

function Detalhe({ compra, onFechar }: { compra: Compra; onFechar: () => void }) {
  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      title={`Compra #${compra.numero}`}
      description={`${compra.fornecedor} · à vista, recebida em ${data.format(new Date(compra.quando))} por ${compra.quem}`}
      footer={
        <Button variant="secondary" onClick={onFechar}>
          Fechar
        </Button>
      }
    >
      <LogList label="Itens da compra">
        {compra.itens.map((i, n) => (
          <LogItem
            // The lines of a received purchase never move.
            // biome-ignore lint/suspicious/noArrayIndexKey: the same item may be on two lines
            key={n}
            title={i.insumo}
            detail={`${quantidade(Number(i.quantidadeNaBase), i.unidadeBase)}${i.entrouNoEstoque ? "" : " · sem controle de estoque"}`}
            end={<span className="f4-num">{reais(i.valorTotalCentavos)}</span>}
          />
        ))}
      </LogList>
      {compra.totalCentavos === null ? null : <p className="f4-num">Total {reais(compra.totalCentavos)}</p>}
    </BottomSheet>
  );
}

/** Suppliers of the organization and immediate purchases of the unit at /gestao/compras (prototype #screen=compras). Scheduled purchases, prices and NF-e arrive with their own tickets. */
export function ComprasPage() {
  const permissoes = usePermissoes();
  const pode = permissoes.carregado && permissoes.pode("fornecedor:ver");
  const verInsumos = pode && permissoes.pode("estoque:ver");
  const [aba, setAba] = useState("compras");
  /** A purchase, a supplier, "compra" or "fornecedor" (new ones), or nothing open. */
  const [aberto, setAberto] = useState<Compra | Fornecedor | "compra" | "fornecedor">();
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
  const fornecedores = useQuery({
    queryKey: ["compras", "fornecedores"],
    enabled: pode,
    queryFn: async () => {
      const { data } = await api.GET("/compras/fornecedores");
      if (!data) {
        throw new Error("fornecedores");
      }

      return data;
    },
  });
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

  return (
    <section className="cdp" aria-labelledby="compras-titulo">
      <TituloDaTela
        reservaDeFoco
        titleId="compras-titulo"
        title="Compras e fornecedores"
        subtitle="Receber uma compra dá entrada no estoque desta unidade."
        actions={
          aba === "compras" ? (
            compra ? (
              <Button onClick={() => setAberto("compra")}>Nova compra</Button>
            ) : null
          ) : gerencia ? (
            <Button onClick={() => setAberto("fornecedor")}>Novo fornecedor</Button>
          ) : null
        }
      />
      <Tabs value={aba} onValueChange={setAba}>
        <TabList aria-label="Seções">
          <Tab value="compras">Compras</Tab>
          <Tab value="fornecedores">Fornecedores</Tab>
        </TabList>
        <TabPanel value="compras">
          {lista.length === 0 ? (
            <EmptyState title="Nenhuma compra nesta unidade">Cadastre o fornecedor e registre a compra.</EmptyState>
          ) : (
            <ul className="cdp-lista" aria-label="Compras">
              {lista.map((c) => (
                <li key={c.id} className="cdp-linha">
                  <button type="button" className="cdp-nome est-linha" onClick={() => setAberto(c)}>
                    Compra #{c.numero} · {c.fornecedor}
                  </button>
                  <small className="cdp-nota">
                    {data.format(new Date(c.quando))} · {c.itens.length === 1 ? "1 item" : `${c.itens.length} itens`}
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
                    {[f.cnpj, f.contato, f.telefone, f.email, f.ativo ? null : "Inativo"].filter(Boolean).join(" · ")}
                  </small>
                </li>
              ))}
            </ul>
          )}
        </TabPanel>
      </Tabs>

      {aberto === "compra" ? (
        <NovaCompra fornecedores={fornecedores.data} insumos={insumos.data ?? []} onFechar={fechar} />
      ) : null}
      {aberto === "fornecedor" || (typeof aberto === "object" && "versao" in aberto) ? (
        <FichaDoFornecedor
          fornecedor={typeof aberto === "object" ? aberto : undefined}
          insumos={insumos.data ?? []}
          onFechar={fechar}
        />
      ) : null}
      {typeof aberto === "object" && "numero" in aberto ? <Detalhe compra={aberto} onFechar={fechar} /> : null}
    </section>
  );
}
