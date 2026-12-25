import {
  Button,
  Checkbox,
  type Column,
  DataTable,
  EmptyState,
  Icon,
  MoneyField,
  Notice,
  Skeleton,
  TextField,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useAdministrador } from "../../administrador";
import { AtoSheet } from "../organizacoes/AtoSheet";
import { criar, editar, type Plano } from "./api";
import { CHAVE_DOS_PLANOS, usePlanos } from "./consultas";
import { RetencaoDoPlanoSheet } from "./RetencaoDoPlanoSheet";
import { limiteDoCampo, limiteEmTexto, precoEmTexto } from "./texto";

interface Rascunho {
  nome: string;
  /** Cents typed as digits ("" = no price). */
  preco: string;
  usuarios: string;
  unidades: string;
  ativo: boolean;
}

const VAZIO: Rascunho = { nome: "", preco: "", usuarios: "", unidades: "", ativo: true };

const deUmPlano = (p: Plano): Rascunho => ({
  nome: p.nome,
  preco: p.precoMensalEmCentavos === null ? "" : String(p.precoMensalEmCentavos),
  usuarios: p.limiteUsuarios === null ? "" : String(p.limiteUsuarios),
  unidades: p.limiteUnidades === null ? "" : String(p.limiteUnidades),
  ativo: p.ativo,
});

const colunasDe = (aoAbrirRetencao: ((p: Plano) => void) | undefined): readonly Column<Plano>[] => [
  {
    key: "nome",
    header: "Plano",
    cell: (p) => (
      <span className="ct-duas-linhas">
        <b>{p.nome}</b>
        {p.ativo ? null : <ToneBadge tone="neutral">Arquivado</ToneBadge>}
      </span>
    ),
  },
  { key: "preco", header: "Preço mensal", align: "end", cell: (p) => precoEmTexto(p.precoMensalEmCentavos) },
  { key: "usuarios", header: "Usuários", align: "end", cell: (p) => limiteEmTexto(p.limiteUsuarios) },
  { key: "unidades", header: "Unidades", align: "end", cell: (p) => limiteEmTexto(p.limiteUnidades) },
  {
    key: "organizacoes",
    header: "Organizações",
    align: "end",
    cell: (p) => (
      <span className="ct-duas-linhas">
        <b>{p.organizacoes}</b>
        {p.organizacoes > 0 ? <small>maior uso: {p.maiorUsoDeUsuarios} usuários</small> : null}
      </span>
    ),
  },
  ...(aoAbrirRetencao
    ? [
        {
          key: "retencao",
          header: "Retenção",
          align: "end" as const,
          cell: (p: Plano) => (
            <Button
              size="sm"
              variant="secondary"
              onClick={(e) => {
                e.stopPropagation();
                aoAbrirRetencao(p);
              }}
            >
              Quente (meses)
            </Button>
          ),
        },
      ]
    : []),
];

/** The plan catalog (F4-0285): editable here, never deleted (an archived plan is no longer offered). A limit is never taken below what an organization of the plan already uses: the server refuses it with the numbers. */
export function PlanosPage() {
  const queryClient = useQueryClient();
  const administrador = useAdministrador();
  const podeGerenciar = administrador.data?.permissoes.includes("plano:gerenciar") ?? false;
  const planos = usePlanos();
  // undefined = closed; null = a new plan; a plan = editing it.
  const [alvo, setAlvo] = useState<Plano | null | undefined>();
  const [rascunho, setRascunho] = useState<Rascunho>(VAZIO);
  const [aviso, setAviso] = useState<string | undefined>();
  const [retencaoDe, setRetencaoDe] = useState<Plano | undefined>();

  const abrir = (plano: Plano | null) => {
    setRascunho(plano === null ? VAZIO : deUmPlano(plano));
    setAlvo(plano);
  };
  const usuarios = limiteDoCampo(rascunho.usuarios);
  const unidades = limiteDoCampo(rascunho.unidades);
  const valido = rascunho.nome.trim() !== "" && usuarios !== undefined && unidades !== undefined;
  const dados = (motivo: string) => ({
    nome: rascunho.nome.trim(),
    precoMensalEmCentavos: rascunho.preco === "" ? null : Number(rascunho.preco),
    limiteUsuarios: usuarios ?? null,
    limiteUnidades: unidades ?? null,
    ativo: rascunho.ativo,
    motivo,
  });

  return (
    <>
      <div className="ct-cabeca-acoes">
        <p className="ct-sub">
          O catálogo é editável aqui. Um limite vazio é "sem limite"; nunca fica abaixo do que uma organização do plano
          já usa.
        </p>
        {podeGerenciar ? (
          <Button onClick={() => abrir(null)}>
            <Icon name="plus" size={16} /> Novo plano
          </Button>
        ) : null}
      </div>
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
      {planos.isError ? (
        <Notice
          tone="error"
          title="Não foi possível carregar os planos"
          action={
            <Button size="sm" onClick={() => void planos.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Verifique a conexão e tente de novo.
        </Notice>
      ) : planos.data === undefined ? (
        <Skeleton rows={4} label="Carregando os planos" />
      ) : (
        <DataTable
          caption="Planos"
          columns={colunasDe(podeGerenciar ? setRetencaoDe : undefined)}
          rows={planos.data}
          rowKey={(p) => p.id}
          tall
          {...(podeGerenciar ? { onRowClick: (p: Plano) => abrir(p) } : {})}
          empty={<EmptyState plain title="Nenhum plano" />}
        />
      )}
      <RetencaoDoPlanoSheet
        plano={retencaoDe}
        aoFechar={() => setRetencaoDe(undefined)}
        aoConcluir={() => {
          setAviso("Retenção do plano atualizada.");
          setRetencaoDe(undefined);
        }}
      />
      <AtoSheet
        aberta={alvo !== undefined}
        aoFechar={() => setAlvo(undefined)}
        titulo={alvo === null ? "Novo plano" : "Editar plano"}
        descricao="Preço em reais por mês; limite vazio = sem limite."
        confirmar="Salvar plano"
        valido={valido}
        campos={
          <>
            <TextField
              label="Nome"
              value={rascunho.nome}
              onChange={(e) => setRascunho({ ...rascunho, nome: e.target.value })}
            />
            <MoneyField
              label="Preço mensal"
              hint="Deixe em branco para um plano sem preço."
              digits={rascunho.preco}
              onDigitsChange={(preco) => setRascunho({ ...rascunho, preco })}
            />
            <TextField
              label="Limite de usuários"
              type="number"
              min={1}
              value={rascunho.usuarios}
              error={usuarios === undefined ? "Use um número inteiro a partir de 1, ou deixe em branco." : undefined}
              onChange={(e) => setRascunho({ ...rascunho, usuarios: e.target.value })}
            />
            <TextField
              label="Limite de unidades"
              type="number"
              min={1}
              value={rascunho.unidades}
              error={unidades === undefined ? "Use um número inteiro a partir de 1, ou deixe em branco." : undefined}
              onChange={(e) => setRascunho({ ...rascunho, unidades: e.target.value })}
            />
            <Checkbox
              label="Oferecido para novas trocas"
              description="Arquivar tira o plano da lista de escolha; as organizações que já estão nele continuam."
              checked={rascunho.ativo}
              onChange={(e) => setRascunho({ ...rascunho, ativo: e.target.checked })}
            />
          </>
        }
        enviar={(motivo) =>
          alvo === null || alvo === undefined ? criar(dados(motivo)) : editar(alvo.id, dados(motivo))
        }
        aoConcluir={() => {
          setAviso(alvo === null ? "Plano criado." : "Plano atualizado.");
          setAlvo(undefined);
          void queryClient.invalidateQueries({ queryKey: CHAVE_DOS_PLANOS });
        }}
      />
    </>
  );
}
