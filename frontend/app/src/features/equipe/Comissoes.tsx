import {
  Button,
  Chip,
  type Column,
  DataTable,
  EmptyState,
  formatBRL,
  Notice,
  Pagination,
  SearchField,
  SectionCard,
  Select,
  StatCard,
  StatGrid,
  ToneBadge,
  Toolbar,
} from "@flow4tech/design-system";
import { useState } from "react";
import { JanelaDeAjuste, JanelaDeExclusao, JanelaDePagamento } from "./Janelas";
import {
  contar,
  dataBr,
  ehEstorno,
  FILTROS,
  type Filtro,
  filtrar,
  type Lancamento,
  type Livro,
  lancamentos,
  nomeDaSituacao,
  totais,
} from "./ledger";

const POR_PAGINA = [10, 25, 50] as const;

type Janela =
  | { tipo: "pagar"; garcomId: string; nome: string; lancamentos: number; valorCentavos: number }
  | { tipo: "ajustar"; lancamento: Lancamento }
  | { tipo: "excluir"; lancamento: Lancamento };

interface Props {
  livro: Livro;
  /** The caller sees only their own entries (the waiter): no one else's names, no payment. */
  proprias: boolean;
  podeAjustar: boolean;
  podePagar: boolean;
  celular: boolean;
  /** An entry changed or was sent to the bills: the page reads the ledger again and says what happened. */
  onMudou: (aviso: string) => void;
  onDesatualizado: () => void;
}

const Dinheiro = ({ centavos }: { centavos: number }) => (
  <span className={`f4-num eq-valor${centavos < 0 ? " eq-valor--menos" : ""}`}>{formatBRL(centavos)}</span>
);

function Comanda({ l }: { l: Lancamento }) {
  const ajustada = l.situacao === "aberta" && l.valorCentavos !== l.valorOriginalCentavos;
  return (
    <>
      <strong>
        Comanda {l.comandaNumero}
        {ehEstorno(l) ? <ToneBadge tone="alert">Estorno</ToneBadge> : null}
      </strong>
      {ehEstorno(l) && l.situacao === "aberta" ? (
        <small>Devolução depois do pagamento: desconta da próxima comissão.</small>
      ) : null}
      {ajustada ? <small>Ajustada, era {formatBRL(l.valorOriginalCentavos)}.</small> : null}
      {l.motivo ? <small>Motivo: {l.motivo}</small> : null}
    </>
  );
}

/** The ledger of the prototype's "Comissões" tab: indicators, what each waiter is owed, search and chips, and the entries a page at a time (a table; cards on the phone). */
export function Comissoes({ livro, proprias, podeAjustar, podePagar, celular, onMudou, onDesatualizado }: Props) {
  const [filtro, setFiltro] = useState<Filtro>("aberta");
  const [garcomId, setGarcomId] = useState("");
  const [texto, setTexto] = useState("");
  const [pagina, setPagina] = useState(1);
  const [porPagina, setPorPagina] = useState<number>(POR_PAGINA[0]);
  const [janela, setJanela] = useState<Janela | null>(null);
  const soma = totais(livro.resumo);
  const visiveis = filtrar(livro.lancamentos, filtro, garcomId, texto);
  const atual = Math.min(pagina, Math.max(1, Math.ceil(visiveis.length / porPagina)));
  const daPagina = visiveis.slice((atual - 1) * porPagina, atual * porPagina);
  const abertasDe = (id: string) => livro.lancamentos.filter((l) => l.garcomId === id && l.situacao === "aberta");
  const feito = (aviso: string) => {
    setJanela(null);
    onMudou(aviso);
  };

  if (livro.lancamentos.length === 0) {
    return (
      <EmptyState title={proprias ? "Você ainda não tem comissões." : "Nenhuma comissão ainda."}>
        {proprias
          ? "Cada comanda sua que for fechada gera um lançamento aqui."
          : "Cada comanda fechada gera o lançamento do garçom aqui. Os valores acumulam até serem pagos."}
      </EmptyState>
    );
  }

  const acoes = (l: Lancamento) => {
    if (l.situacao === "paga" && l.pagaEm) {
      return <small className="eq-nota">Paga em {dataBr(l.pagaEm)}</small>;
    }

    if (l.situacao !== "aberta" || !podeAjustar) {
      return null;
    }

    return (
      <span className="eq-acoes eq-acoes--linha">
        {ehEstorno(l) ? null : (
          <Button
            variant="secondary"
            size="sm"
            aria-label={`Ajustar comanda ${l.comandaNumero} de ${l.garcomNome}`}
            onClick={() => setJanela({ tipo: "ajustar", lancamento: l })}
          >
            Ajustar
          </Button>
        )}
        <Button
          variant="ghost"
          size="sm"
          aria-label={`Excluir comanda ${l.comandaNumero} de ${l.garcomNome}`}
          onClick={() => setJanela({ tipo: "excluir", lancamento: l })}
        >
          Excluir
        </Button>
      </span>
    );
  };

  const colunas: Column<Lancamento>[] = [
    {
      key: "garcom",
      header: "Colaborador",
      cell: (l) => (
        <>
          <strong>{l.garcomNome}</strong>
          <small>{dataBr(l.fechadaEm)}</small>
        </>
      ),
    },
    { key: "comanda", header: "Comanda", cell: (l) => <Comanda l={l} /> },
    {
      key: "base",
      header: "Base",
      align: "end",
      cell: (l) => (
        <>
          <Dinheiro centavos={l.baseCentavos} />
          <small className="f4-num">{String(l.percentual).replace(".", ",")}%</small>
        </>
      ),
    },
    { key: "valor", header: "Comissão", align: "end", cell: (l) => <Dinheiro centavos={l.valorCentavos} /> },
    {
      key: "situacao",
      header: "Situação",
      cell: (l) => {
        const s = nomeDaSituacao(l);
        return <ToneBadge tone={s.tom}>{s.texto}</ToneBadge>;
      },
    },
    { key: "acoes", header: <span className="f4-visually-hidden">Ações</span>, align: "end", cell: acoes },
  ];

  const semResultado = (
    <div className="eq-lista">
      <p>Nenhum lançamento neste filtro. Mude a busca ou a situação.</p>
    </div>
  );
  const rodape = (
    <Pagination
      page={atual}
      pageSize={porPagina}
      total={visiveis.length}
      onPageChange={setPagina}
      pageSizes={POR_PAGINA}
      onPageSizeChange={(n) => {
        setPorPagina(n);
        setPagina(1);
      }}
    />
  );
  const devedores = livro.resumo.filter((r) => abertasDe(r.garcomId).length > 0);

  return (
    <>
      {proprias ? (
        <Notice tone="info">Você vê só as suas comissões. Quem vê as de todos é a gerência.</Notice>
      ) : podeAjustar || podePagar ? null : (
        <Notice tone="info">Você só consulta as comissões. Ajustar e pagar é de quem tem essa permissão.</Notice>
      )}
      <StatGrid label="Resumo">
        <StatCard
          label={proprias ? "A receber" : "A pagar"}
          value={formatBRL(soma.aberta)}
          note={`${lancamentos(contar(livro.lancamentos, "aberta"))} em aberto`}
        />
        <StatCard label="Pagas" value={formatBRL(soma.paga)} note={lancamentos(contar(livro.lancamentos, "paga"))} />
        <StatCard
          label="Vendas comissionadas"
          value={formatBRL(soma.vendido)}
          note={`${soma.vendas} ${soma.vendas === 1 ? "comanda" : "comandas"}`}
        />
      </StatGrid>
      {proprias || devedores.length === 0 ? null : (
        <SectionCard
          title="Saldo por colaborador"
          description="O que cada garçom tem a receber. Pagar gera uma conta a pagar no Financeiro."
        >
          <ul className="eq-lista">
            {devedores.map((r) => {
              const abertas = abertasDe(r.garcomId);
              const positivo = r.abertaCentavos > 0;
              return (
                <li key={r.garcomId}>
                  <span className="eq-quem">
                    <strong>{r.nome}</strong>
                    <small>
                      {lancamentos(abertas.length)} em aberto
                      {positivo ? "" : ". Saldo negativo: desconta da próxima comissão"}
                    </small>
                  </span>
                  <Dinheiro centavos={r.abertaCentavos} />
                  {podePagar ? (
                    <Button
                      variant="secondary"
                      size="sm"
                      disabled={!positivo}
                      aria-label={`Pagar comissão de ${r.nome}`}
                      onClick={() =>
                        setJanela({
                          tipo: "pagar",
                          garcomId: r.garcomId,
                          nome: r.nome,
                          lancamentos: abertas.length,
                          valorCentavos: r.abertaCentavos,
                        })
                      }
                    >
                      Pagar
                    </Button>
                  ) : null}
                </li>
              );
            })}
          </ul>
        </SectionCard>
      )}
      <Toolbar
        end={
          <div className="eq-chips" role="group" aria-label="Situação">
            {FILTROS.map(([valor, nome]) => (
              <Chip
                key={valor}
                selected={filtro === valor}
                count={contar(livro.lancamentos, valor)}
                onClick={() => {
                  setFiltro(valor);
                  setPagina(1);
                }}
              >
                {nome}
              </Chip>
            ))}
          </div>
        }
      >
        <SearchField
          label="Buscar lançamento"
          placeholder={proprias ? "Número da comanda" : "Nome ou comanda"}
          value={texto}
          onChange={(e) => {
            setTexto(e.target.value);
            setPagina(1);
          }}
        />
        {proprias ? null : (
          <Select
            label="Colaborador"
            hideLabel
            size="sm"
            value={garcomId}
            onChange={(e) => {
              setGarcomId(e.target.value);
              setPagina(1);
            }}
          >
            <option value="">Todos os colaboradores</option>
            {livro.resumo.map((r) => (
              <option key={r.garcomId} value={r.garcomId}>
                {r.nome}
              </option>
            ))}
          </Select>
        )}
      </Toolbar>
      {celular ? (
        <>
          {daPagina.length === 0 ? (
            semResultado
          ) : (
            <ul className="eq-cartoes" aria-label="Lançamentos de comissão">
              {daPagina.map((l) => {
                const s = nomeDaSituacao(l);
                return (
                  <li key={l.id} data-parado={l.situacao === "revertida" || l.situacao === "excluida" || undefined}>
                    <span className="eq-topo">
                      <span className="eq-quem">
                        <strong>{l.garcomNome}</strong>
                        <small>{dataBr(l.fechadaEm)}</small>
                      </span>
                      <Dinheiro centavos={l.valorCentavos} />
                    </span>
                    <span className="eq-quem">
                      <Comanda l={l} />
                    </span>
                    <small className="f4-num">
                      Base {formatBRL(l.baseCentavos)} · {String(l.percentual).replace(".", ",")}%
                    </small>
                    <div className="eq-marcas">
                      <ToneBadge tone={s.tom}>{s.texto}</ToneBadge>
                      {acoes(l)}
                    </div>
                  </li>
                );
              })}
            </ul>
          )}
          {rodape}
        </>
      ) : (
        <DataTable
          caption="Lançamentos de comissão"
          columns={colunas}
          rows={daPagina}
          rowKey={(l) => l.id}
          rowState={(l) => (l.situacao === "revertida" || l.situacao === "excluida" ? "off" : undefined)}
          tall
          empty={semResultado}
          footer={rodape}
        />
      )}
      {janela?.tipo === "pagar" ? (
        <JanelaDePagamento
          garcomId={janela.garcomId}
          nome={janela.nome}
          lancamentos={janela.lancamentos}
          valorCentavos={janela.valorCentavos}
          onFechar={() => setJanela(null)}
          onPago={feito}
        />
      ) : null}
      {janela?.tipo === "ajustar" ? (
        <JanelaDeAjuste
          lancamento={janela.lancamento}
          onFechar={() => setJanela(null)}
          onFeito={feito}
          onDesatualizado={onDesatualizado}
        />
      ) : null}
      {janela?.tipo === "excluir" ? (
        <JanelaDeExclusao
          lancamento={janela.lancamento}
          onFechar={() => setJanela(null)}
          onFeito={feito}
          onDesatualizado={onDesatualizado}
        />
      ) : null}
    </>
  );
}
