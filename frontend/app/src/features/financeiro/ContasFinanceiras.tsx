import type { components } from "@flow4tech/api-client";
import {
  Button,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  MoneyField,
  Notice,
  Select,
  Skeleton,
  Tag,
  TextField,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { Janela } from "./Janela";
import { dia } from "./logica";
import type { Categoria } from "./NovaConta";

type ContaFinanceira = components["schemas"]["ContaFinanceiraDto"];

const TIPOS: readonly (readonly [string, string])[] = [
  ["caixa", "Caixa"],
  ["banco", "Banco"],
  ["operadora", "Operadora de cartão"],
];
const nomeDoTipo = (tipo: string) => TIPOS.find(([c]) => c === tipo)?.[1] ?? tipo;

/** The active financial accounts, the ones a payment can leave from. */
export function useContasFinanceiras(incluirInativas = false) {
  return useQuery({
    queryKey: ["financeiro", "contas-financeiras", incluirInativas],
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/contas-financeiras", { params: { query: { incluirInativas } } });
      if (!data) {
        throw new Error("contas-financeiras");
      }

      return data;
    },
  });
}

export function NovaContaFinanceira({ onFechar }: { onFechar: () => void }) {
  const [nome, setNome] = useState("");
  const [tipo, setTipo] = useState("caixa");
  const [saldo, setSaldo] = useState("0");
  return (
    <Janela
      titulo="Nova conta financeira"
      descricao="O saldo inicial vale a partir de hoje; depois só os lançamentos mudam o saldo."
      acao="Criar conta"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() =>
        nome.trim().length < 2
          ? "Dê um nome à conta."
          : api.POST("/financeiro/contas-financeiras", {
              body: { nome: nome.trim(), tipo, saldoInicialCentavos: Number(saldo) || 0, daOrganizacao: false },
            })
      }
    >
      <TextField
        label="Nome"
        placeholder="Ex.: Caixa da loja"
        value={nome}
        maxLength={60}
        autoFocus
        onChange={(e) => setNome(e.target.value)}
      />
      <Select label="Tipo" value={tipo} onChange={(e) => setTipo(e.target.value)}>
        {TIPOS.map(([codigo, rotulo]) => (
          <option key={codigo} value={codigo}>
            {rotulo}
          </option>
        ))}
      </Select>
      <MoneyField label="Saldo inicial" digits={saldo} onDigitsChange={setSaldo} />
    </Janela>
  );
}

function Renomear({ conta, onFechar }: { conta: ContaFinanceira; onFechar: () => void }) {
  const [nome, setNome] = useState(conta.nome);
  return (
    <Janela
      titulo={`Renomear: ${conta.nome}`}
      acao="Salvar"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() =>
        nome.trim().length < 2
          ? "Dê um nome à conta."
          : api.PATCH("/financeiro/contas-financeiras/{id}", {
              params: { path: { id: conta.id } },
              body: { nome: nome.trim() },
            })
      }
    >
      <TextField label="Nome" value={nome} maxLength={60} autoFocus onChange={(e) => setNome(e.target.value)} />
    </Janela>
  );
}

function Lancar({
  conta,
  categorias,
  onFechar,
}: {
  conta: ContaFinanceira;
  categorias: readonly Categoria[];
  onFechar: () => void;
}) {
  const [sentido, setSentido] = useState("entrada");
  const [valor, setValor] = useState("0");
  const [categoriaId, setCategoriaId] = useState(categorias[0]?.id ?? "");
  const [motivo, setMotivo] = useState("");
  return (
    <Janela
      titulo={`Lançamento avulso: ${conta.nome}`}
      descricao="Tarifa, rendimento ou ajuste. Fica no extrato com o motivo."
      acao="Lançar"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() => {
        const centavos = Number(valor);
        if (!(centavos > 0)) {
          return "Informe o valor.";
        }

        if (!categoriaId) {
          return "Escolha a categoria.";
        }

        if (motivo.trim().length < 3) {
          return "Diga o motivo do lançamento.";
        }

        return api.POST("/financeiro/contas-financeiras/{id}/lancamentos", {
          params: { path: { id: conta.id } },
          body: { sentido, valorCentavos: centavos, categoriaId, motivo: motivo.trim() },
        });
      }}
    >
      <Select label="Tipo" value={sentido} onChange={(e) => setSentido(e.target.value)}>
        <option value="entrada">Entrada</option>
        <option value="saida">Saída</option>
      </Select>
      <MoneyField label="Valor" digits={valor} onDigitsChange={setValor} />
      <Select label="Categoria" value={categoriaId} onChange={(e) => setCategoriaId(e.target.value)}>
        {categorias.map((c) => (
          <option key={c.id} value={c.id}>
            {c.nome}
          </option>
        ))}
      </Select>
      <TextField label="Motivo" value={motivo} maxLength={200} onChange={(e) => setMotivo(e.target.value)} />
    </Janela>
  );
}

function Transferir({
  origem,
  contas,
  onFechar,
}: {
  origem: ContaFinanceira;
  contas: readonly ContaFinanceira[];
  onFechar: () => void;
}) {
  const destinos = contas.filter((c) => c.id !== origem.id && c.ativa);
  const [destino, setDestino] = useState(destinos[0]?.id ?? "");
  const [valor, setValor] = useState("0");
  const [motivo, setMotivo] = useState("");
  return (
    <Janela
      titulo={`Transferir de ${origem.nome}`}
      descricao="Sai de uma conta e entra na outra no mesmo instante."
      acao="Transferir"
      tamanho="sm"
      recusa="Este valor passa do seu limite de transferência. Peça a quem tem alçada maior."
      onFechar={onFechar}
      enviar={() => {
        const centavos = Number(valor);
        if (!destino) {
          return "Escolha a conta de destino.";
        }

        if (!(centavos > 0)) {
          return "Informe o valor.";
        }

        if (motivo.trim().length < 3) {
          return "Diga o motivo da transferência.";
        }

        return api.POST("/financeiro/transferencias", {
          body: {
            contaDeOrigemId: origem.id,
            contaDeDestinoId: destino,
            valorCentavos: centavos,
            motivo: motivo.trim(),
          },
        });
      }}
    >
      <Select label="Para a conta" value={destino} onChange={(e) => setDestino(e.target.value)}>
        {destinos.map((c) => (
          <option key={c.id} value={c.id}>
            {c.nome}
          </option>
        ))}
      </Select>
      <MoneyField label="Valor" digits={valor} onDigitsChange={setValor} />
      <TextField label="Motivo" value={motivo} maxLength={200} onChange={(e) => setMotivo(e.target.value)} />
    </Janela>
  );
}

function Extrato({ conta }: { conta: ContaFinanceira }) {
  const consulta = useQuery({
    queryKey: ["financeiro", "contas-financeiras", "extrato", conta.id],
    queryFn: async () => {
      const { data } = await api.GET("/financeiro/contas-financeiras/{id}/extrato", {
        params: { path: { id: conta.id } },
      });
      if (!data) {
        throw new Error("extrato");
      }

      return data;
    },
  });
  if (consulta.isPending) {
    return <Skeleton rows={4} label="Carregando o extrato" />;
  }

  if (!consulta.data) {
    return <Notice tone="error">Não foi possível carregar o extrato.</Notice>;
  }

  const { linhas } = consulta.data;
  if (linhas.length === 0) {
    return (
      <EmptyState title="Sem lançamentos no período">
        O extrato mostra cada lançamento com o saldo depois dele.
      </EmptyState>
    );
  }

  const colunas: Column<(typeof linhas)[number]>[] = [
    { key: "data", header: "Data", cell: (l) => <span className="f4-num">{dia(l.lancamento.caixaEm)}</span> },
    { key: "motivo", header: "Motivo", cell: (l) => l.lancamento.motivo ?? l.lancamento.origem },
    {
      key: "valor",
      header: "Valor",
      align: "end",
      cell: (l) => <span className="f4-num">{formatBRL(Number(l.lancamento.valorCentavos))}</span>,
    },
    {
      key: "saldo",
      header: "Saldo após",
      align: "end",
      cell: (l) => <span className="f4-num">{formatBRL(Number(l.saldoAposCentavos))}</span>,
    },
  ];
  return (
    <DataTable caption={`Extrato de ${conta.nome}`} columns={colunas} rows={linhas} rowKey={(l) => l.lancamento.id} />
  );
}

/** The financial accounts of the unit: balance, extract, free entry and transfer. */
export function ContasFinanceiras({ categorias }: { categorias: readonly Categoria[] }) {
  const permissoes = usePermissoes();
  const consulta = useContasFinanceiras(true);
  const [extrato, setExtrato] = useState<string>();
  const [acao, setAcao] = useState<
    { renomear: ContaFinanceira } | { lancar: ContaFinanceira } | { transferir: ContaFinanceira }
  >();
  const [falha, setFalha] = useState<string>();
  const gerencia = permissoes.pode("conta-financeira:gerenciar");
  const lanca = permissoes.pode("conta-financeira:lancar");
  const transfere = permissoes.pode("conta-financeira:transferir");

  async function ativar(c: ContaFinanceira) {
    setFalha(undefined);
    const { response } = await api.PATCH("/financeiro/contas-financeiras/{id}", {
      params: { path: { id: c.id } },
      body: { ativa: !c.ativa },
    });
    if (!response.ok) {
      setFalha("Não foi possível mudar a conta. Tente de novo.");
      return;
    }

    await consulta.refetch();
  }

  if (consulta.isPending) {
    return <Skeleton rows={4} label="Carregando as contas financeiras" />;
  }

  if (!consulta.data) {
    return <Notice tone="error">Não foi possível carregar as contas financeiras.</Notice>;
  }

  const contas = consulta.data;
  if (contas.length === 0) {
    return (
      <EmptyState title="Nenhuma conta financeira">Crie o caixa ou o banco de onde saem os pagamentos.</EmptyState>
    );
  }

  const aberta = contas.find((c) => c.id === extrato);
  return (
    <>
      {falha ? (
        <p role="alert" className="f4-field-error">
          {falha}
        </p>
      ) : null}
      <ul className="cdp-lista" aria-label="Contas financeiras">
        {contas.map((c) => (
          <li key={c.id} className="cdp-linha" data-parado={!c.ativa || undefined}>
            <div className="cdp-topo fin-conta">
              <span>{c.nome}</span>
              <Tag>{nomeDoTipo(c.tipo)}</Tag>
              {c.ativa ? null : <Tag>Inativa</Tag>}
              <strong className="f4-num fin-conta-saldo">{formatBRL(Number(c.saldoCentavos))}</strong>
              <span className="cdp-acoes fin-conta-acoes">
                <Button
                  variant="ghost"
                  size="sm"
                  aria-label={`Extrato de ${c.nome}`}
                  onClick={() => setExtrato(extrato === c.id ? undefined : c.id)}
                >
                  Extrato
                </Button>
                {lanca && c.ativa ? (
                  <Button
                    variant="ghost"
                    size="sm"
                    aria-label={`Lançar em ${c.nome}`}
                    onClick={() => setAcao({ lancar: c })}
                  >
                    Lançar
                  </Button>
                ) : null}
                {transfere && c.ativa ? (
                  <Button
                    variant="ghost"
                    size="sm"
                    aria-label={`Transferir de ${c.nome}`}
                    onClick={() => setAcao({ transferir: c })}
                  >
                    Transferir
                  </Button>
                ) : null}
                {gerencia ? (
                  <>
                    <Button
                      variant="ghost"
                      size="sm"
                      aria-label={`Renomear ${c.nome}`}
                      onClick={() => setAcao({ renomear: c })}
                    >
                      Renomear
                    </Button>
                    <Button
                      variant="ghost"
                      size="sm"
                      aria-label={`${c.ativa ? "Desativar" : "Reativar"} ${c.nome}`}
                      onClick={() => void ativar(c)}
                    >
                      {c.ativa ? "Desativar" : "Reativar"}
                    </Button>
                  </>
                ) : null}
              </span>
            </div>
          </li>
        ))}
      </ul>
      {aberta ? <Extrato conta={aberta} /> : null}
      {acao && "renomear" in acao ? <Renomear conta={acao.renomear} onFechar={() => setAcao(undefined)} /> : null}
      {acao && "lancar" in acao ? (
        <Lancar conta={acao.lancar} categorias={categorias} onFechar={() => setAcao(undefined)} />
      ) : null}
      {acao && "transferir" in acao ? (
        <Transferir origem={acao.transferir} contas={contas} onFechar={() => setAcao(undefined)} />
      ) : null}
    </>
  );
}
