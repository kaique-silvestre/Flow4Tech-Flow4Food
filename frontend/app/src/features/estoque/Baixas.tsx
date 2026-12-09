import { BottomSheet, Button, Select, TextField } from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { type FormEvent, useId, useState } from "react";
import { api } from "../sessao/sessao";
import { type Insumo, lerQuantidade, medidasDe } from "./logica";
import { useEnvio } from "./Movimentos";

export type TipoDeBaixa = "perda" | "consumo";

const TITULOS: Record<TipoDeBaixa, string> = { perda: "Registrar perda", consumo: "Consumo interno" };
const MOTIVOS: Record<TipoDeBaixa, string[]> = {
  perda: ["Quebra", "Vencimento", "Desperdício", "Outro"],
  consumo: ["Refeição da equipe", "Degustação", "Uso da casa", "Outro"],
};

/** The products that have a recipe, by name. */
async function produtosComFicha() {
  const [producao, produtos] = await Promise.all([api.GET("/estoque/producao"), api.GET("/cardapio/produtos")]);
  if (!producao.data || !produtos.data) {
    throw new Error("produtos");
  }

  const comFicha = new Set(producao.data.map((p) => p.produtoId));
  return produtos.data.filter((p) => comFicha.has(p.id));
}

interface Props {
  /** Absent: portions of a product with a recipe. */
  insumo?: Insumo | undefined;
  /** What the person may register; the first is the one chosen on opening. */
  tipos: readonly TipoDeBaixa[];
  onFechar: () => void;
  onMudou: () => void;
}

/** A loss or internal consumption (prototype #screen=estoque, "Registrar perda" and "Consumo interno"). */
export function BaixaSheet({ insumo, tipos, onFechar, onMudou }: Props) {
  const id = useId();
  const medidas = insumo ? [...medidasDe(insumo.unidadeBase), ...insumo.embalagens.map((e) => e.nome)] : [];
  const produtos = useQuery({
    queryKey: ["estoque", "produtos-com-ficha"],
    queryFn: produtosComFicha,
    enabled: !insumo,
  });
  const [tipo, setTipo] = useState<TipoDeBaixa>(tipos[0] as TipoDeBaixa);
  const [produto, setProduto] = useState("");
  const [quantia, setQuantia] = useState("");
  const [medida, setMedida] = useState(medidas[0]);
  const [motivo, setMotivo] = useState("");
  const [observacao, setObservacao] = useState("");
  const [consumidor, setConsumidor] = useState("");
  const envio = useEnvio(onMudou, onFechar);
  const mudar = (guardar: (texto: string) => void) => (texto: string) => {
    envio.mudou();
    guardar(texto);
  };

  function registrar(evento: FormEvent) {
    evento.preventDefault();
    const lida = lerQuantidade(quantia);
    if ((!insumo && produto === "") || lida === null || motivo === "") {
      envio.recusar(
        insumo ? "Informe a quantidade e escolha o motivo." : "Escolha o produto, a quantidade e o motivo.",
      );
      return;
    }

    if (!insumo && !Number.isInteger(lida)) {
      envio.recusar("Produto é baixado em porções inteiras.");
      return;
    }

    const body = {
      quantidade: lida,
      motivo: observacao.trim() ? `${motivo}, ${observacao.trim()}` : motivo,
      insumoId: insumo?.id ?? null,
      produtoId: insumo ? null : produto,
      medida: medida ?? null,
      consumidor: tipo === "consumo" ? consumidor.trim() || null : null,
    };
    void envio.enviar((chave) =>
      api.POST(tipo === "perda" ? "/estoque/perdas" : "/estoque/consumos", { body: { ...body, chave } }),
    );
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      title={insumo ? TITULOS[tipo] : "Baixar produto"}
      description={insumo?.nome ?? "Sai do estoque o que a ficha técnica consome."}
      error={envio.falha ?? (produtos.isError ? "Não foi possível carregar os produtos." : undefined)}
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
          {insumo ? null : (
            <>
              {tipos.length > 1 ? (
                <Select
                  label="O que aconteceu"
                  value={tipo}
                  onChange={(e) => {
                    mudar(setMotivo)("");
                    setTipo(e.target.value as TipoDeBaixa);
                  }}
                >
                  {tipos.map((t) => (
                    <option key={t} value={t}>
                      {t === "perda" ? "Perda" : "Consumo interno"}
                    </option>
                  ))}
                </Select>
              ) : null}
              <Select label="Produto" value={produto} onChange={(e) => mudar(setProduto)(e.target.value)}>
                <option value="">Escolha</option>
                {produtos.data?.map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.nome}
                  </option>
                ))}
              </Select>
            </>
          )}
          <TextField
            label={insumo ? "Quantidade" : "Porções"}
            inputMode="decimal"
            value={quantia}
            onChange={(e) => mudar(setQuantia)(e.target.value)}
          />
          {insumo ? (
            <Select label="Medida" value={medida} onChange={(e) => mudar(setMedida)(e.target.value)}>
              {medidas.map((m) => (
                <option key={m} value={m}>
                  {m}
                </option>
              ))}
            </Select>
          ) : null}
          <Select label="Motivo" value={motivo} onChange={(e) => mudar(setMotivo)(e.target.value)}>
            <option value="">Escolha</option>
            {MOTIVOS[tipo].map((m) => (
              <option key={m} value={m}>
                {m}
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
          {tipo === "consumo" ? (
            <TextField
              label="Quem consumiu"
              hint="Opcional"
              maxLength={40}
              value={consumidor}
              onChange={(e) => mudar(setConsumidor)(e.target.value)}
            />
          ) : null}
        </div>
      </form>
    </BottomSheet>
  );
}
