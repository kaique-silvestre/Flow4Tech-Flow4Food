import {
  Button,
  LogItem,
  LogList,
  Notice,
  SectionCard,
  Select,
  Skeleton,
  StatCard,
  StatGrid,
} from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { AtoSheet } from "../organizacoes/AtoSheet";
import type { Ficha } from "../organizacoes/api";
import { CHAVE_DAS_ORGANIZACOES } from "../organizacoes/consultas";
import { dataHora, usoDoLimite } from "../organizacoes/texto";
import { trocarPlano } from "./api";
import { CHAVE_DOS_PLANOS, usePlanos } from "./consultas";
import { lerRetencaoDaOrganizacao } from "./retencao";
import { resumoDoPlano } from "./texto";

/** The plan tab of the card of an organization (F4-0285): the plan it is on, what it uses against the limits and the history of the switches. Switching asks a reason and refuses a plan below the use. */
export function PlanoAba({
  ficha,
  encerrada,
  podeGerenciar,
  podeVer,
}: {
  ficha: Ficha;
  encerrada: boolean;
  podeGerenciar: boolean;
  podeVer: boolean;
}) {
  const queryClient = useQueryClient();
  const { resumo } = ficha;
  const [trocando, setTrocando] = useState(false);
  const [escolhido, setEscolhido] = useState("");
  const [aviso, setAviso] = useState<string | undefined>();
  const planos = usePlanos(podeVer || podeGerenciar);
  const ofertados = (planos.data ?? []).filter((p) => p.ativo && p.id !== resumo.planoId);
  const retencao = useQuery({
    queryKey: ["control", "organizacoes", "retencao", resumo.id, resumo.planoId],
    queryFn: () => lerRetencaoDaOrganizacao(resumo.id),
    enabled: podeVer || podeGerenciar,
    retry: false,
  });
  const trocas = ficha.historico.filter((e) => e.acao === "organizacao:trocar-plano");

  return (
    <>
      {aviso ? (
        <Notice
          tone="info"
          action={
            <Button size="sm" variant="ghost" onClick={() => setAviso(undefined)}>
              Dispensar
            </Button>
          }
        >
          {aviso}
        </Notice>
      ) : null}
      <StatGrid label="Plano e uso">
        <StatCard
          label="Plano"
          value={resumo.planoNome ?? "Sem plano"}
          note={resumo.planoNome === null ? "vale o limite padrão de unidades" : undefined}
        />
        <StatCard label="Usuários ativos" value={usoDoLimite(resumo.usuarios, resumo.limiteDeUsuarios)} />
        <StatCard label="Unidades" value={usoDoLimite(resumo.unidades, resumo.limiteDeUnidades)} />
      </StatGrid>
      {podeVer || podeGerenciar ? (
        <SectionCard
          title="Retenção efetiva"
          description="O plano manda no prazo dos dados quentes; as outras categorias seguem os Parâmetros."
        >
          {retencao.isError ? (
            <Notice tone="error">Não foi possível carregar a retenção.</Notice>
          ) : retencao.data === undefined ? (
            <Skeleton rows={2} label="Carregando a retenção" />
          ) : (
            <>
              <StatGrid label="Retenção efetiva">
                <StatCard
                  label="Dados quentes"
                  value={`${retencao.data.quenteEfetivoMeses} meses`}
                  note={
                    retencao.data.quenteDoPlanoMeses === null
                      ? "prazo global"
                      : `definido pelo plano ${retencao.data.planoNome ?? ""}`
                  }
                />
                <StatCard label="Financeiro" value={`${retencao.data.global.financeiroMeses} meses`} />
                <StatCard label="Vendas" value={`${retencao.data.global.vendasMeses} meses`} />
                <StatCard label="Auditoria" value={`${retencao.data.global.auditoriaMeses} meses`} />
              </StatGrid>
              <p className="ct-sub">
                {retencao.data.exclusaoDefinitivaLigada
                  ? "Exclusão definitiva ligada."
                  : "Exclusão definitiva desligada: nada é apagado."}
              </p>
            </>
          )}
        </SectionCard>
      ) : null}
      <SectionCard
        title="Trocas de plano"
        description="O limite próprio de unidades da organização, quando existe, vale sobre o do plano."
        actions={
          podeGerenciar && !encerrada ? (
            <Button size="sm" onClick={() => setTrocando(true)}>
              Trocar plano
            </Button>
          ) : null
        }
      >
        {trocas.length === 0 ? (
          <p className="ct-sub">Nenhuma troca de plano registrada.</p>
        ) : (
          <LogList label="Trocas de plano desta organização">
            {trocas.map((e) => (
              <LogItem
                key={`${e.em}-${e.acao}`}
                title="Trocou o plano"
                detail={[e.por, dataHora(e.em), e.motivo].filter(Boolean).join(" · ")}
              />
            ))}
          </LogList>
        )}
      </SectionCard>
      <AtoSheet
        aberta={trocando}
        aoFechar={() => setTrocando(false)}
        titulo="Trocar o plano da organização"
        descricao="O plano novo não pode ter limite abaixo do que a organização já usa."
        confirmar="Trocar plano"
        valido={escolhido !== ""}
        campos={
          <Select label="Novo plano" value={escolhido} onChange={(e) => setEscolhido(e.target.value)}>
            <option value="">Escolha um plano</option>
            {ofertados.map((p) => (
              <option key={p.id} value={p.id}>
                {resumoDoPlano(p)}
              </option>
            ))}
          </Select>
        }
        enviar={(motivo) => trocarPlano(resumo.id, escolhido, motivo)}
        aoConcluir={() => {
          setTrocando(false);
          setEscolhido("");
          setAviso("Plano trocado.");
          void queryClient.invalidateQueries({ queryKey: CHAVE_DAS_ORGANIZACOES });
          void queryClient.invalidateQueries({ queryKey: CHAVE_DOS_PLANOS });
        }}
      />
    </>
  );
}
