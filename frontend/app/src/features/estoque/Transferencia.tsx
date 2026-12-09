import { BottomSheet, Button, Select, TextField } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import { api } from "../sessao/sessao";
import { type Insumo, lerQuantidade, medidasDe } from "./logica";
import { useEnvio } from "./Movimentos";

/** The other units this person may send stock to; empty without the permission or while unknown, and then nothing is offered. */
export function useDestinos(pode: boolean) {
  const consulta = useQuery({
    queryKey: ["estoque", "destinos"],
    enabled: pode,
    queryFn: async () => {
      const { data } = await api.GET("/estoque/transferencias/destinos");
      if (!data) {
        throw new Error("destinos");
      }

      return data;
    },
  });
  return consulta.data ?? [];
}

interface Props {
  insumo: Insumo;
  destinos: readonly { id: string; nome: string }[];
  onFechar: () => void;
  onMudou: () => void;
}

export function TransferenciaSheet({ insumo, destinos, onFechar, onMudou }: Props) {
  const id = useId();
  const medidas = [...medidasDe(insumo.unidadeBase), ...insumo.embalagens.map((e) => e.nome)];
  const [quantia, setQuantia] = useState("");
  const [medida, setMedida] = useState(medidas[0] as string);
  const [destino, setDestino] = useState("");
  const [observacao, setObservacao] = useState("");
  const envio = useEnvio(onMudou, onFechar);
  const mudar = (guardar: (texto: string) => void) => (texto: string) => {
    envio.mudou();
    guardar(texto);
  };

  function transferir(evento: FormEvent) {
    evento.preventDefault();
    const lida = lerQuantidade(quantia);
    if (lida === null || destino === "") {
      envio.recusar("Informe a quantidade e escolha a unidade de destino.");
      return;
    }

    void envio.enviar((chave) =>
      api.POST("/estoque/insumos/{id}/transferencias", {
        params: { path: { id: insumo.id } },
        body: { unidadeDestinoId: destino, quantidade: lida, medida, observacao: observacao.trim() || null, chave },
      }),
    );
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      title="Transferir para outra unidade"
      description={`${insumo.nome}. Sai daqui e entra na outra no mesmo momento.`}
      error={envio.falha}
      loading={envio.enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button type="submit" form={id} loading={envio.enviando}>
            Transferir
          </Button>
        </>
      }
    >
      <form id={id} onSubmit={transferir} noValidate className="est-campos">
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
          <Select label="Para" value={destino} onChange={(e) => mudar(setDestino)(e.target.value)}>
            <option value="">Escolha a unidade</option>
            {destinos.map((d) => (
              <option key={d.id} value={d.id}>
                {d.nome}
              </option>
            ))}
          </Select>
          <TextField
            label="Observação"
            hint="Opcional"
            maxLength={120}
            value={observacao}
            onChange={(e) => mudar(setObservacao)(e.target.value)}
          />
        </div>
      </form>
    </BottomSheet>
  );
}
