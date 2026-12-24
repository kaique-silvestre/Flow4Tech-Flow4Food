import type { components } from "@flow4tech/api-client";
import {
  Button,
  Checkbox,
  EmptyState,
  formatBRL,
  MoneyField,
  Notice,
  Skeleton,
  Tag,
  TextField,
} from "@flow4tech/design-system";
import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { usePermissoes } from "../sessao/permissoes";
import { api } from "../sessao/sessao";
import { Janela } from "./Janela";

type Metodo = components["schemas"]["MetodoDePagamentoDto"];

/** Basis points to the percent the owner types ("2,5"). */
const percentual = (bp: number) => String(bp / 100).replace(".", ",");
const paraBp = (texto: string) => Math.round(Number(texto.replace(",", ".")) * 100);

function resumoDoRepasse(m: Metodo): string {
  const taxa = `${percentual(Number(m.taxaBp))}%${Number(m.taxaFixaCentavos) > 0 ? ` + ${formatBRL(Number(m.taxaFixaCentavos))}` : ""}`;
  return `${m.operadora ?? "Sem operadora"}: taxa ${taxa}, D+${m.prazoDias} ${m.prazoUtil ? "úteis" : "corridos"}`;
}

function Configurar({ metodo, onFechar }: { metodo: Metodo; onFechar: () => void }) {
  const [operadora, setOperadora] = useState(metodo.operadora ?? "");
  const [taxa, setTaxa] = useState(percentual(Number(metodo.taxaBp)));
  const [fixa, setFixa] = useState(String(metodo.taxaFixaCentavos));
  const [prazo, setPrazo] = useState(String(metodo.prazoDias));
  const [util, setUtil] = useState(metodo.prazoUtil);
  return (
    <Janela
      titulo={`Repasse: ${metodo.nome}`}
      descricao="Operadora, taxa e prazo valem para os próximos pagamentos. O que já foi registrado não muda."
      acao="Salvar"
      tamanho="sm"
      onFechar={onFechar}
      enviar={() => {
        const bp = paraBp(taxa);
        const dias = Number(prazo);
        if (operadora.trim().length < 2) {
          return "Informe a operadora.";
        }

        if (!(bp >= 0) || bp > 10000) {
          return "A taxa vai de 0% a 100%.";
        }

        if (!Number.isInteger(dias) || dias < 0 || dias > 365) {
          return "O prazo vai de 0 a 365 dias.";
        }

        return api.PUT("/pagamentos/metodos/{metodoId}/repasse", {
          params: { path: { metodoId: metodo.id } },
          body: {
            operadora: operadora.trim(),
            taxaBp: bp,
            taxaFixaCentavos: Number(fixa) || 0,
            prazoDias: dias,
            prazoUtil: util,
          },
        });
      }}
    >
      <TextField
        label="Operadora"
        value={operadora}
        maxLength={60}
        autoFocus
        onChange={(e) => setOperadora(e.target.value)}
      />
      <TextField label="Taxa (%)" inputMode="decimal" value={taxa} onChange={(e) => setTaxa(e.target.value)} />
      <MoneyField label="Taxa fixa por pagamento" digits={fixa} onDigitsChange={setFixa} />
      <TextField label="Prazo (dias)" inputMode="numeric" value={prazo} onChange={(e) => setPrazo(e.target.value)} />
      <Checkbox label="Contar só dias úteis" checked={util} onChange={(e) => setUtil(e.target.checked)} />
    </Janela>
  );
}

/** The payment methods of the organization and the operator, fee and term of each one that makes a repasse. */
export function Metodos() {
  const permissoes = usePermissoes();
  const gerencia = permissoes.pode("metodo-pagamento:gerenciar");
  const [aberto, setAberto] = useState<Metodo>();
  const consulta = useQuery({
    queryKey: ["financeiro", "metodos"],
    queryFn: async () => {
      const { data } = await api.GET("/pagamentos/metodos");
      if (!data) {
        throw new Error("metodos");
      }

      return data;
    },
  });
  if (consulta.isPending) {
    return <Skeleton rows={4} label="Carregando os métodos de pagamento" />;
  }

  if (!consulta.data) {
    return <Notice tone="error">Não foi possível carregar os métodos de pagamento.</Notice>;
  }

  if (consulta.data.length === 0) {
    return <EmptyState title="Nenhum método de pagamento">Os métodos aparecem aqui quando existirem.</EmptyState>;
  }

  return (
    <>
      <ul className="cdp-lista" aria-label="Métodos de pagamento">
        {consulta.data.map((m) => (
          <li key={m.id} className="cdp-linha" data-parado={!m.ativo || undefined}>
            <div className="cdp-topo fin-conta">
              <span>{m.nome}</span>
              {m.ativo ? null : <Tag>Inativo</Tag>}
              <span>{m.geraRepasse ? resumoDoRepasse(m) : "Sem repasse"}</span>
              {gerencia && !m.dinheiro ? (
                <span className="cdp-acoes fin-conta-acoes">
                  <Button
                    variant="ghost"
                    size="sm"
                    aria-label={`Configurar repasse de ${m.nome}`}
                    onClick={() => setAberto(m)}
                  >
                    Configurar repasse
                  </Button>
                </span>
              ) : null}
            </div>
          </li>
        ))}
      </ul>
      {aberto ? <Configurar metodo={aberto} onFechar={() => setAberto(undefined)} /> : null}
    </>
  );
}
