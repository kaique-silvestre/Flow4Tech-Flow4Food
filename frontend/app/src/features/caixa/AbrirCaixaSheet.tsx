import { BottomSheet, Button, centsFromDigits, formatBRL, MoneyField, Notice } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { api } from "../sessao/sessao";
import "./caixa.css";
import { paraTurno } from "./logica";

interface Props {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  /** The screen reads the register again. */
  onAtualizar: () => Promise<void>;
}

/** The float of the latest shift the caller may see, as a reference when opening; null while unknown or when there is none. */
function useUltimoFundo(enabled: boolean): number | null {
  const consulta = useQuery<number | null>({
    queryKey: ["caixa", "ultimo-fundo"],
    enabled,
    queryFn: async () => {
      const { data } = await api.GET("/caixa/turnos");
      if (!data) {
        throw new Error("turnos");
      }

      const ultimo = data.map(paraTurno).sort((a, b) => b.abertoEm.localeCompare(a.abertoEm))[0];
      return ultimo?.fundoCentavos ?? null;
    },
  });
  return consulta.data ?? null;
}

/** Opening the shift: the float counted in the drawer. A refusal keeps what was typed. */
export function AbrirCaixaSheet({ open, onOpenChange, onAtualizar }: Props) {
  const [fundo, setFundo] = useState("");
  const [abrindo, setAbrindo] = useState(false);
  const [erro, setErro] = useState<{ texto: string; atualizar: boolean } | null>(null);
  const ultimo = useUltimoFundo(open);
  useEffect(() => {
    if (open) {
      setFundo("");
      setErro(null);
    }
  }, [open]);

  async function abrir() {
    setErro(null);
    setAbrindo(true);
    try {
      const { data, response } = await api.POST("/caixa/turnos", { body: { fundoCentavos: centsFromDigits(fundo) } });
      if (data) {
        // Closed before the screen reads the shift: the button that opened it goes away with the closed state.
        onOpenChange(false);
        await onAtualizar();
      } else if (response.status === 409) {
        setErro({ texto: "Você já tem um caixa aberto nesta unidade.", atualizar: true });
      } else if (response.status === 403) {
        setErro({ texto: "Você não tem permissão para abrir o caixa.", atualizar: false });
      } else {
        setErro({ texto: "Não foi possível abrir o caixa. Confira o valor e tente de novo.", atualizar: false });
      }
    } catch {
      setErro({ texto: "Sem conexão. Tente de novo.", atualizar: false });
    } finally {
      setAbrindo(false);
    }
  }

  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      title="Abrir caixa"
      loading={abrindo}
      footer={
        <>
          <Button variant="secondary" onClick={() => onOpenChange(false)} disabled={abrindo}>
            Cancelar
          </Button>
          <Button type="submit" form="caixa-abrir" loading={abrindo} disabled={fundo === ""}>
            Abrir caixa
          </Button>
        </>
      }
    >
      <form
        id="caixa-abrir"
        onSubmit={(e) => {
          e.preventDefault();
          if (fundo !== "" && !abrindo) {
            void abrir();
          }
        }}
      >
        <MoneyField
          label="Fundo de troco"
          hint="É o dinheiro que já está na gaveta para dar troco. Não é venda."
          digits={fundo}
          onDigitsChange={setFundo}
          disabled={abrindo}
        />
        {ultimo === null ? null : <p className="caixa-regra">Último fundo informado: {formatBRL(ultimo)}.</p>}
        {fundo === "" ? <p className="caixa-regra">Informe o fundo (pode ser R$ 0,00).</p> : null}
        {erro ? (
          <Notice
            tone="error"
            action={
              erro.atualizar ? (
                <Button variant="secondary" onClick={() => void onAtualizar()}>
                  Atualizar
                </Button>
              ) : undefined
            }
          >
            {erro.texto}
          </Notice>
        ) : null}
      </form>
    </BottomSheet>
  );
}
