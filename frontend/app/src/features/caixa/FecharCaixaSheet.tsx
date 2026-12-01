import { BottomSheet, Button, centsFromDigits, formatBRL, MoneyField, Notice } from "@flow4tech/design-system";
import { useEffect, useState } from "react";
import { useOnline } from "../fila/conexao";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { useEsperandoOCaixa } from "./ComandasEsperando";
import { Conferencia, Diferenca } from "./Conferencia";
import "./caixa.css";
import {
  diaEHora,
  esperadoDaGaveta,
  montarContagens,
  paraTurno,
  type Resumo,
  SEM_SINAL,
  type Turno,
  textoDoFechamento,
} from "./logica";

interface Props {
  resumo: Resumo;
  open: boolean;
  /** The sheet went away (cancelar, concluir or Escape): the screen reads the shift again. */
  onClose: () => void;
}

const AVISO_CEGO = "Conferência cega: o valor esperado só aparece depois que você enviar a contagem.";

/**
 * Closing the shift: the cash counted and, for each other method that took money, what was counted in it (a blank line is not counted).
 * With the blind count the expected values are not shown (the server does not even send them); the difference in words appears only after sending.
 */
export function FecharCaixaSheet({ resumo, open, onClose }: Props) {
  const online = useOnline();
  const permissoes = usePermissoes();
  const aguardando = useEsperandoOCaixa(open && permissoes.pode("comanda:ver")).lista.length;
  const [dinheiro, setDinheiro] = useState("");
  const [porMetodo, setPorMetodo] = useState<Record<string, string>>({});
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string | undefined>(undefined);
  const [resultado, setResultado] = useState<Turno | null>(null);
  useEffect(() => {
    if (open) {
      setDinheiro("");
      setPorMetodo({});
      setErro(undefined);
      setResultado(null);
    }
  }, [open]);

  const esperado = esperadoDaGaveta(resumo);
  const cego = esperado === null;
  const diferencaDinheiro = !cego && dinheiro !== "" ? centsFromDigits(dinheiro) - esperado : null;

  async function fechar() {
    setErro(undefined);
    setEnviando(true);
    try {
      const contagens = montarContagens(porMetodo);
      const { data, response } = await api.POST("/caixa/turnos/atual/fechar", {
        body: { contadoCentavos: centsFromDigits(dinheiro), ...(contagens.length > 0 ? { contagens } : {}) },
      });
      if (data) {
        setResultado(paraTurno(data));
      } else {
        setErro(textoDoFechamento(response.status));
      }
    } catch {
      setErro("Sem conexão. O fechamento precisa do servidor e não fica na fila. Tente de novo quando o sinal voltar.");
    } finally {
      setEnviando(false);
    }
  }

  return (
    <BottomSheet
      open={open}
      onOpenChange={(aberto) => {
        if (!aberto) {
          onClose();
        }
      }}
      size="md"
      title={resultado ? "Caixa fechado" : "Fechar caixa"}
      description={
        resultado
          ? `Aberto em ${diaEHora(resultado.abertoEm)} com fundo de ${formatBRL(resultado.fundoCentavos)}.`
          : "Conte a gaveta e, se recebeu em outros métodos, o que foi conferido neles. Pode ser R$ 0,00."
      }
      error={erro}
      loading={enviando}
      footer={
        resultado ? (
          <Button onClick={onClose}>Concluir</Button>
        ) : (
          <>
            <Button variant="secondary" onClick={onClose} disabled={enviando}>
              Cancelar
            </Button>
            <Button loading={enviando} disabled={dinheiro === "" || !online} onClick={() => void fechar()}>
              Fechar caixa
            </Button>
          </>
        )
      }
    >
      {resultado ? (
        <Conferencia turno={resultado} contagens={resultado.contagens} />
      ) : (
        <>
          {online ? null : <Notice tone="warning">{SEM_SINAL}</Notice>}
          {cego ? <Notice tone="info">{AVISO_CEGO}</Notice> : null}
          <div className="caixa-campos">
            <div className="caixa-campo">
              <MoneyField
                label="Dinheiro contado"
                hint={cego ? undefined : `Esperado na gaveta: ${formatBRL(esperado)}`}
                digits={dinheiro}
                onDigitsChange={setDinheiro}
                disabled={enviando}
              />
              {diferencaDinheiro !== null ? <Diferenca centavos={diferencaDinheiro} /> : null}
            </div>
            {resumo.porMetodo.map((m) => {
              const digitos = porMetodo[m.metodoId] ?? "";
              const esperadoDoMetodo = cego ? null : m.esperadoCentavos;
              const diferenca =
                esperadoDoMetodo !== null && digitos !== "" ? centsFromDigits(digitos) - esperadoDoMetodo : null;
              return (
                <div key={m.metodoId} className="caixa-campo">
                  <MoneyField
                    label={`${m.metodoNome} conferido`}
                    hint={
                      esperadoDoMetodo === null
                        ? "Deixe em branco se não conferiu."
                        : `Esperado: ${formatBRL(esperadoDoMetodo)}. Deixe em branco se não conferiu.`
                    }
                    digits={digitos}
                    onDigitsChange={(d) => setPorMetodo((atual) => ({ ...atual, [m.metodoId]: d }))}
                    disabled={enviando}
                  />
                  {diferenca !== null ? <Diferenca centavos={diferenca} /> : null}
                </div>
              );
            })}
          </div>
          {aguardando > 0 ? (
            <p className="caixa-regra">
              <b>Atenção:</b>{" "}
              {aguardando === 1
                ? "1 comanda aguarda pagamento e não entra neste fechamento."
                : `${aguardando} comandas aguardam pagamento e não entram neste fechamento.`}
            </p>
          ) : null}
          <p className="caixa-regra">Diferença acima da tolerância vai para a aprovação de um gerente.</p>
        </>
      )}
    </BottomSheet>
  );
}
