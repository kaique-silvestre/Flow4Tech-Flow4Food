import {
  BottomSheet,
  Button,
  Notice,
  OptionList,
  Skeleton,
  Stepper,
  TextField,
  useFaixa,
} from "@flow4tech/design-system";
import { useContext, useEffect, useState } from "react";
import { useCaixaNaTela } from "./comanda/useCaixaNaTela";
import { CamposDoMotivo, NomeDaComanda, useMotivo } from "./Folhas";
import type { Garcom } from "./historico";
import type { CodigoDeMotivo, ItemDaConta } from "./rodada";
import type { Comanda } from "./tipos";

interface AlterarItemProps {
  item: ItemDaConta | null;
  onOpenChange: (open: boolean) => void;
  onSalvar: (quantidade: number, observacao: string | null) => void;
}

/** Quantity and note of a launched item. To remove it, cancel it (that asks for a reason). The price stays the one frozen at launch. */
export function AlterarItemSheet({ item, onOpenChange, onSalvar }: AlterarItemProps) {
  const nome = useContext(NomeDaComanda);
  const [quantidade, setQuantidade] = useState(1);
  const [observacao, setObservacao] = useState("");
  // biome-ignore lint/correctness/useExhaustiveDependencies: the form restarts when ANOTHER item is opened, so the item id is the trigger.
  useEffect(() => {
    setQuantidade(item?.quantidade ?? 1);
    setObservacao(item?.observacao ?? "");
  }, [item?.id]);

  const igual = item !== null && quantidade === item.quantidade && observacao.trim() === (item.observacao ?? "");
  return (
    <BottomSheet
      open={item !== null}
      onOpenChange={onOpenChange}
      title="Alterar item"
      trail={[nome, "Alterar item"]}
      description={item ? `${item.produtoNome}. O preço continua o do lançamento.` : undefined}
      footer={
        <>
          <Button variant="secondary" onClick={() => onOpenChange(false)}>
            Voltar
          </Button>
          <Button
            disabled={igual}
            onClick={() => onSalvar(quantidade, observacao.trim() === "" ? null : observacao.trim())}
          >
            Salvar
          </Button>
        </>
      }
    >
      <div className="alterar-quantidade">
        <span>Quantidade</span>
        <Stepper label={item?.produtoNome ?? "Item"} value={quantidade} min={1} onChange={setQuantidade} />
      </div>
      <TextField
        label="Observação"
        value={observacao}
        maxLength={200}
        autoComplete="off"
        onChange={(e) => setObservacao(e.target.value)}
      />
    </BottomSheet>
  );
}

interface DadosProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  comanda: Pick<Comanda, "pessoas" | "observacao">;
  onSalvar: (pessoas: number | null, observacao: string | null) => void;
}

/** Head count (1 to 999, or empty) and the general note, saved together. */
export function DadosDaComandaSheet({ open, onOpenChange, comanda, onSalvar }: DadosProps) {
  const nome = useContext(NomeDaComanda);
  const [pessoas, setPessoas] = useState("");
  const [observacao, setObservacao] = useState("");
  useEffect(() => {
    if (open) {
      setPessoas(comanda.pessoas === null ? "" : String(comanda.pessoas));
      setObservacao(comanda.observacao ?? "");
    }
  }, [open, comanda.pessoas, comanda.observacao]);

  const numero = pessoas.trim() === "" ? null : Number(pessoas);
  const pessoasOk = numero === null || (Number.isInteger(numero) && numero >= 1 && numero <= 999);
  const nota = observacao.trim() === "" ? null : observacao.trim();
  const igual = numero === comanda.pessoas && nota === comanda.observacao;
  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      title="Pessoas e observação"
      trail={[nome, "Pessoas e observação"]}
      footer={
        <>
          <Button variant="secondary" onClick={() => onOpenChange(false)}>
            Voltar
          </Button>
          <Button disabled={!pessoasOk || igual} onClick={() => onSalvar(numero, nota)}>
            Salvar
          </Button>
        </>
      }
    >
      <TextField
        label="Número de pessoas"
        inputMode="numeric"
        value={pessoas}
        maxLength={3}
        autoComplete="off"
        error={pessoasOk ? undefined : "Use um número de 1 a 999."}
        onChange={(e) => setPessoas(e.target.value.replace(/\D/g, ""))}
      />
      <TextField
        label="Observação da comanda"
        value={observacao}
        maxLength={200}
        autoComplete="off"
        onChange={(e) => setObservacao(e.target.value)}
      />
    </BottomSheet>
  );
}

interface GarcomProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  garcomAtualId: string;
  garcons: { carregando: boolean; erro: boolean; dados: readonly Garcom[] | undefined; recarregar: () => void };
  onTrocar: (garcomId: string) => void;
}

/** One tap picks the account, a second confirms; the current waiter is not offered. */
export function TrocarGarcomSheet({ open, onOpenChange, garcomAtualId, garcons, onTrocar }: GarcomProps) {
  const nome = useContext(NomeDaComanda);
  const [escolhido, setEscolhido] = useState<string | null>(null);
  useEffect(() => {
    if (open) {
      setEscolhido(null);
    }
  }, [open]);

  const outros = (garcons.dados ?? []).filter((g) => g.id !== garcomAtualId);
  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      title="Trocar de garçom"
      trail={[nome, "Trocar de garçom"]}
      description="A comanda passa a ser de quem você escolher."
      footer={
        <>
          <Button variant="secondary" onClick={() => onOpenChange(false)}>
            Voltar
          </Button>
          <Button disabled={escolhido === null} onClick={() => escolhido && onTrocar(escolhido)}>
            Trocar
          </Button>
        </>
      }
    >
      {garcons.carregando ? (
        <Skeleton rows={3} label="Carregando a equipe" />
      ) : garcons.erro ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={garcons.recarregar}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar a equipe.
        </Notice>
      ) : outros.length === 0 ? (
        <p className="comanda-vazio">Não há outra pessoa na equipe desta unidade.</p>
      ) : (
        <OptionList
          label="Garçom"
          options={outros.map((g) => ({ value: g.id, label: g.nome }))}
          value={escolhido}
          onChange={setEscolhido}
        />
      )}
    </BottomSheet>
  );
}

interface CancelarComandaProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  numeroTexto: string;
  /** What blocks it now (no signal, actions of the comanda waiting in the queue); null when it can go. */
  bloqueio: string | null;
  enviando: boolean;
  erro: string | undefined;
  onCancelar: (motivo: CodigoDeMotivo, texto: string) => void;
}

/** The two steps of cancelling a whole comanda, as a sheet and as the box of the computer say them. */
function usePassosDoCancelamento({ numeroTexto }: CancelarComandaProps) {
  const campos = useMotivo(undefined);
  const [confirmando, setConfirmando] = useState(false);
  return {
    campos,
    confirmando,
    setConfirmando,
    titulo: confirmando ? `Cancelar a comanda ${numeroTexto}?` : "Cancelar comanda",
    descricao: confirmando
      ? "Todos os itens saem da conta. Isso não pode ser desfeito."
      : "Só vale sem pagamentos e precisa de conexão. Escolha o motivo.",
  };
}

/** On the computer: the box on top of the bill (prototype `.cwarn`). */
function CaixaDeCancelamentoDaComanda(props: CancelarComandaProps) {
  const { onOpenChange, bloqueio, enviando, erro, onCancelar } = props;
  const { campos, confirmando, setConfirmando, titulo, descricao } = usePassosDoCancelamento(props);
  const caixa = useCaixaNaTela<HTMLFieldSetElement>(() => onOpenChange(false), "select");
  // The confirmation puts the focus on the way back, never on the button that cannot be undone.
  useEffect(() => {
    if (confirmando) {
      caixa.current?.querySelector<HTMLElement>("[data-voltar]")?.focus();
    }
  }, [confirmando, caixa]);
  return (
    <fieldset ref={caixa} className="co-aviso" data-forte aria-label={titulo} aria-busy={enviando || undefined}>
      <b>{titulo}</b>
      <p>{descricao}</p>
      {bloqueio ? <Notice tone="info">{bloqueio}</Notice> : null}
      {confirmando ? null : <CamposDoMotivo campos={campos} emLista={false} rotulo="Motivo do cancelamento" />}
      {erro ? (
        <p role="alert" className="f4-field-error">
          {erro}
        </p>
      ) : null}
      <div className="co-botoes">
        {confirmando ? (
          <Button
            key="confirmar"
            variant="danger"
            size="sm"
            loading={enviando}
            onClick={() => campos.motivo && onCancelar(campos.motivo, campos.texto.trim())}
          >
            Cancelar comanda
          </Button>
        ) : (
          <Button
            key="continuar"
            variant="danger"
            size="sm"
            disabled={!campos.valido || bloqueio !== null}
            onClick={() => setConfirmando(true)}
          >
            Continuar
          </Button>
        )}
        <Button
          variant="secondary"
          size="sm"
          data-voltar
          disabled={enviando}
          onClick={() => (confirmando ? setConfirmando(false) : onOpenChange(false))}
        >
          Voltar
        </Button>
      </div>
    </fieldset>
  );
}

function FolhaDeCancelamentoDaComanda(props: CancelarComandaProps) {
  const { open, onOpenChange, bloqueio, enviando, erro, onCancelar } = props;
  const nome = useContext(NomeDaComanda);
  const { campos, confirmando, setConfirmando, titulo, descricao } = usePassosDoCancelamento(props);
  const { setMotivo, setTexto } = campos;
  useEffect(() => {
    if (open) {
      setMotivo(null);
      setTexto("");
      setConfirmando(false);
    }
  }, [open, setMotivo, setTexto, setConfirmando]);

  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      title={titulo}
      trail={[nome, "Cancelar comanda"]}
      description={descricao}
      error={erro}
      loading={enviando}
      footer={
        confirmando ? (
          <>
            <Button variant="secondary" onClick={() => setConfirmando(false)} disabled={enviando}>
              Voltar
            </Button>
            <Button loading={enviando} onClick={() => campos.motivo && onCancelar(campos.motivo, campos.texto.trim())}>
              Cancelar comanda
            </Button>
          </>
        ) : (
          <>
            <Button variant="secondary" onClick={() => onOpenChange(false)}>
              Voltar
            </Button>
            <Button disabled={!campos.valido || bloqueio !== null} onClick={() => setConfirmando(true)}>
              Continuar
            </Button>
          </>
        )
      }
    >
      {bloqueio ? <Notice tone="info">{bloqueio}</Notice> : null}
      {confirmando ? null : <CamposDoMotivo campos={campos} emLista rotulo="Motivo do cancelamento" />}
    </BottomSheet>
  );
}

/** Cancelling a whole comanda: reason from the standard list, then an explicit confirmation. It needs a connection (it never waits in the queue). */
export function CancelarComandaSheet(props: CancelarComandaProps) {
  if (useFaixa() !== "computador") {
    return <FolhaDeCancelamentoDaComanda {...props} />;
  }

  return props.open ? <CaixaDeCancelamentoDaComanda {...props} /> : null;
}
