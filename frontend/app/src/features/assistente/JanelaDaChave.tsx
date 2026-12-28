import {
  BottomSheet,
  Button,
  Checkbox,
  Notice,
  RadioCard,
  Select,
  Skeleton,
  TextField,
} from "@flow4tech/design-system";
import { type FormEvent, useCallback, useEffect, useId, useState } from "react";
import { api } from "../sessao/sessao";
import { type Camada, type Configuracao, chamar, type Modelo } from "./dados";

/** Where the owner finds a key of each provider. */
const ONDE_CRIAR: Record<string, string> = {
  anthropic: "Crie em platform.claude.com, na parte de API keys. Depois de salva, ela não aparece mais.",
  openai: "Crie em platform.openai.com, na parte de API keys. Depois de salva, ela não aparece mais.",
  google: "Crie em aistudio.google.com, na parte de API keys. Depois de salva, ela não aparece mais.",
};

/**
 * One window for everything about a key, a step at a time: the key is tested first, and only then the models it may use, the notice and "Salvar" show up. `soModelo` keeps the stored key.
 * The key lives only in this window: closing it forgets what was typed.
 */
export function JanelaDaChave({
  dados,
  camada,
  soModelo,
  unidade,
  onFechar,
}: {
  dados: Configuracao;
  camada: Camada;
  soModelo: boolean;
  unidade: string;
  onFechar: (mudou: boolean) => void;
}) {
  const formulario = useId();
  const atual = camada === "unidade" ? dados.daUnidade : dados.daOrganizacao;
  const [provedorId, setProvedorId] = useState(atual?.provedor ?? dados.provedores[0]?.id ?? "");
  const [chave, setChave] = useState("");
  const [modelos, setModelos] = useState<readonly Modelo[] | null>(null);
  const [modelo, setModelo] = useState("");
  const [aceito, setAceito] = useState(false);
  const [erros, setErros] = useState<{ chave?: string; modelo?: string; aceite?: string }>({});
  const [falha, setFalha] = useState<string | null>(null);
  const [enviando, setEnviando] = useState(false);
  const provedor = dados.provedores.find((p) => p.id === provedorId);
  const nome = provedor?.nome ?? "";
  const pedirAceite = !atual || atual.provedor !== provedorId || atual.aceitarDeNovo;
  const modeloAtual = atual?.provedor === provedorId ? atual.modelo : "";

  const testar = useCallback(
    async (digitada: string | null) => {
      setFalha(null);
      setEnviando(true);
      const { data, erro } = await chamar(
        () => api.POST("/assistente/chave/testar", { body: { camada, provedor: provedorId, chave: digitada } }),
        nome,
      );
      setEnviando(false);
      setFalha(erro);
      if (data) {
        setModelos(data.modelos);
        setModelo(data.modelos.some((m) => m.id === modeloAtual) ? modeloAtual : "");
      }
    },
    [camada, provedorId, nome, modeloAtual],
  );

  useEffect(() => {
    if (soModelo) {
      void testar(null);
    }
  }, [soModelo, testar]);

  /** Another key or provider: what the last test answered is worth nothing. */
  function recomecar() {
    setModelos(null);
    setModelo("");
    setAceito(false);
    setErros({});
    setFalha(null);
  }

  async function enviar(e: FormEvent) {
    e.preventDefault();
    const digitada = soModelo ? null : chave.trim();
    if (modelos === null) {
      setErros(digitada === "" ? { chave: "Cole a chave para testar." } : {});
      if (digitada !== "") {
        await testar(digitada);
      }

      return;
    }

    const achados = {
      ...(modelo ? {} : { modelo: "Escolha um modelo." }),
      ...(pedirAceite && !aceito ? { aceite: "Para ligar, leia e aceite o aviso." } : {}),
    };
    setErros(achados);
    if (Object.keys(achados).length > 0) {
      return;
    }

    setFalha(null);
    setEnviando(true);
    const { erro } = await chamar(
      () =>
        api.PUT("/assistente/chave", {
          body: {
            camada,
            provedor: provedorId,
            chave: digitada,
            modelo,
            avisoVersao: pedirAceite ? dados.avisoVersao : null,
          },
        }),
      nome,
    );
    setEnviando(false);
    setFalha(erro);
    if (erro === null) {
      onFechar(true);
    }
  }

  return (
    <BottomSheet
      open
      onOpenChange={(continua) => !continua && onFechar(false)}
      title={soModelo ? "Trocar modelo" : atual ? "Trocar chave" : "Cadastrar chave"}
      description={camada === "unidade" ? `Vale só para ${unidade}.` : "Vale para todas as unidades."}
      dialogo
      loading={enviando}
      error={falha ?? undefined}
      footer={
        <>
          <Button variant="secondary" onClick={() => onFechar(false)} disabled={enviando}>
            Cancelar
          </Button>
          <Button type="submit" form={formulario} loading={enviando}>
            {modelos ? "Salvar" : soModelo ? "Tentar de novo" : "Testar chave"}
          </Button>
        </>
      }
    >
      <form id={formulario} className="ia-form" onSubmit={(e) => void enviar(e)} noValidate>
        {soModelo ? null : (
          <>
            <fieldset className="ia-grupo">
              <legend>Provedor</legend>
              {dados.provedores.map((p) => (
                <RadioCard
                  key={p.id}
                  name="provedor"
                  label={p.nome}
                  checked={p.id === provedorId}
                  onChange={() => {
                    setProvedorId(p.id);
                    recomecar();
                  }}
                />
              ))}
            </fieldset>
            <TextField
              label={`Chave da ${nome}`}
              hint={ONDE_CRIAR[provedorId]}
              type="password"
              autoComplete="off"
              spellCheck={false}
              maxLength={400}
              value={chave}
              onChange={(e) => {
                setChave(e.target.value);
                recomecar();
              }}
              error={erros.chave}
            />
          </>
        )}
        {modelos ? (
          <>
            {soModelo ? null : <Notice tone="info">A chave funciona. Escolha o modelo.</Notice>}
            <Select
              label="Modelo"
              hint="O preço de cada um está no site do provedor."
              value={modelo}
              onChange={(e) => setModelo(e.target.value)}
              error={erros.modelo}
            >
              <option value="" disabled>
                Escolha
              </option>
              {modelos.map((m) => (
                <option key={m.id} value={m.id}>
                  {m.nome}
                </option>
              ))}
            </Select>
            {pedirAceite ? (
              <fieldset className="ia-grupo" aria-describedby={erros.aceite ? `${formulario}-aceite` : undefined}>
                <legend>O que é enviado</legend>
                {provedor?.aviso.map((paragrafo) => (
                  <p key={paragrafo}>{paragrafo}</p>
                ))}
                <Checkbox
                  label={`Li e aceito enviar esses dados à ${nome}`}
                  checked={aceito}
                  onChange={(e) => setAceito(e.target.checked)}
                />
                {erros.aceite ? (
                  <p id={`${formulario}-aceite`} role="alert" className="f4-field-error">
                    {erros.aceite}
                  </p>
                ) : null}
              </fieldset>
            ) : null}
          </>
        ) : soModelo && enviando ? (
          <Skeleton rows={1} label="Buscando os modelos" />
        ) : null}
      </form>
    </BottomSheet>
  );
}
