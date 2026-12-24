import type { components } from "@flow4tech/api-client";
import {
  BottomSheet,
  Button,
  formatBRL,
  KeyValue,
  LogItem,
  LogList,
  MoneyField,
  Notice,
  SectionCard,
  Select,
  Skeleton,
  Tag,
  TextField,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { Arquivo } from "./Arquivo";
import { useContasFinanceiras } from "./ContasFinanceiras";
import { Janela, type Resposta } from "./Janela";
import { type Conta, dia, emAberto, hojeIso, METODOS, nomeDoMetodo, situacaoDaConta } from "./logica";
import { type Categoria, emBase64, problemaDoArquivo } from "./NovaConta";

type Pagamento = components["schemas"]["PagamentoDaContaDto"];
type Anexo = components["schemas"]["AnexoDaContaDto"];

const data = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });
const caminho = (id: string) => ({ params: { path: { id } } });

function Pagar({ conta, onFechar }: { conta: Conta; onFechar: () => void }) {
  const saldo = Number(conta.saldoCentavos);
  const hoje = hojeIso();
  const [valor, setValor] = useState(String(saldo));
  const [metodo, setMetodo] = useState("pix");
  const [pagoEm, setPagoEm] = useState(hoje);
  const [contaId, setContaId] = useState("");
  const financeiras = useContasFinanceiras();
  const contaEscolhida = contaId || financeiras.data?.[0]?.id || "";

  function enviar(): string | Promise<Resposta> {
    const centavos = Number(valor);
    if (!(centavos > 0)) {
      return "Informe o valor.";
    }

    if (centavos > saldo) {
      return `O valor passa do que falta pagar (${formatBRL(saldo)}).`;
    }

    if (!pagoEm || pagoEm > hoje) {
      return "Informe a data em que foi pago (hoje ou antes).";
    }

    if (!contaEscolhida) {
      return "Escolha a conta financeira de onde sai o dinheiro.";
    }

    return api.POST("/financeiro/contas-a-pagar/{id}/pagamentos", {
      ...caminho(conta.id),
      body: { valorCentavos: centavos, contaFinanceiraId: contaEscolhida, metodo, pagoEm },
    });
  }

  return (
    <Janela
      titulo={`Pagar: ${conta.descricao}`}
      descricao={`Vence em ${dia(conta.venceEm)}. Falta pagar ${formatBRL(saldo)}.`}
      acao="Registrar pagamento"
      onFechar={onFechar}
      enviar={enviar}
    >
      <div className="cdp-campos">
        <MoneyField
          label="Valor"
          digits={valor}
          onDigitsChange={setValor}
          hint="Pode ser parcial: o resto continua em aberto."
        />
        <TextField
          label="Data do pagamento"
          type="date"
          lang="pt-BR"
          max={hoje}
          value={pagoEm}
          onChange={(e) => setPagoEm(e.target.value)}
        />
        <Select label="Conta financeira" value={contaEscolhida} onChange={(e) => setContaId(e.target.value)}>
          {financeiras.isPending ? <option value="">Carregando...</option> : null}
          {financeiras.data?.length === 0 && !financeiras.isError ? (
            <option value="">Nenhuma conta financeira</option>
          ) : null}
          {financeiras.data?.map((c) => (
            <option key={c.id} value={c.id}>
              {c.nome}
            </option>
          ))}
        </Select>
        {financeiras.isError ? (
          <p role="alert" className="f4-field-error">
            Não foi possível carregar as contas financeiras. Sem elas não dá para registrar o pagamento.
          </p>
        ) : null}
        <Select label="Pago com" value={metodo} onChange={(e) => setMetodo(e.target.value)}>
          {METODOS.map(([chave, nome]) => (
            <option key={chave} value={chave}>
              {nome}
            </option>
          ))}
        </Select>
      </div>
    </Janela>
  );
}

function Motivo({
  titulo,
  descricao,
  acao,
  enviar,
  onFechar,
}: {
  titulo: string;
  descricao: string;
  acao: string;
  enviar: (motivo: string) => Promise<Resposta>;
  onFechar: () => void;
}) {
  const [motivo, setMotivo] = useState("");
  return (
    <Janela
      titulo={titulo}
      descricao={descricao}
      acao={acao}
      perigo
      tamanho="sm"
      onFechar={onFechar}
      enviar={() => (motivo.trim().length < 3 ? "Diga o motivo." : enviar(motivo.trim()))}
    >
      <TextField
        label="Motivo"
        placeholder="Ex.: lançada em duplicidade"
        value={motivo}
        maxLength={200}
        autoFocus
        onChange={(e) => setMotivo(e.target.value)}
      />
    </Janela>
  );
}

function Editar({
  conta,
  categorias,
  onFechar,
}: {
  conta: Conta;
  categorias: readonly Categoria[];
  onFechar: () => void;
}) {
  const [campos, setCampos] = useState({
    descricao: conta.descricao,
    categoriaId: conta.categoriaId,
    valor: String(Number(conta.valorCentavos)),
    venceEm: conta.venceEm,
  });
  const mudar = (mudanca: Partial<typeof campos>) => setCampos((atuais) => ({ ...atuais, ...mudanca }));

  function enviar(): string | Promise<Resposta> {
    const centavos = Number(campos.valor);
    if (!(centavos > 0) || !campos.venceEm || !campos.categoriaId) {
      return "Informe a categoria, um valor maior que zero e o vencimento.";
    }

    return api.PUT("/financeiro/contas-a-pagar/{id}", {
      ...caminho(conta.id),
      body: {
        categoriaId: campos.categoriaId,
        valorCentavos: centavos,
        venceEm: campos.venceEm,
        versao: Number(conta.versao),
        descricao: campos.descricao.trim() || null,
      },
    });
  }

  return (
    <Janela
      titulo={`Editar: ${conta.descricao}`}
      descricao="Só enquanto não há pagamento."
      acao="Salvar"
      onFechar={onFechar}
      enviar={enviar}
    >
      <TextField
        label="Descrição"
        value={campos.descricao}
        maxLength={120}
        onChange={(e) => mudar({ descricao: e.target.value })}
      />
      <div className="cdp-campos">
        <Select label="Categoria" value={campos.categoriaId} onChange={(e) => mudar({ categoriaId: e.target.value })}>
          {categorias
            .filter((c) => c.ativo || c.id === conta.categoriaId)
            .map((c) => (
              <option key={c.id} value={c.id}>
                {c.nome}
              </option>
            ))}
        </Select>
        <MoneyField label="Valor" digits={campos.valor} onDigitsChange={(valor) => mudar({ valor })} />
        <TextField
          label="Vencimento"
          type="date"
          lang="pt-BR"
          value={campos.venceEm}
          onChange={(e) => mudar({ venceEm: e.target.value })}
        />
      </div>
    </Janela>
  );
}

type Partilha = components["schemas"]["ValorDoRateioDto"];

/** Splits the bill among the units, each share in percent; the shares must add up to 100%. */
function Ratear({ conta, onFechar }: { conta: Conta; onFechar: () => void }) {
  const unidades = useQuery({
    queryKey: ["financeiro", "unidades"],
    queryFn: async () => (await api.GET("/unidades")).data ?? [],
  });
  const atual = useQuery({
    queryKey: ["financeiro", "rateio", conta.id],
    queryFn: async () => (await api.GET("/financeiro/contas-a-pagar/{id}/rateio", caminho(conta.id))).data,
  });
  const [campos, setCampos] = useState<Record<string, string>>();
  const pronto = unidades.data && atual.isSuccess;
  const valores =
    campos ??
    Object.fromEntries(
      (atual.data?.partilhas ?? []).map((p: Partilha) => [p.unidadeDoRateioId, String(Number(p.percentualBp) / 100)]),
    );

  function enviar(): string | Promise<Resposta> {
    const partilhas = Object.entries(valores)
      .map(([unidadeId, v]) => ({
        unidadeDoRateioId: unidadeId,
        percentualBp: Math.round(Number(v.replace(",", ".")) * 100),
      }))
      .filter((p) => p.percentualBp > 0);
    if (partilhas.length === 0 || partilhas.reduce((s, p) => s + p.percentualBp, 0) !== 10000) {
      return "As partes precisam somar 100%.";
    }

    return api.PUT("/financeiro/contas-a-pagar/{id}/rateio", { ...caminho(conta.id), body: { partilhas } });
  }

  return (
    <Janela
      titulo={`Ratear: ${conta.descricao}`}
      descricao={`Divide ${formatBRL(Number(conta.valorCentavos))} entre as unidades. Some 100%.`}
      acao="Salvar rateio"
      tamanho="sm"
      onFechar={onFechar}
      enviar={enviar}
    >
      {pronto ? (
        unidades.data.map((u) => (
          <TextField
            key={u.id}
            label={`${u.nome} (%)`}
            inputMode="decimal"
            value={valores[u.id] ?? ""}
            onChange={(e) => setCampos({ ...valores, [u.id]: e.target.value })}
          />
        ))
      ) : (
        <Skeleton rows={2} label="Carregando as unidades" />
      )}
    </Janela>
  );
}

function Anexos({ conta, anexos, pode }: { conta: Conta; anexos: readonly Anexo[]; pode: boolean }) {
  const cache = useQueryClient();
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);

  async function anexar(arquivo: File | undefined) {
    if (!arquivo) {
      return;
    }

    const problema = problemaDoArquivo(arquivo);
    if (problema) {
      setFalha(problema);
      return;
    }

    setFalha(undefined);
    setEnviando(true);
    try {
      const { response, error } = await api.POST("/financeiro/contas-a-pagar/{id}/anexos", {
        ...caminho(conta.id),
        body: { nome: arquivo.name, conteudoBase64: await emBase64(arquivo) },
      });
      if (response.ok) {
        await cache.invalidateQueries({ queryKey: ["financeiro"] });
      } else {
        const codigo = (error as { codigo?: string } | undefined)?.codigo;
        setFalha(
          codigo === "anexos-demais"
            ? "A conta já tem 5 anexos."
            : "Não foi possível anexar. Use PDF, PNG ou JPEG de até 512 KB.",
        );
      }
    } catch {
      setFalha("Sem conexão. Tente de novo.");
    }

    setEnviando(false);
  }

  async function baixar(anexo: Anexo) {
    const { data: arquivo, response } = await api.GET("/financeiro/contas-a-pagar/{id}/anexos/{anexoId}", {
      params: { path: { id: conta.id, anexoId: anexo.id } },
      parseAs: "blob",
    });
    if (!response.ok || !arquivo) {
      setFalha("Não foi possível abrir o anexo.");
      return;
    }

    const endereco = URL.createObjectURL(arquivo as Blob);
    window.open(endereco, "_blank", "noopener");
    setTimeout(() => URL.revokeObjectURL(endereco), 60_000);
  }

  return (
    <SectionCard title="Anexos">
      {anexos.length === 0 ? (
        <p className="cdp-nota">Nenhum anexo.</p>
      ) : (
        <LogList label="Anexos">
          {anexos.map((a) => (
            <LogItem
              key={a.id}
              title={a.nome}
              detail={`${data.format(new Date(a.quando))} · ${Math.max(1, Math.round(Number(a.tamanho) / 1024))} KB`}
              end={
                <Button variant="ghost" size="sm" aria-label={`Abrir ${a.nome}`} onClick={() => void baixar(a)}>
                  Abrir
                </Button>
              }
            />
          ))}
        </LogList>
      )}
      {pode && anexos.length < 5 ? (
        <Arquivo
          label="Anexar boleto ou nota"
          hint="PDF, PNG ou JPEG de até 512 KB."
          carregando={enviando}
          erro={falha}
          onEscolher={(arquivo) => void anexar(arquivo)}
        />
      ) : falha ? (
        <p role="alert" className="f4-field-error">
          {falha}
        </p>
      ) : null}
    </SectionCard>
  );
}

function Pagamentos({
  pagamentos,
  podeEstornar,
  onEstornar,
}: {
  pagamentos: readonly Pagamento[];
  podeEstornar: boolean;
  onEstornar: (p: Pagamento) => void;
}) {
  return (
    <SectionCard title="Pagamentos" description="Um pagamento nunca é apagado: só estornado, e fica no histórico.">
      {pagamentos.length === 0 ? (
        <p className="cdp-nota">Nenhum pagamento ainda.</p>
      ) : (
        <LogList label="Pagamentos">
          {pagamentos.map((p) => (
            <LogItem
              key={p.id}
              title={
                <span className="fin-pagamento" data-estornado={p.estorno ? "" : undefined}>
                  <span className="f4-num fin-valor">{formatBRL(Number(p.valorCentavos))}</span>
                  {p.estorno ? <ToneBadge tone="neutral">Estornado</ToneBadge> : null}
                </span>
              }
              detail={
                <>
                  {dia(p.pagoEm)} · {nomeDoMetodo(p.metodo)} · {p.quem}
                  {p.estorno ? (
                    <>
                      <br />
                      Estornado por {p.estorno.quem} em {data.format(new Date(p.estorno.quando))}: {p.estorno.motivo}
                    </>
                  ) : null}
                </>
              }
              end={
                podeEstornar && !p.estorno ? (
                  <Button
                    variant="ghost"
                    size="sm"
                    aria-label={`Estornar pagamento de ${formatBRL(Number(p.valorCentavos))}`}
                    onClick={() => onEstornar(p)}
                  >
                    Estornar
                  </Button>
                ) : null
              }
            />
          ))}
        </LogList>
      )}
    </SectionCard>
  );
}

/** One bill in a window: its numbers, payments and files, and what the caller may do with it (pay, edit, reverse, cancel). */
export function DetalheDaConta({
  id,
  categorias,
  abrirEm,
  onFechar,
}: {
  id: string;
  categorias: readonly Categoria[];
  /** The window opens already on this action, and closing it closes everything (the "Pagar" of a row). */
  abrirEm?: "pagar";
  onFechar: () => void;
}) {
  const permissoes = usePermissoes();
  const [acao, setAcao] = useState<"pagar" | "editar" | "ratear" | "cancelar" | { estornar: Pagamento } | undefined>(
    abrirEm,
  );
  const consulta = useQuery({
    queryKey: ["financeiro", "conta", id],
    queryFn: async () => {
      const { data: detalhe } = await api.GET("/financeiro/contas-a-pagar/{id}", caminho(id));
      if (!detalhe) {
        throw new Error("conta");
      }

      return detalhe;
    },
  });
  const detalhe = consulta.data;
  const volta = () => (abrirEm ? onFechar() : setAcao(undefined));
  if (detalhe && acao) {
    const conta = detalhe.conta;
    if (acao === "pagar") {
      return <Pagar conta={conta} onFechar={volta} />;
    }

    if (acao === "editar") {
      return <Editar conta={conta} categorias={categorias} onFechar={volta} />;
    }

    if (acao === "ratear") {
      return <Ratear conta={conta} onFechar={volta} />;
    }

    if (acao === "cancelar") {
      return (
        <Motivo
          titulo={`Cancelar: ${conta.descricao}`}
          descricao="Sai das contas em aberto e fica no histórico como cancelada. Não apaga."
          acao="Cancelar conta"
          onFechar={volta}
          enviar={(motivo) =>
            api.POST("/financeiro/contas-a-pagar/{id}/cancelamento", { ...caminho(id), body: { motivo } })
          }
        />
      );
    }

    return (
      <Motivo
        titulo={`Estornar pagamento de ${formatBRL(Number(acao.estornar.valorCentavos))}`}
        descricao="O valor volta a ficar em aberto na conta. O pagamento continua no histórico."
        acao="Confirmar estorno"
        onFechar={volta}
        enviar={(motivo) =>
          api.POST("/financeiro/contas-a-pagar/{id}/pagamentos/{pagamentoId}/estorno", {
            params: { path: { id, pagamentoId: acao.estornar.id } },
            body: { motivo },
          })
        }
      />
    );
  }

  const conta = detalhe?.conta;
  const aberta = conta ? emAberto(conta) : false;
  const semPagamento = conta ? Number(conta.pagoCentavos) === 0 : false;
  const situacao = conta ? situacaoDaConta(conta, hojeIso()) : null;
  const pagos = detalhe?.pagamentos.filter((p) => !p.estorno).length ?? 0;
  return (
    <BottomSheet
      open
      size="md"
      onOpenChange={(abre) => !abre && onFechar()}
      title={conta?.descricao || "Conta a pagar"}
      description={conta ? `${conta.categoria} · vence em ${dia(conta.venceEm)}` : undefined}
      headerEnd={situacao ? <ToneBadge tone={situacao.tom}>{situacao.texto}</ToneBadge> : undefined}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Fechar
          </Button>
          {conta && aberta && semPagamento && permissoes.pode("conta-pagar:cancelar") ? (
            <Button variant="danger" onClick={() => setAcao("cancelar")}>
              Cancelar conta
            </Button>
          ) : null}
          {conta && aberta && permissoes.pode("conta-pagar:editar") ? (
            <Button variant="secondary" onClick={() => setAcao("ratear")}>
              Ratear
            </Button>
          ) : null}
          {conta && aberta && semPagamento && permissoes.pode("conta-pagar:editar") ? (
            <Button variant="secondary" onClick={() => setAcao("editar")}>
              Editar
            </Button>
          ) : null}
          {conta && aberta && permissoes.pode("conta-pagar:pagar") ? (
            <Button onClick={() => setAcao("pagar")}>{pagos > 0 ? "Pagar o restante" : "Pagar"}</Button>
          ) : null}
        </>
      }
    >
      {consulta.isPending ? <Skeleton rows={4} label="Carregando a conta" /> : null}
      {consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível abrir a conta.
        </Notice>
      ) : null}
      {detalhe && conta ? (
        <div className="fin-conta">
          <p>
            {Number(conta.parcelas) > 1 ? <Tag>{`Parcela ${conta.parcela}/${conta.parcelas}`}</Tag> : null}{" "}
            {conta.tipo === "mensal" ? <Tag>Todo mês</Tag> : null}
          </p>
          <KeyValue
            items={[
              { label: "Valor", value: formatBRL(Number(conta.valorCentavos)) },
              { label: "Pago", value: formatBRL(Number(conta.pagoCentavos)) },
              { label: "Falta pagar", value: formatBRL(Number(conta.saldoCentavos)) },
              { label: "Vencimento", value: dia(conta.venceEm) },
              { label: "Categoria", value: conta.categoria },
            ]}
          />
          {conta.motivoDoCancelamento ? <p>Cancelada: {conta.motivoDoCancelamento}</p> : null}
          {aberta && !permissoes.pode("conta-pagar:pagar") ? (
            <p className="cdp-nota">Seu perfil não paga contas: quem tem a permissão de pagar registra o pagamento.</p>
          ) : null}
          <Pagamentos
            pagamentos={detalhe.pagamentos}
            podeEstornar={permissoes.pode("conta-pagar:estornar") && conta.situacao !== "cancelada"}
            onEstornar={(p) => setAcao({ estornar: p })}
          />
          <Anexos
            conta={conta}
            anexos={detalhe.anexos}
            pode={permissoes.pode("conta-pagar:editar") && conta.situacao !== "cancelada"}
          />
        </div>
      ) : null}
    </BottomSheet>
  );
}
