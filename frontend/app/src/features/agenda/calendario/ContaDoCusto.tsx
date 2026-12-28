import { Button, formatBRL, Notice, Select, Skeleton, TextField, ToneBadge } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { hojeIso, situacaoDaConta } from "../../financeiro/logica";
import { api } from "../../sessao/sessao";
import { aPagar, type Custo, type Financeiro, gerarConta } from "./financeiro";

/** What an act is almost always booked as; the person may choose another one. */
const CATEGORIA_SUGERIDA = "Terceiros";

/** The bill of a cost as it is in Financeiro now, in words. */
export function SituacaoDaContaDoCusto({ custo }: { custo: Custo }) {
  if (custo.conta) {
    const { tom, texto } = situacaoDaConta(custo.conta, hojeIso());
    return (
      <span className="cal-fin-situacao">
        Conta a pagar de {formatBRL(Number(custo.conta.valorCentavos))} <ToneBadge tone={tom}>{texto}</ToneBadge>
      </span>
    );
  }

  return custo.contaGerada ? <span className="cal-fin-situacao">Conta a pagar já gerada.</span> : null;
}

interface Props {
  itemId: string;
  /** The original date of the occurrence when the event repeats. */
  data: string | null;
  /** The day of the event: the due date offered, unless it has passed. */
  dia: string;
  custo: Custo;
  /** The row was changed and not saved: the bill would not be of the amount on the screen. */
  mudou: boolean;
  podeGerar: boolean;
  onGerada: (financeiro: Financeiro) => void;
  onReler: () => void;
}

/** One cost turned into a bill to pay (F4-0362): the due date and the category come filled in, so it is two touches. */
export function ContaDoCusto({ itemId, data, dia, custo, mudou, podeGerar, onGerada, onReler }: Props) {
  const [aberto, setAberto] = useState(false);
  const oferece = podeGerar && !custo.contaGerada && aPagar(custo) > 0;
  return (
    <div className="cal-fin-conta">
      <SituacaoDaContaDoCusto custo={custo} />
      {!oferece ? null : mudou ? (
        <p className="cal-nota">Salve os valores para gerar a conta a pagar.</p>
      ) : aberto ? (
        <Gerar
          itemId={itemId}
          data={data}
          dia={dia}
          custo={custo}
          onFechar={() => setAberto(false)}
          onGerada={(financeiro) => {
            setAberto(false);
            onGerada(financeiro);
          }}
          onReler={onReler}
        />
      ) : (
        <Button variant="secondary" size="sm" onClick={() => setAberto(true)}>
          {custo.conta ? "Gerar outra conta a pagar" : "Gerar conta a pagar"}
        </Button>
      )}
    </div>
  );
}

function Gerar({
  itemId,
  data,
  dia,
  custo,
  onFechar,
  onGerada,
  onReler,
}: Pick<Props, "itemId" | "data" | "dia" | "custo" | "onGerada" | "onReler"> & { onFechar: () => void }) {
  const cache = useQueryClient();
  const hoje = hojeIso();
  const [venceEm, setVenceEm] = useState(dia > hoje ? dia : hoje);
  const [escolhida, setEscolhida] = useState<string>();
  const [cobrar, setCobrar] = useState(false);
  const [enviando, setEnviando] = useState(false);
  const [falha, setFalha] = useState<{ mensagem: string; desatualizado: boolean } | null>(null);
  const categorias = useQuery({
    queryKey: ["financeiro", "categorias"],
    queryFn: async () => {
      const { data: lista } = await api.GET("/financeiro/categorias");
      if (!lista) {
        throw new Error("categorias");
      }

      return lista;
    },
  });
  const ativas = (categorias.data ?? []).filter((c) => c.ativo);
  const categoriaId = escolhida ?? ativas.find((c) => c.nome === CATEGORIA_SUGERIDA)?.id ?? "";

  async function gerar() {
    if (enviando) {
      return;
    }

    if (venceEm === "" || categoriaId === "") {
      setCobrar(true);
      return;
    }

    setEnviando(true);
    setFalha(null);
    const resposta = await gerarConta(itemId, {
      data,
      custoId: custo.id,
      valorCentavos: aPagar(custo),
      venceEm,
      categoriaId,
    });
    setEnviando(false);
    if (!resposta.ok) {
      setFalha(resposta);
      return;
    }

    // The bill shows in Financeiro and among the payments of the calendar.
    void cache.invalidateQueries({ queryKey: ["financeiro"] });
    void cache.invalidateQueries({ predicate: ({ queryKey }) => queryKey.includes("sistema") });
    onGerada(resposta.financeiro);
  }

  return (
    <fieldset className="cal-fin-gerar" disabled={enviando}>
      <legend>Conta a pagar de {formatBRL(aPagar(custo))}</legend>
      {categorias.isPending ? <Skeleton rows={2} label="Carregando as categorias" /> : null}
      {categorias.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" size="sm" onClick={() => void categorias.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as categorias.
        </Notice>
      ) : null}
      {categorias.data ? (
        <div className="cal-fin-par">
          <TextField
            label="Vencimento"
            type="date"
            lang="pt-BR"
            autoFocus
            value={venceEm}
            error={cobrar && venceEm === "" ? "Escolha o vencimento." : undefined}
            onChange={(e) => setVenceEm(e.target.value)}
            onKeyDown={(e) => {
              // Enter here is about this bill, not about saving the whole form around it.
              if (e.key === "Enter") {
                e.preventDefault();
                void gerar();
              }
            }}
          />
          <Select
            label="Categoria"
            value={categoriaId}
            error={cobrar && categoriaId === "" ? "Escolha a categoria." : undefined}
            onChange={(e) => setEscolhida(e.target.value)}
          >
            <option value="">Escolha</option>
            {ativas.map((c) => (
              <option key={c.id} value={c.id}>
                {c.nome}
              </option>
            ))}
          </Select>
        </div>
      ) : null}
      {falha ? (
        <Notice
          tone="error"
          {...(falha.desatualizado
            ? {
                action: (
                  <Button variant="secondary" size="sm" onClick={onReler}>
                    Ver os valores atuais
                  </Button>
                ),
              }
            : {})}
        >
          {falha.mensagem}
        </Notice>
      ) : null}
      <div className="cal-fin-acoes">
        <Button variant="secondary" size="sm" onClick={onFechar}>
          Cancelar
        </Button>
        <Button size="sm" loading={enviando} disabled={!categorias.data} onClick={() => void gerar()}>
          Gerar conta
        </Button>
      </div>
    </fieldset>
  );
}
