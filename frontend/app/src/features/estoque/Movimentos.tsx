import {
  BottomSheet,
  Button,
  formatBRL,
  LogItem,
  LogList,
  MoneyField,
  Notice,
  Select,
  Skeleton,
  StatCard,
  StatGrid,
  TextField,
} from "@flow4tech/design-system";
import { useInfiniteQuery, useQueryClient } from "@tanstack/react-query";
import { type FormEvent, useId, useRef, useState } from "react";
import { uuidv7 } from "../comandas/uuid";
import { api } from "../sessao/sessao";
import {
  comSinal,
  emEstoque,
  type Insumo,
  lerQuantidade,
  MOTIVOS_DE_ENTRADA,
  type Movimento,
  medidasDe,
  TIPOS,
} from "./logica";

const MENSAGENS: Record<string, string> = {
  invalido: "Confira a quantidade (até 3 casas) e o motivo.",
  "insumo-inativo": "Este insumo está inativo.",
  "sem-controle": "Este insumo não controla estoque.",
  "ja-estornado": "Esta movimentação já foi estornada.",
  "nao-estornavel": "Esta movimentação não pode ser estornada por aqui.",
  "ja-devolvido": "Este item já voltou ao estoque.",
  "saldo-insuficiente": "Saldo insuficiente nesta unidade.",
  "sem-ficha": "Este produto não tem ficha técnica.",
};

function mensagemDe(status: number, erro: unknown): string {
  if (status === 403) {
    return "Você não tem permissão para isso.";
  }

  const codigo = (erro as { codigo?: string } | undefined)?.codigo;
  return (codigo && MENSAGENS[codigo]) || "Não foi possível registrar. Tente de novo.";
}

const quando = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });

function useExtrato(insumoId: string) {
  return useInfiniteQuery({
    queryKey: ["estoque", "movimentos", insumoId],
    initialPageParam: null as number | null,
    queryFn: async ({ pageParam }) => {
      const { data } = await api.GET("/estoque/insumos/{id}/movimentos", {
        params: { path: { id: insumoId }, query: pageParam === null ? {} : { antes: pageParam } },
      });
      if (!data) {
        throw new Error("movimentos");
      }

      return data;
    },
    getNextPageParam: (pagina) => (pagina.proxima === null ? undefined : Number(pagina.proxima)),
  });
}

function Lista({
  insumo,
  movimentos,
  onEstornar,
  pode,
}: {
  insumo: Insumo;
  movimentos: readonly Movimento[];
  onEstornar?: ((movimento: Movimento) => void) | undefined;
  pode?: ((permissao: string) => boolean) | undefined;
}) {
  return (
    <LogList label="Movimentações">
      {movimentos.map((m) => {
        const nome = TIPOS[m.tipo] ?? m.tipo;
        const variacao = comSinal(Number(m.quantidade), insumo.unidadeBase, true);
        const quandoFoi = quando.format(new Date(m.quando));
        // A manual entry is reversed here; a sale is undone by giving its comanda line back.
        const devolve = m.tipo.startsWith("saida-") && m.itemDeComandaId !== null;
        // A loss and a consumption are reversed whole, with every item they took.
        const permissao =
          m.tipo === "saida-consumo" ? "estoque:consumo-interno-estornar" : "estoque:estornar-movimento";
        const estornavel =
          (m.tipo === "entrada-manual" || devolve || m.baixaId !== null) && !m.estornadoPorId && pode?.(permissao);
        const acao = devolve ? "Devolver" : "Estornar";
        return (
          <LogItem
            key={m.id}
            title={
              <span className="f4-num">
                {nome} · {variacao}
                {m.estornadoPorId ? " · estornada" : ""}
              </span>
            }
            detail={`${quandoFoi} · ${m.quem} · ${m.motivo} · saldo após ${comSinal(Number(m.saldoQuantidade), insumo.unidadeBase)}`}
            end={
              <span className="est-fim">
                {m.valorCentavos === null ? null : (
                  <span className="f4-num">{formatBRL(Math.abs(Number(m.valorCentavos)))}</span>
                )}
                {onEstornar && estornavel ? (
                  <Button
                    variant="ghost"
                    size="sm"
                    aria-label={`${acao} ${nome} de ${quandoFoi}`}
                    onClick={() => onEstornar(m)}
                  >
                    {acao}
                  </Button>
                ) : null}
              </span>
            }
          />
        );
      })}
    </LogList>
  );
}

/** Balance, reserved, available, cost (for who may see it) and the last movements. */
export function Resumo({ insumo }: { insumo: Insumo }) {
  const extrato = useExtrato(insumo.id);
  const ultimas = extrato.data?.pages[0]?.movimentos.slice(0, 4) ?? [];
  const parte = (valor: number | string | undefined) => comSinal(Number(valor ?? 0), insumo.unidadeBase);
  return (
    <>
      {insumo.saldo?.divergente ? (
        <Notice tone="error">O saldo não confere com a soma das movimentações.</Notice>
      ) : null}
      <StatGrid label="Saldo">
        <StatCard label="Em estoque" value={emEstoque(insumo)} />
        <StatCard label="Reservado" value={parte(insumo.saldo?.reservado)} />
        <StatCard label="Disponível" value={parte(insumo.saldo?.disponivel)} />
        {insumo.custo ? (
          <StatCard
            label="Custo médio"
            value={formatBRL(Number(insumo.custo.custoMedioCentavos))}
            note={`por ${insumo.custo.custoMedioPor} · valor ${formatBRL(Number(insumo.custo.valorEmEstoqueCentavos))}`}
          />
        ) : null}
      </StatGrid>
      <h3 className="est-titulo">Últimas movimentações</h3>
      {ultimas.length > 0 ? (
        <Lista insumo={insumo} movimentos={ultimas} />
      ) : (
        <p className="f4-field-hint">{extrato.isPending ? "Carregando." : "Nenhuma."}</p>
      )}
    </>
  );
}

export function Extrato({
  insumo,
  onEstornar,
  pode,
}: {
  insumo: Insumo;
  onEstornar: (movimento: Movimento) => void;
  pode: (permissao: string) => boolean;
}) {
  const extrato = useExtrato(insumo.id);
  if (extrato.isPending) {
    return <Skeleton rows={4} label="Carregando o extrato" />;
  }

  if (!extrato.data) {
    return <Notice tone="error">Não foi possível carregar o extrato.</Notice>;
  }

  const movimentos = extrato.data.pages.flatMap((p) => p.movimentos);
  return movimentos.length === 0 ? (
    <p className="f4-field-hint">Nenhuma movimentação nesta unidade.</p>
  ) : (
    <>
      <p className="f4-field-hint">Nada é apagado: correção é um estorno com motivo.</p>
      <Lista insumo={insumo} movimentos={movimentos} onEstornar={onEstornar} pode={pode} />
      {extrato.hasNextPage ? (
        <Button
          variant="secondary"
          size="sm"
          loading={extrato.isFetchingNextPage}
          onClick={() => void extrato.fetchNextPage()}
        >
          Ver mais antigas
        </Button>
      ) : null}
    </>
  );
}

/** Sends one movement. The key stays the same while nothing typed changes, so trying again after a lost answer never doubles it. */
export function useEnvio(onMudou: () => void, onFechar: () => void) {
  const cache = useQueryClient();
  const chave = useRef(uuidv7());
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);
  return {
    falha,
    enviando,
    recusar: setFalha,
    mudou: () => {
      chave.current = uuidv7();
    },
    enviar: async (fazer: (chave: string) => Promise<{ error?: unknown; response: Response }>) => {
      setFalha(undefined);
      setEnviando(true);
      try {
        const { error, response } = await fazer(chave.current);
        if (response.ok) {
          await cache.invalidateQueries({ queryKey: ["estoque", "movimentos"] });
          onMudou();
          onFechar();
          return;
        }

        setFalha(mensagemDe(response.status, error));
      } catch {
        setFalha("Sem conexão. Tente de novo.");
      }

      setEnviando(false);
    },
  };
}

interface Props {
  insumo: Insumo;
  onFechar: () => void;
  onMudou: () => void;
}

export function EntradaSheet({ insumo, onFechar, onMudou }: Props) {
  const id = useId();
  const medidas = [...medidasDe(insumo.unidadeBase), ...insumo.embalagens.map((e) => e.nome)];
  const [quantia, setQuantia] = useState("");
  const [medida, setMedida] = useState(medidas[0] as string);
  const [motivo, setMotivo] = useState("");
  const [observacao, setObservacao] = useState("");
  const [valor, setValor] = useState("");
  const envio = useEnvio(onMudou, onFechar);
  const mudar = (guardar: (texto: string) => void) => (texto: string) => {
    envio.mudou();
    guardar(texto);
  };

  function registrar(evento: FormEvent) {
    evento.preventDefault();
    const lida = lerQuantidade(quantia);
    if (lida === null || motivo === "") {
      envio.recusar("Informe a quantidade e escolha o motivo.");
      return;
    }

    void envio.enviar((chave) =>
      api.POST("/estoque/insumos/{id}/entradas", {
        params: { path: { id: insumo.id } },
        body: {
          quantidade: lida,
          medida,
          motivo: observacao.trim() ? `${motivo}, ${observacao.trim()}` : motivo,
          valorTotalCentavos: valor === "" ? null : Number(valor),
          chave,
        },
      }),
    );
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      title="Entrada manual"
      description={insumo.nome}
      error={envio.falha}
      loading={envio.enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button type="submit" form={id} loading={envio.enviando}>
            Registrar
          </Button>
        </>
      }
    >
      <form id={id} onSubmit={registrar} noValidate className="est-campos">
        <div className="cdp-campos">
          <TextField
            label="Quantidade"
            inputMode="decimal"
            value={quantia}
            onChange={(e) => mudar(setQuantia)(e.target.value)}
          />
          <Select label="Medida" value={medida} onChange={(e) => mudar(setMedida)(e.target.value)}>
            {medidas.map((m) => (
              <option key={m} value={m}>
                {m}
              </option>
            ))}
          </Select>
          <Select label="Motivo" value={motivo} onChange={(e) => mudar(setMotivo)(e.target.value)}>
            <option value="">Escolha</option>
            {MOTIVOS_DE_ENTRADA.map((m) => (
              <option key={m} value={m}>
                {m}
              </option>
            ))}
          </Select>
          <TextField
            label="Observação"
            hint="Opcional"
            maxLength={150}
            value={observacao}
            onChange={(e) => mudar(setObservacao)(e.target.value)}
          />
          <MoneyField label="Valor total pago" hint="Opcional" digits={valor} onDigitsChange={mudar(setValor)} />
        </div>
      </form>
    </BottomSheet>
  );
}

export function EstornoSheet({ insumo, movimento, onFechar, onMudou }: Props & { movimento: Movimento }) {
  const id = useId();
  const [motivo, setMotivo] = useState("");
  const envio = useEnvio(onMudou, onFechar);
  const item = movimento.tipo.startsWith("saida-") ? movimento.itemDeComandaId : null;
  const acao = item ? "Devolver" : "Estornar";

  function estornar(evento: FormEvent) {
    evento.preventDefault();
    if (motivo.trim().length < 3) {
      envio.recusar(item ? "Informe o motivo da devolução." : "Informe o motivo do estorno.");
      return;
    }

    const baixa = movimento.baixaId;
    void envio.enviar((chave) => {
      if (baixa) {
        return api.POST("/estoque/baixas/{id}/estorno", {
          params: { path: { id: baixa } },
          body: { motivo: motivo.trim(), chave },
        });
      }

      return item
        ? api.POST("/comandas/itens/{itemId}/devolver-estoque", {
            params: { path: { itemId: item } },
            body: { motivo: motivo.trim() },
          })
        : api.POST("/estoque/insumos/{id}/movimentos/{movimentoId}/estorno", {
            params: { path: { id: insumo.id, movimentoId: movimento.id } },
            body: { motivo: motivo.trim(), chave },
          });
    });
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      dialogo
      title={item ? "Devolver ao estoque" : "Estornar movimentação"}
      description={`${insumo.nome}, ${comSinal(Number(movimento.quantidade), insumo.unidadeBase, true)}`}
      error={envio.falha}
      loading={envio.enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button type="submit" form={id} loading={envio.enviando}>
            {acao}
          </Button>
        </>
      }
    >
      <form id={id} onSubmit={estornar} noValidate>
        {item ? <p className="f4-field-hint">Volta tudo o que este item consumiu. A conta não muda.</p> : null}
        {movimento.baixaId ? <p className="f4-field-hint">Volta tudo o que este registro tirou do estoque.</p> : null}
        <TextField
          label="Motivo"
          value={motivo}
          maxLength={200}
          onChange={(e) => {
            envio.mudou();
            setMotivo(e.target.value);
          }}
        />
      </form>
    </BottomSheet>
  );
}
