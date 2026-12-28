import { BottomSheet, Button, LogItem, LogList, MoneyField, Notice, Switch, TextField } from "@flow4tech/design-system";
import { useRef, useState } from "react";
import { uuidv7 } from "../comandas/uuid";
import { type Insumo, lerQuantidade, quantidade } from "../estoque/logica";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import {
  type Compra,
  data,
  dia,
  type Fornecedor,
  nome,
  previstoDe,
  reais,
  situacaoDe,
  sugestao,
  TIPOS,
} from "./formatos";
import { Janela, useEnvio } from "./Janela";
import { BotaoDoPdf } from "./PdfDoPedido";
import { Pedido } from "./Pedido";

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
        versao: Number(compra.versao),
      },
    });
  }

  return (
    <Janela titulo={`Receber ${nome(compra).toLowerCase()}`} acao="Dar entrada" onFechar={onFechar} enviar={enviar}>
      {compra.itens.map((i, n) => (
        <div key={Number(i.linha)} className="est-embalagem">
          <TextField
            label={`Chegou de ${i.insumo} (${i.medida ?? i.unidadeBase})`}
            hint={
              compra.pedido
                ? `Pedido: ${Number(i.quantidade).toLocaleString("pt-BR")} ${i.medida ?? i.unidadeBase}`
                : undefined
            }
            inputMode="decimal"
            value={linhas[n]!.quantia}
            onChange={(e) => mudar(n, { quantia: e.target.value })}
          />
          {i.semPreco || permissoes.pode("compra:ver-precos") ? (
            <MoneyField
              label={`Valor cobrado de ${i.insumo}${i.semPreco ? "" : " (opcional)"}`}
              hint={
                !compra.pedido
                  ? undefined
                  : i.semPreco
                    ? "Sem preço no pedido"
                    : `Combinado: ${reais(i.valorTotalCentavos)}`
              }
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
      titulo={`${estorna ? "Estornar" : "Cancelar"} ${nome(compra).toLowerCase()}`}
      acao={estorna ? "Confirmar estorno" : "Confirmar cancelamento"}
      onFechar={onFechar}
      enviar={enviar}
    >
      <TextField label="Motivo" value={motivo} maxLength={200} onChange={(e) => setMotivo(e.target.value)} />
      {estorna ? <p className="f4-field-hint">O estorno tira do estoque o que entrou e desfaz o custo médio.</p> : null}
    </Janela>
  );
}

/** What to do with the order now, in one sentence. */
function proximoPasso(compra: Compra) {
  if (compra.situacao === "rascunho") {
    return compra.enviadoEm
      ? "O pedido mudou depois de enviado: o fornecedor ainda tem a versão antiga. Envie de novo e marque aqui."
      : "Ainda é um rascunho. Mande o PDF ao fornecedor e marque como enviado.";
  }

  return compra.situacao !== "aguardando"
    ? null
    : compra.pedido === "confirmado"
      ? "O fornecedor confirmou. Quando chegar, toque em Receber."
      : "O fornecedor já tem o pedido. Quando chegar, toque em Receber.";
}

export function Detalhe({
  compra,
  fornecedores,
  insumos,
  onMudou,
  onFechar,
}: {
  compra: Compra;
  fornecedores: readonly Fornecedor[];
  insumos: readonly Insumo[];
  /** The order changed and stays open. */
  onMudou: (compra: Compra) => void;
  onFechar: () => void;
}) {
  const permissoes = usePermissoes();
  const [acao, setAcao] = useState<"receber" | "cancelar" | "estornar" | "editar" | "descartar">();
  /** The version whose PDF left the app: only the person knows whether it reached the supplier. */
  const [entregue, setEntregue] = useState<Compra["versao"]>();
  const pergunta = entregue === compra.versao;
  const { falha, enviando, mandar } = useEnvio(onMudou);
  const versao = { params: { path: { id: compra.id } }, body: { versao: Number(compra.versao) } };
  if (acao === "receber") {
    return <Receber compra={compra} onFechar={onFechar} />;
  }

  if (acao === "editar") {
    return (
      <Pedido
        compra={compra}
        fornecedores={fornecedores}
        insumos={insumos}
        onFechar={() => setAcao(undefined)}
        onFeito={(mudada) => {
          setAcao(undefined);
          onMudou(mudada);
        }}
      />
    );
  }

  if (acao === "descartar") {
    return (
      <Janela
        titulo={`Descartar ${nome(compra).toLowerCase()}`}
        acao="Descartar rascunho"
        onFechar={onFechar}
        enviar={() => api.POST("/compras/{id}/pedido/descarte", versao)}
      >
        <p>O fornecedor não recebeu este pedido. Os itens voltam para a lista do que pedir.</p>
      </Janela>
    );
  }

  if (acao) {
    return <Motivo compra={compra} estorna={acao === "estornar"} onFechar={onFechar} />;
  }

  const aberta = compra.situacao === "aguardando" || compra.situacao === "parcial";
  const entrou = compra.situacao === "parcial" || compra.situacao === "recebida";
  const cancela = permissoes.pode("compra:cancelar");
  const rascunho = compra.situacao === "rascunho";
  const muda = !!compra.pedido && (rascunho || compra.situacao === "aguardando");
  const escreve = muda && permissoes.pode("pedido-compra:criar");
  const envia = muda && permissoes.pode("pedido-compra:enviar");
  const marcarEnviado = () => void mandar(api.POST("/compras/{id}/pedido/envio", versao));
  const passo = compra.pedido ? proximoPasso(compra) : null;
  const quando = [
    `${compra.fornecedor} · ${compra.pedido ? "" : `${TIPOS[compra.tipo]}, `}${situacaoDe(compra)?.toLowerCase()}`,
    `registrad${compra.pedido ? "o" : "a"} em ${data.format(new Date(compra.quando))} por ${compra.quem}`,
    compra.previstoPara ? `entrega prevista ${previstoDe(compra)}` : null,
    compra.venceEm ? `vence em ${dia(compra.venceEm)}` : null,
  ];

  return (
    <BottomSheet
      open
      onOpenChange={(abre) => !abre && onFechar()}
      title={nome(compra)}
      description={quando.filter(Boolean).join(" · ")}
      error={falha}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Fechar
          </Button>
          {cancela && (compra.situacao === "aguardando" || (rascunho && compra.enviadoEm)) ? (
            <Button variant="danger" onClick={() => setAcao("cancelar")}>
              {compra.pedido ? "Cancelar pedido" : "Cancelar compra"}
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
          {envia && rascunho && !pergunta ? (
            <Button loading={enviando} onClick={marcarEnviado}>
              Marcar como enviado
            </Button>
          ) : null}
        </>
      }
    >
      {pergunta && envia && rascunho ? (
        <Notice
          tone="info"
          action={
            <div className="cmp-acoes">
              <Button size="sm" loading={enviando} onClick={marcarEnviado}>
                Sim, marcar como enviado
              </Button>
              <Button variant="secondary" size="sm" onClick={() => setEntregue(undefined)}>
                Ainda não
              </Button>
            </div>
          }
        >
          O pedido já foi para o fornecedor?
        </Notice>
      ) : passo ? (
        <p>{passo}</p>
      ) : null}
      {compra.pedido && compra.situacao !== "cancelada" ? (
        <div className="cmp-acoes">
          <BotaoDoPdf key={Number(compra.versao)} compra={compra} onEntregue={() => setEntregue(compra.versao)} />
          {envia && compra.pedido === "enviado" ? (
            <Button
              variant="secondary"
              size="sm"
              loading={enviando}
              onClick={() => void mandar(api.POST("/compras/{id}/pedido/confirmacao", versao))}
            >
              Fornecedor confirmou
            </Button>
          ) : null}
          {escreve ? (
            <Button variant="secondary" size="sm" onClick={() => setAcao("editar")}>
              Editar
            </Button>
          ) : null}
          {escreve && rascunho && !compra.enviadoEm ? (
            <Button variant="ghost" size="sm" onClick={() => setAcao("descartar")}>
              Descartar
            </Button>
          ) : null}
        </div>
      ) : null}
      {compra.observacao ? <p className="cmp-observacao">Observação: {compra.observacao}</p> : null}
      <LogList label="Itens da compra">
        {compra.itens.map((i) => (
          <LogItem
            key={Number(i.linha)}
            title={i.insumo}
            detail={[
              sugestao(i),
              muda || Number(i.quantidadeRecebidaNaBase) === Number(i.quantidadeNaBase)
                ? null
                : `recebido ${quantidade(Number(i.quantidadeRecebidaNaBase), i.unidadeBase)}`,
              i.entrouNoEstoque || Number(i.quantidadeRecebidaNaBase) === 0 ? null : "sem controle de estoque",
            ]
              .filter(Boolean)
              .join(" · ")}
            end={<span className="f4-num">{i.semPreco ? "sem preço" : reais(i.valorTotalCentavos)}</span>}
          />
        ))}
      </LogList>
      {compra.totalCentavos === null ? null : (
        <p className="f4-num">
          Total {reais(compra.totalCentavos)}
          {muda && compra.itens.some((i) => i.semPreco) ? ", fora os itens sem preço" : ""}
        </p>
      )}
      {muda || compra.recebidoCentavos === null || compra.recebidoCentavos === compra.totalCentavos ? null : (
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
