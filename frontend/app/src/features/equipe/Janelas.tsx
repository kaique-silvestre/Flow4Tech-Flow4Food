import { centsFromDigits, formatBRL, MoneyField, TextField } from "@flow4tech/design-system";
import { useState } from "react";
import { api } from "../sessao/sessao";
import { enviar } from "./dados";
import { JanelaDeComissao } from "./JanelaDeComissao";
import { dataBr, hojeIso, type Lancamento, mensagemDaComissao, motivoValido } from "./ledger";

const MOTIVO_AJUDA = "De 3 a 200 letras. Fica no histórico com o seu nome.";

/** Sends the open entries of one waiter to the bills to pay, as one bill due on the day chosen (`venceEm` is required by the server; today is the default). */
export function JanelaDePagamento({
  garcomId,
  nome,
  lancamentos,
  valorCentavos,
  onFechar,
  onPago,
}: {
  garcomId: string;
  nome: string;
  lancamentos: number;
  valorCentavos: number;
  onFechar: () => void;
  onPago: (aviso: string) => void;
}) {
  const [vence, setVence] = useState(hojeIso());
  const [marcado, setMarcado] = useState(false);
  const erro = marcado && !/^\d{4}-\d{2}-\d{2}$/.test(vence) ? "Informe o vencimento." : undefined;
  return (
    <JanelaDeComissao<{ valorCentavos: number | string }>
      titulo={`Pagar comissão de ${nome}`}
      descricao={`${lancamentos} ${lancamentos === 1 ? "lançamento" : "lançamentos"} em aberto, ${formatBRL(valorCentavos)}. Vira uma conta a pagar no Financeiro (Pessoal); o pagamento acontece lá.`}
      acao={`Gerar conta de ${formatBRL(valorCentavos)}`}
      onFechar={onFechar}
      validar={() => {
        setMarcado(true);
        return /^\d{4}-\d{2}-\d{2}$/.test(vence);
      }}
      enviar={() =>
        enviar(() => api.POST("/equipe/comissoes/pagar", { body: { garcomId, venceEm: vence } }), mensagemDaComissao)
      }
      onFeito={(corpo) =>
        onPago(
          `Conta a pagar de ${formatBRL(Number(corpo?.valorCentavos ?? valorCentavos))} criada para ${nome}, vence em ${dataBr(vence)}.`,
        )
      }
    >
      {() => (
        <TextField
          label="Vencimento"
          type="date"
          lang="pt-BR"
          value={vence}
          onChange={(e) => setVence(e.target.value)}
          error={erro}
          hint={erro ? undefined : "Quando a conta deve ser paga."}
        />
      )}
    </JanelaDeComissao>
  );
}

/** Changes the value of an open sale entry. The limit of the profile is the server's: a refusal says so. */
export function JanelaDeAjuste({
  lancamento,
  onFechar,
  onFeito,
  onDesatualizado,
}: {
  lancamento: Lancamento;
  onFechar: () => void;
  onFeito: (aviso: string) => void;
  onDesatualizado: () => void;
}) {
  const [digitos, setDigitos] = useState(String(Math.max(0, lancamento.valorCentavos)));
  const [motivo, setMotivo] = useState("");
  const [marcado, setMarcado] = useState(false);
  const novo = centsFromDigits(digitos);
  const erroDoValor = !marcado
    ? undefined
    : digitos === ""
      ? "Informe o novo valor."
      : novo === lancamento.valorCentavos
        ? "O valor não mudou."
        : undefined;
  const erroDoMotivo = marcado && !motivoValido(motivo) ? "Informe o motivo, com 3 a 200 letras." : undefined;
  return (
    <JanelaDeComissao
      titulo="Ajustar comissão"
      descricao={`${lancamento.garcomNome}, comanda ${lancamento.comandaNumero}. Hoje: ${formatBRL(lancamento.valorCentavos)}. Se o seu perfil tem limite de ajuste, ele vale para a diferença.`}
      acao="Ajustar"
      onFechar={onFechar}
      validar={() => {
        setMarcado(true);
        return digitos !== "" && novo !== lancamento.valorCentavos && motivoValido(motivo);
      }}
      enviar={async () => {
        const r = await enviar(
          () =>
            api.PUT("/equipe/comissoes/{id}", {
              params: { path: { id: lancamento.id } },
              body: { valorCentavos: novo, motivo: motivo.trim(), versao: lancamento.versao },
            }),
          mensagemDaComissao,
        );
        if (r.ok) {
          return r;
        }

        if (r.codigo === "versao-desatualizada") {
          onDesatualizado();
        }

        return r.status === 403
          ? {
              ...r,
              mensagem:
                "O seu perfil não pode ajustar para este valor (limite de ajuste). Peça a quem tem mais alçada.",
            }
          : r;
      }}
      onFeito={() => onFeito(`Comissão da comanda ${lancamento.comandaNumero} ajustada para ${formatBRL(novo)}.`)}
    >
      {() => (
        <>
          <MoneyField label="Novo valor" digits={digitos} onDigitsChange={setDigitos} error={erroDoValor} />
          <TextField
            label="Motivo"
            value={motivo}
            onChange={(e) => setMotivo(e.target.value)}
            error={erroDoMotivo}
            hint={erroDoMotivo ? undefined : MOTIVO_AJUDA}
            autoComplete="off"
            maxLength={200}
          />
        </>
      )}
    </JanelaDeComissao>
  );
}

/** Takes an open entry out of the balance to pay; it stays in the history as deleted, with the reason. */
export function JanelaDeExclusao({
  lancamento,
  onFechar,
  onFeito,
  onDesatualizado,
}: {
  lancamento: Lancamento;
  onFechar: () => void;
  onFeito: (aviso: string) => void;
  onDesatualizado: () => void;
}) {
  const [motivo, setMotivo] = useState("");
  const [marcado, setMarcado] = useState(false);
  return (
    <JanelaDeComissao
      titulo="Excluir lançamento"
      descricao={`${lancamento.garcomNome}, comanda ${lancamento.comandaNumero}, ${formatBRL(lancamento.valorCentavos)}. Sai do saldo a pagar e fica no histórico como excluído.`}
      acao="Excluir lançamento"
      perigo
      onFechar={onFechar}
      validar={() => {
        setMarcado(true);
        return motivoValido(motivo);
      }}
      enviar={async () => {
        const r = await enviar(
          () =>
            api.POST("/equipe/comissoes/{id}/excluir", {
              params: { path: { id: lancamento.id } },
              body: { motivo: motivo.trim(), versao: lancamento.versao },
            }),
          mensagemDaComissao,
        );
        if (!r.ok && r.codigo === "versao-desatualizada") {
          onDesatualizado();
        }

        return r;
      }}
      onFeito={() => onFeito(`Lançamento da comanda ${lancamento.comandaNumero} excluído.`)}
    >
      {() => (
        <TextField
          label="Motivo"
          value={motivo}
          onChange={(e) => setMotivo(e.target.value)}
          error={marcado && !motivoValido(motivo) ? "Informe o motivo, com 3 a 200 letras." : undefined}
          hint={marcado && !motivoValido(motivo) ? undefined : MOTIVO_AJUDA}
          autoComplete="off"
          maxLength={200}
        />
      )}
    </JanelaDeComissao>
  );
}
