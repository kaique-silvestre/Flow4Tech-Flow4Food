import { Button, Checkbox, Notice, SectionCard, Select, Skeleton } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { chaves, definirPolitica, type Politica, usePolitica } from "./api";
import { DURACOES, mensagemDaRecusa } from "./texto";

interface Props {
  administrador: string;
  /** The profile may impersonate (the platform catalog), so the policy means something. */
  impersona: boolean;
  /** Only who holds `suporte:impersonar_politica_configurar` (the super admin) edits. */
  podeEditar: boolean;
}

/** The impersonation policy of ONE administrator, on their file (F4-0288, S13): write grant, longest session, reason. The organizations are the ones assigned to the person (their scope). */
export function PoliticaDeImpersonacao({ administrador, impersona, podeEditar }: Props) {
  const consulta = usePolitica(administrador, impersona);
  if (!impersona) {
    return (
      <SectionCard title="Impersonação">
        <p className="ct-sub">Este perfil não impersona.</p>
      </SectionCard>
    );
  }

  if (consulta.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button size="sm" onClick={() => void consulta.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar a política de impersonação.
      </Notice>
    );
  }

  if (consulta.data === undefined) {
    return <Skeleton rows={2} label="Carregando a política" />;
  }

  return <Formulario administrador={administrador} politica={consulta.data} podeEditar={podeEditar} />;
}

function resumo(p: Politica): string {
  return `${p.permiteEscrita ? "Leitura e escrita" : "Somente leitura"} · até ${Number(p.minutosMaximos)} min · motivo ${p.motivoObrigatorio ? "obrigatório" : "opcional"}`;
}

function Formulario({
  administrador,
  politica,
  podeEditar,
}: {
  administrador: string;
  politica: Politica;
  podeEditar: boolean;
}) {
  const queryClient = useQueryClient();
  const [escrita, setEscrita] = useState(politica.permiteEscrita);
  const [minutos, setMinutos] = useState(String(Number(politica.minutosMaximos)));
  const [motivo, setMotivo] = useState(politica.motivoObrigatorio);
  const [enviando, setEnviando] = useState(false);
  const [erro, setErro] = useState<string>();
  const [salvo, setSalvo] = useState(false);
  const alterada =
    escrita !== politica.permiteEscrita ||
    Number(minutos) !== Number(politica.minutosMaximos) ||
    motivo !== politica.motivoObrigatorio;
  const opcoes = [...new Set([...DURACOES, Number(politica.minutosMaximos)])].sort((a, b) => a - b);

  async function salvar() {
    setEnviando(true);
    setErro(undefined);
    setSalvo(false);
    const r = await definirPolitica(administrador, {
      permiteEscrita: escrita,
      minutosMaximos: Number(minutos),
      motivoObrigatorio: motivo,
    });
    setEnviando(false);
    if (r.ok) {
      queryClient.setQueryData(chaves.politica(administrador), r.valor);
      setSalvo(true);
    } else {
      setErro(mensagemDaRecusa[r.recusa]);
    }
  }

  if (politica.livre) {
    return (
      <SectionCard title="Impersonação">
        <p className="ct-sub">
          Super admin impersona sem restrição, sem motivo e sem limite de tempo (D15). A organização é sempre informada
          e todo ato é atribuído a ele.
        </p>
      </SectionCard>
    );
  }

  return (
    <SectionCard
      title="Política de impersonação"
      description={politica.padrao ? "Padrão do perfil, ainda não personalizada." : resumo(politica)}
    >
      <div className="ct-formulario">
        <Checkbox
          label="Pode entrar com escrita"
          description="Concessão individual (suporte:impersonar_escrita). Sem ela, só leitura."
          checked={escrita}
          disabled={!podeEditar}
          onChange={(e) => setEscrita(e.target.checked)}
        />
        <Select
          label="Tempo máximo"
          value={minutos}
          disabled={!podeEditar}
          onChange={(e) => setMinutos(e.target.value)}
        >
          {opcoes.map((d) => (
            <option key={d} value={d}>
              {d} minutos
            </option>
          ))}
        </Select>
        <Checkbox
          label="Motivo ou chamado obrigatório"
          checked={motivo}
          disabled={!podeEditar}
          onChange={(e) => setMotivo(e.target.checked)}
        />
        <p className="ct-nota">
          Organizações: as atribuídas a esta pessoa (o escopo dela). A política vale no servidor.
        </p>
        {erro ? <Notice tone="error">{erro}</Notice> : null}
        {salvo ? <Notice tone="info">Política salva.</Notice> : null}
        {podeEditar ? (
          <div className="ct-acoes">
            <Button onClick={() => void salvar()} loading={enviando} disabled={!alterada}>
              Salvar política
            </Button>
          </div>
        ) : null}
      </div>
    </SectionCard>
  );
}
