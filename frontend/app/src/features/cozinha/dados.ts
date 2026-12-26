import type { components } from "@flow4tech/api-client";
import { useQuery } from "@tanstack/react-query";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { VER_FILA } from "./fila";

export type Praca = components["schemas"]["PracaDto"];
export type Destino = components["schemas"]["DestinoDePreparoDto"];
export type Impressora = components["schemas"]["ImpressoraDto"];
export type Opcao = components["schemas"]["ConfiguracaoItem"];

export const CONFIGURAR_PRACAS = "cozinha:configurar-pracas";
export const GERENCIAR_IMPRESSORAS = "impressora:gerenciar";
export const CHAVE_DA_IMPRESSAO = ["cozinha", "impressao"] as const;
const CHAVE_DAS_PRACAS = ["cozinha", "pracas"] as const;

const DO_SERVIDOR: Record<string, string> = {
  "em-uso": "Já existe uma praça com este nome.",
  "praca-padrao": "Esta é a praça padrão de uma unidade. Escolha outra padrão antes de desativar.",
  "nao-encontrada": "As praças mudaram em outro aparelho. Feche, abra e tente de novo.",
  travada: "A organização travou esta opção para as unidades.",
  "impressao-desligada": "A impressão está desligada nesta unidade.",
  "sem-impressora": "Nenhuma impressora ligada atende esta praça.",
};

/** One write whose answer may have no body. Null = done; otherwise the sentence to show. `palavras`: what a code means for this subject, where it is not the station. */
export async function gravar(
  pedido: () => Promise<{ error?: unknown; response: Response }>,
  palavras: Record<string, string> = {},
): Promise<string | null> {
  try {
    const { error, response } = await pedido();
    if (response.ok) {
      return null;
    }

    if (response.status === 403) {
      return SEM_PERMISSAO;
    }

    const codigo = (error as { codigo?: string } | undefined)?.codigo ?? "";
    return palavras[codigo] ?? DO_SERVIDOR[codigo] ?? "Não foi possível salvar. Confira os valores e tente de novo.";
  } catch {
    return "Sem conexão. Tente de novo.";
  }
}

/** The stations of the organization as the active unit sees them. Read only by who may set them. */
export function usePracas() {
  const permissoes = usePermissoes();
  return useQuery({
    queryKey: CHAVE_DAS_PRACAS,
    enabled: permissoes.carregado && permissoes.pode(CONFIGURAR_PRACAS),
    queryFn: async () => {
      const { data } = await api.GET("/cozinha/pracas");
      if (!data) {
        throw new Error("pracas");
      }

      return data;
    },
  });
}

/** The printers of the unit, switched off ones too. Read only by who may manage them. */
export function useImpressoras() {
  const permissoes = usePermissoes();
  return useQuery({
    queryKey: ["cozinha", "impressoras"],
    enabled: permissoes.carregado && permissoes.pode(GERENCIAR_IMPRESSORAS),
    refetchInterval: 20_000,
    queryFn: async () => {
      const { data } = await api.GET("/cozinha/impressoras");
      if (!data) {
        throw new Error("impressoras");
      }

      return data;
    },
  });
}

/** How printing goes in the unit: the mode, the printers in use and the papers nobody confirmed. */
export function useImpressao() {
  const permissoes = usePermissoes();
  return useQuery({
    queryKey: CHAVE_DA_IMPRESSAO,
    enabled: permissoes.carregado && permissoes.pode(VER_FILA),
    refetchInterval: 15_000,
    queryFn: async () => {
      const { data } = await api.GET("/cozinha/impressao");
      if (!data) {
        throw new Error("impressao");
      }

      return data;
    },
  });
}
