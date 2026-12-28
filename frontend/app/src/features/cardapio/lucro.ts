import type { components } from "@flow4tech/api-client";
import { useQuery } from "@tanstack/react-query";
import { api } from "../sessao/sessao";
import { Recusado } from "./dados";

type Opcao = components["schemas"]["ConfiguracaoItem"];

type PainelDto = components["schemas"]["PainelDeMargemDto"];
type ProdutoDto = components["schemas"]["MargemDoProdutoDto"];
type AlvoDto = components["schemas"]["AlvoDeMargemDto"];

/** The area and the permissions of the tab "Lucro por produto". */
export const AREA_DA_MARGEM = "margem";
export const VER_MARGEM = "margem:ver";
export const CONFIGURAR_ALVO = "margem:configurar-alvo";
export const SIMULAR_PRECO = "margem:simular";
export const CHAVE_DO_LUCRO = ["cardapio", "margem"] as const;

export interface Alvo {
  percentual: number;
  origem: "produto" | "categoria" | "casa";
  categoriaId: string | null;
}

export interface LucroDoProduto {
  id: string;
  codigo: string;
  nome: string;
  categoriaId: string;
  situacao: "abaixo" | "no-alvo" | "sem-ficha" | "custo-incompleto" | "sem-preco";
  precoCentavos: number;
  /** The three numbers are null together with the cost: an incomplete cost is never shown as a profit. */
  custoCentavos: number | null;
  lucroCentavos: number | null;
  margem: number | null;
  alvo: Alvo;
  herdado: Alvo;
  maisPesa: { nome: string; centavos: number } | null;
}

interface CategoriaComAlvo {
  id: string;
  nome: string;
  ativa: boolean;
  categoriaPaiId: string | null;
  versao: number;
  alvo: Alvo;
  herdado: Alvo;
}

export interface PainelDoLucro {
  alvoDaCasa: number;
  produtos: LucroDoProduto[];
  categorias: CategoriaComAlvo[];
}

const numero = (valor: number | string | null) => (valor === null ? null : Number(valor));

const paraAlvo = (dto: AlvoDto): Alvo => ({
  percentual: Number(dto.percentual),
  origem: dto.origem as Alvo["origem"],
  categoriaId: dto.categoriaId,
});

const paraProduto = (dto: ProdutoDto): LucroDoProduto => ({
  id: dto.produtoId,
  codigo: dto.codigo,
  nome: dto.nome,
  categoriaId: dto.categoriaId,
  situacao: dto.situacao as LucroDoProduto["situacao"],
  precoCentavos: Number(dto.precoCentavos),
  custoCentavos: numero(dto.custoCentavos),
  lucroCentavos: numero(dto.lucroCentavos),
  margem: numero(dto.margemPercentual),
  alvo: paraAlvo(dto.alvo),
  herdado: paraAlvo(dto.herdado),
  maisPesa: dto.maisPesa ? { nome: dto.maisPesa.nome, centavos: Number(dto.maisPesa.custoCentavos) } : null,
});

const paraPainel = (dto: PainelDto): PainelDoLucro => ({
  alvoDaCasa: Number(dto.alvoDaCasa),
  produtos: dto.produtos.map(paraProduto),
  categorias: dto.categorias.map((c) => ({
    id: c.id,
    nome: c.nome,
    ativa: c.ativa,
    categoriaPaiId: c.categoriaPaiId,
    versao: 0,
    alvo: paraAlvo(c.alvo),
    herdado: paraAlvo(c.herdado),
  })),
});

export function useLucro() {
  return useQuery({
    queryKey: CHAVE_DO_LUCRO,
    // Costs change with every purchase, away from this screen: it reads again each time it opens.
    staleTime: 0,
    queryFn: async () => {
      const { data, response } = await api.GET("/cardapio/margem");
      if (response.status === 403) {
        throw new Recusado();
      }

      if (!data) {
        throw new Error("margem");
      }

      return paraPainel(data);
    },
  });
}

export type Grupo = "abaixo" | "no-alvo" | "sem-custo";

const grupoDe = (p: LucroDoProduto): Grupo =>
  p.situacao === "abaixo" || p.situacao === "no-alvo" ? p.situacao : "sem-custo";

/** The products of one group: the farthest from the target first, so the list says where to start; without a number, by name. */
export function doGrupo(produtos: readonly LucroDoProduto[], grupo: Grupo): LucroDoProduto[] {
  const falta = (p: LucroDoProduto) => p.alvo.percentual - (p.margem ?? p.alvo.percentual);
  return produtos
    .filter((p) => grupoDe(p) === grupo)
    .sort((a, b) => falta(b) - falta(a) || a.nome.localeCompare(b.nome, "pt-BR"));
}

/** The answer of the screen in one sentence. */
export function fraseDoLucro(produtos: readonly LucroDoProduto[]): string {
  const abaixo = produtos.filter((p) => p.situacao === "abaixo").length;
  if (abaixo > 0) {
    return abaixo === 1
      ? "1 produto dá menos lucro do que deveria"
      : `${abaixo} produtos dão menos lucro do que deveriam`;
  }

  return produtos.some((p) => p.situacao === "no-alvo")
    ? "Nenhum produto está abaixo do lucro esperado"
    : "Ainda não dá para calcular o lucro dos produtos";
}

/** Whose target it is, after its number: "da casa", "de Bebidas", "do produto". */
export function origemDoAlvo(alvo: Alvo, categorias: readonly { id: string; nome: string }[]): string {
  if (alvo.origem === "produto") {
    return "próprio do produto";
  }

  return alvo.origem === "casa"
    ? "da casa"
    : `da categoria ${categorias.find((c) => c.id === alvo.categoriaId)?.nome ?? ""}`.trim();
}

/** One decimal only when it says something: 50%, 29,9%. */
export const porcento = (valor: number) => `${valor.toLocaleString("pt-BR", { maximumFractionDigits: 1 })}%`;

export const PORQUE: Partial<Record<LucroDoProduto["situacao"], string>> = {
  "sem-ficha": "Sem ficha técnica",
  "custo-incompleto": "Falta o custo de um insumo",
  "sem-preco": "Sem preço de venda",
};

/** The number typed in the sheet, or null when it is not a whole percent from 0 to 99. */
export function lerPercentual(texto: string): number | null {
  const valor = Number(texto);
  return /^\d{1,2}$/.test(texto.trim()) && Number.isInteger(valor) ? valor : null;
}

/** One layered setting of the house. */
export async function lerOpcao(chave: string): Promise<Opcao> {
  const achada = (await api.GET("/configuracoes")).data?.find((o) => o.chave === chave);
  if (!achada) {
    throw new Error("configuracoes");
  }

  return achada;
}

/** The value lives in the organization, unless this unit already has one of its own: then that is the one in force here. */
export const soDaUnidade = (o: Opcao) => o.valorDaUnidade !== null && !o.travadaPelaOrganizacao;

export function gravarOpcao(opcao: Opcao, valor: string) {
  const daUnidade = soDaUnidade(opcao);
  return api.PUT("/configuracoes/{chave}", {
    params: { path: { chave: opcao.chave } },
    body: {
      camada: daUnidade ? "unidade" : "organizacao",
      valor,
      travado: daUnidade ? null : opcao.travadaPelaOrganizacao,
      vigenteAPartirDe: null,
      motivo: null,
    },
  });
}
