import type { components } from "@flow4tech/api-client";
import {
  Button,
  formatBRL,
  Notice,
  SectionCard,
  Select,
  Skeleton,
  TextField,
  ToneBadge,
} from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import "./estoque.css";
import { enviar } from "../cardapio/dados";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { CHAVE_DAS_FICHAS, type Ficha, textoDaMargem, textoDaProducao, useFichas } from "./fichas";
import { lerQuantidade, quantidade } from "./logica";

type Dados = components["schemas"]["FichasDto"];

const ERROS: Record<string, string> = {
  ciclo: "Uma receita não pode usar a si mesma.",
  "nome-em-uso": "Já existe uma receita com este nome.",
  "receita-em-uso": "Esta receita é usada em outra ficha.",
  "fichas-ocupadas": "Há vendas em andamento agora. Nada foi salvo: tente de novo em alguns segundos.",
  "versao-desatualizada": "A ficha mudou em outro aparelho. Ela foi recarregada.",
  invalido: "Confira os itens e as quantidades.",
};

/** The recipe tab of the product window: the product itself, its add-ons and the sub-recipes of the organization, one at a time. */
export function FichaDoProduto({ produtoId }: { produtoId: string }) {
  const fichas = useFichas();
  const adicionais = useQuery({
    queryKey: ["cardapio", "gestao", "adicionais", produtoId],
    queryFn: async () => {
      const { data } = await api.GET("/cardapio/produtos/{id}/grupos-opcao", { params: { path: { id: produtoId } } });
      return (data ?? []).flatMap((g) => g.opcoes);
    },
  });
  /** The product id, an option id, a sub-recipe id or "nova". */
  const [alvo, setAlvo] = useState(produtoId);

  if (!fichas.data) {
    return fichas.isError ? (
      <Notice tone="error">Não foi possível carregar a ficha.</Notice>
    ) : (
      <Skeleton rows={4} label="Carregando a ficha" />
    );
  }

  const receitas = fichas.data.fichas.filter((f) => f.tipo === "receita");
  const atual = fichas.data.fichas.find((f) => f.id === alvo);
  const tipo = alvo === produtoId ? "produtos" : adicionais.data?.some((o) => o.id === alvo) ? "opcoes" : "receitas";
  return (
    <>
      <Select label="Ficha de" value={alvo} onChange={(e) => setAlvo(e.target.value)}>
        <option value={produtoId}>Este produto</option>
        {adicionais.data?.map((o) => (
          <option key={o.id} value={o.id}>
            Adicional: {o.nome}
          </option>
        ))}
        {receitas.map((r) => (
          <option key={r.id} value={r.id}>
            Receita: {r.nome}
          </option>
        ))}
        <option value="nova">Nova receita</option>
      </Select>
      <Editor
        key={`${alvo}:${atual?.versao ?? 0}`}
        alvo={alvo}
        tipo={tipo}
        ficha={atual}
        dados={fichas.data}
        onCriada={setAlvo}
      />
    </>
  );
}

const naTela = (n: number | string) => String(n).replace(".", ",");

function Editor({
  alvo,
  tipo,
  ficha,
  dados,
  onCriada,
}: {
  alvo: string;
  tipo: "produtos" | "opcoes" | "receitas";
  ficha: Ficha | undefined;
  dados: Dados;
  onCriada: (id: string) => void;
}) {
  const permissoes = usePermissoes();
  const cliente = useQueryClient();
  const pode = permissoes.pode("cardapio:ficha-editar");
  const comCusto = permissoes.pode("cardapio:custo-ver");
  const receita = tipo === "receitas";
  const [nome, setNome] = useState(ficha?.nome ?? "");
  const [medida, setMedida] = useState(ficha?.medida ?? "g");
  const [rendimento, setRendimento] = useState(naTela(ficha?.rendimento ?? 1));
  const [linhas, setLinhas] = useState(() =>
    (ficha?.itens ?? []).map((i, chave) => ({
      chave,
      item: (i.insumoId ?? i.receitaId) as string,
      quantidade: naTela(i.quantidade),
      perda: naTela(i.perdaPercentual),
    })),
  );
  const [salvando, setSalvando] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);

  const itens = [
    ...dados.insumos.map((i) => ({ id: i.id, nome: i.nome, medida: i.unidadeBase, insumo: i })),
    ...dados.fichas
      .filter((f) => f.tipo === "receita" && f.id !== alvo)
      .map((f) => ({ id: f.id, nome: `Receita: ${f.nome}`, medida: f.medida as string, insumo: undefined })),
  ];
  const mudar = (chave: number, mudanca: Partial<(typeof linhas)[number]>) =>
    setLinhas(linhas.map((l) => (l.chave === chave ? { ...l, ...mudanca } : l)));

  async function salvar() {
    const rende = lerQuantidade(rendimento);
    const corpo = linhas.map((l) => {
      const insumo = itens.find((i) => i.id === l.item)?.insumo;
      return {
        ...(insumo ? { insumoId: l.item } : { receitaId: l.item }),
        quantidade: lerQuantidade(l.quantidade) ?? 0,
        perdaPercentual: Number(l.perda.replace(",", ".") || 0),
      };
    });
    if (!rende || corpo.some((l) => !l.quantidade || Number.isNaN(l.perdaPercentual))) {
      setFalha(ERROS["invalido"] as string);
      return;
    }

    setSalvando(true);
    setFalha(null);
    const base = { versao: Number(ficha?.versao ?? 0), rendimento: rende, itens: corpo };
    const daReceita = { ...base, nome, medida };
    const params = { path: { id: alvo } };
    // An emptied recipe is answered with no content: `{}` stands for "done".
    const r = await enviar<object>(async () => {
      const resposta =
        alvo === "nova"
          ? await api.POST("/estoque/fichas/receitas", { body: daReceita })
          : receita
            ? await api.PUT("/estoque/fichas/receitas/{id}", { params, body: daReceita })
            : tipo === "opcoes"
              ? await api.PUT("/estoque/fichas/opcoes/{id}", { params, body: base })
              : await api.PUT("/estoque/fichas/produtos/{id}", { params, body: base });
      const { response, error } = resposta;
      return response.ok ? { response, data: resposta.data ?? {} } : { response, error };
    });
    if (!r.ok) {
      setFalha(ERROS[r.codigo] ?? r.mensagem);
    }

    await cliente.invalidateQueries({ queryKey: CHAVE_DAS_FICHAS });
    setSalvando(false);
    if (r.ok && alvo === "nova") {
      onCriada((r.data as { id: string }).id);
    }
  }

  const campo = (label: string, valor: string, aoMudar: (v: string) => void, modo: "decimal" | "text" = "decimal") => (
    <TextField
      label={label}
      inputMode={modo}
      autoComplete="off"
      value={valor}
      disabled={!pode || salvando}
      onChange={(e) => aoMudar(e.target.value)}
    />
  );

  return (
    <SectionCard
      title="Composição"
      description="O que uma venda consome. Sem ficha, o produto vende normalmente, sem baixa nem custo."
    >
      {receita ? (
        <div className="cdp-campos">
          {campo("Nome da receita", nome, setNome, "text")}
          <Select
            label="Medida"
            value={medida}
            disabled={!pode || salvando}
            onChange={(e) => setMedida(e.target.value)}
          >
            <option value="g">Grama</option>
            <option value="ml">Mililitro</option>
            <option value="un">Unidade</option>
          </Select>
        </div>
      ) : null}
      <div className="cdp-campos">
        {campo(receita ? `Rende (${medida})` : "Rende (porções)", rendimento, setRendimento)}
      </div>
      {linhas.length === 0 ? <p className="cdp-nota">Sem ficha técnica.</p> : null}
      {linhas.map((l, n) => {
        const item = itens.find((i) => i.id === l.item);
        const custo = ficha?.itens[l.chave]?.custoCentavos;
        return (
          <div key={l.chave} className="est-embalagem">
            <Select
              label={`Item ${n + 1}`}
              value={l.item}
              disabled={!pode || salvando}
              onChange={(e) => mudar(l.chave, { item: e.target.value })}
            >
              {itens.map((i) => (
                <option key={i.id} value={i.id}>
                  {i.nome}
                </option>
              ))}
            </Select>
            {campo(`Quantidade ${n + 1} (${item?.medida})`, l.quantidade, (v) => mudar(l.chave, { quantidade: v }))}
            {campo(`Perda no preparo ${n + 1} (%)`, l.perda, (v) => mudar(l.chave, { perda: v }))}
            <span className="cdp-nota f4-num">
              {item?.insumo?.controlaEstoque
                ? `Em estoque ${quantidade(Number(item.insumo.disponivel), item.medida)}`
                : ""}
              {comCusto && custo !== null && custo !== undefined ? ` · Custo ${formatBRL(Number(custo))}` : ""}
            </span>
            {pode ? (
              <Button
                variant="ghost"
                size="sm"
                aria-label={`Remover item ${n + 1}`}
                disabled={salvando}
                onClick={() => setLinhas(linhas.filter((x) => x.chave !== l.chave))}
              >
                Remover
              </Button>
            ) : null}
          </div>
        );
      })}
      {ficha ? (
        <p className="est-rodape f4-num">
          {receita ? null : <span>Pode produzir {textoDaProducao(ficha.producao)}</span>}
          {comCusto ? <span>Custo {formatBRL(Number(ficha.custoCentavos))}</span> : null}
          {comCusto && !receita ? <span>Margem {textoDaMargem(ficha.margemPercentual)}</span> : null}
          {ficha.margemBaixa ? <ToneBadge tone="warning">Margem baixa</ToneBadge> : null}
        </p>
      ) : null}
      {comCusto && ficha?.custoIncompleto ? (
        <p className="cdp-nota">Há insumo sem saldo, então o custo está incompleto.</p>
      ) : null}
      {falha ? (
        <p role="alert" className="f4-field-error">
          {falha}
        </p>
      ) : null}
      {pode ? (
        <div className="est-rodape">
          <Button
            variant="secondary"
            disabled={salvando || itens.length === 0}
            onClick={() =>
              setLinhas([
                ...linhas,
                {
                  chave: 1 + Math.max(99, ...linhas.map((l) => l.chave)),
                  item: (
                    itens.find((i) => i.insumo?.ativo !== false && !linhas.some((l) => l.item === i.id)) ?? itens[0]
                  )?.id as string,
                  quantidade: "1",
                  perda: "0",
                },
              ])
            }
          >
            Adicionar item
          </Button>
          <Button loading={salvando} onClick={() => void salvar()}>
            Salvar ficha
          </Button>
        </div>
      ) : null}
    </SectionCard>
  );
}
