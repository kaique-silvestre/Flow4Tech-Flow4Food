import { Button, Notice, Skeleton } from "@flow4tech/design-system";
import { Link } from "@tanstack/react-router";

export function SemPermissaoDeComandas() {
  return <Notice tone="info">Você não tem permissão para ver as comandas.</Notice>;
}

export function CarregandoComanda() {
  return <Skeleton rows={4} label="Carregando a comanda" />;
}

export function ErroDaComanda({ onTentarDeNovo }: { onTentarDeNovo: () => void }) {
  return (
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
  );
}

export function ComandaForaDaLista() {
  return (
    <Notice tone="info" action={<Link to="/salao">Voltar às comandas</Link>}>
      Esta comanda não está mais aberta ou não é sua.
    </Notice>
  );
}
