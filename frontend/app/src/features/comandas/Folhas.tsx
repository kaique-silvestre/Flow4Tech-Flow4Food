import { BottomSheet, Button, formatBRL, OptionList, Select, TextField, useFaixa } from "@flow4tech/design-system";
import { createContext, useContext, useEffect, useState } from "react";
import { useCaixaNaTela } from "./comanda/useCaixaNaTela";
import { resumoDasOpcoes } from "./opcoes";
import type { PreviaDaRepeticao } from "./repetir";
import {
  type CodigoDeMotivo,
  DURACAO_DO_DESFAZER_MS,
  type ItemDaConta,
  type ItemEmPreparo,
  MOTIVOS,
  precoUnitario,
  totalEmPreparo,
} from "./rodada";

interface EnviarProps {
  /** What the floor calls the comanda ("Mesa 12"): the sheet says where it sits. */
  nome: string;
  open: boolean;
  onOpenChange: (open: boolean) => void;
  itens: readonly ItemEmPreparo[];
  enviando: boolean;
  /** What did not go (the round stays staged). */
  erro: string | undefined;
  onEnviar: () => void;
}

/** The send sheet (docs/design/refs/salao/03.png): where it goes, the undo window, the itemized round, Voltar and the accent Enviar agora. */
export function EnviarRodadaSheet({ nome, open, onOpenChange, itens, enviando, erro, onEnviar }: EnviarProps) {
  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      title="Enviar rodada"
      trail={[nome, "Enviar rodada"]}
      description={`Vai para a cozinha e o bar. Você pode desfazer por ${DURACAO_DO_DESFAZER_MS / 1000} segundos.`}
      error={erro}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={() => onOpenChange(false)} disabled={enviando}>
            Voltar
          </Button>
          <Button loading={enviando} onClick={onEnviar}>
            Enviar agora
          </Button>
        </>
      }
    >
      <ul className="enviar-lista" aria-label="Itens da rodada">
        {itens.map((i) => (
          <li key={i.chave} className="enviar-linha">
            <span className="f4-num">{i.quantidade}×</span>
            <span>
              {i.produto.nome}
              {i.opcoes.length > 0 || i.observacao ? (
                <span className="enviar-detalhe">
                  {[resumoDasOpcoes(i.opcoes), i.observacao].filter(Boolean).join(" · ")}
                </span>
              ) : null}
            </span>
            <span className="f4-num">{formatBRL(precoUnitario(i) * i.quantidade)}</span>
          </li>
        ))}
      </ul>
      <p className="enviar-total">
        Total da rodada <strong className="f4-num">{formatBRL(totalEmPreparo(itens))}</strong>
      </p>
    </BottomSheet>
  );
}

/** What the floor calls the open comanda: the trail of the phone sheets that are opened from a line of the bill. */
export const NomeDaComanda = createContext("");

/** The reason of a cancel, from the standard list ("Outro" asks for text). A box of the computer picks it in a field, a sheet in stacked options. */
export function useMotivo(chave: string | undefined) {
  const [motivo, setMotivo] = useState<CodigoDeMotivo | null>(null);
  const [texto, setTexto] = useState("");
  // biome-ignore lint/correctness/useExhaustiveDependencies: the form starts again for ANOTHER target, so its key is the trigger even though the body does not read it.
  useEffect(() => {
    setMotivo(null);
    setTexto("");
  }, [chave]);
  return {
    motivo,
    setMotivo,
    texto,
    setTexto,
    valido: motivo !== null && (motivo !== "outro" || texto.trim() !== ""),
  };
}

export function CamposDoMotivo({
  campos,
  emLista,
  rotulo,
}: {
  campos: ReturnType<typeof useMotivo>;
  /** Stacked options (a sheet) instead of a field (a box of the computer). */
  emLista: boolean;
  rotulo: string;
}) {
  const { motivo, setMotivo, texto, setTexto } = campos;
  return (
    <>
      {emLista ? (
        <OptionList
          label={rotulo}
          options={MOTIVOS.map((m) => ({ value: m.codigo, label: m.rotulo }))}
          value={motivo}
          onChange={setMotivo}
        />
      ) : (
        <Select
          label={rotulo}
          value={motivo ?? ""}
          onChange={(e) => setMotivo(MOTIVOS.find((m) => m.codigo === e.target.value)?.codigo ?? null)}
        >
          <option value="">Selecione um motivo</option>
          {MOTIVOS.map((m) => (
            <option key={m.codigo} value={m.codigo}>
              {m.rotulo}
            </option>
          ))}
        </Select>
      )}
      {motivo === "outro" ? (
        <TextField
          label="Qual o motivo?"
          value={texto}
          maxLength={200}
          autoComplete="off"
          onChange={(e) => setTexto(e.target.value)}
        />
      ) : null}
    </>
  );
}

interface CancelarProps {
  item: ItemDaConta | null;
  onOpenChange: (open: boolean) => void;
  enviando: boolean;
  erro: string | undefined;
  onCancelar: (motivo: CodigoDeMotivo, texto: string) => void;
}

/** On the computer the cancel of an item is a box under the bill, where this is drawn (prototype `.cancel`). */
function CaixaDeCancelamentoDoItem({
  item,
  onOpenChange,
  enviando,
  erro,
  onCancelar,
}: CancelarProps & { item: ItemDaConta }) {
  const campos = useMotivo(item.id);
  const caixa = useCaixaNaTela<HTMLFieldSetElement>(() => onOpenChange(false), "select");
  return (
    <fieldset ref={caixa} className="co-aviso" aria-label="Cancelar item" aria-busy={enviando || undefined}>
      <b>
        Cancelar {item.quantidade}× {item.produtoNome}
      </b>
      <CamposDoMotivo campos={campos} emLista={false} rotulo="Motivo (obrigatório, fica no registro)" />
      {erro ? (
        <p role="alert" className="f4-field-error">
          {erro}
        </p>
      ) : null}
      <div className="co-botoes">
        <Button
          variant="danger"
          size="sm"
          loading={enviando}
          disabled={!campos.valido}
          onClick={() => campos.motivo && onCancelar(campos.motivo, campos.texto.trim())}
        >
          Confirmar cancelamento
        </Button>
        <Button variant="secondary" size="sm" disabled={enviando} onClick={() => onOpenChange(false)}>
          Voltar
        </Button>
      </div>
    </fieldset>
  );
}

function FolhaDeCancelamentoDoItem({ item, onOpenChange, enviando, erro, onCancelar }: CancelarProps) {
  const nome = useContext(NomeDaComanda);
  const campos = useMotivo(item?.id);
  return (
    <BottomSheet
      open={item !== null}
      onOpenChange={onOpenChange}
      title={item ? `Cancelar ${item.quantidade}× ${item.produtoNome}?` : "Cancelar item"}
      trail={[nome, "Cancelar item"]}
      description="Escolha o motivo. Fica registrado na comanda."
      error={erro}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={() => onOpenChange(false)} disabled={enviando}>
            Manter item
          </Button>
          <Button
            loading={enviando}
            disabled={!campos.valido}
            onClick={() => campos.motivo && onCancelar(campos.motivo, campos.texto.trim())}
          >
            Cancelar item
          </Button>
        </>
      }
    >
      <CamposDoMotivo campos={campos} emLista rotulo="Motivo do cancelamento" />
    </BottomSheet>
  );
}

/** Cancelling an item needs a reason; the item leaves the bill when the server accepts it. A box in the bill on the computer, a sheet on the phone and the tablet. */
export function CancelarItemSheet(props: CancelarProps) {
  if (useFaixa() !== "computador") {
    return <FolhaDeCancelamentoDoItem {...props} />;
  }

  return props.item ? <CaixaDeCancelamentoDoItem key={props.item.id} {...props} item={props.item} /> : null;
}

interface RepetirProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  previa: PreviaDaRepeticao;
  enviando: boolean;
  /** What did not go (the sheet stays open). */
  erro: string | undefined;
  onRepetir: () => void;
}

/** "Repetir última rodada": what goes (with the menu prices of now), what does not and why, the undo window; one tap to confirm. */
export function RepetirRodadaSheet({ open, onOpenChange, previa, enviando, erro, onRepetir }: RepetirProps) {
  const nada = previa.entram.length === 0;
  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      title="Repetir última rodada"
      description={`Os mesmos itens, com os preços de agora. Você pode desfazer por ${DURACAO_DO_DESFAZER_MS / 1000} segundos.`}
      error={erro}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={() => onOpenChange(false)} disabled={enviando}>
            Voltar
          </Button>
          <Button loading={enviando} disabled={nada} onClick={onRepetir}>
            Repetir agora
          </Button>
        </>
      }
    >
      {nada ? (
        <p className="repetir-vazio">Nenhum item da última rodada está disponível agora.</p>
      ) : (
        <ul className="enviar-lista" aria-label="Itens que vão na rodada">
          {previa.entram.map(({ item, unitarioCentavos }) => (
            <li key={item.id} className="enviar-linha">
              <span className="f4-num">{item.quantidade}×</span>
              <span>
                {item.produtoNome}
                {item.opcoes.length > 0 || item.observacao ? (
                  <span className="enviar-detalhe">
                    {[resumoDasOpcoes(item.opcoes), item.observacao].filter(Boolean).join(" · ")}
                  </span>
                ) : null}
              </span>
              <span className="f4-num">{formatBRL(unitarioCentavos * item.quantidade)}</span>
            </li>
          ))}
        </ul>
      )}
      {previa.naoEntram.length > 0 ? (
        <div className="repetir-fora" role="group" aria-label="Itens que não entram">
          <p className="repetir-fora-titulo">Não entram</p>
          <ul className="enviar-lista">
            {previa.naoEntram.map((item) => (
              <li key={item.id} className="enviar-linha">
                <span className="f4-num">{item.quantidade}×</span>
                <span>
                  {item.produtoNome}
                  <span className="enviar-detalhe">Acabou ou saiu do cardápio</span>
                </span>
                <span />
              </li>
            ))}
          </ul>
        </div>
      ) : null}
      {nada ? null : (
        <p className="enviar-total">
          Total estimado <strong className="f4-num">{formatBRL(previa.totalCentavos)}</strong>
        </p>
      )}
    </BottomSheet>
  );
}
