import { BottomSheet, Button, centsFromDigits, MoneyField, Notice, Skeleton, Textarea } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useOnline } from "../fila/conexao";
import { api } from "../sessao/sessao";
import "./caixa.css";
import { useDetalheDoTurno } from "./dados";
import { hora, LIMITE_DO_MOTIVO, montarContagens, SEM_SINAL, textoDaDecisao } from "./logica";

export interface Decisao {
  id: string;
  modo: "aprovar" | "recontar";
}

/** Approving the difference or counting again, with a reason. Mounted per decision, so each one starts with empty fields. */
export function DecisaoSheet({ id, modo, onClose }: Decisao & { onClose: () => void }) {
  const queryClient = useQueryClient();
  const online = useOnline();
  const detalhe = useDetalheDoTurno(id);
  const [motivo, setMotivo] = useState("");
  const [dinheiro, setDinheiro] = useState("");
  const [porMetodo, setPorMetodo] = useState<Record<string, string>>({});
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string | undefined>(undefined);
  const [feito, setFeito] = useState<string | null>(null);

  async function atualizar() {
    await queryClient.invalidateQueries({ queryKey: ["caixa"] });
  }

  async function decidir() {
    setErro(undefined);
    setEnviando(true);
    const params = { params: { path: { id } } };
    try {
      const { data, error, response } =
        modo === "aprovar"
          ? await api.POST("/caixa/turnos/{id}/diferenca/aprovar", { ...params, body: { motivo: motivo.trim() } })
          : await api.POST("/caixa/turnos/{id}/diferenca/recontar", {
              ...params,
              body: {
                contadoCentavos: centsFromDigits(dinheiro),
                motivo: motivo.trim(),
                contagens: montarContagens(porMetodo),
              },
            });
      if (data) {
        setFeito(
          modo === "aprovar"
            ? "Diferença aprovada."
            : data.situacao === "pendente"
              ? "Recontagem registrada. A diferença continua acima da tolerância e segue pendente."
              : "Recontagem registrada. A diferença ficou dentro da tolerância e o caixa foi conferido.",
        );
        await atualizar();
      } else {
        setErro(textoDaDecisao(modo, response.status, (error as { codigo?: string } | undefined)?.codigo));
        if (response.status === 404 || response.status === 409) {
          await atualizar();
        }
      }
    } catch {
      setErro("Sem conexão. A decisão precisa do servidor e não fica na fila. Tente de novo quando o sinal voltar.");
    } finally {
      setEnviando(false);
    }
  }

  const turno = detalhe.data?.turno;
  const motivoOk = motivo.trim() !== "" && motivo.length <= LIMITE_DO_MOTIVO;
  return (
    <BottomSheet
      open
      onOpenChange={(aberto) => {
        if (!aberto) {
          onClose();
        }
      }}
      size={modo === "aprovar" || feito ? "sm" : "md"}
      title={feito ? "Decisão registrada" : modo === "aprovar" ? "Aprovar diferença" : "Recontar caixa"}
      description={turno && !feito ? `Caixa aberto às ${hora(turno.abertoEm)}.` : undefined}
      error={erro}
      loading={enviando || detalhe.isPending}
      footer={
        feito ? (
          <Button onClick={onClose}>Concluir</Button>
        ) : (
          <>
            <Button variant="secondary" onClick={onClose} disabled={enviando}>
              Voltar
            </Button>
            <Button
              loading={enviando}
              disabled={!turno || !online || !motivoOk || (modo === "recontar" && dinheiro === "")}
              onClick={() => void decidir()}
            >
              {modo === "aprovar" ? "Aprovar" : "Recontar"}
            </Button>
          </>
        )
      }
    >
      {feito ? (
        <p className="caixa-lead">{feito}</p>
      ) : detalhe.isPending ? (
        <Skeleton rows={3} label="Carregando o caixa" />
      ) : detalhe.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void detalhe.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar este caixa.
        </Notice>
      ) : (
        <>
          {online ? null : <Notice tone="warning">{SEM_SINAL}</Notice>}
          {modo === "recontar" ? (
            <div className="caixa-campos">
              <MoneyField
                label="Dinheiro recontado"
                digits={dinheiro}
                onDigitsChange={setDinheiro}
                disabled={enviando}
              />
              {detalhe.data.contagens.map((c) => (
                <MoneyField
                  key={c.metodoId}
                  label={`${c.metodoNome} recontado`}
                  hint="Deixe em branco se não conferiu."
                  digits={porMetodo[c.metodoId] ?? ""}
                  onDigitsChange={(d) => setPorMetodo((atual) => ({ ...atual, [c.metodoId]: d }))}
                  disabled={enviando}
                />
              ))}
            </div>
          ) : null}
          <Textarea
            label="Motivo"
            placeholder="Ex.: troco errado, conferido na câmera"
            value={motivo}
            maxLength={LIMITE_DO_MOTIVO}
            onChange={(e) => setMotivo(e.target.value)}
            disabled={enviando}
            autoComplete="off"
          />
        </>
      )}
    </BottomSheet>
  );
}
