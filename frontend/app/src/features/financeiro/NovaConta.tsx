import type { components } from "@flow4tech/api-client";
import { MoneyField, Select, TextField } from "@flow4tech/design-system";
import { useRef, useState } from "react";
import { api } from "../sessao/sessao";
import { Arquivo } from "./Arquivo";
import { Janela, type Resposta } from "./Janela";
import { corpoDaNovaConta, LIMITES, MAXIMO_DO_ANEXO, type Repeticao, resumoDaRepeticao } from "./logica";

export type Categoria = components["schemas"]["CategoriaDeDespesaDto"];

/** The file as base64 (the server takes a PDF, PNG or JPEG in a JSON body). */
export function emBase64(arquivo: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const leitor = new FileReader();
    leitor.onload = () => resolve(String(leitor.result).replace(/^data:[^,]*,/, ""));
    leitor.onerror = () => reject(leitor.error);
    leitor.readAsDataURL(arquivo);
  });
}

/** Why a file cannot go, before it is read. */
export function problemaDoArquivo(arquivo: File | undefined): string | null {
  if (!arquivo) {
    return null;
  }

  return arquivo.size > MAXIMO_DO_ANEXO ? "O anexo passa de 512 KB. Escolha um PDF, PNG ou JPEG menor." : null;
}

export function NovaConta({
  categorias,
  onFechar,
  onCriada,
}: {
  categorias: readonly Categoria[];
  onFechar: () => void;
  /** The bills created; `semAnexo` when the file was chosen and did not go. */
  onCriada: (quantas: number, semAnexo: boolean) => void;
}) {
  const [campos, setCampos] = useState({
    descricao: "",
    categoriaId: "",
    valor: "",
    venceEm: "",
    repeticao: "uma" as Repeticao,
    quantas: "2",
  });
  const [arquivo, setArquivo] = useState<File>();
  const mudar = (mudanca: Partial<typeof campos>) => setCampos((atuais) => ({ ...atuais, ...mudanca }));
  const resumo = resumoDaRepeticao(campos);
  const repete = campos.repeticao !== "uma";
  const [minimo, maximo] = campos.repeticao === "parcelas" ? LIMITES.parcelas : LIMITES.meses;
  const resultado = useRef({ criadas: 1, anexoFalhou: false });

  function enviar(): string | Promise<Resposta> {
    const corpo = corpoDaNovaConta(campos);
    if (typeof corpo === "string") {
      return corpo;
    }

    const problema = problemaDoArquivo(arquivo);
    if (problema) {
      return problema;
    }

    return (async () => {
      const criada = await api.POST("/financeiro/contas-a-pagar", { body: corpo });
      if (criada.response.ok && criada.data && arquivo) {
        resultado.current.criadas = criada.data.contas.length;
        const primeira = criada.data.contas[0];
        try {
          const anexo = primeira
            ? await api.POST("/financeiro/contas-a-pagar/{id}/anexos", {
                params: { path: { id: primeira.id } },
                body: { nome: arquivo.name, conteudoBase64: await emBase64(arquivo) },
              })
            : null;
          resultado.current.anexoFalhou = !anexo?.response.ok;
        } catch {
          resultado.current.anexoFalhou = true;
        }
      } else if (criada.data) {
        resultado.current.criadas = criada.data.contas.length;
      }

      return criada;
    })();
  }

  return (
    <Janela
      titulo="Nova conta a pagar"
      descricao="Parcelas e repetição criam uma conta por mês, a partir do vencimento."
      acao="Criar conta"
      tamanho="md"
      onFechar={onFechar}
      onFeito={() => onCriada(resultado.current.criadas, resultado.current.anexoFalhou)}
      enviar={enviar}
    >
      <TextField
        label="Descrição"
        placeholder="Ex.: Manutenção do freezer"
        value={campos.descricao}
        maxLength={120}
        autoFocus
        onChange={(e) => mudar({ descricao: e.target.value })}
      />
      <div className="cdp-campos">
        <Select label="Categoria" value={campos.categoriaId} onChange={(e) => mudar({ categoriaId: e.target.value })}>
          <option value="">Escolha</option>
          {categorias
            .filter((c) => c.ativo)
            .map((c) => (
              <option key={c.id} value={c.id}>
                {c.nome}
              </option>
            ))}
        </Select>
        <MoneyField
          label={campos.repeticao === "mensal" ? "Valor de cada mês" : repete ? "Valor total" : "Valor"}
          digits={campos.valor}
          onDigitsChange={(valor) => mudar({ valor })}
        />
        <TextField
          label="Vencimento"
          type="date"
          lang="pt-BR"
          value={campos.venceEm}
          onChange={(e) => mudar({ venceEm: e.target.value })}
        />
        <Select
          label="Como lançar"
          value={campos.repeticao}
          onChange={(e) => mudar({ repeticao: e.target.value as Repeticao })}
        >
          <option value="uma">Uma conta</option>
          <option value="parcelas">Parcelar o valor total</option>
          <option value="mensal">Repetir todo mês</option>
        </Select>
        {repete ? (
          <TextField
            label={campos.repeticao === "parcelas" ? "Número de parcelas" : "Quantos meses"}
            type="number"
            inputMode="numeric"
            min={minimo}
            max={maximo}
            value={campos.quantas}
            hint={`De ${minimo} a ${maximo}.`}
            onChange={(e) => mudar({ quantas: e.target.value })}
          />
        ) : null}
      </div>
      {resumo ? <p className="f4-field-hint">{resumo}</p> : null}
      <Arquivo
        label="Anexo (boleto ou nota)"
        hint="PDF, PNG ou JPEG de até 512 KB. Fica na primeira conta."
        nome={arquivo?.name}
        erro={problemaDoArquivo(arquivo) ?? undefined}
        onEscolher={setArquivo}
      />
    </Janela>
  );
}
