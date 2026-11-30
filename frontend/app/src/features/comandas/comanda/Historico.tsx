import { HistoricoSheet } from "../EdicaoSheets";
import { useHistorico } from "../historico";

interface Props {
  comandaId: string;
  open: boolean;
  onOpenChange: (aberto: boolean) => void;
  /** This person may read the history: it is asked for only when the sheet is open. */
  pode: boolean;
}

/** The history of the comanda. */
export function HistoricoDaComanda({ comandaId, open, onOpenChange, pode }: Props) {
  const historico = useHistorico(comandaId, open && pode);
  return (
    <HistoricoSheet
      open={open}
      onOpenChange={onOpenChange}
      agora={new Date()}
      historico={{
        carregando: historico.isPending && !historico.isError,
        erro: historico.isError,
        eventos: historico.data,
        recarregar: () => void historico.refetch(),
      }}
    />
  );
}
