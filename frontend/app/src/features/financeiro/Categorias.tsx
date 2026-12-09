import { EmptyState, Tag, TextField } from "@flow4tech/design-system";
import { useState } from "react";
import { api } from "../sessao/sessao";
import { Janela } from "./Janela";
import type { Categoria } from "./NovaConta";

export function NovaCategoria({ onFechar }: { onFechar: () => void }) {
  const [nome, setNome] = useState("");
  return (
    <Janela
      titulo="Nova categoria"
      descricao="O resultado (DRE) agrupa as despesas por categoria."
      acao="Criar categoria"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() =>
        nome.trim().length < 2
          ? "Dê um nome à categoria."
          : api.POST("/financeiro/categorias", { body: { nome: nome.trim() } })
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
    </Janela>
  );
}

/** The expense categories of the organization. */
export function Categorias({ categorias }: { categorias: readonly Categoria[] }) {
  if (categorias.length === 0) {
    return <EmptyState title="Nenhuma categoria">Crie a primeira para classificar as contas.</EmptyState>;
  }

  return (
    <ul className="cdp-lista" aria-label="Categorias de despesa">
      {categorias.map((c) => (
        <li key={c.id} className="cdp-linha" data-parado={!c.ativo || undefined}>
          <div className="cdp-topo">
            <span>{c.nome}</span>
            {c.ativo ? null : <Tag>Inativa</Tag>}
          </div>
        </li>
      ))}
    </ul>
  );
}
