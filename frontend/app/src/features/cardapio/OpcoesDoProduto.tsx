import type { components } from "@flow4tech/api-client";
import {
  BottomSheet,
  Button,
  Checkbox,
  formatBRL,
  MoneyField,
  Notice,
  SectionCard,
  Skeleton,
  Switch,
  TextField,
} from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { api } from "../sessao/sessao";
import { CHAVE_DA_GESTAO, comItem, enviar, useAtualizarCardapio } from "./dados";

type Grupo = components["schemas"]["GrupoDeOpcaoDto"];

const CHAVE_DOS_GRUPOS = [...CHAVE_DA_GESTAO, "grupos"];

function resumo(g: Grupo) {
  const opcoes = g.opcoes
    .filter((o) => o.ativa)
    .map((o) => (Number(o.precoCentavos) ? `${o.nome} +${formatBRL(Number(o.precoCentavos))}` : o.nome));
  const regra = Number(g.minimo) > 0 ? "Obrigatório" : "Opcional";
  return `${regra} · de ${g.minimo} a ${g.maximo} · ${opcoes.join(", ") || "sem opções ativas"}`;
}

async function carregar<T>(pedido: Promise<{ data?: T }>): Promise<T> {
  const { data } = await pedido;
  if (!data) {
    throw new Error("grupos");
  }

  return data;
}

/** Which option groups the product offers, and the groups themselves (they belong to the organization: a change shows in every product that uses them). */
export function OpcoesDoProduto({ produtoId }: { produtoId: string }) {
  const todos = useQuery({
    queryKey: CHAVE_DOS_GRUPOS,
    queryFn: () => carregar(api.GET("/cardapio/grupos-opcao")),
  });
  const chaveDoProduto = [...CHAVE_DOS_GRUPOS, produtoId];
  const doProduto = useQuery({
    queryKey: chaveDoProduto,
    queryFn: async () => {
      const params = { path: { id: produtoId } };
      return (await carregar(api.GET("/cardapio/produtos/{id}/grupos-opcao", { params }))).map((g) => g.id);
    },
  });
  const cliente = useQueryClient();
  const atualizar = useAtualizarCardapio();
  /** null = as the server has it. */
  const [escolha, setEscolha] = useState<string[] | null>(null);
  const [editando, setEditando] = useState<Grupo | "novo" | null>(null);
  const [salvando, setSalvando] = useState(false);
  const [resposta, setResposta] = useState<{ ok: boolean; mensagem: string }>();

  if (todos.isError || doProduto.isError) {
    return (
      <Notice
        tone="error"
        action={
          <Button
            variant="secondary"
            onClick={() => {
              void todos.refetch();
              void doProduto.refetch();
            }}
          >
            Tentar novamente
          </Button>
        }
      >
        Não foi possível carregar as opções.
      </Notice>
    );
  }

  if (!todos.data || !doProduto.data) {
    return <Skeleton rows={3} label="Carregando as opções" />;
  }

  const marcados = escolha ?? doProduto.data;

  async function salvar() {
    setSalvando(true);
    setResposta(undefined);
    const r = await enviar(() =>
      api.PUT("/cardapio/produtos/{id}/grupos-opcao", {
        params: { path: { id: produtoId } },
        body: { grupoIds: marcados },
      }),
    );
    setSalvando(false);
    if (r.ok) {
      cliente.setQueryData(chaveDoProduto, marcados);
      setEscolha(null);
      await atualizar();
    }

    setResposta(r.ok ? { ok: true, mensagem: "Opções salvas." } : r);
  }

  return (
    <>
      <SectionCard
        title="Grupos de opções"
        description="Adicionais e modificadores que aparecem ao lançar o item. Mínimo 1 torna a escolha obrigatória."
        actions={
          <Button variant="secondary" size="sm" onClick={() => setEditando("novo")}>
            Novo grupo
          </Button>
        }
      >
        {todos.data.length === 0 ? <p>Nenhum grupo de opções.</p> : null}
        {todos.data.map((g) => (
          <div key={g.id} className="cdp-opcao">
            {g.ativo ? (
              <Checkbox
                label={g.nome}
                description={resumo(g)}
                checked={marcados.includes(g.id)}
                disabled={salvando}
                onChange={(e) => {
                  setResposta(undefined);
                  setEscolha(e.target.checked ? [...marcados, g.id] : marcados.filter((id) => id !== g.id));
                }}
              />
            ) : (
              <p>{g.nome}: grupo inativo. Não aparece no lançamento; quem já o usa continua ligado a ele.</p>
            )}
            <span className="cdp-acoes">
              <Button variant="ghost" size="sm" aria-label={`Editar grupo ${g.nome}`} onClick={() => setEditando(g)}>
                Editar
              </Button>
            </span>
          </div>
        ))}
        {resposta ? (
          <p role={resposta.ok ? "status" : "alert"} className={resposta.ok ? undefined : "f4-field-error"}>
            {resposta.mensagem}
          </p>
        ) : null}
        <Button loading={salvando} disabled={escolha === null} onClick={() => void salvar()}>
          Salvar opções do produto
        </Button>
      </SectionCard>
      <BottomSheet
        open={editando !== null}
        onOpenChange={(aberta) => {
          if (!aberta) {
            setEditando(null);
          }
        }}
        title={editando === "novo" ? "Novo grupo de opções" : "Editar grupo de opções"}
        description="O grupo vale em todos os produtos que o usam."
        size="md"
      >
        {editando ? (
          <FormDoGrupo
            grupo={editando === "novo" ? null : editando}
            onFechar={() => setEditando(null)}
            onSalvo={async (salvo) => {
              cliente.setQueryData<Grupo[]>(CHAVE_DOS_GRUPOS, (atual) => comItem(atual ?? [], salvo));
              // A group created from a product comes ticked; linking it is still the product's save.
              if (editando === "novo") {
                setEscolha([...marcados, salvo.id]);
              }

              setEditando(null);
              // The link list only carries active groups: turning one on or off changes it.
              await cliente.invalidateQueries({ queryKey: chaveDoProduto });
              await atualizar();
            }}
            onDesatualizado={() => void todos.refetch()}
          />
        ) : null}
      </BottomSheet>
    </>
  );
}

interface Linha {
  chave: number;
  id: string | null;
  nome: string;
  preco: string;
  ativa: boolean;
}

function FormDoGrupo({
  grupo,
  onFechar,
  onSalvo,
  onDesatualizado,
}: {
  grupo: Grupo | null;
  onFechar: () => void;
  onSalvo: (grupo: Grupo) => Promise<void>;
  onDesatualizado: () => void;
}) {
  const [nome, setNome] = useState(grupo?.nome ?? "");
  const [minimo, setMinimo] = useState(String(grupo?.minimo ?? 0));
  const [maximo, setMaximo] = useState(String(grupo?.maximo ?? 1));
  const [ativo, setAtivo] = useState(grupo?.ativo ?? true);
  const [opcoes, setOpcoes] = useState<Linha[]>(
    () =>
      grupo?.opcoes.map((o, chave) => ({
        chave,
        id: o.id,
        nome: o.nome,
        preco: String(o.precoCentavos),
        ativa: o.ativa,
      })) ?? [{ chave: 0, id: null, nome: "", preco: "", ativa: true }],
  );
  const [salvando, setSalvando] = useState(false);
  const [falha, setFalha] = useState<string>();
  const mudar = (chave: number, o: Partial<Linha>) =>
    setOpcoes((atual) => atual.map((x) => (x.chave === chave ? { ...x, ...o } : x)));

  function recusa() {
    if (!nome.trim()) {
      return "Dê um nome ao grupo.";
    }

    if (Number(maximo) < 1 || Number(maximo) > 50) {
      return "O máximo vai de 1 a 50.";
    }

    if (Number(minimo) > Number(maximo)) {
      return "O mínimo não pode passar do máximo.";
    }

    return opcoes.some((o) => !o.nome.trim()) ? "Dê um nome a cada opção." : undefined;
  }

  async function salvar() {
    const motivo = recusa();
    setFalha(motivo);
    if (motivo) {
      return;
    }

    const body = {
      nome,
      minimo: Number(minimo),
      maximo: Number(maximo),
      ativo,
      opcoes: opcoes.map((o) => ({ id: o.id, nome: o.nome, precoCentavos: Number(o.preco), ativa: o.ativa })),
    };
    setSalvando(true);
    const r = await enviar(() =>
      grupo
        ? api.PUT("/cardapio/grupos-opcao/{id}", {
            params: { path: { id: grupo.id } },
            body: { ...body, versao: grupo.versao },
          })
        : api.POST("/cardapio/grupos-opcao", { body }),
    );
    setSalvando(false);
    if (r.ok) {
      await onSalvo(r.data);
    } else if (r.status === 409 || r.status === 404) {
      onDesatualizado();
      setFalha("Este grupo foi alterado em outro aparelho. Feche e abra o grupo de novo.");
    } else {
      setFalha(r.mensagem);
    }
  }

  const numero = (label: string, valor: string, onValor: (v: string) => void) => (
    <TextField
      label={label}
      inputMode="numeric"
      maxLength={2}
      value={valor}
      onChange={(e) => onValor(e.target.value.replace(/\D/g, ""))}
    />
  );

  return (
    <>
      <TextField
        label="Nome do grupo"
        autoComplete="off"
        maxLength={80}
        value={nome}
        onChange={(e) => setNome(e.target.value)}
      />
      <div className="cdp-opcao">
        {numero("Mínimo", minimo, setMinimo)}
        {numero("Máximo", maximo, setMaximo)}
      </div>
      {grupo ? <Switch label="Grupo ativo" checked={ativo} onCheckedChange={setAtivo} /> : null}
      {opcoes.map((o, i) => (
        <div key={o.chave} className="cdp-opcao">
          <TextField
            label={`Nome da opção ${i + 1}`}
            autoComplete="off"
            maxLength={80}
            value={o.nome}
            onChange={(e) => mudar(o.chave, { nome: e.target.value })}
          />
          <MoneyField
            label={`Preço adicional da opção ${i + 1}`}
            digits={o.preco}
            onDigitsChange={(preco) => mudar(o.chave, { preco })}
          />
          {/* A saved option is never deleted (launched items keep their copy): it is turned off. */}
          {o.id ? (
            <Checkbox
              label={`Opção ${i + 1} ativa`}
              checked={o.ativa}
              onChange={(e) => mudar(o.chave, { ativa: e.target.checked })}
            />
          ) : (
            <Button
              variant="ghost"
              aria-label={`Remover opção ${i + 1}`}
              onClick={() => setOpcoes((atual) => atual.filter((x) => x.chave !== o.chave))}
            >
              Remover
            </Button>
          )}
        </div>
      ))}
      <Button
        variant="secondary"
        disabled={opcoes.length >= 50}
        onClick={() =>
          setOpcoes((atual) => [
            ...atual,
            { chave: (atual.at(-1)?.chave ?? 0) + 1, id: null, nome: "", preco: "", ativa: true },
          ])
        }
      >
        Adicionar opção
      </Button>
      {falha ? (
        <p role="alert" className="f4-field-error">
          {falha}
        </p>
      ) : null}
      <div className="f4-sheet-footer">
        <Button variant="secondary" onClick={onFechar} disabled={salvando}>
          Cancelar
        </Button>
        <Button loading={salvando} onClick={() => void salvar()}>
          Salvar grupo
        </Button>
      </div>
    </>
  );
}
