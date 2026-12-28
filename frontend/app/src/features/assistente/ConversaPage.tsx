import { Notice, Skeleton } from "@flow4tech/design-system";
import { useNavigate, useRouter, useSearch } from "@tanstack/react-router";
import { SEM_PERMISSAO } from "../cardapio/dados";
import { Conversa } from "./Conversa";
import { useAssistente } from "./visivel";

/** The assistant on the whole screen of the phone, from "Mais" (/salao/assistente). The open conversation is in the address: going to a screen and back, or reloading, finds it again. */
export function ConversaPage() {
  const { visto, carregado } = useAssistente();
  const { conversa } = useSearch({ strict: false });
  const navigate = useNavigate();
  const router = useRouter();
  return visto === null ? (
    carregado ? (
      <Notice tone="info">{SEM_PERMISSAO}</Notice>
    ) : (
      <Skeleton rows={4} label="Carregando o assistente" />
    )
  ) : (
    <section className="cv cv-cheia" aria-label="Assistente">
      <Conversa
        pronto={visto === "chat"}
        conversa={conversa ?? null}
        onConversa={(id) =>
          void navigate({ to: "/salao/assistente", search: id ? { conversa: id } : {}, replace: true })
        }
        onFechar={() => router.history.push("/salao/mais")}
      />
    </section>
  );
}
