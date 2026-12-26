import { BottomSheet, Button, Notice, Skeleton, Switch } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { rotuloDoTipo } from "../../avisos/rotulos";
import { CHAVE_DA_CONFIGURACAO, CHAVE_DO_CALENDARIO, carregarConfiguracao, definirMostrar } from "./dados";
import { CAMADAS } from "./logica";

interface Props {
  camadas: boolean;
  avisos: boolean;
  onFechar: () => void;
}

/** The organization's switches (F4-0311): the layers of the system and the kinds of notice that become markers; each section only for who holds its right. Each switch is saved on its own. */
export function ConfiguracaoDeCamadas({ camadas, avisos, onFechar }: Props) {
  const queryClient = useQueryClient();
  const consulta = useQuery({ queryKey: CHAVE_DA_CONFIGURACAO, queryFn: carregarConfiguracao });
  const [salvando, setSalvando] = useState<string | null>(null);
  const [falhou, setFalhou] = useState(false);

  async function definir(alvo: "camadas" | "avisos", chave: string, mostrar: boolean) {
    setSalvando(`${alvo}:${chave}`);
    setFalhou(false);
    const nova = await definirMostrar(alvo, chave, mostrar);
    if (nova) {
      queryClient.setQueryData(CHAVE_DA_CONFIGURACAO, nova);
      await queryClient.invalidateQueries({ queryKey: [...CHAVE_DO_CALENDARIO, "sistema"] });
    } else {
      setFalhou(true);
    }

    setSalvando(null);
  }

  const chave = (alvo: "camadas" | "avisos", valor: string, label: string, mostrar: boolean) => (
    <li key={valor}>
      <Switch
        label={label}
        checked={mostrar}
        loading={salvando === `${alvo}:${valor}`}
        disabled={salvando !== null}
        onCheckedChange={(marcado) => void definir(alvo, valor, marcado)}
      />
    </li>
  );

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => {
        if (!aberta) {
          onFechar();
        }
      }}
      size="md"
      title="Camadas e avisos no calendário"
      description="Vale para toda a organização. Cada pessoa ainda só vê o que o perfil dela permite."
      trail={["Calendário", "Camadas e avisos"]}
      footer={
        <Button variant="secondary" onClick={onFechar}>
          Fechar
        </Button>
      }
    >
      {consulta.isPending ? <Skeleton rows={4} label="Carregando as camadas" /> : null}
      {consulta.isError ? <Notice tone="error">Não foi possível carregar a configuração.</Notice> : null}
      {falhou ? <Notice tone="error">Não foi possível salvar. Tente de novo.</Notice> : null}
      {consulta.data && camadas ? (
        <section className="cal-chaves" aria-labelledby="cal-chaves-camadas">
          <h3 id="cal-chaves-camadas">Camadas do sistema</h3>
          <ul>
            {consulta.data.camadas.map((c) =>
              chave("camadas", c.camada, CAMADAS.find((x) => x.value === c.camada)?.label ?? c.camada, c.mostrar),
            )}
          </ul>
        </section>
      ) : null}
      {consulta.data && avisos ? (
        <section className="cal-chaves" aria-labelledby="cal-chaves-avisos">
          <h3 id="cal-chaves-avisos">Mostrar no calendário</h3>
          <p>O aviso marcado que tem data aparece no dia dele, só para quem o recebeu.</p>
          <ul>{consulta.data.avisos.map((a) => chave("avisos", a.tipo, rotuloDoTipo(a.tipo), a.mostrar))}</ul>
        </section>
      ) : null}
    </BottomSheet>
  );
}
