import { Notice, Select } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import type { Permissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";

/** Every supplier of the organization, also the inactive ones. */
export const useFornecedores = (enabled = true) =>
  useQuery({
    queryKey: ["compras", "fornecedores"],
    enabled,
    queryFn: async () => {
      const { data } = await api.GET("/compras/fornecedores");
      if (!data) {
        throw new Error("fornecedores");
      }

      return data;
    },
  });

/** Whom an item is bought from (F4-0366): the choice, or what holds without one. Saved as soon as it changes, like the switch beside it. */
export function FornecedorPreferido({ insumoId, permissoes }: { insumoId: string; permissoes: Permissoes }) {
  const cache = useQueryClient();
  const [salvando, setSalvando] = useState(false);
  const [falha, setFalha] = useState<string>();
  const chave = ["compras", "preferido", insumoId];
  const preferido = useQuery({
    queryKey: chave,
    queryFn: async () => {
      const { data } = await api.GET("/compras/insumos/{insumoId}/fornecedor-preferido", {
        params: { path: { insumoId } },
      });
      if (!data) {
        throw new Error("preferido");
      }

      return data;
    },
  });
  const fornecedores = useFornecedores();
  const ativos = (fornecedores.data ?? []).filter((f) => f.ativo);
  // Optional and secondary: while it loads, if it fails or without any supplier registered, the item opens as always.
  if (!preferido.data || ativos.length === 0) {
    return null;
  }

  const { origem, fornecedor, fornecedorId } = preferido.data;
  const semEscolha =
    origem === "unico"
      ? `${fornecedor} (único que fornece)`
      : origem === "varios"
        ? "Sem fornecedor preferido"
        : "Escolher automaticamente";
  if (!permissoes.pode("fornecedor:gerenciar")) {
    return (
      <p className="f4-field-hint">
        Fornecedor preferido: {fornecedor ?? (origem === "varios" ? "nenhum escolhido" : "nenhum")}
      </p>
    );
  }

  async function escolher(id: string) {
    setFalha(undefined);
    setSalvando(true);
    try {
      const { data, error } = await api.PUT("/compras/insumos/{insumoId}/fornecedor-preferido", {
        params: { path: { insumoId } },
        body: { fornecedorId: id || null },
      });
      if (data) {
        cache.setQueryData(chave, data);
      } else {
        setFalha(
          (error as { codigo?: string } | undefined)?.codigo === "fornecedor-inativo"
            ? "Este fornecedor está inativo."
            : "Não foi possível salvar o fornecedor. Tente de novo.",
        );
      }

      // The choice may have linked the item to the supplier.
      await cache.invalidateQueries({ queryKey: ["compras"] });
    } catch {
      setFalha("Sem conexão. Tente de novo.");
    }

    setSalvando(false);
  }

  const fornece = (f: (typeof ativos)[number]) => f.insumoIds.includes(insumoId);
  return (
    <div>
      <Select
        label="Fornecedor preferido"
        hint={origem === "varios" ? "Mais de um fornece este insumo. Escolha de quem pedir." : undefined}
        value={origem === "escolhido" ? (fornecedorId ?? "") : ""}
        disabled={salvando}
        onChange={(e) => void escolher(e.target.value)}
      >
        <option value="">{origem === "escolhido" ? "Sem escolha" : semEscolha}</option>
        {[...ativos]
          .sort((a, b) => Number(fornece(b)) - Number(fornece(a)))
          .map((f) => (
            <option key={f.id} value={f.id}>
              {f.nome}
            </option>
          ))}
      </Select>
      {falha ? <Notice tone="error">{falha}</Notice> : null}
    </div>
  );
}
