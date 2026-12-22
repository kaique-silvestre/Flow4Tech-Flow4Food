import { BottomSheet, Button, Chip, Keypad, TextField } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { type ComponentType, useEffect, useState } from "react";
import { enfileirarAbertura } from "../fila/fila";
import { api } from "../sessao/sessao";
import { acharMesaPorNumero, type Comanda, type Mesa, nomeExibido, paraComanda } from "./tipos";
import { uuidv7 } from "./uuid";

const MAXIMO_DIGITOS = 3;
const CHIPS_VISIVEIS = 6;
const TRILHA = ["Comandas", "Nova comanda"] as const;

/** What the computer's window draws: one field for a number or a name, and the free tables. */
export interface PropsDaJanela {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  usaMesas: boolean;
  livres: readonly Mesa[];
  texto: string;
  onTexto: (texto: string) => void;
  mesaEscolhida: Mesa | undefined;
  onMesa: (id: string) => void;
  /** The table the typed number refers to, when there is one. */
  mesaDigitada: Mesa | undefined;
  podeConfirmar: boolean;
  onConfirmar: () => void;
  enviando: boolean;
  erro: string | undefined;
}

interface Props {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  mesas: readonly Mesa[];
  comandas: readonly Comanda[];
  /** Computer: the centered window with a text field already focused (prototype `.qp`, N), handed in by the web screen so the phone does not download it. */
  Janela?: ComponentType<PropsDaJanela> | undefined;
}

type Etapa = "teclado" | "nome" | "ocupada";

/** What the keypad says will happen on OK, under the number. */
function situacaoDaEntrada(usaMesas: boolean, numero: string, mesa: Mesa | undefined, haLivres: boolean): string {
  if (numero === "") {
    if (!usaMesas) {
      return "Digite o número da comanda";
    }

    return haLivres ? "Digite o número ou toque numa mesa livre" : "Digite o número da mesa";
  }

  if (!usaMesas) {
    return `Comanda ${numero} será aberta agora`;
  }

  if (!mesa) {
    return `Não há mesa com o número ${numero}`;
  }

  if (mesa.status === "livre") {
    return `Mesa ${mesa.identificacao} será aberta agora`;
  }

  const estado = mesa.status === "reservada" ? "está reservada" : "já está ocupada";
  return `Mesa ${mesa.identificacao} ${estado}: o OK pergunta antes de abrir`;
}

/**
 * New comanda by keypad (prototype `#m=mobile&sheet=keypad`): a huge entry, free-table chips when the unit uses tables, 12 keys, "Dar um nome" and an OK that stays off until there is a value.
 * With tables the entry names a table ("Mesa 12"); without them it names the comanda ("Comanda 7"). An occupied table asks before opening another comanda on it.
 */
export function NovaComandaSheet({ open, onOpenChange, mesas, comandas, Janela }: Props) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const janela = Janela !== undefined;
  const usaMesas = mesas.length > 0;
  const [etapa, setEtapa] = useState<Etapa>("teclado");
  const [digitos, setDigitos] = useState("");
  const [mesaEscolhida, setMesaEscolhida] = useState<string | null>(null);
  const [nome, setNome] = useState("");
  const [texto, setTexto] = useState("");
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string | undefined>(undefined);

  useEffect(() => {
    if (open) {
      setEtapa("teclado");
      setDigitos("");
      setMesaEscolhida(null);
      setNome("");
      setTexto("");
      setErro(undefined);
      setEnviando(false);
    }
  }, [open]);

  const livres = usaMesas ? mesas.filter((m) => m.status === "livre").slice(0, CHIPS_VISIVEIS) : [];
  const mesaPorChip = mesas.find((m) => m.id === mesaEscolhida);
  const numerico = /^\d+$/.test(texto.trim());
  const digitosEf = janela ? (numerico ? texto.trim() : "") : digitos;
  const mesaDigitada = usaMesas && digitosEf !== "" ? acharMesaPorNumero(mesas, digitosEf) : undefined;
  const mesaAlvo = mesaPorChip ?? mesaDigitada;
  const rotulo = usaMesas ? "Mesa" : "Comanda";
  const entrada = mesaPorChip ? mesaPorChip.identificacao : digitosEf;
  const podeConfirmar = janela
    ? texto.trim() !== "" || mesaPorChip !== undefined
    : etapa === "nome"
      ? nome.trim() !== ""
      : entrada !== "";

  /** No signal: the opening waits in the queue under the id made here and goes when the signal returns (ADR-015). The sheet closes; the queue bar shows it. */
  function deixarNaFila(id: string, corpo: { identificacao?: string; mesaId?: string }, titulo: string) {
    enfileirarAbertura({
      comandaId: id,
      abertura: { identificacao: corpo.identificacao ?? null, mesaId: corpo.mesaId ?? null },
      titulo,
      detalhe: "Abre quando a conexão voltar",
    });
    onOpenChange(false);
  }

  async function abrir(corpo: { identificacao?: string; mesaId?: string }, titulo: string) {
    setErro(undefined);
    setEnviando(true);
    // The id is made before the request: if the answer is lost, the same id goes again from the queue and it is still one comanda.
    const id = uuidv7();
    try {
      if (!navigator.onLine) {
        deixarNaFila(id, corpo, titulo);
        return;
      }

      const { data, response } = await api.POST("/comandas", {
        body: { id, identificacao: corpo.identificacao ?? null, mesaId: corpo.mesaId ?? null, pessoas: null },
      });
      if (data) {
        const comanda = paraComanda(data as unknown as Record<string, unknown>);
        await Promise.all([
          queryClient.invalidateQueries({ queryKey: ["comandas"] }),
          queryClient.invalidateQueries({ queryKey: ["mesas"] }),
        ]);
        onOpenChange(false);
        await navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: comanda.id }, search: true });
      } else if (response.status === 409) {
        setErro("Esta unidade não usa mesas. Atualize a tela.");
        await queryClient.invalidateQueries({ queryKey: ["mesas"] });
      } else if (response.status === 403) {
        setErro("Você não tem permissão para abrir comandas.");
      } else {
        setErro("Não foi possível abrir. Confira o número e tente de novo.");
      }
    } catch {
      deixarNaFila(id, corpo, titulo);
    } finally {
      setEnviando(false);
    }
  }

  async function confirmar(jaConfirmouOcupada = false) {
    if (etapa === "nome" || (janela && !mesaPorChip && !numerico)) {
      const digitado = (janela ? texto : nome).trim();
      await abrir({ identificacao: digitado }, digitado);
      return;
    }

    if (!usaMesas) {
      await abrir({ identificacao: `Comanda ${digitosEf}` }, `Comanda ${digitosEf}`);
      return;
    }

    if (!mesaAlvo) {
      setErro(`Não existe a mesa ${digitosEf}.`);
      return;
    }

    if (mesaAlvo.status !== "livre" && !jaConfirmouOcupada) {
      setEtapa("ocupada");
      return;
    }

    await abrir({ mesaId: mesaAlvo.id }, `Mesa ${mesaAlvo.identificacao}`);
  }

  function escolherMesa(id: string) {
    setMesaEscolhida((atual) => (atual === id ? null : id));
    setDigitos("");
    setTexto("");
    setErro(undefined);
  }

  const existentes = mesaAlvo ? comandas.filter((c) => c.mesaId === mesaAlvo.id) : [];

  if (etapa === "ocupada" && mesaAlvo) {
    const reservada = mesaAlvo.status === "reservada";
    return (
      <BottomSheet
        open={open}
        onOpenChange={onOpenChange}
        janela={janela}
        trail={TRILHA}
        title={`Mesa ${mesaAlvo.identificacao} ${reservada ? "está reservada" : "já está ocupada"}`}
        description={
          reservada
            ? "Se é o cliente da reserva, marque Chegou em Reservas. Quer abrir uma comanda mesmo assim?"
            : existentes.length > 0
              ? "Já existe comanda aberta nesta mesa. Quer abrir mais uma?"
              : "A mesa tem uma comanda aberta (de outra pessoa). Quer abrir mais uma?"
        }
        error={erro}
        loading={enviando}
        footer={
          <>
            <Button variant="secondary" onClick={() => setEtapa("teclado")} disabled={enviando}>
              Voltar
            </Button>
            <Button loading={enviando} onClick={() => void confirmar(true)}>
              {reservada ? "Abrir mesmo assim" : "Abrir outra comanda"}
            </Button>
          </>
        }
      >
        <ul className="ocupada-lista" aria-label="Comandas já abertas nesta mesa">
          {existentes.map((c) => (
            <li key={c.id}>
              <Button
                variant="secondary"
                className="ocupada-item"
                onClick={() => {
                  onOpenChange(false);
                  void navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: c.id }, search: true });
                }}
              >
                {c.numeroTexto} · {c.identificacao}
              </Button>
            </li>
          ))}
        </ul>
      </BottomSheet>
    );
  }

  if (etapa === "nome") {
    return (
      <BottomSheet
        open={open}
        onOpenChange={onOpenChange}
        trail={["Comandas", "Dar um nome"]}
        title="Dar um nome"
        description="Para balcão, reserva ou grupo. Aparece assim na lista."
        error={erro}
        loading={enviando}
      >
        <div className="nova-nome">
          <TextField
            label="Nome da comanda"
            placeholder="Ex.: Dona Lúcia"
            value={nome}
            maxLength={40}
            autoFocus
            autoComplete="off"
            onChange={(e) => setNome(e.target.value)}
          />
          <Button loading={enviando} disabled={!podeConfirmar} onClick={() => void confirmar()}>
            OK
          </Button>
        </div>
        <Button variant="secondary" className="nova-voltar" onClick={() => setEtapa("teclado")} disabled={enviando}>
          Voltar ao teclado
        </Button>
      </BottomSheet>
    );
  }

  if (Janela) {
    return (
      <Janela
        open={open}
        onOpenChange={onOpenChange}
        usaMesas={usaMesas}
        livres={livres}
        texto={texto}
        onTexto={(valor) => {
          setErro(undefined);
          setMesaEscolhida(null);
          setTexto(valor);
        }}
        mesaEscolhida={mesaPorChip}
        onMesa={escolherMesa}
        mesaDigitada={mesaDigitada}
        podeConfirmar={podeConfirmar}
        onConfirmar={() => void confirmar()}
        enviando={enviando}
        erro={erro}
      />
    );
  }

  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      trail={TRILHA}
      title="Nova comanda"
      error={erro}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={() => setEtapa("nome")} disabled={enviando}>
            Dar um nome
          </Button>
          <Button loading={enviando} disabled={!podeConfirmar} onClick={() => void confirmar()}>
            OK
          </Button>
        </>
      }
    >
      <p
        className="nova-entrada f4-num"
        role="status"
        aria-live="polite"
        aria-label={`${rotulo} ${entrada === "" ? "em branco" : entrada}`}
      >
        {entrada === "" ? (
          <span className="nova-vazio">{usaMesas ? "Número da mesa" : "Número da comanda"}</span>
        ) : (
          <>
            <small>{rotulo}</small> {entrada}
          </>
        )}
      </p>
      <p className="nova-estado" aria-live="polite">
        {situacaoDaEntrada(usaMesas, entrada, mesaAlvo, livres.length > 0)}
      </p>
      {livres.length > 0 ? (
        <div className="nova-chips" role="group" aria-label="Mesas livres">
          {livres.map((mesa) => (
            <Chip key={mesa.id} selected={mesaEscolhida === mesa.id} onClick={() => escolherMesa(mesa.id)}>
              {nomeExibido({ identificacao: mesa.identificacao, mesaId: mesa.id })}
            </Chip>
          ))}
        </div>
      ) : null}
      <Keypad
        disabled={enviando}
        onDigit={(d) => {
          setErro(undefined);
          setMesaEscolhida(null);
          setDigitos((atual) =>
            atual.length >= MAXIMO_DIGITOS ? atual : atual === "" && d === "0" ? atual : atual + d,
          );
        }}
        onBackspace={() => {
          setMesaEscolhida(null);
          setDigitos((atual) => atual.slice(0, -1));
        }}
        onCancel={() => onOpenChange(false)}
      />
    </BottomSheet>
  );
}
