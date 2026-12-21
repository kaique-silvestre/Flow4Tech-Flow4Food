import {
  Button,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  MoneyField,
  Notice,
  Skeleton,
  StatCard,
  StatGrid,
  Tag,
  TextField,
} from "@flow4tech/design-system";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useState } from "react";
import { useAdministrador } from "../../administrador";
import { AtoSheet } from "../organizacoes/AtoSheet";
import { CHAVE_DAS_ORGANIZACOES } from "../organizacoes/consultas";
import { ajustarCobranca, CHAVE_DA_COBRANCA, type LinhaDeCobranca, lerCobranca, registrarPagamento } from "./api";

const data = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeZone: "America/Sao_Paulo" });
const dataSoDia = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeZone: "UTC" });

const reais = (centavos: number | null) => (centavos === null ? "Sem preço" : formatBRL(centavos));

/** The day of today in São Paulo as yyyy-mm-dd (the date field of the payment). */
export function hojeEmSaoPaulo(agora = new Date()): string {
  return new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(agora);
}

const plural = (n: number, um: string, varios: string) => `${n} ${n === 1 ? um : varios}`;

type Ato = { tipo: "pagamento" | "ajuste"; linha: LinhaDeCobranca };

function Valor({ l }: { l: LinhaDeCobranca }) {
  return l.valorEmCentavos !== null && l.precoEmCentavos !== null && l.valorEmCentavos !== l.precoEmCentavos ? (
    <span className="ct-duas-linhas">
      <b>{reais(l.valorEmCentavos)}</b>
      <small>ajustado de {reais(l.precoEmCentavos)}</small>
    </span>
  ) : (
    reais(l.valorEmCentavos)
  );
}

/** The billing screen (F4-0287, story 44): MRR, the delays with the tolerance left and the next due dates, with the payment (story 43) and the adjustment within the limit (story 45). Manual: the money arrives outside the system. */
export function CobrancaPage() {
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const administrador = useAdministrador();
  const permissoes = administrador.data?.permissoes ?? [];
  const podePagar = permissoes.includes("assinatura:registrar_pagamento");
  const podeAjustar = permissoes.includes("cobranca:ajustar");
  const cobranca = useQuery({ queryKey: CHAVE_DA_COBRANCA, queryFn: lerCobranca, retry: false });
  const [ato, setAto] = useState<Ato | undefined>();
  const [valor, setValor] = useState("");
  const [pagoEm, setPagoEm] = useState(hojeEmSaoPaulo());
  const [referencia, setReferencia] = useState("");
  const [aviso, setAviso] = useState<string | undefined>();

  const abrir = (tipo: Ato["tipo"], linha: LinhaDeCobranca) => {
    setValor(tipo === "pagamento" && linha.valorEmCentavos !== null ? String(linha.valorEmCentavos) : "");
    setPagoEm(hojeEmSaoPaulo());
    setReferencia("");
    setAto({ tipo, linha });
  };

  const acoes = (l: LinhaDeCobranca) => (
    <span className="ct-acoes">
      {podePagar ? (
        <Button size="sm" variant={l.diasDeAtraso > 0 ? "primary" : "secondary"} onClick={() => abrir("pagamento", l)}>
          Registrar pagamento
        </Button>
      ) : null}
      {podeAjustar && l.precoEmCentavos !== null ? (
        <Button size="sm" variant="ghost" onClick={() => abrir("ajuste", l)}>
          Ajustar
        </Button>
      ) : null}
    </span>
  );

  const comuns: Column<LinhaDeCobranca>[] = [
    {
      key: "nome",
      header: "Organização",
      cell: (l) => (
        <Button
          variant="ghost"
          size="sm"
          onClick={() => void navigate({ to: "/organizacoes/$id", params: { id: l.organizacaoId } })}
        >
          {l.nome}
        </Button>
      ),
    },
    { key: "plano", header: "Plano", cell: (l) => l.planoNome ?? "Sem plano" },
    { key: "valor", header: "Valor", align: "end", cell: (l) => <Valor l={l} /> },
    { key: "vencimento", header: "Vencimento", cell: (l) => data.format(new Date(l.vencimento)) },
  ];
  const colunasAtraso: Column<LinhaDeCobranca>[] = [
    ...comuns,
    {
      key: "tolerancia",
      header: "Tolerância",
      cell: (l) => <Tag tone="warning">{`venceu há ${l.diasDeAtraso} d · restam ${l.toleranciaRestanteDias} d`}</Tag>,
    },
    { key: "acoes", header: "Ações", align: "end", cell: acoes },
  ];
  const colunasProximos: Column<LinhaDeCobranca>[] = [
    ...comuns,
    { key: "faltam", header: "Faltam", cell: (l) => `${l.diasParaVencer} d` },
    { key: "acoes", header: "Ações", align: "end", cell: acoes },
  ];

  if (cobranca.isError) {
    return (
      <Notice
        tone="error"
        title="Não foi possível carregar a cobrança"
        action={
          <Button size="sm" onClick={() => void cobranca.refetch()}>
            Tentar novamente
          </Button>
        }
      >
        Verifique a conexão e tente de novo.
      </Notice>
    );
  }

  if (cobranca.data === undefined) {
    return <Skeleton rows={6} label="Carregando a cobrança" />;
  }

  const c = cobranca.data;
  const linha = ato?.linha;
  const centavos = valor === "" ? undefined : Number(valor);
  const limite = c.limiteDoAjustePercentual;
  const validoPagamento = centavos !== undefined && centavos > 0 && pagoEm !== "" && referencia.trim() !== "";
  const validoAjuste =
    centavos !== undefined &&
    linha?.precoEmCentavos !== null &&
    linha !== undefined &&
    centavos < (linha.precoEmCentavos ?? 0);

  return (
    <div className="ct-pilha">
      <p className="ct-sub">
        Cobrança manual: o pagamento chega por Pix ou boleto fora do sistema e é registrado aqui com a referência.
      </p>
      {aviso ? (
        <Notice
          tone="info"
          action={
            <Button size="sm" variant="ghost" onClick={() => setAviso(undefined)}>
              Dispensar
            </Button>
          }
        >
          {aviso}
        </Notice>
      ) : null}
      <StatGrid label="Números da cobrança">
        <StatCard
          label="Receita mensal (MRR)"
          value={formatBRL(c.mrrEmCentavos)}
          note={plural(c.assinaturasAtivas, "assinatura ativa", "assinaturas ativas")}
        />
        <StatCard
          label="A receber em 15 dias"
          value={formatBRL(c.aReceberEmCentavos)}
          note={plural(c.proximos.length, "vencimento", "vencimentos")}
        />
        <StatCard
          label="Em atraso"
          value={formatBRL(c.emAtrasoEmCentavos)}
          note={`${plural(c.atrasadas.length, "organização", "organizações")} na tolerância`}
        />
        <StatCard
          label="Suspensas"
          value={String(c.suspensas)}
          note={`${formatBRL(c.suspensasEmCentavos)}/mês parado`}
        />
      </StatGrid>
      <section className="ct-secao" aria-labelledby="cb-atraso">
        <h2 id="cb-atraso" className="ct-titulo-cartao">
          Em atraso
        </h2>
        <p className="ct-suave">Passando da tolerância a assinatura vira Suspensa sozinha.</p>
        <DataTable
          caption="Em atraso"
          columns={colunasAtraso}
          rows={c.atrasadas}
          rowKey={(l) => l.organizacaoId}
          empty={<EmptyState plain title="Nada em atraso" />}
        />
      </section>
      <section className="ct-secao" aria-labelledby="cb-proximos">
        <h2 id="cb-proximos" className="ct-titulo-cartao">
          Próximos vencimentos
        </h2>
        <p className="ct-suave">Os próximos 15 dias.</p>
        <DataTable
          caption="Próximos vencimentos"
          columns={colunasProximos}
          rows={c.proximos}
          rowKey={(l) => l.organizacaoId}
          empty={<EmptyState plain title="Nenhum vencimento nos próximos 15 dias" />}
        />
      </section>
      <section className="ct-cartao" aria-labelledby="cb-recentes">
        <h2 id="cb-recentes" className="ct-titulo-cartao">
          Pagamentos registrados
        </h2>
        {c.recentes.length === 0 ? (
          <p className="ct-suave">Nenhum pagamento registrado ainda.</p>
        ) : (
          <ul className="ct-lista-atencao">
            {c.recentes.map((p) => (
              <li key={p.id}>
                <b>{p.nome}</b>: {formatBRL(p.valorEmCentavos)} em {dataSoDia.format(new Date(`${p.pagoEm}T00:00:00Z`))}{" "}
                · {p.referencia} · por {p.por} · pago até {data.format(new Date(p.periodoDepois))}
              </li>
            ))}
          </ul>
        )}
      </section>
      <AtoSheet
        aberta={ato?.tipo === "pagamento"}
        aoFechar={() => setAto(undefined)}
        titulo={`Registrar pagamento: ${linha?.nome ?? ""}`}
        descricao="Soma 30 dias ao vencimento (ou a partir de hoje, se já venceu) e tira do atraso. Uma organização suspensa volta a ativa."
        confirmar="Registrar pagamento"
        motivoObrigatorio={false}
        valido={validoPagamento}
        campos={
          <>
            <MoneyField label="Valor pago" digits={valor} onDigitsChange={setValor} />
            <TextField
              label="Data do pagamento"
              type="date"
              value={pagoEm}
              onChange={(e) => setPagoEm(e.target.value)}
            />
            <TextField
              label="Referência"
              hint="O identificador do Pix ou o número do boleto. Não se repete na mesma organização."
              maxLength={120}
              value={referencia}
              onChange={(e) => setReferencia(e.target.value)}
            />
          </>
        }
        enviar={(motivo) =>
          registrarPagamento(linha?.organizacaoId ?? "", {
            valorEmCentavos: centavos ?? 0,
            pagoEm,
            referencia: referencia.trim(),
            observacao: motivo === "" ? null : motivo,
            reativar: true,
          })
        }
        aoConcluir={() => {
          setAviso(`Pagamento de ${linha?.nome ?? ""} registrado.`);
          setAto(undefined);
          void queryClient.invalidateQueries({ queryKey: CHAVE_DA_COBRANCA });
          void queryClient.invalidateQueries({ queryKey: CHAVE_DAS_ORGANIZACOES });
        }}
      />
      <AtoSheet
        aberta={ato?.tipo === "ajuste"}
        aoFechar={() => setAto(undefined)}
        titulo={`Ajustar a cobrança: ${linha?.nome ?? ""}`}
        descricao={`Vale só para a cobrança que vence em ${linha ? data.format(new Date(linha.vencimento)) : ""}. Preço do plano: ${reais(linha?.precoEmCentavos ?? null)}. ${limite === null ? "Seu perfil não tem limite de desconto." : `Seu limite: até ${limite}% de desconto.`}`}
        confirmar="Ajustar"
        valido={validoAjuste}
        campos={<MoneyField label="Novo valor desta cobrança" digits={valor} onDigitsChange={setValor} />}
        enviar={(motivo) => ajustarCobranca(linha?.organizacaoId ?? "", centavos ?? 0, motivo)}
        aoConcluir={() => {
          setAviso(`Cobrança de ${linha?.nome ?? ""} ajustada.`);
          setAto(undefined);
          void queryClient.invalidateQueries({ queryKey: CHAVE_DA_COBRANCA });
        }}
      />
    </div>
  );
}
