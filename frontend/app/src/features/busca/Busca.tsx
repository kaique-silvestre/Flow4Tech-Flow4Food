import { BottomSheet, Button, Icon, Kbd } from "@flow4tech/design-system";
import { useNavigate } from "@tanstack/react-router";
import { Fragment, useId, useState } from "react";
import { useComandas } from "../comandas/consultas";
import { nomeExibido } from "../comandas/tipos";
import { procurar, type Tela, trechos } from "./regras";
import "./busca.css";

interface Opcao {
  chave: string;
  nome: string;
  detalhe: string;
  tipo: "Tela" | "Comanda";
  abrir: () => void;
}

function Marcado({ texto, busca }: { texto: string; busca: string }) {
  let posicao = 0;
  return trechos(texto, busca).map((parte) => {
    const chave = posicao;
    posicao += parte.texto.length;
    return parte.achado ? <mark key={chave}>{parte.texto}</mark> : <Fragment key={chave}>{parte.texto}</Fragment>;
  });
}

/**
 * The global search, opened by Ctrl+K or the button of the top bar: type, pick with the arrows, Enter opens. Screens come already filtered by the caller's permissions (the ones of the menu);
 * comandas are asked only for who may see them, and the server sends only the ones that person may. Reference: .scratch/S-00-novo-sistema/prototipos/index.html#m=web ("BUSCA GLOBAL").
 */
export function Busca({
  telas,
  verComandas,
  onFechar,
}: {
  telas: readonly Tela[];
  verComandas: boolean;
  onFechar: () => void;
}) {
  const [texto, setTexto] = useState("");
  const [escolhida, setEscolhida] = useState(0);
  const comandas = useComandas(verComandas);
  const navigate = useNavigate();
  const id = useId();
  const achado = procurar(texto, telas, verComandas ? (comandas.data ?? []) : []);

  const opcoes: Opcao[] = [
    ...achado.comandas.map((c) => ({
      chave: c.id,
      nome: `${nomeExibido(c)} ${c.numeroTexto}`,
      detalhe: [c.garcomNome, c.contaPedidaEm === null ? "aberta" : "pedindo a conta"].filter(Boolean).join(" · "),
      tipo: "Comanda" as const,
      abrir: () => void navigate({ to: "/salao/comanda/$comandaId", params: { comandaId: c.id }, search: true }),
    })),
    ...achado.telas.map((t) => ({
      chave: t.to,
      nome: t.label,
      detalhe: t.grupo ?? "",
      tipo: "Tela" as const,
      abrir: () => void navigate({ to: t.to }),
    })),
  ];
  const atual = Math.min(escolhida, opcoes.length - 1);
  const idDaOpcao = (i: number) => `${id}-${i}`;
  const escolher = (opcao: Opcao | undefined) => {
    if (opcao) {
      onFechar();
      opcao.abrir();
    }
  };
  const mover = (passo: number) => {
    if (opcoes.length > 0) {
      const proxima = (atual + passo + opcoes.length) % opcoes.length;
      setEscolhida(proxima);
      document.getElementById(idDaOpcao(proxima))?.scrollIntoView?.({ block: "nearest" });
    }
  };

  const grupos = [
    {
      tipo: "Comanda" as const,
      titulo:
        achado.totalDeComandas > achado.comandas.length
          ? `Comandas abertas · ${achado.comandas.length} de ${achado.totalDeComandas}`
          : "Comandas abertas",
    },
    { tipo: "Tela" as const, titulo: "Telas" },
  ];
  const buscando = texto.trim() !== "";
  const carregando = buscando && verComandas && comandas.isPending;
  const falhou = buscando && verComandas && comandas.isError && comandas.data === undefined;
  const rotulo = verComandas ? "Buscar tela ou comanda" : "Buscar tela";

  return (
    <BottomSheet open onOpenChange={(aberta) => !aberta && onFechar()} janela title="Busca">
      <div className="busca">
        <div className="busca-campo">
          <Icon name="search" size={17} />
          <input
            // biome-ignore lint/a11y/noAutofocus: the window exists to be typed in
            autoFocus
            role="combobox"
            aria-label={rotulo}
            aria-expanded="true"
            aria-controls={`${id}-lista`}
            aria-autocomplete="list"
            aria-activedescendant={atual >= 0 ? idDaOpcao(atual) : undefined}
            autoComplete="off"
            spellCheck={false}
            placeholder={rotulo}
            value={texto}
            onChange={(e) => {
              setTexto(e.target.value);
              setEscolhida(0);
            }}
            onKeyDown={(e) => {
              if (e.key === "ArrowDown" || e.key === "ArrowUp") {
                e.preventDefault();
                mover(e.key === "ArrowDown" ? 1 : -1);
              } else if (e.key === "Enter") {
                e.preventDefault();
                escolher(opcoes[atual]);
              }
            }}
          />
          <Kbd aria-hidden="true">Esc</Kbd>
        </div>
        <div className="busca-corpo">
          <div id={`${id}-lista`} role="listbox" aria-label="Resultados">
            {grupos.map(({ tipo, titulo }) =>
              opcoes.some((o) => o.tipo === tipo) ? (
                <div key={tipo} role="group" aria-label={titulo}>
                  <p className="busca-grupo" aria-hidden="true">
                    {titulo}
                  </p>
                  {opcoes.map((opcao, i) =>
                    opcao.tipo === tipo ? (
                      // The field keeps the focus and the keys (aria-activedescendant); the pointer only picks.
                      <div
                        key={opcao.chave}
                        id={idDaOpcao(i)}
                        role="option"
                        tabIndex={-1}
                        aria-selected={i === atual}
                        className="busca-opcao"
                        onMouseMove={() => setEscolhida(i)}
                        onMouseDown={(e) => e.preventDefault()}
                        onClick={() => escolher(opcao)}
                        onKeyDown={(e) => e.key === "Enter" && escolher(opcao)}
                      >
                        <span className="busca-texto">
                          <b>
                            <Marcado texto={opcao.nome} busca={texto} />
                          </b>{" "}
                          <span>
                            <Marcado texto={opcao.detalhe} busca={texto} />
                          </span>
                        </span>
                      </div>
                    ) : null,
                  )}
                </div>
              ) : null,
            )}
          </div>
          {carregando ? (
            <p className="busca-aviso" role="status">
              Carregando comandas…
            </p>
          ) : null}
          {falhou ? (
            <div className="busca-aviso" role="alert">
              Não foi possível carregar as comandas.{" "}
              <Button variant="secondary" size="sm" onClick={() => void comandas.refetch()}>
                Tentar novamente
              </Button>
            </div>
          ) : null}
          {opcoes.length === 0 && !carregando && !falhou ? (
            <p className="busca-aviso" role="status">
              Nada encontrado para “{texto.trim()}”.
            </p>
          ) : null}
        </div>
        <p className="busca-pe" aria-hidden="true">
          <span>
            <Kbd>↑</Kbd> <Kbd>↓</Kbd> escolher
          </span>
          <span>
            <Kbd>Enter</Kbd> abrir
          </span>
        </p>
      </div>
    </BottomSheet>
  );
}
