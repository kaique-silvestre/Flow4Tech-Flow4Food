import { Button, Notice, SectionCard, Tag, TextField } from "@flow4tech/design-system";
import { useState } from "react";
import type { IpPermitido } from "./api";
import type { Erros } from "./campos";
import { mensagemDoProblema } from "./rotulos";

/**
 * The allow list of the Control Tower. The server is the judge of the two protections (the caller's own address stays, the list is never empty); the screen only
 * says so when it is refused, and tags the caller's address so it is not removed by mistake.
 */
export function AbaAcesso({
  ips,
  meuIp,
  aoMudar,
  somenteLeitura,
  erros,
}: {
  ips: readonly IpPermitido[];
  meuIp: string;
  aoMudar: (novos: IpPermitido[]) => void;
  somenteLeitura: boolean;
  erros: Erros;
}) {
  const [endereco, setEndereco] = useState("");
  const [descricao, setDescricao] = useState("");
  const recusaDaLista = erros["acesso.ips"];

  function adicionar() {
    if (endereco.trim() === "" || ips.some((ip) => ip.endereco === endereco.trim())) {
      return;
    }

    aoMudar([...ips, { endereco: endereco.trim(), descricao: descricao.trim() }]);
    setEndereco("");
    setDescricao("");
  }

  return (
    <SectionCard
      title="Endereços permitidos"
      description="A API recusa a Control Tower fora desta lista, a partir da próxima requisição. Um endereço (203.0.113.7) ou uma faixa (10.0.0.0/8)."
    >
      {recusaDaLista ? (
        <Notice tone="error" title="A lista não foi aceita">
          {mensagemDoProblema(recusaDaLista)}
        </Notice>
      ) : null}
      <ul className="cf-ips" aria-label="Endereços permitidos">
        {ips.map((ip, i) => (
          <li key={ip.endereco}>
            <span className="cf-ip-endereco">
              <code>{ip.endereco}</code>
              {ip.endereco === meuIp ? <Tag tone="accent">seu IP</Tag> : null}
            </span>
            <span className="cf-ip-descricao">{ip.descricao || "Sem descrição"}</span>
            {erros[`acesso.ips[${i}].endereco`] ? (
              <span role="alert" className="cf-ip-erro">
                {mensagemDoProblema(erros[`acesso.ips[${i}].endereco`] ?? "")}
              </span>
            ) : null}
            {somenteLeitura ? null : (
              <Button
                size="sm"
                variant="danger"
                aria-label={`Remover ${ip.endereco}`}
                onClick={() => aoMudar(ips.filter((_, j) => j !== i))}
              >
                Remover
              </Button>
            )}
          </li>
        ))}
      </ul>
      {somenteLeitura ? null : (
        <form
          className="cf-ip-novo"
          onSubmit={(e) => {
            e.preventDefault();
            adicionar();
          }}
        >
          <TextField label="Novo endereço" value={endereco} onChange={(e) => setEndereco(e.target.value)} />
          <TextField label="Descrição" value={descricao} onChange={(e) => setDescricao(e.target.value)} />
          <Button type="submit" variant="secondary">
            Adicionar IP
          </Button>
        </form>
      )}
    </SectionCard>
  );
}
