import {
  BottomSheet,
  Button,
  EmptyState,
  Notice,
  Radio,
  SectionCard,
  Skeleton,
  Switch,
  TextField,
  ToneBadge,
} from "@flow4tech/design-system";
import { type FormEvent, useId, useState } from "react";
import { api } from "../sessao/sessao";
import { gravar, type Praca, usePracas } from "./dados";

/** The stations: which ones this unit works with, its default, and the name, order and retirement of each. */
export function Pracas() {
  const consulta = usePracas();
  /** The window on screen: a station, or "nova". */
  const [aberta, setAberta] = useState<Praca | "nova" | null>(null);
  const [indo, setIndo] = useState(false);
  const [falha, setFalha] = useState<string | null>(null);
  const pracas = consulta.data ?? [];
  const daUnidade = pracas.filter((p) => p.naUnidade);

  async function definir(ids: string[], padraoId: string | null) {
    setFalha(null);
    setIndo(true);
    setFalha(
      await gravar(() => api.PUT("/cozinha/pracas-da-unidade", { body: { pracaIds: ids, pracaPadraoId: padraoId } })),
    );
    await consulta.refetch();
    setIndo(false);
  }

  const ligar = (praca: Praca, liga: boolean) => {
    const ids = daUnidade.map((p) => p.id).filter((id) => id !== praca.id);
    const padrao = daUnidade.find((p) => p.padrao)?.id ?? null;
    void definir(liga ? [...ids, praca.id] : ids, liga ? (padrao ?? praca.id) : praca.padrao ? null : padrao);
  };

  return (
    <SectionCard
      title="Praças"
      description="Onde cada item é preparado. A praça padrão recebe o que não tem praça definida."
      actions={
        <Button size="sm" onClick={() => setAberta("nova")}>
          Nova praça
        </Button>
      }
    >
      {falha ? <Notice tone="error">{falha}</Notice> : null}
      {consulta.isPending ? (
        <Skeleton rows={3} label="Carregando as praças" />
      ) : consulta.isError ? (
        <Notice
          tone="error"
          action={
            <Button variant="secondary" onClick={() => void consulta.refetch()}>
              Tentar novamente
            </Button>
          }
        >
          Não foi possível carregar as praças.
        </Notice>
      ) : pracas.length === 0 ? (
        <EmptyState title="Nenhuma praça ainda">
          Crie a primeira, como Cozinha ou Bar. Ela já vira a praça padrão desta unidade.
        </EmptyState>
      ) : (
        <ul className="coz-lista" aria-label="Praças">
          {pracas.map((p) => (
            <li key={p.id} className="coz-praca">
              <strong>{p.nome}</strong>
              {p.ativa ? (
                <>
                  <Switch
                    label="Usar nesta unidade"
                    aria-label={`Usar nesta unidade: ${p.nome}`}
                    checked={p.naUnidade}
                    // The default leaves last: another one takes its place first.
                    disabled={indo || (p.padrao && daUnidade.length > 1)}
                    onCheckedChange={(liga) => ligar(p, liga)}
                  />
                  <Radio
                    name="praca-padrao"
                    label={
                      <>
                        Padrão <span className="f4-visually-hidden">{p.nome}</span>
                      </>
                    }
                    checked={p.padrao}
                    disabled={indo || !p.naUnidade}
                    onChange={() =>
                      void definir(
                        daUnidade.map((x) => x.id),
                        p.id,
                      )
                    }
                  />
                </>
              ) : (
                <ToneBadge tone="neutral">Desativada</ToneBadge>
              )}
              <Button variant="ghost" size="sm" aria-label={`Editar ${p.nome}`} onClick={() => setAberta(p)}>
                Editar
              </Button>
            </li>
          ))}
        </ul>
      )}
      {aberta ? (
        <JanelaDaPraca
          praca={aberta === "nova" ? null : aberta}
          onFechar={() => setAberta(null)}
          onSalva={() => {
            setAberta(null);
            void consulta.refetch();
          }}
        />
      ) : null}
    </SectionCard>
  );
}

function JanelaDaPraca({
  praca,
  onFechar,
  onSalva,
}: {
  praca: Praca | null;
  onFechar: () => void;
  onSalva: () => void;
}) {
  const formulario = useId();
  const [nome, setNome] = useState(praca?.nome ?? "");
  const [ordem, setOrdem] = useState(String(praca?.ordem ?? ""));
  const [ativa, setAtiva] = useState(praca?.ativa ?? true);
  const [erros, setErros] = useState<{ nome?: string; ordem?: string }>({});
  const [falha, setFalha] = useState<string | null>(null);
  const [salvando, setSalvando] = useState(false);

  async function salvar(e: FormEvent) {
    e.preventDefault();
    const numero = Number(ordem);
    const achados = {
      ...(nome.trim() ? {} : { nome: "Dê um nome à praça." }),
      ...(praca && !(Number.isInteger(numero) && numero >= 1 && numero <= 999) ? { ordem: "Use de 1 a 999." } : {}),
    };
    setErros(achados);
    if (Object.keys(achados).length > 0) {
      return;
    }

    setSalvando(true);
    const erro = await gravar(() =>
      praca
        ? api.PUT("/cozinha/pracas/{pracaId}", {
            params: { path: { pracaId: praca.id } },
            body: { nome, ordem: numero, ativa },
          })
        : api.POST("/cozinha/pracas", { body: { nome } }),
    );
    setSalvando(false);
    setFalha(erro);
    if (erro === null) {
      onSalva();
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(continua) => !continua && onFechar()}
      title={praca ? `Editar ${praca.nome}` : "Nova praça"}
      description={praca ? "O nome e a ordem valem para todas as unidades." : "Um lugar que prepara itens."}
      dialogo
      error={falha ?? undefined}
      footer={
        <>
          <Button variant="secondary" onClick={onFechar} disabled={salvando}>
            Cancelar
          </Button>
          <Button type="submit" form={formulario} loading={salvando}>
            {praca ? "Salvar" : "Criar"}
          </Button>
        </>
      }
    >
      <form id={formulario} className="coz-form" onSubmit={(e) => void salvar(e)} noValidate>
        <TextField
          label="Nome"
          autoComplete="off"
          maxLength={40}
          value={nome}
          onChange={(e) => setNome(e.target.value)}
          error={erros.nome}
        />
        {praca ? (
          <>
            <TextField
              label="Ordem na lista"
              inputMode="numeric"
              value={ordem}
              onChange={(e) => setOrdem(e.target.value)}
              error={erros.ordem}
            />
            <Switch label="Ativa" checked={ativa} onCheckedChange={setAtiva} />
            {ativa ? null : (
              <Notice tone="info">
                Ela sai de todas as unidades. Os produtos dela passam para a praça padrão, e o histórico continua.
              </Notice>
            )}
          </>
        ) : null}
      </form>
    </BottomSheet>
  );
}
