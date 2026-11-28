import { BottomSheet, Button, Chip, Keypad, TextField } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import { api } from "../sessao/sessao";
import { acharMesaPorNumero, type Comanda, type Mesa, paraComanda } from "./tipos";

const MAXIMO_DIGITOS = 3;
const CHIPS_VISIVEIS = 6;

interface Props {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  mesas: readonly Mesa[];
  comandas: readonly Comanda[];
  /** Computer: a centered window with a text field already focused (prototype `.qp`, N): digits are a table or comanda number, anything else is a name; Enter confirms. */
  janela?: boolean;
}

type Etapa = "teclado" | "nome" | "ocupada";

/**
 * New comanda by keypad (docs/design/refs/salao/04.png): a huge entry, free-table chips when the unit uses tables, 12 keys, "Dar um nome" and an OK that stays off until there is a value.
 * With tables the entry names a table ("Mesa 12"); without them it names the comanda ("Comanda 7"). An occupied table asks before opening another comanda on it.
 */
export function NovaComandaSheet({ open, onOpenChange, mesas, comandas, janela = false }: Props) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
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

  const livres = mesas.filter((m) => m.status === "livre").slice(0, CHIPS_VISIVEIS);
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

  async function abrir(corpo: { identificacao?: string; mesaId?: string }) {
    setErro(undefined);
    setEnviando(true);
    try {
      const { data, response } = await api.POST("/comandas", {
        body: { identificacao: corpo.identificacao ?? null, mesaId: corpo.mesaId ?? null, pessoas: null },
      });
      if (data) {
        const comanda = paraComanda(data as unknown as Record<string, unknown>);
        await Promise.all([
          queryClient.invalidateQueries({ queryKey: ["comandas"] }),
          queryClient.invalidateQueries({ queryKey: ["mesas"] }),
        ]);
        onOpenChange(false);
        await navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: comanda.id } });
      } else if (response.status === 409) {
        setErro("Esta unidade não usa mesas. Atualize a tela.");
        await queryClient.invalidateQueries({ queryKey: ["mesas"] });
      } else if (response.status === 403) {
        setErro("Você não tem permissão para abrir comandas.");
      } else {
        setErro("Não foi possível abrir. Confira o número e tente de novo.");
      }
    } catch {
      setErro("Sem conexão. Tente de novo.");
    } finally {
      setEnviando(false);
    }
  }

  async function confirmar(jaConfirmouOcupada = false) {
    if (etapa === "nome" || (janela && !mesaPorChip && !numerico)) {
      await abrir({ identificacao: (janela ? texto : nome).trim() });
      return;
    }

    if (!usaMesas) {
      await abrir({ identificacao: `Comanda ${digitosEf}` });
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

    await abrir({ mesaId: mesaAlvo.id });
  }

  const existentes = mesaAlvo ? comandas.filter((c) => c.mesaId === mesaAlvo.id) : [];

  if (etapa === "ocupada" && mesaAlvo) {
    const reservada = mesaAlvo.status === "reservada";
    return (
      <BottomSheet
        open={open}
        onOpenChange={onOpenChange}
        janela={janela}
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
                  void navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: c.id } });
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
        title="Dar um nome"
        description="Por exemplo, o nome de quem pediu."
        error={erro}
        loading={enviando}
        footer={
          <>
            <Button variant="secondary" onClick={() => setEtapa("teclado")} disabled={enviando}>
              Voltar
            </Button>
            <Button loading={enviando} disabled={!podeConfirmar} onClick={() => void confirmar()}>
              OK
            </Button>
          </>
        }
      >
        <TextField
          label="Nome da comanda"
          value={nome}
          maxLength={40}
          autoFocus
          autoComplete="off"
          onChange={(e) => setNome(e.target.value)}
        />
      </BottomSheet>
    );
  }

  const chips =
    usaMesas && livres.length > 0 ? (
      <div className="nova-chips" role="group" aria-label="Mesas livres">
        {livres.map((mesa) => (
          <Chip
            key={mesa.id}
            selected={mesaEscolhida === mesa.id}
            onClick={() => {
              setMesaEscolhida((atual) => (atual === mesa.id ? null : mesa.id));
              setDigitos("");
              setTexto("");
              setErro(undefined);
            }}
          >
            {mesa.identificacao}
          </Chip>
        ))}
      </div>
    ) : null;

  if (janela) {
    return (
      <BottomSheet
        open={open}
        onOpenChange={onOpenChange}
        janela
        title="Nova comanda"
        description={
          usaMesas
            ? "Digite o número da mesa ou um nome e tecle Enter."
            : "Digite o número da comanda ou um nome e tecle Enter."
        }
        error={erro}
        loading={enviando}
        footer={
          <>
            <Button variant="secondary" onClick={() => onOpenChange(false)} disabled={enviando}>
              Cancelar
            </Button>
            <Button loading={enviando} disabled={!podeConfirmar} onClick={() => void confirmar()}>
              OK
            </Button>
          </>
        }
      >
        <form
          onSubmit={(e) => {
            e.preventDefault();
            if (podeConfirmar && !enviando) {
              void confirmar();
            }
          }}
        >
          <TextField
            label={usaMesas ? "Mesa ou nome" : "Número ou nome"}
            value={texto}
            maxLength={40}
            autoFocus
            autoComplete="off"
            onChange={(e) => {
              setErro(undefined);
              setMesaEscolhida(null);
              setTexto(e.target.value);
            }}
          />
        </form>
        {chips}
      </BottomSheet>
    );
  }

  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      title="Nova comanda"
      description={usaMesas ? "Digite o número da mesa." : "Digite o número da comanda."}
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
        <span className="nova-rotulo">{rotulo}</span> {entrada === "" ? "—" : entrada}
      </p>
      {chips}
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
