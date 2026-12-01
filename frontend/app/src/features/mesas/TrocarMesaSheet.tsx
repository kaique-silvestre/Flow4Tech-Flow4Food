import { BottomSheet, Button } from "@flow4tech/design-system";
import { SeloDaMesa } from "./SeloDaMesa";
import { nomeDaMesa } from "./tipos";
import type { Troca } from "./troca";

/** "Trocar de mesa" on the phone and the tablet: the other tables of the unit, one tap selects, the accent button moves. */
export function TrocarMesaSheet({ troca, onClose }: { troca: Troca | null; onClose: () => void }) {
  const comanda = troca?.comanda ?? null;
  const enviando = troca?.enviando ?? false;
  const destino = troca?.destino;

  return (
    <BottomSheet
      open={comanda !== null}
      onOpenChange={(aberta) => {
        if (!aberta) {
          onClose();
        }
      }}
      title="Trocar de mesa"
      trail={["Mesas", "Trocar de mesa"]}
      description={
        comanda
          ? `${comanda.numeroTexto}${troca?.atual ? ` está em ${nomeDaMesa(troca.atual)}` : ""}. Escolha a nova mesa.`
          : undefined
      }
      error={troca?.erro}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onClose} disabled={enviando}>
            Voltar
          </Button>
          <Button loading={enviando} disabled={destino === undefined} onClick={() => void troca?.mover()}>
            {destino ? `Mover para ${nomeDaMesa(destino)}` : "Mover"}
          </Button>
        </>
      }
    >
      {troca === null || troca.outras.length === 0 ? (
        <p className="mesa-nota">Não há outra mesa cadastrada nesta unidade.</p>
      ) : (
        <ul className="mesa-opcoes" aria-label="Mesas disponíveis">
          {troca.outras.map((mesa) => (
            <li key={mesa.id}>
              <button
                type="button"
                className="mesa-opcao"
                aria-pressed={destino?.id === mesa.id}
                disabled={enviando}
                onClick={() => troca.escolher(mesa.id)}
              >
                <span className="f4-num">{nomeDaMesa(mesa)}</span>
                <SeloDaMesa status={mesa.status} />
              </button>
            </li>
          ))}
        </ul>
      )}
    </BottomSheet>
  );
}
