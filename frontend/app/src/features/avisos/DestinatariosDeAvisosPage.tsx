import { Button, EmptyState, Notice, SectionCard, Select, Skeleton, ToneBadge } from "@flow4tech/design-system";
import { useState } from "react";
import { TituloDaTela } from "../pagina/titulo";
import { usePermissoes } from "../sessao/permissoes";
import { Recusado, useDefinirDestinatarios, usePerfis, useTiposDeAviso } from "./dados";
import { ajustesDe, type Recebimento, recebimentoDe, rotuloDoTipo } from "./rotulos";
import "./avisos.css";

type Tipo = NonNullable<ReturnType<typeof useTiposDeAviso>["data"]>[number];

function Tipo({ tipo, perfis }: { tipo: Tipo; perfis: { id: string; nome: string }[] }) {
  const definir = useDefinirDestinatarios();
  const [escolhas, setEscolhas] = useState<Record<string, Recebimento>>(() =>
    Object.fromEntries(perfis.map((p) => [p.id, recebimentoDe(tipo.ajustes, p.id)])),
  );
  return (
    <SectionCard
      title={rotuloDoTipo(tipo.chave)}
      description={tipo.obrigatorio ? "Obrigatório: quem pode agir sempre recebe, não dá para desligar." : undefined}
      actions={<ToneBadge tone={tipo.gravidade === "critico" ? "alert" : "neutral"}>{tipo.area}</ToneBadge>}
    >
      <ul className="avs-linhas">
        {perfis.map((p) => (
          <li key={p.id}>
            <Select
              label={p.nome}
              value={escolhas[p.id] ?? "padrao"}
              disabled={tipo.obrigatorio}
              onChange={(e) => setEscolhas({ ...escolhas, [p.id]: e.target.value as Recebimento })}
            >
              <option value="padrao">Padrão (quem pode agir)</option>
              <option value="recebe">Recebe</option>
              <option value="nao-recebe">Não recebe</option>
            </Select>
          </li>
        ))}
      </ul>
      {definir.isError ? <Notice tone="error">Não foi possível salvar. Tente novamente.</Notice> : null}
      {definir.isSuccess ? <Notice tone="info">Salvo.</Notice> : null}
      <Button
        disabled={tipo.obrigatorio}
        loading={definir.isPending}
        onClick={() => definir.mutate({ tipo: tipo.chave, perfis: ajustesDe(escolhas) })}
      >
        Salvar
      </Button>
    </SectionCard>
  );
}

/** Who receives each kind of notice, by profile (`notificacao:destinatarios-definir`). The default is whoever may act; the required kinds are locked. */
export function DestinatariosDeAvisosPage() {
  const permissoes = usePermissoes();
  const pode = permissoes.carregado && permissoes.pode("notificacao:destinatarios-definir");
  const tipos = useTiposDeAviso(pode);
  const perfis = usePerfis(pode);
  const cabecalho = (
    <TituloDaTela
      titleId="avisos-dest-titulo"
      title="Quem recebe cada aviso"
      subtitle="Escolha por perfil. Sem escolha, recebe quem pode resolver."
    />
  );
  const corpo = () => {
    if (
      !permissoes.carregado ||
      (pode && (tipos.data === undefined || perfis.data === undefined) && !tipos.isError && !perfis.isError)
    ) {
      return <Skeleton rows={4} label="Carregando avisos" />;
    }

    if (!pode || tipos.error instanceof Recusado) {
      return <Notice tone="info">Você não tem permissão para escolher quem recebe os avisos.</Notice>;
    }

    if (tipos.isError || perfis.isError) {
      return (
        <Notice
          tone="error"
          action={
            <Button
              variant="secondary"
              onClick={() => {
                void tipos.refetch();
                void perfis.refetch();
              }}
            >
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar.
        </Notice>
      );
    }

    if (tipos.data === undefined || perfis.data === undefined) {
      return null;
    }

    if (tipos.data.length === 0) {
      return <EmptyState title="Nenhum tipo de aviso" />;
    }

    return tipos.data.map((t) => <Tipo key={t.chave} tipo={t} perfis={perfis.data} />);
  };

  return (
    <section className="avs-dest" aria-labelledby="avisos-dest-titulo">
      {cabecalho}
      {corpo()}
    </section>
  );
}
