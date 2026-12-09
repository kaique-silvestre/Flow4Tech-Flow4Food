import { BottomSheet, Button, LogItem, LogList, MoneyField, Switch, TextField } from "@flow4tech/design-system";
import { useRef, useState } from "react";
import { uuidv7 } from "../comandas/uuid";
import { lerQuantidade, quantidade } from "../estoque/logica";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { type Compra, data, dia, reais, SITUACOES, TIPOS } from "./formatos";
import { Janela } from "./Janela";

/** What is still to come of a line, in the measure it was bought in. */
function falta(item: Compra["itens"][number]) {
  const base = Number(item.quantidadeNaBase);
  const resto = Math.max(0, base - Number(item.quantidadeRecebidaNaBase));
  return Math.round((resto * Number(item.quantidade) * 1000) / base) / 1000;
}

function Receber({ compra, onFechar }: { compra: Compra; onFechar: () => void }) {
  const permissoes = usePermissoes();
  const [linhas, setLinhas] = useState(() =>
    compra.itens.map((i) => ({ quantia: falta(i) === 0 ? "" : String(falta(i)).replace(".", ","), valor: "" })),
  );
  const [encerrar, setEncerrar] = useState(false);
  const [observacao, setObservacao] = useState("");
  // The same key while nothing typed changes, so trying again after a lost answer never receives twice.
  const chave = useRef(uuidv7());
  const mudar = (qual: number, mudanca: { quantia?: string; valor?: string }) => {
    chave.current = uuidv7();
    setLinhas((atuais) => atuais.map((l, n) => (n === qual ? { ...l, ...mudanca } : l)));
  };

  function enviar() {
    const preenchidas = linhas
      .map((l, n) => ({ ...l, linha: Number(compra.itens[n]!.linha) }))
      .filter((l) => l.quantia.trim() !== "");
    const itens = preenchidas.map((l) => ({
      linha: l.linha,
      quantidade: lerQuantidade(l.quantia),
      valorTotalCentavos: l.valor === "" ? null : Number(l.valor),
    }));
    if (itens.some((i) => i.quantidade === null)) {
      return "Confira as quantidades (até 3 casas). Deixe vazio o que não chegou.";
    }

    if (itens.length === 0 && !encerrar) {
      return "Informe o que chegou.";
    }

    return api.POST("/compras/{id}/recebimentos", {
      params: { path: { id: compra.id } },
      body: {
        chave: chave.current,
        itens: itens as { linha: number; quantidade: number; valorTotalCentavos: number | null }[],
        observacao: observacao.trim() || null,
        encerrar,
      },
    });
  }

  return (
    <Janela titulo={`Receber compra #${compra.numero}`} acao="Dar entrada" onFechar={onFechar} enviar={enviar}>
      {compra.itens.map((i, n) => (
        <div key={Number(i.linha)} className="est-embalagem">
          <TextField
            label={`Chegou de ${i.insumo} (${i.medida ?? i.unidadeBase})`}
            inputMode="decimal"
            value={linhas[n]!.quantia}
            onChange={(e) => mudar(n, { quantia: e.target.value })}
          />
          {permissoes.pode("compra:ver-precos") ? (
            <MoneyField
              label={`Valor cobrado de ${i.insumo} (opcional)`}
              digits={linhas[n]!.valor}
              onDigitsChange={(valor) => mudar(n, { valor })}
            />
          ) : null}
        </div>
      ))}
      <Switch
        label="Não vem mais nada"
        checked={encerrar}
        onCheckedChange={(marcado) => {
          chave.current = uuidv7();
          setEncerrar(marcado);
        }}
      />
      <TextField
        label="Observação da divergência"
        value={observacao}
        maxLength={200}
        onChange={(e) => {
          chave.current = uuidv7();
          setObservacao(e.target.value);
        }}
      />
      <p className="f4-field-hint">
        Sem digitar o valor cobrado, vale o preço combinado. A observação é obrigatória se veio a mais ou se vai faltar.
      </p>
    </Janela>
  );
}

function Motivo({ compra, estorna, onFechar }: { compra: Compra; estorna: boolean; onFechar: () => void }) {
  const [motivo, setMotivo] = useState("");

  function enviar() {
    if (motivo.trim().length < 3) {
      return "Diga o motivo.";
    }

    const pedido = { params: { path: { id: compra.id } }, body: { motivo: motivo.trim() } };
    return estorna ? api.POST("/compras/{id}/estorno", pedido) : api.POST("/compras/{id}/cancelamento", pedido);
  }

  return (
    <Janela
      titulo={`${estorna ? "Estornar" : "Cancelar"} compra #${compra.numero}`}
      acao={estorna ? "Confirmar estorno" : "Confirmar cancelamento"}
      onFechar={onFechar}
      enviar={enviar}
    >
      <TextField label="Motivo" value={motivo} maxLength={200} onChange={(e) => setMotivo(e.target.value)} />
      {estorna ? <p className="f4-field-hint">O estorno tira do estoque o que entrou e desfaz o custo médio.</p> : null}
    </Janela>
  );
}

export function Detalhe({ compra, onFechar }: { compra: Compra; onFechar: () => void }) {
  const permissoes = usePermissoes();
  const [acao, setAcao] = useState<"receber" | "cancelar" | "estornar">();
  if (acao === "receber") {
    return <Receber compra={compra} onFechar={onFechar} />;
  }

  if (acao) {
    return <Motivo compra={compra} estorna={acao === "estornar"} onFechar={onFechar} />;
  }

  const aberta = compra.situacao === "aguardando" || compra.situacao === "parcial";
  const entrou = compra.situacao === "parcial" || compra.situacao === "recebida";
  const cancela = permissoes.pode("compra:cancelar");
  const quando = [
    `${compra.fornecedor} · ${TIPOS[compra.tipo]}, ${SITUACOES[compra.situacao]?.toLowerCase()}`,
    `registrada em ${data.format(new Date(compra.quando))} por ${compra.quem}`,
    compra.previstoPara ? `entrega prevista ${data.format(new Date(compra.previstoPara))}` : null,
    compra.venceEm ? `vence em ${dia(compra.venceEm)}` : null,
  ];

  return (
    <BottomSheet
      open
      onOpenChange={(abre) => !abre && onFechar()}
      title={`Compra #${compra.numero}`}
      description={quando.filter(Boolean).join(" · ")}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Fechar
          </Button>
          {cancela && compra.situacao === "aguardando" ? (
            <Button variant="danger" onClick={() => setAcao("cancelar")}>
              Cancelar compra
            </Button>
          ) : null}
          {cancela && entrou ? (
            <Button variant="danger" onClick={() => setAcao("estornar")}>
              Estornar compra
            </Button>
          ) : null}
          {aberta && permissoes.pode("compra:receber") ? (
            <Button onClick={() => setAcao("receber")}>Receber</Button>
          ) : null}
        </>
      }
    >
      <LogList label="Itens da compra">
        {compra.itens.map((i) => (
          <LogItem
            key={Number(i.linha)}
            title={i.insumo}
            detail={[
              quantidade(Number(i.quantidadeNaBase), i.unidadeBase),
              Number(i.quantidadeRecebidaNaBase) === Number(i.quantidadeNaBase)
                ? null
                : `recebido ${quantidade(Number(i.quantidadeRecebidaNaBase), i.unidadeBase)}`,
              i.entrouNoEstoque || Number(i.quantidadeRecebidaNaBase) === 0 ? null : "sem controle de estoque",
            ]
              .filter(Boolean)
              .join(" · ")}
            end={<span className="f4-num">{reais(i.valorTotalCentavos)}</span>}
          />
        ))}
      </LogList>
      {compra.totalCentavos === null ? null : <p className="f4-num">Total {reais(compra.totalCentavos)}</p>}
      {compra.recebidoCentavos === null || compra.recebidoCentavos === compra.totalCentavos ? null : (
        <p className="f4-num">Recebido {reais(compra.recebidoCentavos)}</p>
      )}
      {compra.recebimentos.length > 0 ? (
        <LogList label="Recebimentos">
          {compra.recebimentos.map((r) => (
            <LogItem
              key={r.quando}
              title={`${data.format(new Date(r.quando))} · ${r.quem}`}
              detail={r.observacao ?? (r.encerrou ? "Encerrada" : "Sem observação")}
            />
          ))}
        </LogList>
      ) : null}
      {compra.motivoDoFim ? <p>Motivo: {compra.motivoDoFim}</p> : null}
    </BottomSheet>
  );
}
