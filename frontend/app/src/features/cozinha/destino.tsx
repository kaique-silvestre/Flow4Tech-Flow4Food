import { Select } from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { CONFIGURAR_PRACAS, type Destino, gravar, type Praca, usePracas } from "./dados";

export type AlvoDoDestino = "produto" | "categoria";

const HERDAR = "herdar";
const NAO_PASSA = "nao-passa";

function textoDoHerdado(alvo: AlvoDoDestino, destino: Destino | undefined, pracas: readonly Praca[]) {
  const onde =
    destino?.herdadoModo === "praca"
      ? pracas.find((p) => p.id === destino.herdadoPracaId)?.nome
      : destino?.herdadoModo === NAO_PASSA
        ? "não passa pela praça"
        : undefined;
  return `${alvo === "produto" ? "Seguir a categoria" : "Seguir o padrão"}${onde ? ` (${onde})` : ""}`;
}

/**
 * Where a product, or every product of a category, is prepared: the field, and the write that the form around it runs after its own. `id` null is a record not created yet. The field is absent for who may
 * not set stations.
 */
export function useDestinoDePreparo(alvo: AlvoDoDestino, id: string | null, desabilitado: boolean) {
  const permissoes = usePermissoes();
  const cliente = useQueryClient();
  const pode = permissoes.carregado && permissoes.pode(CONFIGURAR_PRACAS);
  const pracas = usePracas();
  const chave = ["cozinha", "destino", alvo, id];
  const consulta = useQuery({
    queryKey: chave,
    enabled: pode && id !== null,
    gcTime: 0,
    queryFn: async () => {
      const params = { path: { id: id as string } };
      const { data } =
        alvo === "produto"
          ? await api.GET("/cozinha/destinos/produtos/{id}", { params })
          : await api.GET("/cozinha/destinos/categorias/{id}", { params });
      if (!data) {
        throw new Error("destino");
      }

      return data;
    },
  });
  const [escolhido, setEscolhido] = useState<string>();
  const atual = consulta.data?.modo === "praca" ? (consulta.data.pracaId ?? HERDAR) : (consulta.data?.modo ?? HERDAR);
  const valor = escolhido ?? atual;
  // A retired station stays in the list while it is the one set, so the field never shows another in its place.
  const opcoes = (pracas.data ?? []).filter((p) => p.ativa || p.id === atual);
  const falhou = pracas.isError || consulta.isError;

  const campo = pode ? (
    <Select
      label={alvo === "produto" ? "Sai em qual praça" : "Praça dos produtos desta categoria"}
      value={valor}
      onChange={(e) => setEscolhido(e.target.value)}
      error={falhou ? "Não foi possível carregar as praças." : undefined}
      disabled={desabilitado || falhou || pracas.isPending || (id !== null && consulta.isPending)}
    >
      <option value={HERDAR}>{textoDoHerdado(alvo, consulta.data, opcoes)}</option>
      {opcoes.map((p) => (
        <option key={p.id} value={p.id}>
          {p.ativa ? p.nome : `${p.nome} (desativada)`}
        </option>
      ))}
      <option value={NAO_PASSA}>Não passa pela praça</option>
    </Select>
  ) : null;

  /** Saves the choice when it changed. Null = nothing to say. */
  async function salvar(destinoId: string): Promise<string | null> {
    if (!pode || escolhido === undefined || escolhido === atual) {
      return null;
    }

    const params = { path: { id: destinoId } };
    const body =
      escolhido === HERDAR || escolhido === NAO_PASSA
        ? { modo: escolhido, pracaId: null }
        : { modo: "praca", pracaId: escolhido };
    const falha = await gravar(() =>
      alvo === "produto"
        ? api.PUT("/cozinha/destinos/produtos/{id}", { params, body })
        : api.PUT("/cozinha/destinos/categorias/{id}", { params, body }),
    );
    if (falha === null) {
      await cliente.invalidateQueries({ queryKey: ["cozinha", "destino"] });
    }

    return falha;
  }

  return { pode, campo, salvar };
}
