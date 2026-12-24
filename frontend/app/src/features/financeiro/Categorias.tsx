import { Button, EmptyState, Select, Tag, TextField } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { api } from "../sessao/sessao";
import { Janela } from "./Janela";
import type { Categoria } from "./NovaConta";

/** The fixed DRE groups of each type (the codes the server accepts). */
export const GRUPOS: Record<string, readonly (readonly [string, string])[]> = {
  despesa: [
    ["deducoes", "Deduções"],
    ["cmv", "Custo das mercadorias"],
    ["pessoal", "Pessoal"],
    ["ocupacao", "Ocupação"],
    ["utilidades", "Utilidades"],
    ["servicos", "Serviços"],
    ["marketing", "Marketing"],
    ["software", "Software"],
    ["financeiras", "Despesas financeiras"],
    ["outras", "Outras despesas"],
  ],
  receita: [["receitas", "Receitas"]],
};

const nomeDoGrupo = (grupo: string) =>
  Object.values(GRUPOS)
    .flat()
    .find(([codigo]) => codigo === grupo)?.[1] ?? grupo;

export function NovaCategoria({ onFechar }: { onFechar: () => void }) {
  const [nome, setNome] = useState("");
  const [tipo, setTipo] = useState("despesa");
  const [grupo, setGrupo] = useState("outras");
  const grupos = GRUPOS[tipo] ?? [];
  return (
    <Janela
      titulo="Nova categoria"
      descricao="O resultado (DRE) agrupa por categoria dentro do grupo escolhido."
      acao="Criar categoria"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() =>
        nome.trim().length < 2
          ? "Dê um nome à categoria."
          : api.POST("/financeiro/categorias", { body: { nome: nome.trim(), tipo, grupo } })
      }
    >
      <TextField
        label="Nome"
        placeholder="Ex.: Manutenção"
        value={nome}
        maxLength={60}
        autoFocus
        onChange={(e) => setNome(e.target.value)}
      />
      <Select
        label="Tipo"
        value={tipo}
        onChange={(e) => {
          setTipo(e.target.value);
          setGrupo(GRUPOS[e.target.value]?.at(-1)?.[0] ?? "");
        }}
      >
        <option value="despesa">Despesa</option>
        <option value="receita">Receita</option>
      </Select>
      <Select label="Grupo" value={grupo} onChange={(e) => setGrupo(e.target.value)}>
        {grupos.map(([codigo, rotulo]) => (
          <option key={codigo} value={codigo}>
            {rotulo}
          </option>
        ))}
      </Select>
    </Janela>
  );
}

function Editar({ categoria, onFechar }: { categoria: Categoria; onFechar: () => void }) {
  const [nome, setNome] = useState(categoria.nome);
  const [grupo, setGrupo] = useState(categoria.grupo);
  return (
    <Janela
      titulo={`Editar: ${categoria.nome}`}
      descricao="Renomear ou mover de grupo não muda o histórico das contas."
      acao="Salvar"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() =>
        nome.trim().length < 2
          ? "Dê um nome à categoria."
          : api.PATCH("/financeiro/categorias/{id}", {
              params: { path: { id: categoria.id } },
              body: { nome: nome.trim(), grupo },
            })
      }
    >
      <TextField label="Nome" value={nome} maxLength={60} autoFocus onChange={(e) => setNome(e.target.value)} />
      <Select label="Grupo" value={grupo} onChange={(e) => setGrupo(e.target.value)}>
        {(GRUPOS[categoria.tipo] ?? []).map(([codigo, rotulo]) => (
          <option key={codigo} value={codigo}>
            {rotulo}
          </option>
        ))}
      </Select>
    </Janela>
  );
}

function Apagar({ categoria, onFechar }: { categoria: Categoria; onFechar: () => void }) {
  return (
    <Janela
      titulo={`Apagar: ${categoria.nome}`}
      descricao="Só dá para apagar categoria sem nenhuma conta. Com histórico, desative."
      acao="Apagar categoria"
      perigo
      tamanho="sm"
      onFechar={onFechar}
      enviar={() => api.DELETE("/financeiro/categorias/{id}", { params: { path: { id: categoria.id } } })}
    >
      <p>Apagar "{categoria.nome}"?</p>
    </Janela>
  );
}

/** The chart of accounts: receita and despesa categories under their DRE group. */
export function Categorias({ categorias }: { categorias: readonly Categoria[] }) {
  const [acao, setAcao] = useState<{ editar: Categoria } | { apagar: Categoria }>();
  const [falha, setFalha] = useState<string>();
  const cache = useQueryClient();

  async function ativar(c: Categoria, ativo: boolean) {
    setFalha(undefined);
    const { response } = await api.PATCH("/financeiro/categorias/{id}", {
      params: { path: { id: c.id } },
      body: { ativo },
    });
    if (!response.ok) {
      setFalha("Não foi possível mudar a categoria. Tente de novo.");
      return;
    }

    await cache.invalidateQueries({ queryKey: ["financeiro"] });
  }

  if (categorias.length === 0) {
    return <EmptyState title="Nenhuma categoria">Crie a primeira para classificar as contas.</EmptyState>;
  }

  return (
    <>
      {falha ? (
        <p role="alert" className="f4-field-error">
          {falha}
        </p>
      ) : null}
      {(["receita", "despesa"] as const).map((tipo) => {
        const doTipo = categorias.filter((c) => c.tipo === tipo);
        return doTipo.length === 0 ? null : (
          <section key={tipo} aria-label={tipo === "receita" ? "Receitas" : "Despesas"}>
            <h3>{tipo === "receita" ? "Receitas" : "Despesas"}</h3>
            <ul
              className="cdp-lista"
              aria-label={tipo === "receita" ? "Categorias de receita" : "Categorias de despesa"}
            >
              {doTipo.map((c) => (
                <li key={c.id} className="cdp-linha" data-parado={!c.ativo || undefined}>
                  <div className="cdp-topo">
                    <span>{c.nome}</span>
                    <Tag>{nomeDoGrupo(c.grupo)}</Tag>
                    {c.ativo ? null : <Tag>Inativa</Tag>}
                    <Button
                      variant="ghost"
                      size="sm"
                      aria-label={`Editar ${c.nome}`}
                      onClick={() => setAcao({ editar: c })}
                    >
                      Editar
                    </Button>
                    <Button
                      variant="ghost"
                      size="sm"
                      aria-label={`${c.ativo ? "Desativar" : "Reativar"} ${c.nome}`}
                      onClick={() => void ativar(c, !c.ativo)}
                    >
                      {c.ativo ? "Desativar" : "Reativar"}
                    </Button>
                    <Button
                      variant="ghost"
                      size="sm"
                      aria-label={`Apagar ${c.nome}`}
                      onClick={() => setAcao({ apagar: c })}
                    >
                      Apagar
                    </Button>
                  </div>
                </li>
              ))}
            </ul>
          </section>
        );
      })}
      {acao && "editar" in acao ? <Editar categoria={acao.editar} onFechar={() => setAcao(undefined)} /> : null}
      {acao && "apagar" in acao ? <Apagar categoria={acao.apagar} onFechar={() => setAcao(undefined)} /> : null}
    </>
  );
}
