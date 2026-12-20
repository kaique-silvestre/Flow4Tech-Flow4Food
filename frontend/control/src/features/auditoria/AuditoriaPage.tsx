import {
  Button,
  Chip,
  DataTable,
  EmptyState,
  Notice,
  Pagination,
  SearchField,
  Select,
  Skeleton,
  Tag,
  TextField,
} from "@flow4tech/design-system";
import { keepPreviousData, useMutation, useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import {
  type FiltroDaAuditoria,
  listarAuditoria,
  type RegistroDaAuditoria,
  SemPermissaoError,
  verificarAuditoria,
} from "./auditoriaApi";
import { descricaoDaAcao, descricaoDaViolacao, formatarHora, formatarQuando, nomeDoTipo } from "./textos";

const TAMANHOS = [10, 25, 50] as const;
const PERMISSAO = "auditoria_plataforma:ver";
const FILTRO_VAZIO: FiltroDaAuditoria = {
  texto: "",
  administrador: "",
  tipo: "",
  de: "",
  ate: "",
  pagina: 1,
  tamanho: 25,
};

const colunas = [
  {
    key: "quando",
    header: "Quando",
    cell: (r: RegistroDaAuditoria) => <time dateTime={r.em}>{formatarQuando(r.em)}</time>,
  },
  {
    key: "quem",
    header: "Quem",
    cell: (r: RegistroDaAuditoria) => (
      <span className="ct-duas">
        {r.administradorNome ?? "Sistema"}
        {r.ip ? <small className="ct-mono">{r.ip}</small> : null}
      </span>
    ),
  },
  { key: "tipo", header: "Tipo", cell: (r: RegistroDaAuditoria) => <Tag>{nomeDoTipo(r.tipo)}</Tag> },
  {
    key: "acao",
    header: "O que aconteceu",
    className: "ct-auditoria-acao",
    cell: (r: RegistroDaAuditoria) => (
      <span className="ct-duas">
        {descricaoDaAcao(r)}
        {r.resultado === "sucesso" ? null : <small>Resultado: {r.resultado}</small>}
      </span>
    ),
  },
  {
    key: "hash",
    header: "Hash",
    cell: (r: RegistroDaAuditoria) => (
      <span className="ct-mono ct-suave" title={r.hash}>
        #{r.sequencia} · {r.hash.slice(0, 8)}
      </span>
    ),
  },
];

function SemPermissao() {
  return (
    <section className="ct-vazio" aria-labelledby="ct-sem-permissao">
      <h2 id="ct-sem-permissao" className="ct-titulo-cartao">
        Seu perfil não vê esta tela
      </h2>
      <p>
        Permissão necessária: <code>{PERMISSAO}</code>.
      </p>
    </section>
  );
}

/** The platform trail: who did what, newest first, with the hash of each line and the check that re-walks the chain. */
export function AuditoriaPage() {
  const [filtro, setFiltro] = useState<FiltroDaAuditoria>(FILTRO_VAZIO);
  const [digitado, setDigitado] = useState("");
  useEffect(() => {
    const espera = setTimeout(
      () => setFiltro((f) => (f.texto === digitado ? f : { ...f, texto: digitado, pagina: 1 })),
      300,
    );
    return () => clearTimeout(espera);
  }, [digitado]);

  const lista = useQuery({
    queryKey: ["control", "auditoria", filtro],
    queryFn: () => listarAuditoria(filtro),
    placeholderData: keepPreviousData,
    retry: false, // a failure shows "Tentar novamente" at once; a 403 must not wait
  });
  const verificacao = useMutation({ mutationFn: verificarAuditoria });

  const mudar = (parte: Partial<FiltroDaAuditoria>) => setFiltro((f) => ({ ...f, ...parte, pagina: 1 }));
  const limpar = () => {
    setDigitado("");
    setFiltro(FILTRO_VAZIO);
  };

  if (lista.error instanceof SemPermissaoError || verificacao.error instanceof SemPermissaoError) {
    return <SemPermissao />;
  }

  const dados = lista.data;
  const filtrando =
    filtro.texto !== "" || filtro.administrador !== "" || filtro.tipo !== "" || filtro.de !== "" || filtro.ate !== "";
  const resultado = verificacao.data;

  return (
    <>
      <div className="ct-cabeca ct-cabeca-acao">
        <div>
          <h1>Auditoria da plataforma</h1>
          <p className="ct-suave">Todo ato de administrador, imutável. Cada linha carrega o hash da anterior.</p>
        </div>
        <Button variant="secondary" loading={verificacao.isPending} onClick={() => verificacao.mutate()}>
          Verificar integridade
        </Button>
      </div>

      {resultado?.integra ? (
        <Notice tone="info" icon="check" title="Cadeia íntegra.">
          {resultado.registros} registros conferidos às {formatarHora(resultado.verificadoEm)}. Falha de integridade é
          tratada como incidente.
        </Notice>
      ) : null}
      {resultado && !resultado.integra ? (
        <Notice
          tone="error"
          icon="warn"
          title={`Integridade quebrada no registro #${resultado.primeiraSequenciaViolada}`}
        >
          {descricaoDaViolacao(resultado.tipo)} Isso abre incidente de segurança.
        </Notice>
      ) : null}
      {verificacao.isError && !(verificacao.error instanceof SemPermissaoError) ? (
        <Notice tone="error" title="Não foi possível verificar.">
          O servidor não respondeu. Tente de novo.
        </Notice>
      ) : null}

      <div className="ct-barra">
        <SearchField
          label="Buscar"
          placeholder="Pessoa, ação ou IP"
          value={digitado}
          onChange={(e) => setDigitado(e.target.value)}
        />
        <Select
          label="Administrador"
          hideLabel
          size="sm"
          value={filtro.administrador}
          onChange={(e) => mudar({ administrador: e.target.value })}
        >
          <option value="">Todos os administradores</option>
          {(dados?.administradores ?? []).map((a) => (
            <option key={a.id} value={a.id}>
              {a.nome}
            </option>
          ))}
        </Select>
        <TextField
          label="De"
          type="date"
          value={filtro.de}
          max={filtro.ate || undefined}
          onChange={(e) => mudar({ de: e.target.value })}
        />
        <TextField
          label="Até"
          type="date"
          value={filtro.ate}
          min={filtro.de || undefined}
          onChange={(e) => mudar({ ate: e.target.value })}
        />
      </div>
      <div className="ct-chips" role="group" aria-label="Tipo">
        <Chip
          selected={filtro.tipo === ""}
          onClick={() => mudar({ tipo: "" })}
          count={(dados?.tipos ?? []).reduce((s, t) => s + Number(t.total), 0)}
        >
          Tudo
        </Chip>
        {(dados?.tipos ?? []).map((t) => (
          <Chip
            key={t.tipo}
            selected={filtro.tipo === t.tipo}
            onClick={() => mudar({ tipo: t.tipo })}
            count={Number(t.total)}
          >
            {nomeDoTipo(t.tipo)}
          </Chip>
        ))}
      </div>

      {dados === undefined ? (
        lista.isError ? (
          <Notice
            tone="error"
            title="Não foi possível carregar a auditoria."
            action={
              <Button size="sm" onClick={() => void lista.refetch()}>
                Tentar novamente
              </Button>
            }
          >
            O servidor não respondeu.
          </Notice>
        ) : (
          <Skeleton rows={6} label="Carregando a auditoria" />
        )
      ) : (
        <DataTable
          caption="Registros da auditoria da plataforma"
          columns={colunas}
          rows={dados.itens}
          rowKey={(r) => r.id}
          empty={
            <EmptyState
              title="Nada encontrado"
              action={
                filtrando ? (
                  <Button size="sm" variant="secondary" onClick={limpar}>
                    Limpar filtros
                  </Button>
                ) : undefined
              }
            >
              {filtrando ? "Mude a busca ou os filtros." : "Ainda não há registros."}
            </EmptyState>
          }
          footer={
            <Pagination
              page={filtro.pagina}
              pageSize={filtro.tamanho}
              total={Number(dados.total)}
              pageSizes={TAMANHOS}
              onPageChange={(pagina) => setFiltro((f) => ({ ...f, pagina }))}
              onPageSizeChange={(tamanho) => setFiltro((f) => ({ ...f, tamanho, pagina: 1 }))}
            />
          }
        />
      )}
    </>
  );
}
