import type { components } from "@flow4tech/api-client";
import { BottomSheet, Button, formatBRL, Notice, Select, TextField } from "@flow4tech/design-system";
import { useQueryClient } from "@tanstack/react-query";
import { useId, useRef, useState } from "react";
import { uuidv7 } from "../comandas/uuid";
import { type Insumo, lerQuantidade, medidasDe } from "../estoque/logica";
import { api } from "../sessao/sessao";
import { dia } from "./formatos";
import { Janela } from "./Janela";

type Nota = components["schemas"]["NotaDto"];

/** The limit of the server (ADR-024). */
const MAXIMO = 512 * 1024;

const RECUSAS: Record<string, string> = {
  "arquivo-grande": "Arquivo grande demais: o limite é 512 KB.",
  "arquivo-invalido": "Este arquivo não é um XML de nota válido.",
  "nao-e-nfe": "Este XML não é uma NF-e.",
  "nota-nao-autorizada": "A nota não tem autorização de uso. Peça ao fornecedor o XML autorizado.",
  "itens-demais": "A nota tem mais de 100 itens.",
};

const CASADOS: Record<string, string> = {
  lembrado: "Casado pela sua última escolha",
  "codigo-de-barras": "Casado pelo código de barras",
  nome: "Casado pelo nome",
};

function emBase64(arquivo: File) {
  return new Promise<string>((pronto, falhou) => {
    const leitor = new FileReader();
    leitor.onload = () => pronto(String(leitor.result).split(",")[1] ?? "");
    leitor.onerror = () => falhou(leitor.error);
    leitor.readAsDataURL(arquivo);
  });
}

const escrito = (n: number | string | null) => (n === null ? "" : String(n).replace(".", ","));

function Conferencia({
  nota,
  arquivo,
  insumos,
  onFechar,
}: {
  nota: Nota & { fornecedor: string | null };
  arquivo: string;
  insumos: readonly Insumo[];
  onFechar: () => void;
}) {
  const ativos = insumos.filter((i) => i.ativo);
  const [compraId, setCompraId] = useState(nota.pendentes[0]?.id ?? "");
  const [tipo, setTipo] = useState(nota.venceEm ? "prazo" : "vista");
  const [vence, setVence] = useState(nota.venceEm ?? "");
  const [linhas, setLinhas] = useState(() =>
    nota.itens.map((i) => {
      const unidade = insumos.find((x) => x.id === i.insumoId)?.unidadeBase;
      return {
        insumoId: i.insumoId ?? "",
        quantia: escrito(i.quantidadeSugerida),
        medida: i.medida ?? (unidade ? (medidasDe(unidade)[0] as string) : ""),
      };
    }),
  );
  // The same key while nothing changes, so trying again after a lost answer never buys twice.
  const chave = useRef(uuidv7());
  const mudar = (qual: number, mudanca: Partial<(typeof linhas)[number]>) => {
    chave.current = uuidv7();
    setLinhas((atuais) => atuais.map((l, n) => (n === qual ? { ...l, ...mudanca } : l)));
  };

  function enviar() {
    const itens = nota.itens.map((item, n) => {
      const l = linhas[n] as (typeof linhas)[number];
      return l.insumoId
        ? { linha: item.linha, insumoId: l.insumoId, quantidade: lerQuantidade(l.quantia), medida: l.medida }
        : { linha: item.linha, insumoId: null, quantidade: null, medida: null };
    });
    if (itens.every((i) => i.insumoId === null)) {
      return "Escolha ao menos um insumo para dar entrada.";
    }

    if (itens.some((i) => i.insumoId !== null && i.quantidade === null)) {
      return "Informe a quantidade de cada item que vai entrar.";
    }

    if (!compraId && tipo === "prazo" && !vence) {
      return "Informe o vencimento.";
    }

    return api.POST("/compras/nfe", {
      body: {
        arquivo,
        chave: chave.current,
        compraId: compraId || null,
        tipo: compraId ? null : tipo,
        venceEm: !compraId && tipo === "prazo" ? vence : null,
        observacao: null,
        itens,
      },
    });
  }

  return (
    <Janela
      titulo={`Conferir nota ${nota.numero} · ${nota.fornecedor}`}
      acao="Confirmar e dar entrada"
      onFechar={onFechar}
      enviar={enviar}
    >
      <p className="f4-field-hint">
        Total da nota {formatBRL(Number(nota.totalCentavos))}. Nada entra no estoque até você confirmar.
      </p>
      {nota.pendentes.length > 0 ? (
        <Select
          label="Vincular a"
          value={compraId}
          onChange={(e) => {
            chave.current = uuidv7();
            setCompraId(e.target.value);
          }}
        >
          <option value="">Nova compra, sem pedido</option>
          {nota.pendentes.map((p) => (
            <option key={p.id} value={p.id}>
              Compra #{p.numero}
              {p.previstoPara ? ` · prevista para ${dia(p.previstoPara.slice(0, 10))}` : ""}
            </option>
          ))}
        </Select>
      ) : null}
      {compraId ? null : (
        <Select
          label="Pagamento"
          value={tipo}
          onChange={(e) => {
            chave.current = uuidv7();
            setTipo(e.target.value);
          }}
        >
          <option value="vista">À vista</option>
          <option value="prazo">A prazo</option>
        </Select>
      )}
      {!compraId && tipo === "prazo" ? (
        <TextField
          label="Vencimento"
          type="date"
          value={vence}
          onChange={(e) => {
            chave.current = uuidv7();
            setVence(e.target.value);
          }}
        />
      ) : null}
      {nota.itens.map((item, n) => {
        const l = linhas[n] as (typeof linhas)[number];
        const insumo = insumos.find((i) => i.id === l.insumoId);
        const medidas = insumo ? [...medidasDe(insumo.unidadeBase), ...insumo.embalagens.map((e) => e.nome)] : [];
        return (
          <section key={item.linha} className="est-campos" aria-label={item.descricao}>
            <h3 className="est-titulo">{item.descricao}</h3>
            <p className="f4-field-hint">
              Na nota: {escrito(item.quantidade)} {item.unidade} · {formatBRL(Number(item.valorCentavos))} ·{" "}
              {(item.casadoPor && CASADOS[item.casadoPor]) || "Sem correspondência: escolha o insumo ou ignore"}
            </p>
            <div className="est-embalagem">
              <Select
                label={`Insumo ${n + 1}`}
                value={l.insumoId}
                onChange={(e) => {
                  const unidade = insumos.find((i) => i.id === e.target.value)?.unidadeBase;
                  mudar(n, { insumoId: e.target.value, medida: unidade ? (medidasDe(unidade)[0] as string) : "" });
                }}
              >
                <option value="">Ignorar este item</option>
                {ativos.map((i) => (
                  <option key={i.id} value={i.id}>
                    {i.nome}
                  </option>
                ))}
              </Select>
              {insumo ? (
                <>
                  <TextField
                    label={`Quantidade ${n + 1}`}
                    inputMode="decimal"
                    value={l.quantia}
                    onChange={(e) => mudar(n, { quantia: e.target.value })}
                  />
                  <Select
                    label={`Medida ${n + 1}`}
                    value={l.medida}
                    onChange={(e) => mudar(n, { medida: e.target.value })}
                  >
                    {medidas.map((m) => (
                      <option key={m} value={m}>
                        {m}
                      </option>
                    ))}
                  </Select>
                </>
              ) : null}
            </div>
          </section>
        );
      })}
      <p className="f4-field-hint">
        Chave {nota.chaveDeAcesso.replace(/(.{4})(?=.)/g, "$1 ")}. Cada nota entra uma vez só.
      </p>
    </Janela>
  );
}

/** Import of an NF-e (prototype #screen=compras&nfe=1): choose the XML, confer item by item, confirm. */
export function ImportarNfe({
  insumos,
  gerencia,
  onFechar,
}: {
  insumos: readonly Insumo[];
  gerencia: boolean;
  onFechar: () => void;
}) {
  const id = useId();
  const cache = useQueryClient();
  const [escolhido, setEscolhido] = useState<File>();
  const [lida, setLida] = useState<{ nota: Nota; arquivo: string }>();
  const [falha, setFalha] = useState<string>();
  const [enviando, setEnviando] = useState(false);

  async function ler(cadastrar?: Nota) {
    if (!escolhido) {
      setFalha("Escolha o arquivo XML da nota.");
      return;
    }

    if (escolhido.size > MAXIMO) {
      setFalha(RECUSAS["arquivo-grande"]);
      return;
    }

    setFalha(undefined);
    setEnviando(true);
    try {
      if (cadastrar) {
        const criado = await api.POST("/compras/fornecedores", {
          body: {
            nome: cadastrar.emitente.slice(0, 80),
            cnpj: cadastrar.cnpj,
            contato: null,
            telefone: null,
            email: null,
            insumoIds: [],
            ativo: true,
            versao: 0,
          },
        });
        if (!criado.response.ok) {
          setFalha("Não foi possível cadastrar. Cadastre na aba Fornecedores, com este CNPJ.");
          setEnviando(false);
          return;
        }

        await cache.invalidateQueries({ queryKey: ["compras"] });
      }

      const arquivo = await emBase64(escolhido);
      const { data, error, response } = await api.POST("/compras/nfe/leitura", { body: { arquivo } });
      if (data) {
        setLida({ nota: data, arquivo });
      } else {
        const codigo = (error as { codigo?: string } | undefined)?.codigo;
        setFalha(
          response.status === 413
            ? RECUSAS["arquivo-grande"]
            : ((codigo && RECUSAS[codigo]) ?? "Não foi possível ler a nota. Tente de novo."),
        );
      }
    } catch {
      setFalha("Sem conexão. Tente de novo.");
    }

    setEnviando(false);
  }

  const nota = lida?.nota;
  if (lida && nota?.fornecedorId && nota.jaImportadaNaCompra === null) {
    return <Conferencia nota={nota} arquivo={lida.arquivo} insumos={insumos} onFechar={onFechar} />;
  }

  return (
    <BottomSheet
      open
      onOpenChange={(aberta) => !aberta && onFechar()}
      title="Importar NF-e"
      error={falha}
      loading={enviando}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar}>
            Cancelar
          </Button>
          <Button type="submit" form={id} loading={enviando}>
            Ler nota
          </Button>
        </>
      }
    >
      <form
        id={id}
        className="est-campos"
        noValidate
        onSubmit={(e) => {
          e.preventDefault();
          void ler();
        }}
      >
        <TextField
          label="Arquivo XML"
          type="file"
          accept=".xml,text/xml,application/xml"
          onChange={(e) => {
            setEscolhido(e.target.files?.[0]);
            setLida(undefined);
            setFalha(undefined);
          }}
        />
        <p className="f4-field-hint">Só XML, até 512 KB. Antes de dar entrada, você confere item por item.</p>
        {nota && nota.jaImportadaNaCompra !== null ? (
          <Notice tone="info">Esta nota já foi importada na compra #{nota.jaImportadaNaCompra}.</Notice>
        ) : null}
        {nota && nota.jaImportadaNaCompra === null ? (
          <Notice
            tone="info"
            action={
              gerencia ? (
                <Button variant="secondary" onClick={() => void ler(nota)}>
                  Cadastrar fornecedor
                </Button>
              ) : undefined
            }
          >
            O CNPJ {nota.cnpj} ({nota.emitente}) não está entre os fornecedores.
          </Notice>
        ) : null}
      </form>
    </BottomSheet>
  );
}
