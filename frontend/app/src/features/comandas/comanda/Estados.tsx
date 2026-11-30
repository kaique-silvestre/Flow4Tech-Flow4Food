import { Button, Notice, Skeleton, useFaixa } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";

/** On the phone the comanda has the whole screen, without the tab bar: every state of it that has no header of its own offers the way back. */
export function VoltarNoCelular() {
  return useFaixa() === "celular" ? (
    <p className="comanda-voltar">
      <Link to="/salao" search={true}>
        Voltar às comandas
      </Link>
    </p>
  ) : null;
}

export function SemPermissaoDeComandas() {
  return (
    <>
      <VoltarNoCelular />
      <Notice tone="info">Você não tem permissão para ver as comandas.</Notice>
    </>
  );
}

export function CarregandoComanda() {
  return (
    <>
      <VoltarNoCelular />
      <Skeleton rows={4} label="Carregando a comanda" />
    </>
  );
}

export function ErroDaComanda({ onTentarDeNovo }: { onTentarDeNovo: () => void }) {
  return (
    <>
      <VoltarNoCelular />
      <Notice
        tone="error"
        action={
          <Button variant="secondary" onClick={onTentarDeNovo}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar a comanda.
      </Notice>
    </>
  );
}

export function ComandaForaDaLista() {
  return (
    <Notice
      tone="info"
      action={
        <Link to="/salao" search={true}>
          Voltar às comandas
        </Link>
      }
    >
      Esta comanda não está mais aberta ou não é sua.
    </Notice>
  );
}
